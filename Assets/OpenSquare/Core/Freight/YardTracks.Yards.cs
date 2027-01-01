using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// Sorting yards among a city's tracks (#1364): the tracks with roles that belong together though nothing stands beside
    /// them. The points at a yard's ends are mostly ordinary track, so its tracks are followed over a short piece of that.
    /// </summary>
    public sealed partial class YardTracks
    {
        /// <summary>The most ordinary track between two tracks of one yard, metres: the points at its ends, or the lead from its arrival tracks to the hump. An estimate.</summary>
        public const float LadderReach = 300f;

        /// <summary>Whether wagons are sorted on a track of a role: a yard is found by such a one.</summary>
        public static bool IsSorting(FreightTrackRole role) =>
            role == FreightTrackRole.Arrival || role == FreightTrackRole.Departure || role == FreightTrackRole.Bowl || role == FreightTrackRole.Hump;

        /// <summary>The tracks with roles that lie together, joined to each other or by no more than <see cref="LadderReach"/> of ordinary freight track; each group and the groups in id order.</summary>
        public List<List<long>> Groups()
        {
            List<List<int>> joined = Joined(a => a.Role != FreightTrackRole.None);
            var of = new Dictionary<int, int>();
            var root = new int[joined.Count];
            for (int k = 0; k < joined.Count; k++)
            {
                root[k] = k;
                foreach (int i in joined[k]) of[i] = k;
            }

            for (int k = 0; k < joined.Count; k++) Near(k);

            var groups = new List<List<long>>();
            var at = new Dictionary<int, List<long>>();
            for (int k = 0; k < joined.Count; k++)
            {
                int first = Root(k);
                if (!at.TryGetValue(first, out List<long> group)) groups.Add(at[first] = group = new List<long>());
                foreach (int i in joined[k]) group.Add(m_Arcs[i].Segment);
            }

            foreach (List<long> group in groups) group.Sort();
            return groups;

            int Root(int k)
            {
                while (root[k] != k) k = root[k];
                return k;
            }

            // Joins to these tracks all those that ordinary track leads to within reach, in centimetres so that every machine agrees.
            void Near(int k)
            {
                var least = new Dictionary<long, long>();
                var open = new SortedSet<(long cm, long node)>();
                foreach (int i in joined[k])
                {
                    Reach(m_Arcs[i].Start, 0);
                    Reach(m_Arcs[i].End, 0);
                }

                while (open.Count > 0)
                {
                    (long cm, long node) = open.Min;
                    open.Remove((cm, node));
                    foreach (int i in m_At[node])
                    {
                        YardArc a = m_Arcs[i];
                        if (of.TryGetValue(i, out int other))
                        {
                            int x = Root(k), y = Root(other);
                            root[Math.Max(x, y)] = Math.Min(x, y);
                        }
                        else if (a.Freight)
                        {
                            Reach(a.Start == node ? a.End : a.Start, cm + (long)Math.Round(Math.Max(0.0, a.Metres) * 100.0));
                        }
                    }
                }

                void Reach(long node, long cm)
                {
                    if (cm > (long)(LadderReach * 100f) || (least.TryGetValue(node, out long had) && had <= cm)) return;
                    if (least.ContainsKey(node)) open.Remove((had, node));
                    least[node] = cm;
                    open.Add((cm, node));
                }
            }
        }

        /// <summary>
        /// Gives each sorting yard the tracks of its group that no terminal has yet (<paramref name="own"/>, from
        /// <see cref="TracksOf"/>), but for loading tracks and sidings, which wait for a place of their own. Of two yards in one group the
        /// lower number has them.
        /// </summary>
        /// <param name="yards">The track each yard is found by, and its terminal's number.</param>
        public void GiveYards(Dictionary<int, List<long>> own, IReadOnlyCollection<(long segment, int terminal)> yards)
        {
            if (yards.Count == 0) return;
            HashSet<long> taken = Taken(own);
            foreach (List<long> group in Groups())
            {
                int terminal = 0;
                foreach ((long segment, int number) in yards)
                {
                    if ((terminal == 0 || number < terminal) && group.BinarySearch(segment) >= 0) terminal = number;
                }

                if (terminal == 0) continue;
                if (!own.TryGetValue(terminal, out List<long> list)) own[terminal] = list = new List<long>();
                foreach (long segment in group)
                {
                    if (!taken.Contains(segment) && !Loads(m_Arcs[m_IndexOf[segment]].Role)) list.Add(segment);
                }

                list.Sort();
            }
        }

        /// <summary>
        /// The groups that are sorting yards of nobody: an arrival track and one to sort onto, no loading track or siding among
        /// them, and none a terminal has (<paramref name="own"/>). Each by its arrival track with the lowest id.
        /// </summary>
        public List<long> NewYards(Dictionary<int, List<long>> own)
        {
            var found = new List<long>();
            HashSet<long> taken = Taken(own);
            foreach (List<long> group in Groups())
            {
                long arrival = 0;
                bool onto = false, others = false;
                foreach (long segment in group)
                {
                    FreightTrackRole role = m_Arcs[m_IndexOf[segment]].Role;
                    if (role == FreightTrackRole.Arrival && arrival == 0) arrival = segment;
                    onto |= role == FreightTrackRole.Departure || role == FreightTrackRole.Bowl;
                    others |= Loads(role) || taken.Contains(segment);
                }

                if (arrival != 0 && onto && !others) found.Add(arrival);
            }

            return found;
        }

        static bool Loads(FreightTrackRole role) => role == FreightTrackRole.Loading || role == FreightTrackRole.Siding || role == FreightTrackRole.Loop;

        static HashSet<long> Taken(Dictionary<int, List<long>> own)
        {
            var taken = new HashSet<long>();
            foreach (KeyValuePair<int, List<long>> t in own) taken.UnionWith(t.Value);
            return taken;
        }
    }
}
