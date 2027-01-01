using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;

namespace OpenSquare.Tests
{
    /// <summary>A town with a port and no road or railway out works at every pace of the calendar (#1694), and so does a refinery on a pipeline, as measured by <see cref="RoadDeliveryDaysBenchmarks"/>.</summary>
    [Category(TestCategories.Slow)]
    public class ShipAndPipelineSupplyTests
    {
        [TearDown]
        public void TearDown() => EconomySession.Reset();

        // The least the works make, and the most days they are short of an input and shelves are empty, in hundredths.
        [TestCase(CalendarPace.DayPerHour, 95, 5)]
        [TestCase(CalendarPace.WeekPerHour, 95, 5)]
        [TestCase(CalendarPace.MonthPerHour, 95, 5)]
        [TestCase(CalendarPace.QuarterPerHour, 95, 5)]
        [Timeout(TestTimeouts.Slow)]
        public void ATownOnShipsKeepsRunning(CalendarPace pace, int made, int lacking)
        {
            RoadDeliveryDaysBenchmarks.Figures f = RoadDeliveryDaysBenchmarks.Measure(RoadDeliveryDaysBenchmarks.Goods(), pace, RoadDeliveryDaysBenchmarks.Supply.Sea, 90, 60);
            string all = f.ToString();
            TestContext.Out.WriteLine(all);
            Assert.That(f.Days.Any(d => d.fromOutside), Is.True, all);
            Assert.That(f.ByEstimate, Is.Zero, all);
            Assert.That(f.ShortDays * 100, Is.LessThanOrEqualTo(f.WorksDays * lacking), all);
            Assert.That(f.Output.Values.Sum(o => (double)o.made) * 100, Is.GreaterThanOrEqualTo(f.Output.Values.Sum(o => (double)o.could) * made), all);
            Assert.That(f.EmptyShelves * 100, Is.LessThanOrEqualTo(f.Shelves * lacking), all);
        }

        [Test]
        [Timeout(TestTimeouts.Slow)]
        public void ARefineryOnAPipelineKeepsRunning([Values(CalendarPace.DayPerHour, CalendarPace.WeekPerHour, CalendarPace.MonthPerHour, CalendarPace.QuarterPerHour)] CalendarPace pace)
        {
            RoadDeliveryDaysBenchmarks.Figures f = RoadDeliveryDaysBenchmarks.Measure(RoadDeliveryDaysBenchmarks.Goods(), pace, RoadDeliveryDaysBenchmarks.Supply.Pipeline);
            string all = f.ToString();
            TestContext.Out.WriteLine(all);
            Assert.That(f.Piped, Is.Not.Empty, all);
            Assert.That(f.Piped.Max(d => d.days), Is.LessThan(1.0), all);
            Assert.That(f.ShortDays, Is.Zero, all);
        }
    }
}
