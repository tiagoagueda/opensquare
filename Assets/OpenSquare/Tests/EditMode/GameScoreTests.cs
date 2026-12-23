using NUnit.Framework;
using OpenSquare.Core.Goals;

namespace OpenSquare.Tests
{
    /// <summary>The city's score (issue #658, docs/design/GOALS.md "The score"). Unity-free.</summary>
    public class GameScoreTests
    {
        static ScoreFacts Good(long residents) => new ScoreFacts
        {
            Residents = residents, ApprovalBp = 7_000, ServedBp = 9_000, BalanceCents = 100, DebtCents = 0,
            MonthIncomeCents = 10_000, MonthSpendingCents = 9_000, GoalsMet = 2,
        };

        [Test]
        public void AnEmptyMapScoresNothing()
        {
            Assert.That(GameScore.Of(new ScoreFacts { ApprovalBp = -1, ServedBp = 10_000, BalanceCents = 1_000_000 }).Total, Is.EqualTo(0));
        }

        [Test]
        public void EachDoublingOfTheCityGivesTheSamePoints()
        {
            Assert.That(GameScore.ResidentPoints(0), Is.EqualTo(0));
            Assert.That(GameScore.ResidentPoints(100), Is.EqualTo(300));
            Assert.That(GameScore.ResidentPoints(300), Is.EqualTo(600));
            Assert.That(GameScore.ResidentPoints(50), Is.EqualTo(150));
            Assert.That(GameScore.ResidentPoints(-5), Is.EqualTo(0));
            int last = 0;
            for (long people = 0; people < 5_000_000; people = people * 5 / 4 + 7)
            {
                int points = GameScore.ResidentPoints(people);
                Assert.That(points, Is.GreaterThanOrEqualTo(last), people + " residents");
                last = points;
            }

            Assert.That(GameScore.ResidentPoints(long.MaxValue), Is.LessThan(10_000));
        }

        [Test]
        public void AWellRunTownBeatsALargePoorCity()
        {
            GameScore town = GameScore.Of(Good(5_000));
            GameScore city = GameScore.Of(new ScoreFacts
            {
                Residents = 100_000, ApprovalBp = 2_000, ServedBp = 3_000, BalanceCents = -1, DebtCents = 1_000_000_000,
                MonthIncomeCents = 10_000, MonthSpendingCents = 20_000,
            });
            Assert.That(town.Total, Is.GreaterThan(city.Total));
            Assert.That(town.Residents, Is.LessThan(city.Residents));
        }

        [Test]
        public void ThePartsAreCappedAndAddUp()
        {
            ScoreFacts f = Good(20_000);
            f.ApprovalBp = 50_000;
            f.ServedBp = 50_000;
            f.GoalsMet = 500;
            GameScore s = GameScore.Of(f);
            Assert.That((s.Approval, s.Services, s.Budget, s.Goals), Is.EqualTo((GameScore.MaxApproval, GameScore.MaxServices, GameScore.MaxBudget, GameScore.MaxGoals)));
            Assert.That(s.Base, Is.EqualTo(s.Residents + s.Approval + s.Services + s.Budget + s.Goals));
            Assert.That(s.Total, Is.EqualTo(s.Base));
            f.BonusPercent = 50;
            Assert.That(GameScore.Of(f).Total, Is.EqualTo(s.Base * 3 / 2));
        }

        [Test]
        public void DebtAndALossCostTheBudgetPoints()
        {
            ScoreFacts f = Good(2_000);
            Assert.That(GameScore.Of(f).Budget, Is.EqualTo(1000));
            f.DebtCents = 60_000; // half a year's income
            Assert.That(GameScore.Of(f).Budget, Is.EqualTo(750));
            f.DebtCents = 120_000;
            Assert.That(GameScore.Of(f).Budget, Is.EqualTo(500));
            f.MonthSpendingCents = 10_001;
            Assert.That(GameScore.Of(f).Budget, Is.EqualTo(0));
            f.MonthIncomeCents = 0;
            Assert.That(GameScore.Of(f).Budget, Is.EqualTo(0), "no income at all");
        }

        [Test]
        public void WithoutPoliticsApprovalCountsHalfAndAHamletCountsInProportion()
        {
            ScoreFacts f = Good(1_000);
            f.ApprovalBp = -1;
            Assert.That(GameScore.Of(f).Approval, Is.EqualTo(500));
            f.Residents = 100;
            Assert.That(GameScore.Of(f).Approval, Is.EqualTo(50));
            Assert.That(GameScore.Of(f).Services, Is.EqualTo(135));
        }
    }
}
