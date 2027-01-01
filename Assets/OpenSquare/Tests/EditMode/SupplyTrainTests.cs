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
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A drawn goods train that stands for as many as the calendar runs faster than the trains (#1694): what it takes, how long it
    /// is worked, how it is drawn, and whether the firms that wait for it can go on working.
    /// </summary>
    public class SupplyTrainTests
    {
        const int Line = 1 << 24, Month = 720;
        const long Yard = 1, Edge = 2;
        static readonly MapPoint YardAt = new MapPoint(0, 0), EdgeAt = new MapPoint(5_000, 0);

        ModPackage m_Germany;
        AssetCatalog m_Catalog;
        TerminalModel m_Terminal;
        TerminalTrains m_Trains;
        RailFreightBook m_Book;

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            FreightPlaceRules.Set(AllKinds());
            m_Germany = ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany"));
            m_Catalog = AssetCatalog.Build(new[] { m_Germany }, new List<string>());
            m_Terminal = Terminal(Yard, YardAt, 410f, Place(LoadingPlaceKind.ContainerPad, 2), Place(LoadingPlaceKind.BulkPit), Place(LoadingPlaceKind.BulkLoader));
            m_Trains = TerminalTrains.Of(m_Catalog, new YardTrack(RailRules.StandardGaugeMm, false, false), m_Terminal, null, null, null);
            m_Book = new RailFreightBook();
            m_Book.SetRoutes(new[] { new FreightRoute { Line = Line, YardKey = Yard, Yard = YardAt, EdgeKey = Edge, Edge = EdgeAt, Trains = 2 } });
        }

        [TearDown]
        public void TearDown()
        {
            ResetRules();
            FreightTrains.Clear();
            m_Germany?.Dispose();
        }

        void Wait(long at, StockClass stock, long kg) =>
            m_Book.Consign(new Consignment { Line = Line, BoardKey = at, AlightKey = at == Yard ? Edge : Yard, Stock = stock, Cargo = CargoClass.General, MassKg = kg, ToFirm = at == Edge ? 1 : -1 });

        TerminalVisit At(long key, ulong tick, TransitVehicleType train, StockClass stock, int real, int pace) =>
            TerminalVisits.Call(m_Book, m_Trains, key == Yard ? m_Terminal : null, Line, 0, key, key == Yard ? Edge : Yard, tick, train, stock, 0, real, pace);

        [Test]
        public void ItTakesWhatAsManyTrainsWouldEachClassInItsOwn()
        {
            long full = FreightTrains.CargoKg(m_Trains.Train(StockClass.Bulk));
            Wait(Edge, StockClass.Bulk, 3 * full);
            Wait(Edge, StockClass.Box, 50_000);
            TerminalVisit one = At(Edge, 0, m_Trains.Default, StockClass.Box, 1, 1);
            Assert.That((one.RealTrains, m_Book.AboardKg(Line, 0)), Is.EqualTo((1, full)));

            SetUp();
            Wait(Edge, StockClass.Bulk, 3 * full);
            Wait(Edge, StockClass.Box, 50_000);
            TerminalVisit many = At(Edge, 0, m_Trains.Default, StockClass.Box, 1, Month);
            Assert.That((many.RealTrains, many.Stock), Is.EqualTo((Month, StockClass.Bulk)), "drawn as one of those with the most goods");
            Assert.That(m_Book.AboardKg(Line, 0), Is.EqualTo(3 * full + 50_000));
            Assert.That(m_Book.Waiting, Is.Empty);
            Assert.That(TerminalVisits.DrawnKg(m_Book, m_Trains, Line, 0, many.Train, many.RealTrains), Is.EqualTo(full), "full as each of the three is");
            Assert.That(many.Call.AfterKg, Is.EqualTo(full));
        }

        [Test]
        public void ItTakesNoMoreThanItsRealTrainsHold()
        {
            long bulk = FreightTrains.CargoKg(m_Trains.Train(StockClass.Bulk));
            Wait(Edge, StockClass.Bulk, 10 * bulk);
            Wait(Edge, StockClass.Box, 9_000);
            TerminalVisit v = At(Edge, 0, m_Trains.Default, StockClass.Box, 1, 4);
            Assert.That((v.Stock, m_Book.AboardKg(Line, 0)), Is.EqualTo((StockClass.Bulk, 4 * bulk)));

            SetUp();
            Wait(Edge, StockClass.Bulk, 2 * bulk + 1);
            Wait(Edge, StockClass.Box, 100 * bulk);
            v = At(Edge, 0, m_Trains.Default, StockClass.Box, 1, 4);
            Assert.That(v.Stock, Is.EqualTo(StockClass.Box));
            Assert.That(m_Book.AboardKg(Line, 0), Is.EqualTo(4 * FreightTrains.CargoKg(m_Trains.Train(StockClass.Box))), "none is left for the bulk goods");
        }

        [Test]
        public void ItIsWorkedAsFastAsTheCalendarRuns()
        {
            TransitVehicleType bulk = m_Trains.Train(StockClass.Bulk);
            Wait(Edge, StockClass.Bulk, 720_000);
            TerminalVisit v = At(Edge, 0, bulk, StockClass.Bulk, 1, Month);
            TerminalVisit home = At(Yard, 1_000, v.Train, v.Stock, v.RealTrains, Month);
            Assert.That(home.Seconds, Is.EqualTo(TerminalCalls.OffSeconds(m_Terminal, StockClass.Bulk, bulk, 1_000)), "the shunting, and a train's share of the goods");
            Assert.That(m_Book.AboardKg(Line, 0), Is.Zero);
            Assert.That(home.Call.OffKg, Is.EqualTo(home.Call.BeforeKg).And.GreaterThan(1_000), "but drawn as full as a real one");
        }

        [Test]
        public void AfterThePaceChangesALoadedTrainStandsForAsManyAsBefore()
        {
            Wait(Edge, StockClass.Bulk, 720_000);
            TerminalVisit v = At(Edge, 0, m_Trains.Default, StockClass.Box, 1, Month);
            TerminalVisit same = At(Edge, 10, v.Train, v.Stock, v.RealTrains, 24);
            Assert.That(same.RealTrains, Is.EqualTo(Month), "its goods are still aboard");
            TerminalVisit home = At(Yard, 1_000, same.Train, same.Stock, same.RealTrains, 24);
            Assert.That(home.RealTrains, Is.EqualTo(24));
            Wait(Yard, StockClass.Bulk, 5_000);
            Assert.That(At(Yard, 2_000, home.Train, home.Stock, home.RealTrains, 1).RealTrains, Is.EqualTo(1));
        }

        [Test]
        public void LateGoodsGoWithItToo()
        {
            StockClass stock = StockClass.Box;
            Wait(Yard, StockClass.Bulk, 1_000);
            Assert.That(TerminalVisits.LoadLate(m_Book, m_Trains, Line, 0, Yard, Edge, 5, m_Trains.Default, ref stock, Month), Is.Zero, "an empty train of other wagons");
            Wait(Yard, StockClass.Box, 2_000);
            Assert.That(TerminalVisits.LoadLate(m_Book, m_Trains, Line, 0, Yard, Edge, 5, m_Trains.Default, ref stock, Month), Is.EqualTo(3_000));
            Assert.That(stock, Is.EqualTo(StockClass.Box));
        }

        [Test]
        public void AnOldYardsTrainTakesAsMuchMore()
        {
            Wait(Yard, StockClass.Box, 5_000_000);
            Assert.That(TerminalVisits.LoadOld(m_Book, Line, 0, Yard, 1, RailFreight.Train, null, 4), Is.EqualTo(4 * RailFreight.TrainKg));
            Assert.That(TerminalVisits.DrawnKg(m_Book, null, Line, 0, RailFreight.Train, 4), Is.EqualTo(RailFreight.TrainKg));
        }

        // The share of its need a firm had, once goods of its first long orders were there from every train.
        static Dictionary<string, double> Supplied(TankTown town, string[] goods)
        {
            const int warm = 120, days = 90;
            long Used(string id)
            {
                Firm f = town.Buyer(id);
                int good = town.Goods.GoodIndex(id, "test");
                long bought = town.Carrier.Sent.Where(s => s.ToFirm == f.Id).Sum(s => s.QuantityMu);
                return bought - f.Stock[good] - f.InTransit[good];
            }

            town.Hours(warm * 24);
            Dictionary<string, long> before = goods.ToDictionary(g => g, Used);
            town.Hours(days * 24);
            town.CheckNothingLost();
            return goods.ToDictionary(g => g, g => (Used(g) - before[g]) * (double)town.Goods.Good(g).MassKgPerUnit / 1_000 / (20_000.0 * days));
        }

        [Test]
        public void AMonthAnHourFirmsHaveWhatTheyNeed()
        {
            string[] goods = { "grain", "textiles" };
            FreightRoute way = FreightCity.Route(1, FreightCity.NearEnd, m_Terminal);
            long metres = FreightCity.NearEnd.DistanceTo(m_Terminal.Gate);
            int beyond = OutsideLinks.OutsideSeconds(TransitMode.Freight, RailFreight.OutsideKm);
            TankTown Town(int pace)
            {
                var town = new TankTown(m_Catalog, m_Terminal, new string[0], goods, null, pace, true);
                town.RunTrains((int)(metres * 1.25 / 15), beyond, RollingRoadLines.HeadwaySeconds(TankTown.Trains, metres, beyond, 40 * 60));
                return town;
            }

            // Never short while the railway runs; and once nothing more comes and the shelves are bare, as short a day at every pace.
            // The last goods are on the way for as long as the days they were ordered ahead.
            const int Running = 150, Cut = 90, Last = 20;
            double ShortADay(int pace)
            {
                TankTown town = Town(pace);
                int[] index = goods.Select(g => town.Goods.GoodIndex(g, "test")).ToArray();
                long total = 0, seen = 0;
                void Days(int days)
                {
                    for (int h = 0; h < days * 24; h++)
                    {
                        long month = Core.Calendar.GameCalendar.MonthNumber(town.World.NowMs);
                        town.Hours(1);
                        long now = index.Sum(g => town.World.GoodsThisMonth[g].UnmetMu);
                        total += Core.Calendar.GameCalendar.MonthNumber(town.World.NowMs) == month ? now - seen : now;
                        seen = now;
                    }
                }

                Days(Running);
                Assert.That(total, Is.Zero, $"pace {pace}: a railway that runs is no shortage");
                town.CutOff();
                Days(Cut - Last);
                long before = total;
                Days(Last);
                return (total - before) / (double)Last;
            }

            Dictionary<string, double> asOne = Supplied(Town(1), goods), asMany = Supplied(Town(Month), goods);
            TestContext.WriteLine($"{DeliveryTimes.RailDays(way, way.Yard, Month)} days on the way; as one {string.Join(", ", asOne)}; as many {string.Join(", ", asMany)}");
            foreach (string g in goods)
            {
                Assert.That(asMany[g], Is.GreaterThan(0.9), g);
                Assert.That(asOne[g], Is.LessThan(asMany[g]), g);
            }

            double oneShort = ShortADay(1), manyShort = ShortADay(Month);
            TestContext.WriteLine($"short a day once cut off: as one {oneShort}, as many {manyShort}");
            Assert.That(oneShort, Is.GreaterThan(0));
            Assert.That(manyShort, Is.EqualTo(oneShort).Within(10).Percent);
        }
    }
}
