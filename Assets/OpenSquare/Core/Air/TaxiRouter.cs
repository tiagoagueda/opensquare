using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>A departure's way on the ground over the taxiway network (issue #1427), one path a phase, each starting where the one before ends.</summary>
    public sealed class DepartureTaxi
    {
        public FlightPath Pushback, TaxiOut, LineUp, TakeOffRoll;
    }

    /// <summary>
    /// A landed plane's way over the taxiway network (issue #1427): its landing
    /// run to where it turns off, and from there to its stand.
    /// </summary>
    public sealed class ArrivalTaxi
    {
        public FlightPath Landing, TaxiIn;

        /// <summary>Whether it leaves by a rapid exit: ahead and at no more than <see cref="AerodromeCode.RapidExitMaxDeg"/> to the runway.</summary>
        public bool Rapid;

        /// <summary>Whether no exit suits it ahead of where it can have braked: it turns round on the runway and taxies back to one.</summary>
        public bool Backtracks;

        /// <summary>The speed it turns off the runway at, m/s.</summary>
        public double ExitSpeed;

        /// <summary>How far from the landing threshold its exit leaves the centre line, metres.</summary>
        public double ExitAlong;

        /// <summary>Along <see cref="TaxiIn"/>, metres: where its tail is past the runway-holding position, the place to wait for the way to its stand.</summary>
        public double PastHolding;

        /// <summary>The network edges of its exit, from the runway to the first junction (by <see cref="TaxiRouter"/> edge).</summary>
        public readonly HashSet<int> ExitEdges = new HashSet<int>();
    }

    /// <summary>
    /// Each plane's own way over the drawn taxiways of an airport of parts
    /// (issue #1427; docs/AVIATION.md "Taxi routes"), from the
    /// <see cref="TaxiNetwork"/>. A departure goes from its stand to the runway
    /// end in use: onto the runway at the taxiway nearest that end (one farther
    /// in only when none is near: it then taxies back along the runway and
    /// turns), holding at the runway-holding position. A landed plane leaves at
    /// the exit that suits its speed: of those ahead that it can brake for, at
    /// <see cref="RapidExitSpeed"/> at a rapid exit and at taxiing speed at the
    /// others, the one that brings it to its stand soonest, time on the runway
    /// counted double. Ways are the shortest, but keep off other runways where
    /// they can (<see cref="CrossingCostM"/>), and where two taxiways run side
    /// by side departures use the one nearer the runway and arrivals the one
    /// nearer the stands, so the two streams seldom meet head on.
    /// <para>
    /// A pure function of the airport, so nothing of it is saved and every
    /// machine agrees; ways are worked out when first asked for and kept. Ties
    /// go to the lower node. Plain C#.
    /// </para>
    /// </summary>
    public sealed class TaxiRouter
    {
        /// <summary>Taking a way across a runway costs as much as this many metres more.</summary>
        public const double CrossingCostM = 400;

        /// <summary>The wrong one of two taxiways side by side costs this many times its length.</summary>
        public const double WrongSideFactor = 2;

        /// <summary>A departure joining the runway within this of its end rolls from there; from farther in it first taxies back, metres.</summary>
        public const double JoinNearEndM = 130;

        /// <summary>A metre taxied back along the runway costs as much as this many on a taxiway.</summary>
        public const double BacktrackFactor = 5;

        /// <summary>The departures for one runway end go the last this many metres together, where the taxiways allow it, to wait in line there; a metre less is worth this many of taxiing.</summary>
        public const double LineM = 400, LineWorth = 2;

        /// <summary>Speed a landing plane rolls on at, once braked, until it brakes for its exit, m/s (70 knots).</summary>
        public const double RollOutSpeed = 36;

        /// <summary>Slowing down on the exit, m/s².</summary>
        public const double ExitDecel = 1.5;

        /// <summary>An exit that turns back sharper than this from the landing direction (a rapid exit of the other direction) is taken only when nothing else is near, degrees.</summary>
        const double SharpTurnDeg = 120;

        const double SharpTurnS = 120, TurnRoundS = 25;

        /// <summary>Added to a way back along the runway: only taken when no exit lies ahead, seconds.</summary>
        const double BackS = 1e5;

        /// <summary>Two taxiways this far apart at most are side by side, metres, and within this angle.</summary>
        const double SideBySideM = 200, SideBySideDeg = 15;

        /// <summary>Speed a rapid exit is built for, m/s: 93 km/h on a code 3 or 4 runway, 65 km/h on a shorter one (Annex 14 §3.9.17).</summary>
        public static double RapidExitSpeed(double runwayLengthM) => (AerodromeCode.NumberOfLength((float)runwayLengthM) >= 3 ? 93 : 65) / 3.6;

        struct Edge
        {
            public int A, B;
            public double Length;

            /// <summary>What a metre costs a departure and an arrival.</summary>
            public double Out, In;
        }

        struct Join
        {
            public int Node;

            /// <summary>From the runway's end A, metres.</summary>
            public double Along;
        }

        /// <summary>The cheapest ways from one stand's taxiway to every node.</summary>
        sealed class Tree
        {
            public int Edge;
            public double[] Cost;
            public int[] Prev;
        }

        readonly Airfield m_Field;
        readonly List<double> m_X = new List<double>(), m_Z = new List<double>();
        readonly List<Edge> m_Edges = new List<Edge>();
        readonly List<List<int>> m_At = new List<List<int>>();
        readonly List<bool> m_OnRunway = new List<bool>();
        readonly List<Join>[] m_Joins;
        readonly double m_Y;
        readonly int[] m_Entry;
        readonly List<int>[] m_Stretch;
        int[] m_Part;

        readonly Dictionary<(int stand, int part, bool inbound), Tree> m_Trees = new Dictionary<(int, int, bool), Tree>();
        readonly Dictionary<(int runway, bool fromA, int stand, AircraftType type), DepartureTaxi> m_Out = new Dictionary<(int, bool, int, AircraftType), DepartureTaxi>();
        readonly Dictionary<(int runway, bool fromA, int stand, AircraftType type), ArrivalTaxi> m_In = new Dictionary<(int, bool, int, AircraftType), ArrivalTaxi>();

        /// <summary>The router of an airport of parts; null for one without a network, a taxiway, a runway or a stand (its planes keep to <see cref="Airfield.Taxiway"/>).</summary>
        public static TaxiRouter For(Airfield f)
        {
            if (f?.Network == null || f.Runways.Count == 0 || f.Stands.Count == 0) return null;
            for (int e = 0; e < f.Network.EdgeCount; e++)
            {
                f.Network.EdgeAt(e, out int _, out int _, out int runway);
                if (runway < 0) return new TaxiRouter(f);
            }

            return null;
        }

        TaxiRouter(Airfield f)
        {
            m_Field = f;
            m_Y = f.Runways[0].Elevation;
            TaxiNetwork net = f.Network;
            foreach ((float x, float z) p in net.Nodes) AddNode(p.x, p.z, false);
            var onRunway = new SortedSet<int>[f.Runways.Count];
            for (int r = 0; r < onRunway.Length; r++) onRunway[r] = new SortedSet<int>();
            for (int e = 0; e < net.EdgeCount; e++)
            {
                net.EdgeAt(e, out int a, out int b, out int runway);
                if (runway < 0)
                {
                    AddEdge(a, b);
                    continue;
                }

                m_OnRunway[a] = m_OnRunway[b] = true;
                if (runway >= onRunway.Length) continue;
                onRunway[runway].Add(a);
                onRunway[runway].Add(b);
            }

            m_Joins = new List<Join>[f.Runways.Count];
            for (int r = 0; r < m_Joins.Length; r++)
            {
                m_Joins[r] = new List<Join>();
                // One whose taxiway merely has a corner on the centre line joins it too.
                for (int n = 0; n < net.Nodes.Count; n++)
                {
                    if (m_At[n].Count == 0 || FromRunway(r, NodePoint(n)) > 1.5) continue;
                    m_OnRunway[n] = true;
                    onRunway[r].Add(n);
                }

                foreach (int n in onRunway[r])
                {
                    if (m_At[n].Count > 0) m_Joins[r].Add(new Join { Node = n, Along = AlongOf(r, n) });
                }
            }

            int taxiNodes = m_X.Count;
            for (int r = 0; r < m_Joins.Length; r++)
            {
                if (m_Joins[r].Count == 0) JoinAcross(r, taxiNodes);
            }

            FindParts();
            SideBySide();
            m_Entry = new int[f.Runways.Count * 2];
            m_Stretch = new List<int>[f.Runways.Count * 2];
            for (int i = 0; i < m_Entry.Length; i++) m_Entry[i] = -1;
        }

        int AddNode(double x, double z, bool onRunway)
        {
            m_X.Add(x);
            m_Z.Add(z);
            m_At.Add(new List<int>());
            m_OnRunway.Add(onRunway);
            return m_X.Count - 1;
        }

        void AddEdge(int a, int b)
        {
            double dx = m_X[b] - m_X[a], dz = m_Z[b] - m_Z[a];
            m_Edges.Add(new Edge { A = a, B = b, Length = Math.Sqrt(dx * dx + dz * dz), Out = 1, In = 1 });
            m_At[a].Add(m_Edges.Count - 1);
            m_At[b].Add(m_Edges.Count - 1);
        }

        double AlongOf(int r, int node)
        {
            Runway rw = m_Field.Runways[r];
            rw.Direction(true, out double ux, out double uz);
            return Math.Max(0, Math.Min(rw.Length, (m_X[node] - rw.X0) * ux + (m_Z[node] - rw.Z0) * uz));
        }

        /// <summary>A runway no taxiway reaches: straight over the ground from near each end to the nearest corner of the network, until one is drawn.</summary>
        void JoinAcross(int r, int taxiNodes)
        {
            Runway rw = m_Field.Runways[r];
            foreach (bool fromA in new[] { true, false })
            {
                rw.Direction(fromA, out double ux, out double uz);
                FlightPoint p = rw.Start(fromA).Moved(ux, uz, Math.Min(FlightPlans.LineUpM, rw.Length * 0.25));
                int best = -1;
                double bestD = double.PositiveInfinity;
                for (int pass = 0; pass < 2 && best < 0; pass++)
                {
                    for (int n = 0; n < taxiNodes; n++)
                    {
                        if (m_At[n].Count == 0 || (pass == 0 && m_OnRunway[n])) continue;
                        double dx = m_X[n] - p.X, dz = m_Z[n] - p.Z, d = Math.Sqrt(dx * dx + dz * dz);
                        if (d < bestD - 1e-6)
                        {
                            bestD = d;
                            best = n;
                        }
                    }
                }

                if (best < 0) continue;
                int node = AddNode(p.X, p.Z, true);
                AddEdge(node, best);
                m_Joins[r].Add(new Join { Node = node, Along = AlongOf(r, node) });
            }
        }

        /// <summary>Numbers the parts of the network that hang together over taxiways (<see cref="m_Part"/>, by node; -1 for a node without one).</summary>
        void FindParts()
        {
            m_Part = new int[m_X.Count];
            for (int i = 0; i < m_Part.Length; i++) m_Part[i] = -1;
            var stack = new Stack<int>();
            int parts = 0;
            for (int i = 0; i < m_Part.Length; i++)
            {
                if (m_Part[i] >= 0 || m_At[i].Count == 0) continue;
                stack.Push(i);
                m_Part[i] = parts;
                while (stack.Count > 0)
                {
                    int n = stack.Pop();
                    foreach (int e in m_At[n])
                    {
                        int o = m_Edges[e].A == n ? m_Edges[e].B : m_Edges[e].A;
                        if (m_Part[o] >= 0) continue;
                        m_Part[o] = parts;
                        stack.Push(o);
                    }
                }

                parts++;
            }
        }

        /// <summary>Marks the taxiways that run side by side along a runway: the one nearer it is the departures', the other the arrivals'.</summary>
        void SideBySide()
        {
            int n = m_Edges.Count;
            var runway = new int[n];
            var across = new double[n];
            for (int e = 0; e < n; e++)
            {
                runway[e] = -1;
                Edge edge = m_Edges[e];
                if (edge.Length < 50) continue;
                var mid = new FlightPoint((m_X[edge.A] + m_X[edge.B]) * 0.5, 0, (m_Z[edge.A] + m_Z[edge.B]) * 0.5);
                double best = double.PositiveInfinity;
                int nearest = -1;
                for (int r = 0; r < m_Field.Runways.Count; r++)
                {
                    double d = FromRunway(r, mid);
                    if (d < best - 1e-6)
                    {
                        best = d;
                        nearest = r;
                    }
                }

                if (nearest < 0) continue;
                Runway rw = m_Field.Runways[nearest];
                rw.Direction(true, out double ux, out double uz);
                double cos = Math.Abs((m_X[edge.B] - m_X[edge.A]) * ux + (m_Z[edge.B] - m_Z[edge.A]) * uz) / edge.Length;
                if (cos < Math.Cos(SideBySideDeg * Math.PI / 180)) continue;
                runway[e] = nearest;
                across[e] = (mid.X - rw.X0) * -uz + (mid.Z - rw.Z0) * ux;
            }

            for (int e = 0; e < n; e++)
            {
                if (runway[e] < 0) continue;
                for (int o = 0; o < n; o++)
                {
                    if (o == e || runway[o] != runway[e] || Math.Sign(across[o]) != Math.Sign(across[e])) continue;
                    double farther = Math.Abs(across[o]) - Math.Abs(across[e]);
                    if (farther < 20 || farther > SideBySideM) continue;
                    // The middle of the nearer one lies beside the farther one, or the other way round.
                    if (!Beside(e, o) && !Beside(o, e)) continue;
                    Edge near = m_Edges[e], far = m_Edges[o];
                    near.In = WrongSideFactor;
                    far.Out = WrongSideFactor;
                    m_Edges[e] = near;
                    m_Edges[o] = far;
                }
            }
        }

        /// <summary>Whether the middle of edge <paramref name="e"/> is abreast of edge <paramref name="o"/>.</summary>
        bool Beside(int e, int o)
        {
            Edge a = m_Edges[e], b = m_Edges[o];
            double mx = (m_X[a.A] + m_X[a.B]) * 0.5, mz = (m_Z[a.A] + m_Z[a.B]) * 0.5;
            double dx = m_X[b.B] - m_X[b.A], dz = m_Z[b.B] - m_Z[b.A];
            double t = ((mx - m_X[b.A]) * dx + (mz - m_Z[b.A]) * dz) / Math.Max(1e-9, b.Length * b.Length);
            return t >= 0 && t <= 1;
        }

        // ---------------------------------------------------------------- the edges, for the taxi blocks

        /// <summary>How many taxiway edges there are, and where one runs.</summary>
        public int EdgeCount => m_Edges.Count;

        public void EdgeAt(int e, out double ax, out double az, out double bx, out double bz)
        {
            Edge edge = m_Edges[e];
            ax = m_X[edge.A];
            az = m_Z[edge.A];
            bx = m_X[edge.B];
            bz = m_Z[edge.B];
        }

        /// <summary>The taxiway point nearest a point on the ground.</summary>
        public FlightPoint NearestTaxiway(FlightPoint p)
        {
            FlightPoint best = p;
            double bestD = double.PositiveInfinity;
            for (int e = 0; e < m_Edges.Count; e++)
            {
                FlightPoint at = OnEdge(e, p, out double _);
                double d = at.GroundDistanceTo(p);
                if (d < bestD - 1e-6)
                {
                    bestD = d;
                    best = at;
                }
            }

            return best;
        }

        FlightPoint NodePoint(int n) => new FlightPoint(m_X[n], m_Y, m_Z[n]);

        FlightPoint OnEdge(int e, FlightPoint p, out double t)
        {
            Edge edge = m_Edges[e];
            double dx = m_X[edge.B] - m_X[edge.A], dz = m_Z[edge.B] - m_Z[edge.A], l2 = dx * dx + dz * dz;
            t = l2 > 1e-12 ? Math.Max(0, Math.Min(1, ((p.X - m_X[edge.A]) * dx + (p.Z - m_Z[edge.A]) * dz) / l2)) : 0;
            return new FlightPoint(m_X[edge.A] + dx * t, m_Y, m_Z[edge.A] + dz * t);
        }

        /// <summary>From a runway's centre line to a point on the ground, metres.</summary>
        public double FromRunway(int r, FlightPoint p)
        {
            Runway rw = m_Field.Runways[r];
            double dx = rw.X1 - rw.X0, dz = rw.Z1 - rw.Z0, l2 = dx * dx + dz * dz;
            double t = l2 > 1e-12 ? Math.Max(0, Math.Min(1, ((p.X - rw.X0) * dx + (p.Z - rw.Z0) * dz) / l2)) : 0;
            double cx = rw.X0 + dx * t - p.X, cz = rw.Z0 + dz * t - p.Z;
            return Math.Sqrt(cx * cx + cz * cz);
        }

        /// <summary>How far from a runway's centre line planes hold, metres.</summary>
        public double HoldingOf(int r) => r < m_Field.HoldingM.Count && m_Field.HoldingM[r] > 0
            ? m_Field.HoldingM[r]
            : m_Field.Runways[r].Width * 0.5 + FlightPlans.HoldingOffsetM;

        // ---------------------------------------------------------------- the shortest ways

        /// <summary>The cheapest ways from a stand over the part <paramref name="part"/> of the network to its nodes: from the taxiway nearest behind it (clear of the runways where one is).</summary>
        Tree TreeOf(int stand, int part, bool inbound)
        {
            if (m_Trees.TryGetValue((stand, part, inbound), out Tree tree)) return tree;
            Stand s = m_Field.Stands[stand];
            FlightPoint behind = s.Point.Moved(Math.Sin(s.Yaw), Math.Cos(s.Yaw), -50);
            tree = new Tree { Edge = -1 };
            double t0 = 0;
            for (int pass = 0; pass < 2 && tree.Edge < 0; pass++)
            {
                double best = double.PositiveInfinity;
                for (int e = 0; e < m_Edges.Count; e++)
                {
                    if (m_Part[m_Edges[e].A] != part) continue;
                    FlightPoint at = OnEdge(e, behind, out double t);
                    if (pass == 0 && !ClearOfRunways(at)) continue;
                    double d = at.GroundDistanceTo(behind);
                    if (d < best - 1e-6)
                    {
                        best = d;
                        tree.Edge = e;
                        t0 = t;
                    }
                }
            }

            Tree made = NewTree();
            made.Edge = tree.Edge;
            tree = made;
            Edge first = m_Edges[tree.Edge];
            double factor = inbound ? first.In : first.Out;
            tree.Cost[first.A] = first.Length * t0 * factor;
            tree.Cost[first.B] = first.Length * (1 - t0) * factor;
            Spread(tree, inbound);
            m_Trees[(stand, part, inbound)] = tree;
            return tree;
        }

        Tree NewTree()
        {
            var tree = new Tree { Edge = -1, Cost = new double[m_X.Count], Prev = new int[m_X.Count] };
            for (int i = 0; i < tree.Cost.Length; i++)
            {
                tree.Cost[i] = double.PositiveInfinity;
                tree.Prev[i] = -1;
            }

            return tree;
        }

        /// <summary>From the nodes that have a cost to all others, the cheapest way first.</summary>
        void Spread(Tree tree, bool inbound)
        {
            int n = m_X.Count;
            var done = new bool[n];
            for (int round = 0; round < n; round++)
            {
                int u = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!done[i] && !double.IsInfinity(tree.Cost[i]) && (u < 0 || tree.Cost[i] < tree.Cost[u])) u = i;
                }

                if (u < 0) break;
                done[u] = true;
                foreach (int e in m_At[u])
                {
                    Edge edge = m_Edges[e];
                    int v = edge.A == u ? edge.B : edge.A;
                    double c = tree.Cost[u] + edge.Length * (inbound ? edge.In : edge.Out) + (m_OnRunway[u] ? CrossingCostM : 0);
                    if (c < tree.Cost[v] - 1e-9)
                    {
                        tree.Cost[v] = c;
                        tree.Prev[v] = u;
                    }
                }
            }
        }

        bool ClearOfRunways(FlightPoint p)
        {
            for (int r = 0; r < m_Field.Runways.Count; r++)
            {
                if (FromRunway(r, p) < HoldingOf(r)) return false;
            }

            return true;
        }

        /// <summary>The nodes from a stand's taxiway to <paramref name="node"/>, in that order.</summary>
        static List<int> NodesTo(Tree tree, int node)
        {
            var nodes = new List<int>();
            for (int n = node; n >= 0; n = tree.Prev[n]) nodes.Add(n);
            nodes.Reverse();
            return nodes;
        }

        // ---------------------------------------------------------------- departures

        /// <summary>The place in <see cref="m_Joins"/> where departures from one end of a runway join it: the same for every stand, so they queue in one line.</summary>
        int EntryOf(int r, bool fromA)
        {
            int key = r * 2 + (fromA ? 0 : 1);
            if (m_Entry[key] >= 0) return m_Entry[key];
            int best = 0;
            double bestCost = double.PositiveInfinity;
            for (int j = 0; j < m_Joins[r].Count; j++)
            {
                Join join = m_Joins[r][j];
                double s = fromA ? join.Along : m_Field.Runways[r].Length - join.Along;
                double cost = s > JoinNearEndM ? s * BacktrackFactor : 0;
                for (int k = 0; k < m_Field.Stands.Count; k++) cost += TreeOf(k, m_Part[join.Node], false).Cost[join.Node] / m_Field.Stands.Count;
                if (cost < bestCost - 1e-6)
                {
                    bestCost = cost;
                    best = j;
                }
            }

            return m_Entry[key] = best;
        }

        /// <summary>
        /// The last stretch every departure for one end of a runway goes, from
        /// the node where their ways meet to where they join the runway (its last
        /// node), so that they have room to wait in line on it
        /// (<see cref="LineM"/>): where their shortest ways only meet nearer the
        /// runway, those of some stands go round to it when that costs less than
        /// the line is worth. No stand's way goes along it twice.
        /// </summary>
        List<int> StretchOf(int r, bool fromA)
        {
            int key = r * 2 + (fromA ? 0 : 1);
            if (m_Stretch[key] != null) return m_Stretch[key];
            int entry = m_Joins[r][EntryOf(r, fromA)].Node, stands = m_Field.Stands.Count, part = m_Part[entry];
            Tree back = NewTree();
            back.Cost[entry] = 0;
            Spread(back, false);
            var candidates = new SortedSet<int> { entry };
            for (int k = 0; k < stands; k++) candidates.UnionWith(NodesTo(TreeOf(k, part, false), entry));
            List<int> best = null;
            double bestCost = double.PositiveInfinity;
            foreach (int m in candidates)
            {
                // From m on to the runway, as far as the tree from there comes back.
                List<int> stretch = NodesTo(back, m);
                stretch.Reverse();
                double metres = 0;
                for (int i = 0; i + 1 < stretch.Count; i++) metres += m_Edges[EdgeBetween(stretch[i], stretch[i + 1])].Length;
                double cost = back.Cost[m] + Math.Max(0, LineM - metres) * LineWorth;
                bool fits = true;
                for (int k = 0; k < stands && fits; k++)
                {
                    Tree tree = TreeOf(k, part, false);
                    cost += tree.Cost[m] / stands;
                    if (m == entry) continue;
                    Edge first = m_Edges[tree.Edge];
                    fits = !(stretch.Contains(first.A) && stretch.Contains(first.B));
                    foreach (int n in NodesTo(tree, m)) fits &= n == m || !stretch.Contains(n);
                }

                if (!fits || cost >= bestCost - 1e-6) continue;
                bestCost = cost;
                best = stretch;
            }

            return m_Stretch[key] = best ?? new List<int> { entry };
        }

        /// <summary>A departure's way from stand <paramref name="stand"/> (its place) to its take-off; null for a stand or runway the airport has not.</summary>
        public DepartureTaxi Departure(int r, bool fromA, AircraftType type, int stand)
        {
            if (type == null || stand < 0 || stand >= m_Field.Stands.Count || r < 0 || r >= m_Joins.Length || m_Joins[r].Count == 0) return null;
            if (m_Out.TryGetValue((r, fromA, stand, type), out DepartureTaxi way)) return way;
            Runway rw = m_Field.Runways[r];
            Join join = m_Joins[r][EntryOf(r, fromA)];
            Tree tree = TreeOf(stand, m_Part[join.Node], false);
            List<int> stretch = StretchOf(r, fromA), nodes = NodesTo(tree, stretch[0]);
            for (int i = 1; i < stretch.Count; i++) nodes.Add(stretch[i]);

            // Off the stand tail first, the tail swung away from the way it will taxi.
            Stand s = m_Field.Stands[stand];
            double fx = Math.Sin(s.Yaw), fz = Math.Cos(s.Yaw);
            FlightPoint at = s.ParkedAt(type), back = at.Moved(fx, fz, -(type.Length * 0.8 + 10));
            FlightPoint first = OnEdge(tree.Edge, back, out double _), next = NodePoint(nodes[0]);
            double nx = -fz, nz = fx;
            double towards = (next.X - first.X) * nx + (next.Z - first.Z) * nz;
            if (Math.Abs(towards) < 1) towards = (m_X[join.Node] - back.X) * nx + (m_Z[join.Node] - back.Z) * nz;
            double sign = towards >= 0 ? 1 : -1;
            way = new DepartureTaxi();
            way.Pushback = FlightPath.Rounded(new[] { at, back, back.Moved(-nx * sign, -nz * sign, type.Length * 0.6) }, type.Length * 0.6, 3);

            // Along the taxiways onto the runway, and lined up on its centre line.
            FlightPoint from = way.Pushback.End;
            var corners = new List<FlightPoint> { from, OnEdge(tree.Edge, from, out double _) };
            foreach (int n in nodes) corners.Add(NodePoint(n));
            rw.Direction(fromA, out double ux, out double uz);
            FlightPoint start = rw.Start(fromA);
            FlightPoint On(double along, double left) => start.Moved(ux, uz, along).Moved(-uz, ux, left);
            corners[corners.Count - 1] = NodePoint(join.Node).WithY(rw.Elevation);
            double entry = fromA ? join.Along : rw.Length - join.Along;
            if (entry <= JoinNearEndM) corners.Add(On(Math.Max(FlightPlans.LineUpM + FlightPlans.LineUpRunM, entry + FlightPlans.LineUpRunM), 0));
            else
            {
                // Back along the runway to its end, and round.
                corners.Add(On(100, 0));
                corners.Add(On(55, 10));
                corners.Add(On(32, 6));
                corners.Add(On(32, -5));
                corners.Add(On(FlightPlans.LineUpM + FlightPlans.LineUpRunM, 0));
            }

            FlightPath whole = FlightPath.Rounded(corners, FlightPlans.TaxiTurnRadiusM, 5);
            // It holds with its nose at the holding position: the last place on its way in that far from the runway.
            double hold = Math.Max(Math.Min(1, whole.Length), LastBeyond(whole, r, HoldingOf(r), whole.Length) - type.Length * 0.5);
            way.TaxiOut = whole.Part(0, hold);
            way.LineUp = whole.Part(hold, whole.Length);
            // The take-off run ends where every plane of its type lifts off, wherever it joined.
            way.TakeOffRoll = new FlightPath(new[] { way.LineUp.End, FlightPlans.RollStart(rw, fromA).Moved(ux, uz, type.TakeOffRun) });
            m_Out[(r, fromA, stand, type)] = way;
            return way;
        }

        /// <summary>The last distance along <paramref name="path"/>, at most <paramref name="before"/>, at which it is at least <paramref name="metres"/> from a runway's centre line; 0 when it never is.</summary>
        public double LastBeyond(FlightPath path, int r, double metres, double before)
        {
            const double step = 2.5;
            double inside = Math.Min(before, path.Length);
            if (FromRunway(r, path.PointAt(inside)) >= metres) return inside;
            while (inside > 0)
            {
                double d = Math.Max(0, inside - step);
                if (FromRunway(r, path.PointAt(d)) >= metres)
                {
                    double low = d, high = inside;
                    for (int i = 0; i < 16; i++)
                    {
                        double mid = (low + high) * 0.5;
                        if (FromRunway(r, path.PointAt(mid)) >= metres) low = mid;
                        else high = mid;
                    }

                    return low;
                }

                inside = d;
            }

            return 0;
        }

        // ---------------------------------------------------------------- arrivals

        /// <summary>Seconds a landing run of <paramref name="metres"/> takes: braking from <paramref name="v"/> to <see cref="RollOutSpeed"/>, rolling on, and braking to <paramref name="exit"/> for the end.</summary>
        public static double LandingSeconds(double metres, double v, double exit, double braking)
        {
            if (!(metres > 0)) return 0;
            double b = Math.Max(1, braking), roll = Math.Min(RollOutSpeed, v);
            exit = Math.Min(exit, roll);
            double d1 = (v * v - roll * roll) / (2 * b), d3 = (roll * roll - exit * exit) / (2 * b);
            if (d1 + d3 <= metres) return (v - roll) / b + (metres - d1 - d3) / Math.Max(1, roll) + (roll - exit) / b;
            return 2 * metres / Math.Max(1, v + exit);
        }

        /// <summary>One place a landed plane may leave a runway by on its way to a stand: the same for every type.</summary>
        sealed class ExitWay
        {
            public Tree Tree;
            public List<int> Nodes;

            /// <summary>From the landing threshold to the exit, how far it turns the plane (degrees), how long it is up to the holding distance and what the way from it to the stand costs.</summary>
            public double Along, Turn, Clear, Cost;
        }

        readonly Dictionary<(int runway, bool fromA, int stand), List<ExitWay>> m_Exits = new Dictionary<(int, bool, int), List<ExitWay>>();

        List<ExitWay> ExitsOf(int r, bool fromA, int stand)
        {
            if (m_Exits.TryGetValue((r, fromA, stand), out List<ExitWay> exits)) return exits;
            exits = new List<ExitWay>();
            Runway rw = m_Field.Runways[r];
            rw.Direction(fromA, out double ux, out double uz);
            foreach (Join join in m_Joins[r])
            {
                Tree tree = TreeOf(stand, m_Part[join.Node], true);
                if (double.IsInfinity(tree.Cost[join.Node])) continue;
                List<int> nodes = NodesTo(tree, join.Node);
                nodes.Reverse();
                double turn = ExitTurn(r, nodes, tree, stand, ux, uz, HoldingOf(r), out double clear);
                exits.Add(new ExitWay { Tree = tree, Nodes = nodes, Along = fromA ? join.Along : rw.Length - join.Along, Turn = turn, Clear = clear, Cost = tree.Cost[join.Node] });
            }

            m_Exits[(r, fromA, stand)] = exits;
            return exits;
        }

        /// <summary>The exit that suits a landed plane's speed, the speed it turns off at and whether it has to taxi back to it; null when none leads to the stand.</summary>
        ExitWay ChooseExit(int r, bool fromA, AircraftType type, int stand, out double exitSpeed, out bool isRapid, out bool goesBack)
        {
            Runway rw = m_Field.Runways[r];
            double v = type.ApproachSpeed, braking = Math.Max(1, type.Braking);
            // Where it has braked to taxiing speed, from the threshold.
            double stopped = rw.Start(fromA).GroundDistanceTo(FlightPlans.RollOut(rw, fromA, type));
            ExitWay best = null;
            double bestCost = double.PositiveInfinity;
            exitSpeed = FlightPlans.TaxiSpeed;
            isRapid = goesBack = false;
            foreach (ExitWay e in ExitsOf(r, fromA, stand))
            {
                bool rapid = e.Turn <= AerodromeCode.RapidExitMaxDeg + 0.5;
                // On a short exit no faster than it can stop from before the taxiway it leads to.
                double speed = rapid
                    ? Math.Max(FlightPlans.TaxiSpeed, Math.Min(RapidExitSpeed(rw.Length), Math.Sqrt(2 * ExitDecel * Math.Max(1, e.Clear))))
                    : FlightPlans.TaxiSpeed;
                double avail = e.Along - FlightPlans.AimPointM, need = Math.Max(0, v * v - speed * speed) / (2 * braking);
                double seconds;
                bool back = false;
                if (avail > 0 && need <= avail + 1e-6) seconds = LandingSeconds(avail, v, speed, braking) + (e.Turn > SharpTurnDeg ? SharpTurnS : 0);
                else
                {
                    back = true;
                    speed = FlightPlans.TaxiSpeed;
                    seconds = LandingSeconds(stopped - FlightPlans.AimPointM, v, speed, braking) + TurnRoundS + Math.Abs(stopped - e.Along) / FlightPlans.TaxiSpeed;
                }

                double cost = 2 * seconds + e.Cost / FlightPlans.TaxiSpeed + (back ? BackS : 0);
                if (cost >= bestCost - 1e-6) continue;
                best = e;
                bestCost = cost;
                exitSpeed = speed;
                isRapid = rapid && !back;
                goesBack = back;
            }

            return best;
        }

        /// <summary>Where a parked plane's taxiing in is lined up with its stand, before it.</summary>
        FlightPoint LeadOf(int stand, AircraftType type)
        {
            Stand s = m_Field.Stands[stand];
            return s.ParkedAt(type).Moved(Math.Sin(s.Yaw), Math.Cos(s.Yaw), -FlightPlans.StandLeadM);
        }

        /// <summary>
        /// Where landed planes of some types go from one end of a runway: the
        /// stretches of taxiway from the exits they choose to the stands, each
        /// once (x, z, to x, z), and, for each exit with each way on from it, a
        /// type and a stand that use it. Far cheaper than every plane's path.
        /// </summary>
        public void Inbound(int r, bool fromA, IEnumerable<AircraftType> types, List<double> stretches, List<(AircraftType type, int stand)> exits)
        {
            if (r < 0 || r >= m_Joins.Length || m_Joins[r].Count == 0) return;
            var edges = new HashSet<int>();
            var ends = new HashSet<(int stand, int edge, int from)>();
            var seen = new HashSet<(double along, bool back, AircraftType type, long x, long z)>();
            foreach (AircraftType type in types)
            {
                for (int k = 0; k < m_Field.Stands.Count; k++)
                {
                    ExitWay e = ChooseExit(r, fromA, type, k, out double _, out bool _, out bool back);
                    if (e == null) continue;
                    for (int i = 0; i + 1 < e.Nodes.Count; i++)
                    {
                        int edge = EdgeBetween(e.Nodes[i], e.Nodes[i + 1]);
                        if (edges.Add(edge)) AddStretch(stretches, NodePoint(e.Nodes[i]), NodePoint(e.Nodes[i + 1]));
                    }

                    FlightPoint lead = LeadOf(k, type), off = OnEdge(e.Tree.Edge, lead, out double _);
                    int last = e.Nodes[e.Nodes.Count - 1];
                    if (ends.Add((k, e.Tree.Edge, last)))
                    {
                        AddStretch(stretches, NodePoint(last), off);
                        AddStretch(stretches, off, m_Field.Stands[k].Point);
                    }

                    // The same exit and the same way on from it.
                    FlightPoint on = Onward(e, off, lead, e.Clear + type.Length * 0.5 + 100);
                    if (seen.Add((e.Along, back, type, (long)Math.Round(on.X), (long)Math.Round(on.Z)))) exits.Add((type, k));
                }
            }
        }

        static void AddStretch(List<double> into, FlightPoint a, FlightPoint b)
        {
            into.Add(a.X);
            into.Add(a.Z);
            into.Add(b.X);
            into.Add(b.Z);
        }

        /// <summary>The point <paramref name="metres"/> along the way from an exit over its nodes to the stand's taxiway and lead-in.</summary>
        FlightPoint Onward(ExitWay e, FlightPoint off, FlightPoint lead, double metres)
        {
            FlightPoint at = NodePoint(e.Nodes[0]);
            for (int i = 1; i <= e.Nodes.Count + 1; i++)
            {
                FlightPoint next = i < e.Nodes.Count ? NodePoint(e.Nodes[i]) : i == e.Nodes.Count ? off : lead;
                double leg = at.GroundDistanceTo(next);
                if (leg >= metres) return leg > 1e-9 ? FlightPoint.Lerp(at, next, metres / leg) : next;
                metres -= leg;
                at = next;
            }

            return at;
        }

        /// <summary>A landed plane's way to stand <paramref name="stand"/> (its place), by the exit that suits its speed; null for a stand or runway the airport has not.</summary>
        public ArrivalTaxi Arrival(int r, bool fromA, AircraftType type, int stand)
        {
            if (type == null || stand < 0 || stand >= m_Field.Stands.Count || r < 0 || r >= m_Joins.Length || m_Joins[r].Count == 0) return null;
            if (m_In.TryGetValue((r, fromA, stand, type), out ArrivalTaxi way)) return way;
            ExitWay best = ChooseExit(r, fromA, type, stand, out double bestSpeed, out bool bestRapid, out bool bestBack);
            if (best == null) return null;
            Runway rw = m_Field.Runways[r];
            rw.Direction(fromA, out double ux, out double uz);
            FlightPoint start = rw.Start(fromA);
            double hold = HoldingOf(r), stopped = start.GroundDistanceTo(FlightPlans.RollOut(rw, fromA, type));
            List<int> bestNodes = best.Nodes;
            Tree bestTree = best.Tree;
            double exit = best.Along;
            way = new ArrivalTaxi { Rapid = bestRapid, Backtracks = bestBack, ExitSpeed = bestSpeed, ExitAlong = exit };
            FlightPoint On(double along, double left) => start.Moved(ux, uz, along).Moved(-uz, ux, left);
            var corners = new List<FlightPoint>();
            if (bestBack)
            {
                corners.Add(On(stopped, 0));
                corners.Add(On(stopped + 25, 10));
                corners.Add(On(stopped + 45, 6));
                corners.Add(On(stopped + 45, -5));
                if (exit < stopped - 10) corners.Add(On(stopped, 0));
            }
            else corners.Add(On(FlightPlans.AimPointM, 0));

            corners.Add(On(exit, 0));
            for (int i = 1; i < bestNodes.Count; i++) corners.Add(NodePoint(bestNodes[i]));
            Stand s = m_Field.Stands[stand];
            FlightPoint at = s.ParkedAt(type), lead = LeadOf(stand, type);
            corners.Add(OnEdge(bestTree.Edge, lead, out double _));
            corners.Add(lead);
            corners.Add(at);
            FlightPath whole = FlightPath.Rounded(corners, FlightPlans.TaxiTurnRadiusM, 5);
            if (bestBack)
            {
                way.Landing = new FlightPath(new[] { On(FlightPlans.AimPointM, 0), On(stopped, 0) });
                way.TaxiIn = whole;
            }
            else
            {
                // The landing run ends where it starts to turn off (as Rounded cuts the corner).
                double leg = corners[0].DistanceTo(corners[1]), after = corners[1].DistanceTo(corners[2]);
                double cut = Math.Max(0.5, leg - Math.Min(FlightPlans.TaxiTurnRadiusM, Math.Min(leg, after) * 0.5));
                way.Landing = whole.Part(0, cut);
                way.TaxiIn = whole.Part(cut, whole.Length);
            }

            way.PastHolding = Math.Min(way.TaxiIn.Length, FirstBeyond(way.TaxiIn, r, hold) + type.Length * 0.5);
            // The edges of the exit itself, up to the first junction.
            for (int i = 0; i + 1 < bestNodes.Count; i++)
            {
                if (i > 0 && m_At[bestNodes[i]].Count > 2) break;
                way.ExitEdges.Add(EdgeBetween(bestNodes[i], bestNodes[i + 1]));
            }

            if (bestNodes.Count == 1) way.ExitEdges.Add(bestTree.Edge);
            m_In[(r, fromA, stand, type)] = way;
            return way;
        }

        int EdgeBetween(int a, int b)
        {
            foreach (int e in m_At[a])
            {
                if (m_Edges[e].A == b || m_Edges[e].B == b) return e;
            }

            return -1;
        }

        /// <summary>
        /// How far an exit turns a landing plane, degrees: from the landing
        /// direction to the straight line from where it leaves the runway to
        /// where it passes the holding distance; <paramref name="clear"/> is how
        /// long the exit is up to there, metres.
        /// </summary>
        double ExitTurn(int r, List<int> nodes, Tree tree, int stand, double ux, double uz, double hold, out double clear)
        {
            var points = new List<FlightPoint>();
            foreach (int n in nodes) points.Add(NodePoint(n));
            points.Add(OnEdge(tree.Edge, m_Field.Stands[stand].Point, out double _));
            var path = new FlightPath(points);
            clear = FirstBeyond(path, r, hold);
            FlightPoint a = path.Start, b = path.PointAt(clear);
            double dx = b.X - a.X, dz = b.Z - a.Z, l = Math.Sqrt(dx * dx + dz * dz);
            if (l < 1e-3) return 90;
            return Math.Acos(Math.Max(-1, Math.Min(1, (dx * ux + dz * uz) / l))) * 180 / Math.PI;
        }

        /// <summary>The first distance along <paramref name="path"/> at which it is at least <paramref name="metres"/> from a runway's centre line; its length when it never is.</summary>
        double FirstBeyond(FlightPath path, int r, double metres)
        {
            for (double d = 0; d < path.Length; d += 2.5)
            {
                if (FromRunway(r, path.PointAt(d)) >= metres) return d;
            }

            return path.Length;
        }

        /// <summary>The path of a phase on the ground; null in the air, at the stand and where it has no way.</summary>
        public FlightPath PathFor(FlightPhase phase, int runway, bool fromA, AircraftType type, int stand)
        {
            switch (phase)
            {
                case FlightPhase.Landing: return Arrival(runway, fromA, type, stand)?.Landing;
                case FlightPhase.TaxiIn: return Arrival(runway, fromA, type, stand)?.TaxiIn;
                case FlightPhase.Pushback: return Departure(runway, fromA, type, stand)?.Pushback;
                case FlightPhase.TaxiOut:
                case FlightPhase.Holding: return Departure(runway, fromA, type, stand)?.TaxiOut;
                case FlightPhase.LineUp: return Departure(runway, fromA, type, stand)?.LineUp;
                case FlightPhase.TakeOffRoll: return Departure(runway, fromA, type, stand)?.TakeOffRoll;
                default: return null;
            }
        }
    }
}
