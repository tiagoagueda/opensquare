using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Traffic;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>The ruleset's <c>traffic.busy_hour_share</c> (#1949, #1783); the arithmetic is in <see cref="BusyHourTests"/>.</summary>
    public class BusyHourRulesetTests
    {
        [TearDown]
        public void TearDown() => Rules.Clear();

        static void ActivateIn(string country, string traffic) =>
            Rules.Activate(Ruleset.FromSource("test", $"return {{ id = 'x', {country} traffic = {{ {traffic} }} }}", "x.lua", SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6))), false);

        [Test]
        public void ANumberOrATableByCountry()
        {
            ActivateIn(string.Empty, "busy_hour_share = { cars = 0.1, lorries = 0.08 }");
            Assert.That(BusyHour.CarsPermille, Is.EqualTo(100));
            Assert.That(BusyHour.LorriesPermille, Is.EqualTo(80));

            const string ByCountry = "busy_hour_share = { cars = { default = 0.1, asia = { rule = 0.07, countries = { 'JP', 'KR' } } } }";
            ActivateIn("country = 'JP',", ByCountry);
            Assert.That(BusyHour.CarsPermille, Is.EqualTo(70));
            Assert.That(BusyHour.LorriesPermille, Is.EqualTo(1000), "not said: all");
            ActivateIn("country = 'PT',", ByCountry);
            Assert.That(BusyHour.CarsPermille, Is.EqualTo(100));
        }

        [Test]
        public void LeftOutAllDrive()
        {
            ActivateIn(string.Empty, "busy_hour_share = { cars = 0.1, lorries = 0.1 }");
            ActivateIn(string.Empty, string.Empty);
            Assert.That(BusyHour.CarsPermille, Is.EqualTo(1000));
            Assert.That(BusyHour.LorriesPermille, Is.EqualTo(1000));
        }

        [Test]
        public void WrongSharesAreRefused()
        {
            foreach (string wrong in new[] { "cars = 0", "cars = 1.2", "lorries = 0.001", "cars = { a = { rule = 0.1 } }", "cars = { a = { rule = 0.1, countries = { 'JP' } }, b = { rule = 0.2, countries = { 'JP' } } }" })
            {
                Assert.Throws<ScriptException>(() => ActivateIn(string.Empty, $"busy_hour_share = {{ {wrong} }}"), wrong);
            }
        }

        [Test]
        public void TheShippedRulesetsGiveBoth()
        {
            string packages = null;
            foreach (string from in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
            {
                for (string d = from; d != null && packages == null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) packages = candidate;
                }
            }

            Assert.That(packages, Is.Not.Null, "Assets/StreamingAssets/Packages not found");
            foreach (string id in new[] { "core.rules", "core.rules-france", "core.rules-north-america", "core.rules-portugal" })
            {
                using var package = Core.Modding.ModPackage.Open(Path.Combine(packages, id));
                Ruleset rules = Ruleset.Load(package, package.Manifest.Rulesets[0], SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6)));
                Assert.That(rules.Traffic.CarsBusyHourPermille.Default, Is.EqualTo(100), id);
                Assert.That(rules.Traffic.LorriesBusyHourPermille.Default, Is.EqualTo(1000), id + ": until wear, noise and tolls count what a lorry stands for");
            }
        }
    }
}
