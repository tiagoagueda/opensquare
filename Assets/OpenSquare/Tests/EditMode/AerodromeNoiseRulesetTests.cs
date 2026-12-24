using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The ruleset's <c>aerodrome_rules.noise</c> read from Lua (issue #1436):
    /// the fields, the regions and the mistakes refused. The rules themselves
    /// are in AirportNoiseTests (Unity-free).
    /// </summary>
    public class AerodromeNoiseRulesetTests
    {
        [TearDown]
        public void TearDown() => Rules.Clear();

        static NoiseRules Activate(string country, string noise)
        {
            Rules.Activate(Ruleset.FromSource("test", $"return {{ id = 'x', country = '{country}', aerodrome_rules = {{ noise = {{ {noise} }} }} }}", "x.lua",
                SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6))), false);
            return AerodromeRules.NoiseNow;
        }

        [Test]
        public void TheNoiseTableIsReadWithItsRegions()
        {
            const string table = "zone_refuse_db = 67, night_waves_exempt = true, daily_profile_bp = 5000, " +
                                 "regions = { quiet = { countries = { 'AU', 'NZ' }, metric_dnl = true, cap_default_per_hour = 80 } }";
            NoiseRules home = Activate("PT", table);
            Assert.That(home.ZoneRefuseDb, Is.EqualTo(67));
            Assert.That(home.NightWavesExempt, Is.True);
            Assert.That(home.DailyProfileBp, Is.EqualTo(5000));
            Assert.That(home.CapDefaultPerHour, Is.EqualTo(0));
            Assert.That(home.MetricDnl, Is.False);

            NoiseRules quiet = Activate("NZ", table);
            Assert.That(quiet.MetricDnl, Is.True);
            Assert.That(quiet.CapDefaultPerHour, Is.EqualTo(80));
            Assert.That(quiet.ZoneRefuseDb, Is.EqualTo(67), "a region keeps the fields it does not name");

            Assert.That(Activate("US", table).MetricDnl, Is.False, "the table names no region for it");
            Assert.That(Activate("US", string.Empty).MetricDnl, Is.False, "the US's DNL is in the shipped rulesets (AerodromeRegionTests), not built in (#1445)");
        }

        [Test]
        public void MistakesAreRefused()
        {
            Assert.Throws<ScriptException>(() => Activate("PT", "zone_refuse = 67"), "an unknown field");
            Assert.Throws<ScriptException>(() => Activate("PT", "zone_refuse_db = 500"), "out of range");
            Assert.Throws<ScriptException>(() => Activate("PT", "metric_dnl = 'maybe'"), "not true or false");
            Assert.Throws<ScriptException>(() => Activate("PT", "zone_warn_db = 70"), "the warning above the refusal");
            Assert.Throws<ScriptException>(() => Activate("PT", "regions = { a = { metric_dnl = true } }"), "a region without countries");
            Assert.Throws<ScriptException>(() => Activate("PT", "regions = { a = { countries = { 'AU' } }, b = { countries = { 'AU' } } }"), "a country in two regions");
        }
    }
}
