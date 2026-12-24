using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Goals;

namespace OpenSquare.Tests
{
    /// <summary>Goals and challenges from other features and plugins (issue #811): the registries and the planner's urgent offers. Unity-free.</summary>
    public class GoalCardsTests
    {
        [SetUp]
        [TearDown]
        public void Clear()
        {
            GoalCards.Clear();
            ChallengeSources.Clear();
        }

        static ChallengeRule Rule(string id, bool urgent = false) => new ChallengeRule
        {
            Id = id, Name = id, Goal = new[] { new GoalPart("population", false, 100) }, RewardCents = 1000, Urgent = urgent,
        };

        static double? Nobody(string stat) => 0;

        [Test]
        public void CardsComeBySourceAndEachIdOnce()
        {
            GoalCards.Register("recovery", () => new[] { new GoalCard { Id = "recovery:1" } });
            GoalCards.Register("opposition", () => new[] { new GoalCard { Id = "opposition:b" }, new GoalCard { Id = "opposition:a" }, new GoalCard { Id = "opposition:b" }, new GoalCard() });
            GoalCards.Register("nothing", () => null);
            Assert.That(GoalCards.All().Select(c => c.Id), Is.EqualTo(new[] { "opposition:b", "opposition:a", "recovery:1" }));
            GoalCards.Unregister("opposition");
            Assert.That(GoalCards.All().Count, Is.EqualTo(1));
            Assert.Throws<ArgumentException>(() => GoalCards.Register("", () => null));
        }

        [Test]
        public void SourcesFollowTheRulesetAndNeverReplaceItsRules()
        {
            IReadOnlyList<ChallengeRule> own = new[] { Rule("a"), Rule("b") };
            Assert.That(ChallengeSources.With(own), Is.SameAs(own));
            Assert.That(ChallengeSources.With(null), Is.Empty);
            ChallengeSources.Register("z", () => new[] { Rule("c") });
            ChallengeSources.Register("m", () => new[] { Rule("a"), Rule("d"), Rule(new string('x', ChallengeRule.MaxIdLength + 1)) });
            IReadOnlyList<ChallengeRule> all = ChallengeSources.With(own);
            Assert.That(all.Select(r => r.Id), Is.EqualTo(new[] { "a", "b", "d", "c" }));
            Assert.That(all.Select(r => r.Origin), Is.EqualTo(new[] { "", "", "m", "z" }));
        }

        [Test]
        public void AnUrgentRuleIsOfferedWithoutWaitingForTheGap()
        {
            var book = new ChallengeBook();
            Assert.That(book.Offer("a", 100, 1, 12, 1), Is.True);
            var rules = new[] { Rule("a"), Rule("b"), Rule("flood", urgent: true) };
            List<ChallengeAction> actions = ChallengePlanner.Month(book, rules, 101, Nobody);
            Assert.That(actions.Select(x => x.Id), Is.EqualTo(new[] { "flood" }));
            Assert.That(ChallengePlanner.Month(book, new[] { Rule("a"), Rule("b") }, 101, Nobody), Is.Empty, "the others wait");
        }

        [Test]
        public void UrgentRulesStillWaitForAFreePlaceAndAnUnmetGoal()
        {
            var rules = new[] { Rule("u1", true), Rule("u2", true), Rule("u3", true), Rule("b") };
            var book = new ChallengeBook();
            List<ChallengeAction> actions = ChallengePlanner.Month(book, rules, 100, Nobody);
            Assert.That(actions.Select(x => x.Id), Is.EqualTo(new[] { "u1", "u2" }), "as many as may stand open");
            Assert.That(ChallengePlanner.Month(book, rules, 100, _ => 1000), Is.Empty, "met already");
        }
    }
}
