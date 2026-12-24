using NUnit.Framework;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>Who rides a motorcycle (issue #926): the ruleset's share, picked by household and person, the same every time.</summary>
    public class MotorcycleRulesTests
    {
        [TearDown]
        public void Reset() => MotorcycleRules.Clear();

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
        public void TheShareGoesByTheRulesetsCountryElseTheMaps()
        {
            var byCountry = new System.Collections.Generic.Dictionary<string, int> { ["VN"] = 800, ["it"] = 50 };
            MotorcycleRules.Set(10, byCountry, string.Empty);
            Assert.That(MotorcycleRules.ShareFor("vn"), Is.EqualTo(800), "the map's country, any case");
            Assert.That(MotorcycleRules.ShareFor("IT"), Is.EqualTo(50));
            Assert.That(MotorcycleRules.ShareFor("DE"), Is.EqualTo(10), "the default elsewhere");
            Assert.That(MotorcycleRules.ShareFor(null), Is.EqualTo(10));
            MotorcycleRules.Set(10, byCountry, "it");
            Assert.That(MotorcycleRules.ShareFor("VN"), Is.EqualTo(50), "the ruleset's own country first");
            MotorcycleRules.Set(30, null, "FR");
            Assert.That(MotorcycleRules.ShareFor("VN"), Is.EqualTo(30), "one number for everywhere");
            MotorcycleRules.Clear();
            Assert.That(MotorcycleRules.ShareFor("VN"), Is.EqualTo(0));
        }

        [Test]
        public void OnlySmallLoadsGoByCouriersMotorcycleAndTheSameOnesEveryTime()
        {
            int riding = 0;
            const int Loads = 4000;
            for (int i = 0; i < Loads; i++)
            {
                var from = new Core.Economy.MapPoint(i * 7 - 9000, 40);
                var to = new Core.Economy.MapPoint(-i, i * 3);
                bool rides = Core.Transport.Deliveries.ByMotorcycle(60, from, to, 500);
                Assert.That(Core.Transport.Deliveries.ByMotorcycle(60, from, to, 500), Is.EqualTo(rides));
                Assert.That(Core.Transport.Deliveries.ByMotorcycle(101, from, to, 1000), Is.False, "too heavy for one");
                Assert.That(Core.Transport.Deliveries.ByMotorcycle(60, from, to, 0), Is.False);
                if (rides) riding++;
            }

            Assert.That(riding / (double)Loads, Is.EqualTo(0.5).Within(0.04));
            Assert.That(Core.Transport.Deliveries.PayloadKg(Core.Transport.DeliveryVehicle.Motorcycle), Is.EqualTo(100));
        }

        [Test]
        public void CouriersRideAtTheRidersShareUnlessTheRulesetSays()
        {
            MotorcycleRules.Set(300, null, null);
            Assert.That(MotorcycleRules.CourierSharePermille, Is.EqualTo(300));
            MotorcycleRules.SetTreatment(null, null, null, 50);
            Assert.That(MotorcycleRules.CourierSharePermille, Is.EqualTo(50));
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
