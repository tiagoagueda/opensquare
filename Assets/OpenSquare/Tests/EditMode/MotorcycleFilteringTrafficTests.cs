using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Motorcycles filtering between two queues in the traffic (issue #935).</summary>
    public class MotorcycleFilteringTrafficTests
    {
        [TearDown]
        public void TearDown() => MotorcycleRules.Clear();

        static void Filter(FilteringRule rule) => MotorcycleRules.SetTreatment(null, null, new CountryRule<FilteringRule>(rule), null);

        /// <summary>A road east to a junction 300 m on and past it, of one or two lanes, nobody changing lanes; with <paramref name="red"/> a signal that stays red for long.</summary>
        static TrafficNetwork Road(int lanes, bool red, out int first, out int onward)
        {
            var b = new TrafficNetworkBuilder();
            int a = b.AddIntersection(new float3(0, 0, 0));
            int j = b.AddIntersection(new float3(300, 0, 0), red ? IntersectionControl.Signal : IntersectionControl.Uncontrolled);
            int c = b.AddIntersection(new float3(600, 0, 0));
            first = onward = -1;
            int turn = -1;
            for (int i = 0; i < lanes; i++)
            {
                float z = -1.75f + 3.5f * i;
                int to = b.AddLane(LaneKind.Driving, a, j, new Polyline(new float3(0, 0, z), new float3(300, 0, z)), 14f, 1 + i);
                int on = b.AddLane(LaneKind.Driving, j, c, new Polyline(new float3(300, 0, z), new float3(600, 0, z)), 14f, 10 + i);
                int t = b.AddTurn(to, on);
                b.SetNoLaneChange(to);
                b.SetNoLaneChange(on);
                if (i == 0) (first, onward, turn) = (to, on, t);
            }

            TrafficNetwork network = b.Build();
            if (red)
            {
                var plan = new SignalPlan();
                plan.Stages.Add(new SignalStage { GreenTicks = 1 });
                plan.Stages.Add(new SignalStage { GreenTicks = 100_000 }); // nobody's green
                plan.Stages[0].Protected.Add(turn);
                network.SetSignals(j, plan);
            }

            return network;
        }

        /// <summary>A car that goes no faster than a queue creeping up to its line.</summary>
        static AgentProfile Creeping()
        {
            AgentProfile p = AgentProfile.Car.Clone();
            p.MaxSpeed = 1.2f;
            return p;
        }

        /// <summary>Three creeping cars and a motorcycle behind them: whether it is past them all after <paramref name="seconds"/>.</summary>
        static bool PassesTheQueue(TrafficNetwork network, int lane, int onward, int seconds, out TrafficSim sim)
        {
            sim = new TrafficSim(network);
            var cars = new List<int>();
            AgentProfile creeping = Creeping();
            for (int i = 0; i < 3; i++)
            {
                cars.Add(sim.AddTrip(TravelMode.Car, lane, 60f - 12f * i, onward, 250f, 0, creeping));
            }

            int rider = sim.AddTrip(TravelMode.Car, lane, 10f, onward, 250f, 40, AgentProfile.Motorcycle);
            Assert.That(rider, Is.GreaterThanOrEqualTo(0));
            TrafficAgent m = sim.Agents[rider];
            for (ulong tick = 1; tick <= (ulong)(seconds * SimConstants.TicksPerSecond); tick++)
            {
                sim.Step(tick);
                if (m.Finished) return true;
                if (!m.Spawned) continue;
                int ahead = 0;
                foreach (int car in cars)
                {
                    TrafficAgent c = sim.Agents[car];
                    if (c.Finished || c.Step > m.Step || c.Step == m.Step && c.Distance > m.Distance) ahead++;
                }

                if (ahead == 0) return true;
            }

            return false;
        }

        [Test]
        public void AMotorcyclePassesACreepingQueueWhereTheRuleLetsIt()
        {
            TrafficNetwork network = Road(2, red: false, out int lane, out int onward);
            Filter(FilteringRule.Stopped);
            Assert.That(PassesTheQueue(network, lane, onward, 60, out _), Is.True);
            Filter(FilteringRule.None);
            Assert.That(PassesTheQueue(network, lane, onward, 60, out _), Is.False, "no filtering here: it keeps its place");
        }

        [Test]
        public void ThereIsNoLineToRideAlongOnASingleLane()
        {
            TrafficNetwork network = Road(1, red: false, out int lane, out int onward);
            Filter(FilteringRule.UpTo(50));
            Assert.That(PassesTheQueue(network, lane, onward, 60, out _), Is.False);
        }

        [TestCase(DetailMode.Everything)]
        [TestCase(DetailMode.Nothing)]
        public void AtARedLightItWaitsAtTheFront(DetailMode detail)
        {
            TrafficNetwork network = Road(2, red: true, out int lane, out int onward);
            foreach (bool allowed in new[] { true, false })
            {
                Filter(allowed ? FilteringRule.Stopped : FilteringRule.None);
                var sim = new TrafficSim(network);
                sim.SetDetail(detail, default);
                var ids = new List<int>();
                for (int i = 0; i < 4; i++)
                {
                    ids.Add(sim.AddTrip(TravelMode.Car, lane, 60f, onward, 250f, (ulong)(100 + i * 100)));
                }

                int rider = sim.AddTrip(TravelMode.Car, lane, 10f, onward, 250f, 50 * SimConstants.TicksPerSecond, AgentProfile.Motorcycle);
                for (ulong tick = 1; tick <= 120 * SimConstants.TicksPerSecond; tick++) sim.Step(tick);

                IReadOnlyList<int> queue = sim.QueueOf(network.LaneTraversable(lane));
                Assert.That(queue.Count, Is.EqualTo(5), "all wait at the red light");
                Assert.That(queue[0], Is.EqualTo(allowed ? rider : ids[0]), allowed ? "the motorcycle rode up to the front" : "it waits at the back");
                Assert.That(queue[4], Is.EqualTo(allowed ? ids[3] : rider));
            }
        }

        [Test]
        public void ItIsDrawnBesideTheCarsItPassesAndInItsLaneOtherwise()
        {
            TrafficNetwork network = Road(2, red: true, out int lane, out int onward);
            Filter(FilteringRule.Stopped);
            var sim = new TrafficSim(network);
            for (int i = 0; i < 4; i++) sim.AddTrip(TravelMode.Car, lane, 60f, onward, 250f, (ulong)(100 + i * 100));
            TrafficAgent rider = sim.Agents[sim.AddTrip(TravelMode.Car, lane, 10f, onward, 250f, 50 * SimConstants.TicksPerSecond, AgentProfile.Motorcycle)];
            float furthest = 0f;
            bool started = false;
            for (ulong tick = 1; tick <= 120 * SimConstants.TicksPerSecond; tick++)
            {
                sim.Step(tick);
                if (!rider.Spawned) continue;
                if (!started) Assert.That(sim.DrawnAside(rider), Is.EqualTo(0f).Within(0.2f), "in the middle, far behind the queue");
                started = true;
                furthest = math.min(furthest, sim.DrawnAside(rider));
            }

            Assert.That(started, Is.True);
            Assert.That(furthest, Is.LessThan(-1f), "towards the lane to its left");
        }

        [Test]
        public void CarsAloneDriveAsTheyDidWhateverTheRule()
        {
            byte[] Run(FilteringRule rule, bool motorcycles)
            {
                Filter(rule);
                TrafficNetwork network = GridNetwork.Build(new GridNetwork.Options { Columns = 5, Rows = 5, TwoLanesEachWay = true, FourWayControl = IntersectionControl.Signal });
                var sim = new TrafficSim(network);
                var driving = new List<int>();
                foreach (Lane l in network.Lanes)
                {
                    if (l.Kind == LaneKind.Driving) driving.Add(l.Id);
                }

                for (int i = 0; i < 400; i++)
                {
                    int from = driving[i * 37 % driving.Count], to = driving[(i * 53 + 11) % driving.Count];
                    sim.AddTrip(TravelMode.Car, from, network.Lanes[from].Length * 0.4f, to, network.Lanes[to].Length * 0.6f, (ulong)(1 + i * 2),
                        motorcycles && i % 3 == 0 ? AgentProfile.Motorcycle : null);
                }

                for (ulong tick = 1; tick <= 1500; tick++) sim.Step(tick);
                using var stream = new System.IO.MemoryStream();
                using (var w = new System.IO.BinaryWriter(stream)) sim.WriteState(w);
                return stream.ToArray();
            }

            Assert.That(Run(FilteringRule.UpTo(50), false), Is.EqualTo(Run(FilteringRule.None, false)), "no motorcycle, no difference");
            Assert.That(Run(FilteringRule.UpTo(50), true), Is.EqualTo(Run(FilteringRule.UpTo(50), true)), "the same run twice, the same city");
        }

        /// <summary>A busy grid of two lanes each way with signals, a third of its traffic motorcycles.</summary>
        static TrafficSim BusyGrid(bool burst = true, DetailMode detail = DetailMode.Everything)
        {
            TrafficNetwork network = GridNetwork.Build(new GridNetwork.Options { Columns = 5, Rows = 5, TwoLanesEachWay = true, FourWayControl = IntersectionControl.Signal });
            var sim = new TrafficSim(network) { BurstMovement = burst };
            sim.SetDetail(detail, default);
            var driving = new List<int>();
            foreach (Lane l in network.Lanes)
            {
                if (l.Kind == LaneKind.Driving) driving.Add(l.Id);
            }

            for (int i = 0; i < 500; i++)
            {
                int from = driving[i * 37 % driving.Count], to = driving[(i * 53 + 11) % driving.Count];
                sim.AddTrip(TravelMode.Car, from, network.Lanes[from].Length * 0.4f, to, network.Lanes[to].Length * 0.6f, (ulong)(1 + i * 6),
                    i % 3 == 0 ? AgentProfile.Motorcycle : i % 10 == 1 ? AgentProfile.Truck : null);
            }

            return sim;
        }

        static byte[] Bytes(TrafficSim sim)
        {
            using var stream = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(stream)) sim.WriteState(w);
            return stream.ToArray();
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ABusyGridWithFilteringFlowsAndOnlyMotorcyclesAreEverBesideAnother()
        {
            Filter(FilteringRule.UpTo(50));
            TrafficSim sim = BusyGrid();
            int beside = 0;
            for (ulong tick = 1; tick <= 40 * 60 * SimConstants.TicksPerSecond && (tick < 3100 || sim.ActiveCount + sim.PendingCount > 0); tick++)
            {
                sim.Step(tick);
                foreach (Lane lane in sim.Network.Lanes)
                {
                    IReadOnlyList<int> queue = sim.QueueOf(sim.Network.LaneTraversable(lane.Id));
                    TrafficAgent car = null, last = null;
                    foreach (int id in queue)
                    {
                        TrafficAgent a = sim.Agents[id];
                        bool rides = a.Profile.Class == VehicleClasses.Motorcycle;
                        TrafficAgent same = rides ? last != null && last.Profile.Class == VehicleClasses.Motorcycle ? last : null : car;
                        if (same != null) Assert.That(a.Distance, Is.LessThanOrEqualTo(same.Distance - same.Profile.Length + 0.05f), $"tick {tick}, lane {lane.Id}: agent {a.Id} into {same.Id}");
                        if (last != null && same != last && a.Distance > last.Distance - last.Profile.Length) beside++;
                        if (!rides) car = a;
                        last = a;
                    }
                }
            }

            TrafficStats stats = sim.Stats;
            Assert.That(beside, Is.GreaterThan(100), "motorcycles did filter");
            Assert.That(sim.ActiveCount + sim.PendingCount, Is.EqualTo(0), "every trip ends");
            Assert.That(stats.Arrived, Is.GreaterThan((stats.TripsAdded - stats.NoRoute) * 9 / 10),
                $"{stats.TripsAdded} trips, {stats.NoRoute} without a route, {stats.GridlocksFound} gridlocks, {stats.GridlockRemovals} removed in gridlock, {stats.StuckRemovals} when stuck");
        }

        [Test]
        public void ABusyGridMovedByEventsFlowsToo()
        {
            Filter(FilteringRule.UpTo(50));
            TrafficSim sim = BusyGrid(detail: DetailMode.Nothing);
            for (ulong tick = 1; tick <= 40 * 60 * SimConstants.TicksPerSecond && (tick < 3100 || sim.ActiveCount + sim.PendingCount > 0); tick++) sim.Step(tick);
            Assert.That(sim.ActiveCount + sim.PendingCount, Is.EqualTo(0), "every trip ends");
            Assert.That(sim.Stats.Arrived, Is.GreaterThan((sim.Stats.TripsAdded - sim.Stats.NoRoute) * 9 / 10), "motorcycles riding up to the front strand nobody");
        }

        [Test]
        public void TheCarTableAgreesWithTheManagedStepAndASavedGameGoesOnTheSame()
        {
            Filter(FilteringRule.UpTo(50));
            TrafficSim table = BusyGrid(burst: true), managed = BusyGrid(burst: false);
            ulong tick = 0;
            while (tick < 2000)
            {
                table.Step(++tick);
                managed.Step(tick);
            }

            byte[] saved = Bytes(table);
            Assert.That(Bytes(managed), Is.EqualTo(saved), "car following from the table or from the agents");
            using var r = new System.IO.BinaryReader(new System.IO.MemoryStream(saved));
            TrafficSim back = TrafficSim.ReadState(r, table.Network);
            Assert.That(back.LoadedExactly, Is.True);
            while (tick < 3500)
            {
                table.Step(++tick);
                back.Step(tick);
            }

            Assert.That(Bytes(back), Is.EqualTo(Bytes(table)), "saved with motorcycles beside cars, it goes on as it was");
        }
    }
}
