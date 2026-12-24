using NUnit.Framework;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>The arithmetic of motorcycles filtering between queues (issue #935).</summary>
    public class MotorcycleFilteringTests
    {
        [Test]
        public void NoRulePassesNobody()
        {
            Assert.That(FilteringRule.None.Allowed, Is.False);
            Assert.That(MotorcycleFiltering.MayPass(FilteringRule.None, 0f, false), Is.False);
            Assert.That(MotorcycleFiltering.MayPass(FilteringRule.None, 0f, true), Is.False);
        }

        [Test]
        public void StoppedTrafficOnlyMeansACreepingQueueAtMost()
        {
            FilteringRule rule = FilteringRule.Stopped;
            Assert.That(MotorcycleFiltering.MayPass(rule, 0f, false), Is.True);
            Assert.That(MotorcycleFiltering.MayPass(rule, 4.5f / 3.6f, false), Is.True, "creeping up to the line");
            Assert.That(MotorcycleFiltering.MayPass(rule, 10f / 3.6f, false), Is.False, "moving traffic");
        }

        [Test]
        public void ARuleWithASpeedGoesUpToItAndAPassUnderWayALittleFurther()
        {
            FilteringRule rule = FilteringRule.UpTo(50, 30);
            Assert.That(MotorcycleFiltering.MayPass(rule, 49f / 3.6f, false), Is.True);
            Assert.That(MotorcycleFiltering.MayPass(rule, 53f / 3.6f, false), Is.False);
            Assert.That(MotorcycleFiltering.MayPass(rule, 53f / 3.6f, true), Is.True, "it does not stop and start");
            Assert.That(MotorcycleFiltering.MayPass(rule, 60f / 3.6f, true), Is.False);
            Assert.That(MotorcycleFiltering.PassingSpeed(rule, 5f), Is.EqualTo(5f + 30f / 3.6f).Within(1e-4f));
        }

        [Test]
        public void BesideAndTakingAPlaceGoByTheTails()
        {
            Assert.That(MotorcycleFiltering.Beside(10f, 9f), Is.True);
            Assert.That(MotorcycleFiltering.Beside(9f, 9f), Is.False);
            Assert.That(MotorcycleFiltering.TakesPlace(9.1f, 9f), Is.True);
            Assert.That(MotorcycleFiltering.TakesPlace(9f, 9f), Is.False, "level: the order stays");
        }
    }
}
