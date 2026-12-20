using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Who leaves a terminus next and when (#1332), and the time a way's curves take (#1316). Free of Unity; run on the traffic in <c>TramRunningTests</c>.</summary>
    public class TerminusQueueTests
    {
        [Test]
        public void TheFirstToComeIsTheFirstToLeave()
        {
            Assert.That(TerminusQueue.Before(100, 2, 200, 0), Is.True, "earlier, whatever its number");
            Assert.That(TerminusQueue.Before(200, 0, 100, 2), Is.False);
            Assert.That(TerminusQueue.Before(100, 0, 100, 1), Is.True, "together: in the line's order");
            Assert.That(TerminusQueue.Before(100, 1, 100, 0), Is.False);
            Assert.That(TerminusQueue.Before(100, 1, 100, 1), Is.False, "never before itself");
        }

        [Test]
        public void TheNextDepartureIsAHeadwayAfterTheLast()
        {
            Assert.That(TerminusQueue.Due(null, 600, 30, 5000), Is.EqualTo(5000ul), "the first leaves at once");
            Assert.That(TerminusQueue.Due(1000, 600, 30, 5000), Is.EqualTo(19000ul));
            Assert.That(TerminusQueue.Due(1000, 600, 30, 20000), Is.EqualTo(20000ul), "past: now, not back then");
            Assert.That(TerminusQueue.Due(1000, 480, 30, 5000), Is.LessThan(TerminusQueue.Due(1000, 1800, 30, 5000)), "asked again in a busier hour it is due sooner");
        }

        [Test]
        public void TheVehicleNextAheadIsFoundRoundTheCycle()
        {
            Assert.That(HeadwayBalancing.NextAhead(100, new List<double> { 500, 150, 90 }, 600), Is.EqualTo(1));
            Assert.That(HeadwayBalancing.NextAhead(550, new List<double> { 500, 150, 90 }, 600), Is.EqualTo(2), "past the end of the round");
            Assert.That(HeadwayBalancing.NextAhead(100, new List<double> { 100, 400 }, 600), Is.EqualTo(1), "one at the same place is a round ahead");
            Assert.That(HeadwayBalancing.NextAhead(100, new List<double>(), 600), Is.EqualTo(-1));
            Assert.That(HeadwayBalancing.NextAhead(100, new List<double> { -1 }, 600), Is.EqualTo(-1), "not on the line");
        }

        [Test]
        public void ACurveCostsAWayItsTimeAndTheWayAddsUp()
        {
            var curve = new[] { new SpeedStretch(100f, 140f, 4f) };
            Assert.That(SpeedStretches.Seconds(curve, 0f, 200f, 20f), Is.EqualTo(160f / 20f + 40f / 4f).Within(1e-3f));
            Assert.That(SpeedStretches.Seconds(null, 0f, 200f, 20f), Is.EqualTo(10f).Within(1e-3f));
            Assert.That(SpeedStretches.Seconds(curve, 0f, 200f, 3f), Is.EqualTo(200f / 3f).Within(1e-3f), "slower than the curve anyway");
            float parts = SpeedStretches.Seconds(curve, 0f, 120f, 20f) + SpeedStretches.Seconds(curve, 120f, 200f, 20f);
            Assert.That(parts, Is.EqualTo(SpeedStretches.Seconds(curve, 0f, 200f, 20f)).Within(1e-3f));
        }
    }
}
