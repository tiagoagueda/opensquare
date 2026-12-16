using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Where the town is, for street lamps (issue #1146): the <see cref="CellMetres"/> cells that
    /// hold zoned land or a building. Coarse on purpose, as <see cref="StreetLightMap"/>: a road
    /// is "in town" where its cell, or one of the eight around it, is here. Plain C#; the order
    /// cells are added in changes nothing.
    /// </summary>
    public sealed class BuiltLand
    {
        /// <summary>Cell size, metres: the street light map's.</summary>
        public const float CellMetres = StreetLightMap.CellMetres;

        readonly HashSet<long> m_Cells = new HashSet<long>();

        /// <summary>How many cells hold zoned land or a building.</summary>
        public int Count => m_Cells.Count;

        /// <summary>Marks the cell at a point as built or zoned.</summary>
        public void AddPoint(float x, float z)
        {
            if (float.IsNaN(x) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(z)) return;
            m_Cells.Add(Key(Cell(x), Cell(z)));
        }

        /// <summary>Marks every cell an axis-aligned box touches (a building's footprint, bounded).</summary>
        public void AddArea(float minX, float minZ, float maxX, float maxZ)
        {
            if (float.IsNaN(minX) || float.IsNaN(minZ) || float.IsNaN(maxX) || float.IsNaN(maxZ)) return;
            int x0 = Cell(Math.Min(minX, maxX)), x1 = Cell(Math.Max(minX, maxX));
            int z0 = Cell(Math.Min(minZ, maxZ)), z1 = Cell(Math.Max(minZ, maxZ));
            // A box wider than a town is not a building: keep to its middle.
            if (x1 - x0 > 64 || z1 - z0 > 64)
            {
                AddPoint((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
                return;
            }

            for (int cz = z0; cz <= z1; cz++)
            {
                for (int cx = x0; cx <= x1; cx++) m_Cells.Add(Key(cx, cz));
            }
        }

        /// <summary>Whether the cell at a point holds zoned land or a building.</summary>
        public bool At(float x, float z) => m_Cells.Contains(Key(Cell(x), Cell(z)));

        /// <summary>Whether the cell at a point, or one of the eight around it, holds zoned land or a building.</summary>
        public bool Near(float x, float z)
        {
            if (m_Cells.Count == 0 || float.IsNaN(x) || float.IsNaN(z)) return false;
            int cx = Cell(x), cz = Cell(z);
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (m_Cells.Contains(Key(cx + dx, cz + dz))) return true;
                }
            }

            return false;
        }

        static int Cell(float v) => (int)Math.Floor(v / CellMetres);

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
    }

    /// <summary>
    /// Where an automatic road's lamps stand (issue #1146): the stretches of one road segment that
    /// are lit, as fractions of its curve from its start (0) to its end (1). A stretch is lit where
    /// the road passes built or zoned land (<see cref="BuiltLand.Near"/>), within the junction
    /// reach of an end that is a junction (three arms or more), or in a tunnel; dark across open
    /// country. Lit stretches shorter than <see cref="ShortestLitRun"/> inside the road are dropped
    /// and dark gaps shorter than <see cref="LongestDarkGap"/> filled, so a lone farm does not light a
    /// flicker of lamps. Plain C# and deterministic: the simulation (crime, walking at night, the
    /// lamps' power and upkeep) and the lamps drawn read the same answer.
    /// </summary>
    public static class LampCoverage
    {
        /// <summary>How far apart a road is sampled, metres: the street light map's.</summary>
        public const float SampleMetres = StreetLightMap.SampleMetres;

        /// <summary>A lit stretch inside a road shorter than this goes dark, metres.</summary>
        public const float ShortestLitRun = 40f;

        /// <summary>A dark gap between two lit stretches shorter than this is lit, metres.</summary>
        public const float LongestDarkGap = 60f;

        /// <summary>One lit stretch: from and to, fractions of the segment's curve (0 at its start, 1 at its end).</summary>
        public readonly struct LitSpan : IEquatable<LitSpan>
        {
            public readonly float From, To;

            public LitSpan(float from, float to)
            {
                From = from;
                To = to;
            }

            public bool Contains(float t) => t >= From && t <= To;

            public bool Equals(LitSpan other) => From == other.From && To == other.To;

            public override bool Equals(object obj) => obj is LitSpan other && Equals(other);

            public override int GetHashCode() => From.GetHashCode() * 397 ^ To.GetHashCode();

            public override string ToString() => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.###}-{1:0.###}", From, To);
        }

        /// <summary>No lit stretch at all.</summary>
        public static readonly LitSpan[] None = Array.Empty<LitSpan>();

        /// <summary>The whole road lit.</summary>
        public static readonly LitSpan[] Whole = { new LitSpan(0f, 1f) };

        /// <summary>
        /// The lit stretches of an automatic road <paramref name="length"/> metres long. <paramref name="at"/>
        /// gives the point (x, z) at a fraction of the curve; <paramref name="inTunnel"/> (null for none)
        /// whether the road is under the ground there; <paramref name="land"/> (null for none) the
        /// built and zoned cells; <paramref name="startJunction"/> and <paramref name="endJunction"/>
        /// whether its ends are junctions, lit for <paramref name="junctionReach"/> metres.
        /// </summary>
        public static LitSpan[] Lit(float length, Func<float, (float x, float z)> at, bool startJunction, bool endJunction,
            Func<float, bool> inTunnel, BuiltLand land, float junctionReach)
        {
            if (!(length > 0f) || at == null) return None;
            int n = Math.Max(1, (int)Math.Ceiling(length / SampleMetres));
            float each = length / n;
            var lit = new bool[n];
            var forced = new bool[n];
            for (int i = 0; i < n; i++)
            {
                float t = (i + 0.5f) / n;
                float along = t * length;
                bool junction = (startJunction && along <= junctionReach) || (endJunction && length - along <= junctionReach);
                bool tunnel = inTunnel != null && inTunnel(t);
                forced[i] = junction || tunnel;
                if (forced[i])
                {
                    lit[i] = true;
                    continue;
                }

                if (land != null && land.Count > 0)
                {
                    (float x, float z) p = at(t);
                    lit[i] = land.Near(p.x, p.z);
                }
            }

            Smooth(lit, forced, each);
            return Spans(lit);
        }

        /// <summary>
        /// The hysteresis on samples <paramref name="each"/> metres apart: dark gaps shorter than
        /// <see cref="LongestDarkGap"/> between lit road are lit, then lit stretches shorter than
        /// <see cref="ShortestLitRun"/> inside the road, with no junction or tunnel (<paramref name="forced"/>), go dark.
        /// </summary>
        internal static void Smooth(bool[] lit, bool[] forced, float each)
        {
            FillGaps(lit, each);
            DropShortRuns(lit, forced, each);
        }

        /// <summary>The lit stretches of lit samples, as fractions of the road.</summary>
        internal static LitSpan[] SpansOf(bool[] lit) => Spans(lit);

        /// <summary>Lights dark gaps shorter than <see cref="LongestDarkGap"/> that have lit road on both sides.</summary>
        static void FillGaps(bool[] lit, float each)
        {
            int n = lit.Length, i = 0;
            while (i < n)
            {
                if (lit[i])
                {
                    i++;
                    continue;
                }

                int j = i;
                while (j < n && !lit[j]) j++;
                bool inside = i > 0 && j < n;
                if (inside && (j - i) * each < LongestDarkGap)
                {
                    for (int k = i; k < j; k++) lit[k] = true;
                }

                i = j;
            }
        }

        /// <summary>
        /// Darkens lit stretches shorter than <see cref="ShortestLitRun"/> that touch neither end of the
        /// road (a stretch at an end may go on along the next road) and hold no junction or tunnel.
        /// </summary>
        static void DropShortRuns(bool[] lit, bool[] forced, float each)
        {
            int n = lit.Length, i = 0;
            while (i < n)
            {
                if (!lit[i])
                {
                    i++;
                    continue;
                }

                int j = i;
                bool keep = false;
                while (j < n && lit[j])
                {
                    keep |= forced[j];
                    j++;
                }

                bool inside = i > 0 && j < n;
                if (inside && !keep && (j - i) * each < ShortestLitRun)
                {
                    for (int k = i; k < j; k++) lit[k] = false;
                }

                i = j;
            }
        }

        static LitSpan[] Spans(bool[] lit)
        {
            int n = lit.Length;
            var spans = new List<LitSpan>();
            int i = 0;
            while (i < n)
            {
                if (!lit[i])
                {
                    i++;
                    continue;
                }

                int j = i;
                while (j < n && lit[j]) j++;
                spans.Add(new LitSpan(i == 0 ? 0f : (float)i / n, j == n ? 1f : (float)j / n));
                i = j;
            }

            if (spans.Count == 0) return None;
            if (spans.Count == 1 && spans[0].From == 0f && spans[0].To == 1f) return Whole;
            return spans.ToArray();
        }

        /// <summary>Whether a fraction of the curve is lit: inside one of <paramref name="spans"/>; everywhere when it is null.</summary>
        public static bool Covers(IReadOnlyList<LitSpan> spans, float t)
        {
            if (spans == null) return true;
            for (int i = 0; i < spans.Count; i++)
            {
                if (spans[i].Contains(t)) return true;
            }

            return false;
        }

        /// <summary>The lit share of the road, 0 to 1: the spans' total length; 1 when <paramref name="spans"/> is null.</summary>
        public static float LitShare(IReadOnlyList<LitSpan> spans)
        {
            if (spans == null) return 1f;
            double share = 0.0;
            for (int i = 0; i < spans.Count; i++) share += Math.Max(0f, spans[i].To - spans[i].From);
            return (float)Math.Min(1.0, share);
        }

        /// <summary>Whether two answers are the same stretches.</summary>
        public static bool Same(IReadOnlyList<LitSpan> a, IReadOnlyList<LitSpan> b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a[i].Equals(b[i])) return false;
            }

            return true;
        }
    }
}
