using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Scripting;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The world's rail gauges in the rulesets (#1151): core.rules' names, families, loading gauges and
    /// regions, hostile region tables refused, and the game's rail country in saves. Unity only (Lua, Entities).
    /// </summary>
    public class RailGaugeRulesetTests
    {
        GameSetup m_Setup;

        static SimClock Clock() => SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6));

        static Ruleset LoadShipped(string packageId)
        {
            using ModPackage package = ModPackage.Open(Path.Combine(Application.streamingAssetsPath, "Packages", packageId));
            return Ruleset.Load(package, package.Manifest.Rulesets[0], Clock());
        }

        static RailRules Read(string rail) => Rules.RailRulesOf(Ruleset.FromSource("a.mod", "return { id = 'x', rail = { " + rail + " } }", "r.lua", Clock()));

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
            RailRules.Current = null;
            RailPresets.ResetToBuiltIn();
        }

        [Test]
        public void CoreRulesNamesTheGaugesAndBuildsEachRegionToItsOwn()
        {
            using Ruleset core = LoadShipped("core.rules");
            RailRules rules = Rules.RailRulesOf(core);
            Assert.That(rules.GaugeName(1520), Is.EqualTo("russian"));
            Assert.That(rules.GaugeName(1672), Is.EqualTo("iberian-old"));
            Assert.That(rules.GaugeName(762), Is.EqualTo("762mm"));
            Assert.That(rules.GaugesOf(RailKind.Heavy), Is.EquivalentTo(RailRules.Default().GaugesOf(RailKind.Heavy)), "as the code's defaults");
            Assert.That(rules.GaugesWork(1520, 1524) && rules.GaugesWork(1668, 1672) && rules.GaugesWork(1445, 1435), Is.True);
            Assert.That(rules.GaugesWork(1676, 1668), Is.False);
            Assert.That(rules.LoadingGaugeOf(1676).Height, Is.EqualTo(4.27).Within(1e-9));

            (string country, RailKind kind, int mm)[] cases =
            {
                ("RU", RailKind.Heavy, 1520), ("RU", RailKind.Metro, 1520), ("UA", RailKind.Commuter, 1520), ("LT", RailKind.Heavy, 1520),
                ("FI", RailKind.Heavy, 1524), ("FI", RailKind.Metro, 1524), ("FI", RailKind.LightRail, 1000),
                ("IE", RailKind.Heavy, 1600), ("BR", RailKind.Metro, 1600),
                ("IN", RailKind.Heavy, 1676), ("AR", RailKind.Commuter, 1676), ("IN", RailKind.Metro, 1435),
                ("ES", RailKind.Heavy, 1668), ("ES", RailKind.HighSpeed, 1435),
                ("FR", RailKind.Heavy, 1435), ("JP", RailKind.Heavy, 1067), ("JP", RailKind.Commuter, 1067), ("JP", RailKind.HighSpeed, 1435),
                ("TW", RailKind.Heavy, 1067), ("TW", RailKind.HighSpeed, 1435),
            };
            foreach ((string country, RailKind kind, int mm) in cases)
            {
                Assert.That(rules.ForCountry(country).Kind(kind).GaugeMm, Is.EqualTo(mm), $"{country} {kind}");
            }

            Assert.That(rules.ForCountry("IT").GaugesOf(RailKind.Heavy), Has.Member(950).And.Member(1435), "Sardinia's narrow lines (#1277)");
            Assert.That(rules.ForCountry("IT").Kind(RailKind.Heavy).GaugeMm, Is.EqualTo(1435));
            Assert.That(rules.ForCountry("PL").DualGauges, Has.Member((1520, 1435)), "the Polish border");
            Assert.That(rules.ForCountry("BR").DualGauges, Has.Member((1600, 1000)));
            Assert.That(rules.ForCountry("ES").DualGauges, Has.Member((1668, 1000)));
            Assert.That(rules.ForCountry("ES").GaugesOf(RailKind.Metro), Has.Member(1672), "Barcelona's line 1");
        }

        [Test]
        public void GuidedLinesAreListedRetunedAddedAndTakenOut()
        {
            // #1282: core.rules lists what the code's defaults do.
            using (Ruleset core = LoadShipped("core.rules"))
            {
                IReadOnlyList<GuidedLine> lines = Rules.RailRulesOf(core).KnownGuidedLines, defaults = GuidedLines.Default();
                Assert.That(lines.Count, Is.EqualTo(defaults.Count));
                foreach (GuidedLine d in defaults)
                {
                    GuidedLine l = null;
                    foreach (GuidedLine x in lines) if (x.Key == d.Key) l = x;
                    Assert.That(l, Is.Not.Null, d.Key);
                    Assert.That((l.Enabled, l.Latitude, l.Longitude, l.RadiusKm), Is.EqualTo((d.Enabled, d.Latitude, d.Longitude, d.RadiusKm)), d.Key);
                    Assert.That(l.Lines, Is.EqualTo(d.Lines), d.Key);
                    Assert.That(l.Names, Is.EqualTo(d.Names), d.Key);
                    Assert.That(l.Operators, Is.EqualTo(d.Operators), d.Key);
                }
            }

            RailRules rules = Read("guided_lines = { paris_t5 = { enabled = false }, paris_t6 = { radius = 2 }, mine = { lat = 45.4, lon = 11.88, lines = { 'SIR1' } } }");
            var tags = new Dictionary<string, string> { ["railway"] = "tram", ["ref"] = "SIR1" };
            Assert.That(GuidedLines.Find(rules.KnownGuidedLines, tags, 45.41, 11.88)?.Key, Is.EqualTo("mine"));
            tags["ref"] = "T5";
            Assert.That(GuidedLines.Find(rules.KnownGuidedLines, tags, 48.96, 2.374), Is.Null, "taken out");
            tags["ref"] = "T6";
            Assert.That(GuidedLines.Find(rules.KnownGuidedLines, tags, 48.793, 2.231)?.Key, Is.EqualTo("paris_t6"));
            Assert.That(GuidedLines.Find(rules.KnownGuidedLines, tags, 48.84, 2.231), Is.Null, "a smaller place");
            Assert.That(rules.KnownGuidedLines.Count, Is.EqualTo(GuidedLines.Default().Length + 1), "the others stay");
        }

        [TestCase("guided_lines = { x = { lines = { '1' } } }", "a line nowhere")]
        [TestCase("guided_lines = { x = { lat = 1, lon = 1 } }", "nothing to know it by")]
        [TestCase("guided_lines = { x = { lat = 91, lon = 1, lines = { '1' } } }", "a latitude off the globe")]
        public void AGuidedLineTheImportCouldNotFindIsRefused(string rail, string why)
        {
            Assert.That(() => Read(rail), Throws.InstanceOf<System.Exception>(), why);
        }

        /// <summary>Under every shipped ruleset, each narrow-gauge unit of the core.vehicles packs has track offered in its gauge (#966).</summary>
        [TestCase("core.rules")]
        [TestCase("core.rules-portugal")]
        [TestCase("core.rules-france")]
        [TestCase("core.rules-uk")]
        public void EveryShippedRulesetOffersTrackForTheNarrowGaugeStock(string packageId)
        {
            using Ruleset ruleset = LoadShipped(packageId);
            RailRules rules = Rules.RailRulesOf(ruleset);
            Assert.That(CountryVehiclesPackTests.NarrowGaugesWithoutTrack(rules), Is.Empty, packageId);
            Assert.That(rules.LoadingGaugeOf(600), Is.Not.Null, "600 mm has a loading gauge");
            Assert.That(rules.LoadingGaugeOf(762), Is.Not.Null, "762 mm has a loading gauge");
        }

        [Test]
        public void PortugalKeepsItsGaugesAndNamesTheOthers()
        {
            using Ruleset pt = LoadShipped("core.rules-portugal");
            RailRules rules = Rules.RailRulesOf(pt);
            Assert.That(rules.GaugesOf(RailKind.Heavy), Is.EquivalentTo(new[] { 1668, 600, 762, 1000, 1067, 1435 }));
            Assert.That(rules.TryParseGauge("russian", out int mm) && mm == 1520, Is.True);
        }

        [TestCase("regions = { r = { heavy = 'russian' } }", "a region needs its countries")]
        [TestCase("regions = { r = { countries = { 'R U' } } }", "a bad code")]
        [TestCase("regions = { r = { countries = { '<script>' } } }", "markup")]
        [TestCase("regions = { a = { countries = { 'RU' } }, b = { countries = { 'ru' } } }", "a country in two regions")]
        [TestCase("regions = { r = { countries = { 'RU' }, heavy = 'gold' } }", "an unknown gauge")]
        [TestCase("regions = { r = { countries = { 'RU' }, heavy = 99999 } }", "a gauge out of range")]
        [TestCase("regions = { r = { countries = { 'RU' }, monorail = 'russian' } }", "an unknown kind")]
        [TestCase("regions = { r = { countries = { 'RU' }, dual_gauge = { 'russian' } } }", "half a pair")]
        [TestCase("regions = 'RU'", "not a table")]
        [TestCase("gauge_families = { 'russian' }", "a family of one")]
        [TestCase("gauge_families = { 'russian+finnish', 'finnish+standard' }", "a gauge in two families")]
        [TestCase("offered_gauges = { 'gold' }", "an unknown offered gauge")]
        [TestCase("loading_gauges = { russian = { width = 50, height = 5 } }", "a body 50 m wide")]
        [TestCase("loading_gauges = { russian = { width = 3 } }", "no height")]
        [TestCase("loading_gauges = { ['standard@'] = { width = 3, height = 4 } }", "a region key with no region")]
        [TestCase("loading_gauges = { russian = { width = 3, height = 4, body_height = 5 } }", "taller with its pantograph down")]
        public void ABadGaugeTableIsRefused(string rail, string why)
        {
            Assert.Throws<ScriptException>(() => Read(rail), why);
        }

        [Test]
        public void CoreRulesGivesStandardGaugeALoadingGaugeInBritainNorthAmericaAndJapanOnly()
        {
            using Ruleset core = LoadShipped("core.rules");
            RailRules rules = Rules.RailRulesOf(core);
            Assert.That(rules.LoadingGaugeOf(1435), Is.Null, "a game on no such map takes any body");
            Assert.That(rules.LoadingGaugeOf(1668).Width, Is.EqualTo(3.2).Within(1e-9), "Iberian gauge, whatever the map (#966)");
            Assert.That((rules.LoadingGaugeOf(1668).Height, rules.LoadingGaugeOf(1668).Body), Is.EqualTo((5.2, 4.7)), "its height counts a raised pantograph (#1763)");
            Assert.That(rules.LoadingGaugeOf(1520).Body, Is.EqualTo(5.3).Within(1e-9), "a height of the trains themselves");
            foreach (LoadingGauge own in RailRules.Default().LoadingGauges)
            {
                LoadingGauge shipped = rules.LoadingGauges.Single(l => l.GaugeMm == own.GaugeMm && l.Region == own.Region);
                Assert.That((shipped.Width, shipped.Height, shipped.Body), Is.EqualTo((own.Width, own.Height, own.Body)), own.GaugeMm + " " + own.Region + ": as the code's defaults");
            }

            RailRules gb = rules.ForCountry("GB"), us = rules.ForCountry("US"), jp = rules.ForCountry("JP");
            Assert.That(gb.Region, Is.EqualTo("british"));
            Assert.That(gb.LoadingGaugeOf(1435).Width, Is.EqualTo(2.9).Within(1e-9));
            Assert.That(us.LoadingGaugeOf(1435).Height, Is.EqualTo(6.1).Within(1e-9));
            Assert.That(jp.LoadingGaugeOf(1067).Width, Is.EqualTo(3.0).Within(1e-9), "cape gauge");
            Assert.That(jp.LoadingGaugeOf(1435).Width, Is.EqualTo(3.4).Within(1e-9), "the Shinkansen");
            Assert.That(gb.Kind(RailKind.Heavy).GaugeMm, Is.EqualTo(1435), "such a region keeps the rules' gauges");
            Assert.That(rules.ForCountry("FR").LoadingGaugeOf(1435), Is.Null);
        }

        [Test]
        public void ARulesetGivesOneRegionsLoadingGauge()
        {
            RailRules rules = Read("regions = { tiny = { countries = { 'XX' } } }, loading_gauges = { ['standard@tiny'] = { width = 2.5, height = 3.5 }, indian = { width = 3.6, height = 4.2 } }");
            Assert.That(rules.LoadingGaugeOf(1435), Is.Null);
            Assert.That(rules.ForCountry("XX").LoadingGaugeOf(1435).Width, Is.EqualTo(2.5).Within(1e-9));
            Assert.That(rules.ForCountry("XX").LoadingGaugeOf(1676).Width, Is.EqualTo(3.6).Within(1e-9), "a gauge's loading gauge for every region still applies");
        }

        [Test]
        public void ARulesetAddsARegion()
        {
            RailRules rules = Read("regions = { ghana = { countries = { 'gh' }, heavy = 'cape', commuter = 1067, offered = { 'standard' } } }");
            Assert.That(rules.ForCountry("GH").Kind(RailKind.Heavy).GaugeMm, Is.EqualTo(1067));
            Assert.That(rules.ForCountry("GH").Kind(RailKind.Commuter).GaugeMm, Is.EqualTo(1067));
            Assert.That(rules.ForCountry("GH").GaugesOf(RailKind.Heavy), Has.Member(1435));
        }

        /// <summary>The game's rail country is saved with its setup (version 8); an older save has none and keeps the rules' gauges.</summary>
        [Test]
        public void TheRailCountryIsSavedAndOlderSavesHaveNone()
        {
            using var world = new World("Rail country test");
            GameSetup.Current = new GameSetup { RailCountry = "RU" };
            var sections = new SaveSection[] { new GameSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(world.EntityManager, sections, new List<string>());
            GameSetup.Current = new GameSetup();
            WorldSaver.Restore(world.EntityManager, chunks, sections, new List<string>());
            Assert.That(GameSetup.Current.RailCountry, Is.EqualTo("RU"));

            // Version 7 ended before the country (here five bytes: its length and "RU", then the flags of versions 9 and 10, #894 and #1809).
            int at = chunks.FindIndex(c => c.Id == sections[0].Id);
            SaveChunk game = chunks[at];
            byte[] old = new byte[game.Data.Length - 5];
            System.Array.Copy(game.Data, old, old.Length);
            var older = new List<SaveChunk>(chunks);
            older[at] = new SaveChunk(game.Id, 7, old);
            WorldSaver.Restore(world.EntityManager, older, sections, new List<string>());
            Assert.That(GameSetup.Current.RailCountry, Is.Empty);
        }
    }
}
