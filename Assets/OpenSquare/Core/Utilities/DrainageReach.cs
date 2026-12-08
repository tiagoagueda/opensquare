using System.Collections.Generic;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// Where water put in at one node of a drainage network can end up
    /// (issue #571): along gravity pipes either way (they run whichever way
    /// the water stands), but through pumps and rising mains only from their
    /// inlet to their outlet.
    /// </summary>
    public static class DrainageReach
    {
        /// <summary>The outlets (their indices in <see cref="DrainageGraph.Outlets"/>, in order) that water from <paramref name="from"/> can reach.</summary>
        public static List<int> OutletsFrom(DrainageGraph graph, int from)
        {
            var result = new List<int>();
            if (graph == null || from < 0 || from >= graph.Nodes.Count)
            {
                return result;
            }

            var next = new List<int>[graph.Nodes.Count];
            for (int i = 0; i < graph.Pipes.Count; i++)
            {
                DrainPipe p = graph.Pipes[i];
                if (p.A < 0 || p.B < 0 || p.A >= next.Length || p.B >= next.Length)
                {
                    continue;
                }

                (next[p.A] ??= new List<int>()).Add(p.B);
                if (!p.Pump && !p.Rising)
                {
                    (next[p.B] ??= new List<int>()).Add(p.A);
                }
            }

            var seen = new bool[graph.Nodes.Count];
            var queue = new Queue<int>();
            seen[from] = true;
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                int n = queue.Dequeue();
                if (next[n] == null)
                {
                    continue;
                }

                foreach (int m in next[n])
                {
                    if (!seen[m])
                    {
                        seen[m] = true;
                        queue.Enqueue(m);
                    }
                }
            }

            for (int i = 0; i < graph.Outlets.Count; i++)
            {
                int node = graph.Outlets[i].Node;
                if (node >= 0 && node < seen.Length && seen[node])
                {
                    result.Add(i);
                }
            }

            return result;
        }
    }
}
