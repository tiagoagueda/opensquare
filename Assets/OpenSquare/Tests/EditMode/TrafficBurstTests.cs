using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Collections;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The car-following step in Burst (#565) against the managed one: the same networks and
    /// trips, thousands of ticks each way, must leave every agent in the very same state, bit
    /// for bit, and save the same bytes. Only when this passes on the machines that matter is
    /// <see cref="TrafficSim.BurstMovementByDefault"/> turned on. Since round 5 the switch runs the
    /// car table and its one job (gap search and formula, TrafficSim.Cars.cs); the <c>RoundFive</c>
    /// tests run that job's code as plain C#, so they need no Burst and run with the others.
    /// </summary>
    [Category(TestCategories.Slow)]
    public class TrafficBurstTests
    {
        static TrafficSim Traffic(GridNetwork.Options options, int trips, uint seed, bool burst, bool halfCoarse, bool reuse = true, bool motorcycles = false)
        {
            var sim = new TrafficSim(GridNetwork.Build(options)) { BurstMovement = burst, ReuseWithinTick = reuse };
            if (halfCoarse)
            {
                // Detailed only in the south-west quarter: vehicles cross between ticked and event-moved lanes.
                float half = options.BlockSize * options.Columns * 0.5f;
                sim.SetDetail(DetailMode.Area, new Unity.Mathematics.float4(-1000f, -1000f, half, half));
            }

            var driving = new List<int>();
            var walking = new List<int>();
            foreach (Lane lane in sim.Network.Lanes)
            {
                (lane.IsWalkway ? walking : driving).Add(lane.Id);
            }

            var random = new Benchmark.Seeded(seed);
            for (int i = 0; i < trips; i++)
            {
                bool walk = i % 5 == 4;
                List<int> lanes = walk ? walking : driving;
                int from = lanes[random.Range(lanes.Count)], to = lanes[random.Range(lanes.Count)];
                TravelMode mode = walk ? TravelMode.Walk : i % 7 == 3 ? TravelMode.Bus : TravelMode.Car;
                // With motorcycles (issue #926), every third car trip is ridden on one: its own length and driving.
                AgentProfile profile = motorcycles && mode == TravelMode.Car && i % 3 == 0 ? AgentProfile.Motorcycle : null;
                sim.AddTrip(mode, from, sim.Network.Lanes[from].Length * 0.4f, to, sim.Network.Lanes[to].Length * 0.6f,
                    (ulong)random.Range(1, 90 * SimConstants.TicksPerSecond), profile);
            }

            return sim;
        }

        static byte[] Saved(TrafficSim sim)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream))
            {
                sim.WriteState(w);
            }

            return stream.ToArray();
        }

        static int Bits(float f) => System.BitConverter.SingleToInt32Bits(f);

        /// <summary>Every agent's place, speed, step and turn bit for bit; builds a message only for the first that differs.</summary>
        static void AssertSame(TrafficSim managed, TrafficSim burst, ulong tick, string first = "managed", string second = "in Burst", bool explainBurst = true)
        {
            string Explain() => explainBurst ? Why(burst) : "";
            if (burst.ActiveCount != managed.ActiveCount)
            {
                Assert.Fail($"{burst.ActiveCount} agents on the network {second}, {managed.ActiveCount} {first}, at tick {tick}{Explain()}");
            }

            for (int i = 0; i < managed.Active.Count; i++)
            {
                int id = managed.Active[i];
                if (burst.Active[i] != id)
                {
                    Assert.Fail($"agent {burst.Active[i]} {second} where agent {id} is {first}, at tick {tick}{Explain()}");
                }

                TrafficAgent a = managed.Agents[id], b = burst.Agents[id];
                if (Bits(b.Distance) != Bits(a.Distance) || Bits(b.Speed) != Bits(a.Speed) || b.Step != a.Step ||
                    b.RequestedTurn != a.RequestedTurn || b.Granted != a.Granted || b.Waiting != a.Waiting)
                {
                    Assert.Fail($"agent {id} at tick {tick}: place {Bits(a.Distance)} {first} against {Bits(b.Distance)} {second}, "
                        + $"speed {Bits(a.Speed)} against {Bits(b.Speed)}, step {a.Step} against {b.Step}, "
                        + $"turn {a.RequestedTurn} ({a.Granted}, {a.Waiting}) against {b.RequestedTurn} ({b.Granted}, {b.Waiting}){Explain()}");
                }
            }
        }

        /// <summary>The first acceleration the job itself gave differently, which says whether the formula or the step around it differs.</summary>
        static string Why(TrafficSim burst) =>
            burst.BurstMismatch != null ? $". First acceleration that differed: {burst.BurstMismatch}" : ". The job's accelerations all matched the managed formula.";

        static void LogBurstState()
        {
            TestContext.Out.WriteLine($"[burst] Burst compiler enabled: {Unity.Burst.BurstCompiler.IsEnabled} (when off, the job runs as managed code and this proves nothing about Burst's floats)");
        }

        static void RunBothWays(GridNetwork.Options options, int trips, uint seed, int ticks, bool halfCoarse = false)
        {
            LogBurstState();
            TrafficSim managed = Traffic(options, trips, seed, burst: false, halfCoarse);
            TrafficSim burst = Traffic(options, trips, seed, burst: true, halfCoarse);
            burst.CompareBurstWithManaged = true;
            Assert.That(burst.PendingCount, Is.EqualTo(managed.PendingCount));
            int moving = 0;
            for (ulong tick = 1; tick <= (ulong)ticks; tick++)
            {
                managed.Step(tick);
                burst.Step(tick);
                moving = System.Math.Max(moving, managed.ActiveCount);
                AssertSame(managed, burst, tick); // every tick, so a failure names the first tick that differs
            }

            Assert.That(burst.BurstMismatch, Is.Null, "every acceleration the job gave matched the managed step's, and the car table the agents");
            Assert.That(Saved(burst), Is.EqualTo(Saved(managed)), "the same game saved either way");
            Assert.That(moving, Is.GreaterThan(100), "the run had traffic to compare");
            Assert.That(burst.CarsFromJob, Is.GreaterThan(0), "the job worked out accelerations");
            TestContext.Out.WriteLine($"[burst] {ticks} ticks identical, up to {moving} agents on the network; "
                + $"{burst.CarsFromJob} accelerations from the job, {burst.CarsLeftManaged} left to the managed step");
        }

        [Test]
        public void TheBurstJobGivesTheManagedFormulasFloats()
        {
            // The formula alone, a million seeded inputs: if this fails the job's code differs
            // (look for vfmadd, rcpss or rsqrtss in the Burst Inspector); if only the runs below fail, the step around it does.
            LogBurstState();
            IdmInput[] all = IdmMathTests.Inputs(1_000_000, 565);
            using var inputs = new NativeArray<IdmInput>(all, Allocator.Persistent);
            using var accels = new NativeArray<float>(all.Length, Allocator.Persistent);
            TrafficSim.IdmAccelerationsInBurst(inputs, accels);
            for (int i = 0; i < all.Length; i++)
            {
                float managed = IdmMath.Accel(all[i]);
                if (Bits(accels[i]) != Bits(managed))
                {
                    IdmInput x = all[i];
                    Assert.Fail($"input {i}: managed {managed:R} ({Bits(managed)}), Burst {accels[i]:R} ({Bits(accels[i])}); "
                        + $"Accel {x.Accel:R}, Decel {x.Decel:R}, MinGap {x.MinGap:R}, Headway {x.Headway:R}, HeadwayFactor {x.HeadwayFactor:R}, "
                        + $"V {x.V:R}, LeaderSpeed {x.LeaderSpeed:R}, Gap {x.Gap:R}, Free {x.Free:R}, Braking {x.Braking:R}, Desired {x.Desired:R}");
                }
            }
        }

        [Test]
        public void BurstCarFollowingMatchesTheManagedStepOnASignalledGrid()
        {
            RunBothWays(new GridNetwork.Options { Columns = 8, Rows = 8, FourWayControl = IntersectionControl.Signal }, 900, 565, 6000);
        }

        [Test]
        public void BurstCarFollowingMatchesTheManagedStepWithStopSignsAndCoarseLanes()
        {
            var options = new GridNetwork.Options { Columns = 6, Rows = 6, FourWayControl = IntersectionControl.StopSign };
            RunBothWays(options, 600, 1565, 4000, halfCoarse: true);
        }

        [Test]
        public void BurstCarFollowingMatchesTheManagedStepWithLaneChanges()
        {
            // Two lanes each way (round 4): vehicles change lanes to reach their turns, and let others in.
            RunBothWays(new GridNetwork.Options { Columns = 8, Rows = 8, TwoLanesEachWay = true }, 1600, 2565, 4000);
        }

        [Test]
        public void BurstCarFollowingMatchesTheManagedStepAtRoundabouts()
        {
            // Round 5: vehicles on the ring follow the ones on the turns ahead of them (the gap search's next steps).
            RunBothWays(new GridNetwork.Options { Columns = 6, Rows = 6, FourWayControl = IntersectionControl.Roundabout }, 700, 77, 4000);
        }

        [Test]
        public void BurstCarFollowingMatchesTheManagedStepThroughWeatherFloodsSavesAndRoadEdits()
        {
            // Round 5 keeps free speeds from tick to tick: weather, snow, water, wear and emergency vehicles must all reach them.
            LogBurstState();
            RunThroughChanges(burst: true, asManaged: false, 4500);
        }

        // ---------------------------------------------------------------- round 5: the car table

        /// <summary>
        /// Round 5 (#565): the car table and its job against the managed step, the job's code run as plain C#
        /// (<see cref="TrafficSim.RunCarJobAsManaged"/>). Every tick the table must agree with the agents, every
        /// acceleration the job gives with the managed step's own (<see cref="TrafficSim.CompareBurstWithManaged"/>),
        /// and every agent's state bit for bit; then the saved bytes. This checks the table and the gap search
        /// without the Burst compiler; the Burst tests above check Burst's floats.
        /// </summary>
        static void RunRoundFive(GridNetwork.Options options, int trips, uint seed, int ticks, bool halfCoarse, bool motorcycles = false)
        {
            TrafficSim managed = Traffic(options, trips, seed, burst: false, halfCoarse, motorcycles: motorcycles);
            TrafficSim table = Traffic(options, trips, seed, burst: true, halfCoarse, motorcycles: motorcycles);
            table.RunCarJobAsManaged = true;
            table.CompareBurstWithManaged = true;
            int moving = 0;
            for (ulong tick = 1; tick <= (ulong)ticks; tick++)
            {
                managed.Step(tick);
                table.Step(tick);
                moving = System.Math.Max(moving, managed.ActiveCount);
                AssertSame(managed, table, tick, "managed", "from the car table");
                Assert.That(table.BurstMismatch, Is.Null, $"at tick {tick}");
            }

            Assert.That(Saved(table), Is.EqualTo(Saved(managed)), "the same game saved either way");
            Assert.That(moving, Is.GreaterThan(100), "the run had traffic to compare");
            Assert.That(table.CarsFromJob, Is.GreaterThan(0), "the job worked out accelerations");
            Assert.That(table.CarTableCount, Is.GreaterThan(0), "vehicles in the table");
            TestContext.Out.WriteLine($"[round 5] {ticks} ticks identical, up to {moving} agents on the network; "
                + $"{table.CarsFromJob} accelerations from the job, {table.CarsLeftManaged} left to the managed step");
        }

        [Test]
        public void RoundFiveMatchesTheManagedStepOnASignalledGrid()
        {
            RunRoundFive(new GridNetwork.Options { Columns = 8, Rows = 8, FourWayControl = IntersectionControl.Signal }, 900, 565, 2500, false);
        }

        [Test]
        public void RoundFiveMatchesTheManagedStepWithMotorcyclesInTheTraffic()
        {
            // Motorcycles among the cars (issue #926): their profile reaches the car table like any other.
            RunRoundFive(new GridNetwork.Options { Columns = 8, Rows = 8, TwoLanesEachWay = true }, 1600, 2565, 2500, false, motorcycles: true);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RoundFiveMatchesTheManagedStepWithMotorcyclesFilteringBetweenTheQueues(bool halfCoarse)
        {
            // Motorcycles that change places with the cars beside them (issue #935): the table keeps the queues' new order.
            MotorcycleRules.SetTreatment(null, null, new CountryRule<FilteringRule>(FilteringRule.UpTo(50)), null);
            try
            {
                RunRoundFive(new GridNetwork.Options { Columns = 8, Rows = 8, TwoLanesEachWay = true, FourWayControl = IntersectionControl.Signal }, 1600, 9350, 2500, halfCoarse, motorcycles: true);
            }
            finally
            {
                MotorcycleRules.Clear();
            }
        }

        [Test]
        public void RoundFiveMatchesTheManagedStepWithLaneChanges()
        {
            RunRoundFive(new GridNetwork.Options { Columns = 8, Rows = 8, TwoLanesEachWay = true }, 1600, 2565, 2500, false);
        }

        [Test]
        public void RoundFiveMatchesTheManagedStepWithLaneChangesStopSignsAndCoarseLanes()
        {
            // Half the map moved by events: vehicles behind one moved by events are left to the managed step.
            var options = new GridNetwork.Options { Columns = 6, Rows = 6, TwoLanesEachWay = true, FourWayControl = IntersectionControl.StopSign };
            RunRoundFive(options, 900, 3565, 2500, true);
        }

        [Test]
        public void RoundFiveMatchesTheManagedStepAtRoundabouts()
        {
            RunRoundFive(new GridNetwork.Options { Columns = 6, Rows = 6, FourWayControl = IntersectionControl.Roundabout }, 700, 77, 2500, false);
        }

        [Test]
        public void RoundFiveMatchesTheManagedStepThroughWeatherFloodsSavesAndRoadEdits()
        {
            RunThroughChanges(burst: false, asManaged: true, 4500);
        }

        [Test]
        public void TheCarTableComesAndGoesWithTheSwitch()
        {
            // Turned on with traffic already moving, the table is made from the queues; turned off, nobody is left in it.
            var options = new GridNetwork.Options { Columns = 6, Rows = 6, FourWayControl = IntersectionControl.Signal };
            TrafficSim managed = Traffic(options, 600, 6565, burst: false, false);
            TrafficSim sim = Traffic(options, 600, 6565, burst: false, false);
            sim.BurstAdmission = true; // round 6: used only while the car table is kept
            sim.CompareBurstWithManaged = true;
            sim.RunCarJobAsManaged = true;
            for (ulong tick = 1; tick <= 1500; tick++)
            {
                if (tick == 400)
                {
                    sim.BurstMovement = true;
                    Assert.That(sim.CarTableCount, Is.GreaterThan(0), "made from the queues");
                    Assert.That(sim.CarTableDiscrepancy(), Is.Null);
                }

                if (tick == 900)
                {
                    sim.GatherForBurst = true; // round 4's gather: no table
                    Assert.That(sim.CarTableCount, Is.EqualTo(0));
                }

                if (tick == 1100)
                {
                    sim.GatherForBurst = false;
                    Assert.That(sim.CarTableDiscrepancy(), Is.Null);
                }

                if (tick == 1300)
                {
                    sim.BurstMovement = false;
                    Assert.That(sim.CarTableCount, Is.EqualTo(0), "nobody left in the table");
                }

                managed.Step(tick);
                sim.Step(tick);
                AssertSame(managed, sim, tick, "managed", "switched on and off");
            }

            Assert.That(sim.BurstMismatch, Is.Null);
            Assert.That(Saved(sim), Is.EqualTo(Saved(managed)));
        }

        /// <summary>
        /// The weather, snow, water on lanes and junctions, road wear and emergency vehicles change free speeds while
        /// the car table keeps them; a save is loaded and the roads rebuilt part way. Managed against the table.
        /// </summary>
        static void RunThroughChanges(bool burst, bool asManaged, int ticks, bool admission = false)
        {
            var options = new GridNetwork.Options { Columns = 8, Rows = 8, FourWayControl = IntersectionControl.Signal, TwoLanesEachWay = true };
            TrafficSim managed = Traffic(options, 1400, 4565, burst: false, false);
            TrafficSim table = Traffic(options, 1400, 4565, burst: true, false);
            void Prepare(TrafficSim sim, bool isTable)
            {
                sim.IsEmergency = id => id % 37 == 5;
                if (isTable)
                {
                    sim.BurstMovement = true;
                    sim.BurstAdmission = admission; // round 6: junction conflicts from the admission job too
                    sim.RunCarJobAsManaged = asManaged;
                    sim.CompareBurstWithManaged = true;
                }
            }

            // The table's copies are made with the switch on by default, so they keep their tables from the start.
            TrafficSim Made(bool isTable, System.Func<TrafficSim> make)
            {
                bool before = TrafficSim.BurstMovementByDefault;
                TrafficSim.BurstMovementByDefault = isTable;
                try
                {
                    return make();
                }
                finally
                {
                    TrafficSim.BurstMovementByDefault = before;
                }
            }

            TrafficSim Loaded(TrafficSim sim, bool isTable)
            {
                byte[] bytes = Saved(sim);
                return Made(isTable, () =>
                {
                    using var stream = new MemoryStream(bytes);
                    using var r = new BinaryReader(stream);
                    return TrafficSim.ReadState(r, sim.Network);
                });
            }

            Prepare(managed, false);
            Prepare(table, true);
            int moving = 0;
            long fromJob = 0;
            for (ulong tick = 1; tick <= (ulong)ticks; tick++)
            {
                foreach (TrafficSim sim in new[] { managed, table })
                {
                    TrafficNetwork network = sim.Network;
                    int lanes = network.Lanes.Count, junctions = network.Intersections.Count;
                    if (tick == 700) sim.SetWeather(0.7f, 1.4f);
                    if (tick == 1100) for (int l = 0; l < lanes; l += 7) network.SetSnowLoss(l, 300);
                    if (tick == 1500) for (int l = 0; l < lanes; l += 11) network.SetWater(l, 120);
                    if (tick == 1700) for (int j = 0; j < junctions; j += 9) network.SetJunctionWater(j, 90);
                    if (tick == 1900) for (int l = 0; l < lanes; l += 5) network.SetWearLoss(l, 200);
                    if (tick == 2300)
                    {
                        sim.SetWeather(1f, 1f);
                        for (int l = 0; l < lanes; l += 7) network.SetSnowLoss(l, 0);
                    }

                    if (tick == 2700)
                    {
                        for (int l = 0; l < lanes; l += 11) network.SetWater(l, 0);
                        for (int j = 0; j < junctions; j += 9) network.SetJunctionWater(j, 0);
                    }
                }

                if (tick == 3000)
                {
                    // A save loaded: the table is made again from the loaded queues.
                    Assert.That(table.BurstMismatch, Is.Null);
                    fromJob += table.CarsFromJob;
                    managed = Loaded(managed, false);
                    table = Loaded(table, true);
                    Assert.That(table.CarTableDiscrepancy(), Is.Null, "the table made as the game loaded");
                    Prepare(managed, false);
                    Prepare(table, true);
                }

                if (tick == 3400)
                {
                    float half = options.BlockSize * options.Columns * 0.5f;
                    managed.SetDetail(DetailMode.Area, new Unity.Mathematics.float4(-1000f, -1000f, half, half));
                    table.SetDetail(DetailMode.Area, new Unity.Mathematics.float4(-1000f, -1000f, half, half));
                }

                if (tick == 4000)
                {
                    // A road edit: every vehicle is put back on the new lanes, through the queues.
                    Assert.That(table.BurstMismatch, Is.Null);
                    fromJob += table.CarsFromJob;
                    TrafficSim oldManaged = managed, oldTable = table;
                    managed = Made(false, () => TrafficSim.Rebuild(oldManaged, GridNetwork.Build(options)));
                    table = Made(true, () => TrafficSim.Rebuild(oldTable, GridNetwork.Build(options)));
                    Assert.That(table.CarTableDiscrepancy(), Is.Null, "the table made as the vehicles were put back");
                    Prepare(managed, false);
                    Prepare(table, true);
                }

                managed.Step(tick);
                table.Step(tick);
                moving = System.Math.Max(moving, managed.ActiveCount);
                AssertSame(managed, table, tick, "managed", "from the car table");
            }

            fromJob += table.CarsFromJob;
            if (admission)
            {
                Assert.That(table.TailsFromJob, Is.GreaterThan(0), "conflict checks answered from the admission job");
            }

            Assert.That(table.BurstMismatch, Is.Null, "every acceleration the job gave matched the managed step's, and the car table the agents");
            Assert.That(Saved(table), Is.EqualTo(Saved(managed)), "the same game saved either way");
            Assert.That(moving, Is.GreaterThan(100), "the run had traffic to compare");
            Assert.That(fromJob, Is.GreaterThan(0), "the job worked out accelerations");
            TestContext.Out.WriteLine($"[round 5] {ticks} ticks identical through weather, snow, water, wear, a load and a road edit, "
                + $"up to {moving} agents, {fromJob} accelerations from the job ({(burst ? "Burst" : "as managed code")}){(admission ? $", {table.TailsFromJob} conflict checks from the admission job since the road edit" : "")}");
        }

        // ---------------------------------------------------------------- round 6: junction admission's tails in Burst

        /// <summary>
        /// Round 6 (#565): with <see cref="TrafficSim.BurstAdmission"/>, junction admission's conflict check reads every
        /// turn's tail from one job over the car table (TrafficSim.AdmissionBurst.cs). Against the managed step: every
        /// tail the job told is checked against <see cref="TrafficSim.TailOnTurn"/> where it is used
        /// (<see cref="TrafficSim.CompareBurstWithManaged"/>), every agent's state bit for bit every tick, then the saved
        /// bytes. <paramref name="asManaged"/> runs both jobs' code as plain C#, so the table and the walk are checked
        /// without the Burst compiler; otherwise they run in Burst when it is on.
        /// </summary>
        static void RunRoundSix(GridNetwork.Options options, int trips, uint seed, int ticks, bool halfCoarse, bool asManaged)
        {
            if (!asManaged)
            {
                LogBurstState();
            }

            TrafficSim managed = Traffic(options, trips, seed, burst: false, halfCoarse);
            TrafficSim burst = Traffic(options, trips, seed, burst: true, halfCoarse);
            burst.BurstAdmission = true;
            burst.RunCarJobAsManaged = asManaged;
            burst.CompareBurstWithManaged = true;
            int moving = 0;
            for (ulong tick = 1; tick <= (ulong)ticks; tick++)
            {
                managed.Step(tick);
                burst.Step(tick);
                moving = System.Math.Max(moving, managed.ActiveCount);
                AssertSame(managed, burst, tick, "managed", asManaged ? "with the admission job as managed code" : "with Burst admission");
                Assert.That(burst.BurstMismatch, Is.Null, $"at tick {tick}");
            }

            Assert.That(Saved(burst), Is.EqualTo(Saved(managed)), "the same game saved either way");
            Assert.That(moving, Is.GreaterThan(100), "the run had traffic to compare");
            Assert.That(burst.TailsFromJob, Is.GreaterThan(0), "conflict checks answered from the admission job");
            Assert.That(burst.TailsOnChecked, Is.GreaterThan(0), "buses' tails on turns, found by the job and checked");
            TestContext.Out.WriteLine($"[round 6] {ticks} ticks identical, up to {moving} agents on the network; {burst.TailsFromJob} conflict checks from the job, "
                + $"{burst.TailsLeftManaged} asked the managed way, {burst.TailsOnChecked} tails on turns checked; {burst.CarsFromJob} accelerations from the car job");
        }

        [Test]
        public void RoundSixMatchesTheManagedStepOnASignalledGrid()
        {
            RunRoundSix(new GridNetwork.Options { Columns = 8, Rows = 8, FourWayControl = IntersectionControl.Signal }, 900, 565, 2500, false, asManaged: true);
        }

        [Test]
        public void RoundSixMatchesTheManagedStepWithLaneChanges()
        {
            RunRoundSix(new GridNetwork.Options { Columns = 8, Rows = 8, TwoLanesEachWay = true }, 1600, 2565, 2500, false, asManaged: true);
        }

        [Test]
        public void RoundSixMatchesTheManagedStepWithLaneChangesStopSignsAndCoarseLanes()
        {
            // Half the map moved by events: their tails are asked the managed way, and letting one through changes the queues.
            var options = new GridNetwork.Options { Columns = 6, Rows = 6, TwoLanesEachWay = true, FourWayControl = IntersectionControl.StopSign };
            RunRoundSix(options, 900, 3565, 2500, true, asManaged: true);
        }

        [Test]
        public void RoundSixMatchesTheManagedStepAtRoundabouts()
        {
            RunRoundSix(new GridNetwork.Options { Columns = 6, Rows = 6, FourWayControl = IntersectionControl.Roundabout }, 700, 77, 2500, false, asManaged: true);
        }

        [Test]
        public void RoundSixMatchesTheManagedStepThroughWeatherFloodsSavesAndRoadEdits()
        {
            RunThroughChanges(burst: false, asManaged: true, 4500, admission: true);
        }

        [Test]
        public void BurstAdmissionMatchesTheManagedStepOnASignalledGrid()
        {
            RunRoundSix(new GridNetwork.Options { Columns = 8, Rows = 8, FourWayControl = IntersectionControl.Signal }, 900, 565, 6000, false, asManaged: false);
        }

        [Test]
        public void BurstAdmissionMatchesTheManagedStepWithStopSignsAndCoarseLanes()
        {
            var options = new GridNetwork.Options { Columns = 6, Rows = 6, FourWayControl = IntersectionControl.StopSign };
            RunRoundSix(options, 600, 1565, 4000, true, asManaged: false);
        }

        [Test]
        public void BurstAdmissionMatchesTheManagedStepWithLaneChanges()
        {
            RunRoundSix(new GridNetwork.Options { Columns = 8, Rows = 8, TwoLanesEachWay = true }, 1600, 2565, 4000, false, asManaged: false);
        }

        [Test]
        public void BurstAdmissionMatchesTheManagedStepAtRoundabouts()
        {
            RunRoundSix(new GridNetwork.Options { Columns = 6, Rows = 6, FourWayControl = IntersectionControl.Roundabout }, 700, 77, 4000, false, asManaged: false);
        }

        [Test]
        public void BurstAdmissionMatchesTheManagedStepThroughWeatherFloodsSavesAndRoadEdits()
        {
            LogBurstState();
            RunThroughChanges(burst: true, asManaged: false, 4500, admission: true);
        }

        [Test]
        public void TheStateHashTraceIsTheSameTwiceAndMatchesTheManagedStep()
        {
            // The player's -osstatehashtrace (TrafficStateTrace): two runs on one machine write the same bytes, and every
            // grid run with Burst matches the managed step. On two machines the files must match too (docs/PERFORMANCE.md).
            // A name of its own for each run: another process on the machine may hold a trace of the same name open.
            string run = System.Guid.NewGuid().ToString("N");
            string first = Path.Combine(Path.GetTempPath(), $"opensquare-trace-{run}-1.txt"), second = Path.Combine(Path.GetTempPath(), $"opensquare-trace-{run}-2.txt");
            try
            {
                Assert.That(TrafficStateTrace.Run(300, first), Is.EqualTo(0), "every grid identical to the managed step");
                Assert.That(TrafficStateTrace.Run(300, second), Is.EqualTo(0));
                Assert.That(File.ReadAllBytes(second), Is.EqualTo(File.ReadAllBytes(first)), "the same trace twice");
                string[] lines = File.ReadAllLines(first);
                Assert.That(lines.Length, Is.GreaterThan(900), "a line a tick for each grid");
                Assert.That(lines[lines.Length - 1], Does.StartWith("end: every grid identical"));

                // #981: each tick line carries the whole hash and one hash for each part of the step, which
                // Tools/ci/state_hash_compare.py reads to name the part that first differs between two machines.
                Assert.That(lines[1], Does.StartWith("columns: grid tick agents hash place speed step turn admission"));
                string[] tick = lines[2].Split(' ');
                Assert.That(tick.Length, Is.EqualTo(4 + TrafficStateTrace.PartNames.Length), lines[2]);
                Assert.That(tick[0], Is.EqualTo("busy"));
                Assert.That(tick[1], Is.EqualTo("1"));
                Assert.That(tick[3].Length, Is.EqualTo(16));
                Assert.That(tick[4].Length, Is.EqualTo(8));
                Assert.That(TrafficStateTrace.TickLine("g", 7, 3, 0xabUL, new[] { 0x1_0000_0002UL }), Is.EqualTo("g 7 3 00000000000000ab 00000003"));
            }
            finally
            {
                File.Delete(first);
                File.Delete(second);
            }
        }

        // ---------------------------------------------------------------- round 4: the managed step, reorganised

        /// <summary>
        /// Round 4 (#565) reuses within a tick what the step worked out already (free speeds, tails on turns),
        /// reads lengths, limits and time gaps from flat copies, and skips the power for stopped vehicles and
        /// those at their free speed. Run with <see cref="TrafficSim.ReuseWithinTick"/> off and on, the step
        /// must leave every agent in the very same state every tick, and save the same bytes. Managed both
        /// ways, so it runs with the other tests (no Burst needed).
        /// </summary>
        static void RunBeforeAndAfterRoundFour(GridNetwork.Options options, int trips, uint seed, int ticks, bool halfCoarse)
        {
            TrafficSim before = Traffic(options, trips, seed, burst: false, halfCoarse, reuse: false);
            TrafficSim after = Traffic(options, trips, seed, burst: false, halfCoarse, reuse: true);
            int moving = 0;
            for (ulong tick = 1; tick <= (ulong)ticks; tick++)
            {
                before.Step(tick);
                after.Step(tick);
                moving = System.Math.Max(moving, before.ActiveCount);
                AssertSame(before, after, tick, "as before round 4", "after it", explainBurst: false);
            }

            Assert.That(Saved(after), Is.EqualTo(Saved(before)), "the same game saved either way");
            Assert.That(moving, Is.GreaterThan(100), "the run had traffic to compare");
            Assert.That(after.Stats.LaneChanges, Is.EqualTo(before.Stats.LaneChanges));
            TestContext.Out.WriteLine($"[round 4] {ticks} ticks identical, up to {moving} agents on the network, {after.Stats.LaneChanges} lane changes");
        }

        [Test]
        public void RoundFourMatchesTheStepBeforeItOnASignalledGrid()
        {
            RunBeforeAndAfterRoundFour(new GridNetwork.Options { Columns = 8, Rows = 8, FourWayControl = IntersectionControl.Signal }, 900, 565, 2500, false);
        }

        [Test]
        public void RoundFourMatchesTheStepBeforeItWithLaneChangesStopSignsAndCoarseLanes()
        {
            var options = new GridNetwork.Options { Columns = 6, Rows = 6, TwoLanesEachWay = true, FourWayControl = IntersectionControl.StopSign };
            Assert.That(GridNetwork.Build(options).HasLaneChanges, Is.True, "two lanes each way: lanes to change into");
            RunBeforeAndAfterRoundFour(options, 900, 3565, 2500, true);
        }

        [Test]
        public void RoundFourMatchesTheStepBeforeItAtRoundabouts()
        {
            RunBeforeAndAfterRoundFour(new GridNetwork.Options { Columns = 6, Rows = 6, FourWayControl = IntersectionControl.Roundabout }, 700, 77, 2500, false);
        }
    }

    /// <summary>The traffic step with car following managed and in Burst (#565), on the benchmark's busy grid.</summary>
    [Category(Benchmark.Category)]
    [Category(TestCategories.Slow)]
    public class TrafficBurstBenchmarks
    {
        static TrafficSim BusyGrid(bool burst, out ulong tick, bool reuse = true, bool gather = false, bool admission = false)
        {
            var sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options { Columns = 12, Rows = 12 }))
            {
                GatherForBurst = gather, // round 4's gather instead of the car table (round 5)
                BurstMovement = burst,
                BurstAdmission = admission, // round 6: junction conflicts from the admission job
                ReuseWithinTick = reuse,
            };
            var lanes = new List<int>();
            foreach (Lane lane in sim.Network.Lanes)
            {
                if (!lane.IsWalkway) lanes.Add(lane.Id);
            }

            var random = new Benchmark.Seeded(378);
            for (int i = 0; i < 2000; i++)
            {
                int from = lanes[random.Range(lanes.Count)], to = lanes[random.Range(lanes.Count)];
                sim.AddTrip(TravelMode.Car, from, sim.Network.Lanes[from].Length * 0.5f, to, sim.Network.Lanes[to].Length * 0.5f,
                    (ulong)random.Range(1, 60 * SimConstants.TicksPerSecond));
            }

            tick = 0;
            for (int i = 0; i < 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(++tick);
            }

            return sim;
        }

        [Test]
        public void TrafficTickManagedAndInBurst()
        {
            TrafficSim managed = BusyGrid(false, out ulong t0);
            Benchmark.Measure($"traffic step, 12 x 12 grid, {managed.ActiveCount} cars, car following managed", 2.0, 0, 30 * SimConstants.TicksPerSecond,
                () => managed.Step(++t0));
            TrafficSim burst = BusyGrid(true, out ulong t1);
            Benchmark.Measure($"traffic step, 12 x 12 grid, {burst.ActiveCount} cars, car following in Burst", 2.0, 0, 30 * SimConstants.TicksPerSecond,
                () => burst.Step(++t1));
            TestContext.Out.WriteLine($"[benchmark] Burst compiler enabled: {Unity.Burst.BurstCompiler.IsEnabled}");
        }

        [Test]
        public void TrafficTickBeforeAndAfterRoundFour()
        {
            // Round 4 (#565): the same step, reusing within a tick what it worked out already and reading flat copies.
            TrafficSim before = BusyGrid(false, out ulong t0, reuse: false);
            Benchmark.Measure($"traffic step, 12 x 12 grid, {before.ActiveCount} cars, managed as before round 4", 2.0, 0, 30 * SimConstants.TicksPerSecond,
                () => before.Step(++t0));
            TrafficSim after = BusyGrid(false, out ulong t1);
            Benchmark.Measure($"traffic step, 12 x 12 grid, {after.ActiveCount} cars, managed after round 4", 2.0, 0, 30 * SimConstants.TicksPerSecond,
                () => after.Step(++t1));
        }

        [Test]
        public void TrafficTickBeforeAndAfterRoundFive()
        {
            // Round 5 (#565): car following in Burst from the car table, gap search in the job, against the managed
            // step and round 4's Burst car following (every vehicle's inputs gathered each tick).
            TrafficSim managed = BusyGrid(false, out ulong t0);
            Benchmark.Measure($"traffic step, 12 x 12 grid, {managed.ActiveCount} cars, managed", 2.0, 0, 30 * SimConstants.TicksPerSecond,
                () => managed.Step(++t0));
            TrafficSim gather = BusyGrid(true, out ulong t1, gather: true);
            Benchmark.Measure($"traffic step, 12 x 12 grid, {gather.ActiveCount} cars, Burst car following as round 4 (gathered)", 2.0, 0, 30 * SimConstants.TicksPerSecond,
                () => gather.Step(++t1));
            TrafficSim table = BusyGrid(true, out ulong t2);
            Benchmark.Measure($"traffic step, 12 x 12 grid, {table.ActiveCount} cars, Burst car following from the car table (round 5)", 2.0, 0, 30 * SimConstants.TicksPerSecond,
                () => table.Step(++t2));
            TestContext.Out.WriteLine($"[benchmark] round 5: {table.CarsFromJob} accelerations from the job, {table.CarsLeftManaged} left to the managed step");
            TestContext.Out.WriteLine($"[benchmark] Burst compiler enabled: {Unity.Burst.BurstCompiler.IsEnabled}");
        }

        [Test]
        public void TrafficTickBeforeAndAfterRoundSix()
        {
            // Round 6 (#565): junction admission's tails from a Burst job over the car table, against round 5 (car following
            // in Burst, admission managed) and the managed step.
            TrafficSim managed = BusyGrid(false, out ulong t0);
            Benchmark.Measure($"traffic step, 12 x 12 grid, {managed.ActiveCount} cars, managed", 2.0, 0, 30 * SimConstants.TicksPerSecond,
                () => managed.Step(++t0));
            TrafficSim five = BusyGrid(true, out ulong t1);
            Benchmark.Measure($"traffic step, 12 x 12 grid, {five.ActiveCount} cars, Burst car following (round 5), admission managed", 2.0, 0, 30 * SimConstants.TicksPerSecond,
                () => five.Step(++t1));
            TrafficSim six = BusyGrid(true, out ulong t2, admission: true);
            Benchmark.Measure($"traffic step, 12 x 12 grid, {six.ActiveCount} cars, Burst car following and admission (round 6)", 2.0, 0, 30 * SimConstants.TicksPerSecond,
                () => six.Step(++t2));
            TestContext.Out.WriteLine($"[benchmark] round 6: {six.TailsFromJob} conflict checks from the job, {six.TailsLeftManaged} asked the managed way");
            TestContext.Out.WriteLine($"[benchmark] Burst compiler enabled: {Unity.Burst.BurstCompiler.IsEnabled}");
        }

        [Test]
        public void TrafficStepByPart()
        {
            // Where the step's time goes (TrafficStepPart), over 30 s of the busy grid: managed, with Burst car following
            // as round 4 did it (gathered), from the car table (round 5), and with Burst admission too (round 6).
            foreach ((bool burst, bool gather, bool admission, string way) in new[]
                     {
                         (false, false, false, "managed"), (true, true, false, "car following in Burst, gathered (round 4)"),
                         (true, false, false, "car following in Burst from the car table (round 5)"),
                         (true, false, true, "car following and admission in Burst (round 6)"),
                     })
            {
                TrafficSim sim = BusyGrid(burst, out ulong tick, gather: gather, admission: admission);
                sim.MeasureParts = true;
                int ticks = 30 * SimConstants.TicksPerSecond;
                for (int i = 0; i < ticks; i++)
                {
                    sim.Step(++tick);
                }

                double total = 0;
                foreach (TrafficStepPart part in System.Enum.GetValues(typeof(TrafficStepPart)))
                {
                    total += sim.PartMilliseconds(part);
                }

                TestContext.Out.WriteLine($"[benchmark] traffic step by part, 12 x 12 grid, {sim.ActiveCount} cars, {way}: mean {total / ticks:0.000} ms a tick");
                foreach (TrafficStepPart part in System.Enum.GetValues(typeof(TrafficStepPart)))
                {
                    double ms = sim.PartMilliseconds(part);
                    TestContext.Out.WriteLine($"[benchmark]   {part}: {ms / ticks:0.0000} ms a tick, {(total > 0 ? 100.0 * ms / total : 0):0.0}%");
                }

                Assert.That(total, Is.GreaterThan(0), "the parts were timed");
            }

            TestContext.Out.WriteLine($"[benchmark] Burst compiler enabled: {Unity.Burst.BurstCompiler.IsEnabled}");
        }

        [Test]
        public void CarFollowingFormulaManagedAndInBurst()
        {
            // The formula alone for 10 000 vehicles (M4's full-detail target): the most Burst can save, without the gather.
            IdmInput[] all = IdmMathTests.Inputs(10_000, 378);
            var managed = new float[all.Length];
            Benchmark.Measure("IDM accelerations, 10 000 vehicles, managed", 2.0, 5, 50, () =>
            {
                for (int i = 0; i < all.Length; i++)
                {
                    managed[i] = IdmMath.Accel(all[i]);
                }
            });

            using var inputs = new NativeArray<IdmInput>(all, Allocator.Persistent);
            using var accels = new NativeArray<float>(all.Length, Allocator.Persistent);
            Benchmark.Measure("IDM accelerations, 10 000 vehicles, in Burst", 2.0, 5, 50, () => TrafficSim.IdmAccelerationsInBurst(inputs, accels));
            TestContext.Out.WriteLine($"[benchmark] Burst compiler enabled: {Unity.Burst.BurstCompiler.IsEnabled}");
        }
    }
}
