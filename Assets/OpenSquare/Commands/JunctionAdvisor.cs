using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using SignalStage = OpenSquare.Core.Roads.Lanes.SignalStage;
using Control = OpenSquare.Core.Roads.Lanes.IntersectionControl;

namespace OpenSquare.Commands
{
    /// <summary>
    /// "Improve this junction" (issue #728): reads a junction's roads, its lights and what drives
    /// through it, asks <see cref="JunctionAdvice"/> which change would shorten the waits most, and
    /// makes the commands that carry it out, the same ones the junction page's own buttons send.
    /// For the player whose screen it is: nothing here changes the world, and the advice is no
    /// part of the simulation.
    /// </summary>
    public static class JunctionAdvisor
    {
        /// <summary>A road needs this much lane for a pocket in half of it (<see cref="LaneNetworkBuilder"/>), metres.</summary>
        const float MinWidenMetres = 45f;

        /// <summary>What is suggested at a junction, and for which of its roads.</summary>
        public sealed class Suggestion
        {
            public JunctionAdvice Advice;

            /// <summary>The road of each of the advice's approaches.</summary>
            public readonly List<Entity> Roads = new List<Entity>();

            /// <summary>For a turn lane: the cross-section its road gets.</summary>
            public CrossSection Section;

            /// <summary>The road a turn lane is for, or Entity.Null.</summary>
            public Entity Road => Advice.Road >= 0 ? Roads[Advice.Road] : Entity.Null;
        }

        /// <summary>The suggestion for a junction; null where there is none to give (<see cref="JunctionAdviceState.None"/>).</summary>
        public static Suggestion For(EntityManager em, Entity node)
        {
            var suggestion = new Suggestion();
            JunctionAdviceInput input = Read(em, node, suggestion.Roads);
            if (input == null) return null;
            suggestion.Advice = JunctionAdvice.For(input);
            if (suggestion.Advice.State == JunctionAdviceState.None) return null;
            if (suggestion.Road != Entity.Null)
            {
                suggestion.Section = SectionFor(em, node, suggestion.Road, suggestion.Advice.Change);
                if (suggestion.Section == null) return null;
            }

            return suggestion;
        }

        /// <summary>What the advice reads of a junction, its roads into <paramref name="roads"/>; null for a place it is not for.</summary>
        public static JunctionAdviceInput Read(EntityManager em, Entity node, List<Entity> roads)
        {
            roads.Clear();
            TrafficSystem traffic = em.World?.GetExistingSystemManaged<TrafficSystem>();
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            if (traffic == null || !traffic.FollowsRoads || traffic.DemoActive || lanes?.Nodes == null || lanes.Network == null) return null;
            if (lanes.Network.RoadVersion != RoadNetworkEditor.GetVersion(em)) return null; // the roads changed and the lanes not yet: some of its roads may be gone
            int j = Array.IndexOf(lanes.Nodes, node);
            LaneNetwork net = lanes.Network;
            if (j < 0 || j >= net.Junctions.Length || j >= traffic.Sim.Network.Intersections.Count || JunctionArms.OnRing(em, node)) return null;

            NetJunction junction = net.Junctions[j];
            var input = new JunctionAdviceInput { Control = junction.Control, Mode = junction.SignalMode, Side = RoadNetworkEditor.RoadSideAt(junction.Position) };
            var outLanes = new List<int>();
            for (int a = 0; a < junction.ArmCount; a++)
            {
                NetArm arm = net.Arms[junction.ArmStart + a];
                Entity road = lanes.Segments[arm.Segment];
                CrossSection section = SegmentCrossSection.Read(em, road);
                if (section.Network == TrackNetwork.Rail || arm.Class == RoadClass.Motorway) return null; // a level crossing, a motorway's own junction
                var approach = new JunctionAdviceInput.Approach
                {
                    Angle = math.atan2(arm.Direction.y, arm.Direction.x),
                    Major = arm.Rule == ApproachRule.Major,
                    Stop = arm.Rule == ApproachRule.Stop,
                    Side = net.SideOf(arm.Segment), // #1729
                };
                int leaving = 0;
                bool arrows = false;
                float length = 0f;
                TurnMask across = LaneNetworkBuilder.PocketTurn(net.SideOf(arm.Segment)) == TurnType.Left ? TurnMask.Left : TurnMask.Right;
                for (int l = 0; l < net.Lanes.Length; l++)
                {
                    NetLane lane = net.Lanes[l];
                    if (lane.Segment != arm.Segment || (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus)) continue;
                    if (lane.FromJunction == j) leaving++;
                    if (lane.ToJunction != j) continue;
                    if (lane.Pocket) approach.AcrossLane = true;
                    else if (lane.Type == LaneType.Driving)
                    {
                        approach.LanesIn++;
                        length = lane.Length;
                        arrows |= (lane.Turns & across) != 0 && (lane.Turns & TurnMask.Straight) == 0;
                    }
                }

                if (approach.LanesIn == 0 && leaving == 0) continue; // a path, a tram's own track
                if (roads.Contains(road)) return null; // a loop back to the same junction
                if (!approach.AcrossLane && arrows && approach.LanesIn > 1) approach.AcrossLane = approach.AcrossLanePainted = true;
                if (!approach.AcrossLane && !junction.PlayerLanes)
                {
                    approach.CanPaint = approach.LanesIn > 1 && SectionFor(em, node, road, JunctionChange.TurnArrows) != null;
                    RoadSegment data = em.GetComponentData<RoadSegment>(road);
                    approach.CanWiden = approach.LanesIn == 1 && length >= MinWidenMetres && !data.Vertical.Elevates() && !data.Vertical.Tunnels() &&
                                        !Simulation.Underground.UndergroundTunnels.IsInTunnel(em, road) &&
                                        SectionFor(em, node, road, JunctionChange.TurnLane) != null;
                }

                if (junction.Control == Control.Signal) approach.GreenSeconds = GreenMs(net, junction, a) / 1000.0;
                roads.Add(road);
                outLanes.Add(leaving);
                input.Approaches.Add(approach);
            }

            if (roads.Count < 3) return null;
            for (int s = 0; s < junction.StageCount; s++) input.CycleSeconds += net.Stages[junction.StageStart + s].TotalMs / 1000.0;
            ReadFlows(em, node, traffic, j, roads, outLanes, input);
            float3 at = em.GetComponentData<RoadNode>(node).Position;
            input.RoundaboutFits = size =>
            {
                RoundaboutPlan plan = RoadNetworkEditor.PlanRoundabout(em, at, size);
                return plan.Valid && plan.StateLineRefusal == null && JunctionArms.RoundaboutRefusal(em, node) == null;
            };
            return input;
        }

