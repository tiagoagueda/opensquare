using System;
using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Platform rules in plain code (#1383, #1384, #1385): the limit pattern, the general limits per kind, widths by the EU
    /// formula, stairs from the rise, crowding bands, regions that inherit and override single fields, price factors and
    /// part prices. The Lua side is in PlatformRulesetTests.
    /// </summary>
    public class PlatformRulesTests
    {
        GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Setup;
            PlatformRules.Current = null;
            PriceFactors.Current = null;
        }

        // ---- R1: the limit pattern ----------------------------------------------

        [Test]
        public void AMinimumWarnsBelowThePreferredValueAndRefusesBelowTheLimit()
        {
            Limit radius = Limit.AtLeast(500f, 160f);
            Assert.That(radius.Judge(800f).Verdict, Is.EqualTo(LimitVerdict.Ok));
            Assert.That(radius.Judge(500f).Verdict, Is.EqualTo(LimitVerdict.Ok), "at the preferred value is within it");
            Assert.That(radius.Judge(300f).Verdict, Is.EqualTo(LimitVerdict.Warn));
            Assert.That(radius.Judge(300f).Bound, Is.EqualTo(500f));
            Assert.That(radius.Judge(160f).Verdict, Is.EqualTo(LimitVerdict.Warn), "at the limit is within it");
            Judgement refused = radius.Judge(150f, "Tighter than preferred", "Too tight");
            Assert.That(refused.IsRefused, Is.True);
            Assert.That(refused.Reason, Is.EqualTo("Too tight"));
            Assert.That(refused.Bound, Is.EqualTo(160f));
            Assert.That(radius.Judge(float.PositiveInfinity).IsOk, Is.True, "straight track");
            Assert.That(radius.Judge(float.NaN).IsRefused, Is.True);
        }

        [Test]
        public void AMaximumWarnsAboveThePreferredValueAndRefusesAboveTheLimit()
        {
            Limit grade = Limit.AtMost(0.01f, 0.04f);
            Assert.That(grade.Judge(0f).IsOk, Is.True);
            Assert.That(grade.Judge(0.02f).IsWarning, Is.True);
            Assert.That(grade.Judge(0.02f).Reason, Is.EqualTo(Limit.PastPreferred));
            Assert.That(grade.Judge(0.05f).IsRefused, Is.True);
            Assert.That(grade.Judge(0.05f).Reason, Is.EqualTo(Limit.PastLimit));
            Assert.That(Limit.AtMost(0f, 0f).Judge(0f).IsOk, Is.True, "level is a usable limit (maglev)");
            Assert.That(Limit.AtMost(0f, 0f).Judge(0.001f).IsRefused, Is.True);
        }

        [Test]
        public void APreferredValueOnTheWrongSideOfTheLimitMovesToIt()
        {
            Assert.That(Limit.AtLeast(100f, 160f).Preferred, Is.EqualTo(160f));
            Assert.That(Limit.AtMost(0.05f, 0.04f).Preferred, Is.EqualTo(0.04f));
        }

        [Test]
        public void NoLimitPassesEverythingAndTheStricterOfTwoWins()
        {
            Assert.That(Limit.None.Judge(1e30f).IsOk, Is.True);
            Assert.That(Limit.None.IsNone, Is.True);
            Limit track = Limit.AtLeast(500f, 160f), vehicle = Limit.AtLeast(300f, 200f);
            Limit both = Limit.Stricter(track, vehicle);
            Assert.That(both.Preferred, Is.EqualTo(500f));
            Assert.That(both.Hard, Is.EqualTo(200f));
            Assert.Throws<ArgumentException>(() => Limit.Stricter(track, Limit.AtMost(1f, 2f)));
            Judgement warn = new Judgement(LimitVerdict.Warn, "w", 1f, 2f), refuse = new Judgement(LimitVerdict.Refuse, "r", 1f, 2f);
            Assert.That(Judgement.Worst(warn, refuse).Reason, Is.EqualTo("r"));
            Assert.That(Judgement.Worst(Judgement.Ok, warn).Reason, Is.EqualTo("w"));
        }

        // ---- R2: the general limits --------------------------------------------

        [Test]
        public void EveryKindHasRulesAndAKey()
        {
            PlatformRules rules = PlatformRules.Default();
            foreach (PlatformKind kind in PlatformKinds.All)
            {
                Assert.That(rules.Kind(kind), Is.Not.Null, kind.ToString());
                Assert.That(PlatformKinds.TryParse(PlatformKinds.Key(kind), out PlatformKind back) && back == kind, Is.True, kind.ToString());
                PlatformKindRules k = rules.Kind(kind);
                Assert.That(k.SidePreferredWidth, Is.GreaterThanOrEqualTo(k.SideMinWidth), kind.ToString());
                Assert.That(k.IslandPreferredWidth, Is.GreaterThanOrEqualTo(k.IslandMinWidth), kind.ToString());
                Assert.That(k.HeightsFromVehicle || k.HeightsMm.Length > 0, Is.True, kind + " has heights");
            }

            Assert.That(PlatformKinds.TryParse("trolleybus", out _), Is.False);
        }

        [Test]
        public void TheGeneralLimitsFollowTheIssueTable()
        {
            PlatformRules rules = PlatformRules.Default();
            Limit heavy = rules.Kind(PlatformKind.Heavy).RadiusLimit();
            Assert.That(heavy.Preferred, Is.EqualTo(500f));
            Assert.That(heavy.Hard, Is.EqualTo(160f));
            Assert.That(rules.Kind(PlatformKind.Heavy).GradeLimit().Hard, Is.EqualTo(0.04f), "Ōtani's 40 ‰, decided");
            Assert.That(rules.Kind(PlatformKind.Metro).GradeLimit().Preferred, Is.EqualTo(0.002f));
            Assert.That(rules.Kind(PlatformKind.HighSpeed).RadiusLimit().Hard, Is.EqualTo(300f));
            Assert.That(rules.Kind(PlatformKind.Maglev).RadiusLimit().Hard, Is.EqualTo(400f), "one set for every maglev, the stricter");
            Assert.That(rules.Kind(PlatformKind.Maglev).GradeLimit().Judge(0.001f).IsRefused, Is.True, "maglev platforms are level");
            Assert.That(rules.Kind(PlatformKind.Tram).RadiusLimit().Judge(500f).IsWarning, Is.True, "straight preferred: any curve warns");
            Assert.That(rules.Kind(PlatformKind.Tram).RadiusLimit().Judge(70f).IsRefused, Is.True);
            Assert.That(rules.Kind(PlatformKind.Funicular).RadiusLimit().IsNone && rules.Kind(PlatformKind.Funicular).GradeLimit().IsNone, Is.True);
            Assert.That(rules.Kind(PlatformKind.Rack).GradeLimit().IsNone, Is.True, "the rack line's own grade");
            Assert.That(rules.Kind(PlatformKind.Rack).RadiusLimit().Hard, Is.EqualTo(80f));
            Assert.That(rules.Kind(PlatformKind.Commuter).CantLimit().Hard, Is.EqualTo(110f));
            Assert.That(rules.Kind(PlatformKind.Bus).CantLimit().IsNone, Is.True);
        }

        [Test]
        public void TheParkingGradeWarnsWhileDrawingAndRefusesALineEndingThere()
        {
            PlatformKindRules heavy = PlatformRules.Default().Kind(PlatformKind.Heavy);
            Assert.That(heavy.ParkingGradeLimit(drawing: true).Judge(0.01f).IsWarning, Is.True);
            Assert.That(heavy.ParkingGradeLimit(drawing: false).Judge(0.01f).IsRefused, Is.True);
            Assert.That(heavy.ParkingGradeLimit(drawing: false).Judge(0.002f).IsOk, Is.True);
        }

        [Test]
        public void ShortCarsAndScreenDoorsChangeTheRadiusLimit()
        {
            PlatformKindRules metro = PlatformRules.Default().Kind(PlatformKind.Metro);
            metro.ShortCarLength = 18f;
            metro.ShortCarMinRadius = 100f;
            Assert.That(metro.RadiusLimit(longestCarMetres: 17f).Hard, Is.EqualTo(100f));
            Assert.That(metro.RadiusLimit(longestCarMetres: 20f).Hard, Is.EqualTo(130f));
            Assert.That(metro.RadiusLimit(screenDoors: true).Hard, Is.EqualTo(1000f), "screen doors need a straighter platform");
            metro.Straight = StraightRule.Required;
            Assert.That(metro.RadiusLimit().Judge(5000f).IsRefused, Is.True);
            Assert.That(metro.RadiusLimit().Judge(float.PositiveInfinity).IsOk, Is.True);
        }

        [Test]
        public void MainLineWidthsFollowTheEuFormulaWithA06MetreDangerZoneOutsideTheEu()
        {
            PlatformRules rules = PlatformRules.Default();
            Limit side = rules.WidthLimit(PlatformKind.Heavy, island: false, speedKmh: 200f);
            Assert.That(side.Hard, Is.EqualTo(2.2f).Within(1e-5), "0.6 + 1.6");
            Assert.That(side.Preferred, Is.EqualTo(3f));
            Assert.That(rules.WidthLimit(PlatformKind.Heavy, island: true).Hard, Is.EqualTo(2.8f).Within(1e-5), "two danger zones");
            Assert.That(rules.EndWidth(PlatformKind.Commuter, island: false), Is.EqualTo(1.5f).Within(1e-5), "0.9 + 0.6");
            Assert.That(rules.WidthLimit(PlatformKind.Metro, island: true).Hard, Is.EqualTo(3f), "metro uses the kind table (A9)");
            Assert.That(rules.WidthLimit(PlatformKind.Metro, island: false).Judge(2.5f).IsWarning, Is.True);
        }

        [Test]
        public void ADangerZoneBySpeedWidensFastPlatforms()
        {
            PlatformRules rules = PlatformRules.Default();
            rules.DangerZone = new[] { (120f, 0.6f), (140f, 0.8f), (160f, 1.1f), (250f, 1.4f) };
            rules.DangerZoneMixed = new[] { (90f, 0.6f), (100f, 0.8f), (140f, 1.0f), (160f, 1.1f), (250f, 1.4f) };
            Assert.That(rules.DangerZoneAt(100f), Is.EqualTo(0.6f));
            Assert.That(rules.DangerZoneAt(100f, mixedTraffic: true), Is.EqualTo(0.8f));
            Assert.That(rules.DangerZoneAt(160f), Is.EqualTo(1.1f));
            Assert.That(rules.DangerZoneAt(320f), Is.EqualTo(1.4f), "above the last speed, the last");
            Assert.That(rules.WidthLimit(PlatformKind.HighSpeed, island: true, speedKmh: 160f).Hard, Is.EqualTo(3.8f).Within(1e-5), "Spain's 160 km/h island");
        }

        [Test]
        public void ClearWidthsAreTwoMetresBesideLargeObstaclesAndOneBesideSmall()
        {
            PlatformRules rules = PlatformRules.Default();
            Assert.That(rules.ClearWidth(PlatformKind.Commuter, ObstacleClass.Large), Is.EqualTo(2f));
            Assert.That(rules.ClearWidth(PlatformKind.Commuter, ObstacleClass.Small), Is.EqualTo(1f));
            Assert.That(rules.ClearWidth(PlatformKind.Commuter, ObstacleClass.None), Is.EqualTo(0f));
            Assert.That(rules.ClearWidth(PlatformKind.Metro, ObstacleClass.Large, screenDoors: true), Is.EqualTo(1.2f));
            PlatformKindRules k = rules.Kind(PlatformKind.Commuter);
            k.ClearFromDangerZone = true;
            k.ClearLarge = 1.2f;
            Assert.That(rules.ClearWidth(PlatformKind.Commuter, ObstacleClass.Large), Is.EqualTo(1.8f).Within(1e-5), "EU: 1.2 m beyond a 0.6 m danger zone");
        }

        [Test]
        public void FootCrossingsAreRefusedAbove160AndOnKindsThatForbidThem()
        {
            PlatformRules rules = PlatformRules.Default();
            Assert.That(rules.JudgeFootCrossing(PlatformKind.Heavy, 160f).IsOk, Is.True);
            Assert.That(rules.JudgeFootCrossing(PlatformKind.Heavy, 161f).IsRefused, Is.True);
            Assert.That(rules.JudgeFootCrossing(PlatformKind.Metro, 40f).IsRefused, Is.True);
            Assert.That(rules.JudgeFootCrossing(PlatformKind.Metro, 40f).Reason, Is.EqualTo(PlatformRules.NoFootCrossings));
        }

        [Test]
        public void AFootCrossingWarnsAtLeast20SecondsAndNeverLessThanTheWalkAcross()
        {
            FootCrossingRules rules = PlatformRules.Default().FootCrossing;
            Assert.That(rules.WarningLimit(8f).Hard, Is.EqualTo(20f), "8 m at 1 m/s + 2 s is under 20 s");
            Assert.That(rules.WarningLimit(30f).Hard, Is.EqualTo(32f));
            Assert.That(rules.WarningLimit(16f, stepFree: true).Hard, Is.EqualTo(22f), "0.8 m/s at a step-free station");
            Assert.That(rules.WarningLimit(8f, gates: true).Hard, Is.EqualTo(25f));
            Assert.That(rules.WarningLimit(8f).Judge(18f).IsRefused, Is.True);
            rules.PreferredWarning = 30f;
            Assert.That(rules.WarningLimit(8f).Judge(25f).IsWarning, Is.True, "Japan prefers 30 s");
        }

        [Test]
        public void StairsRunFromTheirRisePlusTwoAndAHalfMetresAtEachEnd()
        {
            StairRules stairs = PlatformRules.Default().Stairs;
            float rise = stairs.FootbridgeRise(6.0f, 0.76f);
            Assert.That(rise, Is.EqualTo(6.14f).Within(1e-4), "6 m clearance + 0.9 m deck − 0.76 m platform");
            Assert.That(stairs.Steps(rise), Is.EqualTo(41));
            Assert.That(stairs.Run(rise), Is.EqualTo(15.2f).Within(1e-4), "40 goings and 2 landings, the research's 15.2 m");
            Assert.That(stairs.Length(rise), Is.EqualTo(20.2f).Within(1e-4));
            Assert.That(stairs.UnderpassDrop(0.76f), Is.EqualTo(4.56f).Within(1e-4));
            Assert.That(stairs.Run(stairs.UnderpassDrop(0.76f)), Is.EqualTo(10.6f).Within(1e-4), "31 steps, 2 flights");
            Assert.That(stairs.EscalatorLength(6.1f), Is.EqualTo(7.11f + 1.7321f * 6.1f + 5f).Within(1e-3));
            Assert.That(stairs.Length(0f), Is.EqualTo(0f));
        }

        [Test]
        public void RampsAreAtMostOneInTwelveWithLandings()
        {
            RampRules ramp = PlatformRules.Default().Ramp;
            Assert.That(ramp.GradeLimit().Judge(0.06f).IsWarning, Is.True);
            Assert.That(ramp.GradeLimit().Judge(0.09f).IsRefused, Is.True);
            Assert.That(ramp.Length(0.5f), Is.EqualTo(6f).Within(1e-4), "no landing under 10 m");
            Assert.That(ramp.Length(1.0f), Is.EqualTo(12f + 1.5f).Within(1e-4));
        }

        [Test]
        public void CrowdingFollowsTheNetworkRailBands()
        {
            CrowdingRules c = PlatformRules.Default().Crowding;
            Assert.That(c.Band(1.0f), Is.EqualTo(CrowdingBand.Comfortable));
            Assert.That(c.Band(0.93f), Is.EqualTo(CrowdingBand.Comfortable));
            Assert.That(c.Band(0.6f), Is.EqualTo(CrowdingBand.Slower));
            Assert.That(c.Band(0.3f), Is.EqualTo(CrowdingBand.Crowded));
            Assert.That(c.Band(0.2f), Is.EqualTo(CrowdingBand.Full));
            Assert.That(c.ExtraBoardingSeconds(CrowdingBand.Comfortable), Is.EqualTo(0f));
            // 100 m by 3 m, 300 waiting: 105 of them on 75 m².
            Assert.That(c.BusiestSpace(300f, 300f), Is.EqualTo(75f / 105f).Within(1e-4));
            Assert.That(c.BusiestSpace(300f, 0f), Is.EqualTo(float.PositiveInfinity));
        }

        [Test]
        public void ANewPlatformTakesTheAllowedHeightNearestItsVehicles()
        {
            PlatformRules rules = PlatformRules.Default();
            PlatformKindRules heavy = rules.Kind(PlatformKind.Heavy);
            Assert.That(heavy.DefaultHeight(), Is.EqualTo(760));
            Assert.That(heavy.DefaultHeight(new[] { 1150, 1150, 600 }), Is.EqualTo(1100));
            Assert.That(rules.Kind(PlatformKind.Maglev).DefaultHeight(new[] { 1000 }), Is.EqualTo(1000), "no standard: the vehicle's floor");
            heavy.LegacyHeightsMm = new[] { 840 };
            Assert.That(heavy.AllowsHeight(840), Is.False);
            Assert.That(heavy.AllowsHeight(840, legacy: true), Is.True);
            Assert.That(rules.StepFree.StepLimit().Judge(40f).IsOk, Is.True);
            Assert.That(rules.StepFree.OnboardAssist, Is.True, "crews deploy a ramp everywhere");
            rules.StepFree.VerticalMm = 16;
            rules.StepFree.LegacyExtraMm = 38;
            Assert.That(rules.StepFree.StepLimit().Judge(40f).IsRefused, Is.True, "USA");
            Assert.That(rules.StepFree.StepLimit(legacy: true).Judge(40f).IsOk, Is.True, "USA, legacy +38 mm");
        }

        [Test]
        public void AStopBerthsAsManyVehiclesAsFitWithTheirGaps()
        {
            StreetStopRules stops = PlatformRules.Default().StreetStops;
            Assert.That(stops.Berths(40f, 18f), Is.EqualTo(2));
            Assert.That(stops.Berths(10f, 18f), Is.EqualTo(1));
            Assert.That(stops.Berths(65f, 12f), Is.EqualTo(4));
        }

        // ---- R2: regions ---------------------------------------------------------

        static RuleEdit Edit(PlatformKind? kind, string key, RuleValue v) =>
            new RuleEdit(kind, kind.HasValue ? PlatformRules.KindField(key) : PlatformRules.SectionField(string.Empty, key), v);

        static PlatformRules WithRegions()
        {
            PlatformRules rules = PlatformRules.Default();
            rules.SetRegions(new[]
            {
                new PlatformRegion
                {
                    Key = "eu", Countries = new[] { "DE", "ES", "PT" },
                    Edits =
                    {
                        Edit(PlatformKind.Heavy, "min_radius", RuleValue.Of(300.0)),
                        Edit(null, "danger_zone", RuleValue.Of(new[] { (120f, 0.6f), (160f, 1.1f), (250f, 1.4f) })),
                    },
                },
                new PlatformRegion
                {
                    Key = "spain", Countries = new[] { "XS" }, Inherits = "eu",
                    Edits = { Edit(PlatformKind.Heavy, "heights", RuleValue.Of(new[] { 680, 760, 550 })) },
                },
                new PlatformRegion
                {
                    Key = "sub", Countries = new[] { "XT" }, Inherits = "spain",
                    Edits = { Edit(PlatformKind.Heavy, "min_radius", RuleValue.Of(250.0)) },
                },
            });
            return rules;
        }

        [Test]
        public void ARegionOverridesSingleFieldsAndInheritsItsParent()
        {
            PlatformRules rules = WithRegions();
            PlatformRules eu = rules.ForCountry("pt");
            Assert.That(eu.Region, Is.EqualTo("eu"));
            Assert.That(eu.Kind(PlatformKind.Heavy).MinRadius, Is.EqualTo(300f));
            Assert.That(eu.Kind(PlatformKind.Heavy).PreferredMinRadius, Is.EqualTo(500f), "every other field keeps the default");
            Assert.That(eu.DangerZoneAt(160f), Is.EqualTo(1.1f));
            PlatformRules spain = rules.ForCountry("XS");
            Assert.That(spain.Kind(PlatformKind.Heavy).MinRadius, Is.EqualTo(300f), "from eu");
            Assert.That(spain.Kind(PlatformKind.Heavy).DefaultHeight(), Is.EqualTo(680));
            Assert.That(rules.ForCountry("XT").Kind(PlatformKind.Heavy).MinRadius, Is.EqualTo(250f), "the child's own field wins");
            Assert.That(rules.ForCountry("XT").Kind(PlatformKind.Heavy).DefaultHeight(), Is.EqualTo(680), "the grandparent chain");
            Assert.That(rules.ForCountry("US"), Is.SameAs(rules), "no region: the rules as they are");
            Assert.That(rules.Kind(PlatformKind.Heavy).MinRadius, Is.EqualTo(160f), "a region never changes the rules it came from");
        }

        [Test]
        public void TheGameTakesTheRegionOfItsRailCountry()
        {
            PlatformRules.Current = WithRegions();
            Assert.That(PlatformRules.Current.Kind(PlatformKind.Heavy).MinRadius, Is.EqualTo(160f), "no country");
            GameSetup.Current.RailCountry = "ES";
            Assert.That(PlatformRules.Current.Region, Is.EqualTo("eu"));
            Assert.That(PlatformRules.Current.Kind(PlatformKind.Heavy).MinRadius, Is.EqualTo(300f));
            GameSetup.Current.RailCountry = "JP";
            Assert.That(PlatformRules.Current.Region, Is.EqualTo(string.Empty));
        }

        [Test]
        public void BadRegionsAreRefused()
        {
            PlatformRules rules = PlatformRules.Default();
            Assert.Throws<ArgumentException>(() => rules.SetRegions(new[] { new PlatformRegion { Key = "a", Inherits = "b" } }), "unknown parent");
            Assert.Throws<ArgumentException>(() => rules.SetRegions(new[]
            {
                new PlatformRegion { Key = "a", Inherits = "b" }, new PlatformRegion { Key = "b", Inherits = "a" },
            }), "a loop");
            Assert.Throws<ArgumentException>(() => rules.SetRegions(new[]
            {
                new PlatformRegion { Key = "a", Countries = new[] { "PT" } }, new PlatformRegion { Key = "b", Countries = new[] { "PT" } },
            }), "a country in two regions");
        }

        [Test]
        public void AnEditOutOfRangeOrOfTheWrongKindIsRefused()
        {
            Assert.Throws<ArgumentException>(() => Edit(PlatformKind.Heavy, "max_grade", RuleValue.Of(0.9)));
            Assert.Throws<ArgumentException>(() => Edit(PlatformKind.Heavy, "straight", RuleValue.Of("curvy")));
            Assert.Throws<ArgumentException>(() => Edit(PlatformKind.Heavy, "heights", RuleValue.Of("tall")));
            Assert.Throws<ArgumentException>(() => Edit(PlatformKind.Heavy, "heights", RuleValue.Of(new[] { 760, 760 })));
            Assert.Throws<ArgumentException>(() => Edit(PlatformKind.Heavy, "max_cant", RuleValue.Of(10.5)));
            Assert.Throws<ArgumentException>(() => new RuleEdit(null, PlatformRules.KindField("min_radius"), RuleValue.Of(1.0)), "a kind field needs its kind");
            Assert.That(PlatformRules.KindField("no_such_field"), Is.Null);
            Assert.That(PlatformRules.SectionField("step_free", "vertical"), Is.Not.Null);
            Assert.That(PlatformRules.SectionField("nowhere", "vertical"), Is.Null);
        }

        [Test]
        public void HeightsFromTheVehicleTakeTheWordVehicle()
        {
            PlatformRules rules = PlatformRules.Default();
            new RuleEdit(PlatformKind.Heavy, PlatformRules.KindField("heights"), RuleValue.Of("vehicle")).Apply(rules);
            Assert.That(rules.Kind(PlatformKind.Heavy).HeightsFromVehicle, Is.True);
            Assert.That(rules.Kind(PlatformKind.Heavy).AllowsHeight(1234), Is.True);
        }

        // ---- R3: price factors and part prices -------------------------------------

        [Test]
        public void PriceFactorsSplitCivilWorksFromEquipment()
        {
            var f = new PriceFactors { CivilBp = 13_500, EquipmentBp = 11_000 };
            Assert.That(f.Apply(100_000, 0), Is.EqualTo(135_000));
            Assert.That(f.Apply(100_000, 10_000), Is.EqualTo(110_000));
            Assert.That(f.Apply(100_000, 6_000), Is.EqualTo(40_000 * 135 / 100 + 60_000 * 110 / 100));
            Assert.That(f.Of(CostFamily.Signalling), Is.EqualTo(13_500), "signalling follows civil (X7)");
            Assert.That(f.Of(CostFamily.VehicleMaintenance), Is.EqualTo(12_250), "maintenance the mean of both");
            Assert.That(f.Apply(100_000, 10_000, CostFamily.Signalling), Is.EqualTo(110_000), "the equipment share still takes the equipment factor");
            Assert.That(new PriceFactors().Apply(12_345, 5_000), Is.EqualTo(12_345), "EU level: unchanged");
            Assert.That(PriceFactors.PriceYear, Is.EqualTo(2024));
        }

        [Test]
        public void APriceRegionInheritsAndTheGameTakesItsCountrys()
        {
            var f = new PriceFactors();
            f.SetRegions(new[]
            {
                new PriceRegion { Key = "us", Countries = new[] { "US" }, CivilBp = 16_000, EquipmentBp = 12_000 },
                new PriceRegion { Key = "canada", Countries = new[] { "CA" }, Inherits = "us", CivilBp = 14_000 },
            });
            Assert.That(f.ForCountry("CA").CivilBp, Is.EqualTo(14_000));
            Assert.That(f.ForCountry("CA").EquipmentBp, Is.EqualTo(12_000), "from us");
            Assert.That(f.ForCountry("FR"), Is.SameAs(f));
            PriceFactors.Current = f;
            GameSetup.Current.RailCountry = "US";
            Assert.That(PriceFactors.Current.Region, Is.EqualTo("us"));
            Assert.That(PriceFactors.Current.CivilBp, Is.EqualTo(16_000));
            Assert.Throws<ArgumentException>(() => f.SetRegions(new[] { new PriceRegion { Key = "x", Inherits = "y" } }));
        }

        [Test]
        public void EveryPartIsPricedAndLiftsAreMostlyEquipment()
        {
            StationPartCosts station = StationPartCosts.Default();
            Assert.That(station.Keys.Count, Is.GreaterThanOrEqualTo(30));
            foreach (string key in new[] { "stairs", "escalator", "lift", "ramp", "footbridge", "underpass", "foot_crossing", "concourse", "building", "street_entrance", "canopy", "bench", "end_barrier", "mini_high", "airlock", "ticket_gate", "validator", "screen_doors_half", "screen_doors_full" })
            {
                Assert.That(station.Has(key), Is.True, key);
            }

            PartCost lift = station.Part(StationPartKeys.Lift);
            Assert.That(lift.BaseCents(new PartMeasure(rise: 6f)), Is.EqualTo((350_000 + 6 * 60_000) * 100L));
            Assert.That(lift.Obstacle, Is.EqualTo(ObstacleClass.Large));
            var uk = new PriceFactors { CivilBp = 13_500, EquipmentBp = 11_000 };
            long ukLift = lift.PriceCents(new PartMeasure(rise: 6f), uk);
            Assert.That(ukLift, Is.EqualTo(71_000_000L * 4 / 10 * 135 / 100 + 71_000_000L * 6 / 10 * 110 / 100));
            Assert.That(lift.UpkeepCentsPerYear(ukLift, new PriceFactors()), Is.EqualTo(1_500_000), "€15 000 a year");
            Assert.That(station.Part(StationPartKeys.Bench).Obstacle, Is.EqualTo(ObstacleClass.Small));
            Assert.Throws<System.Collections.Generic.KeyNotFoundException>(() => station.Part("kiosk"));

            StreetStopCosts street = StreetStopCosts.Default();
            Assert.That(street.Part(StreetStopKeys.TramStopSignal).FixedCents, Is.EqualTo(4_000_000), "€40 k (T1)");
            Assert.That(street.Part(StreetStopKeys.Pole).FixedCents, Is.EqualTo(200_000), "as today's bus stop");
        }

        [Test]
        public void APlatformCostsItsEdgeAndDeckByItsHeight()
        {
            StationPartCosts station = StationPartCosts.Default();
            Assert.That(station.HeightFactorBp(550), Is.EqualTo(10_000));
            Assert.That(station.HeightFactorBp(760), Is.EqualTo(11_500));
            Assert.That(station.HeightFactorBp(200), Is.EqualTo(6_000));
            Assert.That(station.HeightFactorBp(1250), Is.EqualTo(13_000));
            Assert.That(station.HeightFactorBp(655), Is.EqualTo(10_750));
            // The research's small station: 160 m by 3.5 m at 760 mm, 160 × (2 500 + 3 500) × 1.15 = €1.104 M.
            Assert.That(station.PlatformCents(160f, 3.5f, 760, new PriceFactors()), Is.EqualTo(110_400_000));
        }

        [Test]
        public void SignallingCarriesTheDesignAndLiveLineMarkups()
        {
            SignallingCosts s = SignallingCosts.Default();
            var eu = new PriceFactors();
            Assert.That(s.ItemCents(SignallingKeys.PointEnd, PartMeasure.One, liveLine: false, eu), Is.EqualTo(30_000_000), "€250 k + 20 % design");
            Assert.That(s.ItemCents(SignallingKeys.PointEnd, PartMeasure.One, liveLine: true, eu), Is.EqualTo(37_500_000), "+30 % on a live line");
            var india = new PriceFactors { CivilBp = 3_000, EquipmentBp = 6_000 };
            Assert.That(s.ItemCents(SignallingKeys.PointEnd, PartMeasure.One, liveLine: false, india), Is.EqualTo(9_000_000), "the civil factor (X7)");
            Assert.That(s.TurnoutTrackFactorBp, Is.EqualTo(25_000), "X5");
            Assert.That(s.TurnoutUpkeepBp, Is.EqualTo(300), "S5");
            Assert.That(s.Part(SignallingKeys.LevelCrossingHalf).FixedCents, Is.EqualTo(35_000_000), "S7");
            Assert.That(s.Part(SignallingKeys.Cbtc).PerMetreCents, Is.EqualTo(75_000), "S4");
        }

        [Test]
        public void NoiseFallsWithDistanceAndDuty()
        {
            var bell = new PartCost { NoiseDb = 100f, DutyBp = 1_000 };
            Assert.That(bell.AverageNoiseDb, Is.EqualTo(90f).Within(1e-4));
            float r55 = bell.NoiseRadius(55f), r45 = bell.NoiseRadius(45f);
            Assert.That(r55, Is.GreaterThan(5f));
            Assert.That(r45, Is.GreaterThan(r55));
            double At(double r) => 90.0 - 10.0 * Math.Log10(2.0 * Math.PI * r * r) - 0.04 * r;
            Assert.That(At(r55), Is.EqualTo(55.0).Within(0.01));
            Assert.That(new PartCost().NoiseRadius(45f), Is.EqualTo(0f));
            // The research's gantry crane: 100 dB(A) reaches 55 dB at about 56 m.
            Assert.That(new PartCost { NoiseDb = 100f }.NoiseRadius(55f), Is.EqualTo(56f).Within(3f));
        }

        [Test]
        public void ClonesAreDeep()
        {
            PlatformRules rules = PlatformRules.Default();
            PlatformRules copy = rules.Clone();
            copy.Kind(PlatformKind.Heavy).HeightsMm[0] = 1;
            copy.StepFree.VerticalMm = 1;
            Assert.That(rules.Kind(PlatformKind.Heavy).HeightsMm[0], Is.EqualTo(760));
            Assert.That(rules.StepFree.VerticalMm, Is.EqualTo(50));
            StationPartCosts parts = StationPartCosts.Default(), partsCopy = parts.Clone();
            partsCopy.Part(StationPartKeys.Lift).FixedCents = 1;
            Assert.That(parts.Part(StationPartKeys.Lift).FixedCents, Is.EqualTo(35_000_000));
        }
    }
}
