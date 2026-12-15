using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using SimConstants = OpenSquare.Core.SimConstants;

namespace OpenSquare.Tests
{
    /// <summary>The traffic network gives a railway merge what a home signal and the route claims read (#1148).</summary>
    public class RailJunctionRoutesTests
    {
        /// <summary>Two tracks from the west merging at the origin into one running east.</summary>
        static TrafficNetwork Merge()
        {
            string preset = RailPresets.DefaultId(RailKind.Heavy, 1, Electrification.None, RailRules.Current);
            var input = new NetworkInput();
            float3[] at = { new float3(-500, 0, -40), new float3(-500, 0, 40), float3.zero, new float3(500, 0, 0) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            int[,] ends = { { 0, 2 }, { 1, 2 }, { 2, 3 } };
            for (int i = 0; i < 3; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = ends[i, 0], End = ends[i, 1], Curve = Bezier3.Line(at[ends[i, 0]], at[ends[i, 1]]), Section = RoadPresets.Get(preset),
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        [Test]
        public void MergingRoutesConflictSoOnlyOneTrainIsClearedAtATime()
        {
            TrafficNetwork network = Merge();
            int conflicting = 0;
            foreach (Turn turn in network.Turns)
            {
                if (network.Lanes[turn.FromLane].Kind != LaneKind.Rail) continue;
                foreach (int other in turn.Conflicts)
                {
                    if (network.Lanes[network.Turns[other].FromLane].Kind == LaneKind.Rail && network.Turns[other].FromLane != turn.FromLane) conflicting++;
                }
            }

            Assert.Greater(conflicting, 0, "the two approach routes merge into one lane");
        }

        [Test]
        public void NoRouteIsSetBeforeAnyTrainRuns()
        {
            var trains = new BusService();
            Assert.AreEqual(-1, trains.RouteSetFrom(0));
            Assert.IsFalse(trains.RouteBlocked(0));
        }

        /// <summary>Two double-track metro lines crossing on the level at the origin, each from 2 km one side to 2 km the other.</summary>
        static TrafficNetwork Crossing()
        {
            string preset = RailPresets.DefaultId(RailKind.Metro, 2, Electrification.ThirdRail, RailRules.Current);
            var input = new NetworkInput();
            float3[] at =
            {
                new float3(-2000, 0, 0), float3.zero, new float3(2000, 0, 0),
                new float3(0, 0, -2000), new float3(0, 0, 2000),
            };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            int[,] ends = { { 0, 1 }, { 1, 2 }, { 3, 1 }, { 1, 4 } };
            for (int i = 0; i < 4; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = ends[i, 0], End = ends[i, 1], Curve = Bezier3.Line(at[ends[i, 0]], at[ends[i, 1]]), Section = RoadPresets.Get(preset),
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        static BusLineInput Line(int number, float2 depot, float2 a, float2 b)
        {
            var line = new BusLineInput
            {
                Number = number, Shape = LineShape.Loop, Timetable = Timetable.Every(60), VehicleType = "metro.4car",
                Depot = (number, depot), Buses = 1, Powered = true,
            };
            line.Stops.Add((number * 10 + 1, a));
            line.Stops.Add((number * 10 + 2, b));
            return line;
        }

        [Test]
        public void TrainsOnCrossingRoutesAskForTheJunctionOnlyWhenNearAndTheSecondWaitsAtTheHomeSignal()
        {
            var sim = new TrafficSim(Crossing());
            var trains = new BusService();
            trains.Rebuild(sim, new[]
            {
                Line(1, new float2(-1980, 12), new float2(-1500, 12), new float2(1500, 12)),
                Line(2, new float2(12, -1980), new float2(12, -1500), new float2(12, 1500)),
            }, 0);

            bool conflicting = false;
            foreach (Turn turn in sim.Network.Turns)
            {
                if (sim.Network.Lanes[turn.FromLane].Kind != LaneKind.Rail) continue;
                foreach (int other in turn.Conflicts) conflicting |= sim.Network.Lanes[sim.Network.Turns[other].FromLane].Kind == LaneKind.Rail;
            }

            Assert.IsTrue(conflicting, "the crossing's routes conflict");

            bool waitedAtSignal = false, bothInJunction = false, heldAtStop = false;
            // By train, not by agent: a train runs each leg between its stops as a new agent.
            var crossed = new HashSet<BusService.Run>();
            ulong tick = 0;
            for (int i = 0; i < 40 * 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(++tick);
                trains.Update(tick, GameCalendar.ToMilliseconds(2027, 4, 14, 12));
                var inJunction = new List<int>();
                foreach (BusService.Line line in trains.Lines)
                {
                    foreach (BusService.Run run in line.Runs)
                    {
                        if (run.Agent < 0)
                        {
                            heldAtStop |= run.WaitingSince != BusService.NotWaiting;
                            continue;
                        }

                        TrafficAgent agent = sim.Agents[run.Agent];
                        if (agent.Finished || !agent.Spawned) continue;
                        int t = agent.CurrentStep.Traversable;
                        if (sim.Network.IsTurnTraversable(t) && sim.Network.Lanes[sim.Network.Turns[sim.Network.TurnOf(t)].FromLane].Kind == LaneKind.Rail)
                        {
                            Turn turn = sim.Network.Turns[sim.Network.TurnOf(t)];
                            if (turn.Conflicts.Count > 0)
                            {
                                inJunction.Add(run.Agent);
                                crossed.Add(run);
                            }
                        }
                        else if (agent.Waiting == WaitReason.Barrier && agent.RequestedTurn >= 0 && sim.IsTurnHeld(agent.RequestedTurn))
                        {
                            waitedAtSignal = true;
                        }
                    }
                }

                bothInJunction |= inJunction.Count > 1;
            }

            Assert.IsFalse(heldAtStop, "neither train waits at its stop: the junction is far from both");
            Assert.IsTrue(waitedAtSignal, "the second train stops at the red home signal");
            Assert.IsFalse(bothInJunction, "never two trains on crossing routes in the junction together");
            Assert.AreEqual(2, crossed.Count, "both cross in the end");
        }
    }
}
