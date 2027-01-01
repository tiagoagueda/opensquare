using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>What a freight terminal's card, an old yard's convert button and the freight console command say (#1363, <see cref="FreightTerminalFacts"/>). Plain .NET.</summary>
    public class FreightHudTests
    {
        [SetUp]
        public void SetUp()
        {
            FreightFixtures.ResetRules();
            FreightPlaceRules.Set(FreightFixtures.AllKinds());
        }

        [TearDown]
        public void TearDown() => FreightFixtures.ResetRules();

        static IEnumerable<StockClass> Classes() => Enumerable.Range(1, StockClasses.Count - 1).Select(i => (StockClass)i);

        [Test]
        public void EveryKindOfGoodsHasAPictureOfItsOwn()
        {
            List<StockClass> shown = Classes().ToList();
            Assert.That(shown.Select(FreightTerminalFacts.GlyphOf), Has.None.Empty);
            Assert.That(shown.Select(FreightTerminalFacts.GlyphOf), Is.Unique);
        }

        [Test]
        public void ABarIsAsLongAsTheRoomIsFull()
        {
            Assert.That(FreightTerminalFacts.ShareOf(new TerminalUse { Kg = 250, CapKg = 1_000 }), Is.EqualTo(0.25f));
            Assert.That(FreightTerminalFacts.ShareOf(new TerminalUse { Kg = 3_000, CapKg = 1_000 }), Is.EqualTo(1f));
            Assert.That(FreightTerminalFacts.ShareOf(new TerminalUse { Kg = 3_000 }), Is.EqualTo(1f), "goods without any room left for them");
            Assert.That(FreightTerminalFacts.ShareOf(new TerminalUse { OnTheWayKg = 3_000 }), Is.EqualTo(0f));
        }

        [Test]
        public void MoreThanTheRoomIsSaid()
        {
            var use = new TerminalUse { Stock = StockClass.Bulk, Kg = 1_000_000, CapKg = 1_000_000 };
            Assert.That(FreightTerminalFacts.Over(use), Is.False, "full is not over");
            Assert.That(FreightTerminalFacts.Use(use).Split('\n').Length, Is.EqualTo(1));
            use.Kg++;
            use.OnTheWayKg = 5_000;
            Assert.That(FreightTerminalFacts.Over(use), Is.True);
            Assert.That(FreightTerminalFacts.Use(use).Split('\n').Length, Is.EqualTo(3), "what lies there, what is on its way, and that it is too much");
        }

        /// <summary>At a fast pace the room counts many times over (#1694): the card said "0 t of 36,720 t" over a store of 540 t, and not why.</summary>
        [Test]
        public void RoomThatCountsSeveralTimesOverIsExplained()
        {
            var use = new TerminalUse { Stock = StockClass.General, CapKg = 36_720_000, Turns = 68 };
            Assert.That(FreightTerminalFacts.Use(use), Does.EndWith("Its stores keep 540 t at once, filled up to 68 times while a train is on its way"));
            use.Turns = 1;
            Assert.That(FreightTerminalFacts.Use(use).Split('\n').Length, Is.EqualTo(1));
        }

        [Test]
        public void AFullShedIsSaidForBothKindsOfGoodsInIt()
        {
            TerminalModel work = FreightFixtures.Terminal(1, default, 400f, FreightFixtures.Place(LoadingPlaceKind.GoodsDockRail, 1, PlaceFlags.Reefer));
            work.Stores.Add(FreightFixtures.Store(FreightStorageKind.Shed, 100, PlaceFlags.Reefer));
            long cap = work.CapKg(StockClass.General, null);
            var stock = new TerminalStock();
            stock.AddStock(work.Key, StockClass.General, "textiles", cap);
            var uses = new List<TerminalUse>();
            TerminalRooms.Uses(work, stock, uses);
            Assert.That(uses.Select(u => u.Stock), Is.EqualTo(new[] { StockClass.General, StockClass.Chilled }));
            foreach (TerminalUse use in uses)
            {
                Assert.That(FreightTerminalFacts.ShareOf(use), Is.EqualTo(1f), use.Stock.ToString());
                Assert.That(FreightTerminalFacts.FullShared(use), Is.True);
                Assert.That(FreightTerminalFacts.Use(use), Does.Contain("Full"));
            }

            Assert.That(FreightPartPoses.StoreFill(FreightStorageKind.Shed, TankProduct.None, false, uses), Is.EqualTo(FreightPartPoses.FillSteps), "and the shed looks full");
        }

        [Test]
        public void AKindNothingHaulsIsNamed()
        {
            var work = new TerminalModel();
            work.Places.Add(new TerminalPlace { Kind = LoadingPlaceKind.ContainerPad, Positions = 2 });
            work.Places.Add(new TerminalPlace { Kind = LoadingPlaceKind.TimberYard, Positions = 1 });
            Assert.That(FreightTerminalFacts.WithoutWagon(work), Is.Empty);
            work.Wagons = 1u << (int)StockClass.Box;
            Assert.That(FreightTerminalFacts.WithoutWagon(work), Is.EqualTo(new[] { StockClass.Timber }), "not the kinds it does not work");
            string none = FreightTerminalFacts.NoWagon(work, StockClass.Timber);

            // A wagon there is, but the siding is too short for a train with it (#1364).
            work.Wagons = uint.MaxValue;
            work.TooLong = 1u << (int)StockClass.Timber;
            Assert.That(FreightTerminalFacts.WithoutWagon(work), Is.EqualTo(new[] { StockClass.Timber }));
            Assert.That(FreightTerminalFacts.NoWagon(work, StockClass.Timber), Is.Not.EqualTo(none), "another reason");
        }

        [Test]
        public void TheHoursOfferedAreKeptAsTheyAre()
        {
            foreach (OpeningHours h in FreightTerminalFacts.Hours)
            {
                Assert.That(h.Days, Is.InRange(1, 127));
                Assert.That(FreightTerminalFacts.Same(TerminalBudget.HoursOf(h.OpenMinute, h.CloseMinute % 65_536, h.Days), h), Is.True, "the choice is lit once taken");
            }

            Assert.That(FreightTerminalFacts.Hours.Select(FirmHours), Is.Unique);
            Assert.That(FreightTerminalFacts.Same(FreightTerminalFacts.Hours[0], TerminalBudget.DefaultHours), Is.True);
        }

        static string FirmHours(OpeningHours h) => FirmFacts.HoursText(h);

        [Test]
        public void AConnectionSaysItsPriceOnlyWhenItHasOne()
        {
            Assert.That(FreightTerminalFacts.Connection(YardConnection.Signalled, 0), Does.Not.Contain("\n"));
            Assert.That(FreightTerminalFacts.Connection(YardConnection.Signalled, 1_000_00), Does.Contain("\n"));
            Assert.That(FreightTerminalFacts.Connection(YardConnection.Signalled, 0), Is.Not.EqualTo(FreightTerminalFacts.Connection(YardConnection.GroundFrame, 0)));
        }

        [Test]
        public void AYardKeepsItsNumberWhenAnotherIsConverted()
        {
            Assert.That(FreightTerminalFacts.YardAt(new[] { true, true, true }, 3), Is.EqualTo(2));
            Assert.That(FreightTerminalFacts.YardAt(new[] { true, false, true }, 3), Is.EqualTo(2));
            Assert.That(FreightTerminalFacts.YardAt(new[] { true, false, true }, 2), Is.EqualTo(-1), "that one is a terminal now");
            Assert.That(FreightTerminalFacts.YardAt(new[] { true }, 0), Is.EqualTo(-1));
            Assert.That(FreightTerminalFacts.YardAt(new[] { true }, 2), Is.EqualTo(-1));
        }

        [Test]
        public void TheConsoleHasALineForEachKind()
        {
            var uses = new List<TerminalUse>
            {
                new TerminalUse { Stock = StockClass.Box, Kg = 9_000, OnTheWayKg = 1_000, CapKg = 5_000 }, new TerminalUse { Stock = StockClass.Bulk, CapKg = 5_000 },
            };
            Assert.That(FreightTerminalFacts.StockLines(uses).Split('\n').Length, Is.EqualTo(2));
            Assert.That(FreightTerminalFacts.StockLines(new List<TerminalUse>()), Is.Not.Empty);
        }

        [Test]
        public void AParcelTerminalNamesItsStretchAndTheLinesThere()
        {
            Assert.That(FreightTerminalFacts.Stretch(120f), Does.Contain("120"));
            Assert.That(FreightTerminalFacts.SharedTrack(new[] { 3 }), Does.StartWith("Line 3 "));
            string both = FreightTerminalFacts.SharedTrack(new[] { 3, 7 });
            Assert.That(both, Does.StartWith("Lines "));
            Assert.That(both, Does.Contain("3").And.Contain("7"));
        }

        [Test]
        public void TheCardSaysWhyAnimalsGoByRoad()
        {
            TerminalPlace dock = FreightFixtures.Place(LoadingPlaceKind.GoodsDockRail), ramp = FreightFixtures.Place(LoadingPlaceKind.LivestockRamp);
            TerminalModel Of(bool pens, params TerminalPlace[] places)
            {
                TerminalModel t = FreightFixtures.Terminal(1, default, 400f, places);
                if (pens) t.Stores.Add(FreightFixtures.Store(FreightStorageKind.Pen, 100));
                return t;
            }

            Assert.That(FreightTerminalFacts.NoLivestock(Of(false, dock)), Does.Contain("by road").And.Contain("ramp and pens"));
            Assert.That(FreightTerminalFacts.NoLivestock(Of(false, dock, ramp)), Does.Contain("no pens"));
            Assert.That(FreightTerminalFacts.NoLivestock(Of(true, dock)), Does.Contain("no livestock ramp"));
            Assert.That(FreightTerminalFacts.NoLivestock(Of(true, dock, ramp)), Is.Null, "they go by train");
            Assert.That(FreightTerminalFacts.NoLivestock(Of(false, FreightFixtures.Place(LoadingPlaceKind.BulkPit))), Is.Null, "nobody expects them at a coal pit");
            Assert.That(FreightTerminalFacts.NoLivestock(null), Is.Null);
        }

        [Test]
        public void OnlyAFirmWithAnimalsIsToldAboutThem()
        {
            Core.Economy.GoodsCatalog goods = FreightFixtures.Goods;
            List<string> with = goods.Industries.Where(i => FreightTerminalFacts.TradesLivestock(i, goods.Goods)).Select(i => i.Id).ToList();
            Assert.That(with, Is.Not.Empty.And.Count.LessThan(goods.Industries.Count));
            int animals = goods.GoodIndex("livestock", "test");
            Assert.That(with, Is.SupersetOf(goods.Industries.Where(i => i.Outputs.Any(r => r.Good == animals)).Select(i => i.Id)));
            Assert.That(FreightTerminalFacts.TradesLivestock(null, goods.Goods), Is.False);
        }

        [Test]
        public void OnlyGoodsThatStopAreNamed()
        {
            Assert.That(FreightTerminalFacts.Stops(new string[0]), Is.Null);
            Assert.That(FreightTerminalFacts.Stops(new[] { "Coal", "Gas" }), Does.Contain("Coal, Gas"));
        }
    }
}
