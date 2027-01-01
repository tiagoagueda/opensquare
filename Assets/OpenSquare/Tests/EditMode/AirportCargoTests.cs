using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>The cargo parts of an airport (issue #1421): every catalogue branch, their limits, places, checks, pieces and capacity (docs/AVIATION.md "Air cargo").</summary>
    public class AirportCargoTests
    {
        [SetUp, TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static readonly AirportPartKind[] Kinds =
        {
            AirportPartKind.CargoShed, AirportPartKind.ColdRoom, AirportPartKind.DangerousGoodsRoom, AirportPartKind.AnimalCentre, AirportPartKind.Vault, AirportPartKind.BondedZone,
            AirportPartKind.SortHub, AirportPartKind.MailCentre, AirportPartKind.TruckDocks, AirportPartKind.LorryYard, AirportPartKind.HighBay,
        };

        /// <summary>A runway along X at the origin with an apron 600 m south of it, x 0 to 600, z -600 to -450. Vehicles are counted, so no stand needs an apron road.</summary>
        internal static Airport Field()
        {
            var plan = new AirportPlan { Ground = AirportGround.Counted };
            plan.Add(new AirportPart { Kind = AirportPartKind.Runway, WidthM = 45f, Letter = CodeLetter.E, Points = { (-1500f, 0f), (1500f, 0f) } });
            plan.Add(new AirportPart { Kind = AirportPartKind.Apron, Points = { (0f, -600f), (600f, -600f), (600f, -450f), (0f, -450f) } });
            return new Airport { Number = 1, TypeId = "airport.regional", Runway = new AirportRunway(0f, 0f, 90f, 3_000, 45f, 20f, 20f), Side = 1, Plan = plan };
        }

        /// <summary>A shed (or another cargo building) of whole bays at the apron's south edge, its front to the north, its middle at x.</summary>
        internal static AirportPart Building(Airport a, float x, AirportPartKind kind = AirportPartKind.CargoShed, int value = 1, float w = 90f, float d = 36f)
        {
            AirportPart p = a.Plan.Add(new AirportPart { Kind = kind, Value = value, SizeX = w, SizeZ = d, Points = { (x, -600f - d * 0.5f) } });
            a.Invalidate();
            return p;
        }

        internal static AirportPart Docks(Airport a, AirportPart building, int doors, float across = 0f)
        {
            var p = new AirportPart { Kind = AirportPartKind.TruckDocks, Count = doors };
            Assert.IsTrue(AirportCargo.PlaceDocks(p, building, across));
            a.Plan.Add(p);
            a.Invalidate();
            return p;
        }

        internal static AirportPart Room(Airport a, AirportPart shed, AirportPartKind kind, int m2, float across = 0f)
        {
            AirportPart p = a.Plan.Add(new AirportPart { Kind = kind, Count = m2, Points = { AirportTerminals.World(shed, across, 0f) } });
            a.Invalidate();
            return p;
        }

        internal static AirportPart FreighterStand(Airport a, float x, float z = -520f, StandKind kind = StandKind.Remote, CodeLetter letter = CodeLetter.E)
        {
            var p = new AirportPart { Kind = AirportPartKind.Stand, Stand = kind, Letter = letter, HeadingDeg = 180f, Points = { (x, z) } };
            p.Set(AirportPart.Freighter, true);
            a.Plan.Add(p);
            a.Invalidate();
            return p;
        }

        static List<AirportFinding> Found(Airport a)
        {
            var found = new List<AirportFinding>();
            AirportCargo.Check(new AirportLayout(a.Type, a.Runway, a.Plan), found);
            return found;
        }

        static bool Refuses(Airport a, int part) => Found(a).Any(f => f.Level == FindingLevel.Refuse && f.PartId == part);

        static bool Warns(Airport a, string words) => Found(a).Any(f => f.Level == FindingLevel.Warn && f.English.Contains(words));

        static AirportPart Of(AirportPartKind kind, int value = 0) => new AirportPart { Kind = kind, Value = value, Count = AirportCargo.IsRoom(kind) ? 400 : 0, Points = { (0f, -618f) } };

        // ---------------------------------------------------------------- the catalogue

        [Test]
        public void TheKindsHaveTheirSavedNumbers()
        {
            CollectionAssert.AreEqual(Enumerable.Range(160, 11).ToArray(), Kinds.Select(k => (int)k).ToArray(), "saved by value: these numbers are final");
            Assert.IsTrue(Enumerable.Range(160, 11).All(AirportPartKinds.IsKnown));
            Assert.AreEqual(8, AirportPart.Freighter);
            foreach (AirportPartKind k in Enum.GetValues(typeof(AirportPartKind))) Assert.AreEqual(Kinds.Contains(k), AirportCargo.Is(k), k.ToString());
        }

        /// <summary>Kind, footprint, floor, price in euros, build days, machinery's upkeep, posts, height, whether it stands outside the fence.</summary>
        [TestCase(AirportPartKind.CargoShed, 90f, 36f, 3_240, 4_860_000, 212, false, 32, 12.5f, false)]
        [TestCase(AirportPartKind.ColdRoom, 0f, 0f, 400, 1_000_000, 60, true, 3, 0f, false)]
        [TestCase(AirportPartKind.DangerousGoodsRoom, 0f, 0f, 400, 1_000_000, 60, false, 3, 0f, false)]
        [TestCase(AirportPartKind.AnimalCentre, 0f, 0f, 400, 800_000, 60, false, 3, 0f, false)]
        [TestCase(AirportPartKind.Vault, 0f, 0f, 400, 1_600_000, 90, false, 6, 0f, false)]
        [TestCase(AirportPartKind.BondedZone, 0f, 0f, 400, 200_000, 14, false, 3, 0f, false)]
        [TestCase(AirportPartKind.SortHub, 216f, 108f, 23_328, 69_984_000, 365, true, 600, 14f, false)]
        [TestCase(AirportPartKind.MailCentre, 54f, 36f, 1_944, 4_860_000, 180, false, 20, 12.5f, false)]
        [TestCase(AirportPartKind.TruckDocks, 30f, 4f, 120, 200_000, 30, false, 8, 5f, true)]
        [TestCase(AirportPartKind.LorryYard, 40f, 25f, 1_000, 150_000, 45, false, 2, 0f, true)]
        [TestCase(AirportPartKind.HighBay, 36f, 36f, 1_296, 583_200, 120, true, 0, 22f, false)]
        public void EveryBranchOfTheCatalogueKnowsTheKind(AirportPartKind kind, float x, float z, int area, int euros, int days, bool mechanical, int posts, float height, bool landside)
        {
            AirportPart p = Of(kind, kind == AirportPartKind.CargoShed || kind == AirportPartKind.SortHub || kind == AirportPartKind.HighBay ? 1 : 0);
            Assert.AreEqual((x, z), AirportPartCatalog.DefaultSize(p));
            Assert.AreEqual((x, z), AirportPartCatalog.Size(p));
            Assert.AreEqual(area, AirportCargo.AreaM2(p), 0.01);
            Assert.AreEqual(euros * 100L, AirportPartCatalog.PriceCents(p));
            Assert.AreEqual(days, AirportPartCatalog.BuildDays(p));
            Assert.AreEqual(mechanical, AirportPartCatalog.Mechanical(p));
            AerodromeRules r = AerodromeRules.Current;
            Assert.AreEqual(euros * 100L * (mechanical ? r.UpkeepMechanicalBp : r.UpkeepBuildingBp) / 10_000, AirportPartCatalog.UpkeepCentsPerYear(p));
            var by = new Dictionary<AirportEmployer, int>();
            AirportPartCatalog.AddPosts(p, by);
            Assert.AreEqual(posts > 0 ? 1 : 0, by.Count);
            if (posts > 0) Assert.AreEqual(posts, by[AirportEmployer.Cargo], "the cargo firms' own (decision AC4)");
            Assert.IsFalse(AirportPartCatalog.CityPays(AirportEmployer.Cargo, null));
            Assert.AreEqual(height, AirportReview.HeightOf(p));
            Assert.AreEqual(landside, AirportTerminals.IsLandside(kind));
            Assert.IsNull(AirportPartLimits.Problem(p));
            Assert.AreEqual(0, AirportPartLimits.FlagsOf(kind));
            Assert.That(AirportTerminals.GridLoadKw(p), Is.GreaterThan(0));

            string asset = AirportPartCatalog.DefaultAsset(kind, p);
            Assert.AreEqual(asset, AirportPartCatalog.DefaultAsset(kind), "a picture needs no part");
            Assert.AreEqual(kind == AirportPartKind.LorryYard, asset.Length == 0, "only a paved yard has no model");
            (float mx, float mz) = AirportPartCatalog.ModelSize(p);
            Assert.AreEqual(!AirportCargo.IsRoom(kind), mx > 0f && mz > 0f);

            // Its outline: a footprint's four corners, a room's one point.
            Assert.AreEqual(AirportCargo.IsRoom(kind) ? 1 : 4, AirportReview.Outline(Field().Runway, p).Count);
        }

        [Test]
        public void TheGradesAndSizesHaveTheirOwnNumbers()
        {
            long Euros(AirportPartKind k, int v) => AirportPartCatalog.PriceCents(Of(k, v)) / 100;
            Assert.AreEqual((4_860_000L, 4_860_000L, 10_368_000L), (Euros(AirportPartKind.CargoShed, 0), Euros(AirportPartKind.CargoShed, 1), Euros(AirportPartKind.CargoShed, 2)));
            Assert.AreEqual(1_244_160, Euros(AirportPartKind.HighBay, 2), "30 % over an automated shed's price");
            Assert.AreEqual((23, 32, 29), (AirportCargo.Posts(Of(AirportPartKind.CargoShed)), AirportCargo.Posts(Of(AirportPartKind.CargoShed, 1)), AirportCargo.Posts(Of(AirportPartKind.CargoShed, 2))));
            Assert.AreEqual((200, 600, 1_500), (AirportCargo.Posts(Of(AirportPartKind.SortHub)), AirportCargo.Posts(Of(AirportPartKind.SortHub, 1)), AirportCargo.Posts(Of(AirportPartKind.SortHub, 2))));
            Assert.AreEqual((126f, 72f), AirportCargo.DefaultSize(Of(AirportPartKind.SortHub)));
            Assert.AreEqual((342f, 180f), AirportCargo.DefaultSize(Of(AirportPartKind.SortHub, 2)));
            Assert.IsTrue(AirportPartCatalog.Mechanical(Of(AirportPartKind.CargoShed, 2)));
            AirportPart vast = Of(AirportPartKind.CargoShed, 1);
            vast.SizeX = vast.SizeZ = 360f;
            Assert.AreEqual(600, AirportPartCatalog.BuildDays(vast), "at most");
        }

        /// <summary>The research's check on the posts: a shed employs 0.5 to 1.5 people for each 1 000 t it handles a year at the higher grades; one worked by hand up to 1.5.</summary>
        [Test]
        public void AShedsPostsFitItsTonnes()
        {
            AirCargoRules r = AerodromeRules.Current.Cargo;
            foreach (CargoGrade g in Enum.GetValues(typeof(CargoGrade)))
            {
                double per1000T = r.ShedJobs(g) / r.ShedT(g);
                Assert.That(per1000T, Is.InRange(0.5, 1.5), g.ToString());
            }
        }

        // ---------------------------------------------------------------- freighter stands

        [Test]
        public void AFreighterStandHasNoBridgesAndItsOwnPrice()
        {
            Airport a = Field();
            AirportPart s = FreighterStand(a, 100f, kind: StandKind.Contact);
            Assert.IsNull(AirportPartLimits.Problem(s));
            Assert.AreEqual(1_500_000_00L, AirportPartCatalog.PriceCents(s));
            Assert.AreEqual(45, AirportPartCatalog.BuildDays(s));
            Assert.IsFalse(AirportPartCatalog.Mechanical(s));
            Assert.AreEqual(0f, AirportReview.HeightOf(s));
            Assert.IsFalse(a.Layout.Pieces.Any(p => p.Kind == AirportPieceKind.JetBridge));
            Assert.IsFalse(a.Layout.Stands[0].Contact);
            s.Set(AirportPart.Hydrant, true);
            Assert.AreEqual(2_500_000_00L, AirportPartCatalog.PriceCents(s));
            Assert.IsTrue(AirportPartCatalog.Mechanical(s));
            s.Bridges = 1;
            Assert.IsNotNull(AirportPartLimits.Problem(s));
            s.Bridges = 0;
            s.Stand = StandKind.Mars;
            Assert.IsNotNull(AirportPartLimits.Problem(s));

            // The bit is a runway's precision approach: it makes no runway a freighter stand, and other stands are as before.
            Assert.IsFalse(AirportCargo.IsFreighterStand(new AirportPart { Kind = AirportPartKind.Runway, Flags = AirportPart.PrecisionA }));
            Assert.AreEqual((300_000 + 1_600_000) * 100L, AirportPartCatalog.PriceCents(new AirportPart { Kind = AirportPartKind.Stand, Bridges = 1 }));
        }

        [Test]
        public void AFreighterStandBringsNoPassengers()
        {
            AirportPreset p = AirportPresets.Find("regional");
            var rw = new AirportRunway(0f, 0f, 90f, AirportPresets.ClampRunway(p, 0), 45f, 20f, 20f);
            var a = new Airport { Number = 1, TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1) };
            AirportCapacity before = a.Capacity;
            FreighterStand(a, 0f, -900f, letter: CodeLetter.F);
            AirportCapacity after = a.Capacity;
            Assert.AreEqual((before.Aircraft, before.StandMovementsPerHour, before.PassengersPerYear), (after.Aircraft, after.StandMovementsPerHour, after.PassengersPerYear));

            Airport cargoOnly = Field();
            FreighterStand(cargoOnly, 100f);
            Assert.AreEqual(0, cargoOnly.Capacity.PassengersPerHour);
            Assert.AreEqual(AirportLimit.Aircraft, cargoOnly.Capacity.Limit);
            Assert.IsFalse(cargoOnly.ToAirfield().Stands[0].Takes(new AircraftType { Wingspan = 36 }), "shut to today's flights");
        }

        // ---------------------------------------------------------------- limits and places

        [Test]
        public void NumbersThatAreNotTheKindsAreRefused()
        {
            void Bad(AirportPart p) => Assert.IsNotNull(AirportPartLimits.Problem(p), p.Kind + " " + p.Value + " " + p.Count);
            Bad(Of(AirportPartKind.CargoShed, 3));
            Bad(Of(AirportPartKind.SortHub, -1));
            Bad(Of(AirportPartKind.MailCentre, 1));
            Bad(new AirportPart { Kind = AirportPartKind.ColdRoom });
            Bad(new AirportPart { Kind = AirportPartKind.Vault, Count = 10, SizeX = 5f });
            Bad(new AirportPart { Kind = AirportPartKind.TruckDocks, Count = 8, SizeX = 100f });
            Bad(new AirportPart { Kind = AirportPartKind.TruckDocks, Count = AirportCargo.MaxDocks + 1 });
            Bad(new AirportPart { Kind = AirportPartKind.LorryYard, Count = 100, SizeX = 10f, SizeZ = 10f });
            Bad(new AirportPart { Kind = AirportPartKind.CargoShed, Flags = AirportPart.Freighter });
        }

        [Test]
        public void BuildingsSnapToWholeBaysAndHallsAsBefore()
        {
            var shed = new AirportPart { Kind = AirportPartKind.CargoShed, SizeX = 91f, SizeZ = 20f, Value = 2 };
            AirportTerminals.Snap(shed);
            Assert.AreEqual((108f, 36f, 2), (shed.SizeX, shed.SizeZ, shed.Value));
            Assert.IsTrue(AirportCargo.OnBays(shed));
            var rack = new AirportPart { Kind = AirportPartKind.HighBay, SizeX = 18f, SizeZ = 10f };
            AirportTerminals.Snap(rack);
            Assert.AreEqual((18f, 18f), (rack.SizeX, rack.SizeZ));
            var hall = new AirportPart { Kind = AirportPartKind.ProcessorHall, SizeX = 91f, SizeZ = 20f };
            AirportTerminals.Snap(hall);
            Assert.AreEqual((108f, 36f, 1), (hall.SizeX, hall.SizeZ, hall.Value));
            var yard = new AirportPart { Kind = AirportPartKind.LorryYard, SizeX = 51f, SizeZ = 20f };
            AirportTerminals.Snap(yard);
            Assert.AreEqual((51f, 20f), (yard.SizeX, yard.SizeZ));
        }

        [Test]
        public void DocksStandAgainstTheBackHoweverTheShedIsTurned()
        {
            foreach (float heading in new[] { 0f, 37f, 90f, 200f, 359f })
            {
                var plan = new AirportPlan();
                AirportPart shed = plan.Add(new AirportPart { Kind = AirportPartKind.CargoShed, HeadingDeg = heading, SizeX = 90f, SizeZ = 54f, Points = { (10f, 20f) } });
                AirportPart docks = plan.Add(new AirportPart { Kind = AirportPartKind.TruckDocks, Count = 6 });
                Assert.IsTrue(AirportCargo.PlaceDocks(docks, shed, 500f));
                Assert.AreSame(shed, AirportCargo.BuildingOfDocks(plan, docks), heading.ToString());
                (float across, float ahead) = AirportTerminals.Local(shed, docks.At);
                Assert.AreEqual(45f - 6 * AirportCargo.DockPitchM * 0.5f, across, 0.01f, "moved in from the corner");
                Assert.AreEqual(-29f, ahead, 0.01f, "outside the back wall");
                docks.HeadingDeg = heading;
                Assert.IsNull(AirportCargo.BuildingOfDocks(plan, docks), "its doors into the wall");
            }

            var small = new AirportPart { Kind = AirportPartKind.MailCentre, Points = { (0f, 0f) } };
            Assert.IsFalse(AirportCargo.PlaceDocks(new AirportPart { Kind = AirportPartKind.TruckDocks, Count = 20 }, small, 0f));
            Assert.AreEqual(14, AirportCargo.MostDocks(small));
        }

        // ---------------------------------------------------------------- the checks

        [Test]
        public void AFinishedCargoAreaPassesEveryCheck()
        {
            Airport a = Finished(out AirportPart shed);
            Assert.That(Found(a).Select(f => f.English), Is.EqualTo(new[] { "No bonded zone in a cargo shed: no goods go over the border." }));
            Room(a, shed, AirportPartKind.BondedZone, 200);
            List<AirportFinding> found = Found(a);
            Assert.IsEmpty(found, string.Join("; ", found.Select(f => f.English)));
            Assert.IsFalse(AirportReview.Refuses(AirportReview.Check(a.Layout), out string why), why);
        }

        /// <summary>A standard shed with all the docks its back takes, a yard and a freighter stand close by.</summary>
        internal static Airport Finished(out AirportPart shed)
        {
            Airport a = Field();
            shed = Building(a, 200f);
            Docks(a, shed, 24);
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.LorryYard, Count = 30, Points = { (200f, -680f) } });
            FreighterStand(a, 200f, -550f, StandKind.Contact);
            return a;
        }

        [Test]
        public void WhatIsMissingWarnsSoThePartsMayComeInAnyOrder()
        {
            Airport a = Field();
            AirportPart shed = Building(a, 200f);
            Assert.IsFalse(Refuses(a, shed.Id));
            Assert.IsTrue(Warns(a, "No truck docks"));
            Assert.IsFalse(Warns(a, "No apron"));
            Docks(a, shed, 5);
            Assert.IsTrue(Warns(a, "5 truck docks; 24"));
            Assert.IsTrue(Warns(a, "no lorry yard"));
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.LorryYard, Count = 3, Points = { (200f, -700f) } });
            Assert.IsTrue(Warns(a, "has 3 bays; 6"));

            Airport inland = Field();
            inland.Plan.Add(new AirportPart { Kind = AirportPartKind.CargoShed, SizeX = 90f, SizeZ = 36f, Points = { (200f, -900f) } });
            Assert.IsTrue(Warns(inland, "No apron"));

            FreighterStand(inland, 200f, -520f, StandKind.Contact);
            Assert.IsTrue(Warns(inland, "far from the cargo sheds"));
        }

        [Test]
        public void WhatCannotStandThereRefuses()
        {
            Airport a = Field();
            AirportPart shed = Building(a, 200f, w: 95f);
            Assert.IsTrue(Refuses(a, shed.Id), "off its bays");
            shed.SizeX = 90f;
            Assert.IsFalse(Refuses(a, shed.Id));

            AirportPart stand = FreighterStand(a, 200f, -600f);
            Assert.IsTrue(Refuses(a, stand.Id), "a stand on the shed");
            a.Plan.Remove(stand.Id);
            AirportPart second = Building(a, 280f);
            Assert.IsTrue(Refuses(a, second.Id), "a shed on the shed: the later part is named");
            Assert.IsFalse(Refuses(a, shed.Id));
            a.Plan.Remove(second.Id);

            AirportPart room = a.Plan.Add(new AirportPart { Kind = AirportPartKind.ColdRoom, Count = 100, Points = { (500f, -500f) } });
            Assert.IsTrue(Refuses(a, room.Id), "a room on the apron");
            a.Plan.Remove(room.Id);
            Room(a, shed, AirportPartKind.ColdRoom, 3_000);
            AirportPart vault = Room(a, shed, AirportPartKind.Vault, 241);
            Assert.IsTrue(Refuses(a, vault.Id), "no floor left");
            vault.Count = 240;
            Assert.IsFalse(Refuses(a, vault.Id));

            AirportPart docks = a.Plan.Add(new AirportPart { Kind = AirportPartKind.TruckDocks, Count = 4, HeadingDeg = 180f, Points = { (200f, -650f) } });
            Assert.IsTrue(Refuses(a, docks.Id), "docks away from the wall");
            a.Plan.Remove(docks.Id);
            Docks(a, shed, 6, -20f);
            AirportPart over = Docks(a, shed, 6, -10f);
            Assert.IsTrue(Refuses(a, over.Id), "docks over docks");
        }

        [Test]
        public void AHighBayStoreIsInAShedOfItsGrade()
        {
            Airport a = Field();
            AirportPart shed = Building(a, 200f, value: 2);
            var rack = a.Plan.Add(new AirportPart { Kind = AirportPartKind.HighBay, Value = 2, SizeX = 36f, SizeZ = 36f, Points = { (173f, -618f) } });
            Assert.IsFalse(Refuses(a, rack.Id));
            rack.Value = 1;
            Assert.IsTrue(Refuses(a, rack.Id), "another grade");
            rack.Value = 2;
            rack.Points[0] = (160f, -618f);
            Assert.IsTrue(Refuses(a, rack.Id), "through the wall");
            rack.Points[0] = (173f, -618f);
            AirportPart second = a.Plan.Add(new AirportPart { Kind = AirportPartKind.HighBay, Value = 2, SizeX = 36f, SizeZ = 36f, Points = { (190f, -618f) } });
            Assert.IsTrue(Refuses(a, second.Id), "two on one floor");
            Assert.IsFalse(Refuses(a, shed.Id));
        }

        // ---------------------------------------------------------------- drawn and fenced

        [Test]
        public void EveryPartWithAFootprintIsDrawnAndTheLandsideIsOutsideTheFence()
        {
            Airport a = Field();
            AirportPart shed = Building(a, 200f, w: 198f, d: 72f, value: 2);
            Building(a, 400f, AirportPartKind.MailCentre, 0, 54f);
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.HighBay, Value = 2, SizeX = 54f, SizeZ = 36f, Points = { (200f, -636f) } });
            Room(a, shed, AirportPartKind.ColdRoom, 500, 60f);
            AirportArea before = a.Layout.Area;
            AirportPart docks = Docks(a, shed, 10);
            AirportPart yard = a.Plan.Add(new AirportPart { Kind = AirportPartKind.LorryYard, Count = 12, Points = { (200f, -760f) } });
            a.Invalidate();
            AirportLayout l = a.Layout;
            int Pieces(AirportPieceKind k) => l.Pieces.Count(p => p.Kind == k);
            Assert.AreEqual(3, Pieces(AirportPieceKind.CargoBuilding), "a front of 198 m is two of the shed's models, the mail centre one");
            Assert.AreEqual(3 * 2, Pieces(AirportPieceKind.HighBay));
            Assert.AreEqual(10, Pieces(AirportPieceKind.TruckDock));
            Assert.AreEqual(1, Pieces(AirportPieceKind.LorryYard));
            Assert.AreEqual((before.HalfLength, before.HalfWidth), (l.Area.HalfLength, l.Area.HalfWidth), "docks and yard are by the city's roads");
            Assert.IsFalse(l.Area.Contains(yard.At.x, yard.At.z));
            foreach (AirportPiece p in l.Pieces.Where(p => AirportCargo.Is(a.Plan.Find(p.PartId)?.Kind ?? AirportPartKind.Runway)))
            {
                AirportPart part = a.Plan.Find(p.PartId);
                (float x, float z, float height) = AirportPartCatalog.SlabOf(p, part);
                Assert.That(x > 0f && z > 0f && height > 0f, part.Kind + " has a block while its model is not there");
                Assert.IsTrue(AirportTerminals.Inside(part, (p.X, p.Z)), "a piece lies in its part");
            }

            AirportPiece door = l.Pieces.First(p => p.Kind == AirportPieceKind.TruckDock);
            Assert.AreEqual(1f, door.ScaleX, 1e-4f);
            Assert.AreEqual(docks.HeadingDeg, door.YawDeg, 1e-3f);
        }

        // ---------------------------------------------------------------- capacity

        [Test]
        public void TheLeastOfFloorDocksFaceAndLiftNamesItself()
        {
            Airport a = Field();
            AirportPart shed = Building(a, 200f);
            AirCargoCapacity c = AirportCargo.CapacityOf(a.Plan);
            Assert.AreEqual((0L, AirCargoLimit.None, 0), (c.KgPerDay, c.Limit, c.Buildings), "no docks: it does not open");
            Docks(a, shed, 8, -20f);
            c = AirportCargo.CapacityOf(a.Plan);
            Assert.AreEqual(3_240 * 10_000L / 365, c.FloorKgPerDay);
            Assert.AreEqual(8 * 1_400_000L / 365, c.DocksKgPerDay);
            Assert.AreEqual(18 * 16 * 2_500L, c.AirsideKgPerDay, "90 m of front: 18 containers an hour");
            Assert.AreEqual((c.DocksKgPerDay, AirCargoLimit.TruckDocks), (c.KgPerDay, c.Limit));
            Docks(a, shed, 16, 26f);
            c = AirportCargo.CapacityOf(a.Plan);
            Assert.AreEqual((c.FloorKgPerDay, AirCargoLimit.Floor, 24), (c.KgPerDay, c.Limit, c.TruckDocks));
            c = AirportCargo.CapacityOf(a.Plan, long.MinValue, 10_000);
            Assert.AreEqual((10_000L, AirCargoLimit.Lift), (c.KgPerDay, c.Limit));
            c = AirportCargo.CapacityOf(a.Plan, long.MinValue, 0);
            Assert.AreEqual((0L, AirCargoLimit.Lift), (c.KgPerDay, c.Limit));
            var rules = AerodromeRules.Current.Clone();
            rules.Cargo.UldPerHourPer5M = 0.01;
            Assert.AreEqual(AirCargoLimit.AirsideFace, AirportCargo.CapacityOf(a.Plan, rules: rules).Limit);
            Assert.AreEqual(1, AerodromeRules.Current.Cargo.UldPerHourPer5M, "a copy of the rules has its own cargo table");
        }

        [TestCase(0, 5, 700)]
        [TestCase(1, 10, 1_400)]
        [TestCase(2, 17, 2_380)]
        public void TheGradeSetsTheFloorsAndTheDocksRate(int grade, int tonnesM2, int tonnesDock)
        {
            Airport a = Field();
            Docks(a, Building(a, 200f, value: grade), 10);
            AirCargoCapacity c = AirportCargo.CapacityOf(a.Plan);
            Assert.AreEqual(3_240L * tonnesM2 * 1_000 / 365, c.FloorKgPerDay);
            Assert.AreEqual(10L * tonnesDock * 1_000 / 365, c.DocksKgPerDay);
        }

        [Test]
        public void EachRoomTakesItsTreatmentAndItsFloor()
        {
            Airport a = Field();
            AirportPart shed = Building(a, 200f);
            Docks(a, shed, 24);
            long all = AirportCargo.CapacityOf(a.Plan).FloorKgPerDay;
            foreach (AirTreatment t in new[] { AirTreatment.Perishables, AirTreatment.Pharma, AirTreatment.LiveAnimals, AirTreatment.Valuables, AirTreatment.Dangerous })
            {
                Assert.IsFalse(AirportCargo.CapacityOf(a.Plan).Takes(t), t + " without its room (decision AK4)");
            }

            foreach (AirTreatment t in new[] { AirTreatment.General, AirTreatment.Express, AirTreatment.Mail, AirTreatment.Outsize }) Assert.IsTrue(AirportCargo.CapacityOf(a.Plan).Takes(t), t.ToString());
            Room(a, shed, AirportPartKind.ColdRoom, 365);
            Room(a, shed, AirportPartKind.BondedZone, 1_000);
            AirCargoCapacity c = AirportCargo.CapacityOf(a.Plan);
            Assert.AreEqual(10_000, c.PoolKg(AirCargoPool.ColdRoom));
            Assert.AreEqual(all, c.FloorKgPerDay, 1, "a room takes its floor from the rest; a bonded zone holds general cargo");
            Assert.IsTrue(c.Bonded && c.Takes(AirTreatment.Perishables) && c.Takes(AirTreatment.Pharma) && !c.Takes(AirTreatment.Dangerous));
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.HighBay, Value = 1, SizeX = 18f, SizeZ = 18f, Points = { (200f, -618f) } });
            Assert.AreEqual(all + 324L * 10_000 / 365, AirportCargo.CapacityOf(a.Plan).FloorKgPerDay, 2, "20 t a m² instead of 10");
        }

        [Test]
        public void ASortHubWorksWithItsIntegratorAndAMailCentreOnItsOwn()
        {
            Airport a = Field();
            a.Today = 10;
            AirportPart hub = Building(a, 200f, AirportPartKind.SortHub, 0, 126f, 72f), mail = Building(a, 450f, AirportPartKind.MailCentre, 0, 54f);
            Docks(a, hub, 30);
            Docks(a, mail, 8);
            Assert.AreEqual(CargoLack.Integrator, AirportCargo.LacksOf(a.Plan, hub, 10));
            Assert.AreEqual(CargoLack.None, AirportCargo.LacksOf(a.Plan, hub), "the checks take the firm as there");
            AirCargoCapacity c = AirportCargo.CapacityOf(a.Plan, 10);
            Assert.AreEqual((0L, 1_944L * 10_000 / 365), (c.PoolKg(AirCargoPool.SortHub), c.PoolKg(AirCargoPool.MailCentre)));
            Assert.AreEqual(200, AirportCargo.IdlePosts(a));
            Assert.AreEqual(20 + 38, AirportCharges.Jobs(a).other, "the empty hub's posts are not offered");
            Assert.AreEqual(20 + 38, AirportStaff.Posts(a)[(int)AirportEmployer.Cargo]);
            a.Plan.Cargo.Integrator.Firm = 1;
            Assert.AreEqual(400_000, AirportCargo.CapacityOf(a.Plan, 10).PoolKg(AirCargoPool.SortHub), "20 000 parcels of 4 kg an hour, 5 hours");
            Assert.AreEqual(200 + 20 + 38, AirportCharges.Jobs(a).other);
        }

        [Test]
        public void ThePartsStillBeingBuiltCountOnTheirDay()
        {
            Airport a = Field();
            AirportPart shed = Building(a, 200f), docks = Docks(a, shed, 24);
            shed.OpensDay = 20;
            docks.OpensDay = 30;
            Assert.AreEqual(CargoLack.NotBuilt | CargoLack.TruckDocks, AirportCargo.LacksOf(a.Plan, shed, 10));
            Assert.AreEqual(CargoLack.TruckDocks, AirportCargo.LacksOf(a.Plan, shed, 20));
            Assert.AreEqual(0, AirportCargo.CapacityOf(a.Plan, 20).KgPerDay);
            Assert.That(AirportCargo.CapacityOf(a.Plan, 30).KgPerDay, Is.GreaterThan(0));
        }

        [Test]
        public void TheBandsAreAtNinetyAndAHundredPercent()
        {
            Assert.AreEqual((AirCargoBand.Free, AirCargoBand.Busy, AirCargoBand.Full), (AirportCargo.BandOf(0.89), AirportCargo.BandOf(0.9), AirportCargo.BandOf(1.0)));
        }

        // ---------------------------------------------------------------- lift

        [Test]
        public void HoldsAndFreighterStandsMakeTheLift()
        {
            AircraftDesign a320 = AircraftDesign.Derive(35.8, 37.57, 180, 0, 138, 2_100, 0, null), b777 = AircraftDesign.Derive(64.8, 73.9, 365, 0, 149, 3_000, 0, null);
            AircraftDesign light = AirportReview.LightAircraft;
            Assert.AreEqual((2_500L, 20_000L, 0L), (AirportCargo.HoldKg(a320), AirportCargo.HoldKg(b777), AirportCargo.HoldKg(light)));
            a320.Freighter = true;
            a320.CargoTonnes = 21;
            Assert.AreEqual(21_000, AirportCargo.HoldKg(a320), "a freighter carries its payload");

            Airport a = Field();
            Assert.AreEqual(0, AirportCargo.LiftOf(a).KgPerDay);
            FreighterStand(a, 100f);
            AirLift lift = AirportCargo.LiftOf(a);
            Assert.AreEqual((12, 1_200_000L, 0L), (lift.FreighterMovementsPerDay, lift.FreighterKgPerDay, lift.BellyKgPerDay), "six turns of 150 minutes in 16 hours, 100 t each way");
        }
    }
}
