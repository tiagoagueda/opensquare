using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>
    /// Finds roads cut in two (#1238): two road ends that nothing else meets, a few metres apart, each pointing at the other, so that
    /// traffic of one would run on into the other. Each alone is a plain dead end, and OSM may end there too: where a road
    /// between them was left out, as a roundabout of a class the import was told not to take. Free of Unity.
    /// </summary>
    public sealed class FacingEnds
    {
        /// <summary>The widest gap that still reads as a road cut in two, metres.</summary>
        public const float Reach = 40f;

        /// <summary>The cosine of how far off its own heading the other end may lie, and how far from head-on the two may point: 30 degrees.</summary>
        const float Facing = 0.866f;

        /// <summary>A road's end.</summary>
        public struct End
        {
            /// <summary>The caller's number for it.</summary>
            public int Id;

            public float X, Z;

            /// <summary>Unit direction the road would go on in.</summary>
            public float OnX, OnZ;

            /// <summary>Whether traffic comes to the end, and whether traffic sets out from it.</summary>
            public bool Arrives, Leaves;
        }

        readonly List<End> m_Ends = new List<End>();

        public void Add(in End end) => m_Ends.Add(end);

        /// <summary>The pairs, the closest first and each end in one at most, with the gap between them in metres.</summary>
        public List<(End A, End B, float Gap)> Pairs()
        {
            var cells = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < m_Ends.Count; i++)
            {
                (int, int) key = CellOf(m_Ends[i]);
                if (!cells.TryGetValue(key, out List<int> list)) cells[key] = list = new List<int>(1);
                list.Add(i);
            }

            var found = new List<(int A, int B, float Gap)>();
            for (int i = 0; i < m_Ends.Count; i++)
            {
                (int cx, int cz) = CellOf(m_Ends[i]);
                for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                {
                    if (!cells.TryGetValue((x, z), out List<int> list)) continue;
                    foreach (int j in list)
                    {
                        if (j > i && Face(m_Ends[i], m_Ends[j], out float gap)) found.Add((i, j, gap));
                    }
                }
            }

            found.Sort((p, q) => p.Gap != q.Gap ? p.Gap.CompareTo(q.Gap) : p.A != q.A ? p.A.CompareTo(q.A) : p.B.CompareTo(q.B));
            var taken = new HashSet<int>();
            var pairs = new List<(End, End, float)>();
            foreach ((int a, int b, float gap) in found)
            {
                if (taken.Contains(a) || taken.Contains(b)) continue;
                taken.Add(a);
                taken.Add(b);
                pairs.Add((m_Ends[a], m_Ends[b], gap));
            }

            return pairs;
        }

        static (int, int) CellOf(in End end) => ((int)Math.Floor(end.X / Reach), (int)Math.Floor(end.Z / Reach));

        static bool Face(in End a, in End b, out float gap)
        {
            float x = b.X - a.X, z = b.Z - a.Z;
            gap = (float)Math.Sqrt(x * x + z * z);
            if (gap > Reach || !(a.Arrives && b.Leaves || b.Arrives && a.Leaves)) return false;
            if (a.OnX * b.OnX + a.OnZ * b.OnZ > -Facing) return false;
            return gap < 0.5f || (x * a.OnX + z * a.OnZ >= Facing * gap && -(x * b.OnX + z * b.OnZ) >= Facing * gap);
        }
    }
}
