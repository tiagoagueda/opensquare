using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The apron roads as blocks (issue #1455): each stretch of road between two
    /// junctions is cut into blocks a vehicle with its trailers fits in
    /// (<see cref="BlockM"/>), one for each direction where two vehicles pass (a
    /// road of two lanes; on one of a single lane the stretch before a stand's
    /// head, whose staging strip has room to pull over) and one for both
    /// elsewhere and in a sharp bend. Where roads meet there is a junction block; the drive in at
    /// each stand and at each yard's gate is a block too.
    /// </summary>
    public sealed partial class GroundTraffic
    {
        /// <summary>A block of road is at least this long, metres: a tractor with four pallet dollies (19.8 m) and a gap.</summary>
        public const float BlockM = 24f;

        /// <summary>A junction's block reaches this far along each road from its middle, metres.</summary>
        public const float JunctionM = 6f;

        /// <summary>Turning on or off the road, a vehicle is across it over this many metres of its way, and swings this far out behind.</summary>
        const float TurnM = 8f, SwingM = 5f;

        /// <summary>How far to its side of the middle a vehicle drives where two pass, metres.</summary>
        public const float SideM = 1.85f;

        /// <summary>A vehicle is on its side this far before the stretch where two pass and after it, metres (a bus's half length and the swing over), so its nose and tail are clear of one that waits there.</summary>
        const float SideReachM = 11f;

        /// <summary>Round a bend sharper than this, degrees, long vehicles cut the corner: one at a time, this many metres either way of it.</summary>
        const float BendDeg = 25f, BendM = 8f;

        /// <summary>A stretch of road between junctions or ends.</summary>
        sealed class Link
        {
            /// <summary>Its length, and from where to where its blocks lie (short of the junctions at its ends).</summary>
            public float Length, From, To;

            public int NodeA, NodeB, Blocks;

            /// <summary>Whether there is a junction at each end; whether it is too short for blocks clear of them.</summary>
            public bool JunctionA, JunctionB, Short;

            /// <summary>By block: whether two vehicles pass in it.</summary>
            public bool[] Passing;

            public int BlockAt(float at) => Math.Max(0, Math.Min(Blocks - 1, (int)((at - From) / ((To - From) / Blocks))));
            public float StartOf(int block) => From + (To - From) * block / Blocks;
        }

        /// <summary>Where an edge of the network lies in its link: where its first end is, and whether it runs the link's way.</summary>
        struct EdgeOn
        {
            public int Link;
            public float At, Length;
            public bool Forward;
        }

        readonly GroundService m_Ground;
        readonly List<Link> m_Links = new List<Link>();
        readonly EdgeOn[] m_Edges;
        readonly double m_RoadMs, m_StandMs;
        readonly float m_Side;

        /// <summary>The traffic of a layout's apron roads, driving on the right or, in a country that does, the left.</summary>
        public GroundTraffic(GroundService ground, bool keepLeft = false, AerodromeRules rules = null)
        {
            m_Ground = ground;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            m_RoadMs = Math.Max(1, r.HandlingRoadSpeedKmh) / 3.6;
            m_StandMs = Math.Max(1, r.HandlingStandSpeedKmh) / 3.6;
            m_Side = keepLeft ? -SideM : SideM;
            TaxiNetwork roads = ground?.Roads;
            m_Edges = new EdgeOn[roads?.EdgeCount ?? 0];
            if (m_Edges.Length > 0) MakeLinks(roads, r);
        }

        void MakeLinks(TaxiNetwork roads, AerodromeRules rules)
        {
            int n = roads.Nodes.Count;
            var at = new List<int>[n];
            for (int i = 0; i < n; i++) at[i] = new List<int>();
            for (int e = 0; e < m_Edges.Length; e++)
            {
                (int a, int b) = roads.EdgeEnds(e);
                at[a].Add(e);
                at[b].Add(e);
                m_Edges[e].Link = -1;
            }

            // From each junction and end along to the next; what is left are rings.
            for (int node = 0; node < n; node++)
            {
                if (at[node].Count == 2) continue;
                foreach (int e in at[node])
                {
                    if (m_Edges[e].Link < 0) Walk(roads, at, node, e);
                }
            }

            for (int e = 0; e < m_Edges.Length; e++)
            {
                if (m_Edges[e].Link < 0) Walk(roads, at, roads.EdgeEnds(e).a, e);
            }

            if (m_Ground.Plan == null) return;
            // Where two pass: on a road of two lanes, and before each stand's head on one of a single lane.
            var one = new List<AirportPart>();
            var two = new List<AirportPart>();
            foreach (AirportPart p in m_Ground.Plan.Of(AirportPartKind.ServiceRoad)) (p.Count == 1 ? one : two).Add(p);
            for (int e = 0; e < m_Edges.Length; e++)
            {
                (int a, int b) = roads.EdgeEnds(e);
                (float x, float z) p = roads.Nodes[a], q = roads.Nodes[b];
                var middle = ((p.x + q.x) * 0.5f, (p.z + q.z) * 0.5f);
                if (Off(two, middle) > Off(one, middle) + 0.01f) Narrow(e);
            }

            foreach (AirportPart s in m_Ground.Plan.Stands())
            {
                if (!m_Ground.Reached(s.Id)) continue;
                (float x, float z) head = GroundService.EndsOf(s).head;
                int e = roads.Nearest(head, false, out (float x, float z) on, out float t);
                if (e < 0 || Dist(head, on) > rules.HandlingRoadReachM) continue;
                Link l = m_Links[m_Edges[e].Link];
                l.Passing[l.BlockAt(OnLink(e, t))] = true;
            }

            // Nobody passes in a sharp bend.
            for (int node = 0; node < n; node++)
            {
                if (at[node].Count != 2 || !IsBend(roads, node, at[node][0], at[node][1])) continue;
                foreach (int e in at[node])
                {
                    Link l = m_Links[m_Edges[e].Link];
                    bool fromA = roads.EdgeEnds(e).a == node;
                    float here = OnLink(e, fromA ? 0f : 1f), there = OnLink(e, fromA ? 1f : 0f), to = here + Math.Sign(there - here) * Math.Min(BendM, m_Edges[e].Length);
                    for (int k = l.BlockAt(Math.Min(here, to)); k <= l.BlockAt(Math.Max(here, to)); k++) l.Passing[k] = false;
                }
            }
        }

        /// <summary>Whether two edges meet at a node at more than <see cref="BendDeg"/>.</summary>
        static bool IsBend(TaxiNetwork roads, int node, int e, int f)
        {
            (float x, float z) Out(int edge)
            {
                (int a, int b) = roads.EdgeEnds(edge);
                (float x, float z) from = roads.Nodes[node], to = roads.Nodes[a == node ? b : a];
                float l = Math.Max(1e-3f, Dist(from, to));
                return ((to.x - from.x) / l, (to.z - from.z) / l);
            }

            (float x, float z) p = Out(e), q = Out(f);
            return -(p.x * q.x + p.z * q.z) < Math.Cos(BendDeg * Math.PI / 180);
        }

        /// <summary>How far a point is from the nearest of some roads' centre lines.</summary>
        static float Off(List<AirportPart> roads, (float x, float z) p)
        {
            float best = float.MaxValue;
            foreach (AirportPart r in roads)
            {
                for (int i = 1; i < r.Points.Count; i++) best = Math.Min(best, TaxiNetwork.Distance(p, r.Points[i - 1], r.Points[i], out float _));
            }

            return best;
        }

        void Narrow(int e)
        {
            Link l = m_Links[m_Edges[e].Link];
            float a = m_Edges[e].At, b = OnLink(e, 1f);
            for (int k = l.BlockAt(Math.Min(a, b) + 0.01f); k <= l.BlockAt(Math.Max(a, b) - 0.01f); k++) l.Passing[k] = false;
        }

        void Walk(TaxiNetwork roads, List<int>[] at, int start, int first)
        {
            var link = new Link { NodeA = start, JunctionA = at[start].Count > 2 };
            int id = m_Links.Count, node = start, e = first;
            while (true)
            {
                (int a, int b) = roads.EdgeEnds(e);
                bool forward = a == node;
                float length = Dist(roads.Nodes[a], roads.Nodes[b]);
                m_Edges[e] = new EdgeOn { Link = id, Length = length, Forward = forward, At = forward ? link.Length : link.Length + length };
                link.Length += length;
                node = forward ? b : a;
                if (node == start || at[node].Count != 2) break;
                int next = at[node][0] == e ? at[node][1] : at[node][0];
                if (m_Edges[next].Link >= 0) break;
                e = next;
            }

            link.NodeB = node;
            link.JunctionB = at[node].Count > 2;
            link.From = link.JunctionA ? JunctionM : 0f;
            link.To = link.Length - (link.JunctionB ? JunctionM : 0f);
            if (link.To - link.From < 1f)
            {
                link.From = 0f;
                link.To = Math.Max(0.01f, link.Length);
                link.Short = true;
            }

            link.Blocks = Math.Max(1, (int)((link.To - link.From) / BlockM));
            link.Passing = new bool[link.Blocks];
            for (int i = 0; i < link.Blocks; i++) link.Passing[i] = true;
            m_Links.Add(link);
        }

        float OnLink(int e, float t) => m_Edges[e].At + (m_Edges[e].Forward ? t : -t) * m_Edges[e].Length;

        // ---------------------------------------------------------------- a way as blocks

        const long BlockKey = 1, JunctionKey = 2, StandKey = 3, GateKey = 4;

        /// <summary>A block's key: its kind, the link, junction, stand or yard, which block of it, and the way through it (0 both, 1 and 2 one each; 3 for the wide vehicles, both ways, besides).</summary>
        static long Key(long kind, int id, int block = 0, int way = 0) => kind << 60 | (long)id << 28 | (long)block << 2 | (long)way;

        /// <summary>One block on a way: from where to where along it, whether it keeps to its side in it, and whether a vehicle may wait at its end clear of junctions.</summary>
        struct Entry
        {
            public long Key;
            public float Start, End;
            public bool Side, Waits;

            /// <summary>Taken only while it turns on or off the road there (<see cref="Join"/>).</summary>
            public bool Turning;
        }

        /// <summary>A drive's line between a yard's gate and a place, with its blocks in order.</summary>
        sealed class Way
        {
            public readonly List<(float x, float z)> Points = new List<(float x, float z)>();
            public readonly List<float> At = new List<float>();
            public readonly List<Entry> Entries = new List<Entry>();

            /// <summary>Where it keeps to its side, apart and in order.</summary>
            public readonly List<(float from, float to)> Sides = new List<(float from, float to)>();

            /// <summary>Up to the first and from the second it drives at the stand's speed.</summary>
            public float SlowTo, SlowFrom;

            /// <summary>Driven by a vehicle too wide to pass another such one (<see cref="GroundVehicles.IsWide"/>).</summary>
            public bool Wide;

            /// <summary>From where to where it is on the road.</summary>
            public float RoadFrom, RoadTo;

            public float Length => At.Count > 0 ? At[At.Count - 1] : 0f;

            /// <summary>The point so far along it (straight on beyond its ends).</summary>
            public (float x, float z) PointAt(float s)
            {
                int i = 1;
                while (i < At.Count - 1 && At[i] < s) i++;
                float t = (s - At[i - 1]) / Math.Max(1e-4f, At[i] - At[i - 1]);
                (float x, float z) a = Points[i - 1], b = Points[i];
                return (a.x + (b.x - a.x) * t, a.z + (b.z - a.z) * t);
            }

            /// <summary>How far to its side it is at a place, 0 to 1, changing over <paramref name="over"/> metres either way.</summary>
            public float SideAt(float s, float over)
            {
                float sum = 0f;
                foreach ((float from, float to) in Sides) sum += Math.Max(0f, Math.Min(to, s + over) - Math.Max(from, s - over));
                return sum / (2 * over);
            }

            /// <summary>
            /// Works out where it keeps to its side and puts its blocks in the order it is
            /// through with them (the planning takes those it has left behind at a stop as the ones before).
            /// </summary>
            public void Finish()
            {
                Entries.Sort((p, q) => p.Start != q.Start ? p.Start.CompareTo(q.Start) : p.End != q.End ? p.End.CompareTo(q.End) : p.Key.CompareTo(q.Key));
                foreach (Entry e in Entries)
                {
                    if (!e.Side) continue;
                    // It comes to its side, and back, outside the stretch where two pass: there it has the road to itself.
                    float from = Math.Max(RoadFrom, e.Start - SideReachM), to = Math.Min(RoadTo, e.End + SideReachM);
                    int last = Sides.Count - 1;
                    if (last >= 0 && from <= Sides[last].to + 0.01f) Sides[last] = (Sides[last].from, Math.Max(Sides[last].to, to));
                    else Sides.Add((from, to));
                }

                Entries.Sort((p, q) => p.End != q.End ? p.End.CompareTo(q.End) : p.Start != q.Start ? p.Start.CompareTo(q.Start) : p.Key.CompareTo(q.Key));
            }
        }

        /// <summary>The way along <paramref name="line"/>, from a yard's gate over the roads to a stand, its last <paramref name="slow"/> pieces driven at the stand's speed. Null when it is no way at all.</summary>
        Way WayOut(List<(float x, float z)> line, int yard, int stand, int slow, bool wide)
        {
            var w = new Way { Wide = wide };
            foreach ((float x, float z) p in line)
            {
                float d = w.Points.Count > 0 ? Dist(w.Points[w.Points.Count - 1], p) : 0f;
                if (w.Points.Count > 0 && d < 1e-3f) continue;
                w.At.Add(w.Length + d);
                w.Points.Add(p);
            }

            if (w.Points.Count < 2) return null;
            w.SlowFrom = w.At[Math.Max(0, w.At.Count - 1 - slow)];
            int firstRoad = -1, lastRoad = -1;
            (int edge, float at, float onward, float from, float to) lastEdge = default;
            var joins = new List<(int edge, float at, float onward, float from, float to)>();
            TaxiNetwork roads = m_Ground.Roads;
            for (int i = 1; i + slow < w.Points.Count; i++)
            {
                // A piece between two corners of the way is on the road when it lies along one edge.
                (float x, float z) a = w.Points[i - 1], b = w.Points[i];
                int e = roads.Nearest(((a.x + b.x) * 0.5f, (a.z + b.z) * 0.5f), false, out (float x, float z) _, out float _);
                if (e < 0) continue;
                (int na, int nb) = roads.EdgeEnds(e);
                if (TaxiNetwork.Distance(a, roads.Nodes[na], roads.Nodes[nb], out float ta) > 0.1f) continue;
                if (TaxiNetwork.Distance(b, roads.Nodes[na], roads.Nodes[nb], out float tb) > 0.1f) continue;
                float u = OnLink(e, ta), v = OnLink(e, tb);
                if (firstRoad < 0)
                {
                    firstRoad = i;
                    joins.Add((e, u, Math.Sign(v - u), w.At[i - 1], w.At[i - 1] + TurnM));
                }

                lastEdge = (e, v, Math.Sign(u - v), w.At[i] - TurnM, w.At[i]);
                lastRoad = i;
                Along(w, e, u, v, w.At[i - 1], w.At[i]);
            }

            if (lastRoad > 0)
            {
                joins.Add(lastEdge);
            }
            else
            {
                // Straight across the road from the gate to the stand.
                int e = roads.Nearest(w.Points[1], false, out (float x, float z) _, out float t);
                if (e >= 0) joins.Add((e, OnLink(e, t), 0f, Math.Max(0f, w.At[1] - TurnM), Math.Min(w.Length, w.At[1] + TurnM)));
            }

            foreach ((int edge, float at, float onward, float from, float to) in joins) Join(w, edge, at, onward, from, to);

            float gateEnd = firstRoad > 0 ? w.At[firstRoad - 1] : w.At[1], standStart = lastRoad > 0 ? w.At[lastRoad] : w.At[1];
            if (gateEnd > 0.01f && w.Points.Count > 2) w.Entries.Add(new Entry { Key = Key(GateKey, yard), Start = 0f, End = gateEnd });
            w.Entries.Add(new Entry { Key = Key(StandKey, stand), Start = standStart, End = w.Length });
            (w.RoadFrom, w.RoadTo) = (gateEnd, standStart);
            w.Finish();
            return w;
        }

        /// <summary>Adds the blocks of a drive along an edge from <paramref name="u"/> to <paramref name="v"/> on its link, <paramref name="s0"/> to <paramref name="s1"/> along the way.</summary>
        void Along(Way w, int e, float u, float v, float s0, float s1)
        {
            int id = m_Edges[e].Link;
            Link l = m_Links[id];
            float lo = Math.Min(u, v), hi = Math.Max(u, v);
            if (hi - lo < 1e-3f) return;
            bool forward = v > u;
            float S(float at) => s0 + (s1 - s0) * (at - u) / (v - u);
            void Put(long key, float from, float to, bool waits, bool side)
            {
                from = Math.Max(lo, from);
                to = Math.Min(hi, to);
                if (to - from < 1e-3f) return;
                float a = Math.Min(S(from), S(to)), b = Math.Max(S(from), S(to));
                // The same block over the last edge: one entry.
                for (int i = w.Entries.Count - 1; i >= Math.Max(0, w.Entries.Count - 6); i--)
                {
                    Entry was = w.Entries[i];
                    if (was.Key != key || was.End < a - 0.2f) continue;
                    was.End = Math.Max(was.End, b);
                    w.Entries[i] = was;
                    return;
                }

                w.Entries.Add(new Entry { Key = key, Start = a, End = b, Side = side, Waits = waits });
            }

            for (int k = l.BlockAt(lo); k <= l.BlockAt(hi); k++)
            {
                bool passing = l.Passing[k];
                Put(Key(BlockKey, id, k, !passing ? 0 : forward ? 1 : 2), l.StartOf(k), l.StartOf(k + 1), !l.Short, passing);
                // Two wide ones do not pass: that block both ways besides (so it waits where nobody passes, or in its yard).
                if (passing && w.Wide) Put(Key(BlockKey, id, k, 3), l.StartOf(k), l.StartOf(k + 1), false, false);
            }

            if (l.JunctionA) Put(Key(JunctionKey, l.NodeA), -JunctionM, JunctionM, false, l.Passing[0]);
            if (l.JunctionB) Put(Key(JunctionKey, l.NodeB), l.Length - JunctionM, l.Length + JunctionM, false, l.Passing[l.Blocks - 1]);
        }

        /// <summary>
        /// Turning on or off the road <paramref name="at"/> so far along a link, a vehicle crosses
        /// the other lane and swings out behind: it takes the blocks of both directions near
        /// there from <paramref name="from"/> to <paramref name="to"/> along the way.
        /// <paramref name="onward"/>: which way along the link its own road lies.
        /// </summary>
        void Join(Way w, int e, float at, float onward, float from, float to)
        {
            int id = m_Edges[e].Link;
            Link l = m_Links[id];
            float lo = at - (onward < 0f ? TurnM : SwingM), hi = at + (onward > 0f ? TurnM : SwingM);
            to = Math.Min(to, w.Length);
            from = Math.Max(from, 0f);
            void Put(long key)
            {
                for (int i = 0; i < w.Entries.Count; i++)
                {
                    Entry was = w.Entries[i];
                    if (was.Key != key) continue;
                    if (!was.Turning) return;   // its own block all the while
                    was.Start = Math.Min(was.Start, from);
                    was.End = Math.Max(was.End, to);
                    w.Entries[i] = was;
                    return;
                }

                w.Entries.Add(new Entry { Key = key, Start = from, End = to, Turning = true });
            }

            for (int k = l.BlockAt(lo); k <= l.BlockAt(hi); k++)
            {
                if (!l.Passing[k])
                {
                    Put(Key(BlockKey, id, k));
                    continue;
                }

                Put(Key(BlockKey, id, k, 1));
                Put(Key(BlockKey, id, k, 2));
            }

            if (l.JunctionA && lo < JunctionM) Put(Key(JunctionKey, l.NodeA));
            if (l.JunctionB && hi > l.Length - JunctionM) Put(Key(JunctionKey, l.NodeB));
        }

        /// <summary>The same way driven back: the blocks of each direction change over.</summary>
        static Way WayBack(Way o)
        {
            var w = new Way { Wide = o.Wide, SlowTo = o.Length - o.SlowFrom, SlowFrom = o.Length - o.SlowTo, RoadFrom = o.Length - o.RoadTo, RoadTo = o.Length - o.RoadFrom };
            for (int i = o.Points.Count - 1; i >= 0; i--)
            {
                w.Points.Add(o.Points[i]);
                w.At.Add(o.Length - o.At[i]);
            }

            foreach (Entry was in o.Entries)
            {
                Entry e = was;
                (e.Start, e.End) = (o.Length - was.End, o.Length - was.Start);
                if (e.Key >> 60 == BlockKey && (e.Key & 3) != 0 && (e.Key & 3) != 3) e.Key ^= 3;
                w.Entries.Add(e);
            }

            w.Finish();
            return w;
        }
    }
}
