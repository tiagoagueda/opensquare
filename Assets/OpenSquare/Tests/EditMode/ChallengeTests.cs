using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Achievements;
using OpenSquare.Core.Goals;

namespace OpenSquare.Tests
{
    /// <summary>The state's challenges (issue #651): the book, the monthly planner and progress. Unity-free.</summary>
    public class ChallengeTests
    {
        static ChallengeRule Rule(string id, string stat = "served_health", double target = 0.9, bool atMost = false, string when = null,
            int deadline = 12, long reward = 100_000, int cooldown = 2) => new ChallengeRule
        {
            Id = id, Name = id, Goal = new[] { new GoalPart(stat, atMost, target) },
            OfferWhen = when == null ? null : AchievementCondition.Parse(when),
            DeadlineMonths = deadline, RewardCents = reward, CooldownYears = cooldown,
        };

        static Func<string, double?> Stats(Dictionary<string, double> values) => s => values.TryGetValue(s, out double v) ? v : (double?)null;

        // ---------- progress ----------

        [Test]
        public void ProgressIsTheLowestPartAndFullOnlyWhenMet()
        {
            var goal = new[] { new GoalPart("served_health", false, 0.8), new GoalPart("commute_minutes", true, 25) };
            var stats = new Dictionary<string, double> { ["served_health"] = 0.4, ["commute_minutes"] = 20 };

            Assert.That(ChallengeProgress.Of(goal, Stats(stats)), Is.EqualTo(5_000), "half way to 80 %");
            stats["served_health"] = 0.8;
            stats["commute_minutes"] = 50;
            Assert.That(ChallengeProgress.Of(goal, Stats(stats)), Is.EqualTo(5_000), "a 50-minute commute is half way to 25");
            Assert.That(ChallengeProgress.Met(goal, Stats(stats)), Is.False);
            stats["commute_minutes"] = 25;
            Assert.That(ChallengeProgress.Of(goal, Stats(stats)), Is.EqualTo(10_000));
            Assert.That(ChallengeProgress.Met(goal, Stats(stats)), Is.True);

            stats["served_health"] = 0.79999;
            Assert.That(ChallengeProgress.Of(goal, Stats(stats)), Is.LessThan(10_000), "never full before it is met");
            Assert.That(ChallengeProgress.Met(goal, _ => null), Is.False, "nothing measured is never met");
            Assert.That(ChallengeProgress.Met(Array.Empty<GoalPart>(), Stats(stats)), Is.False);
        }

        // ---------- the book ----------

        [Test]
        public void AnAcceptedChallengeRunsFromAcceptanceAndPaysOnce()
        {
            var book = new ChallengeBook();
            Assert.That(book.Offer("a", 100, 500_000, 24, 3), Is.True);
            Assert.That(book.Offer("a", 100, 500_000, 24, 3), Is.False, "already open");
            Assert.That(book.Accept("a", 101), Is.Null);
            Assert.That(book.Find("a").DeadlineMonth, Is.EqualTo(125));
            Assert.That(book.Accept("a", 101), Is.Not.Null, "no offer left to accept");

            ChallengeEntry met = book.Close("a", ChallengeState.Met, 110);
            Assert.That(met.RewardCents, Is.EqualTo(500_000));
            Assert.That((book.MetCount, book.PaidCents), Is.EqualTo((1, 500_000L)));
            Assert.That(book.Close("a", ChallengeState.Met, 111), Is.Null, "paid once");
            Assert.That(book.MayOffer("a", 500), Is.False, "a met challenge is not offered again");
        }

        [Test]
        public void DecliningOrMissingCoolsItDownAndCostsNothing()
        {
            var book = new ChallengeBook();
            book.Offer("a", 100, 1, 12, 2);
            Assert.That(book.Close("a", ChallengeState.Met, 101), Is.Null, "an offer is not met before it is accepted");
            Assert.That(book.Close("a", ChallengeState.Declined, 101), Is.Not.Null);
            Assert.That(book.MayOffer("a", 124), Is.False);
            Assert.That(book.MayOffer("a", 125), Is.True, "two years later");

            book.Offer("b", 100, 1, 12, 1);
            book.Accept("b", 100);
            Assert.That(book.Close("b", ChallengeState.Declined, 105), Is.Null, "an accepted challenge is not declined");
            book.Close("b", ChallengeState.Missed, 112);
            Assert.That((book.MetCount, book.PaidCents), Is.EqualTo((0, 0L)));
            Assert.That(book.History.Select(e => e.State), Is.EqualTo(new[] { ChallengeState.Declined, ChallengeState.Missed }));
        }

        [Test]
        public void OffersAndAcceptedChallengesAreCapped()
        {
            var book = new ChallengeBook();
            Assert.That(book.Offer("a", 1, 1, 12, 1) && book.Offer("b", 1, 1, 12, 1), Is.True);
            Assert.That(book.Offer("c", 1, 1, 12, 1), Is.False, "two offers at most");
            Assert.That(book.Accept("a", 1) ?? book.Accept("b", 1), Is.Null);
            Assert.That(book.Offer("c", 2, 1, 12, 1), Is.True);
            Assert.That(book.Accept("c", 2), Is.Null);
            Assert.That(book.AcceptedCount, Is.EqualTo(ChallengeBook.MaxAccepted));
            book.Offer("last", 3, 1, 12, 1);
            Assert.That(book.WhyNotAccept("last"), Is.Not.Null, "three under way");
        }

