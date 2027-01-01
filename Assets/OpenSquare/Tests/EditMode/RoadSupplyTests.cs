using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>A town supplied by road works at every pace of the calendar (#1694, #1783), as measured by <see cref="RoadDeliveryDaysBenchmarks"/>.</summary>
    [Category(TestCategories.Slow)]
    public class RoadSupplyTests
    {
        [TearDown]
        public void TearDown() => EconomySession.Reset();

        // The most days on the way (the middle one of all), and the least the works make and most the shops lack, in hundredths.
        [TestCase(CalendarPace.WeekPerHour, 2.0, 95, 5)]
        [TestCase(CalendarPace.MonthPerHour, 5.0, 95, 5)]
        [TestCase(CalendarPace.QuarterPerHour, 12.0, 90, 10)]
        [Timeout(TestTimeouts.Slow)]
        public void WorksKeepRunning(CalendarPace pace, double days, int made, int lacking)
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Packages", "core.economy", "economy", "goods.lua");
            RoadDeliveryDaysBenchmarks.Figures f = RoadDeliveryDaysBenchmarks.Measure(File.ReadAllText(path), pace);
            string all = f.ToString();
            TestContext.Out.WriteLine(all);
            double[] way = f.Days.Select(d => d.days).OrderBy(d => d).ToArray();
            Assert.That(way.Length, Is.GreaterThan(0));
            Assert.That(way[way.Length / 2], Is.LessThanOrEqualTo(days), all);
            Assert.That(f.ByEstimate, Is.Zero, all);
            Assert.That(f.ShortDays * 100, Is.LessThanOrEqualTo(f.WorksDays * lacking), all);
            Assert.That(f.Output.Values.Sum(o => (double)o.made) * 100, Is.GreaterThanOrEqualTo(f.Output.Values.Sum(o => (double)o.could) * made), all);
            Assert.That((double)(f.BoughtCents - f.InTownCents) * 100, Is.LessThanOrEqualTo((double)f.BoughtCents * lacking), all);
            Assert.That(f.EmptyShelves * 100, Is.LessThanOrEqualTo(f.Shelves * lacking), all);
        }
    }
}
