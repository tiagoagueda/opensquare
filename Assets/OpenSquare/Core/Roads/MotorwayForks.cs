// Motorway and trunk forks: which one-way nodes are a diverge or a merge, which arm is the slip road and which
// lanes go to it (#1250). OpenSquare's own (MIT).

using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Tells a motorway or trunk diverge or merge at a node (#1250), for the lanes (<see cref="LaneNetworkBuilder"/>
    /// maps them through it without crossings) and the drawing (the fork piece). Plain maths, no Unity, deterministic.
    ///
    /// A fork is a node of three arms, every one motorway or trunk class (a slip road keeps its road's class) and every
    /// one carrying cars one way only: one in and two out (a diverge) or two in and one out (a merge). The single arm is
    /// the <see cref="Fork.Stem"/>; of the other two, the <see cref="Fork.Link"/> is the slip road and the
    /// <see cref="Fork.Main"/> the carriageway that goes on. Nodes of four or more such arms are not a fork, but
    /// <see cref="Events"/> says how they would split into forks a few metres apart.
    ///
    /// Left-hand traffic is the mirror: nothing here assumes a side but the fallback for <see cref="Fork.LinkOnRight"/>,
    /// which is the kerb side (the right where traffic keeps right, the left where it keeps left).
    /// </summary>
    public static class MotorwayForks
    {
        /// <summary>What a node is.</summary>
        public enum ForkKind : byte
        {
            None,

            /// <summary>One carriageway in, two out.</summary>
            Diverge,

            /// <summary>Two in, one out.</summary>
            Merge,
        }

        /// <summary>One road end at the node.</summary>
        public struct Arm
        {
            /// <summary>Unit direction away from the node on the ground plane (x east, y north).</summary>
            public float2 Direction;

            /// <summary>Where the road's centre line meets the node's edge on the ground plane; the node's own point will do.</summary>
            public float2 Centre;

            /// <summary>The road's cross-section seen from the node: its Forward lanes lead away from it (CrossSection.Reversed for an arm at a segment's end).</summary>
            public CrossSection Section;

            /// <summary>
            /// Optional: a point on the road's lanes (their middle) about <see cref="AheadMetres"/> out from the node, or at its
            /// far end if shorter, on the ground plane. The surest guide to which side an arm lies on; zero for none, and then
            /// <see cref="Direction"/> and <see cref="Centre"/> are.
            /// </summary>
            public float2 Ahead;
        }

        /// <summary>How far out <see cref="Arm.Ahead"/> is taken, metres.</summary>
        public const float AheadMetres = 30f;

        /// <summary>
        /// <see cref="Arm.Ahead"/> from a road's centre line: the point <see cref="AheadMetres"/> out from the node (by the
        /// curve's parameter, its far end if shorter), moved <paramref name="across"/> metres to the right looking away from
        /// the node (the middle of its driving lanes). The lanes' own points (LaneNetworkBuilder.AheadOnLanes) agree with it
        /// up to the junction's trim.
        /// </summary>
        public static float2 AheadOnCurve(in Bezier3 curve, float length, bool atStart, float across)
        {
            float t = math.saturate(AheadMetres / math.max(length, 0.1f));
            t = atStart ? t : 1f - t;
            float3 p = curve.Position(t);
            float3 away = atStart ? curve.Direction(t) : -curve.Direction(t);
            float2 d = math.normalizesafe(new float2(away.x, away.z), new float2(1f, 0f));
            return new float2(p.x, p.z) + new float2(d.y, -d.x) * across;
        }

        /// <summary>A diverge or a merge, by arm (indices into the arms given).</summary>
        public struct Fork
        {
            public ForkKind Kind;

            /// <summary>The single arm: the carriageway in at a diverge, out at a merge.</summary>
            public int Stem;

            /// <summary>The carriageway that goes on.</summary>
            public int Main;

            /// <summary>The slip road: the arm that leaves at a diverge, joins at a merge.</summary>
            public int Link;

            /// <summary>Whether the slip road lies to the right of the main carriageway as drivers on the stem see it.</summary>
            public bool LinkOnRight;

            /// <summary>Whether the slip road was told by its link flag (<see cref="CrossSection.Link"/>, one arm only), not by lanes, speed or angle.</summary>
            public bool LinkTagged;

            /// <summary>Car lanes (driving and bus) on the stem, the main carriageway and the slip road.</summary>
            public int StemLanes, MainLanes, LinkLanes;

            /// <summary>
            /// How many of the stem's lanes, counted from the slip road's side, belong to the slip road: they lead into it at a
            /// diverge, it leads into them at a merge. At least one.
            /// </summary>
            public int LinkShare;

            /// <summary>Whether the innermost of those lanes is the main carriageway's too (a lane that may go either way, or that both feed).</summary>
            public bool Shared;

            /// <summary>Whether <see cref="LinkShare"/> was read from the stem's turn:lanes marks rather than the lane counts.</summary>
            public bool ByMarks;

            public bool IsFork => Kind != ForkKind.None;
        }

        /// <summary>One step of a node of four or more one-way arms split into forks a few metres apart (<see cref="Events"/>).</summary>
        public struct Event
        {
            /// <summary>A diverge (the arm leaves) or a merge (it joins).</summary>
            public ForkKind Kind;

            /// <summary>The arm that leaves or joins the carriageway going on.</summary>
            public int Arm;
        }

        /// <summary>
        /// How far out along each arm its side is judged by its direction, metres. The arms' own ends at the node are no guide:
        /// they are trimmed by different lengths, and a slip road's lanes often start on top of the carriageway's.
        /// </summary>
        const float SideProbe = 10f;

        /// <summary>Nearer than this across the way, metres, two arms are in line: then where they meet the node, the marks or the kerb side decide.</summary>
        const float SideTie = 0.05f;

        /// <summary>
        /// Whether a node's arms make a diverge or a merge (see the class), and which arm is which. The slip road is the arm
        /// with the link flag where only one has it; then the one with fewer car lanes; then the lower speed limit; then the one
        /// at the sharper angle to the stem (its direction the less opposite the stem's); then the later in the order given:
        /// the same order the junction's control uses to choose who gives way at a merge (#1243).
        /// </summary>
        public static Fork Classify(IReadOnlyList<Arm> arms, TrafficSide side)
        {
            var none = new Fork { Kind = ForkKind.None, Stem = -1, Main = -1, Link = -1 };
            if (arms == null || arms.Count != 3)
            {
                return none;
            }

            var lanes = new int[3];
            var leaving = new bool[3];
            int outs = 0;
            for (int a = 0; a < 3; a++)
            {
                if (!OneWayCarriageway(arms[a].Section, out lanes[a], out leaving[a]))
                {
                    return none;
                }

                if (leaving[a]) outs++;
            }

            if (outs != 1 && outs != 2)
            {
                return none;
            }

            bool diverge = outs == 2;
            int stem = -1, first = -1, second = -1;
            for (int a = 0; a < 3; a++)
            {
                // The stem is the arm alone in its way: the only one in at a diverge, the only one out at a merge.
                if (leaving[a] != diverge) stem = a;
                else if (first < 0) first = a;
                else second = a;
            }

            int link = PickLink(arms, lanes, stem, first, second, out bool tagged);
            int main = link == first ? second : first;
            var fork = new Fork
            {
                Kind = diverge ? ForkKind.Diverge : ForkKind.Merge,
                Stem = stem,
                Main = main,
                Link = link,
                LinkTagged = tagged,
                StemLanes = lanes[stem],
                MainLanes = lanes[main],
                LinkLanes = lanes[link],
            };

            fork.LinkOnRight = LinkOnRight(arms, fork, side);
            ShareStem(arms[stem].Section, ref fork);
            return fork;
        }

        /// <summary>
        /// Whether a cross-section, seen from the node, is a one-way motorway or trunk carriageway: its car lanes (driving and
        /// bus) all one way, at least one, and no other lane vehicles move on (track, cycle lanes). Gives how many car lanes
        /// and whether they lead away from the node. With <paramref name="cycleLanes"/>, a cycle lane beside the car lanes (not
        /// between them) is a strip of the road's edge, as a hard shoulder is: how the road is drawn, not how its lanes join (#1238, Kent).
        /// </summary>
        public static bool OneWayCarriageway(CrossSection section, out int carLanes, out bool leaving, bool cycleLanes = false)
        {
            carLanes = 0;
            leaving = false;
            if (section == null || (section.Class != RoadClass.Motorway && section.Class != RoadClass.Trunk))
            {
                return false;
            }

            int away = 0, towards = 0;
            bool cycleAfterCars = false;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus)
                {
                    if (cycleLanes && lane.Type == LaneType.Biking)
                    {
                        cycleAfterCars |= away + towards > 0;
                        continue;
                    }

                    if (lane.Type.IsForMovingVehicles()) return false;
                    continue;
                }

                if (cycleAfterCars) return false;

                if (lane.Direction == LaneDirection.Forward) away++;
                else if (lane.Direction == LaneDirection.Backward) towards++;
                else return false;
            }

            if (away > 0 == towards > 0)
            {
                return false;
            }

            carLanes = away + towards;
            leaving = away > 0;
            return true;
        }

        static int PickLink(IReadOnlyList<Arm> arms, int[] lanes, int stem, int first, int second, out bool tagged)
        {
            CrossSection a = arms[first].Section, b = arms[second].Section;
            tagged = a.Link != b.Link;
            if (tagged) return a.Link ? first : second;
            if (lanes[first] != lanes[second]) return lanes[first] < lanes[second] ? first : second;
            if (a.SpeedLimit != b.SpeedLimit) return a.SpeedLimit < b.SpeedLimit ? first : second;
            float dotFirst = math.dot(arms[first].Direction, arms[stem].Direction);
            float dotSecond = math.dot(arms[second].Direction, arms[stem].Direction);
            return dotFirst > dotSecond ? first : second;
        }

        /// <summary>The way traffic goes through the fork, on the ground plane: straight on from the stem at a diverge, along the stem at a merge.</summary>
        static float2 Travel(IReadOnlyList<Arm> arms, in Fork fork) =>
            fork.Kind == ForkKind.Diverge ? -arms[fork.Stem].Direction : arms[fork.Stem].Direction;

        /// <summary>
        /// How far an arm lies to the right of another across the way of travel: by their points ahead where both have one,
        /// else by their directions away from the node (metres a <see cref="SideProbe"/> out), else by where they meet it.
        /// </summary>
        static float RightOf(IReadOnlyList<Arm> arms, int arm, int of, float2 travel)
        {
            float2 right = new float2(travel.y, -travel.x);
            if (math.lengthsq(arms[arm].Ahead) > 0f && math.lengthsq(arms[of].Ahead) > 0f)
            {
                float byAhead = math.dot(arms[arm].Ahead - arms[of].Ahead, right);
                if (math.abs(byAhead) > SideTie) return byAhead;
            }

            float byDirection = math.dot(arms[arm].Direction - arms[of].Direction, right) * SideProbe;
            return math.abs(byDirection) > SideTie ? byDirection : math.dot(arms[arm].Centre - arms[of].Centre, right);
        }

        static bool LinkOnRight(IReadOnlyList<Arm> arms, in Fork fork, TrafficSide side)
        {
            // Across the way the two roads run, not the stem's: their points ahead may be at unlike distances (a slip road's last
            // piece is often a few metres long), and where the stem bends away that difference counted as one to the side.
            float2 away = math.normalizesafe(arms[fork.Main].Direction + arms[fork.Link].Direction), travel = fork.Kind == ForkKind.Diverge ? away : -away;
            float across = RightOf(arms, fork.Link, fork.Main, math.lengthsq(away) > 0.5f ? travel : Travel(arms, fork));
            if (math.abs(across) > SideTie)
            {
                return across > 0f;
            }

            // In line: the stem's marks say, where it has them, else the kerb side.
            if (fork.Kind == ForkKind.Diverge && MarkedSide(arms[fork.Stem].Section) is bool right)
            {
                return right;
            }

            return side != TrafficSide.Left;
        }

        /// <summary>The side the stem's lanes are marked to bear off to (turn:lanes), when only one side is; null otherwise.</summary>
        static bool? MarkedSide(CrossSection stem)
        {
            bool left = false, right = false;
            foreach (LaneSpec lane in stem.Lanes)
            {
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                left |= (lane.Turns & (TurnMask.Left | TurnMask.SlightLeft)) != 0;
                right |= (lane.Turns & (TurnMask.Right | TurnMask.SlightRight)) != 0;
            }

            return left == right ? (bool?)null : right;
        }

        /// <summary>
        /// The stem's car lanes in drivers' order, left to right as drivers going through the fork see them. The section is
        /// seen from the node, so lanes listed left to right looking away from it: leading away, that is the drivers' order;
        /// arriving, it is reversed.
        /// </summary>
        public static List<LaneSpec> CarLanesInDriversOrder(CrossSection section)
        {
            var result = new List<LaneSpec>();
            bool arriving = false;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                result.Add(lane);
                arriving = lane.Direction == LaneDirection.Backward;
            }

            if (arriving) result.Reverse();
            return result;
        }

        /// <summary>
        /// Which of the stem's lanes are the slip road's (<see cref="Fork.LinkShare"/>, <see cref="Fork.Shared"/>). At a
        /// diverge, the stem's turn:lanes marks say where they are whole and in order (lanes marked to the slip road's side
        /// on that side, lanes marked through or to the other side on the other, at most one lane both). Otherwise by count:
        /// the main carriageway keeps as many lanes as it has, the rest are the slip road's; where the main carriageway needs
        /// them all, the lane on the slip road's side is shared.
        /// </summary>
        static void ShareStem(CrossSection stem, ref Fork fork)
        {
            int n = fork.StemLanes;
            if (fork.Kind == ForkKind.Diverge && SharedByMarks(stem, fork.LinkOnRight, n, out int share, out bool shared))
            {
                fork.LinkShare = share;
                fork.Shared = shared;
                fork.ByMarks = true;
                return;
            }

            fork.LinkShare = 1;
            fork.Shared = true;
            int spare = n - fork.MainLanes;
            if (n >= 2 && spare >= 1)
            {
                fork.LinkShare = Math.Min(spare, n - 1);
                fork.Shared = false;
            }
        }

        static bool SharedByMarks(CrossSection stem, bool linkOnRight, int n, out int share, out bool shared)
        {
            share = 0;
            shared = false;
            List<LaneSpec> order = CarLanesInDriversOrder(stem);
            if (order.Count != n || n == 0)
            {
                return false;
            }

            TurnMask toLink = linkOnRight ? TurnMask.Right | TurnMask.SlightRight : TurnMask.Left | TurnMask.SlightLeft;
            TurnMask toMain = TurnMask.Straight | (linkOnRight ? TurnMask.Left | TurnMask.SlightLeft : TurnMask.Right | TurnMask.SlightRight);
            bool any = false;
            var link = new bool[n];
            var main = new bool[n];
            for (int r = 0; r < n; r++)
            {
                // Ranked from the slip road's side.
                TurnMask t = order[linkOnRight ? n - 1 - r : r].Turns;
                any |= t != TurnMask.None;
                link[r] = (t & toLink) != 0;
                main[r] = (t & toMain) != 0 || t == TurnMask.None;
            }

            if (!any)
            {
                return false;
            }

            // The slip road's lanes from its side on, then the main carriageway's, overlapping by at most one lane.
            int count = 0;
            while (count < n && link[count]) count++;
            if (count == 0 || count == n && !main[n - 1])
            {
                return false;
            }

            for (int r = count; r < n; r++)
            {
                if (link[r] || !main[r]) return false;
            }

            for (int r = 0; r < count - 1; r++)
            {
                if (main[r]) return false;
            }

            share = count;
            shared = main[count - 1];
            return true;
        }

        /// <summary>
        /// How a node of four or more arms, each a one-way motorway or trunk carriageway (<see cref="OneWayCarriageway"/>),
        /// would split into forks a few metres apart, in the order traffic meets them: first the roads that join, the one
        /// nearest the carriageway going on first; then the roads that leave, the one furthest out first. The carriageway that
        /// goes on is the arm in (and the arm out) that is no slip road, with the most lanes, the highest limit, the
        /// straightest. Empty when the node is not one (fewer than four arms, a two-way or other arm, nothing in or out).
        /// </summary>
        public static List<Event> Events(IReadOnlyList<Arm> arms)
        {
            var events = new List<Event>();
            if (arms == null || arms.Count < 4)
            {
                return events;
            }

            var ins = new List<int>();
            var outs = new List<int>();
            var lanes = new int[arms.Count];
            for (int a = 0; a < arms.Count; a++)
            {
                if (!OneWayCarriageway(arms[a].Section, out lanes[a], out bool leaving)) return events;
                (leaving ? outs : ins).Add(a);
            }

            if (ins.Count == 0 || outs.Count == 0)
            {
                return events;
            }

            int mainIn = Through(arms, lanes, ins, outs);
            int mainOut = Through(arms, lanes, outs, ins);
            float2 travel = math.normalizesafe(arms[mainOut].Direction - arms[mainIn].Direction, -arms[mainIn].Direction);
            AddEvents(events, arms, ins, mainIn, travel, ForkKind.Merge, nearestFirst: true);
            AddEvents(events, arms, outs, mainOut, travel, ForkKind.Diverge, nearestFirst: false);
            return events;
        }

        /// <summary>Of <paramref name="group"/>, the carriageway that goes on: no slip road if one is not, then most lanes, highest limit, straightest to the other side.</summary>
        static int Through(IReadOnlyList<Arm> arms, int[] lanes, List<int> group, List<int> others)
        {
            float2 across = float2.zero;
            foreach (int o in others) across += arms[o].Direction * lanes[o];
            across = math.normalizesafe(across);
            int best = group[0];
            foreach (int a in group)
            {
                if (a == best) continue;
                CrossSection x = arms[a].Section, y = arms[best].Section;
                int better = x.Link != y.Link ? (x.Link ? -1 : 1)
                    : lanes[a] != lanes[best] ? lanes[a].CompareTo(lanes[best])
                    : x.SpeedLimit != y.SpeedLimit ? x.SpeedLimit.CompareTo(y.SpeedLimit)
                    // Straightest: the most opposite the arms on the other side, weighted by their lanes.
                    : math.dot(arms[best].Direction, across).CompareTo(math.dot(arms[a].Direction, across));
                if (better > 0) best = a;
            }

            return best;
        }

        static void AddEvents(List<Event> events, IReadOnlyList<Arm> arms, List<int> group, int main, float2 travel, ForkKind kind, bool nearestFirst)
        {
            var rest = new List<(float distance, int arm)>();
            foreach (int a in group)
            {
                if (a != main) rest.Add((math.abs(RightOf(arms, a, main, travel)), a));
            }

            rest.Sort((p, q) =>
            {
                int byDistance = nearestFirst ? p.distance.CompareTo(q.distance) : q.distance.CompareTo(p.distance);
                return byDistance != 0 ? byDistance : p.arm.CompareTo(q.arm);
            });
            foreach (var (_, arm) in rest) events.Add(new Event { Kind = kind, Arm = arm });
        }
    }
}
