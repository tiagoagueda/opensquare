// Lanes through a motorway diverge or merge, mapped one by one in place of the full mesh (#1250, #1214, #1216).
// OpenSquare's own (MIT); not from A/B Street.

using System.Collections.Generic;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class LaneNetworkBuilder
    {
        /// <summary>
        /// At a motorway or trunk diverge or merge (<see cref="MotorwayForks.Classify"/>), the car lanes run through in order
        /// and no two cross (#1250): at a diverge the stem's lanes on the slip road's side (<see cref="MotorwayForks.Fork.LinkShare"/>,
        /// by the turn:lanes marks or the lane counts) go to the slip road and the others run on along the main carriageway;
        /// at a merge the slip road and the main carriageway feed the stem's lanes on their own sides. Within each side the
        /// lanes run on one to one, side by side; a lane gained is fed from its neighbour, a lane dropped merges into its
        /// neighbour (<see cref="InLinePairs"/>). A lane both sides share (<see cref="MotorwayForks.Fork.Shared"/>) may go
        /// either way or is fed from both. Lanes change along the road before the fork, not in it.
        ///
        /// Only from the turns that could be laid (<paramref name="laid"/>), and only where the mapping keeps every vehicle
        /// that could go from one arm to another before still able to (lorry rules, lane signs): otherwise
        /// <paramref name="chosen"/> is left as it was. Control is not touched: free flow at a diverge, the slip road gives
        /// way at a merge (#1243).
        /// </summary>
        static List<(NetTurn turn, int srcArm, int dstArm)> MapMotorwayFork(List<(NetTurn turn, int srcArm, int dstArm)> chosen,
            List<(NetTurn turn, int srcArm, int dstArm)> laid, List<NetLane> lanes, List<ArmInfo> armList, int node, TrafficSide side)
        {
            if (armList.Count == 4 || armList.Count == 5)
            {
                return MapSideBySide(chosen, laid, lanes, armList, node);
            }

            if (armList.Count != 3)
            {
                return chosen;
            }

            var forkArms = new MotorwayForks.Arm[3];
            for (int a = 0; a < 3; a++)
            {
                forkArms[a] = new MotorwayForks.Arm
                {
                    Direction = armList[a].Direction,
                    Centre = armList[a].Centre.xz,
                    Section = armList[a].Section,
                    Ahead = AheadOnLanes(lanes, armList[a].LanesAway, node),
                };
            }

            MotorwayForks.Fork fork = MotorwayForks.Classify(forkArms, side);
            if (!fork.IsFork)
            {
                return chosen;
            }

            bool diverge = fork.Kind == MotorwayForks.ForkKind.Diverge;
            List<int> stem = ForkLanes(lanes, armList[fork.Stem], node, incoming: diverge, fork.LinkOnRight);
            List<int> main = ForkLanes(lanes, armList[fork.Main], node, incoming: !diverge, fork.LinkOnRight);
            List<int> link = ForkLanes(lanes, armList[fork.Link], node, incoming: !diverge, fork.LinkOnRight);
            if (stem == null || main == null || link == null || stem.Count != fork.StemLanes || main.Count != fork.MainLanes || link.Count != fork.LinkLanes)
            {
                return chosen;
            }

            // The stem's lanes from the far side to the slip road's: the main carriageway's first, then the slip road's.
            int n = stem.Count;
            int linkFrom = n - fork.LinkShare;
            int mainTo = fork.Shared ? linkFrom + 1 : linkFrom;
            List<int> stemMain = stem.GetRange(0, mainTo);
            List<int> stemLink = stem.GetRange(linkFrom, n - linkFrom);
            var wanted = new List<(int from, int to)>();
            AddForkPairs(wanted, lanes, stemMain, main, diverge);
            AddForkPairs(wanted, lanes, stemLink, link, diverge);
            KeepWaysPastBans(wanted, lanes, stem, main, link, linkFrom, mainTo, diverge, fork.LinkOnRight);
            return Replace(chosen, laid, lanes, wanted);
        }

        /// <summary>
        /// Where three or four one-way motorway or trunk roads end at the end of one carriageway, all the same way, and their car
        /// lanes add up to its, each runs one to one into its own lanes of it, side by side in the order they lie across, and no two
        /// cross (#1238, Lille: two slip roads and a carriageway merge into the A1's five lanes at one node, as the drawing has them,
        /// <see cref="MotorwayRibbons"/>). At a diverge the other way round. Otherwise, or where the checks of
        /// <see cref="MapMotorwayFork"/> fail, <paramref name="chosen"/> is left as it was.
        /// </summary>
        static List<(NetTurn turn, int srcArm, int dstArm)> MapSideBySide(List<(NetTurn turn, int srcArm, int dstArm)> chosen,
            List<(NetTurn turn, int srcArm, int dstArm)> laid, List<NetLane> lanes, List<ArmInfo> armList, int node)
        {
            var leaving = new bool[armList.Count];
            for (int a = 0; a < armList.Count; a++)
            {
                // Each arm's section is seen out of the node.
                if (!MotorwayForks.OneWayCarriageway(armList[a].Section, out _, out leaving[a])) return chosen;
            }

            int stemArm = -1;
            for (int a = 0; a < armList.Count; a++)
            {
                int same = 0;
                for (int b = 0; b < armList.Count; b++)
                {
                    if (leaving[b] == leaving[a]) same++;
                }

                if (same != 1) continue;
                if (stemArm >= 0) return chosen;
                stemArm = a;
            }

            if (stemArm < 0) return chosen;
            bool diverge = !leaving[stemArm];
            // Left to right the way traffic goes.
            List<int> stem = ForkLanes(lanes, armList[stemArm], node, incoming: diverge, linkOnRight: true);
            if (stem == null) return chosen;
            Unity.Mathematics.float2 way = diverge ? -armList[stemArm].Direction : armList[stemArm].Direction, right = new Unity.Mathematics.float2(way.y, -way.x);
            Unity.Mathematics.float2 at = armList[stemArm].Centre.xz;
            var order = new List<(float across, List<int> lanes)>();
            int total = 0;
            for (int a = 0; a < armList.Count; a++)
            {
                if (a == stemArm) continue;
                List<int> own = ForkLanes(lanes, armList[a], node, incoming: !diverge, linkOnRight: true);
                if (own == null || own.Count == 0) return chosen;
                Unity.Mathematics.float2 ahead = AheadOnLanes(lanes, armList[a].LanesAway, node);
                order.Add((Unity.Mathematics.math.dot(ahead - at, right), own));
                total += own.Count;
            }

            if (total != stem.Count) return chosen;
            order.Sort((x, y) => x.across.CompareTo(y.across));
            var wanted = new List<(int from, int to)>();
            int next = 0;
            foreach ((float _, List<int> own) in order)
            {
                foreach (int l in own)
                {
                    wanted.Add(diverge ? (stem[next], l) : (l, stem[next]));
                    next++;
                }
            }

            return Replace(chosen, laid, lanes, wanted);
        }

        /// <summary>
        /// The turns <paramref name="wanted"/> in place of <paramref name="chosen"/>'s between car lanes of two arms, where each is one that
        /// could be laid and every vehicle that could go from one arm to another, and every car into or out of each lane, still can.
        /// </summary>
        static List<(NetTurn turn, int srcArm, int dstArm)> Replace(List<(NetTurn turn, int srcArm, int dstArm)> chosen,
            List<(NetTurn turn, int srcArm, int dstArm)> laid, List<NetLane> lanes, List<(int from, int to)> wanted)
        {
            // Every wanted turn must be one that could be laid.
            var byPair = new Dictionary<(int, int), int>();
            for (int i = 0; i < laid.Count; i++)
            {
                byPair[(laid[i].turn.From, laid[i].turn.To)] = i;
            }

            var keep = new SortedSet<int>();
            foreach (var pair in wanted)
            {
                if (!byPair.TryGetValue(pair, out int i))
                {
                    return chosen;
                }

                keep.Add(i);
            }

            // Every vehicle that could go between two arms still can, by some lane.
            var before = new Dictionary<(int, int), VehicleMask>();
            var after = new Dictionary<(int, int), VehicleMask>();
            foreach (var t in chosen)
            {
                if (IsForkRoadTurn(t, lanes)) before[(t.srcArm, t.dstArm)] = (before.TryGetValue((t.srcArm, t.dstArm), out VehicleMask m) ? m : VehicleMask.None) | t.turn.Allowed;
            }

            foreach (int i in keep)
            {
                var t = laid[i];
                after[(t.srcArm, t.dstArm)] = (after.TryGetValue((t.srcArm, t.dstArm), out VehicleMask m) ? m : VehicleMask.None) | t.turn.Allowed;
            }

            foreach (var pair in before)
            {
                VehicleMask now = after.TryGetValue(pair.Key, out VehicleMask m) ? m : VehicleMask.None;
                if ((pair.Value & ~now) != VehicleMask.None)
                {
                    return chosen;
                }
            }

            // And a car that could leave a lane, or enter one, still can (a branch signed for buses only, #926): no car lane is
            // left without a way on or in. Other vehicles a branch bars change lanes before the fork, as any vehicle does.
            var laneBefore = new Dictionary<(int lane, bool leaving), VehicleMask>();
            var laneAfter = new Dictionary<(int lane, bool leaving), VehicleMask>();
            foreach (var t in chosen)
            {
                if (!IsForkRoadTurn(t, lanes)) continue;
                AddMask(laneBefore, (t.turn.From, true), t.turn.Allowed);
                AddMask(laneBefore, (t.turn.To, false), t.turn.Allowed);
            }

            foreach (int i in keep)
            {
                AddMask(laneAfter, (laid[i].turn.From, true), laid[i].turn.Allowed);
                AddMask(laneAfter, (laid[i].turn.To, false), laid[i].turn.Allowed);
            }

            foreach (var pair in laneBefore)
            {
                VehicleMask now = laneAfter.TryGetValue(pair.Key, out VehicleMask m) ? m : VehicleMask.None;
                if ((pair.Value & ~now & VehicleMask.Car) != VehicleMask.None)
                {
                    return chosen;
                }
            }

            var result = new List<(NetTurn turn, int srcArm, int dstArm)>(chosen.Count);
            foreach (var t in chosen)
            {
                if (!IsForkRoadTurn(t, lanes)) result.Add(t);
            }

            foreach (int i in keep)
            {
                result.Add(laid[i]);
            }

            return result;
        }

        /// <summary>
        /// The middle of an arm's car lanes <see cref="MotorwayForks.AheadMetres"/> out from the node (or at their far ends),
        /// on the ground plane (<see cref="MotorwayForks.Arm.Ahead"/>); zero when it has none.
        /// </summary>
        internal static Unity.Mathematics.float2 AheadOnLanes(IReadOnlyList<NetLane> lanes, IEnumerable<int> armLanes, int node)
        {
            var sum = Unity.Mathematics.float2.zero;
            int count = 0;
            foreach (int l in armLanes)
            {
                NetLane lane = lanes[l];
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus || lane.Direction == LaneDirection.Both) continue;
                bool leaving = lane.FromJunction == node;
                if (!leaving && lane.ToJunction != node) continue;
                float t = Unity.Mathematics.math.saturate(MotorwayForks.AheadMetres / Unity.Mathematics.math.max(lane.Length, 0.1f));
                sum += lane.Curve.Position(leaving ? t : 1f - t).xz;
                count++;
            }

            return count > 0 ? sum / count : Unity.Mathematics.float2.zero;
        }

        /// <summary>A turn between two arms from a car lane to a car lane: the ones the fork's mapping replaces.</summary>
        static bool IsForkRoadTurn(in (NetTurn turn, int srcArm, int dstArm) t, List<NetLane> lanes)
        {
            LaneType from = lanes[t.turn.From].Type, to = lanes[t.turn.To].Type;
            return t.srcArm != t.dstArm && (from == LaneType.Driving || from == LaneType.Bus) && (to == LaneType.Driving || to == LaneType.Bus);
        }

        /// <summary>
        /// An arm's car lanes into the node (<paramref name="incoming"/>) or out of it, in order across the road from the side
        /// away from the slip road to the slip road's side; null when a turn pocket is among them.
        /// </summary>
        static List<int> ForkLanes(List<NetLane> lanes, ArmInfo arm, int node, bool incoming, bool linkOnRight)
        {
            var result = new List<int>();
            foreach (int l in arm.LanesAway)
            {
                NetLane lane = lanes[l];
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                if (incoming ? !IsIncoming(lane, node) : !IsOutgoing(lane, node)) continue;
                if (lane.PocketParent >= 0) return null;
                result.Add(l);
            }

            // Left to right in the way of travel; the other way round where the slip road is on the left.
            result.Sort((x, y) =>
            {
                int byPlace = Lateral(lanes[x], arm, incoming).CompareTo(Lateral(lanes[y], arm, incoming));
                return byPlace != 0 ? byPlace : x.CompareTo(y);
            });
            if (!linkOnRight) result.Reverse();
            return result;
        }

        static void AddMask<T>(Dictionary<T, VehicleMask> masks, T key, VehicleMask mask) =>
            masks[key] = (masks.TryGetValue(key, out VehicleMask m) ? m : VehicleMask.None) | mask;

        /// <summary>
        /// One side of the fork: the stem's lanes on that side and the branch's, both from the far side to the slip road's,
        /// run on in order by kind (<see cref="InLineByKind"/> by place in that order: driving lanes into driving lanes, bus
        /// lanes into bus lanes; a lane gained or dropped is on the slip road's side). At a diverge the stem's lanes lead into
        /// the branch's, at a merge the branch's into the stem's.
        /// </summary>
        static void AddForkPairs(List<(int from, int to)> wanted, List<NetLane> lanes, List<int> stem, List<int> branch, bool diverge)
        {
            List<int> from = diverge ? stem : branch, to = diverge ? branch : stem;
            var ls = new float[from.Count];
            var ld = new float[to.Count];
            for (int i = 0; i < ls.Length; i++) ls[i] = i;
            for (int j = 0; j < ld.Length; j++) ld[j] = j;
            foreach (var (i, j) in InLineByKind(lanes, from, to, ls, ld, kerbHigh: true))
            {
                wanted.Add((from[i], to[j]));
            }
        }

        /// <summary>
        /// Where a stem lane cannot change over to the other side's lanes before the fork (solid lines, change:lanes #566, or
        /// a tunnel where drivers keep to their lane), it keeps a way to that branch: at a diverge it also leads into the
        /// branch's nearest lane, at a merge the branch's nearest lane also leads into it. So no route is lost to the mapping;
        /// those turns may cross, as the lines on the road do.
        /// </summary>
        static void KeepWaysPastBans(List<(int from, int to)> wanted, List<NetLane> lanes, List<int> stem, List<int> main, List<int> link,
            int linkFrom, int mainTo, bool diverge, bool linkOnRight)
        {
            for (int i = 0; i < stem.Count; i++)
            {
                bool inMain = i < mainTo, inLink = i >= linkFrom;
                if (!inMain && !CanChange(lanes, stem, i, mainTo - 1, diverge, linkOnRight))
                {
                    wanted.Add(diverge ? (stem[i], main[main.Count - 1]) : (main[main.Count - 1], stem[i]));
                }

                if (!inLink && !CanChange(lanes, stem, i, linkFrom, diverge, linkOnRight))
                {
                    wanted.Add(diverge ? (stem[i], link[0]) : (link[0], stem[i]));
                }
            }
        }

        /// <summary>
        /// Whether a driver on the stem can change over between its lanes <paramref name="lane"/> and <paramref name="other"/>
        /// (places in <paramref name="stem"/>, from the far side to the slip road's): before a diverge from the lane to the
        /// other, after a merge from the other to the lane, one neighbour at a time, as the traffic's network allows
        /// (<c>TrafficNetwork.MayChange</c>: no solid line on that side, no tunnel that bans changes).
        /// </summary>
        static bool CanChange(List<NetLane> lanes, List<int> stem, int lane, int other, bool diverge, bool linkOnRight)
        {
            int from = diverge ? lane : other, to = diverge ? other : lane;
            int step = to > from ? 1 : -1;
            // Up the list is towards the slip road: to the drivers' right where it is on the right.
            LaneChangeBan side = (step > 0) == linkOnRight ? LaneChangeBan.Right : LaneChangeBan.Left;
            bool tunnelsBan = Underground.TunnelRules.Current.NoLaneChanges;
            for (int k = from; k != to; k += step)
            {
                NetLane a = lanes[stem[k]], b = lanes[stem[k + step]];
                if ((a.Change & side) != 0 || tunnelsBan && (a.Tunnel || b.Tunnel))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
