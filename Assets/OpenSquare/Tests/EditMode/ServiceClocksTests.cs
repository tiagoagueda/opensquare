using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using PortBudget = OpenSquare.Core.Transport.PortBudget;
using SimConstants = OpenSquare.Core.SimConstants;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Vehicles, planes and ships move on the movement clock; wages, upkeep and trips are the calendar's. What each service
    /// earns and costs in a calendar month is the same at every pace the game has (issue #1782).
    /// </summary>
    public class ServiceClocksTests
    {
        const ulong Second = SimConstants.TicksPerSecond;

        /// <summary>Real things a drawn one stands for at a day, a week, a month (the default) and a quarter an hour.</summary>
        static readonly int[] Paces = { 24, 168, 720, 2_160 };

        [SetUp, TearDown]
        public void Reset()
        {
            AerodromeRules.Set(null, null);
            AirFreight.Current = null;
        }

        static MunicipalBudget Budget() => new MunicipalBudget(new FixedFiscalRules(), GameCalendar.DefaultStartMs);

        static long Income(MunicipalBudget budget, string line) => budget.Current.Income.TryGetValue(line, out long cents) ? cents : 0;

        [Test]
        public void ThePacesStandForWhatTheCalendarRunsFaster()
        {
            for (int i = 0; i < Paces.Length; i++)
            {
                Assert.That(TransitSampling.Factor((long)Math.Round(Paces[i] * TransitSampling.MovementMsPerTick), 1), Is.EqualTo(Paces[i]));
            }

            Assert.That(TransitSampling.Real(7, 720), Is.EqualTo(5_040));
            Assert.That(TransitSampling.Real(7, 0), Is.EqualTo(7), "nobody set a pace: one stands for one");
        }

        // ------------------------------------------------------------ lines beyond the map

        /// <summary>A straight double-track railway from x = -300 to +300.</summary>
        static TrafficNetwork Railway()
        {
            var input = new NetworkInput();
            float3[] at = { new float3(-300, 0, 0), float3.zero, new float3(300, 0, 0) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            string preset = RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current);
            for (int i = 0; i < 2; i++)
            {
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(at[i], at[i + 1]), Section = RoadPresets.Get(preset) });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>One round of a train to a town beyond the map: its tickets are for as many trains as its kilometres, and as many as the line wizard promised.</summary>
        [Test]
        public void ATrainBeyondTheMapEarnsWhatTheWizardSaysAtEveryPace([ValueSource(nameof(Paces))] int scale)
        {
            var hour = new Timetable();
            hour.SetAllDays(new[] { new ServicePeriod(12 * 60, 13 * 60, 120) });
            var sim = new TrafficSim(Railway());
            var line = new BusLineInput
            {
                Number = 1, Shape = LineShape.TwoWay, Timetable = hour, VehicleType = "commuter.emu4",
                Depot = (2, new float2(-150, 6)), Buses = 1, Powered = true, Outside = (CoachLinks.EdgeKey(1), new float2(295, 6)), OutsideKm = OutsideLinks.MinDistanceKm(TransitMode.CommuterRail),
            };
            line.Stops.Add((2, new float2(-150, 6)));
            var trains = new BusService { TimeScale = scale };
            trains.Rebuild(sim, new[] { line }, 0);
            BusService.Line running = trains.Lines[0];
            LineDayStats booked = trains.Book.Line(1);

            ulong tick = 0;
            long fares = 0;
            for (int i = 0; i < 60 * 60 * SimConstants.TicksPerSecond && booked.VehicleKm < 2 * running.OutsideKm * scale; i++)
            {
                fares = booked.FaresCents; // before those of the next round get on
                sim.Step(++tick);
                trains.Update(tick, GameCalendar.ToMilliseconds(2027, 4, 14, 12));
            }

            Assert.That(booked.VehicleKm, Is.EqualTo(running.RoundGeometry.RoundKm * scale).Within(0.01 * scale), "a whole round");

            FleetEstimate e = FleetEstimate.For(running.Type, running.RoundGeometry, hour);
            int days = 0;
            foreach (int d in FleetEstimate.DaysPerYear) days += d;
            double riders = e.YearlyOutsideRiders / (double)(days * e.WeekdayDepartures);
            Assert.That(riders, Is.GreaterThan(100));
            double promised = FareChecks.Collected((long)Math.Round(riders * e.OutsideFareCents), trains.EvasionBpOf(1));
            Assert.That(fares / (double)scale, Is.EqualTo(promised).Within(1.0));
            Assert.That(trains.Stats.OutsideOut, Is.EqualTo((long)Math.Round(riders / 2) * scale), "and those carried are counted as real people");
        }

        // ------------------------------------------------------------ airports

        static Airport Old(string type, int runwayM) => new Airport { TypeId = type, Runway = new AirportRunway(0f, 0f, 90f, runwayM, 45f, 20f, 20f), Side = 1 };

        static Aircraft Lands(Airport a, double lengthM, int scale)
        {
            var plane = new Aircraft { AirfieldId = a.Number, Type = new AircraftType { Length = lengthM } };
            plane.Cargo.StandsFor = scale;
            return plane;
        }

        /// <summary>The planes drawn landing in a calendar year at a pace: half the movements, in the busy day's flying hours.</summary>
        static double DrawnLandingsPerYear(Airport a, int scale) => a.Capacity.MovementsPerHour / 2.0 * FlightPlans.FlyingHoursPerDay * 365 / scale;

        [Test]
        public void AnAirportsYearBringsTheChargesOfItsPassengersAtEveryPace([Values("airport.regional", "airport.international")] string type)
        {
            Airport a = Old(type, type == "airport.regional" ? 1_800 : 3_000);
            var book = new AirportBook();
            book.Add(a);
            AirportCapacity c = a.Capacity;
            double length = 0;
            foreach (AircraftCategory k in Airports.Aircraft) if (k.Class == c.Aircraft) length = k.LengthM;
            // Whole movements an hour, so at a small terminal a few more passengers than its card shows.
            double expected = c.MovementsPerHour * c.PassengersPerMovement * (double)Airports.BusyHoursPerYear / 2.0 * a.Type.PassengerChargeCents;
            foreach (int scale in Paces)
            {
                MunicipalBudget budget = Budget();
                Aircraft plane = Lands(a, length, scale);
                AirportCharges.Book(book, budget, plane, AirportCharges.RealFlightsMilli(book, plane));
                double year = Income(budget, AirportCharges.PassengerLine) * DrawnLandingsPerYear(a, scale);
                Assert.That(year, Is.EqualTo(expected).Within(0.5).Percent, $"at {scale}");
                Assert.That(year, Is.EqualTo(AnYear(book, a, length)).Within(0.2).Percent, "the same at every pace");
            }
        }

        static double AnYear(AirportBook book, Airport a, double length)
        {
            MunicipalBudget budget = Budget();
            Aircraft plane = Lands(a, length, 24);
            AirportCharges.Book(book, budget, plane, AirportCharges.RealFlightsMilli(book, plane));
            return Income(budget, AirportCharges.PassengerLine) * DrawnLandingsPerYear(a, 24);
        }

        /// <summary>Decided 28 December 2026: an airport earns a realistic amount (docs/AVIATION.md "What an airport earns"). An old one sells nothing but its charges, so it keeps less.</summary>
        [Test]
        public void AFullOldAirportEarnsAFewEurosAPassenger([Values("airport.regional", "airport.international")] string type)
        {
            Airport a = Old(type, type == "airport.regional" ? 1_800 : 3_000);
            var book = new AirportBook();
            book.Add(a);
            AirportCapacity c = a.Capacity;
            // The airliners its runway takes come as often as each other.
            double income = 0, passengers = 0;
            int kinds = 0;
            foreach (AircraftCategory k in Airports.Aircraft)
            {
                if (k.Class > c.Aircraft) continue;
                kinds++;
                MunicipalBudget budget = Budget();
                Aircraft plane = Lands(a, k.LengthM, 720);
                long flights = AirportCharges.RealFlightsMilli(book, plane);
                AirportCharges.Book(book, budget, plane, flights);
                income += (Income(budget, AirportCharges.LandingLine) + Income(budget, AirportCharges.PassengerLine)) * DrawnLandingsPerYear(a, 720);
                passengers += 2.0 * k.Seats * Airports.LoadFactorPct / 100 * flights / AirportCharges.OneFlight * DrawnLandingsPerYear(a, 720);
            }

            income /= kinds;
            passengers /= kinds;
            double cost = AirportCharges.UpkeepCentsPerYear(a) + StaffCentsPerYear(a.Type.Jobs);
            TestContext.WriteLine($"{type}: {passengers:0} passengers, income {income / 100:0}, cost {cost / 100:0}, {(income - cost) / 100 / passengers:0.00} a passenger");
            Assert.That((income - cost) / 100 / passengers, Is.InRange(0.5, 5.0), "euros a passenger");
        }

        /// <summary>
        /// An airport of parts, as players build them, with everything it sells: shops, car parks and handling too. What is left before
        /// what it cost to build (the city paid that at once) is near what a large European operator keeps before depreciation, €9.50 a passenger.
        /// </summary>
        [Test]
        public void AFullAirportOfPartsKeepsNoMoreThanARealOne([Values("regional", "low-cost", "international", "hub-starter", "pier-airport", "satellite-hub")] string id)
        {
            AirportPreset p = AirportPresets.Find(id);
            var runway = new AirportRunway(0f, 0f, 90f, p.DefaultRunwayM, 45f, 20f, 20f);
            var a = new Airport { TypeId = p.TypeId, Runway = runway, Side = 1, Plan = AirportPresets.Build(p, runway, 1) };
            a.Plan.Ownership = AirportOwnership.City;
            var book = new AirportBook();
            book.Add(a);
            AirportCapacity c = a.Capacity;
            double kept = 0, passengers = 0;
            int kinds = 0;
            foreach (AircraftCategory k in Airports.Aircraft)
            {
                if (k.Class > c.Aircraft) continue;
                kinds++;
                MunicipalBudget budget = Budget();
                Aircraft plane = Lands(a, k.LengthM, 720);
                long flights = AirportCharges.RealFlightsMilli(book, plane);
                AirportCharges.Book(book, budget, plane, flights);
                double landings = DrawnLandingsPerYear(a, 720);
                foreach (long cents in budget.Current.Income.Values) kept += cents * landings;
                foreach (long cents in budget.Current.Expenses.Values) kept -= cents * landings;
                passengers += 2.0 * k.Seats * Airports.LoadFactorPct / 100 * flights / AirportCharges.OneFlight * landings;
            }

            kept = kept / kinds - StaffCentsPerYear(AirportCharges.Jobs(a).city) - AirportCharges.UpkeepCentsPerYear(a);
            passengers /= kinds;
            TestContext.WriteLine($"{id}: {passengers:0} passengers, {kept / 100 / passengers:0.00} a passenger, built for {a.Plan.CostCents / 100}");
            Assert.That(kept / 100 / passengers, Is.InRange(4.0, 10.5), "euros a passenger");
        }

        static double StaffCentsPerYear(int jobs)
        {
            int[] posts = AirportCharges.Split(jobs, Airports.StaffSkillsMilli);
            long[] wages = new EconomyTuning().StartWages;
            double cents = 0;
            for (int s = 0; s < posts.Length; s++) cents += 12.0 * posts[s] * wages[s];
            return cents;
        }

        [Test]
        public void EveryChargeOfALandingIsForTheFlightsItStandsFor([Values(AirportOwnership.City, AirportOwnership.Concession)] AirportOwnership ownership)
        {
            Airport a = AirportCargoTests.Field();
            a.Plan.Ownership = ownership;
            var book = new AirportBook();
            book.Add(a);
            Aircraft plane = Lands(a, 37.5, 720);
            MunicipalBudget one = Budget(), many = Budget();
            AirportCharges.Book(book, one, plane, AirportCharges.OneFlight);
            AirportCharges.Book(book, many, plane, 407_500);
            Assert.That(one.Current.Income, Is.Not.Empty);
            Assert.That(many.Current.Income.Count, Is.EqualTo(one.Current.Income.Count));
            foreach (KeyValuePair<string, long> line in one.Current.Income) Assert.That(Income(many, line.Key), Is.EqualTo(line.Value * 407.5).Within(1), line.Key);
            foreach (KeyValuePair<string, long> line in one.Current.Expenses) Assert.That(many.Current.Expenses[line.Key], Is.EqualTo(line.Value * 407.5).Within(1), line.Key);
        }

        [Test]
        public void AFreighterStandsForNoMoreFlightsThanItsGoodsFill()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart stand = a.Plan.Add(new AirportPart { Kind = AirportPartKind.Stand, Flags = AirportPart.Freighter, Letter = CodeLetter.E, Points = { (100f, -500f) } });
            a.Invalidate();
            var book = new AirportBook();
            book.Add(a);
            var plane = new Aircraft { AirfieldId = a.Number, Stand = stand.Id, Type = new AircraftType { CargoTonnes = 100, Length = 63.8, Wingspan = 60.3 } };
            plane.Cargo.StandsFor = 720;
            long hold = AirportCargo.HoldKg(plane.Type.Design);
            plane.Cargo.Load[AirTreatment.General] = hold * 5 / 2;
            Assert.That(AirportCharges.RealFlightsMilli(book, plane), Is.EqualTo(3 * AirportCharges.OneFlight), "two and a half loads are real goods: three flights");
            plane.Cargo.Load[AirTreatment.General] = hold * 5_000;
            Assert.That(AirportCharges.RealFlightsMilli(book, plane), Is.EqualTo(720 * AirportCharges.OneFlight), "at most what it stands for");
            plane.Cargo.Load.Clear();
            plane.Cargo.Class = MovementClass.NightWave;
            Assert.That(AirportCharges.RealFlightsMilli(book, plane), Is.EqualTo(720 * AirportCharges.OneFlight), "a night wave comes every night, whatever it carries of the city's");
        }

        [Test]
        public void ALightAircraftPaysForThoseItStandsFor()
        {
            var book = new AirportBook();
            Airport a = book.Add(Old("airport.regional", 1_800));
            var light = new LightAircraft { AirfieldId = a.Number };
            long one = LightCharges.BookLanding(book, null, light, false, 1);
            Assert.That(one, Is.GreaterThan(0));
            foreach (int scale in Paces)
            {
                MunicipalBudget budget = Budget();
                Assert.That(LightCharges.BookLanding(book, budget, light, false, scale), Is.EqualTo(one * scale));
                Assert.That(Income(budget, AirportCharges.LandingLine), Is.EqualTo(one * scale));
            }
        }

        // ------------------------------------------------------------ ports

        [Test]
        public void AShipsDuesAreForTheCallsItStandsForAndItsGoodsPayOnce([ValueSource(nameof(Paces))] int scale)
        {
            // The same goods and the same 15 120 real calls at any pace (a number every pace divides).
            const long MonthKg = 63_000_000;
            int drawn = 15_120 / scale;
            long month = 0;
            for (int i = 0; i < drawn; i++) month += PortBudget.CargoCallDues(MonthKg / drawn, 0, scale);
            Assert.That(month, Is.EqualTo(15_120 * PortBudget.CallDuesCents + MonthKg / 1_000 * PortBudget.DuesCentsPerTonne));
        }

        // ------------------------------------------------------------ shared bikes and scooters

        static BikeShareFleet Bikes(int scale, int docks = 100)
        {
            var f = new BikeShareFleet { TimeScale = scale };
            f.SetStations(new[] { new BikeShareSite { Id = 1, X = 0, Z = 0, Docks = docks }, new BikeShareSite { Id = 2, X = 2_000, Z = 0, Docks = docks } });
            return f;
        }

        [Test]
        public void ABikesMonthCostsAndEarnsTheSameAtEveryPace([ValueSource(nameof(Paces))] int scale)
        {
            // 105 days, whole minutes of the movement clock at every pace. 21 600 rides come in them, each a trip of the calendar.
            const int Days = 105, Rides = 21_600;
            BikeShareFleet f = Bikes(scale);
            f.Rules.RebalanceCentsPerVehicle = 0;
            f.Update(0);
            int vehicles = f.Total(ShareVehicleKind.Bike) + f.Total(ShareVehicleKind.Scooter);
            ulong minutes = (ulong)(Days * 24 * 60 / scale);
            long fare = 0;
            int served = 0;
            for (ulong m = 1; m <= minutes; m++)
            {
                int now = (int)(Rides * (long)m / (long)minutes - Rides * (long)(m - 1) / (long)minutes);
                bool there = m % 2 == 0;
                BikeShareQuote q = f.Quote(there ? 0 : 2_000, 0, there ? 2_000 : 0, 0, ShareVehicleKind.Bike);
                Assert.That(q.Ok, Is.True);
                fare = q.FareCents;
                served += f.Take(q, now, m * 60 * Second);
                f.Update(m * 60 * Second);
            }

            f.TakeMoney(out long income, out long cost);
            Assert.That(served, Is.EqualTo(Rides), "bikes enough for all of them");
            Assert.That(f.Stats.BikeRides, Is.EqualTo(Rides));
            Assert.That(income, Is.EqualTo(Rides * fare));
            Assert.That(cost, Is.EqualTo(vehicles * f.Rules.VehicleCentsPerDay * Days));
        }

        [Test]
        public void ABikeIsTakenForAsManyRidersAsItStandsFor()
        {
            BikeShareFleet f = Bikes(24, docks: 10);
            BikeShareQuote q = f.Quote(0, 0, 2_000, 0, ShareVehicleKind.Bike);
            Assert.That(f.Take(q, 20, 0), Is.EqualTo(20));
            Assert.That(f.Station(1).Bikes, Is.EqualTo(6), "not a bike's worth of riders yet");
            Assert.That(f.RidingNow, Is.Zero);
            Assert.That(f.Take(q, 20, 0), Is.EqualTo(20));
            Assert.That(f.Station(1).Bikes, Is.EqualTo(5));

            // Four docks at the far end, one now kept: three bikes more, and those no bike is left for choose again.
            Assert.That(f.Take(q, 24 * 5, 0), Is.EqualTo(24 * 3));
            Assert.That(f.Station(2).FreeDocks, Is.Zero);
            Assert.That(f.Take(q, 24, 0), Is.Zero);
        }

        [Test]
        public void AVansRoundIsAsManyAsTheCalendarHas()
        {
            BikeShareFleet f = Bikes(720, docks: 10);
            f.Rules.VehicleCentsPerDay = 0;
            f.Rules.ScootersPerStation = 0;
            BikeShareQuote q = f.Quote(0, 0, 2_000, 0, ShareVehicleKind.Bike);
            f.Take(q, 720 * 2, 0);
            f.Update((ulong)Math.Ceiling(q.RideSeconds) * Second + 1);
            Assert.That(f.Station(2).Bikes, Is.EqualTo(8));
            f.Rebalance();
            Assert.That(f.Station(2).Bikes, Is.LessThan(8));
            f.TakeMoney(out _, out long cost);
            Assert.That(cost, Is.EqualTo(f.Stats.Rebalanced * f.Rules.RebalanceCentsPerVehicle));
            Assert.That(f.Stats.Rebalanced % 720, Is.Zero);
            Assert.That(f.Stats.Rebalanced, Is.GreaterThan(0));
        }

        /// <summary>Two stations with their bikes out of place and one bike's riders under way, at 24 times.</summary>
        static BikeShareFleet OutOfPlace()
        {
            BikeShareFleet f = Bikes(24, docks: 10);
            f.Update(0);
            BikeShareQuote q = f.Quote(0, 0, 2_000, 0, ShareVehicleKind.Bike);
            Assert.That(f.Take(q, 24 * 2, 0), Is.EqualTo(48));
            f.Update((ulong)Math.Ceiling(q.RideSeconds) * Second + 1);
            Assert.That(f.Take(q, 24, 10 * 60 * Second), Is.EqualTo(24));
            Assert.That((f.Station(1).Bikes, f.Station(2).Bikes, f.RidingNow), Is.EqualTo((3, 8, 1)));
            f.TakeMoney(out _, out _);
            return f;
        }

        static void AssertSettledFree(BikeShareFleet f, ulong tick)
        {
            long moved = f.Stats.Rebalanced, costs = f.Stats.CostCents;
            f.Rules.VehicleCentsPerDay = 0;
            f.Update(tick);
            Assert.That((f.Station(1).Bikes, f.Station(2).Bikes, f.RidingNow), Is.EqualTo((6, 6, 0)), "at their targets, none lost");
            Assert.That(f.Station(2).Incoming, Is.Zero);
            f.Rebalance();
            Assert.That(f.Stats.Rebalanced, Is.EqualTo(moved), "nothing left for the vans to charge at another pace");
            Assert.That(f.Stats.CostCents, Is.EqualTo(costs));
        }

        [Test]
        public void AChangeOfPaceBringsTheBikesBackOnceAndFree()
        {
            BikeShareFleet f = OutOfPlace();
            f.TimeScale = 720;
            AssertSettledFree(f, 10 * 60 * Second + 1);

            // Only once: what moves at the new pace stays until the vans come.
            BikeShareQuote q = f.Quote(0, 0, 2_000, 0, ShareVehicleKind.Bike);
            f.Take(q, 720, 11 * 60 * Second);
            f.Update(11 * 60 * Second + 1);
            Assert.That((f.Station(1).Bikes, f.RidingNow), Is.EqualTo((5, 1)));
        }

        [Test]
        public void ASaveKnowsThePaceItsBikesMovedAt()
        {
            BikeShareFleet f = OutOfPlace();
            var stream = new MemoryStream();
            f.Write(new BinaryWriter(stream));
            byte[] bytes = stream.ToArray();

            // Opened after a game at another pace: nothing moves until the pace is another than the save's.
            var same = new BikeShareFleet { TimeScale = 720, Rules = f.Rules };
            same.Read(new BinaryReader(new MemoryStream(bytes)));
            Assert.That(same.TimeScale, Is.EqualTo(24));
            same.Update(10 * 60 * Second + 1);
            Assert.That((same.Station(1).Bikes, same.Station(2).Bikes, same.RidingNow), Is.EqualTo((3, 8, 1)));

            // Version 1 took a bike for each rider: settled as it is opened, at whatever pace.
            var old = new BikeShareFleet { TimeScale = 24, Rules = f.Rules };
            old.Read(new BinaryReader(new MemoryStream(bytes, 0, bytes.Length - 3 * sizeof(long) - sizeof(int))), 1);
            AssertSettledFree(old, 10 * 60 * Second + 1);
        }

        [Test]
        public void ASaveKeepsWhatIsLeftOverAndAnOlderOneOpens()
        {
            BikeShareFleet a = Bikes(24);
            a.Rules.VehicleCentsPerDay = 151;
            a.Update(0);
            a.Take(a.Quote(0, 0, 2_000, 0, ShareVehicleKind.Bike), 20, 0);
            a.Update(7 * 60 * Second);
            var stream = new MemoryStream();
            a.Write(new BinaryWriter(stream));
            byte[] bytes = stream.ToArray();

            var b = new BikeShareFleet { TimeScale = 24, Rules = a.Rules };
            b.Read(new BinaryReader(new MemoryStream(bytes)));
            foreach (BikeShareFleet f in new[] { a, b })
            {
                f.Take(f.Quote(0, 0, 2_000, 0, ShareVehicleKind.Bike), 4, 8 * 60 * Second);
                f.Update(20 * 60 * Second);
            }

            Assert.That(b.Station(1).Bikes, Is.EqualTo(a.Station(1).Bikes));
            Assert.That(b.Station(1).Bikes, Is.EqualTo(59), "twenty riders before the save and four after make one bike");
            Assert.That(b.Stats.CostCents, Is.EqualTo(a.Stats.CostCents));

            // Version 1 had neither, and counted its costs by the hour of the movement clock.
            var old = new BikeShareFleet { TimeScale = 24, Rules = a.Rules };
            old.Read(new BinaryReader(new MemoryStream(bytes, 0, bytes.Length - 3 * sizeof(long) - sizeof(int))), 1);
            long before = old.Stats.CostCents;
            old.Update(30 * 24 * 3_600 * Second);
            Assert.That(old.Stats.CostCents - before, Is.LessThanOrEqualTo(a.Rules.VehicleCentsPerDay * old.Total(ShareVehicleKind.Bike)), "nothing for the time before it was opened but a round of the vans");
        }
    }
}