        /// <summary>The green the junction's arm gets in a cycle, milliseconds.</summary>
        static int GreenMs(LaneNetwork net, NetJunction junction, int arm)
        {
            ulong own = 0;
            for (int m = 0; m < math.min(junction.MovementCount, 64); m++)
            {
                NetMovement movement = net.Movements[junction.MovementStart + m];
                if (movement.FromArm == arm && !movement.Type.IsPedestrian() && !movement.Tram) own |= 1UL << m;
            }

            int green = 0;
            for (int s = 0; s < junction.StageCount; s++)
            {
                SignalStage stage = net.Stages[junction.StageStart + s];
                if (((stage.ProtectedMask | stage.YieldMask) & own) != 0) green += stage.GreenMs;
            }

            return green;
        }

        /// <summary>
        /// Vehicles an hour from each road to each other: the busiest stretch of the last days
        /// (<see cref="WaitHistorySystem"/>), shared out by the turns taken since the roads last changed, or,
        /// where none were yet, by the lanes that lead away.
        /// </summary>
        static void ReadFlows(EntityManager em, Entity node, TrafficSystem traffic, int junction, List<Entity> roads, List<int> outLanes, JunctionAdviceInput input)
        {
            int n = roads.Count;
            input.Flow = new double[n, n];
            TrafficNetwork network = traffic.Sim.Network;
            var taken = new double[n, n];
            var open = new bool[n, n];
            var lanesIn = new List<int>[n];
            for (int i = 0; i < n; i++) lanesIn[i] = new List<int>();
            foreach (int t in network.Intersections[junction].Turns)
            {
                Turn turn = network.Turns[t];
                if (turn.IsWalking) continue;
                int from = roads.IndexOf(traffic.SegmentOfLane(turn.FromLane)), to = roads.IndexOf(traffic.SegmentOfLane(turn.ToLane));
                if (from < 0) continue;
                lanesIn[from].Add(turn.FromLane);
                if (to < 0 || to == from) continue;
                open[from, to] = true;
                taken[from, to] += traffic.Sim.TurnsTaken.At(t);
            }

            double seconds = 0;
            for (int i = 0; i < n; i++)
            {
                (int count, float wait) = traffic.Sim.Approaches.Sum(lanesIn[i]);
                input.Vehicles += count;
                seconds += (double)count * wait;
            }

            if (input.Vehicles > 0) input.MeasuredWait = seconds / input.Vehicles;
            WaitHistory<Entity> history = WaitHistorySystem.Of(em.World);
            var hours = new int[n][];
            for (int i = 0; i < n; i++)
            {
                hours[i] = new int[WaitHistory<Entity>.Hours];
                history?.Series(node, roads[i], null, hours[i]);
            }

            using EntityQuery clocks = em.CreateEntityQuery(typeof(SimClock));
            if (!clocks.TryGetSingleton(out SimClock clock) || clock.CalendarMsPerTick <= 0) return;
            double secondsPerHour = GameCalendar.MsPerHour / (double)clock.CalendarMsPerTick / SimConstants.TicksPerSecond;
            var perHour = new double[n];
            if (!JunctionFlows.Busiest(hours, secondsPerHour, perHour))
            {
                input.Vehicles = 0; // nothing kept yet: still watching
                return;
            }

            for (int i = 0; i < n; i++)
            {
                double all = 0;
                for (int k = 0; k < n; k++) all += taken[i, k];
                bool counted = all > 0;
                for (int k = 0; k < n && !counted; k++)
                {
                    if (open[i, k]) all += taken[i, k] = math.max(1, outLanes[k]);
                }

                for (int k = 0; k < n && all > 0; k++) input.Flow[i, k] = perHour[i] * taken[i, k] / all;
            }
        }

