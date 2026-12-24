using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Scripting;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The <c>platforms</c>, <c>price_factors</c>, <c>station_part_costs</c>, <c>street_stop_costs</c> and
    /// <c>signalling_costs</c> tables in the rulesets (#1384, #1385, #1386): the shipped values are the code's,
    /// regions and countries resolve, and bad tables are refused. Unity only (Lua); the rules themselves are
    /// tested in <see cref="PlatformRulesTests"/>.
    /// </summary>
    public class PlatformRulesetTests
    {
        GameSetup m_Setup;

        static SimClock Clock() => SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6));

        static Ruleset LoadShipped(string packageId)
        {
            using ModPackage package = ModPackage.Open(Path.Combine(Application.streamingAssetsPath, "Packages", packageId));
            return Ruleset.Load(package, package.Manifest.Rulesets[0], Clock());
        }

        static Ruleset Read(string tables) => Ruleset.FromSource("a.mod", "return { id = 'x', " + tables + " }", "r.lua", Clock());

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
        }

        [TearDown]
        public void TearDown()
        {
            Rules.Clear();
            GameSetup.Current = m_Setup;
            PlatformRules.Current = null;
            PriceFactors.Current = null;
            StationPartCosts.Current = null;
            StreetStopCosts.Current = null;
            SignallingCosts.Current = null;
        }

        /// <summary>Every field of a and b alike, floats within a millionth; regions left out.</summary>
        static void Same(object a, object b, string path, List<string> diffs)
        {
            if (a == null || b == null)
            {
                if (!ReferenceEquals(a, b)) diffs.Add(path + ": null");
                return;
            }

            Type t = a.GetType();
            if (a is float fa)
            {
                float fb = (float)b;
                if (!fa.Equals(fb) && Math.Abs(fa - fb) > 1e-5f * Math.Max(1f, Math.Abs(fa))) diffs.Add($"{path}: {fa} and {fb}");
                return;
            }

            if (t.IsPrimitive || t.IsEnum || a is string)
            {
                if (!a.Equals(b)) diffs.Add($"{path}: {a} and {b}");
                return;
            }

            if (a is IList la)
            {
                IList lb = (IList)b;
                if (la.Count != lb.Count)
                {
                    diffs.Add($"{path}: {la.Count} entries and {lb.Count}");
                    return;
                }

                for (int i = 0; i < la.Count; i++) Same(la[i], lb[i], $"{path}[{i}]", diffs);
                return;
            }

            BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            if (a is PartCostTable ta)
            {
                // The parts by key (the dictionary itself counts its edits); then the table's own settings.
                PartCostTable tb = (PartCostTable)b;
                Same(new List<string>(ta.Keys), new List<string>(tb.Keys), path + ".Keys", diffs);
                foreach (string key in ta.Keys)
                {
                    if (tb.Has(key)) Same(ta.Part(key), tb.Part(key), $"{path}.{key}", diffs);
                }

                fields |= BindingFlags.DeclaredOnly;
            }

            foreach (FieldInfo f in t.GetFields(fields))
            {
                if (f.Name.Contains("Region")) continue;
                Same(f.GetValue(a), f.GetValue(b), path + "." + f.Name, diffs);
            }
        }

        static void AssertSame(object read, object code, string what)
        {
            var diffs = new List<string>();
            Same(read, code, what, diffs);
            Assert.That(diffs, Is.Empty, string.Join("\n", diffs));
        }

        [Test]
        public void TheShippedDefaultsAreTheCodes()
        {
            using Ruleset core = LoadShipped("core.rules");
            AssertSame(core.Platforms, PlatformRules.Default(), "platforms");
            AssertSame(core.StationPartCosts, StationPartCosts.Default(), "station_part_costs");
            AssertSame(core.StreetStopCosts, StreetStopCosts.Default(), "street_stop_costs");
            AssertSame(core.SignallingCosts, SignallingCosts.Default(), "signalling_costs");
            AssertSame(core.StationStaff, new StationStaffRules(), "station_staff"); // #1377
            Assert.That(core.PriceFactors.CivilBp, Is.EqualTo(10_000));
            Assert.That(core.PriceFactors.EquipmentBp, Is.EqualTo(10_000));
        }

        [Test]
        public void AStationStaffTableSetsItsFieldsAndRefusesBadOnes()
        {
            using Ruleset r = Read("station_staff = { fte_hours = 1900, cleaning = 'contract', open_before_first = 15, skills = { basic = 500, skilled = 300, professional = 150, expert = 50 }, cooling = 2.5 }");
            Assert.That(r.StationStaff.FteHours, Is.EqualTo(1900));
            Assert.That(r.StationStaff.ContractCleaning, Is.True);
            Assert.That(r.StationStaff.OpenBeforeFirstMinutes, Is.EqualTo(15));
            Assert.That(r.StationStaff.SkillsMilli, Is.EqualTo(new[] { 500, 300, 150, 50 }));
            Assert.That(r.StationStaff.CoolingFactorBp, Is.EqualTo(25_000));
            Assert.That(r.StationStaff.CleaningM2PerPostOpen, Is.EqualTo(new StationStaffRules().CleaningM2PerPostOpen), "fields left out keep the code's");
            Assert.That(() => Read("station_staff = { skills = { basic = 500 } }"), Throws.Exception, "a mix that does not add up to 1000");
            Assert.That(() => Read("station_staff = { cleaning = 'maybe' }"), Throws.Exception);
            Assert.That(() => Read("station_staff = { staff = 3 }"), Throws.Exception, "unknown entry");
        }

        [Test]
        public void CoreRulesResolvesEachCountrysRegion()
        {
            using Ruleset core = LoadShipped("core.rules");
            PlatformRules rules = core.Platforms;

            PlatformRules spain = rules.ForCountry("ES");
            Assert.That(spain.Region, Is.EqualTo("spain"));
            Assert.That(spain.Kind(PlatformKind.Commuter).HeightsMm, Is.EqualTo(new[] { 680, 760, 550 }));
            Assert.That(spain.Kind(PlatformKind.Heavy).MinRadius, Is.EqualTo(300f), "from the EU");
            Assert.That(spain.Kind(PlatformKind.Heavy).ClearLarge, Is.EqualTo(1.2f).Within(1e-5));
            Assert.That(spain.DangerZoneAt(200f), Is.EqualTo(1.4f).Within(1e-5));
            Assert.That(spain.DangerZoneAt(100f), Is.EqualTo(0.6f).Within(1e-5));
            Assert.That(spain.DangerZoneAt(100f, mixedTraffic: true), Is.EqualTo(0.8f).Within(1e-5));
            Assert.That(rules.ForCountry("IT").Region, Is.EqualTo("eu"));

            PlatformRules uk = rules.ForCountry("GB");
            Assert.That(uk.Kind(PlatformKind.Heavy).EuFormula, Is.False);
            Assert.That(uk.Kind(PlatformKind.Heavy).SideMinWidth, Is.EqualTo(2.5f).Within(1e-5));
            Assert.That(uk.Kind(PlatformKind.Heavy).HeightsMm, Is.EqualTo(new[] { 915 }));
            Assert.That(uk.FootCrossing.MaxSpeedKmh, Is.EqualTo(165f));
            Assert.That(uk.StepFree.OnboardAssist, Is.True);
            foreach (string c in new[] { "ES", "IT", "US", "JP", "CN", "IN", "BR", "ZZ" })
            {
                Assert.That(rules.ForCountry(c).StepFree.OnboardAssist, Is.True, c + ": crews deploy a ramp everywhere");
            }

            PlatformRules us = rules.ForCountry("US");
            Assert.That(us.StepFree.VerticalMm, Is.EqualTo(16));
            Assert.That(us.StepFree.HorizontalMm, Is.EqualTo(76));
            Assert.That(us.StepFree.LegacyExtraMm, Is.EqualTo(38));
            Assert.That(us.Kind(PlatformKind.LightRail).FollowStreet, Is.True);

            PlatformRules canada = rules.ForCountry("CA");
            Assert.That(canada.StepFree.VerticalMm, Is.EqualTo(16), "inherits the US");
            Assert.That(canada.Kind(PlatformKind.LightRail).FollowStreet, Is.False);

            PlatformRules japan = rules.ForCountry("JP");
            Assert.That(japan.StepFree.VerticalMm, Is.EqualTo(30));
            Assert.That(japan.StepFree.HorizontalMm, Is.EqualTo(70));
            Assert.That(japan.Kind(PlatformKind.Metro).MinRadius, Is.EqualTo(400f));
            Assert.That(japan.Kind(PlatformKind.Metro).RadiusLimit(17f).Hard, Is.EqualTo(300f), "short cars");
            Assert.That(japan.FootCrossing.PreferredWarning, Is.EqualTo(30f));

            Assert.That(rules.ForCountry("ZZ").Region, Is.Empty, "no region: the general values");
            Assert.That(rules.ForCountry("ZZ").DangerZoneAt(300f), Is.EqualTo(0.6f).Within(1e-5));
        }

        [TestCase("IT", 15f, 1.5f)]
        [TestCase("DE", 15f, 1.2f)]
        [TestCase("ES", 15f, 1.8f)]
        [TestCase("PT", 15f, 1.2f)]
        [TestCase("FR", 15f, 1.4f)]
        [TestCase("GB", 20f, 2f)]
        [TestCase("JP", 5f, 1.5f)]
        [TestCase("CN", 30f, 1.5f)]
        [TestCase("IN", 15f, 1.2f)]
        [TestCase("KR", 15f, 1.2f)]
        [TestCase("US", 3f, 0.915f)]
        [TestCase("CA", 3f, 1.5f)]
        [TestCase("AU", 20f, 1.2f)]
        [TestCase("BR", 5f, 1.2f)]
        [TestCase("ZZ", 15f, 1.5f)]
        public void CoreRulesSetsEachRegionsStopLineDistanceAndRampWidth(string country, float stopLine, float ramp)
        {
            // #1563; the sources are in docs/RULESETS.md.
            using Ruleset core = LoadShipped("core.rules");
            StreetStopRules stops = core.Platforms.ForCountry(country).StreetStops;
            Assert.That(stops.StopLineDistance, Is.EqualTo(stopLine).Within(1e-4f));
            Assert.That(stops.RampWidth, Is.EqualTo(ramp).Within(1e-4f));
            Assert.That(stops.BerthGap, Is.EqualTo(3f).Within(1e-4f), "the rest stays the general rules'");
        }

        [TestCase("core.rules-portugal", 1.2f)]
        [TestCase("core.rules-france", 1.4f)]
        public void CountryRulesetsCarryTheirOwnRampWidth(string packageId, float ramp)
        {
            using Ruleset ruleset = LoadShipped(packageId);
            Assert.That(ruleset.Platforms.StreetStops.RampWidth, Is.EqualTo(ramp).Within(1e-4f));
            Assert.That(ruleset.Platforms.StreetStops.StopLineDistance, Is.EqualTo(15f).Within(1e-4f));
        }

        [Test]
        public void CoreRulesPricesByRegion()
        {
            using Ruleset core = LoadShipped("core.rules");
            Assert.That(core.PriceFactors.ForCountry("PT").CivilBp, Is.EqualTo(8_500));
            Assert.That(core.PriceFactors.ForCountry("PT").EquipmentBp, Is.EqualTo(10_000));
            Assert.That(core.PriceFactors.ForCountry("GB").CivilBp, Is.EqualTo(13_500));
            Assert.That(core.PriceFactors.ForCountry("US").EquipmentBp, Is.EqualTo(12_000));
            Assert.That(core.PriceFactors.ForCountry("IN").CivilBp, Is.EqualTo(3_000));
            Assert.That(core.PriceFactors.ForCountry("BR").CivilBp, Is.EqualTo(5_500));
            Assert.That(core.PriceFactors.ForCountry("FR").CivilBp, Is.EqualTo(10_000));
            Assert.That(core.StationPartCosts.Has(StationPartKeys.Lift), Is.True);
            Assert.That(core.StreetStopCosts.Has(StreetStopKeys.Shelter), Is.True);
            Assert.That(core.SignallingCosts.Has(SignallingKeys.Cbtc), Is.True);
        }

        [TestCase("core.rules-portugal", "PT", 900, 8_500)]
        [TestCase("core.rules-france", "FR", 920, 10_000)]
        public void CountryRulesetsCarryTheirOwnPlatforms(string packageId, string country, int commuterHeight, int civilBp)
        {
            using Ruleset ruleset = LoadShipped(packageId);
            Assert.That(ruleset.Platforms.Kind(PlatformKind.Commuter).HeightsMm[0], Is.EqualTo(commuterHeight));
            Assert.That(ruleset.Platforms.Kind(PlatformKind.Heavy).MinRadius, Is.EqualTo(300f), "the EU's");
            Assert.That(ruleset.Platforms.DangerZoneAt(200f), Is.EqualTo(1.4f).Within(1e-5));
            Assert.That(ruleset.Platforms.StepFree.OnboardAssist, Is.True);
            Assert.That(ruleset.PriceFactors.ForCountry(country).CivilBp, Is.EqualTo(civilBp));
        }

        [Test]
        public void ARulesetSetsFieldsAndRegions()
        {
            using Ruleset r = Read(
                "platforms = { walkway = 2.0, danger_zone = { [100] = 0.5, [200] = 1.5 }, metro = { min_radius = 500, heights = 'vehicle' }, " +
                "step_free = { vertical = 40 }, " +
                "regions = { north = { countries = { 'xa' }, tram = { foot_crossings = false } }, far = { countries = { 'XB' }, inherits = 'north', bus = { max_grade = 0.07 } } } }, " +
                "price_factors = { civil = 1.2, regions = { north = { countries = { 'XA' }, equipment = 0.9 } } }, " +
                "station_part_costs = { lift = { cost = 500000 }, height_factors = { [550] = 1.0, [1000] = 1.4 } }, " +
                "street_stop_costs = { shelter = { cost = 9000, noise = 0 } }, " +
                "signalling_costs = { cbtc = { per_m = 800 }, design_markup = 0.25 }");
            PlatformRules p = r.Platforms;
            Assert.That(p.Walkway, Is.EqualTo(2f).Within(1e-5));
            Assert.That(p.DangerZoneAt(150f), Is.EqualTo(1.5f).Within(1e-5));
            Assert.That(p.Kind(PlatformKind.Metro).MinRadius, Is.EqualTo(500f));
            Assert.That(p.Kind(PlatformKind.Metro).HeightsFromVehicle, Is.True);
            Assert.That(p.StepFree.VerticalMm, Is.EqualTo(40));
            Assert.That(p.Kind(PlatformKind.Heavy).MinRadius, Is.EqualTo(PlatformRules.Default().Kind(PlatformKind.Heavy).MinRadius), "fields left out keep the code's");
            Assert.That(p.ForCountry("XA").Kind(PlatformKind.Tram).FootCrossings, Is.False, "countries are cleaned");
            Assert.That(p.ForCountry("XB").Kind(PlatformKind.Tram).FootCrossings, Is.False, "inherited");
            Assert.That(p.ForCountry("XB").Kind(PlatformKind.Bus).MaxGrade, Is.EqualTo(0.07f).Within(1e-5));
            Assert.That(r.PriceFactors.CivilBp, Is.EqualTo(12_000));
            Assert.That(r.PriceFactors.ForCountry("XA").CivilBp, Is.EqualTo(12_000), "inherits the table's");
            Assert.That(r.PriceFactors.ForCountry("XA").EquipmentBp, Is.EqualTo(9_000));
            Assert.That(r.StationPartCosts.Part(StationPartKeys.Lift).FixedCents, Is.EqualTo(50_000_000L));
            Assert.That(r.StationPartCosts.Part(StationPartKeys.Lift).EquipmentShareBp, Is.EqualTo(StationPartCosts.Default().Part(StationPartKeys.Lift).EquipmentShareBp));
            Assert.That(r.StationPartCosts.HeightFactorBp(1000), Is.EqualTo(14_000));
            Assert.That(r.StreetStopCosts.Part(StreetStopKeys.Shelter).FixedCents, Is.EqualTo(900_000L));
            Assert.That(r.SignallingCosts.Part(SignallingKeys.Cbtc).PerMetreCents, Is.EqualTo(80_000L));
            Assert.That(r.SignallingCosts.DesignMarkupBp, Is.EqualTo(2_500));
        }

        [Test]
        public void UndergroundBoxSizesComeFromTheRuleset()
        {
            using Ruleset core = LoadShipped("core.rules");
            Assert.That(core.Platforms.Kind(PlatformKind.Metro).BoxDepth, Is.EqualTo(12f));
            Assert.That(core.Platforms.Kind(PlatformKind.Metro).BoxExtraWidth, Is.EqualTo(6f));
            Assert.That(core.Platforms.Kind(PlatformKind.HighSpeed).BoxDepth, Is.EqualTo(15f));
            Assert.That(core.Platforms.Kind(PlatformKind.Heavy).BoxExtraWidth, Is.EqualTo(7.5f).Within(1e-5));
            using Ruleset portugal = LoadShipped("core.rules-portugal");
            Assert.That(portugal.Platforms.Kind(PlatformKind.Metro).BoxDepth, Is.EqualTo(14f), "Lisbon's concourse over the platforms");
            using Ruleset france = LoadShipped("core.rules-france");
            Assert.That(france.Platforms.Kind(PlatformKind.Metro).BoxDepth, Is.EqualTo(10f), "Paris just under the street");
            using Ruleset r = Read("platforms = { metro = { box_depth = 18, box_extra_width = 9.5 } }");
            Assert.That(r.Platforms.Kind(PlatformKind.Metro).BoxDepth, Is.EqualTo(18f));
            Assert.That(r.Platforms.Kind(PlatformKind.Metro).BoxExtraWidth, Is.EqualTo(9.5f));
            Assert.That(StationBox.For(PlatformKind.Metro, 100f, 4f, r.Platforms).Depth, Is.EqualTo(18f), "the box takes it");
        }

        /// <summary>#1519: full-time hours a year by country, and the country rulesets' own.</summary>
        [Test]
        public void StationStaffHoursFollowTheRegion()
        {
            using Ruleset core = LoadShipped("core.rules");
            Assert.That(core.StationStaff.ForCountry("GB").FteHours, Is.EqualTo(1700));
            Assert.That(core.StationStaff.ForCountry("FR").FteHours, Is.EqualTo(1550));
            Assert.That(core.StationStaff.ForCountry("BR").FteHours, Is.EqualTo(2050));
            Assert.That(core.StationStaff.ForCountry("IT").FteHours, Is.EqualTo(1650), "in no region");
            using Ruleset portugal = LoadShipped("core.rules-portugal");
            Assert.That(portugal.StationStaff.ForCountry("PT").FteHours, Is.EqualTo(1700));
            using Ruleset france = LoadShipped("core.rules-france");
            Assert.That(france.StationStaff.ForCountry("FR").FteHours, Is.EqualTo(1550));
            using Ruleset america = LoadShipped("core.rules-north-america");
            Assert.That(america.StationStaff.ForCountry("US").FteHours, Is.EqualTo(1850));
            Assert.That(america.StationStaff.ForCountry("CA").FteHours, Is.EqualTo(1800));
        }

        [TestCase("station_staff = { regions = { a = { fte_hours = 1700 } } }", "a staff region without countries")]
        [TestCase("station_staff = { regions = { a = { countries = { 'XA' }, wages = 2 } } }", "an unknown staff region field")]
        [TestCase("station_staff = { regions = { a = { countries = { 'XA' }, fte_hours = 5 } } }", "hours out of range")]
        [TestCase("station_staff = { regions = { a = { countries = { 'XA' } }, b = { countries = { 'XA' } } } }", "a country in two staff regions")]
        [TestCase("platforms = { metro = { box_depth = 1 } }", "a box too shallow to hold a platform")]
        [TestCase("platforms = { metro = { box_extra_width = -1 } }", "a box narrower than its platform")]
        [TestCase("platforms = { wakway = 2 }", "an unknown field")]
        [TestCase("platforms = { trolley = { min_radius = 100 } }", "an unknown kind")]
        [TestCase("platforms = { metro = { min_radus = 100 } }", "an unknown kind field")]
        [TestCase("platforms = { metro = { min_radius = -5 } }", "out of range")]
        [TestCase("platforms = { metro = { straight = 'sometimes' } }", "an unknown word")]
        [TestCase("platforms = { metro = { heights = { 900, 900 } } }", "a height twice")]
        [TestCase("platforms = { metro = { heights = 'train' } }", "heights neither millimetres nor vehicle")]
        [TestCase("platforms = { step_free = { vertical = 1.5 } }", "millimetres not whole")]
        [TestCase("platforms = { step_free = { gap = 1 } }", "an unknown section field")]
        [TestCase("platforms = { regions = { a = { tram = { max_grade = 0.1 } } } }", "a region without countries")]
        [TestCase("platforms = { regions = { a = { countries = { 'XA' } }, b = { countries = { 'XA' } } } }", "a country in two regions")]
        [TestCase("platforms = { regions = { a = { countries = { 'XA' }, inherits = 'b' }, b = { countries = { 'XB' }, inherits = 'a' } } }", "an inherit loop")]
        [TestCase("platforms = { regions = { a = { countries = { 'XA' }, inherits = 'nowhere' } } }", "an unknown parent")]
        [TestCase("platforms = { regions = { a = { countries = { 'XA' }, colour = 'red' } } }", "an unknown region field")]
        [TestCase("price_factors = { civl = 1 }", "an unknown price factor")]
        [TestCase("price_factors = { regions = { a = { civil = 2 } } }", "a price region without countries")]
        [TestCase("price_factors = { regions = { a = { countries = { 'XA' }, inherits = 'a' } } }", "a price region inheriting itself")]
        [TestCase("station_part_costs = { hovercraft_pad = { cost = 1 } }", "an unknown part")]
        [TestCase("station_part_costs = { lift = { price = 1 } }", "an unknown part field")]
        [TestCase("station_part_costs = { lift = { cost = -1 } }", "a negative price")]
        [TestCase("street_stop_costs = { shelter = { obstacle = 'huge' } }", "an unknown obstacle")]
        [TestCase("signalling_costs = { cbtc = { per_metre = 1 } }", "an unknown signalling field")]
        [TestCase("signalling_costs = { design_markup = 20 }", "a markup out of range")]
        public void BadTablesAreRefused(string tables, string why)
        {
            Assert.Throws<ScriptException>(() => Read(tables).Dispose(), why);
        }

        [Test]
        public void ActivatingARulesetSetsTheRulesByRailCountry()
        {
            Rules.Activate(LoadShipped("core.rules"), false);
            GameSetup.Current.RailCountry = "GB";
            Assert.That(PlatformRules.Current.Region, Is.EqualTo("uk"));
            Assert.That(PlatformRules.Current.Kind(PlatformKind.Heavy).HeightsMm, Is.EqualTo(new[] { 915 }));
            Assert.That(PriceFactors.Current.CivilBp, Is.EqualTo(13_500));
            GameSetup.Current.RailCountry = "JP";
            Assert.That(PlatformRules.Current.StepFree.VerticalMm, Is.EqualTo(30), "follows the rail country");
            Assert.That(StationPartCosts.Current.Has(StationPartKeys.Lift), Is.True);
            Assert.That(SignallingCosts.Current.Has(SignallingKeys.Cbtc), Is.True);
            Assert.That(StreetStopCosts.Current.Has(StreetStopKeys.Shelter), Is.True);
            Rules.Clear();
            Assert.That(PlatformRules.Current.Regions, Is.Empty, "cleared: the code's defaults");
        }
    }
}
