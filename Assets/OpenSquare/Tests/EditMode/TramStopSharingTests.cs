using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The traffic where lanes run on one path past a tram stop (#1286, TrafficSim.SharedStretches.cs): nobody drives
    /// into anybody, cars wait behind a tram standing at a cape, two streams zip together, and it is all the same after a load.
    /// </summary>
    public class TramStopSharingTests
    {
        static readonly long Noon = GameCalendar.ToMilliseconds(2027, 4, 14, 12);
        const float Stop = 150f;

        /// <summary>A street from x = -300 to x = 300 through a junction at 0, with a stop at x = 150, <paramref name="across"/> metres right of its middle.</summary>
        static TrafficNetwork Street(string preset, TrafficSide side, float across)
        {
            CrossSection section = RoadPresets.Get(preset, side);
            var input = new NetworkInput { Side = side, TramSide = side };
            foreach (float x in new[] { -300f, 0f, 300f }) input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, 0f) });
            for (int s = 0; s < 2; s++)
            {
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(s + 1), Start = s, End = s + 1, Curve = Bezier3.Line(input.Nodes[s].Position, input.Nodes[s + 1].Position), Section = section });
            }

            input.ShapeJunctions();
            if (across != 0f) input.Segments[1].Stops = new List<StopOnStreet> { new StopOnStreet { Id = 9, T = Stop / 300f, Across = across } };
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>The lanes that share the stretch, cars' and trams', and the lane each comes from before the junction.</summary>
        static void Stream(TrafficSim sim, SharedStretch shared, TravelMode mode, int every, int count)
        {
            foreach (int lane in shared.Lanes)
            {
                if (!TrafficNetwork.Allows(sim.Network.Lanes[lane], mode)) continue;
                for (int i = 0; i < count; i++)
                {
                    Assert.That(sim.AddTrip(mode, lane, 22f, lane, sim.Network.Lanes[lane].Length - 8f, (ulong)(i * every * SimConstants.TicksPerSecond)), Is.GreaterThanOrEqualTo(0));
                }
            }
        }

        static void RunToTheEnd(TrafficSim sim, int seconds)
        {
            for (int i = 0; i < seconds * SimConstants.TicksPerSecond && sim.ActiveCount + sim.PendingCount > 0; i++)
            {
                sim.Step(sim.Tick + 1);
                Assert.That(sim.OverlapOnStretches(), Is.LessThanOrEqualTo(0f), "nobody in anybody, tick " + sim.Tick);
            }

            Assert.That(sim.ActiveCount + sim.PendingCount, Is.EqualTo(0), "everybody got through");
            Assert.That(sim.Stats.Arrived, Is.EqualTo(sim.Stats.Spawned));
        }

        [Test]
        public void CarsAndTramsTakeTurnsOverTheTrackPastACape([Values(RoadPresets.TramAvenue, RoadPresets.TramStreet)] string preset,
            [Values(TrafficSide.Right, TrafficSide.Left)] TrafficSide side, [Values(1f, -1f)] float right)
        {
            var sim = new TrafficSim(Street(preset, side, right * (preset == RoadPresets.TramAvenue ? 8f : 4f)));
            SharedStretch shared = sim.Network.SharedStretches[0];
            Stream(sim, shared, TravelMode.Car, 6, 25);
            Stream(sim, shared, TravelMode.Tram, 60, 3);
            RunToTheEnd(sim, 600);
        }

        [Test]
        public void TwoStreamsZipTogetherPastAnIsland()
        {
            var sim = new TrafficSim(Street(RoadPresets.TramAvenue, TrafficSide.Right, 4.5f));
            Stream(sim, sim.Network.SharedStretches[0], TravelMode.Car, 5, 40);
            RunToTheEnd(sim, 900);
        }

        [Test]
        public void AwayFromEveryViewTheyGetThroughToo()
        {
            var sim = new TrafficSim(Street(RoadPresets.TramAvenue, TrafficSide.Right, 8f));
            sim.SetDetail(DetailMode.Nothing, default);
            Stream(sim, sim.Network.SharedStretches[0], TravelMode.Car, 6, 20);
            for (int i = 0; i < 600 * SimConstants.TicksPerSecond && sim.ActiveCount + sim.PendingCount > 0; i++) sim.Step(sim.Tick + 1);
            Assert.That(sim.Stats.Arrived, Is.EqualTo(40));
        }

        /// <summary>Trams (or buses) calling at the cape, and cars in both lanes beside it.</summary>
        static (TrafficSim sim, BusService trams) TramsAndCars(bool buses = false)
        {
            var sim = new TrafficSim(Street(RoadPresets.TramAvenue, TrafficSide.Right, 8f));
            foreach (int lane in sim.Network.SharedStretches[0].Lanes)
            {
                if (!TrafficNetwork.Allows(sim.Network.Lanes[lane], TravelMode.Car)) continue;
                for (int i = 0; i < 60; i++) sim.AddTrip(TravelMode.Car, lane, 22f, lane, sim.Network.Lanes[lane].Length - 8f, (ulong)(i * 10 * SimConstants.TicksPerSecond));
            }

            return (sim, TramsOn(sim, buses));
        }

        static BusService TramsOn(TrafficSim sim, bool buses = false)
        {
            var trams = new BusService();
            trams.SetKerbsideStops(new Dictionary<long, float2[]> { [4] = new[] { new float2(Stop, -5.425f), new float2(Stop, -8.675f), new float2(Stop, -1.6f) } }, new long[] { 4 });
            var line = new BusLineInput { Number = 1, Shape = LineShape.Loop, Timetable = Timetable.Every(120), Depot = (1, new float2(-290, 14.3f)), Buses = 2 };
            if (!buses) line.VehicleType = "tram.lowfloor";
            line.Stops.AddRange(new List<(long, float2)> { (5, new float2(-200, -14.3f)), (4, new float2(Stop, -8f)), (3, new float2(200, 14.3f)), (2, new float2(-200, 14.3f)) });
            trams.Rebuild(sim, new[] { line }, 0);
            return trams;
        }

        [Test]
        public void CarsWaitBehindATramStandingAtACapeUntilItSetsOff([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail)
        {
            (TrafficSim sim, BusService trams) = TramsAndCars();
            sim.SetDetail(detail, default);
            SharedStretch shared = sim.Network.SharedStretches[0];
            Assert.That(shared.Lanes.Length, Is.EqualTo(3));
            int stood = 0;
            for (int i = 0; i < 15 * 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                trams.Update(sim.Tick, Noon);
                foreach (BusService.Run run in trams.Lines[0].Runs)
                {
                    if (run.Agent >= 0 || run.At < 0 || trams.Lines[0].Round[run.At].Key != 4) continue;
                    stood++;
                    Assert.That(System.Array.IndexOf(shared.Lanes, run.Lane), Is.GreaterThanOrEqualTo(0), "on the track beside the cape");
                    Assert.That(trams.KerbsideLanesOf(4).Count, Is.EqualTo(2), "both lanes");
                    float front = sim.Network.Lanes[run.Lane].Path.PointAt(run.Distance).x, tail = front - trams.Lines[0].ProfileFor(run).Length;
                    foreach (int lane in trams.KerbsideLanesOf(4))
                    {
                        Assert.That(sim.TryStopHold(lane, out _), Is.True, "held for as long as it stands");
                        if (detail != DetailMode.Everything) continue;
                        foreach (int id in sim.QueueOf(lane))
                        {
                            TrafficAgent car = sim.Agents[id];
                            float x = sim.Network.Lanes[lane].Path.PointAt(car.Distance).x;
                            bool onTrack = car.Distance > shared.From[System.Array.IndexOf(shared.Lanes, lane)] + 1f;
                            Assert.That(!onTrack || x <= tail + 0.1f || x - car.Profile.Length >= front - 0.1f, Is.True, $"car {id} at {x} with the tram from {tail} to {front}, tick {sim.Tick}");
                        }
                    }
                }

                if (detail == DetailMode.Everything) Assert.That(sim.OverlapOnStretches(), Is.LessThanOrEqualTo(0f), "tick " + sim.Tick);
            }

            Assert.That(stood, Is.GreaterThan(10 * SimConstants.TicksPerSecond), "trams called there");
            Assert.That(sim.Stats.StuckRemovals, Is.EqualTo(0));
            Assert.That(sim.Stats.Arrived, Is.GreaterThanOrEqualTo(110), "and the cars got past");
        }

        [Test]
        public void CarsWaitBehindABusStandingAtACapeUntilItSetsOff([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail)
        {
            // #1611: the bus stands in the cars' own lane there, and goes back into it ahead of those waiting behind it.
            (TrafficSim sim, BusService buses) = TramsAndCars(buses: true);
            sim.SetDetail(detail, default);
            SharedStretch shared = sim.Network.SharedStretches[0];
            BusService.Line line = buses.Lines[0];
            Assert.That(line.Travel, Is.EqualTo(TravelMode.Bus));
            int stood = 0, settingOff = 0;
            for (int i = 0; i < 15 * 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                buses.Update(sim.Tick, Noon);
                bool waits = false;
                foreach (BusService.Run run in line.Runs)
                {
                    if (run.At < 0 || line.Round[run.At].Key != 4) continue;
                    waits |= run.Agent >= 0 && !sim.Agents[run.Agent].Spawned && !sim.Agents[run.Agent].Finished;
                    if (run.Agent >= 0) continue;
                    stood++;
                    Assert.That(System.Array.IndexOf(shared.Lanes, run.Lane), Is.GreaterThanOrEqualTo(0), "in a lane the cape takes");
                    float front = sim.Network.Lanes[run.Lane].Path.PointAt(run.Distance).x, tail = front - line.ProfileFor(run).Length;
                    foreach (int lane in buses.KerbsideLanesOf(4))
                    {
                        Assert.That(sim.TryStopHold(lane, out _), Is.True, "held for as long as it stands");
                        if (detail != DetailMode.Everything) continue;
                        foreach (int id in sim.QueueOf(lane))
                        {
                            TrafficAgent car = sim.Agents[id];
                            float x = sim.Network.Lanes[lane].Path.PointAt(car.Distance).x;
                            bool onTrack = car.Distance > shared.From[System.Array.IndexOf(shared.Lanes, lane)] + 1f;
                            Assert.That(!onTrack || x <= tail + 0.1f || x - car.Profile.Length >= front - 0.1f, Is.True, $"car {id} at {x} with the bus from {tail} to {front}, tick {sim.Tick}");
                        }
                    }
                }

                settingOff = waits ? settingOff + 1 : 0;
                Assert.That(settingOff, Is.LessThan(10 * SimConstants.TicksPerSecond), "the bus goes before those waiting behind it, tick " + sim.Tick);
            }

            Assert.That(stood, Is.GreaterThan(10 * SimConstants.TicksPerSecond), "buses called there");
            Assert.That(sim.Stats.StuckRemovals, Is.EqualTo(0));
            Assert.That(buses.Stats.Lost, Is.EqualTo(0));
            Assert.That(sim.Stats.Arrived, Is.GreaterThanOrEqualTo(110), "and the cars got past");
        }

        [Test]
        public void ABusGoesOnFromACapeWithTheCarsCloseBehindIt()
        {
            // They stand 2 m behind its tail, less than the room a vehicle appearing elsewhere needs behind it.
            var sim = new TrafficSim(Street(RoadPresets.TramAvenue, TrafficSide.Right, 8f));
            SharedStretch shared = sim.Network.SharedStretches[0];
            int lane = System.Array.Find(shared.Lanes, l => TrafficNetwork.Allows(sim.Network.Lanes[l], TravelMode.Bus) && TrafficNetwork.Allows(sim.Network.Lanes[l], TravelMode.Car));
            float front = (shared.From[System.Array.IndexOf(shared.Lanes, lane)] + shared.To[System.Array.IndexOf(shared.Lanes, lane)]) * 0.5f, end = sim.Network.Lanes[lane].Length - 8f;
            int bus = sim.AddTrip(TravelMode.Bus, lane, front, lane, end, (ulong)(60 * SimConstants.TicksPerSecond));
            float held = front - sim.Agents[bus].Profile.Length - BusService.KerbsideHoldBack;
            sim.SetStopHold(lane, held);
            for (int i = 0; i < 12; i++) sim.AddTrip(TravelMode.Car, lane, 22f, lane, end, (ulong)(i * 3 * SimConstants.TicksPerSecond));
            for (int i = 0; i < 59 * SimConstants.TicksPerSecond; i++) sim.Step(sim.Tick + 1);
            Assert.That(sim.Agents[sim.QueueOf(lane)[0]].Distance, Is.EqualTo(held).Within(1f), "the first car waits at the place held");
            for (int i = 0; i < 3 * SimConstants.TicksPerSecond; i++) sim.Step(sim.Tick + 1);
            Assert.That(sim.Agents[bus].Spawned, Is.True, "the bus sets off");
            Assert.That(sim.QueueOf(lane)[0], Is.EqualTo(bus), "ahead of them");
            sim.ReleaseStopHold(lane);
            RunToTheEnd(sim, 120);
        }

        static byte[] State(TrafficSim sim)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream))
            {
                sim.WriteState(w);
                sim.WriteHolds(w);
            }

            return stream.ToArray();
        }

        [Test]
        public void AGameLoadedAtACapeRunsAsTheOneThatKeptRunning()
        {
            (TrafficSim sim, BusService trams) = TramsAndCars();
            for (int i = 0; i < 15 * 60 * SimConstants.TicksPerSecond && sim.StopHoldCount == 0; i++)
            {
                sim.Step(sim.Tick + 1);
                trams.Update(sim.Tick, Noon);
            }

            Assert.That(sim.StopHoldCount, Is.EqualTo(2));
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                sim.WriteState(w);
                trams.WriteState(w);
                sim.WriteHolds(w);
            }

            stream.Position = 0;
            using var r = new BinaryReader(stream);
            TrafficSim loaded = TrafficSim.ReadState(r, Street(RoadPresets.TramAvenue, TrafficSide.Right, 8f));
            BusService loadedTrams = TramsOn(loaded);
            loadedTrams.ReadState(r);
            Assert.That(loaded.ReadHolds(r), Is.True);
            for (int i = 0; i < 90 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                trams.Update(sim.Tick, Noon);
                loaded.Step(loaded.Tick + 1);
                loadedTrams.Update(loaded.Tick, Noon);
                Assert.That(System.MemoryExtensions.SequenceEqual<byte>(State(loaded), State(sim)), Is.True, $"{i + 1} ticks after the load");
            }
        }

        [Test]
        public void PlacingAndRemovingACapeUnderTheTrafficKeepsItAll()
        {
            var sim = new TrafficSim(Street(RoadPresets.TramStreet, TrafficSide.Right, 0f));
            int cars = 0;
            foreach (Lane lane in sim.Network.Lanes)
            {
                foreach (TravelMode mode in new[] { TravelMode.Car, TravelMode.Tram })
                {
                    if (lane.Length < 200f || lane.Path.Start.x < -1f || lane.Path.End.x < lane.Path.Start.x || !TrafficNetwork.Allows(lane, mode)) continue;
                    for (int i = 0; i < (mode == TravelMode.Car ? 20 : 2); i++, cars++) sim.AddTrip(mode, lane.Id, 45f, lane.Id, lane.Length - 8f, (ulong)(i * 3 * SimConstants.TicksPerSecond));
                }
            }

            Assert.That(cars, Is.EqualTo(22));
            for (int i = 0; i < 25 * SimConstants.TicksPerSecond; i++) sim.Step(sim.Tick + 1);
            sim = TrafficSim.Rebuild(sim, Street(RoadPresets.TramStreet, TrafficSide.Right, 4f)); // the cape placed on top of them
            for (int i = 0; i < 20 * SimConstants.TicksPerSecond; i++) sim.Step(sim.Tick + 1);
            Assert.That(sim.OverlapOnStretches(), Is.LessThanOrEqualTo(0f), "those beside each other sorted themselves out");
            sim = TrafficSim.Rebuild(sim, Street(RoadPresets.TramStreet, TrafficSide.Right, 0f)); // and taken away
            Assert.That(sim.Network.SharedStretches, Is.Empty);
            for (int i = 0; i < 300 * SimConstants.TicksPerSecond && sim.ActiveCount + sim.PendingCount > 0; i++) sim.Step(sim.Tick + 1);
            Assert.That(sim.Stats.Arrived, Is.EqualTo(cars));
        }
    }
}
