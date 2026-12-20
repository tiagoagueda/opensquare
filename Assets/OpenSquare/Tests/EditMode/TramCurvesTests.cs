using System;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Tram corners (#1258): the tightest curve and steepest grade by gauge, the swept path of a car on a curve,
    /// and a corner's curve sized by radius against the kerb corner inside it. Free of Unity.
    /// </summary>
    public class TramCurvesTests
    {
        [Test]
        public void TrackIsLaidToTheWidestArcBetweenItsTwoLines()
        {
            // East, then north round a corner at (0, 0); no straight to spare.
            Vector2 east = Vector2.UnitX, north = Vector2.UnitY;
            Assert.That(TramCurves.LaidRadius(new Vector2(-12f, 0f), east, 0f, new Vector2(0f, 12f), north, 0f), Is.EqualTo(12f).Within(1e-3f));
            Assert.That(TramCurves.LaidRadius(new Vector2(-18f, 0f), east, 0f, new Vector2(0f, 12f), north, 0f), Is.EqualTo(12f).Within(1e-3f), "the nearer end says");
            Assert.That(TramCurves.LaidRadius(new Vector2(0f, 12f), -north, 0f, new Vector2(-12f, 0f), -east, 0f), Is.EqualTo(12f).Within(1e-3f), "the other way round");

            // Straight to spare: a little wider, cutting the corner a metre closer at most.
            float wider = TramCurves.LaidRadius(new Vector2(-12f, 0f), east, 10f, new Vector2(0f, 12f), north, 10f);
            Assert.That(wider - 12f, Is.EqualTo(1f / (MathF.Sqrt(2f) - 1f)).Within(1e-2f));
            Assert.That(TramCurves.LaidRadius(new Vector2(-12f, 0f), east, 10f, new Vector2(0f, 12f), north, 0.5f), Is.EqualTo(12.5f).Within(1e-3f), "only as far as there is track");
        }

        [Test]
        public void AJointIsNotAHairpin()
        {
            // Five degrees in a metre and a half, with straight track each side.
            float a = 5f * MathF.PI / 180f;
            var on = new Vector2(MathF.Cos(a), MathF.Sin(a));
            Assert.That(TramCurves.LaidRadius(Vector2.Zero, Vector2.UnitX, 8f, new Vector2(0.75f, 0f) + on * 0.75f, on, 8f), Is.GreaterThan(100f));
            // A shift of 0.1 m in a metre, the same; one of 3 m in 6 m is a real S-bend.
            Assert.That(TramCurves.LaidRadius(Vector2.Zero, Vector2.UnitX, 5f, new Vector2(1f, 0.1f), Vector2.UnitX, 5f), Is.GreaterThan(100f));
            Assert.That(TramCurves.LaidRadius(Vector2.Zero, Vector2.UnitX, 0f, new Vector2(6f, 3f), Vector2.UnitX, 0f), Is.EqualTo(3f).Within(1e-3f));
            Assert.That(float.IsInfinity(TramCurves.LaidRadius(Vector2.Zero, Vector2.UnitX, 0f, new Vector2(9f, 0f), Vector2.UnitX, 0f)), Is.True);
        }

        [Test]
        public void AStreetCornersTightestCurveIsTheRulesOffTheOpenLine()
        {
            // The gauge's figure comes from the rules (#1260 fills them per gauge); never wider than the open line's.
            RailRules rules = RailRules.Current;
            foreach (int gauge in new[] { RailRules.LisbonGaugeMm, RailRules.MetreGaugeMm, RailRules.StandardGaugeMm })
            {
                Assert.That(TramCurves.MinRadius(gauge), Is.EqualTo(rules.ServiceMinRadius(RailKind.LightRail, gauge)));
                Assert.That(TramCurves.MinRadius(gauge), Is.LessThanOrEqualTo(rules.MinCurveRadius(RailKind.LightRail, 0f, gauge)));
            }
        }

        [Test]
        public void AVehicleFitsACurveNoTighterThanItsOwn()
        {
            Assert.That(TramCurves.Fits(10.5f, 10f), Is.True, "the Lisbon two-axle car on the Vítor Cordon corner");
            Assert.That(TramCurves.Fits(10.5f, 15f), Is.False, "an articulated car needing 15 m");
            Assert.That(TramCurves.Fits(9.9f, 10f), Is.True, "within the 2 % slack");
            Assert.That(TramCurves.Fits(5f, 0f), Is.True, "a vehicle that gives no figure is not checked");
            Assert.That(TramCurves.Fits(float.PositiveInfinity, 30f), Is.True, "straight track");
        }

        [Test]
        public void TheLisbonCarsCornersSwingOutAsTheDocsSay()
        {
            // TRANSIT.md, "Tram figures and the Lisbon corner fixture": 8.385 m long, 1.981 m wheelbase, 2.378 m wide.
            Assert.That(TramCurves.OuterSwing(12f, 8.385f, 1.981f, 2.378f), Is.EqualTo(0.61f).Within(0.01f));
            Assert.That(TramCurves.OuterSwing(15f, 8.385f, 1.981f, 2.378f), Is.EqualTo(0.50f).Within(0.01f));
            Assert.That(TramCurves.OuterSwing(20f, 8.385f, 1.981f, 2.378f), Is.EqualTo(0.39f).Within(0.01f));
            Assert.That(TramCurves.OuterSwing(25f, 8.385f, 1.981f, 2.378f), Is.EqualTo(0.31f).Within(0.01f));
            Assert.That(TramCurves.InnerSwing(12f, 1.981f), Is.EqualTo(0.04f).Within(0.01f), "a short wheelbase hardly swings in");
            Assert.That(TramCurves.OuterSwing(float.PositiveInfinity, 30f, 10f, 2.65f), Is.EqualTo(0f), "none on the straight");
        }

        static readonly Vector2 East = new Vector2(1f, 0f), North = new Vector2(0f, 1f);

        /// <summary>The largest curve whose track keeps the clearance from a kerb corner at (h, h), single track on both arms' centre lines.</summary>
        static float Expected(float h) => (float)((Math.Sqrt(2.0) * h - TramCurves.CornerClearance) / (Math.Sqrt(2.0) - 1.0));

        [Test]
        public void ACornersCurveIsTheLargestItsKerbCornerAllows()
        {
            // A right-angle corner: track up the east arm and up the north arm, the kerb corner between them 4.5 m off both.
            var kerb = new[] { new Vector2(4.5f, 4.5f) };
            float r = TramCurves.CornerRadius(Vector2.Zero, East, Vector2.Zero, North, kerb, TramCurves.CornerClearance, 10f, TramCurves.MaxCornerRadius);
            Assert.That(r, Is.EqualTo(Expected(4.5f)).Within(0.05f), "as big as the corner allows: a bigger curve cuts it closer");
            Assert.That(TramCurves.Clearance(Vector2.Zero, East, Vector2.Zero, North, r, kerb[0]), Is.EqualTo(TramCurves.CornerClearance).Within(0.01f));

            // A narrow corner allows less than the track's tightest curve: that still wins, and the clearance check says it is short.
            var narrow = new[] { new Vector2(3f, 3f) };
            float tight = TramCurves.CornerRadius(Vector2.Zero, East, Vector2.Zero, North, narrow, TramCurves.CornerClearance, 10f, TramCurves.MaxCornerRadius);
            Assert.That(tight, Is.EqualTo(10f));
            Assert.That(TramCurves.Clearance(Vector2.Zero, East, Vector2.Zero, North, tight, narrow[0]), Is.LessThan(TramCurves.CornerClearance));

            // An open corner: the largest curve made.
            var open = new[] { new Vector2(30f, 30f) };
            Assert.That(TramCurves.CornerRadius(Vector2.Zero, East, Vector2.Zero, North, open, TramCurves.CornerClearance, 10f, TramCurves.MaxCornerRadius),
                Is.EqualTo(TramCurves.MaxCornerRadius));
            Assert.That(TramCurves.CornerRadius(Vector2.Zero, East, Vector2.Zero, North, null, TramCurves.CornerClearance, 10f, TramCurves.MaxCornerRadius),
                Is.EqualTo(TramCurves.MaxCornerRadius), "no kerb inside the turn");
        }

        [Test]
        public void TheCurvesEndsMoveBackUpTheArms()
        {
            // A 12 m curve round a right angle starts 12 m up each arm; its centre lies inside the corner.
            Assert.That(TramCurves.Circle(Vector2.Zero, East, Vector2.Zero, North, 12f, out Vector2 c, out Vector2 a, out Vector2 b), Is.True);
            Assert.That(Vector2.Distance(c, new Vector2(12f, 12f)), Is.LessThan(1e-3f));
            Assert.That(Vector2.Distance(a, new Vector2(12f, 0f)), Is.LessThan(1e-3f));
            Assert.That(Vector2.Distance(b, new Vector2(0f, 12f)), Is.LessThan(1e-3f));

            // Tracks off the centre line: the inner track 1 m in on each arm meets 1 m from the node, its tangents 1 + R up.
            Assert.That(TramCurves.Circle(new Vector2(0f, 1f), East, new Vector2(1f, 0f), North, 10f, out c, out a, out b), Is.True);
            Assert.That(Vector2.Distance(a, new Vector2(11f, 1f)), Is.LessThan(1e-3f));
            Assert.That(Vector2.Distance(b, new Vector2(1f, 11f)), Is.LessThan(1e-3f));

            // A 60° turn (the arms 120° apart): tangents R tan(30°) from where the lines meet.
            Vector2 away = new Vector2((float)Math.Cos(2.0 * Math.PI / 3.0), (float)Math.Sin(2.0 * Math.PI / 3.0));
            Assert.That(TramCurves.Circle(Vector2.Zero, East, Vector2.Zero, away, 20f, out _, out a, out _), Is.True);
            Assert.That(a.X, Is.EqualTo(20f * (float)Math.Tan(Math.PI / 6.0)).Within(1e-3f));
            Assert.That(TramCurves.Circle(Vector2.Zero, East, Vector2.Zero, -East, 20f, out _, out _, out _), Is.False, "parallel arms: no corner");
        }
    }
}
