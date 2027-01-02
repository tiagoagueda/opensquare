using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A new game from a scenario's town has the new game's cheats, not the town's (issue #2105). Plain C#;
    /// runs in Unity and with <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class StartingCityTests
    {
        const int Me = 0;

        [SetUp]
        public void SetUp()
        {
            GovernanceSession.EndGame();
            EconomySession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            GovernanceSession.EndGame();
            EconomySession.Reset();
        }

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static IReadOnlyDictionary<string, object> Office(string id, params (string key, object value)[] extra)
        {
            var d = new Dictionary<string, object> { ["id"] = id, ["level"] = "town" };
            foreach ((string key, object value) in extra) d[key] = value;
            return d;
        }

        static GovernanceDefinition Town() =>
            GovernanceReader.Read(new DataTable(Map(
                ("id", "town"),
                ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
                ("bodies", List(Map(("id", "council"), ("level", "town")))),
                ("offices", List(
                    Office("pm", ("level", "nation"), ("head", true), ("playable", "god_mode"), ("permissions", List("state.*"))),
                    Office("mayor", ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"),
                        ("permissions", List("politics.*", "team.*", "finance.budget"))),
                    Office("councillor", ("body", "council"), ("elected_by", "council"), ("playable", true), ("max_holders", 21.0),
                        ("permissions", List("politics.vote"))))),
                ("opposition_office", "councillor")), "test"), "test");

        /// <summary>What a town's file leaves for the game's first tick: its author's government and budget.</summary>
        static void RestoreTown(GovernanceDefinition d, bool godMode, bool mayor, bool unlimitedMoney)
        {
            var authors = new GovernanceState(d);
            if (godMode) authors.SetGodMode(Me);
            authors.SyncElection(mayor ? Me : GovernanceActors.Ai, mayor);
            GovernanceSession.Start(d, VacancyPolicy.AppointerActs);   // only for the file's tail
            var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
            {
                authors.Write(o);
                GovernanceSession.WriteMunicipalities(o);
            }

            GovernanceSession.EndGame();
            GovernanceSession.PendingLoad = bytes.ToArray();

            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            EconomySession.Start(42, GameCalendar.DefaultStartMs, unlimitedMoney);
        }

        static GovernanceState NewGame(GovernanceDefinition d, Cheats cheats)
        {
            StartingCityChoices.Apply(new GameSetup { Cheats = cheats }, d, Me, Me);
            return GovernanceSession.Start(d, VacancyPolicy.AppointerActs);
        }

        [Test]
        public void TheGameCheatsReachATownMadeWithoutThem()
        {
            GovernanceDefinition d = Town();
            RestoreTown(d, godMode: false, mayor: false, unlimitedMoney: false);
            GovernanceState g = NewGame(d, Cheats.UnlimitedMoney | Cheats.GodModeGovernment | Cheats.TakeMunicipalityWithoutElection);

            Assert.That(g.ActsAsState(Me), Is.True);
            Assert.That(g.Allows(Me, "state.rail"), Is.True, "a state railway may be built");
            Assert.That(g.Holds(Me, "mayor"), Is.True);
            Assert.That(EconomySession.Current.Budget.UnlimitedMoney, Is.True);
        }

        [Test]
        public void TheAuthorsCheatsDoNotReachTheGame()
        {
            GovernanceDefinition d = Town();
            RestoreTown(d, godMode: true, mayor: true, unlimitedMoney: true);
            GovernanceState g = NewGame(d, Cheats.None);

            Assert.That(g.GodMode, Is.False);
            Assert.That(g.Allows(Me, "state.rail"), Is.False);
            Assert.That(g.Holds(Me, "mayor"), Is.True, "the rest of the government is the town's");
            Assert.That(EconomySession.Current.Budget.UnlimitedMoney, Is.False);
        }

        [Test]
        public void ATownWithoutAGovernmentIsLeftAlone()
        {
            StartingCityChoices.Apply(new GameSetup { Cheats = Cheats.GodModeGovernment }, Town(), Me, Me);
            Assert.That(GovernanceSession.PendingLoad, Is.Null);
        }
    }
}
