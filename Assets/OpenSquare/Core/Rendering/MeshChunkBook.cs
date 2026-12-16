using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Rendering
{
    /// <summary>
    /// Which square chunk of the map each drawn piece belongs to, and which chunks must be put together again
    /// (issue #1124). The roads were drawn one renderer a segment and one a junction: on the 78 km motorway map
    /// that was about 27,000 renderers, each sorted, culled and drawn by Unity every frame. Kept in chunks, the
    /// pieces of a chunk are drawn as one mesh, and a change puts together again only the chunks it touched.
    ///
    /// A piece goes in the chunk of the point it is placed at (the middle of its mesh). Members keep the
    /// order they came in, so a chunk is put together the same way each time. Unity-free: the presenter makes
    /// the meshes.
    /// </summary>
    public sealed class MeshChunkBook<T> where T : class
    {
        /// <summary>The side of a chunk, metres: the same as the lamps' and the models' (<see cref="InstanceChunks.DefaultChunkSize"/>).</summary>
        public const float DefaultChunkSize = InstanceChunks.DefaultChunkSize;

        readonly Dictionary<T, long> m_ChunkOf = new Dictionary<T, long>();
        readonly Dictionary<long, List<T>> m_Members = new Dictionary<long, List<T>>();
        readonly HashSet<long> m_Dirty = new HashSet<long>();
        static readonly List<T> s_None = new List<T>();

        public MeshChunkBook(float chunkSize = DefaultChunkSize)
        {
            if (chunkSize <= 0f || float.IsNaN(chunkSize) || float.IsInfinity(chunkSize))
            {
                throw new ArgumentOutOfRangeException(nameof(chunkSize));
            }

            ChunkSize = chunkSize;
        }

        /// <summary>The side of a chunk, metres.</summary>
        public float ChunkSize { get; }

        /// <summary>The pieces placed.</summary>
        public int Count => m_ChunkOf.Count;

        /// <summary>The chunks that hold at least one piece.</summary>
        public int ChunkCount => m_Members.Count;

        /// <summary>The chunks waiting to be put together again.</summary>
        public int DirtyCount => m_Dirty.Count;

        /// <summary>The chunk (x, z) packed in one number; NaN or infinite positions go in chunk (0, 0).</summary>
        public static long KeyOf(float x, float z, float chunkSize)
        {
            return Pack(Index(x, chunkSize), Index(z, chunkSize));
        }

        /// <summary>The chunk's column and row from <see cref="KeyOf"/>.</summary>
        public static void Unpack(long key, out int x, out int z)
        {
            x = (int)(key >> 32);
            z = (int)(key & 0xffffffffL);
        }

        static long Pack(int x, int z) => ((long)x << 32) | (uint)z;

        static int Index(float v, float size)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return 0;
            double i = Math.Floor(v / (double)size);
            return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, i));
        }

        /// <summary>
        /// Puts <paramref name="item"/> in the chunk of (<paramref name="x"/>, <paramref name="z"/>), or moves it there,
        /// and marks its chunk (and the one it left) to be put together again. Returns its chunk.
        /// </summary>
        public long Place(T item, float x, float z)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            long key = KeyOf(x, z, ChunkSize);
            if (m_ChunkOf.TryGetValue(item, out long was))
            {
                if (was == key)
                {
                    m_Dirty.Add(key);
                    return key;
                }

                Leave(item, was);
            }

            m_ChunkOf[item] = key;
            if (!m_Members.TryGetValue(key, out List<T> members))
            {
                members = new List<T>();
                m_Members.Add(key, members);
            }

            members.Add(item);
            m_Dirty.Add(key);
            return key;
        }

        /// <summary>Marks the chunk of <paramref name="item"/> to be put together again; false when it is in none.</summary>
        public bool Touch(T item)
        {
            if (item == null || !m_ChunkOf.TryGetValue(item, out long key)) return false;
            m_Dirty.Add(key);
            return true;
        }

        /// <summary>Takes <paramref name="item"/> out of its chunk, which is marked; false when it was in none.</summary>
        public bool Remove(T item)
        {
            if (item == null || !m_ChunkOf.TryGetValue(item, out long key)) return false;
            m_ChunkOf.Remove(item);
            Leave(item, key);
            return true;
        }

        void Leave(T item, long key)
        {
            if (m_Members.TryGetValue(key, out List<T> members))
            {
                members.Remove(item);
                if (members.Count == 0) m_Members.Remove(key);
            }

            m_Dirty.Add(key);
        }

        /// <summary>The chunk <paramref name="item"/> is in.</summary>
        public bool TryGetChunk(T item, out long key)
        {
            key = 0;
            return item != null && m_ChunkOf.TryGetValue(item, out key);
        }

        /// <summary>The pieces in a chunk, in the order they came in; empty for a chunk with none.</summary>
        public IReadOnlyList<T> Members(long key) => m_Members.TryGetValue(key, out List<T> members) ? members : s_None;

        /// <summary>Hands over the chunks to put together again, in order of their keys, and forgets them.</summary>
        public void TakeDirty(List<long> into)
        {
            into.Clear();
            into.AddRange(m_Dirty);
            into.Sort();
            m_Dirty.Clear();
        }

        /// <summary>Forgets every piece and chunk.</summary>
        public void Clear()
        {
            m_ChunkOf.Clear();
            m_Members.Clear();
            m_Dirty.Clear();
        }
    }

    /// <summary>
    /// Snow on a road drawn in a few steps of cover (issue #1124): a chunk of roads is one mesh, so a snowy road's
    /// carriageway goes in its chunk's part for its step, drawn with that step's whitened surface, instead of a tint
    /// of its own renderer. Steps change seldom as the snow builds up or is ploughed, so the chunks are seldom put
    /// together again for it.
    /// </summary>
    public static class SnowSteps
    {
        /// <summary>Steps of snow, not counting none.</summary>
        public const int Count = 8;

        /// <summary>Cover at or under this is drawn bare (as the roads' tint did before).</summary>
        public const float Bare = 0.02f;

        /// <summary>The step of a cover from 0 to 1: 0 for bare, 1 to <see cref="Count"/> for more snow.</summary>
        public static int Of(float cover)
        {
            if (float.IsNaN(cover) || cover <= Bare) return 0;
            int step = (int)Math.Ceiling(Math.Min(1f, cover) * Count);
            return Math.Max(1, Math.Min(Count, step));
        }

        /// <summary>The cover a step is drawn with: its upper end, so full snow is drawn full.</summary>
        public static float Cover(int step) => step <= 0 ? 0f : Math.Min(Count, step) / (float)Count;
    }

    /// <summary>
    /// The columns (or rows) of a grid of equal cells that a span can touch (issue #1100): one cell more each side
    /// than its ends fall in, so a cell whose edge only touches the span is in, and clamped to the grid. The caller
    /// checks each cell's own bounds, so the cells it finds are exactly those a test of every cell would.
    /// </summary>
    public static class GridSpan
    {
        /// <summary>
        /// Cells <paramref name="first"/> to <paramref name="last"/> of a grid starting at <paramref name="origin"/>
        /// with cells <paramref name="size"/> wide, <paramref name="cells"/> of them, that may meet
        /// <paramref name="from"/>..<paramref name="to"/>. False when none can (or the span is not a number).
        /// </summary>
        public static bool Of(float origin, float size, int cells, float from, float to, out int first, out int last)
        {
            first = 0;
            last = -1;
            if (cells <= 0 || !(size > 0f) || float.IsNaN(from) || float.IsNaN(to) || to < from) return false;
            double a = Math.Floor((from - (double)origin) / size) - 1;
            double b = Math.Floor((to - (double)origin) / size) + 1;
            if (b < 0 || a > cells - 1) return false;
            first = (int)Math.Max(0, a);
            last = (int)Math.Min(cells - 1, b);
            return first <= last;
        }
    }
}
