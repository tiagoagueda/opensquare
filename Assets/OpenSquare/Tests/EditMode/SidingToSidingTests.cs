using System;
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
    /// Goods from one firm's own siding to another's (#1364): by two trains with a sorting yard in between, without a lorry and for
    /// less than by road; by road as before where there is no such way; and none lost when a part of it goes.
    /// </summary>
    public class SidingToSidingTests
    {
        const int Coal = 1, MineTrip = 2, WorksTrip = 3, Through = 4, SecondYardTrip = 5, SecondYardTrip2 = 6;
        const long MineOwn = 21, WorksOwn = 22, Yard = 50, OtherYard = 60, End = 1_004, Wagon = 60_000;
        static readonly MapPoint YardAt = new MapPoint(500, 0);

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        // ---- the town ---------------------------------------------------------------------

        /// <summary>The town's two firms, but the first sells the coal the second needs.</summary>
        static GoodsCatalog CoalTown()
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            c.Add(new GoodDef { Id = "coal", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 90_00 });
            c.Add(new GoodDef { Id = "flour", Sector = GoodSector.Primary, Cargo = CargoClass.General, WorldPriceCents = 400_00 });
            var mine = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            mine.Outputs.Add(new GoodRate(Coal, 1_000));
            c.Add(mine);
            var works = new IndustryDef { Id = "mill", LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            works.Inputs.Add(new GoodRate(Coal, 40_000));
            works.Outputs.Add(new GoodRate(2, 1));
            c.Add(works);
            return c;
        }

        static FreightRoute Trip(int line, TerminalModel siding, long yard = Yard) => new FreightRoute
        {
            Line = line, YardKey = siding.Key, Yard = siding.Gate, EdgeKey = yard, Edge = YardAt, Trains = 1, Work = siding, Leg = WagonloadLeg.Trip,
        };

        static FreightRoute ThroughRoute(long yard = Yard) => new FreightRoute { Line = Through, YardKey = yard, Yard = YardAt, EdgeKey = End, Edge = NearEnd, Trains = 2, Leg = WagonloadLeg.Through };

        static SortingYard Sorts(long yard = Yard, int held = 90) => new SortingYard { Key = yard, Number = (int)yard, At = YardAt, Open = true, WagonsPerDay = 1_000_000, TrainsHeld = 3, WagonsHeld = held, TrainWagons = 30 };

        static WagonTrain LoadTrain(RailFreightBook book, int line, long at, ulong now) => book.LoadWagons(line, 0, at, now, s => Wagon, s => 20_000, 40, 800_000);

        sealed class Town
        {
            public readonly TerminalModel Mines, Works;
            public readonly FreightCity City;
            public RailFreightBook Book => City.Carrier.Book;
            List<FreightRoute> m_Running = new List<FreightRoute>();

            public Town(long minesTonnes = 100_000, bool yard = true, int held = 90)
            {
                Mines = Bulk(MineOwn, 120, minesTonnes);
                Works = Bulk(WorksOwn, 130, 100_000);
                City = new FreightCity(new ExternalLinkView[0], new FreightRoute[0], catalog: CoalTown());
                Mines.Firm = 7;
                Works.Firm = 8;
                Mines.FirmSite = City.Farm.SiteId;
                Works.FirmSite = City.Mill.SiteId;
                City.Farm.Stock[Coal] = 2_000_000;
                if (yard) Serve(Sorts(held: held), Trip(MineTrip, Mines), Trip(WorksTrip, Works), ThroughRoute());
            }

            public void Serve(SortingYard? yard, params FreightRoute[] routes)
            {
                Book.SetYards(yard == null ? null : new[] { yard.Value });
                m_Running = routes.ToList();
                Book.SetRoutes(routes);
                City.Carrier.Rooms.Refresh(City.Carrier.Now);
            }

            // Each trip's train is at its siding one hour and at the yard the next.
            void Trains(ulong now)
            {
                bool atYard = now / (ulong)TicksPerHour % 2 == 1;
                foreach (FreightRoute r in m_Running.Where(r => r.Leg == WagonloadLeg.Trip))
                {
                    long here = atYard ? r.EdgeKey : r.YardKey;
                    Book.Unload(r.Line, 0, here, now);
                    LoadTrain(Book, r.Line, here, now);
                }
            }

            public void Run(int hours) => City.Hours(hours, Trains);

            public IEnumerable<Shipment> By(TransportMode mode) => City.Carrier.Sent.Where(s => s.Mode == mode && s.Good == Coal);

            public bool Underway(Shipment s) => City.World.TryGetShipment(s.Id, out _);

            public void CheckNothingLost() => Assert.That(City.Carrier.OutKg + City.Carrier.ReleasedKg + m_Running.Sum(r => Book.AboardKg(r.Line, 0)) + Book.Waiting.Sum(w => w.MassKg), Is.EqualTo(City.Carrier.InKg));
        }

        [Test]
        public void CoalGoesFromTheMinesSidingToTheWorksWithoutALorry()
        {
            var t = new Town();
            t.Run(72);
            Assert.That(t.By(TransportMode.Rail), Is.Not.Empty);
            Assert.That(t.By(TransportMode.Road), Is.Empty);
            foreach (Shipment s in t.By(TransportMode.Rail))
                Assert.That((s.FromFirm, s.ToFirm, s.LinkId, s.Terminal, s.ToTerminal, s.Stock), Is.EqualTo((t.City.Farm.Id, t.City.Mill.Id, -1, MineOwn, WorksOwn, StockClass.Bulk)));
            Assert.That(t.City.Carrier.Lorries, Is.Zero);
            Assert.That(t.City.Carrier.OutKg, Is.GreaterThan(0));
            Assert.That(t.City.World.GoodsThisMonth[Coal].ConsumedMu, Is.GreaterThan(0), "the works had its coal");
            Assert.That(t.City.World.GoodsThisMonth[Coal].ImportedMu + t.City.World.GoodsThisMonth[Coal].ExportedMu, Is.Zero, "nothing left the town");
            t.CheckNothingLost();
        }

        [Test]
        public void ItCostsTheSidingsHandlingOnceAndTheRailRateByTheYard()
        {
            var t = new Town();
            GoodDef coal = t.City.Carrier.Catalog.Goods[Coal];
            Assert.That(t.City.Carrier.Rooms.TryBetween(coal, t.City.Farm.SiteId, t.City.Mill.SiteId, out SidingTrip trip), Is.True);
            Assert.That((trip.From, trip.To, trip.Stock, trip.Metres), Is.EqualTo((MineOwn, WorksOwn, StockClass.Bulk, 380L + 370L)));
            Assert.That(trip.RebateCents, Is.EqualTo(250), "5.00 by any other carrier, 2.50 here");
            t.Run(24);
            long kg = t.By(TransportMode.Rail).Sum(s => s.MassKg);
            long byRail = t.City.Mill.ThisMonth.Freight * 1_000 / kg;

            var road = new Town(yard: false);
            road.Run(24);
            Assert.That(road.By(TransportMode.Rail), Is.Empty);
            long byRoad = road.City.Mill.ThisMonth.Freight * 1_000 / road.By(TransportMode.Road).Sum(s => s.MassKg);
            Assert.That(byRail, Is.EqualTo(250 + 5 * 975 / 1_000).Within(1));
            Assert.That(byRoad, Is.GreaterThanOrEqualTo(500));
        }

        [Test]
        public void TheOtherWayRoundAndForOthersThereIsNone()
        {
            var t = new Town();
            TerminalRooms rooms = t.City.Carrier.Rooms;
            GoodDef coal = t.City.Carrier.Catalog.Goods[Coal];
            int mine = t.City.Farm.SiteId, works = t.City.Mill.SiteId;
            Assert.That(rooms.TryBetween(coal, mine, 99, out _), Is.False, "a firm without a siding");
            Assert.That(rooms.TryBetween(coal, mine, mine, out _), Is.False);
            Assert.That(rooms.TryBetween(coal, -1, works, out _), Is.False);
            Assert.That(rooms.TryBetween(Made("shells", CargoClass.Bulk, UnClass.C11), mine, works, out _), Is.False, "explosives are never sorted");
            Assert.That(rooms.TryBetween(Made("beer", CargoClass.Liquid), mine, works, out _), Is.False, "no pump there");

            // Trains to two yards that do not meet.
            t.Serve(Sorts(), Trip(MineTrip, t.Mines), Trip(WorksTrip, t.Works, OtherYard), ThroughRoute());
            Assert.That(rooms.TryBetween(coal, mine, works, out _), Is.False);
            // No yard: the sidings have trains out of the town alone.
            t.Serve(null, Route(MineTrip, NearEnd, t.Mines), Route(WorksTrip, NearEnd, t.Works));
            Assert.That(rooms.TryBetween(coal, mine, works, out _), Is.False);
        }

        [Test]
        public void WhatHasNoRoomGoesByRoad()
        {
            // The works needs 80 t a day and more for the way; the yard has track for one wagon.
            var t = new Town(held: 1);
            t.City.Hours(48);
            Assert.That(t.By(TransportMode.Rail).Sum(s => s.MassKg), Is.GreaterThan(0).And.LessThanOrEqualTo(Wagon));
            Assert.That(t.By(TransportMode.Road).Sum(s => s.MassKg), Is.GreaterThan(0));

            // A siding that is full already.
            t = new Town(minesTonnes: 100);
            GoodDef coal = t.City.Carrier.Catalog.Goods[Coal];
            Assert.That(t.City.Carrier.Rooms.TryBetween(coal, t.City.Farm.SiteId, t.City.Mill.SiteId, out SidingTrip trip), Is.True);
            // As at any terminal: its room lying there and as much again on the way (TerminalStock.Room).
            Assert.That(trip.RoomKg, Is.EqualTo(100_000));
            t.City.Carrier.Rooms.BookBetween(coal, trip, trip.RoomKg);
            Assert.That(t.City.Carrier.Rooms.TryBetween(coal, t.City.Farm.SiteId, t.City.Mill.SiteId, out trip), Is.True);
            Assert.That(trip.RoomKg, Is.EqualTo(100_000));
            t.City.Carrier.Rooms.BookBetween(coal, trip, trip.RoomKg);
            Assert.That(t.City.Carrier.Rooms.TryBetween(coal, t.City.Farm.SiteId, t.City.Mill.SiteId, out _), Is.False);
        }

        [Test]
        public void WithoutAYardTheSidingsChangeNothing()
        {
            // The same town with sidings but no sorting, and with no terminals at all.
            var with = new Town(yard: false);
            with.Serve(null, Route(MineTrip, NearEnd, with.Mines), Route(WorksTrip, NearEnd, with.Works));
            with.Run(96);
            var without = new Town(yard: false);
            without.Run(96);
            Assert.That(with.City.Carrier.Sent.Select(s => (s.Id, s.Mode, s.MassKg, s.Terminal)), Is.EqualTo(without.City.Carrier.Sent.Select(s => (s.Id, s.Mode, s.MassKg, s.Terminal))));
            Assert.That(with.City.Mill.Cash, Is.EqualTo(without.City.Mill.Cash));
        }

        [Test]
        public void CoalOnItsWayWhenTheYardGoesIsNotLost()
        {
            var t = new Town();
            for (int h = 0; h < 48 && !t.By(TransportMode.Rail).Any(t.Underway); h++) t.Run(1);
            List<Shipment> underway = t.By(TransportMode.Rail).Where(t.Underway).ToList();
            Assert.That(underway, Is.Not.Empty);
            t.Serve(null);
            // The carrier takes what was let go off the railway's hands in its next hour.
            t.Run(1);
            t.CheckNothingLost();
            t.Run(2);
            Assert.That(t.City.Carrier.ReleasedKg, Is.GreaterThan(0));
            Assert.That(underway.Where(t.Underway), Is.Empty, "it came by road");
            t.CheckNothingLost();
            int before = t.City.Carrier.Sent.Count;
            t.Run(72);
            Assert.That(t.City.Carrier.Sent.Skip(before).Select(s => s.Mode).Distinct(), Is.EqualTo(new[] { TransportMode.Road }), "and what is sold from then on");
        }

        // ---- the book ---------------------------------------------------------------------

        static TerminalModel Siding(long key, int x)
        {
            TerminalModel t = Bulk(key, x, 1_000);
            t.Firm = (int)key;
            return t;
        }

        static FreightRoute[] Routes() => new[] { Trip(MineTrip, Siding(MineOwn, 120)), Trip(WorksTrip, Siding(WorksOwn, 130)), ThroughRoute() };

        static RailFreightBook Book()
        {
            var book = new RailFreightBook();
            book.SetYards(new[] { Sorts() });
            book.SetRoutes(Routes());
            return book;
        }

        static Consignment Coals(RailFreightBook book, long id, long kg, ulong now = 0)
        {
            var shipment = new Shipment { Id = id, FromFirm = 0, ToFirm = 1, LinkId = -1, MassKg = kg, Mode = TransportMode.Rail, Terminal = MineOwn, ToTerminal = WorksOwn, Stock = StockClass.Bulk };
            Assert.That(RailDispatch.TryBetween(book, shipment, FreightFixtures.Goods.Good("coal"), CargoClass.Bulk, now, out Consignment goods), Is.True);
            return goods;
        }

        static List<FreightUnloaded> Off(RailFreightBook book)
        {
            var off = new List<FreightUnloaded>();
            book.TakeUnloaded(off, null);
            return off;
        }

        [Test]
        public void OneEntryTakesTwoTrains()
        {
            RailFreightBook book = Book();
            book.Consign(Coals(book, 1, 2 * Wagon));
            Consignment c = book.Waiting.Single();
            Assert.That((c.Line, c.BoardKey, c.AlightKey, c.LastKey, c.Between, c.AtSiding), Is.EqualTo((MineTrip, MineOwn, Yard, WorksOwn, true, true)));
            var stock = new TerminalStock();
            book.AddTo(stock, 1);
            Assert.That((stock.Kg(MineOwn, StockClass.Bulk), stock.OnTheWayKg(WorksOwn, StockClass.Bulk)), Is.EqualTo((2 * Wagon, 2 * Wagon)), "at the one, on its way to the other");

            Assert.That(LoadTrain(book, MineTrip, MineOwn, 1).Wagons, Is.EqualTo(2));
            book.Unload(MineTrip, 0, Yard, 5);
            Assert.That(book.BlocksAt(Yard).Select(b => (b.Next, b.Stock, b.Wagons)), Is.EqualTo(new[] { (WorksOwn, StockClass.Bulk, 2) }), "they stand there for the works");
            stock = new TerminalStock();
            book.AddTo(stock, 1);
            Assert.That(stock.Kg(MineOwn, StockClass.Bulk) + stock.OnTheWayKg(MineOwn, StockClass.Bulk), Is.Zero);

            ulong sorted = book.Waiting.Single().ReadyTick;
            Assert.That(LoadTrain(book, Through, Yard, sorted).Wagons, Is.Zero, "not out of the town");
            Assert.That(LoadTrain(book, WorksTrip, Yard, sorted).Wagons, Is.EqualTo(2));
            book.Unload(WorksTrip, 0, WorksOwn, sorted + 9);
            FreightUnloaded u = Off(book).Single();
            Assert.That((u.Goods.Shipment, u.Goods.MassKg, u.Released, u.Goods.AtSiding, u.Goods.AlightKey), Is.EqualTo((1L, 2 * Wagon, false, true, WorksOwn)));
            Assert.That(book.Stats.KgCarried, Is.EqualTo(2 * Wagon), "counted once");
        }

        [Test]
        public void TheLensShowsBothTrainsAllTheWay()
        {
            RailFreightBook book = Book();
            int[] Lines()
            {
                var going = new List<CargoByTrain>();
                book.AddGoing(going);
                Assert.That(going.All(g => g.Shipment == 1 && g.MassKg == Wagon));
                return going.Select(g => g.Line).OrderBy(l => l).ToArray();
            }

            book.Consign(Coals(book, 1, Wagon));
            Assert.That(Lines(), Is.EqualTo(new[] { MineTrip, WorksTrip }), "waiting at the mine");
            LoadTrain(book, MineTrip, MineOwn, 1);
            Assert.That(Lines(), Is.EqualTo(new[] { MineTrip, WorksTrip }), "aboard");
            book.Unload(MineTrip, 0, Yard, 5);
            Assert.That(Lines(), Is.EqualTo(new[] { MineTrip, WorksTrip }), "at the yard");
            LoadTrain(book, WorksTrip, Yard, book.Waiting.Single().ReadyTick);
            Assert.That(Lines(), Is.EqualTo(new[] { MineTrip, WorksTrip }), "on the last train");
        }

        [Test]
        public void GoodsOutOfTheTownShowBothTrainsToo()
        {
            RailFreightBook book = Book();
            foreach (bool import in new[] { false, true })
            {
                book.Consign(new Consignment
                {
                    Shipment = import ? 2 : 1, MassKg = Wagon, Cargo = CargoClass.Bulk, Stock = StockClass.Bulk, ToFirm = import ? 1 : Consignment.FromSiding(0), LinkId = 4, Line = MineTrip,
                    BoardKey = import ? End : MineOwn, AlightKey = import ? MineOwn : End, Yard = new MapPoint(120, 0), To = new MapPoint(120, 0),
                });
            }

            var going = new List<CargoByTrain>();
            book.AddGoing(going);
            Assert.That(going.Select(g => (g.Shipment, g.Line)), Is.EquivalentTo(new[] { (1L, MineTrip), (1L, Through), (2L, Through), (2L, MineTrip) }));
        }

        [Test]
        public void ItsWayChangesWithTheTrains()
        {
            RailFreightBook book = Book();
            book.Consign(Coals(book, 1, Wagon));
            book.Consign(Coals(book, 2, Wagon));
            LoadTrain(book, MineTrip, MineOwn, 1);
            // Both sidings have trains to another yard now.
            book.SetYards(new[] { Sorts(OtherYard) });
            book.SetRoutes(new[] { Trip(SecondYardTrip, Siding(MineOwn, 120), OtherYard), Trip(SecondYardTrip2, Siding(WorksOwn, 130), OtherYard), ThroughRoute(OtherYard) });
            Assert.That(book.Waiting.Select(w => (w.Shipment, w.Line, w.BoardKey, w.AlightKey, w.LastKey)), Is.EqualTo(new[]
            {
                (1L, SecondYardTrip, MineOwn, OtherYard, WorksOwn), (2L, SecondYardTrip, MineOwn, OtherYard, WorksOwn),
            }));
            // The works' siding goes: released, and not put on a train out of the town.
            book.SetRoutes(new[] { Trip(SecondYardTrip, Siding(MineOwn, 120), OtherYard), ThroughRoute(OtherYard) });
            Assert.That(book.Waiting, Is.Empty);
            Assert.That(Off(book).Select(u => (u.Released, u.Goods.Between, u.Goods.ByYard, u.Goods.MassKg)), Is.EqualTo(new[] { (true, true, false, Wagon), (true, true, false, Wagon) }));
        }

        [Test]
        public void TheyAreSavedWithTheBook()
        {
            RailFreightBook book = Book();
            for (int i = 0; i < 4; i++) book.Consign(Coals(book, i, Wagon + i, (ulong)i));
            LoadTrain(book, MineTrip, MineOwn, 1);
            book.Unload(MineTrip, 0, Yard, 5);
            LoadTrain(book, MineTrip, MineOwn, 2);
            var stream = new MemoryStream();
            book.Write(new BinaryWriter(stream), RailFreightBook.BookLayout);
            RailFreightBook back = Book();
            stream.Position = 0;
            back.Read(new BinaryReader(stream), RailFreightBook.BookLayout);
            Assert.That(back.Waiting, Is.EqualTo(book.Waiting));
            Assert.That(back.Waiting.All(w => w.Between), Is.True);
            var again = new MemoryStream();
            back.Write(new BinaryWriter(again), RailFreightBook.BookLayout);
            Assert.That(again.ToArray(), Is.EqualTo(stream.ToArray()));
        }
    }
}
