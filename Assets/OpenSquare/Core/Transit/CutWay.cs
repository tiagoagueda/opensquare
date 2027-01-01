using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Whether a line's cut way goes over a road or track closed for a disaster's repair (#1816), so that the repair opens it
    /// again: the shortest way there, over everything that is built, uses one. A line cut because a road was taken away is
    /// not told to wait for a repair elsewhere. Pure; for the news only.
    /// </summary>
    public static class CutWay
    {
        /// <summary>A stretch of road or track between two nodes.</summary>
        public struct Stretch
        {
            public int A, B;
            public float Metres;

            /// <summary>Closed, in whole or in part, for the repair of a disaster's damage.</summary>
            public bool Damaged;
        }

        /// <summary><paramref name="from"/> and <paramref name="to"/>: the places in the list of the stretches the two ends stand on, -1 for none.</summary>
        public static bool ThroughDamage(IReadOnlyList<Stretch> stretches, int from, int to)
        {
            if (from < 0 || to < 0) return false;
            if (stretches[from].Damaged || stretches[to].Damaged) return true;
            if (from == to) return false;
            var at = new Dictionary<int, List<int>>();
            void Join(int node, int stretch)
            {
                if (!at.TryGetValue(node, out List<int> there)) at[node] = there = new List<int>();
                there.Add(stretch);
            }

            for (int i = 0; i < stretches.Count; i++)
            {
                Join(stretches[i].A, i);
                Join(stretches[i].B, i);
            }

            // Shortest way first; of ways as long, the lower node.
            var best = new Dictionary<int, (float metres, bool damaged)>();
            var open = new SortedSet<(float metres, int node)>();
            void Reach(int node, float metres, bool damaged)
            {
                if (best.TryGetValue(node, out (float metres, bool damaged) had))
                {
                    if (had.metres <= metres) return;
                    open.Remove((had.metres, node));
                }

                best[node] = (metres, damaged);
                open.Add((metres, node));
            }

            Reach(stretches[from].A, 0f, false);
            Reach(stretches[from].B, 0f, false);
            while (open.Count > 0)
            {
                (float metres, int node) = open.Min;
                open.Remove((metres, node));
                bool damaged = best[node].damaged;
                if (node == stretches[to].A || node == stretches[to].B) return damaged;
                foreach (int i in at[node])
                {
                    CutWay.Stretch s = stretches[i];
                    Reach(s.A == node ? s.B : s.A, metres + s.Metres, damaged || s.Damaged);
                }
            }

            return false;
        }
    }
}
