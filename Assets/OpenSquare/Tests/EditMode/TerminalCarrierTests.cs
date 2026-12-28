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
    /// <summary>The game's own carrier at a drawn terminal (#1363): what its lorries are still loading counts as stock, over a save too, and none is stranded.</summary>
    public class TerminalCarrierTests
    {
        const long Key = 11, Edge = 1_001;
        const int Line = 1;
        static readonly MapPoint Link = new MapPoint(-4_000, 0), Gate = new MapPoint(3, 50), Firm = new MapPoint(197, 150);

        TrafficNetwork m_Network;
        TerminalModel m_Work;

        [SetUp]
        public void SetUp()
        {
            FreightPlaceRules.Set(AllKinds());
            m_Network = GridNetwork.Build(new GridNetwork.Options { FourWayControl = IntersectionControl.Signal });
            m_Work = Terminal(Key, Gate, 410f, Place(LoadingPlaceKind.ContainerPad));
        }

        [TearDown]
        public void TearDown() => ResetRules();

        FreightRoute Route() => new FreightRoute { Line = Line, YardKey = Key, Yard = Gate, EdgeKey = Edge, Edge = Link, Trains = 2, LorryGates = 1, Work = m_Work };

        (long kg, long onTheWay) At(TrafficFreightCarrier carrier, ulong tick)
        {
            var uses = new List<TerminalUse>();
            carrier.Rooms.Uses(m_Work, tick, uses);
            return (uses.Sum(u => u.Kg), uses.Sum(u => u.OnTheWayKg));
        }

        [Test]
        public void ImportsStillLoadingAtTheGateCountAsStockAfterALoad()
        {
            var sim = new TrafficSim(m_Network);
            ulong tick = 0;
            var carrier = new TrafficFreightCarrier(() => sim, () => tick);
            carrier.Rail.SetRoutes(new[] { Route() });
            carrier.Dispatch(new Shipment { Id = 7, FromFirm = -1, ToFirm = 5, LinkId = 1, MassKg = 900, From = Link, To = Firm, Mode = TransportMode.Rail, Terminal = Key, Stock = StockClass.Box });
            Assert.That(At(carrier, tick), Is.EqualTo((0L, 900L)), "coming by train");
            carrier.Rail.Load(Line, 0, Edge, tick, RailFreight.TrainKg);
            carrier.Rail.Unload(Line, 0, Key, tick);
            var delivered = new List<long>();
            carrier.CollectDelivered(0, delivered);
            Assert.That(carrier.TrucksOnTheRoad, Is.GreaterThan(0), "a lorry loads at the gate");
            Assert.That(At(carrier, tick), Is.EqualTo((900L, 0L)), "until it leaves the goods lie there");

            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            sim.WriteState(w);
            carrier.WriteState(w, sim);
            carrier.WriteRail(w);
            ms.Position = 0;
            var r = new BinaryReader(ms);
            TrafficSim back = TrafficSim.ReadState(r, m_Network);
            var loaded = new TrafficFreightCarrier(() => back, () => tick);
            loaded.Rail.SetRoutes(new[] { Route() });
            loaded.ReadState(r, back);
            loaded.ReadRail(r, RailFreightBook.BookLayout);
            Assert.That(At(loaded, tick), Is.EqualTo((900L, 0L)), "a loaded game counts them too");

            while (delivered.Count == 0 && tick < 60 * 60 * SimConstants.TicksPerSecond)
            {
                back.Step(++tick);
                loaded.CollectDelivered(0, delivered);
            }

            Assert.That(delivered, Is.EqualTo(new[] { 7L }));
            Assert.That(At(loaded, tick), Is.EqualTo((0L, 0L)), "gone with the lorry");
        }

        [Test]
        public void ALorryToATerminalThatWentDeliversAndLeavesNothingThere()
        {
            var sim = new TrafficSim(m_Network);
            ulong tick = 0;
            var carrier = new TrafficFreightCarrier(() => sim, () => tick);
            carrier.Rail.SetRoutes(new[] { Route() });
            carrier.Dispatch(new Shipment { Id = 8, FromFirm = 5, ToFirm = -1, LinkId = 1, MassKg = 900, From = Firm, To = Link, Mode = TransportMode.Rail, Terminal = Key, Stock = StockClass.Box });
            Assert.That(carrier.Rail.LorryAgents.Count(), Is.EqualTo(1));
            Assert.That(At(carrier, tick), Is.EqualTo((0L, 900L)));
            carrier.Rail.SetRoutes(new FreightRoute[0]);
            var delivered = new List<long>();
            while (delivered.Count == 0 && tick < 60 * 60 * SimConstants.TicksPerSecond)
            {
                sim.Step(++tick);
                carrier.CollectDelivered(0, delivered);
            }

            Assert.That(delivered, Is.EqualTo(new[] { 8L }));
            Assert.That(carrier.Rail.Waiting, Is.Empty);
            Assert.That(At(carrier, tick), Is.EqualTo((0L, 0L)));
        }

        [Test]
        public void TheGamesCarrierKnowsTheGoodsOfItsTrainsAndNotOfItsShips()
        {
            var carrier = new TrafficFreightCarrier(() => null, () => 0);
            Assert.That(carrier.Rail.Goods, Is.Not.Null, "so that explosives keep their distance");
            Assert.That(carrier.Sea.Book.Goods, Is.Null, "a ship is not formed of wagons");
        }
    }
}
