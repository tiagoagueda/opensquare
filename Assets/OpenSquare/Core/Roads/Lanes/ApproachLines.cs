using System.Collections.Generic;
using OpenSquare.Core.Roads.Markings;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>One crossing at a junction: its turn, the straight line its paint lies on, and the road it crosses (-1 when it goes from one road to another).</summary>
    public readonly struct FoundCrossing
    {
        public readonly NetTurn Turn;
        public readonly CrossingLine Line;
        public readonly int Segment;

        public FoundCrossing(in NetTurn turn, in CrossingLine line, int segment)
        {
            Turn = turn;
            Line = line;
            Segment = segment;
        }
    }

    /// <summary>What lies across one lane where it reaches a junction.</summary>
    public readonly struct ApproachLaneLine
    {
        /// <summary>The lane, in <see cref="LaneNetwork.Lanes"/>.</summary>
        public readonly int Lane;

        /// <summary>The line painted, <see cref="ApproachLine.None"/> where the lane has none or is too short for it, or its road is a short link between two roundabouts.</summary>
        public readonly ApproachLine Line;

        /// <summary>From the lane's end back to the middle of the paint, metres. The lane's arrow is laid from here too, so it is set without a line as well.</summary>
        public readonly float Back;

        /// <summary>From the lane's end back to where a vehicle's front stops, metres: the edge of the paint that faces it. 0 without a line.</summary>
        public readonly float StopBack;

        /// <summary>Whether it has no line because its road is a short link between two roundabouts (<see cref="Traffic.Lane.LeavesRingRoom"/>).</summary>
        public readonly bool ShortLink;

        public ApproachLaneLine(int lane, ApproachLine line, float back, float stopBack, bool shortLink = false)
        {
            Lane = lane;
            Line = line;
            Back = back;
            StopBack = stopBack;
            ShortLink = shortLink;
        }
    }

    /// <summary>
    /// The stop and give-way lines of a junction's approaches (#1625): the one place that says where they lie, for the
    /// paint (<c>RoadMeshBuilder.AddJunctionMarkings</c>) and for the traffic that stops at them
    /// (<see cref="Traffic.Lane.StopBack"/>). A line lies clear of a crossing at the mouth, behind a level crossing's
    /// barrier, and as much further back as the player set (<see cref="NetArm.StopBack"/>). Pure; one can be used again and again.
    /// </summary>
    public sealed class ApproachLines
    {
        readonly List<FoundCrossing> m_Found = new List<FoundCrossing>();
        readonly List<ApproachLaneLine> m_Lanes = new List<ApproachLaneLine>();
        readonly List<float2> m_Crossed = new List<float2>();
        readonly List<bool> m_ArmIsTrack = new List<bool>();

        /// <summary>The junction's crossings, each once however many turns carry it.</summary>
        public IReadOnlyList<FoundCrossing> Crossings => m_Found;

        /// <summary>The lanes that reach the junction and can have a line, arm by arm.</summary>
        public IReadOnlyList<ApproachLaneLine> Lanes => m_Lanes;

        /// <summary>The junction's control as the paint knows it.</summary>
        public static MarkingControl ControlOf(IntersectionControl control) => control switch
        {
            IntersectionControl.Signal => MarkingControl.Signal,
            IntersectionControl.Priority => MarkingControl.Priority,
            IntersectionControl.AllWayStop => MarkingControl.AllWayStop,
            IntersectionControl.Roundabout => MarkingControl.Roundabout,
            _ => MarkingControl.None,
        };

        public void Read(LaneNetwork net, int junctionIndex, RoadMarkingStyle style)
        {
            m_Lanes.Clear();
            NetJunction junction = net.Junctions[junctionIndex];
            MarkingControl control = ControlOf(junction.Control);

            // A road across railway or tram track of its own: its approaches stop short of the barrier or signal (#1141).
            m_ArmIsTrack.Clear();
            for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount && a < net.Arms.Length; a++)
            {
                m_ArmIsTrack.Add(IsTrackOnly(net, net.Arms[a].Segment));
            }

            bool levelCrossing = JunctionMarkingRules.IsLevelCrossing(m_ArmIsTrack);

            // The crossings' straight lines first (#1175), so the stop and give-way lines can stay behind them.
            FindCrossings(net, junction);

            for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount && a < net.Arms.Length; a++)
            {
                NetArm arm = net.Arms[a];
                if (arm.Segment < 0 || arm.Segment + 1 >= net.SegmentLaneStart.Length) continue;
                MarkingApproach rule = arm.Rule == ApproachRule.Stop ? MarkingApproach.Stop
                    : arm.Rule == ApproachRule.Yield ? MarkingApproach.Yield : MarkingApproach.Major;
                ApproachLine line = JunctionMarkingRules.LineFor(control, rule);
                if (levelCrossing && !m_ArmIsTrack[a - junction.ArmStart]) line = JunctionMarkingRules.LevelCrossingLine(style, line);
                if (!CrossingRules.StopBarAllowed(arm.Class, junction.InLine, control)) line = ApproachLine.None; // #1199: none on motorways and trunk roads, nor in line
                float rules = JunctionMarkingRules.LineBack(HasCrossing(net, junction, arm.Segment), levelCrossing);
                bool shortLink = control == MarkingControl.Roundabout && line != ApproachLine.None && !levelCrossing && arm.StopBack <= 0f &&
                    IsShortLink(net, junctionIndex, arm.Segment, rules, line, style);
                if (shortLink) line = ApproachLine.None;
                for (int i = net.SegmentLaneStart[arm.Segment]; i < net.SegmentLaneStart[arm.Segment + 1]; i++)
                {
                    NetLane lane = net.Lanes[i];
                    if (lane.ToJunction != junctionIndex || lane.Direction == LaneDirection.Both) continue;
                    if (!JunctionMarkingRules.HasApproachLine(lane.Type, lane.Surface)) continue;
                    float back = BehindCrossings(style, arm.Segment, lane, rules) + arm.StopBack; // the player's own metres back (#1406)
                    float length = lane.Length > 0f ? lane.Length : lane.Curve.Length();
                    ApproachLine own = length > back + 1f ? line : ApproachLine.None;
                    m_Lanes.Add(new ApproachLaneLine(i, own, back, own == ApproachLine.None ? 0f : back + JunctionMarkingRules.NearEdge(style, own), shortLink));
                }
            }
        }

        /// <summary>What a car takes of a queue, metres: its length and the gap before it, as the traffic counts it (<c>AgentProfile.Car.Footprint</c>).</summary>
        public const float CarSpace = 6.5f;

        /// <summary>
        /// Whether the road into a roundabout is so short a link from another roundabout that it goes without a line
        /// (#1625): one of its traffic lanes has no room for two cars before the line. The queue then reaches back onto the
        /// ring behind, by a car more or for longer, and small roundabouts close together lock each other. All lanes
        /// of the road go without then, cycle lanes too, so the paint is the same across it. From any other junction the
        /// line stays: the link back to it has one, and a ring that fills faster than it empties locks sooner, not later.
        /// </summary>
        bool IsShortLink(LaneNetwork net, int junctionIndex, int segment, float rules, ApproachLine line, RoadMarkingStyle style)
        {
            for (int i = net.SegmentLaneStart[segment]; i < net.SegmentLaneStart[segment + 1]; i++)
            {
                NetLane lane = net.Lanes[i];
                if (lane.ToJunction != junctionIndex || lane.Direction == LaneDirection.Both || !JunctionMarkingRules.IsPaintedLane(lane.Type, lane.Surface)) continue;
                if (!ComesFromRing(net, lane)) continue; // no ring behind it to block
                float length = lane.Length > 0f ? lane.Length : lane.Curve.Length();
                float before = length - BehindCrossings(style, segment, lane, rules) - JunctionMarkingRules.NearEdge(style, line);
                if (before + 0.01f < 2f * CarSpace) return true;
            }

            return false;
        }

        /// <summary>Whether a lane leaves a roundabout of three arms or more: the only thing its line depends on beyond the junction it leads to (<c>JunctionDrawStamp</c>).</summary>
        public static bool ComesFromRing(LaneNetwork net, in NetLane lane) =>
            lane.FromJunction >= 0 && lane.FromJunction < net.Junctions.Length &&
            net.Junctions[lane.FromJunction].Control == IntersectionControl.Roundabout && net.Junctions[lane.FromJunction].ArmCount >= 3;

        /// <summary>
        /// Whether a road of the lane network is track of its own (#1141): railway or tram track with no lane
        /// anything else drives, rides or walks along. Tram track in a street is part of the road.
        /// </summary>
        static bool IsTrackOnly(LaneNetwork net, int segment)
        {
            if (segment < 0 || segment + 1 >= net.SegmentLaneStart.Length) return false;
            bool track = false;
            for (int i = net.SegmentLaneStart[segment]; i < net.SegmentLaneStart[segment + 1] && i < net.Lanes.Length; i++)
            {
                LaneType type = net.Lanes[i].Type;
                if (type.IsTrack()) track = true;
                else if (type.IsForMovingVehicles() || type.IsWalkable()) return false;
            }

            return track;
        }

        static bool HasCrossing(LaneNetwork net, in NetJunction junction, int segment)
        {
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount && t < net.Turns.Length; t++)
            {
                NetTurn turn = net.Turns[t];
                if (turn.Type.IsCrossing() && net.Lanes[turn.From].Segment == segment) return true;
            }

            return false;
        }

        /// <summary>
        /// The junction's crossings, each once however many turns carry it, with the straight line its paint lies on
        /// (#1175): kerb to kerb, square to the road it goes over (<see cref="CrossingPaint.Line"/>), not the walking
        /// path's curve, which the people walking keep.
        /// </summary>
        void FindCrossings(LaneNetwork net, in NetJunction junction)
        {
            m_Found.Clear();
            m_Crossed.Clear();
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount && t < net.Turns.Length; t++)
            {
                NetTurn turn = net.Turns[t];
                if (!turn.Type.IsCrossing() || turn.From < 0 || turn.To < 0 || turn.From >= net.Lanes.Length || turn.To >= net.Lanes.Length) continue;
                Bezier3 curve = turn.Curve;
                float length = turn.Length > 0f ? turn.Length : curve.Length();
                if (length < 2f) continue;
                float2 middle = curve.Position(0.5f).xz;
                bool seen = false;
                foreach (float2 other in m_Crossed)
                {
                    if (math.distancesq(other, middle) < 0.25f) seen = true;
                }

                if (seen) continue;
                m_Crossed.Add(middle);

                // The road it goes over: the arm both its pavements belong to.
                int segment = net.Lanes[turn.From].Segment;
                float2 direction = float2.zero;
                if (net.Lanes[turn.To].Segment == segment)
                {
                    for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount && a < net.Arms.Length; a++)
                    {
                        if (net.Arms[a].Segment != segment) continue;
                        direction = net.Arms[a].Direction;
                        break;
                    }
                }

                float3 p0 = curve.Position(0f), p1 = curve.Position(1f);
                if (!CrossingPaint.Line(p0.x, p0.y, p0.z, p1.x, p1.y, p1.z, direction.x, direction.y, out CrossingLine line)) continue;
                bool square = math.lengthsq(direction) > 1e-6f && math.abs(line.AlongX * direction.x + line.AlongZ * direction.y) > 0.99f;
                m_Found.Add(new FoundCrossing(turn, line, square ? segment : -1));
            }
        }

        /// <summary>An approach lane's line back from the junction: the rules' distance, or further where a crossing on its road needs it (#1175).</summary>
        float BehindCrossings(RoadMarkingStyle style, int segment, in NetLane lane, float back)
        {
            float3 end = lane.Curve.Position(1f);
            foreach (FoundCrossing found in m_Found)
            {
                if (found.Segment != segment) continue;
                float laneEnd = end.x * found.Line.AlongX + end.z * found.Line.AlongZ;
                back = CrossingPaint.LineBack(style, back, found.Line, laneEnd);
            }

            return back;
        }
    }
}
