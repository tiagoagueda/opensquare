using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The ribbons of all imported motorways and trunk roads of a city (<see cref="MotorwayRibbons"/>), kept as the roads are
    /// edited (#1250): an edit lays out again only the roads within <see cref="Near"/> metres of it along the roads. Nothing
    /// further off depends on it: a slip road looks <see cref="MotorwayRibbons.LinkReach"/> metres ahead, and a carriageway's
    /// line forgets a change within some tens of metres. The roads up to <see cref="Far"/> are read too, so those near
    /// the edge of what is laid again know what they lead to.
    ///
    /// The roads are always taken in the order of their places, so the result is the same whatever order they come in
    /// and whatever edits led to them. Plain maths, no Unity.
    /// </summary>
    public sealed class MotorwayRibbonLayout
    {
        /// <summary>Metres along the roads from an edit within which they are laid again, and within which they are looked at.</summary>
        public const float Near = 700f, Far = 1500f;

        /// <summary>One road, by the caller's own number.</summary>
        public sealed class Road
        {
            public long Id, Start, End;
            public uint Revision;
            public float3 StartAt, EndAt;

            /// <summary>The road itself; its Start and End are filled in here.</summary>
            public MotorwayRibbons.Piece Piece;

            internal MotorwayRibbons Owner;
            internal int Index, Seen;
            internal bool Dirty;
        }

        readonly struct Place
        {
            public readonly MotorwayRibbons Owner;
            public readonly int Index;

            public Place(MotorwayRibbons owner, int index)
            {
                Owner = owner;
                Index = index;
            }
        }

        readonly Dictionary<long, Road> m_Roads = new Dictionary<long, Road>();
        readonly Dictionary<long, Place> m_Nodes = new Dictionary<long, Place>();
        readonly Dictionary<long, int> m_Others = new Dictionary<long, int>();
        readonly HashSet<long> m_DirtyNodes = new HashSet<long>();
        readonly List<long> m_Gone = new List<long>();
        int m_Round;
        bool m_Dirty;

        public Setup.TrafficSide Side = Setup.TrafficSide.Right;

        /// <summary>Goes up each time roads are laid.</summary>
        public int Version { get; private set; }

        /// <summary>How many roads were laid the last time, for tests and timings.</summary>
        public int LaidLast { get; private set; }

        /// <summary>Whether roads have changed since they were laid.</summary>
        public bool Waiting => m_Dirty;

        public int Count => m_Roads.Count;

        public void Clear()
        {
            m_Roads.Clear();
            m_Nodes.Clear();
            m_Others.Clear();
            m_DirtyNodes.Clear();
            m_Dirty = false;
            Version++;
        }

        /// <summary>Starts reading the roads: <see cref="Add"/> for each, then <see cref="Read"/>.</summary>
        public void Begin() => m_Round++;

        /// <summary>One road that is there. True when it is new or changed: the caller then fills in everything but its number and revision.</summary>
        public bool Add(long id, uint revision, out Road road)
        {
            if (m_Roads.TryGetValue(id, out road))
            {
                road.Seen = m_Round;
                if (road.Revision == revision) return false;
                m_DirtyNodes.Add(road.Start);
                m_DirtyNodes.Add(road.End);
            }
            else
            {
                m_Roads[id] = road = new Road { Id = id, Seen = m_Round };
            }

            road.Revision = revision;
            road.Dirty = true;
            m_Dirty = true;
            return true;
        }

        /// <summary>All roads have been read: those not among them are gone. True when something is to be laid (<see cref="Lay"/>).</summary>
        public bool Read()
        {
            m_Gone.Clear();
            foreach (Road road in m_Roads.Values)
            {
                if (road.Seen != m_Round) m_Gone.Add(road.Id);
            }

            foreach (long id in m_Gone)
            {
                Road road = m_Roads[id];
                m_DirtyNodes.Add(road.Start);
                m_DirtyNodes.Add(road.End);
                m_Roads.Remove(id);
                m_Dirty = true;
            }

            return m_Dirty;
        }

        /// <summary>Lays what changed. <paramref name="otherEnds"/>: the nodes other roads end at, once for each end.</summary>
        public void Lay(IEnumerable<long> otherEnds)
        {
            m_Dirty = false;
            Version++;
            LaidLast = 0;
            var roads = new List<Road>(m_Roads.Values);
            roads.Sort(ByPlace);
            var nodeOf = new Dictionary<long, int>(roads.Count * 2);
            var ids = new List<long>(roads.Count + 16);
            var at = new List<float3>(roads.Count + 16);
            int NodeOf(long id, float3 p)
            {
                if (nodeOf.TryGetValue(id, out int n)) return n;
                nodeOf[id] = n = ids.Count;
                ids.Add(id);
                at.Add(p);
                return n;
            }

            var ends = new int2[roads.Count];
            for (int i = 0; i < roads.Count; i++) ends[i] = new int2(NodeOf(roads[i].Start, roads[i].StartAt), NodeOf(roads[i].End, roads[i].EndAt));
            int nodes = ids.Count;
            var others = new int[nodes];
            foreach (long id in otherEnds)
            {
                if (nodeOf.TryGetValue(id, out int n)) others[n]++;
            }

            var away = new float[nodes];
            for (int n = 0; n < nodes; n++)
            {
                m_Others.TryGetValue(ids[n], out int before);
                away[n] = m_DirtyNodes.Contains(ids[n]) || before != others[n] ? 0f : float.MaxValue;
            }

            for (int i = 0; i < roads.Count; i++)
            {
                if (!roads[i].Dirty) continue;
                away[ends[i].x] = away[ends[i].y] = 0f;
                roads[i].Dirty = false;
            }

            foreach (long id in m_DirtyNodes)
            {
                if (!nodeOf.ContainsKey(id)) m_Nodes.Remove(id);
            }

            m_DirtyNodes.Clear();
            m_Others.Clear();
            for (int n = 0; n < nodes; n++)
            {
                if (others[n] > 0) m_Others[ids[n]] = others[n];
            }

            Measure(roads, ends, away);

            // What is read, as a network of its own, in the same order; a node some roads are left out at is far from the edit.
            var solver = new MotorwayRibbons { Side = Side };
            var nodeIn = new int[nodes];
            for (int n = 0; n < nodes; n++) nodeIn[n] = -1;
            int NodeIn(int n)
            {
                if (nodeIn[n] >= 0) return nodeIn[n];
                nodeIn[n] = solver.Nodes.Count;
                solver.Nodes.Add(new MotorwayRibbons.Node { Position = at[n], Others = others[n] });
                return nodeIn[n];
            }

            var taken = new List<int>();
            for (int i = 0; i < roads.Count; i++)
            {
                if (math.min(away[ends[i].x], away[ends[i].y]) >= Far) continue;
                taken.Add(i);
                MotorwayRibbons.Piece p = roads[i].Piece;
                solver.Pieces.Add(new MotorwayRibbons.Piece
                {
                    Start = NodeIn(ends[i].x), End = NodeIn(ends[i].y), Curve = p.Curve, Length = p.Length, Section = p.Section, OffGround = p.OffGround, Deck = p.Deck, Fixed = p.Fixed,
                    StartTrim = p.StartTrim, EndTrim = p.EndTrim,
                });
            }

            if (taken.Count == 0) return;
            for (int i = 0, t = 0; i < roads.Count; i++)
            {
                if (t < taken.Count && taken[t] == i)
                {
                    t++;
                    continue;
                }

                foreach (int n in new[] { ends[i].x, ends[i].y })
                {
                    if (nodeIn[n] < 0) continue;
                    MotorwayRibbons.Node node = solver.Nodes[nodeIn[n]];
                    node.Others++;
                    solver.Nodes[nodeIn[n]] = node;
                }
            }

            solver.Solve();
            solver.Generation = Version;
            for (int k = 0; k < taken.Count; k++)
            {
                int i = taken[k];
                if (roads[i].Owner != null && math.min(away[ends[i].x], away[ends[i].y]) >= Near) continue;
                roads[i].Owner = solver;
                roads[i].Index = k;
                LaidLast++;
            }

            for (int n = 0; n < nodes; n++)
            {
                if (nodeIn[n] >= 0 && (away[n] < Near || !m_Nodes.ContainsKey(ids[n]))) m_Nodes[ids[n]] = new Place(solver, nodeIn[n]);
            }
        }

        /// <summary>How far each node is from the nearest edit along the roads, as far as <see cref="Far"/>; the edits' own are 0 on entry.</summary>
        static void Measure(List<Road> roads, int2[] ends, float[] away)
        {
            var first = new int[away.Length + 1];
            foreach (int2 e in ends)
            {
                first[e.x + 1]++;
                first[e.y + 1]++;
            }

            for (int n = 0; n < away.Length; n++) first[n + 1] += first[n];
            var next = (int[])first.Clone();
            var arms = new int[ends.Length * 2];
            for (int i = 0; i < ends.Length; i++)
            {
                arms[next[ends[i].x]++] = i;
                arms[next[ends[i].y]++] = i;
            }

            var queue = new Queue<int>();
            for (int n = 0; n < away.Length; n++)
            {
                if (away[n] == 0f) queue.Enqueue(n);
            }

            // A slip road kept clear of the roads beside it (MotorwayRibbons.KeepClear) is as near an edit as they are, by the way across
            // between their ends, and they as it: they are one stretch of road however far apart along the roads.
            List<int2> beside = Beside(roads);
            for (bool more = true; more;)
            {
                while (queue.Count > 0)
                {
                    int n = queue.Dequeue();
                    for (int a = first[n]; a < first[n + 1]; a++)
                    {
                        int i = arms[a], other = ends[i].x == n ? ends[i].y : ends[i].x;
                        float d = away[n] + roads[i].Piece.Length;
                        if (d >= Far || d >= away[other] - 1e-3f) continue;
                        away[other] = d;
                        queue.Enqueue(other);
                    }
                }

                more = false;
                foreach (int2 pair in beside)
                {
                    Road a = roads[pair.x], b = roads[pair.y];
                    more |= Pull(ends[pair.x].x, a.StartAt, ends[pair.y], b) | Pull(ends[pair.x].y, a.EndAt, ends[pair.y], b);
                    more |= Pull(ends[pair.y].x, b.StartAt, ends[pair.x], a) | Pull(ends[pair.y].y, b.EndAt, ends[pair.x], a);
                }
            }

            bool Pull(int n, float3 at, int2 from, Road road)
            {
                float d = math.min(away[from.x] + math.distance(at, road.StartAt), away[from.y] + math.distance(at, road.EndAt));
                if (d >= Far || d >= away[n] - 1e-3f) return false;
                away[n] = d;
                queue.Enqueue(n);
                return true;
            }
        }

        /// <summary>Each slip road that may be kept clear of others, with each road within <see cref="MotorwayRibbons.ClearReach"/> of it, by their curves' corners.</summary>
        static List<int2> Beside(List<Road> roads)
        {
            const float cell = 128f;
            var boxes = new float4[roads.Count];
            var grid = new Dictionary<int2, List<int>>();
            for (int i = 0; i < roads.Count; i++)
            {
                Bezier3 c = roads[i].Piece.Curve;
                float2 low = math.min(math.min(c.A.xz, c.B.xz), math.min(c.C.xz, c.D.xz)), high = math.max(math.max(c.A.xz, c.B.xz), math.max(c.C.xz, c.D.xz));
                float pad = roads[i].Piece.Section.HalfWidth + MotorwayRibbons.ClearReach;
                boxes[i] = new float4(low - pad, high + pad);
                int x0 = (int)math.floor(boxes[i].x / cell), z0 = (int)math.floor(boxes[i].y / cell), x1 = (int)math.floor(boxes[i].z / cell), z1 = (int)math.floor(boxes[i].w / cell);
                for (int x = x0; x <= x1; x++)
                {
                    for (int z = z0; z <= z1; z++)
                    {
                        if (!grid.TryGetValue(new int2(x, z), out List<int> list)) grid[new int2(x, z)] = list = new List<int>();
                        list.Add(i);
                    }
                }
            }

            var pairs = new HashSet<int2>();
            foreach (List<int> list in grid.Values)
            {
                foreach (int i in list)
                {
                    if (!MotorwayRibbons.MayBeKeptClear(roads[i].Piece)) continue;
                    foreach (int j in list)
                    {
                        float4 a = boxes[i], b = boxes[j];
                        if (j == i || a.x > b.z || a.y > b.w || b.x > a.z || b.y > a.w) continue;
                        pairs.Add(new int2(math.min(i, j), math.max(i, j)));
                    }
                }
            }

            var sorted = new List<int2>(pairs);
            sorted.Sort((p, q) => p.x != q.x ? p.x.CompareTo(q.x) : p.y.CompareTo(q.y));
            return sorted;
        }

        static int ByPlace(Road a, Road b)
        {
            int by = a.StartAt.x.CompareTo(b.StartAt.x);
            if (by == 0) by = a.StartAt.z.CompareTo(b.StartAt.z);
            if (by == 0) by = a.EndAt.x.CompareTo(b.EndAt.x);
            if (by == 0) by = a.EndAt.z.CompareTo(b.EndAt.z);
            if (by == 0) by = a.StartAt.y.CompareTo(b.StartAt.y);
            // Two ways round an island, between the same two places.
            if (by == 0) by = a.Piece.Curve.B.x.CompareTo(b.Piece.Curve.B.x);
            if (by == 0) by = a.Piece.Curve.B.z.CompareTo(b.Piece.Curve.B.z);
            return by != 0 ? by : a.Id.CompareTo(b.Id);
        }

        /// <summary>The network a road was laid in and its piece there; false for a road that is not laid.</summary>
        public bool TryRoad(long id, out MotorwayRibbons ribbons, out int piece)
        {
            bool found = m_Roads.TryGetValue(id, out Road road) && road.Owner != null;
            ribbons = found ? road.Owner : null;
            piece = found ? road.Index : -1;
            return found;
        }

        /// <summary>The network a node was laid in and its number there; false for a node no laid road ends at.</summary>
        public bool TryNode(long id, out MotorwayRibbons ribbons, out int node)
        {
            bool found = m_Nodes.TryGetValue(id, out Place place);
            ribbons = place.Owner;
            node = found ? place.Index : -1;
            return found;
        }
    }
}
