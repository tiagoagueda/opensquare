using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Traffic waits behind a tram at a kerbside stop while its doors are open (#1262): the
    /// traffic's stop holds (TrafficSim.StopHolds.cs) and the trams that set them
    /// (BusService.Kerbside.cs).
    /// </summary>
    public class TramKerbsideHoldTests
    {
        static readonly long Noon = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        /// <summary>The tram avenue from x = -300 to x = 300 through a junction at 0. Its right (z &lt; 0) runs east.</summary>
        static TrafficNetwork Avenue()
        {
            Lanes.CrossSection avenue = Lanes.RoadPresets.Get(Lanes.RoadPresets.TramAvenue);
            var input = new Lanes.NetworkInput();
            input.Nodes.Add(new Lanes.NetworkInput.Node { Position = float3.zero });
            input.Nodes.Add(new Lanes.NetworkInput.Node { Position = new float3(-300, 0, 0) });
            input.Nodes.Add(new Lanes.NetworkInput.Node { Position = new float3(300, 0, 0) });
            input.Segments.Add(new Lanes.NetworkInput.Segment { Key = 1, Start = 1, End = 0, Curve = Bezier3.Line(input.Nodes[1].Position, float3.zero), Section = avenue });
            input.Segments.Add(new Lanes.NetworkInput.Segment { Key = 2, Start = 0, End = 2, Curve = Bezier3.Line(float3.zero, input.Nodes[2].Position), Section = avenue });
            input.ShapeJunctions();
            return Lanes.TrafficNetworkAdapter.Build(Lanes.LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>The middles of the avenue's two lanes on the side of z (its strips 7 and 8 east-bound, 1 and 2 west-bound), at x.</summary>
        static float2[] LanesBeside(float x, float side) => new[] { new float2(x, side * 5.425f), new float2(x, side * 8.675f) };

        static void Run(TrafficSim sim, ulong ticks, System.Action<ulong> each = null)
        {
            ulong tick = sim.Tick;
            for (ulong i = 0; i < ticks; i++)
            {
                sim.Step(++tick);
                each?.Invoke(tick);
            }
        }

        [Test]
        public void ACarStopsShortOfAHeldPlaceAndGoesOnWhenLetGo([Values(false, true)] bool carTable)
        {
            var sim = new TrafficSim(Avenue()) { BurstMovement = carTable, RunCarJobAsManaged = carTable };
            var locator = new LaneLocator(sim.Network);
            Assert.That(locator.TryNearest(new float2(150, -5.425f), TravelMode.Car, 1.5f, out int lane, out _, out _), Is.True);
            float length = sim.Network.Lanes[lane].Length;
            int car = sim.AddTrip(TravelMode.Car, lane, 5f, lane, length - 5f, 0);
            Assert.That(car, Is.GreaterThanOrEqualTo(0));
            const float held = 120f;
            sim.SetStopHold(lane, held);
            Assert.That(sim.TryStopHold(lane, out float at), Is.True);
            Assert.That(at, Is.EqualTo(held));

            Run(sim, (ulong)(60 * SimConstants.TicksPerSecond));
            TrafficAgent agent = sim.Agents[car];
            Assert.That(agent.Finished, Is.False, "it waits");
            Assert.That(agent.Distance, Is.LessThanOrEqualTo(held + 0.5f), "short of the tram");
            Assert.That(agent.Distance, Is.GreaterThan(held - 5f), "right behind the held place");
            Assert.That(agent.Speed, Is.LessThan(0.1f));

            sim.ReleaseStopHold(lane);
            Assert.That(sim.StopHoldCount, Is.EqualTo(0));
            Run(sim, (ulong)(60 * SimConstants.TicksPerSecond));
            Assert.That(agent.Finished || agent.Distance > held + 20f, Is.True, "on its way once the doors shut");
        }

        [Test]
        public void TramsAtKerbsideStopsHoldTheLanesBesideThemOnlyWhileTheirDoorsAreOpen()
        {
            var sim = new TrafficSim(Avenue());
            var trams = new BusService();
            trams.SetKerbsideStops(new Dictionary<long, float2[]> { [2] = LanesBeside(-200, 1f), [4] = LanesBeside(200, -1f) });
            var line = new BusLineInput { Number = 1, Shape = LineShape.Loop, Timetable = Timetable.Every(120), VehicleType = "tram.lowfloor", Depot = (1, new float2(-290, 14.3f)), Buses = 2 };
            line.Stops.AddRange(new List<(long, float2)> { (2, new float2(-200, 14.3f)), (3, new float2(200, 14.3f)), (4, new float2(200, -14.3f)), (5, new float2(-200, -14.3f)) });
            trams.Rebuild(sim, new[] { line }, 0);

            int held = 0;
            Run(sim, (ulong)(20 * 60 * SimConstants.TicksPerSecond), tick =>
            {
                trams.Update(tick, Noon);
                Assert.That(trams.KerbsideLanesOf(2).Count, Is.EqualTo(2), "both lanes between the pavement and the track");
                var open = new HashSet<long>();
                foreach (BusService.Run run in trams.Lines[0].Runs)
                {
                    if (run.Agent >= 0 || run.At < 0) continue;
                    ulong shut = run.ArrivedTick + (ulong)math.ceil(run.DwellSeconds * SimConstants.TicksPerSecond);
                    if (tick >= run.ArrivedTick && tick < shut) open.Add(trams.Lines[0].Round[run.At].Key);
                }

                var expected = new HashSet<int>();
                foreach (long stop in new long[] { 2, 4 })
                {
                    if (!open.Contains(stop)) continue;
                    foreach (int lane in trams.KerbsideLanesOf(stop))
                    {
                        Assert.That(sim.TryStopHold(lane, out _), Is.True, $"stop {stop}: lane {lane} waits while the doors are open");
                        expected.Add(lane);
                    }
                }

                if (expected.Count > 0) held++;
                Assert.That(sim.StopHoldCount, Is.EqualTo(expected.Count), "held only beside a tram with its doors open");
            });

            Assert.That(trams.Stats.StopCalls, Is.GreaterThanOrEqualTo(4), "the trams go round");
            Assert.That(held, Is.GreaterThan(0), "traffic waited at least once");
        }

        /// <summary>Two trams round the avenue, with both their stops' lanes waiting behind them, and cars on the road.</summary>
        static (TrafficSim sim, BusService trams) TramsAndCars()
        {
            var sim = new TrafficSim(Avenue());
            BusService trams = TramsOn(sim);
            var locator = new LaneLocator(sim.Network);
            for (int i = 0; i < 60; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Assert.That(locator.TryNearest(new float2(-150 * -side, side * (i % 4 < 2 ? 5.425f : 8.675f)), TravelMode.Car, 1.5f, out int from, out _, out _), Is.True);
                Assert.That(locator.TryNearest(new float2(150 * -side, side * (i % 4 < 2 ? 5.425f : 8.675f)), TravelMode.Car, 1.5f, out int to, out _, out _), Is.True);
                sim.AddTrip(TravelMode.Car, from, 5f, to, sim.Network.Lanes[to].Length - 5f, (ulong)(i * 5 * SimConstants.TicksPerSecond));
            }

            return (sim, trams);
        }

        static BusService TramsOn(TrafficSim sim)
        {
            var trams = new BusService();
            trams.SetKerbsideStops(new Dictionary<long, float2[]> { [2] = LanesBeside(-200, 1f), [4] = LanesBeside(200, -1f) });
            var line = new BusLineInput { Number = 1, Shape = LineShape.Loop, Timetable = Timetable.Every(120), VehicleType = "tram.lowfloor", Depot = (1, new float2(-290, 14.3f)), Buses = 2 };
            line.Stops.AddRange(new List<(long, float2)> { (2, new float2(-200, 14.3f)), (3, new float2(200, 14.3f)), (4, new float2(200, -14.3f)), (5, new float2(-200, -14.3f)) });
            trams.Rebuild(sim, new[] { line }, 0);
            return trams;
        }

        /// <summary>The traffic and its holds, as saved.</summary>
        static byte[] State(TrafficSim sim)
        {
            using var stream = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(stream))
            {
                sim.WriteState(w);
                sim.WriteHolds(w);
            }

            return stream.ToArray();
        }

        /// <summary>The traffic and the trams read back from what the saved game wrote; without its holds, as a save from before them.</summary>
        static (TrafficSim sim, BusService trams) Reload(TrafficSim sim, BusService trams, bool withHolds)
        {
            using var stream = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                sim.WriteState(w);
                trams.WriteState(w);
                sim.WriteHolds(w);
            }

            stream.Position = 0;
            using var r = new System.IO.BinaryReader(stream);
            TrafficSim loaded = TrafficSim.ReadState(r, Avenue());
            BusService loadedTrams = TramsOn(loaded);
            loadedTrams.ReadState(r);
            if (!withHolds || !loaded.ReadHolds(r)) loadedTrams.KeepHolds(loaded.Tick);
            return (loaded, loadedTrams);
        }

        /// <summary>Runs until a tram has held a stop's lanes for some seconds.</summary>
        static void RunUntilHeld(TrafficSim sim, BusService trams)
        {
            int held = 0;
            for (int i = 0; i < 20 * 60 * SimConstants.TicksPerSecond && held < 4 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                trams.Update(sim.Tick, Noon);
                held = sim.StopHoldCount > 0 ? held + 1 : 0;
            }

            Assert.That(sim.StopHoldCount, Is.GreaterThan(0), "a tram stands with its doors open");
        }

        [Test]
        public void AGameLoadedWhileTrafficWaitsBehindATramRunsAsTheOneThatKeptRunning([Values(false, true)] bool withHolds, [Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail)
        {
            (TrafficSim sim, BusService trams) = TramsAndCars();
            sim.SetDetail(detail, default);
            RunUntilHeld(sim, trams);
            (TrafficSim loaded, BusService loadedTrams) = Reload(sim, trams, withHolds);
            Assert.That(loaded.StopHoldCount, Is.EqualTo(sim.StopHoldCount), "held before the first step");
            Assert.That(State(loaded), Is.EqualTo(State(sim)));
            for (int i = 0; i < 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                trams.Update(sim.Tick, Noon);
                loaded.Step(loaded.Tick + 1);
                loadedTrams.Update(loaded.Tick, Noon);
                Assert.That(System.MemoryExtensions.SequenceEqual<byte>(State(loaded), State(sim)), Is.True, $"{i + 1} ticks after the load");
            }
        }

        [Test]
        public void ARoadEditKeepsTheLanesHeldUntilTheTramsSetThemAgain()
        {
            (TrafficSim sim, BusService trams) = TramsAndCars();
            RunUntilHeld(sim, trams);
            var before = new List<int>();
            sim.StopHeldLanes(before);
            TrafficSim rebuilt = TrafficSim.Rebuild(sim, Avenue());
            var after = new List<int>();
            rebuilt.StopHeldLanes(after);
            Assert.That(after, Is.EqualTo(before), "held in the first step after the edit");

            // The stop went with the edit: after that step the service lets the lanes go.
            var none = new BusService();
            none.Rebuild(rebuilt, System.Array.Empty<BusLineInput>(), rebuilt.Tick);
            rebuilt.Step(rebuilt.Tick + 1);
            none.Update(rebuilt.Tick, Noon);
            Assert.That(rebuilt.StopHoldCount, Is.EqualTo(0));
        }

        [Test]
        public void ATurnAtDangerIsHeldAfterALoadAndARoadEdit()
        {
            var sim = new TrafficSim(Avenue());
            sim.SetTurnHeld(1, true);
            using var stream = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                sim.WriteState(w);
                sim.WriteHolds(w);
            }

            stream.Position = 0;
            using var r = new System.IO.BinaryReader(stream);
            TrafficSim loaded = TrafficSim.ReadState(r, Avenue());
            Assert.That(loaded.ReadHolds(r), Is.True);
            Assert.That(loaded.IsTurnHeld(1), Is.True);
            Assert.That(TrafficSim.Rebuild(sim, Avenue()).IsTurnHeld(1), Is.True);
        }
    }
}
