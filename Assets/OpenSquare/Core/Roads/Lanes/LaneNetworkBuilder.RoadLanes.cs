// Road lanes run on in order where two roads meet (#1251). OpenSquare's own (MIT); not from A/B Street.

using System.Collections.Generic;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class LaneNetworkBuilder
    {
        /// <summary>Lanes nearer than this across the road, metres, count as equally near.</summary>
        const float InLineTie = 0.1f;

        /// <summary>
        /// Where only two roads meet, a car lane runs on into the lane across from it, in order, and no two lanes of one
        /// approach cross (#1251): lane i in to lane i out where the counts match; where the road gains a lane the extra lane
        /// is fed from its neighbour, where it drops one that lane merges into its neighbour. The lanes are laid side by side
        /// by their place across the road (a gained or dropped lane goes where the lane edges say, else on the kerb side:
        /// the right where traffic keeps right, mirrored for left-hand traffic). Lane changes happen along the road, not here.
        /// A pair of arms whose wanted turns are not all possible (lane rules, vehicle masks) is left as it was, and its key is
        /// not in <paramref name="handled"/>; RemoveMergingTurns thins those. Tracks and walking lanes are left alone.
        /// </summary>
        static List<(NetTurn turn, int srcArm, int dstArm)> MatchRoadLanesInLine(List<(NetTurn turn, int srcArm, int dstArm)> input,
            List<NetLane> lanes, List<ArmInfo> armList, TrafficSide side, out HashSet<long> handled)
        {
            handled = null;
            if (armList.Count != 2)
            {
                return input;
            }

            static bool Road(LaneType t) => t == LaneType.Driving || t == LaneType.Bus;
            var groups = new SortedDictionary<long, List<int>>();
            for (int i = 0; i < input.Count; i++)
            {
                var t = input[i];
                if (t.srcArm == t.dstArm || !Road(lanes[t.turn.From].Type) || !Road(lanes[t.turn.To].Type))
                {
                    continue;
                }

                long key = ((long)t.srcArm << 32) | (uint)t.dstArm;
                if (!groups.TryGetValue(key, out var group))
                {
                    groups[key] = group = new List<int>();
                }

                group.Add(i);
            }

            var drop = new HashSet<int>();
            foreach (var pair in groups)
            {
                List<int> group = pair.Value;
                var src = new List<int>();
                var dst = new List<int>();
                var present = new HashSet<(int, int)>();
                foreach (int i in group)
                {
                    int from = input[i].turn.From, to = input[i].turn.To;
                    if (!src.Contains(from)) src.Add(from);
                    if (!dst.Contains(to)) dst.Add(to);
                    present.Add((from, to));
                }

                ArmInfo srcArm = armList[input[group[0]].srcArm], dstArm = armList[input[group[0]].dstArm];
                src.Sort((a, b) => Lateral(lanes[a], srcArm, true).CompareTo(Lateral(lanes[b], srcArm, true)));
                dst.Sort((a, b) => Lateral(lanes[a], dstArm, false).CompareTo(Lateral(lanes[b], dstArm, false)));
                var ls = new float[src.Count];
                var ld = new float[dst.Count];
                for (int k = 0; k < ls.Length; k++) ls[k] = Lateral(lanes[src[k]], srcArm, true);
                for (int k = 0; k < ld.Length; k++) ld[k] = Lateral(lanes[dst[k]], dstArm, false);

                // Side by side: a lane that is gained or dropped goes to the kerb side unless the lane edges say otherwise.
                // The kerb is on the right of the way of travel where traffic keeps right.
                bool kerbHigh = side != TrafficSide.Left;
                var wanted = InLineByKind(lanes, src, dst, ls, ld, kerbHigh);
                bool all = true;
                foreach (var (pf, pt) in wanted)
                {
                    if (!present.Contains((src[pf], dst[pt])))
                    {
                        all = false;
                        break;
                    }
                }

                if (!all)
                {
                    continue;
                }

                var keep = new HashSet<(int, int)>();
                foreach (var (pf, pt) in wanted) keep.Add((src[pf], dst[pt]));
                // A lane that ends along an imported motorway merges over the taper before the node (#1251, LaneNetworkBuilder.Taper.cs).
                if (LaneTaper.Applies(srcArm.Section, dstArm.Section)) MarkEndingLanes(input, group, src, EndingLanes(wanted, ls, ld, kerbHigh));
                foreach (int i in group)
                {
                    if (!keep.Contains((input[i].turn.From, input[i].turn.To))) drop.Add(i);
                }

                handled ??= new HashSet<long>();
                handled.Add(pair.Key);
            }

            if (drop.Count == 0)
            {
                return input;
            }

            var result = new List<(NetTurn, int, int)>(input.Count - drop.Count);
            for (int i = 0; i < input.Count; i++)
            {
                if (!drop.Contains(i)) result.Add(input[i]);
            }

            return result;
        }

        /// <summary>
        /// <see cref="InLinePairs"/> for a road's lanes by kind: driving lanes run on in order into driving lanes, bus lanes
        /// into bus lanes. A bus lane that ends joins the driving lane nearest it across the road; one that begins is fed
        /// from the nearest driving lane, so every driving lane has a driving lane feeding it.
        /// </summary>
        static List<(int from, int to)> InLineByKind(List<NetLane> lanes, List<int> src, List<int> dst, float[] ls, float[] ld, bool kerbHigh)
        {
            var drvS = new List<int>();
            var busS = new List<int>();
            var drvD = new List<int>();
            var busD = new List<int>();
            for (int k = 0; k < src.Count; k++) (lanes[src[k]].Type == LaneType.Driving ? drvS : busS).Add(k);
            for (int k = 0; k < dst.Count; k++) (lanes[dst[k]].Type == LaneType.Driving ? drvD : busD).Add(k);
            if (drvS.Count == 0 || drvD.Count == 0)
            {
                return InLinePairs(ls, ld, kerbHigh);
            }

            var result = new List<(int, int)>();
            AddMapped(result, drvS, drvD, ls, ld, kerbHigh);
            if (busS.Count > 0 && busD.Count > 0)
            {
                AddMapped(result, busS, busD, ls, ld, kerbHigh);
            }
            else
            {
                foreach (int a in busS) result.Add((a, Nearest(drvD, ld, ls[a])));
                foreach (int b in busD) result.Add((Nearest(drvS, ls, ld[b]), b));
            }

            return result;
        }

        static void AddMapped(List<(int, int)> result, List<int> from, List<int> to, float[] ls, float[] ld, bool kerbHigh)
        {
            var a = new float[from.Count];
            var b = new float[to.Count];
            for (int k = 0; k < a.Length; k++) a[k] = ls[from[k]];
            for (int k = 0; k < b.Length; k++) b[k] = ld[to[k]];
            foreach (var (i, j) in InLinePairs(a, b, kerbHigh)) result.Add((from[i], to[j]));
        }

        /// <summary>The one of <paramref name="among"/> (indices into <paramref name="places"/>) nearest a place across the road; the first on a tie.</summary>
        static int Nearest(List<int> among, float[] places, float at)
        {
            int best = among[0];
            foreach (int k in among)
            {
                if (math.abs(places[k] - at) < math.abs(places[best] - at) - 1e-4f) best = k;
            }

            return best;
        }

        /// <summary>
        /// The pairs (lane in, lane out), by place in order across the road, that run lanes on without crossing: every lane
        /// in and out is in at least one, and as many lanes in as out are matched one to one, side by side.
        /// <paramref name="ls"/> and <paramref name="ld"/> are the lanes' places across the road (metres to the right of
        /// their way of travel) in order. The shift of the shorter set along the longer is the one that puts its lanes
        /// nearest their partners; a tie goes to the kerb side (<paramref name="kerbHigh"/>: the last lanes).
        /// </summary>
        internal static List<(int from, int to)> InLinePairs(float[] ls, float[] ld, bool kerbHigh)
        {
            int n = ls.Length, m = ld.Length;
            var pairs = new List<(int, int)>();
            if (n == 0 || m == 0)
            {
                return pairs;
            }

            int extra = System.Math.Abs(n - m);
            int bestShift = 0;
            float bestCost = float.MaxValue;
            for (int k = 0; k <= extra; k++)
            {
                // Kerb side first: the gain or drop at the kerb is shift 0 where the kerb is the high end.
                int shift = kerbHigh ? k : extra - k;
                float cost = 0f;
                int matched = System.Math.Min(n, m);
                for (int i = 0; i < matched; i++)
                {
                    cost += n <= m ? math.abs(ls[i] - ld[i + shift]) : math.abs(ls[i + shift] - ld[i]);
                }

                if (cost < bestCost - InLineTie)
                {
                    bestCost = cost;
                    bestShift = shift;
                }
            }

            if (n == m)
            {
                for (int i = 0; i < n; i++) pairs.Add((i, i));
            }
            else if (n < m)
            {
                for (int j = 0; j < m; j++) pairs.Add((System.Math.Clamp(j - bestShift, 0, n - 1), j));
            }
            else
            {
                for (int i = 0; i < n; i++) pairs.Add((i, System.Math.Clamp(i - bestShift, 0, m - 1)));
            }

            return pairs;
        }
    }
}
