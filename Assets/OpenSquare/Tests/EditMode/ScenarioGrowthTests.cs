using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>How the scenario check plays a town (#1793), Unity-free.</summary>
    public class ScenarioGrowthTests
    {
        static ScenarioGrowth River() => new ScenarioGrowth(ScenarioTowns.Find("river-town"));

        static TownMonth Healthy(double population) => new TownMonth
        {
            Population = population, Homes = population / 2, Households = population / 2, Jobs = population / 2,
            Unemployment = 0.04, Money = 2_000_000, MonthlySpending = 20_000,
        };

        [Test]
        public void ATownGrowsFromItsOwnStreetsAndNeverTwiceOnOneBlock()
        {
            ScenarioGrowth growth = River();
            var taken = new HashSet<(int, int)>();
            for (int i = 0; i < 60; i++)
            {
                (int c, int r) = growth.Next().Value;
                Assert.That(c >= 0 && c < 5 && r >= 0 && r < 4, Is.False, "the first grid is built");
                Assert.That(taken.Add((c, r)), Is.True);
                Assert.That(growth.Missing(c, r).Count, Is.InRange(1, 3), "it shares a street with the town");
                growth.Built(c, r, i);
                Assert.That(growth.Missing(c, r), Is.Empty);
            }

            Assert.That(growth.Blocks, Is.EqualTo(60));
        }

        [Test]
        public void ARefusedBlockIsNotAskedForAgain()
        {
            ScenarioGrowth growth = River();
            (int c, int r) first = growth.Next().Value;
            growth.Refuse(first.c, first.r);
            Assert.That(growth.Next().Value, Is.Not.EqualTo(first));
        }

        [Test]
        public void ItWaitsWhileHomesStandEmptyOrBlocksFillAndGivesWorkToTheWorkless()
        {
            ScenarioGrowth growth = River();
            TownMonth town = Healthy(300);
            Assert.That(growth.BlocksWanted(town, 0), Is.EqualTo(2));
            Assert.That(growth.NextKind(town), Is.EqualTo(TownBlock.Houses));

            TownMonth empty = town;
            empty.Households = town.Homes * 0.7;
            Assert.That(growth.BlocksWanted(empty, 0), Is.Zero);

            for (int i = 0; i < 2; i++)
            {
                (int c, int r) = growth.Next().Value;
                growth.Built(c, r, 0);
            }

            Assert.That(growth.BlocksWanted(town, 1), Is.Zero, "two blocks still fill");
            Assert.That(growth.BlocksWanted(town, ScenarioGrowth.SettleMonths), Is.EqualTo(2));

            TownMonth workless = empty;
            workless.Unemployment = 0.2;
            Assert.That(growth.BlocksWanted(workless, ScenarioGrowth.SettleMonths), Is.GreaterThan(0));
            Assert.That(growth.NextKind(workless), Is.EqualTo(TownBlock.Workshops).Or.EqualTo(TownBlock.Shops));
        }

        [Test]
        public void ItKeepsThreeMonthsOfSpending()
        {
            TownMonth town = Healthy(300);
            Assert.That(ScenarioGrowth.Free(town), Is.EqualTo(1_940_000).Within(0.01));
            town.Money = 50_000;
            Assert.That(ScenarioGrowth.Free(town), Is.Zero);
        }

        [Test]
        public void ServicesComeWithTheResidentsAndOnce()
        {
            ScenarioGrowth growth = River();
            Assert.That(growth.ServicesDue(300), Is.Empty, "the village has its school and clinic");
            List<int> due = growth.ServicesDue(2600);
            Assert.That(due.ConvertAll(i => ScenarioGrowth.Services[i].service), Is.EqualTo(new[] { "police.station", "fire.station" }));
            growth.ServiceBuilt(due[0]);
            Assert.That(growth.ServicesDue(2600).Count, Is.EqualTo(1));

            var full = new ScenarioGrowth(ScenarioTowns.Find("congested-town"));
            Assert.That(full.ServicesDue(4900), Is.Empty);
        }
    }
}
