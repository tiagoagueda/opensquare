using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Terrain
{
    /// <summary>One wild plant drawn on the land (issue #956): where it stands, how it is turned and sized, and what it is.</summary>
    public struct WildPlant
    {
        public float X, Z;

        /// <summary>Degrees clockwise from north.</summary>
        public float Yaw;

        /// <summary>Its size against the model's, about 0.3 (a young tree) to 1.2.</summary>
        public float Scale;

        public WildRole Role;

        /// <summary>A number to pick the model from its role's list with, the same every time.</summary>
        public byte Pick;

        /// <summary>Drawn far off too (one tree in three and every lone tree), not only near.</summary>
        public bool Far;
    }

    /// <summary>
    /// Where the wild trees, shrubs, reeds and rocks of the land cover stand (issue #956): a few for each
    /// <see cref="Cell"/>-metre square of cover, placed from the seed so the same square always gets the same plants.
    /// Woods are thick (four to six trees a square, sized by how grown their stand is; none where it was felled),
    /// heath has shrubs and a lone tree here and there, a marsh reeds, bare rock boulders, open land now and then a
    /// lone tree. Deterministic integer hashes; Unity-free, tested in .NET (<c>WoodsLayoutTests</c>).
    /// </summary>
    public static class WoodsLayout
    {
        /// <summary>The side of the squares plants are laid out in, metres.</summary>
        public const float Cell = 16f;

        /// <summary>Under this share of its full growth a stand draws no trees: felled or burnt, regrowing as scrub.</summary>
        public const float BareGrowth = 0.04f;

        /// <summary>How far the wild trees are drawn for each graphics detail step (near, medium, far, very far), metres: about 2 km, less at lower detail.</summary>
        public static readonly float[] FarDistances = { 1000f, 2000f, 2500f, 3000f };

        /// <summary>Of <see cref="FarDistance"/>, how far everything is drawn (shrubs, reeds, rocks and the trees not drawn far off).</summary>
        public const float NearShare = 0.35f;

        /// <summary>How far the trees are drawn for a graphics detail step (clamped to the steps).</summary>
        public static float FarDistance(int detail) => FarDistances[Math.Max(0, Math.Min(FarDistances.Length - 1, detail))];

        /// <summary>
        /// Adds the plants of one square (its corner at <paramref name="x0"/>, <paramref name="z0"/>, on the
        /// <see cref="Cell"/> grid) to <paramref name="into"/>. <paramref name="growth"/> is how grown its stand is, 0
        /// to 1, or below 0 when it has none (taken as grown); <paramref name="broadleaf"/> whether the stand is
        /// broadleaf. Returns how many were added.
        /// </summary>
        public static int Fill(float x0, float z0, LandCoverKind cover, uint seed, float growth, bool broadleaf, List<WildPlant> into)
        {
            int ci = (int)Math.Floor(x0 / Cell), cj = (int)Math.Floor(z0 / Cell);
            uint h = Hash(ci, cj, seed, 0);
            bool grown = growth < 0f;
            float g = grown ? 1f : Math.Min(1f, growth);
            int start = into.Count;
            switch (cover)
            {
                case LandCoverKind.Woods:
                    if (g < BareGrowth)
                    {
                        Add(into, ci, cj, seed, 1, WildRole.Shrub, 0.7f, false);
                        break;
                    }

                    int trees = 4 + (int)(h % 3u);
                    float size = 0.3f + 0.7f * (float)Math.Sqrt(g);
                    for (int k = 0; k < trees; k++)
                    {
                        uint t = Hash(ci, cj, seed, 10 + k);
                        // A few trees of the other kind in every stand.
                        bool broad = (t % 100u < 14u) ? !broadleaf : broadleaf;
                        Add(into, ci, cj, seed, 10 + k, broad ? WildRole.Broadleaf : WildRole.Conifer, size, t % 3u == 0u);
                    }

                    break;
                case LandCoverKind.Heath:
                    for (int k = 0; k < 3; k++) Add(into, ci, cj, seed, 20 + k, WildRole.Shrub, 1f, false);
                    if (h % 100u < 10u) Add(into, ci, cj, seed, 29, WildRole.Lone, 0.8f, true);
                    break;
                case LandCoverKind.Wetland:
                    for (int k = 0; k < 3; k++) Add(into, ci, cj, seed, 30 + k, WildRole.Reed, 1f, false);
                    if (h % 100u < 6u) Add(into, ci, cj, seed, 39, WildRole.Lone, 0.8f, true);
                    break;
                case LandCoverKind.Rock:
                    if (h % 100u < 35u) Add(into, ci, cj, seed, 40, WildRole.Rock, 1f, false);
                    break;
                case LandCoverKind.Sand:
                    if (h % 100u < 4u) Add(into, ci, cj, seed, 60, WildRole.Shrub, 0.8f, false); // a bush between the dunes (#961); salt bears nothing
                    break;
                case LandCoverKind.Open:
                    if (h % 1000u < 15u) Add(into, ci, cj, seed, 50, WildRole.Lone, 1f, true);
                    break;
            }

            return into.Count - start;
        }

        static void Add(List<WildPlant> into, int ci, int cj, uint seed, int k, WildRole role, float size, bool far)
        {
            uint a = Hash(ci, cj, seed, 100 + k), b = Hash(ci, cj, seed, 200 + k);
            into.Add(new WildPlant
            {
                X = (ci + Unit(a)) * Cell,
                Z = (cj + Unit(a >> 11 ^ b)) * Cell,
                Yaw = Unit(b) * 360f,
                Scale = size * (0.85f + 0.3f * Unit(b >> 9 ^ a << 3)),
                Role = role,
                Pick = (byte)(a >> 24),
                Far = far,
            });
        }

        static float Unit(uint h) => (h & 0xFFFFu) / 65536f;

        static uint Hash(int i, int j, uint seed, int k)
        {
            unchecked
            {
                uint h = seed * 0x9E3779B1u ^ (uint)i * 0x85EBCA77u ^ (uint)j * 0xC2B2AE3Du ^ (uint)k * 0x27D4EB2Fu;
                h ^= h >> 15;
                h *= 0x2C1B3C6Du;
                h ^= h >> 12;
                h *= 0x297A2D39u;
                h ^= h >> 15;
                return h;
            }
        }
    }

    /// <summary>
    /// The ground that roads, buildings, fields and placed things stand on (issue #956), so no wild tree is drawn
    /// there: oriented rectangles in a bucket grid. The stands lose the same ground (<c>ForestStands.Survey</c>, issue #1823).
    /// Unity-free, tested in .NET (<c>WoodsLayoutTests</c>).
    /// </summary>
    public sealed class GroundClearing
    {
        /// <summary>The side of the buckets, metres.</summary>
        public const float Bucket = 64f;

        struct Rect
        {
            public float X, Z, HalfLength, HalfWidth, DirX, DirZ;
        }

        readonly List<Rect> m_Rects = new List<Rect>();
        readonly Dictionary<long, List<int>> m_Buckets = new Dictionary<long, List<int>>();

        /// <summary>The rectangles sorted into buckets so far: only when a point is asked for (<see cref="Index"/>).</summary>
        int m_Indexed;

        public int Count => m_Rects.Count;

        /// <summary>Only what reaches into this box is kept from now on (null: everything).</summary>
        public LayerArea? Within;

        float m_MinX = float.MaxValue, m_MinZ = float.MaxValue, m_MaxX = float.MinValue, m_MaxZ = float.MinValue;

        /// <summary>The box round everything cleared; empty (min over max) when nothing is.</summary>
        public void Bounds(out float minX, out float minZ, out float maxX, out float maxZ)
        {
            minX = m_MinX;
            minZ = m_MinZ;
            maxX = m_MaxX;
            maxZ = m_MaxZ;
        }

        /// <summary>Whether anything may be cleared in a box: a quick test by buckets, before <see cref="Covers"/> for each point.</summary>
        public bool Touches(float minX, float minZ, float maxX, float maxZ)
        {
            if (maxX < m_MinX || maxZ < m_MinZ || minX > m_MaxX || minZ > m_MaxZ) return false;
            Index();
            for (int j = (int)Math.Floor(minZ / Bucket); j <= (int)Math.Floor(maxZ / Bucket); j++)
            for (int i = (int)Math.Floor(minX / Bucket); i <= (int)Math.Floor(maxX / Bucket); i++)
            {
                if (m_Buckets.ContainsKey(Key(i, j))) return true;
            }

            return false;
        }

        public void Clear()
        {
            m_MinX = m_MinZ = float.MaxValue;
            m_MaxX = m_MaxZ = float.MinValue;
            m_Rects.Clear();
            m_Buckets.Clear();
            m_Indexed = 0;
        }

        /// <summary>
        /// Clears a rectangle centred at (<paramref name="x"/>, <paramref name="z"/>), <paramref name="halfLength"/>
        /// along the direction (<paramref name="dirX"/>, <paramref name="dirZ"/>) and <paramref name="halfWidth"/> across.
        /// </summary>
        public void AddRect(float x, float z, float halfLength, float halfWidth, float dirX, float dirZ)
        {
            float n = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
            if (!(n > 1e-6f))
            {
                dirX = 1f;
                dirZ = 0f;
            }
            else
            {
                dirX /= n;
                dirZ /= n;
            }

            halfLength = Math.Max(0f, halfLength);
            halfWidth = Math.Max(0f, halfWidth);
            var rect = new Rect { X = x, Z = z, HalfLength = halfLength, HalfWidth = halfWidth, DirX = dirX, DirZ = dirZ };
            Reach(rect, out float ex, out float ez);
            if (Within is LayerArea box && (x + ex < box.MinX || x - ex > box.MaxX || z + ez < box.MinZ || z - ez > box.MaxZ)) return;
            m_Rects.Add(rect);
            m_MinX = Math.Min(m_MinX, x - ex);
            m_MaxX = Math.Max(m_MaxX, x + ex);
            m_MinZ = Math.Min(m_MinZ, z - ez);
            m_MaxZ = Math.Max(m_MaxZ, z + ez);
        }

        /// <summary>How far a rectangle reaches from its centre along X and Z.</summary>
        static void Reach(in Rect r, out float ex, out float ez)
        {
            ex = Math.Abs(r.DirX) * r.HalfLength + Math.Abs(r.DirZ) * r.HalfWidth;
            ez = Math.Abs(r.DirZ) * r.HalfLength + Math.Abs(r.DirX) * r.HalfWidth;
        }

        /// <summary>Adds what is cleared, as rectangles on the ground.</summary>
        public void CopyTo(List<Zoning.Rect2> into)
        {
            foreach (Rect r in m_Rects)
            {
                into.Add(new Zoning.Rect2(new Unity.Mathematics.float2(r.X, r.Z), new Unity.Mathematics.float2(r.DirX, r.DirZ), new Unity.Mathematics.float2(r.HalfWidth, r.HalfLength)));
            }
        }

        /// <summary>As <see cref="CopyTo(List{Zoning.Rect2})"/>, but only what reaches into a box: the same, in the same order, as if <see cref="Within"/> had been that box.</summary>
        public void CopyTo(List<Zoning.Rect2> into, in LayerArea box)
        {
            foreach (Rect r in m_Rects)
            {
                Reach(r, out float ex, out float ez);
                if (r.X + ex < box.MinX || r.X - ex > box.MaxX || r.Z + ez < box.MinZ || r.Z - ez > box.MaxZ) continue;
                into.Add(new Zoning.Rect2(new Unity.Mathematics.float2(r.X, r.Z), new Unity.Mathematics.float2(r.DirX, r.DirZ), new Unity.Mathematics.float2(r.HalfWidth, r.HalfLength)));
            }
        }

        /// <summary>Sorts the rectangles added since the last time into the buckets.</summary>
        void Index()
        {
            for (; m_Indexed < m_Rects.Count; m_Indexed++)
            {
                Rect r = m_Rects[m_Indexed];
                Reach(r, out float ex, out float ez);
                int i0 = (int)Math.Floor((r.X - ex) / Bucket), i1 = (int)Math.Floor((r.X + ex) / Bucket);
                int j0 = (int)Math.Floor((r.Z - ez) / Bucket), j1 = (int)Math.Floor((r.Z + ez) / Bucket);
                for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    long key = Key(i, j);
                    if (!m_Buckets.TryGetValue(key, out List<int> list)) m_Buckets[key] = list = new List<int>();
                    list.Add(m_Indexed);
                }
            }
        }

        /// <summary>
        /// Marks the parts of a grid of blocks whose centres are cleared, going from rectangle to rectangle and not from
        /// point to point, which is what makes a whole map quick. A block is 8 by 8 parts, a bit each, row by row from its
        /// corner; <paramref name="touched"/> gets each block with a bit once, in no order. The points and the test are
        /// those of <see cref="Covers"/>, so both always agree. Blocks <paramref name="wanted"/> says no to are left out
        /// (null: none), which spares a city most of its works.
        /// </summary>
        public void Mark(float originX, float originZ, float blockMetres, int blocksX, int blocksZ, ulong[] parts, List<int> touched, Func<int, bool> wanted = null)
        {
            float part = blockMetres / 8f;
            foreach (Rect r in m_Rects)
            {
                Reach(r, out float ex, out float ez);
                // A part more on every side: rounding must not lose one, the test below decides.
                int a0 = Whole((r.X - ex - originX) / part) - 1, a1 = Whole((r.X + ex - originX) / part) + 1;
                int b0 = Whole((r.Z - ez - originZ) / part) - 1, b1 = Whole((r.Z + ez - originZ) / part) + 1;
                a0 = Math.Max(0, a0);
                b0 = Math.Max(0, b0);
                a1 = Math.Min(blocksX * 8 - 1, a1);
                b1 = Math.Min(blocksZ * 8 - 1, b1);
                for (int bz = b0 >> 3; bz <= b1 >> 3 && b0 <= b1; bz++)
                for (int bx = a0 >> 3; bx <= a1 >> 3 && a0 <= a1; bx++)
                {
                    int k = bz * blocksX + bx;
                    if (wanted != null && !wanted(k)) continue;
                    ulong hit = 0;
                    for (int b = Math.Max(b0, bz * 8); b <= Math.Min(b1, bz * 8 + 7); b++)
                    {
                        float z = originZ + bz * blockMetres + ((b & 7) + 0.5f) * part, pz = z - r.Z;
                        for (int a = Math.Max(a0, bx * 8); a <= Math.Min(a1, bx * 8 + 7); a++)
                        {
                            float x = originX + bx * blockMetres + ((a & 7) + 0.5f) * part, px = x - r.X;
                            float along = px * r.DirX + pz * r.DirZ, across = -px * r.DirZ + pz * r.DirX;
                            if (Math.Abs(along) <= r.HalfLength && Math.Abs(across) <= r.HalfWidth) hit |= 1ul << ((b & 7) << 3 | (a & 7));
                        }
                    }

                    if (hit == 0) continue;
                    if (parts[k] == 0) touched.Add(k);
                    parts[k] |= hit;
                }
            }
        }

        static int Whole(float v) => (int)Math.Floor(Math.Max(-1e8f, Math.Min(1e8f, v)));

        /// <summary>Clears a strip <paramref name="halfWidth"/> either side of the segment from a to b, its ends squared off.</summary>
        public void AddSegment(float ax, float az, float bx, float bz, float halfWidth)
        {
            float dx = bx - ax, dz = bz - az;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            AddRect((ax + bx) * 0.5f, (az + bz) * 0.5f, length * 0.5f + halfWidth, halfWidth, dx, dz);
        }

        /// <summary>The depth of the strips an outline is cleared in, metres (<see cref="AddOutline"/>).</summary>
        public const float StripMetres = 4f;

        /// <summary>
        /// Clears the ground inside an outline of corners in drawing order, first and last joined: strips from west to east,
        /// each as wide as the outline is at its middle. One of fewer than three corners clears nothing.
        /// </summary>
        public void AddOutline(IReadOnlyList<float> xs, IReadOnlyList<float> zs)
        {
            int n = xs.Count;
            if (n < 3 || zs.Count != n) return;
            float min = float.MaxValue, max = float.MinValue;
            foreach (float z in zs)
            {
                min = Math.Min(min, z);
                max = Math.Max(max, z);
            }

            var cuts = new List<float>();
            int first = Whole(min / StripMetres), last = Whole(max / StripMetres);
            for (int strip = first; strip <= last; strip++)
            {
                float z = (strip + 0.5f) * StripMetres;
                cuts.Clear();
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    if (zs[i] > z != zs[j] > z) cuts.Add((xs[j] - xs[i]) * (z - zs[i]) / (zs[j] - zs[i]) + xs[i]);
                }

                cuts.Sort();
                for (int c = 0; c + 1 < cuts.Count; c += 2) AddRect((cuts[c] + cuts[c + 1]) * 0.5f, z, (cuts[c + 1] - cuts[c]) * 0.5f, StripMetres * 0.5f, 1f, 0f);
            }
        }

        /// <summary>Clears a disc, as a square around it.</summary>
        public void AddDisc(float x, float z, float radius) => AddRect(x, z, radius, radius, 1f, 0f);

        /// <summary>Whether a point is on cleared ground.</summary>
        public bool Covers(float x, float z)
        {
            Index();
            if (!m_Buckets.TryGetValue(Key((int)Math.Floor(x / Bucket), (int)Math.Floor(z / Bucket)), out List<int> list)) return false;
            foreach (int index in list)
            {
                Rect r = m_Rects[index];
                float px = x - r.X, pz = z - r.Z;
                float along = px * r.DirX + pz * r.DirZ, across = -px * r.DirZ + pz * r.DirX;
                if (Math.Abs(along) <= r.HalfLength && Math.Abs(across) <= r.HalfWidth) return true;
            }

            return false;
        }

        static long Key(int i, int j) => ((long)i << 32) ^ (uint)j;
    }
}
