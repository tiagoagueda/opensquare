using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>A line cut by a street too steep for its trams says so (#1339): the bus service's side of <see cref="SteepStreetsTests"/>.</summary>
    public class SteepLineTests
    {
        /// <summary>A tram street 600 m long through a junction in the middle, its east half climbing <paramref name="permille"/>.</summary>
        static TrafficNetwork Street(int permille, int gaugeMm = 1435)
        {
            Lanes.CrossSection section = Lanes.CrossSectionEdits.WithTrackGauge(Lanes.RoadPresets.Get(Lanes.RoadPresets.TramStreet), gaugeMm);
            var input = new Lanes.NetworkInput();
            input.Nodes.Add(new Lanes.NetworkInput.Node { Position = float3.zero });
            input.Nodes.Add(new Lanes.NetworkInput.Node { Position = new float3(-300, 0, 0) });
            input.Nodes.Add(new Lanes.NetworkInput.Node { Position = new float3(300, 0.3f * permille, 0) });
            input.Segments.Add(new Lanes.NetworkInput.Segment { Key = 1, Start = 1, End = 0, Curve = Bezier3.Line(input.Nodes[1].Position, input.Nodes[0].Position), Section = section });
            input.Segments.Add(new Lanes.NetworkInput.Segment { Key = 2, Start = 0, End = 2, Curve = Bezier3.Line(input.Nodes[0].Position, input.Nodes[2].Position), Section = section });
            input.ShapeJunctions();
            return Lanes.TrafficNetworkAdapter.Build(Lanes.LaneNetworkBuilder.Build(input)).Network;
        }

        static BusLineInput Line(string vehicle)
        {
            var line = new BusLineInput { Number = 1, Shape = LineShape.Loop, Timetable = Timetable.Every(120), VehicleType = vehicle, Depot = (1, new float2(-290, 14)), Buses = 1 };
            line.Stops.AddRange(new List<(long, float2)> { (2, new float2(-200, 12)), (3, new float2(200, 12)), (4, new float2(200, -12)), (5, new float2(-200, -12)) });
            return line;
        }

        [Test]
        public void ALineUpAStreetTooSteepIsSuspendedWithItsSlope()
        {
            var sim = new TrafficSim(Street(90));
            Assert.That(BusService.Reachable(sim, Line("tram.lowfloor"), out long from, out long to), Is.False);
            Assert.That((from, to), Is.EqualTo((2L, 3L)));
            SteepStretch steep = BusService.BlockingGrade(sim, Line("tram.lowfloor"), from, to);
            Assert.That(steep, Is.Not.Null);
            Assert.That(steep.GradePermille, Is.EqualTo(90).Within(2));
            Assert.That(steep.LimitPermille, Is.EqualTo(80));
            Assert.That(steep.Middle.x, Is.GreaterThan(0f), "the east half");

            var trams = new BusService();
            trams.Rebuild(sim, new[] { Line("tram.lowfloor") }, 0);
            Assert.That(trams.Lines[0].Suspended, Is.True);
            Assert.That(trams.Lines[0].CutSteep, Is.Not.Null);

            trams = new BusService();
            trams.Rebuild(sim, new[] { Line("tram.heritage") }, 0);
            Assert.That(trams.Lines[0].Suspended, Is.False, "the heritage tram climbs 9 %");
            Assert.That(trams.Lines[0].CutSteep, Is.Null);
        }

        [Test]
        public void ALineCutBySomethingElseDoesNotBlameTheSlope()
        {
            var sim = new TrafficSim(Street(0, 1000));
            Assert.That(BusService.Reachable(sim, Line("tram.lowfloor"), out long from, out long to), Is.False, "no track of its gauge");
            Assert.That(BusService.BlockingGrade(sim, Line("tram.lowfloor"), from, to), Is.Null);
        }
    }
}
