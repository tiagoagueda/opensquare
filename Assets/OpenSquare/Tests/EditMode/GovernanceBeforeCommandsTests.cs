using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Politics;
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
        Action<long> m_StartPending;

        [SetUp]
        public void SetUp()
        {
            CommandQueue.Clear();
            GovernanceSession.EndGame();
            m_StartPending = GovernanceSession.StartPending;
        }

        [TearDown]
        public void TearDown()
        {
            CommandQueue.Clear();
            GovernanceSession.EndGame();
            GovernanceSession.StartPending = m_StartPending;
            m_World?.Dispose();
            m_World = null;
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

        [Test]
        public void OutsideASessionNoGovernmentStillAllowsAPlayersCommand()
        {
            Assert.That(CommandPermissions.MayActUngoverned(Friend), Is.True, "single player without a ruleset, as before");
            Assert.That(CommandPermissions.MayActUngoverned(GovernanceActors.Rules), Is.True);
        }
    }
}
