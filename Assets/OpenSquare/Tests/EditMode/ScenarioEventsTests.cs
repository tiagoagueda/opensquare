using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Multiplayer;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a scenario may add to a game (issue #1414): days without ferries, a seat in a company, an organisation
    /// and an operator beside the ruleset's own, towns with rules of their own over a starting city, and a lobby that
    /// lists their offices. Plain C#; runs in Unity and with <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class ScenarioEventsTests
    {
        const int Me = 0, Friend = 1;
        const byte Home = LobbyState.GovernedMunicipality, Over = 16;

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] e) => e.ToDictionary(x => x.key, x => x.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static GovernanceDefinition Town() => GovernanceReader.Read(new DataTable(Map(
            ("id", "town"),
            ("levels", List(
                Map(("id", "region"), ("kind", "region")),
                Map(("id", "town"), ("kind", "municipality"), ("parent", "region")),
                Map(("id", "parish"), ("kind", "sub_municipal"), ("parent", "town")))),
            ("bodies", List(Map(("id", "council"), ("level", "town")))),
            ("offices", List(
                Map(("id", "president"), ("level", "region"), ("filled_by", "election"), ("head", true), ("playable", true), ("permissions", List("region.funding"))),
                Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"), ("permissions", List("*"))),
                Map(("id", "clerk"), ("level", "town"), ("appointed_by", "mayor"), ("playable", false), ("permissions", List("finance.fees"))),
                Map(("id", "parish_head"), ("level", "parish"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("roads.build"))),
                Map(("id", "councillor"), ("level", "town"), ("body", "council"), ("elected_by", "council"), ("playable", true), ("max_holders", 9.0),
                    ("permissions", List("politics.vote"))))),
            ("organisations", List(Company("buses", "transit_operator:concession"))),
            ("opposition_office", "councillor")), "test"), "test");

        static IReadOnlyDictionary<string, object> Company(string id, string owns) =>
            Map(("id", id), ("name", "The " + id), ("kind", "company"), ("owns", List(owns)),
                ("offices", List(Map(("id", id + "_director"), ("playable", true), ("permissions", List("transport.lines"))))));

        // ---- power links -------------------------------------------------------------------

        static ScenarioPowerStation Station(float x, float turn = ScenarioPowerStation.FacingItsCable, ScenarioPlace[] grid = null) =>
            new ScenarioPowerStation(new ScenarioPlace(x, 10f), turn, null, null, grid);

        static ScenarioPowerLink Link(string id = "link", string company = "shuttle", ScenarioDay? on = null, params ScenarioPowerStation[] stations) =>
            new ScenarioPowerLink(id, on ?? new ScenarioDay(2022, 5, 25), company, new ScenarioPlace(0f, 0f), stations.Length == 0 ? new[] { Station(-500f), Station(500f) } : stations);

        [Test]
        public void APowerLinkIsDueFromItsDayUntilItHasOpened()
        {
            var links = new[] { Link("first"), Link("later", on: new ScenarioDay(2030, 1, 1)) };
            Assert.That(ScenarioPowerLink.Problem(links), Is.Null);
            long day = new ScenarioDay(2022, 5, 25).ToMilliseconds();
            string[] Due(long ms, params string[] opened) => ScenarioPowerLink.Due(links, ms, opened.Contains).Select(l => l.Id).ToArray();
            Assert.That(Due(day - 1), Is.Empty);
            Assert.That(Due(day), Is.EqualTo(new[] { "first" }));
            Assert.That(Due(day + 40L * 86_400_000L), Is.EqualTo(new[] { "first" }), "each day until it could");
            Assert.That(Due(day, "first"), Is.Empty);
            Assert.That(Due(new ScenarioDay(2031, 1, 1).ToMilliseconds()), Is.EqualTo(new[] { "first", "later" }));
            Assert.That(ScenarioPowerLink.Due(null, day, id => false), Is.Empty);

            Assert.That(new[] { day - 1, day, day + 86_400_000L - 1, day + 86_400_000L }.Select(links[0].IsItsDay), Is.EqualTo(new[] { false, true, true, false }), "told on its day only");
        }

        [Test]
        public void APowerLinkThatCannotBeIsNamed()
        {
            Assert.That(Link(company: null).Problem(), Is.Null, "the state's");
            Assert.That(Link(stations: new[] { Station(1f, 0f), Station(2f, 360f, new[] { new ScenarioPlace(5f, 5f) }) }).Problem(), Is.Null);
            Assert.That(Link(id: "Link 1").Problem(), Does.Contain("'id'"));
            Assert.That(Link(company: "*").Problem(), Does.Contain("'company'"));
            Assert.That(Link(company: "The Company").Problem(), Does.Contain("'company'"));
            Assert.That(Link(on: new ScenarioDay(2022, 2, 30)).Problem(), Does.Contain("'on'"));
            Assert.That(Link(stations: new[] { Station(1f) }).Problem(), Does.Contain("'stations'"));
            Assert.That(Link(stations: new[] { Station(1f), Station(2f, 400f) }).Problem(), Does.Contain("'turn'"));
            Assert.That(Link(stations: new[] { Station(1f), Station(float.NaN) }).Problem(), Does.Contain("not on a map"));
            Assert.That(Link(stations: new[] { Station(1f), Station(2f, grid: new ScenarioPlace[ScenarioPowerLink.MaxPlaces + 1]) }).Problem(), Does.Contain("places"));
            Assert.That(ScenarioPowerLink.Problem(new[] { Link(), Link() }), Does.Contain("same id"));
        }

        static DataTable Added(params object[] organisations) => new DataTable(Map(("organisations", List(organisations))), "scenario");

        static GovernanceDefinition WithShuttles() => GovernanceReader.WithOrganisations(Town(), Added(Company("shuttles", "transit_operator:shuttle")));

        /// <summary>Another country's town, whose council has a leader and a planner.</summary>
        static GovernanceDefinition Abroad() => GovernanceReader.Read(new DataTable(Map(
            ("id", "commune"),
            ("levels", List(Map(("id", "commune"), ("kind", "municipality")))),
            ("bodies", List(Map(("id", "assembly"), ("level", "commune")))),
            ("offices", List(
                Map(("id", "leader"), ("level", "commune"), ("head", true), ("playable", true), ("body", "assembly"), ("elected_by", "assembly"), ("permissions", List("*"))),
                Map(("id", "planner"), ("level", "commune"), ("appointed_by", "leader"), ("playable", true), ("permissions", List("planning.*")))))),
            "abroad"), "abroad");

        [TearDown]
        public void TearDown() => GovernanceSession.EndGame();

        // ---- days without ferries ----------------------------------------------------

        [Test]
        public void AStoppageLastsFromTheStartOfItsFirstDayToTheEndOfItsLast()
        {
            var s = new FerryStoppage(new ScenarioDay(2030, 7, 14), new ScenarioDay(2030, 7, 15), FerryStopReason.Storm);
            var list = new List<FerryStoppage> { s };
            long from = new ScenarioDay(2030, 7, 14).ToMilliseconds(), until = new ScenarioDay(2030, 7, 16).ToMilliseconds();
            Assert.That(FerryStoppage.At(list, from - 1), Is.Null);
            Assert.That(FerryStoppage.At(list, from)?.Reason, Is.EqualTo(FerryStopReason.Storm));
            Assert.That(FerryStoppage.At(list, until - 1), Is.Not.Null);
            Assert.That(FerryStoppage.At(list, until), Is.Null, "they sail again the next day");
            Assert.That(FerryStoppage.At(null, from), Is.Null);
        }

        [Test]
        public void StoppagesThatEndBeforeTheyStartOrShareADayAreRefused()
        {
            FerryStoppage Of(int from, int to) => new FerryStoppage(new ScenarioDay(2030, 7, from), new ScenarioDay(2030, 7, to), FerryStopReason.Strike);
            Assert.That(FerryStoppage.Problem(new[] { Of(1, 2), Of(3, 3) }), Is.Null, "one after the other");
            Assert.That(FerryStoppage.Problem(new[] { Of(5, 4) }), Does.Contain("before it starts"));
            Assert.That(FerryStoppage.Problem(new[] { Of(1, 5), Of(5, 6) }), Does.Contain("share a day"));
        }

        // ---- the scenario's own company ------------------------------------------------

        [Test]
        public void AScenariosCompanyComesAfterTheRulesetsAndLeavesItAlone()
        {
            GovernanceDefinition own = Town();
            GovernanceDefinition with = GovernanceReader.WithOrganisations(own, Added(Company("shuttles", "transit_operator:shuttle")));
            Assert.That(with.Organisations.Select(o => o.Id), Is.EqualTo(new[] { "buses", "shuttles" }));
            Assert.That(with.Office("shuttles_director")?.Organisation, Is.EqualTo("shuttles"));
            Assert.That(own.Organisations.Select(o => o.Id), Is.EqualTo(new[] { "buses" }), "other games share this one");
            Assert.That(own.Office("shuttles_director"), Is.Null);
        }

        [Test]
        public void AScenariosCompanyTakesNoIdOwnerOrOtherKeyOfTheRulesets()
        {
            Assert.Throws<GovernanceException>(() => GovernanceReader.WithOrganisations(Town(), Added(Company("buses", "transit_operator:shuttle"))));
            Assert.Throws<GovernanceException>(() => GovernanceReader.WithOrganisations(Town(), Added(Company("shuttles", "transit_operator:concession"))));
            Assert.Throws<GovernanceException>(() => GovernanceReader.WithOrganisations(Town(), new DataTable(Map(("offices", List())), "scenario")));
        }

        [Test]
        public void ACopyOfTheTransitRulesTakesAnOperatorOfItsOwn()
        {
            var rules = new TransitRules();
            TransitRules copy = rules.Clone();
            copy.SetOperator(new TransitOperator { Id = "shuttle", Name = "Shuttle", Kind = OperatorKind.Commercial });
            Assert.That(copy.Operator("shuttle"), Is.Not.Null);
            Assert.That(rules.Operator("shuttle"), Is.Null);
            Assert.That(copy.CarShuttles, Is.SameAs(rules.CarShuttles));
        }

        // ---- the seat --------------------------------------------------------------------

        [TestCase("mayor", null)]
        [TestCase("shuttles_director", null)]
        [TestCase("councillor", null)]
        [TestCase("nobody", "no office")]
        [TestCase("clerk", "cannot be played")]
        [TestCase("parish_head", "district")]
        [TestCase("president", "not the town's")]
        public void ASeatIsAPlayableOfficeOfTheTownOrACompany(string office, string problem)
        {
            string why = ScenarioSeat.Problem(WithShuttles(), office);
            if (problem == null) Assert.That(why, Is.Null);
            else Assert.That(why, Does.Contain(problem));
        }

        [Test]
        public void TheHeadOfACompanyKeepsItWhoeverTheTownElects()
        {
            GovernanceDefinition d = WithShuttles();
            var state = new GovernanceState(d, VacancyPolicy.AppointerActs);
            state.SyncElection(Me, true);
            ScenarioSeat.Take(state, Me, "shuttles_director");
            Assert.That(state.Holds(Me, "shuttles_director"), Is.True);
            Assert.That(state.Holds(Me, "mayor"), Is.False, "the game's own mayor runs the town");
            Assert.That(state.Vacancies, Is.EqualTo(VacancyPolicy.Ai));
            Assert.That(ScenarioSeat.FollowsElections(state, Me, "shuttles_director"), Is.False);

            state.TakeOffice(Me, "councillor");
            Assert.That(ScenarioSeat.FollowsElections(state, Me, "shuttles_director"), Is.True, "one who took up politics after all");
            Assert.That(ScenarioSeat.FollowsElections(state, Me, null), Is.True, "no scenario's seat: as always");
        }

        [Test]
        public void TheHeadsSeatChangesNothing()
        {
            var state = new GovernanceState(WithShuttles(), VacancyPolicy.AppointerActs);
            state.SyncElection(Me, true);
            ScenarioSeat.Take(state, Me, "mayor");
            Assert.That(state.Holds(Me, "mayor"), Is.True);
            Assert.That(state.Vacancies, Is.EqualTo(VacancyPolicy.AppointerActs));
        }

        // ---- towns with rules of their own ---------------------------------------------------

        static byte[] StartingCity()
        {
            GovernanceState state = GovernanceSession.Start(Town(), VacancyPolicy.AppointerActs);
            using var m = new MemoryStream();
            using (var o = new BinaryWriter(m))
            {
                state.Write(o);
                GovernanceSession.WriteMunicipalities(o);
            }

            GovernanceSession.EndGame();
            return m.ToArray();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AStartingCityTakesTheScenariosTownsButALoadedGameKeepsItsOwn(bool starting)
        {
            GovernanceSession.PendingLoad = StartingCity();
            GovernanceSession.NextNeighbourRulesets = new Dictionary<byte, string> { [Over] = "abroad/commune" };
            GovernanceSession.NextRulesetsOverLoad = starting;
            GovernanceSession.Start(WithShuttles(), VacancyPolicy.AppointerActs);
            Assert.That(GovernanceSession.NeighbourRulesets.ContainsKey(Over), Is.EqualTo(starting));
            Assert.That(GovernanceSession.NextRulesetsOverLoad, Is.False, "for one start only");
        }

        // ---- the lobby ------------------------------------------------------------------------

        static LobbyState Lobby()
        {
            LobbyState s = LobbyState.Create(LobbySessionKind.Mesh, "Ana", new[] { (Home, "Folkestone") });
            Assert.That(s.Sequence(LobbyChange.Join(Me, Friend, "Rui")), Is.Null);
            return s;
        }

        [Test]
        public void TheCoordinatorSaysWhichScenarioAndEveryoneIsAskedAgain()
        {
            LobbyState s = Lobby();
            Assert.That(s.Sequence(LobbyChange.SetReady(Friend, true)), Is.Null);
            Assert.That(s.Sequence(LobbyChange.SetScenario(Friend, "a.pack/tunnel")), Does.Contain("coordinator"));
            Assert.That(s.Sequence(LobbyChange.SetScenario(Me, "a.pack/tunnel")), Is.Null);
            Assert.That(s.ScenarioId, Is.EqualTo("a.pack/tunnel"));
            Assert.That(s.Player(Friend).Ready, Is.False);
            Assert.That(s.Clone().ScenarioId, Is.EqualTo("a.pack/tunnel"));
            Assert.That(LobbyState.TryRead(s.ToBytes(), out _).ScenarioId, Is.EqualTo("a.pack/tunnel"));

            foreach (string bad in new[] { "tunnel", "/tunnel", "a.pack/", "a/b/c", "a pack/tunnel", "a/" + new string('x', LobbyState.MaxScenarioChars) })
            {
                Assert.That(s.Sequence(LobbyChange.SetScenario(Me, bad)), Is.Not.Null, bad);
            }

            Assert.That(s.Sequence(LobbyChange.SetScenario(Me, null)), Is.Null);
            Assert.That(s.ScenarioId, Is.Empty, "any game again");
        }

        [Test]
        public void AScenarioChangeSurvivesTheWire()
        {
            using var m = new MemoryStream();
            using (var o = new BinaryWriter(m, System.Text.Encoding.UTF8, true)) LobbyChange.SetScenario(Me, "a.pack/tunnel").Write(o);
            m.Position = 0;
            LobbyChange read = LobbyChange.Read(new BinaryReader(m));
            Assert.That((read.Kind, read.Name), Is.EqualTo((LobbyChangeKind.SetScenario, "a.pack/tunnel")));
        }

        [Test]
        public void ANeighbourWithRulesOfItsOwnOffersItsOwnOffices()
        {
            GovernanceDefinition main = WithShuttles(), abroad = Abroad();
            GovernanceDefinition Own(byte n) => n == Over ? abroad : null;
            LobbyState s = Lobby();
            Assert.That(s.Sequence(LobbyChange.ListMunicipality(Me, Over, "Coquelles")), Is.Null);
            Assert.That(s.Sequence(LobbyChange.ListMunicipality(Me, 2, "Dover")), Is.Null);

            List<LobbyRole> roles = LobbyRoles.List(s, main, neighbours: Own);
            Assert.That(roles.Where(r => r.Municipality == Over).Select(r => r.Office), Is.EqualTo(new[] { string.Empty, "planner" }));
            Assert.That(roles.Where(r => r.Municipality == 2).Select(r => r.Office), Is.EqualTo(new[] { string.Empty, "councillor" }), "the others work under the main town's");
            Assert.That(roles.Any(r => r.Municipality == Home && r.Office == "shuttles_director"), Is.True, "the scenario's company");

            Assert.That(s.Sequence(LobbyChange.Seat(Me, Friend, Over, "planner")), Is.Null);
            Assert.That(s.Sequence(LobbyChange.SetReady(Friend, true)), Is.Null);
            Assert.That(s.StartProblems(main, neighbours: Own), Is.Empty);
            Assert.That(s.StartProblems(main), Is.Not.Empty, "the main town has no planner");
        }

        // ---- who loses with the company ----------------------------------------------------

        [TestCase("0", "0", "", true, "0", TestName = "Alone in the company")]
        [TestCase("0", "", "", true, "", TestName = "Alone, and the game runs the company")]
        [TestCase("", "", "", true, "", TestName = "Nobody holds an office")]
        [TestCase("0 1", "0 1", "", true, "0 1", TestName = "Everybody runs the company")]
        [TestCase("0 1 2", "1", "", false, "1", TestName = "One of three runs it")]
        [TestCase("0 1", "", "", false, "", TestName = "Two run towns, the game the company")]
        [TestCase("0 1 2", "1 2", "1", false, "2", TestName = "One lost before")]
        [TestCase("0 1", "0", "1", true, "0", TestName = "The last one left loses too")]
        [TestCase("0 1", "1", "1", false, "", TestName = "Nobody loses twice")]
        public void OnlyThoseWhoRunTheCompanyLoseWithIt(string players, string team, string before, bool everybody, string losers)
        {
            int[] Numbers(string s) => s.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            Assert.That(ScenarioLoss.IsForEverybody(Numbers(players), Numbers(team), Numbers(before), out IReadOnlyList<int> lost), Is.EqualTo(everybody));
            Assert.That(lost, Is.EqualTo(Numbers(losers)));
        }

        [Test]
        public void EveryPersonInAnOfficeOfAnyTownPlays()
        {
            const int abroad = 2, dropped = 3;
            GovernanceSession.EndGame();
            try
            {
                Assert.That(ScenarioLoss.Players(), Is.Empty);
                Assert.That(ScenarioLoss.TeamOf(null, "shuttles"), Is.Empty);
                GovernanceState home = GovernanceSession.Start(WithShuttles(), VacancyPolicy.Ai);
                home.SetElected("mayor", Me);
                home.TakeOffice(Friend, "shuttles_director");
                home.TakeOffice(dropped, "councillor");
                home.Drop(dropped);
                GovernanceSession.StartNeighbour(Over, Town(), VacancyPolicy.Ai).SetElected("mayor", abroad);
                Assert.That(GovernanceSession.SeatIn(abroad, Over), Is.True);

                Assert.That(ScenarioLoss.Players(), Is.EqualTo(new[] { Me, Friend, abroad, dropped }), "one who dropped out may come back");
                Assert.That(ScenarioLoss.TeamOf(home, "shuttles"), Is.EqualTo(new[] { Friend }));
                Assert.That(ScenarioLoss.TeamOf(home, "buses"), Is.Empty);
            }
            finally
            {
                GovernanceSession.EndGame();
            }
        }
    }
}
