using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A tram line and a bus line at a stop both call at (#1568): the tram comes on its track, the bus in the lane beside it,
    /// and at a cape both stand on one path, so they share one row of berths. The rules of the row are tested in .NET
    /// (<c>StopBerthsTests</c>).
    /// </summary>
    public class SharedStopBerthTests
    {
        static readonly long Noon = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        static TrafficSim Street()
        {
            var input = new NetworkInput();
            foreach (float x in new[] { -300f, 0f, 300f }) input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, 0f) });
            for (int s = 0; s < 2; s++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(s + 1), Start = s, End = s + 1, Curve = Bezier3.Line(input.Nodes[s].Position, input.Nodes[s + 1].Position), Section = RoadPresets.Get(RoadPresets.TramStreet),
                });
            }

            input.ShapeJunctions();
            return new TrafficSim(TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network);
        }

        /// <summary>A line of one vehicle from the shared stop (key 2) round the street, a tram or, without a vehicle type, a bus.</summary>
        static BusLineInput Line(int number, string vehicle)
        {
            var line = new BusLineInput { Number = number, Shape = LineShape.Loop, Timetable = Timetable.Every(120), Depot = (1, new float2(290f, 14f)), Buses = 1 };
            if (vehicle != null) line.VehicleType = vehicle;
            line.Stops.AddRange(new List<(long, float2)> { (2, new float2(-200f, 12f)), (3, new float2(200f, -12f)) });
            return line;
        }

        [Test]
        public void ATramAndABusNeverStandInOneBerth([Values(1, 2)] int berths)
        {
            TrafficSim sim = Street();
            var service = new BusService();
            float length = berths == 1 ? 30f : 70f; // as long as the tram, or room for both
            service.SetBerths(new Dictionary<long, StopBerths> { [2] = StopBerths.Shared(berths, length) });
            BusLineInput[] lines = { Line(1, "tram.lowfloor"), Line(2, null) };
            foreach (BusLineInput line in lines) line.StopFronts = new Dictionary<long, float> { [2] = length * 0.5f }; // both from its far end, as at every drawn stop
            service.Rebuild(sim, lines, 0);
            BusService.Run tram = service.LineByNumber(1).Runs[0], bus = service.LineByNumber(2).Runs[0];
            bool In(BusService.Run r) => r.Agent < 0 && r.At == 0 && r.Bay >= 0;

            int trams = 0, buses = 0;
            bool tramWas = false, busWas = false;
            var otherLane = false;
            for (int i = 0; i < 40 * 60 * SimConstants.TicksPerSecond; i++)
            {
                int tramBay = tram.Bay, busBay = bus.Bay;
                sim.Step(sim.Tick + 1);
                service.Update(sim.Tick, Noon);
                bool tramIn = In(tram), busIn = In(bus);
                if (tramIn && busIn)
                {
                    Assert.That(tram.Bay, Is.Not.EqualTo(bus.Bay), "one berth each, tick " + sim.Tick);
                    otherLane |= tram.Lane != bus.Lane;
                }

                // Both stood there: the one behind does not go through the one ahead.
                if (tramWas && busWas && tramIn != busIn) Assert.That(tramIn ? busBay < tramBay : tramBay < busBay, Is.True, "the one ahead leaves first, tick " + sim.Tick);
                if (tramIn && !tramWas) trams++;
                if (busIn && !busWas) buses++;
                tramWas = tramIn;
                busWas = busIn;
            }

            Assert.That(trams, Is.GreaterThanOrEqualTo(3), "the tram calls again and again");
            Assert.That(buses, Is.GreaterThanOrEqualTo(3), "and so does the bus");
            Assert.That(service.Stats.NoRoute, Is.EqualTo(0));
            Assert.That(service.Stats.Lost, Is.EqualTo(0));
            if (berths == 1) Assert.That(otherLane, Is.False);
        }

        [Test]
        public void TwoBusesStandWhereThereIsABerthForOneTram()
        {
            // #1611: away from capes too, the length decides: two 12 m buses in the 30 m of one tram.
            TrafficSim sim = Street();
            var service = new BusService();
            service.SetBerths(new Dictionary<long, StopBerths> { [2] = StopBerths.Shared(1, 30f) });
            BusLineInput[] lines = { Line(1, null), Line(2, null) };
            foreach (BusLineInput line in lines) line.StopFronts = new Dictionary<long, float> { [2] = 15f };
            service.Rebuild(sim, lines, 0);
            BusService.Run a = service.LineByNumber(1).Runs[0], b = service.LineByNumber(2).Runs[0];
            float length = service.LineByNumber(1).ProfileFor(a).Length;
            int together = 0;
            for (int i = 0; i < 40 * 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                service.Update(sim.Tick, Noon);
                if (a.Agent >= 0 || b.Agent >= 0 || a.At != 0 || b.At != 0 || a.Bay < 0 || b.Bay < 0) continue;
                together++;
                Assert.That(a.Bay, Is.Not.EqualTo(b.Bay));
                Assert.That(math.abs(a.Distance - b.Distance), Is.GreaterThanOrEqualTo(length + StopBerths.GapMetres - 0.1f), "one behind the other, tick " + sim.Tick);
            }

            Assert.That(together, Is.GreaterThan(0));
            Assert.That(service.Stats.Lost, Is.EqualTo(0));
        }

        [Test]
        public void TheOneBehindWaitsWhileTheOneAheadFindsNoGapToPullOutInto()
        {
            // While the bus stands at the front, a car a second drives by in its lane: with its doors shut and its berth given up
            // it still stands there until it finds a gap, and the tram ready behind it does not go through it.
            TrafficSim sim = Street();
            var service = new BusService();
            service.SetBerths(new Dictionary<long, StopBerths> { [2] = StopBerths.Shared(2, 70f) });
            BusLineInput trams = Line(1, "tram.lowfloor");
            BusLineInput buses = Line(2, null);
            trams.Buses = 4;
            trams.Timetable = Timetable.Every(60);
            trams.Stops.Reverse(); // the shared stop second: they wait for their time to leave at the first
            buses.Stops.Reverse();
            service.Rebuild(sim, new[] { trams, buses }, 0);
            List<BusService.Run> behind = service.LineByNumber(1).Runs;
            BusService.Run bus = service.LineByNumber(2).Runs[0];

            bool SettingOff(BusService.Run r) => r.At == 1 && r.Agent >= 0 && !sim.Agents[r.Agent].Spawned && !sim.Agents[r.Agent].Finished;
            int waited = 0, blocked = 0;
            for (int i = 0; i < 90 * 60 * SimConstants.TicksPerSecond && waited < 20 * SimConstants.TicksPerSecond; i++)
            {
                bool stands = SettingOff(bus) || bus.At == 1 && bus.Agent < 0 && bus.Bay == 0;
                bool inTime = sim.Tick < bus.ArrivedTick + (ulong)((bus.DwellSeconds + BusService.CapeWaitSeconds - 5f) * SimConstants.TicksPerSecond);
                if (stands && inTime && sim.Tick % (ulong)SimConstants.TicksPerSecond == 0)
                {
                    float length = sim.Network.Lanes[bus.Lane].Length;
                    sim.AddTrip(TravelMode.Car, bus.Lane, math.max(1f, bus.Distance - 25f), bus.Lane, length - 1f, sim.Tick);
                }

                sim.Step(sim.Tick + 1);
                bool noGap = SettingOff(bus) && inTime;
                if (noGap) blocked++;
                BusService.Run tram = noGap ? behind.Find(r => r.At == 1 && r.Agent < 0 && r.Bay == 1 && r.ReadyTick <= sim.Tick) : null;
                service.Update(sim.Tick, Noon);
                if (tram == null) continue;
                waited++;
                Assert.That(tram.Agent, Is.LessThan(0), "it cannot pass the bus still standing there, tick " + sim.Tick);
            }

            Assert.That(waited, Is.GreaterThan(0), $"a tram stood ready behind the bus, which found no gap for {blocked} ticks");
        }
    }
}
