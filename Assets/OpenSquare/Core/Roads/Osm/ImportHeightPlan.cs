using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// The heights a batch of imported railways and road bridges stand at (issues #1101, #1104,
    /// #1105, #1113), worked out for the batch as a whole before its pieces are built.
    ///
    /// The ground of a real map is a surface model (Copernicus GLO-30): it rises and falls a few
    /// metres over buildings, trees and the bridges themselves. A railway climbs about 1 m in 100,
    /// so a piece whose ends were set on that ground as it is could not join them: its profile kept
    /// to its grade and then jumped at one end, which the road editor measured as grades of 44 to
    /// 355 %, and refused the piece. Here a railway on the ground gets one smooth line instead:
    /// the closest, in the worst place, to the ground under it (the median of the ground around
    /// each point, so a lone roof or deck does not lift it), with no stretch steeper than its grade
    /// allows (<see cref="Rules.GradeShare"/> of it). Its ends are where the ground is then set, so
    /// the editor finds them there.
    ///
    /// A bridge or a street lifted over others (OSM's <c>layer</c>) is no longer set a fixed height
    /// over the ground at each of its own ends. It clears what it crosses on one even grade between
    /// its ends, and the joins along a long viaduct stand on the line between where it lands, not
    /// over the valley under them. A railway that has to climb to a bridge does it on the approach,
    /// at its own grade, as far back as it needs.
    ///
    /// Nodes already built (an earlier batch, a landmark's deck) keep their height. Free of Unity:
    /// the ground and the nodes come in as functions, and every machine works out the same heights.
    /// </summary>
    public sealed class ImportHeightPlan
    {
        /// <summary>What the plan reads from the map and the network.</summary>
        public sealed class Rules
        {
            /// <summary>The map's ground at (x, z), metres.</summary>
            public Func<double, double, double> Ground;

            /// <summary>The height of a node already built at (x, z), or null where there is none.</summary>
            public Func<double, double, double?> Existing;

            /// <summary>The steepest grade a piece may climb (0.0125 for 1.25 %).</summary>
            public Func<OsmStreetPiece, double> MaxGrade;

            /// <summary>How far over the ground a lifted piece stands per level where it crosses what is below, metres.</summary>
            public Func<OsmStreetPiece, double> LiftPerLevel;

            /// <summary>The share of a piece's grade limit the plan uses: the rest is room for its curve being longer than its line.</summary>
            public double GradeShare = 0.85;

            /// <summary>How far apart the plan samples the ground along a railway on the ground, metres.</summary>
            public double Spacing = 8.0;

            /// <summary>How far around a point of a railway the ground is read for its median, metres.</summary>
            public double GroundReach = 16.0;

            /// <summary>The least a planned end must differ from the ground for the ground to be set to it, metres.</summary>
            public double PadTolerance = 0.02;

            /// <summary>The most the ground is raised or lowered at an end, metres: beyond it the end is left on the ground as it is.</summary>
            public double MostPad = 8.0;

            /// <summary>How far above the lowest line the grade allows a target may be and still be taken for the ground, metres.</summary>
            public double AboveGround = 3.0;
        }

        /// <summary>The end of a railway piece on the ground, where the ground is set to the railway's height before the piece is built.</summary>
        public readonly struct Pad
        {
            public readonly double X, Z, Height, DirX, DirZ;

            public Pad(double x, double z, double height, double dirX, double dirZ)
            {
                X = x;
                Z = z;
                Height = height;
                DirX = dirX;
                DirZ = dirZ;
            }
        }

        sealed class Vertex
        {
            public double X, Z;

            /// <summary>The height it would best stand at (the ground), NaN for none (a join in mid-viaduct).</summary>
            public double Target = double.NaN;

            /// <summary>An existing node's height, NaN when it is free.</summary>
            public double Pinned = double.NaN;

            /// <summary>The least it may stand at (a lifted piece clearing what it crosses), NaN for no limit.</summary>
            public double Least = double.NaN;

            public double Height = double.NaN;
            public readonly List<(int To, double Cost)> Links = new List<(int, double)>();
        }

        readonly List<Vertex> m_Vertices = new List<Vertex>();
        readonly Dictionary<(long, long), int> m_ByPlace = new Dictionary<(long, long), int>();
        readonly List<Pad> m_Pads = new List<Pad>();
        Rules m_Rules;

        /// <summary>Where the ground is set before the batch is built: railway ends on the ground whose planned height is not the ground's.</summary>
        public IReadOnlyList<Pad> Pads => m_Pads;

        /// <summary>The vertices planned (for tests).</summary>
        public int Vertices => m_Vertices.Count;

        /// <summary>Whether a piece's height comes from the plan: a railway or a road bridge or lifted street, not sunk.</summary>
        public static bool Planned(OsmStreetPiece p)
        {
            if (p?.Profile == null || p.Tunnel) return false;
            if (p.StartLevel < 0 || p.EndLevel < 0 || p.EdgeStartLevel < 0 || p.EdgeEndLevel < 0) return false;
            if (p.Lifted && p.Profile.Level < 0) return false;
            return p.Profile.Rail != null || Structure(p);
        }

        /// <summary>Whether a piece is built at an even grade between its street's ends (a bridge, or lifted over the streets it crosses).</summary>
        static bool Structure(OsmStreetPiece p) => p.Bridge || p.Lifted;

        /// <summary>The planned height at (x, z) (a piece's end), false where the plan has none.</summary>
        public bool TryGet(double x, double z, out double height)
        {
            height = 0;
            if (!m_ByPlace.TryGetValue(Key(x, z), out int i)) return false;
            Vertex v = m_Vertices[i];
            if (double.IsNaN(v.Height)) return false;
            height = v.Height;
            return true;
        }

        /// <summary>Plans the heights of a batch's railways and road bridges.</summary>
        public static ImportHeightPlan Make(IReadOnlyList<OsmStreetPiece> pieces, Rules rules)
        {
            var plan = new ImportHeightPlan();
            if (pieces == null || rules?.Ground == null || rules.MaxGrade == null) return plan;
            plan.m_Rules = rules;
            plan.Build(pieces, rules);
            plan.Solve();
            plan.MakePads(pieces, rules);
            return plan;
        }

        // ---------------------------------------------------------------- the graph

        static (long, long) Key(double x, double z) => ((long)Math.Round(x * 8.0), (long)Math.Round(z * 8.0));

        int At(double x, double z, Rules rules)
        {
            (long, long) key = Key(x, z);
            if (m_ByPlace.TryGetValue(key, out int i)) return i;
            i = Add(x, z, rules, nodeThere: true);
            m_ByPlace[key] = i;
            return i;
        }

        /// <summary>A new vertex; one where a piece ends (<paramref name="nodeThere"/>) keeps the height of a node already built there.</summary>
        int Add(double x, double z, Rules rules, bool nodeThere)
        {
            var v = new Vertex { X = x, Z = z };
            double? existing = nodeThere ? rules.Existing?.Invoke(x, z) : null;
            if (existing.HasValue) v.Pinned = existing.Value;
            m_Vertices.Add(v);
            return m_Vertices.Count - 1;
        }

        void Link(int a, int b, double cost)
        {
            if (a == b) return;
            m_Vertices[a].Links.Add((b, cost));
            m_Vertices[b].Links.Add((a, cost));
        }

        void Build(IReadOnlyList<OsmStreetPiece> pieces, Rules rules)
        {
            // The ends of every piece not planned: a street on the ground lands a road bridge there.
            var landings = new HashSet<(long, long)>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (p?.Profile == null || Planned(p)) continue;
                landings.Add(Key(p.A.X, p.A.Y));
                landings.Add(Key(p.D.X, p.D.Y));
            }

            // Each bridge or lifted street once, end to end: its pieces lie on one even grade between its ends.
            var structures = new Dictionary<int, StructureEdge>();
            var order = new List<int>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (!Planned(p)) continue;
                double grade = Math.Max(1e-4, rules.MaxGrade(p) * rules.GradeShare);
                if (!Structure(p))
                {
                    AddRailOnGround(p, grade, rules);
                    continue;
                }

                if (!structures.TryGetValue(p.Edge, out StructureEdge edge))
                {
                    edge = new StructureEdge { Piece = p, Grade = grade };
                    structures[p.Edge] = edge;
                    order.Add(p.Edge);
                }

                edge.Grade = Math.Min(edge.Grade, grade);
                edge.Sample(p, rules);
            }

            // How many bridges and lifted streets meet at each end: where only one does, it lands there.
            var structureEnds = new Dictionary<(long, long), int>();
            foreach (int id in order)
            {
                OsmStreetPiece p = structures[id].Piece;
                foreach ((long, long) key in new[] { Key(p.EdgeStart.X, p.EdgeStart.Y), Key(p.EdgeEnd.X, p.EdgeEnd.Y) })
                {
                    structureEnds.TryGetValue(key, out int count);
                    structureEnds[key] = count + 1;
                }
            }

            foreach (int id in order)
            {
                StructureEdge edge = structures[id];
                OsmStreetPiece p = edge.Piece;
                int a = At(p.EdgeStart.X, p.EdgeStart.Y, rules), b = At(p.EdgeEnd.X, p.EdgeEnd.Y, rules);
                Link(a, b, edge.Grade * Math.Max(p.EdgeLength, 0.01));
                bool rail = p.Profile.Rail != null;
                // Where a bridge lands (on a street, or where no other bridge goes on), the ground: a railway's the median
                // around it, as its track on the ground has. A join in mid-viaduct has none: it stands on the line between landings.
                for (int side = 0; side < 2; side++)
                {
                    Vector2 end = side == 0 ? p.EdgeStart : p.EdgeEnd;
                    (long, long) key = Key(end.X, end.Y);
                    if (!landings.Contains(key) && structureEnds[key] > 1) continue;
                    SetTarget(side == 0 ? a : b, rail ? MedianGround(end.X, end.Y, rules) : rules.Ground(end.X, end.Y));
                }

                // A street lifted over others clears them on its even grade: its ends are raised together until it does.
                if (p.Lifted && (p.EdgeStartLevel > 0 || p.EdgeEndLevel > 0) && rules.LiftPerLevel != null)
                {
                    (double start, double end) = edge.Least(rules.LiftPerLevel(p));
                    SetLeast(a, start);
                    SetLeast(b, end);
                }
            }
        }

        void SetTarget(int i, double target)
        {
            Vertex v = m_Vertices[i];
            v.Target = double.IsNaN(v.Target) ? target : Math.Min(v.Target, target);
        }

        void SetLeast(int i, double least)
        {
            Vertex v = m_Vertices[i];
            v.Least = double.IsNaN(v.Least) ? least : Math.Max(v.Least, least);
        }

        /// <summary>A railway on the ground: its line, a vertex every <see cref="Rules.Spacing"/>, each wanting the median ground around it.</summary>
        void AddRailOnGround(OsmStreetPiece p, double grade, Rules rules)
        {
            List<Vector2> line = Line(p);
            int previous = At(line[0].X, line[0].Y, rules);
            SetTarget(previous, MedianGround(line[0].X, line[0].Y, rules));
            for (int i = 1; i < line.Count; i++)
            {
                Vector2 from = line[i - 1], to = line[i];
                double length = Vector2.Distance(from, to);
                int steps = Math.Max(1, (int)Math.Ceiling(length / rules.Spacing));
                for (int s = 1; s <= steps; s++)
                {
                    bool last = s == steps;
                    double t = s / (double)steps;
                    double x = from.X + (to.X - from.X) * t, z = from.Y + (to.Y - from.Y) * t;
                    // The line's own points join other pieces only at its ends; the samples between are the plan's.
                    int next = last && i == line.Count - 1 ? At(x, z, rules) : Add(x, z, rules, nodeThere: false);
                    SetTarget(next, MedianGround(x, z, rules));
                    Link(previous, next, grade * length / steps);
                    previous = next;
                }
            }
        }

        static List<Vector2> Line(OsmStreetPiece p)
        {
            var line = new List<Vector2>();
            if (p.Points != null && p.Points.Length >= 2) line.AddRange(p.Points);
            else
            {
                line.Add(p.A);
                line.Add(p.D);
            }

            // The piece's own ends, exactly: the editor joins pieces there.
            line[0] = p.A;
            line[line.Count - 1] = p.D;
            return line;
        }

        /// <summary>Directions around a point the ground is read in: the eight compass points.</summary>
        static readonly (double X, double Z)[] s_Around =
        {
            (1.0, 0.0), (0.7071067811865476, 0.7071067811865476), (0.0, 1.0), (-0.7071067811865476, 0.7071067811865476),
            (-1.0, 0.0), (-0.7071067811865476, -0.7071067811865476), (0.0, -1.0), (0.7071067811865476, -0.7071067811865476),
        };

        /// <summary>The median of the ground at a point and around it at half and all of <see cref="Rules.GroundReach"/>: a lone roof, tree or deck does not move it.</summary>
        public static double MedianGround(double x, double z, Rules rules)
        {
            var heights = new double[1 + 2 * s_Around.Length];
            int n = 0;
            heights[n++] = rules.Ground(x, z);
            foreach (double r in new[] { rules.GroundReach * 0.5, rules.GroundReach })
            {
                foreach ((double dx, double dz) in s_Around) heights[n++] = rules.Ground(x + dx * r, z + dz * r);
            }

            Array.Sort(heights);
            return heights[n / 2];
        }

        /// <summary>A bridge or lifted street, gathered from its pieces: its ground along it, as fractions of its length.</summary>
        sealed class StructureEdge
        {
            public OsmStreetPiece Piece;
            public double Grade;
            public readonly List<(double T, double Ground)> Ground = new List<(double, double)>();

            public void Sample(OsmStreetPiece p, Rules rules)
            {
                List<Vector2> line = Line(p);
                double along = p.StartAlong, length = Math.Max(p.EdgeLength, 0.01);
                Ground.Add((along / length, rules.Ground(line[0].X, line[0].Y)));
                for (int i = 1; i < line.Count; i++)
                {
                    double step = Vector2.Distance(line[i - 1], line[i]);
                    int steps = Math.Max(1, (int)Math.Ceiling(step / rules.Spacing));
                    for (int s = 1; s <= steps; s++)
                    {
                        double t = s / (double)steps;
                        double x = line[i - 1].X + (line[i].X - line[i - 1].X) * t, z = line[i - 1].Y + (line[i].Y - line[i - 1].Y) * t;
                        Ground.Add(((along + step * t) / length, rules.Ground(x, z)));
                    }

                    along += step;
                }
            }

            /// <summary>
            /// The least heights of its ends: each end's ground plus its level's lift (as it stood before),
            /// both raised by as much as the even grade between them falls short of the lift over the ground anywhere along it.
            /// </summary>
            public (double Start, double End) Least(double liftPerLevel)
            {
                double start = Ground.Count > 0 ? Ground[0].Ground : 0, end = start;
                double first = double.MaxValue, last = double.MinValue;
                foreach ((double t, double g) in Ground)
                {
                    if (t < first)
                    {
                        first = t;
                        start = g;
                    }

                    if (t > last)
                    {
                        last = t;
                        end = g;
                    }
                }

                // A road keeps the lift of its levels at its ends, as before. A railway clears one level: what it crosses
                // is in the street below, and OSM's layer 3 of a railway bridge is no 22 m climb at 1 in 100 (#1101).
                bool rail = Piece.Profile.Rail != null;
                int startLevels = rail ? Math.Min(1, Math.Max(0, Piece.EdgeStartLevel)) : Math.Max(0, Piece.EdgeStartLevel);
                int endLevels = rail ? Math.Min(1, Math.Max(0, Piece.EdgeEndLevel)) : Math.Max(0, Piece.EdgeEndLevel);
                double lift = liftPerLevel * (rail ? 1 : Math.Max(Math.Max(startLevels, endLevels), Piece.Profile.Level));
                double h1 = start + liftPerLevel * startLevels, h2 = end + liftPerLevel * endLevels;
                double raise = 0;
                foreach ((double t, double g) in Ground)
                {
                    double tt = Math.Max(0, Math.Min(1, t));
                    raise = Math.Max(raise, g + lift - (h1 + (h2 - h1) * tt));
                }

                return (h1 + raise, h2 + raise);
            }
        }

        // ---------------------------------------------------------------- the heights

        /// <summary>
        /// Every vertex's height: half way between the highest and lowest lines of the grade that
        /// keep within the targets (the line closest to them all in the worst place), kept between
        /// what the nodes already built allow, and raised to what the lifted pieces need.
        /// </summary>
        void Solve()
        {
            int n = m_Vertices.Count;
            if (n == 0) return;
            var targets = new double[n];
            var pinned = new double[n];
            var least = new double[n];
            for (int i = 0; i < n; i++)
            {
                Vertex v = m_Vertices[i];
                pinned[i] = v.Pinned;
                targets[i] = double.IsNaN(v.Pinned) ? v.Target : v.Pinned;
                least[i] = v.Least;
            }

            // What stands well above the lowest line the grade allows under the ground is not ground: a deck over
            // the line, a block of buildings wider than the median sees. Its targets are left out of the fit.
            double[] under = Spread(targets, highest: false);
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(pinned[i]) && !double.IsNaN(targets[i]) && targets[i] > under[i] + m_Rules.AboveGround) targets[i] = double.NaN;
            }

            double[] upper = Spread(targets, highest: true), lower = Spread(targets, highest: false);
            double[] floor = Spread(pinned, highest: true), ceiling = Spread(pinned, highest: false);
            double[] raised = Spread(least, highest: true);
            for (int i = 0; i < n; i++)
            {
                Vertex v = m_Vertices[i];
                if (!double.IsNaN(v.Pinned))
                {
                    v.Height = v.Pinned;
                    continue;
                }

                double h = double.IsNaN(upper[i]) ? double.NaN : (upper[i] + lower[i]) * 0.5;
                if (!double.IsNaN(floor[i]))
                {
                    h = floor[i] <= ceiling[i]
                        ? (double.IsNaN(h) ? (floor[i] + ceiling[i]) * 0.5 : Math.Max(floor[i], Math.Min(ceiling[i], h)))
                        : (floor[i] + ceiling[i]) * 0.5;
                }

                if (!double.IsNaN(raised[i])) h = double.IsNaN(h) ? raised[i] : Math.Max(h, raised[i]);
                v.Height = h;
            }
        }

        /// <summary>
        /// From each vertex with a value, the line falling (<paramref name="highest"/>) or rising away from it at the
        /// grade, and at each vertex the highest (or lowest) of those lines: a Dijkstra over the grade costs. NaN where none reaches.
        /// </summary>
        double[] Spread(double[] values, bool highest)
        {
            int n = m_Vertices.Count;
            var best = new double[n];
            var done = new bool[n];
            var heap = new Heap(highest);
            for (int i = 0; i < n; i++)
            {
                best[i] = values[i];
                if (!double.IsNaN(values[i])) heap.Push(values[i], i);
            }

            while (heap.Count > 0)
            {
                (double value, int i) = heap.Pop();
                if (done[i] || value != best[i]) continue;
                done[i] = true;
                foreach ((int to, double cost) in m_Vertices[i].Links)
                {
                    if (done[to]) continue;
                    double candidate = highest ? value - cost : value + cost;
                    if (double.IsNaN(best[to]) || (highest ? candidate > best[to] : candidate < best[to]))
                    {
                        best[to] = candidate;
                        heap.Push(candidate, to);
                    }
                }
            }

            return best;
        }

        /// <summary>A binary heap of (value, vertex), the highest (or lowest) value first, ties by vertex: the same order on every machine.</summary>
        sealed class Heap
        {
            readonly List<(double Value, int Index)> m_Items = new List<(double, int)>();
            readonly bool m_Highest;

            public Heap(bool highest) => m_Highest = highest;

            public int Count => m_Items.Count;

            bool Before((double Value, int Index) a, (double Value, int Index) b)
            {
                if (a.Value != b.Value) return m_Highest ? a.Value > b.Value : a.Value < b.Value;
                return a.Index < b.Index;
            }

            public void Push(double value, int index)
            {
                m_Items.Add((value, index));
                int i = m_Items.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (!Before(m_Items[i], m_Items[parent])) break;
                    (m_Items[i], m_Items[parent]) = (m_Items[parent], m_Items[i]);
                    i = parent;
                }
            }

            public (double Value, int Index) Pop()
            {
                (double Value, int Index) top = m_Items[0];
                int last = m_Items.Count - 1;
                m_Items[0] = m_Items[last];
                m_Items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1, r = l + 1, first = i;
                    if (l < m_Items.Count && Before(m_Items[l], m_Items[first])) first = l;
                    if (r < m_Items.Count && Before(m_Items[r], m_Items[first])) first = r;
                    if (first == i) break;
                    (m_Items[i], m_Items[first]) = (m_Items[first], m_Items[i]);
                    i = first;
                }

                return top;
            }
        }

        /// <summary>The ends of railway pieces on the ground whose planned height is not the ground's, once each, in the pieces' order.</summary>
        void MakePads(IReadOnlyList<OsmStreetPiece> pieces, Rules rules)
        {
            var seen = new HashSet<(long, long)>();
            foreach (OsmStreetPiece p in pieces)
            {
                if (!Planned(p) || Structure(p)) continue;
                List<Vector2> line = Line(p);
                AddPad(line[0], line[1], rules, seen);
                AddPad(line[line.Count - 1], line[line.Count - 2], rules, seen);
            }
        }

        void AddPad(Vector2 end, Vector2 inward, Rules rules, HashSet<(long, long)> seen)
        {
            (long, long) key = Key(end.X, end.Y);
            if (!seen.Add(key) || !m_ByPlace.TryGetValue(key, out int i)) return;
            Vertex v = m_Vertices[i];
            if (!double.IsNaN(v.Pinned) || double.IsNaN(v.Height)) return;
            double off = Math.Abs(v.Height - rules.Ground(end.X, end.Y));
            if (off <= rules.PadTolerance || off > rules.MostPad) return;
            Vector2 d = inward - end;
            float l = d.Length();
            d = l > 1e-6f ? d / l : Vector2.UnitX;
            m_Pads.Add(new Pad(end.X, end.Y, v.Height, d.X, d.Y));
        }
    }
}
