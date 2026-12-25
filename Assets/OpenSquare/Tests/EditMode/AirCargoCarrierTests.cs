using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>The game's own carrier with air cargo (issue #1421): lorries to and from an airport's truck docks, over a save too, and no part of a shipment lost or counted twice. Needs Unity.</summary>
    public class AirCargoCarrierTests
    {
        static readonly MapPoint Link = new MapPoint(3, 50), Firm = new MapPoint(197, 150);

        TrafficNetwork m_Network;
        AirportBook m_Airports;

        [SetUp]
        public void SetUp()
        {
            AerodromeRules.Set(null, null);
            m_Network = GridNetwork.Build(new GridNetwork.Options { FourWayControl = IntersectionControl.Signal });
            m_Airports = AirFreightBookTests.City(out _, AirportPartKind.BondedZone);
        }

        static Shipment Shipment(long id, bool import)
        {
            var by = new AirCargoLoad { [AirTreatment.General] = 600, [AirTreatment.Express] = 300 };
            return new Shipment
            {
                Id = id, FromFirm = import ? -1 : 5, ToFirm = import ? 5 : -1, LinkId = 3 << 20, MassKg = 900, From = import ? Link : Firm, To = import ? Firm : Link,
                Mode = TransportMode.Air, Terminal = 1, ByAir = by,
            };
        }

        static AirFlight Flight(long plane, long kg) => new AirFlight { PlaneId = plane, Airport = 1, HoldKg = kg, StandsFor = 1 };

        TrafficFreightCarrier Loaded(TrafficFreightCarrier carrier, ref TrafficSim sim, System.Func<ulong> tick)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            sim.WriteState(w);
            carrier.WriteState(w, sim);
            carrier.WriteAir(w);
            ms.Position = 0;
            var r = new BinaryReader(ms);
            TrafficSim back = TrafficSim.ReadState(r, m_Network);
            sim = back;
            var loaded = new TrafficFreightCarrier(() => back, tick);
            loaded.ReadState(r, back);
            loaded.ReadAir(r);
            return loaded;
        }

        static void Run(TrafficFreightCarrier carrier, TrafficSim sim, ref ulong tick, List<long> delivered, System.Func<bool> until)
        {
            ulong end = tick + 60 * 60 * SimConstants.TicksPerSecond;
            while (!until() && tick < end)
            {
                sim.Step(++tick);
                carrier.CollectDelivered(0, delivered);
            }
        }

        [Test]
        public void AnImportInTwoPartsArrivesOnceWhenBothPlanesHaveLanded()
        {
            var sim = new TrafficSim(m_Network);
            ulong tick = 0;
            var carrier = new TrafficFreightCarrier(() => sim, () => tick);
            carrier.Air.Refresh(m_Airports, null, 800);
            carrier.Dispatch(Shipment(7, true));
            carrier.Air.Board(Flight(1, 500), true);
            carrier = Loaded(carrier, ref sim, () => tick);
            var delivered = new List<long>();
            carrier.Air.Unload(Flight(1, 500));
            TrafficFreightCarrier c = carrier;
            Run(c, sim, ref tick, delivered, () => c.TrucksOnTheRoad == 0 && tick > 100);
            Assert.That(delivered, Is.Empty, "400 kg are still to come");
            c.Air.Board(Flight(2, 500), true);
            c.Air.Unload(Flight(2, 500));
            Run(c, sim, ref tick, delivered, () => delivered.Count > 0);
            Assert.That(delivered, Is.EqualTo(new[] { 7L }));
        }

        [Test]
        public void AnExportGoesByLorryToTheDocksAndIsDeliveredWhenItsPlanesHaveLeft()
        {
            var sim = new TrafficSim(m_Network);
            ulong tick = 0;
            var carrier = new TrafficFreightCarrier(() => sim, () => tick);
            carrier.Air.Refresh(m_Airports, null, 800);
            carrier.Dispatch(Shipment(8, false));
            carrier = Loaded(carrier, ref sim, () => tick);
            TrafficFreightCarrier c = carrier;
            var delivered = new List<long>();
            Run(c, sim, ref tick, delivered, () => c.Air.Waiting(1, false, AirCargoOffer.Belly).TotalKg == 900);
            Assert.That(c.Air.Waiting(1, false, AirCargoOffer.Belly)[AirTreatment.Express], Is.EqualTo(300));
            Assert.That(c.Air.Landside.LorryAgents.Count(), Is.EqualTo(0));
            Assert.That(delivered, Is.Empty);
            c.Air.Board(Flight(3, 5_000), false);
            c = Loaded(c, ref sim, () => tick);
            c.Air.Depart(Flight(3, 5_000));
            c.CollectDelivered(0, delivered);
            Assert.That(delivered, Is.EqualTo(new[] { 8L }));
        }

        /// <summary>The planes may step before the traffic does: on a loaded game's first tick they must find its goods, not no trade or another game's.</summary>
        [Test]
        public void ALoadedGamesPlanesFindItsGoodsBeforeTheTrafficHasStepped()
        {
            var sections = new List<SaveSection> { new AirFreightSaveSection() };
            using var a = new World("air cargo, saved");
            using var b = new World("air cargo, loaded");
            try
            {
                AirFreightBook book = a.CreateSystemManaged<TrafficSystem>().Freight.Air;
                book.Refresh(m_Airports, null, 800);
                book.ConsignImport(Shipment(7, true), null);
                List<SaveChunk> saved = WorldSaver.Capture(a.EntityManager, sections, new List<string>());
                AirFreightBook loaded = b.CreateSystemManaged<TrafficSystem>().Freight.Air;
                AirFreight.Current = null;
                WorldSaver.Restore(b.EntityManager, saved, sections, new List<string>());
                Assert.That(AirFreight.Current, Is.SameAs(loaded));
                Assert.That(AirFreight.Current.Waiting(1, true, AirCargoOffer.Belly).TotalKg, Is.EqualTo(900));

                AirFreight.Current = null;
                WorldSaver.Restore(b.EntityManager, new List<SaveChunk>(), sections, new List<string>());
                Assert.That(AirFreight.Current, Is.SameAs(loaded), "a save without the section");
                Assert.That(loaded.WaitingGoods, Is.Empty);
            }
            finally
            {
                AirFreight.Current = null;
                EconomySession.Services.Air = null;
            }
        }

        [Test]
        public void ByAirWithoutAShedIsTheEstimateItAlwaysWas()
        {
            ulong tick = 0;
            var carrier = new TrafficFreightCarrier(() => null, () => tick);
            Shipment s = Shipment(9, true);
            s.ByAir = null;
            s.Terminal = 0;
            carrier.Dispatch(s);
            tick = (ulong)(TrafficFreightCarrier.EstimateSeconds(s.From, s.To, TransportMode.Air) * SimConstants.TicksPerSecond) + 1;
            var delivered = new List<long>();
            carrier.CollectDelivered(0, delivered);
            Assert.That(delivered, Is.EqualTo(new[] { 9L }));
            Assert.That(carrier.Air.WaitingGoods, Is.Empty);
        }
    }
}
