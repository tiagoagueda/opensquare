using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lua;
using Lua.Standard;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Multiplayer;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Utilities;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The state's sector ministers, played in god mode (issue #1413): the
    /// shipped hierarchies' ministers and what each may do, acting as the
    /// state person by person (the government, politics, saves), the lobby's
    /// god-mode co-op seats and the telecom backbone's permission. Plain C#
    /// with the Lua interpreter; runs in Unity and with
    /// <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class StateMinistersTests
    {
        const int Me = 0, Friend = 1, Stranger = 2;
        const byte Home = LobbyState.GovernedMunicipality;

        static string PackagesFolder
        {
            get
            {
                string dir = Directory.GetCurrentDirectory();
                for (int i = 0; i < 8 && dir != null; i++, dir = Path.GetDirectoryName(dir))
                {
                    string candidate = Path.Combine(dir, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                }

                Assert.Fail("Assets/StreamingAssets/Packages not found");
                return null;
            }
        }

        static GovernanceDefinition Load(string package, string file)
        {
            string source = File.ReadAllText(Path.Combine(PackagesFolder, package, file));
            LuaState state = LuaState.Create();
            state.OpenBasicLibrary();
            state.OpenStringLibrary();
            state.OpenTableLibrary();
            state.OpenMathLibrary();
            LuaValue[] returned = state.DoStringAsync(source, file).AsTask().GetAwaiter().GetResult();
            Assert.That(returned[0].TryRead(out LuaTable table), Is.True);
            return GovernanceReader.Read(LuaData.ToTable(table, $"{package}: {file}"), package);
        }

        static GovernanceDefinition Generic() => Load("core.rules", "governance/generic.lua");

        // ---- the shipped hierarchies ------------------------------------------------

        [TestCase("core.rules", "governance/generic.lua", "minister_transport", "minister_telecom", "minister_energy")]
        [TestCase("core.rules-portugal", "governance/portugal.lua", "ministro_infraestruturas", "secretario_comunicacoes", "ministro_energia")]
        [TestCase("core.rules-france", "governance/france.lua", "ministre_transports", "ministre_numerique", "ministre_energie")]
        [TestCase("core.rules-uk", "governance/district.lua", "secretary_transport", "secretary_technology", "secretary_energy")]
        [TestCase("core.rules-uk", "governance/unitary.lua", "secretary_transport", "secretary_technology", "secretary_energy")]
        [TestCase("core.rules-uk", "governance/mayor.lua", "secretary_transport", "secretary_technology", "secretary_energy")]
        public void EachHierarchyHasTransportTelecomAndEnergyMinisters(string package, string file, string transport, string telecom, string energy)
        {
            GovernanceDefinition d = Load(package, file);
            foreach (string id in new[] { transport, telecom, energy })
            {
                OfficeDefinition o = d.Office(id);
                Assert.That(o, Is.Not.Null, id);
                Assert.That(o.Playable, Is.EqualTo(Playability.GodMode), id + " is played only in god mode");
                Assert.That(o.AppointedBy, Is.EqualTo(d.StateOffice), id + " answers to the head of government");
                Assert.That(d.Level(o.Level).Kind, Is.EqualTo(LevelKind.State), id);
            }

            Assert.That(d.Office(transport).Grants, Is.EquivalentTo(new[] { Permissions.StateRoads, Permissions.StateRail }));
            Assert.That(d.Office(telecom).Grants, Is.EquivalentTo(new[] { Permissions.StateTelecom }));
            Assert.That(d.Office(energy).Grants, Is.EquivalentTo(new[] { Permissions.StateGrid }));
            Assert.That(d.Office(d.StateOffice).Grants, Does.Contain("state.*"), "the head of government keeps the whole state");
            Assert.That(Permissions.Covers("state.*", Permissions.StateTelecom), Is.True);
        }

        // ---- the government -----------------------------------------------------------

        [Test]
        public void OutsideGodModeNobodyPlaysAMinister()
        {
            GovernanceDefinition d = Generic();
            var s = new GovernanceState(d, VacancyPolicy.Ai);
            s.SyncElection(Me, true);
            Assert.That(s.GodMode, Is.False);
            Assert.That(s.IsPlayableBy("minister_transport", Friend), Is.False);
            Assert.That(s.Appoint(GovernanceActors.Rules, "minister_transport", Friend).Reason, Is.EqualTo("This office is run by the game"));
            Assert.That(s.ActsAsState(Me), Is.False, "the mayor is not the state");
            Assert.That(s.AnyoneActsAsState, Is.False);
        }

        [Test]
        public void InGodModeCoopPlayersShareTheState()
        {
            GovernanceDefinition d = Generic();
            var s = new GovernanceState(d, VacancyPolicy.Ai);
            s.SetGodMode(Me);
            s.SyncElection(Me, true);
            Assert.That(s.Holds(Me, "head_of_government"), Is.True);
            Assert.That(s.GodMode, Is.True);

            // Any person may hold a ministry now, not only the god-mode player.
            Assert.That(s.IsPlayableBy("minister_transport", Friend), Is.True);
            Assert.That(s.Appoint(Me, "minister_transport", Friend).IsDone, Is.True, "the head of government appoints (the mayor's team.*)");
            s.TakeOffice(Stranger, "minister_energy");

            Assert.That(s.Allows(Friend, Permissions.StateRoads), Is.True);
            Assert.That(s.Allows(Friend, Permissions.StateRail), Is.True);
            Assert.That(s.Allows(Friend, Permissions.StateGrid), Is.False, "energy is another ministry's");
            Assert.That(s.Allows(Friend, Permissions.StateTelecom), Is.False);
            Assert.That(s.Allows(Friend, Permissions.StateOversight), Is.False, "the state's say stays with the head of government");
            Assert.That(s.Allows(Friend, Permissions.RoadsBuild), Is.False, "a minister has none of the town's tools");
            Assert.That(s.Allows(Stranger, Permissions.StateGrid), Is.True);
            Assert.That(s.Allows(Stranger, Permissions.StateRoads), Is.False);

            // The head of government keeps every state power, the split ones too.
            foreach (string p in Permissions.Builtin.Where(p => p.StartsWith("state.")))
            {
                Assert.That(s.Allows(Me, p), Is.True, p);
            }

            Assert.That(s.ActsAsState(Me), Is.True);
            Assert.That(s.ActsAsState(Friend), Is.True);
            Assert.That(s.ActsAsState(Stranger), Is.True);
            Assert.That(s.ActsAsState(3), Is.False, "a player without a state office");
            Assert.That(s.ActsAsState(GovernanceActors.Ai), Is.False);
            Assert.That(s.StatePlayers, Is.EqualTo(new[] { Me, Friend, Stranger }));
            Assert.That(s.HeadActsAsState, Is.True, "the mayor is the head of government too");

            // Leaving the ministry ends acting as the state.
            Assert.That(s.Resign(Friend, "minister_transport").IsDone, Is.True);
            Assert.That(s.ActsAsState(Friend), Is.False);
        }

        [Test]
        public void SinglePlayerGodModeIsUnchanged()
        {
            GovernanceDefinition d = Generic();
            var s = new GovernanceState(d);
            s.SetGodMode(Me);
            s.SyncElection(Me, true);
            // Every power but the region's (issue #1408), which are the regional president's, and a company's own (issue #1414): god mode holds neither office.
            foreach (string p in Permissions.Builtin.Where(p => !p.StartsWith("region.", System.StringComparison.Ordinal) && !p.StartsWith("company.", System.StringComparison.Ordinal)))
            {
                Assert.That(s.Allows(Me, p), Is.True, p);
            }

            Assert.That(s.ActsAsState(Me), Is.True);
            Assert.That(s.StatePlayers, Is.EqualTo(new[] { Me }));
        }

        [Test]
        public void GodModeWithTheGameAsHeadOfGovernmentStillLetsPeoplePlayMinisters()
        {
            GovernanceDefinition d = Generic();
            var s = new GovernanceState(d, VacancyPolicy.Ai);
            s.SetGodMode(GovernanceActors.Ai);
            Assert.That(s.GodMode, Is.True);
            Assert.That(s.IsVacant("head_of_government"), Is.True);
            s.TakeOffice(Friend, "minister_telecom");
            Assert.That(s.Allows(Friend, Permissions.StateTelecom), Is.True);
            Assert.That(s.ActsAsState(Friend), Is.True);
            Assert.That(s.HeadActsAsState, Is.False);
        }

        [Test]
        public void SavesCarryGodModeAndTheMinisters()
        {
            GovernanceDefinition d = Generic();
            var s = new GovernanceState(d, VacancyPolicy.Ai);
            s.SetGodMode(GovernanceActors.Ai);
            s.TakeOffice(Friend, "minister_transport");
            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) s.Write(w);
            bytes.Position = 0;
            GovernanceState loaded;
            using (var r = new BinaryReader(bytes)) loaded = GovernanceState.Read(r, d);
            Assert.That(loaded.GodMode, Is.True, "god mode without a person heading the state survives the save");
            Assert.That(loaded.Holds(Friend, "minister_transport"), Is.True);
            Assert.That(loaded.ActsAsState(Friend), Is.True);
            Assert.That(loaded.Allows(Friend, Permissions.StateRail), Is.True);
        }

        // ---- politics -------------------------------------------------------------------

        static PoliticsWorld StateDecides()
        {
            var rules = new SimpleRules();
            rules.Approvals[Decisions.Loan] = new ApprovalRule { By = Approver.State };
            long start = Core.Calendar.GameCalendar.ToMilliseconds(2026, 1, 1);
            var w = new PoliticsWorld(rules, new PoliticsServices { Voters = new StubVoters { Count = () => 600, Seed = 3 } }, 3, start);
            w.StepDay(start);
            return w;
        }

        [Test]
        public void OnlyThoseWhoActAsTheStateDecideAsIt()
        {
            PoliticsWorld w = StateDecides();
            // The transport minister is the state; the mayor (the head) is not.
            w.StateRoles = new StatePlayers(Me, Friend);
            Proposal p = w.Submit(PlayerRequests.Loan(w.PlayerPartyId, 10_000, 5, null));
            Assert.That(p.Stage, Is.EqualTo(ProposalStage.AwaitingDecision), "the head is not the state: it waits for the state's decision");
            Assert.That(w.DecideAsState(p.Id, true, Me), Is.False, "the mayor does not decide as the state");
            Assert.That(w.DecideAsState(p.Id, true, Stranger), Is.False);
            Assert.That(w.DecideAsState(p.Id, true, Friend), Is.True, "the minister does");
            Assert.That(p.Stage, Is.Not.EqualTo(ProposalStage.AwaitingDecision));
        }

        [Test]
        public void AHeadWhoIsTheStateTooHasItsApprovalAtOnce()
        {
            PoliticsWorld w = StateDecides();
            w.StateRoles = new StatePlayers(Me, Me);
            Assert.That(w.Submit(PlayerRequests.Loan(w.PlayerPartyId, 10_000, 5, null)).Stage, Is.EqualTo(ProposalStage.Enacted));
            Assert.That(w.ActsAsState(GovernanceActors.Rules), Is.True, "the rules always may");
        }

        [Test]
        public void TheSessionAsksTheRunningGovernment()
        {
            GovernanceSession.EndGame();
            try
            {
                var roles = new SessionStateRoles(GovernanceSession.HomeMunicipality, true);
                Assert.That(roles.ActsAsState(Friend), Is.True, "no government: god mode as of old, every person");
                Assert.That(new SessionStateRoles(GovernanceSession.HomeMunicipality, false).ActsAsState(Friend), Is.False);

                GovernanceSession.NextGodMode = Me;
                GovernanceState s = GovernanceSession.Start(Generic(), VacancyPolicy.Ai);
                s.SyncElection(Me, true);
                Assert.That(GovernanceSession.NextGodMode, Is.Null, "used once");
                Assert.That(s.GodMode, Is.True);
                Assert.That(roles.ActsAsState(Me), Is.True);
                Assert.That(roles.ActsAsState(Friend), Is.False, "with a government, only its state offices count");
                s.TakeOffice(Friend, "minister_energy");
                Assert.That(roles.ActsAsState(Friend), Is.True);
                Assert.That(roles.HeadActsAsState, Is.True);
            }
            finally
            {
                GovernanceSession.EndGame();
            }
        }

        // ---- the lobby ------------------------------------------------------------------

        static LobbyState TwoPlayers()
        {
            LobbyState s = LobbyState.Create(LobbySessionKind.Mesh, "Ana", new[] { (Home, "Lisboa") });
            Assert.That(s.Sequence(LobbyChange.Join(0, Friend, "Rui")), Is.Null);
            return s;
        }

        [Test]
        public void TheLobbyOffersMinistersOnlyInGodMode()
        {
            GovernanceDefinition d = Generic();
            LobbyState s = TwoPlayers();
            Assert.That(LobbyRoles.List(s, d).Any(r => r.Office != null && r.Office.StartsWith("minister_")), Is.False);
            List<string> god = LobbyRoles.List(s, d, godMode: true).Where(r => r.Office != null && d.Office(r.Office)?.Playable == Playability.GodMode)
                .Select(r => r.Office).ToList();
            Assert.That(god, Is.EquivalentTo(new[] { "minister_transport", "minister_telecom", "minister_energy" }),
                "the head of government goes with the town's head, not as a seat of its own");
        }

        [Test]
        public void AMinistersSeatIsValidOnlyInGodMode()
        {
            GovernanceDefinition d = Generic();
            LobbyState s = TwoPlayers();
            Assert.That(s.SeatProblem(d, Home, "minister_transport", 0, Friend), Is.Not.Null, "not playable outside god mode");
            Assert.That(s.SeatProblem(d, Home, "minister_transport", 0, Friend, godMode: true), Is.Null);
            Assert.That(s.SeatProblem(d, Home, "head_of_government", 0, Friend, godMode: true), Is.Not.Null, "the state's head office goes with the head");
        }

        [Test]
        public void TheGameStartSeatsMinistersOnlyInAGodModeGame()
        {
            GovernanceDefinition d = Generic();
            LobbyState s = TwoPlayers();
            Assert.That(s.Sequence(LobbyChange.Seat(0, Friend, Home, "minister_transport")), Is.Null);
            LobbyStartPlan plan = LobbyStart.Plan(s, Me);

            var plain = new GovernanceState(d, plan.Vacancies);
            List<string> skipped = LobbyStart.ApplyToGovernance(plain, plan);
            Assert.That(skipped, Is.EqualTo(new[] { Friend + ":minister_transport" }), "outside god mode the minister watches");

            var god = new GovernanceState(d, plan.Vacancies);
            god.SetGodMode(plan.GodModePlayer);
            Assert.That(LobbyStart.ApplyToGovernance(god, plan), Is.Empty);
            Assert.That(god.Holds(Friend, "minister_transport"), Is.True);
            Assert.That(god.Holds(Me, "head_of_government"), Is.True, "the head of government stays the head's");
            Assert.That(god.ActsAsState(Friend), Is.True);
        }

        // ---- ministers answer the town's requests ------------------------------------------

        sealed class City : ICityReadings
        {
            public long MoneyCents => 1_000_000_000_00;
            public long DebtCents => 0;
            public int UnemploymentRateBp => 700;
            public int TaxRateBp(string taxId) => 40;
        }

        static readonly long AskFrom = Core.Calendar.GameCalendar.ToMilliseconds(2026, 1, 1);

        static PoliticsServices LobbyServices() => new PoliticsServices { Voters = new StubVoters { Count = () => 800, Seed = 5 }, City = new City() };

        static PoliticsWorld Lobbying(IStateRoles roles)
        {
            var w = new PoliticsWorld(new SimpleRules(), LobbyServices(), 5, AskFrom);
            w.StepDay(AskFrom);
            w.StateRoles = roles;
            return w;
        }

        static void RunDays(PoliticsWorld w, int days)
        {
            long until = w.Day + days;
            while (w.Day < until) w.StepDay((w.Day + 1) * Core.Calendar.GameCalendar.MsPerDay);
        }

        /// <summary>God mode in co-op: I am mayor and head of government, my friend the transport minister, a stranger the energy minister.</summary>
        static GovernanceState Cabinet()
        {
            var s = new GovernanceState(Generic(), VacancyPolicy.Ai);
            s.SetGodMode(Me);
            s.SyncElection(Me, true);
            s.TakeOffice(Friend, "minister_transport");
            s.TakeOffice(Stranger, "minister_energy");
            return s;
        }

        static LobbySpec Motorway() => new LobbySpec { Kind = LobbyKind.Works, Target = "motorway", CostCents = 2_000_000_00, CityShareBp = 1_000 };

        [Test]
        public void EachRequestGoesToTheMinisterOfItsSector()
        {
            GovernanceState s = Cabinet();
            Assert.That(s.AnswererFor(Permissions.StateRoads), Is.EqualTo(Friend));
            Assert.That(s.AnswererFor(Permissions.StateRail), Is.EqualTo(Friend));
            Assert.That(s.AnswererFor(Permissions.StateGrid), Is.EqualTo(Stranger));
            Assert.That(s.StateAnswererFor(Permissions.StateTelecom), Is.EqualTo(Me), "an empty ministry: the head of government answers");
            Assert.That(s.AnswererFor(Permissions.StateTelecom), Is.EqualTo(GovernanceActors.Ai), "who heads the town too, so it is granted at once");
            Assert.That(s.AnswererFor(Permissions.StateTaxes), Is.EqualTo(GovernanceActors.Ai));

            Assert.That(PoliticsWorld.StatePermissionOf(LobbyKind.Works, "motorway"), Is.EqualTo(Permissions.StateRoads));
            Assert.That(PoliticsWorld.StatePermissionOf(LobbyKind.Works, "rail.double"), Is.EqualTo(Permissions.StateRail));
            Assert.That(PoliticsWorld.StatePermissionOf(LobbyKind.Transport, "tram.depot"), Is.EqualTo(Permissions.StateRail));
            Assert.That(PoliticsWorld.StatePermissionOf(LobbyKind.Line, "commuter_rail"), Is.EqualTo(Permissions.StateRail));
            Assert.That(PoliticsWorld.StatePermissionOf(LobbyKind.Grid, "power.substation_400"), Is.EqualTo(Permissions.StateGrid));
            Assert.That(PoliticsWorld.StatePermissionOf(LobbyKind.Grid, "fibre.exchange"), Is.EqualTo(Permissions.StateTelecom));
            Assert.That(PoliticsWorld.StatePermissionOf(LobbyKind.Grid, "fibre.cable_96"), Is.EqualTo(Permissions.StateTelecom));
            Assert.That(PoliticsWorld.StatePermissionOf(LobbyKind.Service, "hospital"), Is.EqualTo(Permissions.StateServices));
            Assert.That(PoliticsWorld.StatePermissionOf(LobbyKind.Funding, ProjectTags.Roads), Is.EqualTo(Permissions.StateTaxes));

            PoliticsWorld w = Lobbying(s);
            LobbyRequest road = w.RequestFromState(Motorway(), out string refusal);
            Assert.That(road, Is.Not.Null, refusal);
            Assert.That(road.Stage, Is.EqualTo(LobbyStage.Waiting), "no longer granted at once");
            Assert.That(road.AnsweredBy, Is.EqualTo(Friend));
            LobbyRequest grid = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Grid, Target = "power.substation_400", CostCents = 1_000_000_00 }, out _);
            Assert.That(w.AnswererOf(grid), Is.EqualTo(Stranger));
            LobbyRequest funding = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Funding, Target = ProjectTags.Water, CostCents = 500_000_00, CityShareBp = 3_000 }, out _);
            Assert.That(funding.Stage, Is.EqualTo(LobbyStage.Granted), "the head of government's own, and they head the town: at once, as before");

            Assert.That(w.RequestsFor(Friend).Select(r => r.Id), Is.EqualTo(new[] { road.Id }));
            Assert.That(w.RequestsFor(Stranger).Select(r => r.Id), Is.EqualTo(new[] { grid.Id }));
            Assert.That(w.RequestsFor(Me), Is.Empty);
        }

        [Test]
        public void AnEmptyMinistryLeavesItToTheHeadOfGovernment()
        {
            // The game heads the town (an AI mayor); I head the government, nobody holds transport.
            var s = new GovernanceState(Generic(), VacancyPolicy.Ai);
            s.SetGodMode(GovernanceActors.Ai);
            s.TakeOffice(Me, "head_of_government");
            s.TakeOffice(Stranger, "minister_energy");
            Assert.That(s.AnswererFor(Permissions.StateRoads), Is.EqualTo(Me));
            Assert.That(s.AnswererFor(Permissions.StateGrid), Is.EqualTo(Stranger));

            PoliticsWorld w = Lobbying(s);
            LobbyRequest r = w.RequestFromState(Motorway(), out string refusal);
            Assert.That(r, Is.Not.Null, refusal);
            Assert.That(w.AnswererOf(r), Is.EqualTo(Me), "the town's request waits for the head of government");

            // When nobody plays the state at all, the state's review decides, as it always has.
            var nobody = new GovernanceState(Generic(), VacancyPolicy.Ai);
            nobody.SetGodMode(GovernanceActors.Ai);
            Assert.That(nobody.AnswererFor(Permissions.StateRoads), Is.EqualTo(GovernanceActors.Ai));
        }

        [Test]
        public void SinglePlayerGodModeStillGrantsAtOnce()
        {
            var s = new GovernanceState(Generic());
            s.SetGodMode(Me);
            s.SyncElection(Me, true);
            PoliticsWorld w = Lobbying(s);
            LobbyRequest r = w.RequestFromState(Motorway(), out _);
            Assert.That(r.Stage, Is.EqualTo(LobbyStage.Granted));
            Assert.That(r.AnsweredBy, Is.EqualTo(GovernanceActors.Ai));
            Assert.That(w.News.Items.Any(i => i.Headline == "Granted by the state: {0}"), Is.False, "the player granted it to themselves: no credit, as before");
        }

        [Test]
        public void OnlyTheMinisterAnswersAndTheTownHearsIt()
        {
            PoliticsWorld w = Lobbying(Cabinet());
            LobbyRequest road = w.RequestFromState(Motorway(), out _);
            LobbyRequest grid = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Grid, Target = "power.substation_400", CostCents = 1_000_000_00 }, out _);
            Assert.That(w.News.Items.Any(i => i.Headline == "The mayor's request to the state: {0}"), Is.True, "the town asks as of old");

            Assert.That(PoliticsWorld.LobbyStatus(road), Is.EqualTo("Asked: a minister answers for the state."), "the card no longer speaks of the quarterly review");
            Assert.That(w.LobbyWaitsFor(road), Is.EqualTo("Asked: waiting for {0} to answer for the state."));
            Assert.That(w.LobbyWaitArgs(road), Is.EqualTo(new object[] { PlayerNames.Of(Friend) }), "it says who");
            Assert.That(w.AnswerLobby(road.Id, true, Stranger, out string refusal), Is.False, "the energy minister has no say on roads");
            Assert.That(refusal, Is.Not.Null);
            Assert.That(w.AnswerLobby(road.Id, true, Me, out _), Is.False, "nor the head of government, while the minister answers");
            Assert.That(road.IsWaiting, Is.True);

            long trust = w.MayorParty.TrustBp;
            long granted = w.National.Budget.GrantedCents;
            var carriedOut = new List<int>();
            w.LobbyGranted += r => carriedOut.Add(r.Id);
            Assert.That(w.AnswerLobby(road.Id, true, Friend, out refusal), Is.True, refusal);
            Assert.That(road.Stage, Is.EqualTo(LobbyStage.Granted));
            Assert.That(carriedOut, Is.EqualTo(new[] { road.Id }), "the works are carried out as for any grant");
            Assert.That(w.National.Budget.GrantedCents, Is.EqualTo(granted + road.StateShareCents), "the state pays its share");
            Assert.That(w.News.Items.Any(i => i.Headline == "Granted by the state: {0}"), Is.True, "the town hears the answer as from the state's review");
            Assert.That(w.MayorParty.TrustBp, Is.GreaterThan(trust));
            Assert.That(w.AnswerLobby(road.Id, false, Friend, out _), Is.False, "answered once");

            Assert.That(w.AnswerLobby(grid.Id, false, Stranger, out refusal), Is.True, refusal);
            Assert.That(grid.Stage, Is.EqualTo(LobbyStage.Refused));
            Assert.That(w.News.Items.Any(i => i.Headline == "Turned down by the state: {0}"), Is.True);
            Assert.That(w.RequestsFor(Friend), Is.Empty);
            Assert.That(w.RequestsFor(Stranger), Is.Empty);
        }

        [Test]
        public void TheReviewLeavesAPersonsRequestToThemButStillShelvesIt()
        {
            PoliticsWorld w = Lobbying(Cabinet());
            LobbyRequest road = w.RequestFromState(Motorway(), out _);
            RunDays(w, 200);
            Assert.That(road.IsWaiting, Is.True, "the quarterly reviews do not decide it for the minister");
            RunDays(w, PoliticsWorld.LobbyShelfDays);
            Assert.That(road.Stage, Is.EqualTo(LobbyStage.Refused), "left too long, it is shelved as the AI state would");
        }

        [Test]
        public void AMinisterWhoLeavesPassesTheirRequestsOn()
        {
            GovernanceState s = Cabinet();
            PoliticsWorld w = Lobbying(s);
            LobbyRequest road = w.RequestFromState(Motorway(), out _);
            Assert.That(s.Resign(Friend, "minister_transport").IsDone, Is.True);
            Assert.That(w.AnswererOf(road), Is.EqualTo(GovernanceActors.Ai), "the head of government heads the town too: the state's review decides it");

            GovernanceState t = Cabinet();
            PoliticsWorld v = Lobbying(t);
            LobbyRequest rail = v.RequestFromState(new LobbySpec { Kind = LobbyKind.Transport, Target = "tram.depot", CostCents = 1_000_000_00 }, out _);
            Assert.That(rail.AnsweredBy, Is.EqualTo(Friend));
            t.TakeOffice(3, "minister_transport");
            Assert.That(t.ActsAsState(Friend), Is.False);
            Assert.That(v.AnswererOf(rail), Is.EqualTo(3), "the new minister takes it on");
            Assert.That(v.AnswerLobby(rail.Id, true, Friend, out _), Is.False, "the old one no longer may");
            Assert.That(v.AnswerLobby(rail.Id, true, 3, out string refusal), Is.True, refusal);
        }

        [Test]
        public void WhoAnswersIsSavedWhileTheRequestWaits()
        {
            GovernanceState s = Cabinet();
            PoliticsWorld a = Lobbying(s);
            LobbyRequest road = a.RequestFromState(Motorway(), out _);
            LobbyRequest grid = a.RequestFromState(new LobbySpec { Kind = LobbyKind.Grid, Target = "power.substation_400", CostCents = 1_000_000_00 }, out _);
            a.AnswerLobby(grid.Id, false, Stranger, out _);

            byte[] saved = SavePolitics(a);
            PoliticsWorld b = LoadPolitics(saved, PoliticsWorld.SaveVersion);
            CollectionAssert.AreEqual(saved, SavePolitics(b), "a loaded game saves to the same bytes");
            Assert.That(b.Lobby(road.Id).AnsweredBy, Is.EqualTo(Friend));
            Assert.That(b.Lobby(grid.Id).AnsweredBy, Is.EqualTo(GovernanceActors.Ai), "answered: nobody left to answer it");
            b.StateRoles = s;
            Assert.That(b.RequestsFor(Friend).Select(r => r.Id), Is.EqualTo(new[] { road.Id }));

            // Version 14 ends before the list; the save section gives it none, so the state's review decides.
            Assert.That(LoadPolitics(saved, 14).Lobby(road.Id).AnsweredBy, Is.EqualTo(GovernanceActors.Ai));
            byte[] upgraded = saved.Take(saved.Length - (4 + 8) - PoliticsSaveBytes.Groups(a)).Concat(new byte[4 + 4 + 1 + PoliticsSaveBytes.EmptyVersion19]).ToArray(); // and no interest groups (#756) or recorded terms (#656) after it
            Assert.That(LoadPolitics(upgraded, PoliticsWorld.SaveVersion).Lobby(road.Id).AnsweredBy, Is.EqualTo(GovernanceActors.Ai));

            // A hostile count is refused.
            byte[] bad = (byte[])saved.Clone();
            int count = bad.Length - (4 + 8) - PoliticsSaveBytes.Groups(a);
            bad[count] = 0xFF;
            bad[count + 1] = 0xFF;
            bad[count + 2] = 0xFF;
            bad[count + 3] = 0x7F;
            Assert.Throws<InvalidDataException>(() => LoadPolitics(bad, PoliticsWorld.SaveVersion));
        }

        static byte[] SavePolitics(PoliticsWorld w)
        {
            using var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes))
            {
                w.Write(o);
            }

            return bytes.ToArray();
        }

        static PoliticsWorld LoadPolitics(byte[] saved, int version)
        {
            using var reader = new BinaryReader(new MemoryStream(saved));
            return PoliticsWorld.Read(reader, new SimpleRules(), LobbyServices(), version);
        }

        // ---- telecoms -----------------------------------------------------------------

        [Test]
        public void TheTelecomBackboneIsTheTelecomMinisters()
        {
            UtilityRules rules = UtilityRules.FromOwners((network, part) =>
                network == "telecom" && part == "backbone" ? UtilityOwner.State : UtilityOwner.Municipal);
            FacilityType exchange = UtilityCatalog.Facility("fibre.exchange");
            Assert.That(exchange, Is.Not.Null);
            Assert.That(Transmission.StateBackbone(rules, exchange), Is.True);
            Assert.That(Transmission.IsStateWork(rules, true, false, exchange), Is.True, "asked of the state, the state places it");
            Assert.That(Transmission.IsStateWork(rules, false, false, exchange), Is.False, "asked by the town, it stays the town's request");
            Assert.That(Transmission.IsStateWork(rules, true, true, exchange), Is.False, "not in the scenario editor");
            Assert.That(Transmission.StatePermission(exchange), Is.EqualTo(Permissions.StateTelecom));

            UtilityRules municipal = UtilityRules.Default();
            Assert.That(Transmission.StateBackbone(municipal, exchange), Is.False, "a backbone the municipality owns is its own");

            Assert.That(NationalAssets.PermissionOf(NationalAssetGroup.Utilities, NationalAssets.UtilityKey(UtilityLayer.TelecomBackbone)),
                Is.EqualTo(Permissions.StateTelecom));
            Assert.That(NationalAssets.PermissionOf(NationalAssetGroup.Utilities, NationalAssets.UtilityKey(UtilityLayer.PowerTransmission)),
                Is.EqualTo(Permissions.StateGrid));
        }
    }
}
