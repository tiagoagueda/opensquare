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
            Assert.That(FacilityFlood.Step(ref r, FloodSite.Substation, 1218, 0, out bool stopped), Is.False);
            Assert.That(stopped, Is.False, "it keeps running in shallow water");

            Assert.That(FacilityFlood.Step(ref r, FloodSite.Substation, 1219, Hour, out stopped), Is.True);
            Assert.That(stopped, Is.True);
            Assert.That(r.DamagePermille, Is.EqualTo(70));
            Assert.That(FacilityFlood.Step(ref r, FloodSite.Substation, 1219, 2 * Hour, out stopped), Is.False, "the same water is not charged twice");
            Assert.That(FacilityFlood.Step(ref r, FloodSite.Substation, 3048, 3 * Hour, out stopped), Is.True, "it rose");
            Assert.That(r.DamagePermille, Is.EqualTo(150));

            // The water goes: 3 + 15 days.
            Assert.That(FacilityFlood.Step(ref r, FloodSite.Substation, 0, 4 * Hour, out stopped), Is.False);
            Assert.That(stopped, Is.True, "still drying out");
            FacilityFlood.Step(ref r, FloodSite.Substation, 0, 3 * Hour + 18 * Day - 1, out stopped);
            Assert.That(stopped, Is.True);
            FacilityFlood.Step(ref r, FloodSite.Substation, 0, 3 * Hour + 18 * Day, out stopped);
            Assert.That(stopped, Is.False);
            Assert.That(r.ChargedDepthMm, Is.Zero, "the next flood is a new one");
        }

        [Test]
        public void DamageGrowsWithTheWaterAndStaysWithinTheWhole()
        {
            foreach (FloodSite site in System.Enum.GetValues(typeof(FloodSite)))
            {
                int last = 0;
                for (int mm = 0; mm <= 60_000; mm += 50)
                {
                    int now = FacilityFlood.DamagePermille(site, mm);
                    Assert.That(now, Is.InRange(last, 400), site + " at " + mm);
                    last = now;
                }

                Assert.That(last, Is.EqualTo(FacilityFlood.DamagePermille(site, 3048)), "no more above 10 ft");
            }
        }

        [TestCase(FloodSite.Substation, 1219, 70, 150)]
        [TestCase(FloodSite.PowerPlant, 1219, 100, 300)]
        [TestCase(FloodSite.ClosedWorks, 1219, 150, 400)]
        [TestCase(FloodSite.OpenWorks, 300, 170, 400)]
        public void EachKindOfSiteHasItsOwnFigures(FloodSite site, int stopMm, int atFourFeet, int atTenFeet)
        {
            Assert.That(FacilityFlood.StopMm(site), Is.EqualTo(stopMm));
            Assert.That(FacilityFlood.DamagePermille(site, stopMm - 1), Is.Zero);
            Assert.That(FacilityFlood.DamagePermille(site, 1219), Is.EqualTo(atFourFeet).Within(1));
            Assert.That(FacilityFlood.DamagePermille(site, 3048), Is.EqualTo(atTenFeet));
        }

        [Test]
        public void OpenWorksFollowTheManualsCurveFootByFoot()
        {
            // Hazus Flood Model Technical Manual 5.1, figure 10-1.
            int[] percent = { 0, 5, 8, 10, 17, 24, 30, 30, 30, 30, 40 };
            for (int foot = 1; foot < percent.Length; foot++)
            {
                Assert.That(FacilityFlood.DamagePermille(FloodSite.OpenWorks, (long)System.Math.Round(foot * 304.8)), Is.EqualTo(percent[foot] * 10).Within(1), foot + " ft");
            }

            Assert.That(FacilityFlood.DamagePermille(FloodSite.OpenWorks, 1676), Is.EqualTo(270).Within(1), "equation 10-2: 27 % at 5.5 ft");
        }

        [TestCase("power.substation", FloodSite.Substation)]
        [TestCase("power.grid_hv", FloodSite.Substation)]
        [TestCase("power.transformer", FloodSite.Substation)]
        [TestCase("fibre.exchange", FloodSite.Substation)]
        [TestCase("gas.city_gate", FloodSite.Substation)]
        [TestCase("power.nuclear", FloodSite.PowerPlant)]
        [TestCase("power.solar", FloodSite.PowerPlant)]
        [TestCase("heat.boiler_plant", FloodSite.PowerPlant)]
        [TestCase("water.treatment_works", FloodSite.OpenWorks)]
        [TestCase("water.river_works", FloodSite.OpenWorks)]
        [TestCase("sewage.treatment_small", FloodSite.OpenWorks)]
        [TestCase("sewage.treatment_large", FloodSite.OpenWorks)]
        [TestCase("water.river_intake", FloodSite.ClosedWorks)]
        [TestCase("water.lake_intake", FloodSite.ClosedWorks)]
        [TestCase("water.desalination", FloodSite.ClosedWorks)]
        [TestCase("water.well", FloodSite.ClosedWorks)]
        [TestCase("water.pump", FloodSite.ClosedWorks)]
        [TestCase("sewage.lift", FloodSite.ClosedWorks)]
        [TestCase("storm.pump", FloodSite.ClosedWorks)]
        public void EachFacilityTakesTheFiguresOfWhatStandsOnIt(string id, FloodSite site) =>
            Assert.That(FacilityFlood.SiteOf(UtilityCatalog.Facility(id)), Is.EqualTo(site));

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
