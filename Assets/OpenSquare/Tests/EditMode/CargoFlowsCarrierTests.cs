using System;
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
    /// <summary>What the game's own carrier tells the goods lens (#1358): which lorry and which freight service has each shipment, and which are only being unloaded.</summary>
    public class CargoFlowsCarrierTests
    {
        const long Key = 11, Edge = 1_001;
        const int Line = 1;
        static readonly MapPoint Link = new MapPoint(-4_000, 0), Gate = new MapPoint(3, 50), Firm = new MapPoint(197, 150);

        TrafficSim m_Sim;
        TrafficFreightCarrier m_Carrier;
        ulong m_Tick;

        [SetUp]
        public void SetUp()
        {
            EconomySession.Reset(); // no economy: each firm has one yard bay, and a place that is no firm's is served from the kerb
            FreightPlaceRules.Set(AllKinds());
            m_Sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options { FourWayControl = IntersectionControl.Signal }));
            m_Tick = 0;
            m_Carrier = new TrafficFreightCarrier(() => m_Sim, () => m_Tick);
        }

        [TearDown]
        public void TearDown()
        {
            ResetRules();
            EconomySession.Reset();
        }

        List<CargoLorry> Lorries() => Lorries(m_Carrier);

        static List<CargoLorry> Lorries(TrafficFreightCarrier carrier)
        {
            var list = new List<CargoLorry>();
            carrier.AddLorries(list);
            return list;
        }

        HashSet<long> Arriving() => Arriving(m_Carrier);

        static HashSet<long> Arriving(TrafficFreightCarrier carrier)
        {
            var set = new HashSet<long>();
            carrier.AddArriving(set);
            return set;
        }

        static ulong Minutes(float minutes) => (ulong)(minutes * 60 * SimConstants.TicksPerSecond);

        /// <summary>Drives on until <paramref name="done"/>, and says how it stands if that takes longer than it may.</summary>
        void DriveUntil(Func<bool> done, float minutes, string what)
        {
            ulong last = Minutes(minutes);
            while (!done() && m_Tick < last) m_Sim.Step(++m_Tick);
            Assert.That(done(), Is.True, $"{what} within {minutes} minutes: {Lorries().Count} lorries under way, {m_Carrier.TrucksOnTheRoad} with goods");
        }

        /// <summary>Collects once a second, as the economy would, until the goods are delivered.</summary>
        void DriveUntilDelivered(long shipment, float minutes)
        {
            var delivered = new List<long>();
            DriveUntil(() =>
            {
                if (m_Tick % SimConstants.TicksPerSecond == 0) m_Carrier.CollectDelivered(0, delivered);
                return delivered.Count > 0;
            }, minutes, "delivered");
            Assert.That(delivered, Is.EqualTo(new[] { shipment }));
        }

        [Test]
        public void ALorryIsKnownWithItsRouteUntilItUnloads()
        {
            m_Carrier.Dispatch(new Shipment { Id = 7, FromFirm = 4, ToFirm = 5, LinkId = -1, MassKg = 40_000, From = Gate, To = Firm, Mode = TransportMode.Road });
            List<CargoLorry> lorries = Lorries();
            Assert.That(lorries, Is.Not.Empty);
            Assert.That(lorries.Sum(l => l.MassKg), Is.EqualTo(40_000));
            Assert.That(lorries.Select(l => l.Shipment).Distinct(), Is.EqualTo(new[] { 7L }));
            Assert.That(lorries.Select(l => l.Agent), Is.Ordered);
            foreach (CargoLorry l in lorries) Assert.That(m_Sim.Agents[l.Agent].Route.Steps, Is.Not.Empty, "where its band goes");
            Assert.That(Arriving(), Is.Empty);

            // 25 t and 15 t, one after the other at the seller's one bay (Deliveries.HandlingSeconds): 72.5 minutes, then 47.5 more.
            Assert.That(lorries.Count, Is.EqualTo(2));
            ulong first = m_Sim.Agents[lorries[0].Agent].DepartTick, second = m_Sim.Agents[lorries[1].Agent].DepartTick;
            Assert.That(first, Is.EqualTo(Minutes(72.5f)));
            Assert.That(second, Is.EqualTo(Minutes(120f)));
            DriveUntil(() => m_Tick == first - 1, 73, "just before the first sets off");
            Assert.That(Lorries().Count, Is.EqualTo(2), "a lorry being loaded has its band already");

            // The first is there long before the second is loaded: its goods arrive while the other's are still to go.
            DriveUntil(() => Lorries().Count < 2, 100, "the first there");
            Assert.That(Lorries().Single().Agent, Is.EqualTo(lorries[1].Agent));
            Assert.That(Lorries().Single().MassKg, Is.EqualTo(15_000));
            Assert.That(Arriving(), Is.EqualTo(new[] { 7L }), "the first is being unloaded");

            DriveUntil(() => Lorries().Count == 0, 150, "both there");
            Assert.That(m_Tick, Is.GreaterThan(second));
            Assert.That(Arriving(), Is.EqualTo(new[] { 7L }), "being unloaded: it needs no route");
            DriveUntilDelivered(7, 240);
            Assert.That(Arriving(), Is.Empty);
        }

        [Test]
        public void AVanUnloadingInItsLaneIsThereAlready()
        {
            // Not a firm's place: it unloads from the kerb, standing in its lane, and its trip is not over until that is done (#182).
            m_Carrier.Dispatch(new Shipment { Id = 6, FromFirm = 4, ToFirm = -1, LinkId = -1, MassKg = 900, From = Gate, To = Firm, Mode = TransportMode.Road });
            int van = Lorries().Single().Agent;
            DriveUntil(() => m_Sim.Agents[van].Standing, 60, "at the kerb");
            Assert.That(m_Carrier.TrucksOnTheRoad, Is.EqualTo(1), "it stands in the street, its goods aboard");
            Assert.That(Lorries(), Is.Empty, "but it needs no route any more, as a lorry at a bay");
            Assert.That(Arriving(), Is.EqualTo(new[] { 6L }));

            // A game saved now and loaded says the same.
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            m_Sim.WriteState(w);
            m_Carrier.WriteState(w, m_Sim);
            ms.Position = 0;
            var r = new BinaryReader(ms);
            TrafficSim back = TrafficSim.ReadState(r, m_Sim.Network);
            var loaded = new TrafficFreightCarrier(() => back, () => m_Tick);
            loaded.ReadState(r, back);
            Assert.That(loaded.TrucksOnTheRoad, Is.EqualTo(1));
            Assert.That(Lorries(loaded), Is.Empty);
            Assert.That(Arriving(loaded), Is.EqualTo(new[] { 6L }));

            DriveUntilDelivered(6, 90);
            Assert.That(Arriving(), Is.Empty);
        }

        [Test]
        public void GoodsNoRoadReachesAreOnAWayNobodyKnows()
        {
            m_Carrier.Dispatch(new Shipment { Id = 8, FromFirm = 4, ToFirm = 5, LinkId = -1, MassKg = 900, From = new MapPoint(90_000, 90_000), To = Firm, Mode = TransportMode.Road });
            Assert.That(m_Carrier.Stats.Estimated, Is.EqualTo(1));
            Assert.That(Lorries(), Is.Empty);
            Assert.That(Arriving(), Is.Empty, "the lens draws its straight line");
        }

        [Test]
        public void GoodsForATrainAreItsServicesFromTheSellersDoor()
        {
            TerminalModel work = Terminal(Key, Gate, 410f, Place(LoadingPlaceKind.ContainerPad));
            m_Carrier.Rail.SetRoutes(new[] { new FreightRoute { Line = Line, YardKey = Key, Yard = Gate, EdgeKey = Edge, Edge = Link, Trains = 2, LorryGates = 1, Work = work } });
            m_Carrier.Dispatch(new Shipment { Id = 9, FromFirm = 5, ToFirm = -1, LinkId = 1, MassKg = 900, From = Firm, To = Link, Mode = TransportMode.Rail, Terminal = Key, Stock = StockClass.Box });
            var going = new List<CargoByTrain>();
            m_Carrier.AddByTrain(going);
            Assert.That(going.Select(g => (g.Line, g.Shipment, g.MassKg)), Is.EqualTo(new[] { (Line, 9L, 900L) }));
            Assert.That(Lorries().Single().Shipment, Is.EqualTo(9), "and its lorry to the yard is a lorry");
        }
    }
}
