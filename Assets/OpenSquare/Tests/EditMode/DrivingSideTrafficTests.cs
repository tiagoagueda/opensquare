using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Cars and buses across the place where a road changes the side its traffic keeps to (issue #1729; the lanes there: <see cref="DrivingSideLaneTests"/>).</summary>
    public class DrivingSideTrafficTests
    {
        /// <summary>400 m of road eastwards: traffic keeps right up to the middle and left beyond it.</summary>
        static NetworkInput Road(string preset)
        {
            var left = new TrafficSides { Road = TrafficSide.Left, HeavyRail = TrafficSide.Left, LightRail = TrafficSide.Left, Tram = TrafficSide.Left, Metro = TrafficSide.Left };
            var input = new NetworkInput { Side = TrafficSide.Right, TramSide = TrafficSide.Right };
            foreach (float x in new[] { -200f, 0f, 200f }) input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, 0f) });
            input.Segments.Add(new NetworkInput.Segment { Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(input.Nodes[0].Position, input.Nodes[1].Position), Section = RoadPresets.Get(preset) });
            input.Segments.Add(new NetworkInput.Segment { Key = 2, Start = 1, End = 2, Curve = Bezier3.Line(input.Nodes[1].Position, input.Nodes[2].Position), Section = RoadPresets.Get(preset, TrafficSide.Left), Sides = left });
            input.ShapeJunctions();
            return input;
        }

        [Test]
        public void TrafficDrivesThroughAChangeOfSideBothWays([Values(RoadPresets.LocalStreet, RoadPresets.Avenue)] string preset)
        {
            LaneNetwork net = LaneNetworkBuilder.Build(Road(preset));
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(net);
            var sim = new TrafficSim(built.Network);
            sim.SetDetail(DetailMode.Everything, default);
            NetTurn Way(int segment) => net.Turns.First(t => !t.Type.IsPedestrian() && net.Lanes[t.From].Type == LaneType.Driving && net.Lanes[t.From].Segment == segment && net.Lanes[t.To].Segment != segment);
            NetTurn east = Way(0), west = Way(1);
            for (int i = 0; i < 12; i++)
            {
                TravelMode mode = i % 4 == 3 ? TravelMode.Bus : TravelMode.Car;
                ulong at = (ulong)(i * 4 * SimConstants.TicksPerSecond);
                sim.AddTrip(mode, built.TrafficLane[east.From], 5f, built.TrafficLane[east.To], 100f, at);
                sim.AddTrip(mode, built.TrafficLane[west.From], 5f, built.TrafficLane[west.To], 100f, at);
            }

            for (ulong tick = 1; tick <= 8 * 60 * (ulong)SimConstants.TicksPerSecond; tick++) sim.Step(tick);
            Assert.That(sim.Agents.All(a => a.Arrived), Is.True, "everybody gets across");
            Assert.That(sim.Stats.StuckRemovals, Is.Zero);
        }
    }
}
