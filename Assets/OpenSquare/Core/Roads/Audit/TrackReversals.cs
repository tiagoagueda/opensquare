using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>
    /// Trains change ends (#1111): a train never U-turns at a junction, but it
    /// stops on a track and leaves the other way, so on a double-track line
    /// the two directions are one network, not two one-way chains. For the lane
    /// graph's islands, every vertex of a track running one way on a segment
    /// reaches every vertex running the other way on the same segment, and back.
    /// Without these links each one-way track of a line is its own component,
    /// lane by lane, and the audit counts every piece of a working railway as
    /// an island.
    /// </summary>
    public static class TrackReversals
    {
        /// <summary>
        /// Adds the links: <paramref name="segment"/>[v] is the segment vertex v
        /// runs along (-1 for a vertex that is not railway track), and
        /// <paramref name="ahead"/>[v] whether it runs from the segment's start
        /// to its end. Each pair is linked both ways into <paramref name="from"/>
        /// and <paramref name="to"/>, in vertex order. Returns how many links
        /// were added.
        /// </summary>
        public static int Add(IReadOnlyList<int> segment, IReadOnlyList<bool> ahead, List<int> from, List<int> to)
        {
            // Vertices by segment, in vertex order; segments in order, so the links never depend on hashing.
            var bySegment = new SortedDictionary<int, List<int>>();
            for (int v = 0; v < segment.Count; v++)
            {
                if (segment[v] < 0) continue;
                if (!bySegment.TryGetValue(segment[v], out List<int> list))
                {
                    bySegment[segment[v]] = list = new List<int>();
                }

                list.Add(v);
            }

            int added = 0;
            foreach (List<int> list in bySegment.Values)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (!ahead[list[i]]) continue;
                    for (int j = 0; j < list.Count; j++)
                    {
                        if (ahead[list[j]]) continue;
                        from.Add(list[i]);
                        to.Add(list[j]);
                        from.Add(list[j]);
                        to.Add(list[i]);
                        added += 2;
                    }
                }
            }

            return added;
        }
    }
}
