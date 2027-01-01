using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Fleets whose ships are boats on the water (issue #955): cargo ships of
    /// the sea services sail in, anchor, berth and sail out as boats of
    /// <see cref="BoatTraffic"/> on the fleet's timetable; ferry vessels keep
    /// their timetable on clear water and run late when held; games saved
    /// before put both on the water where they were; and the cost per tick
    /// with the counts the game allows.
    /// </summary>
    public class FleetBoatsTests
    {
        const int Tps = SimConstants.TicksPerSecond;
        static readonly Vector2 Exit = new Vector2(0f, -3000f);
        static readonly MapPoint Quay = new MapPoint(0, 1000);

        [SetUp]
        public void SetUp() => BoatTypes.Reset();

        /// <summary>The sea at the map's edge (south) and a deep channel north to a quay at (0, 1000).</summary>
        static WaterwayNetwork Harbour()
        {
            var net = new WaterwayNetwork();
            int edge = net.AddNode(Exit, 20f, atEdge: true);
            int mid = net.AddNode(new Vector2(0f, -1000f), 20f);
            int berth = net.AddNode(new Vector2(0f, 1000f), 20f);
            net.AddLane(edge, mid, WaterwayKind.Open, 500f, 20f);
            net.AddLane(mid, berth, WaterwayKind.Open, 500f, 20f);
            return net;
        }

        static SeaService Service(int link, int berths = 1, int ships = 1) => new SeaService
        {
            Line = SeaFreight.LineNumberFor(link), LinkId = link, Link = Quay, Port = CargoPort.At(Quay, berths), Ships = ships,
            VoyageSeconds = SeaFreight.VoyageSeconds(4000),
        };

        static SeaFreightBoats BoatsOn(BoatTraffic traffic) => new SeaFreightBoats(traffic, _ => Exit);

        static CargoShip ShipOf(SeaFreightFleet fleet, int line, int index = 0)
        {
            foreach (CargoShip c in fleet.Ships)
            {
                if (c.Line == line && c.Index == index) return c;
            }

            Assert.Fail($"no ship {line}/{index}");
            return default;
        }

        /// <summary>
        /// Runs the boats and the fleet tick by tick up to <paramref name="until"/>,
        /// jumping ahead while no boat is on the water; <paramref name="seen"/>
        /// hears each tick.
        /// </summary>
        static ulong Run(SeaFreightFleet fleet, BoatTraffic traffic, ulong from, ulong until, Action<ulong> seen = null)
        {
            ulong t = from;
            while (t < until)
            {
                if (traffic.Count == 0)
                {
                    ulong next = until;
                    foreach (CargoShip c in fleet.Ships)
                    {
                        if (c.UntilTick > t && c.UntilTick < next) next = c.UntilTick;
                    }

                    t = Math.Max(t + 1, next);
                }
                else
                {
                    t++;
                    traffic.Step(SimConstants.TickSeconds);
                }

                fleet.Advance(t);
                seen?.Invoke(t);
            }

            return t;
        }

        [Test]
        public void ACargoShipSailsInBerthsAndSailsOutAsABoatOnTheFleetsTimetable()
        {
            var traffic = new BoatTraffic(Harbour());
            var fleet = new SeaFreightFleet { Boats = BoatsOn(traffic) };
            var timed = new SeaFreightFleet();
            SeaService s = Service(1);
            fleet.SetServices(new[] { s }, 0);
            timed.SetServices(new[] { s }, 0);
            ulong comesIn = ShipOf(fleet, s.Line).UntilTick;
            Assert.That(ShipOf(timed, s.Line).UntilTick, Is.EqualTo(comesIn), "the same round");

            // Away until the same tick as before; then a boat comes in from the lane's exit.
            Run(fleet, traffic, 0, comesIn);
            CargoShip ship = ShipOf(fleet, s.Line);
            Assert.That(ship.Phase, Is.EqualTo(ShipPhase.Inbound));
            Assert.That(ship.BoatId, Is.GreaterThan(0), traffic.LastRefusal);
            Boat boat = traffic.Get(ship.BoatId);
            Assert.That(boat.Owner, Is.EqualTo(SeaFreightBoats.Owner));
            Assert.That(boat.Type.Id, Is.EqualTo(SeaFreightBoats.TypeId));
            Assert.That(Vector2.Distance(boat.Position, Exit), Is.LessThan(20f), "in at the lane's exit");
            Assert.That(boat.Speed, Is.GreaterThan(0f), "under way from the sea");

            // In to the quay: it takes the berth as it nears it, and comes alongside when its boat is there.
            ulong berthed = 0;
            Run(fleet, traffic, comesIn, comesIn + (ulong)(3 * s.VoyageSeconds * Tps), t =>
            {
                if (berthed == 0 && ShipOf(fleet, s.Line).Phase == ShipPhase.Berthed) berthed = t;
            });
            Assert.That(berthed, Is.GreaterThan(0UL), "alongside");
            double voyage = (berthed - comesIn) / (double)Tps;
            Assert.That(voyage, Is.EqualTo(s.VoyageSeconds).Within(s.VoyageSeconds * 0.2), "on clear water about the fleet's time");
            Assert.That(boat.State, Is.EqualTo(BoatState.Docked));
            Assert.That(Vector2.Distance(boat.Position, SeaFreightBoats.Quay(s)), Is.LessThan(2f), "at the quay");

            // The berth time is the fleet's own, as before.
            ship = ShipOf(fleet, s.Line);
            Run(timed, new BoatTraffic(), 0, comesIn + (ulong)s.VoyageSeconds * Tps);
            CargoShip before = ShipOf(timed, s.Line);
            Assert.That(before.Phase, Is.EqualTo(ShipPhase.Berthed));
            Assert.That(ship.UntilTick - ship.SinceTick, Is.EqualTo(before.UntilTick - before.SinceTick), "the cranes' time unchanged");

            // Out to the exit, then off the map: away for the same time as before.
            ulong leaves = ship.UntilTick;
            ulong away = 0;
            Run(fleet, traffic, berthed, leaves + (ulong)(3 * s.VoyageSeconds * Tps), t =>
            {
                if (away == 0 && ShipOf(fleet, s.Line).Phase == ShipPhase.Away) away = t;
            });
            Assert.That(away, Is.GreaterThan(0UL), "out of the map");
            Assert.That(traffic.Count, Is.Zero, "its boat left with it");
            ship = ShipOf(fleet, s.Line);
            Assert.That(ship.BoatId, Is.Zero);
            Assert.That(ship.UntilTick - ship.SinceTick, Is.EqualTo((ulong)SeaFreight.AwaySeconds * Tps));
            Assert.That(fleet.Stats.PortCalls, Is.EqualTo(1));
            Assert.That(fleet.Stats.Voyages, Is.EqualTo(1));
        }

        /// <summary>#1694: a river's limit makes the voyage longer than the lane's metres say.</summary>
        [TestCase(WaterwayKind.Open, 90)]
        [TestCase(WaterwayKind.River, 7)]
        [TestCase(WaterwayKind.River, 30)]
        [TestCase(WaterwayKind.River, 90)]
        [TestCase(WaterwayKind.Canal, 90)]
        public void OnSlowWaterShipsStillComeInAtEvenTimes(WaterwayKind water, int pace)
        {
            float limit = water == WaterwayKind.River ? 5f : water == WaterwayKind.Canal ? 2f : float.PositiveInfinity;
            var net = new WaterwayNetwork();
            int edge = net.AddNode(new Vector2(0f, -4000f), 20f, atEdge: true);
            net.AddLane(edge, net.AddNode(new Vector2(0f, 1000f), 20f), water, 500f, 20f, limit);
            var traffic = new BoatTraffic(net);
            var fleet = new SeaFreightFleet { Boats = new SeaFreightBoats(traffic, _ => new Vector2(0f, -4000f)) };
            SeaService s = Service(1, 1, 2);
            s.VoyageSeconds = SeaFreight.VoyageSeconds(5000);
            fleet.SetPace(pace, 0);
            fleet.SetServices(new[] { s }, 0);
            var came = new List<ulong>();
            Run(fleet, traffic, 0, (ulong)(pace > 30 ? 30_000 : 130_000) * Tps, t =>
            {
                foreach (CargoShip c in fleet.Ships)
                {
                    if (c.Phase == ShipPhase.Inbound && !came.Contains(c.SinceTick)) came.Add(c.SinceTick);
                }
            });

            // The first ships may come before the way is known.
            List<double> gaps = Enumerable.Range(1, came.Count - 1).Select(i => (came[i] - came[i - 1]) / (double)Tps).Skip(3).ToList();
            string all = string.Join(", ", gaps);
            Assert.That(gaps.Count, Is.GreaterThan(2), all);
            Assert.That(gaps.Max(), Is.EqualTo(gaps.Min()).Within(1.0), all);
            fleet.TryService(s.Line, out SeaService now);
            double days = Core.Freight.DeliveryTimes.SeaSeconds(now, now.Port.Gate, pace);
            Assert.That(days, Is.GreaterThanOrEqualTo(gaps.Max() + 5000 / Math.Min(7.0, limit) * 0.98), all);

            // What the boats showed is saved, and the same service again keeps it.
            if (water != WaterwayKind.Open) Assert.That(now.ReckonedSeconds, Is.EqualTo(5000 / limit).Within(5));
            var loaded = new SeaFreightFleet();
            loaded.Read(new BinaryReader(new MemoryStream(Bytes(fleet))));
            loaded.SetServices(new[] { s, Service(2) }, 0);
            loaded.TryService(s.Line, out SeaService again);
            Assert.That(again.SailedSeconds, Is.EqualTo(now.SailedSeconds).And.GreaterThan(0));
        }

        [Test]
        public void ASecondShipAnchorsInLineShortOfTheQuayThenTakesTheBerth()
        {
            var traffic = new BoatTraffic(Harbour());
            var fleet = new SeaFreightFleet { Boats = BoatsOn(traffic) };
            SeaService a = Service(1), b = Service(2);
            fleet.SetServices(new[] { a, b }, 0);
            ulong comesIn = ShipOf(fleet, a.Line).UntilTick;
            Assert.That(ShipOf(fleet, b.Line).UntilTick, Is.EqualTo(comesIn), "both come in together to one berth");

            bool anchored = false;
            float anchorFromQuay = 0f;
            Run(fleet, traffic, 0, comesIn + (ulong)(3 * a.VoyageSeconds * Tps), t =>
            {
                CargoShip second = ShipOf(fleet, b.Line);
                Boat boat = traffic.Get(second.BoatId);
                if (!anchored && second.Phase == ShipPhase.AtAnchor && boat != null && boat.State == BoatState.Docked)
                {
                    anchored = true;
                    anchorFromQuay = Vector2.Distance(boat.Position, SeaFreightBoats.Quay(b));
                }
            });

            Assert.That(ShipOf(fleet, a.Line).Phase, Is.EqualTo(ShipPhase.Berthed), "the first takes the berth");
            Assert.That(anchored, Is.True, "the second lies at anchor");
            Assert.That(anchorFromQuay, Is.EqualTo(SeaFreightBoats.AnchorOffMetres).Within(5f), "its place at anchor, short of the quay");
            Assert.That(ShipOf(fleet, b.Line).Slot, Is.Zero);
            Assert.That(fleet.Stats.AnchorWaits, Is.EqualTo(1));
            Assert.That(fleet.Berthed(a.Port.Key), Is.EqualTo(1));
            Assert.That(fleet.AtAnchor(a.Port.Key), Is.EqualTo(1));

            // When the first sails, the second weighs anchor, sails to the berth and comes alongside.
            ulong leaves = ShipOf(fleet, a.Line).UntilTick;
            bool approached = false;
            Run(fleet, traffic, leaves - 1, leaves + 600UL * Tps, t => approached |= ShipOf(fleet, b.Line).Phase == ShipPhase.Approach);
            Assert.That(approached, Is.True, "sails from its anchorage to the berth it holds");
            CargoShip next = ShipOf(fleet, b.Line);
            Assert.That(next.Phase, Is.EqualTo(ShipPhase.Berthed));
            Assert.That(Vector2.Distance(traffic.Get(next.BoatId).Position, SeaFreightBoats.Quay(b)), Is.LessThan(2f));
            Assert.That(fleet.Stats.AnchorSeconds, Is.GreaterThan(0L));
        }

        /// <summary>#2132: the berths are 35 m apart, and a ship used to wait 190 m off any other moored there.</summary>
        [Test]
        public void EveryBerthOfAQuayIsWorkedAtOnceAndAShipWithoutOneWaits()
        {
            var traffic = new BoatTraffic(Harbour());
            var fleet = new SeaFreightFleet { Boats = BoatsOn(traffic) };
            SeaService[] services = { Service(1, berths: 2), Service(2, berths: 2), Service(3, berths: 2) };
            fleet.SetServices(services, 0);
            long port = services[0].Port.Key;
            ulong comesIn = ShipOf(fleet, services[0].Line).UntilTick;
            Assume.That(services.All(s => ShipOf(fleet, s.Line).UntilTick == comesIn), Is.True, "all three due together");

            void OneShipABerth(SeaFreightFleet f, BoatTraffic t)
            {
                List<CargoShip> held = f.Ships.Where(c => c.Phase == ShipPhase.Berthed || c.Phase == ShipPhase.Approach).ToList();
                Assert.That(held.Count, Is.LessThanOrEqualTo(2));
                Assert.That(held.Select(c => c.Slot).Distinct().Count(), Is.EqualTo(held.Count));
                List<Boat> moored = held.Where(c => c.Phase == ShipPhase.Berthed).Select(c => t.Get(c.BoatId)).ToList();
                if (moored.Count == 2) Assert.That(Vector2.Distance(moored[0].Position, moored[1].Position), Is.EqualTo(SeaFreightBoats.BerthGapMetres).Within(1f));
            }

            ulong both = 0, third = 0, left = 0;
            byte[] ships = null, boats = null;
            ulong saved = 0, end = comesIn + (ulong)(4 * services[0].VoyageSeconds + 2 * 3600) * Tps;
            Run(fleet, traffic, 0, end, t =>
            {
                OneShipABerth(fleet, traffic);
                if (fleet.Berthed(port) == 2 && both == 0)
                {
                    both = t;
                    left = fleet.Ships.Where(c => c.Phase == ShipPhase.Berthed).Min(c => c.UntilTick);
                }

                if (both > 0 && saved == 0 && t == both + 120UL * Tps)
                {
                    Assert.That(fleet.AtAnchor(port), Is.EqualTo(1), "the third waits");
                    saved = t;
                    ships = Bytes(fleet);
                    boats = Bytes(traffic);
                }

                if (third == 0 && fleet.Stats.PortCalls == 3) third = t;
            });

            Assert.That(both, Is.GreaterThan(0UL), "two alongside at once");
            Assert.That(both - comesIn, Is.LessThan((ulong)(2 * services[0].VoyageSeconds) * Tps), "the second does not wait for the first to leave");
            Assert.That(third, Is.GreaterThan(left), "the third when a berth is free");
            TestContext.WriteLine($"in {(both - comesIn) / (double)Tps:0} s two alongside, the first leaves at {(left - comesIn) / (double)Tps:0} s, the third alongside at {(third - comesIn) / (double)Tps:0} s");

            // Saved with both alongside and loaded, it goes on the same.
            var sea = new BoatTraffic(Harbour());
            sea.Read(new BinaryReader(new MemoryStream(boats)), out int dropped);
            Assert.That(dropped, Is.Zero);
            var again = new SeaFreightFleet { Boats = BoatsOn(sea) };
            again.Read(new BinaryReader(new MemoryStream(ships)));
            Run(again, sea, saved, end, _ => OneShipABerth(again, sea));
            CollectionAssert.AreEqual(Bytes(fleet), Bytes(again));
            CollectionAssert.AreEqual(Bytes(traffic), Bytes(sea));
        }

        /// <summary>#2132: a game from before ships had places, two services' first ships alongside and a third at anchor.</summary>
        [Test]
        public void ShipsOfAnOlderGameGetABerthEach()
        {
            var timed = new SeaFreightFleet();
            SeaService[] services = { Service(1, berths: 2), Service(2, berths: 2), Service(3, berths: 2), Service(4, berths: 2) };
            timed.SetServices(services, 0);
            ulong alongside = ShipOf(timed, services[0].Line).UntilTick + (ulong)(services[0].VoyageSeconds + 60) * Tps;
            timed.Advance(alongside);
            Assume.That(timed.Berthed(services[0].Port.Key), Is.EqualTo(2));
            byte[] save = ToLayout1(Bytes(timed), ships: 4, services: 4);

            SeaFreightFleet Load()
            {
                var f = new SeaFreightFleet();
                f.Read(new BinaryReader(new MemoryStream(save)));
                return f;
            }

            SeaFreightFleet loaded = Load();
            Assert.That(loaded.Ships.Select(c => (c.Phase, c.Slot)), Is.EqualTo(new[] { (ShipPhase.Berthed, 0), (ShipPhase.Berthed, 1), (ShipPhase.AtAnchor, 0), (ShipPhase.AtAnchor, 1) }));
            CollectionAssert.AreEqual(Bytes(loaded), Bytes(Load()));

            var traffic = new BoatTraffic(Harbour());
            loaded.Boats = BoatsOn(traffic);
            loaded.Advance(alongside);
            List<Vector2> moored = loaded.Ships.Where(c => c.Phase == ShipPhase.Berthed).Select(c => traffic.Get(c.BoatId).Position).ToList();
            Assert.That(Vector2.Distance(moored[0], moored[1]), Is.EqualTo(SeaFreightBoats.BerthGapMetres).Within(1f));
        }

        static byte[] Bytes(BoatTraffic traffic)
        {
            var m = new MemoryStream();
            traffic.Write(new BinaryWriter(m));
            return m.ToArray();
        }

        [Test]
        public void TwoShipsDueTogetherKeepClearOfEachOtherOnTheWayIn()
        {
            // The fleet and the boats' own spacing together (issue #955): two ships come in from the one exit
            // in the same tick; once under way they must not sail through each other.
            var traffic = new BoatTraffic(Harbour());
            var fleet = new SeaFreightFleet { Boats = BoatsOn(traffic) };
            SeaService a = Service(1, berths: 2), b = Service(2, berths: 2);
            fleet.SetServices(new[] { a, b }, 0);
            ulong comesIn = ShipOf(fleet, a.Line).UntilTick;
            Assume.That(ShipOf(fleet, b.Line).UntilTick, Is.EqualTo(comesIn));

            float closest = float.MaxValue;
            float length = 0f;
            Run(fleet, traffic, 0, comesIn + (ulong)(2 * a.VoyageSeconds * Tps), t =>
            {
                Boat x = traffic.Get(ShipOf(fleet, a.Line).BoatId), y = traffic.Get(ShipOf(fleet, b.Line).BoatId);
                if (x == null || y == null || x.State == BoatState.Docked || y.State == BoatState.Docked) return;
                if (t < comesIn + 300UL * Tps) return; // the first minutes: the later one waits for a gap at the exit
                length = x.Type.LengthM;
                closest = Math.Min(closest, Vector2.Distance(x.Position, y.Position));
            });

            Assert.That(length, Is.GreaterThan(0f), "both were under way together");
            Assert.That(closest, Is.GreaterThanOrEqualTo(length), "never hull over hull");
        }

        [Test]
        public void ShipsOfAnOlderGameArePutOnTheWaterWhereTheyWere()
        {
            // A game with no boats: the ship half way in.
            var timed = new SeaFreightFleet();
            SeaService s = Service(1);
            timed.SetServices(new[] { s }, 0);
            ulong comesIn = ShipOf(timed, s.Line).UntilTick;
            timed.Advance(comesIn);
            ulong half = comesIn + (ulong)s.VoyageSeconds * Tps / 2;
            timed.Advance(half);
            Assert.That(ShipOf(timed, s.Line).Phase, Is.EqualTo(ShipPhase.Inbound));

            // Its save in the first layout: no boat or place per ship.
            byte[] v1 = ToLayout1(Bytes(timed), ships: 1);
            var loaded = new SeaFreightFleet();
            loaded.Read(new BinaryReader(new MemoryStream(v1)));
            Assert.That(ShipOf(loaded, s.Line).BoatId, Is.Zero, "no boat yet");

            var traffic = new BoatTraffic(Harbour());
            loaded.Boats = BoatsOn(traffic);
            loaded.Advance(half);
            CargoShip ship = ShipOf(loaded, s.Line);
            Assert.That(ship.BoatId, Is.GreaterThan(0), traffic.LastRefusal);
            Assert.That(ship.UntilTick, Is.EqualTo(ulong.MaxValue), "its boat says when it is there");
            Boat boat = traffic.Get(ship.BoatId);
            Assert.That(boat.Along, Is.EqualTo(boat.Length * 0.5f).Within(boat.Length * 0.02f), "half way in, as its voyage had gone");

            // And it saves with its boat (layout 2) and reads back the same.
            byte[] again = Bytes(loaded);
            var reread = new SeaFreightFleet();
            reread.Read(new BinaryReader(new MemoryStream(again)));
            Assert.That(ShipOf(reread, s.Line).BoatId, Is.EqualTo(ship.BoatId));
            CollectionAssert.AreEqual(again, Bytes(reread), "bit for bit");
        }

        static byte[] Bytes(SeaFreightFleet fleet)
        {
            var m = new MemoryStream();
            fleet.Write(new BinaryWriter(m));
            return m.ToArray();
        }

        /// <summary>A layout 2 save as layout 1 wrote it: the version byte, and no boat or place per ship.</summary>
        static byte[] ToLayout1(byte[] v2, int ships, int services = 1)
        {
            const int header = 1 + 4 + 8 + 8 + 4 + 8 + 4;
            const int service = 4 + 4 + 4 + 4 + 8 + 4 + 4 + 4 + 4 + 4 + 4 + 4 + 4 + 4 + 4 + 4;
            const int ship = 4 + 4 + 1 + 8 + 8;
            int shipsAt = header + 4 + service * services + 4;
            var list = new List<byte>(v2);
            for (int k = ships - 1; k >= 0; k--) list.RemoveRange(shipsAt + k * (ship + 8) + ship, 8);
            list[0] = 1;
            return list.ToArray();
        }

        // ---------------------------------------------------------------- ferries

        static FerryType Catamaran() => new FerryType
        {
            Id = "test.catamaran", Name = "Catamaran", AssetId = "core.europe-vehicles/passenger-catamaran", Passengers = 450, Seats = 400,
            CruiseSpeed = 12f, ManoeuvreSeconds = 90f, BerthSeconds = 180f, DraughtMetres = 1.8f, AirDraughtMetres = 9f, LengthMetres = 40f, BeamMetres = 11f,
        };

        /// <summary>A straight crossing of 2 km, pier to pier, with a point half way (a pier there too with <paramref name="middlePier"/>).</summary>
        static FerryRoute Crossing(float x = 0f, bool middlePier = false) =>
            FerryRoute.Of(new List<(float, float)> { (x, 0f), (x, 1000f), (x, 2000f) }, new List<bool> { true, middlePier, true });

        static FerryBoats.Line LineOf(FerryType type, FerryRoute route, int number = 1, int vessels = 2, bool running = true) =>
            new FerryBoats.Line { Number = number, Type = type, Route = route, Vessels = vessels, Running = running };

        [Test]
        public void FerriesKeepTheirTimetableOnClearWater()
        {
            FerryType type = Catamaran();
            var lines = new List<FerryBoats.Line> { LineOf(type, Crossing()) };
            var traffic = new BoatTraffic(Harbour());
            var ferries = new FerryBoats();
            ServicePlan plan = FerryService.Plan(type, lines[0].Route.SectionMetres);
            ulong end = (ulong)(2.2 * plan.CycleSeconds * Tps);
            var departures = new List<(int vessel, int leg, ulong tick, ulong planned)>();
            var wasAtPier = new bool[2];
            for (ulong t = 0; t <= end; t++)
            {
                if (t > 0) traffic.Step(SimConstants.TickSeconds);
                ferries.Step(traffic, lines, t);
                foreach (FerryBoats.Vessel v in ferries.Vessels)
                {
                    if (t > 0 && wasAtPier[v.Index] && !v.AtPier) departures.Add((v.Index, v.Leg, t, v.PlannedTick));
                    wasAtPier[v.Index] = v.AtPier;
                    Assert.That(v.LateSeconds, Is.Zero, $"vessel {v.Index} on time at {t / Tps} s");
                }
            }

            Assert.That(traffic.CountOf(FerryBoats.Owner), Is.EqualTo(2), "a boat a vessel");
            Assert.That(departures.Count, Is.GreaterThanOrEqualTo(6), "both ways, several rounds");
            foreach ((int vessel, int leg, ulong tick, ulong planned) d in departures)
            {
                Assert.That(d.tick, Is.EqualTo(d.planned).Within(1UL), "left at its time");
                double expected = FerryBoats.NextDeparture(lines[0], d.vessel, d.leg, d.tick / (double)Tps - 1.0);
                Assert.That(d.tick / (double)Tps, Is.EqualTo(expected).Within(0.1), "the timetable's time for that crossing");
            }

            Boat boat = traffic.Boats[0];
            Assert.That(boat.Type.Id, Is.EqualTo(FerryBoats.TypePrefix + type.Id));
            Assert.That(boat.Type.Model, Is.EqualTo(type.AssetId));
            Assert.That(boat.Type.LengthM, Is.EqualTo(type.LengthMetres));
            Assert.That(boat.Type.BeamM, Is.EqualTo(type.BeamMetres));
            Assert.That(boat.Type.Kind, Is.EqualTo(BoatKind.Ferry));
        }

        [Test]
        public void AFerryHeldUpRunsLateThenTheRestAtTheEndTakesItUp()
        {
            FerryType type = Catamaran();
            // Three piers: no rest at the middle one to take a delay up.
            var lines = new List<FerryBoats.Line> { LineOf(type, Crossing(middlePier: true), vessels: 1) };
            var traffic = new BoatTraffic(Harbour());
            var ferries = new FerryBoats();
            ServicePlan plan = FerryService.Plan(type, lines[0].Route.SectionMetres);
            ulong t = 0;
            ferries.Step(traffic, lines, t);

            // Sail until it is under way, then hold the boat (the water is not clear) for two minutes.
            while (ferries.Vessels[0].AtPier || traffic.Boats[0].Along < 300f)
            {
                t++;
                traffic.Step(SimConstants.TickSeconds);
                ferries.Step(traffic, lines, t);
            }

            int leg = ferries.Vessels[0].Leg;
            Assert.That(leg, Is.Zero, "out to the middle pier");
            for (int k = 0; k < 120 * Tps; k++) ferries.Step(traffic, lines, ++t);
            while (!ferries.Vessels[0].AtPier)
            {
                t++;
                traffic.Step(SimConstants.TickSeconds);
                ferries.Step(traffic, lines, t);
            }

            FerryBoats.Vessel late = ferries.Vessels[0];
            Assert.That(late.LateSeconds, Is.GreaterThan(30), "came in late, leaves late");
            Assert.That(late.DueTick - t, Is.EqualTo((ulong)(type.BerthSeconds * Tps)).Within(1UL), "after its berth time only");
            Assert.That(ferries.LateSeconds(1), Is.EqualTo(late.LateSeconds));

            // At the end of the line the rest takes the delay up: it leaves the next crossing on time.
            int rested = -1;
            for (int k = 0; k < (int)(plan.CycleSeconds * Tps) && rested < 0; k++)
            {
                t++;
                traffic.Step(SimConstants.TickSeconds);
                ferries.Step(traffic, lines, t);
                FerryBoats.Vessel v = ferries.Vessels[0];
                if (v.AtPier && v.Leg == 2) rested = v.LateSeconds;
            }

            Assert.That(rested, Is.Zero, $"back on time after the {plan.LayoverSeconds} s rest");
        }

        [Test]
        public void FerriesOfAnOlderGameStartWhereTheClockHasThemAndSaveTheirPlace()
        {
            FerryType type = Catamaran();
            var lines = new List<FerryBoats.Line> { LineOf(type, Crossing()) };
            ServicePlan plan = FerryService.Plan(type, lines[0].Route.SectionMetres);
            double span = FerryService.SectionSeconds(type, 2000f);
            double moving = span - type.BerthSeconds;
            // A third of the way through the first crossing of vessel 0.
            ulong at = (ulong)(plan.CycleSeconds * 10 * Tps + moving / 3 * Tps);
            var traffic = new BoatTraffic(Harbour());
            var ferries = new FerryBoats();
            ferries.Step(traffic, lines, at);
            FerryBoats.Vessel first = ferries.Vessels[0];
            Assert.That(first.AtPier, Is.False);
            Assert.That(first.Leg, Is.Zero);
            Boat boat = traffic.Get(first.BoatId);
            Assert.That(boat.Along, Is.EqualTo(2000f / 3f).Within(20f), "as far as the clock has it");
            FerryBoats.Vessel second = ferries.Vessels[1];
            Assert.That(traffic.Get(second.BoatId), Is.Not.Null, "the other vessel too");

            // Saved and read back: the same vessels on the same boats.
            var m = new MemoryStream();
            ferries.Write(new BinaryWriter(m));
            var reread = new FerryBoats();
            reread.Read(new BinaryReader(new MemoryStream(m.ToArray())));
            Assert.That(reread.Vessels.Count, Is.EqualTo(2));
            Assert.That(reread.Vessels[0].BoatId, Is.EqualTo(first.BoatId));
            Assert.That(reread.Vessels[0].PlannedTick, Is.EqualTo(first.PlannedTick));
            int boats = traffic.Count;
            reread.Step(traffic, lines, at + 1);
            Assert.That(traffic.Count, Is.EqualTo(boats), "it finds its boats again rather than putting new ones on");

            // A line whose way changed puts its vessels on again; a line removed takes them off.
            var moved = new List<FerryBoats.Line> { LineOf(type, Crossing(50f)) };
            reread.Step(traffic, moved, at + 2);
            Assert.That(traffic.CountOf(FerryBoats.Owner), Is.EqualTo(2));
            Assert.That(traffic.Get(reread.Vessels[0].BoatId).Position.X, Is.EqualTo(50f).Within(0.1f));
            reread.Step(traffic, new List<FerryBoats.Line>(), at + 3);
            Assert.That(traffic.CountOf(FerryBoats.Owner), Is.Zero);
            Assert.That(reread.Vessels.Count, Is.Zero);

            var newer = new MemoryStream();
            new BinaryWriter(newer).Write((byte)(FerryBoats.SaveVersion + 1));
            newer.Position = 0;
            Assert.Throws<InvalidDataException>(() => new FerryBoats().Read(new BinaryReader(newer)));
        }

        [Test]
        public void ANightWithoutServiceIsNotLateness()
        {
            FerryType type = Catamaran();
            var lines = new List<FerryBoats.Line> { LineOf(type, Crossing(), vessels: 1, running: false) };
            var traffic = new BoatTraffic(Harbour());
            var ferries = new FerryBoats();
            ServicePlan plan = FerryService.Plan(type, lines[0].Route.SectionMetres);
            ulong t = 0;
            for (; t < (ulong)(1.5 * plan.CycleSeconds * Tps); t++)
            {
                if (t > 0) traffic.Step(SimConstants.TickSeconds);
                ferries.Step(traffic, lines, t);
            }

            Assert.That(ferries.Vessels[0].AtPier, Is.True, "waits at the pier while the line does not run");
            lines[0] = LineOf(type, Crossing(), vessels: 1, running: true);
            bool left = false;
            for (ulong k = 0; k < (ulong)(plan.CycleSeconds * Tps) && !left; k++, t++)
            {
                traffic.Step(SimConstants.TickSeconds);
                ferries.Step(traffic, lines, t);
                left = !ferries.Vessels[0].AtPier;
            }

            Assert.That(left, Is.True, "sails at its next time once the line runs");
            Assert.That(ferries.Vessels[0].LateSeconds, Is.Zero);
        }

        // ---------------------------------------------------------------- cost

        [Test]
        public void TheFleetsCostLittleATickWithTwoThousandBoats()
        {
            WaterwayNetwork net = Harbour();
            var traffic = new BoatTraffic(net);
            var fleet = new SeaFreightFleet { Boats = BoatsOn(traffic) };
            var services = new List<SeaService>();
            for (int k = 0; k < 8; k++) services.Add(Service(10 + k, berths: 4, ships: SeaFreight.MaxShips));
            fleet.SetServices(services, 0);

            FerryType type = Catamaran();
            var lines = new List<FerryBoats.Line>();
            for (int k = 0; k < 40; k++) lines.Add(LineOf(type, Crossing(-1900f + k * 95f), number: k + 1, vessels: 4));
            var ferries = new FerryBoats();
            ferries.Step(traffic, lines, 0);

            // The rest of the 2 000 are other boats on the channel.
            BoatType launch = BoatTypes.Get("motor-launch");
            while (traffic.Count < traffic.MaxBoats - SeaFreight.MaxShips * services.Count)
            {
                Assert.That(traffic.Spawn(launch, Exit, new Vector2(0f, 1000f), "test"), Is.Not.Null, traffic.LastRefusal);
            }

            // Bring every cargo ship in at once.
            ulong t = 0;
            foreach (CargoShip c in fleet.Ships) t = Math.Max(t, c.UntilTick);
            fleet.Advance(t);
            Assert.That(traffic.CountOf(SeaFreightBoats.Owner), Is.EqualTo(SeaFreight.MaxShips * services.Count), traffic.LastRefusal);

            // A few ticks first, so the timing is not the code's first run.
            for (int k = 1; k <= 30; k++)
            {
                fleet.Advance(t + (ulong)k);
                ferries.Step(traffic, lines, t + (ulong)k);
            }

            t += 30;
            const int ticks = 300;
            var watch = Stopwatch.StartNew();
            for (int k = 1; k <= ticks; k++)
            {
                fleet.Advance(t + (ulong)k);
                ferries.Step(traffic, lines, t + (ulong)k);
            }

            watch.Stop();
            double perTick = watch.Elapsed.TotalMilliseconds / ticks;
            TestContext.WriteLine($"#955 fleets with {traffic.Count} boats ({traffic.CountOf(SeaFreightBoats.Owner)} cargo ships, {traffic.CountOf(FerryBoats.Owner)} ferries): {perTick:F3} ms a tick");
            Assert.That(perTick, Is.LessThan(5.0), "the fleets' own bookkeeping, boats' moves aside");
        }
    }
}
