using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// Vehicles on the painted lanes of the junction fixtures (#1250, <see cref="PaintedLanes"/>). The painted lane is measured
    /// as the mesh lays it: the two edges of the strip at each place of the piece, moved by <see cref="MotorwayRibbons.Ribbon.Lay"/>.
    /// </summary>
    [TestFixture]
    public class PaintedLaneFixtureTests
    {
        sealed class Laid
        {
            public ImportedJunction Junction;
            public MotorwayRibbons Ribbons;
            public PaintedLanes Painted;
            public int[] RoadLane;

            public bool StripOf(int lane, out PaintedLanes.Strip strip)
            {
                strip = default;
                if (RoadLane[lane] < 0) return false;
                NetLane l = Junction.Lanes.Lanes[RoadLane[lane]];
                if (PieceOf[l.Segment] < 0 || l.Pocket) return false;
                NetworkInput.Segment s = Junction.Input.Segments[l.Segment];
                float length = s.Curve.Length(), t0 = math.saturate(s.StartTrim / length), t1 = math.max(t0, math.saturate(1f - s.EndTrim / length));
                bool back = l.Direction == LaneDirection.Backward;
                strip = new PaintedLanes.Strip { Ribbons = Ribbons, Piece = PieceOf[l.Segment], Index = l.Index, From = back ? t1 : t0, To = back ? t0 : t1 };
                return true;
            }

            public int[] PieceOf;

            /// <summary>The middle of a lane's strip as the road's mesh has it, and how wide it is painted there.</summary>
            public float2 Middle(in PaintedLanes.Strip strip, float t, out float width)
            {
                MotorwayRibbons.Piece p = Ribbons.Pieces[strip.Piece];
                MotorwayRibbons.Ribbon r = Ribbons.Ribbons[strip.Piece];
                float2 e = p.Section.LaneEdges(strip.Index);
                float s = t * p.Length;
                if (r != null && r.StartTaper != null) e = s < r.StartTaperLength + (r.StartTaper.From != null ? 0.01f : 0f) ? r.StartTaper.At(strip.Index, e, s, r.StartTaperLength) : e;
                if (r != null && r.EndTaper != null) e = p.Length - s < r.EndTaperLength + (r.EndTaper.From != null ? 0.01f : 0f) ? r.EndTaper.At(strip.Index, e, p.Length - s, r.EndTaperLength) : e;
                float3 at = p.Curve.Position(t), right = p.Curve.Right(t);
                float2 a = (at + right * e.x).xz, b = (at + right * e.y).xz;
                if (r != null)
                {
                    a = r.Lay(a);
                    b = r.Lay(b);
                }

                width = e.y - e.x;
                return (a + b) * 0.5f;
            }

            /// <summary>The place on the strip's middle nearest to <paramref name="at"/>, looked for within 4 m of <paramref name="t"/> along it.</summary>
            public float2 Nearest(in PaintedLanes.Strip strip, float2 at, float t, out float width)
            {
                float2 best = default;
                float bestD = float.MaxValue, each = 0.25f / Ribbons.Pieces[strip.Piece].Length;
                width = 0f;
                for (int i = -16; i <= 16; i++)
                {
                    float2 p = Middle(strip, math.saturate(t + i * each), out float w);
                    if (math.distancesq(p, at) >= bestD) continue;
                    bestD = math.distancesq(p, at);
                    best = p;
                    width = w;
                }

                return best;
            }
        }

        static IEnumerable<Laid> All()
        {
            foreach (string name in ImportedJunction.Names())
            {
                ImportedJunction j = ImportedJunction.Of(name);
                var laid = new Laid { Junction = j, Ribbons = MotorwayRibbonFixtureTests.Lay(j, out int[] pieceOf), PieceOf = pieceOf, RoadLane = new int[j.Traffic.Lanes.Count] };
                Array.Fill(laid.RoadLane, -1);
                for (int i = 0; i < j.TrafficLaneOf.Length; i++)
                {
                    if (j.TrafficLaneOf[i] >= 0) laid.RoadLane[j.TrafficLaneOf[i]] = i;
                }

                laid.Painted = new PaintedLanes(j.Traffic, laid.StripOf);
                yield return laid;
            }
        }

        /// <summary>Lanes are measured this often, metres.</summary>
        const float Every = 3f;

        static bool Vehicles(Lane lane) => lane.Kind == LaneKind.Driving || lane.Kind == LaneKind.Bus;

        static void Pose(Laid laid, int traversable, float d, int cameBy, out float2 at, out float2 heading)
        {
            if (!laid.Painted.PoseAt(traversable, d, cameBy, out float3 p, out float3 dir))
            {
                p = laid.Junction.Traffic.PathOf(traversable).PointAt(d);
                dir = laid.Junction.Traffic.PathOf(traversable).DirectionAt(d);
            }

            at = p.xz;
            heading = math.normalizesafe(dir.xz);
        }

        [Test]
        public void VehiclesKeepToThePaintedLanes()
        {
            float worst = 0f, builtWorst = 0f;
            int places = 0, off = 0, builtOff = 0, narrow = 0;
            var wrong = new List<string>();
            foreach (Laid laid in All())
            {
                foreach (Lane lane in laid.Junction.Traffic.Lanes)
                {
                    if (!Vehicles(lane) || !laid.StripOf(lane.Id, out PaintedLanes.Strip strip)) continue;
                    int steps = math.max(1, (int)math.ceil(lane.Length / Every));
                    for (int i = 0; i <= steps; i++)
                    {
                        float d = lane.Length * i / steps;
                        float2 heading = default;
                        Pose(laid, lane.Id, d, -1, out float2 at, out heading);
                        // The nearest place of the painted middle: along the lane a vehicle is as far as it ever was.
                        float2 middle = laid.Nearest(strip, at, math.lerp(strip.From, strip.To, d / lane.Length), out float width);
                        if (width < PaintedLanes.Drivable)
                        {
                            narrow++;
                            continue;
                        }

                        places++;
                        float from = math.distance(at, middle), built = math.distance(lane.Path.PointAt(d).xz, laid.Nearest(strip, lane.Path.PointAt(d).xz, math.lerp(strip.From, strip.To, d / lane.Length), out _));
                        worst = math.max(worst, from);
                        builtWorst = math.max(builtWorst, built);
                        if (built > 0.5f) builtOff++;
                        if (from <= 0.5f) continue;
                        off++;
                        if (wrong.Count < 20) wrong.Add($"{laid.Junction.Name} lane {lane.Id} at {at.x:0},{at.y:0}: {from:0.00} m from its lane");
                    }
                }
            }

            TestContext.WriteLine($"{places} places: {worst:0.00} m at most from the painted lane, {off} over 0.5 m; as built {builtWorst:0.00} m, {builtOff} over; {narrow} where the lane is too narrow to drive in");
            Assert.That(wrong, Is.Empty);
            Assert.That(places, Is.GreaterThan(10000));
        }

        [Test]
        public void VehiclesRunOnThroughEveryNodeWithoutASidestep()
        {
            float jump = 0f, aside = 0f, apart = 0f, across = 0f;
            int turns = 0, joins = 0;
            var wrong = new List<string>();
            var sizes = new int[8];
            foreach (Laid laid in All())
            {
                TrafficNetwork net = laid.Junction.Traffic;
                foreach (Turn turn in net.Turns)
                {
                    if (!Vehicles(net.Lanes[turn.FromLane]) || !Vehicles(net.Lanes[turn.ToLane])) continue;
                    int through = net.TurnTraversable(turn.Id);
                    if (!laid.Painted.Moves(through)) continue;
                    // A turn back the way it came (from one carriageway to the other where a dual carriageway starts, Kent) crosses the road by design.
                    if (math.dot(net.PathOf(turn.FromLane).DirectionAt(net.LengthOf(turn.FromLane)).xz, net.PathOf(turn.ToLane).DirectionAt(0f).xz) < -0.5f) continue;
                    turns++;
                    bool open = laid.StripOf(turn.FromLane, out PaintedLanes.Strip from) && laid.StripOf(turn.ToLane, out _) &&
                                laid.Ribbons.Open[from.To > from.From ? laid.Ribbons.Pieces[from.Piece].End : laid.Ribbons.Pieces[from.Piece].Start];
                    float2 last = default, lastHeading = default;
                    bool any = false;
                    foreach ((int on, int by) in new[] { (turn.FromLane, -1), (through, -1), (turn.ToLane, through) })
                    {
                        float length = net.LengthOf(on);
                        int steps = math.max(1, (int)math.ceil(length));
                        for (int i = 0; i <= steps; i++)
                        {
                            Pose(laid, on, length * i / steps, by, out float2 at, out float2 heading);
                            if (any && i == 0)
                            {
                                // From a lane onto a turn and back onto a lane nothing jumps.
                                float gap = math.distance(at, last);
                                jump = math.max(jump, gap);
                                if (gap > 0.1f) wrong.Add($"{laid.Junction.Name} turn {turn.Id} at {at.x:0},{at.y:0}: jumps {gap:0.00} m");
                            }
                            else if (any && open && math.distance(at, last) > 0.2f)
                            {
                                // Nor within one: a metre on as built is at most a metre across the road, on the steepest way over to a far lane too.
                                float2 built = math.normalizesafe(net.PathOf(on).DirectionAt(length * i / steps).xz), moved = at - last;
                                float over = math.abs(moved.x * built.y - moved.y * built.x);
                                across = math.max(across, over);
                                if (over > 1.1f) wrong.Add($"{laid.Junction.Name} turn {turn.Id} on {(on == through ? "the turn" : "a lane")} at {at.x:0},{at.y:0}: {over:0.00} m across in one");
                                float2 step = math.normalizesafe(at - last);
                                float turned = math.abs(step.x * lastHeading.y - step.y * lastHeading.x);
                                aside = math.max(aside, turned);
                                if (turned > 0.3f) wrong.Add($"{laid.Junction.Name} turn {turn.Id} ({turn.Kind}) on {(on == through ? "the turn" : "a lane")} at {at.x:0},{at.y:0}: sidesteps {turned:0.00}");
                            }

                            last = at;
                            lastHeading = heading;
                            any = true;
                        }
                    }

                    if (laid.StripOf(turn.ToLane, out PaintedLanes.Strip to))
                    {
                        Pose(laid, turn.ToLane, 0f, through, out float2 a, out _);
                        Pose(laid, turn.ToLane, 0f, -1, out float2 b, out _);
                        float d = math.distance(a, b);
                        apart = math.max(apart, d);
                        sizes[math.min(7, (int)(d * 2f))]++;
                        if (d > 0.5f) joins++;
                        // A lane that was built to run straight on into this one is painted so too (#1250): no car shifts over at a joint.
                        if (d > 0.1f && open && RunsOn(laid, turn)) wrong.Add($"{laid.Junction.Name} turn {turn.Id} at {a.x:0},{a.y:0}: runs straight on, but comes {d:0.00} m beside its lane");
                    }
                }
            }

            TestContext.WriteLine($"{turns} turns: jumps {jump:0.00} m, turns aside {aside:0.00} at most; {joins} come onto a lane over 0.5 m off its middle, {apart:0.00} m at most, {across:0.00} m across in one metre; by half metres {string.Join(" ", sizes)}");
            Assert.That(wrong, Is.Empty, string.Join("\n", wrong.GetRange(0, math.min(40, wrong.Count))));
        }

        /// <summary>Whether a turn at a joint of two roads goes from a lane's end to the start of one built in line with it.</summary>
        static bool RunsOn(Laid laid, Turn turn)
        {
            if (!laid.StripOf(turn.FromLane, out PaintedLanes.Strip from)) return false;
            MotorwayRibbons.Piece p = laid.Ribbons.Pieces[from.Piece];
            int node = from.To > from.From ? p.End : p.Start;
            if (laid.Ribbons.Forks[node] != null || AcrossAKnot(laid, turn, node)) return false;
            TrafficNetwork net = laid.Junction.Traffic;
            float2 along = math.normalizesafe(net.PathOf(turn.ToLane).DirectionAt(0f).xz), over = turn.Path.End.xz - turn.Path.Start.xz;
            return math.abs(along.x * over.y - along.y * over.x) < 0.5f;
        }

        /// <summary>
        /// Whether a turn through a knot (two one-way roads in, two out, laid with no plate, docs/ROADS.md)
        /// goes from one road in to the road out on the other side: the lane it comes from ends off every lane of that road.
        /// Each road in leads into both roads out, and they are painted side by side in pairs, so such a turn moves over by
        /// the pairs' gap as it would through a fork. Its built line running straight is chance: every road was built centred
        /// on the node.
        /// </summary>
        static bool AcrossAKnot(Laid laid, Turn turn, int node)
        {
            var arms = new List<(int piece, bool atStart)>();
            for (int i = 0; i < laid.Ribbons.Pieces.Count; i++)
            {
                if (laid.Ribbons.Pieces[i].Start == node) arms.Add((i, true));
                if (laid.Ribbons.Pieces[i].End == node) arms.Add((i, false));
            }

            if (!MotorwayRibbonFixtureTests.IsKnot(laid.Ribbons, arms) || !laid.StripOf(turn.FromLane, out PaintedLanes.Strip from) || !laid.StripOf(turn.ToLane, out PaintedLanes.Strip to)) return false;
            float2 end = laid.Middle(from, from.To, out _);
            MotorwayRibbons.Piece onto = laid.Ribbons.Pieces[to.Piece];
            for (int k = 0; k < onto.Section.Lanes.Count; k++)
            {
                if (!LaneTaper.Moving(onto.Section.Lanes[k].Type)) continue;
                PaintedLanes.Strip lane = to;
                lane.Index = k;
                float2 middle = laid.Middle(lane, to.From, out float width);
                if (math.distance(end, middle) <= width * 0.5f + 0.3f) return false;
            }

            return true;
        }

        [Test]
        public void AnEditedJunctionLiesAsIfLaidAfresh()
        {
            int edits = 0, laid = 0, whole = 0;
            float furthest = 0f;
            var watch = new System.Diagnostics.Stopwatch();
            foreach (string name in ImportedJunction.Names())
            {
                ImportedJunction j = ImportedJunction.Of(name);
                var roads = new MotorwayRibbonLayoutTests.Roads();
                for (int n = 0; n < j.Input.Nodes.Count; n++) roads.Nodes[n] = j.Input.Nodes[n].Position;
                for (int i = 0; i < j.Input.Segments.Count; i++)
                {
                    NetworkInput.Segment s = j.Input.Segments[i];
                    if (!MotorwayRibbons.IsLaid(s.Section))
                    {
                        roads.OtherEnds.Add(s.Start);
                        roads.OtherEnds.Add(s.End);
                        continue;
                    }

                    roads.All[i] = new MotorwayRibbonLayoutTests.Roads.Road
                    {
                        Start = s.Start, End = s.End, Curve = s.Curve, Section = s.Section, StartTrim = s.StartTrim, EndTrim = s.EndTrim,
                        OffGround = s.Tunnel || j.SegmentPiece[i].StartLevel != 0 || j.SegmentPiece[i].EndLevel != 0,
                    };
                }

                var layout = new MotorwayRibbonLayout();
                roads.Feed(layout);
                var ids = new List<long>(roads.All.Keys);
                for (int e = 7; e < ids.Count; e += 29)
                {
                    MotorwayRibbonLayoutTests.Roads.Road road = roads.All[ids[e]];
                    if (e % 2 == 0) roads.All.Remove(ids[e]);
                    else
                    {
                        road.Curve = new Bezier3(road.Curve.A, road.Curve.B + new float3(1f, 0f, 0.5f), road.Curve.C + new float3(1f, 0f, 0.5f), road.Curve.D);
                        roads.Change(ids[e]);
                    }

                    watch.Start();
                    roads.Feed(layout);
                    watch.Stop();
                    edits++;
                    laid += layout.LaidLast;
                    whole += roads.All.Count;
                    List<string> wrong = roads.Differences(layout, out float apart);
                    furthest = math.max(furthest, apart);
                    Assert.That(wrong, Is.Empty, $"{name}, edit at road {ids[e]}");
                }
            }

            TestContext.WriteLine($"{edits} edits, {laid} of {whole} roads laid again, {watch.ElapsedMilliseconds / (float)math.max(1, edits):0.0} ms each, {furthest * 1000f:0.000} mm apart at most");
            Assert.That(laid, Is.LessThan(whole));
        }
    }
}
