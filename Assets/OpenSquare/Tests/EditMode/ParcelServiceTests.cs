using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightCity;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Parcels and mail by rail (#1363, 2.19): the share of a trade that goes to a parcel platform, its line and its trains,
    /// and that nothing is lost, also over a saved game.
    /// </summary>
    public class ParcelServiceTests
    {
        const int Grain = 0, Coal = 1, ShareBp = 500;
        static readonly MapPoint s_Firm = new MapPoint(100, 0);

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            FreightPlaceRules.Set(AllKinds());
            Share(new AirShares { ExpressBp = ShareBp - 100, MailBp = 100 });
        }

        [TearDown]
        public void TearDown()
        {
            Share(default);
            ResetRules();
            FreightTrains.Clear();
        }

        static void Share(AirShares air)
        {
            Catalog.Goods[Grain].Air = air;
            Catalog.Goods[Coal].Air = air;
        }

        /// <summary>A parcel terminal with a platform of so many positions, 6.5 t kept at each.</summary>
        static TerminalModel Parcels(long key, int x, int positions = 4, float metres = 120f)
        {
            TerminalModel t = Terminal(key, new MapPoint(x, 0), metres, Place(LoadingPlaceKind.ParcelPlatform, positions));
            t.Parcels = true;
            return t;
        }

        static FreightRoute Mail(int line, TerminalModel work)
        {
            FreightRoute r = Route(line, NearEnd, work);
            r.Service = TerminalServiceKind.Parcels;
            return r;
        }

        static BookCarrier Carrier(params FreightRoute[] routes)
        {
            var c = new BookCarrier(new[] { Rail(1, NearEnd) });
            c.Book.SetRoutes(routes);
            c.Rooms.Refresh(0);
            return c;
        }

        static List<TerminalBooking> Book(BookCarrier c, long kg, long building = 0)
        {
            var into = new List<TerminalBooking>();
            c.Rooms.Book(1, Catalog.Goods[Grain], s_Firm, building, FreightDirection.Export, kg, into);
            return into;
        }

        static long RoomKg(BookCarrier c, long wantedKg, long building = 0) => c.Rooms.RoomKg(1, Catalog.Goods[Grain], s_Firm, building, FreightDirection.Export, wantedKg);

        // ---- the split -------------------------------------------------------------------------

        [Test]
        public void OneTradeMakesTwoBookings()
        {
            BookCarrier c = Carrier(Route(1, NearEnd, Bulk(11, 200, 1_000)), Mail(2, Parcels(12, 300)));
            Assert.That(RoomKg(c, 100_000), Is.EqualTo(1_000_000 + 5_000));
            List<TerminalBooking> two = Book(c, 100_000);
            Assert.That(two.Select(b => (b.Terminal, b.Stock, b.Kg)), Is.EqualTo(new[] { (12L, StockClass.Parcels, 5_000L), (11L, StockClass.Bulk, 95_000L) }));
        }

        [Test]
        public void TheShareIsNoMoreThanTheRoomThereIs()
        {
            // Two positions, a wagon: 13 t, and as much again may be on its way (TerminalStock.Room).
            BookCarrier c = Carrier(Route(1, NearEnd, Bulk(11, 200, 1_000)), Mail(2, Parcels(12, 300, 2)));
            Assert.That(Book(c, 200_000).Select(b => b.Kg), Is.EqualTo(new long[] { 10_000, 190_000 }));
            Assert.That(Book(c, 200_000).Select(b => b.Kg), Is.EqualTo(new long[] { 10_000, 190_000 }));
            Assert.That(Book(c, 200_000).Select(b => b.Kg), Is.EqualTo(new long[] { 6_000, 194_000 }), "what is left of two times 13 t");
            Assert.That(Book(c, 200_000).Select(b => (b.Terminal, b.Kg)), Is.EqualTo(new[] { (11L, 200_000L) }), "full: the share goes with the rest");
        }

        [Test]
        public void ALittleRoomIsRoomForParcels()
        {
            BookCarrier c = Carrier(Mail(2, Parcels(12, 300, 2)));
            foreach (long kg in new long[] { 13_000, 12_500 }) Assert.That(Book(c, kg).Single().Kg, Is.EqualTo(kg));
            Assert.That(RoomKg(c, 100_000), Is.EqualTo(500), "half a tonne, which whole goods would not be sent for");
            c.Rooms.Book(1, Catalog.Goods[Grain], s_Firm, 0, FreightDirection.Export, 450, new List<TerminalBooking>());
            Assert.That(RoomKg(c, 100_000), Is.Zero, "but not for the last 50 kg");
        }

        [Test]
        public void AClosedParcelTerminalLeavesTheShareWithTheRest()
        {
            TerminalModel closed = Parcels(12, 300);
            closed.Tracks.Clear();
            closed.PlatformClosed = "Its platform is gone";
            Assert.That(closed.Missing, Is.EqualTo("Its platform is gone"));
            BookCarrier c = Carrier(Route(1, NearEnd, Bulk(11, 200, 1_000)), Mail(2, closed));
            Assert.That(RoomKg(c, 100_000), Is.EqualTo(1_000_000));
            Assert.That(Book(c, 100_000).Single().Terminal, Is.EqualTo(11));
        }

        [Test]
        public void WithOnlyAParcelTerminalJustTheShareGoes()
        {
            BookCarrier c = Carrier(Mail(2, Parcels(12, 300)));
            Assert.That(c.Rooms.Carries(1, Catalog.Goods[Grain], s_Firm, 0, FreightDirection.Export), Is.True);
            Assert.That(RoomKg(c, 100_000), Is.EqualTo(5_000));
            Assert.That(RoomKg(c, 0), Is.Zero);
            Assert.That(Book(c, 5_000).Select(b => (b.Terminal, b.Stock, b.Kg)), Is.EqualTo(new[] { (12L, StockClass.Parcels, 5_000L) }));
            Share(default);
            Assert.That(c.Rooms.Carries(1, Catalog.Goods[Grain], s_Firm, 0, FreightDirection.Export), Is.False, "a good without a share");
        }

        [Test]
        public void NothingIsSplitOffAtAFirmsOwnSiding()
        {
            TerminalModel siding = Bulk(11, 200, 1_000);
            siding.Firm = 501;
            siding.FirmSite = 77;
            BookCarrier c = Carrier(Route(1, NearEnd, siding), Mail(2, Parcels(12, 300)));
            Assert.That(RoomKg(c, 100_000, 77), Is.EqualTo(1_000_000));
            Assert.That(Book(c, 100_000, 77).Single().Terminal, Is.EqualTo(11));
            Assert.That(RoomKg(c, 100_000, 78), Is.EqualTo(5_000), "another firm has no use of it");
        }

        [Test]
        public void AnOldYardTakesTheRest()
        {
            BookCarrier c = Carrier(new FreightRoute { Line = 1, YardKey = 11, Yard = new MapPoint(200, 0), EdgeKey = 1_001, Edge = NearEnd, Trains = 2 }, Mail(2, Parcels(12, 300)));
            Assert.That(RoomKg(c, 100_000), Is.EqualTo(long.MaxValue));
            Assert.That(Book(c, 100_000).Select(b => (b.Terminal, b.Kg)), Is.EqualTo(new[] { (12L, 5_000L), (11L, 95_000L) }));
        }

        [Test]
        public void ALoadFillsBothTerminalsAndOverfillsNeither()
        {
            BookCarrier c = Carrier(Route(1, NearEnd, Bulk(11, 200, 100)), Mail(2, Parcels(12, 300)));
            long room = RoomKg(c, 400_000);
            Assert.That(room, Is.EqualTo(120_000));
            Assert.That(Book(c, room).Select(b => b.Kg), Is.EqualTo(new long[] { 20_000, 100_000 }), "a share of what was wanted, as the room was told");
        }

        // ---- the trade -------------------------------------------------------------------------

        static FreightCity Town(params FreightRoute[] routes) => new FreightCity(new[] { Rail(1, NearEnd) }, routes);

        [Test]
        public void AFirmsExportGoesInTwoShipments()
        {
            FreightCity city = Town(Route(1, NearEnd, Bulk(11, 200, 10_000)), Mail(2, Parcels(12, 300, 8)));
            city.Farm.Stock[Grain] = 1_000_000;
            city.Hours(24);
            List<Shipment> sent = city.Carrier.Sent.Where(s => s.Good == Grain).ToList();
            Assert.That(sent.Select(s => (s.Terminal, s.Stock)), Is.EqualTo(new[] { (12L, StockClass.Parcels), (11L, StockClass.Bulk) }));
            Assert.That((double)sent[0].QuantityMu / sent.Sum(s => s.QuantityMu), Is.EqualTo(ShareBp / 10_000.0).Within(0.001));
            Assert.That(sent.Sum(s => s.QuantityMu) + city.Farm.Stock[Grain], Is.EqualTo(1_000_000 + 2_000).Within(2_000), "what it sold and what it has");
            Assert.That(city.Carrier.Book.Waiting.Where(w => w.ToFirm < 0).Select(w => (w.BoardKey, w.Stock, w.Line)), Is.EquivalentTo(new[] { (12L, StockClass.Parcels, 2), (11L, StockClass.Bulk, 1) }));
        }

        [Test]
        public void AShareIsTakenOnceOfATradeNotOfWhatIsLeft()
        {
            FreightCity city = Town(Mail(2, Parcels(12, 300, 8)));
            city.Farm.Stock[Grain] = 1_000_000;
            city.Hours(24);
            Shipment sent = city.Carrier.Sent.Single(s => s.Good == Grain);
            Assert.That((double)sent.QuantityMu, Is.EqualTo(50_000).Within(500), "the rest finds no way and stays in stock");
        }

        [Test]
        public void TheNextRoundsOfATradeGiveNoShareAgain()
        {
            FreightCity city = Town(Route(1, NearEnd, Bulk(11, 200, 100)), Mail(2, Parcels(12, 300, 12)));
            city.Farm.Stock[Grain] = 1_000_000;
            // The mill buys no coal, which would fill the same stockpile.
            city.Mill.Stock[Coal] = 1_000_000_000;
            city.Hours(24);
            List<Shipment> sent = city.Carrier.Sent.Where(s => s.Good == Grain).ToList();
            Assert.That(sent.Count(s => s.Stock == StockClass.Bulk), Is.EqualTo(2), "more than the goods terminal takes at once");
            Assert.That(sent.Count(s => s.Stock == StockClass.Parcels), Is.EqualTo(1));
        }

        [Test]
        public void ATownWithoutAParcelPlatformTradesAsBefore()
        {
            string Trade()
            {
                FreightCity city = Town(Route(1, NearEnd, Bulk(11, 200, 400)));
                city.Farm.Stock[Grain] = 1_000_000;
                city.Hours(24 * 5);
                return string.Join("\n", city.Carrier.Sent.Select(s => $"{s.Id} {s.Good} {s.QuantityMu} {s.Terminal} {s.Stock} {s.DispatchedMs}"));
            }

            string with = Trade();
            Assert.That(with, Is.Not.Empty);
            Share(default);
            Assert.That(Trade(), Is.EqualTo(with), "goods with a share to give");
        }

        // ---- the line and its trains -----------------------------------------------------------

        [Test]
        public void AParcelTerminalHasALineOfItsOwn()
        {
            TerminalModel pad = Terminal(1, new MapPoint(100, 0), 400f, Place(LoadingPlaceKind.ContainerPad)), parcels = Parcels(2, 50);
            var ends = new[] { (11L, new MapPoint(0, 0)) };
            FreightPlace At(TerminalModel t) => new FreightPlace { Key = t.Key, At = t.Gate, Work = t };
            List<FreightLinePlan> Lines(params TerminalModel[] of) => FreightServicePlan.Lines(of.Select(At).ToArray(), new FreightPlace[0], ends, new HashSet<int>(), (y, e) => true);

            Assert.That(Lines(pad, parcels).Select(l => (l.Yard, l.Service, l.Number, l.Trains)), Is.EqualTo(new[]
            {
                (1L, TerminalServiceKind.Goods, FreightRouting.LineOf(1, TerminalServiceKind.Goods), 2), (2L, TerminalServiceKind.Parcels, FreightRouting.LineOf(2, TerminalServiceKind.Parcels), 2),
            }), "it is nearer, but goods trains do not call there");
            parcels.GateLanes = 0;
            Assert.That(Lines(pad, parcels).Single().Yard, Is.EqualTo(1));
        }

        [Test]
        public void WholeGoodsAreNeverLeftWithTheParcels()
        {
            TerminalModel bulk = Bulk(11, 200, 1_000), parcels = Parcels(12, 300), other = Parcels(13, 900);
            var book = new RailFreightBook();
            var whole = new Shipment { FromFirm = 3, From = s_Firm, To = NearEnd, Good = Grain, Terminal = 11, Stock = StockClass.Bulk };
            var mail = new Shipment { FromFirm = 3, From = s_Firm, To = NearEnd, Good = Grain, Terminal = 12, Stock = StockClass.Parcels };
            GoodDef grain = Catalog.Goods[Grain];

            book.SetRoutes(new[] { Mail(2, parcels) });
            Assert.That(RailDispatch.TryRoute(book, whole, grain, out _), Is.False);
            book.SetRoutes(new[] { Route(1, NearEnd, bulk), Mail(3, other) });
            Assert.That(RailDispatch.TryRoute(book, mail, grain, out FreightRoute r) && r.YardKey == 13, Is.True, "to the other parcel terminal");
            Assert.That(RailDispatch.StockOf(mail, grain, r), Is.EqualTo(StockClass.Parcels));
            book.SetRoutes(new[] { Route(1, NearEnd, bulk) });
            Assert.That(RailDispatch.TryRoute(book, mail, grain, out r) && r.YardKey == 11, Is.True, "with the rest");
            Assert.That(RailDispatch.StockOf(mail, grain, r), Is.EqualTo(StockClass.Bulk));
        }

        [Test]
        public void ParcelsMoveOnlyToAParcelLineOfTheirTerminal()
        {
            TerminalModel parcels = Parcels(12, 300);
            var book = new RailFreightBook();
            book.SetRoutes(new[] { Mail(2, parcels) });
            book.Consign(new Consignment { Good = "grain", Stock = StockClass.Parcels, Shipment = 1, MassKg = 700, ToFirm = -1, Yard = parcels.Gate, Line = 2, BoardKey = 12, AlightKey = 1_002 });
            FreightRoute goods = Route(1, NearEnd, parcels), mail = Mail(5, parcels);
            book.SetRoutes(new[] { goods, mail });
            Assert.That(book.Waiting.Single().Line, Is.EqualTo(5));
            book.SetRoutes(new[] { goods });
            Assert.That(book.Waiting, Is.Empty);
            Assert.That(book.Stats.Released, Is.EqualTo(1), "handed on, not lost");
        }

        [Test]
        public void AParcelTrainFitsTheLongestStretchAndStandsShort()
        {
            using ModPackage germany = ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany"));
            AssetCatalog catalog = AssetCatalog.Build(new[] { germany }, new List<string>());
            TerminalModel t = Parcels(12, 300, 4, 130f);
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.None, Length = 90f, HasPlace = true });
            TerminalTrains trains = TerminalTrains.Of(catalog, new YardTrack(RailRules.StandardGaugeMm, false, false), t, null, null, null);
            TransitVehicleType train = trains.Default;
            Assert.That(train.LengthMetres, Is.InRange(60f, 130f), "never cut, so no longer than its platform");
            Assert.That(trains.Train(StockClass.Parcels).Id, Is.EqualTo(train.Id));

            var book = new RailFreightBook();
            book.SetRoutes(new[] { Mail(2, t) });
            TerminalVisit empty = TerminalVisits.Call(book, trains, t, 2, 0, 12, 1_002, 0, train, StockClass.Parcels, 0);
            Assert.That(empty.Seconds, Is.LessThanOrEqualTo(120), "two minutes instead of shunting");
            book.Consign(new Consignment { Good = "grain", Stock = StockClass.Parcels, Shipment = 1, MassKg = 26_000, ToFirm = -1, Yard = t.Gate, Line = 2, BoardKey = 12, AlightKey = 1_002 });
            TerminalVisit full = TerminalVisits.Call(book, trains, t, 2, 0, 12, 1_002, 0, train, StockClass.Parcels, 0);
            Assert.That(book.AboardKg(2, 0), Is.GreaterThan(20_000));
            Assert.That(full.Seconds, Is.InRange(121, 120 + 3_600), "and 26 t an hour at each position");
        }

        // ---- a saved game ----------------------------------------------------------------------

        sealed class Shuttle
        {
            public int Line, Index;
            public bool AtEdge, Standing;
            public ulong Next;
            public TransitVehicleType Train;
            public StockClass Stock;
        }

        /// <summary>A town with a bulk terminal and a parcel terminal and their trains, as the lines run them.</summary>
        sealed class MailTown
        {
            const ulong UnderWay = 900;
            public readonly FreightCity City;
            readonly FreightRoute[] m_Routes;
            readonly TerminalTrains[] m_Trains;
            readonly List<Shuttle> m_Shuttles = new List<Shuttle>();

            public MailTown(AssetCatalog catalog, BinaryReader saved = null)
            {
                m_Routes = new[] { Route(1, NearEnd, Bulk(11, 200, 300)), Mail(2, Parcels(12, 300, 2)) };
                m_Trains = m_Routes.Select(r => TerminalTrains.Of(catalog, new YardTrack(RailRules.StandardGaugeMm, false, false), r.Work, null, null, null)).ToArray();
                City = new FreightCity(new[] { Rail(1, NearEnd) }, m_Routes, true, saved);
                if (saved == null)
                {
                    City.Farm.Stock[Grain] = 2_000_000;
                    for (int l = 0; l < 2; l++)
                    {
                        for (int i = 0; i < 2; i++) m_Shuttles.Add(new Shuttle { Line = l, Index = i, Next = (ulong)(i * 700 + l * 50), Train = m_Trains[l].Default });
                    }

                    return;
                }

                for (int n = saved.ReadInt32(); n > 0; n--)
                {
                    var s = new Shuttle { Line = saved.ReadInt32(), Index = saved.ReadInt32(), AtEdge = saved.ReadBoolean(), Standing = saved.ReadBoolean(), Next = saved.ReadUInt64() };
                    string id = saved.ReadString();
                    s.Stock = (StockClass)saved.ReadByte();
                    s.Train = Enumerable.Range(0, StockClasses.Count).Select(k => m_Trains[s.Line].Train((StockClass)k)).First(t => t.Id == id);
                    m_Shuttles.Add(s);
                }
            }

            public byte[] Save()
            {
                var stream = new MemoryStream();
                var w = new BinaryWriter(stream);
                City.Write(w);
                w.Write(m_Shuttles.Count);
                foreach (Shuttle s in m_Shuttles)
                {
                    w.Write(s.Line);
                    w.Write(s.Index);
                    w.Write(s.AtEdge);
                    w.Write(s.Standing);
                    w.Write(s.Next);
                    w.Write(s.Train.Id);
                    w.Write((byte)s.Stock);
                }

                return stream.ToArray();
            }

            public long MailAboardKg => City.Carrier.Book.AboardKg(2, 0) + City.Carrier.Book.AboardKg(2, 1);

            /// <summary>What was sent is what came out, waits and rides.</summary>
            public void CheckNothingLost()
            {
                RailFreightBook book = City.Carrier.Book;
                Assert.That(City.Carrier.OutKg + City.Carrier.ReleasedKg + MailAboardKg + book.AboardKg(1, 0) + book.AboardKg(1, 1) + book.Waiting.Sum(c => c.MassKg), Is.EqualTo(City.Carrier.InKg));
            }

            public void Run(int hours)
            {
                for (int h = 0; h < hours; h++)
                {
                    City.Farm.Stock[Grain] = Math.Max(City.Farm.Stock[Grain], 1_000_000);
                    City.Hours(1, Step);
                }
            }

            void Step(ulong until)
            {
                RailFreightBook book = City.Carrier.Book;
                while (true)
                {
                    Shuttle s = m_Shuttles.OrderBy(x => x.Next).ThenBy(x => x.Line).ThenBy(x => x.Index).First();
                    if (s.Next > until) return;
                    FreightRoute r = m_Routes[s.Line];
                    long here = s.AtEdge ? r.EdgeKey : r.YardKey, other = s.AtEdge ? r.YardKey : r.EdgeKey;
                    if (!s.Standing)
                    {
                        TerminalVisit v = TerminalVisits.Call(book, m_Trains[s.Line], s.AtEdge ? null : r.Work, r.Line, s.Index, here, other, s.Next, s.Train, s.Stock, 0);
                        (s.Train, s.Stock, s.Standing) = (v.Train, v.Stock, true);
                        s.Next += (ulong)v.Seconds * SimConstants.TicksPerSecond;
                        continue;
                    }

                    TerminalVisits.LoadLate(book, m_Trains[s.Line], r.Line, s.Index, here, other, s.Next, s.Train, ref s.Stock);
                    s.Standing = false;
                    s.AtEdge = !s.AtEdge;
                    s.Next += UnderWay;
                }
            }
        }

        [Test]
        public void ASavedTownWithParcelsGoesOnAlikeAndLosesNothing()
        {
            using ModPackage germany = ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany"));
            AssetCatalog catalog = AssetCatalog.Build(new[] { germany }, new List<string>());
            var one = new MailTown(catalog);
            for (int h = 0; h < 2_000 && (h < 24 || one.MailAboardKg == 0); h++) one.Run(1);
            Assert.That(one.MailAboardKg, Is.GreaterThan(0), "saved with parcels on a train");
            one.CheckNothingLost();
            byte[] half = one.Save();
            var two = new MailTown(catalog, new BinaryReader(new MemoryStream(half)));
            Assert.That(two.Save(), Is.EqualTo(half));
            two.CheckNothingLost();
            for (int day = 0; day < 40; day++)
            {
                one.Run(24);
                two.Run(24);
                Assert.That(two.Save(), Is.EqualTo(one.Save()), $"day {day}");
                one.CheckNothingLost();
            }

            var bySort = one.City.Carrier.Sent.ToLookup(s => s.Terminal == 12);
            Assert.That(bySort[true].All(s => s.Stock == StockClass.Parcels) && bySort[false].All(s => s.Stock != StockClass.Parcels), Is.True);
            Assert.That(bySort[true].Sum(s => s.MassKg), Is.GreaterThan(26_000), "more than the platform holds: it came and went");
        }
    }
}
