using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The money a game shows as it starts, loads and is left (#1629): its ruleset's currency, else its region
    /// kit's, else none. Which of the two counts is in CurrencyTests (Unity-free).
    /// </summary>
    public class GameCurrencyTests
    {
        const string Euro = "currency = { code = 'EUR', symbol = '€', format = '{amount} {symbol}' }";

        RegionKitCatalog m_Kits;
        GameSetup m_Setup;

        [SetUp]
        public void AKitWithACurrencyAndOneWithout()
        {
            m_Kits = RegionKitCatalog.Current;
            m_Setup = GameSetup.Current;
            var kits = new RegionKitCatalog();
            kits.Add(RegionKit.Parse("jp", "id = \"jp\"\nname = \"Japan\"\ncountries = [\"JP\"]\n[currency]\ncode = \"JPY\"\nsymbol = \"¥\"\nprice_scale = 160\n", null));
            kits.Add(RegionKit.Parse("gb", "id = \"gb\"\nname = \"Britain\"\ncountries = [\"GB\"]\n", null));
            RegionKitCatalog.Use(kits);
            GameRegions.Apply(null);
        }

        [TearDown]
        public void PutBack()
        {
            GameRegions.Apply(null);
            Rules.Clear(); // and with it the country the ruleset put in force
            ActiveRegions.RulesetRegions = new string[0];
            Core.Zoning.BuildingStyles.RulesetCountry = string.Empty;
            RegionKitCatalog.Use(m_Kits);
            GameSetup.Current = m_Setup;
        }

        static void Activate(string table) =>
            Rules.Activate(Ruleset.FromSource("test", $"return {{ id = 'x', {table} }}", "x.lua", SimClock.Create(1, GameCalendar.DefaultStartMs)), false);

        [TestCase("JP", "", "JPY")]
        [TestCase("JP", Euro, "EUR")]
        [TestCase("GB", "", "")]
        [TestCase("GB", Euro, "EUR")]
        [TestCase("", "", "")]
        [TestCase("", "country = 'JP'", "JPY")] // an invented map has the kit of its ruleset's country
        public void ANewGameShowsItsRulesetsCurrencyElseItsKits(string mapCountry, string ruleset, string code)
        {
            Activate(ruleset);
            Assert.That(Currency.Current, Is.SameAs(Currency.None), "the menu shows none until the game has its regions");
            GameRegions.Apply(new GameSetup { MapCountry = mapCountry });
            Assert.That(Currency.Current.Code, Is.EqualTo(code));

            GameRegions.Apply(null);
            Assert.That(Currency.Current, Is.SameAs(Currency.None), "the game is left");
        }

        [Test]
        public void TheNextGameDoesNotShowTheLastOnes()
        {
            Activate(Euro);
            GameRegions.Apply(new GameSetup { MapCountry = "JP" });
            GameRegions.Apply(null);
            Activate("");
            GameRegions.Apply(new GameSetup { MapCountry = "GB" });
            Assert.That(Currency.Current, Is.SameAs(Currency.None));
        }

        [TestCase("JP", "", "JPY")]
        [TestCase("JP", Euro, "EUR")]
        [TestCase("GB", "", "")]
        public void ALoadedGameShowsTheSame(string mapCountry, string ruleset, string code)
        {
            Load(new GameSetup { MapCountry = mapCountry }, ruleset, withRegions: true);
            Assert.That(Currency.Current.Code, Is.EqualTo(code));
        }

        [Test]
        public void ASaveFromBeforeRegionsShowsItsKitsToo()
        {
            Load(new GameSetup(), "country = 'JP'", withRegions: false);
            Assert.That(Currency.Current.Code, Is.EqualTo("JPY"));
        }

        /// <summary>Saves a game of the setup and opens the save as the load dialog does: the ruleset, the old game left, then the sections.</summary>
        static void Load(GameSetup setup, string ruleset, bool withRegions)
        {
            var sections = new SaveSection[] { new GameSaveSection(), new RegionSaveSection() };
            var warnings = new List<string>();
            GameSetup.Current = setup;
            using var world = new World("Game currency");
            List<SaveChunk> chunks = WorldSaver.Capture(world.EntityManager, sections, warnings);
            if (!withRegions) chunks = chunks.Where(c => c.Id != "core.regions").ToList();
            GameSetup.Current = new GameSetup();
            Activate(ruleset);
            GameRegions.Apply(null);
            WorldSaver.Restore(world.EntityManager, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty);
        }
    }
}
