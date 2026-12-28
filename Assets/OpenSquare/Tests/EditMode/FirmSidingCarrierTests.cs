using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>The game's own carrier at a firm's siding (#1363): no lorry drives for its goods, but one does when the buyer has moved or the siding goes, and each shipment arrives once.</summary>
    public class FirmSidingCarrierTests
    {
        const long Key = 11, Edge = 1_001;
        const int Line = 1, Premises = 3;
        static readonly MapPoint Link = new MapPoint(-4_000, 0), At = new MapPoint(190, 150), Firm = new MapPoint(197, 150);

        TrafficFreightCarrier m_Carrier;
        TrafficSim m_Sim;
        TerminalModel m_Work;
        ulong m_Tick;

        [SetUp]
        public void SetUp()
        {
            FreightPlaceRules.Set(AllKinds());
            EconomySession.Reset();
            m_Work = Terminal(Key, At, 410f, Place(LoadingPlaceKind.ContainerPad));
            m_Work.Firm = 77;
            m_Work.FirmSite = Premises;
            m_Sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options { FourWayControl = IntersectionControl.Signal }));
            m_Tick = 0;
            m_Carrier = new TrafficFreightCarrier(() => m_Sim, () => m_Tick);
            m_Carrier.Rail.SetRoutes(new[] { Route(Line, Key, At, m_Work) });
        }

        [TearDown]
        public void TearDown()
        {
            EconomySession.Reset();
            ResetRules();
        }

        static FreightRoute Route(int line, long key, MapPoint at, TerminalModel work) =>
            new FreightRoute { Line = line, YardKey = key, Yard = at, EdgeKey = Edge, Edge = Link, Trains = 1, LorryGates = 1, Work = work };

        // A running economy with one firm, id 0, at those premises.
        static void Town(int premises)
        {
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "parts", Name = "Machine parts", Cargo = CargoClass.General, Containerised = true, WorldPriceCents = 100_00 });
            var works = new IndustryDef { Id = "works", Name = "Machine works" };
            works.Outputs.Add(new GoodRate(0, 1_000));
            catalog.Add(works);
            EconomySession.Prepare(catalog, new FixedFiscalRules());
            EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Found(works, new FirmSite { Id = premises, Position = Firm, LandUse = "industrial", FloorAreaM2 = 2_000 });
        }

        // The traffic goes on, with a train of a line at each end by turns, until a shipment is in or three hours have gone.
        List<long> RunUntilDelivered(int line, long yard)
        {
            List<long> delivered = Delivered();
            while (delivered.Count == 0 && m_Tick < 3 * 60 * 60 * SimConstants.TicksPerSecond)
            {
                m_Sim.Step(++m_Tick);
                if (m_Tick % 600 == 0)
                {
                    long here = m_Tick % 1_200 == 0 ? yard : Edge;
                    m_Carrier.Rail.Unload(line, 0, here, m_Tick);
                    m_Carrier.Rail.Load(line, 0, here, m_Tick, RailFreight.TrainKg);
                }

                delivered.AddRange(Delivered());
            }

            return delivered;
        }

        List<long> Delivered()
        {
            var delivered = new List<long>();
            m_Carrier.CollectDelivered(0, delivered);
            return delivered;
        }

        [Test]
        public void ItsGoodsGoOutWithoutALorry()
        {
            m_Carrier.Dispatch(new Shipment { Id = 8, FromFirm = 5, ToFirm = -1, LinkId = 1, MassKg = 900, From = Firm, To = Link, Mode = TransportMode.Rail, Terminal = Key, Stock = StockClass.Box });
            Assert.That(m_Carrier.Rail.LorryAgents, Is.Empty);
            Assert.That(m_Carrier.TrucksOnTheRoad, Is.Zero);
            Assert.That(m_Carrier.Rail.Waiting.Single().AtSiding, Is.True);
            Assert.That(m_Carrier.Rail.Load(Line, 0, Key, m_Tick, RailFreight.TrainKg), Is.EqualTo(900), "ready at once");
            m_Carrier.Rail.Unload(Line, 0, Edge, m_Tick);
            Assert.That(Delivered(), Is.EqualTo(new[] { 8L }));
        }

        [Test]
        public void ItsGoodsComeInWithoutALorry()
        {
            m_Carrier.Dispatch(new Shipment { Id = 7, FromFirm = -1, ToFirm = 5, LinkId = 1, MassKg = 900, From = Link, To = Firm, Mode = TransportMode.Rail, Terminal = Key, Stock = StockClass.Box });
            m_Carrier.Rail.Load(Line, 0, Edge, m_Tick, RailFreight.TrainKg);
            m_Carrier.Rail.Unload(Line, 0, Key, m_Tick);
            Assert.That(Delivered(), Is.EqualTo(new[] { 7L }), "at its door as the train is unloaded");
            Assert.That(m_Carrier.TrucksOnTheRoad, Is.Zero);
        }

        [Test]
        public void GoodsForAFirmThatMovedGoOnByLorry()
        {
            Town(Premises + 1);
            m_Carrier.Dispatch(new Shipment { Id = 7, FromFirm = -1, ToFirm = 0, LinkId = 1, MassKg = 60_000, From = Link, To = Firm, Mode = TransportMode.Rail, Terminal = Key, Stock = StockClass.Box });
            m_Carrier.Rail.Load(Line, 0, Edge, m_Tick, RailFreight.TrainKg);
            m_Carrier.Rail.Unload(Line, 0, Key, m_Tick);
            Assert.That(Delivered(), Is.Empty);
            Assert.That(m_Carrier.TrucksOnTheRoad, Is.GreaterThan(1), "more than one lorry's load");
            Assert.That(RunUntilDelivered(Line, Key), Is.EqualTo(new[] { 7L }), "once, with the last lorry");
            Assert.That(m_Carrier.TrucksOnTheRoad, Is.Zero);
        }

        [Test]
        public void ExportsOfASidingThatWentGoByTheTerminal()
        {
            const long Gate = 12;
            const int GateLine = 2;
            Town(Premises);
            var at = new MapPoint(3, 50);
            FreightRoute other = Route(GateLine, Gate, at, Terminal(Gate, at, 410f, Place(LoadingPlaceKind.ContainerPad)));
            m_Carrier.Rail.SetRoutes(new[] { Route(Line, Key, At, m_Work), other });
            m_Carrier.Dispatch(new Shipment { Id = 8, FromFirm = 0, ToFirm = -1, LinkId = 1, MassKg = 60_000, From = Firm, To = Link, Mode = TransportMode.Rail, Terminal = Key, Stock = StockClass.Box });
            // Part of them is on the train already when the siding goes.
            Assert.That(m_Carrier.Rail.Load(Line, 0, Key, m_Tick, 20_000), Is.EqualTo(20_000));
            m_Carrier.Rail.SetRoutes(new[] { other });
            Assert.That(Delivered(), Is.Empty);
            Assert.That(m_Carrier.Rail.LorryAgents.Count(), Is.GreaterThan(1));
            Assert.That(RunUntilDelivered(GateLine, Gate), Is.EqualTo(new[] { 8L }), "once, with the last of them");
            Assert.That(m_Carrier.Rail.Waiting, Is.Empty);
            Assert.That(m_Carrier.Rail.AboardKg(GateLine, 0), Is.Zero);
            Assert.That(m_Carrier.Rail.LorryAgents, Is.Empty);
        }

        [Test]
        public void ExportsOfASidingThatWentArriveByEstimateWithoutATerminal()
        {
            Town(Premises);
            m_Carrier.Dispatch(new Shipment { Id = 9, FromFirm = 0, ToFirm = -1, LinkId = 1, MassKg = 900, From = Firm, To = Link, Mode = TransportMode.Rail, Terminal = Key, Stock = StockClass.Box });
            m_Carrier.Rail.SetRoutes(new FreightRoute[0]);
            Assert.That(Delivered(), Is.Empty, "the way takes its time");
            Assert.That(m_Carrier.TrucksOnTheRoad, Is.Zero);
            Assert.That(RunUntilDelivered(Line, Key), Is.EqualTo(new[] { 9L }));
        }

        // ---- from siding to siding (#1364) ----

        const long Seller = 12, Yard = 50;
        const int SellerLine = 2;
        static readonly MapPoint SellerAt = new MapPoint(3, 50);

        // The buyer's siding and another's, both with trains to one sorting yard.
        void WithAYard()
        {
            TerminalModel sellers = Terminal(Seller, SellerAt, 410f, Place(LoadingPlaceKind.ContainerPad));
            sellers.Firm = 78;
            sellers.FirmSite = Premises + 5;
            var yardAt = new MapPoint(100, 100);
            FreightRoute Trip(int line, long key, MapPoint at, TerminalModel work) => new FreightRoute { Line = line, YardKey = key, Yard = at, EdgeKey = Yard, Edge = yardAt, Trains = 1, Work = work, Leg = WagonloadLeg.Trip };
            m_Carrier.Rail.SetYards(new[] { new SortingYard { Key = Yard, Number = (int)Yard, At = yardAt, Open = true, WagonsPerDay = 100, TrainsHeld = 3, WagonsHeld = 90, TrainWagons = 30 } });
            m_Carrier.Rail.SetRoutes(new[] { Trip(Line, Key, At, m_Work), Trip(SellerLine, Seller, SellerAt, sellers) });
        }

        static Shipment InTown() => new Shipment
        {
            Id = 6, FromFirm = 4, ToFirm = 5, LinkId = -1, MassKg = 60_000, From = SellerAt, To = Firm, Mode = TransportMode.Rail, Terminal = Seller, ToTerminal = Key, Stock = StockClass.Box,
        };

        [Test]
        public void GoodsGoFromSidingToSidingWithoutALorry()
        {
            WithAYard();
            m_Carrier.Dispatch(InTown());
            Assert.That(m_Carrier.Rail.Waiting.Single().Between, Is.True);
            m_Carrier.Rail.Load(SellerLine, 0, Seller, m_Tick, RailFreight.TrainKg);
            m_Carrier.Rail.Unload(SellerLine, 0, Yard, m_Tick);
            Assert.That(Delivered(), Is.Empty, "at the yard");
            m_Carrier.Rail.Load(Line, 0, Yard, m_Carrier.Rail.Waiting.Single().ReadyTick, RailFreight.TrainKg);
            m_Carrier.Rail.Unload(Line, 0, Key, m_Tick);
            Assert.That(Delivered(), Is.EqualTo(new[] { 6L }));
            Assert.That(m_Carrier.TrucksOnTheRoad, Is.Zero);
        }

        [Test]
        public void TheyGoByRoadWhenTheTrainsAreGone()
        {
            // Before they were sent: the way was there as they were booked. A van's load: three lorries at one bay take longer
            // to load than RunUntilDelivered waits.
            Shipment few = InTown();
            few.MassKg = 900;
            m_Carrier.Dispatch(few);
            Assert.That(m_Carrier.Rail.Waiting, Is.Empty);
            Assert.That(m_Carrier.TrucksOnTheRoad, Is.GreaterThan(0));
            Assert.That(RunUntilDelivered(Line, Key), Is.EqualTo(new[] { 6L }));
        }
    }
}
