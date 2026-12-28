using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A scenario's own rules, towns and events (issue #1414, docs/RULESETS.md): each key is read and checked, its
    /// company is added to the ruleset for that game only, a load puts it back, its strikes and storms stop the ferry
    /// and end, and it is lost with the company it names, and only then.
    /// </summary>
    public class ScenarioKeysTests
    {
        const string FullId = "test.tunnel/tunnel";

        const string OwnRules = @"
  rules = {
    transit = {
      operators = { shuttle = { name = 'Shuttle Co', kind = 'commercial' } },
      car_shuttles = { car_fare = 99.5, crossing = { cars_per_year = 1234567 } },
    },
    governance = {
      organisations = {
        { id = 'shuttle_company', name = 'Shuttle Co', kind = 'company', icon = 'car', owns = { 'transit_operator:shuttle' }, capital = 5000000,
          offices = { { id = 'shuttle_director', name = 'Chief executive', playable = true, permissions = { 'transport.lines' } } } },
      },
    },
  },";

        const string Events = @"
  neighbours = { { number = 16, name = 'Coquelles', ruleset = 'core.rules-france/france' } },
  seat = 'shuttle_director',
  lose_on_insolvency = 'shuttle_company',
  ferry_stoppages = {
    { from = { year = 2030, month = 9, day = 1 }, reason = 'strike' },
    { from = { year = 2030, month = 3, day = 2 }, to = { year = 2030, month = 3, day = 4 }, reason = 'storm' },
  },";

        const string Links = @"
  power_links = {
    { id = 'link', on = { year = 2030, month = 5, day = 25 }, company = 'shuttle', tunnel = { x = 10, z = -20.5 },
      stations = {
        { x = -900, z = 300, turn = 90, grid = { { x = -1200, z = 300 }, { x = -1500, z = 310 } } },
        { x = 900, z = 300, type = 'power.converter_vsc', cable = { { x = 800, z = 100 } } },
      } },
  },";

        static string PackagesFolder => Path.Combine(Application.streamingAssetsPath, "Packages");

        static SimClock Clock(int month = 1, int day = 1) => SimClock.Create(42, GameCalendar.ToMilliseconds(2030, month, day, 6));

        static Scenario Make(string keys) =>
            Scenario.FromSource("test.tunnel", "return { id = 'tunnel', ruleset = 'core.rules-uk/district'," + keys + " }", "tunnel.lua", Clock());

        static string Error(string keys) => Assert.Throws<ScriptException>(() => Make(keys)).Message;

        static List<ModPackage> Packages() =>
            new[] { "core.rules-uk", "core.rules-france" }.Select(id => ModPackage.Open(Path.Combine(PackagesFolder, id))).ToList();

        static Ruleset District(List<ModPackage> packages) => NeighbourRules.Load(packages, "core.rules-uk/district", Clock());

        readonly List<World> m_Worlds = new List<World>();

        World NewWorld(SimClock clock)
        {
            var world = new World("Scenario keys " + m_Worlds.Count);
            m_Worlds.Add(world);
            ClockSaveSection.Set(world.EntityManager, clock);
            return world;
        }

        [SetUp]
        public void SetUp()
        {
            Scenarios.Clear();
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = false;
            CompanyAccounts.Reset();
            GovernanceSession.EndGame();
            CommandQueue.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (World w in m_Worlds)
            {
                if (w.IsCreated) w.Dispose();
            }

            m_Worlds.Clear();
            Scenarios.Clear();
            Scenarios.Find = null;
            CommandQueue.Outgoing = null;
            CommandQueue.Clear();
            CompanyAccounts.Reset();
            GovernanceSession.EndGame();
            Rules.Clear();
            GameSetup.Current = new GameSetup();
        }

        // ---- reading ---------------------------------------------------------------------

        [Test]
        public void EveryKeyIsRead()
        {
            using Scenario s = Make(OwnRules + Events);
            Assert.That(s.ExtraRules.Operators.Single().Kind, Is.EqualTo(OperatorKind.Commercial));
            ScenarioTown town = s.Neighbours.Single();
            Assert.That((town.Number, town.Name, town.RulesetId), Is.EqualTo(((byte)16, "Coquelles", "core.rules-france/france")));
            Assert.That((s.Seat, s.LoseOnInsolvency), Is.EqualTo(("shuttle_director", "shuttle_company")));
            Assert.That(s.FerryStoppages.Select(f => f.From.Month), Is.EqualTo(new[] { 3, 9 }), "in date order");
            Assert.That(s.FerryStoppages[1].To, Is.EqualTo(s.FerryStoppages[1].From), "one day when it names no last one");
        }

        [Test]
        public void ItsPowerLinksAreRead()
        {
            using Scenario s = Make(Links);
            ScenarioPowerLink link = s.PowerLinks.Single();
            Assert.That((link.Id, link.Company), Is.EqualTo(("link", "shuttle")));
            Assert.That(link.On, Is.EqualTo(new ScenarioDay(2030, 5, 25)));
            Assert.That((link.Tunnel.X, link.Tunnel.Z), Is.EqualTo((10f, -20.5f)));
            ScenarioPowerStation first = link.Stations[0], second = link.Stations[1];
            Assert.That((first.At.X, first.Turn, first.Type), Is.EqualTo((-900f, 90f, ScenarioPowerStation.UsualType)));
            Assert.That(first.Grid.Select(p => p.X), Is.EqualTo(new[] { -1200f, -1500f }));
            Assert.That((second.Turn, second.Cable.Length, second.Grid.Length), Is.EqualTo((ScenarioPowerStation.FacingItsCable, 1, 0)));
            Assert.That(s.ToDraft().Extra, Does.Contain("power_links"), "the editor writes them back");
        }

        [Test]
        public void AScenarioWithoutThemIsAsBefore()
        {
            using Scenario s = Make("");
            Assert.That((s.ExtraRules, s.Seat, s.LoseOnInsolvency), Is.EqualTo(((ScenarioRules)null, (string)null, (string)null)));
            Assert.That(s.Neighbours, Is.Empty);
            Assert.That(s.FerryStoppages, Is.Empty);
            Assert.That(s.PowerLinks, Is.Empty);
            Assert.That(s.ToDraft().Extra, Is.Empty);
        }

        [TestCase("objectivs = {}", "objectivs")]
        [TestCase("start = { yaer = 2030 }", "yaer")]
        [TestCase("rules = { taxes = {} }", "taxes")]
        [TestCase("rules = { transit = { fares = {} } }", "fares")]
        [TestCase("rules = { transit = { operators = { shuttle = { price = 1 } } } }", "price")]
        [TestCase("rules = { transit = { operators = { ['Shuttle Co'] = {} } } }", "operator's id")]
        [TestCase("rules = { transit = { car_shuttles = { fare = 1 } } }", "fare")]
        [TestCase("rules = { transit = { car_shuttles = { car_fare = -1 } } }", "car_fare")]
        [TestCase("rules = { transit = { car_shuttles = { crossing = { cars = 1 } } } }", "cars")]
        [TestCase("rules = { governance = { offices = {} } }", "offices")]
        [TestCase("neighbours = { { number = 1, ruleset = 'a.b/c' } }", "number")]
        [TestCase("neighbours = { { number = 16, ruleset = 'france' } }", "full id")]
        [TestCase("neighbours = { { number = 16, ruleset = 'a.b/c' }, { number = 16, ruleset = 'a.b/c' } }", "twice")]
        [TestCase("neighbours = { { number = 16, ruleset = 'a.b/c', region = 'x' } }", "region")]
        [TestCase("seat = {}", "seat")]
        [TestCase("ferry_stoppages = { { reason = 'storm' } }", "from")]
        [TestCase("ferry_stoppages = { { from = { year = 2030 }, reason = 'fog' } }", "reason")]
        [TestCase("ferry_stoppages = { { from = { year = 2030, week = 3 }, reason = 'storm' } }", "week")]
        [TestCase("ferry_stoppages = { { from = { year = 2030, month = 2 }, to = { year = 2030 }, reason = 'storm' } }", "before it starts")]
        [TestCase("power_links = { { id = 'a', tunnel = { x = 0, z = 0 } } }", "'on'")]
        [TestCase("power_links = { { id = 'a', on = { year = 2030 } } }", "'tunnel'")]
        [TestCase("power_links = { { id = 'a', on = { year = 2030 }, tunnel = { x = 0 } } }", "'z'")]
        [TestCase("power_links = { { id = 'a', on = { year = 2030 }, tunnel = { x = 0, z = 0 }, stations = { { x = 1, z = 1 } } } }", "'stations'")]
        [TestCase("power_links = { { id = 'a', on = { year = 2030 }, tunnel = { x = 0, z = 0 }, stations = { { x = 1, z = 1, yaw = 3 } } } }", "yaw")]
        public void AMistakeInAKeyIsAnErrorThatNamesIt(string keys, string named) => Assert.That(Error(keys), Does.Contain(named));

        // ---- over a ruleset ----------------------------------------------------------------

        [Test]
        public void ItsCompanyJoinsTheRulesetForThatGameOnly()
        {
            List<ModPackage> packages = Packages();
            using Scenario s = Make(OwnRules + Events);
            using Ruleset uk = District(packages);
            TransitRules own = uk.Transit;
            GovernanceDefinition government = uk.Governance;
            long coach = own.CarShuttles.CoachFareCents;

            s.ApplyTo(uk, packages, Clock());
            Assert.That(uk.HasScenarioRules, Is.True);
            Assert.That(uk.Transit.Operator("shuttle")?.Name, Is.EqualTo("Shuttle Co"));
            Assert.That((uk.Transit.CarShuttles.CarFareCents, uk.Transit.CarShuttles.CoachFareCents), Is.EqualTo((9_950L, coach)), "what it leaves out stays the ruleset's");
            Assert.That(uk.Transit.CarShuttles.Crossing.CarsAYear, Is.EqualTo(1_234_567));
            Assert.That(uk.Governance.Organisation("shuttle_company")?.CapitalCents, Is.EqualTo(500_000_000L));
            s.ApplyTo(uk, packages, Clock());
            Assert.That(uk.Governance.Organisations.Count(o => o.Id == "shuttle_company"), Is.EqualTo(1), "applied again, still one");

            Assert.That(own.Operator("shuttle"), Is.Null);
            Assert.That(government.Organisation("shuttle_company"), Is.Null, "the catalogue's own is shared with other games");
            uk.ApplyScenario(null);
            Assert.That((uk.Transit, uk.Governance, uk.HasScenarioRules), Is.EqualTo((own, government, false)));
        }

        [TestCase("seat = 'county_leader'", "seat")]
        [TestCase("seat = 'mayor'", "seat")]
        [TestCase("lose_on_insolvency = 'shuttle_company'", "no organisation")]
        [TestCase("lose_on_insolvency = 'council_buses'", "public company")]
        [TestCase("neighbours = { { number = 16, ruleset = 'core.rules-france/paris' } }", "core.rules-france/paris")]
        [TestCase("power_links = { { id = 'a', on = { year = 2030 }, company = 'nobody', tunnel = { x = 0, z = 0 }, stations = { { x = 1, z = 1 }, { x = 2, z = 2 } } } }", "power_link:nobody")]
        [TestCase("rules = { transit = { operators = { concession = {} } } }", "already has")]
        [TestCase("rules = { governance = { organisations = { { id = 'x', kind = 'company', owns = { 'transit_operator:nobody' }, offices = { { id = 'x_head', playable = true, permissions = { 'transport.lines' } } } } } } }", "nobody")]
        public void WhatDoesNotFitTheRulesetIsAnError(string keys, string named)
        {
            List<ModPackage> packages = Packages();
            using Scenario s = Make(keys);
            using Ruleset uk = District(packages);
            Assert.That(Assert.Throws<ScriptException>(() => s.ApplyTo(uk, packages, Clock())).Message, Does.Contain(named));
        }

        [Test]
        public void TheLobbyIsGivenTheOfficesOfBothTowns()
        {
            List<ModPackage> packages = Packages();
            using Scenario s = Make(OwnRules + Events);
            ScenarioOffices offices = ScenarioOffices.Of(s, packages, Clock());
            Assert.That(offices.Main.Office("shuttle_director"), Is.Not.Null);
            Assert.That(offices.Main.HeadOffice, Is.EqualTo("council_leader"));
            Assert.That(offices.Of(16).Id, Does.StartWith("core.rules-france/"));
            Assert.That(offices.Of(2), Is.Null);
        }

        [Test]
        public void TheEditorKeepsWhatItCannotShow()
        {
            using Scenario s = Make(OwnRules + Events);
            string lua = ScenarioLuaWriter.Write(s.ToDraft());
            using Scenario read = Scenario.FromSource("test.tunnel", lua, "tunnel.lua", Clock());
            Assert.That(read.ToDraft().Extra, Is.EqualTo(s.ToDraft().Extra));
            Assert.That(read.FerryStoppages.Count, Is.EqualTo(2));
            Assert.That(read.ExtraRules.Operators.Single().Id, Is.EqualTo("shuttle"));
        }

        [Test]
        public void ALoadedGameGetsTheScenariosCompanyBack()
        {
            List<ModPackage> packages = Packages();
            SaveSection[] sections = { new ClockSaveSection(), new ScenarioSaveSection() };
            Scenarios.Find = id => id == FullId ? Make(OwnRules + Events) : null;
            Scenarios.Activate(Make(OwnRules + Events));
            List<SaveChunk> chunks = WorldSaver.Capture(NewWorld(Clock()).EntityManager, sections, new List<string>());

            Scenarios.Clear();
            Rules.Activate(District(packages), true);
            var warnings = new List<string>();
            WorldSaver.Restore(NewWorld(Clock()).EntityManager, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(TransitRules.Current.Operator("shuttle"), Is.Not.Null);
            Assert.That(Rules.Current.Governance.Office("shuttle_director"), Is.Not.Null);
            Assert.That(Scenarios.TakeStarting(), Is.Null, "a loaded game is not a new one: nobody is seated again");
        }

        // ---- events ------------------------------------------------------------------------

        /// <summary>One tick of the scenario at the clock's time, and what it queued.</summary>
        static List<ISimCommand> Tick(World world)
        {
            var queued = new List<ISimCommand>();
            CommandQueue.Outgoing = (c, issuer) =>
            {
                Assert.That(issuer, Is.EqualTo(GovernanceActors.Rules));
                queued.Add(c);
                return true;
            };
            world.GetOrCreateSystemManaged<ScenarioSystem>().Update();
            CommandQueue.Outgoing = null;
            return queued;
        }

        [Test]
        public void AStormStopsTheFerryOnItsDaysAndNoLonger()
        {
            World world = NewWorld(Clock(3, 1));
            CrossingDemand crossings = world.GetOrCreateSystemManaged<CarShuttleSystem>().Crossings;
            Scenarios.Activate(Make(Events));
            Assert.That(Tick(world), Is.Empty);

            ClockSaveSection.Set(world.EntityManager, Clock(3, 2));
            var stop = (SetFerryStoppedCommand)Tick(world).Single();
            Assert.That((stop.Stopped, stop.Reason, stop.LastDayMs), Is.EqualTo((true, FerryStopReason.Storm, GameCalendar.ToMilliseconds(2030, 3, 4))));
            Assert.That(stop.Validate(), Is.Null);
            stop.Apply(world.EntityManager, 1);
            Assert.That(crossings.FerryStopped, Is.True);
            Assert.That(Tick(world), Is.Empty, "said once");

            ClockSaveSection.Set(world.EntityManager, Clock(3, 5));
            var sail = (SetFerryStoppedCommand)Tick(world).Single();
            Assert.That(sail.Validate(), Is.Null);
            sail.Apply(world.EntityManager, 2);
            Assert.That(crossings.FerryStopped, Is.False);
        }

        /// <summary>The clock on a day as it begins.</summary>
        static SimClock NewDay(int month, int day)
        {
            SimClock clock = Clock(month, day);
            clock.PreviousCalendarMs = clock.CalendarMs - GameCalendar.MsPerDay;
            return clock;
        }

        [Test]
        public void ItsPowerLinkIsAskedForFromItsDayUntilItOpened()
        {
            World world = NewWorld(NewDay(5, 24));
            EntityManager em = world.EntityManager;
            Scenarios.Activate(Make(Links));
            Assert.That(Tick(world), Is.Empty);
            ClockSaveSection.Set(em, NewDay(5, 25));
            Assert.That(Tick(world), Is.Empty, "the scenario has not begun");
            new BeginRulesCommand(UnlockMode.ScenarioUnlocks).Apply(em, 1);

            var open = (OpenPowerLinkCommand)Tick(world).Single();
            Assert.That(open.Link.Id, Is.EqualTo("link"));
            Assert.That(open.Validate(), Is.Null);
            open.Apply(em, 2);
            Assert.That(open.Refusal, Is.Not.Null, "there is no map here, so no tunnel");
            Assert.That(RulesStateAccess.HasOpened(em, "link"), Is.False);

            ClockSaveSection.Set(em, NewDay(5, 26));
            Assert.That(Tick(world).Single(), Is.TypeOf<OpenPowerLinkCommand>(), "again the next day");
            new PlayOnAfterScenarioCommand(UnlockMode.AllUnlocked).Apply(em, 3);
            Assert.That(Tick(world).Single(), Is.TypeOf<OpenPowerLinkCommand>(), "after its end too");
            Assert.That(em.HasComponent<RulesState>(RulesStateAccess.GetOrCreate(em)), Is.True);
            RulesStateAccess.PowerLinks(em, RulesStateAccess.GetOrCreate(em)).Add(new OpenedPowerLink { Id = "link", CalendarMs = 5 });
            Assert.That(Tick(world), Is.Empty, "once");
        }

        [Test]
        public void WhichPowerLinksOpenedIsSaved()
        {
            World world = NewWorld(Clock());
            EntityManager em = world.EntityManager;
            SaveSection[] sections = { new ClockSaveSection(), new RulesSaveSection() };
            new BeginRulesCommand(UnlockMode.ScenarioUnlocks, new[] { Features.Metro }).Apply(em, 1);
            List<SaveChunk> before = WorldSaver.Capture(em, sections, new List<string>());
            RulesStateAccess.PowerLinks(em, RulesStateAccess.GetOrCreate(em)).Add(new OpenedPowerLink { Id = "link", CalendarMs = 5 });
            List<SaveChunk> after = WorldSaver.Capture(em, sections, new List<string>());

            World loaded = NewWorld(Clock());
            var warnings = new List<string>();
            WorldSaver.Restore(loaded.EntityManager, after, sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(RulesStateAccess.HasOpened(loaded.EntityManager, "link"), Is.True);
            Assert.That(RulesStateAccess.HasOpened(loaded.EntityManager, "other"), Is.False);

            // Version 3 ended after the players who lost.
            byte[] data = before.Single(c => c.Id == "rules.state").Data;
            var old = before.Where(c => c.Id != "rules.state").ToList();
            old.Add(new SaveChunk("rules.state", 3, data.Take(data.Length - 4).ToArray()));
            WorldSaver.Restore(loaded.EntityManager, old, sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(RulesStateAccess.HasOpened(loaded.EntityManager, "link"), Is.False);
            Assert.That(RulesStateAccess.IsUnlocked(loaded.EntityManager, Features.Metro), Is.False);
        }

        [Test]
        public void AFerryStoppedByAScenarioThatIsGoneSailsAgain()
        {
            World world = NewWorld(Clock(3, 2));
            world.GetOrCreateSystemManaged<CarShuttleSystem>().Crossings.FerryStopped = true;
            Assert.That(((SetFerryStoppedCommand)Tick(world).Single()).Stopped, Is.False);
        }

        [TestCase("lose_on_insolvency = 'shuttle_company'", true)]
        [TestCase("lose_on_insolvency = 'bus_operator'", false)]
        [TestCase("", false)]
        public void OnlyTheCompanyItNamesLosesTheScenario(string keys, bool lost)
        {
            World world = NewWorld(Clock());
            EntityManager em = world.EntityManager;
            Scenarios.Activate(Make(keys));
            new BeginRulesCommand(UnlockMode.ScenarioUnlocks).Apply(em, 1);
            CompanyBook book = CompanyAccounts.Current.Open("shuttle_company", 100, 1);
            Assert.That(Tick(world), Is.Empty, "it is solvent");

            book.Insolvencies = 1;
            List<ISimCommand> queued = Tick(world);
            Assert.That(queued.Count, Is.EqualTo(lost ? 1 : 0));
            foreach (ISimCommand c in queued) c.Apply(em, 2);
            Assert.That(RulesStateAccess.State(em).Outcome, Is.EqualTo(lost ? ScenarioOutcome.Lost : ScenarioOutcome.Running));
            Assert.That(Tick(world), Is.Empty, "once");
        }

        const int Mayor = 0, Director = 1;

        /// <summary>A game of two: one runs the town, the other the shuttle company, in <paramref name="world"/>.</summary>
        static CompanyBook TownAndCompany(World world, out GovernanceState town)
        {
            List<ModPackage> packages = Packages();
            Scenario s = Make(OwnRules + " lose_on_insolvency = 'shuttle_company'");
            using Ruleset uk = District(packages);
            s.ApplyTo(uk, packages, Clock());
            Scenarios.Activate(s);
            town = GovernanceSession.Start(uk.Governance, VacancyPolicy.Ai);
            town.SetElected(town.Definition.HeadOffice, Mayor);
            town.TakeOffice(Director, "shuttle_director");
            new BeginRulesCommand(UnlockMode.ScenarioUnlocks, new[] { Features.Metro }).Apply(world.EntityManager, 1);
            return CompanyAccounts.Current.Open("shuttle_company", 100, 1);
        }

        static void Settle(World world)
        {
            foreach (ISimCommand c in Tick(world)) c.Apply(world.EntityManager, 2);
        }

        static bool Lost(EntityManager em, int player) => RulesStateAccess.TryGetLoser(em, player, out _);

        [Test]
        public void InAGameOfSeveralOnlyTheCompanysPlayersLose()
        {
            World world = NewWorld(Clock());
            EntityManager em = world.EntityManager;
            CompanyBook book = TownAndCompany(world, out GovernanceState town);
            book.Insolvencies = 1;
            Settle(world);
            Assert.That(RulesStateAccess.State(em).Outcome, Is.EqualTo(ScenarioOutcome.Running), "the town plays on");
            Assert.That((Lost(em, Mayor), Lost(em, Director)), Is.EqualTo((false, true)));
            Assert.That(Tick(world), Is.Empty, "once");

            // Each answers for themselves, and the scenario's rules stay for all.
            var playOn = new PlayOnAfterLosingCommand { Issuer = Mayor };
            Assert.That(CommandPermissions.MayChangeRules(playOn, Director), Is.True);
            playOn.Apply(em, 3);
            RulesStateAccess.TryGetLoser(em, Director, out ScenarioLoser loser);
            Assert.That(loser.PlayingOn, Is.False);
            new PlayOnAfterLosingCommand { Issuer = Director }.Apply(em, 3);
            RulesStateAccess.TryGetLoser(em, Director, out loser);
            Assert.That(loser.PlayingOn, Is.True);
            Assert.That(RulesStateAccess.IsUnlocked(em, Features.Metro), Is.False);

            // Offices taken afterwards change nothing by themselves.
            town.SetElected(town.Definition.HeadOffice, Director);
            town.TakeOffice(Mayor, "shuttle_director");
            Assert.That(Tick(world), Is.Empty);
            Assert.That((Lost(em, Mayor), Lost(em, Director)), Is.EqualTo((false, true)));

            // The next insolvency counts for who runs the company then; nobody is left who has not lost.
            book.Insolvencies = 2;
            Settle(world);
            Assert.That(RulesStateAccess.State(em).Outcome, Is.EqualTo(ScenarioOutcome.Lost));
            Assert.That(RulesStateAccess.State(em).LostWithCompany, Is.True);
        }

        [Test]
        public void ACompanyTheGameRunsLosesNobodyInAGameOfSeveral()
        {
            World world = NewWorld(Clock());
            EntityManager em = world.EntityManager;
            CompanyBook book = TownAndCompany(world, out GovernanceState town);
            town.TakeOffice(Director, "bus_operator_director");
            book.Insolvencies = 1;
            Settle(world);
            Assert.That(RulesStateAccess.State(em).Outcome, Is.EqualTo(ScenarioOutcome.Running));
            Assert.That(Lost(em, Mayor) || Lost(em, Director), Is.False);
            Assert.That(Tick(world), Is.Empty, "settled");
        }

        [Test]
        public void AMissedObjectiveIsStillLostForEverybody()
        {
            World world = NewWorld(Clock());
            EntityManager em = world.EntityManager;
            TownAndCompany(world, out _).Insolvencies = 1;
            Settle(world);
            new ObjectiveResultCommand("vehicles", true, ScenarioOutcome.Lost).Apply(em, 3);
            RulesState state = RulesStateAccess.State(em);
            Assert.That((state.Outcome, state.LostWithCompany), Is.EqualTo((ScenarioOutcome.Lost, false)));
        }

        [Test]
        public void WhoLostIsSaved()
        {
            World world = NewWorld(Clock());
            EntityManager em = world.EntityManager;
            SaveSection[] sections = { new ClockSaveSection(), new RulesSaveSection() };
            CompanyBook book = TownAndCompany(world, out _);
            List<SaveChunk> before = WorldSaver.Capture(em, sections, new List<string>());
            book.Insolvencies = 1;
            Settle(world);
            new PlayOnAfterLosingCommand { Issuer = Director }.Apply(em, 3);
            List<SaveChunk> after = WorldSaver.Capture(em, sections, new List<string>());

            World loaded = NewWorld(Clock());
            var warnings = new List<string>();
            WorldSaver.Restore(loaded.EntityManager, after, sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(RulesStateAccess.TryGetLoser(loaded.EntityManager, Director, out ScenarioLoser loser) && loser.PlayingOn, Is.True);
            Assert.That(Lost(loaded.EntityManager, Mayor), Is.False);
            Assert.That(RulesStateAccess.State(loaded.EntityManager).InsolvenciesSettled, Is.EqualTo(1));
            Assert.That(Tick(loaded), Is.Empty, "settled before the save");

            // Version 2 ended after the tax rates: nobody had lost alone. Read over the game above, it forgets who had.
            byte[] data = before.Single(c => c.Id == "rules.state").Data;
            var old = before.Where(c => c.Id != "rules.state").ToList();
            old.Add(new SaveChunk("rules.state", 2, data.Take(data.Length - 13).ToArray()));
            WorldSaver.Restore(loaded.EntityManager, old, sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(Lost(loaded.EntityManager, Director), Is.False);
            Assert.That(RulesStateAccess.State(loaded.EntityManager).InsolvenciesSettled, Is.Zero);
            Assert.That(RulesStateAccess.IsUnlocked(loaded.EntityManager, Features.Metro), Is.False);
        }

        [Test]
        public void AWonScenarioIsNotLostAfterwards()
        {
            World world = NewWorld(Clock());
            EntityManager em = world.EntityManager;
            new BeginRulesCommand(UnlockMode.ScenarioUnlocks).Apply(em, 1);
            new ObjectiveResultCommand("link", false, ScenarioOutcome.Won).Apply(em, 2);
            CompanyAccounts.Current.Open("shuttle_company", 100, 1).Insolvencies = 1;
            new LoseScenarioCommand("shuttle_company").Apply(em, 3);
            Assert.That(RulesStateAccess.State(em).Outcome, Is.EqualTo(ScenarioOutcome.Won));
        }
    }
}
