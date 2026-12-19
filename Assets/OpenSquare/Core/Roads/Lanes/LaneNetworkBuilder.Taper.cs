// A lane that ends along an imported motorway merges over the taper before the node (#1251). OpenSquare's own (MIT).

using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class LaneNetworkBuilder
    {
        /// <summary>
        /// Where two pieces of an imported motorway or trunk road meet and the road drops a lane
        /// (<see cref="LaneTaper.Applies"/>), the turns of the lanes that end (<see cref="NetTurn.LaneEnds"/>): of
        /// the lanes in that run on into one lane out (the pairs <paramref name="wanted"/>, by place across the road),
        /// all but the one that goes on. That one is the lane in line with it: the innermost where the lanes out go on
        /// beyond it, else the nearest across the road (a tie to the one away from the kerb, as the extra lane is laid
        /// at the kerb). Routes then change lanes along the taper before the node rather than take those turns.
        /// Returns positions in the in lanes' order.
        /// </summary>
        static HashSet<int> EndingLanes(List<(int from, int to)> wanted, float[] ls, float[] ld, bool kerbHigh)
        {
            HashSet<int> ends = null;
            int m = ld.Length;
            for (int j = 0; j < m; j++)
            {
                int lo = int.MaxValue, hi = -1, count = 0;
                foreach (var (f, t) in wanted)
                {
                    if (t != j) continue;
                    lo = math.min(lo, f);
                    hi = math.max(hi, f);
                    count++;
                }

                if (count < 2) continue;
                int goesOn;
                if (m > 1 && j == 0) goesOn = hi; // the extra lanes lie beyond the first lane out
                else if (m > 1 && j == m - 1) goesOn = lo; // or beyond the last
                else
                {
                    goesOn = -1;
                    float best = float.MaxValue;
                    foreach (var (f, t) in wanted)
                    {
                        if (t != j) continue;
                        float d = math.abs(ls[f] - ld[j]);
                        bool tie = math.abs(d - best) <= InLineTie;
                        if (d < best - InLineTie || tie && (kerbHigh ? f < goesOn : f > goesOn))
                        {
                            best = math.min(best, d);
                            goesOn = f;
                        }
                    }
                }

                foreach (var (f, t) in wanted)
                {
                    if (t != j || f == goesOn) continue;
                    ends ??= new HashSet<int>();
                    ends.Add(f);
                }
            }

            return ends;
        }

        /// <summary>Marks the turns of a group whose lane in ends (<see cref="EndingLanes"/>) in <paramref name="input"/>, in place.</summary>
        static void MarkEndingLanes(List<(NetTurn turn, int srcArm, int dstArm)> input, List<int> group, List<int> src, HashSet<int> ends)
        {
            if (ends == null) return;
            foreach (int i in group)
            {
                var t = input[i];
                if (!ends.Contains(src.IndexOf(t.turn.From))) continue;
                t.turn.LaneEnds = true;
                input[i] = t;
            }
        }
    }
}
