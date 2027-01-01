using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Air;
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
    /// Vans and lorries to and from a port and an airport where the calendar runs faster than the traffic (#1694, #1949): drawn or
    /// not as those straight by road are, and one that is not drawn hands in or brings its goods all the same, over a save too.
    /// </summary>
    public class PortAndAirportLoadsTests
    {
        const int Day = 24, Month = 720;
        const int Second = SimConstants.TicksPerSecond;
        const int SeaLink = (2 << 20) + 3, AirLink = 3 << 20;
        static readonly MapPoint Gate = new MapPoint(3, 50), Firm = new MapPoint(197, 150), Away = new MapPoint(-4_000, 50);
        static readonly int Line = SeaFreight.LineNumberFor(SeaLink);
        static readonly long Port = CargoPort.KeyOf(Gate), Beyond = SeaFreight.LinkKeyFor(Line);

        TrafficNetwork m_Network;
        AirportBook m_Airports;
        TrafficSim m_Sim;
        ulong m_Tick;

        [SetUp]
        public void SetUp()
        {
            BusyHour.Clear();
            AerodromeRules.Set(null, null);
            m_Network = GridNetwork.Build(new GridNetwork.Options());
            m_Airports = AirFreightBookTests.City(out _, AirportPartKind.BondedZone);

            // An economy for its sea link. No firms: each buyer and seller has one yard bay.
            EconomySession.Reset();
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "parts", Name = "Machine parts", Cargo = CargoClass.General, WorldPriceCents = 100_00 });
            var links = new FixedConnections();
            links.Set(new[] { new ExternalLinkView { Id = SeaLink, Mode = TransportMode.Sea, Position = Away, CapacityKgPerDay = SeaLinkCapacity.KgPerCargoBerthPerDay, CommutersPerDay = -1 } });
            EconomySession.Services.Connections = links;
            EconomySession.Prepare(catalog, new FixedFiscalRules());
            EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Step(GameCalendar.DefaultStartMs + EconomyMath.MsPerHour); // it reads its links then
            Assert.That(EconomySession.Current.Links.Count, Is.EqualTo(1));
        }

        [TearDown]
        public void TearDown()
        {
            BusyHour.Clear();
            EconomySession.Reset();
        }

        TrafficFreightCarrier Carrier(int pace, TrafficSim on = null)
        {
            if (on == null) m_Tick = 0;
            TrafficSim sim = m_Sim = on ?? new TrafficSim(m_Network);
            return new TrafficFreightCarrier(() => sim, () => m_Tick)
            {
                Calendar = () => (m_Tick, (long)m_Tick * pace * 1_000 / Second, pace * 1_000 / Second),
                CargoPorts = () => new[] { CargoPort.At(Gate, 1) },
            };
        }

        static Shipment Sea(long id, long kg, bool import) => new Shipment
        {
            Id = id, FromFirm = import ? -1 : 5, ToFirm = import ? 5 : -1, LinkId = SeaLink, MassKg = kg, From = import ? Away : Firm, To = import ? Firm : Away, Mode = TransportMode.Sea,
        };

        /// <summary>A third of it express, the rest general cargo.</summary>
        static Shipment Air(long id, long kg, bool import) => new Shipment
        {
            Id = id, FromFirm = import ? -1 : 5, ToFirm = import ? 5 : -1, LinkId = AirLink, MassKg = kg, From = import ? Away : Firm, To = import ? Firm : Away, Mode = TransportMode.Air,
            Terminal = 1, ByAir = new AirCargoLoad { [AirTreatment.General] = kg - kg / 3, [AirTreatment.Express] = kg / 3 },
        };

        static AirFlight Plane(long id) => new AirFlight { PlaneId = id, Airport = 1, HoldKg = 1_000_000, StandsFor = 1 };

        static long AtTheSheds(TrafficFreightCarrier c) => c.Air.Waiting(1, false, AirCargoOffer.Belly).TotalKg;

        static long AtTheQuay(TrafficFreightCarrier c) => c.Sea.Book.WaitingKg(Line);

        /// <summary>Nothing is on the road, and all that was handed in is off its lorry.</summary>
        bool AllUnloaded(TrafficFreightCarrier c) => c.ReckonedOnTheWay == 0 && c.TrucksOnTheRoad == 0
            && c.Sea.Book.Waiting.All(g => g.ReadyTick <= m_Tick) && c.Air.WaitingGoods.All(g => g.ReadyTick <= m_Tick);

        static void Collect(TrafficFreightCarrier carrier, ulong tick, Dictionary<long, ulong> at)
        {
            var now = new List<long>();
            carrier.CollectDelivered(0, now);
            foreach (long id in now) at.Add(id, tick); // throws when one comes twice
        }

        void Run(TrafficFreightCarrier carrier, Dictionary<long, ulong> at, Func<bool> until, float minutes = 30)
        {
            ulong end = m_Tick + (ulong)(minutes * 60 * Second);
            while (!until() && m_Tick < end)
            {
                m_Sim.Step(++m_Tick);
                Collect(carrier, m_Tick, at);
            }

            Assert.That(until(), Is.True, $"{carrier.TrucksOnTheRoad} vehicles and {carrier.ReckonedOnTheWay} not drawn on their way after {minutes} minutes, {at.Count} delivered, "
                + $"{AtTheQuay(carrier)} kg at the quay, {AtTheSheds(carrier)} kg in the sheds");
        }

        // ------------------------------------------------------------ a day an hour

        /// <summary>What <see cref="Fixed"/> gave while each was drawn for itself at every pace, recorded from the code of then.</summary>
        const string Before = "sea 900: 10722 17203 by 1, sea 30000: 165179 181980 by 2, air 900: 18022 17511 by 1, air 30000: 181746 182833 by 2";

        /// <summary>One shipment each way by port and airport at a day an hour: the tick the last of its goods were in the sheds or at the firm's.</summary>
        string Fixed()
        {
            var said = new List<string>();
            foreach (bool air in new[] { false, true })
            {
                foreach (long kg in new[] { 900L, 30_000L })
                {
                    TrafficFreightCarrier carrier = Carrier(Day);
                    carrier.Air.Refresh(m_Airports, null, 800);
                    var at = new Dictionary<long, ulong>();
                    carrier.Dispatch(air ? Air(1, kg, false) : Sea(1, kg, false));
                    Run(carrier, at, () => (air ? AtTheSheds(carrier) : AtTheQuay(carrier)) == kg, 240);
                    string sent = $"{m_Tick}";

                    carrier = Carrier(Day);
                    carrier.Air.Refresh(m_Airports, null, 800);
                    carrier.Dispatch(air ? Air(1, kg, true) : Sea(1, kg, true));
                    Bring(carrier, air);
                    Run(carrier, at, () => at.Count == 1, 240);
                    Assert.That(m_Sim.Agents.All(a => a.StandsFor == 1), Is.True);
                    said.Add($"{(air ? "air" : "sea")} {kg}: {sent} {m_Tick} by {m_Sim.Agents.Count}");
                }
            }

            return string.Join(", ", said);
        }

        /// <summary>A ship or a plane brings what waits beyond the map.</summary>
        void Bring(TrafficFreightCarrier carrier, bool air)
        {
            if (air)
            {
                carrier.Air.Board(Plane(1), true);
                carrier.Air.Unload(Plane(1));
                return;
            }

            carrier.Sea.Book.Load(Line, 0, Beyond, m_Tick, SeaFreight.ShipKg);
            carrier.Sea.Book.Unload(Line, 0, Port, m_Tick);
        }

        /// <summary>A ship or a plane takes what waits in the city.</summary>
        void Take(TrafficFreightCarrier carrier, bool air)
        {
            if (air)
            {
                carrier.Air.Board(Plane(2), false);
                carrier.Air.Depart(Plane(2));
                return;
            }

            carrier.Sea.Book.Load(Line, 0, Port, m_Tick, SeaFreight.ShipKg);
            carrier.Sea.Book.Unload(Line, 0, Beyond, m_Tick);
        }

        [Test]
        public void AtADayAnHourTheyComeWhenTheyDid()
        {
            Assert.That(Fixed(), Is.EqualTo(Before));
        }

        // ------------------------------------------------------------ faster paces

        [Test]
        public void TheCarrierSaysTheDaysAShipTakesAtEveryPace()
        {
            TrafficFreightCarrier carrier = Carrier(Month);
            carrier.Dispatch(Sea(1, 600, true));
            Assert.That(carrier.Sea.Pace, Is.EqualTo(30));
            int days = Core.Freight.DeliveryTimes.Days(Core.Freight.DeliveryTimes.SeaSeconds(carrier.Sea.Services[0], Firm, 30), Month);
            Assert.That(days, Is.GreaterThan(10));
            Assert.That(carrier.DaysOnTheWay(1), Is.EqualTo(days));
            Assert.That(carrier.SeaDays(Away, EconomySession.Current.Catalog.Goods[0], Firm), Is.EqualTo(days), "and before it is ordered");
            carrier.Dispatch(Sea(2, 600, false));
            Assert.That(carrier.DaysOnTheWay(2), Is.Zero, "nobody waits for an export");

            carrier = Carrier(Day);
            carrier.Dispatch(Sea(1, 600, true));
            Assert.That(carrier.Sea.Pace, Is.EqualTo(1));
            Assert.That(carrier.TakesDays, Is.False, "by road");
            days = Core.Freight.DeliveryTimes.Days(Core.Freight.DeliveryTimes.SeaSeconds(carrier.Sea.Services[0], Firm, 1), Day);
            Assert.That(days, Is.GreaterThan(10), "ships come weeks apart");
            Assert.That(carrier.DaysOnTheWay(1), Is.EqualTo(days));
            Assert.That(carrier.SeaDays(Away, EconomySession.Current.Catalog.Goods[0], Firm), Is.EqualTo(days));
        }

        [Test]
        public void OilIsInThePipesAsManyCalendarHoursAtEveryPace([Values(1, 7, 30, 90)] int days)
        {
            TrafficFreightCarrier carrier = Carrier(Day * days);
            Shipment oil = Sea(1, 40_000, true);
            oil.Mode = TransportMode.Pipeline;
            carrier.Dispatch(oil);
            ulong there = (ulong)math.ceil(TrafficFreightCarrier.EstimateSeconds(oil.From, oil.To, TransportMode.Pipeline) / days * Second);
            var at = new Dictionary<long, ulong>();
            m_Tick = there - 1;
            Collect(carrier, m_Tick, at);
            Assert.That(at, Is.Empty);
            m_Tick = there;
            Collect(carrier, m_Tick, at);
            Assert.That(at.Keys, Is.EqualTo(new[] { 1L }));
        }

        [Test]
        public void AtAMonthAnHourOneInThirtyIsDrawnEachWay([Values(false, true)] bool air, [Values(false, true)] bool import)
        {
            TrafficFreightCarrier carrier = Carrier(Month);
            carrier.Air.Refresh(m_Airports, null, 800);
            var at = new Dictionary<long, ulong>();
            for (int i = 1; i <= 65; i++) carrier.Dispatch(air ? Air(i, 600, import) : Sea(i, 600, import));
            if (import)
            {
                Assert.That(m_Sim.Agents.Count, Is.Zero, "beyond the map");
                Bring(carrier, air);
                Collect(carrier, m_Tick, at);
            }

            Assert.That(m_Sim.Agents.Select(a => a.StandsFor), Is.EqualTo(new[] { 30, 30 }));
            Assert.That(carrier.ReckonedOnTheWay, Is.EqualTo(63));
            Assert.That(carrier.Stats.Reckoned, Is.EqualTo(63));
            Assert.That(carrier.Stats.Estimated, Is.Zero, "they have a road");
            Assert.That(carrier.Stats.Vehicles[(int)DeliveryVehicle.Van], Is.EqualTo(65), "real vans");
            if (!import)
            {
                carrier.Air.Refresh(m_Airports, null, 800); // on their way: the book still knows how they are to be handled
                Run(carrier, at, () => AllUnloaded(carrier));
                Run(carrier, at, () => (air ? AtTheSheds(carrier) : AtTheQuay(carrier)) == 65 * 600);
                Assert.That(at, Is.Empty, "waiting for a ship or a plane, not delivered");
                if (air) Assert.That(carrier.Air.Waiting(1, false, AirCargoOffer.Belly)[AirTreatment.Express], Is.EqualTo(65 * 200));
                Take(carrier, air);
            }

            Run(carrier, at, () => at.Count == 65);
            Assert.That(at.Keys, Is.EquivalentTo(Enumerable.Range(1, 65).Select(i => (long)i)));
            Assert.That(carrier.ReckonedOnTheWay, Is.Zero);
        }

        [Test]
        public void TheLensHasThoseNotDrawnOnTheirWayToAndFromThePortAndTheAirport([Values(false, true)] bool air, [Values(false, true)] bool import)
        {
            // #2131: the road has their goods as well as the ship or the plane.
            TrafficFreightCarrier carrier = Carrier(Month);
            carrier.Air.Refresh(m_Airports, null, 800);
            Shipment[] sent = Enumerable.Range(1, 65).Select(i => air ? Air(i, 600, import) : Sea(i, 600, import)).ToArray();
            foreach (Shipment s in sent) carrier.Dispatch(s);
            if (import) Bring(carrier, air);
            Collect(carrier, m_Tick, new Dictionary<long, ulong>());

            var lorries = new List<CargoLorry>();
            carrier.AddLorries(lorries);
            Assert.That(lorries.Count(l => !l.Drawn), Is.EqualTo(63));
            var map = new CargoLensMap(sent, default, lorries, _ => -1);
            Assert.That(map.KilosByMode[(int)TransportMode.Road], Is.EqualTo(65 * 600L));
            Assert.That(map.KilosByMode[(int)(air ? TransportMode.Air : TransportMode.Sea)], Is.EqualTo(65 * 600L));
            Pathfinder finder = null;
            foreach (CargoLorry l in map.Lorries.Where(l => !l.Drawn))
            {
                Assert.That(l.From.HasValue, Is.True);
                Assert.That(import ? l.To : l.From.Value, Is.EqualTo(Firm));
                Assert.That(import ? l.From.Value : l.To, Is.Not.EqualTo(Away), "from the gate, not from beyond the map");
                Assert.That(CargoWays.Of(CargoWays.Finder(m_Sim, ref finder), carrier.LocatorOn(m_Network), l.From.Value, l.To, TrafficFreightCarrier.ProfileOf(l), TrafficFreightCarrier.MaxAccessMetres), Is.Not.Null);
            }
        }

        [Test]
        public void TheDocksWorkByTheCalendar([Values(false, true)] bool air)
        {
            // The same lorry drawn at a day and at a month an hour: its two bays take a thirtieth, its drive as long.
            const long Kg = 6_000;
            var ready = new ulong[2];
            for (int i = 0; i < 2; i++)
            {
                TrafficFreightCarrier carrier = Carrier(i == 0 ? Day : Month);
                carrier.Air.Refresh(m_Airports, null, 800);
                for (int k = 0; k < 29 * i; k++) carrier.Sampling.Count(DeliveryVehicle.RigidLorry, 0);
                carrier.Dispatch(air ? Air(1, Kg, false) : Sea(1, Kg, false));
                Assert.That(carrier.TrucksOnTheRoad, Is.EqualTo(1));
                Run(carrier, new Dictionary<long, ulong>(), () => carrier.TrucksOnTheRoad == 0, 120);
                ready[i] = air ? carrier.Air.WaitingGoods.Max(g => g.ReadyTick) : carrier.Sea.Book.Waiting.Single().ReadyTick;
            }

            var load = new DeliveryLoad { Vehicle = DeliveryVehicle.RigidLorry, MassKg = Kg };
            float bays = (Deliveries.HandlingSeconds(load, CargoClass.General, BayKind.Yard) + Deliveries.HandlingSeconds(load, CargoClass.General, BayKind.Dock)) * Second;
            Assert.That((double)(ready[0] - ready[1]), Is.EqualTo(bays * 29 / 30).Within(10 * Second));
        }

        [Test]
        public void WithNoRoadTheGoodsAreStillHandedIn([Values(false, true)] bool air)
        {
            // One way only: the port is at its start and the docks are beside its end, so from the other end neither is reached.
            float from = air ? 200f : 0f, to = 200f - from;
            var b = new TrafficNetworkBuilder();
            int a = b.AddIntersection(new float3(from, 0, 50)), c = b.AddIntersection(new float3(to, 0, 50));
            b.AddLane(LaneKind.Driving, a, c, new Polyline(new float3(from, 0, 50), new float3(to, 0, 50)), 14f, 1);
            m_Network = b.Build();
            TrafficFreightCarrier carrier = Carrier(Month);
            carrier.Air.Refresh(m_Airports, null, 800);
            Shipment s = air ? Air(1, 600, false) : Sea(1, 600, false);
            s.From = new MapPoint(air ? 10 : 190, 50);
            carrier.Dispatch(s);
            Assert.That(carrier.Stats.Estimated, Is.EqualTo(1));
            Assert.That(carrier.Stats.Reckoned, Is.Zero);
            Assert.That(carrier.Sampling.Undrawn(DeliveryVehicle.Van), Is.Zero);
            Assert.That(air ? carrier.Air.WaitingGoods.Sum(g => g.MassKg) : AtTheQuay(carrier), Is.EqualTo(600));
        }

        // ------------------------------------------------------------ saved games

        static byte[] Save(TrafficFreightCarrier carrier, TrafficSim sim)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            sim.WriteState(w);
            carrier.WriteState(w, sim);
            carrier.WriteSea(w);
            carrier.WriteAir(w);
            carrier.WriteSupply(w);
            return ms.ToArray();
        }

        /// <summary>A save read back, in the order of a game's.</summary>
        TrafficFreightCarrier Loaded(byte[] saved)
        {
            var r = new BinaryReader(new MemoryStream(saved));
            TrafficSim back = TrafficSim.ReadState(r, m_Network);
            TrafficFreightCarrier loaded = Carrier(Month, back);
            loaded.ReadState(r, back);
            loaded.ReadSea(r);
            loaded.ReadAir(r);
            loaded.ReadSupply(r);
            Assert.That(r.BaseStream.Position, Is.EqualTo(r.BaseStream.Length));
            return loaded;
        }

        /// <summary>Goes on until all is in the sheds and at the quay and the imports are at the firm's, then sends the exports off.</summary>
        string Finish(TrafficFreightCarrier carrier, Dictionary<long, ulong> at)
        {
            Run(carrier, at, () => AllUnloaded(carrier) && at.Count == 2, 90); // one yard bay for all sixteen lorries
            AirCargoLoad sheds = carrier.Air.Waiting(1, false, AirCargoOffer.Belly);
            string waits = string.Join(" ", carrier.Sea.Book.Waiting.Select(c => $"{c.Shipment}:{c.MassKg}@{c.ReadyTick}").Concat(carrier.Air.WaitingGoods.Select(g => $"{g.Shipment}:{g.MassKg}@{g.ReadyTick}")));
            Assert.That(AtTheQuay(carrier), Is.EqualTo(120_000));
            Assert.That((sheds.TotalKg, sheds[AirTreatment.Express]), Is.EqualTo((120_000L, 40_000L)));
            Take(carrier, false);
            Take(carrier, true);
            Run(carrier, at, () => at.Count == 4);
            return waits + " | " + string.Join(" ", at.OrderBy(d => d.Key).Select(d => $"{d.Key}:{d.Value}"));
        }

        [Test]
        public void ASaveHalfWayLosesAndDoublesNothing()
        {
            TrafficFreightCarrier carrier = Carrier(Month);
            carrier.Air.Refresh(m_Airports, null, 800);
            var at = new Dictionary<long, ulong>();
            for (int i = 0; i < 27; i++) carrier.Sampling.Count(DeliveryVehicle.ArticulatedLorry, 0); // so that one of them is drawn
            carrier.Dispatch(Sea(1, 120_000, false));
            carrier.Dispatch(Air(2, 120_000, false));
            carrier.Dispatch(Sea(3, 60_000, true));
            carrier.Dispatch(Air(4, 60_000, true));
            Bring(carrier, false);
            Bring(carrier, true);
            Collect(carrier, m_Tick, at);
            int sent = carrier.ReckonedOnTheWay;
            Run(carrier, at, () => carrier.ReckonedOnTheWay < sent);
            Assert.That(carrier.ReckonedOnTheWay, Is.GreaterThan(0), "some are still on their way");
            Assert.That(carrier.TrucksOnTheRoad, Is.GreaterThan(0), "and one is drawn");
            Assert.That(at, Is.Empty);

            byte[] saved = Save(carrier, m_Sim);
            ulong tick = m_Tick;
            string before = Finish(carrier, at);

            m_Tick = tick;
            TrafficFreightCarrier loaded = Loaded(saved);
            Assert.That(Save(loaded, m_Sim), Is.EqualTo(saved), "read back, it writes the same bytes");
            loaded.Air.Refresh(m_Airports, null, 800); // as each hour: it must not forget how those on their way are to be handled
            Assert.That(Finish(loaded, new Dictionary<long, ulong>()), Is.EqualTo(before));
        }
    }
}
