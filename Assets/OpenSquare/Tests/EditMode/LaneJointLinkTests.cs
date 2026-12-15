using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// No lane ends at a joint between two pieces of one road (#1106): where the lane count changes or a bus lane
    /// becomes a driving lane, every lane in has a way on and every lane out a way in.
    /// </summary>
    public class LaneJointLinkTests
    {
        static CrossSection OneWay(string id, params LaneSpec[] lanes) =>
            new CrossSection(id, id, RoadClass.Arterial, 80f / 3.6f, lanes);

        static LaneSpec Lane(LaneType type, TurnMask turns = TurnMask.None) => new LaneSpec(type, LaneDirection.Forward, 3.5f, null, turns);

        /// <summary>Two one-way pieces end to end at node 1, the second bending <paramref name="bendDegrees"/> off the first.</summary>
        static LaneNetwork Joint(CrossSection first, CrossSection second, float bendDegrees)
        {
            var input = new NetworkInput();
            float3 a = new float3(-200f, 0f, 0f), b = float3.zero;
            float r = math.radians(bendDegrees);
            float3 c = new float3(math.cos(r), 0f, math.sin(r)) * 200f;
            foreach (float3 p in new[] { a, b, c }) input.Nodes.Add(new NetworkInput.Node { Position = p });
            input.Segments.Add(new NetworkInput.Segment { Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(a, b), Section = first });
            input.Segments.Add(new NetworkInput.Segment { Key = 2, Start = 1, End = 2, Curve = Bezier3.Line(b, c), Section = second });
            input.ShapeJunctions();
            return LaneNetworkBuilder.Build(input);
        }

        static void AssertLinked(LaneNetwork n, string what)
        {
            for (int i = 0; i < n.Lanes.Length; i++)
            {
                NetLane lane = n.Lanes[i];
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                if (lane.ToJunction == 1) Assert.That(n.Turns.Any(t => t.Junction == 1 && t.From == i), Is.True, $"{what}: a way on from lane {lane.Index} of piece {lane.Segment}");
                if (lane.FromJunction == 1) Assert.That(n.Turns.Any(t => t.Junction == 1 && t.To == i), Is.True, $"{what}: a way into lane {lane.Index} of piece {lane.Segment}");
            }
        }

        [Test]
        public void ADroppedOrAddedLaneIsJoinedToTheNearestLane()
        {
            CrossSection three = OneWay("test.three", Lane(LaneType.Driving), Lane(LaneType.Driving), Lane(LaneType.Driving));
            CrossSection two = OneWay("test.two", Lane(LaneType.Driving), Lane(LaneType.Driving));
            foreach (float bend in new[] { 0f, 25f, -25f })
            {
                AssertLinked(Joint(three, two, bend), $"three into two, bend {bend}°");
                AssertLinked(Joint(two, three, bend), $"two into three, bend {bend}°");
            }
        }

        [Test]
        public void ABusLaneThatBecomesADrivingLaneRunsOn()
        {
            CrossSection bus = OneWay("test.bus", Lane(LaneType.Driving), Lane(LaneType.Bus));
            CrossSection two = OneWay("test.two", Lane(LaneType.Driving), Lane(LaneType.Driving));
            foreach (float bend in new[] { 0f, 25f, -25f })
            {
                AssertLinked(Joint(bus, two, bend), $"bus lane ends, bend {bend}°");
                AssertLinked(Joint(two, bus, bend), $"bus lane begins, bend {bend}°");
            }

            // An imported bus lane marked only for a turn the joint does not have still runs on into the road.
            CrossSection marked = OneWay("test.marked", Lane(LaneType.Driving), Lane(LaneType.Bus, TurnMask.Right));
            AssertLinked(Joint(marked, two, 0f), "bus lane marked for a right turn at a straight joint");
        }
    }
}
