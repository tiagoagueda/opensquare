using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>The findings in one square of the map: what a screenshot looks at.</summary>
    public sealed class AuditCluster
    {
        /// <summary>The square's column and row in the grid of <see cref="IssueClusters.Rank"/>.</summary>
        public int Column, Row;

        /// <summary>The mean position of its findings.</summary>
        public float X, Z;

        public int Count;

        /// <summary>The sum of its findings' weights (<see cref="AuditTsv.Weight"/>): an error counts as sixteen notes.</summary>
        public long Score;

        public AuditSeverity Worst;

        /// <summary>How many findings of each kind (by the tally's kind id), the heaviest first.</summary>
        public readonly List<(int kind, int count, long weight)> Kinds = new List<(int kind, int count, long weight)>();

        /// <summary>The kind that weighs most in it.</summary>
        public int Dominant => Kinds.Count > 0 ? Kinds[0].kind : -1;

        /// <summary>"12 crossing-no-node, 3 lane-no-exit" with the tally's kind names.</summary>
        public string Describe(AuditTally tally) =>
            string.Join(", ", Kinds.Select(k => k.count.ToString(CultureInfo.InvariantCulture) + " " + tally.KindName(k.kind)));
    }

    /// <summary>
    /// Groups the audit's findings by squares of the map and ranks the squares
    /// by severity times count, for the screenshots of the worst places (issue #1098).
    /// </summary>
    public static class IssueClusters
    {
        struct Accumulator
        {
            public int Count;
            public long Score;
            public double SumX, SumZ;
            public AuditSeverity Worst;
        }

        /// <summary>
        /// The <paramref name="top"/> heaviest squares of <paramref name="cellSize"/>
        /// metres, heaviest first (ties: more findings, then the square further
        /// south-west), each with its findings by kind. Findings at no finite place are left out.
        /// </summary>
        public static List<AuditCluster> Rank(IReadOnlyList<AuditPoint> points, float cellSize, int top)
        {
            var cells = new Dictionary<long, Accumulator>();
            foreach (AuditPoint p in points)
            {
                if (!AuditGeometry.IsFinite(p.X) || !AuditGeometry.IsFinite(p.Z)) continue;
                long key = Key(p.X, p.Z, cellSize);
                cells.TryGetValue(key, out Accumulator a);
                a.Count++;
                a.Score += AuditTsv.Weight(p.Severity);
                a.SumX += p.X;
                a.SumZ += p.Z;
                if (p.Severity > a.Worst) a.Worst = p.Severity;
                cells[key] = a;
            }

            List<KeyValuePair<long, Accumulator>> ranked = cells.ToList();
            ranked.Sort((x, y) =>
            {
                int c = y.Value.Score.CompareTo(x.Value.Score);
                if (c != 0) return c;
                c = y.Value.Count.CompareTo(x.Value.Count);
                return c != 0 ? c : x.Key.CompareTo(y.Key);
            });

            var result = new List<AuditCluster>();
            var chosen = new Dictionary<long, AuditCluster>();
            for (int i = 0; i < ranked.Count && result.Count < top; i++)
            {
                Accumulator a = ranked[i].Value;
                Unkey(ranked[i].Key, out int column, out int row);
                var cluster = new AuditCluster
                {
                    Column = column,
                    Row = row,
                    X = (float)(a.SumX / a.Count),
                    Z = (float)(a.SumZ / a.Count),
                    Count = a.Count,
                    Score = a.Score,
                    Worst = a.Worst,
                };
                result.Add(cluster);
                chosen.Add(ranked[i].Key, cluster);
            }

            // A second pass for the kinds, only for the squares chosen.
            var kinds = new Dictionary<long, Dictionary<int, (int count, long weight)>>();
            foreach (AuditPoint p in points)
            {
                if (!AuditGeometry.IsFinite(p.X) || !AuditGeometry.IsFinite(p.Z)) continue;
                long key = Key(p.X, p.Z, cellSize);
                if (!chosen.ContainsKey(key)) continue;
                if (!kinds.TryGetValue(key, out Dictionary<int, (int count, long weight)> byKind))
                {
                    kinds[key] = byKind = new Dictionary<int, (int count, long weight)>();
                }

                byKind.TryGetValue(p.Kind, out (int count, long weight) k);
                byKind[p.Kind] = (k.count + 1, k.weight + AuditTsv.Weight(p.Severity));
            }

            foreach (KeyValuePair<long, AuditCluster> c in chosen)
            {
                foreach (KeyValuePair<int, (int count, long weight)> k in kinds[c.Key])
                {
                    c.Value.Kinds.Add((k.Key, k.Value.count, k.Value.weight));
                }

                c.Value.Kinds.Sort((x, y) => y.weight != x.weight ? y.weight.CompareTo(x.weight) : x.kind.CompareTo(y.kind));
            }

            return result;
        }

        static long Key(float x, float z, float cellSize)
        {
            long column = (long)Math.Floor(x / cellSize), row = (long)Math.Floor(z / cellSize);
            return (row << 32) ^ (column & 0xffffffffL);
        }

        static void Unkey(long key, out int column, out int row)
        {
            column = unchecked((int)(key & 0xffffffffL));
            row = (int)(key >> 32);
        }

        /// <summary>
        /// The middles of a <paramref name="perSide"/> by <paramref name="perSide"/>
        /// grid of squares over a rectangle, row by row from the south-west: where
        /// the overview pictures look.
        /// </summary>
        public static List<(float x, float z)> Overview(float minX, float minZ, float maxX, float maxZ, int perSide)
        {
            var points = new List<(float x, float z)>();
            if (perSide < 1) return points;
            float w = (maxX - minX) / perSide, l = (maxZ - minZ) / perSide;
            for (int row = 0; row < perSide; row++)
            {
                for (int column = 0; column < perSide; column++)
                {
                    points.Add((minX + (column + 0.5f) * w, minZ + (row + 0.5f) * l));
                }
            }

            return points;
        }
    }
}
