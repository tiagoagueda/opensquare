using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>The game's own carrier with the calendar faster than the traffic (#1694): one buyer's goods off one train share a lorry, over a save too, and each arrives once.</summary>
    public class SupplyCarrierTests
    {
        const long Key = 11, Edge = 1_001;
        const int Line = 1, Month = 720;
        static readonly MapPoint Link = new MapPoint(-4_000, 0), Gate = new MapPoint(3, 50), Firm = new MapPoint(197, 150);

        TrafficNetwork m_Network;
        ulong m_Tick;

        [SetUp]
        public void SetUp()
        {
            FreightPlaceRules.Set(AllKinds());
            m_Network = GridNetwork.Build(new GridNetwork.Options { FourWayControl = IntersectionControl.Signal });
            m_Tick = 0;
        }

        [TearDown]
        public void TearDown() => ResetRules();

        TrafficFreightCarrier Carrier(TrafficSim sim, int pace)
        {
            var carrier = new TrafficFreightCarrier(() => sim, () => m_Tick) { Calendar = () => (m_Tick, 0, pace * 1_000 / SimConstants.TicksPerSecond) };
            carrier.Rail.SetRoutes(new[] { new FreightRoute { Line = Line, YardKey = Key, Yard = Gate, EdgeKey = Edge, Edge = Link, Trains = 2, LorryGates = 1, Work = Terminal(Key, Gate, 410f, Place(LoadingPlaceKind.ContainerPad)) } });
            return carrier;
        }

        // Two orders of firm 5 and one of firm 6 off one train.
        static void TrainIn(TrafficFreightCarrier carrier, ulong tick)
        {
            foreach ((long id, int firm, long kg) in new[] { (7L, 5, 60_000L), (8L, 6, 30_000L), (9L, 5, 40_000L) })
                carrier.Dispatch(new Shipment { Id = id, FromFirm = -1, ToFirm = firm, LinkId = 1, MassKg = kg, From = Link, To = Firm, Mode = TransportMode.Rail, Terminal = Key, Stock = StockClass.Box });
            carrier.Rail.Load(Line, 0, Edge, tick, RailFreight.TrainKg);
            carrier.Rail.Unload(Line, 0, Key, tick);
        }

        List<long> Finish(TrafficFreightCarrier carrier, TrafficSim sim, int count)
        {
            var delivered = new List<long>();
            while (delivered.Count < count && m_Tick < 60 * 60 * SimConstants.TicksPerSecond)
            {
                sim.Step(++m_Tick);
                carrier.CollectDelivered(0, delivered);
            }

            return delivered;
        }

        [Test]
        public void AMonthAnHourOneLorryBringsEverythingABuyerHasOffATrain()
        {
            var sim = new TrafficSim(m_Network);
            TrafficFreightCarrier carrier = Carrier(sim, Month);
            Assert.That(carrier.Pace, Is.EqualTo(Month));
            TrainIn(carrier, m_Tick);
            carrier.CollectDelivered(0, new List<long>());
            Assert.That(carrier.TrucksOnTheRoad, Is.EqualTo(2), "one for each buyer");
            Assert.That(carrier.LorriesStoodFor, Is.EqualTo(4 + 2));
            var lorries = new List<CargoLorry>();
            carrier.AddLorries(lorries);
            Assert.That(lorries.OrderBy(l => l.Shipment).Select(l => (l.Shipment, l.MassKg)), Is.EqualTo(new[] { (7L, 60_000L), (8L, 30_000L), (9L, 40_000L) }));
            foreach (CargoLorry l in lorries) Assert.That(carrier.Carries(l.Agent, l.Shipment), Is.True);
            Assert.That(Finish(carrier, sim, 3), Is.EquivalentTo(new[] { 7L, 8L, 9L }));
            Assert.That(Finish(carrier, sim, 0), Is.Empty);
        }

        [Test]
        public void WithTheCalendarAsSlowAsTheTrafficEachOrderHasItsOwnLorries()
        {
            var sim = new TrafficSim(m_Network);
            TrafficFreightCarrier carrier = Carrier(sim, 1);
            TrainIn(carrier, m_Tick);
            carrier.CollectDelivered(0, new List<long>());
            Assert.That(carrier.TrucksOnTheRoad, Is.EqualTo(3 + 2 + 2));
            Assert.That(carrier.LorriesStoodFor, Is.EqualTo(7));
        }

        [Test]
        public void ASharedLorryIsSavedWithItsShipments()
        {
            var sim = new TrafficSim(m_Network);
            TrafficFreightCarrier carrier = Carrier(sim, Month);
            TrainIn(carrier, m_Tick);
            carrier.CollectDelivered(0, new List<long>());
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            sim.WriteState(w);
            carrier.WriteState(w, sim);
            carrier.WriteRail(w);
            carrier.WriteSupply(w);
            ms.Position = 0;
            var r = new BinaryReader(ms);
            TrafficSim back = TrafficSim.ReadState(r, m_Network);
            TrafficFreightCarrier loaded = Carrier(back, Month);
            loaded.ReadState(r, back);
            loaded.ReadRail(r, RailFreightBook.BookLayout);
            loaded.ReadSupply(r);
            Assert.That(ms.Position, Is.EqualTo(ms.Length));
            Assert.That(Finish(loaded, back, 3), Is.EquivalentTo(new[] { 7L, 8L, 9L }));
        }

        [Test]
        public void WhatALostLorrySharedIsDeliveredAsItsOwnGoodsAre()
        {
            var sim = new TrafficSim(m_Network);
            TrafficSim now = sim;
            var carrier = new TrafficFreightCarrier(() => now, () => m_Tick) { Calendar = () => (m_Tick, 0, 24_000) };
            carrier.Rail.SetRoutes(new[] { new FreightRoute { Line = Line, YardKey = Key, Yard = Gate, EdgeKey = Edge, Edge = Link, Trains = 2, LorryGates = 1 } });
            TrainIn(carrier, m_Tick);
            var delivered = new List<long>();
            carrier.CollectDelivered(0, delivered);
            Assert.That(delivered, Is.Empty);
            now = new TrafficSim(m_Network); // not a road edit: other traffic altogether
            carrier.CollectDelivered(0, delivered);
            Assert.That(delivered, Is.EquivalentTo(new[] { 7L, 8L, 9L }));
        }
    }
}
