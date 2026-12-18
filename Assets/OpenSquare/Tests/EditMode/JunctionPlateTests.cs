using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A junction's surface stays within the roads that meet there (#1200),
    /// without Unity: forks at sharp angles, a ramp that curves away, two
    /// pieces of a road in line, a wide road meeting a narrow ramp. The bounds
    /// measured, sampled every 0.25 m: no point of the fan's outline further
    /// from the node than <see cref="JunctionPlate.Reach"/> and the widest
    /// road's half-width; the surface's area outside every arm's own footprint
    /// (its centre line from the node to its end, as wide as the road) and
    /// outside that reach; and, at a fork, its area in the gore between the
    /// two roads, outside both, at any distance.
    /// </summary>
    public class JunctionPlateTests
    {
        const float Step = 0.25f;

        /// <summary>The most area the surface may cover outside its arms, m²: the corners' kerb lines cut across the inside of a corner a little.</summary>
        const float Slack = 1f;

        static Vector2 Dir(float degrees)
        {
            double r = degrees * Math.PI / 180.0;
            return new Vector2((float)Math.Cos(r), (float)Math.Sin(r));
        }

        /// <summary>A straight arm from the node, cut back by <paramref name="trim"/>, its carriageway and its whole width each side of the centre line.</summary>
        static JunctionPlate.Arm Straight(float degrees, float trim, float carriageway, float outer)
        {
            Vector2 d = Dir(degrees);
            return new JunctionPlate.Arm
            {
                Path = new[] { Vector2.Zero, d * trim },
                Direction = d,
                Carriageway = new Vector2(-carriageway, carriageway),
                Outer = new Vector2(-outer, outer),
            };
        }

        /// <summary>An arm leaving at <paramref name="degrees"/> and turning on a circle of <paramref name="radius"/> (positive to the left), cut back by <paramref name="trim"/> along it.</summary>
        static JunctionPlate.Arm Curved(float degrees, float radius, float trim, float carriageway, float outer)
        {
            var path = new List<Vector2>();
            int steps = Math.Max(2, (int)Math.Ceiling(trim / 2f));
            double start = degrees * Math.PI / 180.0;
            for (int k = 0; k <= steps; k++)
            {
                double s = trim * k / steps, turn = s / radius;
                // On a circle through the node, tangent to the arm's direction there.
                double x = radius * Math.Sin(turn), y = radius * (1.0 - Math.Cos(turn));
                path.Add(new Vector2((float)(x * Math.Cos(start) - y * Math.Sin(start)), (float)(x * Math.Sin(start) + y * Math.Cos(start))));
            }

            return new JunctionPlate.Arm
            {
                Path = path,
                Direction = Dir(degrees),
                Carriageway = new Vector2(-carriageway, carriageway),
                Outer = new Vector2(-outer, outer),
            };
        }

        /// <summary>Where the inner edges of two straight arms <paramref name="angle"/> degrees apart cross, plus the junction's margin: how far IntersectionGeometry cuts both back.</summary>
        static float ForkTrim(float innerA, float innerB, float angle) =>
            RoadForks.InnerCrossing(innerA, innerB, angle * (float)Math.PI / 180f) + 0.5f;

        static JunctionPlate.Shape Build(params JunctionPlate.Arm[] arms)
        {
            var sorted = new List<JunctionPlate.Arm>(arms);
            sorted.Sort((a, b) => Math.Atan2(a.Direction.Y, a.Direction.X).CompareTo(Math.Atan2(b.Direction.Y, b.Direction.X)));
            var shape = new JunctionPlate.Shape();
            JunctionPlate.Build(Vector2.Zero, sorted, shape);
            return shape;
        }

        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
            bool negative = d1 < 0f || d2 < 0f || d3 < 0f, positive = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(negative && positive);
        }

        static float DistanceToPath(Vector2 p, IReadOnlyList<Vector2> path)
        {
            float best = float.MaxValue;
            for (int i = 1; i < path.Count; i++)
            {
                Vector2 a = path[i - 1], ab = path[i] - a;
                float t = ab.LengthSquared() > 0f ? Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
                best = Math.Min(best, Vector2.Distance(p, a + ab * t));
            }

            return best;
        }

        /// <summary>The surface's area, and its area outside its arms' footprints and the junction's reach, m².</summary>
        static (float total, float outside) Measure(JunctionPlate.Shape shape, params JunctionPlate.Arm[] arms) => Measure(shape, null, arms);

        /// <summary>
        /// As <see cref="Measure(JunctionPlate.Shape, JunctionPlate.Arm[])"/>; with
        /// <paramref name="gore"/> (the directions of a fork's two roads), the area
        /// outside both roads between them instead, however far from the node.
        /// </summary>
        static (float total, float outside) Measure(JunctionPlate.Shape shape, (Vector2 from, Vector2 to)? gore, params JunctionPlate.Arm[] arms)
        {
            var triangles = new List<Vector2>();
            shape.Triangles(Vector2.Zero, triangles);
            float widest = 0f;
            foreach (JunctionPlate.Arm arm in arms) widest = Math.Max(widest, Math.Max(-arm.Outer.X, arm.Outer.Y));
            Vector2 min = new Vector2(float.MaxValue), max = new Vector2(float.MinValue);
            foreach (Vector2 p in triangles)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }

            int inside = 0, outside = 0;
            for (float x = min.X; x <= max.X; x += Step)
            {
                for (float y = min.Y; y <= max.Y; y += Step)
                {
                    var p = new Vector2(x, y);
                    bool covered = false;
                    for (int t = 0; t + 2 < triangles.Count && !covered; t += 3)
                    {
                        covered = InTriangle(p, triangles[t], triangles[t + 1], triangles[t + 2]);
                    }

                    if (!covered) continue;
                    inside++;
                    if (Math.Abs(p.X) <= widest && Math.Abs(p.Y) <= widest) continue;
                    if (gore == null && p.Length() <= JunctionPlate.Reach(widest) + widest) continue;
                    if (gore != null && !(Cross(gore.Value.from, p) > 0f && Cross(p, gore.Value.to) > 0f)) continue;
                    bool onArm = false;
                    foreach (JunctionPlate.Arm arm in arms)
                    {
                        onArm |= DistanceToPath(p, arm.Path) <= Math.Max(-arm.Outer.X, arm.Outer.Y);
                    }

                    if (!onArm) outside++;
                }
            }

            return (inside * Step * Step, outside * Step * Step);
        }

        // A one-lane trunk road and a one-lane ramp: carriageway and whole width each side of the centre line.
        const float TrunkKerb = 4.75f, TrunkOuter = 5.5f, RampKerb = 3f, RampOuter = 3.8f;

        [TestCase(5f)]
        [TestCase(10f)]
        [TestCase(20f)]
        public void AForkStaysWithinItsArms(float degrees)
        {
            // The trunk road runs on east, a ramp leaves it at a sharp angle; both are cut back to where their inner edges part.
            float trim = ForkTrim(TrunkOuter, RampOuter, degrees);
            JunctionPlate.Arm on = Straight(0f, trim, TrunkKerb, TrunkOuter);
            JunctionPlate.Arm ramp = Straight(degrees, trim, RampKerb, RampOuter);
            JunctionPlate.Arm back = Straight(180f, TrunkOuter, TrunkKerb, TrunkOuter);
            JunctionPlate.Shape shape = Build(on, ramp, back);

            (float total, float outside) = Measure(shape, on, ramp, back);
            Assert.That(outside, Is.LessThanOrEqualTo(Slack), $"at {degrees} degrees the surface covers {outside:0.0} m² of {total:0} m² outside its arms and reach");
            (float _, float inGore) = Measure(shape, (Dir(0f), Dir(degrees)), on, ramp, back);
            Assert.That(inGore, Is.LessThanOrEqualTo(Slack), $"at {degrees} degrees the surface covers {inGore:0.0} m² of the gore between the roads");

            float reach = JunctionPlate.Reach(TrunkOuter);
            foreach (Vector2 p in shape.Outline)
            {
                Assert.That(p.Length(), Is.LessThanOrEqualTo(reach + TrunkOuter + 0.01f), "the fan stops within its reach of the node");
            }

            if (trim > reach)
            {
                Assert.That(shape.StripRight.Count, Is.GreaterThan(0), "beyond the fan the arms run on as strips of their own carriageway");
            }
        }

        [Test]
        public void ARampThatCurvesAwayIsFollowedNotCutAcross()
        {
            // A ramp leaving at 10 degrees and turning away on a 60 m curve, cut back 80 m along it: a straight fan to its end would lie across the grass inside the curve.
            JunctionPlate.Arm on = Straight(0f, 80f, TrunkKerb, TrunkOuter);
            JunctionPlate.Arm ramp = Curved(10f, 60f, 80f, RampKerb, RampOuter);
            JunctionPlate.Arm back = Straight(180f, TrunkOuter, TrunkKerb, TrunkOuter);
            JunctionPlate.Shape shape = Build(on, ramp, back);

            (float total, float outside) = Measure(shape, on, ramp, back);
            Assert.That(outside, Is.LessThanOrEqualTo(Slack), $"the surface covers {outside:0.0} m² of {total:0} m² outside its arms and reach");
            (float _, float inGore) = Measure(shape, (Dir(0f), Dir(10f)), on, ramp, back);
            Assert.That(inGore, Is.LessThanOrEqualTo(Slack), $"the surface covers {inGore:0.0} m² of the grass between the roads");
            foreach (Vector2 p in shape.Outline)
            {
                Assert.That(p.Length(), Is.LessThanOrEqualTo(JunctionPlate.Reach(TrunkOuter) + TrunkOuter + 0.01f), "the fan stops within its reach of the node");
            }
        }

        [Test]
        public void TwoPiecesOfARoadInLineNeedNoSurface()
        {
            // A two-lane piece meets a one-lane piece straight on, neither cut back: the surface between them is no more than a sliver.
            JunctionPlate.Arm wide = Straight(0f, 0f, TrunkKerb, TrunkOuter);
            JunctionPlate.Arm narrow = Straight(180f, 0f, RampKerb, RampOuter);
            JunctionPlate.Shape shape = Build(wide, narrow);

            (float total, float outside) = Measure(shape, wide, narrow);
            Assert.That(total, Is.LessThanOrEqualTo(1f), "no slab between two pieces of a road in line");
            Assert.That(outside, Is.EqualTo(0f));
            Assert.That(shape.StripRight.Count, Is.EqualTo(0));
        }

        [Test]
        public void TwoUnlikePiecesCutBackFarStayOnTheirRoad()
        {
            // Two unlike pieces at a slight bend, cut back far where their edges cross: the surface follows each, no wider than the road.
            JunctionPlate.Arm wide = Curved(0f, 400f, 115f, TrunkKerb, TrunkOuter);
            JunctionPlate.Arm narrow = Curved(177f, -400f, 22f, RampKerb, RampOuter);
            JunctionPlate.Shape shape = Build(wide, narrow);

            (float total, float outside) = Measure(shape, wide, narrow);
            Assert.That(outside, Is.LessThanOrEqualTo(Slack), $"the surface covers {outside:0.0} m² of {total:0} m² outside its arms");
            foreach (Vector2 p in shape.Outline)
            {
                Assert.That(p.Length(), Is.LessThanOrEqualTo(JunctionPlate.Reach(TrunkOuter) + TrunkOuter + 0.01f));
            }
        }

        [Test]
        public void AWideRoadMeetingANarrowRampStaysWithinThem()
        {
            // A four-lane motorway (carriageway 8 m, 9.5 m wide each side) runs on; a one-lane ramp leaves it at 15 degrees.
            const float kerb = 8f, outer = 9.5f;
            float trim = ForkTrim(outer, RampOuter, 15f);
            JunctionPlate.Arm on = Straight(0f, trim, kerb, outer);
            JunctionPlate.Arm ramp = Straight(15f, trim, RampKerb, RampOuter);
            JunctionPlate.Arm back = Straight(180f, outer, kerb, outer);
            JunctionPlate.Shape shape = Build(on, ramp, back);

            (float total, float outside) = Measure(shape, on, ramp, back);
            Assert.That(outside, Is.LessThanOrEqualTo(Slack), $"the surface covers {outside:0.0} m² of {total:0} m² outside its arms and reach");
            (float _, float inGore) = Measure(shape, (Dir(0f), Dir(15f)), on, ramp, back);
            Assert.That(inGore, Is.LessThanOrEqualTo(Slack), $"the surface covers {inGore:0.0} m² of the gore between the roads");
        }

        [Test]
        public void ArmsStillOverlappingAtTheirEndsHaveNoKerbBetween()
        {
            // Two roads 10 degrees apart, cut back only 20 m (a short piece): they still overlap there, so no kerb or pavement runs back across them.
            JunctionPlate.Arm a = Straight(0f, 20f, TrunkKerb, TrunkOuter + 2f);
            JunctionPlate.Arm b = Straight(10f, 20f, RampKerb, RampOuter + 2f);
            JunctionPlate.Arm back = Straight(180f, TrunkOuter, TrunkKerb, TrunkOuter + 2f);
            JunctionPlate.Shape shape = Build(a, b, back);

            // Sorted counter-clockwise: a, b, then back (180 degrees); the corner after a is the one between a and b.
            Assert.That(shape.CornerKerbed[0], Is.False, "the corner between the overlapping roads has no kerb");
            Assert.That(shape.CornerKerbed[1], Is.True);
            Assert.That(shape.CornerKerbed[2], Is.True);
            (float _, float outside) = Measure(shape, a, b, back);
            Assert.That(outside, Is.LessThanOrEqualTo(Slack));
        }

        [Test]
        public void ACrossroadsKeepsItsCornersAndNoStrips()
        {
            JunctionPlate.Arm[] arms =
            {
                Straight(0f, 6.5f, 3.5f, 6f), Straight(90f, 6.5f, 3.5f, 6f), Straight(180f, 6.5f, 3.5f, 6f), Straight(-90f, 6.5f, 3.5f, 6f),
            };
            JunctionPlate.Shape shape = Build(arms);

            for (int i = 0; i < shape.Arms; i++) Assert.That(shape.CornerKerbed[i], Is.True, "every corner keeps its kerb");
            Assert.That(shape.StripRight.Count, Is.EqualTo(0));
            Assert.That(shape.Outline.Count, Is.EqualTo(8), "each arm's carriageway, the kerbs straight across between");
            float area = 0f;
            for (int i = 0; i < shape.Outline.Count; i++) area += Cross(shape.Outline[i], shape.Outline[(i + 1) % shape.Outline.Count]) * 0.5f;
            Assert.That(area, Is.EqualTo(13f * 13f - 4f * 0.5f * 3f * 3f).Within(0.01f), "the square between the arms' ends, its corners cut by the kerbs");
        }

        // ---------- a carriageway splitting, and pieces of a road in line (#1200) ----------

        static RoadForks.Arm OneWay(float degrees, float outer, bool still = false) => new RoadForks.Arm
        {
            Direction = Dir(degrees), LeftHalf = outer, RightHalf = outer, Length = 400f, CanFork = !still, CanSplit = true, Fixed = still,
        };

        /// <summary>A piece of a split from the node to <paramref name="tip"/> along it, pushed as its mesh is.</summary>
        static JunctionPlate.Arm Pushed(float degrees, in RoadForks.Side side, float tip, float carriageway, float outer)
        {
            Vector2 d = Dir(degrees);
            var path = new List<Vector2>();
            int steps = Math.Max(2, (int)Math.Ceiling(tip));
            for (int k = 0; k <= steps; k++)
            {
                float along = tip * k / steps;
                path.Add(d * along + side.Push * RoadForks.Shift(side, along));
            }

            return new JunctionPlate.Arm { Path = path, Direction = d, Carriageway = new Vector2(-carriageway, carriageway), Outer = new Vector2(-outer, outer) };
        }

        /// <summary>The surface's area outside every arm's footprint (its drawn centre line, as wide as the road), however near the node, m².</summary>
        static float OutsideEverywhere(JunctionPlate.Shape shape, params JunctionPlate.Arm[] arms)
        {
            var triangles = new List<Vector2>();
            shape.Triangles(Vector2.Zero, triangles);
            float outside = 0f;
            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                Vector2 a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                Vector2 min = Vector2.Min(a, Vector2.Min(b, c)), max = Vector2.Max(a, Vector2.Max(b, c));
                for (float x = min.X; x <= max.X; x += Step)
                {
                    for (float y = min.Y; y <= max.Y; y += Step)
                    {
                        var p = new Vector2(x, y);
                        if (!InTriangle(p, a, b, c)) continue;
                        bool onArm = false;
                        foreach (JunctionPlate.Arm arm in arms) onArm |= DistanceToPath(p, arm.Path) <= arm.Outer.Y + 0.01f;
                        if (!onArm) outside += Step * Step;
                    }
                }
            }

            return outside;
        }

        /// <summary>How far the corner of arm <paramref name="a"/>'s end towards <paramref name="b"/> lies across b's carriageway edge, run on past b's end, metres (0 or less: clear of it).</summary>
        static float EndInto(JunctionPlate.Arm a, JunctionPlate.Arm b, bool bOnLeft)
        {
            Vector2 aEnd = JunctionPlate.At(a.Path, JunctionPlate.Length(a.Path), out Vector2 aAway);
            Vector2 bEnd = JunctionPlate.At(b.Path, JunctionPlate.Length(b.Path), out Vector2 bAway);
            Vector2 aRight = StripJoints.RightOf(aAway), bRight = StripJoints.RightOf(bAway);
            Vector2 corner = aEnd + aRight * (bOnLeft ? a.Carriageway.X : a.Carriageway.Y);
            float across = Vector2.Dot(corner - bEnd, bRight);
            // b on a's left: a lies on b's right, so its corner must be at or past b's right edge.
            return bOnLeft ? b.Carriageway.Y - across : across - b.Carriageway.X;
        }

        /// <summary>
        /// The area of the junction's surface laid more than once, m² (#1203):
        /// sampled every <see cref="Step"/> metres, points strictly inside two or
        /// more of its triangles (the fan's and the strips'), which would flicker
        /// against each other.
        /// </summary>
        static float Overlap(JunctionPlate.Shape shape)
        {
            var triangles = new List<Vector2>();
            shape.Triangles(Vector2.Zero, triangles);
            Vector2 min = new Vector2(float.MaxValue), max = new Vector2(float.MinValue);
            foreach (Vector2 p in triangles)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }

            float twice = 0f;
            for (float x = min.X + Step * 0.5f; x <= max.X; x += Step)
            {
                for (float y = min.Y + Step * 0.5f; y <= max.Y; y += Step)
                {
                    var p = new Vector2(x, y);
                    int covered = 0;
                    for (int t = 0; t + 2 < triangles.Count && covered < 2; t += 3)
                    {
                        covered += StrictlyIn(p, triangles[t], triangles[t + 1], triangles[t + 2]) ? 1 : 0;
                    }

                    if (covered >= 2) twice += Step * Step;
                }
            }

            return twice;
        }

        static bool StrictlyIn(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            const float margin = 1e-3f;
            float area = Cross(b - a, c - a);
            if (Math.Abs(area) < 1e-6f) return false;
            float sign = Math.Sign(area);
            return Cross(b - a, p - a) * sign > margin && Cross(c - b, p - b) * sign > margin && Cross(a - c, p - c) * sign > margin;
        }

        [TestCase(5f)]
        [TestCase(10f)]
        [TestCase(20f)]
        public void ACarriagewaySplittingInTwoStaysWithinItsPieces(float degrees)
        {
            // A one-lane ramp splits in two one-lane ramps (the Lisbon audit's junction 77): the pair fork round the stem's line.
            RoadForks.Side[] sides = RoadForks.Plan(new[] { OneWay(-degrees * 0.5f, RampOuter), OneWay(degrees * 0.5f, RampOuter), OneWay(180f, RampOuter) });
            Assert.That(sides[0].Split && sides[1].Split, Is.True, "three one-way carriageways in line are a split");
            Assert.That(sides[2].InFork, Is.False);
            float tipRight = RoadForks.Tip(sides[0], sides[1]), tipLeft = RoadForks.Tip(sides[1], sides[0]);
            Assert.That(tipRight, Is.GreaterThan(0f));

            JunctionPlate.Arm right = Pushed(-degrees * 0.5f, sides[0], tipRight, RampKerb, RampOuter);
            JunctionPlate.Arm left = Pushed(degrees * 0.5f, sides[1], tipLeft, RampKerb, RampOuter);
            JunctionPlate.Arm stem = Straight(180f, RampOuter, RampKerb, RampOuter);
            JunctionPlate.Shape shape = Build(right, left, stem);

            float outside = OutsideEverywhere(shape, right, left, stem);
            Assert.That(outside, Is.LessThanOrEqualTo(Slack), $"at {degrees} degrees the surface covers {outside:0.0} m² outside the three roads");
            Assert.That(EndInto(right, left, bOnLeft: true), Is.LessThanOrEqualTo(0.05f), "the right-hand piece's end is clear of the other");
            Assert.That(EndInto(left, right, bOnLeft: false), Is.LessThanOrEqualTo(0.05f), "the left-hand piece's end is clear of the other");

            // The two pieces' ends are not laid over each other: the surface where they still overlap is laid once.

            float laidTwice = Overlap(shape);
            Assert.That(laidTwice, Is.LessThanOrEqualTo(Slack), $"at {degrees} degrees {laidTwice:0.0} m² of the pieces' strips are laid over each other");
        }

        [TestCase(5f)]
        [TestCase(10f)]
        [TestCase(20f)]
        public void ACarriagewaySplitIsNoWiderThanItsStem(float degrees)
        {
            // Three lanes split into two and one (the Lisbon audit's junction 83, reversed): at the node the pair's outer edges are the stem's.
            const float stemOuter = 6.25f, twoOuter = 4.5f, oneOuter = 2.75f;
            RoadForks.Side[] sides = RoadForks.Plan(new[] { OneWay(-degrees * 0.5f, twoOuter), OneWay(degrees * 0.5f, oneOuter), OneWay(180f, stemOuter) });
            Assert.That(sides[0].Split && sides[1].Split, Is.True);
            float rightEdge = RoadForks.DrawnOffset(sides[0], 0f) + twoOuter * sides[0].Cos;
            float leftEdge = RoadForks.DrawnOffset(sides[1], 0f) + oneOuter * sides[1].Cos;
            Assert.That(rightEdge, Is.EqualTo(stemOuter).Within(0.3f), "the two-lane piece's outer edge runs on from the stem's");
            Assert.That(leftEdge, Is.LessThanOrEqualTo(stemOuter + 0.3f), "the one-lane piece sticks out no further than the stem");

            float tip = RoadForks.Tip(sides[0], sides[1]);
            Assert.That(RoadForks.Tip(sides[1], sides[0]), Is.EqualTo(tip), "both pieces are drawn from where the two have parted");
            JunctionPlate.Arm right = Pushed(-degrees * 0.5f, sides[0], tip, twoOuter - 1f, twoOuter);
            JunctionPlate.Arm left = Pushed(degrees * 0.5f, sides[1], tip, oneOuter - 1f, oneOuter);
            JunctionPlate.Arm stem = Straight(180f, stemOuter, stemOuter - 1f, stemOuter);
            JunctionPlate.Shape shape = Build(right, left, stem);
            float outside = OutsideEverywhere(shape, right, left, stem);
            Assert.That(outside, Is.LessThanOrEqualTo(Slack), $"at {degrees} degrees the surface covers {outside:0.0} m² outside the three roads");
            Assert.That(EndInto(right, left, bOnLeft: true), Is.LessThanOrEqualTo(0.05f));
            Assert.That(EndInto(left, right, bOnLeft: false), Is.LessThanOrEqualTo(0.05f));
        }

        [Test]
        public void ASplitOnAViaductKeepsItsLines()
        {
            // On a deck the pieces are not pushed: each keeps its own line, and is still drawn from where it has parted.
            RoadForks.Side[] sides = RoadForks.Plan(new[] { OneWay(-5f, RampOuter, still: true), OneWay(5f, RampOuter, still: true), OneWay(180f, RampOuter, still: true) });
            Assert.That(sides[0].Split && sides[1].Split, Is.True);
            for (float d = 0f; d < 200f; d += 1f) Assert.That(RoadForks.Shift(sides[0], d), Is.EqualTo(0f));
            Assert.That(RoadForks.Tip(sides[0], sides[1]), Is.EqualTo(RampOuter / (float)Math.Tan(5.0 * Math.PI / 180.0)).Within(0.5f));
        }

        [Test]
        public void TwoWayRoadsAtASharpAngleStillForkSideBySide()
        {
            // Not one-way: the maintainer's fork (#1125), pushed side by side, as before.
            RoadForks.Side[] sides = RoadForks.Plan(new[]
            {
                new RoadForks.Arm { Direction = Dir(-5f), LeftHalf = 6f, RightHalf = 6f, Length = 120f, CanFork = true },
                new RoadForks.Arm { Direction = Dir(5f), LeftHalf = 6f, RightHalf = 6f, Length = 120f, CanFork = true },
                new RoadForks.Arm { Direction = Dir(180f), LeftHalf = 6f, RightHalf = 6f, Length = 120f, CanFork = true },
            });
            Assert.That(sides[0].InFork && !sides[0].Split, Is.True);
        }

        [Test]
        public void TwoAndThreeLanesInLineTaperWithoutAStep()
        {
            // A two-lane piece of a motorway meets a three-lane piece straight on: the wider is drawn from a taper's length back,
            // and the surface narrows from its edges to the other's, touching both ends, with nothing outside the two.
            var twoKerb = new Vector2(-3.5f, 3.5f); var twoOuter = new Vector2(-4.5f, 4.5f);
            var threeKerb = new Vector2(-5.25f, 5.25f); var threeOuter = new Vector2(-6.25f, 6.25f);
            float taperThree = JunctionPlate.TaperLength(threeKerb, threeOuter, twoKerb, twoOuter);
            float taperTwo = JunctionPlate.TaperLength(twoKerb, twoOuter, threeKerb, threeOuter);
            Assert.That(taperTwo, Is.EqualTo(0f), "the narrower piece runs to the node");
            Assert.That(taperThree, Is.EqualTo(1.75f * JunctionPlate.TaperPerOffset).Within(0.01f));

            JunctionPlate.Arm three = Straight(0f, taperThree, threeKerb.Y, threeOuter.Y);
            JunctionPlate.Arm two = Straight(180f, taperTwo, twoKerb.Y, twoOuter.Y);
            JunctionPlate.Shape shape = Build(three, two);

            // No gap: each end's carriageway corners are corners of the surface.
            foreach (Vector2 corner in new[] { new Vector2(taperThree, 5.25f), new Vector2(taperThree, -5.25f), new Vector2(0f, 3.5f), new Vector2(0f, -3.5f) })
            {
                bool found = false;
                foreach (Vector2 p in shape.Outline) found |= Vector2.Distance(p, corner) < 0.01f;
                Assert.That(found, Is.True, $"the surface reaches {corner}");
            }

            // No step: a trapezoid from one end to the other, its sides no steeper than the taper.
            float area = 0f;
            for (int i = 0; i < shape.Outline.Count; i++) area += Cross(shape.Outline[i], shape.Outline[(i + 1) % shape.Outline.Count]) * 0.5f;
            Assert.That(area, Is.EqualTo(taperThree * (3.5f + 5.25f)).Within(0.05f));
            for (int i = 0; i < shape.Outline.Count; i++)
            {
                Vector2 a = shape.Outline[i], b = shape.Outline[(i + 1) % shape.Outline.Count];
                if (Math.Abs(b.X - a.X) < 0.01f) continue; // an end, across the road
                Assert.That(Math.Abs(b.Y - a.Y) / Math.Abs(b.X - a.X), Is.LessThanOrEqualTo(1f / JunctionPlate.TaperPerOffset + 1e-3f));
            }

            Assert.That(OutsideEverywhere(shape, three, two), Is.EqualTo(0f));
        }

        // ---------- surfaces laid once, or in a fixed order (#1203) ----------

        [Test]
        public void EveryJunctionsSurfaceIsLaidOnce()
        {
            // The fan's triangles and the strips beyond it never lie over each other, at a crossroads, a fork, a ramp,
            // two roads still overlapping at their ends, and a wide road meeting a narrow ramp.
            var cases = new List<(string Name, JunctionPlate.Arm[] Arms)>
            {
                ("crossroads", new[] { Straight(0f, 6.5f, 3.5f, 6f), Straight(90f, 6.5f, 3.5f, 6f), Straight(180f, 6.5f, 3.5f, 6f), Straight(-90f, 6.5f, 3.5f, 6f) }),
                ("T", new[] { Straight(0f, 6.5f, 3.5f, 6f), Straight(90f, 6.5f, 3.5f, 6f), Straight(180f, 6.5f, 3.5f, 6f) }),
                ("ramp curving away", new[] { Straight(0f, 80f, TrunkKerb, TrunkOuter), Curved(10f, 60f, 80f, RampKerb, RampOuter), Straight(180f, TrunkOuter, TrunkKerb, TrunkOuter) }),
                ("overlapping ends", new[] { Straight(0f, 20f, TrunkKerb, TrunkOuter + 2f), Straight(10f, 20f, RampKerb, RampOuter + 2f), Straight(180f, TrunkOuter, TrunkKerb, TrunkOuter + 2f) }),
                ("viaduct fork cut back far", new[] { Straight(0f, 90f, TrunkKerb, TrunkOuter), Straight(6f, 90f, RampKerb, RampOuter), Straight(180f, TrunkOuter, TrunkKerb, TrunkOuter) }),
            };
            foreach (float degrees in new[] { 5f, 10f, 20f })
            {
                float trim = ForkTrim(TrunkOuter, RampOuter, degrees);
                cases.Add(($"fork at {degrees}", new[] { Straight(0f, trim, TrunkKerb, TrunkOuter), Straight(degrees, trim, RampKerb, RampOuter), Straight(180f, TrunkOuter, TrunkKerb, TrunkOuter) }));
            }

            foreach ((string name, JunctionPlate.Arm[] arms) in cases)
            {
                float twice = Overlap(Build(arms));
                Assert.That(twice, Is.LessThanOrEqualTo(Slack), $"{name}: {twice:0.0} m² of the surface is laid twice");
            }
        }

        [Test]
        public void WhereRoadsStillOverlapTheMainRoadLiesOnTop()
        {
            // A motorway's ramp still overlapping the motorway where it cannot be cut back further: the motorway is raised above it
            // by more than the ramp's markings stand, so neither flickers and the ramp's lane lines do not show through.
            int motorway = RoadSurfaceOrder.Rank(RoadClass.Motorway, 3), ramp = RoadSurfaceOrder.Rank(RoadClass.Motorway, 1);
            int street = RoadSurfaceOrder.Rank(RoadClass.Local, 2), avenue = RoadSurfaceOrder.Rank(RoadClass.Arterial, 4);
            Assert.That(motorway, Is.GreaterThan(ramp));
            Assert.That(avenue, Is.GreaterThan(street));
            Assert.That(RoadSurfaceOrder.Bias(motorway) - RoadSurfaceOrder.Bias(ramp), Is.GreaterThan(RoadSurfaceOrder.MarkingLift));
            Assert.That(RoadSurfaceOrder.Step, Is.GreaterThan(RoadSurfaceOrder.MarkingLift));
            Assert.That(RoadSurfaceOrder.Bias(street), Is.EqualTo(0f), "ordinary streets stay where they were");
            Assert.That(RoadSurfaceOrder.Bias(RoadSurfaceOrder.Rank(RoadClass.Motorway, 8)), Is.LessThanOrEqualTo(0.06f), "never a step to see");
            Assert.That(RoadSurfaceOrder.Rank(RoadClass.Trunk, 3), Is.EqualTo(RoadSurfaceOrder.Rank(RoadClass.Trunk, 3)), "the same order every time");
        }
    }
}
