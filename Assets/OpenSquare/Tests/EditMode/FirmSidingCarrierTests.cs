using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>The game's own carrier at a firm's siding (#1363): no lorry drives for its goods; and which firm a siding's building has, and so who pays.</summary>
    public class FirmSidingCarrierTests
    {
        const long Key = 11, Edge = 1_001;
        const int Line = 1;
        static readonly MapPoint Link = new MapPoint(-4_000, 0), At = new MapPoint(190, 150), Firm = new MapPoint(197, 150);

        TrafficFreightCarrier m_Carrier;
        ulong m_Tick;

        [SetUp]
        public void SetUp()
        {
            FreightPlaceRules.Set(AllKinds());
            TerminalModel work = Terminal(Key, At, 410f, Place(LoadingPlaceKind.ContainerPad));
            work.Firm = 77;
            var sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options { FourWayControl = IntersectionControl.Signal }));
            m_Tick = 0;
            m_Carrier = new TrafficFreightCarrier(() => sim, () => m_Tick);
            m_Carrier.Rail.SetRoutes(new[] { new FreightRoute { Line = Line, YardKey = Key, Yard = At, EdgeKey = Edge, Edge = Link, Trains = 1, LorryGates = 1, Work = work } });
        }

        [TearDown]
        public void TearDown() => ResetRules();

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
        public void ASitesBuildingIsKnownOnlyWhereItHasASidingAndItsFirmPays()
        {
            using var world = new World("firm sidings");
            EntityManager em = world.EntityManager;
            Entity building = em.CreateEntity(), other = em.CreateEntity(), terminal = em.CreateEntity();
            em.AddComponentData(building, new PersistentId { Value = 77 });
            em.AddComponentData(building, new FirmSiteSlot { Id = 3, FirmId = 5 });
            em.AddComponentData(other, new PersistentId { Value = 78 });
            em.AddComponentData(other, new FirmSiteSlot { Id = 4, FirmId = 6 });
            em.AddComponentData(terminal, new PersistentId { Value = 79 });
            em.AddComponentData(terminal, new FreightTerminal { Number = 1, FirmBuilding = 77 });
            m_Carrier.Rooms.Sites = into => FirmSidingCosts.Buildings(em, into);
            m_Carrier.Rooms.Refresh(0);
            Assert.That(m_Carrier.Rooms.BuildingOf(3), Is.EqualTo(77));
            Assert.That(m_Carrier.Rooms.BuildingOf(4), Is.Zero);

            Assert.That(FirmSidingCosts.PayingSite(em, building), Is.EqualTo(3));
            Assert.That(FirmSidingCosts.Bills(em, null).Single().PayingSite, Is.EqualTo(3));
            em.SetComponentData(building, new FirmSiteSlot { Id = 3, FirmId = -1 });
            Assert.That(FirmSidingCosts.PayingSite(em, building), Is.EqualTo(-1));
            Assert.That(FirmSidingCosts.Bills(em, null).Single().PayingSite, Is.EqualTo(-1));
            em.SetComponentData(terminal, new FreightTerminal { Number = 1 });
            Assert.That(FirmSidingCosts.Bills(em, null), Is.Null, "no firm's siding: nothing to share");
        }
    }
}
