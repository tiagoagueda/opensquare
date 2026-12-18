using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Speeds the player sets on a railway (#1002): a restriction on a stretch of
    /// track below its line speed, and a line's top speed below its trains', in
    /// whole steps; asking for the full speed or more takes them away.
    /// </summary>
    public class RailSpeedLimitsTests
    {
        [Test]
        public void ARestrictionIsAWholeStepBelowTheLineSpeed()
        {
            Assert.That(RailSpeedLimits.Restriction(140f, 120f), Is.EqualTo(120), "120 on a bridge whose deck allows 140");
            Assert.That(RailSpeedLimits.Restriction(140f, 125f), Is.EqualTo(120), "down to a whole step");
            Assert.That(RailSpeedLimits.Restriction(140f, 140f), Is.Zero, "the line speed is no restriction");
            Assert.That(RailSpeedLimits.Restriction(140f, 160f), Is.Zero, "never above what the track allows");
            Assert.That(RailSpeedLimits.Restriction(140f, 0f), Is.Zero);
            Assert.That(RailSpeedLimits.Restriction(140f, -30f), Is.Zero);
            Assert.That(RailSpeedLimits.Restriction(140f, float.NaN), Is.Zero);
            Assert.That(RailSpeedLimits.Restriction(140f, 4f), Is.EqualTo(RailSpeedLimits.MinKmh));
            Assert.That(RailSpeedLimits.Restriction(300f, 250f), Is.EqualTo(RailSpeedLimits.MaxRestrictionKmh), "a track's own limit is at most 200 km/h");
            Assert.That(RailSpeedLimits.Restriction(10f, 5f), Is.Zero, "no step below the slowest track");
        }

        [Test]
        public void TheButtonsStepSlowerAndFaster()
        {
            Assert.That(RailSpeedLimits.Slower(140f, 0), Is.EqualTo(130), "the first step below the line speed");
            Assert.That(RailSpeedLimits.Slower(125f, 0), Is.EqualTo(120));
            Assert.That(RailSpeedLimits.Slower(300f, 0), Is.EqualTo(200), "at most 200 on track");
            Assert.That(RailSpeedLimits.Slower(300f, 0, RailSpeedLimits.MaxTopSpeedKmh), Is.EqualTo(290), "a line's top speed has no such cap");
            Assert.That(RailSpeedLimits.Slower(140f, 60), Is.EqualTo(50));
            Assert.That(RailSpeedLimits.Slower(140f, 10), Is.EqualTo(10), "not below the slowest");
            Assert.That(RailSpeedLimits.Faster(140f, 120), Is.EqualTo(130));
            Assert.That(RailSpeedLimits.Faster(140f, 130), Is.Zero, "back to the line speed");
            Assert.That(RailSpeedLimits.Faster(300f, 200), Is.Zero, "beyond 200: lifted");
            Assert.That(RailSpeedLimits.Faster(140f, 0), Is.Zero);
        }

        [Test]
        public void ALinesTopSpeedIsBelowItsTrains()
        {
            Assert.That(RailSpeedLimits.TopSpeed(140f, 120f), Is.EqualTo(120), "the double-deck unit at 120");
            Assert.That(RailSpeedLimits.TopSpeed(300f, 250f), Is.EqualTo(250));
            Assert.That(RailSpeedLimits.TopSpeed(140f, 140f), Is.Zero);
            Assert.That(RailSpeedLimits.TopSpeed(140f, 2000f), Is.Zero);
            Assert.That(RailSpeedLimits.TopSpeed(1000f, 999f), Is.EqualTo(990));
        }

        const double Mph = OpenSquare.Core.Setup.DisplayUnits.KilometresPerHourPerMph;
        const OpenSquare.Core.Setup.UnitSystem Imperial = OpenSquare.Core.Setup.UnitSystem.Imperial;

        [Test]
        public void WhereTheUnitsAreImperialTheStepsAreFiveMph()
        {
            // 120 km/h track is 74.6 mph: 45 mph asked is 45 mph, 47 is 45, 80 is none.
            Assert.That(RailSpeedLimits.Restriction(120f, (float)(45 * Mph), Imperial), Is.EqualTo((float)(45 * Mph)).Within(1e-3f));
            Assert.That(RailSpeedLimits.Restriction(120f, (float)(47 * Mph), Imperial), Is.EqualTo((float)(45 * Mph)).Within(1e-3f));
            Assert.That(RailSpeedLimits.Restriction(120f, (float)(80 * Mph), Imperial), Is.Zero, "never above the line speed");
            Assert.That(RailSpeedLimits.Restriction(120f, 3f, Imperial), Is.EqualTo((float)(5 * Mph)).Within(1e-3f), "one step at least");
            Assert.That(RailSpeedLimits.Restriction(300f, 290f, Imperial), Is.EqualTo((float)(120 * Mph)).Within(1e-3f), "200 km/h is 124 mph: 120 at most");
            Assert.That(RailSpeedLimits.Whole((float)(45 * Mph), Imperial), Is.EqualTo(45));
            Assert.That(RailSpeedLimits.Whole(60f, OpenSquare.Core.Setup.UnitSystem.Metric), Is.EqualTo(60));

            // The buttons, from none and from a top speed kept to a whole km/h (45 mph is kept as 72 km/h).
            Assert.That(RailSpeedLimits.Slower(120f, 0f, units: Imperial), Is.EqualTo((float)(70 * Mph)).Within(1e-3f));
            Assert.That(RailSpeedLimits.Slower(120f, 72f, RailSpeedLimits.MaxTopSpeedKmh, Imperial), Is.EqualTo((float)(40 * Mph)).Within(1e-3f));
            Assert.That(RailSpeedLimits.Faster(120f, 72f, RailSpeedLimits.MaxTopSpeedKmh, Imperial), Is.EqualTo((float)(50 * Mph)).Within(1e-3f));
            Assert.That(RailSpeedLimits.Faster(120f, (float)(70 * Mph), units: Imperial), Is.Zero, "75 mph is above 120 km/h: back to the line speed");
            Assert.That(RailSpeedLimits.Slower(120f, (float)(5 * Mph), units: Imperial), Is.EqualTo((float)(5 * Mph)).Within(1e-3f), "not below the slowest");
            Assert.That(RailSpeedLimits.TopSpeed(140f, (float)(65 * Mph), Imperial), Is.EqualTo((float)(65 * Mph)).Within(1e-3f));
        }
    }
}
