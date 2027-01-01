using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>Airports from parts (issue #1415), the turnaround as a task graph (#1417 version 1) and fuel as a cost (#1420 version 1).</summary>
    public class AirportPartsTests
    {
        static AirportType Regional => Airports.Type("airport.regional");
        static AirportType International => Airports.Type("airport.international");

        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AirportRunway Runway(int length, float heading = 90f, float x = 0f, float z = 0f) => new AirportRunway(x, z, heading, length, 45f, 20f, 20f);

        /// <summary>A flying type like an airport planning class (as the assets give them).</summary>
        static AircraftType TypeOf(AircraftCategory c) =>
            new AircraftType { FullId = c.AssetId, Wingspan = c.SpanM, Length = c.LengthM, Seats = c.Seats };

        static (Airport airport, AirportLayout layout) Preset(string id, int length = 0, int side = 1)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.NotNull(p, id);
            AirportRunway rw = Runway(AirportPresets.ClampRunway(p, length));
            var a = new Airport { TypeId = p.TypeId, Runway = rw, Side = side, Plan = AirportPresets.Build(p, rw, side) };
            return (a, a.Layout);
        }

        // ---------------------------------------------------------------- the code scale

        [Test]
        public void TheCodeScaleFollowsAnnex14()
        {
            Assert.AreEqual(CodeLetter.C, AerodromeCode.LetterOfSpan(35.8));
            Assert.AreEqual(CodeLetter.D, AerodromeCode.LetterOfSpan(36.0));
            Assert.AreEqual(CodeLetter.E, AerodromeCode.LetterOfSpan(64.8));
            Assert.AreEqual(CodeLetter.F, AerodromeCode.LetterOfSpan(79.8));
            Assert.AreEqual(3, AerodromeCode.NumberOfLength(1_350));
            Assert.AreEqual(4, AerodromeCode.NumberOfLength(1_800));
            Assert.AreEqual("III", AerodromeCode.FaaGroup(CodeLetter.C));
            Assert.IsTrue(AerodromeCode.TryParseLetter("ADG-V", out CodeLetter faa));
            Assert.AreEqual(CodeLetter.E, faa);
            Assert.IsFalse(AerodromeCode.TryParseLetter("G", out _));
            Assert.AreEqual(158f, AerodromeCode.TaxiwayToRunway(CodeLetter.C, 4, true));
            Assert.AreEqual(93f, AerodromeCode.TaxiwayToRunway(CodeLetter.C, 4, false));
            Assert.AreEqual(73f + 20f, AerodromeCode.TaxiwayToRunway(CodeLetter.C, 3, false), "EASA's visual code 3 by default");
            Assert.AreEqual(40.5f, AerodromeCode.StandWidth(CodeLetter.C), 0.01f);
            Assert.AreEqual(1, AerodromeCode.FireVehicles(5));
            Assert.AreEqual(3, AerodromeCode.FireVehicles(9));
        }

        [Test]
        public void DerivedDesignsComeOutAsTheRealOnes()
        {
            AircraftDesign atr = AircraftDesign.Derive(27.05, 27.17, 70, 0, 105, 1_300, 0, null);
            Assert.AreEqual("3C", atr.Code);
            Assert.AreEqual(WakeCategory.Medium, atr.Wake);
            Assert.AreEqual(5, atr.FireCategory);
            AircraftDesign a320 = AircraftDesign.Derive(35.8, 37.57, 180, 0, 138, 2_100, 0, null);
            Assert.AreEqual("4C", a320.Code);
            Assert.AreEqual(6, a320.FireCategory);
            AircraftDesign b777 = AircraftDesign.Derive(64.8, 73.9, 396, 20, 149, 3_000, 0, null);
            Assert.AreEqual("4E", b777.Code);
            Assert.AreEqual(WakeCategory.Heavy, b777.Wake);
            Assert.AreEqual(9, b777.FireCategory);
        }

        [Test]
        public void AnAircraftAssetMayGiveItsDataAndBadValuesAreRefused()
        {
            Dictionary<string, object> asset = TomlLite.Parse("[vehicle_aircraft]\ncode_letter = \"D\"\nomgws_m = 9.3\nfield_length_m = 2600.0\nholds = 2\nboarding_doors = 3\nfreighter = true\nwake_category = \"H\"\n");
            AircraftSpec spec = AircraftSpec.Read("plane", asset);
            Assert.NotNull(spec);
            AircraftDesign d = AircraftDesign.Derive(47.6, 54.9, 0, 40, 140, 0, 0, spec);
            Assert.AreEqual(CodeLetter.D, d.Letter);
            Assert.AreEqual(9.3, d.OmgwsM, 1e-9);
            Assert.AreEqual(2_600, d.FieldLengthM, 1e-9);
            Assert.AreEqual(2, d.Holds);
            Assert.IsTrue(d.Freighter);
            Assert.AreEqual(3, d.Doors);
            Assert.AreEqual(WakeCategory.Heavy, d.Wake);
            Assert.IsNull(AircraftSpec.Read("plane", TomlLite.Parse("[other]\na = 1\n")));
            Assert.Throws<ModException>(() => AircraftSpec.Read("plane", TomlLite.Parse("[vehicle_aircraft]\ncode_letter = \"Z\"\n")));
            Assert.Throws<ModException>(() => AircraftSpec.Read("plane", TomlLite.Parse("[vehicle_aircraft]\nomgws_m = -2.0\n")));
        }

        // ---------------------------------------------------------------- the rules

        [Test]
        public void TheRulesTakeRegionalOverrides()
        {
            var fields = new[] { new KeyValuePair<string, string>("jet_fuel_cents_per_litre", "80") };
            var regions = new[]
            {
                new AerodromeRegion("gulf", new[] { "ae", "QA" }).Set("jet_fuel_cents_per_litre", "45").Set("fuel_with_passengers", "false"),
            };
            AerodromeRules rules = AerodromeRules.Read(fields, regions);
            Assert.AreEqual(80, rules.JetFuelCentsPerLitre);
            AerodromeRules.Set(rules, "AE");
            Assert.AreEqual(45, AerodromeRules.Current.JetFuelCentsPerLitre);
            Assert.IsFalse(AerodromeRules.Current.FuelWithPassengers);
            AerodromeRules.Set(rules, "PT");
            Assert.AreEqual(80, AerodromeRules.Current.JetFuelCentsPerLitre);
            Assert.IsTrue(AerodromeRules.Current.FuelWithPassengers);
            Assert.Throws<FormatException>(() => AerodromeRules.Default.Clone().Apply("no_such_rule", "1"));
            Assert.Throws<FormatException>(() => AerodromeRules.Default.Clone().Apply("fire_limit_s", "-5"));
            var twice = new[] { new AerodromeRegion("a", new[] { "FR" }), new AerodromeRegion("b", new[] { "FR" }) };
            Assert.Throws<FormatException>(() => AerodromeRules.Read(null, twice));
            foreach (string key in AerodromeRules.Keys) Assert.That(key, Does.Match("^[a-z0-9_]+$"));
        }

        // ---------------------------------------------------------------- the runway

        [Test]
        public void TheRunwayLengthIsCorrectedForHeightHeatAndSlope()
        {
            Assert.AreEqual(2_000, RunwayPerformance.RequiredLength(2_000, 0, 15, 0), 1);
            double high = RunwayPerformance.RequiredLength(2_000, 600, RunwayPerformance.IsaTemperature(600), 0);
            Assert.AreEqual(2_000 * 1.14, high, 2, "7 % a 300 m");
            Assert.That(RunwayPerformance.RequiredLength(2_000, 0, 30, 0), Is.GreaterThan(2_000 * 1.14));
            Assert.That(RunwayPerformance.RequiredLength(2_000, 0, 15, 1), Is.GreaterThan(2_000));
            Assert.AreEqual(RunwayFit.Full, RunwayPerformance.Fit(2_400, 2_300));
            Assert.AreEqual(RunwayFit.PayloadCut, RunwayPerformance.Fit(2_000, 2_300));
            Assert.AreEqual(RunwayFit.TooShort, RunwayPerformance.Fit(1_500, 2_300));
        }

        [Test]
        public void UsabilityFallsWithCrossWindAndRises()
        {
            var climate = new Core.Sky.Climate();
            for (int m = 0; m < 12; m++)
            {
                climate.WindSpeed[m] = 6f;
                climate.WindFrom[m] = 270f;
                climate.MeanTemperature[m] = 10f;
                climate.DailyRange[m] = 8f;
            }

            double along = RunwayPerformance.Usability(climate, 90f, 13);
            double across = RunwayPerformance.Usability(climate, 0f, 13);
            Assert.That(along, Is.GreaterThan(across));
            Assert.That(along, Is.GreaterThan(0.85));
            Assert.That(RunwayPerformance.Usability(climate, 0f, 20), Is.GreaterThan(across));
            Assert.That(RunwayPerformance.FrostDays(climate, 0), Is.GreaterThan(0).And.LessThan(365));
            Assert.AreEqual(0, RunwayPerformance.DeIcingDelayMinutes(100, true));
            Assert.That(RunwayPerformance.DeIcingDelayMinutes(100, false), Is.GreaterThan(0));
        }

        // ---------------------------------------------------------------- the taxiways

        [Test]
        public void TheNetworkSplitsFilletsAndHolds()
        {
            AirportRunway rw = Runway(3_000);
            var parallel = new List<(float x, float z)> { (-1_470f, 160f), (1_470f, 160f) };
            var linkA = new List<(float x, float z)> { (-1_470f, 0f), (-1_470f, 160f) };
            var linkB = new List<(float x, float z)> { (1_470f, 0f), (1_470f, 160f) };
            var net = new TaxiNetwork(rw, new List<(IReadOnlyList<(float x, float z)>, CodeLetter)> { (parallel, CodeLetter.C), (linkA, CodeLetter.C), (linkB, CodeLetter.C) }, 90f);
            Assert.That(net.HoldingPositions.Count, Is.EqualTo(2), "one where each link meets the runway");
            foreach (HoldingPosition h in net.HoldingPositions) Assert.AreEqual(90f, Math.Abs(h.Z), 1f);
            Assert.That(net.Fillets.Count, Is.GreaterThanOrEqualTo(2), "the right-angle turns get fillets");
            List<(float x, float z)> route = net.Route((-1_500f, 0f), (1_500f, 0f));
            Assert.That(route.Count, Is.GreaterThan(2));
            foreach ((float x, float z) q in route)
            {
                if (Math.Abs(q.x) < 1_400f) Assert.That(q.z, Is.GreaterThan(1f), "the way between the ends keeps off the runway");
            }
            double drive = net.DriveLength((0f, 300f), (1_500f, 0f));
            Assert.That(drive, Is.GreaterThan(1_500).And.LessThan(2_200));
        }

        [Test]
        public void ARapidExitTurnsOffAtThirtyDegrees()
        {
            AirportRunway rw = Runway(3_000);
            List<(float x, float z)> exit = TaxiNetwork.RapidExit(rw, (-200f, 3f), (800f, 160f));
            Assert.That(exit.Count, Is.GreaterThan(3));
            Assert.AreEqual(0f, exit[0].z, 0.5f);
            Assert.AreEqual(160f, exit[exit.Count - 1].z, 1f);
            Assert.AreEqual(30f, TaxiNetwork.ExitAngle(rw, exit), 0.5f);
        }

        // ---------------------------------------------------------------- presets

        [Test]
        public void EveryPresetIsTrueToItsPartsAndPasses()
        {
            foreach (AirportPreset p in AirportPresets.All)
            {
                (Airport a, AirportLayout layout) = Preset(p.Id);
                Assert.NotNull(layout, p.Id);
                AirportPlan plan = a.Plan;
                long sum = 0;
                foreach (AirportPart part in plan.Parts) sum += AirportPartCatalog.PriceCents(part);
                Assert.AreEqual(sum, plan.CostCents, p.Id + ": its price is its parts'");
                Assert.AreEqual(sum, AirportPresets.PriceCents(p, a.Runway, 1), p.Id);
                Assert.That(sum, Is.GreaterThan(0), p.Id);
                List<AirportFinding> found = AirportReview.Check(layout);
                Assert.IsFalse(AirportReview.Refuses(found, out string why), p.Id + ": " + why);
                Assert.That(layout.Spine.Count, Is.GreaterThanOrEqualTo(2), p.Id + ": the flights' taxiway");
                Assert.AreEqual(p.Stands, layout.Stands.Count, p.Id);
                AirportCapacity c = a.Capacity;
                Assert.That(c.MovementsPerHour, Is.GreaterThan(0), p.Id);
                Assert.That(c.PassengersPerYear, Is.GreaterThan(0), p.Id);
            }
        }

        [Test]
        public void PresetsGrowInSizeAndPrice()
        {
            long ga = AirportPresets.Build(AirportPresets.Find("ga-airfield"), Runway(900), 1).CostCents;
            long regional = AirportPresets.Build(AirportPresets.Find("regional"), Runway(1_800), 1).CostCents;
            long international = AirportPresets.Build(AirportPresets.Find("international"), Runway(3_000), 1).CostCents;
            long hub = AirportPresets.Build(AirportPresets.Find("hub-starter"), Runway(3_600), 1).CostCents;
            Assert.That(ga, Is.LessThan(regional));
            Assert.That(regional, Is.LessThan(international));
            Assert.That(international, Is.LessThan(hub));
            (Airport small, _) = Preset("regional");
            (Airport big, _) = Preset("international");
            Assert.That(big.Capacity.PassengersPerYear, Is.GreaterThan(small.Capacity.PassengersPerYear));
        }

        [Test]
        public void ThePresetIsLaidOutOnEitherSide()
        {
            (Airport right, AirportLayout r) = Preset("regional", 1_800, 1);
            (Airport left, AirportLayout l) = Preset("regional", 1_800, -1);
            Assert.AreEqual(1, r.Side);
            Assert.AreEqual(-1, l.Side);
            Assert.That(r.Stands[0].Z * l.Stands[0].Z, Is.LessThan(0f), "the stands on opposite sides of a runway heading east");
            Assert.AreEqual(right.Capacity.MovementsPerHour, left.Capacity.MovementsPerHour);
        }

        [Test]
        public void EveryPresetsForecourtIsWithinReachOfARoadOutsideItsGround()
        {
            var wrong = new List<string>();
            foreach (AirportPreset p in AirportPresets.All)
            {
                foreach (int length in new[] { p.MinRunwayM, p.DefaultRunwayM, p.MaxRunwayM })
                {
                    foreach (int side in new[] { 1, -1 })
                    {
                        (Airport a, AirportLayout l) = Preset(p.Id, length, side);
                        AirportPart hall = AirportTerminals.MainBuilding(a.Plan);
                        if (hall == null) continue;
                        (float fx, float fz) = l.Forecourt;
                        AirportArea g = l.Area;
                        float across = ((fx - g.CentreX) * g.RightX + (fz - g.CentreZ) * g.RightZ) * side;
                        float gap = g.HalfWidth - across;
                        (float w, float d) = AirportPartCatalog.Size(hall);
                        string line = $"{p.Id} {length} m side {side}: hall {w:0} x {d:0}, the ground reaches {gap:0} m past the forecourt";
                        TestContext.Progress.WriteLine(line);
                        if (gap > 60f) wrong.Add(line);
                    }
                }
            }

            Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
        }

        // ---------------------------------------------------------------- checks

        [Test]
        public void ABuildingOnTheStripOrTooCloseIsRefused()
        {
            (Airport a, AirportLayout _) = Preset("regional");
            var hangar = new AirportPart { Kind = AirportPartKind.Hangar, HeadingDeg = 0f };
            hangar.Points.Add((0f, 40f));
            a.Plan.Add(hangar);
            a.Invalidate();
            List<AirportFinding> found = AirportReview.Check(a.Layout);
            Assert.IsTrue(found.Exists(f => f.Level == FindingLevel.Refuse && f.PartId == hangar.Id));
        }

        [Test]
        public void ATaxiwayTooNearTheRunwayIsRefusedAndANearOneWarns()
        {
            (Airport a, AirportLayout _) = Preset("international");
            var near = new AirportPart { Kind = AirportPartKind.Taxiway, Letter = CodeLetter.C };
            near.Points.Add((-600f, 100f));
            near.Points.Add((600f, 100f));
            a.Plan.Add(near);
            var close = new AirportPart { Kind = AirportPartKind.Taxiway, Letter = CodeLetter.C };
            close.Points.Add((-600f, -150f));
            close.Points.Add((600f, -150f));
            a.Plan.Add(close);
            a.Invalidate();
            List<AirportFinding> found = AirportReview.Check(a.Layout);
            Assert.IsTrue(found.Exists(f => f.Level == FindingLevel.Refuse && f.PartId == near.Id), "100 m from a precision code 4 runway: under 80 % of 158 m");
            Assert.IsTrue(found.Exists(f => f.Level == FindingLevel.Warn && f.PartId == close.Id), "150 m: under the 158 m");
        }

        // ---- issue #1458: what a part sent by a peer may hold ----

        static AirportPart Sent(AirportPartKind kind, params (float x, float z)[] points)
        {
            var p = new AirportPart { Kind = kind };
            p.Points.AddRange(points.Length > 0 ? points : new[] { (10f, 20f) });
            return p;
        }

        [Test]
        public void AnApronThatCrossesItselfOrIsAsLargeAsACountryIsRefusedBeforeItIsLaidOut()
        {
            const string crosses = "The outline crosses itself.", large = "This part of the airport is too large.";
            string Apron(params (float x, float z)[] points) => AirportPartLimits.ShapeRefusal(Sent(AirportPartKind.Apron, points));

            Assert.That(Apron((0, 0), (300, 0), (300, 200), (0, 200)), Is.Null);
            Assert.That(Apron((0, 0), (300, 0), (300, 200), (150, 50), (0, 200)), Is.Null, "a notch");
            Assert.That(Apron((0, 0), (300, 0), (300, 0), (300, 200), (0, 200), (0, 200), (0, 0)), Is.Null, "corners clicked twice, and closed by hand");
            Assert.That(Apron((0, 0), (150, 0), (300, 0), (300, 200), (0, 200)), Is.Null, "a corner on a straight side");

            // Two triangles of opposite turns: no signed area, so no price.
            Assert.That(AirportPartCatalog.PriceCents(Sent(AirportPartKind.Apron, (-500, -500), (500, 500), (500, -500), (-500, 500))), Is.Zero);
            Assert.That(Apron((-500, -500), (500, 500), (500, -500), (-500, 500)), Is.EqualTo(crosses), "a bow tie");
            Assert.That(Apron((0, 0), (500, 500), (500, -500), (0, 0), (-500, 500), (-500, -500)), Is.EqualTo(crosses), "a bow tie that only touches in its middle");
            Assert.That(Apron((-1e6f, -1e6f), (1e6f, 1e6f), (1e6f, -1e6f), (-1e6f, 1e6f)), Is.EqualTo(large));
            Assert.That(Apron((0, 0), (1e6f, 0), (1e6f, 1)), Is.EqualTo(large), "a sliver");
        }

        [Test]
        public void ALineABuildingAndAFarmOfAnySizeAreNotLaidOut()
        {
            Assert.That(AirportPartLimits.ShapeRefusal(Sent(AirportPartKind.ServiceRoad, (0, 0), (2_000, 0), (2_000, 900))), Is.Null);
            Assert.That(AirportPartLimits.ShapeRefusal(Sent(AirportPartKind.ServiceRoad, (0, 0), (1e6f, 0))), Is.Not.Null);
            Assert.That(AirportPartLimits.ShapeRefusal(Sent(AirportPartKind.FuelPipeline, (0, 0), (60_000, 0))), Is.Null, "a pipeline goes further");
            AirportPart runway = Sent(AirportPartKind.Runway, (0, 0), (4_000, 0));
            runway.SetRunwayHeights(4_100f, 4_110f);
            Assert.That(AirportPartLimits.ShapeRefusal(runway), Is.Null, "its ends' heights are no footprint");
            Assert.That(AirportPartLimits.Problem(runway), Is.Null, "as the console sends one it has checked");
            AirportPart hall = Sent(AirportPartKind.ProcessorHall);
            hall.SizeX = 100_000f;
            Assert.That(AirportPartLimits.ShapeRefusal(hall), Is.Not.Null);
            AirportPart farm = Sent(AirportPartKind.FuelFarm);
            farm.Value = 24_000;
            Assert.That(AirportPartLimits.ShapeRefusal(farm), Is.Null);
            farm.Value = 10_000_000;
            Assert.That(AirportPartLimits.ShapeRefusal(farm), Is.Not.Null, "thousands of tanks by its storage");
        }

        [Test]
        public void APartsNumbersAreHeldToItsKind()
        {
            string Problem(AirportPartKind kind, int value = 0, int count = 0, byte flags = 0, float x = 0f, float z = 0f, float width = 0f)
            {
                AirportPart p = Sent(kind);
                (p.Value, p.Count, p.Flags, p.SizeX, p.SizeZ, p.WidthM) = (value, count, flags, x, z, width);
                return AirportPartLimits.Problem(p);
            }

            // What the tools send.
            Assert.That(Problem(AirportPartKind.FuelFarm, 24_000, 8, AirportPart.Bunded), Is.Null);
            Assert.That(Problem(AirportPartKind.GseYard, 0, 6), Is.Null);
            Assert.That(Problem(AirportPartKind.ProcessorHall, 3, 0, AirportPart.International, 108f, 36f), Is.Null);
            Assert.That(Problem(AirportPartKind.Connector, flags: AirportPart.Tunnel), Is.Null);
            Assert.That(Problem(AirportPartKind.FuelRack, 4, 1), Is.Null);
            Assert.That(Problem(AirportPartKind.Hotel, 0, 480, 0, 60f, 30f), Is.Null);

            Assert.That(Problem(AirportPartKind.FuelFarm, 0, 10_000_000, AirportPart.Bunded, 95f, 40f), Is.Not.Null, "ten million tanks for nothing");
            Assert.That(Problem(AirportPartKind.FuelFarm, 0, 60, AirportPart.Bunded, 95f, 40f), Is.Not.Null, "sixty on the ground of three");
            Assert.That(Problem(AirportPartKind.Terminal, 800), Is.Null);
            Assert.That(Problem(AirportPartKind.Terminal, 3_000), Is.Null);
            Assert.That(Problem(AirportPartKind.Terminal, 10_000_000, x: 1f, z: 1f), Is.Not.Null, "ten million passengers in a cupboard");
            Assert.That(Problem(AirportPartKind.Terminal, 400, x: 20f, z: 20f), Is.Not.Null);
            Assert.That(Problem(AirportPartKind.GseYard, 20), Is.Null);
            Assert.That(Problem(AirportPartKind.GseYard, 10_000_000), Is.Not.Null);
            Assert.That(Problem(AirportPartKind.GseYard, 200, x: 10f, z: 10f), Is.Not.Null);
            Assert.That(Problem(AirportPartKind.Tower, 100_000), Is.Not.Null);
            Assert.That(Problem(AirportPartKind.ServiceRoad, width: 0.001f), Is.Not.Null, "a road too thin to cost anything");

            Assert.That(Problem(AirportPartKind.Stand, flags: AirportPart.Hydrant), Is.Null);
            Assert.That(Problem(AirportPartKind.SurveillanceRadar, flags: AtcParts.Mitigated), Is.Null, "paid for in its price");
            foreach (AirportPartKind kind in new[] { AirportPartKind.Stand, AirportPartKind.FireStation, AirportPartKind.Terminal, AirportPartKind.GseYard })
                Assert.That(Problem(kind, flags: AirportPart.LegacySize), Is.Not.Null, $"{kind}: only a converted airport's");
        }

        [Test]
        public void TheNavigationKitsKeepToThePartsLimits()
        {
            AirportPreset preset = AirportPresets.Find("international");
            AirportRunway rw = Runway(AirportPresets.ClampRunway(preset, 0));
            AirportPlan plan = AirportPresets.Build(preset, rw, 1);
            var parts = new List<AirportPart>();
            foreach (AtcKitLevel level in new[] { AtcKitLevel.Rnav, AtcKitLevel.Cat1, AtcKitLevel.Cat2, AtcKitLevel.Cat3 })
            {
                AtcParts.AddKit(level, true, rw, plan.First(AirportPartKind.Runway), 1, (0f, 0f), p =>
                {
                    parts.Add(p);
                    return p;
                });
            }

            Assert.That(parts.Count, Is.GreaterThan(20));
            foreach (AirportPart p in parts.Concat(plan.Parts)) Assert.That(AirportPartLimits.Problem(p) ?? AirportPartLimits.ShapeRefusal(p), Is.Null, p.ToString());
        }

        [Test]
        public void AFarFireStationCapsTheCategory()
        {
            (Airport a, AirportLayout layout) = Preset("international");
            FireCover near = AirportReview.Fire(layout, long.MinValue);
            Assert.AreEqual(9, near.Category);
            Assert.That(near.DriveSeconds, Is.LessThan(AerodromeRules.Current.FireLimitS));
            AirportPart station = a.Plan.First(AirportPartKind.FireStation);
            station.Points[0] = (-6_000f, 2_500f);
            a.Invalidate();
            FireCover far = AirportReview.Fire(a.Layout, long.MinValue);
            Assert.That(far.DriveSeconds, Is.GreaterThan(AerodromeRules.Current.FireLimitS));
            Assert.AreEqual(AerodromeRules.Current.FireLateCategory, far.Category);
            Assert.AreEqual(AircraftClass.Turboprop, a.Capacity.Aircraft, "category 5 takes the turboprop only");
        }

        [Test]
        public void EveryPresetKeepsItsFireCategoryAtItsLongestRunway()
        {
            foreach (string id in new[] { "regional", "low-cost", "international", "hub-starter" })
            {
                AirportPreset p = AirportPresets.Find(id);
                FireCover cover = AirportReview.Fire(Preset(id, p.MaxRunwayM).layout, long.MinValue);
                Assert.AreEqual(p.FireCategory, cover.Category, id + ", " + cover.DriveSeconds.ToString("0") + " s to the far end");
            }
        }

        // ---------------------------------------------------------------- capacity

        [Test]
        public void CapacityNamesItsBottleneck()
        {
            (Airport a, AirportLayout _) = Preset("international");
            AirportCapacity full = a.Capacity;
            Assert.AreEqual(AircraftClass.NarrowBody, full.Aircraft);
            // The terminal of parts (#1416): one security lane makes it the bottleneck.
            foreach (AirportPart t in a.Plan.Of(AirportPartKind.Security)) t.Count = 1;
            a.Invalidate();
            Assert.AreEqual(AirportLimit.Terminal, a.Capacity.Limit);
            Assert.AreEqual(TerminalLink.Security, a.Capacity.Chain.Bottleneck);
            a.Plan.Remove(a.Plan.First(AirportPartKind.Tower).Id);
            // An old single terminal's figure adds to the chain's.
            var old = new AirportPart { Kind = AirportPartKind.Terminal, Value = 100_000 };
            old.Points.Add(a.Plan.First(AirportPartKind.ProcessorHall).At);
            a.Plan.Add(old);
            a.Invalidate();
            AirportCapacity noTower = a.Capacity;
            // Without a tower only the windsock's rate is left (issue #1418, AC8).
            Assert.AreEqual(AerodromeRules.Current.Atc.WindsockMovements, noTower.RunwayMovementsPerHour);
            Assert.That(noTower.Limit, Is.EqualTo(AirportLimit.Tower).Or.EqualTo(AirportLimit.Stands));
        }

        [Test]
        public void BusyHoursAreBandedBySize()
        {
            Assert.AreEqual(2_000, AirportReview.BusyHours(100));
            Assert.AreEqual(2_500, AirportReview.BusyHours(1_000));
            Assert.AreEqual(2_900, AirportReview.BusyHours(4_000));
            Assert.AreEqual(3_300, AirportReview.BusyHours(8_000));
        }

        [Test]
        public void PartsStillBeingBuiltDoNotCount()
        {
            AirportPreset p = AirportPresets.Find("regional");
            AirportRunway rw = Runway(1_800);
            AirportPlan plan = AirportPresets.Build(p, rw, 1, 1_000);
            var book = new AirportBook();
            Airport a = book.Add(new Airport { TypeId = p.TypeId, Runway = rw, Plan = plan, OpensDay = plan.LastOpensDay });
            book.Advance(1_000);
            Assert.AreEqual(0, a.Capacity.MovementsPerHour, "nothing open yet");
            Assert.AreEqual(p.WalkOutStands, a.Layout.Stands.Count, "the stands keep their numbers while being built");
            foreach (AirportStand s in a.Layout.Stands) Assert.That(s.MaxSpanM, Is.LessThan(1f), "and take no plane");
            uint revision = book.Revision;
            book.Advance(plan.LastOpensDay);
            Assert.That(book.Revision, Is.Not.EqualTo(revision));
            Assert.That(a.Capacity.MovementsPerHour, Is.GreaterThan(0));
            foreach (AirportStand s in a.Layout.Stands) Assert.That(s.MaxSpanM, Is.GreaterThan(30f));
        }

        // ---------------------------------------------------------------- old airports and saves

        [Test]
        public void ConvertingAnOldAirportKeepsItsStandsAndPlanes()
        {
            foreach (AirportType type in new[] { Regional, International })
            {
                var rw = new AirportRunway(500f, 300f, 33f, type.DefaultRunwayM, type.RunwayWidthM, 10f, 12f);
                var old = new Airport { TypeId = type.Id, Runway = rw, Side = -1 };
                AirportLayout before = old.Layout;
                Airfield fieldBefore = old.ToAirfield();
                AirportPlan plan = AirportPresets.FromLegacy(before);
                var converted = new Airport { TypeId = type.Id, Runway = rw, Side = -1, Plan = plan };
                AirportLayout after = converted.Layout;
                Assert.AreEqual(before.Stands.Count, after.Stands.Count, type.Id);
                for (int i = 0; i < before.Stands.Count; i++)
                {
                    Assert.AreEqual(before.Stands[i].X, after.Stands[i].X, 0.01f, type.Id + " stand " + i);
                    Assert.AreEqual(before.Stands[i].Z, after.Stands[i].Z, 0.01f);
                    Assert.AreEqual(before.Stands[i].StopX, after.Stands[i].StopX, 0.05f);
                    Assert.AreEqual(before.Stands[i].StopZ, after.Stands[i].StopZ, 0.05f);
                    Assert.AreEqual(before.Stands[i].NoseDeg, after.Stands[i].NoseDeg, 0.01f);
                }

                Assert.AreEqual(0L, plan.CostCents, "converting is free");
                Assert.IsFalse(AirportReview.Refuses(AirportReview.Check(after), out string why), type.Id + ": " + why);
                Airfield fieldAfter = converted.ToAirfield();
                Assert.AreEqual(fieldBefore.Stands.Count, fieldAfter.Stands.Count);
                Assert.That(fieldAfter.Taxiway.Count, Is.GreaterThanOrEqualTo(2));
                Assert.That(converted.Capacity.MovementsPerHour, Is.GreaterThan(0), type.Id);
                foreach (AircraftCategory c in Airports.Aircraft)
                {
                    if (c.Class > type.MaxAircraft) continue;
                    AircraftType t = TypeOf(c);
                    if (t != null) Assert.IsTrue(fieldAfter.Takes(t), type.Id + " still takes " + c.Name);
                }
            }
        }

        [Test]
        public void AConvertedLongRunwayKeepsItsAirliners()
        {
            var rw = new AirportRunway(0f, 0f, 90f, International.MaxRunwayM, International.RunwayWidthM, 0f, 0f);
            var old = new Airport { TypeId = International.Id, Runway = rw, Side = 1 };
            var converted = new Airport { TypeId = International.Id, Runway = rw, Side = 1, Plan = AirportPresets.FromLegacy(old.Layout) };
            Assert.AreEqual(old.Capacity.Aircraft, converted.Capacity.Aircraft, "its fire station keeps the cover it had");
            Airfield was = old.ToAirfield(), now = converted.ToAirfield();
            Assert.AreEqual(was.Stands.Count, now.Stands.Count);
            for (int i = 0; i < was.Stands.Count; i++)
            {
                Assert.AreEqual(was.StandId(i), now.StandId(i), "the planes keep their stands through the conversion");
                Assert.That(now.Stands[i].X, Is.EqualTo(was.Stands[i].X).Within(0.01));
            }
        }

        [Test]
        public void PlansSurviveASaveAndOldSavesStayLegacy()
        {
            var book = new AirportBook();
            book.Add(new Airport { TypeId = Regional.Id, Runway = Runway(1_800, 33f, 9_000f, 9_000f), Side = 1, OpensDay = 400 });
            (Airport parts, AirportLayout _) = Preset("international");
            parts.Plan.Ownership = AirportOwnership.Concession;
            parts.Plan.First(AirportPartKind.Stand).OpensDay = 2_000;
            book.Add(parts);
            var stream = new MemoryStream();
            book.Write(new BinaryWriter(stream));
            stream.Position = 0;
            var read = new AirportBook();
            read.Read(new BinaryReader(stream), AirportBook.SaveVersion);
            Assert.IsTrue(read.All[0].IsLegacy);
            Assert.IsFalse(read.All[1].IsLegacy);
            AirportPlan back = read.All[1].Plan;
            Assert.AreEqual(parts.Plan.Parts.Count, back.Parts.Count);
            Assert.AreEqual(parts.Plan.NextPartId, back.NextPartId);
            Assert.AreEqual(AirportOwnership.Concession, back.Ownership);
            Assert.AreEqual(2_000L, back.First(AirportPartKind.Stand).OpensDay);
            for (int i = 0; i < back.Parts.Count; i++)
            {
                Assert.AreEqual(parts.Plan.Parts[i].Kind, back.Parts[i].Kind);
                Assert.AreEqual(parts.Plan.Parts[i].Points.Count, back.Parts[i].Points.Count);
                Assert.AreEqual(parts.Plan.Parts[i].CostCents, back.Parts[i].CostCents);
            }

            var again = new MemoryStream();
            read.Write(new BinaryWriter(again));
            CollectionAssert.AreEqual(stream.ToArray(), again.ToArray(), "the same bytes again");

            // Version 2 (before parts): every airport stays of the fixed layout.
            var v2 = new MemoryStream();
            var w = new BinaryWriter(v2);
            w.Write(2);
            w.Write(1);
            w.Write(1);
            w.Write(Regional.Id);
            foreach (float f in new[] { 0f, 0f, 90f, 1_800f, 45f, 5f, 6f }) w.Write(f);
            w.Write((sbyte)1);
            w.Write(77L);
            w.Write(5UL);
            w.Write(300L);
            v2.Position = 0;
            var old = new AirportBook();
            old.Read(new BinaryReader(v2), 2);
            Assert.AreEqual(1, old.Count);
            Assert.IsTrue(old.All[0].IsLegacy);
            Assert.AreEqual(300L, old.All[0].OpensDay);
            Assert.AreEqual(Regional.Stands, old.All[0].Layout.Stands.Count);
        }

        // ---------------------------------------------------------------- money

        [Test]
        public void ConcessionsPayAFeeAndTheCityPaysOnlyItsOwnStaff()
        {
            (Airport a, AirportLayout _) = Preset("regional");
            var book = new AirportBook();
            book.Add(a);
            (int city, int other) = AirportCharges.Jobs(a);
            Assert.That(city, Is.GreaterThan(0));
            Assert.That(other, Is.GreaterThan(0), "the shops and the state's tower");
            long upkeep = AirportCharges.UpkeepCentsPerYear(a);
            Assert.That(upkeep, Is.GreaterThan(0));
            a.Plan.Ownership = AirportOwnership.Concession;
            (int city2, int other2) = AirportCharges.Jobs(a);
            Assert.AreEqual(0, city2);
            Assert.AreEqual(city + other, other2);
            Assert.AreEqual(0, AirportCharges.UpkeepCentsPerYear(a));
            var posts = new List<Core.Economy.PublicPost>();
            AirportCharges.AddPosts(book, posts);
            Assert.That(posts.ConvertAll(p => p.Id), Is.EqualTo(new[] { AirportCharges.OtherPostId(a.Number) }));
        }

        [Test]
        public void FuelIsBoughtAndSoldAtTheRegionsPrice()
        {
            (Airport a, AirportLayout _) = Preset("regional");
            var book = new AirportBook();
            book.Add(a);
            AircraftType t = TypeOf(Airports.Aircraft[Airports.Aircraft.Count - 1]);
            Assert.NotNull(t);
            (long bought, long sold) = AirportCharges.BookFuel(a, null, t, AirportCharges.OneFlight);
            Assert.That(bought, Is.GreaterThan(0));
            double litres = Turnaround.FuelUplift(t.Design, AerodromeRules.Current);
            Assert.AreEqual(litres * AerodromeRules.Current.JetFuelCentsPerLitre, bought, 1);
            Assert.AreEqual(litres * AerodromeRules.Current.IntoPlaneFeeCentsPerLitre, sold - bought, 2, "the margin is the into-plane fee");
            a.Plan.Ownership = AirportOwnership.Concession;
            Assert.AreEqual((0L, 0L), AirportCharges.BookFuel(a, null, t, AirportCharges.OneFlight));
        }

        // ---------------------------------------------------------------- the turnaround

        static AircraftDesign Atr => AircraftDesign.Derive(27.05, 27.17, 70, 0, 105, 1_300, 0, null);
        static AircraftDesign A320 => AircraftDesign.Derive(35.8, 37.57, 180, 0, 138, 2_100, 0, null);
        static AircraftDesign Wide => AircraftDesign.Derive(64.75, 66.8, 325, 20, 140, 2_800, 0, null);

        static double Minutes(AircraftDesign d, StandKind stand, int bridges, FuelSupply fuel, AerodromeRules rules = null) =>
            Turnaround.Work(d, new Turnaround.Setting { Stand = stand, Bridges = bridges, Fuel = fuel, Refuellers = 2 }, rules).Minutes;

        [Test]
        public void TurnaroundsTakeTheirRealTimes()
        {
            Assert.That(Minutes(Atr, StandKind.WalkOut, 0, FuelSupply.Bowser), Is.InRange(20, 30), "a turboprop");
            AerodromeRules noFuelOnBoard = AerodromeRules.Default.Clone();
            noFuelOnBoard.FuelWithPassengers = false;
            double after = Minutes(A320, StandKind.Contact, 1, FuelSupply.Bowser, noFuelOnBoard), during = Minutes(A320, StandKind.Contact, 1, FuelSupply.Bowser);
            Assert.That(after, Is.InRange(36, 48), "a narrow-body, full service at a bridge, fuel after deplaning");
            Assert.That(during, Is.InRange(32, 46), "with fuel on board");
            Assert.That(after, Is.GreaterThanOrEqualTo(during));
            Assert.That(Minutes(Wide, StandKind.Contact, 2, FuelSupply.Hydrant), Is.InRange(55, 80), "a wide-body");
        }

        [Test]
        public void TheTurnaroundIsAGraph()
        {
            Turnaround.Plan p = Turnaround.Work(A320, new Turnaround.Setting { Stand = StandKind.Contact, Bridges = 1, Fuel = FuelSupply.Hydrant });
            Assert.AreEqual(8, p.Steps.Count);
            TurnStep deplane = p.Step(TurnTask.Deplane), clean = p.Step(TurnTask.Clean), board = p.Step(TurnTask.Board), close = p.Step(TurnTask.Close);
            TurnStep unload = p.Step(TurnTask.Unload), load = p.Step(TurnTask.Load);
            Assert.That(clean.Start, Is.GreaterThanOrEqualTo(deplane.End));
            Assert.That(board.Start, Is.GreaterThanOrEqualTo(clean.End));
            Assert.That(load.Start, Is.GreaterThanOrEqualTo(unload.End));
            Assert.That(close.Start, Is.GreaterThanOrEqualTo(Math.Max(board.End, Math.Max(load.End, p.Step(TurnTask.Fuel).End))));
            Assert.AreEqual(close.End, p.Minutes, 1e-9);
            Assert.That(p.FuelLitres, Is.GreaterThan(1_000));
        }

        [Test]
        public void BusyVehiclesSlowTheTurnButNeverStopIt()
        {
            var pools = new int[9];
            for (int i = 0; i < pools.Length; i++) pools[i] = 2;
            var quiet = new Turnaround.Setting { Stand = StandKind.Remote, Fuel = FuelSupply.Bowser, Refuellers = 2, Pools = pools };
            Turnaround.Setting busy = quiet;
            busy.Busy = 8;
            double a = Turnaround.Work(A320, quiet).Minutes, b = Turnaround.Work(A320, busy).Minutes;
            Assert.That(b, Is.GreaterThan(a));
            var none = new int[9];
            Turnaround.Setting empty = quiet;
            empty.Pools = none;
            empty.Refuellers = 0;
            Assert.That(Turnaround.Work(A320, empty).Minutes, Is.GreaterThan(a).And.LessThan(double.PositiveInfinity));
            Assert.That(Minutes(A320, StandKind.Remote, 0, FuelSupply.Bowser), Is.GreaterThan(Minutes(A320, StandKind.Contact, 1, FuelSupply.Bowser)), "buses take longer than a bridge");
            Assert.That(Minutes(A320, StandKind.Contact, 1, FuelSupply.Outside), Is.GreaterThanOrEqualTo(Minutes(A320, StandKind.Contact, 1, FuelSupply.Hydrant)));
        }

        [Test]
        public void PartsAirportsTimeTheirTurnaroundsAndTurnAwayWhatTheyCannotTake()
        {
            (Airport a, AirportLayout _) = Preset("regional");
            Airfield f = a.ToAirfield();
            Assert.NotNull(f.TurnaroundSeconds);
            Assert.NotNull(f.Admits);
            Assert.NotNull(f.CrosswindLimitKt);
            AircraftType narrow = TypeOf(Airports.Aircraft[Airports.Aircraft.Count - 1]);
            double s = f.TurnaroundSeconds(narrow, 0, 0);
            Assert.That(s / 60, Is.InRange(25, 60));
            Assert.That(f.TurnaroundSeconds(narrow, 0, 6), Is.GreaterThanOrEqualTo(s));
            var jumbo = new AircraftType { FullId = "jumbo", Wingspan = 68.4, Length = 76.3 };
            Assert.IsFalse(f.Admits(jumbo), "a code E plane at a code C airport");
        }

        static byte[] TrafficBytes(AirTraffic t)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) t.Write(w);
            return stream.ToArray();
        }

        /// <summary>Stands keep their ids for life (issue #1415): removing a middle one renumbers none, the planes at the others stay put, and both saves keep the ids.</summary>
        [Test]
        public void RemovingAStandKeepsTheOtherStandsAndTheirPlanes()
        {
            (Airport a, AirportLayout _) = Preset("international");
            var bounds = new FlightBounds(-5000, -5000, 5000, 5000);
            var jet = new AircraftType { Key = 1, FullId = "test/jet" };
            var types = new[] { jet };
            Airfield before = a.ToAirfield();
            Assert.That(before.Stands.Count, Is.GreaterThanOrEqualTo(4));
            var ids = new List<int>();
            for (int i = 0; i < before.Stands.Count; i++) ids.Add(before.StandId(i));
            Assert.That(ids, Is.Unique);
            CollectionAssert.AreEqual(a.Plan.Stands().ConvertAll(p => p.Id), ids, "a stand's id is its part's");

            var traffic = new AirTraffic { Seed = 5 };
            for (int i = 0; i < 4; i++) traffic.Step(0.5, new[] { before }, types, bounds);
            Assert.That(traffic.Aircraft.Count(p => p.Phase == FlightPhase.AtStand), Is.GreaterThanOrEqualTo(2), "a new airport starts with planes parked");

            // Remove a middle stand, one with a plane on it if there is one.
            int gone = ids[ids.Count / 2];
            foreach (int id in ids.GetRange(1, ids.Count - 2))
            {
                if (traffic.Aircraft.Any(p => p.Stand == id && p.Phase == FlightPhase.AtStand))
                {
                    gone = id;
                    break;
                }
            }

            var parked = new Dictionary<int, (int stand, double x, double z)>();
            foreach (Aircraft p in traffic.Aircraft)
            {
                if (p.Phase != FlightPhase.AtStand || p.Stand == gone) continue;
                FlightPose pose = p.PoseOn(before);
                parked[p.Id] = (p.Stand, pose.X, pose.Z);
            }

            Assert.That(parked, Is.Not.Empty);
            Assert.IsTrue(a.Plan.Remove(gone));
            a.Invalidate();
            Airfield after = a.ToAirfield();
            var left = new List<int>();
            for (int i = 0; i < after.Stands.Count; i++) left.Add(after.StandId(i));
            CollectionAssert.AreEqual(ids.FindAll(id => id != gone), left, "the other stands keep their ids");
            Assert.AreEqual(-1, after.StandIndex(gone));

            traffic.Step(0.5, new[] { after }, types, bounds);
            Assert.IsFalse(traffic.Aircraft.Any(p => p.Stand == gone), "no plane is left on the removed stand");
            foreach (KeyValuePair<int, (int stand, double x, double z)> k in parked)
            {
                Aircraft p = traffic.Aircraft.FirstOrDefault(q => q.Id == k.Key);
                Assert.NotNull(p, "plane " + k.Key + " stays");
                Assert.AreEqual(k.Value.stand, p.Stand, "plane " + k.Key + " keeps its stand");
                if (p.Phase != FlightPhase.AtStand) continue;
                FlightPose pose = p.PoseOn(after);
                Assert.That(pose.X, Is.EqualTo(k.Value.x).Within(1e-6));
                Assert.That(pose.Z, Is.EqualTo(k.Value.z).Within(1e-6));
            }

            // The flights' save and the plan's save keep the ids; a new stand never takes the removed one's.
            byte[] saved = TrafficBytes(traffic);
            var loaded = new AirTraffic();
            using (var r = new BinaryReader(new MemoryStream(saved))) loaded.Read(r, AirTraffic.FormatVersion);
            Assert.That(TrafficBytes(loaded), Is.EqualTo(saved));
            CollectionAssert.AreEqual(traffic.Aircraft.Select(p => p.Stand).ToList(), loaded.Aircraft.Select(p => p.Stand).ToList());

            byte[] plan;
            using (var stream = new MemoryStream())
            {
                using (var w = new BinaryWriter(stream)) a.Plan.Write(w);
                plan = stream.ToArray();
            }

            AirportPlan back;
            using (var r = new BinaryReader(new MemoryStream(plan))) back = AirportPlan.Read(r);
            CollectionAssert.AreEqual(left, back.Stands().ConvertAll(p => p.Id));
            AirportPart added = back.Add(back.Stands()[0].Clone());
            Assert.That(added.Id, Is.GreaterThan(ids.Max()), "ids are never reused");
        }

        /// <summary>Before the flights' save version 3 a plane's stand was its place in the list; reading one makes that the old airport's stand id (place plus one).</summary>
        [Test]
        public void AnOlderFlightsSaveReadsItsStandPlacesAsIds()
        {
            var f = new Airfield(7);
            f.Runways.Add(new Runway(-1500, 0, 1500, 0, 10));
            for (int k = 0; k < 3; k++) f.Stands.Add(new Stand(-100 + 100 * k, 10, 300, 0));
            Assert.AreEqual(1, f.StandId(0));
            Assert.AreEqual(2, f.StandIndex(3));
            var jet = new AircraftType { Key = 1, FullId = "test/jet" };
            var traffic = new AirTraffic { Seed = 1 };
            traffic.Step(0.5, new[] { f }, new[] { jet }, new FlightBounds(-2000, -2000, 2000, 2000));
            Assert.That(traffic.Aircraft, Is.Not.Empty);
            // Version 2 wrote the same bytes with the place in the list where version 3 writes the id.
            foreach (Aircraft p in traffic.Aircraft) p.Stand = f.StandIndex(p.Stand);
            var places = traffic.Aircraft.Select(p => p.Stand).ToList();
            var old = new AirTraffic();
            using (var r = new BinaryReader(new MemoryStream(TrafficBytes(traffic)))) old.Read(r, 2);
            CollectionAssert.AreEqual(places.ConvertAll(k => k + 1), old.Aircraft.Select(p => p.Stand).ToList());
        }

        // ---------------------------------------------------------------- the presets as data

        const string GoodPreset = "catalog = \"airport-presets\"\n[\"someone.strip\"]\nname = \"Strip\"\ntype_id = \"airport.regional\"\n" +
                                  "min_runway_m = 1800\nmax_runway_m = 2400\ndefault_runway_m = 1800\nletter = \"c\"\nwalk_out_stands = 2\nfire_category = 5\n";

        static (TransportContent content, List<string> errors) ReadPresets(string text)
        {
            var errors = new List<string>();
            TransportContent content = TransportContent.LoadBase(errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            content.AddFile("test.toml", text, errors);
            return (content, errors);
        }

        [Test]
        public void TheShippedPresetsAreACatalogueOfCoreTransport()
        {
            var errors = new List<string>();
            TransportContent content = TransportContent.LoadBase(errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(TransportContent.BaseErrors, Is.Empty);
            CollectionAssert.AreEqual(new[] { "ga-airfield", "regional", "low-cost", "international", "hub-starter", "pier-airport", "satellite-hub" }, content.AirportPresets.All.Where(p => p.Kind == AirportPresetKind.Airport).Select(p => p.Id).ToArray(), "smallest first");
            Assert.AreEqual("core.transport", content.PackageOf("international"));
            AirportPreset hub = content.AirportPresets.Find("hub-starter");
            Assert.AreEqual(AirportPresetKind.Airport, hub.Kind);
            Assert.AreEqual(CodeLetter.F, hub.Letter);
            Assert.AreEqual(ApproachKind.Precision, hub.Approach);
            Assert.AreEqual((8, 4, 8), (hub.ContactStands, hub.MarsStands, hub.RemoteStands));
            Assert.AreEqual(CodeLetter.E, hub.RemoteLetter);
            Assert.AreEqual(20_000, hub.FuelFarmM3);
            Assert.IsTrue(hub.Hydrant && hub.DeIcingPad && hub.Hangar);
            Assert.AreEqual(CodeLetter.B, content.AirportPresets.Find("ga-airfield").ContactLetter);
            foreach (AirportPreset p in content.AirportPresets.All.Where(x => x.Kind == AirportPresetKind.Airport))
            {
                Assert.NotNull(content.Airports.Find(p.TypeId), p.Id + " is shown as an airports type");
                long sum = AirportPresets.PriceCents(p, Runway(AirportPresets.ClampRunway(p, 0)), 1);
                Assert.That(sum, Is.GreaterThan(0), p.Id + " is priced as its parts");
            }
        }

        [Test]
        public void AModAddsAPresetAndItIsBuiltAndPricedAsItsParts()
        {
            (TransportContent content, List<string> errors) = ReadPresets(GoodPreset);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            AirportPreset strip = content.AirportPresets.Find("someone.strip");
            Assert.NotNull(strip);
            Assert.AreEqual(8, content.AirportPresets.All.Count(x => x.Kind == AirportPresetKind.Airport));
            AirportPlan plan = AirportPresets.Build(strip, Runway(1_800), 1);
            Assert.AreEqual(2, plan.Count(AirportPartKind.Stand));
            Assert.AreEqual(0, plan.Count(AirportPartKind.Tower), "a part left out is not built");
            long sum = 0;
            foreach (AirportPart part in plan.Parts) sum += AirportPartCatalog.PriceCents(part);
            Assert.AreEqual(sum, AirportPresets.PriceCents(strip, Runway(1_800), 1));
        }

        [Test]
        public void APresetWithAnUnknownPartIsRefused()
        {
            (TransportContent content, List<string> errors) = ReadPresets(GoodPreset + "monorail_stations = 2\n");
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(errors[0], Does.Contain("someone.strip").And.Contain("'monorail_stations' is not a key of AirportPreset"));
            Assert.IsNull(content.AirportPresets.Find("someone.strip"), "the broken preset is left out, not the file's others");
        }

        [Test]
        public void APresetOutsideTheCodesRulesIsRefused()
        {
            var cases = new (string extra, string why)[]
            {
                ("remote_stands = 2\nremote_letter = \"e\"\n", "'remote_letter' E is bigger than the runway's letter C"),
                ("mars_stands = 1\n", "MARS stands are code E"),
                ("rapid_exits = 1\nmin_runway_m = 900\ndefault_runway_m = 900\n", "rapid exits are for code 3 and 4 runways"),
                ("hydrant = true\n", "a hydrant needs a fuel farm"),
                ("fire_category = 11\n", "'fire_category' is 0 to 10"),
                ("kind = \"seaplane-base\"\n", "a base needs berths or a ramp"),
                ("default_runway_m = 3000\n", "runway lengths must be"),
                ("letter = \"x\"\n", "'letter' must be one of a, b, c, d, e, f"),
            };
            foreach ((string extra, string why) in cases)
            {
                // A later key of the same name replaces the earlier one only in a fresh table: write the case's keys into a copy without them.
                string text = GoodPreset;
                foreach (string line in extra.Split('\n'))
                {
                    int eq = line.IndexOf(" = ", StringComparison.Ordinal);
                    if (eq > 0) text = System.Text.RegularExpressions.Regex.Replace(text, "(?m)^" + line.Substring(0, eq) + " = .*\\n", "");
                }

                (TransportContent content, List<string> errors) = ReadPresets(text + extra);
                Assert.That(errors, Has.Count.EqualTo(1), extra);
                Assert.That(errors[0], Does.Contain(why), extra);
                Assert.IsNull(content.AirportPresets.Find("someone.strip"), extra);
            }

            // Letter E on a code 2 runway: Annex 14 gives it no taxiway separation.
            string wide = System.Text.RegularExpressions.Regex.Replace(GoodPreset, "(?m)^(min_runway_m|default_runway_m|letter) = .*\\n", "") +
                          "min_runway_m = 900\ndefault_runway_m = 1800\nletter = \"e\"\n";
            (TransportContent _, List<string> wideErrors) = ReadPresets(wide);
            Assert.That(wideErrors, Has.Count.EqualTo(1));
            Assert.That(wideErrors[0], Does.Contain("a code 2 runway does not take letter E"));
        }

        /// <summary>The base game's wide-body and freighter (#1425, code E) as the flights see them: no code C airport takes them, a hub's code E stands do.</summary>
        [Test]
        public void TheWideBodyAndTheFreighterNeedCodeEStands()
        {
            string folder = null;
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
                for (string d = Path.GetFullPath(start); d != null && folder == null; d = Path.GetDirectoryName(d))
                {
                    string c = Path.Combine(d, "Assets", "StreamingAssets", "Packages", "core.europe-vehicles");
                    if (Directory.Exists(c)) folder = c;
                }
            Assert.NotNull(folder, "core.europe-vehicles not found");
            var errors = new List<string>();
            List<AssetDefinition> assets;
            using (ModPackage package = ModPackage.Open(folder)) assets = AssetDefinition.ReadAll(package, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Airfield regional = Preset("regional").airport.ToAirfield();
            Airfield lowCost = Preset("low-cost").airport.ToAirfield();
            Airfield hub = Preset("hub-starter").airport.ToAirfield();
            foreach (string id in new[] { "wide-body-airliner", "air-freighter" })
            {
                AssetDefinition a = assets.Find(x => x.Id == id);
                Assert.NotNull(a, id);
                Assert.NotNull(a.Aircraft, id + " has its [vehicle_aircraft] table");
                var t = new AircraftType
                {
                    FullId = "core.europe-vehicles/" + id, Wingspan = a.WidthMetres, Length = a.DepthMetres,
                    Seats = a.Spec?.Seats > 0 ? a.Spec.Seats : a.Passengers, CargoTonnes = a.CargoTonnes, Spec = a.Aircraft,
                };
                Assert.AreEqual(CodeLetter.E, t.Design.Letter, id);
                Assert.IsFalse(regional.Admits(t), id + " at a regional (code C) airport");
                Assert.IsFalse(lowCost.Admits(t), id + " at a low-cost (code C) airport");
                Assert.IsTrue(hub.Admits(t), id + " at a hub's code E stands");
            }
        }
    }
}
