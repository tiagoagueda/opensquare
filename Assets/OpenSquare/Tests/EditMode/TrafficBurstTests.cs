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
        static TrafficSim Traffic(GridNetwork.Options options, int trips, uint seed, bool burst, bool halfCoarse)
        {
            var sim = new TrafficSim(GridNetwork.Build(options)) { BurstMovement = burst };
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

        /// <summary>Every agent's place, speed and step bit for bit; builds a message only for the first that differs.</summary>
        static void AssertSame(TrafficSim managed, TrafficSim burst, ulong tick)
        {
            if (burst.ActiveCount != managed.ActiveCount)
            {
                Assert.Fail($"{burst.ActiveCount} agents on the network in Burst, {managed.ActiveCount} managed, at tick {tick}{Why(burst)}");
            }

            for (int i = 0; i < managed.Active.Count; i++)
            {
                int id = managed.Active[i];
                if (burst.Active[i] != id)
                {
                    Assert.Fail($"agent {burst.Active[i]} in Burst where agent {id} is managed, at tick {tick}{Why(burst)}");
                }

                TrafficAgent a = managed.Agents[id], b = burst.Agents[id];
                if (Bits(b.Distance) != Bits(a.Distance) || Bits(b.Speed) != Bits(a.Speed) || b.Step != a.Step)
                {
                    Assert.Fail($"agent {id} at tick {tick}: place {Bits(a.Distance)} managed against {Bits(b.Distance)} in Burst, "
                        + $"speed {Bits(a.Speed)} against {Bits(b.Speed)}, step {a.Step} against {b.Step}{Why(burst)}");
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
    }

    /// <summary>The traffic step with car following managed and in Burst (#565), on the benchmark's busy grid.</summary>
    [Category(Benchmark.Category)]
    public class TrafficBurstBenchmarks
    {
        static TrafficSim BusyGrid(bool burst, out ulong tick)
        {
            var sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options { Columns = 12, Rows = 12 })) { BurstMovement = burst };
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
