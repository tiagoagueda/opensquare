using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Politics;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// #1069 F58: a government loaded with a snapshot is running before the
    /// first command is checked, so a player without the office is refused on
    /// the machine that just loaded, as on every other, even while a shared
    /// pause runs only <see cref="ApplyCommandsSystem"/>.
    /// </summary>
    public class GovernanceBeforeCommandsTests
    {
        World m_World;
        Action<long> m_StartPending, m_StartPolitics;

        [SetUp]
        public void SetUp()
        {
            CommandQueue.Clear();
            GovernanceSession.EndGame();
            PoliticsSession.Reset();
            m_StartPending = GovernanceSession.StartPending;
            m_StartPolitics = PoliticsSession.StartPending;
        }

        [TearDown]
        public void TearDown()
        {
            CommandQueue.Clear();
            GovernanceSession.EndGame();
            m_World?.Dispose();
            m_World = null;
            GovernanceSession.StartPending = m_StartPending;
            PoliticsSession.StartPending = m_StartPolitics;
            PoliticsSession.Reset();
            Rules.Clear();
        }

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static IReadOnlyDictionary<string, object> Office(string id, params (string key, object value)[] extra)
        {
            var d = new Dictionary<string, object> { ["id"] = id, ["level"] = "town" };
            foreach ((string key, object value) in extra) d[key] = value;
            return d;
        }

        /// <summary>A mayor, a treasurer and councillors.</summary>
        static GovernanceDefinition Town() =>
            GovernanceReader.Read(new DataTable(Map(
                ("id", "town"),
                ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
                ("bodies", List(Map(("id", "council"), ("level", "town")))),
                ("offices", List(
                    Office("pm", ("level", "nation"), ("head", true), ("playable", "god_mode"), ("permissions", List("state.*"))),
                    Office("mayor", ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"),
                        ("permissions", List("politics.*", "team.*", "finance.budget"))),
                    Office("treasurer", ("appointed_by", "mayor"), ("playable", true), ("permissions", List("finance.*", "politics.vote"))),
                    Office("councillor", ("body", "council"), ("elected_by", "council"), ("playable", true), ("max_holders", 21.0),
                        ("permissions", List("politics.vote", "politics.petition", "politics.motion"))))),
                ("opposition_office", "councillor")), "test"), "test");

        const int Host = 0, Friend = 1;

        [Test]
        public void ALoadedGovernmentChecksTheFirstCommands()
        {
            // The coordinator's government, as a snapshot carries it: the host is mayor, the friend holds nothing.
            GovernanceState running = GovernanceSession.Start(Town(), VacancyPolicy.Ai);
            running.SyncElection(Host, true);
            byte[] saved;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                running.Write(w);
                GovernanceSession.WriteMunicipalities(w);
                w.Flush();
                saved = ms.ToArray();
            }

            // The joiner has loaded it: the bytes wait, and no government runs yet.
            GovernanceSession.EndGame();
            GovernanceSession.PendingLoad = saved;
            int started = 0;
            GovernanceSession.StartPending = _ =>
            {
                started++;
                GovernanceSession.Start(Town(), VacancyPolicy.Ai);
            };

            m_World = new World("governance before commands");
            SystemHandle clock = m_World.CreateSystem<SimClockSystem>();
            clock.Update(m_World.Unmanaged);
            ApplyCommandsSystem apply = m_World.CreateSystemManaged<ApplyCommandsSystem>();

            // Only the commands run (a shared pause): the friend's tax change is refused all the same.
            CommandQueue.Enqueue(new SetTaxRateCommand("income", 300, 0, 800), Friend);
            apply.Update();

            Assert.That(started, Is.EqualTo(1), "the government started before the command was checked");
            Assert.That(GovernanceSession.PendingLoad, Is.Null);
            Assert.That(GovernanceSession.Current, Is.Not.Null);
            Assert.That(GovernanceSession.Current.Allows(Friend, Permissions.FinanceTaxes), Is.False);
            Assert.That(CommandQueue.History.Count, Is.EqualTo(0), "refused, as on the machines whose government runs");
        }

        /// <summary>
        /// Issues #1790 and #1794: with nothing ordered on a loaded game's first tick, its politics and its government
        /// run all the same before the systems that may close a month or a quarter on it.
        /// </summary>
        [Test]
        public void ALoadedGamesPoliticsAndGovernmentRunBeforeAQuietFirstTick()
        {
            GovernanceState running = GovernanceSession.Start(Town(), VacancyPolicy.Ai);
            running.SyncElection(Host, true);
            byte[] government;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                running.Write(w);
                GovernanceSession.WriteMunicipalities(w);
                w.Flush();
                government = ms.ToArray();
            }

            GovernanceSession.EndGame();
            GovernanceSession.PendingLoad = government;
            PoliticsSession.PendingLoad = new byte[] { 1 };
            var order = new List<string>();
            PoliticsSession.StartPending = _ =>
            {
                PoliticsSession.PendingLoad = null;
                order.Add("politics");
            };
            GovernanceSession.StartPending = _ =>
            {
                order.Add("government");
                GovernanceSession.Start(Town(), VacancyPolicy.Ai);
            };

            m_World = new World("quiet first tick");
            m_World.CreateSystem<SimClockSystem>().Update(m_World.Unmanaged);
            ApplyCommandsSystem apply = m_World.CreateSystemManaged<ApplyCommandsSystem>();
            apply.Update();
            Assert.That(order, Is.EqualTo(new[] { "politics", "government" }), "the government's start asks who is mayor");
            apply.Update();
            Assert.That(order.Count, Is.EqualTo(2), "once");
        }

        /// <summary>What a town of 12 000 gets from the state in the month that closes now.</summary>
        static long TransferNow()
        {
            long start = GameCalendar.ToMilliseconds(2026, 1, 1);
            var b = new MunicipalBudget(new FixedFiscalRules(), start);
            b.CloseMonth(start + 31 * EconomyMath.MsPerDay, 12_000, _ => true);
            return b.History[b.History.Count - 1].Income.Where(l => l.Key.StartsWith("transfer:", StringComparison.Ordinal)).Sum(l => l.Value);
        }

        /// <summary>Issue #1794: saved on the last tick of a month, the loaded game closes it with the state's budget of the year, as the one that ran on.</summary>
        [Test]
        public void AMonthClosedOnALoadedGamesFirstTickPaysTheStatesBudget()
        {
            using (ModPackage package = ModPackage.Open(Path.Combine(UnityEngine.Application.streamingAssetsPath, "Packages", "core.rules")))
            {
                Rules.Activate(Ruleset.Load(package, package.Manifest.Rulesets[0], SimClock.Create(42, GameCalendar.DefaultStartMs)), false);
            }

            m_World = new World("month closed after a load");
            m_World.CreateSystem<SimClockSystem>().Update(m_World.Unmanaged);
            SimClock clock;
            using (EntityQuery q = m_World.EntityManager.CreateEntityQuery(typeof(SimClock))) clock = q.GetSingleton<SimClock>();

            var ran = new PoliticsWorld(new RulesetPolitics(Rules.Current) { Clock = clock, Municipality = "Test" },
                new PoliticsServices { Voters = new StubVoters { Count = () => 400, Seed = 5 } }, clock.WorldSeed, clock.CalendarMs);
            ran.StepDay(clock.CalendarMs);
            ran.National.BudgetTransferFactorBp = 10_900;
            PoliticsSession.Use(ran);
            long expected = TransferNow();
            byte[] saved;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                ran.Write(w);
                w.Flush();
                saved = ms.ToArray();
            }

            PoliticsSession.EndGame();
            Assert.That(TransferNow(), Is.LessThan(expected), "without politics, the plain formula");
            PoliticsSession.PendingLoad = saved;
            PoliticsSystem politics = m_World.CreateSystemManaged<PoliticsSystem>();
            m_World.CreateSystemManaged<ApplyCommandsSystem>().Update();

            // The politics system has not had its turn yet, and the economy's may come first.
            PoliticsWorld loaded = PoliticsSession.Home;
            Assert.That(loaded, Is.Not.Null);
            Assert.That(TransferNow(), Is.EqualTo(expected));
            politics.Update();
            Assert.That(PoliticsSession.Home, Is.SameAs(loaded), "started once");
        }

        [Test]
        public void OutsideASessionNoGovernmentStillAllowsAPlayersCommand()
        {
            Assert.That(CommandPermissions.MayActUngoverned(Friend), Is.True, "single player without a ruleset, as before");
            Assert.That(CommandPermissions.MayActUngoverned(GovernanceActors.Rules), Is.True);
        }
    }
}
