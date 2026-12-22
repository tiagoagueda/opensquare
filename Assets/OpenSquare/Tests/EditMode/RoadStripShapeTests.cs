using System;
using NUnit.Framework;
using OpenSquare.Core.Rendering;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A road's strips where it bends tighter than it is wide, or is shorter than its junctions' trims
    /// (issue #1202): no slice folds over, and nothing is drawn past a piece's own ends.
    /// </summary>
    public class RoadStripShapeTests
    {
        /// <summary>
        /// Points every 3 m (as the mesh builder slices a road) round a right-hand bend of
        /// <paramref name="radius"/> metres about the origin, with their right-hand unit vectors.
        /// </summary>
        static int Bend(float radius, float degrees, out float[] px, out float[] pz, out float[] rx, out float[] rz)
        {
            float sweep = degrees * (float)Math.PI / 180f;
            int steps = Math.Max(1, (int)Math.Ceiling(radius * sweep / 3f));
            int count = steps + 1;
            px = new float[count];
            pz = new float[count];
            rx = new float[count];
            rz = new float[count];
            for (int i = 0; i < count; i++)
            {
                // Clockwise seen from above: the bend's centre is on the right.
                float a = (float)Math.PI / 2f - sweep * i / steps;
                px[i] = radius * (float)Math.Cos(a);
                pz[i] = radius * (float)Math.Sin(a);
                rx[i] = -(float)Math.Cos(a);
                rz[i] = -(float)Math.Sin(a);
            }

            return count;
        }

        /// <summary>The least an edge at these offsets moves forward from one point to the next (negative: it folds back).</summary>
        static float LeastForward(float[] px, float[] pz, float[] rx, float[] rz, int count, Func<int, float> offset)
        {
            float least = float.PositiveInfinity;
            for (int i = 1; i < count; i++)
            {
                float ax = px[i - 1] + rx[i - 1] * offset(i - 1), az = pz[i - 1] + rz[i - 1] * offset(i - 1);
                float bx = px[i] + rx[i] * offset(i), bz = pz[i] + rz[i] * offset(i);
                // Along the road: the direction of travel is the right-hand vector turned back a quarter.
                float dx = -(rz[i - 1] + rz[i]) * 0.5f, dz = (rx[i - 1] + rx[i]) * 0.5f;
                least = Math.Min(least, (bx - ax) * dx + (bz - az) * dz);
            }

            return least;
        }

        [Test]
        public void ABendTighterThanTheRoadIsWideDoesNotFold()
        {
            // J730 of the #1188 test: a merged motorway 3+3, about 16 m each side of its centre, on a 9.66 m radius.
            int count = Bend(9.66f, 120f, out float[] px, out float[] pz, out float[] rx, out float[] rz);
            var right = new float[count];
            var left = new float[count];
            RoadStripShape.InnerLimits(px, pz, rx, rz, count, right, left);

            Assert.That(LeastForward(px, pz, rx, rz, count, i => 16f), Is.LessThan(0f), "as drawn before, the inner edge ran backwards");

            float inner = LeastForward(px, pz, rx, rz, count, i => RoadStripShape.Fit(16f, right[i], left[i]));
            Assert.That(inner, Is.GreaterThanOrEqualTo(-1e-3f), "the inner edge closes up at the bend's centre, never past it");
            for (int i = 0; i < count; i++)
            {
                Assert.That(right[i], Is.EqualTo(9.66f).Within(0.2f), $"the limit is the bend's radius at point {i}");
                Assert.That(left[i], Is.EqualTo(float.PositiveInfinity), "nothing limits the outside of the bend");
                Assert.That(RoadStripShape.Fit(-16f, right[i], left[i]), Is.EqualTo(-16f), "the outer edge is where it was");
                Assert.That(RoadStripShape.Fit(4f, right[i], left[i]), Is.EqualTo(4f), "an edge inside the radius is where it was");
            }
        }

        [Test]
        public void ABendWiderThanTheRoadKeepsItsEdges()
        {
            int count = Bend(200f, 30f, out float[] px, out float[] pz, out float[] rx, out float[] rz);
            var right = new float[count];
            var left = new float[count];
            RoadStripShape.InnerLimits(px, pz, rx, rz, count, right, left);
            for (int i = 0; i < count; i++)
            {
                Assert.That(RoadStripShape.Fit(16f, right[i], left[i]), Is.EqualTo(16f));
                Assert.That(RoadStripShape.Fit(-16f, right[i], left[i]), Is.EqualTo(-16f));
            }

            // A straight road: no limits at all.
            float[] sx = { 0f, 0f, 0f }, sz = { 0f, 3f, 6f }, srx = { 1f, 1f, 1f }, srz = { 0f, 0f, 0f };
            var r = new float[3];
            var l = new float[3];
            RoadStripShape.InnerLimits(sx, sz, srx, srz, 3, r, l);
            Assert.That(r, Has.All.EqualTo(float.PositiveInfinity));
            Assert.That(l, Has.All.EqualTo(float.PositiveInfinity));
        }

        [Test]
        public void ALeftHandBendLimitsTheLeftEdge()
        {
            // The same bend mirrored (x negated, the right-hand vectors turned with it): it turns left.
            int count = Bend(9.66f, 90f, out float[] px, out float[] pz, out float[] rx, out float[] rz);
            for (int i = 0; i < count; i++)
            {
                px[i] = -px[i];
                // Right of a left-hand bend points away from its centre.
                rx[i] = px[i] / 9.66f;
                rz[i] = pz[i] / 9.66f;
            }

            var right = new float[count];
            var left = new float[count];
            RoadStripShape.InnerLimits(px, pz, rx, rz, count, right, left);
            for (int i = 0; i < count; i++)
            {
                Assert.That(left[i], Is.EqualTo(9.66f).Within(0.2f));
                Assert.That(right[i], Is.EqualTo(float.PositiveInfinity));
            }

            Assert.That(LeastForward(px, pz, rx, rz, count, i => RoadStripShape.Fit(-16f, right[i], left[i])), Is.GreaterThanOrEqualTo(-1e-3f));
        }

        [Test]
        public void APieceShorterThanItsTrimsDrawsNothing()
        {
            Assert.That(RoadStripShape.Drawn(0.1f, 0.9f), Is.True);
            Assert.That(RoadStripShape.Drawn(0f, 1f), Is.True);
            // Trims of 15 m at each end of a 20 m piece: 0.75 and 0.25 of its curve.
            Assert.That(RoadStripShape.Drawn(0.75f, 0.25f), Is.False, "the trims pass each other");
            Assert.That(RoadStripShape.Drawn(1f, 0f), Is.False, "each trim longer than the piece");
            Assert.That(RoadStripShape.Drawn(0.5f, 0.5f), Is.False, "the trims meet");
            Assert.That(RoadStripShape.Drawn(float.NaN, 1f), Is.False);
        }

        [Test]
        public void PointsThatAreNotNumbersAreNotDrawn()
        {
            Assert.That(RoadStripShape.Finite(1f, 2f, 3f), Is.True);
            Assert.That(RoadStripShape.Finite(float.NaN, 2f, 3f), Is.False);
            Assert.That(RoadStripShape.Finite(1f, float.PositiveInfinity, 3f), Is.False);
            Assert.That(RoadStripShape.Finite(1f, 2f, float.NegativeInfinity), Is.False);
        }
    }
}
