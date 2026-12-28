using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;

namespace OpenSquare.Tests
{
    /// <summary>The disaster relief fund (issue #768): the monthly set-aside, its cap, paying repairs, saving.</summary>
    public class ReliefFundTests
    {
        const long Taxes = 1_000_000_00;

        static MunicipalBudget Budget() => new MunicipalBudget(new FixedFiscalRules(), GameCalendar.ToMilliseconds(2030, 1, 1));

        // Takes the month's taxes and closes it, the next month starting after it.
        static void Close(MunicipalBudget b, int month)
        {
            b.Receive("tax:income", Taxes);
            b.CloseMonth(GameCalendar.ToMilliseconds(2030 + month / 12, month % 12 + 1, 1), 0, _ => true);
        }

        [Test]
        public void TheShareOfAClosedMonthsTaxesGoesInOnce()
        {
            MunicipalBudget b = Budget();
            var fund = new ReliefFund();
            fund.SetRate(2);
            Close(b, 1);
            long before = b.BalanceCents;
            Assert.That(fund.MonthClosed(b), Is.EqualTo(Taxes / 50));
            Assert.That(fund.MonthClosed(b), Is.EqualTo(0));
            Assert.That(fund.BalanceCents, Is.EqualTo(Taxes / 50));
            Assert.That(b.BalanceCents, Is.EqualTo(before - Taxes / 50));
            Assert.That(b.Current.Expenses[ReliefFund.SetAsideLine], Is.EqualTo(Taxes / 50));
        }

        [Test]
        public void OffByDefaultAndTurningItOnSetsNothingAsideForPastMonths()
        {
            MunicipalBudget b = Budget();
            var fund = new ReliefFund();
            Close(b, 1);
            Assert.That(fund.MonthClosed(b), Is.EqualTo(0));
            fund.SetRate(5);
            Assert.That(fund.MonthClosed(b), Is.EqualTo(0));
            Close(b, 2);
            Assert.That(fund.MonthClosed(b), Is.EqualTo(Taxes / 20));
        }

        [Test]
        public void TheRateIsKeptInRange()
        {
            var fund = new ReliefFund();
            fund.SetRate(9);
            Assert.That(fund.RatePercent, Is.EqualTo(ReliefFund.MaxRatePercent));
            fund.SetRate(-1);
            Assert.That(fund.RatePercent, Is.EqualTo(0));
        }

        [Test]
        public void TheFundStopsAtATenthOfAYearsRevenue()
        {
            MunicipalBudget b = Budget();
            var fund = new ReliefFund();
            fund.SetRate(5);
            for (int month = 1; month <= 40; month++)
            {
                Close(b, month);
                fund.MonthClosed(b);
            }

            long cap = ReliefFund.CapCents(b);
            Assert.That(cap, Is.GreaterThan(0));
            Assert.That(fund.BalanceCents, Is.LessThanOrEqualTo(cap));
            Assert.That(fund.BalanceCents, Is.GreaterThan(cap - Taxes / 20));
        }

        [Test]
        public void ARepairIsPaidFromTheFundThenTheTreasury()
        {
            MunicipalBudget b = Budget();
            var fund = new ReliefFund();
            fund.SetRate(5);
            Close(b, 1);
            fund.MonthClosed(b);
            long held = fund.BalanceCents, treasury = b.BalanceCents;

            Assert.That(fund.TryPay(b, "damage:roads", held - 100), Is.True);
            Assert.That(b.BalanceCents, Is.EqualTo(treasury));
            Assert.That(fund.BalanceCents, Is.EqualTo(100));

            Assert.That(fund.TryPay(b, "damage:roads", 300), Is.True);
            Assert.That(b.BalanceCents, Is.EqualTo(treasury - 200));
            Assert.That(fund.BalanceCents, Is.EqualTo(0));
            Assert.That(fund.PaidOutCents, Is.EqualTo(held));
            // The bill is booked in full, so the state refunds its share of all of it.
            Assert.That(b.Current.Expenses["damage:roads"], Is.EqualTo(held + 200));
            Assert.That(b.Current.Income[ReliefFund.PayoutLine], Is.EqualTo(held));
        }

        [Test]
        public void NothingMovesWhenTheTreasuryCannotPayTheRest()
        {
            MunicipalBudget b = Budget();
            var fund = new ReliefFund();
            fund.SetRate(5);
            Close(b, 1);
            fund.MonthClosed(b);
            long held = fund.BalanceCents, treasury = b.BalanceCents;
            Assert.That(fund.TryPay(b, "damage:roads", held + treasury + 1), Is.False);
            Assert.That(fund.BalanceCents, Is.EqualTo(held));
            Assert.That(b.BalanceCents, Is.EqualTo(treasury));
        }

        [Test]
        public void FloodDamageIsPaidFromTheFundFirstAndNeverWaits()
        {
            MunicipalBudget b = Budget();
            var fund = new ReliefFund();
            fund.SetRate(5);
            Close(b, 1);
            fund.MonthClosed(b);
            long held = fund.BalanceCents, treasury = b.BalanceCents;
            fund.Pay(b, "flood:roads", held + treasury + 700);
            Assert.That(fund.BalanceCents, Is.EqualTo(0));
            Assert.That(b.BalanceCents, Is.EqualTo(-700));
            Assert.That(b.Current.Income[ReliefFund.PayoutLine], Is.EqualTo(held));
            Assert.That(b.Current.Expenses["flood:roads"], Is.EqualTo(held + treasury + 700));
        }

        [Test]
        public void SavesAndLoads()
        {
            MunicipalBudget b = Budget();
            var fund = new ReliefFund();
            fund.SetRate(3);
            Close(b, 1);
            fund.MonthClosed(b);
            var stream = new MemoryStream();
            fund.Write(new BinaryWriter(stream));
            stream.Position = 0;
            ReliefFund loaded = ReliefFund.Read(new BinaryReader(stream), ReliefFund.SaveVersion);
            Assert.That(loaded.RatePercent, Is.EqualTo(3));
            Assert.That(loaded.BalanceCents, Is.EqualTo(fund.BalanceCents));
            Assert.That(loaded.LastMonth, Is.EqualTo(fund.LastMonth));
            Assert.That(loaded.MonthClosed(b), Is.EqualTo(0));
        }
    }
}
