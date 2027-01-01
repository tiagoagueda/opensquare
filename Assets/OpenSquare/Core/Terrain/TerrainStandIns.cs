using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>One chunk of the terrain renderer's quadtree: its level and its place in that level's grid.</summary>
    public readonly struct TerrainChunkKey : IEquatable<TerrainChunkKey>
    {
        public readonly int Level, X, Z;

        public TerrainChunkKey(int level, int x, int z)
        {
            Level = level;
            X = x;
            Z = z;
        }

        /// <summary>The chunk one level coarser that holds this one.</summary>
        public TerrainChunkKey Parent => new TerrainChunkKey(Level + 1, X >> 1, Z >> 1);

        /// <summary>The chunk <paramref name="level"/> (coarser or the same) that holds this one.</summary>
        public TerrainChunkKey AncestorAt(int level)
        {
            int shift = level - Level;
            return new TerrainChunkKey(level, X >> shift, Z >> shift);
        }

        public bool Equals(TerrainChunkKey o) => Level == o.Level && X == o.X && Z == o.Z;
        public override bool Equals(object obj) => obj is TerrainChunkKey o && Equals(o);
        public override int GetHashCode() => unchecked((Level * 73856093) ^ (X * 19349663) ^ (Z * 83492791));
        public override string ToString() => $"{Level}/{X}/{Z}";
    }

    /// <summary>
    /// Which built chunks the terrain renderer draws while the chunks it wants
    /// are still being built. A wanted chunk that is built draws itself;
    /// otherwise its nearest built ancestor stands in. When it has none, as
    /// after a quick zoom out from a close view (the coarse chunks were never
    /// built, or were thrown away), its built descendants stand in, so the
    /// ground under the old view stays drawn instead of leaving a black hole
    /// until the coarse chunk is built. A chunk whose ancestor is also drawn
    /// is dropped, so no ground is drawn twice.
    /// Pure C#: tested in .NET (<c>TerrainStandInsTests</c>).
    /// </summary>
    public static class TerrainStandIns
    {
        /// <param name="wanted">The chunks the camera wants this frame.</param>
        /// <param name="built">The built chunks.</param>
        /// <param name="topLevel">The coarsest level.</param>
        /// <param name="draw">Filled with the chunks to draw.</param>
        /// <param name="drawSet">Scratch: the same chunks as a set.</param>
        /// <param name="uncovered">Scratch: wanted chunks with nothing built above them.</param>
        public static void Collect<T>(List<TerrainChunkKey> wanted, Dictionary<TerrainChunkKey, T> built, int topLevel,
            List<TerrainChunkKey> draw, HashSet<TerrainChunkKey> drawSet, HashSet<TerrainChunkKey> uncovered)
        {
            draw.Clear();
            drawSet.Clear();
            uncovered.Clear();
            int highest = int.MinValue;   // the coarsest uncovered level
            foreach (TerrainChunkKey want in wanted)
            {
                TerrainChunkKey key = want;
                while (!built.ContainsKey(key) && key.Level < topLevel)
                {
                    key = key.Parent;
                }

                if (built.ContainsKey(key))
                {
                    if (drawSet.Add(key))
                    {
                        draw.Add(key);
                    }
                }
                else
                {
                    uncovered.Add(want);
                    highest = Math.Max(highest, want.Level);
                }
            }

            if (uncovered.Count > 0)
            {
                foreach (TerrainChunkKey key in built.Keys)
                {
                    if (key.Level >= highest || drawSet.Contains(key))
                    {
                        continue;
                    }

                    for (int level = key.Level + 1; level <= highest; level++)
                    {
                        if (uncovered.Contains(key.AncestorAt(level)))
                        {
                            drawSet.Add(key);
                            draw.Add(key);
                            break;
                        }
                    }
                }
            }

            // A drawn ancestor covers its built children too; drop those to avoid z-fighting.
            draw.RemoveAll(k => HasAncestorIn(k, drawSet, topLevel));
        }

        /// <summary>
        /// The wanted chunks to build, in order: first those not built at all, the coarse ones first, so there is
        /// always something on screen; then the built ones whose ground has changed since, the longest waiting first,
        /// so ground that changes every frame cannot keep the others out of date (issue #1780).
        /// </summary>
        /// <param name="staleSince">A built chunk's place in line since its ground changed; 0 when it is up to date.</param>
        /// <param name="order">Filled with the chunks to build.</param>
        public static void BuildOrder<T>(List<TerrainChunkKey> wanted, Dictionary<TerrainChunkKey, T> built, Func<T, long> staleSince, List<TerrainChunkKey> order)
        {
            order.Clear();
            foreach (TerrainChunkKey key in wanted)
            {
                if (!built.TryGetValue(key, out T chunk) || staleSince(chunk) != 0) order.Add(key);
            }

            if (order.Count < 2) return;
            order.Sort((a, b) =>
            {
                long since = built.TryGetValue(a, out T chunkA) ? staleSince(chunkA) : 0;   // 0: not built
                long other = built.TryGetValue(b, out T chunkB) ? staleSince(chunkB) : 0;
                return since != other ? since.CompareTo(other) : b.Level.CompareTo(a.Level);
            });
        }

        static bool HasAncestorIn(TerrainChunkKey key, HashSet<TerrainChunkKey> set, int topLevel)
        {
            for (int level = key.Level + 1; level <= topLevel; level++)
            {
                if (set.Contains(key.AncestorAt(level)))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
