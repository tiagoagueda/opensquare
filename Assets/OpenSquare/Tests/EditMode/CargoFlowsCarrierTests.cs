using System.Collections.Generic;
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
            FreightPlaceRules.Set(AllKinds());
            m_Sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options { FourWayControl = IntersectionControl.Signal }));
            m_Tick = 0;
            m_Carrier = new TrafficFreightCarrier(() => m_Sim, () => m_Tick);
        }

        [TearDown]
        public void TearDown() => ResetRules();

        List<CargoLorry> Lorries()
        {
            var list = new List<CargoLorry>();
            m_Carrier.AddLorries(list);
            return list;
        }

        HashSet<long> Arriving()
        {
            var set = new HashSet<long>();
            m_Carrier.AddArriving(set);
            return set;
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

            var delivered = new List<long>();
            while (Lorries().Count > 0 && m_Tick < 60 * 60 * SimConstants.TicksPerSecond) m_Sim.Step(++m_Tick);
            Assert.That(Lorries(), Is.Empty);
            Assert.That(Arriving(), Is.EqualTo(new[] { 7L }), "being unloaded: it needs no route");
            while (delivered.Count == 0 && m_Tick < 90 * 60 * SimConstants.TicksPerSecond)
            {
                m_Sim.Step(++m_Tick);
                m_Carrier.CollectDelivered(0, delivered);
            }

            Assert.That(delivered, Is.EqualTo(new[] { 7L }));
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
