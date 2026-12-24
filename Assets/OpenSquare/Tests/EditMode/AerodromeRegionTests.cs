using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Lua;
using Lua.Standard;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The aerodrome rules' regions in the shipped rulesets (issue #1445): the EU's, the UK's and the US's
    /// values, the US's noise metric as data, and the region of the ruleset's country, else the map's.
    /// </summary>
    public class AerodromeRegionTests
    {
        GameSetup m_Setup;

        [SetUp]
        public void Keep()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            AerodromeRules.Set(null, null);
        }

        [TearDown]
        public void Restore()
        {
            GameSetup.Current = m_Setup;
            AerodromeRules.Set(null, null);
            SeaplaneRules.Set(null, null);
        }

        // ---------------------------------------------------------------- the shipped scripts, read as Scripting/Ruleset.cs reads them

        static string PackagesFolder
        {
            get
            {
                string dir = Directory.GetCurrentDirectory();
                for (int i = 0; i < 8 && dir != null; i++, dir = Path.GetDirectoryName(dir))
                {
                    string candidate = Path.Combine(dir, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) return candidate;
                }

                throw new DirectoryNotFoundException("Assets/StreamingAssets/Packages");
            }
        }

        static LuaTable Table(string package, string file)
        {
            LuaState state = LuaState.Create();
            state.OpenBasicLibrary();
            state.OpenStringLibrary();
            state.OpenTableLibrary();
            state.OpenMathLibrary();
            string source = File.ReadAllText(Path.Combine(PackagesFolder, package, "rulesets", file));
            LuaValue[] returned = state.DoStringAsync(source, file).AsTask().GetAwaiter().GetResult();
            return returned[0].Read<LuaTable>()["aerodrome_rules"].Read<LuaTable>();
        }

        static string Text(LuaValue v) => v.Type switch
        {
            LuaValueType.Boolean => v.Read<bool>() ? "true" : "false",
            LuaValueType.Number => v.Read<double>().ToString("R", CultureInfo.InvariantCulture),
            _ => v.Read<string>(),
        };

        static IEnumerable<(string key, LuaValue value)> Entries(LuaTable t)
        {
            var list = new List<(string, LuaValue)>();
            foreach (KeyValuePair<LuaValue, LuaValue> pair in t) list.Add((pair.Key.Read<string>(), pair.Value));
            return list.OrderBy(e => e.Item1, StringComparer.Ordinal);
        }

        static List<KeyValuePair<string, string>> Fields(LuaTable t, string prefix, params string[] skip)
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach ((string key, LuaValue value) in Entries(t))
            {
                if (skip.Contains(key)) continue;
                if (value.Type == LuaValueType.Table) list.AddRange(Fields(value.Read<LuaTable>(), prefix + key + "."));
                else list.Add(new KeyValuePair<string, string>(prefix + key, Text(value)));
            }

            return list;
        }

        static List<AerodromeRegion> Regions(LuaTable t)
        {
            var list = new List<AerodromeRegion>();
            foreach ((string key, LuaValue value) in Entries(t["regions"].Read<LuaTable>()))
            {
                LuaTable body = value.Read<LuaTable>(), countries = body["countries"].Read<LuaTable>();
                var region = new AerodromeRegion(key, Enumerable.Range(1, countries.ArrayLength).Select(i => countries[(double)i].Read<string>()));
                region.Fields.AddRange(Fields(body, "", "countries"));
                list.Add(region);
            }

            return list;
        }

        static AerodromeRules Rules(string package, string file, out SeaplaneRules seaplane)
        {
            LuaTable t = Table(package, file);
            AerodromeRules rules = AerodromeRules.Read(Fields(t, "", "regions", "noise", "seaplane"), Regions(t));
            seaplane = null;
            if (t["noise"].Type == LuaValueType.Table)
            {
                LuaTable n = t["noise"].Read<LuaTable>();
                rules.Noise = NoiseRules.Read(Fields(n, "", "regions"), Regions(n));
            }

            if (t["seaplane"].Type == LuaValueType.Table)
            {
                LuaTable s = t["seaplane"].Read<LuaTable>();
                seaplane = SeaplaneRules.Read(Fields(s, "", "regions"), Regions(s));
            }

            return rules;
        }

        // ---------------------------------------------------------------- the values

        [Test]
        public void TheDefaultRulesetHasTheEuTheUkAndTheUs()
        {
            AerodromeRules rules = Rules("core.rules", "default.lua", out SeaplaneRules seaplane);
            Assert.That(rules.Regions.Select(r => r.Key), Is.EquivalentTo(new[] { "eu", "uk", "us" }));

            AerodromeRules eu = rules.ForCountry("DE"), uk = rules.ForCountry("GB"), us = rules.ForCountry("US"), elsewhere = rules.ForCountry("BR");
            Assert.That(eu.HandlingMinHandlers, Is.EqualTo(2), "Directive 96/67/EC");
            Assert.That(uk.HandlingMinHandlers, Is.EqualTo(0));
            Assert.That(us.HandlingMinHandlers, Is.EqualTo(0));
            Assert.That(eu.VisualStripCode3M, Is.EqualTo(75f));
            Assert.That(uk.ResaPreferredM, Is.EqualTo(240));
            Assert.That(eu.Heliport.Class1, Is.EqualTo(RuleLevel.Refuse));
            Assert.That(uk.Heliport.Class1, Is.EqualTo(RuleLevel.Refuse));
            Assert.That(us.Heliport.Class1, Is.EqualTo(RuleLevel.Warn), "the US only warns");

            Assert.That(us.FireToMidpoint, Is.True);
            Assert.That(eu.FireToMidpoint, Is.False);
            Assert.That(us.ResaPreferredM, Is.EqualTo(245));
            Assert.That(us.CrosswindLongKt, Is.EqualTo(16));
            Assert.That(us.StandSlopeMinPct, Is.EqualTo(0.5));
            Assert.That(us.FuelPublicDistanceM, Is.EqualTo(30.5));
            Assert.That(us.Atc.ControlZoneM, Is.EqualTo(7_800));
            Assert.That(us.Runways.IndependentApproachesM, Is.EqualTo(elsewhere.Runways.IndependentApproachesM), "parallel runways are ICAO's everywhere (AC11)");
            Assert.That(elsewhere.FireToMidpoint, Is.False, "a country in no region keeps ICAO's defaults");

            Assert.That(seaplane.ForCountry("US").WidthLimitM, Is.EqualTo(61f));
            Assert.That(seaplane.ForCountry("PT").WidthLimitM, Is.EqualTo(60f));
        }

        [Test]
        public void TheUsNoiseMetricIsDataAndNothingIsBuiltIn()
        {
            NoiseRules shipped = Rules("core.rules", "default.lua", out _).Noise;
            NoiseRules us = shipped.ForCountry("US");
            Assert.That(us.MetricName, Is.EqualTo("DNL"));
            Assert.That(us.PenaltyDb(20), Is.EqualTo(0), "no evening weight in DNL");
            Assert.That(us.PenaltyDb(22), Is.EqualTo(10), "DNL's night starts at 22:00");
            Assert.That(us.ZoneWarnDb, Is.EqualTo(0), "the US refuses and does not warn");
            Assert.That(us.ZoneRefuseDb, Is.EqualTo(65));
            Assert.That(shipped.ForCountry("PT").MetricName, Is.EqualTo("Lden"));

            Assert.That(NoiseRules.Default.Regions, Is.Empty);
            Assert.That(NoiseRules.Default.ForCountry("US").MetricDnl, Is.False);
            Assert.That(NoiseRules.Read(null, null).ForCountry("US").MetricDnl, Is.False);
        }

        [Test]
        public void EveryCountrysRulesetHasItsOwnRegionAsTheDefaultHasIt()
        {
            AerodromeRules all = Rules("core.rules", "default.lua", out _);
            foreach ((string package, string file, string country) in new[]
                     {
                         ("core.rules-portugal", "portugal.lua", "PT"), ("core.rules-france", "france.lua", "FR"), ("core.rules-north-america", "north-america.lua", "US"),
                     })
            {
                AerodromeRegion own = Rules(package, file, out _).Regions.Single();
                Assert.That(own.Countries, Does.Contain(country), file);
                Assert.That(own.Fields, Is.EquivalentTo(all.Regions.Single(r => r.Countries.Contains(country)).Fields), file);
            }

            Assert.That(Rules("core.rules-north-america", "north-america.lua", out _).Noise.ForCountry("US").MetricDnl, Is.True);
        }

        // ---------------------------------------------------------------- whose region

        [Test]
        public void ARulesetWithNoCountryTakesTheMapsRegion()
        {
            AerodromeRules rules = Rules("core.rules", "default.lua", out SeaplaneRules seaplane);
            AerodromeRules.Set(rules, null);
            SeaplaneRules.Set(seaplane, null);
            Assert.That(AerodromeRules.Current.FireToMidpoint, Is.False);

            GameSetup.Current.RailCountry = "US"; // the map's, set when the game starts or loads, after the ruleset
            Assert.That(AerodromeRules.Current.FireToMidpoint, Is.True);
            Assert.That(AerodromeRules.NoiseNow.MetricDnl, Is.True);
            Assert.That(SeaplaneRules.Current.WidthLimitM, Is.EqualTo(61f));

            GameSetup.Current = new GameSetup { RailCountry = "PT" };
            Assert.That(AerodromeRules.Current.HandlingMinHandlers, Is.EqualTo(2));
            Assert.That(AerodromeRules.NoiseNow.MetricDnl, Is.False);

            AerodromeRules.Set(rules, "US");
            Assert.That(AerodromeRules.Current.FireToMidpoint, Is.True, "the ruleset's own country wins over the map's");
        }
    }
}
