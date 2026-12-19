using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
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
        static LaneNetwork Joint(CrossSection first, CrossSection second, float bendDegrees, TrafficSide side = TrafficSide.Right)
        {
            var input = new NetworkInput { Side = side };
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

        static CrossSection Roadway(int lanes) => OneWay("test.road" + lanes, Enumerable.Range(0, lanes).Select(_ => Lane(LaneType.Driving)).ToArray());

        /// <summary>The car turns at the joint as (lane in's place across the road, lane out's place), z of the lane ends on a road along x.</summary>
        static List<(float from, float to)> Through(LaneNetwork n)
        {
            var list = new List<(float, float)>();
            foreach (NetTurn t in n.Turns)
            {
                if (t.Junction != 1 || n.Lanes[t.From].Type != LaneType.Driving || n.Lanes[t.To].Type != LaneType.Driving) continue;
                list.Add((n.Lanes[t.From].Curve.D.z, n.Lanes[t.To].Curve.A.z));
            }

            return list;
        }

        static void AssertNoCrossing(List<(float from, float to)> turns, string what)
        {
            for (int i = 0; i < turns.Count; i++)
            {
                for (int j = i + 1; j < turns.Count; j++)
                {
                    bool swap = (turns[i].from - turns[j].from) * (turns[i].to - turns[j].to) < -0.01f;
                    Assert.That(swap, Is.False, $"{what}: lanes at {turns[i].from:0.0} and {turns[j].from:0.0} cross");
                }
            }
        }

        [Test]
        public void LanesRunOnInOrderAndNeverCross()
        {
            foreach (var (a, b) in new[] { (3, 3), (3, 4), (4, 3), (2, 3), (3, 2), (1, 2), (2, 1), (4, 4) })
            {
                foreach (TrafficSide side in new[] { TrafficSide.Right, TrafficSide.Left })
                {
                    LaneNetwork n = Joint(Roadway(a), Roadway(b), 0f, side);
                    string what = $"{a} into {b}, {side}-hand traffic";
                    AssertLinked(n, what);
                    var turns = Through(n);
                    AssertNoCrossing(turns, what);
                    // One to one where the counts match; a gained or dropped lane adds one turn each.
                    Assert.That(turns, Has.Count.EqualTo(System.Math.Max(a, b)), what);
                }
            }
        }

        [Test]
        public void ALaneGainedOrDroppedIsOnTheKerbSide()
        {
            foreach (TrafficSide side in new[] { TrafficSide.Right, TrafficSide.Left })
            {
                // The road runs along +x: its right is -z. The kerb is the lowest z where traffic keeps right, else the highest.
                float kerb = side == TrafficSide.Right ? -1f : 1f;
                var gained = Through(Joint(Roadway(3), Roadway(4), 0f, side));
                float kerbIn = gained.OrderByDescending(t => kerb * t.from).First().from;
                Assert.That(gained.Count(t => System.Math.Abs(t.from - kerbIn) < 0.01f), Is.EqualTo(2), $"{side}: the kerb lane in feeds two lanes out");

                var dropped = Through(Joint(Roadway(4), Roadway(3), 0f, side));
                float kerbOut = dropped.OrderByDescending(t => kerb * t.to).First().to;
                Assert.That(dropped.Count(t => System.Math.Abs(t.to - kerbOut) < 0.01f), Is.EqualTo(2), $"{side}: the kerb lane out is fed by two lanes in");
            }
        }

        [Test]
        public void TwoWayRoadsRunOnInOrderToo()
        {
            CrossSection two = new CrossSection("test.two", "test.two", RoadClass.Arterial, 80f / 3.6f, new[]
            {
                new LaneSpec(LaneType.Driving, LaneDirection.Backward, 3.5f, null, TurnMask.None), new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.5f, null, TurnMask.None),
            });
            CrossSection three = new CrossSection("test.three2", "test.three2", RoadClass.Arterial, 80f / 3.6f, new[]
            {
                new LaneSpec(LaneType.Driving, LaneDirection.Backward, 3.5f, null, TurnMask.None), new LaneSpec(LaneType.Driving, LaneDirection.Backward, 3.5f, null, TurnMask.None),
                new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.5f, null, TurnMask.None), new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.5f, null, TurnMask.None),
            });
            foreach (var (a, b) in new[] { (two, three), (three, two), (two, two) })
            {
                LaneNetwork n = Joint(a, b, 0f);
                AssertLinked(n, "two-way");
                var turns = Through(n);
                Assert.That(turns, Is.Not.Empty);
                // Cars each way: turns heading with the road (out lanes ahead) and against it never swap sides.
                AssertNoCrossing(turns.Where(t => t.from < 0f).ToList(), "two-way, one way");
                AssertNoCrossing(turns.Where(t => t.from >= 0f).ToList(), "two-way, the other way");
            }
        }
    }
}
