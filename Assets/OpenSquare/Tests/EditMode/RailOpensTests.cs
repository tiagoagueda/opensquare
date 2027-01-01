using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>A goods terminal does not starve the small works it serves (#2121), at any pace of the calendar.</summary>
    public class RailOpensTests
    {
        const int Before = 30, First = 60, After = 180;

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        // The month before the terminal opens, the two after it, and the half year after those.
        static (RailOpensTown town, RailOpensTown.Figures first, RailOpensTown.Figures later) Run(int pace, int trains, int farms = 0, bool haulier = false)
        {
            var town = new RailOpensTown(pace, Math.Max(1, trains), farms: farms, haulier: haulier);
            town.Days(Before);
            if (trains > 0) town.OpenRail();
            string name = (farms > 0 ? $"{farms} farms, a haulier " : "") + $"[rail] pace {pace}, {(trains > 0 ? $"{trains} trains, {town.RailDays} days" : "road alone")}: ";
            RailOpensTown.Figures first = town.Days(First);
            TestContext.WriteLine(name + RailOpensTown.Text("first", first) + "; " + town.CashText());
            RailOpensTown.Figures later = town.Days(After);
            TestContext.WriteLine(name + RailOpensTown.Text("later", later) + "; " + town.CashText() + $"; least cash {town.LeastCash / 100}, closed {town.Closed}");
            if (farms > 0) TestContext.WriteLine(name + $"town {town.TownOrders} orders {town.TownKg / 1000} t, {town.Hauls} hauls, at most {town.MostWaiting} waiting for a lorry");
            return (town, first, later);
        }

        [Test]
        public void TheWorksGoOnAsByRoadAlone([Values(RailOpensTown.Day, RailOpensTown.Week, RailOpensTown.Month, RailOpensTown.Quarter)] int pace)
        {
            Compare(pace, 0, false);
        }

        /// <summary>The same with three farms in town that sell a little grain each, and a haulier whose lorries come later.</summary>
        [Test]
        public void TheWorksGoOnWithSellersAndAHaulierInTown([Values(RailOpensTown.Day, RailOpensTown.Week, RailOpensTown.Month, RailOpensTown.Quarter)] int pace)
        {
            foreach (RailOpensTown town in Compare(pace, 3, true))
            {
                Assert.That(town.TownOrders, Is.GreaterThan(0), "the farms sell");
                Assert.That(town.Hauls, Is.GreaterThan(0), "the haulier drives");
            }
        }

        static List<RailOpensTown> Compare(int pace, int farms, bool haulier)
        {
            var towns = new List<RailOpensTown>();
            (RailOpensTown _, RailOpensTown.Figures road, RailOpensTown.Figures roadLater) = Run(pace, 0, farms, haulier);
            Assert.That(roadLater.ShortPercent, Is.LessThan(5), "by road alone, whoever sells in town");
            foreach ((int trains, (RailOpensTown town, RailOpensTown.Figures first, RailOpensTown.Figures later)) in new[] { 2, 1 }.Select(n => (n, Run(pace, n, farms, haulier))).ToList())
            {
                Assert.That(town.Closed, Is.Zero);
                Assert.That(town.LeastCash, Is.GreaterThan(0));
                Assert.That(first.MadePercent, Is.GreaterThan(road.MadePercent - 5), $"{trains} trains, until goods come by rail");
                Assert.That(later.MadePercent, Is.GreaterThan(roadLater.MadePercent - 5), $"{trains} trains, later");
                Assert.That(first.ShortPercent, Is.LessThan(road.ShortPercent + 5), $"{trains} trains");
                Assert.That(later.RailKg, Is.GreaterThan(0), "and goods do go by rail");
                towns.Add(town);
            }

            return towns;
        }
    }
}
