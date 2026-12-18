using System;
using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A maglev's guideway (issue #1178): a slim beam with a T top the
    /// vehicle wraps round, on single piers about every 25 to 31 m with the
    /// ground under it free, banked into curves up to 12 degrees.
    /// </summary>
    public class MaglevGuidewayTests
    {
        [Test]
        public void TheBeamIsASlimBoxWithATTopAtTheRunningHeight()
        {
            (float X, float Y)[] up = MaglevGuideway.Outline(elevated: true);
            (float X, float Y)[] low = MaglevGuideway.Outline(elevated: false);
            float top = float.MinValue, bottom = float.MaxValue, wide = 0f;
            foreach ((float x, float y) in up)
            {
                top = Math.Max(top, y);
                bottom = Math.Min(bottom, y);
                wide = Math.Max(wide, Math.Abs(x));
            }

            Assert.That(2f * wide, Is.EqualTo(2.8f).Within(1e-4f), "2.8 m across the top");
            Assert.That(top - bottom, Is.InRange(1.5f, 2f), "1.5 to 2 m deep in the air");
            Assert.That(top, Is.EqualTo(MaglevGuideway.RunningHeight), "the running surface where the trains already sit");

            // The same top on the ground, standing on the formation; narrower below than at the top, with lips the stators hang under.
            float lowTop = float.MinValue, lowBottom = float.MaxValue;
            foreach ((float _, float y) in low)
            {
                lowTop = Math.Max(lowTop, y);
                lowBottom = Math.Min(lowBottom, y);
            }

            Assert.That(lowTop, Is.EqualTo(top));
            Assert.That(lowBottom, Is.EqualTo(0f));
            Assert.That(Math.Abs(up[0].X), Is.LessThan(MaglevGuideway.TopHalfWidth));
            Assert.That(MaglevGuideway.StatorOuter, Is.LessThanOrEqualTo(MaglevGuideway.TopHalfWidth));
            Assert.That(MaglevGuideway.StatorInner, Is.GreaterThanOrEqualTo(MaglevGuideway.WebHalfWidth));
        }

        [Test]
        public void PiersStandEvenlyNeverMoreThan31MetresApart()
        {
            Assert.That(MaglevGuideway.PierCount(5f), Is.EqualTo(0), "none on a joint's short piece");
            for (float length = 20f; length <= 3000f; length += 7.3f)
            {
                int n = MaglevGuideway.PierCount(length);
                Assert.That(n, Is.GreaterThanOrEqualTo(1));
                float spacing = length / n;
                Assert.That(spacing, Is.LessThanOrEqualTo(MaglevGuideway.MaxPierSpacing + 1e-3f), "at " + length);
                Assert.That(MaglevGuideway.PierAlong(0, n, length), Is.EqualTo(spacing * 0.5f).Within(1e-3f), "half a span in");
                Assert.That(MaglevGuideway.PierAlong(n - 1, n, length), Is.EqualTo(length - spacing * 0.5f).Within(1e-2f));
            }

            // On a long line most spans are the usual 25 to 31 m.
            float far = 1000f / MaglevGuideway.PierCount(1000f);
            Assert.That(far, Is.InRange(MaglevGuideway.UsualPierSpacing, MaglevGuideway.MaxPierSpacing));
        }

        [Test]
        public void TheBeamBanksIntoCurvesUpTo12Degrees()
        {
            float v = 500f / 3.6f;
            Assert.That(MaglevGuideway.BankRadians(0f, v), Is.EqualTo(0f), "straight");
            float twelve = (float)(12.0 * Math.PI / 180.0);

            // 6.6 km curves at 500 km/h: the full 12 degrees; a tighter curve no more.
            Assert.That(MaglevGuideway.BankRadians(1f / 6600f, v), Is.EqualTo(twelve).Within(1e-5f));
            Assert.That(MaglevGuideway.BankRadians(1f / 500f, v), Is.EqualTo(twelve).Within(1e-5f));
            Assert.That(MaglevGuideway.BankRadians(-1f / 500f, v), Is.EqualTo(-twelve).Within(1e-5f), "the other way into a left-hand curve");

            // A very gentle curve banks a little: tan a = v² / (g r).
            float gentle = MaglevGuideway.BankRadians(1f / 200000f, v);
            Assert.That(gentle, Is.EqualTo((float)Math.Atan(v * v / 200000.0 / 9.81)).Within(1e-5f));
            Assert.That(gentle, Is.LessThan(twelve));

            // Turning right is positive: the right of (x, z) is (z, -x), so heading +Z a bend toward +X turns right.
            Assert.That(MaglevGuideway.Curvature(0f, 1f, 1f, 0f), Is.GreaterThan(0f));
            Assert.That(MaglevGuideway.Curvature(0f, 1f, -1f, 0f), Is.LessThan(0f));
            Assert.That(MaglevGuideway.Curvature(0f, 100f, 0f, 0f), Is.EqualTo(0f));
            // A circle of radius 400 m: |curvature| = 1/400.
            Assert.That(Math.Abs(MaglevGuideway.Curvature(400f, 0f, 0f, -400f)), Is.EqualTo(1f / 400f).Within(1e-7f));

            // Banked to the right, the right edge of the top goes down and the left up, about the running surface's middle.
            MaglevGuideway.Bank(MaglevGuideway.TopHalfWidth, MaglevGuideway.RunningHeight, twelve, out float rx, out float ry);
            MaglevGuideway.Bank(-MaglevGuideway.TopHalfWidth, MaglevGuideway.RunningHeight, twelve, out float lx, out float ly);
            Assert.That(ry, Is.LessThan(MaglevGuideway.RunningHeight));
            Assert.That(ly, Is.GreaterThan(MaglevGuideway.RunningHeight));
            Assert.That(Math.Sqrt(rx * rx + (ry - MaglevGuideway.RunningHeight) * (ry - MaglevGuideway.RunningHeight)), Is.EqualTo(MaglevGuideway.TopHalfWidth).Within(1e-4f));
            MaglevGuideway.Bank(0f, MaglevGuideway.RunningHeight, twelve, out float cx, out float cy);
            Assert.That(cx, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(cy, Is.EqualTo(MaglevGuideway.RunningHeight).Within(1e-6f));
        }

        [Test]
        public void OverUnevenGroundThePiersFollowTheGroundAndTheBeamItsGrade()
        {
            // A line laid with the default ends (10 m up at each end, one even grade between), 1.2 km over rolling ground.
            const float length = 1200f;
            static float Ground(float d) => 30f + 1.2f * (float)Math.Sin(d / 90.0) + 0.6f * (float)Math.Sin(d / 23.0 + 1.0);
            float start = Ground(0f) + MaglevGuideway.DefaultElevation, end = Ground(length) + MaglevGuideway.DefaultElevation;
            int n = MaglevGuideway.PierCount(length);
            float previous = start;
            for (int i = 0; i < n; i++)
            {
                float d = MaglevGuideway.PierAlong(i, n, length);
                float formation = start + (end - start) * d / length;
                float underside = formation + MaglevGuideway.UndersideHeight;
                float pier = MaglevGuideway.PierHeight(underside, Ground(d));
                Assert.That(pier, Is.InRange(MaglevGuideway.UsualLowest, MaglevGuideway.UsualHighest), "pier " + i + " at " + d + " m");
                Assert.That(Ground(d) + pier, Is.EqualTo(underside).Within(1e-3f), "it meets the beam's underside");
                Assert.That(Math.Abs(formation - previous), Is.LessThanOrEqualTo(Math.Abs(end - start) + 1e-3f), "the beam keeps its grade");
                previous = formation;
            }

            // Where the beam comes down to the ground there is no pier: it rests on the ground.
            Assert.That(MaglevGuideway.PierHeight(10.5f, 10f), Is.EqualTo(0f));
            Assert.That(MaglevGuideway.PierHeight(9f, 10f), Is.EqualTo(0f));
            Assert.That(MaglevGuideway.PierHeight(16f, 10f), Is.EqualTo(6f));
        }
    }
}
