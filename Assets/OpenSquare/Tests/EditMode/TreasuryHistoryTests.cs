using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>The treasury's daily balances and big movements, and their save (issue #415).</summary>
    public class TreasuryHistoryTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        static GoodsCatalog SmallCatalog()
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            c.Add(new GoodDef { Id = "bread", Cargo = CargoClass.General, WorldPriceCents = 3000_00, HouseholdMicroPerPersonDay = 1000, IncomeElasticityMilli = 300, Necessity = 5 });
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            farm.Outputs.Add(new GoodRate(0, 1000));
            c.Add(farm);
            return c;
        }

        static EconomyWorld World()
        {
            var services = new EconomyServices
            {
                Households = new SyntheticHouseholds(200, new MapPoint(0, 0), 1500, 11),
                Sites = new VirtualSites(),
            };
            return new EconomyWorld(SmallCatalog(), new FixedFiscalRules(), services, 11, Start);
        }

        static void RunDays(EconomyWorld w, int days)
        {
            long now = w.NowMs;
            for (int h = 0; h < days * 24; h++) w.Step(now += EconomyMath.MsPerHour);
        }

        [Test]
        public void ADayIsNotedOnceAndAnEarlierOneIsIgnored()
        {
            var t = new TreasuryHistory();
            t.NoteDay(100, 5_000);
            t.NoteDay(100, 6_000);
            t.NoteDay(99, 1);
            t.NoteDay(101, 7_000);
            Assert.That(t.Days.Select(d => d.Cents), Is.EqualTo(new long[] { 6_000, 7_000 }));
            Assert.That(t.BalanceOn(100), Is.EqualTo(6_000));
            Assert.That(t.BalanceOn(105), Is.EqualTo(7_000));
            Assert.That(t.BalanceOn(50), Is.Null);
        }

        [Test]
        public void OnlyTwoYearsOfDaysAreKept()
        {
            var t = new TreasuryHistory();
            for (int d = 0; d < TreasuryHistory.MaxDays + 50; d++) t.NoteDay(d, d);
            Assert.That(t.Days.Count, Is.EqualTo(TreasuryHistory.MaxDays));
            Assert.That(t.Days[0].Day, Is.EqualTo(50));
        }

        [Test]
        public void TheDailyChangeIsTheAverageOverTheWindowAndNeedsAFewDays()
        {
            var t = new TreasuryHistory();
            Assert.That(t.DailyChange(10, 0), Is.Null);
            t.NoteDay(8, 1_000);
            t.NoteDay(9, 1_000);
            Assert.That(t.DailyChange(10, 1_000), Is.Null, "two days are too few");
            var u = new TreasuryHistory();
            for (int d = 0; d < 20; d++) u.NoteDay(d, 10_000 - d * 100);
            Assert.That(u.DailyChange(20, 8_000), Is.EqualTo(-100), "losing 100 a day");
            Assert.That(u.DailyChange(100, 8_000), Is.Null, "nothing inside the last thirty days");
        }

        [Test]
        public void TheDaysUntilTheMoneyRunsOut()
        {
            Assert.That(TreasuryHistory.DaysUntilEmpty(1_000, -100), Is.EqualTo(10));
            Assert.That(TreasuryHistory.DaysUntilEmpty(1_000, 100), Is.Null, "growing");
            Assert.That(TreasuryHistory.DaysUntilEmpty(-5, -100), Is.Null, "already out");
            Assert.That(TreasuryHistory.DaysUntilEmpty(1_000, null), Is.Null);
        }

        [Test]
        public void OnlyBigMovementsAreKeptAndTheSameLineTheSameDayAddsUp()
        {
            var t = new TreasuryHistory { LargeCents = 1_000 };
            t.NoteMovement(5, "tax:income", 999);
            t.NoteMovement(5, "tax:income", 1_000);
            t.NoteMovement(5, "tax:income", 2_000);
            t.NoteMovement(5, "construction:roads", -3_000);
            t.NoteMovement(6, "construction:roads", -3_000);
            Assert.That(t.Movements.Count, Is.EqualTo(3));
            Assert.That(t.Movements[0].Cents, Is.EqualTo(3_000));
            Assert.That(t.Movements[1].Cents, Is.EqualTo(-3_000));
            for (int i = 0; i < 40; i++) t.NoteMovement(10 + i, "grant:x", 5_000);
            Assert.That(t.Movements.Count, Is.EqualTo(TreasuryHistory.MaxMovements));
        }

        [Test]
        public void TheHistoryIsWrittenAndReadBack()
        {
            var t = new TreasuryHistory { LargeCents = 10 };
            t.NoteDay(1, 500);
            t.NoteDay(2, -40);
            t.NoteMovement(2, "loan:1", 700);
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) t.Write(w);
            stream.Position = 0;
            var back = new TreasuryHistory();
            using (var r = new BinaryReader(stream)) back.Read(r);
            Assert.That(back.Days.Select(d => (d.Day, d.Cents)), Is.EqualTo(t.Days.Select(d => (d.Day, d.Cents))));
            Assert.That(back.Movements.Select(m => (m.Day, m.Line, m.Cents)), Is.EqualTo(new[] { (2, "loan:1", 700L) }));
        }

        [Test]
        public void LinesAreSortedIntoCategories()
        {
            Assert.That(TreasuryCategories.OfIncome("tax:income"), Is.EqualTo(IncomeCategory.Taxes));
            Assert.That(TreasuryCategories.OfIncome("fee:parking"), Is.EqualTo(IncomeCategory.Fees));
            Assert.That(TreasuryCategories.OfIncome("tariff:water"), Is.EqualTo(IncomeCategory.Tariffs));
            Assert.That(TreasuryCategories.OfIncome("transfer:state"), Is.EqualTo(IncomeCategory.Grants));
            Assert.That(TreasuryCategories.OfIncome("sales:recycling"), Is.EqualTo(IncomeCategory.Sales));
            Assert.That(TreasuryCategories.OfIncome("something:new"), Is.EqualTo(IncomeCategory.Other));
            Assert.That(TreasuryCategories.OfSpending("upkeep:water"), Is.EqualTo(SpendingCategory.Upkeep));
            Assert.That(TreasuryCategories.OfSpending("construction:roads"), Is.EqualTo(SpendingCategory.Construction));
            Assert.That(TreasuryCategories.OfSpending("interest:3"), Is.EqualTo(SpendingCategory.Loans));
            Assert.That(TreasuryCategories.OfSpending("overdraft"), Is.EqualTo(SpendingCategory.Loans), "interest on the overdraft (#1788)");
            Assert.That(TreasuryCategories.OfSpending("transit:operations"), Is.EqualTo(SpendingCategory.Upkeep), "running the lines (#1788)");
            Assert.That(TreasuryCategories.OfSpending("disposal:export"), Is.EqualTo(SpendingCategory.Programmes));
            Assert.That(TreasuryCategories.OfSpending(OpenSquare.Core.Services.Deathcare.RegionLine), Is.EqualTo(SpendingCategory.Programmes));
            Assert.That(TreasuryCategories.OfSpending(null), Is.EqualTo(SpendingCategory.Other));
            long[] sums = TreasuryCategories.SumIncome(new System.Collections.Generic.Dictionary<string, long> { ["tax:a"] = 5, ["tax:b"] = 7, ["fee:c"] = 1 });
            Assert.That(sums[(int)IncomeCategory.Taxes], Is.EqualTo(12));
            Assert.That(sums[(int)IncomeCategory.Fees], Is.EqualTo(1));
        }

        [Test]
        public void TheEconomyNotesTheBalanceEveryDayAndKeepsItInASave()
        {
            EconomyWorld w = World();
            RunDays(w, 40);
            Assert.That(w.Treasury.Days.Count, Is.GreaterThanOrEqualTo(39));
            for (int i = 1; i < w.Treasury.Days.Count; i++) Assert.That(w.Treasury.Days[i].Day, Is.EqualTo(w.Treasury.Days[i - 1].Day + 1));
            Assert.That(w.Treasury.Days[0].Cents, Is.EqualTo(new FixedFiscalRules().StartingCashCents));

            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) w.Write(writer);
            var loaded = new EconomyWorld(SmallCatalog(), new FixedFiscalRules(), new EconomyServices(), w.Seed, 0);
            stream.Position = 0;
            using (var reader = new BinaryReader(stream)) loaded.Read(reader);
            Assert.That(loaded.Treasury.Days.Select(d => (d.Day, d.Cents)), Is.EqualTo(w.Treasury.Days.Select(d => (d.Day, d.Cents))));
            Assert.That(loaded.Treasury.Movements.Count, Is.EqualTo(w.Treasury.Movements.Count));
        }

        [Test]
        public void ABigPaymentShowsInTheMovements()
        {
            EconomyWorld w = World();
            RunDays(w, 2);
            w.Budget.Pay("construction:roads", w.Treasury.LargeCents * 3);
            Assert.That(w.Treasury.Movements.Last().Line, Is.EqualTo("construction:roads"));
            Assert.That(w.Treasury.Movements.Last().Cents, Is.EqualTo(-w.Treasury.LargeCents * 3));
        }

        [Test]
        public void AGameSavedBeforeTheHistoryStillLoadsWithoutOne()
        {
            EconomyWorld w = World();
            RunDays(w, 5);
            byte[] tail;
            using (var s = new MemoryStream())
            {
                using (var tw = new BinaryWriter(s, System.Text.Encoding.UTF8, true)) w.Treasury.Write(tw);
                tail = s.ToArray();
            }

            byte[] all;
            using (var s = new MemoryStream())
            {
                using (var ww = new BinaryWriter(s, System.Text.Encoding.UTF8, true)) w.Write(ww);
                all = s.ToArray();
            }

            // Version 12: the same bytes without the treasury's tail, and without the delivery days and what was paid ahead after it, of which there are none (#1694).
            byte[] old = all.Take(all.Length - tail.Length - 4 - 4).ToArray();
            System.BitConverter.GetBytes(12).CopyTo(old, 0);
            var loaded = new EconomyWorld(SmallCatalog(), new FixedFiscalRules(), new EconomyServices(), w.Seed, 0);
            using (var reader = new BinaryReader(new MemoryStream(old))) loaded.Read(reader);
            Assert.That(loaded.Treasury.Days, Is.Empty);
            Assert.That(loaded.Budget.BalanceCents, Is.EqualTo(w.Budget.BalanceCents));
        }

        [Test]
        public void AFigureTrendNeedsDaysAndFollowsTheWindow()
        {
            var t = new FigureTrend();
            Assert.That(t.TryGetChange(out _, out _), Is.False);
            t.Note(10, 100);
            t.Note(11, 110);
            Assert.That(t.TryGetChange(out _, out _), Is.False, "too few days");
            t.Note(13, 160);
            Assert.That(t.TryGetChange(out long change, out int days), Is.True);
            Assert.That((change, days), Is.EqualTo((60L, 3)));
            for (int d = 14; d < 100; d++) t.Note(d, d * 10);
            t.TryGetChange(out change, out days);
            Assert.That(days, Is.EqualTo(FigureTrend.Window));
            t.Note(5, 1);   // back in time (a load): starts again
            Assert.That(t.TryGetChange(out _, out _), Is.False);
        }
    }
}
