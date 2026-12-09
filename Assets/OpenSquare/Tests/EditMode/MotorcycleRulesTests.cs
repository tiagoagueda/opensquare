using NUnit.Framework;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>Who rides a motorcycle (issue #926): the ruleset's share, picked by household and person, the same every time.</summary>
    public class MotorcycleRulesTests
    {
        [TearDown]
        public void Reset() => MotorcycleRules.SharePermille = 0;

        [Test]
        public void NoShareNoMotorcycles()
        {
            for (uint h = 0; h < 2000; h++)
            {
                Assert.That(MotorcycleRules.Rides(0, h, h * 7UL), Is.False);
                Assert.That(MotorcycleRules.Rides(h, h * 7UL), Is.False, "none before a ruleset sets a share");
            }
        }

        [Test]
        public void TheShareRidesAndAlwaysTheSamePeople()
        {
            int riders = 0;
            const int People = 20000;
            for (int i = 0; i < People; i++)
            {
                uint household = (uint)(i / 3);
                ulong person = (ulong)i;
                bool rides = MotorcycleRules.Rides(600, household, person);
                Assert.That(MotorcycleRules.Rides(600, household, person), Is.EqualTo(rides), "the same person rides the same vehicle");
                if (rides) riders++;
            }

            Assert.That(riders / (double)People, Is.EqualTo(0.6).Within(0.02));
            Assert.That(MotorcycleRules.Rides(1000, 5, 9), Is.True, "all of them");
        }

        [Test]
        public void ALargerShareKeepsTheRidersOfASmallerOne()
        {
            for (uint h = 0; h < 3000; h++)
            {
                if (MotorcycleRules.Rides(200, h, h + 11UL))
                {
                    Assert.That(MotorcycleRules.Rides(500, h, h + 11UL), Is.True);
                }
            }
        }
    }
}
