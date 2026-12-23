using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Modding;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>A plugin's goals, challenges and modifiers (issue #811, plugin API level 3): reading, judging, cards and queries.</summary>
    public class PluginGoalsTests
    {
        const string Stat = "test_goal_stat";
        long m_Value;

        static SimClock Start => SimClock.Create(1, GameCalendar.DefaultStartMs);

        [SetUp]
        public void SetUp()
        {
            Plugins.Clear();
            GoalRunSession.Reset();
            m_Value = 0;
            RuleStats.Register(Stat, () => m_Value);
        }

        [TearDown]
        public void TearDown()
        {
            Plugins.Clear();
            GoalRunSession.Reset();
            RuleStats.Unregister(Stat);
        }

        static Plugin Read(string table) => Plugin.FromSource("a.mod", "return { id = 'p', api_level = 3, " + table + " }", "plugins/p.lua", Start);

        static ModPackage Package(string table) => ModPackage.FromMemory("id = \"a.mod\"\nversion = \"1.0.0\"\nkind = [\"lua\"]\nplugins = [\"plugins/p.lua\"]\n",
            new Dictionary<string, string> { ["plugins/p.lua"] = "return { id = 'p', " + table + " }" });

        const string Goals = "goals = { { id = 'big', name = 'Big', picture = 'users', at_least = { test_goal_stat = 10 }, deadline_months = 12 }, { id = 'open', name = 'Open', at_least = { test_goal_stat = 100 } } }";

        [Test]
        public void GoalsAreReadWithTheirPluginsName()
        {
            using Plugin p = Read(Goals);
            Assert.That(p.Goals.Select(g => g.Id), Is.EqualTo(new[] { "a.mod/p:big", "a.mod/p:open" }));
            Assert.That(p.Goals[0].Picture, Is.EqualTo("users"));
            Assert.That(p.Goals[0].DeadlineMonths, Is.EqualTo(12));
            Assert.That(p.Goals[0].Goal.Single().Stat, Is.EqualTo(Stat));
        }

        [TestCase("goals = { { id = 'Bad Id', name = 'X', at_least = { population = 1 } } }", "snake_case")]
        [TestCase("goals = { { id = 'x', name = 'X', at_least = { population = 1 } }, { id = 'x', name = 'Y', at_least = { population = 2 } } }", "twice")]
        [TestCase("goals = { { id = 'x', name = 'X', at_least = { no_such_stat = 1 } } }", "no_such_stat")]
        [TestCase("goals = { { id = 'x', name = 'X' } }", "")]
        [TestCase("modifiers = { { id = 'x', name = 'X', score_bonus = 5 } }", "score_bonus")]
        [TestCase("challenges = { { id = 'x', name = 'X', reward = 1, at_least = { population = 1 } } }", "finance.grants")]
        public void ABadListIsRefusedWithItsReason(string table, string expected)
        {
            var e = Assert.Throws<ScriptException>(() => Read(table));
            Assert.That(e.Message, Does.Contain(expected));
        }

        [Test]
        public void ChallengesThatPayNeedThePermission()
        {
            using Plugin p = Read("permissions = { 'finance.grants' }, challenges = { { id = 'x', name = 'X', reward = 5, at_least = { population = 1 } } }");
            Assert.That(p.Challenges.Single().Id, Is.EqualTo("a.mod/p:x"));
            Assert.That(p.Challenges.Single().RewardCents, Is.EqualTo(500));
        }

        [Test]
        public void ModifiersAreReadWithTheirLocksAndBonus()
        {
            const string table = "modifiers = { { id = 'no_air', name = 'No airports', detail = 'None.', picture = 'plane', score_bonus = 0.25, locks = { 'transport.airport' } } }";
            using Plugin p = Read(table);
            GoalModifier m = p.Modifiers.Single();
            Assert.That((m.Id, m.BonusPercent, m.Origin), Is.EqualTo(("a.mod/p:no_air", 25, "a.mod")));
            Assert.That(m.Locks, Is.EqualTo(new[] { "transport.airport" }));

            using ModPackage package = Package(table);
            Assert.That(Plugin.Declarations(package).Single().Modifiers.Single().Id, Is.EqualTo(m.Id), "the new-game page reads them before the package loads");
        }

        [Test]
        public void AGoalIsMetByItsStatisticAndMissedAtItsDeadlineOnce()
        {
            using ModPackage package = Package(Goals);
            Plugins.Load(new[] { package }, Start);
            GoalRun run = GoalRun.Start(null, string.Empty, 100, 0);
            GoalRunSession.Current = run;
            Assert.That(PluginGoalSystem.Judge(run, 111), Is.Empty);

            GoalResultCommand missed = PluginGoalSystem.Judge(run, 112).Single();
            Assert.That((missed.Id, missed.Met), Is.EqualTo(("a.mod/p:big", false)), "the other has no deadline");

            m_Value = 10;
            GoalResultCommand met = PluginGoalSystem.Judge(run, 112).Single();
            Assert.That((met.Id, met.Name, met.Met), Is.EqualTo(("a.mod/p:big", "Big", true)), "met on the last day counts");
            Assert.That(met.Validate(), Is.Null);
            Assert.That(run.Settle(met.Id, met.Met, 112), Is.True);
            Assert.That(PluginGoalSystem.Judge(run, 113), Is.Empty);
        }

        [Test]
        public void ASaveFromBeforeGoalsHasNoDeadline()
        {
            using ModPackage package = Package(Goals);
            Plugins.Load(new[] { package }, Start);
            Assert.That(PluginGoalSystem.Judge(new GoalRun(), 50_000), Is.Empty);
        }

        [Test]
        public void TheQueriesSayGoalsModifiersAndScore()
        {
            using ModPackage package = Package(Goals);
            Plugins.Load(new[] { package }, Start);
            m_Value = 5;
            GoalRunSession.Current = GoalRun.Start(GoalModifiers.Of(new[] { GoalModifiers.NoMotorways }, GoalModifiers.BuiltIn), string.Empty, 0, 0);
            GoalRunSession.Current.Settle("a.mod/p:open", false, 1);

            var goals = PluginGoals.Query().Cast<Dictionary<string, object>>().Where(g => (string)g["kind"] == "goal").ToList();
            Assert.That(goals.Select(g => g["state"]), Is.EqualTo(new object[] { "open", "missed" }));
            Assert.That(goals[0]["progress"], Is.EqualTo(0.5).Within(0.001));

            var modifier = (Dictionary<string, object>)PluginGoals.QueryModifiers().Single();
            Assert.That(modifier["id"], Is.EqualTo("no_motorways"));
            Assert.That(PluginGoals.QueryScore()["finished"], Is.EqualTo(false));
        }
    }
}
