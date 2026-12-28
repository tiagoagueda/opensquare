using NUnit.Framework;
using OpenSquare.Core.Farming;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>What deep flood water does to utility sites and crops (issue #1815): the rules, without a world.</summary>
    public class FloodSparesTests
    {
        const long Hour = 3_600_000L, Day = 24 * Hour;

        [Test]
        public void AUtilitySiteStopsInDeepWaterAndRunsAgainSomeDaysAfterIt()
        {
            var r = new FloodDamageRecord();
            Assert.That(FacilityFlood.Step(ref r, 1100, 0, out bool stopped), Is.False);
            Assert.That(stopped, Is.False, "it keeps running in shallow water");

            Assert.That(FacilityFlood.Step(ref r, 1200, Hour, out stopped), Is.True);
            Assert.That(stopped, Is.True);
            Assert.That(r.DamagePermille, Is.EqualTo(70));
            Assert.That(FacilityFlood.Step(ref r, 1200, 2 * Hour, out stopped), Is.False, "the same water is not charged twice");
            Assert.That(FacilityFlood.Step(ref r, 3000, 3 * Hour, out stopped), Is.True, "it rose");
            Assert.That(r.DamagePermille, Is.EqualTo(150));

            // The water goes: 3 + 15 days.
            Assert.That(FacilityFlood.Step(ref r, 0, 4 * Hour, out stopped), Is.False);
            Assert.That(stopped, Is.True, "still drying out");
            FacilityFlood.Step(ref r, 0, 3 * Hour + 18 * Day - 1, out stopped);
            Assert.That(stopped, Is.True);
            FacilityFlood.Step(ref r, 0, 3 * Hour + 18 * Day, out stopped);
            Assert.That(stopped, Is.False);
            Assert.That(r.ChargedDepthMm, Is.Zero, "the next flood is a new one");
        }

        [Test]
        public void DamageGrowsWithTheWaterAndStaysWithinTheWhole()
        {
            int last = 0;
            for (int mm = 0; mm <= 60_000; mm += 100)
            {
                int now = FacilityFlood.DamagePermille(mm);
                Assert.That(now, Is.InRange(last, 1000));
                last = now;
            }
        }

        [Test]
        public void WhatStandsInWaterIsNotHarmed()
        {
            foreach (string id in new[] { "power.substation", "power.gas_ccgt", "power.solar", "water.river_works", "water.treatment_works", "water.pump", "sewage.treatment_large" })
            {
                Assert.That(FacilityFlood.Harms(UtilityCatalog.Facility(id)), Is.True, id);
            }

            foreach (string id in new[] { "storm.outfall", "storm.basin", "water.tower", "power.wind_turbine", "power.large_hydro", "water.bulk_connection", "demand.homes" })
            {
                Assert.That(FacilityFlood.Harms(UtilityCatalog.Facility(id)), Is.False, id);
            }
        }

        [Test]
        public void CropsAreLostByDepthTimeAndWarmth()
        {
            int Four(CropKind crop, long mm, int deci) => CropFlood.LossPermille(crop, CropFlood.DepthPermille(mm), deci, 1000 * Day, 1004 * Day);
            Assert.That(Four(CropKind.Maize, 800, 250), Is.EqualTo(750), "four warm days under water");
            Assert.That(Four(CropKind.Maize, 800, 150), Is.EqualTo(500), "four cool days");
            Assert.That(Four(CropKind.WinterWheat, 800, 20), Is.EqualTo(125), "dormant in winter");
            Assert.That(Four(CropKind.Grass, 800, 250), Is.EqualTo(250), "grass bears more");
            Assert.That(Four(CropKind.Maize, 100, 250), Is.InRange(250, 350), "waterlogged ground");
            Assert.That(Four(CropKind.Maize, 30, 250), Is.Zero, "a puddle");
            Assert.That(CropFlood.LossPermille(CropKind.Maize, 1000, 250, 0, 30 * Day), Is.EqualTo(1000), "no more than all of it");
        }

        [Test]
        public void ShortStepsLoseTheSameAsLongOnes()
        {
            foreach (long start in new[] { 21_000 * Day, -2 * Day, -25_000 * Day })   // the 2020s, over New Year 1970, 1901
            {
                int sum = 0;
                for (int k = 0; k < 4 * 144; k++) sum += CropFlood.LossPermille(CropKind.Vegetables, 437, 180, start + k * Hour / 6, start + (k + 1) * Hour / 6);
                Assert.That(sum, Is.EqualTo(CropFlood.LossPermille(CropKind.Vegetables, 437, 180, start, start + 4 * Day)));
                Assert.That(sum, Is.InRange(217, 220));
            }
        }
    }
}
