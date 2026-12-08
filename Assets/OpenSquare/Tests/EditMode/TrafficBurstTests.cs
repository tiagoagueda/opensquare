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
    /// <see cref="TrafficSim.BurstMovementByDefault"/> turned on.
    /// </summary>
    public class TrafficBurstTests
    {
        static TrafficSim Traffic(GridNetwork.Options options, int trips, uint seed, bool burst, bool halfCoarse, bool reuse = true)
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
                sim.AddTrip(mode, from, sim.Network.Lanes[from].Length * 0.4f, to, sim.Network.Lanes[to].Length * 0.6f,
                    (ulong)random.Range(1, 90 * SimConstants.TicksPerSecond));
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

            Assert.That(burst.BurstMismatch, Is.Null, "every acceleration the job gave matched the managed formula");
            Assert.That(Saved(burst), Is.EqualTo(Saved(managed)), "the same game saved either way");
            Assert.That(moving, Is.GreaterThan(100), "the run had traffic to compare");
            TestContext.Out.WriteLine($"[burst] {ticks} ticks identical, up to {moving} agents on the network");
        }

        [Test]
        [Explicit("Burst is off until this passes on pegasus with the Burst compiler on: see PERFORMANCE.md, Traffic step")]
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
        [Explicit("Burst is off until this passes on pegasus with the Burst compiler on: see PERFORMANCE.md, Traffic step")]
        public void BurstCarFollowingMatchesTheManagedStepOnASignalledGrid()
        {
            RunBothWays(new GridNetwork.Options { Columns = 8, Rows = 8, FourWayControl = IntersectionControl.Signal }, 900, 565, 6000);
        }

        [Test]
        [Explicit("Burst is off until this passes on pegasus with the Burst compiler on: see PERFORMANCE.md, Traffic step")]
        public void BurstCarFollowingMatchesTheManagedStepWithStopSignsAndCoarseLanes()
        {
            var options = new GridNetwork.Options { Columns = 6, Rows = 6, FourWayControl = IntersectionControl.StopSign };
            RunBothWays(options, 600, 1565, 4000, halfCoarse: true);
        }

        [Test]
        [Explicit("Burst is off until this passes on pegasus with the Burst compiler on: see PERFORMANCE.md, Traffic step")]
        public void BurstCarFollowingMatchesTheManagedStepWithLaneChanges()
        {
            // Two lanes each way (round 4): vehicles change lanes to reach their turns, and let others in.
            RunBothWays(new GridNetwork.Options { Columns = 8, Rows = 8, TwoLanesEachWay = true }, 1600, 2565, 4000);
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
    public class TrafficBurstBenchmarks
    {
        static TrafficSim BusyGrid(bool burst, out ulong tick, bool reuse = true)
        {
            var sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options { Columns = 12, Rows = 12 })) { BurstMovement = burst, ReuseWithinTick = reuse };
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
        public void TrafficStepByPart()
        {
            // Where the step's time goes (TrafficStepPart), managed and with Burst car following, over 30 s of the busy grid.
            foreach (bool burst in new[] { false, true })
            {
                TrafficSim sim = BusyGrid(burst, out ulong tick);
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

                string way = burst ? "car following in Burst" : "managed";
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
