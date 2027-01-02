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
using OpenSquare.Core.Transport;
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

        /// <summary>A street from x = -300 to x = 300 through a junction at 0, with a stop at x = 150, <paramref name="across"/> metres right of its middle and <paramref name="length"/> metres long (0: as its model).</summary>
        static TrafficNetwork Street(string preset, TrafficSide side, float across, float length = 0f)
        {
            CrossSection section = RoadPresets.Get(preset, side);
            var input = new NetworkInput { Side = side, TramSide = side };
            foreach (float x in new[] { -300f, 0f, 300f }) input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, 0f) });
            for (int s = 0; s < 2; s++)
            {
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(s + 1), Start = s, End = s + 1, Curve = Bezier3.Line(input.Nodes[s].Position, input.Nodes[s + 1].Position), Section = section });
            }

            input.ShapeJunctions();
            if (across != 0f) input.Segments[1].Stops = new List<StopOnStreet> { new StopOnStreet { Id = 9, T = Stop / 300f, Across = across, Length = length } };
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

        const string Tram = "tram.lowfloor", Bus = null;

        /// <summary>A cape with one row of berths (#1611) and a line of one vehicle for each of <paramref name="vehicles"/>, all calling at it.</summary>
        static (TrafficSim sim, BusService service) CapeWithBerths(DetailMode detail, int berths, float length, params string[] vehicles)
        {
            var sim = new TrafficSim(Street(RoadPresets.TramAvenue, TrafficSide.Right, 8f, length));
            sim.SetDetail(detail, default);
            return (sim, RowOn(sim, berths, length, vehicles));
        }

        static BusService RowOn(TrafficSim sim, int berths, float length, params string[] vehicles) => RowOn(sim, berths, length, 120, terminus: false, vehicles);

        static BusService RowOn(TrafficSim sim, int berths, float length, int headway, bool terminus, string[] vehicles)
        {
            var service = new BusService();
            service.SetKerbsideStops(new Dictionary<long, float2[]> { [4] = new[] { new float2(Stop, -5.425f), new float2(Stop, -8.675f), new float2(Stop, -1.6f) } }, new long[] { 4 });
            service.SetBerths(new Dictionary<long, StopBerths> { [4] = StopBerths.Shared(berths, length) });
            var lines = new List<BusLineInput>();
            foreach (string vehicle in vehicles)
            {
                var line = new BusLineInput
                {
                    Number = lines.Count + 1, Shape = LineShape.Loop, Timetable = Timetable.Every(headway), Depot = (1, new float2(-290, 14.3f)), Buses = 1,
                    StopFronts = new Dictionary<long, float> { [4] = length * 0.5f },
                };
                if (vehicle != null) line.VehicleType = vehicle;
                line.Stops.AddRange(new List<(long, float2)> { (5, new float2(-200, -14.3f)), (4, new float2(Stop, -8f)), (3, new float2(200, 14.3f)), (2, new float2(-200, 14.3f)) });
                if (terminus)
                {
                    line.Stops.Add(line.Stops[0]); // the round starts at the cape
                    line.Stops.RemoveAt(0);
                }

                lines.Add(line);
            }

            service.Rebuild(sim, lines, 0);
            return service;
        }

        /// <summary>Whether a line's vehicle stands at the cape with its doors open.</summary>
        static bool Boards(BusService.Line line) => line.Runs[0].Agent < 0 && line.Runs[0].At == 1 && line.Runs[0].Bay >= 0 && !line.Runs[0].WaitingForBay;

        /// <summary>Whether it stands there, its doors open or shut, until it sets off.</summary>
        static bool Stands(TrafficSim sim, BusService.Line line)
        {
            BusService.Run run = line.Runs[0];
            return run.At == 1 && (run.Agent < 0 || !sim.Agents[run.Agent].Spawned && !sim.Agents[run.Agent].Finished);
        }

        static float FrontOf(TrafficSim sim, BusService service, BusService.Line line)
        {
            BusService.Run run = line.Runs[0];
            return sim.Network.Lanes[run.Lane].Path.PointAt(run.Distance - (run.Agent < 0 ? service.StandBack(line, run) : 0f)).x;
        }

        static float TailOf(TrafficSim sim, BusService service, BusService.Line line) => FrontOf(sim, service, line) - line.ProfileFor(line.Runs[0]).Length;

        /// <summary>Where a vehicle on the road is, if it is in one of the lanes past the cape.</summary>
        static bool OnTheWay(TrafficSim sim, int id, out float x)
        {
            x = 0f;
            if (id < 0 || !sim.Agents[id].Spawned || sim.Agents[id].Finished) return false;
            int lane = sim.Agents[id].CurrentStep.Traversable;
            if (System.Array.IndexOf(sim.Network.SharedStretches[0].Lanes, lane) < 0) return false;
            x = sim.Network.Lanes[lane].Path.PointAt(sim.CurrentDistance(sim.Agents[id])).x;
            return true;
        }

        static ulong InASecond(TrafficSim sim) => sim.Tick + (ulong)SimConstants.TicksPerSecond;

        /// <summary>Riders getting on keep a vehicle at the cape for another second at least.</summary>
        static void Keep(TrafficSim sim, BusService.Run run)
        {
            run.ReadyTick = math.max(run.ReadyTick, InASecond(sim));
            run.DwellSeconds = math.max(run.DwellSeconds, (run.ReadyTick - run.ArrivedTick) / (float)SimConstants.TicksPerSecond);
        }

        /// <summary>Keeps a line's vehicle at the stop before the cape until <paramref name="ahead"/> stands there, so that they come in this order.</summary>
        static void ComesAfter(TrafficSim sim, BusService.Line line, BusService.Line ahead)
        {
            BusService.Run run = line.Runs[0];
            if (run.Agent < 0 && run.At == 0 && !Boards(ahead)) run.ReadyTick = math.max(run.ReadyTick, InASecond(sim));
        }

        [Test]
        public void BusesBoardAtOnceAtACapeWithBerthsForThemAndTheNextWaits([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail, [Values(1, 2)] int berths)
        {
            // #1611: three buses one after the other; those in the berths are kept until the next has come up.
            float length = berths == 1 ? 15f : 27f; // as long as its buses, 12 m each, and the gap between them
            (TrafficSim sim, BusService service) = CapeWithBerths(detail, berths, length, Bus, Bus, Bus);
            IReadOnlyList<BusService.Line> lines = service.Lines;
            int together = 0, waited = 0;
            for (int i = 0; i < 15 * 60 * SimConstants.TicksPerSecond && waited < 10 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                ComesAfter(sim, lines[1], lines[0]);
                ComesAfter(sim, lines[2], lines[berths - 1]);
                for (int k = 0; k < berths; k++)
                {
                    if (Boards(lines[k])) Keep(sim, lines[k].Runs[0]);
                }

                service.Update(sim.Tick, Noon);
                int boarding = 0;
                foreach (BusService.Line line in lines) boarding += Boards(line) ? 1 : 0;
                Assert.That(boarding, Is.LessThanOrEqualTo(berths), "tick " + sim.Tick);
                if (boarding < berths) continue;
                together++;
                BusService.Line last = lines[berths - 1];
                Assert.That(Boards(last), Is.True, "in the order they came");
                Assert.That(last.Runs[0].DwellSeconds, Is.GreaterThan(0f), "it serves the stop");
                float tail = TailOf(sim, service, last);
                Assert.That(tail, Is.GreaterThanOrEqualTo(Stop - length * 0.5f - 0.6f), "beside the cape");
                if (berths == 2) Assert.That(FrontOf(sim, service, last), Is.EqualTo(TailOf(sim, service, lines[0]) - StopBerths.GapMetres).Within(0.2f), "close behind the first");
                foreach (int lane in service.KerbsideLanesOf(4))
                {
                    Assert.That(sim.TryStopHold(lane, out float held), Is.True, "the cars wait");
                    Assert.That(sim.Network.Lanes[lane].Path.PointAt(held).x, Is.EqualTo(tail - BusService.KerbsideHoldBack).Within(0.2f), "behind the last of them");
                }

                if (!OnTheWay(sim, lines[berths].Runs[0].Agent, out float x)) continue;
                Assert.That(x, Is.LessThanOrEqualTo(tail - 0.5f), "the next bus stays behind them, tick " + sim.Tick);
                if (x > tail - BusService.KerbsideHoldBack - 2f) waited++;
            }

            Assert.That(together, Is.GreaterThan(0), "every berth is used");
            Assert.That(waited, Is.EqualTo(10 * SimConstants.TicksPerSecond), "the next bus waited");

            // Let go, they leave in their order, and the one that waited calls there too.
            var order = new List<int>();
            var stood = new bool[berths];
            bool called = false;
            for (int i = 0; i < 4 * 60 * SimConstants.TicksPerSecond && !called; i++)
            {
                sim.Step(sim.Tick + 1);
                service.Update(sim.Tick, Noon);
                for (int k = 0; k < berths; k++)
                {
                    bool stands = Stands(sim, lines[k]);
                    if (stood[k] && !stands) order.Add(k);
                    stood[k] = stands;
                }

                called = Boards(lines[berths]);
            }

            Assert.That(called, Is.True, "no deadlock");
            Assert.That(order.Count, Is.GreaterThan(0), "in a berth that has come free"); // of two, the second may still be looking for its gap
            Assert.That(order[0], Is.EqualTo(0), "the first leaves first");
            Assert.That(service.Stats.Lost, Is.EqualTo(0));
            Assert.That(service.Stats.NoRoute, Is.EqualTo(0));
            Assert.That(sim.Stats.StuckRemovals, Is.EqualTo(0));
        }

        [Test]
        public void AtACapeDrawnForOneTramTwoBusesBoardAtOnceButNothingBehindATram([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail,
            [Values(false, true)] bool tramFirst, [Values(false, true)] bool tramSecond)
        {
            // #1611: its length decides, 30 m, not the one berth counted for the 30 m tram.
            (TrafficSim sim, BusService service) = CapeWithBerths(detail, 1, 30f, tramFirst ? Tram : Bus, tramSecond ? Tram : Bus);
            BusService.Line ahead = service.Lines[0], behind = service.Lines[1];
            bool fits = !tramFirst && !tramSecond, called = false;
            int together = 0, kept = 0;
            for (int i = 0; i < 15 * 60 * SimConstants.TicksPerSecond && !called; i++)
            {
                sim.Step(sim.Tick + 1);
                ComesAfter(sim, behind, ahead);
                if (Boards(ahead) && kept < 90 * SimConstants.TicksPerSecond && together < 5 * SimConstants.TicksPerSecond)
                {
                    kept++;
                    Keep(sim, ahead.Runs[0]);
                }

                service.Update(sim.Tick, Noon);
                if (!Boards(behind)) continue;
                if (!Boards(ahead))
                {
                    called = true;
                    continue;
                }

                together++;
                Keep(sim, behind.Runs[0]);
                Assert.That(fits, Is.True, "no room for both, tick " + sim.Tick);
                Assert.That(FrontOf(sim, service, behind), Is.LessThanOrEqualTo(TailOf(sim, service, ahead) - StopBerths.GapMetres + 0.2f));
                Assert.That(TailOf(sim, service, behind), Is.GreaterThanOrEqualTo(Stop - 15.6f), "beside the cape");
            }

            Assert.That(called, Is.True, "the second calls there too");
            if (fits) Assert.That(together, Is.GreaterThanOrEqualTo(5 * SimConstants.TicksPerSecond), "both boarded at once");
            else Assert.That(kept, Is.EqualTo(90 * SimConstants.TicksPerSecond), "it waited for the first to go");
            Assert.That(service.Stats.Lost, Is.EqualTo(0));
            Assert.That(service.Stats.NoRoute, Is.EqualTo(0));
            Assert.That(sim.Stats.StuckRemovals, Is.EqualTo(0));
        }

        [Test]
        public void ACarBehindTwoVehiclesAtACapeWaitsUntilBothHaveGone([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail,
            [Values(false, true)] bool tramFirst, [Values(false, true)] bool tramSecond)
        {
            // One rule for buses and trams (#1611): the second draws up behind the first, whatever they are; a bus behind a
            // standing tram, past the place the cars are held at, is #1612.
            (TrafficSim sim, BusService service) = CapeWithBerths(detail, 2, 65f, tramFirst ? Tram : Bus, tramSecond ? Tram : Bus);
            BusService.Line ahead = service.Lines[0], behind = service.Lines[1];
            var cars = new List<int>();
            int together = 0, alone = 0;
            bool gone = false;
            for (int i = 0; i < 15 * 60 * SimConstants.TicksPerSecond && !gone; i++)
            {
                sim.Step(sim.Tick + 1);
                ComesAfter(sim, behind, ahead);
                if (together < 20 * SimConstants.TicksPerSecond && Boards(ahead)) Keep(sim, ahead.Runs[0]);
                if (alone < 5 * SimConstants.TicksPerSecond && Boards(behind)) Keep(sim, behind.Runs[0]);
                service.Update(sim.Tick, Noon);
                if (Boards(ahead) && Boards(behind))
                {
                    together++;
                    Assert.That(FrontOf(sim, service, behind), Is.LessThanOrEqualTo(TailOf(sim, service, ahead) - StopBerths.GapMetres + 0.2f), "one behind the other, tick " + sim.Tick);
                    if (cars.Count == 0)
                    {
                        foreach (int lane in service.KerbsideLanesOf(4)) cars.Add(sim.AddTrip(TravelMode.Car, lane, 22f, lane, sim.Network.Lanes[lane].Length - 8f, sim.Tick));
                        Assert.That(cars.Count, Is.EqualTo(2));
                    }
                }

                if (together == 0) continue;
                if (!Stands(sim, behind))
                {
                    Assert.That(Stands(sim, ahead), Is.False, "the first has gone before it");
                    gone = true;
                    continue;
                }

                if (!Stands(sim, ahead)) alone++;
                float tail = TailOf(sim, service, behind);
                foreach (int car in cars)
                {
                    Assert.That(sim.Agents[car].Finished, Is.False);
                    if (OnTheWay(sim, car, out float x)) Assert.That(x, Is.LessThanOrEqualTo(tail + 0.1f), $"car {car} waits behind the last one standing, tick {sim.Tick}");
                }
            }

            Assert.That(together, Is.GreaterThanOrEqualTo(20 * SimConstants.TicksPerSecond), "both boarded at once");
            Assert.That(alone, Is.GreaterThanOrEqualTo(5 * SimConstants.TicksPerSecond), "the cars waited for the second alone too");
            Assert.That(gone, Is.True);
            for (int i = 0; i < 2 * 60 * SimConstants.TicksPerSecond && !cars.TrueForAll(c => sim.Agents[c].Finished); i++)
            {
                sim.Step(sim.Tick + 1);
                service.Update(sim.Tick, Noon);
            }

            foreach (int car in cars) Assert.That(sim.Agents[car].Arrived, Is.True, "and then they go on");
            Assert.That(service.Stats.Lost, Is.EqualTo(0));
            Assert.That(service.Stats.NoRoute, Is.EqualTo(0));
            Assert.That(sim.Stats.StuckRemovals, Is.EqualTo(0));
        }

        [Test]
        public void ABusDoesNotJumpOverTheCarsWaitingAtACape([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail)
        {
            // #1611: a berth is free, but a car came before the second bus: it waits its turn behind it.
            (TrafficSim sim, BusService service) = CapeWithBerths(detail, 2, 40f, Bus, Bus);
            BusService.Line ahead = service.Lines[0], behind = service.Lines[1];
            int car = -1, waited = 0;
            for (int i = 0; i < 15 * 60 * SimConstants.TicksPerSecond && waited < 10 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                ComesAfter(sim, behind, ahead);
                if (Boards(ahead)) Keep(sim, ahead.Runs[0]);
                if (Boards(ahead) && car < 0)
                {
                    int lane = ahead.Runs[0].Lane;
                    car = sim.AddTrip(TravelMode.Car, lane, 60f, lane, sim.Network.Lanes[lane].Length - 8f, sim.Tick);
                }

                service.Update(sim.Tick, Noon);
                Assert.That(Boards(behind), Is.False, "tick " + sim.Tick);
                if (behind.Runs[0].At != 0 || !OnTheWay(sim, behind.Runs[0].Agent, out float x) || !OnTheWay(sim, car, out float at)) continue;
                Assert.That(x, Is.LessThan(at), "behind the car");
                if (x > at - 12f) waited++;
            }

            Assert.That(waited, Is.EqualTo(10 * SimConstants.TicksPerSecond));
            bool called = false;
            for (int i = 0; i < 2 * 60 * SimConstants.TicksPerSecond && !called; i++)
            {
                sim.Step(sim.Tick + 1);
                service.Update(sim.Tick, Noon);
                called = Boards(behind);
            }

            Assert.That(called, Is.True, "then it calls there");
            Assert.That(sim.Agents[car].Finished || OnTheWay(sim, car, out float past) && past > Stop, Is.True, "the car went on before it");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void NobodyIsStuckAtACapeThatIsATerminus([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail, [Values(1, 2)] int berths, [Values(false, true)] bool tram)
        {
            // #1611: they lay over there for minutes, longer than the cars and those behind wait for them (CapeWaitSeconds).
            var sim = new TrafficSim(Street(RoadPresets.TramAvenue, TrafficSide.Right, 8f, berths == 1 ? 30f : 65f));
            sim.SetDetail(detail, default);
            BusService service = RowOn(sim, berths, berths == 1 ? 30f : 65f, 420, terminus: true, new[] { Bus, tram ? Tram : Bus, Bus });
            int cars = 0;
            foreach (int lane in sim.Network.SharedStretches[0].Lanes)
            {
                if (!TrafficNetwork.Allows(sim.Network.Lanes[lane], TravelMode.Car)) continue;
                for (int i = 0; i < 40; i++, cars++) sim.AddTrip(TravelMode.Car, lane, 22f, lane, sim.Network.Lanes[lane].Length - 8f, (ulong)(i * 50 * SimConstants.TicksPerSecond));
            }

            var left = new int[3];
            var was = new bool[3];
            for (int i = 0; i < 60 * 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                service.Update(sim.Tick, Noon);
                for (int k = 0; k < 3; k++)
                {
                    BusService.Run run = service.Lines[k].Runs[0];
                    bool there = run.At == 0 && (run.Agent < 0 || !sim.Agents[run.Agent].Spawned);
                    if (was[k] && !there) left[k]++;
                    was[k] = there;
                }
            }

            Assert.That(service.Lines[0].Round[0].Key, Is.EqualTo(4));
            Assert.That(left, Is.All.GreaterThanOrEqualTo(4), "each sets off again and again: " + string.Join(", ", left));
            Assert.That(sim.Stats.StuckRemovals, Is.EqualTo(0));
            Assert.That(service.Stats.Lost, Is.EqualTo(0));
            Assert.That(sim.Stats.Arrived, Is.GreaterThanOrEqualTo(cars), "and the cars get by");
        }

        [Test]
        public void AGameLoadedWithTwoBusesAtACapeRunsAsTheOneThatKeptRunning()
        {
            (TrafficSim sim, BusService service) = CapeWithBerths(DetailMode.Everything, 2, 40f, Bus, Bus);
            for (int i = 0; i < 15 * 60 * SimConstants.TicksPerSecond && !(Boards(service.Lines[0]) && Boards(service.Lines[1])); i++)
            {
                sim.Step(sim.Tick + 1);
                ComesAfter(sim, service.Lines[1], service.Lines[0]);
                if (Boards(service.Lines[0])) Keep(sim, service.Lines[0].Runs[0]);
                service.Update(sim.Tick, Noon);
            }

            Assert.That(Boards(service.Lines[1]), Is.True);
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                sim.WriteState(w);
                service.WriteState(w);
                sim.WriteHolds(w);
            }

            stream.Position = 0;
            using var r = new BinaryReader(stream);
            TrafficSim loaded = TrafficSim.ReadState(r, Street(RoadPresets.TramAvenue, TrafficSide.Right, 8f, 40f));
            BusService loadedService = RowOn(loaded, 2, 40f, Bus, Bus);
            loadedService.ReadState(r);
            Assert.That(loaded.ReadHolds(r), Is.True);
            for (int i = 0; i < 90 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                service.Update(sim.Tick, Noon);
                loaded.Step(loaded.Tick + 1);
                loadedService.Update(loaded.Tick, Noon);
                Assert.That(System.MemoryExtensions.SequenceEqual<byte>(State(loaded), State(sim)), Is.True, $"{i + 1} ticks after the load");
            }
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
