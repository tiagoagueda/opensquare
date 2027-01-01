using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Loads straight by road where the calendar runs faster than the traffic (#1694, #1783, #1949): some are drawn, each for
    /// several; the others take the same bays and as long on the way, and all of it is saved. At a day an hour all is as it was.
    /// </summary>
    public class ReckonedLoadsTests
    {
        const int Day = 24, Month = 720, Quarter = 2_160;
        const int Second = SimConstants.TicksPerSecond;
        static readonly MapPoint West = new MapPoint(3, 50), East = new MapPoint(197, 150), North = new MapPoint(50, 197);

        TrafficNetwork m_Network;
        TrafficSim m_Sim;
        ulong m_Tick;
        int m_Pace;

        [SetUp]
        public void SetUp()
        {
            BusyHour.Clear();
            m_Network = GridNetwork.Build(new GridNetwork.Options());
        }

        [TearDown]
        public void TearDown() => BusyHour.Clear();

        /// <summary>A carrier on empty streets at tick 0, or on traffic of <paramref name="on"/>.</summary>
        TrafficFreightCarrier Carrier(int pace, TrafficSim on = null)
        {
            if (on == null) m_Tick = 0;
            TrafficSim sim = m_Sim = on ?? new TrafficSim(m_Network);
            m_Pace = pace;
            return new TrafficFreightCarrier(() => sim, () => m_Tick) { Calendar = () => (m_Tick, (long)m_Tick * m_Pace * 1_000 / Second, m_Pace * 1_000 / Second) };
        }

        static Shipment Road(long id, long kg, MapPoint from, MapPoint to, int seller = 1, int buyer = 2) =>
            new Shipment { Id = id, FromFirm = seller, ToFirm = buyer, LinkId = -1, MassKg = kg, From = from, To = to, Mode = TransportMode.Road };

        /// <summary>Runs until so many shipments are delivered: each with the tick its goods were there, to the tick.</summary>
        Dictionary<long, ulong> Run(TrafficFreightCarrier carrier, int count)
        {
            var at = new Dictionary<long, ulong>();
            var now = new List<long>();
            while (at.Count < count && m_Tick < 60 * 60 * 3 * Second)
            {
                m_Sim.Step(++m_Tick);
                now.Clear();
                carrier.CollectDelivered(0, now);
                foreach (long id in now) at.Add(id, m_Tick); // throws when one comes twice
            }

            Assert.That(at.Count, Is.EqualTo(count), "delivered");
            return at;
        }

        // ------------------------------------------------------------ a day an hour

        /// <summary>What <see cref="Fixed"/> gave before loads were left out, recorded from the code of then.</summary>
        const string Before = "1:182400 2:231900 3:547650 4:194100 5:383850 6:61375 7:194000 8:512700";

        /// <summary>A fixed list of shipments at a day an hour: the tick each was there, after both its bays, their queues and the drive.</summary>
        string Fixed()
        {
            TrafficFreightCarrier carrier = Carrier(Day);
            var sent = new[]
            {
                Road(1, 500, West, East), Road(2, 6_000, West, East), Road(3, 30_000, East, West, 2, 1), Road(4, 1_400, North, East, 3), Road(5, 9_000, North, West, 3, 1),
                Road(6, 200, West, North, 1, -1), Road(7, 700, East, North, 2, -1), Road(8, 52_000, West, East),
            };
            var at = new SortedDictionary<long, ulong>();
            var now = new List<long>();
            for (int next = 0; at.Count < sent.Length && m_Tick < 60 * 60 * 6 * Second;)
            {
                if (next < sent.Length && m_Tick % (40 * Second) == 0)
                {
                    carrier.Dispatch(sent[next++]);
                    Assert.That(m_Sim.Agents.All(a => a.StandsFor == 1), Is.True);
                }

                m_Sim.Step(++m_Tick);
                now.Clear();
                carrier.CollectDelivered(0, now);
                foreach (long id in now) at.Add(id, m_Tick);
            }

            Assert.That(carrier.Stats.Reckoned, Is.Zero);
            Assert.That(m_Sim.Agents.Count, Is.EqualTo(11), "a vehicle for every load");
            return string.Join(" ", at.Select(d => $"{d.Key}:{d.Value}"));
        }

        [Test]
        public void AtADayAnHourEveryLoadIsDrawnAndComesWhenItDid()
        {
            Assert.That(Fixed(), Is.EqualTo(Before));
        }

        // ------------------------------------------------------------ faster paces

        [Test]
        public void AtAMonthAnHourOneInThirtyIsDrawnAndAllAreDelivered()
        {
            TrafficFreightCarrier carrier = Carrier(Month);
            Assert.That(carrier.RoadPace, Is.EqualTo(30));
            for (int i = 1; i <= 65; i++) carrier.Dispatch(Road(i, 500, West, East));
            Assert.That(carrier.TrucksOnTheRoad, Is.EqualTo(2));
            Assert.That(m_Sim.Agents.Select(a => a.StandsFor), Is.EqualTo(new[] { 30, 30 }));
            Assert.That(carrier.LorriesStoodFor, Is.EqualTo(60L));
            Assert.That(carrier.Sampling.Undrawn(DeliveryVehicle.Van), Is.EqualTo(5L));
            Assert.That(carrier.ReckonedOnTheWay, Is.EqualTo(63));
            Assert.That(carrier.Stats.Reckoned, Is.EqualTo(63));
            Assert.That(carrier.Stats.Estimated, Is.Zero, "they have a road");
            Assert.That(carrier.Stats.Vehicles[(int)DeliveryVehicle.Van], Is.EqualTo(65), "real vans");
            var arriving = new HashSet<long>();
            carrier.AddArriving(arriving);
            Assert.That(arriving, Is.Empty, "on their way, not being unloaded");
            Assert.That(Run(carrier, 65).Keys, Is.EquivalentTo(Enumerable.Range(1, 65).Select(i => (long)i)));
            Assert.That(carrier.ReckonedOnTheWay, Is.Zero);
        }

        [Test]
        public void ABusyHoursShareAndACoarserSimulationDrawFewer()
        {
            BusyHour.Set(null, new CountryRule<int>(500));
            TrafficFreightCarrier carrier = Carrier(Day);
            for (int i = 1; i <= 8; i++) carrier.Dispatch(Road(i, 500, West, East));
            Assert.That(m_Sim.Agents.Select(a => a.StandsFor), Is.EqualTo(new[] { 2, 2, 2, 2 }));
            carrier = Carrier(Day);
            carrier.Detail = () => SimulationDetail.Reduced;
            for (int i = 1; i <= 8; i++) carrier.Dispatch(Road(i, 500, West, East));
            Assert.That(m_Sim.Agents.Select(a => a.StandsFor), Is.EqualTo(new[] { 4, 4 }));
        }

        [Test]
        public void AfterASlowerPaceTheNextDrawnStandsForThoseLeftOut()
        {
            TrafficFreightCarrier carrier = Carrier(Quarter);
            for (int i = 1; i <= 10; i++) carrier.Dispatch(Road(i, 500, West, East));
            Assert.That(carrier.TrucksOnTheRoad, Is.Zero);
            m_Pace = Day;
            carrier.Dispatch(Road(11, 500, West, East));
            carrier.Dispatch(Road(12, 500, West, East));
            Assert.That(m_Sim.Agents.Select(a => a.StandsFor), Is.EqualTo(new[] { 11, 1 }));
            Run(carrier, 12);
        }

        [Test]
        public void BaysWorkByTheCalendar()
        {
            // The same lorry at a day and at a month an hour: its two bays take a thirtieth, its drive as long.
            var kg = new DeliveryLoad { Vehicle = DeliveryVehicle.RigidLorry, MassKg = 6_000 };
            TrafficFreightCarrier day = Carrier(Day);
            day.Dispatch(Road(1, kg.MassKg, West, East));
            ulong slow = Run(day, 1)[1];
            TrafficFreightCarrier month = Carrier(Month);
            month.Sampling.Count(kg.Vehicle, 0);
            for (int i = 0; i < 28; i++) month.Sampling.Count(kg.Vehicle, 0);
            month.Dispatch(Road(1, kg.MassKg, West, East));
            Assert.That(month.TrucksOnTheRoad, Is.EqualTo(1), "the thirtieth is drawn");
            ulong fast = Run(month, 1)[1];
            float bays = 2 * Deliveries.HandlingSeconds(kg, CargoClass.General, BayKind.Yard) * Second;
            Assert.That((double)(slow - fast), Is.EqualTo(bays * 29 / 30).Within(6 * Second));
        }

        [Test]
        public void ALoadThatIsNotDrawnTakesAboutAsLongAsOneThatIs([Values(false, true)] bool busy, [Values(500L, 6_000L, 20_000L)] long kg)
        {
            var took = new ulong[2];
            for (int drawn = 0; drawn < 2; drawn++)
            {
                TrafficFreightCarrier carrier = Carrier(Month);
                int from = GridNetwork.DrivingLane(m_Network, 1, 4), to = GridNetwork.DrivingLane(m_Network, 4, 7);
                for (int i = 0; busy && i < 30; i++) m_Sim.AddTrip(TravelMode.Car, from, 5f, to, 80f, (ulong)(i * 4 * Second));
                DeliveryVehicle vehicle = Deliveries.Split(kg)[0].Vehicle;
                for (int i = 0; i < 29 * drawn; i++) carrier.Sampling.Count(vehicle, 0);
                carrier.Dispatch(Road(1, kg, West, East));
                Assert.That(carrier.TrucksOnTheRoad, Is.EqualTo(drawn));
                took[drawn] = Run(carrier, 1)[1];
            }

            Assert.That((double)took[0], Is.EqualTo((double)took[1]).Within(25).Percent, $"{took[0] / Second} s and {took[1] / Second} s");
        }

        [Test]
        public void OneThatIsFarOffDoesNotShutTheBayForOneThatIsThere()
        {
            TrafficFreightCarrier alone = Carrier(Month);
            alone.Dispatch(Road(2, 500, North, East, 3));
            ulong before = Run(alone, 1)[2];

            // A heavy lorry of another firm sets off first and comes later: the van does not wait for it.
            TrafficFreightCarrier both = Carrier(Month);
            both.Dispatch(Road(1, 20_000, West, East));
            both.Dispatch(Road(2, 500, North, East, 3));
            Dictionary<long, ulong> at = Run(both, 2);
            Assert.That(at[1], Is.GreaterThan(at[2]));
            Assert.That(at[2], Is.EqualTo(before));
        }

        [Test]
        public void TheyQueueAtTheBuyersBay()
        {
            TrafficFreightCarrier carrier = Carrier(Month);
            for (int i = 1; i <= 5; i++) carrier.Dispatch(Road(i, 9_000, West, East, 10 + i)); // each from a firm of its own, so all come together
            Dictionary<long, ulong> at = Run(carrier, 5);
            double unload = Deliveries.HandlingSeconds(new DeliveryLoad { Vehicle = DeliveryVehicle.RigidLorry, MassKg = 9_000 }, CargoClass.General, BayKind.Yard, 30) * Second;
            for (int i = 2; i <= 5; i++) Assert.That((double)(at[i] - at[i - 1]), Is.EqualTo(unload).Within(2), $"lorry {i}");
            Assert.That(carrier.Stats.BayWaitSeconds, Is.GreaterThan(0));
        }

        // ------------------------------------------------------------ where a road leaves the map (#2119)

        const int RoadLink = 3, SeaLink = RoadExternalConnections.SeaIdBase + 3;

        /// <summary>A lorry from a link at the west to a firm of its own, or from that firm to the link.</summary>
        static Shipment AtLink(int link, int id, bool import, long kg = 20_000)
        {
            Shipment s = import ? Road(id, kg, West, East, -1, 100 + id) : Road(id, kg, East, West, 100 + id, -1);
            s.LinkId = link;
            return s;
        }

        [Test]
        public void NobodyQueuesWhereARoadLeavesTheMap([Values(Day, Month)] int pace, [Values(false, true)] bool import)
        {
            TrafficFreightCarrier carrier = Carrier(pace);
            for (int i = 1; i <= 29; i++) carrier.Dispatch(AtLink(RoadLink, i, import));
            Dictionary<long, ulong> at = Run(carrier, 29);
            Assert.That(carrier.Stats.BayWaitSeconds, Is.Zero, "each its own loading or unloading, and nothing else");
            Assert.That(carrier.Stats.Handled[(int)BayKind.Dock], Is.EqualTo(29), "counted as at a dock");
            if (pace == Month) Assert.That(at.Values.Distinct().Count(), Is.EqualTo(1), "they leave together, take the same way and are done together");
        }

        [Test]
        public void AtAPortTheyStillQueue([Values(Day, Month)] int pace)
        {
            TrafficFreightCarrier carrier = Carrier(pace);
            for (int i = 1; i <= TrafficFreightCarrier.LinkDocks; i++) carrier.Dispatch(AtLink(SeaLink, i, true));
            Assert.That(carrier.Stats.BayWaitSeconds, Is.Zero);
            carrier.Dispatch(AtLink(SeaLink, 9, true));
            Assert.That(carrier.Stats.BayWaitSeconds, Is.GreaterThan(0));
        }

        /// <summary>The bytes with every one of a value's replaced; how many there were.</summary>
        static int Swap(byte[] data, byte[] from, byte[] to)
        {
            int n = 0;
            for (int i = 0; i + from.Length <= data.Length; i++)
            {
                if (!data.Skip(i).Take(from.Length).SequenceEqual(from)) continue;
                to.CopyTo(data, i);
                n++;
            }

            return n;
        }

        [Test]
        public void LorriesOfAnOlderSaveThatWaitAtTheEdgeGoOn([Values(Day, Month)] int pace)
        {
            // An older save had eight docks there, as a port still has: a port's, with its number made the road's.
            TrafficFreightCarrier carrier = Carrier(pace);
            const int Lorries = 24;
            for (int i = 1; i <= Lorries; i++) carrier.Dispatch(AtLink(SeaLink, i, true));
            Assert.That(carrier.Stats.BayWaitSeconds, Is.GreaterThan(0), "most wait for a dock");
            for (int i = 0; i < 5 * Second; i++) m_Sim.Step(++m_Tick);
            byte[] saved = Save(carrier, m_Sim);
            ulong tick = m_Tick;
            Dictionary<long, ulong> before = Run(carrier, Lorries);
            Assert.That(Swap(saved, System.BitConverter.GetBytes(-1L - SeaLink), System.BitConverter.GetBytes(-1L - RoadLink)), Is.EqualTo(1), "the docks");
            Assert.That(Swap(saved, System.BitConverter.GetBytes(SeaLink), System.BitConverter.GetBytes(RoadLink)), Is.EqualTo(Lorries), "the lorries");

            m_Tick = tick;
            var r = new BinaryReader(new MemoryStream(saved));
            TrafficSim back = TrafficSim.ReadState(r, m_Network);
            TrafficFreightCarrier loaded = Carrier(pace, back);
            loaded.ReadState(r, back);
            loaded.ReadSupply(r);
            Assert.That(r.BaseStream.Position, Is.EqualTo(r.BaseStream.Length));
            Assert.That(saved.Length - Save(loaded, back).Length, Is.EqualTo(8 + 4 + 4 + 8 * TrafficFreightCarrier.LinkDocks), "the docks are gone, the rest is there");
            double waited = loaded.Stats.BayWaitSeconds;
            loaded.Dispatch(AtLink(RoadLink, 1_000, true));
            Assert.That(loaded.Stats.BayWaitSeconds, Is.EqualTo(waited), "a new one does not wait behind them");
            Dictionary<long, ulong> after = Run(loaded, Lorries + 1);
            if (pace == Month) Assert.That(after.Where(d => d.Key != 1_000), Is.EquivalentTo(before), "each leaves at its turn of then");
            Assert.That(after.Keys, Is.SupersetOf(before.Keys));
        }

        [Test]
        public void LorriesThatAreNotDrawnKeepToTheDeliveryWindow()
        {
            TrafficFreightCarrier carrier = Carrier(Month);
            carrier.WindowAt = at => at.Equals(East) ? new DeliveryWindow(20 * 60, 23 * 60) : default;
            carrier.Dispatch(Road(1, 6_000, West, East));
            carrier.Dispatch(Road(2, 500, West, East, 3));
            Assert.That(carrier.TrucksOnTheRoad, Is.Zero);
            Dictionary<long, ulong> at = Run(carrier, 2);
            double unload = Deliveries.HandlingSeconds(new DeliveryLoad { Vehicle = DeliveryVehicle.RigidLorry, MassKg = 6_000 }, CargoClass.General, BayKind.Yard, 30) * Second;
            double hour = 3_600.0 * Second / Month;
            Assert.That(at[1] - unload, Is.InRange(20 * hour - 1, 23 * hour + 1), "it began in the window");
            Assert.That(carrier.Stats.WindowWaits, Is.GreaterThan(0));
        }

        [Test]
        public void WithNoRouteTheyGoByEstimate()
        {
            // A street one way only: nothing drives back along it.
            var b = new TrafficNetworkBuilder();
            int a = b.AddIntersection(new float3(0, 0, 0)), j = b.AddIntersection(new float3(200, 0, 0)), c = b.AddIntersection(new float3(400, 0, 0));
            int first = b.AddLane(LaneKind.Driving, a, j, new Polyline(new float3(0, 0, 0), new float3(200, 0, 0)), 14f, 1);
            int second = b.AddLane(LaneKind.Driving, j, c, new Polyline(new float3(200, 0, 0), new float3(400, 0, 0)), 14f, 2);
            b.AddTurn(first, second);
            m_Network = b.Build();
            TrafficFreightCarrier carrier = Carrier(Month);
            carrier.Dispatch(Road(1, 500, new MapPoint(350, 0), new MapPoint(50, 0)));
            Assert.That(carrier.Stats.Estimated, Is.EqualTo(1));
            Assert.That(carrier.Stats.Reckoned, Is.Zero);
            Assert.That(carrier.Sampling.Undrawn(DeliveryVehicle.Van), Is.Zero);
            Assert.That(carrier.Stats.Handled.Sum(), Is.Zero, "its bay is free again");
            Run(carrier, 1);
        }

        [Test]
        public void TheSecondsOfARouteLeaveOutTheTolls()
        {
            int from = GridNetwork.DrivingLane(m_Network, 1, 4), to = GridNetwork.DrivingLane(m_Network, 4, 7);
            float free = new TrafficSim(m_Network).RouteSeconds(TravelMode.Car, from, 5f, to, 80f, AgentProfile.Truck);
            Assert.That(free, Is.GreaterThan(10f));
            m_Network.SetToll(4, 50, 0);
            var sim = new TrafficSim(m_Network);
            int agent = sim.AddTrip(TravelMode.Car, from, 5f, to, 80f, 0, AgentProfile.Truck);
            Assert.That(sim.Agents[agent].Route.Seconds, Is.EqualTo(free + 50 * Pathfinder.SecondsPerTollCent).Within(0.01f), "a driver weighs it");
            Assert.That(sim.RouteSeconds(TravelMode.Car, from, 5f, to, 80f, AgentProfile.Truck), Is.EqualTo(free).Within(0.01f));
            Assert.That(sim.Agents.Count, Is.EqualTo(1), "asking adds nobody");
        }

        // ------------------------------------------------------------ the goods lens (#2131)

        static List<CargoLorry> Lorries(TrafficFreightCarrier carrier)
        {
            var list = new List<CargoLorry>();
            carrier.AddLorries(list);
            return list;
        }

        /// <summary>The goods on every lane that lorries not drawn take, as the lens adds them up, and whether each has a way.</summary>
        List<CargoStretch> Bands(TrafficFreightCarrier carrier, IEnumerable<CargoLorry> lorries)
        {
            var bands = new CargoBands();
            Pathfinder finder = null;
            foreach (CargoLorry l in lorries.Where(l => !l.Drawn))
            {
                Assert.That(l.From.HasValue, Is.True);
                Route way = CargoWays.Of(CargoWays.Finder(m_Sim, ref finder), carrier.LocatorOn(m_Network), l.From.Value, l.To, TrafficFreightCarrier.ProfileOf(l), TrafficFreightCarrier.MaxAccessMetres);
                Assert.That(way, Is.Not.Null, "its way is known: no dashed line");
                Assert.That(CargoWays.Add(bands, m_Network, way, TransportMode.Road, l.MassKg, lane => lane, (lane, _, metres) => metres / m_Network.PathOf(lane).Length), Is.True);
            }

            return bands.Stretches();
        }

        [Test]
        public void TheLensHasTheGoodsOfThoseNotDrawnOnTheWayOfThoseDrawn()
        {
            TrafficFreightCarrier carrier = Carrier(Month);
            Shipment[] sent = Enumerable.Range(1, 65).Select(i => Road(i, 500, West, East)).ToArray();
            foreach (Shipment s in sent) carrier.Dispatch(s);
            List<CargoLorry> lorries = Lorries(carrier);
            Assert.That(lorries.Count(l => l.Drawn), Is.EqualTo(2));
            Assert.That(lorries.Count(l => !l.Drawn), Is.EqualTo(63));
            Assert.That(lorries.Select(l => l.Shipment), Is.EquivalentTo(sent.Select(s => s.Id)), "each once");
            Assert.That(lorries.Sum(l => l.MassKg), Is.EqualTo(65 * 500L), "all the goods on the road");
            Assert.That(new CargoLensMap(sent, default, lorries, _ => -1).KilosByMode[(int)TransportMode.Road], Is.EqualTo(65 * 500L));

            List<CargoStretch> bands = Bands(carrier, lorries);
            Assert.That(bands.Select(b => b.MassKg), Is.All.EqualTo(63 * 500L));
            Route drawn = m_Sim.Agents[0].Route;
            Assert.That(bands.Select(b => b.Way), Is.EquivalentTo(drawn.Steps.Select(s => s.Traversable).Where(t => !m_Network.IsTurnTraversable(t))), "the same streets");

            Run(carrier, 65);
            Assert.That(Lorries(carrier), Is.Empty, "all there");
        }

        [Test]
        public void TheLensIsTheSameInALoadedGameButForWhereTheySetOff()
        {
            TrafficFreightCarrier carrier = Carrier(Month);
            for (int i = 1; i <= 50; i++) carrier.Dispatch(Road(i, 500, West, East, i));
            var r = new BinaryReader(new MemoryStream(Save(carrier, m_Sim)));
            List<CargoLorry> before = Lorries(carrier);
            TrafficSim back = TrafficSim.ReadState(r, m_Network);
            TrafficFreightCarrier loaded = Carrier(Month, back);
            loaded.ReadState(r, back);
            loaded.ReadSupply(r);
            List<CargoLorry> after = Lorries(loaded);
            Assert.That(after.Select(l => (l.Shipment, l.MassKg)), Is.EqualTo(before.Select(l => (l.Shipment, l.MassKg))));
            Assert.That(after.Where(l => !l.Drawn).All(l => !l.From.HasValue && l.To.Equals(East) && l.Vehicle == DeliveryVehicle.Van), Is.True);
        }

        [Test]
        public void LookingAtTheLensChangesNothing()
        {
            var ends = new List<Dictionary<long, ulong>>();
            var saves = new List<byte[]>();
            foreach (bool look in new[] { false, true })
            {
                TrafficFreightCarrier carrier = Carrier(Month);
                for (int i = 1; i <= 65; i++)
                {
                    carrier.Dispatch(Road(i, i % 3 == 0 ? 6_000 : 500, i % 2 == 0 ? West : North, East, i));
                    if (look) Bands(carrier, Lorries(carrier));
                    m_Sim.Step(++m_Tick);
                }

                saves.Add(Save(carrier, m_Sim));
                ends.Add(Run(carrier, 65));
            }

            Assert.That(saves[1], Is.EqualTo(saves[0]), "the same bytes");
            Assert.That(ends[1], Is.EquivalentTo(ends[0]), "each there at the same tick");
        }

        // ------------------------------------------------------------ saved games

        static byte[] Save(TrafficFreightCarrier carrier, TrafficSim sim)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            sim.WriteState(w);
            carrier.WriteState(w, sim);
            carrier.WriteSupply(w);
            return ms.ToArray();
        }

        [Test]
        public void LoadsOnTheWayAreSavedAndComeWhenTheyWouldHave()
        {
            TrafficFreightCarrier carrier = Carrier(Month);
            for (int i = 1; i <= 50; i++) carrier.Dispatch(Road(i, i % 3 == 0 ? 6_000 : 500, West, East, i));
            var early = new List<long>();
            for (int i = 0; i < 20 * Second; i++) m_Sim.Step(++m_Tick);
            carrier.CollectDelivered(0, early);
            Assert.That(early, Is.Empty);
            Assert.That(carrier.TrucksOnTheRoad, Is.EqualTo(1), "and one is drawn");
            byte[] saved = Save(carrier, m_Sim);
            ulong tick = m_Tick;
            Dictionary<long, ulong> before = Run(carrier, 50);

            m_Tick = tick;
            var r = new BinaryReader(new MemoryStream(saved));
            TrafficSim back = TrafficSim.ReadState(r, m_Network);
            TrafficFreightCarrier loaded = Carrier(Month, back);
            loaded.ReadState(r, back);
            loaded.ReadSupply(r);
            Assert.That(r.BaseStream.Position, Is.EqualTo(r.BaseStream.Length));
            Assert.That(loaded.ReckonedOnTheWay, Is.GreaterThan(0));
            Assert.That(loaded.Stats.Reckoned, Is.EqualTo(carrier.Stats.Reckoned));
            Assert.That(loaded.Sampling.Undrawn(DeliveryVehicle.RigidLorry), Is.EqualTo(16L));
            Assert.That(Save(loaded, back), Is.EqualTo(saved), "read back, it writes the same bytes");
            Assert.That(Run(loaded, 50), Is.EquivalentTo(before));
        }

        [Test]
        public void AnOlderSaveHasNone()
        {
            var ms = new MemoryStream();
            new BinaryWriter(ms).Write(0); // version 1: the shared lorries only
            ms.Position = 0;
            TrafficFreightCarrier carrier = Carrier(Month);
            carrier.Dispatch(Road(1, 500, West, East));
            carrier.ReadSupply(new BinaryReader(ms), 1);
            Assert.That(ms.Position, Is.EqualTo(ms.Length));
            Assert.That(carrier.ReckonedOnTheWay, Is.Zero);
            Assert.That(carrier.Sampling.Undrawn(DeliveryVehicle.Van), Is.Zero);
            Assert.That(carrier.Stats.Reckoned, Is.Zero);
        }

        [Test]
        public void GoodsForAShipAreSavedWithTheirLoad()
        {
            var goods = new Consignment { Shipment = 7, MassKg = 5_000, Line = 3, LinkId = 2, To = East, Yard = North, Good = "steel", BoardKey = 11, AlightKey = 12, ReadyTick = 99, Sequence = 4 };
            var ms = new MemoryStream();
            RailFreightBook.WriteLoose(new BinaryWriter(ms), goods);
            ms.Position = 0;
            Consignment back = RailFreightBook.ReadLoose(new BinaryReader(ms));
            Assert.That(ms.Position, Is.EqualTo(ms.Length));
            Assert.That((back.Shipment, back.MassKg, back.Good, back.AlightKey), Is.EqualTo((7L, 5_000L, "steel", 12L)));
            Assert.That(back.Yard, Is.EqualTo(North));
        }
    }
}
