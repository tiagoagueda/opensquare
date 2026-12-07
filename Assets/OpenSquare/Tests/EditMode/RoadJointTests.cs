using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Where two segments of one line meet end to end (#837): straight on, at
    /// an angle and on a curve, the joint leaves no gap in the surface, and the
    /// overhead wires get one support there, spaced evenly along the whole line.
    /// </summary>
    public class RoadJointTests
    {
        const float HalfWidth = 5f;

        /// <summary>Two segments meeting at the origin, the second turned <paramref name="bendDegrees"/> to the left; each 60 m long.</summary>
        static (Bezier3 first, Bezier3 second) Bend(float bendDegrees, float length = 60f)
        {
            float a = math.radians(bendDegrees);
            var dir = new float3(math.sin(a), 0f, math.cos(a));
            var first = Bezier3.Line(new float3(0f, 0f, -length), float3.zero);
            var second = Bezier3.Line(float3.zero, dir * length);
            return (first, second);
        }

        /// <summary>A 90° arc of radius <paramref name="radius"/> split in two at its middle: a curve running on through the node.</summary>
        static (Bezier3 first, Bezier3 second) Curve(float radius)
        {
            // The usual cubic quarter circle, centred on (radius, 0, 0), from the origin round to (radius, 0, radius).
            const float K = 0.5522847f;
            var c = new float3(radius, 0f, 0f);
            var arc = new Bezier3(c + new float3(-radius, 0f, 0f), c + new float3(-radius, 0f, radius * K), c + new float3(-radius * K, 0f, radius), c + new float3(0f, 0f, radius));
            arc.Split(0.5f, out Bezier3 first, out Bezier3 second);
            return (first, second);
        }

        /// <summary>The arms of the node where <paramref name="first"/> ends and <paramref name="second"/> starts, as the road editor makes them.</summary>
        static IntersectionGeometry.Arm[] Arms(in Bezier3 first, in Bezier3 second) => new[]
        {
            new IntersectionGeometry.Arm { Centre = IntersectionGeometry.Sample(first, fromEnd: true), LeftHalfWidth = HalfWidth, RightHalfWidth = HalfWidth },
            new IntersectionGeometry.Arm { Centre = IntersectionGeometry.Sample(second, fromEnd: false), LeftHalfWidth = HalfWidth, RightHalfWidth = HalfWidth },
        };

        /// <summary>
        /// Every point of either road between the node and where its own mesh
        /// starts (its trim), across its whole width, lies in the joint's outline:
        /// what the segments leave out, the joint fills.
        /// </summary>
        static void AssertNoGap(IntersectionGeometry.Arm[] arms, IntersectionGeometry.Result shape)
        {
            for (int i = 0; i < arms.Length; i++)
            {
                float trim = shape.Trims[i];
                if (trim <= 0f) continue;
                Assert.That(shape.Polygon.Count, Is.GreaterThanOrEqualTo(3), "a trimmed joint has an outline to fill");
                for (int s = 0; s <= 10; s++)
                {
                    float2 p = IntersectionGeometry.PointAt(arms[i].Centre, trim * s / 10f * 0.98f, out float2 d);
                    float2 rightOf = new float2(d.y, -d.x);
                    for (int w = -4; w <= 4; w++)
                    {
                        float2 q = p + rightOf * (HalfWidth * 0.95f * w / 4f);
                        Assert.That(IntersectionGeometry.Contains(shape.Polygon, q) || OnTrimmedRoad(arms, shape, q), Is.True,
                            $"arm {i}, {trim * s / 10f:0.00} m from the node, {HalfWidth * w / 4f:0.00} m across, is in the joint or on a road");
                    }
                }
            }
        }

        /// <summary>Whether a point lies on what a segment draws itself: past its trim, within its width.</summary>
        static bool OnTrimmedRoad(IntersectionGeometry.Arm[] arms, IntersectionGeometry.Result shape, float2 q)
        {
            for (int j = 0; j < arms.Length; j++)
            {
                float along = IntersectionGeometry.DistanceAlong(arms[j].Centre, q);
                float2 p = IntersectionGeometry.PointAt(arms[j].Centre, along, out _);
                if (along >= shape.Trims[j] - 1e-3f && along > 1e-3f && math.distance(p, q) <= HalfWidth + 1e-3f) return true;
            }

            return false;
        }

        [Test]
        public void AStraightJointIsNotCutBack()
        {
            (Bezier3 first, Bezier3 second) = Bend(0f);
            IntersectionGeometry.Result shape = IntersectionGeometry.Compute(Arms(first, second));
            Assert.That(shape.Trims[0], Is.EqualTo(0f).Within(1e-3f));
            Assert.That(shape.Trims[1], Is.EqualTo(0f).Within(1e-3f));
        }

        [TestCase(10f)]
        [TestCase(25f)]
        [TestCase(60f)]
        public void AnAngledJointIsCutBackOnlyToItsInnerKerbsAndLeavesNoGap(float bend)
        {
            (Bezier3 first, Bezier3 second) = Bend(bend);
            IntersectionGeometry.Arm[] arms = Arms(first, second);
            IntersectionGeometry.Result shape = IntersectionGeometry.Compute(arms);
            // The inner kerbs cross half-width × tan(bend / 2) from the node; no margin past that where one road runs on.
            float expected = HalfWidth * math.tan(math.radians(bend) * 0.5f);
            Assert.That(shape.Trims[0], Is.EqualTo(expected).Within(0.05f));
            Assert.That(shape.Trims[1], Is.EqualTo(expected).Within(0.05f));
            AssertNoGap(arms, shape);
        }

        [Test]
        public void TheOuterCornerOfABendIsFilledToWhereItsKerbsMeet()
        {
            (Bezier3 first, Bezier3 second) = Bend(40f);
            IntersectionGeometry.Arm[] arms = Arms(first, second);
            IntersectionGeometry.Result shape = IntersectionGeometry.Compute(arms);
            // Heading north (+z), the bend turns east (+x, the right), so its outside is on the west:
            // the outer kerbs run on past the node to meet half-width × tan(20°) beyond it.
            float beyond = HalfWidth * math.tan(math.radians(20f));
            float2 outer = new float2(-HalfWidth * 0.96f, beyond * 0.5f);
            Assert.That(IntersectionGeometry.Contains(shape.Polygon, outer), Is.True, "no notch across the outer corner");
        }

        [TestCase(40f)]
        [TestCase(150f)]
        public void ACurveRunningOnThroughItsNodeIsNotCutBack(float radius)
        {
            (Bezier3 first, Bezier3 second) = Curve(radius);
            IntersectionGeometry.Arm[] arms = Arms(first, second);
            IntersectionGeometry.Result shape = IntersectionGeometry.Compute(arms);
            // Only the curve's sampling every 2 m (its chords' kerbs) may cut it back a little.
            Assert.That(shape.Trims[0], Is.LessThan(0.2f));
            Assert.That(shape.Trims[1], Is.LessThan(0.2f));
            AssertNoGap(arms, shape);
        }

        [Test]
        public void ARealJunctionKeepsItsCornerMargin()
        {
            var arms = new[]
            {
                new IntersectionGeometry.Arm { Centre = new[] { float2.zero, new float2(100f, 0f) }, LeftHalfWidth = HalfWidth, RightHalfWidth = HalfWidth },
                new IntersectionGeometry.Arm { Centre = new[] { float2.zero, new float2(0f, 100f) }, LeftHalfWidth = HalfWidth, RightHalfWidth = HalfWidth },
                new IntersectionGeometry.Arm { Centre = new[] { float2.zero, new float2(-100f, 0f) }, LeftHalfWidth = HalfWidth, RightHalfWidth = HalfWidth },
            };
            IntersectionGeometry.Result shape = IntersectionGeometry.Compute(arms);
            Assert.That(shape.Trims[1], Is.EqualTo(HalfWidth + IntersectionGeometry.CornerMargin).Within(0.05f));
        }

        // ------------------------------------------------------------ wire supports

        /// <summary>The line through a joint as the wire presenter makes it: each segment's trimmed curve, the second run forward or backward.</summary>
        static OverheadRun Run(in Bezier3 first, in Bezier3 second, bool secondBackward = false)
        {
            IntersectionGeometry.Result shape = IntersectionGeometry.Compute(Arms(first, second));
            float l0 = first.Length(64), l1 = second.Length(64);
            Bezier3 a = first.Sub(0f, 1f - shape.Trims[0] / l0);
            Bezier3 b = second.Sub(shape.Trims[1] / l1, 1f);
            return new OverheadRun(new[]
            {
                new OverheadRun.Piece { Curve = a },
                new OverheadRun.Piece { Curve = secondBackward ? b.Reversed() : b, Reversed = secondBackward },
            }, closed: false);
        }

        static void AssertOneSupportAndEvenSpacing(OverheadRun run, float3 node)
        {
            List<OverheadRun.Station> stations = run.Stations(30f, 5.5f, 0);
            Assert.That(stations.Count, Is.EqualTo(5), "120 m of line: supports every 30 m, ends included");
            int nearNode = 0;
            for (int k = 0; k < stations.Count; k++)
            {
                float3 p = run.Position(stations[k]);
                if (math.distance(p.xz, node.xz) < 10f) nearNode++;
                if (k == 0) continue;
                Assert.That(stations[k].Along - stations[k - 1].Along, Is.EqualTo(run.Length / 4f).Within(0.05f), "spaced evenly along the whole line");
                float apart = math.distance(p.xz, run.Position(stations[k - 1]).xz);
                Assert.That(apart, Is.GreaterThan(run.Length / 4f - 1f), "no two supports close together");
            }

            Assert.That(nearNode, Is.LessThanOrEqualTo(1), "at most one support at the joint");
        }

        [Test]
        public void AStraightJointGetsOneSupportAndEvenSpacing()
        {
            (Bezier3 first, Bezier3 second) = Bend(0f);
            AssertOneSupportAndEvenSpacing(Run(first, second), float3.zero);
        }

        [TestCase(15f, false)]
        [TestCase(30f, true)]
        public void AnAngledJointGetsOneSupportAndEvenSpacing(float bend, bool secondBackward)
        {
            (Bezier3 first, Bezier3 second) = Bend(bend);
            OverheadRun run = Run(first, second, secondBackward);
            AssertOneSupportAndEvenSpacing(run, float3.zero);
            // The wires run on across the trimmed corner: the line's right is continuous from one piece to the next.
            OverheadRun.Station end = run.At(run.PieceLength(0)), start = run.At(run.PieceLength(0) + 0.01f);
            Assert.That(start.Piece, Is.EqualTo(1));
            Assert.That(math.dot(run.Right(end), run.Right(start)), Is.GreaterThan(math.cos(math.radians(bend)) - 0.01f));
        }

        [Test]
        public void ACurvedJointGetsOneSupportAndEvenSpacing()
        {
            // A quarter circle of radius 76.4 m is 120 m long.
            (Bezier3 first, Bezier3 second) = Curve(120f * 2f / math.PI);
            OverheadRun run = Run(first, second);
            Assert.That(run.Length, Is.EqualTo(120f).Within(0.5f));
            AssertOneSupportAndEvenSpacing(run, first.D);
        }

        [Test]
        public void SpacingDoesNotStartAgainInEachSegment()
        {
            // 40 + 20 + 40 m: every segment alone would get a support at each end (spans of 40, 20 and 40 m).
            var pieces = new[]
            {
                new OverheadRun.Piece { Curve = Bezier3.Line(new float3(0f, 0f, 0f), new float3(0f, 0f, 40f)) },
                new OverheadRun.Piece { Curve = Bezier3.Line(new float3(0f, 0f, 60f), new float3(0f, 0f, 40f)), Reversed = true },
                new OverheadRun.Piece { Curve = Bezier3.Line(new float3(0f, 0f, 60f), new float3(0f, 0f, 100f)) },
            };
            var run = new OverheadRun(pieces, closed: false);
            List<OverheadRun.Station> stations = run.Stations(30f, 5.5f, 0);
            Assert.That(stations.Count, Is.EqualTo(4));
            for (int k = 0; k < stations.Count; k++)
            {
                Assert.That(run.Position(stations[k]).z, Is.EqualTo(100f * k / 3f).Within(0.05f));
            }

            Assert.That(stations[1].Piece, Is.EqualTo(0));
            Assert.That(stations[2].Piece, Is.EqualTo(2));
        }

        [Test]
        public void ALoopHasNoDoubledSupportWhereItCloses()
        {
            var pieces = new List<OverheadRun.Piece>();
            for (int q = 0; q < 4; q++)
            {
                float a0 = q * math.PI * 0.5f, a1 = (q + 1) * math.PI * 0.5f;
                const float R = 100f, K = 0.5522847f;
                float3 p0 = new float3(math.cos(a0), 0f, math.sin(a0)) * R, p1 = new float3(math.cos(a1), 0f, math.sin(a1)) * R;
                float3 t0 = new float3(-math.sin(a0), 0f, math.cos(a0)) * R * K, t1 = new float3(-math.sin(a1), 0f, math.cos(a1)) * R * K;
                pieces.Add(new OverheadRun.Piece { Curve = new Bezier3(p0, p0 + t0, p1 - t1, p1) });
            }

            var run = new OverheadRun(pieces, closed: true);
            List<OverheadRun.Station> stations = run.Stations(30f, 5.5f, 0);
            Assert.That(stations.Count, Is.EqualTo(21), "628 m round: 21 spans, 21 supports");
            float3 first = run.Position(stations[0]), last = run.Position(stations[stations.Count - 1]);
            Assert.That(math.distance(first, last), Is.EqualTo(run.Length / 21f).Within(1f));
        }

        [Test]
        public void ASupportIsAddedWhereTheLineRisesUnderItsWires()
        {
            // 60 m of line over a 4 m hump: the wire from the two ends would come down onto it.
            var run = new OverheadRun(new[]
            {
                new OverheadRun.Piece { Curve = new Bezier3(float3.zero, new float3(0f, 5.3f, 20f), new float3(0f, 5.3f, 40f), new float3(0f, 0f, 60f)) },
            }, closed: false);
            Assert.That(run.Stations(60f, 5.5f, 0).Count, Is.EqualTo(2));
            Assert.That(run.Stations(60f, 5.5f, 16).Count, Is.GreaterThan(2));
        }
    }
}
