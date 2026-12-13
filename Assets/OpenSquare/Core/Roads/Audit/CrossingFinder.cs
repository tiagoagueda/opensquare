using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>
    /// Every segment's centre line as a few points, in flat lists (no object per
    /// segment: a big network has half a million), with whether each point is
    /// carried (on a bridge or in a tunnel) and the segment's end nodes.
    /// </summary>
    public sealed class AuditPolylines
    {
        readonly List<float> m_X = new List<float>(), m_Y = new List<float>(), m_Z = new List<float>();
        readonly List<bool> m_Carried = new List<bool>();
        readonly List<int> m_First = new List<int> { 0 };
        readonly List<int> m_StartNode = new List<int>(), m_EndNode = new List<int>();

        public int Count => m_StartNode.Count;

        public int PointCount => m_X.Count;

        /// <summary>Adds a segment; returns its index here (they are numbered as added).</summary>
        public int Add(IReadOnlyList<AuditVec> points, IReadOnlyList<bool> carried, int startNode, int endNode)
        {
            for (int i = 0; i < points.Count; i++)
            {
                m_X.Add(points[i].X);
                m_Y.Add(points[i].Y);
                m_Z.Add(points[i].Z);
                m_Carried.Add(carried != null && i < carried.Count && carried[i]);
            }

            m_First.Add(m_X.Count);
            m_StartNode.Add(startNode);
            m_EndNode.Add(endNode);
            return m_StartNode.Count - 1;
        }

        public int First(int segment) => m_First[segment];

        public int End(int segment) => m_First[segment + 1];

        public AuditVec Point(int index) => new AuditVec(m_X[index], m_Y[index], m_Z[index]);

        public bool Carried(int index) => m_Carried[index];

        public int StartNode(int segment) => m_StartNode[segment];

        public int EndNode(int segment) => m_EndNode[segment];

        /// <summary>Whether two segments meet at a node (either end).</summary>
        public bool ShareNode(int a, int b) =>
            m_StartNode[a] == m_StartNode[b] || m_StartNode[a] == m_EndNode[b] || m_EndNode[a] == m_StartNode[b] || m_EndNode[a] == m_EndNode[b];
    }

    /// <summary>Two segments whose centre lines cross on the plan, with no node shared.</summary>
    public struct AuditCrossing
    {
        public int A, B;
        public float X, Z;

        /// <summary>The heights of the two centre lines where they cross.</summary>
        public float YA, YB;

        /// <summary>Whether each is on a bridge or in a tunnel there.</summary>
        public bool CarriedA, CarriedB;

        public float Gap => Math.Abs(YA - YB);
    }

    /// <summary>What a crossing of two segments with no shared node means.</summary>
    public enum CrossingVerdict : byte
    {
        /// <summary>Far enough apart in height to pass, or one carried over or under the other.</summary>
        Fine,

        /// <summary>On the level with neither on a structure: they cross with no junction.</summary>
        Level,

        /// <summary>Apart, but by less than the clearance a road needs under another.</summary>
        Tight,
    }

    /// <summary>
    /// Finds segments that cross on the ground plan without sharing a node
    /// (issue #1098), through a grid of square cells: each segment is filed in
    /// the cells its bounding box covers, and only segments of the same cell are
    /// compared. A crossing is reported in the one cell it lies in, so once.
    /// The work is done a few cells at a time (<see cref="Step"/>) so a game can
    /// spread it over frames.
    /// </summary>
    public sealed class CrossingFinder
    {
        readonly AuditPolylines m_Lines;
        readonly float m_Cell;
        readonly float m_MinX, m_MinZ;
        readonly int m_Columns, m_Rows;
        readonly int[] m_CellStart;
        readonly int[] m_Items;
        readonly float[] m_Box; // per segment: minX, minZ, maxX, maxZ
        int m_NextCell;

        public int CellCount => m_Columns * m_Rows;

        public int CellsDone => m_NextCell;

        public bool Done => m_NextCell >= CellCount;

        /// <summary>Pairs of segments compared so far.</summary>
        public long PairsTested { get; private set; }

        public CrossingFinder(AuditPolylines lines, float cellSize = 100f)
        {
            m_Lines = lines;
            m_Cell = Math.Max(1f, cellSize);
            int n = lines.Count;
            m_Box = new float[n * 4];
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            for (int s = 0; s < n; s++)
            {
                float bx0 = float.MaxValue, bz0 = float.MaxValue, bx1 = float.MinValue, bz1 = float.MinValue;
                for (int p = lines.First(s); p < lines.End(s); p++)
                {
                    AuditVec v = lines.Point(p);
                    if (!v.IsFinite) continue;
                    bx0 = Math.Min(bx0, v.X);
                    bz0 = Math.Min(bz0, v.Z);
                    bx1 = Math.Max(bx1, v.X);
                    bz1 = Math.Max(bz1, v.Z);
                }

                m_Box[s * 4] = bx0;
                m_Box[s * 4 + 1] = bz0;
                m_Box[s * 4 + 2] = bx1;
                m_Box[s * 4 + 3] = bz1;
                if (bx0 > bx1) continue; // no finite point
                minX = Math.Min(minX, bx0);
                minZ = Math.Min(minZ, bz0);
                maxX = Math.Max(maxX, bx1);
                maxZ = Math.Max(maxZ, bz1);
            }

            if (minX > maxX)
            {
                minX = minZ = 0f;
                maxX = maxZ = 0f;
            }

            m_MinX = minX;
            m_MinZ = minZ;
            m_Columns = (int)Math.Floor((maxX - minX) / m_Cell) + 1;
            m_Rows = (int)Math.Floor((maxZ - minZ) / m_Cell) + 1;
            m_CellStart = new int[m_Columns * m_Rows + 1];

            // Counting sort of segments into cells: count, sum, fill.
            for (int pass = 0; pass < 2; pass++)
            {
                int[] fill = pass == 1 ? (int[])m_CellStart.Clone() : null;
                for (int s = 0; s < n; s++)
                {
                    if (m_Box[s * 4] > m_Box[s * 4 + 2]) continue;
                    int c0 = Column(m_Box[s * 4]), c1 = Column(m_Box[s * 4 + 2]);
                    int r0 = Row(m_Box[s * 4 + 1]), r1 = Row(m_Box[s * 4 + 3]);
                    for (int r = r0; r <= r1; r++)
                    {
                        for (int c = c0; c <= c1; c++)
                        {
                            int cell = r * m_Columns + c;
                            if (pass == 0) m_CellStart[cell + 1]++;
                            else m_Items[fill[cell]++] = s;
                        }
                    }
                }

                if (pass == 0)
                {
                    for (int i = 1; i < m_CellStart.Length; i++) m_CellStart[i] += m_CellStart[i - 1];
                    m_Items = new int[m_CellStart[m_CellStart.Length - 1]];
                }
            }
        }

        int Column(float x) => Math.Max(0, Math.Min(m_Columns - 1, (int)Math.Floor((x - m_MinX) / m_Cell)));

        int Row(float z) => Math.Max(0, Math.Min(m_Rows - 1, (int)Math.Floor((z - m_MinZ) / m_Cell)));

        /// <summary>
        /// Compares the segments of up to <paramref name="cells"/> more cells, adding
        /// what crosses to <paramref name="found"/>. True when every cell is done.
        /// </summary>
        public bool Step(int cells, List<AuditCrossing> found)
        {
            int end = Math.Min(CellCount, m_NextCell + Math.Max(1, cells));
            for (; m_NextCell < end; m_NextCell++)
            {
                int cell = m_NextCell;
                int first = m_CellStart[cell], last = m_CellStart[cell + 1];
                if (last - first < 2) continue;
                int column = cell % m_Columns, row = cell / m_Columns;
                for (int i = first; i < last; i++)
                {
                    for (int j = i + 1; j < last; j++)
                    {
                        int a = m_Items[i], b = m_Items[j];
                        if (!BoxesOverlap(a, b) || m_Lines.ShareNode(a, b)) continue;
                        PairsTested++;
                        Compare(a, b, column, row, found);
                    }
                }
            }

            return Done;
        }

        /// <summary>Runs every cell at once (tests, small networks).</summary>
        public List<AuditCrossing> All()
        {
            var found = new List<AuditCrossing>();
            while (!Step(1 << 16, found))
            {
            }

            return found;
        }

        bool BoxesOverlap(int a, int b) =>
            m_Box[a * 4] <= m_Box[b * 4 + 2] + 0.01f && m_Box[b * 4] <= m_Box[a * 4 + 2] + 0.01f &&
            m_Box[a * 4 + 1] <= m_Box[b * 4 + 3] + 0.01f && m_Box[b * 4 + 1] <= m_Box[a * 4 + 3] + 0.01f;

        void Compare(int a, int b, int column, int row, List<AuditCrossing> found)
        {
            for (int p = m_Lines.First(a); p < m_Lines.End(a) - 1; p++)
            {
                AuditVec p1 = m_Lines.Point(p), p2 = m_Lines.Point(p + 1);
                for (int q = m_Lines.First(b); q < m_Lines.End(b) - 1; q++)
                {
                    AuditVec q1 = m_Lines.Point(q), q2 = m_Lines.Point(q + 1);
                    if (!AuditGeometry.IntersectXZ(p1, p2, q1, q2, out float s, out float t)) continue;
                    float x = p1.X + (p2.X - p1.X) * s, z = p1.Z + (p2.Z - p1.Z) * s;
                    if (Column(x) != column || Row(z) != row) continue; // another cell reports it
                    found.Add(new AuditCrossing
                    {
                        A = a,
                        B = b,
                        X = x,
                        Z = z,
                        YA = p1.Y + (p2.Y - p1.Y) * s,
                        YB = q1.Y + (q2.Y - q1.Y) * t,
                        CarriedA = m_Lines.Carried(p) || m_Lines.Carried(p + 1),
                        CarriedB = m_Lines.Carried(q) || m_Lines.Carried(q + 1),
                    });
                    return; // one finding per pair and cell is enough
                }
            }
        }

        /// <summary>
        /// What a crossing means: within <paramref name="levelGap"/> metres in
        /// height and neither carried, they cross on the level with no junction;
        /// apart by less than <paramref name="clearance"/> (what the lower one needs
        /// over it, a deck included), they are too close to pass; otherwise fine.
        /// </summary>
        public static CrossingVerdict Judge(in AuditCrossing crossing, float levelGap, float clearance)
        {
            float gap = crossing.Gap;
            if (gap < levelGap) return crossing.CarriedA || crossing.CarriedB ? CrossingVerdict.Tight : CrossingVerdict.Level;
            return gap < clearance ? CrossingVerdict.Tight : CrossingVerdict.Fine;
        }
    }

    /// <summary>Segments that join the same two nodes and run along each other: one is a copy of the other.</summary>
    public static class DuplicateSegments
    {
        /// <summary>
        /// Pairs of segments with the same two end nodes (either way round) whose
        /// middles lie within <paramref name="tolerance"/> metres on the plan.
        /// </summary>
        public static List<(int a, int b)> Find(IReadOnlyList<int> startNode, IReadOnlyList<int> endNode, IReadOnlyList<float> midX,
            IReadOnlyList<float> midZ, float tolerance)
        {
            int n = startNode.Count;
            var keys = new long[n];
            var order = new int[n];
            for (int i = 0; i < n; i++)
            {
                long lo = Math.Min(startNode[i], endNode[i]), hi = Math.Max(startNode[i], endNode[i]);
                keys[i] = (lo << 32) | (hi & 0xffffffffL);
                order[i] = i;
            }

            Array.Sort(keys, order);
            var pairs = new List<(int a, int b)>();
            float tol2 = tolerance * tolerance;
            for (int i = 0; i < n;)
            {
                int j = i + 1;
                while (j < n && keys[j] == keys[i]) j++;
                for (int x = i; x < j; x++)
                {
                    for (int y = x + 1; y < j; y++)
                    {
                        int a = Math.Min(order[x], order[y]), b = Math.Max(order[x], order[y]);
                        float dx = midX[a] - midX[b], dz = midZ[a] - midZ[b];
                        if (dx * dx + dz * dz <= tol2) pairs.Add((a, b));
                    }
                }

                i = j;
            }

            return pairs;
        }
    }
}
