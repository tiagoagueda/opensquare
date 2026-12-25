using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>Traffic on lanes built from roads by the road code, and kept through road edits.</summary>
    public class TrafficOnRoadsTests
    {
        // A junction at the origin with arms 100 m long, east, north, west and south; with eastStub, the east arm goes on 100 m more.
        static Lanes.NetworkInput Junction(int arms, string preset = Lanes.RoadPresets.Avenue, bool eastStub = false)
        {
            var input = new Lanes.NetworkInput();
            input.Nodes.Add(new Lanes.NetworkInput.Node { Position = float3.zero });
            float3[] ends = { new float3(100, 0, 0), new float3(0, 0, 100), new float3(-100, 0, 0), new float3(0, 0, -100) };
            for (int i = 0; i < arms; i++)
            {
                input.Nodes.Add(new Lanes.NetworkInput.Node { Position = ends[i] });
                input.Segments.Add(new Lanes.NetworkInput.Segment
                {
                    Key = (ulong)(i + 1),
                    Start = 0,
                    End = i + 1,
                    Curve = Bezier3.Line(float3.zero, ends[i]),
                    Section = Lanes.RoadPresets.Get(preset),
                });
            }

            if (eastStub)
            {
                // The edit: one new segment, from the east arm's end on to a new dead end.
                var end = new float3(200, 0, 0);
                input.Nodes.Add(new Lanes.NetworkInput.Node { Position = end });
                input.Segments.Add(new Lanes.NetworkInput.Segment
                {
                    Key = 99,
                    Start = 1,
                    End = input.Nodes.Count - 1,
                    Curve = Bezier3.Line(ends[0], end),
                    Section = Lanes.RoadPresets.Get(preset),
                });
            }

            input.ShapeJunctions();
            return input;
        }

        /// <summary>The first long driving lane (no turn pocket) running along <paramref name="heading"/> with its middle near <paramref name="middle"/>.</summary>
        static int DrivingLane(TrafficNetwork network, float3 middle, float3 heading)
        {
            foreach (Lane lane in network.Lanes)
            {
                if (lane.Kind != LaneKind.Driving || lane.PocketOf >= 0 || lane.Length < 40f)
                {
                    continue;
                }

                float3 along = math.normalize(lane.Path.End - lane.Path.Start);
                if (math.dot(along, heading) > 0.9f && math.distance(lane.Path.PointAt(lane.Length * 0.5f), middle) < 20f)
                {
                    return lane.Id;
                }
            }

            return -1;
        }

        /// <summary>The rest of an agent's route by road keys (lanes by theirs, turns by their lanes'), from <paramref name="from"/>.</summary>
        static List<string> RouteKeys(TrafficSim sim, TrafficAgent agent, int from)
        {
            var keys = new List<string>();
            TrafficNetwork network = sim.Network;
            for (int s = from; s < agent.Route.Steps.Count; s++)
            {
                int trav = agent.Route.Steps[s].Traversable;
                if (network.IsTurnTraversable(trav))
                {
                    Turn turn = network.Turns[network.TurnOf(trav)];
                    keys.Add($"turn {network.Lanes[turn.FromLane].RoadId}>{network.Lanes[turn.ToLane].RoadId}");
                }
                else
                {
                    keys.Add($"lane {network.Lanes[trav].RoadId}");
                }
            }

            return keys;
        }

        [Test]
        public void ARoadEditSearchesAgainOnlyTheRoutesItTouched()
        {
            // Two cars: one from the west arm to the north arm, nowhere near the edit, and one heading out
            // along the east arm to the north arm, which must turn round at the east arm's dead end.
            var sim = new TrafficSim(Traffic(Junction(4)));
            TrafficNetwork network = sim.Network;
            int westIn = DrivingLane(network, new float3(-50, 0, 0), new float3(1, 0, 0));
            int northOut = DrivingLane(network, new float3(0, 0, 50), new float3(0, 0, 1));
            int eastOut = DrivingLane(network, new float3(50, 0, 0), new float3(1, 0, 0));
            Assert.That(westIn, Is.GreaterThanOrEqualTo(0));
            Assert.That(northOut, Is.GreaterThanOrEqualTo(0));
            Assert.That(eastOut, Is.GreaterThanOrEqualTo(0));
            int unrelated = sim.AddTrip(TravelMode.Car, westIn, network.Lanes[westIn].Length * 0.1f, northOut, network.Lanes[northOut].Length * 0.8f, 0);
            int roundTheEnd = sim.AddTrip(TravelMode.Car, eastOut, network.Lanes[eastOut].Length * 0.1f, northOut, network.Lanes[northOut].Length * 0.5f, 0);
            Assert.That(unrelated, Is.GreaterThanOrEqualTo(0));
            Assert.That(roundTheEnd, Is.GreaterThanOrEqualTo(0));
            ulong tick = Run(sim, 0, 2 * SimConstants.TicksPerSecond);
            TrafficAgent before = sim.Agents[unrelated];
            Assert.That(before.Spawned && !before.Finished && !network.IsTurnTraversable(before.CurrentStep.Traversable), Is.True,
                "the first car is on its way, on the west arm");
            List<string> keysBefore = RouteKeys(sim, before, before.Step);
            Route routeBefore = before.Route;

            // The edit: the east arm goes on to a new dead end, so the turn round at its old end is gone.
            TrafficSim rebuilt = TrafficSim.Rebuild(sim, Traffic(Junction(4, eastStub: true)));
            Assert.That(rebuilt.Stats.EditRemovals, Is.EqualTo(0));
            Assert.That(rebuilt.EditRoutesKept, Is.EqualTo(1), "the car the edit did not touch keeps its route");
            Assert.That(rebuilt.EditRouteSearches, Is.EqualTo(1), "only the car whose way the edit took looks for a new one");

            TrafficAgent after = rebuilt.Agents[unrelated];
            Assert.That(after.Route, Is.Not.SameAs(routeBefore), "the route is on the new lanes");
            Assert.That(RouteKeys(rebuilt, after, after.Step), Is.EqualTo(keysBefore), "the same lanes and turns, by their road keys");

            bool onTheNewRoad = false;
            foreach (RouteStep step in rebuilt.Agents[roundTheEnd].Route.Steps)
            {
                onTheNewRoad |= !rebuilt.Network.IsTurnTraversable(step.Traversable) && rebuilt.Network.Lanes[step.Traversable].Path.Start.x > 110f;
            }

            Assert.That(onTheNewRoad, Is.True, "the other car now turns round at the new dead end");

            Run(rebuilt, tick, 5 * 60 * SimConstants.TicksPerSecond);
            Assert.That(rebuilt.Agents[unrelated].Arrived, Is.True);
            Assert.That(rebuilt.Agents[roundTheEnd].Arrived, Is.True);
        }

        [Test]
        public void RebuildingTheSameRoadsSearchesNoRouteAgain()
        {
            Lanes.NetworkInput input = Junction(4);
            var sim = new TrafficSim(Traffic(input));
            AddTrips(sim, 60, 9);
            Run(sim, 0, 20 * SimConstants.TicksPerSecond);
            int live = sim.ActiveCount + sim.PendingCount;
            Assert.That(live, Is.GreaterThan(0));

            // The same roads: every lane and turn is still there, so every route is kept. That includes cars on a lane
            // beside the one their next turn leaves from (they overtook) or beside their destination's, and
            // people at the very end of their walk.
            TrafficSim rebuilt = TrafficSim.Rebuild(sim, Traffic(input));
            var searched = new List<string>();
            foreach (int id in rebuilt.EditSearched)
            {
                TrafficAgent a = sim.Agents[id];
                searched.Add($"{id} ({a.Mode}, {(a.Spawned ? "on step " + a.Step : "not set off")} of {a.Route.Steps.Count}: {string.Join(" ", a.Route.Steps)}, " +
                    $"end lane {a.EndLane} at {a.EndDistance:0.00}, route end {a.Route.EndOffset:0.00})");
            }

            Assert.That(searched, Is.Empty, "agents searched again on the same roads");
            Assert.That(rebuilt.EditRoutesKept, Is.EqualTo(live));

            // Searching every route again, as before #1012, is still there for the benchmarks.
            sim = new TrafficSim(Traffic(input)) { KeepRoutesOnEdit = false };
            AddTrips(sim, 60, 9);
            Run(sim, 0, 20 * SimConstants.TicksPerSecond);
            rebuilt = TrafficSim.Rebuild(sim, Traffic(input));
            Assert.That(rebuilt.EditRoutesKept, Is.EqualTo(0));
            Assert.That(rebuilt.EditRouteSearches, Is.EqualTo(live));
        }

        [Test]
        public void ARoadEditKeepsTheSameRoutesOnEveryRun()
        {
            // Lockstep: the same traffic and the same edit give the same routes and the same traffic after.
            byte[] Played()
            {
                var sim = new TrafficSim(Traffic(Junction(4)));
                AddTrips(sim, 90, 21);
                ulong tick = Run(sim, 0, 15 * SimConstants.TicksPerSecond);
                TrafficSim rebuilt = TrafficSim.Rebuild(sim, Traffic(Junction(4, eastStub: true)));
                Assert.That(rebuilt.EditRoutesKept, Is.GreaterThan(0));
                Run(rebuilt, tick, 30 * SimConstants.TicksPerSecond);
                using var stream = new System.IO.MemoryStream();
                using (var w = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    rebuilt.WriteState(w);
                }

                return stream.ToArray();
            }

            Assert.That(Played(), Is.EqualTo(Played()));
        }

        static TrafficNetwork Traffic(Lanes.NetworkInput input) =>
            Lanes.TrafficNetworkAdapter.Build(Lanes.LaneNetworkBuilder.Build(input)).Network;

        static void AddTrips(TrafficSim sim, int count, uint seed)
        {
            var random = new Random(seed);
            var driving = new List<int>();
            var walking = new List<int>();
            foreach (Lane lane in sim.Network.Lanes)
            {
                if (lane.IsWalkway)
                {
                    walking.Add(lane.Id);
                }
                else if (TrafficNetwork.Allows(lane.Kind, TravelMode.Car))
                {
                    driving.Add(lane.Id);
                }
            }

            for (int i = 0; i < count; i++)
            {
                bool walk = i % 3 == 2;
                List<int> lanes = walk ? walking : driving;
                int a = lanes[random.NextInt(lanes.Count)];
                int b = lanes[random.NextInt(lanes.Count)];
                sim.AddTrip(walk ? TravelMode.Walk : TravelMode.Car, a, random.NextFloat(0.2f, 0.8f) * sim.Network.Lanes[a].Length,
                    b, random.NextFloat(0.2f, 0.8f) * sim.Network.Lanes[b].Length, (ulong)random.NextInt(0, 30 * SimConstants.TicksPerSecond));
            }
        }

        static ulong Run(TrafficSim sim, ulong tick, int ticks)
        {
            for (int i = 0; i < ticks && (sim.ActiveCount > 0 || sim.PendingCount > 0); i++)
            {
                sim.Step(++tick);
                foreach (Turn turn in sim.Network.Turns)
                {
                    if (sim.UsersOf(turn.Id) == 0)
                    {
                        continue;
                    }

                    foreach (int other in turn.Conflicts)
                    {
                        Assert.That(sim.UsersOf(other), Is.EqualTo(0), $"conflicting turns {turn.Id} and {other} at tick {tick}");
                    }
                }
            }

            return tick;
        }

        [Test]
        public void TripsCrossAJunctionBuiltFromRoads()
        {
            var sim = new TrafficSim(Traffic(Junction(4)));
            AddTrips(sim, 60, 5);
            Run(sim, 0, 20 * 60 * SimConstants.TicksPerSecond);
            TrafficStats stats = sim.Stats;
            Assert.That(stats.Spawned, Is.GreaterThan(30));
            Assert.That(sim.ActiveCount + sim.PendingCount, Is.EqualTo(0));
            Assert.That(stats.Arrived, Is.GreaterThan((stats.TripsAdded - stats.NoRoute) * 9 / 10));
        }

        [Test]
        public void RebuildingTheSameRoadsKeepsEveryAgentInPlace()
        {
            Lanes.NetworkInput input = Junction(4);
            var sim = new TrafficSim(Traffic(input));
            AddTrips(sim, 60, 9);
            ulong tick = Run(sim, 0, 20 * SimConstants.TicksPerSecond);
            int active = sim.ActiveCount;
            int pending = sim.PendingCount;
            Assert.That(active, Is.GreaterThan(0));
            var before = new Dictionary<int, float3>();
            foreach (int id in sim.Active)
            {
                TrafficAgent agent = sim.Agents[id];
                sim.GetPose(agent, out float3 p, out _);
                if (sim.Network.IsTurnTraversable(agent.CurrentStep.Traversable))
                {
                    // One on a turn is put at the start of the lane after it, which may be a whole junction further on.
                    RouteStep next = agent.Route.Steps[agent.Step + 1];
                    Polyline path = sim.Network.PathOf(next.Traversable);
                    p = path.PointAt(next.Forward ? 0f : path.Length);
                }

                before[id] = p;
            }

            TrafficSim rebuilt = TrafficSim.Rebuild(sim, Traffic(input));
            Assert.That(rebuilt.Predecessor, Is.SameAs(sim));
            Assert.That(rebuilt.Stats.EditRemovals, Is.EqualTo(0));
            Assert.That(rebuilt.ActiveCount, Is.EqualTo(active));
            Assert.That(rebuilt.PendingCount, Is.EqualTo(pending));
            foreach (int id in rebuilt.Active)
            {
                rebuilt.GetPose(rebuilt.Agents[id], out float3 p, out _);
                Assert.That(math.distance(p, before[id]), Is.LessThan(12f), $"agent {id} moved when the same roads were rebuilt");
            }

            Run(rebuilt, tick, 20 * 60 * SimConstants.TicksPerSecond);
            Assert.That(rebuilt.ActiveCount + rebuilt.PendingCount, Is.EqualTo(0));
        }

        [Test]
        public void RemovingARoadDropsOnlyTheTripsThatNeededIt()
        {
            var sim = new TrafficSim(Traffic(Junction(4)));
            AddTrips(sim, 90, 13);
            ulong tick = Run(sim, 0, 15 * SimConstants.TicksPerSecond);
            int live = sim.ActiveCount + sim.PendingCount;

            TrafficSim rebuilt = TrafficSim.Rebuild(sim, Traffic(Junction(3)));
            int kept = rebuilt.ActiveCount + rebuilt.PendingCount;
            Assert.That(rebuilt.Stats.EditRemovals, Is.GreaterThan(0), "trips to or from the south arm are gone");
            Assert.That(kept + rebuilt.Stats.EditRemovals, Is.EqualTo(live));
            foreach (int id in rebuilt.Active)
            {
                Assert.That(rebuilt.Agents[id].Finished, Is.False);
            }

            Run(rebuilt, tick, 20 * 60 * SimConstants.TicksPerSecond);
            Assert.That(rebuilt.ActiveCount + rebuilt.PendingCount, Is.EqualTo(0));
        }

        [Test]
        public void FreightFollowsItsTruckAcrossARoadEdit()
        {
            Lanes.NetworkInput input = Junction(4);
            TrafficSim sim = new TrafficSim(Traffic(input));
            ulong tick = 0;
            TrafficSim current = sim;
            var carrier = new TrafficFreightCarrier(() => current, () => tick);
            carrier.Dispatch(new Core.Economy.Shipment { Id = 7, From = new Core.Economy.MapPoint(90, -4), To = new Core.Economy.MapPoint(-90, 4),
                Mode = Core.Economy.TransportMode.Road });
            Assert.That(carrier.TrucksOnTheRoad, Is.EqualTo(1));
            for (int i = 0; i < 5 * SimConstants.TicksPerSecond; i++)
            {
                current.Step(++tick);
            }

            current = TrafficSim.Rebuild(current, Traffic(input));
            var delivered = new List<long>();
            carrier.CollectDelivered(0, delivered);
            Assert.That(delivered, Is.Empty, "the truck is still driving");
            Assert.That(carrier.TrucksOnTheRoad, Is.EqualTo(1));
            while (delivered.Count == 0 && tick < 10 * 60 * SimConstants.TicksPerSecond)
            {
                current.Step(++tick);
                carrier.CollectDelivered(0, delivered);
            }

            Assert.That(delivered, Is.EqualTo(new[] { 7L }));
        }

        [Test]
        public void FreightKeepsItsKerbStandsRightAfterARoadEdit()
        {
            Lanes.NetworkInput input = Junction(4);
            ulong tick = 0;
            TrafficSim current = new TrafficSim(Traffic(input));
            var carrier = new TrafficFreightCarrier(() => current, () => tick);
            carrier.Dispatch(new Core.Economy.Shipment { Id = 8, From = new Core.Economy.MapPoint(90, -4), To = new Core.Economy.MapPoint(-90, 4),
                Mode = Core.Economy.TransportMode.Road });
            Assert.That(current.StandAtEnd, Is.Not.Null, "the carrier answers where its vans stand");
            for (int i = 0; i < 5 * SimConstants.TicksPerSecond; i++)
            {
                current.Step(++tick);
            }

            // A road edit mid-trip: the traffic follows the roads, and the carrier follows the traffic at once (#540),
            // not at its next hourly dispatch.
            TrafficSim before = current;
            current = TrafficSim.Rebuild(current, Traffic(input));
            carrier.FollowTraffic();
            Assert.That(current.StandAtEnd, Is.Not.Null, "vans arriving now still stand at the kerb, use bays and keep delivery windows");
            Assert.That(before.StandAtEnd, Is.Null, "the old traffic is let go");
            Assert.That(carrier.TrucksOnTheRoad, Is.EqualTo(1), "the van drives on");
        }
    }
}
