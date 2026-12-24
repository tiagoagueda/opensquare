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
    /// <summary>What a drawn terminal's trains are made up for at both ends of their line (#1363, <see cref="TerminalVisits"/>).</summary>
    public class EdgeTrainTests
    {
        const int Line = 1 << 24;
        const long Yard = 1, Edge = 2;
        static readonly MapPoint YardAt = new MapPoint(0, 0), EdgeAt = new MapPoint(5_000, 0);

        ModPackage m_Germany;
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
            AssetCatalog catalog = AssetCatalog.Build(new[] { m_Germany }, new List<string>());
            m_Terminal = Terminal(Yard, YardAt, 410f, Place(LoadingPlaceKind.ContainerPad, 2), Place(LoadingPlaceKind.BulkPit), Place(LoadingPlaceKind.BulkLoader));
            m_Trains = TerminalTrains.Of(catalog, new YardTrack(RailRules.StandardGaugeMm, false, false), m_Terminal, null, null, null);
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

        void Wait(long at, StockClass stock, long kg, ulong ready = 0) =>
            m_Book.Consign(new Consignment { Line = Line, BoardKey = at, AlightKey = at == Yard ? Edge : Yard, Stock = stock, Cargo = CargoClass.General, MassKg = kg, ReadyTick = ready, ToFirm = at == Edge ? 1 : -1 });

        TerminalVisit At(long key, ulong tick, TransitVehicleType train, StockClass stock) =>
            TerminalVisits.Call(m_Book, m_Trains, key == Yard ? m_Terminal : null, Line, 0, key, key == Yard ? Edge : Yard, tick, train, stock);

        [Test]
        public void ImportsComeInTheRightWagons()
        {
            Wait(Edge, StockClass.Bulk, 200_000);
            Wait(Edge, StockClass.Box, 50_000);
            TerminalVisit v = At(Edge, 0, m_Trains.Default, StockClass.Box);
            Assert.That(v.Stock, Is.EqualTo(StockClass.Bulk));
            Assert.That(v.Train.Id, Is.EqualTo(m_Trains.Train(StockClass.Bulk).Id));
            Assert.That(m_Book.AboardKg(Line, 0), Is.EqualTo(200_000));
            Assert.That(m_Book.WaitingKg(Line, Edge, StockClass.Box), Is.EqualTo(50_000), "boxes wait for a train of their own");

            TerminalVisit home = At(Yard, 1_000, v.Train, v.Stock);
            Assert.That(m_Book.AboardKg(Line, 0), Is.Zero);
            Assert.That(home.Seconds, Is.EqualTo(TerminalCalls.OffSeconds(m_Terminal, StockClass.Bulk, v.Train, 200_000)));
            Assert.That(home.Stock, Is.EqualTo(StockClass.Box), "nothing waits here: made up for the boxes at the other end");
        }

        [Test]
        public void AnEmptyCallLeavesTheTrainAsItIs()
        {
            TransitVehicleType bulk = m_Trains.Train(StockClass.Bulk);
            TerminalVisit v = At(Edge, 0, bulk, StockClass.Bulk);
            Assert.That((v.Stock, v.Train.Id, v.Seconds), Is.EqualTo((StockClass.Bulk, bulk.Id, 0)));
            Assert.That(At(Yard, 0, m_Trains.Default, StockClass.None).Stock, Is.EqualTo(StockClass.Box), "a train of an older save is for the usual goods");
        }

        [Test]
        public void ATrainWithGoodsAboardForTheOtherEndStaysAsItIs()
        {
            Wait(Edge, StockClass.Bulk, 100_000);
            TerminalVisit v = At(Edge, 0, m_Trains.Default, StockClass.Box);
            Wait(Edge, StockClass.Box, 900_000);
            TerminalVisit again = At(Edge, 10, v.Train, v.Stock);
            Assert.That(again.Stock, Is.EqualTo(StockClass.Bulk));
            Assert.That(m_Book.AboardKg(Line, 0), Is.EqualTo(100_000));
        }

        [Test]
        public void GoodsThatHaveWaitedADayGoFirst()
        {
            ulong late = (ulong)(TerminalTrains.OverdueSeconds + 10) * (ulong)SimConstants.TicksPerSecond;
            Wait(Yard, StockClass.Box, 1_000);
            Wait(Yard, StockClass.Bulk, 500_000, late - 5);
            Assert.That(At(Yard, late, m_Trains.Default, StockClass.Box).Stock, Is.EqualTo(StockClass.Box));
            Assert.That(At(Yard, late + 5, m_Trains.Default, StockClass.Box).Stock, Is.EqualTo(StockClass.Box), "it still has them aboard");
        }

        [Test]
        public void LateGoodsOfItsClassGoWithATrain()
        {
            StockClass stock = StockClass.Box;
            Wait(Yard, StockClass.Bulk, 1_000);
            Assert.That(TerminalVisits.LoadLate(m_Book, m_Trains, Line, 0, Yard, Edge, 5, m_Trains.Default, ref stock), Is.Zero, "not in container wagons");
            Assert.That(stock, Is.EqualTo(StockClass.Box));
            Wait(Yard, StockClass.Box, 2_000);
            Assert.That(TerminalVisits.LoadLate(m_Book, m_Trains, Line, 0, Yard, Edge, 5, m_Trains.Default, ref stock), Is.EqualTo(2_000));
        }

        [Test]
        public void NoGoodsAreLost()
        {
            long sent = 0;
            foreach (StockClass s in new[] { StockClass.Box, StockClass.Bulk, StockClass.Livestock, StockClass.General })
            {
                Wait(Yard, s, 700_000 + (int)s);
                Wait(Edge, s, 300_000 + (int)s);
                sent += 1_000_000 + 2 * (int)s;
            }

            TransitVehicleType train = m_Trains.Default;
            StockClass stock = StockClass.None;
            ulong tick = 0;
            for (int i = 0; i < 60; i++)
            {
                TerminalVisit v = At(i % 2 == 0 ? Yard : Edge, tick, train, stock);
                (train, stock) = (v.Train, v.Stock);
                tick += (ulong)(v.Seconds + 1_000) * (ulong)SimConstants.TicksPerSecond;
            }

            Assert.That(m_Book.WaitingKg(Line), Is.Zero, "also a class with no wagon and no place there gets away");
            Assert.That(m_Book.Stats.KgCarried + m_Book.AboardKg(Line, 0), Is.EqualTo(sent));
        }
    }
}
