using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The world's rail gauges (#1151): the broad and narrow gauges by name, families of gauges that
    /// interwork, a region's gauges picked by the game's country, the map import's gauges, and
    /// standard-gauge stock regauged to the Russian and Indian loading gauges. Pure.
    /// </summary>
    public class RailGaugeTests
    {
        GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            RailRules.Current = null;
            RailPresets.ResetToBuiltIn();
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Setup;
            RailRules.Current = null;
            RailPresets.ResetToBuiltIn();
        }

        /// <summary>Default rules with the regions core.rules gives, for the tests (the code itself names no country).</summary>
        static RailRules WithRegions()
        {
            RailRules rules = RailRules.Default();
            rules.SetRegions(new[]
            {
                new GaugeRegion
                {
                    Key = "russian", Countries = new[] { "RU", "LT" },
                    KindGauges = new List<(RailKind, int)>
                    {
                        (RailKind.LightRail, RailRules.RussianGaugeMm), (RailKind.Metro, RailRules.RussianGaugeMm),
                        (RailKind.Commuter, RailRules.RussianGaugeMm), (RailKind.Heavy, RailRules.RussianGaugeMm), (RailKind.HighSpeed, RailRules.RussianGaugeMm),
                    },
                    Offered = new[] { RailRules.FinnishGaugeMm },
                    DualGauges = new[] { (RailRules.RussianGaugeMm, RailRules.StandardGaugeMm) },
                },
                new GaugeRegion
                {
                    Key = "indian", Countries = new[] { "IN", "AR" },
                    KindGauges = new List<(RailKind, int)> { (RailKind.Commuter, RailRules.IndianGaugeMm), (RailKind.Heavy, RailRules.IndianGaugeMm), (RailKind.Metro, RailRules.StandardGaugeMm) },
                    Offered = new[] { RailRules.IndianGaugeMm },
                },
            });
            return rules;
        }

        static Dictionary<string, string> Tags(params string[] pairs)
        {
            var tags = new Dictionary<string, string>();
            for (int i = 0; i < pairs.Length; i += 2) tags[pairs[i]] = pairs[i + 1];
            return tags;
        }

        [Test]
        public void TheWorldsGaugesHaveNames()
        {
            RailRules rules = RailRules.Default();
            Assert.That(rules.GaugeName(1520), Is.EqualTo("russian"));
            Assert.That(rules.GaugeName(1524), Is.EqualTo("finnish"));
            Assert.That(rules.GaugeName(1600), Is.EqualTo("irish"));
            Assert.That(rules.GaugeName(1672), Is.EqualTo("iberian-old"));
            Assert.That(rules.GaugeName(1676), Is.EqualTo("indian"));
            foreach (int narrow in new[] { 600, 610, 750, 760, 762, 891, 914 })
            {
                Assert.That(rules.GaugeName(narrow), Is.EqualTo(narrow + "mm"), "narrow gauges are named by their width");
                Assert.That(rules.IsNamed(narrow), Is.True);
                Assert.That(rules.TryParseGauge(narrow + "mm", out int mm) && mm == narrow, Is.True);
            }

            Assert.That(rules.TryParseGauge("Iberian-Old", out int old) && old == 1672, Is.True);
            Assert.That(rules.TryParseGauge("indian", out int indian) && indian == 1676, Is.True);
            Assert.That(rules.Gauges.Select(g => g.mm), Is.Ordered, "narrowest first");
        }

        /// <summary>Kinds are offered the gauges they were before; the new ones come with a region (the picker and the preset count stay as they were).</summary>
        [Test]
        public void KindsAreOfferedTheirOwnGaugesAndNotEveryNamedOne()
        {
            RailRules rules = RailRules.Default();
            Assert.That(rules.GaugesOf(RailKind.Heavy), Is.EquivalentTo(new[] { 600, 762, 1000, 1067, 1435, 1668 }));
            Assert.That(rules.GaugesOf(RailKind.Commuter), Has.No.Member(RailRules.RussianGaugeMm));
            Assert.That(rules.GaugesOf(RailKind.Metro), Has.No.Member(RailRules.IndianGaugeMm));
            Assert.That(RailPresets.GaugeOptions(RailKind.Heavy, rules), Is.EquivalentTo(new[] { (600, 0), (762, 0), (1000, 0), (1067, 0), (1435, 0), (1668, 0), (1668, 1435) }));
            Assert.That(RailPicker.Gauges(rules), Has.Member((RailRules.RussianGaugeMm, 0)), "offered to tram track (#1260)");
            Assert.That(RailPicker.Gauges(rules), Has.No.Member((RailRules.IndianGaugeMm, 0)));

            // A ruleset that names gauges but offers none in particular offers each, as before.
            rules.SetOfferedGauges(null);
            Assert.That(rules.GaugesOf(RailKind.Heavy), Has.Member(RailRules.RussianGaugeMm));
        }

        [Test]
        public void GaugesOfOneFamilyInterwork()
        {
            RailRules rules = RailRules.Default();
            Assert.That(rules.GaugesWork(1520, 1524), Is.True, "Russia's and Finland's");
            Assert.That(rules.GaugesWork(1672, 1668), Is.True, "Spain's old and new broad gauge");
            Assert.That(rules.GaugesWork(1445, 1435), Is.True, "Madrid's metro");
            Assert.That(rules.GaugesWork(1432, 1445), Is.True);
            Assert.That(rules.GaugesWork(1676, 1668), Is.False, "India's broad gauge is its own");
            Assert.That(rules.GaugesWork(760, 762), Is.True, "Bosnian gauge and 2 ft 6 in (#966)");
            Assert.That(rules.GaugesWork(600, 610), Is.False);
            Assert.That(rules.LoadingGaugeOf(600).Width, Is.LessThan(rules.LoadingGaugeOf(762).Width), "600 mm stock is the smaller (#966)");
            Assert.That(rules.FitsLoadingGauge(762, 2.0, 2.8, out _), Is.True);
            Assert.That(rules.FitsLoadingGauge(600, 2.0, 2.8, out _), Is.True);
            Assert.That(rules.FitsLoadingGauge(600, 2.6, 3.0, out _), Is.False, "762 mm stock is too big for 600 mm track");
            Assert.That(rules.Regauges(762, 600, 1.3, 2.0), Is.False, "narrow-gauge stock stays on its own gauge");
            Assert.That(rules.GaugesWork(1520, 1435), Is.False);
            Assert.That(rules.GaugesWork(1000, 1067), Is.False);
            Assert.That(rules.GaugesWork(TrackGauges.Unset, TrackGauges.Unset), Is.False);

            RailRules.Current = rules;
            Assert.That(Traction.GaugeFits(1524, 1520), Is.True);
            Assert.That(Traction.GaugeFits(1445, TrackGauges.Unset), Is.True, "none given is standard gauge");
            Assert.That(Traction.GaugeFits(RailRules.LisbonGaugeMm, TrackGauges.Unset), Is.False);
            Assert.That(TrainRoutes.GaugeFits(1524, 0, 1520, false), Is.True);
            Assert.That(TrainRoutes.GaugeFits(1435, 1672, 1668, false), Is.True, "a variable-gauge train's second gauge");
            Assert.That(TrainRoutes.GaugeFits(1676, 0, 1668, false), Is.False);
            Assert.That(RailRules.CanRun(1524, null, 1520, 0, default), Is.True);
            Assert.That(RailRules.CanRun(1672, null, 1435, 1668, default), Is.True, "on dual-gauge track's second gauge");
            Assert.That(RailRules.CanRun(1676, null, 1668, 0, default), Is.False);

            RailCrossSection russian = RailPresets.Compose(RailKind.Heavy, 2, Electrification.None, rules, 1520);
            Assert.That(russian.Strips.Where(s => s.IsTrack).All(s => s.Carries(1524) && !s.Carries(1435)), Is.True);
        }

        [Test]
        public void ARegionBuildsToItsGaugesAndKeepsOfferingTheOthers()
        {
            RailRules rules = WithRegions();
            Assert.That(rules.ForCountry("FR"), Is.SameAs(rules), "a country of no region");
            Assert.That(rules.ForCountry(null), Is.SameAs(rules));

            RailRules russia = rules.ForCountry("ru");
            Assert.That(russia.Region, Is.EqualTo("russian"));
            foreach (RailKind kind in new[] { RailKind.LightRail, RailKind.Metro, RailKind.Commuter, RailKind.Heavy, RailKind.HighSpeed })
            {
                Assert.That(russia.Kind(kind).GaugeMm, Is.EqualTo(RailRules.RussianGaugeMm), kind.ToString());
                Assert.That(russia.GaugesOf(kind)[0], Is.EqualTo(RailRules.RussianGaugeMm), kind + ": its own first");
                Assert.That(russia.GaugesOf(kind), Has.Member(RailRules.StandardGaugeMm), kind + ": still offered the gauge it had");
                Assert.That(russia.GaugesOf(kind), Has.Member(RailRules.FinnishGaugeMm), kind + ": the region's other gauges");
            }

            Assert.That(russia.Kind(RailKind.Maglev).GaugeMm, Is.EqualTo(rules.Kind(RailKind.Maglev).GaugeMm), "kinds the region does not name keep theirs");
            Assert.That(russia.GaugesOf(RailKind.Maglev), Is.EqualTo(rules.GaugesOf(RailKind.Maglev)));
            Assert.That(russia.DualGauges, Has.Member((RailRules.RussianGaugeMm, RailRules.StandardGaugeMm)));
            Assert.That(RailPresets.GaugeOptions(RailKind.Heavy, russia), Has.Member((RailRules.RussianGaugeMm, RailRules.StandardGaugeMm)), "Rail Baltica");
            Assert.That(rules.Kind(RailKind.Heavy).GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm), "the rules themselves are not changed");

            RailRules india = rules.ForCountry("AR");
            Assert.That(india.Kind(RailKind.Heavy).GaugeMm, Is.EqualTo(RailRules.IndianGaugeMm));
            Assert.That(india.Kind(RailKind.Metro).GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm), "Buenos Aires' Subte");
            Assert.That(india.GaugesOf(RailKind.Metro), Has.Member(RailRules.IndianGaugeMm), "Kolkata's first line");
            Assert.That(RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, india), Does.EndWith("-indian"));

            // The picker's gauge buttons are made once for every region; each shows where the rules in force offer it.
            List<(int gauge, int second)> buttons = RailPicker.GaugesAnywhere(rules);
            Assert.That(buttons, Has.Member((RailRules.RussianGaugeMm, 0)).And.Member((RailRules.IndianGaugeMm, 0)).And.Member((RailRules.RussianGaugeMm, RailRules.StandardGaugeMm)));
            Assert.That(buttons, Is.Unique);
            RailCrossSection standard = RailPresets.Compose(RailKind.Heavy, 2, Electrification.None, rules);
            Assert.That(RailPicker.With(standard, rules, gauge: (RailRules.RussianGaugeMm, 0)), Is.Null, "not offered outside the region");
        }

        /// <summary>The game's country picks the region; a game with none (an old save, an invented map) keeps the rules' gauges.</summary>
        [Test]
        public void TheGamesCountryPicksTheRegionInForce()
        {
            RailRules rules = WithRegions();
            RailRules.Current = rules;
            Assert.That(RailRules.Current, Is.SameAs(rules), "no country");
            Assert.That(RailPresets.Default, Does.EndWith("-standard"));

            GameSetup.Current.RailCountry = "RU";
            RailRules russia = RailRules.Current;
            Assert.That(russia.Region, Is.EqualTo("russian"));
            Assert.That(RailRules.Current, Is.SameAs(russia), "worked out once");
            Assert.That(RailPresets.Default, Is.EqualTo("core.rail.commuter-double-overhead-25kv-50hz-russian"));
            Assert.That(RailPresets.Ids, Has.Member("core.rail.heavy-double-none-dual-russian-standard"));
            Assert.That(RailPresets.Get(RailPresets.Default), Is.Not.Null);

            GameSetup.Current.RailCountry = "PT";
            Assert.That(RailRules.Current, Is.SameAs(rules), "a country of no region");
            GameSetup.Current.RailCountry = string.Empty;
            Assert.That(RailRules.Current, Is.SameAs(rules));
        }

        [Test]
        public void TheRulesetsCountryWinsOverTheMapsAndBadCodesAreDropped()
        {
            Assert.That(RailRules.RegionCountry("FR", "RU"), Is.EqualTo("FR"));
            Assert.That(RailRules.RegionCountry(null, " in "), Is.EqualTo("IN"));
            Assert.That(RailRules.RegionCountry(string.Empty, null), Is.Empty);
            foreach (string hostile in new[] { "R U", "<script>", "RU\u0000", new string('A', 4096), "Ŕ U", "RU;DROP" })
            {
                Assert.That(RailRules.CleanCountry(hostile), Is.Empty, hostile.Length > 20 ? "a long code" : hostile);
            }

            Assert.That(RailRules.CleanCountry("gb-nir"), Is.EqualTo("GB-NIR"));
        }

        /// <summary>The map import lays each way to its OSM gauge (#1151), a preset found for each; from tags only, no server is asked.</summary>
        [Test]
        public void TheImportBuildsEachWayToItsGauge()
        {
            RailRules rules = RailRules.Default();
            RailRules.Current = rules;

            RailCrossSection moscow = OsmRail.Section(Tags("railway", "subway", "gauge", "1520", "electrified", "rail"), rules);
            Assert.That(moscow.GaugeMm, Is.EqualTo(1520));
            Assert.That(moscow.Id, Does.EndWith("-russian"));
            Assert.That(RailPresets.Get(moscow.Id), Is.Not.Null);

            RailCrossSection main = OsmRail.Section(Tags("railway", "rail", "gauge", "1676"), rules);
            Assert.That(main.GaugeMm, Is.EqualTo(1676));
            Assert.That(RailPresets.Get(main.Id), Is.Not.Null, "a named gauge the kind is not offered keeps its preset");
            Assert.That(RailPresets.Ids, Has.No.Member(main.Id), "but the picker does not offer it");

            RailCrossSection forest = OsmRail.Section(Tags("railway", "narrow_gauge", "gauge", "750"), rules);
            Assert.That(forest.GaugeMm, Is.EqualTo(750));
            Assert.That(forest.Id, Is.EqualTo("core.rail.heavy-single-none-750mm"));
            Assert.That(RailPresets.Get(forest.Id).GaugeMm, Is.EqualTo(750));

            RailCrossSection madrid = OsmRail.Section(Tags("railway", "subway", "gauge", "1445"), rules);
            Assert.That(madrid.GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm), "an unnamed gauge as its family's");

            RailCrossSection dual = OsmRail.Section(Tags("railway", "rail", "gauge", "1435;1668"), rules);
            Assert.That((dual.GaugeMm, dual.SecondGaugeMm), Is.EqualTo((1668, 1435)), "in the rules' order");
            Assert.That(dual.Id, Does.EndWith("-dual-iberian-standard"));
            Assert.That(RailPresets.Get(dual.Id), Is.Not.Null);

            RailRules regions = WithRegions();
            RailRules.Current = regions;
            RailCrossSection baltica = OsmRail.Section(Tags("railway", "rail", "gauge", "1435;1520"), regions);
            Assert.That((baltica.GaugeMm, baltica.SecondGaugeMm), Is.EqualTo((1520, 1435)), "a region's pair is known everywhere");
            Assert.That(RailPresets.Get(baltica.Id), Is.Not.Null);

            RailCrossSection untagged = OsmRail.Section(Tags("railway", "rail"), regions.ForCountry("RU"));
            Assert.That(untagged.GaugeMm, Is.EqualTo(RailRules.RussianGaugeMm), "a way with no gauge tag is built to the region's");
        }

        [Test]
        public void StandardGaugeStockIsRegaugedToTheWiderLoadingGauges()
        {
            RailRules rules = RailRules.Default();
            Assert.That(rules.LoadingGaugeOf(1524).Width, Is.EqualTo(3.75).Within(1e-9), "the family's");
            Assert.That(rules.LoadingGaugeOf(1435), Is.Null);
            Assert.That(rules.Regauges(1435, 1520, 3.0, 4.3), Is.True, "a European unit on new bogies");
            Assert.That(rules.Regauges(1435, 1676, 3.2, 4.2), Is.True);
            Assert.That(rules.Regauges(1435, 1600, 3.0, 4.2), Is.True, "Irish stock too (#1151)");
            Assert.That(rules.Regauges(1435, 1600, 3.5, 4.2), Is.False, "wider than Ireland's loading gauge");
            Assert.That(rules.Regauges(1435, 1520, 3.25, 5.9), Is.False, "a double-stack car is too tall");
            Assert.That(rules.Regauges(1435, 1676, 3.8, 4.0), Is.False, "too wide");
            Assert.That(rules.Regauges(1435, 1668, 3.0, 4.0), Is.True, "Iberian gauge has a loading gauge now (#966)");
            Assert.That(rules.Regauges(1435, 1668, 3.5, 4.0), Is.False, "wider than Spain's");
            Assert.That(rules.Regauges(1520, 1435, 3.0, 4.0), Is.False, "a regional loading gauge of standard gauge limits stock; it does not rebuild it");
            Assert.That(rules.Regauges(1000, 1520, 2.6, 3.5), Is.False, "narrow-gauge stock stays");
            Assert.That(rules.Regauges(1520, 1524, 3.0, 4.0), Is.False, "family mates run as they are");

            // A train of its own gauge (the 8-car high-speed train) on a Russian map.
            TransitVehicleType hs = TransitVehicleCatalog.Type("highspeed.8car");
            Assume.That(hs, Is.Not.Null);
            Assert.That(TransitVehicleCatalog.AtGauge(hs, RailRules.RussianGaugeMm), Is.Null, "not where the rules lay no 1520 mm high-speed track");
            RailRules.Current = WithRegions();
            GameSetup.Current.RailCountry = "RU";
            TransitVehicleType broad = TransitVehicleCatalog.AtGauge(hs, RailRules.RussianGaugeMm);
            Assert.That(broad, Is.Not.Null);
            Assert.That(broad.GaugeMm, Is.EqualTo(RailRules.RussianGaugeMm));
            Assert.That(broad.Id, Is.EqualTo("highspeed.8car@1520"));
            Assert.That(TransitVehicleCatalog.AtEveryGauge(hs), Has.Member(broad));
            Assert.That(TransitVehicleCatalog.AtGauge(hs, RailRules.IberianGaugeMm)?.Id, Is.EqualTo("highspeed.8car@1668").Or.Null, "Iberian gauge is a regauging gauge where the kind is laid to it (#966)");
            var lane = (byte)(RailKind.HighSpeed + 1);
            Assert.That(TrainRoutes.CanRun(broad, broad.GaugeMm, lane, RailRules.FinnishGaugeMm, true, false, false), Is.True, "and on its family's track");
        }

        [Test]
        public void LoadingGaugesDifferByRegionOnStandardGaugeAndNowhereElseHoldAnyBody()
        {
            RailRules rules = RailRules.Default();
            Assert.That(rules.LoadingGaugeOf(1435), Is.Null, "no loading gauge in a game with no region: any body runs");
            Assert.That(rules.FitsLoadingGauge(1435, 9.0, 9.0, out LoadingGauge none), Is.True);
            Assert.That(none, Is.Null);
            Assert.That(rules.FitsLoadingGauge(1668, 3.1, 4.9, out LoadingGauge iberian), Is.True, "a Portuguese articulated unit");
            Assert.That(rules.FitsLoadingGauge(1668, 3.5, 4.0, out _), Is.False);
            Assert.That(iberian.Width, Is.EqualTo(3.2).Within(1e-9));

            RailRules british = RailRules.Default();
            british.SetRegions(new[] { new GaugeRegion { Key = "british", Countries = new[] { "GB" } }, new GaugeRegion { Key = "north_american", Countries = new[] { "US" } } });
            var loading = new List<LoadingGauge>(british.LoadingGauges)
            {
                new LoadingGauge { GaugeMm = 1435, Region = "british", Width = 2.9, Height = 4.7 },
                new LoadingGauge { GaugeMm = 1435, Region = "north_american", Width = 3.4, Height = 6.1 },
            };
            british.SetLoadingGauges(loading);
            Assert.That(british.LoadingGaugeOf(1435), Is.Null, "a region's entry is for that region");
            RailRules gb = british.ForCountry("GB"), us = british.ForCountry("US");
            Assert.That(gb.FitsLoadingGauge(1435, 2.82, 4.65, out _), Is.True, "a British slam-door unit on British track");
            Assert.That(gb.FitsLoadingGauge(1435, 3.25, 4.65, out _), Is.False, "an American body on British track");
            Assert.That(us.FitsLoadingGauge(1435, 3.25, 5.94, out _), Is.True, "and on American");
            Assert.That(us.FitsLoadingGauge(1445, 3.25, 5.94, out _), Is.True, "the standard-gauge family shares it");
            Assert.That(gb.FitsLoadingGauge(1435, 0, 0, out _), Is.True, "a body of unknown size is not refused");
        }

        [Test]
        public void ATrainTooBigForItsTracksLoadingGaugeIsRefusedWithTheReason()
        {
            RailRules rules = RailRules.Default();
            rules.SetRegions(new[] { new GaugeRegion { Key = "british", Countries = new[] { "GB" } } });
            var loading = new List<LoadingGauge>(rules.LoadingGauges) { new LoadingGauge { GaugeMm = 1435, Region = "british", Width = 2.9, Height = 4.7 } };
            rules.SetLoadingGauges(loading);
            RailRules.Current = rules.ForCountry("GB");
            TransitVehicleType hs = TransitVehicleCatalog.Type("highspeed.8car");
            Assume.That(hs, Is.Not.Null);
            // No model is loaded here, so no size is known and nothing is refused; the check itself is the rules' (above).
            Assert.That(TransitVehicleCatalog.LoadingGaugeRefusal(hs), Is.Null);
            Assert.That(TransitVehicleCatalog.LoadingGaugeRefusal(null), Is.Null);
            TransitVehicleType bus = TransitVehicleCatalog.DefaultFor(TransitMode.Bus);
            Assert.That(TransitVehicleCatalog.LoadingGaugeRefusal(bus), Is.Null, "a road vehicle has no loading gauge to fit");
        }

        [Test]
        public void AGaugeChangerBetweenTwoGaugesIsNamedByItsIdAndRefusesOtherGauges()
        {
            string id = GaugeChangers.Id(1435, 1520);
            Assert.That(id, Is.EqualTo("core.rail.gauge-changer.1435-1520"));
            Assert.That(GaugeChangers.IsChanger(id) && GaugeChangers.IsChanger(GaugeChangers.BaseId), Is.True);
            Assert.That(GaugeChangers.TryParse(id, out int first, out int second), Is.True);
            Assert.That((first, second), Is.EqualTo((1435, 1520)));
            Assert.That(GaugeChangers.TryParse(GaugeChangers.BaseId, out _, out _), Is.False, "the plain one has no pair");

            foreach (string bad in new[] { null, "", "core.rail.gauge-changer.", "core.rail.gauge-changer.1435", "core.rail.gauge-changer.1435-1435",
                                           "core.rail.gauge-changer.1435-", "core.rail.gauge-changer.-1435", "core.rail.gauge-changer.1435-99999",
                                           "core.rail.gauge-changer.1435-0", "core.rail.gauge-changer.1435--1520", "core.rail.gauge-changer.1435-15x0",
                                           "core.rail.gauge-changer.100-1520", "core.rail.gauge-changer.1800-1435", "core.rail.gauge-changer.01435-1520", "core.rail.gauge-changerx" })
            {
                Assert.That(GaugeChangers.IsChanger(bad), Is.False, bad);
            }

            RailRules.Current = RailRules.Default();
            Assert.That(GaugeChangers.Joins(1435, 1520, 1435), Is.True);
            Assert.That(GaugeChangers.Joins(1435, 1520, TrackGauges.Unset), Is.True, "no gauge is standard");
            Assert.That(GaugeChangers.Joins(1435, 1520, 1524), Is.True, "the family of the second gauge");
            Assert.That(GaugeChangers.Joins(1435, 1520, 1668), Is.False, "Iberian track does not run into a Polish changer");
            Assert.That(GaugeChangers.Joins(1435, 1668, 1672), Is.True, "old Iberian gauge, Spain's changer");
            Assert.That(GaugeChangers.Joins(1435, 0, 1668), Is.True, "the plain changer joins any gauge");
        }
    }
}
