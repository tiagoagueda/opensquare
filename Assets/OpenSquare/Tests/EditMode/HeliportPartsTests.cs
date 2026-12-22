using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Heliports and vertiports from parts (issue #1423, decisions AH1 to AH4, AP1; docs/AVIATION.md "Heliports and vertiports").</summary>
    public class HeliportPartsTests
    {
        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AirportPart Pad(AirportPlan plan, float d = 13f, float height = 0f, int flags = 0, float x = 0f, float z = 0f)
        {
            var p = new AirportPart { Kind = AirportPartKind.HeliPad, SizeX = d, SizeZ = height, Value = flags };
            p.Points.Add((x, z));
            return plan.Add(p);
        }

        static AirportPart Path(AirportPlan plan, AirportPart pad, float heading)
        {
            var p = new AirportPart { Kind = AirportPartKind.HeliApproach, Value = pad.Id, HeadingDeg = heading };
            p.Points.Add(pad.At);
            return plan.Add(p);
        }

        static AirportPart Fire(AirportPlan plan, int category, float x = 30f)
        {
            var p = new AirportPart { Kind = AirportPartKind.HeliFireCover, Value = category };
            p.Points.Add((x, 0f));
            return plan.Add(p);
        }

        static List<AirportFinding> Check(AirportPlan plan, IReadOnlyList<(float x, float z, float top, float radius)> obstacles = null) =>
            HeliportReview.Check(plan, null, null, obstacles);

        static bool Has(List<AirportFinding> found, FindingLevel level, string part) => found.Any(f => f.Level == level && f.English.Contains(part));

        static AirportPlan Plain(float d = 13f, float height = 0f, int flags = 0)
        {
            var plan = new AirportPlan();
            AirportPart pad = Pad(plan, d, height, flags);
            Path(plan, pad, 0f);
            Path(plan, pad, 180f);
            return plan;
        }

        static HelicopterServiceType Type(float d = 13f, bool class1 = true, int headway = 60) =>
            new HelicopterServiceType { Id = "t", DiameterM = d, Class1 = class1, HeadwayMinutes = headway, Seats = 6 };

        // ---------------------------------------------------------------- sizes

        [Test]
        public void ASizesFollowTheDesignHelicoptersLength()
        {
            HeliPadSize s = HeliportDesign.Size(13.0);
            Assert.AreEqual(19.5, s.Fato, 1e-9, "1.5 D");
            Assert.AreEqual(10.79, s.Tlof, 1e-9, "0.83 D");
            Assert.AreEqual(3.25, s.Safety, 1e-9, "a quarter D");
            Assert.AreEqual(26.0, s.Site, 1e-9);
            Assert.AreEqual(3.0, HeliportDesign.Size(10.0).Safety, 1e-9, "3 m at least");
        }

        [Test]
        public void AnOldPadIsThirteenMetres()
        {
            var old = new AirportPart { Kind = AirportPartKind.HeliPad };
            Assert.AreEqual(13.0, HeliportDesign.DOf(old), "AH1");
            Assert.AreEqual(26.0, HeliportDesign.Size(old).Site, 1e-9);
        }

        [Test]
        public void TheFireCategoryFollowsTheFuselage()
        {
            Assert.AreEqual(0, HeliportDesign.FireCategoryFor(9.0));
            Assert.AreEqual(1, HeliportDesign.FireCategoryFor(13.0));
            Assert.AreEqual(2, HeliportDesign.FireCategoryFor(16.0));
            Assert.AreEqual(3, HeliportDesign.FireCategoryFor(21.0));
        }

        // ---------------------------------------------------------------- paths and surfaces

        [Test]
        public void APadNeedsTwoPathsAWayApart()
        {
            var none = new AirportPlan();
            Pad(none);
            Assert.IsTrue(Has(Check(none), FindingLevel.Refuse, "approach path"));

            var one = new AirportPlan();
            Path(one, Pad(one), 90f);
            List<AirportFinding> found = Check(one);
            Assert.IsTrue(Has(found, FindingLevel.Warn, "should have 2 approach paths"));
            Assert.IsFalse(found.Any(f => f.Level == FindingLevel.Refuse && f.English.Contains("path")));

            var close = new AirportPlan();
            AirportPart pad = Pad(close);
            Path(close, pad, 0f);
            Path(close, pad, 100f);
            Assert.IsTrue(Has(Check(close), FindingLevel.Warn, "135"));

            var good = new AirportPlan();
            AirportPart g = Pad(good);
            Path(good, g, 10f);
            Path(good, g, 145f);
            Assert.IsFalse(Check(good).Any(f => f.English.Contains("path")), "135 degrees apart is enough");
        }

        [Test]
        public void TheApproachSurfaceRisesOneInEight()
        {
            AirportPlan plan = Plain();
            // Radius 5 m at 100 m along the path: the surface starts at the safety area (13 m) and has 82 m to rise: 10.25 m, and 0.25 m of clearance.
            var low = new[] { (0f, 100f, 10f, 5f) };
            var high = new[] { (0f, 100f, 11f, 5f) };
            Assert.IsFalse(Has(Check(plan, low), FindingLevel.Refuse, "stands on"));
            Assert.IsTrue(Has(Check(plan, high), FindingLevel.Refuse, "stands on"));
            // Off to the side of the 15 % widening it is clear however tall.
            Assert.IsFalse(Has(Check(plan, new[] { (200f, 100f, 80f, 5f) }), FindingLevel.Refuse, "stands on"));
            // And on the take-off area itself anything above the pad is in the way.
            Assert.IsTrue(Has(Check(plan, new[] { (5f, 5f, 2f, 1f) }), FindingLevel.Refuse, "stands on"));
        }

        [Test]
        public void AVertiportKeepsItsVerticalBoxClear()
        {
            // 15 m to the side of a pad of D 12: past a ground heliport's 12.5 m half site, inside the vertiport's 3 D wide box.
            var box = new[] { (15f, 0f, 10f, 1f) };
            Assert.IsFalse(Has(Check(Plain(12f), box), FindingLevel.Refuse, "stands on"));
            AirportPlan vertiport = Plain(12f, 0f, HeliportDesign.Flags(true, false, false, HeliHost.Ground));
            Assert.IsTrue(Has(Check(vertiport, box), FindingLevel.Refuse, "vertical box"));
            Assert.AreEqual(30.5, AerodromeRules.Current.Heliport.VerticalBoxM);
        }

        // ---------------------------------------------------------------- fire cover (AH4)

        [Test]
        public void ElevatedPadsNeedFireCoverAndGroundPadsOnlyWarn()
        {
            AirportPlan ground = Plain();
            Assert.IsTrue(Has(Check(ground), FindingLevel.Warn, "fire cover"));
            Assert.IsFalse(Has(Check(ground), FindingLevel.Refuse, "fire cover"));

            AirportPlan roof = Plain(13f, 30f);
            Assert.IsTrue(Has(Check(roof), FindingLevel.Refuse, "fire cover"));
            Fire(roof, 0);
            Assert.IsTrue(Has(Check(roof), FindingLevel.Refuse, "below category H1"), "H0 is too little for a 13 m helicopter");
            Fire(roof, 1);
            Assert.IsFalse(Check(roof).Any(f => f.English.Contains("fire cover")));

            // A region may soften it.
            AerodromeRules rules = AerodromeRules.Read(new[] { new KeyValuePair<string, string>("heliport.fire_elevated", "warn") }, null);
            AirportPlan other = Plain(13f, 30f);
            Assert.IsFalse(HeliportReview.Check(other, null, rules).Any(f => f.Level == FindingLevel.Refuse && f.English.Contains("fire cover")));
        }

        [Test]
        public void ARoofPadNeedsALiftOrStairCore()
        {
            AirportPlan bare = Plain(13f, 30f, HeliportDesign.Flags(false, false, false, HeliHost.Building));
            Fire(bare, 1);
            Assert.IsTrue(Has(Check(bare), FindingLevel.Refuse, "lift or a stair"));
            AirportPlan lift = Plain(13f, 30f, HeliportDesign.Flags(false, true, false, HeliHost.Building));
            Fire(lift, 1);
            Assert.IsFalse(Check(lift).Any(f => f.English.Contains("lift")));
        }

        [Test]
        public void ARoofPadIsAFaceOfItsHub()
        {
            Assert.IsNull(HeliportDesign.HubFace(Plain().First(AirportPartKind.HeliPad)));
            AirportPlan roof = Plain(13f, 18f, HeliportDesign.Flags(false, true, true, HeliHost.CarPark));
            HeliHubFace? face = HeliportDesign.HubFace(roof.First(AirportPartKind.HeliPad));
            Assert.IsTrue(face.HasValue);
            Assert.AreEqual(HeliHost.CarPark, face.Value.Host);
            Assert.AreEqual(18f, face.Value.HeightM);
            Assert.IsTrue(face.Value.Lift && face.Value.Stair && face.Value.HasCore);
        }

        // ---------------------------------------------------------------- vertiports

        [Test]
        public void AVertiportStandWantsACharger()
        {
            var plan = new AirportPlan();
            AirportPart pad = Pad(plan, 12f, 0f, HeliportDesign.Flags(true, false, false, HeliHost.Ground));
            Path(plan, pad, 0f);
            Path(plan, pad, 180f);
            Fire(plan, 1);
            Assert.IsTrue(Has(Check(plan), FindingLevel.Warn, "needs stands"));
            var stand = new AirportPart { Kind = AirportPartKind.HeliStand, SizeX = 12f };
            stand.Points.Add((0f, 40f));
            AirportPart placed = plan.Add(stand);
            Assert.IsTrue(Has(Check(plan), FindingLevel.Warn, "no charger"));
            var charger = new AirportPart { Kind = AirportPartKind.HeliCharger, Value = 350, Count = placed.Id };
            charger.Points.Add((0f, 100f));
            plan.Add(charger);
            Assert.IsFalse(Has(Check(plan), FindingLevel.Warn, "no charger"), "a charger names its stand");
            Assert.IsTrue(AirportPartCatalog.PriceCents(charger) > 0 && AirportPartCatalog.Mechanical(charger));
        }

        [Test]
        public void PadsAndStandsKeepTheirGroundApart()
        {
            var plan = new AirportPlan();
            AirportPart a = Pad(plan, 13f, 0f, 0, 0f, 0f);
            Path(plan, a, 0f);
            Path(plan, a, 180f);
            AirportPart b = Pad(plan, 13f, 0f, 0, 20f, 0f);
            Path(plan, b, 0f);
            Path(plan, b, 180f);
            Assert.IsTrue(Has(Check(plan), FindingLevel.Refuse, "overlap"));
            var stand = new AirportPart { Kind = AirportPartKind.HeliStand, SizeX = 13f };
            stand.Points.Add((3f, 3f));
            AirportPlan one = Plain();
            one.Add(stand);
            Assert.IsTrue(Has(Check(one), FindingLevel.Refuse, "stand is on"));
        }

        // ---------------------------------------------------------------- lines on a pad (AH2, AH3)

        [Test]
        public void ASixthMovementWarnsAndATwelfthRefuses()
        {
            var pad = new HeliPad { Id = 1, Passengers = true };
            HelicopterServiceType shuttle = Type(headway: 60); // 2 movements an hour
            Assert.AreEqual(2, HeliportDesign.LineMovementsPerHour(shuttle));
            Assert.AreEqual(0, HeliportReview.LineFindings(pad, shuttle, 2).Count);
            Assert.AreEqual(0, HeliportReview.LineFindings(pad, shuttle, 4).Count, "6 an hour is the preferred value");
            List<AirportFinding> warn = HeliportReview.LineFindings(pad, shuttle, 6);
            Assert.AreEqual(FindingLevel.Warn, warn.Single().Level);
            Assert.AreEqual(0, HeliportReview.LineFindings(pad, shuttle, 10).Count(f => f.Level == FindingLevel.Refuse), "12 an hour is the limit");
            Assert.AreEqual(FindingLevel.Refuse, HeliportReview.LineFindings(pad, shuttle, 11).Single(f => f.Level == FindingLevel.Refuse).Level);
        }

        [Test]
        public void ACapLowersTheLimit()
        {
            var capped = new HeliPad { Id = 1, Passengers = true, CapPerHour = 4 };
            HelicopterServiceType shuttle = Type(headway: 60);
            Assert.AreEqual(0, HeliportReview.LineFindings(capped, shuttle, 2).Count);
            Assert.IsTrue(HeliportReview.LineFindings(capped, shuttle, 4).Any(f => f.Level == FindingLevel.Refuse), "6 against a cap of 4");
            Assert.AreEqual(4, HeliportDesign.LimitFor(4));
            Assert.AreEqual(12, HeliportDesign.LimitFor(0));

            AerodromeRules region = AerodromeRules.Read(new[] { new KeyValuePair<string, string>("heliport.movement_cap", "8") }, null);
            Assert.AreEqual(8, HeliportDesign.LimitFor(0, region.Heliport));
            Assert.AreEqual(6, HeliportDesign.LimitFor(6, region.Heliport), "the player's cap, if lower");
            Assert.AreEqual(4, HeliportDesign.PreferredFor(4), "the preferred value never passes the limit");
        }

        [Test]
        public void TheClassOneRuleIsARegionRule()
        {
            var roof = new HeliPad { Id = 1, Passengers = true, HeightM = 30f };
            var town = new HeliPad { Id = 2, Passengers = true, Congested = true };
            var field = new HeliPad { Id = 3, Passengers = true };
            HelicopterServiceType single = Type(class1: false);
            Assert.AreEqual(FindingLevel.Refuse, HeliportReview.LineFindings(roof, single, 0).Single().Level, "the EU's default");
            Assert.AreEqual(FindingLevel.Refuse, HeliportReview.LineFindings(town, single, 0).Single().Level);
            Assert.AreEqual(0, HeliportReview.LineFindings(field, single, 0).Count, "open ground takes any");
            Assert.AreEqual(0, HeliportReview.LineFindings(roof, Type(class1: true), 0).Count);

            var fields = new[] { new KeyValuePair<string, string>("heliport.class1", "refuse") };
            var regions = new[] { new AerodromeRegion("us", new[] { "US" }).Set("heliport.class1", "warn") };
            AerodromeRules rules = AerodromeRules.Read(fields, regions);
            AerodromeRules.Set(rules, "US");
            Assert.AreEqual(FindingLevel.Warn, HeliportReview.LineFindings(roof, single, 0).Single().Level, "the US only warns");
            AerodromeRules.Set(rules, "FR");
            Assert.AreEqual(FindingLevel.Refuse, HeliportReview.LineFindings(roof, single, 0).Single().Level);
        }

        [Test]
        public void ThePadMustTakeTheCraftsLength()
        {
            var old = new HeliPad { Id = 1, Passengers = true };
            Assert.AreEqual(0, HeliportReview.LineFindings(old, Type(13f), 0).Count, "the old pads take the 13 m craft the base game flies");
            Assert.AreEqual(FindingLevel.Refuse, HeliportReview.LineFindings(old, Type(16f), 0).Single().Level);
            var big = new HeliPad { Id = 2, Passengers = true, DesignDM = 16f };
            Assert.AreEqual(0, HeliportReview.LineFindings(big, Type(16f), 0).Count);
            Assert.AreEqual(0, HeliportReview.LineFindings(old, Type(0f), 0).Count, "a craft that gives no length goes anywhere");
        }

        [Test]
        public void TheLineSetAsksThePadsRules()
        {
            var a = new HeliPad { Id = 1, X = 0, Z = 0, Passengers = true };
            var b = new HeliPad { Id = 2, X = 10_000, Z = 0, Passengers = true };
            var c = new HeliPad { Id = 3, X = 0, Z = 10_000, Passengers = true };
            HelicopterServiceType t = Type(headway: 30); // 4 movements an hour
            HelicopterServiceType u = Type(headway: 120); // 2
            Func<string, HelicopterServiceType> typeOf = id => id == "t" ? t : u;
            var lines = new HeliLineSet();
            Assert.Greater(lines.Add("t", a, b, t, out string reason, null, typeOf), 0, reason);
            Assert.AreEqual(4, lines.MovementsPerHourAt(1, typeOf));
            Assert.Greater(lines.Add("u", a, c, u, out reason, null, typeOf), 0, reason); // 2 more: 6
            Assert.AreEqual(6, lines.MovementsPerHourAt(1, typeOf));
            // Without the types the lines count nothing: the old callers keep working.
            var plain = new HeliLineSet();
            Assert.Greater(plain.Add("t", a, b, t, out reason), 0, reason);
            Assert.Greater(plain.Add("u", a, c, t, out reason), 0, reason);

            var small = new HeliPad { Id = 5, X = 0, Z = 5_000, Passengers = true };
            Assert.AreEqual(0, new HeliLineSet().Add("t", small, b, Type(20f), out reason, null, typeOf));
            StringAssert.Contains("too small", reason);

            var roof = new HeliPad { Id = 6, X = 0, Z = 5_000, Passengers = true, HeightM = 40f };
            Assert.AreEqual(0, new HeliLineSet().Add("t", roof, b, Type(class1: false), out reason, null, typeOf));
            StringAssert.Contains("single-engine", reason);
        }

        // ---------------------------------------------------------------- rules

        [Test]
        public void TheHeliportRulesReadLikeTheAirportRules()
        {
            AerodromeRules rules = AerodromeRules.Read(new[] { new KeyValuePair<string, string>("heliport.default_d_m", "15") }, null);
            Assert.AreEqual(15, rules.Heliport.DefaultDM);
            Assert.AreEqual(13, AerodromeRules.Default.Heliport.DefaultDM, "the defaults do not move");
            Assert.AreEqual(RuleLevel.Refuse, rules.Heliport.Class1);
            Assert.Throws<FormatException>(() => AerodromeRules.Default.Clone().Apply("heliport.no_such", "1"));
            Assert.Throws<FormatException>(() => AerodromeRules.Default.Clone().Apply("heliport.fato_factor", "9"));
            Assert.Throws<FormatException>(() => AerodromeRules.Default.Clone().Apply("heliport.class1", "maybe"));
            foreach (string key in HeliportRules.Keys) Assert.That(key, Does.Match("^[a-z0-9_]+$"));
            AerodromeRules clone = rules.Clone();
            clone.Heliport.DefaultDM = 20;
            Assert.AreEqual(15, rules.Heliport.DefaultDM, "a copy does not share the heliport table");
        }

        // ---------------------------------------------------------------- presets (AP1)

        [Test]
        public void TheHeliportPresetsAreInTheCatalogue()
        {
            string[] ids = { "heliport-ground", "heliport-roof", "heliport-twin", "vertiport", "vertiport-roof" };
            Assert.AreEqual(ids.OrderBy(i => i), AirportPresets.Heliports.Select(p => p.Id).OrderBy(i => i));
            foreach (AirportPreset p in AirportPresets.All) Assert.AreEqual(AirportPresetKind.Airport, p.Kind, "the airport tool offers airports only: " + p.Id);
            foreach (string id in ids) Assert.IsNotNull(AirportPresets.Find(id), id);
        }

        [Test]
        public void EveryHeliportPresetBuildsAPlanWithoutRefusals()
        {
            foreach (AirportPreset p in AirportPresets.Heliports)
            {
                var problems = new List<string>();
                AirportPresets.Check(p, problems);
                Assert.IsEmpty(problems, p.Id);
                foreach (float heading in new[] { 0f, 37f, 270f })
                {
                    AirportPlan plan = HeliportPresets.Build(p, 100f, -50f, heading);
                    Assert.AreEqual(p.Pads, plan.Count(AirportPartKind.HeliPad), p.Id);
                    Assert.AreEqual(p.Pads * p.Paths, plan.Count(AirportPartKind.HeliApproach), p.Id);
                    Assert.AreEqual(p.HeliStands, plan.Count(AirportPartKind.HeliStand), p.Id);
                    Assert.AreEqual(p.ChargerKw > 0 ? p.HeliStands : 0, plan.Count(AirportPartKind.HeliCharger), p.Id);
                    List<AirportFinding> found = Check(plan);
                    Assert.IsEmpty(found.Where(f => f.Level == FindingLevel.Refuse).Select(f => f.English), p.Id + " at " + heading);
                    Assert.IsEmpty(found.Select(f => f.English), p.Id + " has no warnings either");
                    Assert.IsTrue(plan.CostCents > 0 && plan.CostCents == HeliportPresets.PriceCents(p), p.Id);
                    Assert.AreEqual(plan.Parts.Count, plan.Parts.Select(x => x.Id).Distinct().Count());
                }
            }
        }

        [Test]
        public void ThePresetsDifferInWhatTheyAreMadeOf()
        {
            AirportPlan roof = HeliportPresets.Build(AirportPresets.Find("heliport-roof"), 0f, 0f, 0f);
            AirportPart pad = roof.First(AirportPartKind.HeliPad);
            Assert.IsTrue(HeliportDesign.IsElevated(pad));
            HeliHubFace? face = HeliportDesign.HubFace(pad);
            Assert.IsTrue(face.HasValue && face.Value.Host == HeliHost.Building && face.Value.HasCore);
            Assert.AreEqual(1, roof.First(AirportPartKind.HeliFireCover).Value, "H1 for a 13 m craft");

            AirportPlan roofVertiport = HeliportPresets.Build(AirportPresets.Find("vertiport-roof"), 0f, 0f, 0f);
            Assert.IsTrue(HeliportDesign.IsVertiport(roofVertiport.First(AirportPartKind.HeliPad)));
            Assert.AreEqual(HeliHost.CarPark, HeliportDesign.HostOf(roofVertiport.First(AirportPartKind.HeliPad)));

            AirportPlan ground = HeliportPresets.Build(AirportPresets.Find("heliport-ground"), 0f, 0f, 0f);
            Assert.Less(ground.CostCents, roof.CostCents, "a roof costs more than the ground");
            AirportPlan twin = HeliportPresets.Build(AirportPresets.Find("heliport-twin"), 0f, 0f, 0f);
            Assert.AreEqual(3, twin.Count(AirportPartKind.HeliApproach) / 2, "three paths a pad");
            Assert.Throws<ArgumentException>(() => HeliportPresets.Build(AirportPresets.Find("regional"), 0f, 0f, 0f));
        }

        [Test]
        public void ABadHeliportPresetIsReported()
        {
            var p = new AirportPreset { Id = "x", Name = "x", Kind = AirportPresetKind.Heliport, PadDM = 13f, Pads = 1, Paths = 1, PadHeightM = 10f, Vertiport = true };
            var problems = new List<string>();
            AirportPresets.Check(p, problems);
            Assert.IsTrue(problems.Any(s => s.Contains("two approach paths")));
            Assert.IsTrue(problems.Any(s => s.Contains("host")));
            Assert.IsTrue(problems.Any(s => s.Contains("lift")));
            Assert.IsTrue(problems.Any(s => s.Contains("vertiport needs")));
        }

        // ---------------------------------------------------------------- saves

        [Test]
        public void AHeliportPlanSavesAndLoads()
        {
            AirportPlan plan = HeliportPresets.Build(AirportPresets.Find("vertiport-roof"), 12f, 34f, 56f, 1_000);
            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) plan.Write(w);
            bytes.Position = 0;
            AirportPlan back = AirportPlan.Read(new BinaryReader(bytes));
            Assert.AreEqual(plan.Parts.Count, back.Parts.Count);
            for (int i = 0; i < plan.Parts.Count; i++)
            {
                Assert.AreEqual(plan.Parts[i].Kind, back.Parts[i].Kind);
                Assert.AreEqual(plan.Parts[i].Value, back.Parts[i].Value);
                Assert.AreEqual(plan.Parts[i].SizeZ, back.Parts[i].SizeZ);
                Assert.AreEqual(plan.Parts[i].OpensDay, back.Parts[i].OpensDay);
                Assert.AreEqual(plan.Parts[i].CostCents, back.Parts[i].CostCents);
            }

            Assert.AreEqual(200, (int)AirportPartKind.HeliPad, "the kinds are part of the save format");
            Assert.AreEqual(204, (int)AirportPartKind.HeliCharger);
        }

        [Test]
        public void TheBookSavesLoadsAndNumbersItsPads()
        {
            var book = new HeliportBook();
            AirportPreset preset = AirportPresets.Find("heliport-twin");
            Heliport h = book.Add(new Heliport { PresetId = preset.Id, Plan = HeliportPresets.Build(preset, 500f, 600f, 0f), CostCents = 77 });
            Heliport g = book.Add(new Heliport { PresetId = "vertiport", Plan = HeliportPresets.Build(AirportPresets.Find("vertiport"), -200f, 0f, 90f, 1_000), OpensDay = 1_090 });
            Assert.AreEqual(1, h.Number);
            Assert.AreEqual(2, g.Number);

            List<HeliPad> pads = book.Pads(1_000);
            Assert.AreEqual(2, pads.Count, "the vertiport's pad opens on day 1 060: only the twin's two are open on day 1 000");
            Assert.AreEqual(3, book.Pads().Count, "every pad when no day is given");
            foreach (HeliPad p in pads)
            {
                Assert.IsTrue(HeliportBook.TryParsePadId(p.Id, out int number, out int part));
                Assert.AreEqual(1, number);
                Assert.IsTrue(h.Plan.Find(part) != null);
                Assert.AreEqual(16f, p.DesignDM);
            }

            Assert.IsFalse(HeliportBook.TryParsePadId(42, out _, out _), "a placed asset's id is no heliport's");
            Assert.IsFalse(HeliportBook.TryParsePadId(-5, out _, out _), "nor an airport's");

            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) book.Write(w);
            bytes.Position = 0;
            var back = new HeliportBook();
            back.Read(new BinaryReader(bytes));
            Assert.AreEqual(2, back.Count);
            Assert.AreEqual(3, back.NextNumber);
            Assert.AreEqual("vertiport", back.Find(2).PresetId);
            Assert.AreEqual(77, back.Find(1).CostCents);
            Assert.AreEqual(1_090, back.Find(2).OpensDay);
            Assert.AreEqual(book.Pads().Select(p => p.Id), back.Pads().Select(p => p.Id));
            Assert.AreEqual(500f, back.Find(1).At.x);
            Assert.Throws<InvalidDataException>(() => back.Read(new BinaryReader(new MemoryStream(new byte[8])), 9));

            Assert.IsTrue(book.Remove(1));
            Assert.AreEqual(1, book.Count);
            Assert.AreEqual(3, book.Add(new Heliport { Plan = new AirportPlan() }).Number, "numbers are never reused");
        }

        [Test]
        public void AnOldSaveOfLinesStillLoads()
        {
            // The line set's format did not change: a set written now reads back, lines and all.
            var a = new HeliPad { Id = 1, X = 0, Z = 0, Passengers = true };
            var b = new HeliPad { Id = 2, X = 10_000, Z = 0, Passengers = true };
            var lines = new HeliLineSet();
            Assert.Greater(lines.Add("t", a, b, Type(), out _), 0);
            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) lines.Write(w);
            bytes.Position = 0;
            var back = new HeliLineSet();
            back.Read(new BinaryReader(bytes));
            Assert.AreEqual(1, back.Count);
            Assert.AreEqual(5, HeliLineSet.SaveVersion, "no new format: the pads' rules read the pads, not the lines");
        }

        // ---------------------------------------------------------------- the part kinds in an airport

        [Test]
        public void AnAirportPlansPadsAreCheckedWithItsParts()
        {
            AirportRunway rw = new AirportRunway(0f, 0f, 90f, AirportPresets.ClampRunway(AirportPresets.Find("regional"), 1_800), 45f, 20f, 20f);
            AirportPlan plan = AirportPresets.Build(AirportPresets.Find("regional"), rw, 1);
            var a = new Airport { TypeId = "airport.regional", Runway = rw, Side = 1, Plan = plan };
            int before = AirportReview.Check(a.Layout).Count;
            AirportPart pad = Pad(plan, 13f, 20f);
            Path(plan, pad, 0f);
            a.Invalidate();
            List<AirportFinding> found = AirportReview.Check(a.Layout);
            Assert.Greater(found.Count, before, "a roof pad with one path and no fire cover has findings");
            Assert.IsTrue(found.Any(f => f.English.Contains("fire cover") && f.PartId == pad.Id));
            Assert.IsNotNull(HeliportBook.PadsOf(plan, id => id).Single());
        }
    }
}
