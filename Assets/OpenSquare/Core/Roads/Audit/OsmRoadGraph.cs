using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>
    /// OpenStreetMap's roads as the import read them, joined where their ends meet (#1188, #1240): which places a
    /// car can drive between by OSM's one-way rules, the way it drives, and where the motorway's slip roads meet a
    /// road that is not one (its exits and entries). The junction pass asks it whether OSM joins two exits the game
    /// has no route between, and walks OSM's way to find where the game's network is cut.
    ///
    /// Edge-based: a car is on a piece going one way, and from there may go on along any piece leaving the place
    /// it comes to, but not back along the piece it came by (no U-turn), except where that is the only way on (a
    /// dead end) and the piece is not a motorway's nor a trunk road's (#1238, as the game's lanes). A second reach leaves out the pieces the import refused. OSM's turn restrictions are not known
    /// here: none are kept. Plain C#, tested without Unity; deterministic (lists, never a dictionary's order).
    /// </summary>
    public sealed class OsmRoadGraph
    {
        /// <summary>Ends nearer each other than this, metres, are one place.</summary>
        readonly float m_Snap;

        readonly Dictionary<long, List<int>> m_Cells = new Dictionary<long, List<int>>();
        readonly List<float> m_X = new List<float>(), m_Z = new List<float>();
        readonly List<List<int>> m_Leaving = new List<List<int>>(); // directed edges leaving each place
        readonly List<List<int>> m_Arriving = new List<List<int>>(); // and arriving at it
        readonly List<int> m_LinkEnds = new List<int>(), m_RoadEnds = new List<int>(), m_Oneway = new List<int>();

        // Directed edges: a piece driven one way. Its twin is the same piece the other way, -1 for a one-way piece.
        readonly List<int> m_EdgeFrom = new List<int>(), m_EdgeTo = new List<int>(), m_EdgePiece = new List<int>(), m_EdgeTwin = new List<int>();
        readonly List<bool> m_EdgeLink = new List<bool>(), m_EdgeRefused = new List<bool>(), m_EdgeNoTurningRound = new List<bool>();
        readonly List<long> m_EdgeWay = new List<long>();
        int m_Pieces;

        public OsmRoadGraph(float snap = 1.5f)
        {
            m_Snap = Math.Max(0.01f, snap);
        }

        public int NodeCount => m_X.Count;

        /// <summary>Directed edges: each piece once for each way it may be driven.</summary>
        public int EdgeCount => m_EdgeFrom.Count;

        /// <summary>Pieces added, in order: the number <see cref="Add"/> gave each.</summary>
        public int PieceCount => m_Pieces;

        public float X(int node) => m_X[node];

        public float Z(int node) => m_Z[node];

        public int EdgeFrom(int edge) => m_EdgeFrom[edge];

        public int EdgeTo(int edge) => m_EdgeTo[edge];

        /// <summary>The piece an edge drives, numbered as <see cref="Add"/> numbered them.</summary>
        public int EdgePiece(int edge) => m_EdgePiece[edge];

        public bool EdgeLink(int edge) => m_EdgeLink[edge];

        public bool EdgeRefused(int edge) => m_EdgeRefused[edge];

        /// <summary>The OSM way of an edge's piece, 0 when not known.</summary>
        public long EdgeWay(int edge) => m_EdgeWay[edge];

        /// <summary>Piece ends at a place.</summary>
        public int PiecesAt(int node) => m_LinkEnds[node] + m_RoadEnds[node];

        /// <summary>Piece ends at a place of pieces that may be driven one way only.</summary>
        public int OnewayAt(int node) => m_Oneway[node];

        /// <summary>The edges leaving a place, in the order they were added.</summary>
        public IReadOnlyList<int> Leaving(int node) => m_Leaving[node];

        long Cell(float x, float z) => ((long)Math.Floor(z / m_Snap) << 32) ^ ((long)Math.Floor(x / m_Snap) & 0xffffffffL);

        /// <summary>The place at (x, z), made when there is none within the snap distance.</summary>
        public int Node(float x, float z)
        {
            int found = Nearest(x, z, m_Snap);
            if (found >= 0) return found;
            int id = m_X.Count;
            m_X.Add(x);
            m_Z.Add(z);
            m_Leaving.Add(new List<int>(2));
            m_Arriving.Add(new List<int>(2));
            m_LinkEnds.Add(0);
            m_RoadEnds.Add(0);
            m_Oneway.Add(0);
            long key = Cell(x, z);
            if (!m_Cells.TryGetValue(key, out List<int> list)) m_Cells[key] = list = new List<int>(1);
            list.Add(id);
            return id;
        }

        /// <summary>
        /// Adds one piece of road from (ax, az) to (dx, dz): driven that way when <paramref name="forward"/>, the other
        /// when <paramref name="backward"/>. <paramref name="link"/> for a slip road (a motorway or trunk road's <c>_link</c>);
        /// <paramref name="refused"/> for a piece the import refused; <paramref name="way"/> its OSM way; <paramref name="noTurningRound"/>
        /// for a piece of a motorway or a trunk road, where no car turns round at a dead end (#1238). Returns its number.
        /// </summary>
        public int Add(float ax, float az, float dx, float dz, bool forward, bool backward, bool link, bool refused = false, long way = 0,
            bool noTurningRound = false)
        {
            int piece = m_Pieces++;
            int a = Node(ax, az), d = Node(dx, dz);
            if (link)
            {
                m_LinkEnds[a]++;
                m_LinkEnds[d]++;
            }
            else
            {
                m_RoadEnds[a]++;
                m_RoadEnds[d]++;
            }

            if (forward != backward)
            {
                m_Oneway[a]++;
                m_Oneway[d]++;
            }

            if (a == d) return piece;
            int ahead = forward ? AddEdge(a, d, piece, link, refused, way, noTurningRound) : -1;
            int back = backward ? AddEdge(d, a, piece, link, refused, way, noTurningRound) : -1;
            if (ahead >= 0 && back >= 0)
            {
                m_EdgeTwin[ahead] = back;
                m_EdgeTwin[back] = ahead;
            }

            return piece;
        }

        int AddEdge(int from, int to, int piece, bool link, bool refused, long way, bool noTurningRound)
        {
            int e = m_EdgeFrom.Count;
            m_EdgeFrom.Add(from);
            m_EdgeTo.Add(to);
            m_EdgePiece.Add(piece);
            m_EdgeTwin.Add(-1);
            m_EdgeLink.Add(link);
            m_EdgeRefused.Add(refused);
            m_EdgeWay.Add(way);
            m_EdgeNoTurningRound.Add(noTurningRound);
            m_Leaving[from].Add(e);
            m_Arriving[to].Add(e);
            return e;
        }

        /// <summary>The nearest place within <paramref name="within"/> metres of (x, z), -1 for none.</summary>
        public int Nearest(float x, float z, float within)
        {
            int reach = Math.Max(1, (int)Math.Ceiling(within / m_Snap));
            long cx = (long)Math.Floor(x / m_Snap), cz = (long)Math.Floor(z / m_Snap);
            int best = -1;
            double bestD = (double)within * within;
            for (long i = -reach; i <= reach; i++)
            {
                for (long j = -reach; j <= reach; j++)
                {
                    long key = ((cz + j) << 32) ^ ((cx + i) & 0xffffffffL);
                    if (!m_Cells.TryGetValue(key, out List<int> list)) continue;
                    foreach (int n in list)
                    {
                        double ddx = m_X[n] - x, ddz = m_Z[n] - z, d = ddx * ddx + ddz * ddz;
                        if (d <= bestD && (best < 0 || d < bestD || n < best))
                        {
                            best = n;
                            bestD = d;
                        }
                    }
                }
            }

            return best;
        }

        /// <summary>Whether a car arriving by <paramref name="edge"/> may go on by <paramref name="next"/>: anything but back along its own piece, unless that is the only way on.</summary>
        bool MayFollow(int edge, int next, bool skipRefused)
        {
            if (skipRefused && m_EdgeRefused[next]) return false;
            if (RoundTheGore(edge, next)) return false;
            if (next != m_EdgeTwin[edge]) return true;
            foreach (int other in m_Leaving[m_EdgeTo[edge]])
            {
                if (other != next && !(skipRefused && m_EdgeRefused[other])) return false;
            }

            return !m_EdgeNoTurningRound[edge]; // a dead end: turning round is the only way on, but not on a motorway or trunk road
        }

        /// <summary>Two halves of a split this far off straight on from the two-way road, at most, are its halves (as the game's lanes have it).</summary>
        static readonly double s_HalfCos = Math.Cos(75.0 * Math.PI / 180.0);

        /// <summary>
        /// Whether a car would turn from the one-way road into a node where a two-way motorway or trunk road splits into a one-way road
        /// in and a one-way road out, round the gore between them, into the road out: it would turn back on itself through the split,
        /// and the game's lanes have no such turn (#1238, <c>LaneNetworkBuilder.SplitHalves</c>). At Ashford a route turned so where the
        /// A28's two carriageways end on the bridge road.
        /// </summary>
        bool RoundTheGore(int edge, int next)
        {
            int n = m_EdgeTo[edge];
            if (m_EdgeTwin[edge] >= 0 || m_EdgeTwin[next] >= 0 || !m_EdgeNoTurningRound[edge] || !m_EdgeNoTurningRound[next]) return false;
            if (m_LinkEnds[n] + m_RoadEnds[n] != 3 || m_EdgePiece[edge] == m_EdgePiece[next]) return false;
            int twoWay = -1;
            foreach (int e in m_Leaving[n])
            {
                if (e == next) continue;
                if (m_EdgeTwin[e] < 0 || !m_EdgeNoTurningRound[e] || twoWay >= 0) return false;
                twoWay = e;
            }

            if (twoWay < 0) return false;
            double tx = m_X[m_EdgeTo[twoWay]] - m_X[n], tz = m_Z[m_EdgeTo[twoWay]] - m_Z[n];
            return Opposite(m_EdgeFrom[edge]) && Opposite(m_EdgeTo[next]);

            bool Opposite(int other)
            {
                double ox = m_X[other] - m_X[n], oz = m_Z[other] - m_Z[n];
                double lengths = Math.Sqrt((tx * tx + tz * tz) * (ox * ox + oz * oz));
                return lengths > 1e-6 && -(tx * ox + tz * oz) / lengths >= s_HalfCos;
            }
        }

        /// <summary>
        /// A breadth-first search over the edges from every edge leaving <paramref name="from"/>: for each edge, the
        /// edge it was reached by (-2 for a first edge, -1 for not reached). Ties go to the edge added first.
        /// <paramref name="skipRefused"/> leaves out the pieces the import refused.
        /// </summary>
        public int[] Search(int from, bool skipRefused = false)
        {
            var by = new int[m_EdgeFrom.Count];
            for (int e = 0; e < by.Length; e++) by[e] = -1;
            if (from < 0 || from >= m_X.Count) return by;
            var queue = new Queue<int>();
            foreach (int e in m_Leaving[from])
            {
                if (skipRefused && m_EdgeRefused[e]) continue;
                by[e] = -2;
                queue.Enqueue(e);
            }

            while (queue.Count > 0)
            {
                int e = queue.Dequeue();
                foreach (int next in m_Leaving[m_EdgeTo[e]])
                {
                    if (by[next] != -1 || !MayFollow(e, next, skipRefused)) continue;
                    by[next] = e;
                    queue.Enqueue(next);
                }
            }

            return by;
        }

        /// <summary>Every place a car can reach from <paramref name="from"/> by OSM's roads, their one-way rules and no U-turns but at dead ends.</summary>
        public bool[] Reach(int from, bool skipRefused = false) => Places(from, Search(from, skipRefused));

        /// <summary>The places a search from <paramref name="from"/> (<see cref="Search"/>) reaches: the start and the far end of each edge it reached.</summary>
        public bool[] Places(int from, int[] search)
        {
            var seen = new bool[m_X.Count];
            if (from < 0 || from >= seen.Length) return seen;
            seen[from] = true;
            for (int e = 0; e < search.Length; e++)
            {
                if (search[e] != -1) seen[m_EdgeTo[e]] = true;
            }

            return seen;
        }

        /// <summary>
        /// The edges of the way a search (<see cref="Search"/>) found to <paramref name="to"/>, first edge first: of the
        /// edges arriving there, the one with the fewest edges before it (the first added among equals). Null when the
        /// search never got there.
        /// </summary>
        public List<int> PathTo(int[] search, int to)
        {
            if (search == null || to < 0 || to >= m_X.Count) return null;
            int last = -1, depthBest = int.MaxValue;
            foreach (int e in m_Arriving[to])
            {
                if (e >= search.Length || search[e] == -1) continue;
                int depth = Depth(search, e);
                if (depth < depthBest)
                {
                    depthBest = depth;
                    last = e;
                }
            }

            if (last < 0) return null;
            var path = new List<int>();
            for (int e = last; e >= 0; e = search[e])
            {
                path.Add(e);
                if (search[e] == -2) break;
            }

            path.Reverse();
            return path;
        }

        static int Depth(int[] search, int e)
        {
            int depth = 0;
            while (e >= 0 && search[e] >= 0 && depth <= search.Length)
            {
                e = search[e];
                depth++;
            }

            return depth;
        }

        /// <summary>
        /// Whether OSM's place is a gore: three piece ends, each of a one-way piece, one coming in and two going out
        /// (a diverge) or two in and one out (a merge).
        /// </summary>
        public bool IsGore(int node)
        {
            if (node < 0 || node >= m_X.Count || PiecesAt(node) != 3 || m_Oneway[node] != 3) return false;
            int outs = m_Leaving[node].Count, ins = 3 - outs;
            return (ins == 1 && outs == 2) || (ins == 2 && outs == 1);
        }

        /// <summary>
        /// The motorway's exits and entries: places where a slip road meets a road that is not one, or a slip road ends
        /// within <paramref name="edge"/> metres of the map's edge. In the order the places were made.
        /// </summary>
        public List<int> ExitsAndEntries(float minX, float minZ, float maxX, float maxZ, float edge)
        {
            var found = new List<int>();
            for (int n = 0; n < m_X.Count; n++)
            {
                if (m_LinkEnds[n] == 0) continue;
                bool atEdge = m_X[n] - minX < edge || maxX - m_X[n] < edge || m_Z[n] - minZ < edge || maxZ - m_Z[n] < edge;
                if (m_RoadEnds[n] > 0 || (atEdge && m_LinkEnds[n] == 1)) found.Add(n);
            }

            return found;
        }
    }
}
