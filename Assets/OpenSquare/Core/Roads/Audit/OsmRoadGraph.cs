using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>
    /// OpenStreetMap's roads as the import read them, joined where their ends meet (#1188): which places a car
    /// can drive between by OSM's one-way rules, and where the motorway's slip roads meet a road that is not
    /// one (its exits and entries). The junction pass asks it whether OSM joins two exits the game has no
    /// route between. Plain C#, tested without Unity.
    /// </summary>
    public sealed class OsmRoadGraph
    {
        /// <summary>Ends nearer each other than this, metres, are one place.</summary>
        readonly float m_Snap;

        readonly Dictionary<long, List<int>> m_Cells = new Dictionary<long, List<int>>();
        readonly List<float> m_X = new List<float>(), m_Z = new List<float>();
        readonly List<List<int>> m_Out = new List<List<int>>();
        readonly List<int> m_LinkEnds = new List<int>(), m_RoadEnds = new List<int>();

        public OsmRoadGraph(float snap = 1.5f)
        {
            m_Snap = Math.Max(0.01f, snap);
        }

        public int NodeCount => m_X.Count;

        public float X(int node) => m_X[node];

        public float Z(int node) => m_Z[node];

        long Cell(float x, float z) => ((long)Math.Floor(z / m_Snap) << 32) ^ ((long)Math.Floor(x / m_Snap) & 0xffffffffL);

        /// <summary>The place at (x, z), made when there is none within the snap distance.</summary>
        public int Node(float x, float z)
        {
            int found = Nearest(x, z, m_Snap);
            if (found >= 0) return found;
            int id = m_X.Count;
            m_X.Add(x);
            m_Z.Add(z);
            m_Out.Add(new List<int>(2));
            m_LinkEnds.Add(0);
            m_RoadEnds.Add(0);
            long key = Cell(x, z);
            if (!m_Cells.TryGetValue(key, out List<int> list)) m_Cells[key] = list = new List<int>(1);
            list.Add(id);
            return id;
        }

        /// <summary>
        /// Adds one piece of road from (ax, az) to (dx, dz): driven that way when <paramref name="forward"/>, the other
        /// when <paramref name="backward"/>. <paramref name="link"/> for a slip road (a motorway or trunk road's <c>_link</c>).
        /// </summary>
        public void Add(float ax, float az, float dx, float dz, bool forward, bool backward, bool link)
        {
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

            if (a == d) return;
            if (forward && !m_Out[a].Contains(d)) m_Out[a].Add(d);
            if (backward && !m_Out[d].Contains(a)) m_Out[d].Add(a);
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

        /// <summary>Every place a car can reach from <paramref name="from"/> by OSM's roads and their one-way rules.</summary>
        public bool[] Reach(int from)
        {
            var seen = new bool[m_X.Count];
            if (from < 0 || from >= seen.Length) return seen;
            var stack = new Stack<int>();
            stack.Push(from);
            seen[from] = true;
            while (stack.Count > 0)
            {
                int n = stack.Pop();
                foreach (int m in m_Out[n])
                {
                    if (seen[m]) continue;
                    seen[m] = true;
                    stack.Push(m);
                }
            }

            return seen;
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
