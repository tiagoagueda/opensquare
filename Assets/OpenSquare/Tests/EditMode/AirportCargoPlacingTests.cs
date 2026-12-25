using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Placing an airport's cargo parts by hand and showing them (issue #1421;
    /// docs/AVIATION.md "Air cargo", "Placing it"): <see cref="AirportCargoPlacing"/>, the ground under them,
    /// the pieces drawn and <see cref="AirportCargoPanel"/>. The field is <see cref="AirportCargoTests.Field"/>'s:
    /// an apron from x 0 to 600, its south edge at z -600.
    /// </summary>
    public class AirportCargoPlacingTests
    {
        const float Edge = -600f;

        [SetUp, TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static (float x, float z)[] At(params (float x, float z)[] points) => points;

        static AirportPart Shed(int grade = 1) => new AirportPart { Kind = AirportPartKind.CargoShed, Value = grade };

        static AirportPart Added(Airport a, AirportPart p)
        {
            AirportPart real = a.Plan.Add(p);
            a.Invalidate();
            return real;
        }

        static IEnumerable<AirportFinding> Refusals(Airport a, int part)
        {
            return AirportReview.Check(new AirportLayout(a.Type, a.Runway, a.Plan)).Where(f => f.Level == FindingLevel.Refuse && f.PartId == part);
        }

        static float Turn(float a, float b) => Math.Abs(AirportRunway.NormaliseDegrees(a - b + 180f) - 180f);

        // ---------------------------------------------------------------- buildings

        [TestCase(100f, 192f, 90f, 36f)]
        [TestCase(192f, 100f, 90f, 36f)]
        [TestCase(100f, 104f, 18f, 36f)]
        [TestCase(100f, 281f, 180f, 36f)]
        public void AShedDrawnAlongTheApronHasItsFrontOnItInWholeBays(float x0, float x1, float wide, float deep)
        {
            Airport a = AirportCargoTests.Field();
            AirportPart p = AirportCargoPlacing.Draw(a.WholeLayout, Shed(2), At((x0, Edge - 0.02f * Math.Abs(x1 - x0)), (x1, Edge + 0.02f * Math.Abs(x1 - x0)), (150f, Edge - 39f)));
            Assert.AreEqual((wide, deep), (p.SizeX, p.SizeZ));
            Assert.IsTrue(AirportCargo.OnBays(p));
            Assert.AreEqual(2, p.Value, "the grade asked for");
            Assert.That(Turn(p.HeadingDeg, 0f), Is.LessThan(0.01f), "its front looks north, at the apron");
            Assert.AreEqual((int)(wide / 5f) * 5, AirportCargo.AirsideFaceM(a.Plan, p), "all of its front is on the apron");
            AirportPart real = Added(a, p);
            CollectionAssert.IsEmpty(Refusals(a, real.Id).Select(f => f.English));
        }

        [Test]
        public void TheDepthIsTheThirdPointsAndAtLeastTwoBays()
        {
            Airport a = AirportCargoTests.Field();
            float Deep(float z) => AirportCargoPlacing.Draw(a.WholeLayout, Shed(), At((100f, Edge), (190f, Edge), (150f, z))).SizeZ;
            Assert.AreEqual(36f, Deep(Edge - 3f));
            Assert.AreEqual(54f, Deep(Edge - 55f));
            Assert.AreEqual(108f, Deep(Edge - 110f));
        }

        [Test]
        public void WithTwoPointsItsBackIsAwayFromTheRunwayAndWithOneItHasItsUsualSize()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart two = AirportCargoPlacing.Draw(a.WholeLayout, Shed(), At((100f, Edge), (190f, Edge)));
            Assert.That(Turn(two.HeadingDeg, 0f), Is.LessThan(0.01f));
            Assert.That(two.At.z, Is.LessThan(Edge));
            AirportPart one = AirportCargoPlacing.Draw(a.WholeLayout, Shed(), At((150f, Edge - 20f)));
            Assert.AreEqual((90f, 36f), (one.SizeX, one.SizeZ));
        }

        [TestCase(AirportPartKind.MailCentre, 0, 54f, 36f)]
        [TestCase(AirportPartKind.SortHub, 0, 126f, 72f)]
        [TestCase(AirportPartKind.SortHub, 1, 216f, 108f)]
        public void AHubAndAMailCentreHaveTheirKindsSize(AirportPartKind kind, int value, float w, float d)
        {
            Airport a = AirportCargoTests.Field();
            AirportPart p = AirportCargoPlacing.Place(a.WholeLayout, new AirportPart { Kind = kind, Value = value }, At((300f, Edge - d * 0.5f - 2f)));
            Assert.AreEqual((w, d), (p.SizeX, p.SizeZ));
            Assert.AreEqual((int)(w / 5f) * 5, AirportCargo.AirsideFaceM(a.Plan, p), "nudged onto the apron");
            CollectionAssert.IsEmpty(Refusals(a, Added(a, p).Id).Select(f => f.English));
        }

        // ---------------------------------------------------------------- docks, yard, high-bay, stand

        [Test]
        public void DocksGoToTheBackOfTheNearestBuildingAsManyAsItWants()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart shed = AirportCargoTests.Building(a, 100f);
            AirportCargoTests.Building(a, 400f);
            Assert.IsNull(AirportCargoPlacing.Docks(a.Plan, 100f, Edge - 300f, 0), "too far from any");
            AirportPart docks = AirportCargoPlacing.Docks(a.Plan, 100f, Edge - 50f, 0);
            Assert.AreEqual(AirportCargo.AdvisedDocks(shed), AirportCargo.DocksOf(docks));
            Assert.AreSame(shed, AirportCargo.BuildingOfDocks(a.Plan, Added(a, docks)));
            Assert.AreEqual(CargoLack.None, AirportCargo.LacksOf(a.Plan, shed));
        }

        [Test]
        public void ASecondRowTakesTheFreeWallAndAFullWallTakesNone()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart shed = AirportCargoTests.Building(a, 100f);   // 90 m of wall: 24 doors
            int most = AirportCargo.MostDocks(shed), stood = 0;
            for (int i = 0; i < 10; i++)
            {
                AirportPart row = AirportCargoPlacing.DocksAt(a.Plan, shed, 0f, 10);
                if (row == null) break;
                stood += AirportCargo.DocksOf(row);
                AirportPart real = Added(a, row);
                CollectionAssert.IsEmpty(Refusals(a, real.Id).Select(f => f.English), "row " + i);
            }

            Assert.AreEqual(24, most);
            Assert.That(stood, Is.InRange(most - 1, most), "shorter rows fill what is left");
            Assert.AreEqual(stood, AirportCargo.DocksAt(a.Plan, shed));
            // No two rows share a door.
            List<AirportPart> rows = a.Plan.Of(AirportPartKind.TruckDocks).OrderBy(d => d.At.x).ToList();
            for (int i = 1; i < rows.Count; i++)
            {
                float gap = rows[i].At.x - rows[i - 1].At.x - (AirportCargo.DocksOf(rows[i]) + AirportCargo.DocksOf(rows[i - 1])) * AirportCargo.DockPitchM * 0.5f;
                Assert.That(gap, Is.GreaterThan(-0.05f));
            }
        }

        [Test]
        public void AYardHoldsItsBaysAndTurnsWithTheDocksNearIt()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart shed = AirportCargoTests.Building(a, 100f);
            AirportPart docks = AirportCargoTests.Docks(a, shed, 12);
            foreach (int bays in new[] { 1, 10, 40, 160, 320, 2_000 })
            {
                AirportPart yard = AirportCargoPlacing.Yard(a.WholeLayout, bays, At((100f, Edge - 90f)));
                Assert.AreEqual(bays, AirportCargo.BaysOf(yard));
                Assert.IsNull(AirportCargo.Problem(yard), bays + " bays");
                Assert.That(Turn(yard.HeadingDeg, docks.HeadingDeg), Is.LessThan(0.01f));
            }

            Assert.AreEqual(1, AirportCargoPlacing.YardRows(10));
            Assert.That(AirportCargoPlacing.YardRows(320), Is.GreaterThan(2));
        }

        [Test]
        public void AHighBayStoreFillsTheBaysClickedAndTakesItsShedsGrade()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart shed = AirportCargoTests.Building(a, 100f, value: 2, d: 54f);
            Assert.IsNull(AirportCargoPlacing.HighBay(a.Plan, At((300f, Edge - 20f), (310f, Edge - 20f))), "no shed there");
            AirportPart rack = AirportCargoPlacing.HighBay(a.Plan, At((60f, Edge - 5f), (85f, Edge - 30f)));
            Assert.AreEqual((36f, 36f, 2), (rack.SizeX, rack.SizeZ, rack.Value));
            CollectionAssert.IsEmpty(Refusals(a, Added(a, rack).Id).Select(f => f.English));
            AirportPart one = AirportCargoPlacing.HighBay(a.Plan, At((140f, Edge - 50f), (500f, Edge - 900f)));
            Assert.IsTrue(AirportCargo.OnBays(one));
            CollectionAssert.IsEmpty(Refusals(a, Added(a, one).Id).Select(f => f.English), "a second click outside stops at the wall");
        }

        [Test]
        public void AFreighterStandIsForFreightersAndHasNoBridges()
        {
            foreach (bool remote in new[] { false, true })
            {
                AirportPart p = AirportCargoPlacing.FreighterStand(CodeLetter.E, remote, 300f, -520f, 540f);
                Assert.IsTrue(AirportCargo.IsFreighterStand(p));
                Assert.IsNull(AirportCargo.Problem(p));
                Assert.AreEqual(180f, p.HeadingDeg);
                Assert.AreEqual(remote ? StandKind.Remote : StandKind.Contact, p.Stand);
            }
        }

        /// <summary>In whichever package it is.</summary>
        [Test]
        public void EveryCargoToolHasAPictureOfAModel()
        {
            string packages = null;
            for (string d = TestContext.CurrentContext.TestDirectory; d != null && packages == null; d = Path.GetDirectoryName(d))
            {
                string at = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                if (Directory.Exists(at)) packages = at;
            }

            Assert.IsNotNull(packages);
            foreach (string id in new[] { "shed", "room", "highbay", "docks", "sort", "mail", "stand" })
            {
                string asset = AirportPlacing.PictureOf("transport.airport.cargo-" + id);
                Assert.IsNotNull(asset, id);
                string[] parts = asset.Split('/');
                Assert.IsTrue(File.Exists(Path.Combine(packages, parts[0], "assets", parts[1], "asset.toml")), asset);
            }

            Assert.IsNull(AirportPlacing.PictureOf("transport.airport.cargo-yard"), "paved ground: a pictogram");
        }

        // ---------------------------------------------------------------- what hangs on a building, the grade's price

        [Test]
        public void RoomsRacksAndDocksHangOnTheirBuildingAndTheYardDoesNot()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart shed = AirportCargoTests.Building(a, 100f), other = AirportCargoTests.Building(a, 400f);
            AirportPart cold = AirportCargoTests.Room(a, shed, AirportPartKind.ColdRoom, 400), docks = AirportCargoTests.Docks(a, shed, 8);
            AirportCargoTests.Room(a, shed, AirportPartKind.ColdRoom, 100);
            AirportCargoTests.Room(a, other, AirportPartKind.ColdRoom, 50);
            AirportPart rack = Added(a, AirportCargoPlacing.HighBay(a.Plan, At((60f, Edge - 5f))));
            Added(a, AirportCargoPlacing.Yard(a.WholeLayout, 10, At((100f, Edge - 80f))));
            CollectionAssert.IsSupersetOf(AirportCargoPlacing.HangingOn(a.Plan, shed), new[] { cold, docks, rack });
            Assert.AreEqual(4, AirportCargoPlacing.HangingOn(a.Plan, shed).Count);
            Assert.AreEqual(1, AirportCargoPlacing.HangingOn(a.Plan, other).Count);
            CollectionAssert.IsEmpty(AirportCargoPlacing.HangingOn(a.Plan, cold));
            Assert.AreEqual(500, AirportCargoPlacing.RoomM2(a.Plan, shed, AirportPartKind.ColdRoom));
            Assert.AreEqual(0, AirportCargoPlacing.RoomM2(a.Plan, shed, AirportPartKind.Vault));
        }

        [Test]
        public void ADearerGradeCostsTheDifferenceOfShedAndRacksAndACheaperOneNothing()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart shed = AirportCargoTests.Building(a, 100f);
            long bare = AirportCargoPlacing.GradeCents(a.Plan, shed, CargoGrade.Automated);
            Assert.AreEqual((10_368_000L - 4_860_000L) * 100, bare);
            Added(a, AirportCargoPlacing.HighBay(a.Plan, At((60f, Edge - 5f), (85f, Edge - 30f))));
            Assert.AreEqual(bare + (1_244_160L - 583_200L) * 100, AirportCargoPlacing.GradeCents(a.Plan, shed, CargoGrade.Automated));
            Assert.AreEqual(0, AirportCargoPlacing.GradeCents(a.Plan, shed, CargoGrade.Standard));
            shed.Value = 2;
            Assert.AreEqual(0, AirportCargoPlacing.GradeCents(a.Plan, shed, CargoGrade.Manual));
        }

        // ---------------------------------------------------------------- the fence, the airport's ground, the slope

        [Test]
        public void LorriesStayOffTheApronAndTheApronOffTheLorries()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart onApron = AirportCargoPlacing.Yard(a.WholeLayout, 10, At((300f, -520f), (300f, -900f)));
            Assert.IsNotNull(AirportCargoPlacing.FenceRefusal(a.WholeLayout, onApron));
            AirportPart onStrip = AirportCargoPlacing.Yard(a.WholeLayout, 10, At((-900f, 60f), (-900f, 200f)));
            Assert.IsNotNull(AirportCargoPlacing.FenceRefusal(a.WholeLayout, onStrip));

            AirportPart shed = AirportCargoTests.Building(a, 100f);
            Assert.IsNull(AirportCargoPlacing.FenceRefusal(a.WholeLayout, AirportCargoPlacing.DocksAt(a.Plan, shed, 0f, 8)));
            AirportPart yard = AirportCargoPlacing.Yard(a.WholeLayout, 10, At((100f, Edge - 90f)));
            Assert.IsNull(AirportCargoPlacing.FenceRefusal(a.WholeLayout, yard));
            Added(a, yard);
            var apron = new AirportPart { Kind = AirportPartKind.Apron, Points = { (50f, -800f), (150f, -800f), (150f, -660f), (50f, -660f) } };
            Assert.IsNotNull(AirportCargoPlacing.FenceRefusal(a.WholeLayout, apron), "over the yard");
        }

        [Test]
        public void TheDocksAndTheirRoadLieOutsideTheAirportsGround()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart shed = AirportCargoTests.Building(a, 300f, w: 180f);
            AirportPart docks = AirportCargoTests.Docks(a, shed, 24);
            Assert.IsTrue(a.Layout.Area.Contains(shed.At.x, shed.At.z, 0f));
            Assert.IsFalse(a.Layout.Area.Contains(docks.At.x, docks.At.z - 12f, 0f), "a circle round a wide shed would take the road before its docks");

            var book = new AirportBook();
            book.Add(a);
            Assert.AreSame(a, AirportCargoPlacing.LandsideAt(book, docks.At.x + 20f, docks.At.z));
            Assert.IsNull(AirportCargoPlacing.LandsideAt(book, shed.At.x, shed.At.z));
        }

        [TestCase(AirportPartKind.CargoShed, 0.029f, false)]
        [TestCase(AirportPartKind.CargoShed, 0.035f, true)]
        [TestCase(AirportPartKind.LorryYard, 0.045f, false)]
        [TestCase(AirportPartKind.LorryYard, 0.055f, true)]
        [TestCase(AirportPartKind.ColdRoom, 0.5f, false)]
        public void SteepGroundIsRefusedAndLevellingHelps(AirportPartKind kind, float slope, bool refused)
        {
            Airport a = AirportCargoTests.Field();
            var p = new AirportPart { Kind = kind, Value = 0, Count = kind == AirportPartKind.ColdRoom ? 100 : 0, Points = { (100f, Edge - 60f) } };
            float Ground(float x, float z) => 20f + x * slope;
            Assert.AreEqual(refused, AirportCargoPlacing.TooSteep(p, Ground));
            AirportPart real = Added(a, p);
            bool found = AirportGradients.Check(a.WholeLayout, Ground, null, real.Id).Any(f => f.Level == FindingLevel.Refuse);
            Assert.AreEqual(refused, found);
        }

        [Test]
        public void AHoleUnderAShedIsRefusedThoughTheGroundIsLevel()
        {
            AirportPart p = Shed();
            p.Points.Add((100f, Edge - 60f));
            Assert.IsFalse(AirportCargoPlacing.TooSteep(p, (x, z) => 20f));
            Assert.IsTrue(AirportCargoPlacing.TooSteep(p, (x, z) => Math.Abs(x - 100f) < 11f && Math.Abs(z - p.At.z) < 40f ? 15f : 20f));
        }

        // ---------------------------------------------------------------- from then on (T11, T13), the panel

        [Test]
        public void OnlyTheFirstShedAndFreighterStandAreAnnounced()
        {
            Airport a = AirportCargoTests.Field();
            AirportPart shed = Shed(), hub = new AirportPart { Kind = AirportPartKind.SortHub }, stand = AirportCargoPlacing.FreighterStand(CodeLetter.E, true, 0f, 0f, 0f);
            Assert.IsTrue(AirportCargoPlacing.FirstShed(a.Plan, shed));
            Assert.IsFalse(AirportCargoPlacing.FirstShed(a.Plan, hub));
            Assert.IsTrue(AirportCargoPlacing.FirstFreighterStand(a.Plan, stand));
            Assert.IsFalse(AirportCargoPlacing.FirstFreighterStand(a.Plan, new AirportPart { Kind = AirportPartKind.Stand }));
            a.Plan.Cargo.ShedOpened = a.Plan.Cargo.FreighterStandOpened = true;
            Assert.IsFalse(AirportCargoPlacing.FirstShed(a.Plan, shed));
            Assert.IsFalse(AirportCargoPlacing.FirstFreighterStand(a.Plan, stand));
        }

        [Test]
        public void BeforeTheFirstShedThePanelSaysNothingOfGoodsOrLimits()
        {
            Airport a = AirportCargoTests.Field();
            AirportCargoPanel p = AirportCargoPanel.Of(a);
            Assert.IsFalse(p.HasParts);
            CollectionAssert.IsEmpty(p.Bars);
            CollectionAssert.IsEmpty(p.Goods, "they go as before, by their price");
            Assert.IsFalse(p.WaitsForShed);

            // A mail centre alone works, but none of the city's goods come through it.
            AirportPart mail = AirportCargoTests.Building(a, 100f, AirportPartKind.MailCentre, 0, 54f);
            AirportCargoTests.Docks(a, mail, 4);
            AirportCargoTests.FreighterStand(a, 300f);
            AirportCargo.Step(a);
            Assert.IsFalse(a.Plan.Cargo.ShedOpened);
            p = AirportCargoPanel.Of(a);
            Assert.IsTrue(p.HasParts && p.WaitsForShed);
            Assert.AreEqual(1, p.Status.Capacity.Buildings);
            CollectionAssert.IsEmpty(p.Bars);
            CollectionAssert.IsEmpty(p.Goods);
            Assert.AreEqual(0, p.UsePermille);
            Assert.IsTrue(Warned(a, mail, "only once a cargo shed has opened"));
            AirportCargoTests.Building(a, 300f);
            Assert.IsFalse(Warned(a, mail, "only once a cargo shed has opened"), "one is there");
            Assert.IsNull(AirportCargoPanel.Of(new Airport { Number = 2 }), "an airport of the old fixed layout");
        }

        static bool Warned(Airport a, AirportPart part, string words)
        {
            var found = new System.Collections.Generic.List<AirportFinding>();
            AirportCargo.Check(new AirportLayout(a.Type, a.Runway, a.Plan), found);
            return found.Any(f => f.PartId == part.Id && f.Level == FindingLevel.Warn && f.English.Contains(words));
        }

        [Test]
        public void GoodsOnlyFreightersCarryAreRefusedWithoutAFreighterStand()
        {
            Airport a = AirportCargoTests.Finished(out AirportPart shed);
            a.Today = 1_000;
            AirportCargoTests.Room(a, shed, AirportPartKind.DangerousGoodsRoom, 400);
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.FireStation, Value = 10, Points = { (300f, 150f) } });
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.Terminal, Value = 800, SizeX = 60f, SizeZ = 30f, Points = { (450f, -620f) } });
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.Stand, Stand = StandKind.Remote, Letter = CodeLetter.C, HeadingDeg = 180f, Points = { (450f, -520f) } });
            a.Invalidate();
            AirportCargo.Step(a);
            Assert.IsTrue(a.Plan.Cargo.ShedOpened && a.Plan.Cargo.FreighterStandOpened);
            AirportCargoPanel p = AirportCargoPanel.Of(a);
            CargoGoods Of(AirTreatment t) => p.Goods.Single(g => g.Treatment == t);
            foreach (AirTreatment t in new[] { AirTreatment.Outsize, AirTreatment.Dangerous }) Assert.IsTrue(Of(t).Taken && !Of(t).NeedsFreighter, t.ToString());

            a.Plan.Remove(a.Plan.Stands().First(AirportCargo.IsFreighterStand).Id);
            a.Invalidate();
            p = AirportCargoPanel.Of(a);
            Assert.That(p.Status.Capacity.KgPerDay, Is.GreaterThan(0), "the holds of the passenger planes");
            Assert.IsTrue(Of(AirTreatment.General).Taken);
            foreach (AirTreatment t in new[] { AirTreatment.Outsize, AirTreatment.Dangerous })
            {
                Assert.IsTrue(!Of(t).Taken && Of(t).NeedsFreighter && Of(t).Needs == null, t.ToString());
                Assert.AreEqual(0, Of(t).MostKg);
            }
        }

        [Test]
        public void ThePanelMarksTheOneLimitAndNamesTheRoomARefusalIsFor()
        {
            Airport a = AirportCargoTests.Field();
            a.Today = 1_000;
            AirportPart shed = AirportCargoTests.Building(a, 100f);
            AirportCargoTests.Docks(a, shed, 2);
            AirportCargoTests.Room(a, shed, AirportPartKind.ColdRoom, 400);
            AirportCargoTests.FreighterStand(a, 300f);
            foreach (AirportPart part in a.Plan.Parts) part.OpensDay = long.MinValue;
            AirportCargo.Step(a);
            Assert.IsTrue(a.Plan.Cargo.ShedOpened, "the shed works");

            AirportCargoPanel p = AirportCargoPanel.Of(a);
            Assert.IsTrue(p.HasParts);
            CollectionAssert.AreEqual(new[] { AirCargoLimit.Floor, AirCargoLimit.TruckDocks, AirCargoLimit.AirsideFace, AirCargoLimit.Lift }, p.Bars.Select(b => b.Limit));
            Assert.AreEqual(1, p.Bars.Count(b => b.Holds));
            CargoBar least = p.Bars.Single(b => b.Holds);
            Assert.AreEqual(p.Bars.Min(b => b.KgPerDay), least.KgPerDay);
            Assert.AreEqual(p.Status.Capacity.KgPerDay, least.KgPerDay);
            Assert.AreEqual(1000, p.Bars.Max(b => b.Permille));

            CargoGoods Of(AirTreatment t) => p.Goods.Single(g => g.Treatment == t);
            Assume.That(p.Status.Capacity.KgPerDay, Is.GreaterThan(0));
            Assert.IsTrue(Of(AirTreatment.General).Taken);
            Assert.IsTrue(Of(AirTreatment.Pharma).Taken);
            Assert.AreEqual(AirportPartKind.Vault, Of(AirTreatment.Valuables).Needs);
            Assert.AreEqual(AirportPartKind.AnimalCentre, Of(AirTreatment.LiveAnimals).Needs);
            Assert.AreEqual(AirportPartKind.DangerousGoodsRoom, Of(AirTreatment.Dangerous).Needs);

            Assert.IsFalse(Of(AirTreatment.Valuables).Ordered);
            Assert.IsNull(Of(AirTreatment.Pharma).Needs);

            // A vault being built: still refused, but not for want of ordering one.
            AirportCargoTests.Room(a, shed, AirportPartKind.Vault, 100).OpensDay = a.Today + 30;
            p = AirportCargoPanel.Of(a);
            Assert.IsFalse(Of(AirTreatment.Valuables).Taken);
            Assert.IsTrue(Of(AirTreatment.Valuables).Ordered);

            // The docks gone, nothing works.
            a.Plan.Remove(a.Plan.First(AirportPartKind.TruckDocks).Id);
            a.Invalidate();
            p = AirportCargoPanel.Of(a);
            CollectionAssert.IsEmpty(p.Bars);
            Assert.IsTrue(p.Goods.All(g => !g.Taken));
            Assert.IsTrue(Of(AirTreatment.Pharma).Ordered, "its cold room is there");
        }

        /// <summary>Every air route crosses the border: a shed without a bonded zone ends the airport's cargo, which is said before and after.</summary>
        [Test]
        public void AShedWithoutABondedZoneIsWarnedOfAndThePanelSaysTheBorderIsShut()
        {
            Airport a = AirportCargoTests.Field();
            a.Today = 1_000;
            bool Warned(PlacingCheck c) => c.Warnings.Any(w => w.finding.English.Contains("bonded zone"));
            var drawn = new AirportPart { Kind = AirportPartKind.CargoShed, Value = 1, SizeX = 90f, SizeZ = 36f, Points = { (100f, Edge - 18f) } };
            Assert.IsFalse(AirportCargoPanel.Of(a).BondedRefuses, "no shed decides yet");
            Assert.IsTrue(Warned(AirportPlacing.Check(a, drawn)), "on the card by the cursor, before it is ordered");

            AirportPart shed = AirportCargoTests.Building(a, 100f);
            AirportCargoTests.Docks(a, shed, 8);
            AirportCargo.Step(a);
            Assert.IsTrue(a.Plan.Cargo.ShedOpened);
            Assert.IsTrue(AirportCargoPanel.Of(a).BondedRefuses);
            Assert.IsFalse(AirportCargoPanel.Of(a).BondedOrdered);

            var open = new AerodromeRules();
            open.Cargo.NeedsBonded = false;
            Assert.IsFalse(AirportCargoPanel.Of(a, open).BondedRefuses, "rules without customs");
            Assert.IsFalse(AirportCargo.LacksBonded(a.Plan, open));

            AirportPart zone = AirportCargoTests.Room(a, shed, AirportPartKind.BondedZone, 200);
            zone.OpensDay = a.Today + 14;
            AirportCargoPanel p = AirportCargoPanel.Of(a);
            Assert.IsTrue(p.BondedRefuses && p.BondedOrdered, "still being built");
            Assert.IsFalse(AirportCargo.LacksBonded(a.Plan));
            zone.OpensDay = a.Today;
            Assert.IsFalse(AirportCargoPanel.Of(a).BondedRefuses);
        }

        /// <summary>The part the command tests place to see that only cargo parts have an undo.</summary>
        [Test]
        public void AWindsockBesideTheRunwayIsNotRefused()
        {
            Airport a = AirportCargoTests.Field();
            Assert.IsNull(AirportPlacing.Check(a, new AirportPart { Kind = AirportPartKind.Windsock, Points = { (0f, -300f) } }).Refusal);
        }

        [TestCase(0.5, AirCargoBand.Free, 500)]
        [TestCase(0.95, AirCargoBand.Busy, 950)]
        [TestCase(1.2, AirCargoBand.Full, 1000)]
        public void ThePanelShowsHowFullItIs(double share, AirCargoBand band, int permille)
        {
            Airport a = AirportCargoTests.Field();
            a.Today = 1_000;
            AirportPart shed = AirportCargoTests.Building(a, 100f);
            AirportCargoTests.Docks(a, shed, 8);
            AirportCargoTests.FreighterStand(a, 300f);
            foreach (AirportPart part in a.Plan.Parts) part.OpensDay = long.MinValue;
            AirportCargo.Step(a);
            var trade = new Trade();
            AirFreight.Current = trade;
            try
            {
                long capacity = AirportCargoPanel.Of(a).Status.Capacity.KgPerDay;
                Assert.That(capacity, Is.GreaterThan(1_000));
                trade.Use.In[AirTreatment.General] = (long)(capacity * share);
                AirportCargoPanel p = AirportCargoPanel.Of(a);
                Assert.AreEqual(band, p.Status.Band);
                Assert.That(p.UsePermille, Is.InRange(permille - 2, permille));
            }
            finally
            {
                AirFreight.Current = null;
            }
        }

        sealed class Trade : IAirFreight
        {
            public readonly AirCargoUse Use = new AirCargoUse();

            public AirCargoLoad Waiting(int airport, bool inbound, AirCargoOffer offer) => new AirCargoLoad();

            public AirCargoLoad Board(in AirFlight flight, bool inbound) => new AirCargoLoad();

            public void Unload(in AirFlight flight)
            {
            }

            public void Depart(in AirFlight flight)
            {
            }

            public void Lost(long planeId)
            {
            }

            public AirCargoUse UseOf(int airport) => Use;
        }
    }
}
