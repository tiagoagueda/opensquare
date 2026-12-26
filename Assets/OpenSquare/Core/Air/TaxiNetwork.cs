using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>A holding position the taxiway network generates where a taxiway meets a runway (Annex 14 Table 3-2).</summary>
    public readonly struct HoldingPosition
    {
        public readonly float X, Z;

        /// <summary>The way a plane waiting there faces (towards the runway), degrees.</summary>
        public readonly float HeadingDeg;

        /// <summary>Whether it is near a runway end, where a holding bay is laid out beside it (Annex 14 §3.12.1).</summary>
        public readonly bool Bay;

        public HoldingPosition(float x, float z, float headingDeg, bool bay)
        {
            X = x;
            Z = z;
            HeadingDeg = headingDeg;
            Bay = bay;
        }
    }

    /// <summary>
    /// The taxiways of an airport built from parts as a network (issue #1415,
    /// decision AR3; docs/AVIATION.md "Taxiways"): every drawn centre line, split
    /// where they cross or one ends on another, and the runway's centre line,
    /// with what is generated from it: a fillet at every turn (a curve of the
    /// design letter's radius, the pavement widened inside it), a holding
    /// position on each taxiway at the distance Table 3-2 asks from the runway,
    /// and a holding bay at those near a runway's end. Routes over it are the
    /// shortest by length, the runway only when nothing else joins (planes do not
    /// backtrack on it otherwise); the fire service drives over all of it.
    /// Nothing of it is saved: it follows from the parts. Deterministic: edges in
    /// the order drawn, ties to the lower node.
    /// </summary>
    public sealed class TaxiNetwork
    {
        /// <summary>An end within this of another centre line joins it, metres.</summary>
        public const float SnapM = 8f;

        /// <summary>A route along the runway costs this many times its length (only when nothing else joins).</summary>
        public const float RunwayCostFactor = 5f;

        /// <summary>Turns sharper than this get a fillet, degrees.</summary>
        public const float FilletMinDeg = 10f;

        readonly List<(float x, float z)> m_Nodes = new List<(float x, float z)>();
        readonly List<Edge> m_Edges = new List<Edge>();
        readonly List<List<int>> m_Adjacent = new List<List<int>>();
        readonly List<List<(float x, float z)>> m_Fillets = new List<List<(float x, float z)>>();
        readonly List<HoldingPosition> m_Holds = new List<HoldingPosition>();

        struct Edge
        {
            public int A, B;
            public float Length;
            public bool Runway;
            public int RunwayIndex, Taxiway;
            public CodeLetter Letter;
        }

        struct Line
        {
            public int RunwayIndex, Taxiway;
            public List<(float x, float z)> Points;
            public bool Runway;
            public CodeLetter Letter;
        }

        readonly List<Line> m_Lines = new List<Line>();

        public IReadOnlyList<(float x, float z)> Nodes => m_Nodes;
        public int EdgeCount => m_Edges.Count;

        /// <summary>The nodes an edge joins (the ground vehicles' queues, issue #1455).</summary>
        public (int a, int b) EdgeEnds(int edge) => (m_Edges[edge].A, m_Edges[edge].B);

        /// <summary>
        /// An edge's two nodes and the runway whose centre line it is part of: 0
        /// the one it was built round, then the others in the order given; -1 for
        /// a taxiway (issue #1427, <see cref="TaxiRouter"/>).
        /// </summary>
        public void EdgeAt(int edge, out int a, out int b, out int runway)
        {
            Edge e = m_Edges[edge];
            a = e.A;
            b = e.B;
            runway = e.Runway ? e.RunwayIndex : -1;
        }

        /// <summary>Which of the taxiways it was built from an edge is part of, in the order given; -1 for a runway's centre line (issue #1703).</summary>
        public int TaxiwayOf(int edge) => m_Edges[edge].Runway ? -1 : m_Edges[edge].Taxiway;

        public CodeLetter LetterOf(int edge) => m_Edges[edge].Letter;

        /// <summary>The edges that meet at a node.</summary>
        public IReadOnlyList<int> EdgesAt(int node) => m_Adjacent[node];

        /// <summary>The fillets, each a curve of points from one straight to the next.</summary>
        public IReadOnlyList<List<(float x, float z)>> Fillets => m_Fillets;

        public IReadOnlyList<HoldingPosition> HoldingPositions => m_Holds;

        /// <summary>The runway it was built round (its centre line is part of the network).</summary>
        public AirportRunway Runway { get; }

        /// <summary>
        /// Builds the network from the taxiways' centre lines (each its points and
        /// design letter) and the runway; <paramref name="holdingM"/> is how far
        /// from the runway's centre line a holding position stands (Table 3-2).
        /// </summary>
        public TaxiNetwork(in AirportRunway runway, IReadOnlyList<(IReadOnlyList<(float x, float z)> points, CodeLetter letter)> taxiways, float holdingM)
            : this(runway, taxiways, holdingM, null)
        {
        }

        /// <summary>
        /// The same with the airport's other runways (issue #1419): their centre
        /// lines are runway edges too (taxiways that cross or end on them join
        /// them there), each with the holding positions of its own holding
        /// distance (<paramref name="others"/>' second item).
        /// </summary>
        public TaxiNetwork(in AirportRunway runway, IReadOnlyList<(IReadOnlyList<(float x, float z)> points, CodeLetter letter)> taxiways, float holdingM,
            IReadOnlyList<(AirportRunway runway, float holdingM)> others)
        {
            Runway = runway;
            AddRunwayLine(runway, 0);
            for (int i = 0; others != null && i < others.Count; i++) AddRunwayLine(others[i].runway, i + 1);

            if (taxiways != null)
            {
                for (int i = 0; i < taxiways.Count; i++)
                {
                    (IReadOnlyList<(float x, float z)> points, CodeLetter letter) = taxiways[i];
                    if (points == null || points.Count < 2) continue;
                    m_Lines.Add(new Line { Points = new List<(float x, float z)>(points), Runway = false, Letter = letter, Taxiway = i });
                }
            }

            Build();
            MakeFillets();
            MakeHolds(runway, holdingM);
            if (others != null)
            {
                foreach ((AirportRunway other, float otherHolding) in others) MakeHolds(other, otherHolding);
            }
        }

        void AddRunwayLine(in AirportRunway runway, int index)
        {
            runway.End(0, out float ax, out float az, out float _);
            runway.End(1, out float bx, out float bz, out float _);
            if (runway.LengthM > 0f) m_Lines.Add(new Line { Points = new List<(float x, float z)> { (ax, az), (bx, bz) }, Runway = true, RunwayIndex = index, Letter = CodeLetter.F });
        }

        // ---------------------------------------------------------------- building

        int NodeAt(float x, float z)
        {
            for (int i = 0; i < m_Nodes.Count; i++)
            {
                float dx = m_Nodes[i].x - x, dz = m_Nodes[i].z - z;
                if (dx * dx + dz * dz <= 1f) return i;
            }

            m_Nodes.Add((x, z));
            m_Adjacent.Add(new List<int>());
            return m_Nodes.Count - 1;
        }

        void Build()
        {
            // Where each segment is cut: by its own ends, crossings and ends that land on it.
            var cuts = new List<List<float>>[m_Lines.Count];
            for (int l = 0; l < m_Lines.Count; l++)
            {
                cuts[l] = new List<List<float>>();
                for (int s = 0; s + 1 < m_Lines[l].Points.Count; s++) cuts[l].Add(new List<float> { 0f, 1f });
            }

            for (int l = 0; l < m_Lines.Count; l++)
            {
                List<(float x, float z)> p = m_Lines[l].Points;
                for (int s = 0; s + 1 < p.Count; s++)
                {
                    for (int m = l; m < m_Lines.Count; m++)
                    {
                        List<(float x, float z)> q = m_Lines[m].Points;
                        for (int t = m == l ? s + 2 : 0; t + 1 < q.Count; t++)
                        {
                            if (Cross(p[s], p[s + 1], q[t], q[t + 1], out float u, out float v))
                            {
                                cuts[l][s].Add(u);
                                cuts[m][t].Add(v);
                            }
                        }
                    }
                }
            }

            // An end near another line joins it there (a T-junction), and is moved onto it.
            for (int l = 0; l < m_Lines.Count; l++)
            {
                if (m_Lines[l].Runway) continue;
                List<(float x, float z)> p = m_Lines[l].Points;
                foreach (int end in new[] { 0, p.Count - 1 })
                {
                    float best = SnapM;
                    int bestLine = -1, bestSeg = -1;
                    float bestT = 0f;
                    for (int m = 0; m < m_Lines.Count; m++)
                    {
                        List<(float x, float z)> q = m_Lines[m].Points;
                        for (int t = 0; t + 1 < q.Count; t++)
                        {
                            if (m == l && (t == end || t + 1 == end || t == end - 1)) continue;
                            float d = Distance(p[end], q[t], q[t + 1], out float tt);
                            if (d < best - 1e-4f)
                            {
                                best = d;
                                bestLine = m;
                                bestSeg = t;
                                bestT = tt;
                            }
                        }
                    }

                    if (bestLine < 0) continue;
                    List<(float x, float z)> host = m_Lines[bestLine].Points;
                    p[end] = Lerp(host[bestSeg], host[bestSeg + 1], bestT);
                    cuts[bestLine][bestSeg].Add(bestT);
                }
            }

            for (int l = 0; l < m_Lines.Count; l++)
            {
                List<(float x, float z)> p = m_Lines[l].Points;
                for (int s = 0; s + 1 < p.Count; s++)
                {
                    List<float> c = cuts[l][s];
                    c.Sort();
                    int prev = NodeAt(p[s].x, p[s].z);
                    float prevT = 0f;
                    for (int k = 1; k < c.Count; k++)
                    {
                        float t = Math.Max(0f, Math.Min(1f, c[k]));
                        if (t - prevT < 1e-4f && k < c.Count - 1) continue;
                        (float x, float z) at = Lerp(p[s], p[s + 1], t);
                        int node = NodeAt(at.x, at.z);
                        if (node != prev) AddEdge(prev, node, m_Lines[l]);
                        prev = node;
                        prevT = t;
                    }
                }
            }
        }

        void AddEdge(int a, int b, in Line line)
        {
            foreach (int e in m_Adjacent[a])
            {
                if ((m_Edges[e].A == a && m_Edges[e].B == b) || (m_Edges[e].A == b && m_Edges[e].B == a)) return;
            }

            float dx = m_Nodes[b].x - m_Nodes[a].x, dz = m_Nodes[b].z - m_Nodes[a].z;
            m_Edges.Add(new Edge { A = a, B = b, Length = (float)Math.Sqrt(dx * dx + dz * dz), Runway = line.Runway, RunwayIndex = line.RunwayIndex, Letter = line.Letter, Taxiway = line.Taxiway });
            m_Adjacent[a].Add(m_Edges.Count - 1);
            m_Adjacent[b].Add(m_Edges.Count - 1);
        }

        static bool Cross((float x, float z) a, (float x, float z) b, (float x, float z) c, (float x, float z) d, out float u, out float v)
        {
            u = v = 0f;
            float rx = b.x - a.x, rz = b.z - a.z, sx = d.x - c.x, sz = d.z - c.z;
            float den = rx * sz - rz * sx;
            if (Math.Abs(den) < 1e-6f) return false;
            float qx = c.x - a.x, qz = c.z - a.z;
            u = (qx * sz - qz * sx) / den;
            v = (qx * rz - qz * rx) / den;
            return u > 1e-4f && u < 1 - 1e-4f && v > 1e-4f && v < 1 - 1e-4f;
        }

        /// <summary>Distance from a point to a segment, and how far along it the nearest point is (0 to 1).</summary>
        public static float Distance((float x, float z) p, (float x, float z) a, (float x, float z) b, out float t)
        {
            float dx = b.x - a.x, dz = b.z - a.z, l2 = dx * dx + dz * dz;
            t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((p.x - a.x) * dx + (p.z - a.z) * dz) / l2)) : 0f;
            float cx = a.x + dx * t - p.x, cz = a.z + dz * t - p.z;
            return (float)Math.Sqrt(cx * cx + cz * cz);
        }

        static (float x, float z) Lerp((float x, float z) a, (float x, float z) b, float t) => (a.x + (b.x - a.x) * t, a.z + (b.z - a.z) * t);

        // ---------------------------------------------------------------- fillets and holding positions

        void MakeFillets()
        {
            for (int n = 0; n < m_Nodes.Count; n++)
            {
                List<int> at = m_Adjacent[n];
                for (int i = 0; i < at.Count; i++)
                {
                    for (int j = i + 1; j < at.Count; j++)
                    {
                        Edge e1 = m_Edges[at[i]], e2 = m_Edges[at[j]];
                        if (e1.Runway && e2.Runway) continue;
                        int o1 = e1.A == n ? e1.B : e1.A, o2 = e2.A == n ? e2.B : e2.A;
                        (float x, float z) c = m_Nodes[n];
                        float d1x = m_Nodes[o1].x - c.x, d1z = m_Nodes[o1].z - c.z, d2x = m_Nodes[o2].x - c.x, d2z = m_Nodes[o2].z - c.z;
                        float l1 = (float)Math.Sqrt(d1x * d1x + d1z * d1z), l2 = (float)Math.Sqrt(d2x * d2x + d2z * d2z);
                        if (l1 < 1e-3f || l2 < 1e-3f) continue;
                        d1x /= l1; d1z /= l1; d2x /= l2; d2z /= l2;
                        // The angle between the two ways out: 180° is straight on (no turn).
                        double between = Math.Acos(Math.Max(-1.0, Math.Min(1.0, d1x * d2x + d1z * d2z)));
                        double deflection = Math.PI - between;
                        if (deflection * 180 / Math.PI < FilletMinDeg || between < 1e-3) continue;
                        CodeLetter letter = e1.Runway ? e2.Letter : e2.Runway ? e1.Letter : (CodeLetter)Math.Max((int)e1.Letter, (int)e2.Letter);
                        float radius = AerodromeCode.TurnRadius(letter);
                        float tangent = (float)(radius / Math.Tan(between / 2));
                        tangent = Math.Min(tangent, Math.Min(l1, l2) * 0.5f);
                        (float x, float z) p1 = (c.x + d1x * tangent, c.z + d1z * tangent), p2 = (c.x + d2x * tangent, c.z + d2z * tangent);
                        // A quadratic curve through the corner: close to the arc, and the same on every machine.
                        var curve = new List<(float x, float z)>();
                        const int steps = 6;
                        for (int k = 0; k <= steps; k++)
                        {
                            float t = k / (float)steps, u = 1 - t;
                            curve.Add((u * u * p1.x + 2 * u * t * c.x + t * t * p2.x, u * u * p1.z + 2 * u * t * c.z + t * t * p2.z));
                        }

                        m_Fillets.Add(curve);
                    }
                }
            }
        }

        void MakeHolds(in AirportRunway runway, float holdingM)
        {
            if (!(holdingM > 0f) || !(runway.LengthM > 0f)) return;
            for (int e = 0; e < m_Edges.Count; e++)
            {
                Edge edge = m_Edges[e];
                if (edge.Runway) continue;
                (float x, float z) a = m_Nodes[edge.A], b = m_Nodes[edge.B];
                runway.ToLocal(a.x, a.z, out float aAlong, out float aRight);
                runway.ToLocal(b.x, b.z, out float bAlong, out float bRight);
                // An edge that runs out from the runway's side through the holding distance.
                float ra = Math.Abs(aRight), rb = Math.Abs(bRight);
                if (Math.Sign(aRight) != Math.Sign(bRight) && ra > 1f && rb > 1f) continue;   // across the runway: holds come from the edges either side
                if ((ra - holdingM) * (rb - holdingM) > 0f) continue;
                float t = Math.Abs(rb - ra) > 1e-4f ? (holdingM - ra) / (rb - ra) : 0f;
                (float x, float z) at = Lerp(a, b, t);
                runway.ToLocal(at.x, at.z, out float along, out float _);
                if (Math.Abs(along) > runway.LengthM * 0.5f + 100f) continue;
                // It faces the runway: from the far end of the edge towards the near one.
                bool aNear = ra < rb;
                (float x, float z) near = aNear ? a : b, far = aNear ? b : a;
                float heading = (float)(Math.Atan2(near.x - far.x, near.z - far.z) * 180 / Math.PI);
                bool bay = runway.LengthM * 0.5f - Math.Abs(along) < 300f;
                m_Holds.Add(new HoldingPosition(at.x, at.z, AirportRunway.NormaliseDegrees(heading), bay));
            }
        }

        // ---------------------------------------------------------------- routes

        /// <summary>The point of the network nearest <paramref name="p"/> (runway edges only when <paramref name="runway"/>), its edge and how far along it; -1 without edges.</summary>
        public int Nearest((float x, float z) p, bool runway, out (float x, float z) at, out float t)
        {
            int best = -1;
            float bestD = float.MaxValue;
            at = p;
            t = 0f;
            for (int e = 0; e < m_Edges.Count; e++)
            {
                if (m_Edges[e].Runway && !runway) continue;
                float d = Distance(p, m_Nodes[m_Edges[e].A], m_Nodes[m_Edges[e].B], out float te);
                if (d < bestD - 1e-4f)
                {
                    bestD = d;
                    best = e;
                    t = te;
                }
            }

            if (best >= 0) at = Lerp(m_Nodes[m_Edges[best].A], m_Nodes[m_Edges[best].B], t);
            return best;
        }

        /// <summary>
        /// The shortest way from <paramref name="from"/> to <paramref name="to"/>
        /// over the network, map metres, corners only: onto it at its point
        /// nearest <paramref name="from"/>, off at its point nearest
        /// <paramref name="to"/>, both ends included. Planes keep off the runway
        /// unless <paramref name="runway"/> (then it costs <see cref="RunwayCostFactor"/>
        /// times its length). Straight across when the network has nothing.
        /// </summary>
        public List<(float x, float z)> Route((float x, float z) from, (float x, float z) to, bool runway = false)
        {
            var route = new List<(float x, float z)> { from };
            int e0 = Nearest(from, runway, out (float x, float z) on, out float t0);
            int e1 = Nearest(to, runway, out (float x, float z) off, out float t1);
            if (e0 < 0 || e1 < 0)
            {
                route.Add(to);
                return route;
            }

            route.Add(on);
            if (e0 == e1)
            {
                route.Add(off);
                route.Add(to);
                return Clean(route);
            }

            // From both ends of the first edge to both ends of the last, the best of the four.
            double[] dist = Dijkstra(new[] { (m_Edges[e0].A, (double)(m_Edges[e0].Length * t0)), (m_Edges[e0].B, (double)(m_Edges[e0].Length * (1 - t0))) }, runway, out int[] prev);
            double viaA = dist[m_Edges[e1].A] + m_Edges[e1].Length * t1, viaB = dist[m_Edges[e1].B] + m_Edges[e1].Length * (1 - t1);
            int last = viaA <= viaB ? m_Edges[e1].A : m_Edges[e1].B;
            if (double.IsInfinity(Math.Min(viaA, viaB)))
            {
                route.Add(off);
                route.Add(to);
                return Clean(route);
            }

            var nodes = new List<int>();
            for (int n = last; n >= 0; n = prev[n]) nodes.Add(n);
            nodes.Reverse();
            foreach (int n in nodes) route.Add(m_Nodes[n]);
            route.Add(off);
            route.Add(to);
            return Clean(route);
        }

        static List<(float x, float z)> Clean(List<(float x, float z)> route)
        {
            for (int i = route.Count - 1; i > 0; i--)
            {
                float dx = route[i].x - route[i - 1].x, dz = route[i].z - route[i - 1].z;
                if (dx * dx + dz * dz < 0.01f) route.RemoveAt(i);
            }

            return route;
        }

        /// <summary>Shortest lengths from the start nodes (each with what it already costs) to every node; the way back by <paramref name="prev"/>.</summary>
        double[] Dijkstra(IReadOnlyList<(int node, double cost)> starts, bool runway, out int[] prev)
        {
            int n = m_Nodes.Count;
            var dist = new double[n];
            prev = new int[n];
            var done = new bool[n];
            for (int i = 0; i < n; i++)
            {
                dist[i] = double.PositiveInfinity;
                prev[i] = -1;
            }

            foreach ((int node, double cost) in starts)
            {
                if (cost < dist[node]) dist[node] = cost;
            }

            for (int round = 0; round < n; round++)
            {
                int u = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!done[i] && !double.IsInfinity(dist[i]) && (u < 0 || dist[i] < dist[u])) u = i;
                }

                if (u < 0) break;
                done[u] = true;
                foreach (int e in m_Adjacent[u])
                {
                    Edge edge = m_Edges[e];
                    if (edge.Runway && !runway) continue;
                    int v = edge.A == u ? edge.B : edge.A;
                    double w = edge.Length * (edge.Runway ? RunwayCostFactor : 1f);
                    if (dist[u] + w < dist[v] - 1e-9)
                    {
                        dist[v] = dist[u] + w;
                        prev[v] = u;
                    }
                }
            }

            return dist;
        }

        /// <summary>
        /// The length of the shortest drive from <paramref name="from"/> to
        /// <paramref name="to"/> over the whole network, runway included at its
        /// true length (the fire service), metres: the straight way onto it at the
        /// point nearest <paramref name="from"/> (a crash gate's road, the
        /// straight line × 1.3) and off it at the point nearest <paramref name="to"/>.
        /// </summary>
        public double DriveLength((float x, float z) from, (float x, float z) to)
        {
            int e0 = Nearest(from, true, out (float x, float z) on, out float t0);
            int e1 = Nearest(to, true, out (float x, float z) off, out float t1);
            double access = Dist(from, on) * 1.3 + Dist(off, to);
            if (e0 < 0 || e1 < 0) return Dist(from, to) * 1.3;
            if (e0 == e1) return access + Dist(on, off);
            double[] dist = DriveDistances(e0, t0);
            Edge last = m_Edges[e1];
            return access + Math.Min(dist[last.A] + last.Length * t1, dist[last.B] + last.Length * (1 - t1));
        }

        double[] DriveDistances(int edge, float t)
        {
            Edge e = m_Edges[edge];
            int n = m_Nodes.Count;
            var dist = new double[n];
            var done = new bool[n];
            for (int i = 0; i < n; i++) dist[i] = double.PositiveInfinity;
            dist[e.A] = e.Length * t;
            dist[e.B] = Math.Min(dist[e.B], e.Length * (1 - t));
            for (int round = 0; round < n; round++)
            {
                int u = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!done[i] && !double.IsInfinity(dist[i]) && (u < 0 || dist[i] < dist[u])) u = i;
                }

                if (u < 0) break;
                done[u] = true;
                foreach (int k in m_Adjacent[u])
                {
                    int v = m_Edges[k].A == u ? m_Edges[k].B : m_Edges[k].A;
                    if (dist[u] + m_Edges[k].Length < dist[v]) dist[v] = dist[u] + m_Edges[k].Length;
                }
            }

            return dist;
        }

        static double Dist((float x, float z) a, (float x, float z) b) => Math.Sqrt((a.x - b.x) * (double)(a.x - b.x) + (a.z - b.z) * (double)(a.z - b.z));

        // ---------------------------------------------------------------- rapid exits

        /// <summary>
        /// A rapid exit taxiway snapped to the runway (decision AR3): from the
        /// point of the runway's centre line nearest <paramref name="start"/>,
        /// turning off at <see cref="AerodromeCode.RapidExitDeg"/> towards the side
        /// and the way <paramref name="towards"/> lies (the landing direction is
        /// the one it is ahead in), on the code's turn-off radius, then straight on
        /// as far as <paramref name="towards"/> reaches. Map points.
        /// </summary>
        public static List<(float x, float z)> RapidExit(in AirportRunway runway, (float x, float z) start, (float x, float z) towards)
        {
            runway.ToLocal(start.x, start.z, out float a0, out float _);
            runway.ToLocal(towards.x, towards.z, out float a1, out float r1);
            float half = runway.LengthM * 0.5f;
            a0 = Math.Max(-half, Math.Min(half, a0));
            float forward = a1 >= a0 ? 1f : -1f, side = r1 >= 0f ? 1f : -1f;
            float radius = AerodromeCode.RapidExitRadius(AerodromeCode.NumberOfLength(runway.LengthM));
            double angle = AerodromeCode.RapidExitDeg * Math.PI / 180;
            var local = new List<(float along, float right)>();
            const int steps = 5;
            for (int k = 0; k <= steps; k++)
            {
                double phi = angle * k / steps;
                local.Add((a0 + forward * (float)(radius * Math.Sin(phi)), side * (float)(radius * (1 - Math.Cos(phi)))));
            }

            // Straight on at the exit's angle until it is as far from the centre line as the click.
            (float along, float right) end = local[local.Count - 1];
            float more = Math.Max(0f, (Math.Abs(r1) - Math.Abs(end.right)) / (float)Math.Sin(angle));
            local.Add((end.along + forward * more * (float)Math.Cos(angle), end.right + side * more * (float)Math.Sin(angle)));
            var points = new List<(float x, float z)>();
            foreach ((float along, float right) in local)
            {
                runway.ToWorld(along, right, out float x, out float z);
                points.Add((x, z));
            }

            return Clean(points);
        }

        /// <summary>A rapid exit's angle to the runway, degrees: of its last straight to the runway's direction.</summary>
        public static float ExitAngle(in AirportRunway runway, IReadOnlyList<(float x, float z)> points)
        {
            if (points == null || points.Count < 2) return 0f;
            (float x, float z) a = points[points.Count - 2], b = points[points.Count - 1];
            float dx = b.x - a.x, dz = b.z - a.z, l = (float)Math.Sqrt(dx * dx + dz * dz);
            if (l < 1e-3f) return 0f;
            float cos = Math.Abs((dx * runway.DirX + dz * runway.DirZ) / l);
            return (float)(Math.Acos(Math.Min(1f, cos)) * 180 / Math.PI);
        }
    }
}
