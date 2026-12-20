using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A lane gained or dropped along an imported motorway (#1251): the wider piece tapers to the other's strips over
    /// a length from the design speed (<see cref="LaneTaper"/>), and the lane that ends merges into the lane beside it
    /// before the node (<see cref="NetTurn.LaneEnds"/>, <see cref="Pathfinder.LaneEndPenalty"/>).
    /// </summary>
    public class LaneTaperTests
    {
        const float Lane = 3.5f;

        /// <summary>An imported one-way motorway: a hard shoulder, <paramref name="lanes"/> lanes, a shoulder on the other side.</summary>
        static CrossSection Motorway(int lanes, RoadClass roadClass = RoadClass.Motorway, string id = OsmStreetSections.Id, float kmh = 120f)
        {
            var strips = new List<LaneSpec> { new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 1f) };
            for (int i = 0; i < lanes; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Forward, Lane));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 2.5f));
            return new CrossSection(id, "test", roadClass, kmh / 3.6f, strips);
        }

        // ------------------------------------------------------------------ the taper's shape

        [Test]
        public void ADroppedLaneRunsOutAtTheKerbAndTheRestMoveAcross()
        {
            CrossSection three = Motorway(3), two = Motorway(2);
            LaneTaper plan = LaneTaper.Plan(three, two, TrafficSide.Right);
            Assert.That(plan, Is.Not.Null);
            // Strips: shoulder, three lanes, shoulder. The kerb is on the right where traffic keeps right: the third lane ends.
            Assert.That(plan.EndsFrom, Is.EqualTo(3));
            Assert.That(plan.EndsCount, Is.EqualTo(1));
            // At the node each other strip is the narrower piece's, and the lane that ends has no width where its neighbours meet.
            AssertEdges(plan.Target[0], two.LaneEdges(0));
            AssertEdges(plan.Target[1], two.LaneEdges(1));
            AssertEdges(plan.Target[2], two.LaneEdges(2));
            AssertEdges(plan.Target[4], two.LaneEdges(3));
            Assert.That(plan.Target[3].x, Is.EqualTo(plan.Target[3].y).Within(1e-4f));
            Assert.That(plan.Target[3].x, Is.EqualTo(two.LaneEdges(3).x).Within(1e-4f));
            // Half a lane across each side: 1.75 m, at 1 in 40 for 120 km/h.
            Assert.That(plan.Shift, Is.EqualTo(Lane * 0.5f).Within(1e-3f));
            Assert.That(plan.Length, Is.EqualTo(Lane * 0.5f * 40f).Within(0.01f));
        }

        [Test]
        public void WhereTrafficKeepsLeftTheLaneEndsOnTheLeft()
        {
            // The same road laid for left-hand traffic is mirrored: the kerb lane is the first after the shoulder.
            CrossSection three = Motorway(3).Mirrored(), two = Motorway(2).Mirrored();
            LaneTaper plan = LaneTaper.Plan(three, two, TrafficSide.Left);
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.EndsFrom, Is.EqualTo(1));
            AssertEdges(plan.Target[2], two.LaneEdges(1));
            AssertEdges(plan.Target[3], two.LaneEdges(2));
        }

        [Test]
        public void SeenTheOtherWayTheSameLaneEnds()
        {
            // A gain seen from the wider piece's far end: its strips reversed, its lanes running Backward. The same strip ends.
            CrossSection three = Motorway(3), two = Motorway(2);
            foreach (TrafficSide side in new[] { TrafficSide.Right, TrafficSide.Left })
            {
                LaneTaper ahead = LaneTaper.Plan(three, two, side), back = LaneTaper.Plan(three.Reversed(), two.Reversed(), side);
                Assert.That(back, Is.Not.Null, side.ToString());
                Assert.That(back.EndsFrom, Is.EqualTo(three.Lanes.Count - 1 - ahead.EndsFrom), side.ToString());
                Assert.That(back.Length, Is.EqualTo(ahead.Length).Within(1e-3f), side.ToString());
            }
        }

        [Test]
        public void TwoLanesDroppedAtOnceRunOutTogether()
        {
            LaneTaper plan = LaneTaper.Plan(Motorway(5), Motorway(3), TrafficSide.Right);
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.EndsFrom, Is.EqualTo(4));
            Assert.That(plan.EndsCount, Is.EqualTo(2));
            Assert.That(plan.Ends(4) && plan.Ends(5) && !plan.Ends(3) && !plan.Ends(6), Is.True);
        }

        [Test]
        public void TheLengthFollowsTheDesignSpeed()
        {
            Assert.That(LaneTaper.Ratio(120f), Is.EqualTo(40f).Within(1e-3f));
            Assert.That(LaneTaper.Ratio(90f), Is.EqualTo(30f).Within(1e-3f));
            Assert.That(LaneTaper.Ratio(10f), Is.EqualTo(LaneTaper.MinRatio), "never steeper than a plain in-line joint");
            LaneTaper motorway = LaneTaper.Plan(Motorway(3), Motorway(2), TrafficSide.Right);
            LaneTaper trunk = LaneTaper.Plan(Motorway(3, RoadClass.Trunk, kmh: 90f), Motorway(2, RoadClass.Trunk, kmh: 90f), TrafficSide.Right);
            LaneTaper slow = LaneTaper.Plan(Motorway(3, kmh: 60f), Motorway(2, kmh: 60f), TrafficSide.Right);
            Assert.That(trunk.Length, Is.LessThan(motorway.Length));
            Assert.That(slow.Length, Is.LessThan(trunk.Length), "a motorway signed slower is designed for its limit");
            // Fitted to a short piece, it takes at most its share, so a taper at the piece's other end has room.
            Assert.That(motorway.FittedLength(100f), Is.EqualTo(100f * LaneTaper.MaxShare).Within(1e-3f));
            Assert.That(motorway.FittedLength(1000f), Is.EqualTo(motorway.Length).Within(1e-3f));
        }

        [Test]
        public void EdgesMoveStraightAlongTheTaper()
        {
            var own = new float2(1f, 4.5f);
            var target = new float2(1f, 1f);
            Assert.That(LaneTaper.EdgesAt(own, target, 0f, 100f).y, Is.EqualTo(1f).Within(1e-4f), "at the node: the other piece's");
            Assert.That(LaneTaper.EdgesAt(own, target, 50f, 100f).y, Is.EqualTo(2.75f).Within(1e-4f), "half way");
            Assert.That(LaneTaper.EdgesAt(own, target, 100f, 100f).y, Is.EqualTo(4.5f).Within(1e-4f), "where it starts: its own");
            Assert.That(LaneTaper.EdgesAt(own, target, 300f, 100f).y, Is.EqualTo(4.5f).Within(1e-4f), "before it");
        }

        [Test]
        public void TheLaneLineEndsAndTheEdgeLineRunsOut()
        {
            LaneTaper plan = LaneTaper.Plan(Motorway(3), Motorway(2), TrafficSide.Right);
            // Lines at strip boundaries: 1 shoulder|lane, 2 lane|lane, 3 lane|lane that ends, 4 lane that ends|shoulder.
            Assert.That(plan.LineEnds(1), Is.False);
            Assert.That(plan.LineEnds(2), Is.False);
            Assert.That(plan.LineEnds(3), Is.True, "the lane line beside the lane that ends stops where the taper starts");
            Assert.That(plan.LineEnds(4), Is.False, "the edge line beyond it runs out along the taper");
        }

        [Test]
        public void OnlyImportedMotorwaysAndTrunkRoadsTaper()
        {
            Assert.That(LaneTaper.Applies(Motorway(3), Motorway(2)), Is.True);
            Assert.That(LaneTaper.Applies(Motorway(3, RoadClass.Trunk), Motorway(2, RoadClass.Trunk)), Is.True);
            Assert.That(LaneTaper.Applies(Motorway(3, id: "motorway"), Motorway(2, id: "motorway")), Is.False, "a player's road is as before");
            Assert.That(LaneTaper.Applies(Motorway(3, RoadClass.Arterial), Motorway(2, RoadClass.Arterial)), Is.False);
        }

        [Test]
        public void StripsThatDoNotLineUpGetNoTaper()
        {
            CrossSection noShoulder = new CrossSection(OsmStreetSections.Id, "test", RoadClass.Motorway, 120f / 3.6f, new[]
            {
                new LaneSpec(LaneType.Driving, LaneDirection.Forward, Lane), new LaneSpec(LaneType.Driving, LaneDirection.Forward, Lane),
            });
            Assert.That(LaneTaper.Plan(Motorway(3), noShoulder, TrafficSide.Right), Is.Null, "a shoulder that stops is not a lane that ends");
            Assert.That(LaneTaper.Plan(Motorway(2), Motorway(3), TrafficSide.Right), Is.Null, "the wider piece tapers, not the narrower");
            Assert.That(LaneTaper.Plan(Motorway(2), Motorway(2), TrafficSide.Right), Is.Null);
            // A two-way trunk road meeting one way of it: its other way stops, it does not taper away.
            CrossSection twoWay = new CrossSection(OsmStreetSections.Id, "test", RoadClass.Trunk, 90f / 3.6f, new[]
            {
                new LaneSpec(LaneType.Driving, LaneDirection.Backward, Lane), new LaneSpec(LaneType.Driving, LaneDirection.Forward, Lane),
            });
            CrossSection oneWay = new CrossSection(OsmStreetSections.Id, "test", RoadClass.Trunk, 90f / 3.6f, new[]
            {
                new LaneSpec(LaneType.Driving, LaneDirection.Forward, Lane),
            });
            Assert.That(LaneTaper.Plan(twoWay, oneWay, TrafficSide.Right), Is.Null, "the last lane of a way does not taper");
        }

        static void AssertEdges(float2 actual, float2 expected)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(1e-4f));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(1e-4f));
        }

        // ------------------------------------------------------------------ the merge in the lane graph

        /// <summary>Two straight pieces end to end along +x at node 1: <paramref name="first"/> from x = -<paramref name="length"/>, then <paramref name="second"/>.</summary>
        static LaneNetwork Joint(CrossSection first, CrossSection second, TrafficSide side, float length = 400f)
        {
            var input = new NetworkInput { Side = side };
            float3 a = new float3(-length, 0f, 0f), b = float3.zero, c = new float3(400f, 0f, 0f);
            foreach (float3 p in new[] { a, b, c }) input.Nodes.Add(new NetworkInput.Node { Position = p });
            input.Segments.Add(new NetworkInput.Segment { Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(a, b), Section = first });
            input.Segments.Add(new NetworkInput.Segment { Key = 2, Start = 1, End = 2, Curve = Bezier3.Line(b, c), Section = second });
            input.ShapeJunctions();
            return LaneNetworkBuilder.Build(input);
        }

        static List<NetTurn> CarTurns(LaneNetwork n) =>
            n.Turns.Where(t => t.Junction == 1 && n.Lanes[t.From].Type == LaneType.Driving && n.Lanes[t.To].Type == LaneType.Driving).ToList();

        [Test]
        public void TheDroppedLanesTurnIsMarkedOnBothSides()
        {
            foreach (TrafficSide side in new[] { TrafficSide.Right, TrafficSide.Left })
            {
                CrossSection three = Motorway(3), two = Motorway(2);
                if (side == TrafficSide.Left)
                {
                    three = three.Mirrored();
                    two = two.Mirrored();
                }

                LaneNetwork n = Joint(three, two, side);
                List<NetTurn> turns = CarTurns(n);
                List<NetTurn> ends = turns.Where(t => t.LaneEnds).ToList();
                Assert.That(ends, Has.Count.EqualTo(1), side + ": one lane ends");
                // The road runs along +x: its right is -z. The kerb lane is the lowest z where traffic keeps right, else the highest.
                float kerb = side == TrafficSide.Right ? -1f : 1f;
                float kerbLane = turns.Select(t => n.Lanes[t.From].Curve.D.z).OrderByDescending(z => kerb * z).First();
                Assert.That(n.Lanes[ends[0].From].Curve.D.z, Is.EqualTo(kerbLane).Within(0.01f), side + ": the kerb lane ends");
            }
        }

        [Test]
        public void AGainedLaneAndAPlayersRoadMarkNothing()
        {
            Assert.That(CarTurns(Joint(Motorway(2), Motorway(3), TrafficSide.Right)).Any(t => t.LaneEnds), Is.False, "a lane gained ends nothing");
            Assert.That(CarTurns(Joint(Motorway(3, id: "motorway"), Motorway(2, id: "motorway"), TrafficSide.Right)).Any(t => t.LaneEnds), Is.False,
                "a player's road merges at the node as before");
        }

        /// <summary>The route of a car from the start of every lane of the first piece to the end of the second's lane <paramref name="outLane"/>.</summary>
        static List<(int startLane, Route route)> Routes(LaneNetwork n, TrafficNetworkAdapter.Result built)
        {
            var finder = new Pathfinder(built.Network);
            var routes = new List<(int, Route)>();
            int end = -1;
            for (int i = 0; i < n.Lanes.Length; i++)
            {
                if (n.Lanes[i].Segment == 1 && n.Lanes[i].Type == LaneType.Driving) end = built.TrafficLane[i];
            }

            for (int i = 0; i < n.Lanes.Length; i++)
            {
                if (n.Lanes[i].Segment != 0 || n.Lanes[i].Type != LaneType.Driving) continue;
                int start = built.TrafficLane[i];
                routes.Add((start, finder.Find(TravelMode.Car, 30f, start, 0f, end, built.Network.Lanes[end].Length)));
            }

            return routes;
        }

        static List<Turn> TurnsOf(TrafficNetwork network, Route route) =>
            route.Steps.Where(s => network.IsTurnTraversable(s.Traversable)).Select(s => network.Turns[network.TurnOf(s.Traversable)]).ToList();

        [Test]
        public void CarsOnTheLaneThatEndsMergeBeforeTheNode()
        {
            LaneNetwork n = Joint(Motorway(3), Motorway(2), TrafficSide.Right);
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(n);
            Assert.That(built.Network.Turns.Count(t => t.LaneEnds), Is.EqualTo(1), "the traffic's turn is marked too");
            foreach ((int start, Route route) in Routes(n, built))
            {
                Assert.That(route, Is.Not.Null, "a car on lane " + start + " gets through");
                Assert.That(TurnsOf(built.Network, route).Any(t => t.LaneEnds), Is.False, "lane " + start + " changes lanes along the taper, not at the node");
            }
        }

        [Test]
        public void OnAPieceTooShortToChangeOnTheyMergeAtTheNode()
        {
            // 20 m in: a change there costs more than merging at the node, which stays the way on, so no car is stuck.
            LaneNetwork n = Joint(Motorway(3), Motorway(2), TrafficSide.Right, length: 20f);
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(n);
            List<(int start, Route route)> routes = Routes(n, built);
            Assert.That(routes.All(r => r.route != null), Is.True, "every lane gets through");
            Assert.That(routes.Any(r => TurnsOf(built.Network, r.route).Any(t => t.LaneEnds)), Is.True, "the lane that ends merges at the node");
        }

        [Test]
        public void TwoLanesGainedOnARoadInTheMiddleOpenOneAtEachSide()
        {
            // Four lanes into six about one centre line: the lane network runs the four on into the middle four, so the paint does too.
            CrossSection four = Motorway(4), six = Motorway(6);
            Assert.That(LaneTaper.Meet(four, six, TrafficSide.Right, out _, out LaneTaper taper), Is.True);
            int first = 0;
            while (!LaneTaper.Moving(six.Lanes[first].Type)) first++;
            for (int k = 0; k < 6; k++)
            {
                bool ends = k == 0 || k == 5;
                Assert.That(taper.Ends(first + k), Is.EqualTo(ends), $"lane {k}");
                float2 own = six.LaneEdges(first + k), at = taper.Target[first + k];
                if (ends) Assert.That(at.y - at.x, Is.EqualTo(0f).Within(1e-3f));
                else Assert.That(math.distance(own, at), Is.LessThan(1e-3f), $"lane {k} stays where it is");
            }
        }
    }
}
