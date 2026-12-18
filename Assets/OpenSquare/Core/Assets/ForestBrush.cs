using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Assets
{
    /// <summary>One tree a forest brush dab plants: where, which of the mix, and its heading.</summary>
    public readonly struct BrushTree
    {
        public readonly float X, Z;

        /// <summary>Index into the species mix the dab was given.</summary>
        public readonly int Species;

        /// <summary>Degrees clockwise from north, 0 to 360.</summary>
        public readonly float Yaw;

        /// <summary>Its size against the model's, <see cref="ForestBrush.MinSize"/> to <see cref="ForestBrush.MaxSize"/>, to a hundredth (issue #698).</summary>
        public readonly float Size;

        public BrushTree(float x, float z, int species, float yaw, float size = 1f)
        {
            X = x;
            Z = z;
            Species = species;
            Yaw = yaw;
            Size = size;
        }
    }

    /// <summary>
    /// The forest brush of the props tool (issue #698), Unity-free so it can be
    /// tested: where a dab of a given radius and density plants its trees, which
    /// species of the mix each one is, and which trees a thinning dab takes.
    /// Everything comes from a seeded stream, so the same seed gives the same
    /// wood on every machine; trunks keep a minimum distance from each other
    /// and from the trees already standing.
    /// </summary>
    public static class ForestBrush
    {
        public const float MinRadius = 10f, MaxRadius = 200f, DefaultRadius = 20f;

        /// <summary>How much smaller or larger than its model a painted tree may stand (issue #698): 15 % either way.</summary>
        public const float MinSize = 0.85f, MaxSize = 1.15f;

        /// <summary>A size kept to a hundredth, within <see cref="MinSize"/> and <see cref="MaxSize"/>; 1 for anything not a number.</summary>
        public static float SnapSize(float size)
        {
            if (float.IsNaN(size) || float.IsInfinity(size)) return 1f;
            float s = (float)Math.Round(size * 100.0) / 100f;
            return Math.Max(MinSize, Math.Min(MaxSize, s));
        }

        /// <summary>Trees per hectare: a sparse wood to a dense plantation.</summary>
        public const float MinDensity = 50f, MaxDensity = 800f, DefaultDensity = 300f;

        /// <summary>The steps of the density the brush offers, trees per hectare.</summary>
        public static readonly float[] Densities = { 50f, 100f, 200f, 300f, 400f, 600f, 800f };

        /// <summary>How close two trunks may stand at a density, metres: half the mean spacing, at least 1.5 m.</summary>
        public static float MinGap(float perHectare)
        {
            float d = Clamp(perHectare, MinDensity, MaxDensity);
            return Math.Max(1.5f, 0.5f * (float)Math.Sqrt(10000.0 / d));
        }

        /// <summary>How many trees a dab of this radius and density aims for, before trunks too close are left out.</summary>
        public static int Target(float radius, float perHectare)
        {
            double area = Math.PI * radius * radius;
            return (int)Math.Round(area / 10000.0 * Clamp(perHectare, MinDensity, MaxDensity));
        }

        /// <summary>The next density step up or down from <paramref name="perHectare"/>.</summary>
        public static float StepDensity(float perHectare, int direction)
        {
            int i = 0;
            while (i < Densities.Length - 1 && Densities[i] < perHectare - 0.5f) i++;
            i = Math.Max(0, Math.Min(Densities.Length - 1, i + Math.Sign(direction)));
            return Densities[i];
        }

        /// <summary>
        /// The trees of one dab centred on (<paramref name="cx"/>, <paramref name="cz"/>):
        /// about <see cref="Target"/> of them less the trunks already inside the disc (they
        /// count towards the density), uniformly over it, each at least
        /// <see cref="MinGap"/> from the others and from <paramref name="standing"/>
        /// (trunks already there, null for none), at most <paramref name="max"/>.
        /// Each one's species is drawn by the <paramref name="weights"/> of the mix
        /// (one per species, at least one), its heading at random, and its size
        /// within 15 % of its model's (<see cref="MinSize"/>, <see cref="MaxSize"/>).
        /// </summary>
        public static List<BrushTree> Scatter(float cx, float cz, float radius, float perHectare, IReadOnlyList<float> weights,
            ulong seed, IReadOnlyList<(float x, float z)> standing, int max)
        {
            var trees = new List<BrushTree>();
            if (weights == null || weights.Count == 0 || max <= 0) return trees;
            radius = Clamp(radius, MinRadius, MaxRadius);
            float gap = MinGap(perHectare);
            int target = Target(radius, perHectare);
            double total = 0;
            for (int i = 0; i < weights.Count; i++) total += Math.Max(0f, weights[i]);
            if (target <= 0 || total <= 0) return trees;

            // Trunks by grid cell of the gap's size: a new one looks only at the 3 × 3 cells around it.
            var cells = new Dictionary<long, List<(float x, float z)>>();
            if (standing != null)
            {
                float reach = radius + gap;
                foreach ((float x, float z) in standing)
                {
                    float d2 = (x - cx) * (x - cx) + (z - cz) * (z - cz);
                    if (d2 > reach * reach) continue;
                    Add(cells, gap, x, z);
                    if (d2 <= radius * radius) target--;
                }
            }

            target = Math.Min(max, target);
            if (target <= 0) return trees;

            var rng = new SplitMix(seed);
            int attempts = target * 30;
            for (int n = 0; n < attempts && trees.Count < target; n++)
            {
                double r = radius * Math.Sqrt(rng.Next01());
                double a = rng.Next01() * 2.0 * Math.PI;
                float x = cx + (float)(r * Math.Sin(a));
                float z = cz + (float)(r * Math.Cos(a));
                double pick = rng.Next01() * total;
                float yaw = (float)(rng.Next01() * 360.0);
                float size = SnapSize(MinSize + (float)(rng.Next01() * (MaxSize - MinSize)));
                if (TooClose(cells, gap, x, z)) continue;
                Add(cells, gap, x, z);
                trees.Add(new BrushTree(x, z, Species(weights, pick), yaw, size));
            }

            return trees;
        }

        /// <summary>
        /// Which of <paramref name="ids"/> (the trees under a thinning dab) are taken so
        /// that <paramref name="keep"/> stay: those with the lowest seeded draws, so the same
        /// seed takes the same trees on every machine, whatever order they are listed in.
        /// Returned in id order; none when no more than <paramref name="keep"/> stand.
        /// </summary>
        public static List<int> Thin(IReadOnlyList<int> ids, int keep, ulong seed)
        {
            var taken = new List<int>();
            if (ids == null || ids.Count <= Math.Max(0, keep)) return taken;
            var drawn = new List<(double draw, int id)>(ids.Count);
            foreach (int id in ids)
            {
                var rng = new SplitMix(seed ^ ((ulong)(uint)id * 0x9E3779B97F4A7C15UL));
                drawn.Add((rng.Next01(), id));
            }

            // Ties (never in practice) fall to the lower id, so the order is total.
            drawn.Sort((a, b) => a.draw != b.draw ? a.draw.CompareTo(b.draw) : a.id.CompareTo(b.id));
            int take = ids.Count - Math.Max(0, keep);
            for (int i = 0; i < take; i++) taken.Add(drawn[i].id);
            taken.Sort();
            return taken;
        }

        static int Species(IReadOnlyList<float> weights, double pick)
        {
            double sum = 0;
            int last = 0;
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] <= 0f) continue;
                last = i;
                sum += weights[i];
                if (pick < sum) return i;
            }

            return last;
        }

        static long CellOf(float gap, float x, float z)
        {
            long i = (long)Math.Floor(x / gap), j = (long)Math.Floor(z / gap);
            return (i << 32) ^ (j & 0xFFFFFFFFL);
        }

        static void Add(Dictionary<long, List<(float x, float z)>> cells, float gap, float x, float z)
        {
            long key = CellOf(gap, x, z);
            if (!cells.TryGetValue(key, out List<(float x, float z)> list)) cells[key] = list = new List<(float x, float z)>();
            list.Add((x, z));
        }

        static bool TooClose(Dictionary<long, List<(float x, float z)>> cells, float gap, float x, float z)
        {
            long ci = (long)Math.Floor(x / gap), cj = (long)Math.Floor(z / gap);
            for (long i = ci - 1; i <= ci + 1; i++)
            {
                for (long j = cj - 1; j <= cj + 1; j++)
                {
                    if (!cells.TryGetValue((i << 32) ^ (j & 0xFFFFFFFFL), out List<(float x, float z)> list)) continue;
                    foreach ((float px, float pz) in list)
                    {
                        if ((px - x) * (px - x) + (pz - z) * (pz - z) < gap * gap) return true;
                    }
                }
            }

            return false;
        }

        static float Clamp(float v, float min, float max) => float.IsNaN(v) ? min : Math.Max(min, Math.Min(max, v));

        /// <summary>A small seeded stream (SplitMix64): the same seed gives the same numbers everywhere.</summary>
        struct SplitMix
        {
            ulong m_State;

            public SplitMix(ulong seed) => m_State = seed;

            public double Next01()
            {
                m_State += 0x9E3779B97F4A7C15UL;
                ulong z = m_State;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return (z >> 11) * (1.0 / (1UL << 53));
            }
        }
    }
}
