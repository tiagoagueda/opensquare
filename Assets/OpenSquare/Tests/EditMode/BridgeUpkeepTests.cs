using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>Viaducts and bridges: their build time by structure and their upkeep, inspections and repairs (#153). Unity-free.</summary>
    public class BridgeUpkeepTests
    {
        /// <summary>A 200 m viaduct 12 m wide: 6 piers 10 m tall on dry ground.</summary>
        static BridgeQuantities Viaduct() => new BridgeQuantities
        {
            Count = 1,
            Length = 200,
            DeckArea = 2400,
            Piers = 6,
            PierMetres = 60,
        };

        [Test]
        public void ABridgeFromAnOlderSaveKeepsItsUpkeepRepairsAndRefund()
        {
            // Every span of an older save is its type's first design: what the game had before there were others (#1765).
            var upkeep = new BridgeUpkeep();
            BridgeRules rules = BridgeRules.Default();
            long[] yearly = { 2_000, 3_000, 4_500, 6_000, 8_000, 12_000, 10_000, 12_000 };
            double[] price = { 2_500, 3_800, 5_500, 7_000, 9_500, 12_000, 10_000, 13_000 };
            foreach (BridgeType type in (BridgeType[])Enum.GetValues(typeof(BridgeType)))
            {
                long usual = upkeep.UpkeepPerYearCents(type, 1, 0);
                Assert.That(usual, Is.EqualTo(yearly[(int)type]), type.ToString());
                Assert.That(rules.UpkeepCentsOf(type, default, usual), Is.EqualTo(usual), type.ToString());
                Assert.That(rules.LifeYearsOf(type, default, upkeep.LifeYears), Is.EqualTo(upkeep.LifeYears), type.ToString());
                Assert.That(rules.SetupDaysOf(type, default, 30), Is.EqualTo(30), type.ToString());
                Assert.That(upkeep.RepairCostCents(type, 1000, rules), Is.EqualTo((long)Math.Round(1000 * price[(int)type] * 12)), type.ToString());
            }

            // What comes back when it goes is a share of what was paid; where that is not known, of the road's own price, which has no bridge in it.
            var costs = new RoadCostRules();
            long paid = costs.DemolitionCents(1_000_000, -1, 5_000_000), unknown = costs.DemolitionCents(1_000_000, -1, -1);
            Assert.That(paid, Is.EqualTo(5_000_000L * costs.LaterRefundBp / 10_000 - 1_000_000L * costs.DemolitionBp / 10_000));
            Assert.That(unknown, Is.EqualTo(1_000_000L * costs.LaterRefundBp / 10_000 - 1_000_000L * costs.DemolitionBp / 10_000));
        }

        [Test]
        public void AViaductTakesItsSetUpPiersAndDeckWithTheDeckFollowingThePiers()
        {
            var rules = new RoadWorksRules();
            // Set-up 30; substructure 2 abutments × 6 + 6 piers × 5 + 60 m at 2 m a day = 72; deck 2400 m² at 60 = 40, half overlapping.
            Assert.That(rules.StructureDays(Viaduct()), Is.EqualTo(30 + 72 + 20).Within(1e-9));
            Assert.That(rules.StructureDays(default), Is.Zero);
        }

        [Test]
        public void TallerPiersPiersInWaterAndLongSpansTakeLonger()
        {
            var rules = new RoadWorksRules();
            double plain = rules.StructureDays(Viaduct());

            BridgeQuantities tall = Viaduct();
            tall.PierMetres = 240;
            Assert.That(rules.StructureDays(tall), Is.EqualTo(plain + 90).Within(1e-9), "180 m more of piers at 2 m a day");

            BridgeQuantities wet = Viaduct();
            wet.PiersInWater = 2;
            Assert.That(rules.StructureDays(wet), Is.EqualTo(plain + 50).Within(1e-9), "a cofferdam for each pier in water");

            BridgeQuantities suspension = Viaduct();
            suspension.LongSpanDeckArea = 2400;
            suspension.MainSpan = 150;
            suspension.Top = BridgeType.Suspension;
            Assert.That(rules.StructureDays(suspension), Is.GreaterThan(plain + 90), "its own set-up, a slower deck and the main span built out");
        }

        [Test]
        public void ADesignHasItsOwnSetUpUpkeepRepairsAndLife()
        {
            BridgeRules bridges = BridgeRules.Current;
            BridgeFormSpec panel = bridges.FormOf(BridgeType.Girder, BridgeForm.PanelBridge), covered = bridges.FormOf(BridgeType.Girder, BridgeForm.CoveredBridge);
            var works = new RoadWorksRules();
            BridgeQuantities girder = Viaduct(), quick = Viaduct();
            girder.Take(BridgeType.Girder, BridgeForm.Standard);
            quick.Take(BridgeType.Girder, BridgeForm.PanelBridge);
            Assert.That(works.StructureDays(girder) - works.StructureDays(quick), Is.EqualTo(works.StructureSetupDays[(int)BridgeType.Girder] - panel.SetupDays).Within(1e-9));

            var upkeep = new BridgeUpkeep();
            Assert.That(upkeep.UpkeepPerYearCents(BridgeType.Girder, 1_000, 0), Is.EqualTo(1_000 * upkeep.UpkeepPerSquareMetreYearCents[(int)BridgeType.Girder]));
            Assert.That(upkeep.UpkeepPerYearCents(BridgeType.Girder, 1_000, 0, BridgeForm.CoveredBridge), Is.EqualTo((long)Math.Round(bridges.CostOf(covered) * covered.UpkeepPercent) * 1_000));
            Assert.That(upkeep.RepairCostCents(BridgeType.Girder, 1_000, bridges, BridgeForm.CoveredBridge) / (double)upkeep.RepairCostCents(BridgeType.Girder, 1_000, bridges),
                Is.EqualTo(bridges.CostOf(covered) / bridges.CostOf(BridgeType.Girder)).Within(1e-3));

            BridgeCell plain = BridgeCell.New(0), timber = BridgeCell.New(0);
            upkeep.Age(ref plain, 3650, 1f);
            upkeep.Age(ref timber, 3650, 1f, bridges.LifeYearsOf(BridgeType.Viaduct, BridgeForm.TimberBeam, upkeep.LifeYears));
            Assert.That(timber.Decay, Is.EqualTo(10f / bridges.FormOf(BridgeType.Viaduct, BridgeForm.TimberBeam).LifeYears).Within(1e-3f));
            Assert.That(timber.Decay, Is.GreaterThan(plain.Decay));
        }

        [Test]
        public void ThePlainDesignsOfOldSavesCostAndLastAsTheyDid()
        {
            BridgeRules bridges = BridgeRules.Current;
            foreach (BridgeType type in (BridgeType[])Enum.GetValues(typeof(BridgeType)))
            {
                Assert.That(bridges.UpkeepCentsOf(type, BridgeForm.Standard, 1_234), Is.EqualTo(1_234), type.ToString());
                Assert.That(bridges.LifeYearsOf(type, BridgeForm.Standard, 77.0), Is.EqualTo(77.0), type.ToString());
                Assert.That(bridges.SetupDaysOf(type, BridgeForm.Standard, 55), Is.EqualTo(55), type.ToString());
            }
        }

        [Test]
        public void TheSiteIsSetUpForTheMostDemandingDesignWhicheverComesFirst()
        {
            BridgeQuantities frame = Viaduct(), plain = Viaduct();
            frame.Take(BridgeType.Viaduct, BridgeForm.RigidFrame);
            Assert.That((frame.Top, frame.TopForm), Is.EqualTo((BridgeType.Viaduct, BridgeForm.RigidFrame)), "a viaduct's design counts too");
            Assert.That((frame + plain).TopForm, Is.EqualTo(BridgeForm.RigidFrame));
            Assert.That((plain + frame).TopForm, Is.EqualTo(BridgeForm.RigidFrame));
            BridgeQuantities arch = Viaduct();
            arch.Take(BridgeType.Arch, BridgeForm.Standard);
            Assert.That(((frame + arch).Top, (frame + arch).TopForm), Is.EqualTo((BridgeType.Arch, BridgeForm.Standard)));
        }

        [Test]
        public void BuildDaysUseTheDesignedBridgesOverThePlainRate()
        {
            var rules = new RoadWorksRules();
            var road = new RoadBuildQuantities { Class = RoadClass.Local, Length = 400, Width = 12, StructureLength = 200 };
            int plain = rules.BuildDays(road);
            road.Structures = Viaduct();
            // 4 set-up, 200 m paved at 12 m (6 days), and the viaduct's 122 days.
            Assert.That(rules.BuildDays(road), Is.EqualTo(4 + 6 + 122));
            Assert.That(rules.BuildDays(road), Is.Not.EqualTo(plain));
        }

        [Test]
        public void TheDesignerReportsDeckPiersAndTheirHeight()
        {
            // Deck at 30 m over a valley at 10 m for 300 m: a viaduct on 20 m piers.
            var stations = new List<BridgeStation>();
            for (int k = 0; k <= 150; k++)
            {
                float x = k * 4f;
                stations.Add(new BridgeStation(x, 30f, x > 150f && x < 450f ? 10f : 29f));
            }

            BridgeDesign d = BridgeDesigner.Design(stations, null, 12f, BridgeStyle.Auto, BridgeRules.Default());
            BridgeQuantities q = d.Quantities;
            Assert.That(q.Count, Is.EqualTo(1));
            Assert.That(q.DeckArea, Is.EqualTo(d.Length * 12.0).Within(1.0));
            Assert.That(q.Piers, Is.EqualTo(d.Structures[0].Spans.Count - 1));
            Assert.That(q.Piers, Is.GreaterThan(3));
            Assert.That(q.PierMetres / q.Piers, Is.InRange(15.0, 21.0), "piers about 20 m tall where they stand in the valley");
            Assert.That(q.PiersInWater, Is.Zero);
            Assert.That(q.Top, Is.EqualTo(BridgeType.Viaduct));

            BridgeQuantities twice = q + q;
            Assert.That(twice.Count, Is.EqualTo(2));
            Assert.That(twice.DeckArea, Is.EqualTo(q.DeckArea * 2).Within(1e-6));
        }

        [Test]
        public void UpkeepGoesByDeckAreaTypeAndAge()
        {
            var upkeep = new BridgeUpkeep();
            long viaduct = upkeep.UpkeepPerYearCents(BridgeType.Viaduct, 1000, 0);
            Assert.That(viaduct, Is.EqualTo(1000 * 2_000));
            Assert.That(upkeep.UpkeepPerYearCents(BridgeType.Viaduct, 2000, 0), Is.EqualTo(2 * viaduct));
            Assert.That(upkeep.UpkeepPerYearCents(BridgeType.Suspension, 1000, 0), Is.GreaterThan(viaduct));
            Assert.That(upkeep.UpkeepPerYearCents(BridgeType.Viaduct, 1000, 25), Is.EqualTo(viaduct * 3 / 2), "half way to twice at 25 years");
            Assert.That(upkeep.UpkeepPerYearCents(BridgeType.Viaduct, 1000, 50), Is.EqualTo(2 * viaduct));
            Assert.That(upkeep.UpkeepPerYearCents(BridgeType.Viaduct, 1000, 90), Is.EqualTo(2 * viaduct), "no more after 50 years");
        }

        [Test]
        public void ABridgeIsInspectedEverySixYearsAndRepairedWhenAnInspectionFindsItWorn()
        {
            var upkeep = new BridgeUpkeep();
            var c = new BridgeCell { BuiltDay = 0, InspectedDay = 0 };
            Assert.That(upkeep.InspectionDue(c, 365 * 6 - 1), Is.False);
            Assert.That(upkeep.InspectionDue(c, 365 * 6), Is.True);

            // Six years old: sound enough.
            upkeep.Age(ref c, 365 * 6, 1f);
            Assert.That(BridgeUpkeep.Condition(c), Is.EqualTo(0.9f).Within(1e-4f));
            upkeep.Inspect(ref c, 365 * 6);
            Assert.That(c.RepairFound, Is.False);
            Assert.That(upkeep.InspectionDue(c, 365 * 6 + 1), Is.False);

            // Thirty years on, maintenance put off: worn, and repairs are called for.
            upkeep.Age(ref c, 365 * 24, 1.5f);
            upkeep.Inspect(ref c, 365 * 30);
            Assert.That(c.RepairFound, Is.True);
            Assert.That(upkeep.InspectionDue(c, 365 * 40), Is.False, "no inspection while repairs wait");

            c.Works = BridgeWorksKind.Repair;
            float decay = c.Decay;
            upkeep.Age(ref c, 100, 1f);
            Assert.That(c.Decay, Is.EqualTo(decay), "no decay while it is being repaired");

            BridgeUpkeep.Repaired(ref c, 365 * 31);
            Assert.That(BridgeUpkeep.Condition(c), Is.EqualTo(1f));
            Assert.That(c.RepairFound, Is.False);
            Assert.That(c.Works, Is.EqualTo(BridgeWorksKind.None));
            Assert.That(c.BuiltDay, Is.EqualTo(0), "its age stays");
        }

        [Test]
        public void InspectionsAndRepairsCostAndTakeTimeByDeck()
        {
            var upkeep = new BridgeUpkeep();
            Assert.That(upkeep.InspectionCostCents(2400), Is.EqualTo(2400 * 300));
            Assert.That(upkeep.InspectionDays(2400), Is.EqualTo(1));
            Assert.That(upkeep.InspectionDays(12_000), Is.EqualTo(3));

            BridgeRules rules = BridgeRules.Default();
            long viaduct = upkeep.RepairCostCents(BridgeType.Viaduct, 2400, rules);
            Assert.That(viaduct, Is.EqualTo((long)Math.Round(2400 * rules.CostOf(BridgeType.Viaduct) * 100 * 0.12)));
            Assert.That(upkeep.RepairCostCents(BridgeType.CableStayed, 2400, rules), Is.GreaterThan(viaduct));

            Assert.That(upkeep.RepairDays(2400, 0), Is.EqualTo(14 + 40));
            Assert.That(upkeep.RepairDays(2400, 2400), Is.EqualTo(14 + 80), "long spans take twice as long");
            Assert.That(BridgeUpkeep.MaxConcurrentRepairs(0), Is.EqualTo(1));
            Assert.That(BridgeUpkeep.MaxConcurrentRepairs(40), Is.EqualTo(3));
        }
    }
}