        /// <summary>The cross-section a road gets for a turn lane at a junction, or null when it can't have one.</summary>
        static CrossSection SectionFor(EntityManager em, Entity node, Entity road, JunctionChange change)
        {
            CrossSection section = SegmentCrossSection.Read(em, road);
            bool startsHere = em.GetComponentData<RoadSegment>(road).Start == node;
            return change switch
            {
                JunctionChange.TurnArrows => section.WithAcrossArrows(startsHere ? LaneDirection.Backward : LaneDirection.Forward,
                    SegmentSides.Of(em, road).Road),
                JunctionChange.TurnLane => section.WithTurningLane(),
                _ => null,
            };
        }

        /// <summary>What the change costs the municipality, in cents; 0 for one that only moves signs and lights.</summary>
        public static long Cents(EntityManager em, Entity node, Suggestion suggestion, TerraformContext context, bool asState)
        {
            JunctionAdvice advice = suggestion.Advice;
            if (advice.Change == JunctionChange.Roundabout)
            {
                float3 at = em.GetComponentData<RoadNode>(node).Position;
                return RoadBills.RoundaboutCents(RoadNetworkEditor.PlanRoundabout(em, at, advice.Roundabout), context);
            }

            return suggestion.Section != null ? RoadBills.RebuildCents(em, suggestion.Road, suggestion.Section, context, asState) : 0;
        }

        /// <summary>The commands that carry a suggestion out, in order. Each is checked and paid as when the player sends it from the page.</summary>
        public static List<ISimCommand> Commands(EntityManager em, Entity node, Suggestion suggestion, bool asState)
        {
            var commands = new List<ISimCommand>();
            float3 at = em.GetComponentData<RoadNode>(node).Position;
            JunctionSettings settings = JunctionEditor.Get(em, node);
            JunctionAdvice advice = suggestion.Advice;
            switch (advice.Change)
            {
                case JunctionChange.PriorityRoad:
                    settings.Override = true;
                    settings.Control = Control.Priority;
                    commands.Add(new SetJunctionCommand(at, settings));
                    for (int i = 0; i < suggestion.Roads.Count; i++)
                    {
                        // Its crossing and its signs stay.
                        ArmSettings arm = JunctionEditor.GetArm(em, node, suggestion.Roads[i]);
                        arm.OverrideRule = true;
                        arm.Rule = i == advice.MainA || i == advice.MainB ? ApproachRule.Major : ApproachRule.Yield;
                        commands.Add(new SetJunctionArmCommand(at, Towards(em, node, suggestion.Roads[i]), arm));
                    }

                    break;
                case JunctionChange.TrafficLights:
                    settings = JunctionPresets.Settings(JunctionPresets.Of(JunctionPresetKind.TrafficLights), settings);
                    commands.Add(new SetJunctionCommand(at, settings));
                    break;
                case JunctionChange.AdaptiveLights:
                    // Lights the game chose are held, so the mode has something to stay on.
                    settings.Override = true;
                    settings.Control = Control.Signal;
                    settings.Mode = SignalMode.Adaptive;
                    commands.Add(new SetJunctionCommand(at, settings));
                    break;
                case JunctionChange.TurnArrows:
                case JunctionChange.TurnLane:
                    Bezier3 curve = em.GetComponentData<RoadSegment>(suggestion.Road).Curve;
                    commands.Add(new SetCrossSectionCommand(curve.Position(0.5f), suggestion.Section) { AsState = asState });
                    break;
                case JunctionChange.Roundabout:
                    commands.Add(new SetJunctionRoundaboutCommand(at, advice.Roundabout) { AsState = asState });
                    break;
            }

            return commands;
        }

        /// <summary>A point along a road leaving the junction, for the commands that name a road by it.</summary>
        static float3 Towards(EntityManager em, Entity node, Entity road)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(road);
            return em.GetComponentData<RoadNode>(node).Position + math.normalizesafe(RoadGeometry.ArmDirection(data.Curve, data.Start == node)) * 20f;
        }
    }
}
