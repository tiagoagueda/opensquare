using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The freight book with a sorting yard (#1364): goods in two legs with one entry, what is sorted and how long it waits, what
    /// goes direct, what becomes of goods when the yard goes, and the book saved in its third layout.
    /// </summary>
    public class YardGoodsTests
    {
        const int Direct = 100, Trip = 200, Through = 300, SidingTrip = 400;
        const long Pad = 5, Siding = 6, Yard = 50, DirectEnd = -100, ThroughEnd = -300;
        const long Wagon = 60_000, Second = SimConstants.TicksPerSecond;
        static readonly MapPoint PadGate = new MapPoint(4_000, 0), SidingGate = new MapPoint(4_500, 0), YardAt = new MapPoint(3_000, 0), End = new MapPoint(0, 0);

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        static TerminalModel Work(long key, MapPoint gate) => Terminal(key, gate, 760f, Place(LoadingPlaceKind.ContainerPad));

        static FreightRoute DirectRoute() => new FreightRoute { Line = Direct, YardKey = Pad, Yard = PadGate, EdgeKey = DirectEnd, Edge = End, Trains = 1, Work = Work(Pad, PadGate) };

        static FreightRoute TripRoute() => new FreightRoute { Line = Trip, YardKey = Pad, Yard = PadGate, EdgeKey = Yard, Edge = YardAt, Trains = 1, Work = Work(Pad, PadGate), Leg = WagonloadLeg.Trip };

        static FreightRoute SidingRoute() => new FreightRoute { Line = SidingTrip, YardKey = Siding, Yard = SidingGate, EdgeKey = Yard, Edge = YardAt, Trains = 1, Work = Work(Siding, SidingGate), Leg = WagonloadLeg.Trip };

        static FreightRoute ThroughRoute() => new FreightRoute { Line = Through, YardKey = Yard, Yard = YardAt, EdgeKey = ThroughEnd, Edge = End, Trains = 2, Leg = WagonloadLeg.Through };

        static SortingYard Sorts(int held = 90, int perDay = 100) => new SortingYard { Key = Yard, Number = 50, At = YardAt, Open = true, WagonsPerDay = perDay, TrainsHeld = 3, WagonsHeld = held, TrainWagons = 30 };

        static RailFreightBook Book(params FreightRoute[] routes) => Book(Sorts(), routes);

        static RailFreightBook Book(SortingYard yard, params FreightRoute[] routes)
        {
            var book = new RailFreightBook { Goods = id => FreightFixtures.Goods.Good(id) };
            book.SetYards(new[] { yard });
            book.SetRoutes(routes.Length > 0 ? routes : new[] { DirectRoute(), TripRoute(), ThroughRoute() });
            return book;
        }

        static Consignment Export(long shipment, long kg, ulong ready = 0, string good = null, StockClass stock = StockClass.General) => new Consignment
        {
            Shipment = shipment, MassKg = kg, Cargo = CargoClass.General, Good = good, Stock = stock, ToFirm = -1, Yard = PadGate, Line = Direct, BoardKey = Pad, AlightKey = DirectEnd, ReadyTick = ready,
        };

        static Consignment Import(long shipment, long kg) => new Consignment
        {
            Shipment = shipment, MassKg = kg, Cargo = CargoClass.General, Stock = StockClass.General, ToFirm = 3, To = new MapPoint(50, 60), Yard = PadGate, Line = Direct, BoardKey = DirectEnd, AlightKey = Pad,
        };

        static WagonTrain LoadTrain(RailFreightBook book, int line, int run, long at, ulong now, int wagons = 40) => book.LoadWagons(line, run, at, now, s => Wagon, s => 20_000, wagons, 800_000);

        static List<FreightUnloaded> Off(RailFreightBook book)
        {
            var off = new List<FreightUnloaded>();
            book.TakeUnloaded(off, null);
            return off;
        }

        static byte[] Bytes(RailFreightBook book, byte layout)
        {
            var stream = new MemoryStream();
            book.Write(new BinaryWriter(stream), layout);
            return stream.ToArray();
        }

        // ---- the two legs ----------------------------------------------------------------

        [Test]
        public void AnExportGoesToTheYardIsSortedAndGoesOn()
        {
            RailFreightBook book = Book();
            book.Consign(Export(1, 70_000));
            Consignment c = book.Waiting.Single();
            Assert.That((c.Line, c.BoardKey, c.AlightKey, c.LastKey, c.ByYard), Is.EqualTo((Trip, Pad, Yard, ThroughEnd, true)));

            Assert.That(LoadTrain(book, Trip, 0, Pad, 0).Groups, Is.EqualTo(new[] { (StockClass.General, 2) }));
            Assert.That(book.AboardKg(Trip, 0), Is.EqualTo(70_000));
            ulong at = 1_000 * (ulong)Second;
            Assert.That(book.Unload(Trip, 0, Yard, at), Is.EqualTo(70_000));
            Assert.That(Off(book), Is.Empty, "not there yet: nobody is told");
            Assert.That(book.Stats.KgCarried, Is.Zero, "counted once, at its last stop");

            c = book.Waiting.Single();
            // 100 wagons a day are 864 seconds each.
            Assert.That((c.Line, c.BoardKey, c.AlightKey, c.ReadyTick), Is.EqualTo((Through, Yard, ThroughEnd, at + 2 * 864 * (ulong)Second)));
            Assert.That(book.BlocksAt(Yard).Select(b => (b.Next, b.Stock, b.Wagons)), Is.EqualTo(new[] { (ThroughEnd, StockClass.General, 2) }));
            Assert.That(LoadTrain(book, Through, 0, Yard, at).Groups, Is.Empty, "still being sorted");
            Assert.That(LoadTrain(book, Through, 0, Yard, c.ReadyTick).Wagons, Is.EqualTo(2));
            book.Unload(Through, 0, ThroughEnd, 5);
            FreightUnloaded u = Off(book).Single();
            Assert.That((u.Goods.Shipment, u.Goods.MassKg, u.Released, u.Goods.ByYard), Is.EqualTo((1L, 70_000L, false, false)));
            Assert.That((u.Goods.BoardKey, u.Goods.AlightKey), Is.EqualTo((Pad, ThroughEnd)), "whole again: from the terminal to the railway's end");
            Assert.That((book.Stats.KgCarried, book.Waiting.Count), Is.EqualTo((70_000L, 0)));
        }

        [Test]
        public void AnImportComesByTheYardToItsOwnTerminal()
        {
            RailFreightBook book = Book(DirectRoute(), TripRoute(), SidingRoute(), ThroughRoute());
            book.Consign(Import(1, 50_000));
            Consignment siding = Import(2, 50_000);
            siding.Line = SidingTrip;
            siding.Yard = siding.To = SidingGate;
            siding.BoardKey = ThroughEnd;
            siding.AlightKey = Siding;
            book.Consign(siding);
            Assert.That(book.Waiting.Select(w => (w.Line, w.BoardKey, w.AlightKey, w.LastKey)), Is.EqualTo(new[] { (Through, ThroughEnd, Yard, Pad), (Through, ThroughEnd, Yard, Siding) }));

            Assert.That(LoadTrain(book, Through, 1, ThroughEnd, 0).Wagons, Is.EqualTo(2), "one train brings both");
            book.Unload(Through, 1, Yard, 0);
            Assert.That(book.Waiting.Select(w => (w.Line, w.BoardKey, w.AlightKey)), Is.EqualTo(new[] { (Trip, Yard, Pad), (SidingTrip, Yard, Siding) }));
            Assert.That(book.BlocksAt(Yard).Select(b => b.Next), Is.EqualTo(new[] { Pad, Siding }), "a block for each on the sorting tracks");
            ulong later = 86_400 * (ulong)Second;
            LoadTrain(book, SidingTrip, 0, Yard, later);
            book.Unload(SidingTrip, 0, Siding, 9);
            FreightUnloaded u = Off(book).Single();
            Assert.That((u.Goods.Shipment, u.Goods.AtSiding, u.Goods.Line), Is.EqualTo((2L, true, SidingTrip)));
        }

        [Test]
        public void WhatWaitsForATrainOfItsOwnGoesDirectTogether()
        {
            RailFreightBook book = Book();
            double share = FreightTrackRules.Current.WagonloadDirectShare;
            long whole = (long)(RailFreight.TrainKg * share);
            book.Consign(Export(1, whole / 2));
            Assert.That(book.Waiting[0].Line, Is.EqualTo(Trip), "too little for a train");
            book.Consign(Export(2, whole / 2 + 1));
            Assert.That(book.Waiting.Select(w => (w.Line, w.AlightKey, w.ByYard)), Is.EqualTo(new[] { (Direct, DirectEnd, false), (Direct, DirectEnd, false) }), "with it there is enough: both go direct");
            book.Consign(Export(3, 1_000));
            Assert.That(book.Waiting[2].Line, Is.EqualTo(Direct), "and what comes after goes along");
            book.Consign(Export(4, 1_000, stock: StockClass.Oil));
            Assert.That(book.Waiting[3].Line, Is.EqualTo(Trip), "another class needs other wagons");
        }

        [Test]
        public void ExplosivesAreNeverSorted()
        {
            GoodDef shells = Made("shells", CargoClass.General, UnClass.C11);
            RailFreightBook book = Book();
            book.Goods = id => id == "shells" ? shells : null;
            book.Consign(Export(1, 1_000, good: "shells"));
            Assert.That(book.Waiting.Single().Line, Is.EqualTo(Direct));

            // Where only trips to the yard are left they go another way.
            book.SetRoutes(new[] { TripRoute(), ThroughRoute() });
            Assert.That(book.Waiting, Is.Empty);
            Assert.That(Off(book).Single().Released, Is.True);
        }

        [Test]
        public void ACutOfWagonsForOnePlaceIsNotSorted()
        {
            RailFreightBook book = Book(SidingRoute(), ThroughRoute());
            int whole = (int)System.Math.Ceiling(30 * FreightTrackRules.Current.WagonloadDirectShare);
            Consignment coal = Import(1, whole * Wagon);
            coal.Line = SidingTrip;
            coal.Yard = coal.To = SidingGate;
            coal.BoardKey = ThroughEnd;
            coal.AlightKey = Siding;
            book.Consign(coal);
            LoadTrain(book, Through, 0, ThroughEnd, 0);
            book.Unload(Through, 0, Yard, 700);
            Assert.That(book.Waiting.Single().ReadyTick, Is.EqualTo(700), "behind the next locomotive as it came");
            Assert.That(book.Sorting.Sorted(Yard), Is.Zero);
        }

        [Test]
        public void AFullOrBusyYardGetsNoMore()
        {
            RailFreightBook full = Book(Sorts(held: 3));
            full.Consign(Export(1, 2 * Wagon));
            full.Consign(Export(2, Wagon));
            full.Consign(Export(3, Wagon));
            Assert.That(full.Waiting.Select(w => w.Line), Is.EqualTo(new[] { Trip, Trip, Direct }), "tracks for three wagons");

            RailFreightBook busy = Book();
            busy.Sorting.Sort(Yard, 1_000, 100, 0);
            busy.Consign(Export(1, Wagon));
            Assert.That(busy.Waiting.Single().Line, Is.EqualTo(Direct), "ten days of wagons before it");
        }

        [Test]
        public void TheYardSortsAsItIsStaffedAndByTheCalendar()
        {
            RailFreightBook book = Book();
            book.Terms = new WagonloadTerms { WagonKg = (y, s) => Wagon, Staffing = y => 0.5f, Pace = () => 10 };
            book.Consign(Export(1, Wagon));
            LoadTrain(book, Trip, 0, Pad, 0);
            book.Unload(Trip, 0, Yard, 0);
            Assert.That(book.Waiting.Single().ReadyTick, Is.EqualTo((ulong)Second * 86_400 / 500), "half of 100 a day, ten days in one");
        }

        [Test]
        public void WhetherGoodsGoDirectIsTheSameAtEveryPace([Values(1, 24, 168, 720)] int pace)
        {
            // What waits is of so many calendar days, and the drawn train stands for as many real ones.
            const long third = RailFreight.TrainKg / 3;
            RailFreightBook book = Book(Sorts(held: 1_000));
            book.Terms.Pace = () => pace;
            for (int i = 0; i < pace; i++) book.Consign(Export(1 + i, third));
            Assert.That(book.Waiting.Select(w => w.Line), Is.All.EqualTo(Trip), "a third of each train");
            for (int i = 0; i < pace; i++) book.Consign(Export(1 + pace + i, third));
            Assert.That(book.Waiting.Select(w => w.Line), Is.All.EqualTo(Direct), "two thirds");
        }

        [Test]
        public void AnOrderOfAWholeTrainGoesDirectAtEveryPace([Values(1, 24, 168, 720)] int pace)
        {
            const long half = RailFreight.TrainKg / 2;
            RailFreightBook book = Book(Sorts(held: 1_000));
            book.Terms.Pace = () => pace;
            book.Consign(Export(1, 1_000));
            book.Consign(Export(2, half));
            // At pace 1 there is enough for the train, and all of it goes along; else only the order has one of its own.
            Assert.That(book.Waiting.Select(w => w.Line), Is.EqualTo(new[] { pace == 1 ? Direct : Trip, Direct }));
        }

        [Test]
        public void AnOrderStaysTogetherThoughItComesByManyLorries([Values(1, 24, 168, 720)] int pace, [Values] bool onTheRoad)
        {
            const int lorries = 40;
            const long load = RailFreight.TrainKg / 2 / lorries;
            RailFreightBook book = Book(Sorts(held: 1_000));
            book.Terms.Pace = () => pace;
            if (pace > 1) book.Consign(Export(1, 1_000));
            for (int i = 0; onTheRoad && i < lorries; i++) book.AddLorry(i, Export(2, load));
            for (int i = 0; i < lorries; i++)
            {
                Consignment goods = Export(2, load);
                if (onTheRoad) Assert.That(book.TakeLorry(i, out goods), Is.True);
                book.Consign(goods);
                if (onTheRoad) Assert.That(book.Waiting.Last().Line, Is.EqualTo(Direct), $"lorry {i}");
                // The train takes what is there and leaves before the last ones come.
                if (onTheRoad && i == lorries / 2) book.Load(Direct, 0, Pad, 1, RailFreight.TrainKg);
            }

            Assert.That(book.Waiting.Where(w => w.Shipment == 2).Select(w => w.Line), Is.All.EqualTo(Direct), "the last of them makes a train of all");
            Assert.That(book.Waiting.Where(w => w.Shipment == 1).Select(w => w.Line), Is.All.EqualTo(Trip), "another's goods wait for the yard's");
        }

        [Test]
        public void AYardWithoutStaffStillSortsAQuarter()
        {
            RailFreightBook book = Book();
            book.Terms = new WagonloadTerms { WagonKg = (y, s) => Wagon, Staffing = y => 0f };
            book.Consign(Export(1, 5 * Wagon));
            LoadTrain(book, Trip, 0, Pad, 0);
            book.Unload(Trip, 0, Yard, 0);
            Assert.That(book.Waiting.Single().ReadyTick, Is.EqualTo((ulong)Second * 86_400 / 25 * 5));
        }

        [Test]
        public void StaffWhoComeLaterShortenTheQueue()
        {
            float staffing = 0.25f;
            const ulong hour = 3_600 * (ulong)Second;
            RailFreightBook book = Book();
            book.Terms = new WagonloadTerms { WagonKg = (y, s) => Wagon, Staffing = y => staffing };
            for (int i = 0; i < 5; i++)
            {
                book.Consign(Export(i, Wagon));
                LoadTrain(book, Trip, 0, Pad, 0);
                // The last one comes long after the others.
                book.Unload(Trip, 0, Yard, i < 4 ? 0 : 60 * hour);
            }

            // 25 wagons a day: 0.96 hours each.
            ulong each = 86_400 * (ulong)Second / 25;
            Assert.That(book.Waiting.Select(w => w.ReadyTick), Is.EqualTo(new[] { each, 2 * each, 3 * each, 4 * each, 60 * hour + each }));
            book.KeepSorting(each / 2);
            Assert.That(book.Waiting[0].ReadyTick, Is.EqualTo(each), "nothing has changed");
            staffing = 1f;
            ulong now = each + each / 2;
            book.KeepSorting(now);
            Assert.That(book.Waiting.Select(w => w.ReadyTick), Is.EqualTo(new[] { each, now + each / 8, now + each / 8 + each / 4, now + each / 8 + each / 2, 60 * hour + each / 4 }),
                "half a wagon is left of the second; the last is not sorted before it comes");
            book.KeepSorting(now);
            Assert.That(book.Waiting[3].ReadyTick, Is.EqualTo(now + each / 8 + each / 2), "once");
            Assert.That(book.Sorting.WaitSeconds(Yard, 60 * hour), Is.EqualTo((long)(each / 4) / Second), "and what comes next waits for no more than that");

            // They leave again.
            staffing = 0.25f;
            RailFreightBook back = Again(Bytes(book, RailFreightBook.BookLayout), RailFreightBook.BookLayout);
            back.Terms = book.Terms;
            foreach (RailFreightBook b in new[] { book, back })
            {
                b.KeepSorting(now);
                Assert.That(b.Waiting[1].ReadyTick, Is.EqualTo(now + each / 2), "after loading too");
                Assert.That(b.Waiting[2].ReadyTick, Is.EqualTo(now + each / 2 + each));
            }
        }

        // ---- two railway ends ----------------------------------------------------------------

        const int ThroughFar = 301;
        const long FarEnd = -301;
        static readonly MapPoint Far = new MapPoint(90_000, 0);

        // A direct line to the near end; the yard has trains to both.
        static FreightRoute[] TwoEnds() => new[]
        {
            DirectRoute(), TripRoute(), ThroughRoute(), new FreightRoute { Line = ThroughFar, YardKey = Yard, Yard = YardAt, EdgeKey = FarEnd, Edge = Far, Trains = 1, Leg = WagonloadLeg.Through },
        };

        static Consignment Booked(RailFreightBook book, MapPoint end, bool import, string good = null)
        {
            Assert.That(book.TryRoute(end, Pad, out FreightRoute way), Is.True);
            Consignment c = import ? Import(1, Wagon) : Export(1, Wagon, good: good);
            (c.Line, c.BoardKey, c.AlightKey) = (way.Line, import ? way.EdgeKey : way.YardKey, import ? way.YardKey : way.EdgeKey);
            return c;
        }

        [Test]
        public void GoodsBookedByTheYardGoToTheEndTheyAreFor([Values] bool import)
        {
            RailFreightBook book = Book(TwoEnds());
            book.Consign(Booked(book, Far, import));
            Consignment c = book.Waiting.Single();
            Assert.That((c.ByYard, c.EndKey), Is.EqualTo((true, FarEnd)), "not the direct train to the near end");
            Assert.That(c.Line, Is.EqualTo(import ? ThroughFar : Trip));
        }

        [Test]
        public void ALorryOnItsWayKeepsTheEndItsGoodsAreFor([Values] bool saved)
        {
            RailFreightBook book = Book(TwoEnds());
            book.AddLorry(4, Booked(book, Far, false));
            if (saved)
            {
                byte[] bytes = Bytes(book, RailFreightBook.BookLayout);
                book = Book(TwoEnds());
                book.Read(new BinaryReader(new MemoryStream(bytes)), RailFreightBook.BookLayout);
            }

            book.SetRoutes(TwoEnds());
            Assert.That(book.TakeLorry(4, out Consignment goods), Is.True);
            book.Consign(goods);
            Consignment c = book.Waiting.Single();
            Assert.That((c.Line, c.EndKey), Is.EqualTo((Trip, FarEnd)));
        }

        [Test]
        public void ExplosivesBookedByTheYardStillTakeTheDirectTrain()
        {
            GoodDef shells = Made("shells", CargoClass.General, UnClass.C11);
            RailFreightBook book = Book(TwoEnds());
            book.Goods = id => id == "shells" ? shells : null;
            book.Consign(Booked(book, Far, false, "shells"));
            Assert.That((book.Waiting.Single().Line, book.Waiting.Single().ByYard), Is.EqualTo((Direct, false)));
        }

        [Test]
        public void AClassWhoseWagonIsTooLongForTheTripsIsNotOfferedByThem()
        {
            FreightRoute trip = TripRoute();
            trip.TooLong = 1u << (int)StockClass.Box;
            FreightRoute[] all = { DirectRoute(), trip, TwoEnds()[2], TwoEnds()[3] };
            RailFreightBook book = Book(all.Skip(1).ToArray());
            var rooms = new TerminalRooms(book, (int id, out MapPoint at) => { at = id == 1 ? End : Far; return true; }, () => 1_000);
            GoodDef good = Good("electronics");
            bool Offered(int link) => rooms.Carries(link, good, PadGate, -1, FreightDirection.Export);
            rooms.Refresh(0);
            Assert.That((trip.Work.IsTooLong(StockClass.Box), trip.Work.Takes(good, FreightDirection.Export)), Is.EqualTo((true, false)), "it says so");
            Assert.That((Offered(1), Offered(2)), Is.EqualTo((false, false)));
            // What was booked before the track was made shorter goes by road, not to a train that cannot take it.
            book.Consign(Booked(book, End, false));
            Assert.That(book.Waiting.Single().Stock, Is.EqualTo(StockClass.General), "other wagons still fit");
            Consignment box = Booked(book, End, false);
            box.Stock = StockClass.Box;
            book.Consign(box);
            Assert.That(book.Waiting.Count, Is.EqualTo(1));
            Assert.That(Off(book).Single().Released, Is.True);

            // With a direct line it takes them, by that line and to its end alone.
            all[0].Work = trip.Work;
            book.SetRoutes(all);
            rooms.Refresh(0);
            Assert.That(trip.Work.IsTooLong(StockClass.Box), Is.False);
            Assert.That((Offered(1), Offered(2)), Is.EqualTo((true, false)));
            box = Export(3, 1_000, stock: StockClass.Box);
            book.Consign(box);
            Assert.That(book.Waiting.Single(w => w.Shipment == 3).Line, Is.EqualTo(Direct), "however little");
        }

        // Containers or loose, by a direct train to the near end and by the yard to the far one.
        static TerminalRooms Mixed(StockClass tooLong, long boxesKg, out RailFreightBook book)
        {
            FreightRoute[] all = TwoEnds();
            TerminalModel work = Terminal(Pad, PadGate, 760f, Place(LoadingPlaceKind.ContainerPad), Place(LoadingPlaceKind.GoodsDockRail));
            all[0].Work = all[1].Work = work;
            all[1].TooLong = 1u << (int)tooLong;
            book = Book(all);
            if (boxesKg > 0)
            {
                Consignment boxes = Import(9, boxesKg);
                boxes.Stock = StockClass.Box;
                book.Consign(boxes);
            }

            var rooms = new TerminalRooms(book, (int id, out MapPoint at) => { at = id == 1 ? End : Far; return true; }, () => 1_000);
            rooms.Refresh(0);
            return rooms;
        }

        [Test]
        public void GoodsAreBookedInWagonsThatFitTheTrainsToTheirEnd()
        {
            GoodDef good = Good("electronics");
            Assert.That(StockClasses.Of(good, false), Is.EqualTo(StockClass.General));
            StockClass Booked(TerminalRooms rooms, int link)
            {
                Assert.That(rooms.RoomKg(link, good, PadGate, -1, FreightDirection.Export, 5_000), Is.GreaterThan(5_000));
                var into = new List<TerminalBooking>();
                rooms.Book(link, good, PadGate, -1, FreightDirection.Export, 5_000, into);
                Assert.That(into.Single().Terminal, Is.EqualTo(Pad), $"link {link}");
                return into.Single().Stock;
            }

            // Containers do not fit the trips: loose to the far end, in one to the near end.
            TerminalRooms boxesTooLong = Mixed(StockClass.Box, 0, out RailFreightBook book);
            Assert.That((Booked(boxesTooLong, 1), Booked(boxesTooLong, 2)), Is.EqualTo((StockClass.Box, StockClass.General)));
            var shipment = new Shipment { Id = 1, MassKg = 5_000, FromFirm = 0, ToFirm = -1, From = PadGate, To = Far, LinkId = 2, Terminal = Pad };
            Assert.That(RailDispatch.TryRoute(book, shipment, good, out FreightRoute way), Is.True);
            Assert.That(RailDispatch.StockOf(shipment, good, way), Is.EqualTo(StockClass.General), "one booked as nothing in particular too");
            book.Consign(RailDispatch.Goods(shipment, good, good.Cargo, way, 0));
            Assert.That((book.Waiting.Single().Line, book.Waiting.Single().EndKey), Is.EqualTo((Trip, FarEnd)));
        }

        [Test]
        public void WhereTheClassThatFitsIsFullNoOtherIsBooked()
        {
            GoodDef good = Good("electronics");
            TerminalRooms rooms = Mixed(StockClass.General, 50_000_000, out _);
            Assert.That(rooms.RoomKg(1, good, PadGate, -1, FreightDirection.Export, 5_000), Is.GreaterThan(5_000), "loose by the direct train");
            Assert.That(rooms.RoomKg(2, good, PadGate, -1, FreightDirection.Export, 5_000), Is.Zero, "loose goods do not fit the trips");
            Assert.That(rooms.Carries(2, good, PadGate, -1, FreightDirection.Export), Is.True, "they wait for room");
            var into = new List<TerminalBooking>();
            rooms.Book(2, good, PadGate, -1, FreightDirection.Export, 5_000, into);
            Assert.That(into.Single().Terminal, Is.Zero, "and are not sent to the other end");
        }

        [Test]
        public void TheDaysOfADeliveryAreThoseToTheEndAskedFor()
        {
            const int pace = 720;
            RailFreightBook book = Book(TwoEnds().Skip(1).ToArray());
            book.Terms.Pace = () => pace;
            var rooms = new TerminalRooms(book, (int id, out MapPoint at) => { at = id == 1 ? End : Far; return true; }, () => 1_000) { Pace = pace };
            rooms.Refresh(0);
            int DaysTo(MapPoint end) => book.TryByYard(Pad, end, out FreightRoute way) ? DeliveryTimes.RailDays(way, PadGate, pace) : -1;
            Assert.That(DaysTo(Far), Is.GreaterThan(DaysTo(End)));
            foreach ((int link, MapPoint end) in new[] { (1, End), (2, Far) })
            {
                var booked = new List<TerminalBooking>();
                rooms.Book(link, Good("electronics"), PadGate, -1, FreightDirection.Import, 5_000, booked);
                Assert.That((booked.Single().Terminal, booked.Single().Days), Is.EqualTo((Pad, DaysTo(end))), $"link {link}");
            }

            var stock = new TerminalStock();
            rooms.Recount(stock, 0);
            Assert.That(stock.TurnsOf(Pad), Is.EqualTo(1 + DaysTo(Far)), "it keeps room for the longest way");
        }

        // ---- when lines and yards go -------------------------------------------------------

        [Test]
        public void GoodsForAYardThatGoesTakeTheDirectTrain()
        {
            RailFreightBook book = Book();
            book.Consign(Export(1, Wagon));
            book.Consign(Import(2, Wagon));
            book.Consign(Export(3, Wagon));
            LoadTrain(book, Trip, 0, Pad, 0, wagons: 1);
            book.SetYards(null);
            book.SetRoutes(new[] { DirectRoute() });
            Assert.That(book.Waiting.Select(w => (w.Shipment, w.Line, w.BoardKey, w.AlightKey, w.ByYard)), Is.EqualTo(new[]
            {
                (1L, Direct, Pad, DirectEnd, false), (2L, Direct, DirectEnd, Pad, false), (3L, Direct, Pad, DirectEnd, false),
            }), "the one aboard too, in its old place");
            Assert.That(Off(book), Is.Empty);
            Assert.That(book.Sorting.Sorted(Yard), Is.Zero);
        }

        [Test]
        public void WhatIsAtTheYardGoesOnByWhatRunsThere()
        {
            RailFreightBook book = Book();
            book.Consign(Export(1, Wagon));
            LoadTrain(book, Trip, 0, Pad, 0);
            book.Unload(Trip, 0, Yard, 0);
            // The trips stop; the yard's own trains still come.
            book.SetRoutes(new[] { DirectRoute(), ThroughRoute() });
            Assert.That(book.Waiting.Single().Line, Is.EqualTo(Through));
            // Nothing runs any more.
            book.SetRoutes(null);
            Assert.That(book.Waiting, Is.Empty);
            FreightUnloaded u = Off(book).Single();
            Assert.That((u.Released, u.Goods.MassKg, u.Goods.ByYard), Is.EqualTo((true, Wagon, false)));
        }

        [Test]
        public void ATerminalWithTripsAloneIsReachedByTheYard()
        {
            RailFreightBook book = Book(TripRoute(), ThroughRoute());
            Assert.That(book.TryRoute(End, Pad, out FreightRoute way), Is.True);
            Assert.That((way.Line, way.YardKey, way.EdgeKey, way.Edge), Is.EqualTo((Trip, Pad, ThroughEnd, End)));
            int direct = DeliveryTimes.RailSeconds(DirectRoute(), PadGate);
            Assert.That(DeliveryTimes.RailSeconds(way, PadGate), Is.GreaterThan(direct), "two trains and the sorting");
            RouteCandidate at = book.CandidatesAt(End).Single();
            Assert.That((at.Key, at.ByYard), Is.EqualTo((Pad, true)));
            Assert.That(FreightRouting.Choose(book.CandidatesAt(End), Good("electronics"), PadGate, -1, FreightDirection.Import, null), Is.EqualTo(0));

            // Booked by the whole way, handed in for the first leg.
            Consignment c = Export(1, Wagon);
            (c.Line, c.BoardKey, c.AlightKey) = (way.Line, way.YardKey, way.EdgeKey);
            book.Consign(c);
            Assert.That((book.Waiting.Single().Line, book.Waiting.Single().AlightKey, book.Waiting.Single().LastKey), Is.EqualTo((Trip, Yard, ThroughEnd)));

            book.SetRoutes(new[] { TripRoute() });
            Assert.That(book.TryRoute(End, Pad, out _), Is.False, "the yard goes nowhere");
        }

        [Test]
        public void TheTerminalNoLongerCountsWhatHasLeftForTheYard()
        {
            RailFreightBook book = Book();
            book.Consign(Export(1, Wagon));
            var stock = new TerminalStock();
            book.AddTo(stock, 1);
            Assert.That(stock.Kg(Pad, StockClass.General), Is.EqualTo(Wagon));
            LoadTrain(book, Trip, 0, Pad, 0);
            book.Unload(Trip, 0, Yard, 0);
            stock = new TerminalStock();
            book.AddTo(stock, 1);
            Assert.That(stock.Kg(Pad, StockClass.General) + stock.OnTheWayKg(Pad, StockClass.General), Is.Zero);

            book.Consign(Import(2, Wagon));
            book.AddTo(stock, 1);
            Assert.That(stock.OnTheWayKg(Pad, StockClass.General), Is.EqualTo(Wagon), "on its way there by the yard");
        }

        [Test]
        public void WithoutAYardTheBookIsAsItWas()
        {
            var plain = new RailFreightBook();
            RailFreightBook switchable = Book(DirectRoute());
            switchable.SetYards(new[] { new SortingYard { Key = Yard, Number = 50, At = YardAt, Open = false, WagonsPerDay = 100, WagonsHeld = 90 } });
            plain.SetRoutes(new[] { DirectRoute() });
            foreach (RailFreightBook book in new[] { plain, switchable })
            {
                for (int i = 0; i < 8; i++)
                {
                    book.Consign(Export(2 * i, 150_000, (ulong)i));
                    book.Consign(Import(2 * i + 1, 90_000));
                }

                book.Load(Direct, 0, Pad, 5, RailFreight.TrainKg);
                book.Unload(Direct, 0, DirectEnd, 40);
                book.Load(Direct, 0, DirectEnd, 50, RailFreight.TrainKg);
            }

            Assert.That(Bytes(switchable, RailFreightBook.BookLayout), Is.EqualTo(Bytes(plain, RailFreightBook.BookLayout)));
            Assert.That(Bytes(plain, 3).Length - Bytes(plain, 2).Length, Is.GreaterThan(0));
        }

        // ---- saved games -------------------------------------------------------------------

        static RailFreightBook Busy()
        {
            RailFreightBook book = Book();
            for (int i = 0; i < 5; i++)
            {
                book.Consign(Export(2 * i, 50_000 + i, (ulong)i, "electronics"));
                book.Consign(Import(2 * i + 1, 40_000 + i));
            }

            LoadTrain(book, Trip, 0, Pad, 9, wagons: 3);
            book.Unload(Trip, 0, Yard, 700);
            LoadTrain(book, Trip, 0, Pad, 9);
            LoadTrain(book, Through, 1, ThroughEnd, 9, wagons: 2);
            return book;
        }

        static RailFreightBook Again(byte[] bytes, byte layout)
        {
            RailFreightBook back = Book();
            var stream = new MemoryStream(bytes);
            back.Read(new BinaryReader(stream), layout);
            Assert.That(stream.Position, Is.EqualTo(stream.Length), "all of it read");
            return back;
        }

        [Test]
        public void TheWayByTheYardAndItsQueueAreSaved()
        {
            RailFreightBook book = Busy();
            Assert.That(book.Sorting.Sorted(Yard), Is.EqualTo(3));
            byte[] bytes = Bytes(book, RailFreightBook.BookLayout);
            RailFreightBook back = Again(bytes, RailFreightBook.BookLayout);
            Assert.That(Bytes(back, RailFreightBook.BookLayout), Is.EqualTo(bytes), "the same bytes again");
            foreach (RailFreightBook b in new[] { book, back })
            {
                b.Unload(Trip, 0, Yard, 900);
                b.Unload(Through, 1, Yard, 950);
                LoadTrain(b, Through, 0, Yard, 90_000 * (ulong)Second);
                b.Unload(Through, 0, ThroughEnd, 100_000 * (ulong)Second);
            }

            Assert.That(Bytes(back, RailFreightBook.BookLayout), Is.EqualTo(Bytes(book, RailFreightBook.BookLayout)), "and they go on alike");
        }

        [Test]
        public void BooksOfOlderSavesStillLoad()
        {
            var old = new RailFreightBook();
            old.SetRoutes(new[] { DirectRoute() });
            old.Consign(Export(1, 50_000, good: "electronics"));
            old.Consign(Import(2, 60_000));
            old.Load(Direct, 0, Pad, 5, 30_000);
            for (byte layout = 1; layout <= 2; layout++)
            {
                RailFreightBook back = Again(Bytes(old, layout), layout);
                Assert.That(back.Waiting.Select(w => (w.Shipment, w.MassKg, w.Line, w.ByYard)), Is.EqualTo(new[] { (1L, 20_000L, Direct, false), (2L, 60_000L, Direct, false) }), $"layout {layout}: what was booked direct stays so");
                Assert.That(back.AboardKg(Direct, 0), Is.EqualTo(30_000));
                Assert.That(Bytes(back, layout), Is.EqualTo(Bytes(old, layout)));
            }

            Assert.That(() => Again(Bytes(old, 3), 4), Throws.InstanceOf<InvalidDataException>());
        }

        [Test]
        public void ADamagedQueueOrWayIsRefused()
        {
            var twice = new MemoryStream();
            var w = new BinaryWriter(twice);
            w.Write(2);
            for (int i = 0; i < 2; i++)
            {
                w.Write(Yard);
                w.Write(5UL);
                w.Write(1L);
                w.Write(0);
            }

            twice.Position = 0;
            Assert.That(() => new SortingQueue().Read(new BinaryReader(twice)), Throws.InstanceOf<InvalidDataException>());
            Assert.That(() => new SortingQueue().Read(new BinaryReader(new MemoryStream(new byte[] { 255, 255, 255, 127 }))), Throws.InstanceOf<InvalidDataException>());

            // The way of the last goods written: their two keys stand before the lists that are empty and the queue.
            RailFreightBook book = Book();
            book.Consign(Export(1, Wagon));
            byte[] bytes = Bytes(book, 3);
            int tail = 4 + 4 + 4 + 4 + 4;
            for (int i = 0; i < 8; i++) bytes[bytes.Length - tail - 8 + i] = 0;
            Assert.That(() => Again(bytes, 3), Throws.InstanceOf<InvalidDataException>());
        }

        [Test]
        public void ShipsAndPlanesKeepTheirBooksInTheSecondLayout()
        {
            Assert.That(AirFreightBook.LandsideLayout, Is.EqualTo(2));
            var stream = new MemoryStream();
            var air = new AirFreightBook();
            air.Write(new BinaryWriter(stream));
            byte[] landside = Bytes(new RailFreightBook(), 2);
            byte[] bytes = stream.ToArray();
            Assert.That(Enumerable.Range(0, bytes.Length - landside.Length + 1).Any(i => bytes.Skip(i).Take(landside.Length).SequenceEqual(landside)), Is.True);
        }
    }
}
