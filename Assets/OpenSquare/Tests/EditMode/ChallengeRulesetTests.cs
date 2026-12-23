using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Setup;
using OpenSquare.Scripting;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>Challenges as rulesets declare them (issue #651), the shipped lists, and the commands' permissions.</summary>
    public class ChallengeRulesetTests
    {
        static SimClock Clock() => SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6));

        static string PackagesFolder => Path.Combine(Application.streamingAssetsPath, "Packages");

        const string Head = "return { id = 'r', ";

        [TestCase("core.rules", 9)]
        [TestCase("core.rules-france", 8)]
        [TestCase("core.rules-portugal", 8)]
        [TestCase("core.rules-north-america", 9)]
        public void TheShippedRulesetsOfferChallenges(string packageId, int count)
        {
            using ModPackage package = ModPackage.Open(Path.Combine(PackagesFolder, packageId));
            using Ruleset rules = Ruleset.Load(package, package.Manifest.Rulesets[0], Clock());
            Assert.That(rules.Challenges.Count, Is.EqualTo(count));
            foreach (ChallengeRule c in rules.Challenges)
            {
                Assert.That(c.RewardCents, Is.GreaterThan(0), c.Id);
                Assert.That(c.Goal, Is.Not.Empty, c.Id);
                Assert.That(c.OfferWhen, Is.Not.Null, c.Id + ": a challenge waits for its moment");
                Assert.That(c.Goal.All(p => RuleStats.IsKnown(p.Stat)), Is.True, c.Id);
            }
        }

        [Test]
        public void AnInlineListIsRead()
        {
            using Ruleset r = Ruleset.FromSource("a.mod", Head + @"challenges = {
                { id = 'quick', name = 'Quick', at_least = { served_fire = 0.9 }, at_most = { commute_minutes = 30 },
                  offer_when = 'population >= 10', deadline_months = 6, reward = 1234.5, cooldown_years = 1 } } }", "r.lua", Clock());
            ChallengeRule c = r.Challenges.Single();
            Assert.That((c.Id, c.DeadlineMonths, c.RewardCents, c.CooldownYears), Is.EqualTo(("quick", 6, 123_450L, 1)));
            Assert.That(c.Goal.Select(p => (p.Stat, p.AtMost)), Is.EqualTo(new[] { ("served_fire", false), ("commute_minutes", true) }));
        }

        [TestCase("{ { id = 'x', name = 'X', reward = 1, at_least = { no_such_stat = 1 } } }", Description = "an unknown statistic")]
        [TestCase("{ { id = 'x', name = 'X', reward = 1 } }", Description = "no goal")]
        [TestCase("{ { id = 'x', name = 'X', reward = 0, at_least = { population = 1 } } }", Description = "no reward")]
        [TestCase("{ { id = 'Bad Id', name = 'X', reward = 1, at_least = { population = 1 } } }", Description = "not snake_case")]
        [TestCase("{ { id = 'x', name = 'X', reward = 1, at_least = { population = 1 } }, { id = 'x', name = 'Y', reward = 1, at_least = { population = 2 } } }",
            Description = "an id twice")]
        [TestCase("{ { id = 'x', name = 'X', reward = 1, at_least = { population = 1 }, offer_when = 'population >' } }", Description = "a broken condition")]
        [TestCase("{ { id = 'x', name = 'X', reward = 1, at_least = { population = 1 }, offer_when = 'nothing >= 1' } }", Description = "an unknown statistic in the condition")]
        public void ABadChallengeIsRefusedWhenTheRulesetLoads(string list)
        {
            Assert.Throws<ScriptException>(() => Ruleset.FromSource("a.mod", Head + "challenges = " + list + " }", "r.lua", Clock()));
        }

        [Test]
        public void AFileOfChallengesIsReadFromThePackage()
        {
            const string manifest = "id = \"a.mod\"\nversion = \"1.0.0\"\nrulesets = [\"r.lua\"]\n";
            using ModPackage package = ModPackage.FromMemory(manifest, new Dictionary<string, string>
            {
                ["r.lua"] = Head + "challenges = 'c.lua' }",
                ["c.lua"] = "return { { id = 'one', name = 'One', reward = 10, at_least = { population = 5 } } }",
            });
            using Ruleset r = Ruleset.Load(package, "r.lua", Clock());
            Assert.That(r.Challenges.Single().Id, Is.EqualTo("one"));
        }

        [Test]
        public void ThePlayerAnswersAndTheRulesOfferAndSettle()
        {
            Assert.That(CommandPermissions.For(new AcceptChallengeCommand("a")), Is.EqualTo(CommandPermissions.For(new ApplyForGrantCommand("g"))));
            Assert.That(CommandPermissions.For(new DeclineChallengeCommand("a")), Is.EqualTo(CommandPermissions.For(new ApplyForGrantCommand("g"))));
            Assert.That(CommandPermissions.ChangesRules.ContainsKey(nameof(OfferChallengeCommand)), Is.True);
            Assert.That(CommandPermissions.ChangesRules.ContainsKey(nameof(ChallengeResultCommand)), Is.True);
            Assert.That(new AcceptChallengeCommand(new string('a', ChallengeRule.MaxIdLength + 1)).Validate(), Is.Not.Null, "a peer's long id is refused");
            Assert.That(new ChallengeResultCommand("a", "A", ChallengeState.Offered).Validate(), Is.Not.Null);
        }

        [Test]
        public void ScenariosHaveChallengesOnlyWhenTheyAsk()
        {
            var setup = new GameSetup();
            Assert.That(setup.ChallengesRun(false), Is.True, "on by default");
            setup.Mode = GameMode.Scenario;
            Assert.That(setup.ChallengesRun(false), Is.False);
            Assert.That(setup.ChallengesRun(true), Is.True);
            setup.Challenges = false;
            Assert.That(setup.ChallengesRun(true), Is.False, "the new game turned them off");
        }
    }
}
