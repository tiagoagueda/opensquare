using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightCity;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The room at freight terminals limits what firms trade by rail (#1363): another terminal first, then another link,
    /// then the goods wait; and what is quoted is what is booked and sent.
    /// </summary>
    public class StorageCapEconomyTests
    {
        const int Grain = 0, Coal = 1;

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        static long Sent(FreightCity c, long terminal, int good = Grain) => c.Carrier.Sent.Where(s => s.Terminal == terminal && s.Good == good).Sum(s => s.MassKg);

        static void Fill(FreightCity c, FreightRoute r, long kg, string good = "grain") =>
            c.Carrier.Book.Consign(new Consignment { Line = r.Line, BoardKey = r.YardKey, AlightKey = r.EdgeKey, Stock = StockClass.Bulk, Cargo = CargoClass.Bulk, Good = good, MassKg = kg, ToFirm = -1 });

        [Test]
        public void AFullTerminalSendsGoodsToTheNextOneThenToAnotherLink()
        {
            FreightRoute first = Route(1, NearEnd, Bulk(11, 200, 100)), second = Route(2, NearEnd, Bulk(12, 900, 150)), other = Route(3, FarEnd, Bulk(13, 300, 5_000));
            var c = new FreightCity(new[] { Rail(1, NearEnd), Rail(2, FarEnd) }, new[] { first, second, other });
            Fill(c, first, 100_000);
            Fill(c, second, 30_000);
            c.Farm.Stock[Grain] = 400_000;
            c.Hours(24);
            Assert.That(Sent(c, 11) + Sent(c, 11, Coal), Is.Zero, "full: passed over");
            Assert.That(Sent(c, 12) + Sent(c, 12, Coal), Is.EqualTo(270_000), "the mill's coal and the grain: 120 t beside what lies there, and as much again on the way with the next load");
            Assert.That(Sent(c, 13), Is.GreaterThan(100_000), "what the near link has no room for goes by the far one");
            Assert.That(c.Carrier.Sent.Where(s => s.Terminal == 13).All(s => s.LinkId == 2), Is.True);
            Assert.That(c.Carrier.Sent.All(s => s.Stock == StockClass.Bulk), Is.True);
        }

        [Test]
        public void WithNoRoomAnywhereTheGoodsWaitAndNoMoneyMoves()
        {
            FreightRoute only = Route(1, NearEnd, Bulk(11, 200, 100));
            var c = new FreightCity(new[] { Rail(1, NearEnd) }, new[] { only });
            Fill(c, only, 100_000);
            c.Farm.Stock[Grain] = 400_000;
            c.Hours(24);
            Assert.That(c.Carrier.Sent, Is.Empty);
            Assert.That(c.Farm.Stock[Grain], Is.GreaterThanOrEqualTo(400_000), "the seller keeps them");
            Assert.That((c.Farm.ThisMonth.Exports, c.Farm.ThisMonth.Freight, c.Mill.ThisMonth.Inputs, c.Mill.ThisMonth.Freight), Is.EqualTo((0L, 0L, 0L, 0L)));
            Assert.That(c.World.GoodsThisMonth[Coal].UnmetMu, Is.Zero, "the coal is to be had: it waits for room");

            // Room again: a train took what lay there.
            c.Carrier.Book.Load(1, 0, 11, c.Carrier.Now, 100_000);
            c.Carrier.Book.Unload(1, 0, only.EdgeKey, c.Carrier.Now);
            c.Hours(24);
            Assert.That(Sent(c, 11) + Sent(c, 11, Coal), Is.GreaterThan(0));
        }

        [Test]
        public void ImportsAreLimitedByTheRoomToo()
        {
            var c = new FreightCity(new[] { Rail(1, NearEnd) }, new[] { Route(1, NearEnd, Bulk(11, 200, 100)) });
            c.Hours(24);
            Assert.That(c.Mill.InTransit[Coal], Is.EqualTo(200_000), "two caps' worth on the way: it wants more");
            Assert.That(Sent(c, 11, Coal), Is.EqualTo(200_000));
            Assert.That(c.Carrier.Book.Waiting.Where(w => w.IsImport).All(w => w.AlightKey == 11 && w.Stock == StockClass.Bulk), Is.True);
        }

        [Test]
        public void ATerminalThatDoesNotTakeAGoodBringsNone()
        {
            TerminalModel boxes = Terminal(11, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.ContainerPad, 2));
            var c = new FreightCity(new[] { Rail(1, NearEnd) }, new[] { Route(1, NearEnd, boxes) });
            c.Farm.Stock[Grain] = 400_000;
            c.Hours(24);
            Assert.That(c.Carrier.Sent, Is.Empty);
            Assert.That(c.World.GoodsThisMonth[Coal].UnmetMu, Is.GreaterThan(0), "nothing here brings it: the player is told");
        }

        [Test]
        public void WhatIsBookedIsWhereItGoes()
        {
            // The nearer terminal unloads only: grain leaves by the farther, coal comes by the nearer.
            TerminalModel pit = Terminal(11, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.BulkPit, 4));
            var c = new FreightCity(new[] { Rail(1, NearEnd) }, new[] { Route(1, NearEnd, pit), Route(2, NearEnd, Bulk(12, 900, 2_000)) });
            c.Farm.Stock[Grain] = 300_000;
            c.Hours(24);
            Assert.That(c.Carrier.Sent, Is.Not.Empty);
            foreach (Consignment w in c.Carrier.Book.Waiting)
            {
                Shipment s = c.Carrier.Sent.Single(x => x.Id == w.Shipment);
                Assert.That(w.IsImport ? w.AlightKey : w.BoardKey, Is.EqualTo(s.Terminal));
                Assert.That(s.Terminal, Is.EqualTo(w.IsImport ? 11 : 12));
                Assert.That(w.MassKg, Is.EqualTo(s.MassKg));
            }
        }

        [Test]
        public void OldYardsTakeEverythingAndNothingChanges()
        {
            var yards = new[]
            {
                new FreightRoute { Line = 1, YardKey = 11, Yard = new MapPoint(200, 0), EdgeKey = 21, Edge = NearEnd, Trains = 2 },
                new FreightRoute { Line = 2, YardKey = 12, Yard = new MapPoint(900, 0), EdgeKey = 22, Edge = NearEnd, Trains = 2 },
            };
            var bytes = new List<byte[]>();
            foreach (bool asked in new[] { true, false })
            {
                var c = new FreightCity(new[] { Rail(1, NearEnd), Rail(2, FarEnd) }, yards, asked);
                c.Farm.Stock[Grain] = 9_000_000;
                c.Hours(72);
                Assert.That(c.Farm.Stock[Grain], Is.LessThan(100_000));
                var stream = new MemoryStream();
                c.World.Write(new BinaryWriter(stream));
                bytes.Add(stream.ToArray());
            }

            Assert.That(bytes[0], Is.EqualTo(bytes[1]));
        }

        [Test]
        public void AFirmsOwnSidingSavesHandlingBothWays()
        {
            var paid = new List<(long export, long import)>();
            foreach (bool own in new[] { true, false })
            {
                TerminalModel grain = Bulk(11, 200, 100_000), coal = Bulk(12, 300, 100_000);
                var c = new FreightCity(new[] { Rail(1, NearEnd) }, new[] { Route(1, NearEnd, Bulk(13, 100, 100_000)), Route(2, NearEnd, grain), Route(3, NearEnd, coal) });
                // The buildings' ids are not the premises': here each is the other firm's, which must not matter.
                grain.Firm = c.Mill.SiteId;
                coal.Firm = c.Farm.SiteId;
                grain.FirmSite = own ? c.Farm.SiteId : 9_999;
                coal.FirmSite = own ? c.Mill.SiteId : 9_999;
                c.Farm.Stock[Grain] = 100_000;
                c.Hours(24);
                Assert.That(Sent(c, own ? 11 : 13), Is.GreaterThan(0), "its own siding first, another firm's never");
                Assert.That(Sent(c, own ? 12 : 13, Coal), Is.GreaterThan(0));
                paid.Add((c.Farm.ThisMonth.Freight * 1_000 / Sent(c, own ? 11 : 13), c.Mill.ThisMonth.Freight * 1_000 / Sent(c, own ? 12 : 13, Coal)));
            }

            int saved = 500 - FreightPlaceRules.Current.SidingHandlingCents;
            Assert.That(paid[1].export - paid[0].export, Is.EqualTo(saved).Within(1), "cents a tonne");
            Assert.That(paid[1].import - paid[0].import, Is.EqualTo(saved).Within(1));
        }

        [Test]
        public void ASiloHoldsOneGoodAndAStockpileAll()
        {
            TerminalModel t = Terminal(1, new MapPoint(0, 0), 410f, Place(LoadingPlaceKind.BulkGrab));
            t.Stores.Add(Store(FreightStorageKind.Silo, 500));
            t.Stores.Add(Store(FreightStorageKind.Silo, 500));
            var s = new TerminalStock();
            Assert.That(s.RoomKg(t, StockClass.Bulk, "grain"), Is.EqualTo(1_060_000), "both silos and the grab's own wagon load");
            s.AddStock(1, StockClass.Bulk, "grain", 100_000);
            Assert.That(s.RoomKg(t, StockClass.Bulk, "grain"), Is.EqualTo(960_000));
            Assert.That(s.RoomKg(t, StockClass.Bulk, "coal"), Is.EqualTo(560_000), "the other silo and beside the track");
            s.AddStock(1, StockClass.Bulk, "coal", 10_000);
            Assert.That(s.RoomKg(t, StockClass.Bulk, "gravel"), Is.EqualTo(60_000), "no silo left");
            Assert.That(s.RoomKg(t, StockClass.Bulk, "coal"), Is.EqualTo(550_000));
            s.AddStock(1, StockClass.Bulk, "gravel", 60_000);
            // The largest loads have the silos now: grain 100 t, gravel 60 t; the coal lies beside the track.
            Assert.That(s.RoomKg(t, StockClass.Bulk, "coal"), Is.EqualTo(50_000));
            Assert.That(s.RoomKg(t, StockClass.Bulk, "gravel"), Is.EqualTo(490_000));
            s.AddOnTheWay(1, StockClass.Bulk, "grain", 1_900_000);
            Assert.That(s.RoomKg(t, StockClass.Bulk, "grain"), Is.EqualTo(50_000), "what is on its way fills both silos twice over");
            Assert.That(s.RoomKg(t, StockClass.Box, "grain"), Is.Zero);
        }

        [Test]
        public void AShedHoldsItsKilogramsOnceWhicheverGoodsLieInIt()
        {
            TerminalModel t = Terminal(1, default, 400f, Place(LoadingPlaceKind.GoodsDockRail, 1, PlaceFlags.Reefer));
            t.Stores.Add(Store(FreightStorageKind.Shed, 100));
            t.Stores.Add(Store(FreightStorageKind.Shed, 30, PlaceFlags.Reefer));
            GoodDef textiles = Good("textiles"), fish = Good("fish");
            GoodDef Known(string id) => id == "fish" ? fish : textiles;
            var s = new TerminalStock();
            long General() => s.RoomKg(t, StockClass.General, textiles, Known);
            long Chilled() => s.RoomKg(t, StockClass.Chilled, fish, Known);
            long beside = FreightPlaceRules.BufferKg(LoadingPlaceKind.GoodsDockRail), all = 130_000 + beside, cold = 30_000 + beside;
            Assert.That((General(), Chilled()), Is.EqualTo((all, cold)), "empty: each could have all it may lie in");

            s.AddStock(1, StockClass.Chilled, "fish", 20_000);
            Assert.That((General(), Chilled()), Is.EqualTo((all - 20_000, cold - 20_000)), "the fish takes its room from both");
            s.AddStock(1, StockClass.General, "textiles", 90_000);
            Assert.That((General(), Chilled()), Is.EqualTo((all - 110_000, cold - 20_000)), "the textiles lie in the shed without cold");
            s.AddStock(1, StockClass.General, "textiles", all - 120_000);
            Assert.That((General(), Chilled()), Is.EqualTo((10_000L, 10_000L)), "the last ten tonnes, for whichever comes first");
            s.AddStock(1, StockClass.General, "textiles", 10_000);
            Assert.That((General(), Chilled()), Is.EqualTo((0L, 0L)), "full: it takes neither");
            Assert.That(s.CapBesideKg(t, StockClass.Chilled), Is.EqualTo(20_000), "the fish that lies there is all there is room for");

            // What is on its way counts as before: never more than a cap over what lies there, for both together.
            s.Clear();
            s.AddOnTheWay(1, StockClass.General, "textiles", 2 * all - 5_000);
            Assert.That((General(), Chilled()), Is.EqualTo((5_000L, 5_000L)));
            Assert.That(s.RoomKg(t, StockClass.Box, textiles, Known), Is.EqualTo(s.RoomKg(t, StockClass.Box, "textiles")), "classes with stores of their own are left alone");

            // Three times filled and emptied while a drawn train comes and goes (#1694): three times the room, for both together too.
            s.Clear();
            s.SetTurns(1, 3);
            Assert.That((General(), Chilled()), Is.EqualTo((3 * all, 3 * cold)));
            s.AddStock(1, StockClass.General, "textiles", 3 * all - 10_000);
            Assert.That((General(), Chilled()), Is.EqualTo((10_000L, 10_000L)));
            Assert.That(s.CapBesideKg(t, StockClass.Chilled), Is.EqualTo(10_000));
        }

        // Books as the economy does, in thousandths of a unit, until there is no room; the kilograms by terminal and class.
        static Dictionary<(long, StockClass), long> BookAll(BookCarrier carrier, GoodDef good, long unitsMu)
        {
            var booked = new Dictionary<(long, StockClass), long>();
            carrier.Rooms.Refresh(0);
            for (int i = 0; i < 1_000; i++)
            {
                long roomKg = carrier.Rooms.RoomKg(1, good, default, 0, FreightDirection.Export, long.MaxValue);
                if (roomKg == 0) return booked;
                long mu = System.Math.Min(unitsMu, EconomyMath.MulDiv(roomKg, EconomyMath.MilliPerUnit, good.MassKgPerUnit));
                Assert.That(mu, Is.GreaterThan(0), "room that nothing fits in would close the link");
                long kg = EconomyMath.MulDiv(mu, good.MassKgPerUnit, EconomyMath.MilliPerUnit);
                Assert.That(kg, Is.GreaterThan(900), "no lorry for the last kilograms");
                var bookings = new List<TerminalBooking>();
                carrier.Rooms.Book(1, good, default, 0, FreightDirection.Export, kg, bookings);
                (long, StockClass) at = (bookings.Single().Terminal, bookings.Single().Stock);
                booked[at] = (booked.TryGetValue(at, out long had) ? had : 0) + kg;
            }

            Assert.Fail("never full");
            return booked;
        }

        [Test]
        public void ATerminalWithAKilogramOfRoomPassesHeavyGoodsToTheNext()
        {
            GoodDef cars = Good("vehicles");
            Assert.That(cars.MassKgPerUnit, Is.EqualTo(1_400));
            TerminalModel near = Terminal(11, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.VehicleRamp)), far = Terminal(12, new MapPoint(900, 0), 410f, Place(LoadingPlaceKind.VehicleRamp));
            near.Stores.Add(Store(FreightStorageKind.CarPark, 180));
            far.Stores.Add(Store(FreightStorageKind.CarPark, 180));
            var carrier = new BookCarrier(new[] { Rail(1, NearEnd) });
            carrier.Book.SetRoutes(new[] { Route(1, NearEnd, near), Route(2, NearEnd, far) });
            Dictionary<(long, StockClass), long> booked = BookAll(carrier, cars, 171_428);
            Assert.That(booked[(11, StockClass.Vehicles)], Is.InRange(478_000, 480_000), "twice its 240 t");
            Assert.That(booked[(12, StockClass.Vehicles)], Is.InRange(478_000, 480_000));

            // A good of two thousand tonnes apiece: a thousandth of it is two tonnes, and room for less is none.
            GoodDef giant = Made("giant", CargoClass.Vehicles);
            giant.MassKgPerUnit = 2_000_000;
            near.Stores[0] = Store(FreightStorageKind.CarPark, 181);
            Assert.That(BookAll(carrier, giant, 1).Keys.Select(k => k.Item1), Is.EquivalentTo(new[] { 11L, 12L }));
        }

        [Test]
        public void GoodsGoInTrailersOnceTheBoxesHaveAKilogramOfRoom()
        {
            GoodDef good = Good("textiles");
            var carrier = new BookCarrier(new[] { Rail(1, NearEnd) });
            FreightRoute r = Route(1, NearEnd, Terminal(11, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.ContainerPad), Place(LoadingPlaceKind.TrailerTransfer)));
            carrier.Book.SetRoutes(new[] { r });
            long cap = r.Work.CapKg(StockClass.Box, null);
            carrier.Book.Consign(new Consignment { Line = 1, BoardKey = 11, AlightKey = r.EdgeKey, Stock = StockClass.Box, Good = good.Id, MassKg = cap - 1, ToFirm = -1 });
            Assert.That(BookAll(carrier, good, 10_000).Keys, Is.EquivalentTo(new[] { (11L, StockClass.Trailer) }));
        }

        [Test]
        public void TheCardCountsWhatLiesThereAndWhatComes()
        {
            FreightRoute r = Route(1, NearEnd, Bulk(11, 200, 100));
            var c = new FreightCity(new[] { Rail(1, NearEnd) }, new[] { r });
            Fill(c, r, 70_000);
            c.Carrier.Book.AddLorry(5, new Consignment { Line = 1, BoardKey = 11, AlightKey = r.EdgeKey, Stock = StockClass.Bulk, Good = "grain", MassKg = 8_000, ToFirm = -1 });
            c.Carrier.Book.Consign(new Consignment { Line = 1, BoardKey = r.EdgeKey, AlightKey = 11, Stock = StockClass.Bulk, Good = "coal", MassKg = 5_000, ToFirm = 1 });
            var uses = new List<TerminalUse>();
            c.Carrier.Rooms.Uses(r.Work, 10, uses);
            TerminalUse bulk = uses.Single();
            Assert.That((bulk.Stock, bulk.Kg, bulk.OnTheWayKg, bulk.CapKg), Is.EqualTo((StockClass.Bulk, 70_000L, 13_000L, 100_000L)));

            // Off the train and not fetched yet, the coal lies there.
            c.Carrier.Book.Load(1, 0, r.EdgeKey, 10, 100_000);
            c.Carrier.Book.Unload(1, 0, 11, 20);
            uses.Clear();
            c.Carrier.Rooms.Uses(r.Work, 10, uses);
            Assert.That((uses[0].Kg, uses[0].OnTheWayKg), Is.EqualTo((75_000L, 8_000L)));
        }
    }
}
