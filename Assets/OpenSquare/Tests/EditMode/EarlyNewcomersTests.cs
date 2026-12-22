using NUnit.Framework;
using OpenSquare.Core.People;

namespace OpenSquare.Tests
{
    /// <summary>The first residents of a small town arrive daily (issue #975).</summary>
    public class EarlyNewcomersTests
    {
        [Test]
        public void OnlySmallTownsAreLookedForDaily()
        {
            Assert.IsTrue(EarlyNewcomers.Applies(0));
            Assert.IsTrue(EarlyNewcomers.Applies(EarlyNewcomers.SmallTownResidents - 1));
            Assert.IsFalse(EarlyNewcomers.Applies(EarlyNewcomers.SmallTownResidents));
            Assert.IsFalse(EarlyNewcomers.Applies(250000));
        }

        [Test]
        public void TheFirstStreetFillsAsItIsBuilt()
        {
            // A monthly share of 0 (two vacant homes, a quarter of them rounds down) still brings a household a day.
            Assert.AreEqual(1, EarlyNewcomers.DailyWanted(0, 60, 0, 2, 7u, 1));
            Assert.AreEqual(1, EarlyNewcomers.DailyWanted(0, 60, 19, 2, 7u, 2));
            Assert.AreEqual(0, EarlyNewcomers.DailyWanted(0, 60, 40, 2, 7u, 3), "past the first residents the share decides");
        }

        [Test]
        public void NobodyComesWithoutHomesOrAttraction()
        {
            Assert.AreEqual(0, EarlyNewcomers.DailyWanted(30, 60, 0, 0, 7u, 1));
            Assert.AreEqual(0, EarlyNewcomers.DailyWanted(30, EarlyNewcomers.MinAttraction - 1, 0, 9, 7u, 1));
        }

        [Test]
        public void TheDaysAddUpToTheMonthsShare()
        {
            foreach (int share in new[] { 3, 15, 30, 47, 100 })
            {
                int sum = 0;
                for (int day = 0; day < EarlyNewcomers.DaysPerMonth; day++)
                {
                    sum += EarlyNewcomers.DailyWanted(share, 60, 300, 10000, 12345u, 20000 + day);
                }

                // The whole days' worth is certain, the remainder is a chance of one more a day: within the remainder of the share.
                int whole = share / EarlyNewcomers.DaysPerMonth * EarlyNewcomers.DaysPerMonth;
                Assert.GreaterOrEqual(sum, whole, "share " + share);
                Assert.LessOrEqual(sum, whole + EarlyNewcomers.DaysPerMonth, "share " + share);
                // And near the share itself: a draw is not a coin flip away from it.
                Assert.That(sum, Is.InRange(share - 12, share + 12), "share " + share);
            }
        }

        [Test]
        public void NeverMoreThanTheVacantHomes()
        {
            Assert.AreEqual(3, EarlyNewcomers.DailyWanted(9000, 90, 300, 3, 1u, 5));
        }

        [Test]
        public void TheSameSeedAndDayGiveTheSameAnswer()
        {
            for (int day = 0; day < 50; day++)
            {
                Assert.AreEqual(EarlyNewcomers.DailyWanted(17, 60, 100, 99, 99u, day), EarlyNewcomers.DailyWanted(17, 60, 100, 99, 99u, day));
            }

            Assert.AreNotEqual(EarlyNewcomers.Draw(1u, 10), EarlyNewcomers.Draw(2u, 10));
        }
    }
}
