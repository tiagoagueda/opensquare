using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// Whether a railway drawn as <paramref name="curve"/> would join track at one of its ends in a bend
        /// or branch that has no room for its curve (#1154). The arms are those that stand at the node the
        /// end joins (or the two halves of the segment it joins in the middle), and the new one.
        /// </summary>
        static bool TrackBendHasNoRoom(EntityManager em, Entity startNode, Entity endNode, in Bezier3 curve, CrossSection section, RoadPlan plan)
        {
            float radius = TrackJunctionRoom.RadiusOf(section);
            if (radius <= 0f)
            {
                return false;
            }

            return TrackBendHasNoRoomAt(em, startNode, curve.A, curve, true, section, radius, plan)
                || TrackBendHasNoRoomAt(em, endNode, curve.D, curve, false, section, radius, plan);
        }

        static bool TrackBendHasNoRoomAt(EntityManager em, Entity node, float3 at, in Bezier3 curve, bool atStart, CrossSection section, float radius, RoadPlan plan)
        {
            var arms = new List<IntersectionGeometry.Arm>();
            var joined = new List<Entity>();   // the track it is built on and joins, for the live-line price (#1532)
            if (node != Entity.Null)
            {
                if (!em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return false;
                using NativeArray<NodeSegment> at2 = em.GetBuffer<NodeSegment>(node, isReadOnly: true).ToNativeArray(Allocator.Temp);
                foreach (NodeSegment s in at2)
                {
                    RoadSegment data = em.GetComponentData<RoadSegment>(s.Segment);
                    float half = SegmentCrossSection.HalfWidth(em, s.Segment);
                    joined.Add(s.Segment);
                    arms.Add(new IntersectionGeometry.Arm
                    {
                        Centre = IntersectionGeometry.Sample(data.Curve, fromEnd: data.Start != node),
                        LeftHalfWidth = half,
                        RightHalfWidth = half,
                        TrackRadius = TrackJunctionRoom.RadiusOf(em, s.Segment),
                    });
                }
            }
            else
            {
                Entity under = FindSegment(em, at, s_EndpointSnap, out float t);
                if (under == Entity.Null) return false;
                RoadSegment data = em.GetComponentData<RoadSegment>(under);
                float half = SegmentCrossSection.HalfWidth(em, under), trackRadius = TrackJunctionRoom.RadiusOf(em, under);
                if (trackRadius <= 0f) return false;
                joined.Add(under);
                AddSegmentsAt(em, data.Start, joined);
                AddSegmentsAt(em, data.End, joined);
                foreach (var (piece, fromEnd) in new[] { (data.Curve.Sub(0f, t), true), (data.Curve.Sub(t, 1f), false) })
                {
                    arms.Add(new IntersectionGeometry.Arm
                    {
                        Centre = IntersectionGeometry.Sample(piece, fromEnd),
                        LeftHalfWidth = half,
                        RightHalfWidth = half,
                        TrackRadius = trackRadius,
                    });
                }
            }

            float drawnHalf = section.HalfWidth;
            arms.Add(new IntersectionGeometry.Arm
            {
                Centre = IntersectionGeometry.Sample(curve, fromEnd: !atStart),
                LeftHalfWidth = drawnHalf,
                RightHalfWidth = drawnHalf,
                TrackRadius = radius,
            });

            if (TrackJunctionRoom.NoRoom(arms, arms.Count - 1, out float turn, out float need, out float have))
            {
                plan.BendTurn = turn;
                plan.BendNeed = need;
                plan.BendHave = have;
                return true;
            }

            return SwitchHasNoRoom(em, arms, joined, section, plan);
        }

        /// <summary>
        /// Where a railway branches off track (#1147), the switches it lays: one per track of the
        /// drawn line, of the line's size for its speed or the longest shorter one that fits before
        /// the next junction, counted and priced in <paramref name="plan"/>. True (the track tool
        /// refuses) when not even the shortest switch fits.
        /// </summary>
        static bool SwitchHasNoRoom(EntityManager em, List<IntersectionGeometry.Arm> arms, List<Entity> joined, CrossSection section, RoadPlan plan)
        {
            if (RailSections.RailOf(section) is not Core.Rail.RailCrossSection rail ||
                !TrackJunctionRoom.Branches(arms, arms.Count - 1, out _, out float room))
            {
                return false;
            }

            byte wanted = Core.Rail.RailSwitches.ForLine(rail.Kind, section.SpeedLimit);
            byte size = Core.Rail.RailSwitches.Fitting(wanted, room, rail.Kind, out byte smallest);
            if (size == 0)
            {
                plan.SwitchNeed = Core.Rail.RailSwitches.Of(smallest)?.Length ?? 0f;
                plan.SwitchHave = room;
                return plan.SwitchNeed > 0f;
            }

            int tracks = 0;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Rail) tracks++;
            }

            tracks = math.max(1, tracks);
            plan.Switches += tracks;
            plan.SwitchSize = size > plan.SwitchSize ? size : plan.SwitchSize;
            // A turnout is its track hardware at 2.5 times the track plus its point end, with the design markup (#1395, X5, S6)
            // and, on track a line uses or joined to it, the live-line one (#1532).
            bool wired = rail.Electrification == Core.Rail.Electrification.Overhead;
            plan.SwitchCents += tracks * Core.Transit.StationPricing.TurnoutCents(size, rail.Kind, wired, TrackInService(em, joined));
            plan.SwitchUpkeepCents += tracks * Core.Transit.StationPricing.TurnoutUpkeepCentsPerYear(size, rail.Kind, wired);
            return false;
        }

        /// <summary>Adds the segments at a node that are not in <paramref name="list"/> yet.</summary>
        static void AddSegmentsAt(EntityManager em, Entity node, List<Entity> list)
        {
            if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return;
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (!list.Contains(s.Segment)) list.Add(s.Segment);
            }
        }

        /// <summary>
        /// Whether work on any of these segments' track is work on a live line (S6, #1532; Tiago, 22 Dec 2026): a line
        /// calls at a drawn platform beside it, or runs over it (its way round, <see cref="Transport.BusService.WayOf"/>;
        /// known only while the traffic runs). Roads among them do not count.
        /// </summary>
        public static bool TrackInService(EntityManager em, IReadOnlyList<Entity> segments)
        {
            var keys = new HashSet<ulong>();
            foreach (Entity segment in segments)
            {
                if (!em.Exists(segment) || TrackJunctionRoom.RadiusOf(em, segment) <= 0f) continue;
                foreach (Entity platform in Stations.StationQueries.PlatformsOn(em, segment))
                {
                    if (Stations.LinePlatforms.LinesAt(em, platform).Count > 0) return true;
                }

                ulong key = LaneNetworkSystem.SegmentKey(em, segment);
                int count = SegmentCrossSection.Read(em, segment)?.Lanes.Count ?? 0;
                for (int i = 0; i < count; i++)
                {
                    ulong lane = LaneNetworkBuilder.LaneKey(key, i);
                    keys.Add(lane);
                    keys.Add(lane ^ TrafficNetworkAdapter.ReverseKeyBit);
                }
            }

            if (keys.Count == 0) return false;
            Traffic.TrafficSim sim = Traffic.TrafficSystem.Of(em.World);
            Transport.BusService lines = em.World?.GetExistingSystemManaged<Transport.TransportSystem>()?.Buses;
            if (sim == null || lines == null) return false;
            foreach (Transport.BusService.Line line in lines.Lines)
            {
                foreach (int t in lines.WayOf(line))
                {
                    if (!sim.Network.IsTurnTraversable(t) && keys.Contains((ulong)sim.Network.Lanes[t].RoadId)) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// What the switches a railway drawn as <paramref name="curve"/> lays where it branches off
        /// track cost, cents (#1147): as the road's plan prices them, for the road command to charge with the track. 0 for anything but a railway,
        /// and in an import.
        /// </summary>
        public static long TrackSwitchCents(EntityManager em, Bezier3 curve, CrossSection section, RoadVerticalMode mode, RoadShape shape)
        {
            if (s_AllowSystemLinks || section == null || TrackJunctionRoom.RadiusOf(section) <= 0f)
            {
                return 0;
            }

            float2 drawn = new float2(curve.A.y, curve.D.y);
            curve.A.y = curve.B.y = curve.C.y = curve.D.y = 0f;
            Entity startNode = PeekEndpoint(em, curve.A, out _, out bool startFree, EndElevation(mode, shape.StartElevation), drawn.x, out _, out _, shape.StartLevel);
            Entity endNode = PeekEndpoint(em, curve.D, out _, out bool endFree, EndElevation(mode, shape.EndElevation), drawn.y, out _, out _, shape.EndLevel);
            if (startFree && endFree)
            {
                return 0;
            }

            var plan = new RoadPlan();
            return TrackBendHasNoRoom(em, startFree ? Entity.Null : startNode, endFree ? Entity.Null : endNode, curve, section, plan) ? 0 : plan.SwitchCents;
        }
    }
}
