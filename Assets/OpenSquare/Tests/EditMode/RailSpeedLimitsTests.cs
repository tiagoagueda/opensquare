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
    }
}
