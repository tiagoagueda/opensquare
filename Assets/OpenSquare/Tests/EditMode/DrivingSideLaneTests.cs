using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;
using RoadControl = OpenSquare.Core.Roads.Lanes.IntersectionControl;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Roads whose traffic keeps to the other side than the map's (issue #1729): where a road changes side, junctions of
    /// both sides, roundabouts either way round. The map keeps right in all of them.
    /// </summary>
    public class DrivingSideLaneTests
    {
        const TrafficSide R = TrafficSide.Right, L = TrafficSide.Left;

        static TrafficSides All(TrafficSide side) => new TrafficSides { Road = side, HeavyRail = side, LightRail = side, Tram = side, Metro = side };

        static NetworkInput.Segment Road(NetworkInput input, int from, int to, string preset, TrafficSide side)
        {
            var segment = new NetworkInput.Segment
            {
                Key = (ulong)input.Segments.Count + 1,
                Start = from,
                End = to,
                Curve = Bezier3.Line(input.Nodes[from].Position, input.Nodes[to].Position),
                Section = RoadPresets.Get(preset, side),
                Sides = side == R ? (TrafficSides?)null : All(side),
            };
            input.Segments.Add(segment);
            return segment;
        }

        static NetworkInput Nodes(params float3[] at)
        {
            var input = new NetworkInput { Side = R, TramSide = R };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            return input;
        }

        /// <summary>A straight road eastwards through a node at the origin (node 1), its two halves with a side each.</summary>
        static NetworkInput Through(string preset, TrafficSide west, TrafficSide east, string eastPreset = null, float half = 200f)
        {
            NetworkInput input = Nodes(new float3(-half, 0, 0), float3.zero, new float3(half, 0, 0));
            Road(input, 0, 1, preset, west);
            Road(input, 1, 2, eastPreset ?? preset, east);
            input.ShapeJunctions();
            return input;
        }

        /// <summary>Four roads out of the origin (node 0): east, north, west, south, each with its side.</summary>
        static NetworkInput Crossroads(string preset, params TrafficSide[] sides)
        {
            NetworkInput input = Nodes(float3.zero, new float3(200, 0, 0), new float3(0, 0, 200), new float3(-200, 0, 0), new float3(0, 0, -200));
            for (int i = 0; i < 4; i++) Road(input, 0, i + 1, preset, sides[i]);
            input.ShapeJunctions();
            return input;
        }

        static NetJunction At(LaneNetwork net, int node) => net.Junctions.Single(j => j.Node == node);

        /// <summary>The turns of motor traffic at a junction, without those only cyclists take between their lane and the road.</summary>
        static List<int> Turns(LaneNetwork net, NetJunction j)
        {
            var turns = new List<int>();
            for (int t = j.TurnStart; t < j.TurnStart + j.TurnCount; t++)
            {
                if (!net.Turns[t].Type.IsPedestrian() && net.Turns[t].Allowed != VehicleMask.Bike) turns.Add(t);
            }

            return turns;
        }

        static bool Conflict(LaneNetwork net, int a, int b) => net.ConflictsOf(a).Contains(b);

        /// <summary>Metres a lane lies right of its road's middle, seen by its drivers.</summary>
        static float RightOfMiddle(LaneNetwork net, NetworkInput input, int lane)
        {
            NetLane l = net.Lanes[lane];
            float3 p = l.Curve.Position(0.5f), ahead = l.Curve.Position(0.51f) - p;
            Bezier3 centre = input.Segments[l.Segment].Curve;
            float3 off = p - centre.Position(centre.ClosestT(p, 32));
            float2 right = math.normalize(new float2(ahead.z, -ahead.x));
            return math.dot(right, off.xz);
        }

        [Test]
        public void WhereARoadChangesSideEachWayCrossesTheOthersPathUnderLights([Values(RoadPresets.LocalStreet, RoadPresets.RuralRoad, RoadPresets.Avenue)] string preset)
        {
            NetworkInput input = Through(preset, R, L);
            LaneNetwork net = LaneNetworkBuilder.Build(input);
            NetJunction j = At(net, 1);
            Assert.That(j.Control, Is.EqualTo(RoadControl.Signal), "lights by themselves");
            Assert.That(j.PlayerControl, Is.False);
            Assert.That(j.SignalMode, Is.EqualTo(SignalMode.Actuated), "a green ends when nobody comes");
            Assert.That(j.InLine, Is.False);

            List<int> turns = Turns(net, j);
            List<int> east = turns.Where(t => net.Lanes[net.Turns[t].From].Segment == 0).ToList(), west = turns.Where(t => net.Lanes[net.Turns[t].From].Segment == 1).ToList();
            Assert.That(east, Is.Not.Empty);
            Assert.That(west, Has.Count.EqualTo(east.Count));
            foreach (int t in turns)
            {
                NetTurn turn = net.Turns[t];
                Assert.That(turn.Type, Is.EqualTo(TurnType.Straight));
                Assert.That(net.Lanes[turn.From].Segment, Is.Not.EqualTo(net.Lanes[turn.To].Segment));
                Assert.That(math.sign(RightOfMiddle(net, input, turn.From)), Is.EqualTo(net.Lanes[turn.From].Segment == 0 ? 1f : -1f), "in on its road's side");
                Assert.That(math.sign(RightOfMiddle(net, input, turn.To)), Is.EqualTo(net.Lanes[turn.To].Segment == 0 ? 1f : -1f), "out on its road's side");
                Assert.That(RailSections.MinRadius(turn.Curve, 32), Is.GreaterThan(IntersectionGeometry.SideChangeRadius * 0.6f), "an articulated lorry gets across at a sensible speed");
            }

            foreach (int a in east)
            {
                Assert.That(west.Any(b => Conflict(net, a, b)), Is.True, "the two ways cross");
                Assert.That(east.Any(b => a != b && Conflict(net, a, b)), Is.False, "lanes of one way keep beside each other");
            }

            // No stage lets both ways go.
            for (int s = j.StageStart; s < j.StageStart + j.StageCount; s++)
            {
                ulong green = net.Stages[s].ProtectedMask | net.Stages[s].YieldMask;
                bool Goes(List<int> way) => way.Any(t => (green >> net.Turns[t].Movement & 1) != 0);
                Assert.That(Goes(east) && Goes(west), Is.False, "stage " + s);
            }
        }

        [Test]
        public void LanesKeepTheirOrderAcrossAChangeOfSide()
        {
            NetworkInput input = Through(RoadPresets.Avenue, R, L);
            LaneNetwork net = LaneNetworkBuilder.Build(input);
            foreach (int segment in new[] { 0, 1 })
            {
                List<NetTurn> way = Turns(net, At(net, 1)).Select(t => net.Turns[t]).Where(t => net.Lanes[t.From].Segment == segment).OrderBy(t => RightOfMiddle(net, input, t.From)).ToList();
                Assert.That(way.Count, Is.GreaterThan(1), "an avenue has more than one lane each way");
                Assert.That(way.Select(t => t.From).Distinct().Count(), Is.EqualTo(way.Count), "one way on for each lane");
                Assert.That(way.Select(t => RightOfMiddle(net, input, t.To)), Is.Ordered.Ascending);
            }
        }

        [Test]
        public void ThePlayersOwnChoiceWinsAtAChangeOfSide()
        {
            NetworkInput input = Through(RoadPresets.LocalStreet, R, L);
            input.Nodes[1].Junction = new JunctionInput { Settings = JunctionSettings.Of(RoadControl.Uncontrolled) };
            Assert.That(At(LaneNetworkBuilder.Build(input), 1).Control, Is.EqualTo(RoadControl.Uncontrolled));

            NetworkInput crossroads = Crossroads(RoadPresets.LocalStreet, L, R, R, R);
            crossroads.Nodes[0].Junction = new JunctionInput { Settings = JunctionSettings.Of(RoadControl.AllWayStop) };
            Assert.That(At(LaneNetworkBuilder.Build(crossroads), 0).Control, Is.EqualTo(RoadControl.AllWayStop));
        }

        [Test]
        public void AOneWayRoadAndAFootpathGoOnAsBefore([Values(RoadPresets.OneWayStreet, RoadPresets.Footpath)] string preset)
        {
            NetworkInput same = Through(preset, R, R), changed = Through(preset, R, L);
            changed.Segments[1].Section = same.Segments[1].Section; // compared lane by lane, so drawn the same way round
            LaneNetwork a = LaneNetworkBuilder.Build(same), b = LaneNetworkBuilder.Build(changed);
            Assert.That(changed.Segments.Select(s => (s.StartTrim, s.EndTrim)), Is.EqualTo(same.Segments.Select(s => (s.StartTrim, s.EndTrim))));
            Assert.That(b.Turns, Is.EqualTo(a.Turns));
            Assert.That(b.Junctions.Select(j => j.Control), Is.EqualTo(a.Junctions.Select(j => j.Control)));
            Assert.That(At(LaneNetworkBuilder.Build(Through(preset, R, L)), 1).Control, Is.Not.EqualTo(RoadControl.Signal), "laid out for its side too");
        }

        [Test]
        public void SidesThatAreTheMapsChangeNothing([Values(RoadPresets.LocalStreet, RoadPresets.Avenue, RoadPresets.TramStreet)] string preset)
        {
            NetworkInput bare = Crossroads(preset, R, R, R, R), told = Crossroads(preset, R, R, R, R);
            foreach (NetworkInput.Segment s in told.Segments) { s.Sides = All(R); s.StartTrim = s.EndTrim = 0f; }
            told.ShapeJunctions();
            Assert.That(told.Segments.Select(s => (s.StartTrim, s.EndTrim)), Is.EqualTo(bare.Segments.Select(s => (s.StartTrim, s.EndTrim))));
            LaneNetwork a = LaneNetworkBuilder.Build(bare), b = LaneNetworkBuilder.Build(told);
            Assert.That(b.SegmentSides, Is.Null);
            Assert.That(b.Lanes, Is.EqualTo(a.Lanes));
            Assert.That(b.Turns, Is.EqualTo(a.Turns));
            Assert.That(b.Conflicts, Is.EqualTo(a.Conflicts));
            Assert.That(b.Stages, Is.EqualTo(a.Stages));
            Assert.That(b.Junctions, Is.EqualTo(a.Junctions));
        }

        [Test]
        public void AWholeRoadOfTheOtherSideHasNoChangeOver()
        {
            NetworkInput input = Through(RoadPresets.Avenue, L, L);
            LaneNetwork net = LaneNetworkBuilder.Build(input);
            Assert.That(At(net, 1).Control, Is.Not.EqualTo(RoadControl.Signal));
            Assert.That(At(net, 1).InLine, Is.True);
            foreach (int t in Turns(net, At(net, 1))) Assert.That(RightOfMiddle(net, input, net.Turns[t].To), Is.LessThan(0f));
        }

        [Test]
        public void ACrossroadsWithOneRoadOfTheOtherSideHasLightsAndEveryTurnEndsOnTheRightLane([Values(RoadPresets.LocalStreet, RoadPresets.Avenue)] string preset)
        {
            NetworkInput input = Crossroads(preset, L, R, R, R); // the road east keeps left
            LaneNetwork net = LaneNetworkBuilder.Build(input);
            NetJunction j = At(net, 0);
            Assert.That(j.Control, Is.EqualTo(RoadControl.Signal));
            var reached = new HashSet<(int, int)>();
            foreach (int t in Turns(net, j))
            {
                NetTurn turn = net.Turns[t];
                reached.Add((net.Lanes[turn.From].Segment, net.Lanes[turn.To].Segment));
                foreach (int lane in new[] { turn.From, turn.To })
                {
                    if (net.Lanes[lane].Pocket) continue; // over the median, in the middle of the road
                    Assert.That(math.sign(RightOfMiddle(net, input, lane)), Is.EqualTo(net.Lanes[lane].Segment == 0 ? -1f : 1f));
                }
            }

            for (int from = 0; from < 4; from++)
            {
                for (int to = 0; to < 4; to++)
                {
                    if (from != to) Assert.That(reached, Does.Contain((from, to)), "every road is reached from every other");
                }
            }
        }

        [Test]
        public void TheKerbSideTurnOnRedGoesByTheRoadTheDriverComesFrom()
        {
            LaneNetwork net = LaneNetworkBuilder.Build(Crossroads(RoadPresets.LocalStreet, L, R, R, L)); // east and south keep left
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(net, turnOnRed: TurnOnRedRule.NearSideAfterStop).Network;
            Assert.That(traffic.NearSideTurn, Is.EqualTo(TurnKind.Right), "the map's");
            Intersection node = traffic.Intersections[0];
            int left = 0, right = 0;
            foreach (int id in node.Turns)
            {
                Turn turn = traffic.Turns[id];
                if (turn.IsWalking) continue;
                bool otherSide = traffic.Lanes[turn.FromLane].OtherSide;
                Assert.That(traffic.NearSideOf(turn.FromLane), Is.EqualTo(otherSide ? TurnKind.Left : TurnKind.Right));
                bool may = traffic.MayTurnOnRed(node, turn);
                Assert.That(may, Is.EqualTo(turn.Kind == traffic.NearSideOf(turn.FromLane) && traffic.Lanes[turn.ToLane].OtherSide == otherSide));
                if (may && otherSide) left++;
                if (may && !otherSide) right++;
            }

            Assert.That(left, Is.GreaterThan(0), "from the east left into the south");
            Assert.That(right, Is.GreaterThan(0), "from the north right into the west");
        }

        [Test]
        public void TheCacheKnowsARoadsSide()
        {
            NetworkInput input = Crossroads(RoadPresets.LocalStreet, R, R, R, R);
            var cache = new JunctionCache();
            LaneNetworkBuilder.Build(input, cache);
            input.Segments[0].Sides = All(L);
            input.Segments[0].Section = input.Segments[0].Section.Mirrored();
            foreach (NetworkInput.Segment s in input.Segments) s.StartTrim = s.EndTrim = 0f;
            input.ShapeJunctions();
            LaneNetwork kept = LaneNetworkBuilder.Build(input, cache), fresh = LaneNetworkBuilder.Build(input);
            Assert.That(kept.Turns, Is.EqualTo(fresh.Turns));
            Assert.That(kept.Junctions, Is.EqualTo(fresh.Junctions));
            Assert.That(kept.Stages, Is.EqualTo(fresh.Stages));
            Assert.That(At(kept, 0).Control, Is.EqualTo(RoadControl.Signal));

            // The side alone: a section that looks the same either way round is not taken for the other side's.
            input.Segments[0].Sides = null;
            Assert.That(LaneNetworkBuilder.Build(input, cache).Junctions, Is.EqualTo(LaneNetworkBuilder.Build(input).Junctions));
        }

        /// <summary>A roundabout with four streets of 90 m, all of one side, on the map that keeps right.</summary>
        static NetworkInput Ring(TrafficSide side, CrossSection ring, bool drawnAnticlockwise)
        {
            float radius = RoundaboutDesign.Spec(RoundaboutSize.SingleLane).CentreRadius;
            float3[] ways = { new float3(1, 0, 0), new float3(0, 0, 1), new float3(-1, 0, 0), new float3(0, 0, -1) };
            NetworkInput input = Nodes(ways.Select(w => w * radius).Concat(ways.Select(w => w * (radius + 90f))).ToArray());
            for (int i = 0; i < 4; i++)
            {
                NetworkInput.Segment arc = Road(input, i, (i + 1) % 4, RoadPresets.LocalStreet, side);
                arc.Section = ring;
                arc.Curve = RoundaboutDesign.Arc(float3.zero, radius, i * math.PI * 0.5f, (i + 1) * math.PI * 0.5f);
                if (drawnAnticlockwise) continue;
                (arc.Start, arc.End) = (arc.End, arc.Start);
                arc.Curve = arc.Curve.Reversed();
            }

            for (int i = 0; i < 4; i++) Road(input, i + 4, i, RoadPresets.LocalStreet, side);
            input.ShapeJunctions();
            return input;
        }

        static void AssertRunsRound(NetworkInput input, bool anticlockwise)
        {
            LaneNetwork net = LaneNetworkBuilder.Build(input);
            foreach (NetLane lane in net.Lanes.Where(l => l.Segment < 4 && l.Type == LaneType.Driving))
            {
                float3 a = lane.Curve.Position(0f), b = lane.Curve.Position(1f);
                Assert.That(a.x * b.z - a.z * b.x > 0f, Is.EqualTo(anticlockwise));
            }

            for (int node = 0; node < 4; node++)
            {
                NetJunction j = At(net, node);
                Assert.That(j.Control, Is.EqualTo(RoadControl.Roundabout).Or.EqualTo(RoadControl.Priority), "no lights at a ring's node");
                List<NetTurn> turns = Turns(net, j).Select(t => net.Turns[t]).ToList();
                Assert.That(turns.Any(t => net.Lanes[t.From].Segment < 4 && net.Lanes[t.To].Segment < 4), Is.True, "round");
                Assert.That(turns.Any(t => net.Lanes[t.From].Segment >= 4 && net.Lanes[t.To].Segment < 4), Is.True, "in");
                Assert.That(turns.Any(t => net.Lanes[t.From].Segment < 4 && net.Lanes[t.To].Segment >= 4), Is.True, "out");
            }
        }

        [Test]
        public void ARoundaboutRunsTheWayOfItsSide()
        {
            foreach (TrafficSide side in new[] { R, L })
            {
                CrossSection ring = RoundaboutDesign.RingSection(RoundaboutSize.SingleLane, side, RoadClass.Local);
                Assert.That(RoundaboutDesign.RunsBack(ring), Is.False);
                AssertRunsRound(Ring(side, ring, RoundaboutDesign.Anticlockwise(side)), side == R);
            }
        }

        [Test]
        public void ARingTurnedRoundRunsTheOtherWayInPlace()
        {
            CrossSection ring = RoundaboutDesign.RingSection(RoundaboutSize.SingleLane, R, RoadClass.Local), turned = RoundaboutDesign.TurnedRound(ring);
            Assert.That(RoundaboutDesign.RunsBack(turned), Is.True);
            Assert.That(RoundaboutDesign.IsRing(turned), Is.True);
            Assert.That(RoundaboutDesign.RunsBack(RoundaboutDesign.TurnedRound(turned)), Is.False);
            for (int i = 0; i < ring.Lanes.Count; i++)
            {
                Assert.That(turned.Lanes[i].Type, Is.EqualTo(ring.Lanes[i].Type), "each strip stays where it is: the island inside, the kerb outside");
                Assert.That(turned.Lanes[i].Width, Is.EqualTo(ring.Lanes[i].Width));
            }

            AssertRunsRound(Ring(L, turned, drawnAnticlockwise: true), anticlockwise: false);
        }

        [Test]
        public void AShortRoadGivesWhatItCanOfTheRoomAndTheOtherTheRest()
        {
            NetworkInput even = Through(RoadPresets.Avenue, R, L), uneven = Nodes(new float3(-200, 0, 0), float3.zero, new float3(24, 0, 0));
            Road(uneven, 0, 1, RoadPresets.Avenue, R);
            Road(uneven, 1, 2, RoadPresets.Avenue, L);
            uneven.ShapeJunctions();
            Assert.That(even.Segments[0].EndTrim, Is.EqualTo(even.Segments[1].StartTrim).Within(0.01f));
            Assert.That(even.Segments[0].EndTrim + even.Segments[1].StartTrim,
                Is.EqualTo(RailSwitches.CrossoverLength(SideChanges.StepOver(even.Segments[0].Section.Reversed(), even.Segments[1].Section), IntersectionGeometry.SideChangeRadius)).Within(0.1f));
            Assert.That(uneven.Segments[1].StartTrim, Is.LessThan(even.Segments[1].StartTrim));
            Assert.That(uneven.Segments[0].EndTrim, Is.GreaterThan(even.Segments[0].EndTrim));
        }

        [Test]
        public void AdviceTurnsByTheRoadTheDriverComesFrom()
        {
            var input = new JunctionAdviceInput { Side = R };
            for (int i = 0; i < 4; i++) input.Approaches.Add(new JunctionAdviceInput.Approach { Angle = i * Math.PI / 2, Side = i == 0 ? L : (TrafficSide?)null });
            // From the east (keeping left) the road south is on the left hand: beside its drivers' kerb.
            Assert.That(JunctionAdvice.Turning(input, 0, 3), Is.EqualTo(JunctionAdvice.Way.Near));
            Assert.That(JunctionAdvice.Turning(input, 0, 1), Is.EqualTo(JunctionAdvice.Way.Across));
            Assert.That(JunctionAdvice.Turning(input, 2, 1), Is.EqualTo(JunctionAdvice.Way.Across), "from the west, keeping right, north is across");
            Assert.That(JunctionAdvice.Turning(input, 2, 3), Is.EqualTo(JunctionAdvice.Way.Near));
        }
    }
}
