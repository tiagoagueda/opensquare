using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;

namespace OpenSquare.Tests
{
    /// <summary>Jet fuel by rail (issue #1421, decision AF4; docs/AVIATION.md "Fuel"): tank racks near a farm, a railway into it, and what the day's step brings.</summary>
    public class AirportFuelRailTests
    {
        const long Day = 100;

        [SetUp, TearDown]
        public void Reset() => AerodromeRules.Set(null, null);

        /// <summary>An airport with a farm of 95 by 40 m at (-1000, -600): 600 m³ in three tanks, 400 m³ usable, 240 m³ in them at the start.</summary>
        static Airport WithFarm(int m3 = 600, int number = 1)
        {
            Airport a = AirportCargoTests.Field();
            a.Number = number;
            a.Today = Day;
            var farm = new AirportPart { Kind = AirportPartKind.FuelFarm, Value = m3, Count = 3, Points = { (-1000f, -600f) } };
            farm.Set(AirportPart.Bunded, true);
            a.Plan.Add(farm);
            a.Invalidate();
            return a;
        }

        static FuelSource At(int x, long litres) => new FuelSource { Kind = FuelSourceKind.Depot, At = new MapPoint(x, -600), LitresPerDay = litres };

        static long Rail(Airport a, FuelMap map)
        {
            map.Link(a.Plan, Day);
            return AirportFuel.ReceiptLitresPerDay(a.Plan, FuelReceiptMode.Rail, Day);
        }

        [Test]
        public void ARackWithinTheRulesDistanceSuppliesTheFarm()
        {
            Airport a = WithFarm();
            Assert.That(AirportFuel.ReceiptLitresPerDay(a.Plan, FuelReceiptMode.Rail, Day), Is.EqualTo(0), "nothing looked up yet");
            var map = new FuelMap();
            Assert.That(Rail(a, map), Is.EqualTo(0), "no railway");
            map.RailRacks.Add(At(-1000 - 48 - 499, 50_000));
            Assert.That(Rail(a, map), Is.EqualTo(50_000), "499 m from the farm's edge");
            map.RailRacks.Add(At(-1000 - 48 - 502, 70_000));
            Assert.That(Rail(a, map), Is.EqualTo(50_000), "502 m is too far");
            map.RailRacks.Add(At(-900, 30_000));
            Assert.That(Rail(a, map), Is.EqualTo(80_000), "two racks");
            var strict = new AerodromeRules();
            strict.Cargo.RailFuelRackM = 100;
            map.Link(a.Plan, Day, strict);
            Assert.That(a.Plan.Fuel.RailLitresPerDay, Is.EqualTo(30_000), "the region's distance decides");
        }

        [Test]
        public void ARailwayIntoTheFarmSuppliesItWhereNoRackDoes()
        {
            Airport a = WithFarm();
            var map = new FuelMap();
            map.RailSidings.Add(At(-1000 - 48 - 60, 90_000));
            map.RailSidings.Add(At(-1000 - 48 - 20, 90_000));
            Assert.That(Rail(a, map), Is.EqualTo(90_000), "one siding, however many tracks lie there");
            map.RailRacks.Add(At(-1200, 40_000));
            Assert.That(Rail(a, map), Is.EqualTo(40_000), "a rack stands on such a track: it is not counted twice");
            var far = new FuelMap();
            far.RailSidings.Add(At(-1000 - 48 - 200, 90_000));
            Assert.That(Rail(a, far), Is.EqualTo(0), "it must come to the farm itself");
        }

        /// <summary>A line that was there before the farm, or only goes by, is no siding: the player lays a track into the farm or up to it.</summary>
        [TestCase(0, double.MaxValue, true)]
        [TestCase(20, double.MaxValue, false)]
        [TestCase(20, 60, true)]
        [TestCase(20, 81, false)]
        public void OnlyATrackLaidToTheFarmIsASiding(double nearest, double end, bool siding) => Assert.That(FuelMap.IsSiding(nearest, end, 80), Is.EqualTo(siding));

        [Test]
        public void ARacksLitresAreItsPositionsRateAndHours()
        {
            Assert.That(FuelMap.RackLitresPerDay(4, 78, 10), Is.EqualTo(4 * 78 * 10 * 1_000));
            Assert.That(FuelMap.RackLitresPerDay(1, 78, 40), Is.EqualTo(78 * 24 * 1_000));
            Assert.That(FuelMap.RackLitresPerDay(-1, 78, 10), Is.EqualTo(0));
        }

        [Test]
        public void TheDaysStepFillsTheTanksByRailNoFurtherThanTheyHold()
        {
            Airport a = WithFarm();
            var supply = new AirportFuelSupply();
            var map = new FuelMap();
            map.RailRacks.Add(At(-1200, 100_000));
            supply.StepTo(a, Day, 1, map, 0, 1_000);
            Assert.That(a.Plan.Fuel.StockL, Is.EqualTo(240_000));
            supply.StepTo(a, Day + 1, 1, map, 0, 1_000);
            Assert.That((a.Plan.Fuel.StockL, a.Plan.Fuel.RailTodayL), Is.EqualTo((340_000L, 100_000L)));
            supply.StepTo(a, Day + 2, 1, map, 0, 1_000);
            Assert.That((a.Plan.Fuel.StockL, a.Plan.Fuel.RailTodayL), Is.EqualTo((400_000L, 60_000L)), "full");
            Assert.That(map.RailRacks[0].LeftL(Day + 2), Is.EqualTo(40_000));
            Assert.That((a.Plan.Fuel.DeliveredPipelineL, a.Plan.Fuel.DeliveredRoadL), Is.EqualTo((0L, 0L)));
        }

        [Test]
        public void TwoAirportsShareARackADay()
        {
            Airport first = WithFarm(6_000), second = WithFarm(6_000, 2);
            var supply = new AirportFuelSupply();
            var map = new FuelMap();
            map.RailRacks.Add(At(-1200, 100_000));
            supply.StepTo(first, Day, 1, map, 0, 1_000);
            supply.StepTo(second, Day, 1, map, 0, 1_000);
            supply.StepTo(first, Day + 1, 1, map, 0, 1_000);
            supply.StepTo(second, Day + 1, 1, map, 0, 1_000);
            Assert.That((first.Plan.Fuel.RailTodayL, second.Plan.Fuel.RailTodayL), Is.EqualTo((100_000L, 0L)), "the first took the day's trains");
        }

        [Test]
        public void ThePanelAndTheChecksCountTheRailway()
        {
            Airport a = WithFarm();
            Assert.That(AirportFuel.Check(a.Layout).Any(f => f.English.Contains("run dry")), Is.True);
            var map = new FuelMap();
            map.RailRacks.Add(At(-1200, 100_000));
            map.Link(a.Plan, Day);
            Assert.That(AirportFuel.Check(a.Layout).Any(f => f.English.Contains("run dry")), Is.False);
            AirportFuelPanel p = AirportFuelPanel.Of(a.Plan, Day);
            Assert.That((p.Status.RailL, p.SupplyL, p.RailPermille), Is.EqualTo((100_000L, 100_000L, 1_000)));
        }
    }
}
