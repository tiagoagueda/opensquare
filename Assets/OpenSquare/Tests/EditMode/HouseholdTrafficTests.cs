using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.People;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;
using PeopleMode = OpenSquare.Core.People.TravelMode;

namespace OpenSquare.Tests
{
    /// <summary>Household trips as agents in traffic (issue 170): handed over, reported back with their weight, cars only when free, saved.</summary>
    public class HouseholdTrafficTests
    {
        /// <summary>A crossroads at the origin, arms 200 m long, with sidewalks and parking (as in the parking tests).</summary>
        static TrafficNetwork Street()
        {
            var input = new Lanes.NetworkInput();
            input.Nodes.Add(new Lanes.NetworkInput.Node { Position = float3.zero });
            float3[] ends = { new float3(200, 0, 0), new float3(0, 0, 200), new float3(-200, 0, 0), new float3(0, 0, -200) };
            for (int i = 0; i < ends.Length; i++)
            {
                input.Nodes.Add(new Lanes.NetworkInput.Node { Position = ends[i] });
                input.Segments.Add(new Lanes.NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, ends[i]), Section = Lanes.RoadPresets.Get(Lanes.RoadPresets.LocalStreetParking),
                });
            }

            input.ShapeJunctions();
            return Lanes.TrafficNetworkAdapter.Build(Lanes.LaneNetworkBuilder.Build(input)).Network;
        }

        static TripRequest Trip(ulong id, uint household, PeopleMode mode, float3 from, float3 to, byte car = 1, ushort weight = 1) => new TripRequest
        {
            TripId = id,
            Household = Entity.Null,
            HouseholdId = household,
            PersonId = id * 10,
            From = new PlaceRef(PlaceKind.Home, 1, from),
            To = new PlaceRef(PlaceKind.Work, 2, to),
            Purpose = TripPurpose.Work,
            CarAvailable = car,
            Mode = mode,
            Weight = weight,
        };

        static readonly float3 Home = new float3(150, 0, 12);
        static readonly float3 Work = new float3(-12, 0, -150);

        static ulong Run(TrafficSim sim, HouseholdTraffic trips, ulong tick, int ticks, List<TripOutcome> ended)
        {
            for (int i = 0; i < ticks; i++)
            {
                sim.Step(++tick);
                trips.Follow(sim, tick);
                trips.Cruise(tick);
                trips.TakeEnded(ended);
            }

            return tick;
        }

        static ulong Minutes(int m) => (ulong)(m * 60 * SimConstants.TicksPerSecond);

        [Test]
        public void WalksAndDrivesArriveAndComeBackWithTheirWeight()
        {
            var sim = new TrafficSim(Street());
            var trips = new HouseholdTraffic();
            trips.Follow(sim, 0);
            TripRequest walk = Trip(1, 7, PeopleMode.Walk, Home, Work, weight: 7);
            TripRequest drive = Trip(2, 8, PeopleMode.Car, Home, Work, weight: 7);
            Assert.That(trips.TryHandOver(ref walk, 1, 0), Is.True);
            Assert.That(trips.TryHandOver(ref drive, 1, 0), Is.True);
            Assert.That(trips.OnTheWay, Is.EqualTo(2));
            Assert.That(trips.CarsOut(8), Is.EqualTo(1));

            var ended = new List<TripOutcome>();
            Run(sim, trips, 0, (int)Minutes(20), ended);

            Assert.That(ended.Count, Is.EqualTo(2));
            Assert.That(trips.OnTheWay, Is.EqualTo(0));
            Assert.That(trips.CarsOut(8), Is.EqualTo(0), "the car is free again when it arrives");
            TripOutcome car = ended.Find(o => o.TripId == 2);
            TripOutcome foot = ended.Find(o => o.TripId == 1);
            Assert.That(car.Arrived, Is.EqualTo(1));
            Assert.That(foot.Arrived, Is.EqualTo(1));
            Assert.That(car.Mode, Is.EqualTo(PeopleMode.Car));
            Assert.That(foot.Mode, Is.EqualTo(PeopleMode.Walk));
            Assert.That(car.Weight, Is.EqualTo(7), "statistics count the trips a sample stands for");
            Assert.That(foot.Weight, Is.EqualTo(7));
            Assert.That(car.TravelSeconds, Is.GreaterThan(0));
            Assert.That(foot.TravelSeconds, Is.GreaterThan(car.TravelSeconds), "walking takes longer than driving");
            Assert.That(car.HouseholdId, Is.EqualTo(8u));
            Assert.That(car.PersonId, Is.EqualTo(20UL));
        }

        [Test]
        public void ACarTripNeedsAFreeCar()
        {
            var sim = new TrafficSim(Street());
            var trips = new HouseholdTraffic();
            trips.Follow(sim, 0);
            TripRequest first = Trip(1, 5, PeopleMode.Car, Home, Work);
            TripRequest second = Trip(2, 5, PeopleMode.Car, Home, Work);
            TripRequest noCar = Trip(3, 6, PeopleMode.Car, Home, Work, car: 0);
            Assert.That(trips.TryHandOver(ref first, 1, 0), Is.True);
            Assert.That(trips.TryHandOver(ref second, 1, 0), Is.True, "short enough to walk");
            Assert.That(second.Mode, Is.EqualTo(PeopleMode.Walk), "the household's only car is on the road");
            Assert.That(trips.TryHandOver(ref noCar, 2, 0), Is.True);
            Assert.That(noCar.Mode, Is.EqualTo(PeopleMode.Walk), "the day planner gave this trip no car");
            Assert.That(trips.CarsOut(5), Is.EqualTo(1));
            Assert.That(trips.Stats.NoFreeCar, Is.EqualTo(2));

            // Too far to walk: left to the stand-in, by public transport.
            TripRequest far = Trip(4, 5, PeopleMode.Car, Home, new float3(5000, 0, 0));
            Assert.That(trips.TryHandOver(ref far, 1, 0), Is.False);
            Assert.That(far.Mode, Is.EqualTo(PeopleMode.PublicTransport));
        }

        [Test]
        public void TripsTrafficCannotCarryStayWithTheStandIn()
        {
            var trips = new HouseholdTraffic();
            TripRequest walk = Trip(1, 1, PeopleMode.Walk, Home, Work);
            Assert.That(trips.TryHandOver(ref walk, 0, 0), Is.False, "no traffic yet");

            var sim = new TrafficSim(Street());
            trips.Follow(sim, 0);
            TripRequest transit = Trip(2, 1, PeopleMode.PublicTransport, Home, Work);
            TripRequest undecided = Trip(3, 1, PeopleMode.None, Home, Work);
            TripRequest offRoad = Trip(4, 1, PeopleMode.Walk, new float3(3000, 0, 3000), Work);
            Assert.That(trips.TryHandOver(ref transit, 1, 0), Is.False);
            Assert.That(trips.TryHandOver(ref undecided, 1, 0), Is.False);
            Assert.That(trips.TryHandOver(ref offRoad, 1, 0), Is.False);
            Assert.That(trips.Stats.NoRoad, Is.EqualTo(1));
            Assert.That(trips.OnTheWay, Is.EqualTo(0));
        }

        [Test]
        public void TrafficThatGoesSettlesItsTripsWithAnEstimate()
        {
            var sim = new TrafficSim(Street());
            var trips = new HouseholdTraffic();
            trips.Follow(sim, 0);
            TripRequest drive = Trip(1, 1, PeopleMode.Car, Home, Work);
            Assert.That(trips.TryHandOver(ref drive, 1, 0), Is.True);
            trips.Follow(null, 10);
            var ended = new List<TripOutcome>();
            trips.TakeEnded(ended);
            Assert.That(ended.Count, Is.EqualTo(1));
            Assert.That(ended[0].Arrived, Is.EqualTo(1));
            Assert.That(ended[0].TravelSeconds, Is.GreaterThan(0));
            Assert.That(trips.CarsOut(1), Is.EqualTo(0));
            Assert.That(trips.Stats.Estimated, Is.EqualTo(1));
        }

        [Test]
        public void ASavedGameGoesOnLikeTheOriginal()
        {
            var sim = new TrafficSim(Street());
            var trips = new HouseholdTraffic();
            trips.Follow(sim, 0);
            for (ulong i = 0; i < 6; i++)
            {
                TripRequest t = Trip(i + 1, (uint)(i % 3), i % 2 == 0 ? PeopleMode.Walk : PeopleMode.Car, Home + new float3(0, 0, i), Work, weight: 30);
                Assert.That(trips.TryHandOver(ref t, 2, 0), Is.True);
            }

            var before = new List<TripOutcome>();
            ulong tick = Run(sim, trips, 0, 300, before);

            // Save the traffic and the trips, as the save sections do.
            byte[] simBytes, tripBytes;
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms)) sim.WriteState(w);
                simBytes = ms.ToArray();
            }

            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms)) trips.WriteState(w, e => { w.Write(e.Index); w.Write(e.Version); }, v => { w.Write(v.x); w.Write(v.y); w.Write(v.z); }, sim);
                tripBytes = ms.ToArray();
            }

            TrafficSim loadedSim;
            using (var r = new BinaryReader(new MemoryStream(simBytes))) loadedSim = TrafficSim.ReadState(r, Street());
            var loaded = new HouseholdTraffic();
            using (var r = new BinaryReader(new MemoryStream(tripBytes)))
            {
                loaded.ReadState(r, () => new Entity { Index = r.ReadInt32(), Version = r.ReadInt32() }, () => new float3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), loadedSim, tick);
            }

            Assert.That(loaded.OnTheWay, Is.EqualTo(trips.OnTheWay));
            Assert.That(loaded.Stats.Sent, Is.EqualTo(trips.Stats.Sent));

            var original = new List<TripOutcome>();
            var resumed = new List<TripOutcome>();
            Run(sim, trips, tick, (int)Minutes(20), original);
            Run(loadedSim, loaded, tick, (int)Minutes(20), resumed);

            Assert.That(original.Count, Is.GreaterThan(0));
            Assert.That(resumed.Count, Is.EqualTo(original.Count));
            for (int i = 0; i < original.Count; i++)
            {
                Assert.That(resumed[i].TripId, Is.EqualTo(original[i].TripId));
                Assert.That(resumed[i].TravelSeconds, Is.EqualTo(original[i].TravelSeconds));
                Assert.That(resumed[i].Arrived, Is.EqualTo(original[i].Arrived));
                Assert.That(resumed[i].Weight, Is.EqualTo((ushort)30));
            }

            Assert.That(loaded.OnTheWay, Is.EqualTo(0));
            Assert.That(trips.OnTheWay, Is.EqualTo(0));

            // The trips on foot that arrived, for the statistics (#590): as the outcomes say, before and after the save alike.
            int walked = 0;
            foreach (TripOutcome o in before) if (o.Mode == PeopleMode.Walk && o.Arrived == 1) walked++;
            foreach (TripOutcome o in original) if (o.Mode == PeopleMode.Walk && o.Arrived == 1) walked++;
            Assert.That(walked, Is.GreaterThan(0), "the walks arrived");
            Assert.That(trips.Stats.WalksArrived, Is.EqualTo(walked));
            Assert.That(loaded.Stats.WalksArrived, Is.EqualTo(trips.Stats.WalksArrived));
        }

        // ------------------------------------------------------------ parking (issue 172)

        const ulong HomeBuilding = 100;
        const ulong WorkBuilding = 200;

        /// <summary>
        /// Flats at <see cref="Home"/> (north of the east arm, facing it) with a
        /// basement garage, and offices at <see cref="Work"/> (west of the south
        /// arm, facing it) with a small yard.
        /// </summary>
        static List<BuildingBays> Buildings(int officeYard = 4) => new List<BuildingBays>
        {
            new BuildingBays
            {
                Building = HomeBuilding, Footprint = new BuildingFootprint(150, 18, 0, -1, 8, 8), EntranceX = 150, EntranceZ = 6, Yard = 2, Basement = 10,
            },
            new BuildingBays
            {
                Building = WorkBuilding, Footprint = new BuildingFootprint(-20, -150, 1, 0, 8, 10), EntranceX = -6, EntranceZ = -150, Yard = officeYard,
            },
        };

        static ParkingTraffic Bays(TrafficSim sim, int officeYard = 4)
        {
            var parking = new ParkingTraffic();
            parking.Rebuild(sim, new List<(long, TransportFacility)>(), TransportRules.Default(), Buildings(officeYard));
            return parking;
        }

        static HouseholdCars Owner(int cars) => new HouseholdCars { Cars = cars, HomeId = 1, HomeBuilding = HomeBuilding, Home = Home.xz };

        static TripRequest BackHome(ulong id, uint household, ulong person, PeopleMode mode) => new TripRequest
        {
            TripId = id,
            Household = Entity.Null,
            HouseholdId = household,
            PersonId = person,
            From = new PlaceRef(PlaceKind.Work, 2, Work),
            To = new PlaceRef(PlaceKind.Home, 1, Home),
            Purpose = TripPurpose.Home,
            CarAvailable = 1,
            Mode = mode,
            Weight = 1,
        };

        [Test]
        public void CarsParkAtHomeDriveToABayAtWorkAndComeHomeWithTheirDriver()
        {
            var sim = new TrafficSim(Street());
            ParkingTraffic parking = Bays(sim);
            ParkingSupply supply = parking.Supply;
            Assert.That(supply.CapacityOf(ParkingPlaceKind.Building), Is.EqualTo(16));
            Assert.That(supply.BuildingPlace(HomeBuilding, true).Reachable, Is.True, "the garage ramp meets the street");
            Assert.That(supply.BuildingPlace(WorkBuilding, false).Reachable, Is.True);

            var trips = new HouseholdTraffic { Parking = parking };
            trips.Follow(sim, 0);
            trips.KeepHome(5, Owner(1));
            Assert.That(trips.CarsAtHome(5), Is.EqualTo(1));
            Assert.That(trips.CarsOf(5), Has.Member((ParkingSupply.BuildingKey(HomeBuilding, true), true)), "residents park in the basement");
            Assert.That(supply.BuildingPlace(HomeBuilding, true).Parked, Is.EqualTo(1));

            TripRequest go = Trip(1, 5, PeopleMode.Car, Home, Work);
            Assert.That(trips.TryHandOver(ref go, Owner(1), 0), Is.True);
            Assert.That(trips.CarsAtHome(5), Is.EqualTo(0));
            Assert.That(supply.BuildingPlace(HomeBuilding, true).Parked, Is.EqualTo(0), "the car left the garage");
            Assert.That(supply.BuildingPlace(WorkBuilding, false).Reserved, Is.EqualTo(1), "a bay is held in the offices' yard");

            var ended = new List<TripOutcome>();
            ulong tick = Run(sim, trips, 0, (int)Minutes(20), ended);
            Assert.That(ended.Count, Is.EqualTo(1));
            Assert.That(ended[0].Arrived, Is.EqualTo(1));
            Assert.That(trips.CarsAway(5), Is.EqualTo(1));
            Assert.That(trips.HasCarAway(5, go.PersonId), Is.True);
            Assert.That(supply.BuildingPlace(WorkBuilding, false).Parked, Is.EqualTo(1));
            Assert.That(trips.Stats.ParkedInBuildings, Is.EqualTo(1));

            // Another member of the household finds no car at home: it is at work.
            TripRequest other = Trip(3, 5, PeopleMode.Car, Home, Work);
            Assert.That(trips.TryHandOver(ref other, Owner(1), tick), Is.True);
            Assert.That(other.Mode, Is.EqualTo(PeopleMode.Walk));

            // The driver's trip home takes the car, whatever mode was chosen.
            TripRequest back = BackHome(2, 5, go.PersonId, PeopleMode.Walk);
            Assert.That(trips.TryHandOver(ref back, Owner(1), tick), Is.True);
            Assert.That(back.Mode, Is.EqualTo(PeopleMode.Car));
            Assert.That(supply.BuildingPlace(WorkBuilding, false).Parked, Is.EqualTo(0));
            Assert.That(supply.BuildingPlace(HomeBuilding, true).Reserved, Is.EqualTo(1));

            ended.Clear();
            Run(sim, trips, tick, (int)Minutes(30), ended);
            Assert.That(ended.Exists(o => o.TripId == 2 && o.Arrived == 1 && o.Mode == PeopleMode.Car), Is.True);
            Assert.That(trips.CarsAway(5), Is.EqualTo(0));
            Assert.That(trips.CarsAtHome(5), Is.EqualTo(1));
            Assert.That(supply.BuildingPlace(HomeBuilding, true).Parked, Is.EqualTo(1), "back in the garage");
            Assert.That(trips.Stats.ParkedInBuildings, Is.EqualTo(2));
        }

        [TearDown]
        public void NoRiders() => MotorcycleRules.Clear();

        [Test]
        public void ARiderParksAMotorcycleAtHomeAndAtWorkAndTheSaveKnowsIt()
        {
            MotorcycleRules.Set(1000, null, null); // everyone rides (issue #935)
            var sim = new TrafficSim(Street());
            ParkingTraffic parking = Bays(sim, officeYard: 1);
            ParkingSupply supply = parking.Supply;
            var trips = new HouseholdTraffic { Parking = parking };
            trips.Follow(sim, 0);
            trips.KeepHome(5, Owner(1));
            Assert.That(trips.MotorcyclesStanding(5), Is.EqualTo(1));
            Assert.That(supply.BuildingPlace(HomeBuilding, true).MotorcyclesParked, Is.EqualTo(1));
            Assert.That(supply.BuildingPlace(HomeBuilding, true).Parked, Is.EqualTo(0));

            // Three share the offices' only bay.
            for (uint h = 5; h < 8; h++)
            {
                TripRequest go = Trip(h, h, PeopleMode.Car, Home, Work);
                Assert.That(trips.TryHandOver(ref go, Owner(1), 0), Is.True);
            }

            Assert.That(supply.BuildingPlace(WorkBuilding, false).MotorcyclesReserved, Is.EqualTo(3));
            var ended = new List<TripOutcome>();
            ulong tick = Run(sim, trips, 0, (int)Minutes(20), ended);
            Assert.That(supply.BuildingPlace(WorkBuilding, false).MotorcyclesParked, Is.EqualTo(3));
            Assert.That(trips.MotorcyclesStanding(5), Is.EqualTo(1));

            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms)) trips.WriteState(w, e => { w.Write(e.Index); w.Write(e.Version); }, v => { w.Write(v.x); w.Write(v.y); w.Write(v.z); }, sim);
                bytes = ms.ToArray();
            }

            var loaded = new HouseholdTraffic { Parking = parking };
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                loaded.ReadState(r, () => new Entity { Index = r.ReadInt32(), Version = r.ReadInt32() }, () => new float3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), sim, tick);
            }

            Assert.That(loaded.MotorcyclesStanding(5), Is.EqualTo(1));
            Assert.That(loaded.CarsAway(5), Is.EqualTo(1));

            TripRequest back = BackHome(20, 5, 50, PeopleMode.Walk);
            Assert.That(loaded.TryHandOver(ref back, Owner(1), tick), Is.True);
            Assert.That(supply.BuildingPlace(WorkBuilding, false).MotorcyclesParked, Is.EqualTo(2), "it left its place in the bay");
        }

        [Test]
        public void WithTheYardFullCarsTakeTheNearestKerb()
        {
            var sim = new TrafficSim(Street());
            ParkingTraffic parking = Bays(sim, officeYard: 1);
            var trips = new HouseholdTraffic { Parking = parking };
            trips.Follow(sim, 0);
            TripRequest first = Trip(1, 1, PeopleMode.Car, Home, Work);
            TripRequest second = Trip(2, 2, PeopleMode.Car, Home, Work);
            Assert.That(trips.TryHandOver(ref first, Owner(1), 0), Is.True);
            Assert.That(trips.TryHandOver(ref second, Owner(1), 0), Is.True);
            Assert.That(parking.Supply.BuildingPlace(WorkBuilding, false).Reserved, Is.EqualTo(1));
            Assert.That(parking.Supply.Reserved, Is.EqualTo(2), "the second holds a public bay");

            var ended = new List<TripOutcome>();
            Run(sim, trips, 0, (int)Minutes(20), ended);
            Assert.That(ended.Count, Is.EqualTo(2));
            Assert.That(trips.Stats.ParkedInBuildings, Is.EqualTo(1));
            Assert.That(trips.Stats.ParkedPublic, Is.EqualTo(1));
            Assert.That(parking.Supply.ParkedIn(ParkingPlaceKind.Kerb), Is.EqualTo(1));
            Assert.That(trips.CarsOf(2)[0].home, Is.False);
            Assert.That(parking.Supply.ByKey(trips.CarsOf(2)[0].place)?.Kind, Is.EqualTo(ParkingPlaceKind.Kerb), "a kerb stretch");

            // A trip to the offices' parking by the stand-in kind of car trip never takes their bays.
            Assert.That(parking.Supply.NearestFree(-6, -150, 50)?.Private ?? false, Is.False);
        }

        const long CarPark = 77, HourMs = 3_600_000;

        /// <summary>A car park by the offices, which have no yard, and kerbs dearer than it.</summary>
        static ParkingTraffic CarParkByTheOffices(TrafficSim sim, long carParkFee, TransportOwner owner)
        {
            var parking = new ParkingTraffic();
            var lot = new TransportFacility { Type = new FixedString64Bytes("parking.surface"), Position = new float3(-30, 0, -150), Yaw = math.PI * 0.5f, Levels = 1 };
            TransportRules rules = TransportRules.Default();
            rules.ParkingFeePerHourCents = carParkFee;
            rules.StreetParkingFeePerHourCents = 900;
            rules.ParkingOwner = owner;
            parking.Rebuild(sim, new List<(long, TransportFacility)> { (CarPark, lot) }, rules, Buildings(officeYard: 0));
            return parking;
        }

        static Core.Economy.MunicipalBudget NewBudget() => Core.Economy.EconomySession.Start(42, Core.Calendar.GameCalendar.DefaultStartMs, false).Budget;

        static long ParkingFees(Core.Economy.MunicipalBudget budget) => budget.Current.Income.TryGetValue("fee:parking", out long cents) ? cents : 0;

        /// <summary>
        /// What the city's parking earned from an hour's shopping that starts at 08:00, the calendar running
        /// <paramref name="scale"/> times as fast as the cars: each trip is handed out when the calendar says so, wherever the
        /// car is, and the daily round comes every midnight, for twenty minutes of traffic.
        /// </summary>
        static long ParkingIncome(int scale, long carParkFee, TransportOwner owner, bool withCar, out HouseholdTraffic trips)
        {
            var sim = new TrafficSim(Street());
            ParkingTraffic parking = CarParkByTheOffices(sim, carParkFee, owner);
            trips = new HouseholdTraffic { Parking = parking };
            trips.Follow(sim, 0);
            Core.Economy.MunicipalBudget budget = NewBudget();
            var households = new List<(uint id, HouseholdCars cars)> { (5, Owner(1)) };
            trips.Sweep(0, 0, households);

            TripRequest go = Trip(1, 5, PeopleMode.Car, Home, Work, weight: 30);
            go.Purpose = TripPurpose.Shopping;
            go.DepartCalendarMs = 8 * HourMs;
            TripRequest back = BackHome(2, 5, go.PersonId, PeopleMode.Walk);
            back.Weight = 30;
            back.DepartCalendarMs = 9 * HourMs;
            if (withCar) Assert.That(trips.TryHandOver(ref go, Owner(1), 0), Is.True);
            var ended = new List<TripOutcome>();
            bool sentBack = false;
            for (ulong tick = 0; tick < Minutes(20);)
            {
                tick = Run(sim, trips, tick, 1, ended);
                long now = 8 * HourMs + (long)tick * 1000 * scale / SimConstants.TicksPerSecond;
                long day = now / Core.Calendar.GameCalendar.MsPerDay;
                if (trips.SweepDue(day)) trips.Sweep(day, now, households);
                if (!sentBack && now >= back.DepartCalendarMs)
                {
                    sentBack = true;
                    if (withCar && scale == 720) Assert.That(trips.CarsOut(5), Is.EqualTo(1), "still driving there when the trip home is due");
                    trips.TryHandOver(ref back, Owner(1), tick);
                }
            }

            Assert.That(sentBack, Is.True);
            Assert.That(trips.CarsAway(5), Is.Zero, "driven or fetched home");
            return ParkingFees(budget);
        }

        /// <summary>Runs a test with an economy of its own, and puts the one before back.</summary>
        static void WithAnEconomy(System.Action test)
        {
            Core.Economy.GoodsCatalog catalog = Core.Economy.EconomySession.Catalog;
            Core.Economy.IFiscalRules fiscal = Core.Economy.EconomySession.Rules;
            Core.Economy.EconomySession.Prepare(new Core.Economy.GoodsCatalog(), new Core.Economy.FixedFiscalRules());
            try
            {
                test();
            }
            finally
            {
                Core.Economy.EconomySession.Reset();
                Core.Economy.EconomySession.Prepare(catalog, fiscal);
            }
        }

        /// <summary>Issue #1785: a resident's car pays the town's car park once for the stay planned, times the trips it stands for, whether or not the trip home finds it there.</summary>
        [Test]
        public void ACarParkingInACarParkPaysForItsStayAtEveryPace([Values(24, 720)] int scale)
        {
            WithAnEconomy(() =>
            {
                Assert.That(ParkingIncome(scale, 120, TransportOwner.Municipal, true, out HouseholdTraffic trips), Is.EqualTo(120 * 30), "an hour at €1.20 for thirty cars");
                Assert.That(trips.Parking.Zones.Stats.CarsCharged, Is.Zero, "the zones' figures are the kerbs'");
                Assert.That(ParkingIncome(scale, 0, TransportOwner.Municipal, true, out _), Is.Zero, "a free car park brings nothing");
                Assert.That(ParkingIncome(scale, 120, TransportOwner.Private, true, out _), Is.Zero, "nor one that is not the town's");
                // Who parks and rides pays as they set off and leaves no car of the household's here: nothing more on the way home.
                Assert.That(ParkingIncome(scale, 120, TransportOwner.Municipal, false, out _), Is.Zero);
            });
        }

        /// <summary>A car kept at home in the town's car park pays for a night once a calendar day, and nothing more as it drives off.</summary>
        [Test]
        public void ACarKeptAtHomeInACarParkPaysOnceADay()
        {
            WithAnEconomy(() =>
            {
                var sim = new TrafficSim(Street());
                var trips = new HouseholdTraffic { Parking = CarParkByTheOffices(sim, 120, TransportOwner.Municipal) };
                trips.Follow(sim, 0);
                Core.Economy.MunicipalBudget budget = NewBudget();
                var owner = new HouseholdCars { Cars = 2, HomeId = 1, Home = new float2(-30, -150) };
                var households = new List<(uint id, HouseholdCars cars)> { (5, owner) };
                const long Night = 12 * 120;
                for (int day = 0; day < 3; day++)
                {
                    trips.Sweep(day, day * Core.Calendar.GameCalendar.MsPerDay, households);
                    Assert.That(trips.CarsOf(5).TrueForAll(car => car.place == CarPark), Is.True);
                    Assert.That(ParkingFees(budget), Is.EqualTo((day + 1) * 2 * Night), "two cars, a night each");
                }

                TripRequest go = Trip(1, 5, PeopleMode.Car, new float3(-30, 0, -150), Home);
                Assert.That(trips.TryHandOver(ref go, owner, 0), Is.True);
                Assert.That(ParkingFees(budget), Is.EqualTo(3 * 2 * Night));
            });
        }

        [Test]
        public void TheDailyRoundFetchesCarsLeftOutAndForgetsHouseholdsThatLeft()
        {
            var sim = new TrafficSim(Street());
            ParkingTraffic parking = Bays(sim);
            ParkingSupply supply = parking.Supply;
            var trips = new HouseholdTraffic { Parking = parking };
            trips.Follow(sim, 0);
            TripRequest go = Trip(1, 5, PeopleMode.Car, Home, Work);
            go.DepartCalendarMs = 0;
            Assert.That(trips.TryHandOver(ref go, Owner(2), 0), Is.True);
            var ended = new List<TripOutcome>();
            Run(sim, trips, 0, (int)Minutes(20), ended);
            Assert.That(trips.CarsAway(5), Is.EqualTo(1));

            // Day 0: household 5 has two cars; one waits at work, one at home in the garage. Household 9 has one.
            var households = new List<(uint id, HouseholdCars cars)> { (5, Owner(2)), (9, Owner(1)) };
            Assert.That(trips.SweepDue(0), Is.True);
            trips.Sweep(0, Core.Calendar.GameCalendar.MsPerDay / 2, households);
            Assert.That(trips.SweepDue(0), Is.False);
            Assert.That(trips.CarsAway(5), Is.EqualTo(1), "only half a day out");
            Assert.That(trips.CarsAtHome(5), Is.EqualTo(1));
            Assert.That(trips.CarsAtHome(9), Is.EqualTo(1));
            Assert.That(supply.BuildingPlace(HomeBuilding, true).Parked, Is.EqualTo(2));

            // Day 1: nobody drove the car home; household 9 left the city and household 5 sold a car.
            trips.Sweep(1, Core.Calendar.GameCalendar.MsPerDay + 1, new List<(uint id, HouseholdCars cars)> { (5, Owner(1)) });
            Assert.That(trips.CarsAway(5), Is.EqualTo(0), "fetched home");
            Assert.That(trips.Stats.CarsFetched, Is.EqualTo(1));
            Assert.That(trips.CarsAtHome(5), Is.EqualTo(1));
            Assert.That(trips.CarsAtHome(9), Is.EqualTo(0));
            Assert.That(supply.BuildingPlace(WorkBuilding, false).Parked, Is.EqualTo(0));
            Assert.That(supply.BuildingPlace(HomeBuilding, true).Parked, Is.EqualTo(1));

            // Moving house: the car follows to the new home (no building: the kerb nearest the door).
            var moved = new HouseholdCars { Cars = 1, HomeId = 3, Home = new float2(-150, 10) };
            trips.KeepHome(5, moved);
            Assert.That(supply.BuildingPlace(HomeBuilding, true).Parked, Is.EqualTo(0));
            Assert.That(parking.Supply.ParkedIn(ParkingPlaceKind.Kerb), Is.EqualTo(1));
        }

        [Test]
        public void ASavedGameKeepsWhereTheCarsStand()
        {
            var sim = new TrafficSim(Street());
            ParkingTraffic parking = Bays(sim);
            var trips = new HouseholdTraffic { Parking = parking };
            trips.Follow(sim, 0);
            trips.KeepHome(7, Owner(2));
            TripRequest go = Trip(1, 7, PeopleMode.Car, Home, Work);
            Assert.That(trips.TryHandOver(ref go, Owner(2), 0), Is.True);
            var ended = new List<TripOutcome>();
            ulong tick = Run(sim, trips, 0, 200, ended);
            Assert.That(trips.OnTheWay, Is.EqualTo(1), "still driving");

            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms)) trips.WriteState(w, e => { w.Write(e.Index); w.Write(e.Version); }, v => { w.Write(v.x); w.Write(v.y); w.Write(v.z); }, sim);
                bytes = ms.ToArray();
            }

            // The same traffic goes on; the loaded trips take over from the original, on bays
            // rebuilt as a load builds them: parked cars kept by place, no bay held.
            var loaded = new HouseholdTraffic { Parking = parking };
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                loaded.ReadState(r, () => new Entity { Index = r.ReadInt32(), Version = r.ReadInt32() }, () => new float3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), sim, tick);
            }

            Assert.That(loaded.CarsOf(7), Is.EqualTo(trips.CarsOf(7)));
            Assert.That(loaded.CarsOut(7), Is.EqualTo(1));
            trips.Clear();
            parking.Rebuild(sim, new List<(long, TransportFacility)>(), TransportRules.Default(), Buildings());
            Assert.That(parking.Supply.Reserved, Is.EqualTo(0));
            Assert.That(parking.Supply.BuildingPlace(HomeBuilding, true).Parked, Is.EqualTo(1), "the second car is still in the garage");

            ended.Clear();
            tick = Run(sim, loaded, tick, (int)Minutes(20), ended);
            Assert.That(ended.Count, Is.EqualTo(1));
            Assert.That(loaded.CarsAway(7), Is.EqualTo(1));
            Assert.That(loaded.CarsAtHome(7), Is.EqualTo(1));
            Assert.That(parking.Supply.BuildingPlace(WorkBuilding, false).Parked, Is.EqualTo(1), "it parked in the bay it held before the save");
            Assert.That(parking.Supply.BuildingPlace(WorkBuilding, false).Reserved, Is.EqualTo(0));
        }

        /// <summary>Every bay in the supply taken by cars that stay.</summary>
        static void FillEveryBay(ParkingSupply supply)
        {
            foreach (ParkingPlace p in supply.Places)
            {
                while (p.Free > 0 && supply.Park(p, reserved: false))
                {
                }
            }
        }

        [Test]
        public void ACarWithNoBayCruisesThenIsLeftAtTheRoadside()
        {
            var sim = new TrafficSim(Street());
            ParkingTraffic parking = Bays(sim);
            FillEveryBay(parking.Supply);
            var trips = new HouseholdTraffic { Parking = parking };
            trips.Follow(sim, 0);
            TripRequest go = Trip(1, 5, PeopleMode.Car, Home, Work);
            Assert.That(trips.TryHandOver(ref go, Owner(1), 0), Is.True);
            Assert.That(trips.Stats.NoBay, Is.EqualTo(1));

            var ended = new List<TripOutcome>();
            Run(sim, trips, 0, (int)Minutes(40), ended);
            Assert.That(ended.Count, Is.EqualTo(1));
            Assert.That(ended[0].Arrived, Is.EqualTo(1));
            Assert.That(trips.Stats.Cruised, Is.EqualTo(1));
            Assert.That(trips.Stats.CruiseFoundBay, Is.EqualTo(0));
            Assert.That(trips.Stats.ParkedIllegally, Is.EqualTo(1), "it gave up");
            Assert.That(trips.Stats.CruiseSeconds, Is.GreaterThan(0));
            Assert.That(trips.Stats.CruiseMetres, Is.GreaterThan(100), "it drove loops round the block");
            Assert.That(trips.Stats.CruiseShare, Is.EqualTo(1).Within(1e-9));
            Assert.That(trips.CarsAway(5), Is.EqualTo(1));
            Assert.That(trips.CarsOf(5)[0].place, Is.EqualTo(long.MinValue), "at the roadside, in no bay");
            Assert.That(trips.CarsOut(5), Is.EqualTo(0));
            Assert.That(trips.CruisingNow, Is.EqualTo(0));

            // The same trip with a bay free takes no longer than the cruise did.
            var calm = new TrafficSim(Street());
            var free = new HouseholdTraffic { Parking = Bays(calm) };
            free.Follow(calm, 0);
            TripRequest again = Trip(1, 5, PeopleMode.Car, Home, Work);
            Assert.That(free.TryHandOver(ref again, Owner(1), 0), Is.True);
            var quick = new List<TripOutcome>();
            Run(calm, free, 0, (int)Minutes(20), quick);
            Assert.That(quick.Count, Is.EqualTo(1));
            Assert.That(ended[0].TravelSeconds, Is.GreaterThan(quick[0].TravelSeconds), "cruising adds to the trip");
        }

        [Test]
        public void ACruisingCarTakesABayThatFrees()
        {
            var sim = new TrafficSim(Street());
            ParkingTraffic parking = Bays(sim);
            ParkingSupply supply = parking.Supply;
            FillEveryBay(supply);
            var trips = new HouseholdTraffic { Parking = parking };
            trips.Follow(sim, 0);
            TripRequest go = Trip(1, 5, PeopleMode.Car, Home, Work);
            Assert.That(trips.TryHandOver(ref go, Owner(1), 0), Is.True);

            var ended = new List<TripOutcome>();
            ulong tick = 0;
            while (trips.Stats.Cruised == 0 && tick < Minutes(20))
            {
                tick = Run(sim, trips, tick, 1, ended);
            }

            Assert.That(trips.Stats.Cruised, Is.EqualTo(1), "it reached the door with no bay");
            Assert.That(trips.CruisingNow, Is.EqualTo(1));
            Assert.That(trips.CarsOut(5), Is.EqualTo(1), "a cruising car is still out");

            // Someone drives off from a kerb near the offices.
            ParkingPlace kerb = supply.Nearest(Work.x, Work.z, ParkingTraffic.MaxWalkMetres, p => p.Kind == ParkingPlaceKind.Kerb && p.Use == BayUse.General && p.Reachable && p.Parked > 0);
            Assert.That(supply.Leave(kerb), Is.True);
            Run(sim, trips, tick, (int)Minutes(20), ended);
            Assert.That(ended.Count, Is.EqualTo(1));
            Assert.That(trips.Stats.CruiseFoundBay, Is.EqualTo(1));
            Assert.That(trips.Stats.ParkedPublic, Is.EqualTo(1));
            Assert.That(trips.Stats.ParkedIllegally, Is.EqualTo(0));
            Assert.That(trips.CarsOf(5)[0].place, Is.EqualTo(kerb.Key));
            Assert.That(kerb.Free, Is.EqualTo(0));
        }

        [Test]
        public void ASavedGameKeepsACruiseGoing()
        {
            var sim = new TrafficSim(Street());
            ParkingTraffic parking = Bays(sim);
            FillEveryBay(parking.Supply);
            var trips = new HouseholdTraffic { Parking = parking };
            trips.Follow(sim, 0);
            TripRequest go = Trip(1, 5, PeopleMode.Car, Home, Work);
            Assert.That(trips.TryHandOver(ref go, Owner(1), 0), Is.True);
            var ended = new List<TripOutcome>();
            ulong tick = 0;
            while (trips.Stats.Cruised == 0 && tick < Minutes(20))
            {
                tick = Run(sim, trips, tick, 1, ended);
            }

            tick = Run(sim, trips, tick, 10, ended);
            Assert.That(trips.CruisingNow, Is.EqualTo(1));

            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms)) trips.WriteState(w, e => { w.Write(e.Index); w.Write(e.Version); }, v => { w.Write(v.x); w.Write(v.y); w.Write(v.z); }, sim);
                bytes = ms.ToArray();
            }

            var loaded = new HouseholdTraffic { Parking = parking };
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                loaded.ReadState(r, () => new Entity { Index = r.ReadInt32(), Version = r.ReadInt32() }, () => new float3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), sim, tick);
            }

            Assert.That(loaded.Stats.Cruised, Is.EqualTo(1));
            Assert.That(loaded.CruisingNow, Is.EqualTo(1));
            Assert.That(loaded.CarsOut(5), Is.EqualTo(1));
            trips.Clear();
            Run(sim, loaded, tick, (int)Minutes(40), ended);
            Assert.That(ended.Count, Is.EqualTo(1));
            Assert.That(loaded.Stats.ParkedIllegally, Is.EqualTo(1));
            Assert.That(loaded.Stats.CruiseSeconds, Is.GreaterThan(0));
        }
    }
}
