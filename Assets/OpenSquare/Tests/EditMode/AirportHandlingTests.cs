using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>Ground handling on airports of parts (issue #1417 follow-up): apron roads, vehicle yards, handlers, limited vehicle pools and the ground vehicles' movements.</summary>
    public class AirportHandlingTests
    {
        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AirportRunway Runway(int length) => new AirportRunway(0f, 0f, 90f, length, 45f, 20f, 20f);

        static Airport Preset(string id)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.NotNull(p, id);
            AirportRunway rw = Runway(AirportPresets.ClampRunway(p, 0));
            return new Airport { Number = 1, TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1) };
        }

        static AirportLayout LayoutOf(Airport a) => new AirportLayout(a.Type, a.Runway, a.Plan);

        static AircraftDesign Atr => AircraftDesign.Derive(27.05, 27.17, 70, 0, 105, 1_300, 0, null);
        static AircraftDesign A320 => AircraftDesign.Derive(35.8, 37.57, 180, 0, 138, 2_100, 0, null);

        static AircraftType TypeOf(double span, double length, int seats) => new AircraftType { FullId = "test/plane", Wingspan = span, Length = length, Seats = seats };

        static List<AirportFinding> Check(AirportLayout layout, AerodromeRules rules = null)
        {
            var found = new List<AirportFinding>();
            AirportHandling.Check(layout, found, rules);
            return found;
        }

        static AirportPart FirstRoadStand(AirportLayout layout) => layout.Plan.Stands().First(s => layout.Ground.NeedsRoad(s.Id));

        // ---------------------------------------------------------------- saving

        [Test]
        public void TheHandlingBlockSurvivesASaveAndAnOlderPlanKeepsCountedVehicles()
        {
            Airport a = Preset("international");
            AirportPlan plan = a.Plan;
            Assert.AreEqual(AirportGround.Yards, plan.Ground);
            AirportHandler h = plan.AddHandler(HandlerKind.Licensed, "Ramp & Co", 0x123456);
            int yard = plan.Of(AirportPartKind.GseYard).First().Id;
            plan.SetYard(yard, new YardSetting { HandlerId = h.Id, ElectricPct = 60, FleetPct = 80 });
            var stream = new MemoryStream();
            plan.Write(new BinaryWriter(stream));
            stream.Position = 0;
            AirportPlan back = AirportPlan.Read(new BinaryReader(stream));
            Assert.AreEqual(AirportGround.Yards, back.Ground);
            Assert.AreEqual(2, back.Handlers.Count);
            Assert.AreEqual("Ramp & Co", back.Handler(h.Id).Name);
            Assert.AreEqual(0x123456u, back.Handler(h.Id).Colour);
            Assert.AreEqual(HandlerKind.AirportCompany, back.Handler(0).Kind);
            YardSetting y = back.YardOf(yard);
            Assert.AreEqual((h.Id, 60, 80), (y.HandlerId, y.ElectricPct, y.FleetPct));
            var again = new MemoryStream();
            back.Write(new BinaryWriter(again));
            CollectionAssert.AreEqual(stream.ToArray(), again.ToArray(), "the same bytes again");

            // Format 2 (before the handling block; the fuel's): a plan with no yards, its block cut off and its format set back.
            var bare = new AirportPlan();
            foreach (AirportPart p in Preset("regional").Plan.Parts.Where(p => p.Kind != AirportPartKind.GseYard && p.Kind != AirportPartKind.ServiceRoad)) bare.Add(p.Clone());
            var v2 = new MemoryStream();
            bare.Write(new BinaryWriter(v2));
            // The block of a plan without yards: ground (1), next handler id (4), handler count (4), the company (4 + 1 + 1 + 4), yard count (4).
            Assert.AreEqual(23, bare.HandlingBlockBytes());
            byte[] bytes = v2.ToArray().Take((int)v2.Length - bare.HandlingBlockBytes() - bare.CargoBlockBytes()).ToArray();
            BitConverter.GetBytes(2).CopyTo(bytes, 0);
            AirportPlan v1 = AirportPlan.Read(new BinaryReader(new MemoryStream(bytes)));
            Assert.AreEqual(AirportGround.Counted, v1.Ground);
            Assert.AreEqual(bare.Parts.Count, v1.Parts.Count);
            Assert.AreEqual(1, v1.Handlers.Count);
            var layout = new AirportLayout(Airports.Type(Preset("regional").TypeId), Runway(2_000), v1);
            Assert.IsTrue(layout.Plan.Stands().All(s => layout.Ground.Opens(s)), "counted vehicles need no roads");
            Assert.IsNull(layout.Ground.PoolsFor(v1.Stands()[0].Id), "and have enough of every vehicle");
        }

        [Test]
        public void AConvertedAirportCountsItsVehiclesUntilAYardIsAdded()
        {
            var old = new Airport { Number = 1, TypeId = "airport.regional", Runway = Runway(1_800), Side = 1 };
            AirportPlan plan = AirportPresets.FromLegacy(old.Layout);
            Assert.AreEqual(AirportGround.Counted, plan.Ground);
            plan.Add(new AirportPart { Kind = AirportPartKind.GseYard, Points = { (0f, 400f) } });
            Assert.AreEqual(AirportGround.Yards, plan.Ground);
        }

        // ---------------------------------------------------------------- roads and yards

        [Test]
        public void EveryPresetHasRoadsAndYardsAndAllItsStandsOpen()
        {
            foreach (AirportPreset p in AirportPresets.All)
            {
                if (p.Kind != AirportPresetKind.Airport) continue;
                Airport a = Preset(p.Id);
                AirportLayout layout = LayoutOf(a);
                foreach (AirportPart s in a.Plan.Stands())
                {
                    Assert.IsTrue(layout.Ground.Opens(s), $"{p.Id}: stand {s.Id} opens");
                    if (layout.Ground.NeedsRoad(s.Id)) Assert.NotNull(layout.Ground.YardOf(s.Id), $"{p.Id}: stand {s.Id} has a yard");
                }

                List<AirportFinding> found = Check(layout);
                Assert.That(found.Where(f => f.Level == FindingLevel.Refuse), Is.Empty, p.Id + ": " + string.Join("; ", found));
                Assert.That(found.Where(f => f.Message.StartsWith("No ", StringComparison.Ordinal)), Is.Empty, p.Id + ": " + string.Join("; ", found));
            }
        }

        [Test]
        public void AStandNoApronRoadReachesDoesNotOpen()
        {
            Airport a = Preset("regional");
            int before = AirportReview.Capacity(LayoutOf(a)).StandMovementsPerHour;
            foreach (AirportPart road in a.Plan.Of(AirportPartKind.ServiceRoad).ToList()) a.Plan.Remove(road.Id);
            AirportLayout layout = LayoutOf(a);
            AirportPart stand = FirstRoadStand(layout);
            Assert.IsFalse(layout.Ground.Opens(stand));
            Assert.That(Check(layout).Any(f => f.PartId == stand.Id && f.Message.Contains("will not open")));
            Assert.That(AirportReview.Capacity(layout).StandMovementsPerHour, Is.LessThan(before), "a shut stand takes no planes");

            AerodromeRules lax = AerodromeRules.Default.Clone();
            lax.HandlingRoadRequired = false;
            Assert.IsTrue(GroundService.For(a.Plan, null, lax).Opens(stand, lax), "where the rules do not ask for a road");
            AirportPart small = new AirportPart { Kind = AirportPartKind.Stand, Letter = CodeLetter.B, Stand = StandKind.WalkOut };
            Assert.IsFalse(GroundService.NeedsRoad(small, AerodromeRules.Default), "a stand below code C needs none");
        }

        [Test]
        public void AnApronRoadThroughAStandIsRefused()
        {
            Airport a = Preset("regional");
            AirportPart stand = FirstRoadStand(LayoutOf(a));
            (float x, float z) = stand.At;
            AirportPart road = a.Plan.Add(new AirportPart { Kind = AirportPartKind.ServiceRoad, Points = { (x - 80f, z), (x + 80f, z) } });
            Assert.That(Check(LayoutOf(a)).Any(f => f.Level == FindingLevel.Refuse && f.PartId == road.Id));
        }

        [Test]
        public void AYardServesTheNearestStandsUpToItsRoom()
        {
            Airport a = Preset("international");
            AirportLayout full = LayoutOf(a);
            int needing = a.Plan.Stands().Count(s => full.Ground.NeedsRoad(s.Id));
            Assert.That(needing, Is.GreaterThan(2));
            foreach (AirportPart y in a.Plan.Of(AirportPartKind.GseYard)) y.Value = 1;
            AirportLayout tight = LayoutOf(a);
            foreach (GroundYard y in tight.Ground.Yards) Assert.That(y.Stands.Count, Is.LessThanOrEqualTo(1));
            int unserved = a.Plan.Stands().Count(s => tight.Ground.NeedsRoad(s.Id) && tight.Ground.YardOf(s.Id) == null);
            Assert.AreEqual(needing - tight.Ground.Yards.Count, unserved);
            Assert.That(Check(tight).Count(f => f.Message.StartsWith("No vehicle yard serves", StringComparison.Ordinal)), Is.EqualTo(unserved));
            AirportPart orphan = a.Plan.Stands().First(s => tight.Ground.NeedsRoad(s.Id) && tight.Ground.YardOf(s.Id) == null);
            Assert.IsTrue(tight.Ground.PoolsFor(orphan.Id).All(n => n == 0), "a stand without a yard has no vehicles");
        }

        // ---------------------------------------------------------------- the pools

        [Test]
        public void TheYardsFleetFeedsTheTurnaroundAndASmallFleetSlowsIt()
        {
            Airport a = Preset("international");
            AirportLayout layout = LayoutOf(a);
            AirportPart stand = FirstRoadStand(layout);
            int[] pools = layout.Ground.PoolsFor(stand.Id);
            Assert.NotNull(pools);
            Assert.That(pools[(int)GroundPool.BaggageTrain], Is.GreaterThan(0));
            var setting = new Turnaround.Setting { Stand = stand.Stand, Bridges = stand.Bridges, Fuel = FuelSupply.Bowser, Refuellers = 2, Pools = pools, Busy = layout.Ground.PeersOf(stand.Id) };
            double standard = Turnaround.Work(A320, setting).Minutes;

            int yard = layout.Ground.YardOf(stand.Id).Part.Id;
            a.Plan.SetYard(yard, new YardSetting { FleetPct = 20 });
            AirportLayout lean = LayoutOf(a);
            Turnaround.Setting few = setting;
            few.Pools = lean.Ground.PoolsFor(stand.Id);
            Assert.That(few.Pools.Sum(), Is.LessThan(pools.Sum()));
            Assert.That(Turnaround.Work(A320, few).Minutes, Is.GreaterThan(standard), "fewer vehicles, longer turns at a busy hour");
        }

        [Test]
        public void ElectricVehiclesBeyondTheChargingBaysStandIdle()
        {
            Airport a = Preset("international");
            AirportPart yard = a.Plan.Of(AirportPartKind.GseYard).First();
            a.Plan.SetYard(yard.Id, new YardSetting { ElectricPct = 100, FleetPct = 100 });
            yard.Count = 0;
            AirportLayout layout = LayoutOf(a);
            GroundYard y = layout.Ground.Yards.First(g => g.Part.Id == yard.Id);
            Assert.That(y.ElectricVehicles, Is.GreaterThan(0));
            Assert.AreEqual(0, y.Charged);
            Assert.That(Check(layout).Any(f => f.PartId == yard.Id && f.Message.StartsWith("Too few charging bays", StringComparison.Ordinal)));
            Assert.That(y.Available.Sum(), Is.LessThan(y.Fleet.Sum()));

            yard.Count = AirportHandling.ChargersFor(y.Part.Value, 100) + 10;
            GroundYard charged = LayoutOf(a).Ground.Yards.First(g => g.Part.Id == yard.Id);
            Assert.AreEqual(charged.ElectricVehicles, charged.Charged);
            Assert.AreEqual(charged.Fleet.Sum(), charged.Available.Sum());
        }

        [Test]
        public void ContactStandsThatBoardByBusGetApronBusesFromTheirYard()
        {
            Airport a = Preset("international");
            AirportPart contact = a.Plan.Stands().First(s => s.Stand == StandKind.Contact && LayoutOf(a).Ground.NeedsRoad(s.Id));
            int Buses() => LayoutOf(a).Ground.YardOf(contact.Id).Fleet[(int)GroundPool.Bus];
            int before = Buses();
            Assert.AreEqual(StandKind.Contact, AirportTerminals.BoardsAs(a.Plan, contact));
            foreach (AirportPart g in a.Plan.Of(AirportPartKind.GateLounge).ToList()) a.Plan.Remove(g.Id);
            Assert.AreEqual(StandKind.Remote, AirportTerminals.BoardsAs(a.Plan, contact), "no gate within the bridges' reach (#1416)");
            Assert.That(Buses(), Is.GreaterThan(before), "the yard keeps apron buses for it (AT5)");
            AirportLayout layout = LayoutOf(a);
            List<GroundMovements.Visit> visits = GroundMovements.Visits(layout, contact, A320, GroundMovements.TurnOf(a, contact, A320));
            Assert.That(visits.Any(v => v.Type == GroundVehicles.ApronBus), "and its turn is drawn with them");
        }

        [Test]
        public void AStandThatBoardsByBusStillWaitsForItsTug()
        {
            Airport a = Preset("international");
            AirportPart contact = a.Plan.Stands().First(s => s.Stand == StandKind.Contact && LayoutOf(a).Ground.NeedsRoad(s.Id));
            foreach (AirportPart g in a.Plan.Of(AirportPartKind.GateLounge).ToList()) a.Plan.Remove(g.Id);
            Assert.AreEqual(StandKind.Remote, AirportTerminals.BoardsAs(a.Plan, contact));
            var pools = Enumerable.Repeat(50, GroundVehicles.PoolCount).ToArray();
            pools[(int)GroundPool.Tug] = 0;
            var setting = new Turnaround.Setting { Stand = StandKind.Remote, NoseIn = GroundVehicles.NoseIn(contact), Fuel = FuelSupply.Hydrant, Pools = pools };
            Assert.AreEqual(Turnaround.NoVehicleWaitMin, Turnaround.Work(A320, setting).Step(TurnTask.Close).Waited, 1e-9, "the plane is nose-in: it waits for a tug, however it boards");
            setting.NoseIn = false;
            Assert.AreEqual(0, Turnaround.Work(A320, setting).Step(TurnTask.Close).Waited, "a true remote stand is power-in, power-out");
            Assert.AreEqual(Turnaround.NoVehicleWaitMin, Turnaround.Work(A320, new Turnaround.Setting { Stand = StandKind.Contact, Bridges = 1, Pools = pools }).Step(TurnTask.Close).Waited, 1e-9);

            // As the flights work it out: the same turn is longer without a tug at the stand's yard.
            a.Today = 0;
            double with = GroundMovements.TurnOf(a, contact, A320).Step(TurnTask.Close).Waited;
            var jet = new AircraftType { FullId = "test/jet", Wingspan = 35.8, Length = 37.57, Seats = 180 };
            double seconds = a.ToAirfield().TurnaroundSeconds(jet, contact.Id, 0);
            a.Layout.Ground.YardOf(contact.Id).Available[(int)GroundPool.Tug] = 0;
            Assert.That(a.ToAirfield().TurnaroundSeconds(jet, contact.Id, 0), Is.GreaterThan(seconds + 60), "the flights' own turn");
            Assert.That(GroundMovements.TurnOf(a, contact, A320).Step(TurnTask.Close).Waited, Is.GreaterThan(with));
        }

        // ---------------------------------------------------------------- money and handlers

        [Test]
        public void TheHandlingFeeGoesToTheCityOrALicenceShareOfIt()
        {
            Airport a = Preset("international");
            AirportLayout layout = a.Layout;
            AirportPart stand = FirstRoadStand(layout);
            var plane = new Aircraft { AirfieldId = 1, Stand = stand.Id, Type = TypeOf(35.8, 37.57, 180) };
            long fee = AirportHandling.FeeCents(180, false);
            Assert.AreEqual(180 * AerodromeRules.Default.HandlingFeeCentsPerSeat, fee);
            Assert.That(AirportHandling.FeeCents(180, true), Is.GreaterThan(fee), "a wide-body pays more a seat");
            Assert.AreEqual(fee, AirportHandling.Book(a, null, plane, null, AirportCharges.OneFlight), "the airport company's fee is the city's");

            AirportHandler h = a.Plan.AddHandler(HandlerKind.Licensed, "Ramp", 0x2050A0);
            int yard = layout.Ground.YardOf(stand.Id).Part.Id;
            a.Plan.SetYard(yard, new YardSetting { HandlerId = h.Id, FleetPct = 100 });
            Airport licensed = new Airport { Number = 1, TypeId = a.TypeId, Runway = a.Runway, Side = 1, Plan = a.Plan };
            Assert.AreEqual(fee * AerodromeRules.Default.HandlingLicenceFeeBp / 10_000, AirportHandling.Book(licensed, null, plane, null, AirportCharges.OneFlight), "a licensed handler pays a share");
            licensed.Plan.Ownership = AirportOwnership.Concession;
            Assert.AreEqual(fee * AerodromeRules.Default.HandlingLicenceFeeBp / 10_000 * AerodromeRules.Default.ConcessionFeeBp / 10_000,
                AirportHandling.Book(licensed, null, plane, null, AirportCharges.OneFlight), 1, "a concession passes on the city's share of it");
        }

        [Test]
        public void ALicensedHandlerTakesItsPostsAndItsFleetOffTheCitysBooks()
        {
            Airport a = Preset("international");
            (int city, int other) = AirportCharges.Jobs(a);
            long fleet = AirportHandling.FleetCentsPerYear(a);
            Assert.That(fleet, Is.GreaterThan(0), "the city's airport company leases its fleet");
            AirportHandler h = a.Plan.AddHandler(HandlerKind.Licensed);
            foreach (AirportPart y in a.Plan.Of(AirportPartKind.GseYard)) a.Plan.SetYard(y.Id, new YardSetting { HandlerId = h.Id, FleetPct = 100 });
            var licensed = new Airport { Number = 1, TypeId = a.TypeId, Runway = a.Runway, Side = 1, Plan = a.Plan };
            (int city2, int other2) = AirportCharges.Jobs(licensed);
            Assert.That(city2, Is.LessThan(city));
            Assert.AreEqual(city + other, city2 + other2, "the posts move, they do not vanish");
            Assert.AreEqual(0, AirportHandling.FleetCentsPerYear(licensed));
            Assert.That(AirportHandling.LicensedPosts(licensed), Is.GreaterThan(0));

            Assert.IsTrue(a.Plan.RemoveHandler(h.Id));
            Assert.IsFalse(a.Plan.RemoveHandler(0), "never the airport company");
            Assert.IsTrue(a.Plan.Of(AirportPartKind.GseYard).All(y => a.Plan.YardOf(y.Id).HandlerId == 0), "its yards go back to the company");
        }

        [Test]
        public void TheEuRulesWarnBelowTwoHandlersAtABusyAirport()
        {
            var eu = new AerodromeRegion("eu", new[] { "PT", "DE" });
            eu.Set("handling.min_handlers", "2");
            eu.Set("handling.min_handlers_passengers", "1");
            AerodromeRules rules = AerodromeRules.Read(new List<KeyValuePair<string, string>>(), new[] { eu });
            AerodromeRules pt = rules.ForCountry("PT"), us = rules.ForCountry("US");
            Assert.AreEqual(2, pt.HandlingMinHandlers);
            Assert.AreEqual(0, us.HandlingMinHandlers);
            Airport a = Preset("international");
            AirportLayout layout = LayoutOf(a);
            Func<AirportFinding, bool> handlers = f => f.Message.Contains("ground handlers");
            Assert.That(Check(layout, pt).Any(handlers), "one handler in the EU");
            Assert.That(Check(layout, us).Any(handlers), Is.False, "elsewhere");

            AirportHandler h = a.Plan.AddHandler(HandlerKind.Licensed);
            a.Plan.SetYard(a.Plan.Of(AirportPartKind.GseYard).First().Id, new YardSetting { HandlerId = h.Id, FleetPct = 100 });
            Assert.That(Check(LayoutOf(a), pt).Any(handlers), Is.False, "a second handler with a yard");
        }

        [Test]
        public void TheHandlingRulesTakeTheirKeysAndRefuseWrongOnes()
        {
            AerodromeRules r = AerodromeRules.Read(new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("handling.road_letter", "D"),
                new KeyValuePair<string, string>("handling.road_required", "false"),
                new KeyValuePair<string, string>("handling.fee_cents_per_seat", "700"),
                new KeyValuePair<string, string>("handling.yard_stands", "12"),
            }, null);
            Assert.AreEqual(CodeLetter.D, r.HandlingRoadLetter);
            Assert.IsFalse(r.HandlingRoadRequired);
            Assert.AreEqual(700, r.HandlingFeeCentsPerSeat);
            Assert.AreEqual(12, r.HandlingYardStands);
            Assert.Throws<FormatException>(() => AerodromeRules.Read(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("handling.nope", "1") }, null));
            Assert.Throws<FormatException>(() => AerodromeRules.Read(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("handling.road_letter", "Q") }, null));
        }

        // ---------------------------------------------------------------- the vehicles

        [Test]
        public void TheGroundVehiclesDriveOutFromTheirYardAndStandAtTheirPlaces()
        {
            Airport a = Preset("international");
            AirportLayout layout = LayoutOf(a);
            AirportPart stand = FirstRoadStand(layout);
            Turnaround.Plan turn = GroundMovements.TurnOf(a, stand, A320);
            List<GroundMovements.Visit> visits = GroundMovements.Visits(layout, stand, A320, turn);
            Assert.That(visits.Any(v => v.Type == GroundVehicles.ChocksCones), "chocks and cones");
            Assert.That(visits.Any(v => v.Type == GroundVehicles.TailStand), Is.False, "no tail stand under a jet");
            Assert.That(visits.Any(v => v.Type.Pool == (int)GroundPool.HoldLoader), "a jet's holds take containers");
            GroundMovements.Visit catering = visits.First(v => v.Type.Pool == (int)GroundPool.Catering);
            Assert.That(catering.Route.Count, Is.GreaterThanOrEqualTo(2), "an agent drives from its yard");
            Assert.That(catering.DriveMin, Is.GreaterThan(0));

            var traffic = new GroundTraffic(layout.Ground);
            traffic.Begin(1, stand.Id, visits, 0, -3_600);
            var poses = new List<GsePose>();
            traffic.Poses(1, (catering.Arrive + catering.Leave) / 2 * 60, poses);
            Assert.That(poses.Any(p => p.Model == catering.Model && Math.Abs(p.X - catering.X) < 0.01f && Math.Abs(p.Z - catering.Z) < 0.01f), "at its place during its task");
            poses.Clear();
            traffic.Poses(1, (catering.Arrive - catering.DriveMin / 2) * 60, poses);
            Assert.That(poses.Any(p => p.Model == catering.Model && Math.Abs(p.X - catering.X) + Math.Abs(p.Z - catering.Z) > 1f), "on its way before");
            Assert.That(poses.Select(p => p.Model).All(m => m.StartsWith(GroundVehicles.VehiclesPack + "/", StringComparison.Ordinal) || m.StartsWith(GroundVehicles.PropsPack + "/", StringComparison.Ordinal)));

            AirportPart small = a.Plan.Stands().First();
            List<GroundMovements.Visit> prop = GroundMovements.Visits(layout, small, Atr, Turnaround.Work(Atr, new Turnaround.Setting { Stand = StandKind.WalkOut, Fuel = FuelSupply.Bowser, Refuellers = 1 }));
            Assert.That(prop.Any(v => v.Type == GroundVehicles.TailStand), "a turboprop's tail stand");
            Assert.That(prop.Any(v => v.Type.Pool == (int)GroundPool.BeltLoader), "and belt loaders, not container loaders");

            // The same every time.
            List<GroundMovements.Visit> again = GroundMovements.Visits(layout, stand, A320, turn);
            Assert.That(again.Select(v => v.Model), Is.EqualTo(visits.Select(v => v.Model)));
        }

        // ---- issue #1457: the plane's nose at the stop point, and the vehicles at its doors ----

        [Test]
        public void ThePlaneAndItsVehiclesAreMeasuredFromTheSameNose()
        {
            Airport a = Preset("international");
            a.Today = 0;
            AirportLayout layout = a.Layout;
            Airfield field = a.ToAirfield();
            AircraftType jet = TypeOf(35.8, 37.57, 180);
            int compared = 0;
            foreach (Stand s in field.Stands)
            {
                AirportPart part = layout.Plan.Find(s.Id);
                if (part == null) continue;
                (float x, float z, float heading) = GroundMovements.StopOf(layout, part);
                double h = heading * Math.PI / 180;
                FlightPoint middle = s.ParkedAt(jet);
                Assert.That(middle.X + Math.Sin(h) * jet.Length / 2, Is.EqualTo(x).Within(0.05), "the nose of the plane drawn is at the stop point");
                Assert.That(middle.Z + Math.Cos(h) * jet.Length / 2, Is.EqualTo(z).Within(0.05));
                compared++;
            }

            Assert.That(compared, Is.GreaterThan(3));
        }

        /// <summary>The widths of the models (core.vehicles-airport's width_m), rounded up.</summary>
        static float WidthOf(GseType t) =>
            t == GroundVehicles.MainDeckLoader ? 4.4f : t == GroundVehicles.HoldLoader ? 3.5f : t == GroundVehicles.ApronBus ? 3.1f
            : t == GroundVehicles.PalletDolly ? 2.7f : t == GroundVehicles.UldDolly ? 2.4f : t == GroundVehicles.BaggageCart || t == GroundVehicles.BaggageTractor ? 1.7f
            : t == GroundVehicles.BeltLoader || t == GroundVehicles.Gpu || t == GroundVehicles.Pca ? 2.2f : t == GroundVehicles.DeIcer ? 2.7f : 2.55f;

        /// <summary>A vehicle's footprint in the plane's own frame: metres right of its centre line, and behind its nose.</summary>
        struct Box
        {
            public string What;
            public double Right0, Right1, Back0, Back1;

            public bool Hits(Box o) => Right0 < o.Right1 - 0.02 && o.Right0 < Right1 - 0.02 && Back0 < o.Back1 - 0.02 && o.Back0 < Back1 - 0.02;
        }

        static readonly object[] s_Planes =
        {
            new object[] { "turboprop", 27.05, 27.17, 70, 0.0, StandKind.WalkOut },
            new object[] { "narrow-body at a remote stand", 35.8, 37.57, 180, 0.0, StandKind.Remote },
            new object[] { "narrow-body at a bridge", 35.8, 37.57, 180, 0.0, StandKind.Contact },
            new object[] { "long narrow-body", 35.8, 44.5, 220, 0.0, StandKind.Remote },
            new object[] { "twin-aisle", 64.8, 64.0, 350, 20.0, StandKind.Remote },
            new object[] { "twin-aisle at a bridge", 64.8, 74.0, 390, 20.0, StandKind.Contact },
            new object[] { "small twin-aisle", 47.6, 54.9, 260, 15.0, StandKind.Contact },
            new object[] { "wide freighter", 64.8, 64.0, 0, 100.0, StandKind.Remote },
            new object[] { "narrow freighter", 35.8, 37.57, 0, 20.0, StandKind.Remote },
        };

        [TestCaseSource(nameof(s_Planes))]
        public void TheVehiclesStandAtThePlanesSideAndNotInsideIt(string what, double span, double length, int seats, double cargo, StandKind kind)
        {
            AircraftDesign d = AircraftDesign.Derive(span, length, seats, cargo, 138, 2_100, 0, null);
            d.Freighter = seats == 0;
            AssertClear(what, d, kind);
        }

        /// <summary>The planes the game ships, with the doors, holds and width their package gives (a turboprop of two doors has two stairs).</summary>
        [Test]
        public void TheVehiclesStandClearAtTheShippedPlanes(
            [Values("regional-turboprop", "narrow-body-airliner", "wide-body-airliner", "air-freighter", "narrow-body-freighter")] string id,
            [Values(StandKind.WalkOut, StandKind.Remote, StandKind.Contact, StandKind.Mars)] StandKind kind)
        {
            string file = Path.Combine(PackageFolder("core.europe-vehicles"), "assets", id, "asset.toml");
            Dictionary<string, object> asset = TomlLite.Parse(File.ReadAllText(file));
            var vehicle = (Dictionary<string, object>)asset["vehicle"];
            double Of(Dictionary<string, object> t, string key) => t.TryGetValue(key, out object v) ? Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture) : 0;
            AircraftSpec spec = AircraftSpec.Read(id, asset);
            Assert.That(spec, Is.Not.Null);
            AssertClear(id, AircraftDesign.Derive(Of(asset, "width_m"), Of(asset, "depth_m"), (int)Of(vehicle, "seats"), Of(vehicle, "cargo_t"), 0, 0, 0, spec), kind);
        }

        static string PackageFolder(string id)
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = start; d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", id);
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail(id + " not found");
            return null;
        }

        static void AssertClear(string what, AircraftDesign d, StandKind kind)
        {
            double length = d.LengthM;
            var stand = new AirportPart { Id = 7, Kind = AirportPartKind.Stand, Stand = kind, Bridges = 1, Letter = d.Letter, HeadingDeg = 30f };
            stand.Points.Add((250f, -400f));
            foreach (FuelSupply supply in new[] { FuelSupply.Bowser, FuelSupply.Hydrant })
            {
                Turnaround.Plan turn = Turnaround.Work(d, new Turnaround.Setting { Stand = kind, Bridges = 1, Fuel = supply, Refuellers = 2, FrostDays = 60 });
                List<GroundMovements.Visit> visits = GroundMovements.Visits(null, stand, d, turn);
                (float sx, float sz, float heading) = GroundMovements.StopOf(null, stand);
                double h = heading * Math.PI / 180, fx = Math.Sin(h), fz = Math.Cos(h), half = d.FuselageWidthM / 2;
                var fuselage = new Box { What = "the fuselage", Right0 = -half, Right1 = half, Back0 = 0, Back1 = length };
                var boxes = new List<(GroundMovements.Visit v, Box box)>();
                foreach (GroundMovements.Visit v in visits)
                {
                    if (v.Type.Pack == GroundVehicles.PropsPack || v.Type.Pool == (int)GroundPool.Tug) continue;   // under the plane, and the tug's cradle at its nose wheel
                    double right = (v.X - sx) * fz - (v.Z - sz) * fx, back = -((v.X - sx) * fx + (v.Z - sz) * fz);
                    double yaw = (v.YawDeg - heading) * Math.PI / 180, ur = Math.Sin(yaw), ub = -Math.Cos(yaw);   // the way its front points
                    Box At(GseType t, double behind)
                    {
                        double r = right - ur * behind, b = back - ub * behind, lr = Math.Abs(ur) * t.LengthM / 2 + Math.Abs(ub) * WidthOf(t) / 2, lb = Math.Abs(ub) * t.LengthM / 2 + Math.Abs(ur) * WidthOf(t) / 2;
                        return new Box { What = $"{t} at {r:0.0} right, {b:0.0} back", Right0 = r - lr, Right1 = r + lr, Back0 = b - lb, Back1 = b + lb };
                    }

                    Box own = At(v.Type, 0);
                    boxes.Add((v, own));
                    for (int i = 0; i < v.Trailers; i++) boxes.Add((v, At(v.Trailer, v.Type.LengthM / 2 + v.Trailer.LengthM / 2 + 0.8 + i * (v.Trailer.LengthM + 0.8))));

                    // The end that works at the plane is the one at it: the front, or a service truck's rear platform.
                    GroundPool pool = (GroundPool)v.Type.Pool;
                    bool service = v.Type == GroundVehicles.LavTruck || v.Type == GroundVehicles.WaterTruck;
                    if (service || v.Type.Pool >= 0 && (pool == GroundPool.Catering || pool == GroundPool.HoldLoader || pool == GroundPool.BeltLoader || pool == GroundPool.Stairs))
                    {
                        double towards = -Math.Sign(right) * ur;
                        Assert.That(towards, Is.EqualTo(service ? -1 : 1).Within(1e-3), $"{own.What}: its working end towards the plane");
                        Assert.That(Math.Abs(right) - v.Type.LengthM / 2 - half, Is.InRange(0.05, 0.6), $"{own.What}: at the skin");
                        Assert.That(back, Is.InRange(1.0, length), own.What);
                    }
                }

                Assert.That(boxes.Count, Is.GreaterThan(5));
                for (int i = 0; i < boxes.Count; i++)
                {
                    Assert.That(boxes[i].box.Hits(fuselage), Is.False, $"{what}: {boxes[i].box.What} stands in the fuselage");
                    for (int j = i + 1; j < boxes.Count; j++)
                    {
                        GroundMovements.Visit a = boxes[i].v, b = boxes[j].v;
                        if (a == b || a.Leave <= b.Arrive || b.Leave <= a.Arrive) continue;
                        Assert.That(boxes[i].box.Hits(boxes[j].box), Is.False, $"{what}: {boxes[i].box.What} stands in {boxes[j].box.What}");
                    }
                }
            }
        }

        [Test]
        public void TheTugTakesTheNoseWheel()
        {
            foreach ((double span, double length, int seats) in new[] { (35.8, 37.57, 180), (47.6, 54.9, 260), (64.8, 64.0, 350) })
            {
                AircraftDesign d = AircraftDesign.Derive(span, length, seats, 0, 138, 2_100, 0, null);
                var stand = new AirportPart { Id = 7, Kind = AirportPartKind.Stand, Stand = StandKind.Contact, Bridges = 1, Letter = d.Letter };
                stand.Points.Add((0f, 0f));
                List<GroundMovements.Visit> visits = GroundMovements.Visits(null, stand, d, Turnaround.Work(d, new Turnaround.Setting { Stand = StandKind.Contact, Bridges = 1 }));
                float nose = GroundMovements.StopOf(null, stand).z;
                GroundMovements.Visit tug = visits.Single(v => v.Type.Pool == (int)GroundPool.Tug), chocks = visits.Single(v => v.Type == GroundVehicles.ChocksCones);
                double wheel = nose - chocks.Z;
                Assert.That(wheel, Is.InRange(length * 0.1, length * 0.18), "the chocks at the nose wheel");
                // The model of the tug with a tow bar is 11.84 m long, the bar's coupling at its rear end; the others lift the wheel in the cradle at their front.
                bool bar = tug.Type == GroundVehicles.TugTowbar;
                Assert.That(tug.YawDeg, Is.EqualTo(bar ? 0f : 180f).Within(0.01f));
                double coupling = nose - tug.Z + (bar ? 11.84 / 2 : tug.Type.LengthM / 2 - 1.0);
                Assert.That(coupling, Is.EqualTo(wheel).Within(0.1), $"{tug.Type}");
            }
        }

        [Test]
        public void AYardsParkedFleetFitsItsFootprint()
        {
            Airport a = Preset("international");
            GroundYard y = LayoutOf(a).Ground.Yards.First();
            var poses = new List<GsePose>();
            GroundMovements.Parked(y, 0, 500, poses);
            Assert.That(poses.Count, Is.GreaterThan(0));
            (float w, float d) = AirportPartCatalog.Size(y.Part);
            (float cx, float cz) = y.Part.At;
            float reach = (float)Math.Sqrt(w * w + d * d) / 2 + 0.1f;
            Assert.That(poses.All(p => Math.Sqrt((p.X - cx) * (p.X - cx) + (p.Z - cz) * (p.Z - cz)) <= reach));
            var none = new List<GsePose>();
            GroundMovements.Parked(y, y.Vehicles, 500, none);
            Assert.That(none, Is.Empty, "those out on turns are not in the yard");
            var some = new List<GsePose>();
            GroundMovements.Parked(y, y.Vehicles - 3, 500, some);
            Assert.AreEqual(Math.Min(3, poses.Count), some.Count);
        }

        [Test]
        public void TheFleetHasEveryPoolsVehiclesAndPricesThem()
        {
            Assert.That(GroundVehicles.Of(GroundPool.Tug, CodeLetter.E), Is.Not.SameAs(GroundVehicles.Of(GroundPool.Tug, CodeLetter.C)), "heavier tugs for wide-bodies");
            Assert.AreEqual(GroundVehicles.MainDeckLoader, GroundVehicles.ForFreighter(GroundVehicles.HoldLoader));
            Assert.That(GroundVehicles.ChocksCones.Model(false), Is.EqualTo(Airports.AirportsPack + "/gse-chocks-cones"));
            Assert.That(GroundVehicles.TailStand.Model(true), Is.EqualTo(Airports.AirportsPack + "/gse-tail-stand"), "no electric tail stand");
            Assert.That(GroundVehicles.ApronBus.Model(true), Does.EndWith("-e"));
            Assert.That(GroundVehicles.ApronBus.Price(true), Is.GreaterThan(GroundVehicles.ApronBus.Price(false)));
        }
    }
}