        [Test]
        public void TheBookSavesAndLoadsTheSame()
        {
            var book = new ChallengeBook();
            book.Offer("a", 10, 7, 12, 1);
            book.Offer("b", 10, 9, 24, 2);
            book.Accept("b", 11);
            book.Close("a", ChallengeState.Declined, 11);
            book.Offer("c", 14, 5, 6, 3);

            ChallengeBook again = RoundTrip(book);
            Assert.That(Bytes(again), Is.EqualTo(Bytes(book)));
            Assert.That(again.Find("b").DeadlineMonth, Is.EqualTo(35));
            Assert.That(again.MayOffer("a", 22), Is.False);
            Assert.That(again.LastOfferMonth, Is.EqualTo(14));
        }

        [Test]
        public void ADamagedSaveIsRefused()
        {
            var o = new MemoryStream();
            using (var w = new BinaryWriter(o, System.Text.Encoding.UTF8, true))
            {
                w.Write(0);
                w.Write(0L);
                w.Write(0);
                w.Write(int.MaxValue); // an absurd number of open challenges
            }

            o.Position = 0;
            Assert.Throws<InvalidDataException>(() => ChallengeBook.Read(new BinaryReader(o)));

            var book = new ChallengeBook();
            book.Offer(new string('a', ChallengeRule.MaxIdLength), 1, 1, 1, 1);
            byte[] bytes = Bytes(book);
            Assert.That(RoundTrip(book).Open.Count, Is.EqualTo(1));
            Assert.Throws<EndOfStreamException>(() => ChallengeBook.Read(new BinaryReader(new MemoryStream(bytes, 0, bytes.Length - 5))));
        }

        static byte[] Bytes(ChallengeBook book)
        {
            var o = new MemoryStream();
            using (var w = new BinaryWriter(o)) book.Write(w);
            return o.ToArray();
        }

        static ChallengeBook RoundTrip(ChallengeBook book) => ChallengeBook.Read(new BinaryReader(new MemoryStream(Bytes(book))));

        // ---------- the monthly planner ----------

        [Test]
        public void OffersRotateWithTheMonthAndNeedTheirCondition()
        {
            var rules = new[] { Rule("a"), Rule("b"), Rule("c", when: "population >= 1000") };
            var stats = new Dictionary<string, double> { ["served_health"] = 0.2, ["population"] = 500 };

            Assert.That(ChallengePlanner.Month(new ChallengeBook(), rules, 600, Stats(stats)).Single().Id, Is.EqualTo("a"), "600 is 0 in 3");
            Assert.That(ChallengePlanner.Month(new ChallengeBook(), rules, 601, Stats(stats)).Single().Id, Is.EqualTo("b"));
            Assert.That(ChallengePlanner.Month(new ChallengeBook(), rules, 602, Stats(stats)).Single().Id, Is.EqualTo("a"), "c's condition does not hold");
            stats["population"] = 2000;
            Assert.That(ChallengePlanner.Month(new ChallengeBook(), rules, 602, Stats(stats)).Single().Id, Is.EqualTo("c"));

            stats["served_health"] = 0.95;
            Assert.That(ChallengePlanner.Month(new ChallengeBook(), rules, 600, Stats(stats)), Is.Empty, "a goal already met is not offered");
        }

        [Test]
        public void OffersComeAFewTimesAYear()
        {
            var rules = new[] { Rule("a"), Rule("b"), Rule("c") };
            Func<string, double?> read = _ => 0;
            var book = new ChallengeBook();
            book.Offer("a", 600, 1, 12, 1);
            Assert.That(ChallengePlanner.Month(book, rules, 601, read), Is.Empty, "too soon after the last offer");
            Assert.That(ChallengePlanner.Month(book, rules, 603, read).Select(x => x.ToString()), Is.EqualTo(new[] { "a Lapsed", "b Offered" }),
                "three months on, the unanswered offer lapses and the next comes");
        }

        [Test]
        public void AcceptedChallengesAreJudgedAndOffersLapse()
        {
            var rules = new[] { Rule("met"), Rule("late", stat: "commute_minutes", target: 20, atMost: true), Rule("ignored") };
            var stats = new Dictionary<string, double> { ["served_health"] = 0.95, ["commute_minutes"] = 30 };
            var book = new ChallengeBook();
            book.Offer("met", 100, 1, 12, 1);
            book.Offer("late", 100, 1, 12, 1);
            book.Accept("met", 100);
            book.Accept("late", 100);
            book.Offer("ignored", 101, 1, 12, 1);
            book.Offer("gone", 101, 1, 12, 1); // the ruleset no longer has it

            List<ChallengeAction> early = ChallengePlanner.Month(book, rules, 102, Stats(stats));
            Assert.That(early.Select(a => a.ToString()), Is.EqualTo(new[] { "met Met", "gone Lapsed" }));

            List<ChallengeAction> late = ChallengePlanner.Month(book, rules, 112, Stats(stats));
            Assert.That(late.Select(a => a.ToString()), Is.EqualTo(new[] { "met Met", "late Missed", "ignored Lapsed", "gone Lapsed" }));
        }

        [Test]
        public void TheSameBookAndFiguresGiveTheSameActions()
        {
            var rules = Enumerable.Range(0, 9).Select(i => Rule("r" + i, target: 0.5 + i * 0.05)).ToArray();
            Func<string, double?> read = _ => 0.6;
            for (int month = 0; month < 40; month++)
            {
                string a = string.Join(",", ChallengePlanner.Month(new ChallengeBook(), rules, month, read));
                string b = string.Join(",", ChallengePlanner.Month(new ChallengeBook(), rules, month, read));
                Assert.That(a, Is.EqualTo(b));
            }
        }
    }
}
