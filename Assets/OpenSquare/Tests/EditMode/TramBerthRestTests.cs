using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A drawn tram stop with one berth (#1401, C8) shared by two lines, a terminus of both: a tram whose line has ended its
    /// service, or is suspended, leaves the berth to the other line and sets off again when its own runs once more.
    /// </summary>
    public class TramBerthRestTests
    {
        static readonly long Noon = GameCalendar.ToMilliseconds(2027, 4, 14, 12), Night = GameCalendar.ToMilliseconds(2027, 4, 14, 23), NextDay = GameCalendar.ToMilliseconds(2027, 4, 15, 12);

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

        /// <summary>A line of one tram from the shared stop (key 2) round the street, running from 6 to <paramref name="endHour"/>.</summary>
        static BusLineInput Line(int number, int endHour, int headway = 120)
        {
            var timetable = new Timetable();
            timetable.SetAllDays(new[] { new ServicePeriod(6 * 60, endHour * 60, headway) });
            var line = new BusLineInput { Number = number, Shape = LineShape.Loop, Timetable = timetable, VehicleType = "tram.lowfloor", Depot = (1, new float2(290f, 14f)), Buses = 1 };
            // From the depot and from the far stop alike it comes to the shared stop westwards, on the same track.
            line.Stops.AddRange(new List<(long, float2)> { (2, new float2(-200f, 12f)), (3, new float2(200f, -12f)) });
            return line;
        }

        sealed class World
        {
            public readonly TrafficSim Sim = Street();
            public readonly BusService Trams = new BusService();

            public World(int headway = 120)
            {
                Trams.SetBerths(new Dictionary<long, StopBerths> { [2] = StopBerths.Drawn(1) });
                Trams.Rebuild(Sim, new[] { Line(1, 20, headway), Line(2, 24) }, 0);
            }

            public BusService.Run Run(int line) => Trams.LineByNumber(line).Runs[0];

            /// <summary>Whether a line's tram stands at the shared stop, in its berth.</summary>
            public bool InBerth(int line) => Run(line).Agent < 0 && Run(line).At == 0 && Run(line).Bay == 0;

            public bool Until(System.Func<bool> done, int minutes, long at)
            {
                for (int i = 0; i < minutes * 60 * SimConstants.TicksPerSecond; i++)
                {
                    if (done()) return true;
                    Sim.Step(Sim.Tick + 1);
                    Trams.Update(Sim.Tick, at);
                    Assert.That(InBerth(1) && InBerth(2) && Run(1).BaySide == Run(2).BaySide, Is.False, "one berth");
                }

                return done();
            }

            /// <summary>The other line's tram leaves the shared stop and comes back to its berth, twice.</summary>
            public void TheOtherLineRuns(long at)
            {
                for (int round = 0; round < 2; round++)
                {
                    Assert.That(Until(() => Run(2).At > 0, 20, at), Is.True, "it goes round");
                    Assert.That(Until(() => InBerth(2), 20, at), Is.True, "and is served at the stop the other stands at");
                    Assert.That(Run(2).BaySide, Is.EqualTo(Run(1).BaySide), "on the same track");
                }
            }
        }

        [Test]
        public void ATramOutOfServiceLeavesTheBerthToTheLineThatStillRuns()
        {
            var w = new World();
            Assert.That(w.Until(() => w.InBerth(1), 20, Noon), Is.True);
            Assert.That(w.Until(() => w.Run(1).Agent < 0 && w.Run(1).At == 0 && w.Run(1).Bay < 0 && !w.Run(1).WaitingForBay, 30, Night), Is.True, "its rest over, it leaves the berth");
            w.TheOtherLineRuns(Night);
            Assert.That(w.Run(1).At, Is.EqualTo(0), "the first still stands at its terminus");
            Assert.That(w.Run(1).Agent, Is.LessThan(0));

            // Its line runs again: it sets off from there without a berth, and calls there again.
            Assert.That(w.Until(() => w.Run(1).Agent >= 0, 5, NextDay), Is.True, "it sets off");
            Assert.That(w.Until(() => w.Run(1).At > 0, 10, NextDay), Is.True);
            Assert.That(w.Until(() => w.InBerth(1), 20, NextDay), Is.True, "and has its berth again when it comes round");
            Assert.That(w.Trams.Stats.Lost, Is.EqualTo(0));
            Assert.That(w.Trams.Stats.NoRoute, Is.EqualTo(0));
        }

        [Test]
        public void ATramOfASuspendedLineDoesNotKeepTheBerthUntilItsDeparture()
        {
            var w = new World(headway: 1800);
            Assert.That(w.Until(() => w.InBerth(1) && w.Run(1).RestedTick <= w.Sim.Tick && w.Run(1).ReadyTick > w.Sim.Tick + 60ul * (ulong)SimConstants.TicksPerSecond, 40, Noon), Is.True,
                "it waits in the berth for a departure far off");
            BusService.Line first = w.Trams.LineByNumber(1);
            first.CutLeg = (2, 3); // as when the way between two of its stops is cut
            Assert.That(w.Until(() => w.Run(1).Bay < 0, 1, Noon), Is.True, "it leaves the berth at once");
            w.TheOtherLineRuns(Noon);
            Assert.That(w.Run(1).At, Is.EqualTo(0));

            first.CutLeg = null;
            Assert.That(w.Until(() => w.Run(1).Agent >= 0, 35, Noon), Is.True, "the way open again, it goes at its headway");
        }
    }
}
