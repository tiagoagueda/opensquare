using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// One bridged piece of road or track, as <see cref="BridgeStretches"/> sees it: the junctions at its ends, whether
    /// its deck reaches them, the way it leaves each, and the piece that carries it when it is a second deck. Plain data.
    /// </summary>
    public struct BridgePiece
    {
        /// <summary>The junctions at its ends, any numbers that tell them apart.</summary>
        public int Start, End;

        /// <summary>Whether a span runs right up to the start, to the end: the bridge may go on past the junction there.</summary>
        public bool ReachesStart, ReachesEnd;

        /// <summary>The way it leaves the junction at its start, and at its end, on the map (unit vectors).</summary>
        public double StartX, StartZ, EndX, EndZ;

        /// <summary>The piece whose structure carries this deck, or -1 for a piece on its own structure.</summary>
        public int Carrier;
    }

    /// <summary>
    /// Which bridged pieces make one bridge (#1765): decks that run into each other end to end at a junction, and the
    /// decks a structure carries. Where only two decks meet they are one bridge whatever the bend; where more do (a slip
    /// road leaving a viaduct) those that run straight on are, and the slip road is a bridge of its own. Pure and
    /// deterministic: pieces are taken in the order given.
    /// </summary>
    public static class BridgeStretches
    {
        /// <summary>The cosine of the most two decks may bend to run on into each other where a third meets them: 45 degrees.</summary>
        public const double StraightOn = 0.7071;

        /// <summary>For each piece, the least index among the pieces of its bridge.</summary>
        public static int[] Group(IReadOnlyList<BridgePiece> pieces)
        {
            int n = pieces?.Count ?? 0;
            var root = new int[n];
            for (int i = 0; i < n; i++) root[i] = i;

            var at = new Dictionary<int, List<(int piece, double x, double z)>>();
            var nodes = new List<int>();
            void Reach(int node, int piece, double x, double z)
            {
                if (!at.TryGetValue(node, out List<(int, double, double)> arms))
                {
                    at[node] = arms = new List<(int, double, double)>();
                    nodes.Add(node);
                }

                arms.Add((piece, x, z));
            }

            for (int i = 0; i < n; i++)
            {
                BridgePiece p = pieces[i];
                if (p.ReachesStart) Reach(p.Start, i, p.StartX, p.StartZ);
                if (p.ReachesEnd) Reach(p.End, i, p.EndX, p.EndZ);
                if (p.Carrier >= 0 && p.Carrier < n) Join(root, i, p.Carrier);
            }

            foreach (int node in nodes)
            {
                List<(int piece, double x, double z)> arms = at[node];
                if (arms.Count == 2)
                {
                    Join(root, arms[0].piece, arms[1].piece);
                    continue;
                }

                // The straightest pair first, each arm in one pair at most.
                var free = new bool[arms.Count];
                for (int i = 0; i < free.Length; i++) free[i] = true;
                while (true)
                {
                    int a = -1, b = -1;
                    double best = -StraightOn;
                    for (int i = 0; i < arms.Count; i++)
                    for (int j = i + 1; j < arms.Count; j++)
                    {
                        if (!free[i] || !free[j]) continue;
                        double dot = arms[i].x * arms[j].x + arms[i].z * arms[j].z;
                        if (dot < best - 1e-9) (a, b, best) = (i, j, dot);
                    }

                    if (a < 0) break;
                    free[a] = free[b] = false;
                    Join(root, arms[a].piece, arms[b].piece);
                }
            }

            for (int i = 0; i < n; i++) root[i] = Root(root, i);
            return root;
        }

        static int Root(int[] root, int i)
        {
            while (root[i] != i) i = root[i] = root[root[i]];
            return i;
        }

        static void Join(int[] root, int a, int b)
        {
            a = Root(root, a);
            b = Root(root, b);
            root[Math.Max(a, b)] = Math.Min(a, b);
        }
    }
}
