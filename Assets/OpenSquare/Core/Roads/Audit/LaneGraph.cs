using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>What the audit says about one strongly connected component of the lane graph.</summary>
    public struct LaneComponent
    {
        /// <summary>How many vertices (lanes, or a lane driven one way) it has.</summary>
        public int Size;

        /// <summary>Its lowest vertex: where to point at it.</summary>
        public int First;

        /// <summary>Some lane of it leads out of it (traffic can leave it).</summary>
        public bool Leaves;

        /// <summary>Some lane outside leads into it (traffic can reach it).</summary>
        public bool Entered;

        /// <summary>"isolated" (no way in or out), "sink" (in but not out), "source" (out but not in), or "through".</summary>
        public string Shape => Leaves ? (Entered ? "through" : "source") : (Entered ? "sink" : "isolated");
    }

    /// <summary>
    /// A directed graph stored as compressed rows (the edges leaving vertex v are
    /// <c>Target[Start[v] .. Start[v + 1])</c>), with Tarjan's strongly connected
    /// components done without recursion: a lane graph has a million vertices.
    /// </summary>
    public sealed class DirectedGraph
    {
        readonly int[] m_Start;
        readonly int[] m_Target;

        public int VertexCount { get; }

        public int EdgeCount => m_Target.Length;

        /// <summary>The graph of <paramref name="vertexCount"/> vertices and the edges from[i] → to[i]; edges to or from outside the range are dropped.</summary>
        public DirectedGraph(int vertexCount, IReadOnlyList<int> from, IReadOnlyList<int> to)
        {
            VertexCount = vertexCount;
            m_Start = new int[vertexCount + 1];
            int kept = 0;
            for (int i = 0; i < from.Count; i++)
            {
                if (!Inside(from[i]) || !Inside(to[i])) continue;
                m_Start[from[i] + 1]++;
                kept++;
            }

            for (int v = 0; v < vertexCount; v++) m_Start[v + 1] += m_Start[v];
            m_Target = new int[kept];
            var fill = (int[])m_Start.Clone();
            for (int i = 0; i < from.Count; i++)
            {
                if (!Inside(from[i]) || !Inside(to[i])) continue;
                m_Target[fill[from[i]]++] = to[i];
            }
        }

        bool Inside(int v) => v >= 0 && v < VertexCount;

        public int OutDegree(int v) => m_Start[v + 1] - m_Start[v];

        /// <summary>
        /// The strongly connected component of each vertex (numbered from 0 in
        /// the order Tarjan's algorithm closes them), and how many there are.
        /// </summary>
        public int[] StronglyConnected(out int count)
        {
            int n = VertexCount;
            var component = new int[n];
            var index = new int[n];
            var low = new int[n];
            var onStack = new bool[n];
            var stack = new int[n];
            var callVertex = new int[n];
            var callEdge = new int[n];
            for (int v = 0; v < n; v++)
            {
                index[v] = -1;
                component[v] = -1;
            }

            int next = 0, sp = 0;
            count = 0;
            for (int root = 0; root < n; root++)
            {
                if (index[root] != -1) continue;
                int cp = 0;
                index[root] = low[root] = next++;
                stack[sp++] = root;
                onStack[root] = true;
                callVertex[cp] = root;
                callEdge[cp] = m_Start[root];
                cp++;
                while (cp > 0)
                {
                    int v = callVertex[cp - 1];
                    int e = callEdge[cp - 1];
                    if (e < m_Start[v + 1])
                    {
                        callEdge[cp - 1] = e + 1;
                        int w = m_Target[e];
                        if (index[w] == -1)
                        {
                            index[w] = low[w] = next++;
                            stack[sp++] = w;
                            onStack[w] = true;
                            callVertex[cp] = w;
                            callEdge[cp] = m_Start[w];
                            cp++;
                        }
                        else if (onStack[w] && index[w] < low[v])
                        {
                            low[v] = index[w];
                        }

                        continue;
                    }

                    if (low[v] == index[v])
                    {
                        int w;
                        do
                        {
                            w = stack[--sp];
                            onStack[w] = false;
                            component[w] = count;
                        }
                        while (w != v);
                        count++;
                    }

                    cp--;
                    if (cp > 0)
                    {
                        int u = callVertex[cp - 1];
                        if (low[v] < low[u]) low[u] = low[v];
                    }
                }
            }

            return component;
        }

        /// <summary>Each component's size, lowest vertex, and whether edges leave it or enter it.</summary>
        public LaneComponent[] Describe(int[] component, int count)
        {
            var result = new LaneComponent[count];
            for (int c = 0; c < count; c++) result[c].First = int.MaxValue;
            for (int v = 0; v < VertexCount; v++)
            {
                int c = component[v];
                result[c].Size++;
                if (v < result[c].First) result[c].First = v;
                for (int e = m_Start[v]; e < m_Start[v + 1]; e++)
                {
                    int d = component[m_Target[e]];
                    if (d == c) continue;
                    result[c].Leaves = true;
                    result[d].Entered = true;
                }
            }

            return result;
        }

        /// <summary>
        /// A breadth-first search from all of <paramref name="sources"/> at once (#1240): for each vertex, the source it
        /// was first reached from (a source is its own), -1 for a vertex none reaches. Sources are taken in the order
        /// given and edges in their stored order, so the answer is the same every run.
        /// </summary>
        public int[] ReachFrom(IReadOnlyList<int> sources)
        {
            var root = new int[VertexCount];
            for (int v = 0; v < root.Length; v++) root[v] = -1;
            var queue = new int[VertexCount];
            int head = 0, tail = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                int s = sources[i];
                if (!Inside(s) || root[s] >= 0) continue;
                root[s] = s;
                queue[tail++] = s;
            }

            while (head < tail)
            {
                int v = queue[head++];
                for (int e = m_Start[v]; e < m_Start[v + 1]; e++)
                {
                    int w = m_Target[e];
                    if (root[w] >= 0) continue;
                    root[w] = root[v];
                    queue[tail++] = w;
                }
            }

            return root;
        }

        /// <summary>The index of the biggest component (the lowest index among equals), or -1 for none.</summary>
        public static int Largest(LaneComponent[] components)
        {
            int best = -1;
            for (int c = 0; c < components.Length; c++)
            {
                if (best < 0 || components[c].Size > components[best].Size) best = c;
            }

            return best;
        }
    }
}
