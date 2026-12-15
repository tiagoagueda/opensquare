using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Rendering
{
    /// <summary>
    /// Sorts instances that stand still (street lamps, their glow and pools) into square
    /// chunks of the map, and the chunks into regions of <see cref="ChunksPerRegion"/> by
    /// <see cref="ChunksPerRegion"/> chunks, so a view can draw a whole far region in a few
    /// batches and only the chunks in view near the camera (issue #1124). Every chunk's
    /// instances, and every region's, lie in one run of <see cref="Order"/>.
    ///
    /// Before this a presenter drew every instance of the map each frame, in batches whose
    /// bounds spanned the map, so nothing was ever left out: on the 78 km motorway map that
    /// was every lamp in the main view and in each shadow cascade.
    ///
    /// Deterministic (sorted by region, chunk and then the instance's own index), and
    /// Unity-free: the presenter makes the matrices and the bounds.
    /// </summary>
    public sealed class InstanceChunks
    {
        /// <summary>The side of a chunk, metres: the same as <c>AssetModels.ChunkSize</c>.</summary>
        public const float DefaultChunkSize = 256f;

        /// <summary>A region is this many chunks a side (4 096 m with the default chunk).</summary>
        public const int ChunksPerRegion = 16;

        /// <summary>A run of <see cref="Order"/>: the instances of one chunk.</summary>
        public readonly struct Chunk
        {
            public readonly int X, Z, Start, Count;

            public Chunk(int x, int z, int start, int count)
            {
                X = x;
                Z = z;
                Start = start;
                Count = count;
            }
        }

        /// <summary>A run of <see cref="Order"/>: the instances of one region, which are those of its chunks <see cref="FirstChunk"/> on.</summary>
        public readonly struct Region
        {
            public readonly int X, Z, Start, Count, FirstChunk, ChunkCount;

            public Region(int x, int z, int start, int count, int firstChunk, int chunkCount)
            {
                X = x;
                Z = z;
                Start = start;
                Count = count;
                FirstChunk = firstChunk;
                ChunkCount = chunkCount;
            }
        }

        /// <summary>The instances' indices, region by region and chunk by chunk.</summary>
        public int[] Order { get; private set; } = Array.Empty<int>();

        public readonly List<Chunk> Chunks = new List<Chunk>();
        public readonly List<Region> Regions = new List<Region>();

        /// <summary>The side of a chunk this was grouped with, metres.</summary>
        public float ChunkSize { get; private set; } = DefaultChunkSize;

        /// <summary>
        /// Groups <paramref name="count"/> instances standing at
        /// (<paramref name="x"/>[i], <paramref name="z"/>[i]) into chunks of
        /// <paramref name="chunkSize"/> metres. NaN or infinite positions go in chunk (0, 0).
        /// </summary>
        public void Group(IReadOnlyList<float> x, IReadOnlyList<float> z, int count, float chunkSize = DefaultChunkSize)
        {
            if (chunkSize <= 0f || float.IsNaN(chunkSize) || float.IsInfinity(chunkSize))
            {
                throw new ArgumentOutOfRangeException(nameof(chunkSize));
            }

            ChunkSize = chunkSize;
            Chunks.Clear();
            Regions.Clear();
            var keys = new Key[count];
            for (int i = 0; i < count; i++)
            {
                int cx = Cell(x[i], chunkSize), cz = Cell(z[i], chunkSize);
                keys[i] = new Key(RegionOf(cx), RegionOf(cz), cx, cz, i);
            }

            Array.Sort(keys);
            var order = new int[count];
            for (int i = 0; i < count; i++) order[i] = keys[i].Index;
            Order = order;

            int start = 0;
            while (start < count)
            {
                Key region = keys[start];
                int firstChunk = Chunks.Count;
                int end = start;
                while (end < count && keys[end].RegionX == region.RegionX && keys[end].RegionZ == region.RegionZ)
                {
                    int chunkStart = end;
                    Key chunk = keys[end];
                    while (end < count && keys[end].X == chunk.X && keys[end].Z == chunk.Z) end++;
                    Chunks.Add(new Chunk(chunk.X, chunk.Z, chunkStart, end - chunkStart));
                }

                Regions.Add(new Region(region.RegionX, region.RegionZ, start, end - start, firstChunk, Chunks.Count - firstChunk));
                start = end;
            }
        }

        /// <summary>
        /// Splits the run <paramref name="start"/> .. <paramref name="start"/> + <paramref name="count"/>
        /// into batches of at most <paramref name="batch"/> instances, appended as (start, count).
        /// </summary>
        public static void Batches(int start, int count, int batch, List<(int start, int count)> into)
        {
            if (batch <= 0) throw new ArgumentOutOfRangeException(nameof(batch));
            for (int s = start; s < start + count; s += batch)
            {
                into.Add((s, Math.Min(batch, start + count - s)));
            }
        }

        /// <summary>The chunk column or row a coordinate falls in.</summary>
        public static int Cell(float metres, float chunkSize)
        {
            if (float.IsNaN(metres) || float.IsInfinity(metres)) return 0;
            double cell = Math.Floor(metres / (double)chunkSize);
            return cell < int.MinValue / 2 ? int.MinValue / 2 : cell > int.MaxValue / 2 ? int.MaxValue / 2 : (int)cell;
        }

        /// <summary>The region column or row a chunk column or row is in.</summary>
        public static int RegionOf(int chunk) => chunk >= 0 ? chunk / ChunksPerRegion : -((-chunk - 1) / ChunksPerRegion) - 1;

        readonly struct Key : IComparable<Key>
        {
            public readonly int RegionX, RegionZ, X, Z, Index;

            public Key(int regionX, int regionZ, int x, int z, int index)
            {
                RegionX = regionX;
                RegionZ = regionZ;
                X = x;
                Z = z;
                Index = index;
            }

            public int CompareTo(Key other)
            {
                int c = RegionZ.CompareTo(other.RegionZ);
                if (c != 0) return c;
                c = RegionX.CompareTo(other.RegionX);
                if (c != 0) return c;
                c = Z.CompareTo(other.Z);
                if (c != 0) return c;
                c = X.CompareTo(other.X);
                return c != 0 ? c : Index.CompareTo(other.Index);
            }
        }
    }
}
