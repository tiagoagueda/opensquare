using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>The vacuum tube's cross-section, the parts along it, its switches and its ends, without Unity (#1179).</summary>
    public class TubeProfileTests
    {
        [SetUp]
        public void Rules()
        {
            RailRules.Current = RailRules.Default();
            TrackEnds.ResetEndPieces();
        }

        [TearDown]
        public void Reset() => TrackEnds.ResetEndPieces();

        [Test]
        public void TheTubeIsRoundWithSidesOfEqualLength()
        {
            const int sides = TubeProfile.Sides;
            Assert.That(sides, Is.InRange(16, 24));
            Assert.That(sides % 4, Is.EqualTo(0), "the glass ends exactly at the tube's sides");
            float side = Vector2.Distance(TubeProfile.Point(0, sides, TubeProfile.Radius), TubeProfile.Point(1, sides, TubeProfile.Radius));
            for (int k = 0; k < sides; k++)
            {
                Vector2 p = TubeProfile.Point(k, sides, TubeProfile.Radius);
                Assert.That(p.Length(), Is.EqualTo(TubeProfile.Radius).Within(1e-4f), "every point at one radius");
                Assert.That(Vector2.Distance(p, TubeProfile.Point(k + 1, sides, TubeProfile.Radius)), Is.EqualTo(side).Within(1e-4f), "sides of equal length");
                Assert.That(Vector2.Dot(TubeProfile.Normal(k, sides), p), Is.EqualTo(TubeProfile.Radius).Within(1e-4f), "smooth normals point out from the centre");
            }

            Assert.That(TubeProfile.Point(0, sides, 1f).Y, Is.EqualTo(-1f).Within(1e-5f), "point 0 at the bottom");
            Assert.That(TubeProfile.Point(sides / 4, sides, 1f).X, Is.EqualTo(1f).Within(1e-5f), "then up the right side");
        }

        [Test]
        public void TheGlassIsTheUpperHalf()
        {
            const int sides = TubeProfile.Sides;
            int glass = 0;
            for (int k = 0; k < sides; k++)
            {
                if (!TubeProfile.UpperFace(k, sides)) continue;
                glass++;
                Assert.That(TubeProfile.Point(k, sides, 1f).Y, Is.GreaterThanOrEqualTo(-1e-5f));
                Assert.That(TubeProfile.Point(k + 1, sides, 1f).Y, Is.GreaterThanOrEqualTo(-1e-5f));
            }

            Assert.That(glass, Is.EqualTo(sides / 2));
        }

        [Test]
        public void TheTubeIsBigEnoughForAContainerOnAFlatWagon()
        {
            Assert.That(TubeProfile.Radius * 2f, Is.EqualTo(4.4f).Within(1e-4f));
            Assert.That(TubeProfile.InnerRadius, Is.GreaterThanOrEqualTo(2.05f));
            Assert.That(TubeProfile.InnerRadius, Is.LessThan(TubeProfile.Radius));
            // An ISO container (2.44 m by 2.59 m) on a wagon's deck 0.6 m over the running level.
            float centre = TubeProfile.CentreHeight;
            foreach (Vector2 corner in new[] { new Vector2(1.22f, 0.6f), new Vector2(1.22f, 0.6f + 2.59f) })
            {
                float reach = Vector2.Distance(corner, new Vector2(0f, centre));
                Assert.That(reach, Is.LessThan(TubeProfile.InnerRadius - 0.2f), "the container's corners clear the inside");
            }

            // The floor at the running level lies in the tube's wall at its edges, never out of the tube.
            float bottom = centre - TubeProfile.InnerRadius;
            Assert.That(bottom, Is.LessThan(0f).And.GreaterThan(-0.2f), "the inside bottom just under the running level");
            Assert.That(Vector2.Distance(new Vector2(TubeProfile.FloorHalfWidth, 0f), new Vector2(0f, centre)), Is.LessThan(TubeProfile.Radius));
        }

        [Test]
        public void TwinTubesStandTheRulesSpacingApart()
        {
            Assert.That(TubeProfile.Spacing, Is.EqualTo(RailRules.Current.Kind(RailKind.VacuumTube).TrackSpacing));
            Assert.That(TubeProfile.Gap(), Is.EqualTo(TubeProfile.Spacing - 4.4f).Within(1e-4f));
            Assert.That(TubeProfile.Gap(), Is.GreaterThan(0f), "the twin tubes do not touch");
            Assert.That(RailRules.Default().Kind(RailKind.VacuumTube).TrackSpacing, Is.EqualTo(6f), "the shipped spacing");
            Assert.That(TubeProfile.Gap(RailRules.Default()), Is.EqualTo(1.6f).Within(1e-4f), "1.6 m clear between the shipped tubes");
        }

        [Test]
        public void StiffenersStandEveryFewMetresAndJointsEveryFewHundred()
        {
            List<float> stiffeners = TubeProfile.Stiffeners(100f);
            Assert.That(stiffeners.Count, Is.EqualTo(17));
            for (int i = 1; i < stiffeners.Count; i++)
            {
                Assert.That(stiffeners[i] - stiffeners[i - 1], Is.InRange(5f, 7f));
            }

            Assert.That(TubeProfile.Joints(250f), Is.Empty, "a run shorter than the joints' spacing has none");
            List<float> joints = TubeProfile.Joints(1000f);
            Assert.That(joints.Count, Is.EqualTo(3));
            Assert.That(joints[1] - joints[0], Is.InRange(250f, 400f));
            Assert.That(joints[0], Is.GreaterThan(0f));
            Assert.That(joints[2], Is.LessThan(1000f));
        }

        [Test]
        public void TheRingsRunFromEndToEndWithTheCollarsStandingOut()
        {
            List<TubeStation> stations = TubeProfile.Stations(700f);
            Assert.That(stations.First().Along, Is.EqualTo(0f));
            Assert.That(stations.Last().Along, Is.EqualTo(700f).Within(1e-3f));
            for (int i = 1; i < stations.Count; i++)
            {
                Assert.That(stations[i].Along, Is.GreaterThan(stations[i - 1].Along), "in order, none twice");
                Assert.That(stations[i].Along - stations[i - 1].Along, Is.LessThanOrEqualTo(TubeProfile.StiffenerSpacing * 1.2f), "a ring at least every stiffener, so curves stay round");
            }

            Assert.That(stations.Max(s => s.Radius), Is.EqualTo(TubeProfile.Radius + TubeProfile.JointDepth).Within(1e-4f), "the joints' collars");
            Assert.That(stations.Count(s => Math.Abs(s.Radius - (TubeProfile.Radius + TubeProfile.StiffenerDepth)) < 1e-4f), Is.GreaterThan(100), "the stiffeners");
            Assert.That(stations.Count(s => Math.Abs(s.Radius - (TubeProfile.Radius + TubeProfile.JointDepth)) < 1e-4f), Is.EqualTo(2 * 2), "two joints, each a collar of two rings");
            Assert.That(TubeProfile.Stations(0f), Is.Empty);
            Assert.That(TubeProfile.Stations(0.3f).Count, Is.EqualTo(2), "a stub of tube: its two ends");
        }

        [Test]
        public void ADeadEndIsADomedCap()
        {
            TubeProfile.CapRing(0, out float rimAlong, out float rim, out Vector2 rimNormal);
            TubeProfile.CapRing(TubeProfile.CapRings, out float tipAlong, out float tip, out Vector2 tipNormal);
            Assert.That(rimAlong, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(rim, Is.EqualTo(TubeProfile.Radius).Within(1e-4f), "it closes the tube");
            Assert.That(rimNormal.X, Is.EqualTo(0f).Within(1e-4f), "its rim runs on from the tube");
            Assert.That(tipAlong, Is.EqualTo(TubeProfile.CapDepth).Within(1e-4f));
            Assert.That(tip, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(tipNormal.X, Is.EqualTo(1f).Within(1e-4f), "its tip faces out along the line");
            float previous = rim;
            for (int i = 1; i <= TubeProfile.CapRings; i++)
            {
                TubeProfile.CapRing(i, out _, out float r, out _);
                Assert.That(r, Is.LessThan(previous), "narrowing to its tip");
                previous = r;
            }
        }

        [Test]
        public void ATubeEndsInItsCapNotABufferStop()
        {
            Assert.That(TrackEnds.EndPieceFor((byte)(RailKind.VacuumTube + 1)), Is.Null);
            Assert.That(TrackEnds.EndPieceFor((byte)(RailKind.Heavy + 1)), Is.EqualTo(TrackEnds.BufferStop));
            TrackEnds.SetEndPiece(RailKind.VacuumTube, "mod.tube/end");
            Assert.That(TrackEnds.EndPieceFor((byte)(RailKind.VacuumTube + 1)), Is.EqualTo("mod.tube/end"), "a package may still set one");
        }

        [Test]
        public void ASwitchsWidenedTubeHoldsBothTubesUntilTheyPart()
        {
            var points = new List<Vector2>();
            var normals = new List<Vector2>();
            TubeProfile.Capsule(0f, 2f, 18, points, normals);
            Assert.That(points.Count, Is.EqualTo(18));
            Assert.That(points.All(p => Math.Abs(p.Length() - 2f) < 1e-4f), Is.True, "at the toe a round tube");
            TubeProfile.Capsule(1.5f, 2f, 18, points, normals);
            Assert.That(points.Max(p => p.X), Is.EqualTo(3.5f).Within(1e-4f));
            Assert.That(points.Min(p => p.X), Is.EqualTo(-3.5f).Within(1e-4f));
            Assert.That(points.Max(p => p.Y), Is.EqualTo(2f).Within(1e-4f), "flat over the top");
            for (int k = 0; k < points.Count; k++)
            {
                Vector2 c = new Vector2(points[k].X >= 0f ? 1.5f : -1.5f, 0f);
                Assert.That(Vector2.Dot(normals[k], points[k] - c), Is.EqualTo(2f).Within(1e-3f), "normals out from each tube's centre");
            }

            // A straight road north and a diverging one on the tube's wide curves.
            const float radius = 10_000f;
            var straight = new List<Vector3>();
            var diverging = new List<Vector3>();
            for (float d = 0f; d <= 450f; d += 5f)
            {
                straight.Add(new Vector3(0f, 7f, d));
                diverging.Add(new Vector3(d * d / (2f * radius), 7f, d));
            }

            List<TubeSwitchRing> rings = TubeSwitch.Of(straight, diverging);
            Assert.That(rings.Count, Is.GreaterThan(10));
            Assert.That(rings[0].HalfSpread, Is.EqualTo(0f).Within(1e-3f), "from the toe");
            Assert.That(rings[0].Across.X, Is.GreaterThan(0.99f), "widening towards the diverging road");
            Assert.That(rings.Last().HalfSpread, Is.GreaterThanOrEqualTo(TubeProfile.Radius - 1e-3f), "until the tubes part");
            Assert.That(rings.Last().Along, Is.EqualTo(TubeProfile.SwitchLength(radius)).Within(TubeSwitch.Step + 1f), "over the length the curve needs");
            Assert.That(rings.All(r => Math.Abs(r.Middle.Y - 7f) < 1e-4f), Is.True, "at the track's height");
            for (int i = 1; i < rings.Count; i++) Assert.That(rings[i].HalfSpread, Is.GreaterThanOrEqualTo(rings[i - 1].HalfSpread - 1e-4f));
            Assert.That(TubeSwitch.Of(straight, straight), Is.Empty, "roads that never part: nothing to widen");
        }
    }
}
