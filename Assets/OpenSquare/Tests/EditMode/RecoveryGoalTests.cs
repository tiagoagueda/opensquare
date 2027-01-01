using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Goals;

namespace OpenSquare.Tests
{
    /// <summary>The recovery goal (issue #769): which calamity it is about, its grant, offering and settling it.</summary>
    public class RecoveryGoalTests
    {
        sealed class Purse : IDamagePurse
        {
            public bool TryPay(DamageRecord record, long cents) => true;
            public void OwnersPay(DamageRecord record, long cents, List<(DamagePayer payer, long cents)> payers) { }
            public void Refund(RecoveryRule rule, long cents) { }
            public bool AidOwner(RecoveryRule rule, DamageKey thing, DamagePayer payer, long cents) => true;
        }

        // A city with a calamity: ten destroyed streets of its own, declared on the first step.
        static CityDamage Calamity()
        {
            var city = new CityDamage { Rule = RecoveryRule.Default };
            for (ulong id = 1; id <= 10; id++)
            {
                city.Damage(new DamageHit
                {
                    Target = DamageTarget.Road, Id = id, SeverityPermille = 1000, Cause = DisasterHazard.Shaking, DisasterId = 1,
                    Size = 100f * id * 10, CityPays = true,
                }, 0);
            }

            city.Step(0, new Purse());
            return city;
        }

        static double? Read(CityDamage city, ChallengeBook book) => RecoveryGoalRules.ShareNow(city, book) / 10_000.0;

        static List<ChallengeAction> Month(CityDamage city, ChallengeBook book, int month) =>
            ChallengePlanner.Month(book, RecoveryGoalRules.Rules(city, book), month, _ => Read(city, book));

        [Test]
        public void ACalamityIsOfferedWithAQuarterOfThePublicLoss()
        {
            CityDamage city = Calamity();
            DamageEvent e = city.Event(1);
            Assert.That(e.Declared, Is.True);
            var book = new ChallengeBook();
            List<ChallengeAction> actions = Month(city, book, 100);
            Assert.That(actions.Count, Is.EqualTo(1));
            Assert.That(actions[0].Id, Is.EqualTo("rebuild_1"));
            Assert.That(actions[0].Outcome, Is.EqualTo(ChallengeState.Offered));
            Assert.That(actions[0].Rule.RewardCents, Is.EqualTo(e.PublicLossCents / 10_000 * 2_500));
            Assert.That(actions[0].Rule.DeadlineMonths, Is.EqualTo(24));
        }

        [Test]
        public void TheGrantStaysWithinWhatAnOfferMayCarry()
        {
            var city = new CityDamage { Rule = RecoveryRule.Default };
            city.Damage(new DamageHit
            {
                Target = DamageTarget.Road, Id = 1, SeverityPermille = 1000, Cause = DisasterHazard.Shaking, DisasterId = 1,
                ValueCents = 20_000_000_000_000L, Size = 10f, CityPays = true,
            }, 0);
            city.Step(0, new Purse());
            Assert.That(RecoveryGoalRules.Rules(city, new ChallengeBook())[0].RewardCents, Is.EqualTo(RecoveryGoalRules.MaxRewardCents));
        }

        [Test]
        public void NoCalamityNoOffer()
        {
            var city = new CityDamage();
            Assert.That(RecoveryGoalRules.Rules(city, new ChallengeBook()), Is.Empty);
            Assert.That(RecoveryGoalRules.ShareNow(city, new ChallengeBook()), Is.EqualTo(0));
        }

        [Test]
        public void AcceptedItIsMetOnceTheCityIsRebuilt()
        {
            CityDamage city = Calamity();
            var book = new ChallengeBook();
            ChallengeRule rule = Month(city, book, 100)[0].Rule;
            book.Offer(rule.Id, 100, rule.RewardCents, rule.DeadlineMonths, rule.CooldownYears);
            Assert.That(book.Accept(rule.Id, 100), Is.Null);
            Assert.That(Month(city, book, 101), Is.Empty);

            var purse = new Purse();
            for (long day = 1; day < 800 && city.Count > 0; day++) city.Step(day, purse);
            Assert.That(city.Count, Is.EqualTo(0));
            List<ChallengeAction> settled = Month(city, book, 110);
            Assert.That(settled.Count, Is.EqualTo(1));
            Assert.That(settled[0].Outcome, Is.EqualTo(ChallengeState.Met));
        }

        [Test]
        public void TooSlowItIsMissedAndNotOfferedAgain()
        {
            CityDamage city = Calamity();
            var book = new ChallengeBook();
            ChallengeRule rule = Month(city, book, 100)[0].Rule;
            book.Offer(rule.Id, 100, rule.RewardCents, rule.DeadlineMonths, rule.CooldownYears);
            book.Accept(rule.Id, 100);
            List<ChallengeAction> late = Month(city, book, 124);
            Assert.That(late[0].Outcome, Is.EqualTo(ChallengeState.Missed));
            book.Close(rule.Id, ChallengeState.Missed, 124);

            Assert.That(Month(city, book, 125), Is.Empty);
            Assert.That(Month(city, book, 500), Is.Empty);
            // Its words stay for the history.
            Assert.That(RecoveryGoalRules.Rules(city, book).Exists(r => r.Id == rule.Id), Is.True);
        }

        [Test]
        public void AnOfferRebuiltBeforeItIsTakenUpLapses()
        {
            CityDamage city = Calamity();
            var book = new ChallengeBook();
            ChallengeRule rule = Month(city, book, 100)[0].Rule;
            book.Offer(rule.Id, 100, rule.RewardCents, rule.DeadlineMonths, rule.CooldownYears);
            var purse = new Purse();
            for (long day = 1; day < 800 && city.Count > 0; day++) city.Step(day, purse);
            List<ChallengeAction> actions = Month(city, book, 101);
            Assert.That(actions.Count, Is.EqualTo(1));
            Assert.That(actions[0].Outcome, Is.EqualTo(ChallengeState.Lapsed));
        }

        [Test]
        public void TheShareCountsRepairsAndDemolitions()
        {
            CityDamage city = Calamity();
            var book = new ChallengeBook();
            Assert.That(RecoveryGoalRules.ShareNow(city, book), Is.EqualTo(0));
            city.Forget(DamageTarget.Road, 1);
            Assert.That(RecoveryGoalRules.ShareNow(city, book), Is.EqualTo(1_000));
        }
    }
}
