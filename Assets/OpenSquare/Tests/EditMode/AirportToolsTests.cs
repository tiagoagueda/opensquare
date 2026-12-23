using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The airport tools' logic: buildings snapped to the grid of bays with their
    /// checks (issue #1428), navigation aids at their runway end with their zones
    /// (#1448), the designators and pair classes drawn on the runways and the
    /// airspace map mode (#1447), the fuel panel (#1441).
    /// </summary>
    public class AirportToolsTests
    {
        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static Airport Preset(string id, float heading = 90f)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.NotNull(p, id);
            var rw = new AirportRunway(500f, -300f, heading, AirportPresets.ClampRunway(p, 0), 45f, 20f, 20f);
            return new Airport { Number = 1, TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1) };
        }

        /// <summary>An airport of runways alone, each by its ends.</summary>
        static Airport Runways(params (float ax, float az, float bx, float bz)[] ends)
        {
            var plan = new AirportPlan();
            foreach ((float ax, float az, float bx, float bz) in ends)
            {
                var r = new AirportPart { Kind = AirportPartKind.Runway, WidthM = 45f };
                r.Points.Add((ax, az));
                r.Points.Add((bx, bz));
                plan.Add(r);
            }

            AirportRunway rw = AtcParts.FrameOf(plan.Parts[0], 20f);
            return new Airport { Number = 1, TypeId = AirportPresets.Find("regional").TypeId, Runway = rw, Side = 1, Plan = plan };
        }

        static List<(float x, float z)> At(AirportRunway rw, params (float along, float right)[] points)
        {
            var list = new List<(float x, float z)>();
            foreach ((float along, float right) in points)
            {
                rw.ToWorld(along, right, out float x, out float z);
                list.Add((x, z));
            }

            return list;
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

            Assert.Fail("Package folder not found: " + id);
            return null;
        }

        static double OffGrid(double v)
        {
            double m = v / AirportPlacing.BayM;
            return Math.Abs(m - Math.Round(m)) * AirportPlacing.BayM;
        }

        // ---------------------------------------------------------------- buildings on bays (#1428)

        [Test]
        public void EveryBuildingLandsOnTheGridWhateverTheRunwaysHeading()
        {
            foreach (float heading in new[] { 0f, 37f, 90f, 213f })
            {
                Airport a = Preset("regional", heading);
                foreach (AirportBuilding b in AirportPlacing.Buildings)
                {
                    int grade = b.Grades.Length > 0 ? b.Grades[b.First] : 0;
                    AirportPart part = AirportPlacing.PartOf(b, grade, CodeLetter.C);
                    AirportPart p = AirportPlacing.Place(a.Layout, part, At(a.Runway, (123.4f, 456.7f), (123.4f, 400f)));
                    (float wide, float deep) = AirportPlacing.PlotOf(p);
                    Assert.That(OffGrid(wide), Is.LessThan(0.01), b.Id);
                    Assert.That(OffGrid(deep), Is.LessThan(0.01), b.Id);
                    a.Runway.ToLocal(p.At.x, p.At.z, out float along, out float right);
                    // Square to the runway: its width lies along the runway.
                    Assert.That(OffGrid(along - wide * 0.5), Is.LessThan(0.05), b.Id + " along at " + heading);
                    Assert.That(OffGrid(right - deep * 0.5), Is.LessThan(0.05), b.Id + " across at " + heading);
                    Assert.That(Math.Abs(along - 123.4f), Is.LessThanOrEqualTo(AirportPlacing.BayM), b.Id);
                    (float w, float d) = AirportPartCatalog.Size(p);
                    Assert.That(w, Is.LessThanOrEqualTo(wide + 0.1f), b.Id);
                    Assert.That(d, Is.LessThanOrEqualTo(deep + 0.1f), b.Id);
                    Assert.Null(AirportPartLimits.Problem(p), b.Id);
                }
            }
        }

        [Test]
        public void WithNoDirectionABuildingFacesTheRunwayAndATurnedOneSnapsToAStep()
        {
            Airport a = Preset("regional");
            AirportPart tower = AirportPlacing.PartOf(AirportPlacing.Building("tower"), 45, CodeLetter.C);
            foreach (float side in new[] { -400f, 400f })
            {
                AirportPart p = AirportPlacing.Place(a.Layout, tower, At(a.Runway, (0f, side)));
                double h = p.HeadingDeg * Math.PI / 180;
                a.Runway.ToLocal(p.At.x + (float)Math.Sin(h) * 50f, p.At.z + (float)Math.Cos(h) * 50f, out float _, out float nearer);
                Assert.That(Math.Abs(nearer), Is.LessThan(Math.Abs(side) - 40f));
            }

            AirportPart turned = AirportPlacing.Place(a.Layout, tower, At(a.Runway, (0f, 400f), (100f, 337f)));
            float off = AirportRunway.NormaliseDegrees(turned.HeadingDeg - a.Runway.HeadingDeg);
            Assert.That(Math.Abs(off / 15f - Math.Round(off / 15f)), Is.LessThan(0.01), off.ToString());
        }

        [Test]
        public void ADrawnHangarIsWholeBaysWithItsFrontOnTheLineDrawn()
        {
            Airport a = Preset("regional");
            AirportPart hangar = AirportPlacing.PartOf(AirportPlacing.Building("hangar"), 0, CodeLetter.C);
            AirportPart p = AirportPlacing.Draw(a.Layout, hangar, At(a.Runway, (100f, 500f), (221f, 503f), (150f, 571f)));
            Assert.AreEqual(120f, p.SizeX, 0.01f);
            Assert.AreEqual(72f, p.SizeZ, 0.01f);
            a.Runway.ToLocal(p.At.x, p.At.z, out float along, out float right);
            Assert.That(along, Is.InRange(154f, 166f));
            Assert.That(right, Is.InRange(530f, 542f));
            // Its front looks back at the runway.
            double h = p.HeadingDeg * Math.PI / 180;
            a.Runway.ToLocal(p.At.x + (float)Math.Sin(h) * 36f, p.At.z + (float)Math.Cos(h) * 36f, out float _, out float front);
            Assert.That(front, Is.EqualTo(500f).Within(AirportPlacing.BayM * 0.5f + 0.1f));

            // The same drawn backwards is the same building, and a tiny one the least.
            AirportPart back = AirportPlacing.Draw(a.Layout, hangar, At(a.Runway, (221f, 503f), (100f, 500f), (150f, 571f)));
            Assert.AreEqual(p.HeadingDeg, back.HeadingDeg, 0.01f);
            Assert.AreEqual(p.SizeX, back.SizeX, 0.01f);
            AirportPart least = AirportPlacing.Draw(a.Layout, hangar, At(a.Runway, (100f, 500f), (103f, 500f), (100f, 502f)));
            Assert.AreEqual(30f, least.SizeX, 0.01f);
            Assert.AreEqual(30f, least.SizeZ, 0.01f);
            Assert.That(AirportPartCatalog.PriceCents(least), Is.LessThan(AirportPartCatalog.PriceCents(p)));
        }

        [Test]
        public void AGradeChangesWhatIsBuiltAndItsPrice()
        {
            foreach (AirportBuilding b in AirportPlacing.Buildings)
            {
                if (b.Grades.Length < 2) continue;
                Assert.That(b.First, Is.InRange(0, b.Grades.Length - 1), b.Id);
                long low = AirportPartCatalog.PriceCents(AirportPlacing.PartOf(b, b.Grades[0], CodeLetter.C));
                long high = AirportPartCatalog.PriceCents(AirportPlacing.PartOf(b, b.Grades[b.Grades.Length - 1], CodeLetter.C));
                Assert.That(high, Is.GreaterThan(low), b.Id);
            }

            AirportPart farm = AirportPlacing.PartOf(AirportPlacing.Building("fuelfarm"), 9, CodeLetter.C);
            Assert.AreEqual(9, AirportFuel.TanksOf(farm));
            Assert.AreEqual(27_000, farm.Value);
            Assert.IsTrue(farm.Has(AirportPart.Bunded));
        }

        [Test]
        public void ThePlotIsDrawnWithItsBaysAndFront()
        {
            Airport a = Preset("regional");
            AirportPart p = AirportPlacing.Place(a.Layout, AirportPlacing.PartOf(AirportPlacing.Building("bowserbay"), 4, CodeLetter.C), At(a.Runway, (0f, 400f)));
            (float wide, float deep) = AirportPlacing.PlotOf(p);
            Assert.AreEqual(30f, wide);
            Assert.AreEqual(12f, deep);
            // Four sides, four bay lines across and one along, the narrower building itself, and the arrow's three.
            Assert.AreEqual(4 + 4 + 1 + 4 + 3, AirportPlacing.PlotLines(p).Count);
            Assert.AreEqual(30, AirportPlacing.PlotLines(p)[0].Length, 0.01);
        }

        [Test]
        public void TheChecksSayWhatThePartWouldBringAndNothingThatWasThereBefore()
        {
            Airport a = Preset("regional");
            // A tower on the runway is refused, with the command's own words.
            AirportPart onRunway = AirportPlacing.Place(a.Layout, AirportPlacing.PartOf(AirportPlacing.Building("tower"), 45, CodeLetter.C), At(a.Runway, (0f, 0f)));
            PlacingCheck refused = AirportPlacing.Check(a, onRunway);
            Assert.IsTrue(refused.Refusal.HasValue);
            Assert.AreEqual(FindingLevel.Refuse, refused.Refusal.Value.Level);

            // A fuel farm beside the terminal may be built, and warns.
            AirportPart hall = AirportTerminals.MainBuilding(a.Plan);
            AirportPart farm = AirportPlacing.PartOf(AirportPlacing.Building("fuelfarm"), 3, CodeLetter.C);
            farm.HeadingDeg = hall.HeadingDeg;
            farm.Points.Add(hall.At);
            Assert.That(AirportPlacing.Check(a, farm).Warnings.Count + (AirportPlacing.Check(a, farm).Refusal.HasValue ? 1 : 0), Is.GreaterThan(0));

            // A windsock far from everything says nothing at all, however much the airport has to say already.
            AirportPart sock = AirportPlacing.Place(a.Layout, AirportPlacing.PartOf(AirportPlacing.Building("windsock"), 1, CodeLetter.C), At(a.Runway, (0f, -500f)));
            PlacingCheck quiet = AirportPlacing.Check(a, sock);
            Assert.IsFalse(quiet.Refusal.HasValue);
            Assert.That(quiet.Warnings.Select(w => w.finding.English), Is.Empty);
        }

        [Test]
        public void TheCitysBuildingsCountForATowerAndAreToldOnce()
        {
            Airport a = Preset("international");
            AirportPart eye = AtcSiting.ViewPoint(a.Plan);
            a.Plan.Remove(eye.Id);
            a.Invalidate();
            var part = AirportPlacing.PartOf(AirportPlacing.Building("tower"), 27, CodeLetter.C);
            part.HeadingDeg = eye.HeadingDeg;
            part.Points.Add(eye.At);
            Assert.That(AirportPlacing.Check(a, part, new AtcObstacleList()).Warnings.Any(w => w.finding.Message.Contains("cannot see this stand")), Is.False);

            // A wall of tall buildings round it hides many stands: one line, with how many.
            var city = new AtcObstacleList();
            for (int i = 0; i < 72; i++)
            {
                double t = i * Math.PI / 36;
                city.All.Add(new AtcObstacle(eye.At.x + 60f * (float)Math.Sin(t), eye.At.z + 60f * (float)Math.Cos(t), 100f, 6f));
            }

            List<(AirportFinding finding, int times)> warned = AirportPlacing.Check(a, part, city).Warnings;
            (AirportFinding finding, int times) hidden = warned.Single(w => w.finding.Message.Contains("cannot see this stand"));
            Assert.That(hidden.times, Is.GreaterThan(1));
        }

        [Test]
        public void AClickBesideAnAirportIsForItAndAFarOneOnlyForWhatMayStandFarOff()
        {
            var book = new AirportBook();
            Airport a = book.Add(Preset("regional"));
            a.Runway.ToWorld(0f, -900f, out float x, out float z);
            Assert.AreSame(a, AirportPlacing.AirportFor(book, a.Runway.CentreX, a.Runway.CentreZ, 0f, out bool legacy));
            Assert.IsFalse(legacy);
            a.Runway.ToWorld(0f, -12_000f, out float fx, out float fz);
            Assert.IsNull(AirportPlacing.AirportFor(book, fx, fz, 0f, out legacy));
            Assert.AreSame(a, AirportPlacing.AirportFor(book, fx, fz, AtcPlacing.ReachM, out legacy));
            Assert.IsNull(AirportPlacing.AirportFor(null, x, z, 0f, out legacy));

            var old = new AirportBook();
            old.Add(new Airport { TypeId = a.TypeId, Runway = a.Runway, Side = 1 });
            Assert.IsNull(AirportPlacing.AirportFor(old, a.Runway.CentreX, a.Runway.CentreZ, AtcPlacing.ReachM, out legacy));
            Assert.IsTrue(legacy);
        }

        [Test]
        public void EveryPictureIsAModelOfThePack()
        {
            int pictures = 0;
            foreach (string id in AirportPlacing.Buildings.Select(b => b.Id).Concat(AtcPlacing.Aids.Select(d => d.Id))
                         .Concat(new[] { "runway", "taxiway", "stand", "hydrant", "hall", "satellite", "pier" }))
            {
                string asset = AirportPlacing.PictureOf("transport.airport." + id);
                if (asset == null)
                {
                    // The parts with no model keep their pictogram.
                    Assert.That(id, Is.EqualTo("deicing").Or.EqualTo("gbas").Or.EqualTo("rnav"));
                    continue;
                }

                pictures++;
                string[] parts = asset.Split('/');
                Assert.IsTrue(File.Exists(Path.Combine(PackageFolder(parts[0]), "assets", parts[1], "asset.toml")), asset);
            }

            Assert.That(pictures, Is.GreaterThan(20));
            Assert.IsNull(AirportPlacing.PictureOf("transport.airport.kerb"));
            Assert.IsNull(AirportPlacing.PictureOf("road.straight"));
            Assert.IsNull(AirportPlacing.PictureOf(null));
        }

        // ---------------------------------------------------------------- navigation aids (#1448)

        [Test]
        public void AnAidForARunwayEndGoesToTheNearestEndAndMakesItsApproach()
        {
            Airport a = Runways((-1500f, 0f, 1500f, 0f), (-1500f, 1200f, 1500f, 1200f));
            foreach (AirportPart r in a.Plan.Of(AirportPartKind.Runway))
            {
                r.SetApproach(0, ApproachKind.Precision);
                r.SetApproach(1, ApproachKind.Precision);
            }

            // What a precision approach needs besides: a tower and a weather station.
            a.Plan.Add(AirportPlacing.Place(a.Layout, AirportPlacing.PartOf(AirportPlacing.Building("tower"), 45, CodeLetter.C), new List<(float, float)> { (0f, 600f) }));
            a.Plan.Add(AtcPlacing.Place(a.Layout, AtcPlacing.Aid("metstation"), 0, new List<(float, float)> { (300f, 600f) }));
            a.Invalidate();

            AirportPart second = a.Plan.Parts[1];
            AirportPart ils = AtcPlacing.Place(a.Layout, AtcPlacing.Aid("ils"), 0, new List<(float, float)> { (1700f, 1300f) });
            Assert.AreEqual(second.Id, ils.Count);
            Assert.AreEqual(1, AtcParts.EndOf(ils));
            Assert.AreEqual(2, ils.Points.Count);
            // The localiser beyond the far end, on the centre line; the glide path on the click's side.
            Assert.AreEqual(-1800f, ils.Points[0].x, 1f);
            Assert.AreEqual(1200f, ils.Points[0].z, 1f);
            Assert.AreEqual(1350f, ils.Points[1].z, 1f);
            AirportPart other = AtcPlacing.Place(a.Layout, AtcPlacing.Aid("ils"), 0, new List<(float, float)> { (1700f, 1100f) });
            Assert.AreEqual(1050f, other.Points[1].z, 1f);

            Assert.IsFalse(AtcPlacing.HasAlready(a.Plan, ils));
            Assert.AreEqual(ApproachCategory.Visual, a.Atc.End(second.Id, 1).Category);
            Assert.That(AirportPlacing.Check(a, ils).Warnings.Where(w => w.finding.PartId > second.Id), Is.Empty);
            a.Plan.Add(ils);
            a.Invalidate();
            Assert.AreEqual(ApproachCategory.CatI, a.Atc.End(second.Id, 1).Category);
            Assert.AreNotEqual(ApproachCategory.CatI, a.Atc.End(second.Id, 0).Category);
            Assert.IsTrue(AtcPlacing.HasAlready(a.Plan, other));
        }

        [Test]
        public void AProcedureIsBoughtForOneEndAndBetterLightsReplaceNothing()
        {
            Airport a = Runways((-1500f, 0f, 1500f, 0f));
            AirportPart rnav = AtcPlacing.Place(a.Layout, AtcPlacing.Aid("rnav"), 0, new List<(float, float)> { (-2000f, 50f) });
            Assert.AreEqual(0, AtcParts.EndOf(rnav));
            // Built for landings by sight, the end would not use it: told, not refused.
            Assert.That(AirportPlacing.Check(a, rnav).Warnings.Any(w => w.finding.Message.Contains("would not be used")), Is.True);
            Assert.IsFalse(AirportPlacing.Check(a, rnav).Refusal.HasValue);
            a.Plan.Parts[0].SetApproach(0, ApproachKind.NonPrecision);
            Assert.That(AirportPlacing.Check(a, rnav).Warnings.Any(w => w.finding.Message.Contains("would not be used")), Is.False);
            Assert.IsFalse(AtcPlacing.HasAlready(a.Plan, rnav));
            a.Plan.Add(rnav);
            Assert.IsTrue(AtcPlacing.HasAlready(a.Plan, rnav));
            Assert.IsFalse(AtcPlacing.HasAlready(a.Plan, AtcPlacing.Place(a.Layout, AtcPlacing.Aid("rnav"), 0, new List<(float, float)> { (2000f, 50f) })));

            AirportPart Lights(int grade) => AtcPlacing.Place(a.Layout, AtcPlacing.Aid("lights"), grade, new List<(float, float)> { (-2000f, 50f) });
            a.Plan.Add(Lights(AtcParts.CatILights));
            Assert.IsTrue(AtcPlacing.HasAlready(a.Plan, Lights(AtcParts.SimpleLights)));
            Assert.IsFalse(AtcPlacing.HasAlready(a.Plan, Lights(AtcParts.CatIILights)));
        }

        [Test]
        public void EveryAidDrawsItsZone()
        {
            Airport a = Runways((-1500f, 0f, 1500f, 0f));
            AtcRules r = AerodromeRules.Current.Atc;
            foreach (AtcAid aid in AtcPlacing.Aids)
            {
                AirportPart p = AtcPlacing.Place(a.Layout, aid, aid.Grades.Length > 0 ? aid.Grades[0] : 0, new List<(float, float)> { (-1400f, 500f) });
                Assert.AreEqual(aid.Kind, p.Kind);
                Assert.Null(AirportPartLimits.Problem(p), aid.Id);
                List<PlacingLine> zone = AtcPlacing.Zones(a.Layout, p);
                Assert.That(zone.Count, Is.GreaterThan(3), aid.Id);
                double far = zone.Max(l => Math.Max(Math.Sqrt(Math.Pow(l.X0 - p.At.x, 2) + Math.Pow(l.Z0 - p.At.z, 2)), Math.Sqrt(Math.Pow(l.X1 - p.At.x, 2) + Math.Pow(l.Z1 - p.At.z, 2))));
                if (aid.Kind == AirportPartKind.Vor) Assert.AreEqual(r.VorProtectM, far, 1);
                if (aid.Kind == AirportPartKind.SurveillanceRadar) Assert.AreEqual(r.RadarTurbineM, far, 1);
                if (aid.Kind == AirportPartKind.RnavProcedure) Assert.AreEqual(FlightPlans.FinalApproachM, zone[0].Length, 1);
                if (aid.Kind == AirportPartKind.ApproachLights) Assert.AreEqual(420, zone[0].Length, 1);
                if (aid.Kind == AirportPartKind.Ils) Assert.AreEqual(r.LocaliserCriticalLengthM, zone[0].Length, 1);
            }
        }

        [Test]
        public void VisibilitySensorsAddUpToThree()
        {
            Airport a = Runways((-1500f, 0f, 1500f, 0f));
            AirportPart Sensors(int n, float x = -2000f) => AtcPlacing.Place(a.Layout, AtcPlacing.Aid("rvr"), n, new List<(float, float)> { (x, 50f) });
            a.Plan.Add(Sensors(1));
            Assert.IsFalse(AtcPlacing.HasAlready(a.Plan, Sensors(1)), "a second one counts: CAT II asks two");
            a.Plan.Add(Sensors(1));
            Assert.IsFalse(AtcPlacing.HasAlready(a.Plan, Sensors(1)), "and a third: CAT III asks three");
            a.Plan.Add(Sensors(1));
            Assert.IsTrue(AtcPlacing.HasAlready(a.Plan, Sensors(3)));
            Assert.IsFalse(AtcPlacing.HasAlready(a.Plan, Sensors(1, 2000f)), "the other end has none");
        }

        [Test]
        public void AnIlsDoesNotRaiseItsOwnRunwaysMinimaAndABuildingInItsCriticalAreaIsToldOf()
        {
            Airport a = Runways((-1500f, 0f, 1500f, 0f));
            AirportPart runway = a.Plan.Parts[0];
            runway.SetApproach(0, ApproachKind.Precision);
            a.Invalidate();
            AirportPart ils = AtcPlacing.Place(a.Layout, AtcPlacing.Aid("ils"), 0, new List<(float, float)> { (-1700f, 100f) });
            a.Plan.Add(ils);
            a.Invalidate();
            Assert.AreEqual(0, AtcSiting.Survey(a.WholeLayout, new AtcObstacleList()).RaiseOf(runway.Id, 0));
            a.Plan.Remove(a.Plan.Parts[1].Id);
            a.Invalidate();

            var city = new AtcObstacleList();
            bool Told() => AirportPlacing.Check(a, ils, city).Warnings.Any(w => w.finding.Message.Contains("critical area"));
            city.All.Add(new AtcObstacle(ils.At.x + 5_000f, ils.At.z, 20f, 10f));
            Assert.IsFalse(Told());
            city.All.Add(new AtcObstacle(ils.At.x - 100f, ils.At.z + 20f, 20f, 10f));
            Assert.IsTrue(Told());
        }

        // ---------------------------------------------------------------- runway marks and the airspace (#1447)

        [Test]
        public void ParallelRunwaysCarryTheirLettersAndTheirClass()
        {
            Airport a = Runways((-1500f, 0f, 1500f, 0f), (-1500f, 1100f, 1500f, 1100f));
            int left = a.Plan.Parts[1].Id;
            Assert.AreEqual("09L/27R", RunwayMarks.NameOf(a.Layout, left));
            RunwayPairMark pair = RunwayMarks.Pairs(a.Layout).Single();
            Assert.AreEqual(RunwayLink.Independent, pair.Pair.Link);
            Assert.AreEqual(PairStanding.Free, pair.Standing);
            Assert.AreEqual("09R/27L", pair.A);
            Assert.AreEqual(1100, pair.Line.Length, 1);

            // Strokes: 0, 9 and a letter at each of four ends, all on their runway.
            List<RunwayStroke> marks = RunwayMarks.Designators(a.Layout);
            Assert.That(marks.Count, Is.GreaterThan(30));
            foreach (RunwayStroke s in marks)
            {
                AirportRunway rw = a.Layout.Runways[s.Runway].Geometry;
                Assert.IsTrue(rw.Contains(s.Line.X0, s.Line.Z0) && rw.Contains(s.Line.X1, s.Line.Z1));
            }
        }

        [Test]
        public void ADesignatorReadsTheRightWayUpForALandingPilot()
        {
            Airport a = Runways((-1500f, 0f, 1500f, 0f), (-1500f, 1100f, 1500f, 1100f));
            // Runway 09R, landing east (+X) at (-1500, 0): the pilot's right is south (-Z). Its R's upright is on the pilot's left, nearer than the number.
            List<RunwayStroke> marks = RunwayMarks.Designators(a.Layout).Where(s => s.Runway == 0 && s.Line.X0 < 0f).ToList();
            RunwayStroke upright = marks[0];
            Assert.AreEqual(RunwayMarks.HeightM, upright.Line.Length, 0.01);
            Assert.That(upright.Line.Z0, Is.GreaterThan(0f));
            Assert.AreEqual(-1500f + RunwayMarks.FromThresholdM, upright.Line.X0, 0.01f);
            Assert.That(marks.Max(s => s.Line.X1), Is.EqualTo(-1500f + RunwayMarks.FromThresholdM + 2 * RunwayMarks.HeightM + 2 * RunwayMarks.GapM).Within(0.01f));
        }

        [Test]
        public void OnASlopeANumberLiesOnTheFlatPieceItIsPaintedOn()
        {
            Airport a = Runways((-1500f, 0f, 1500f, 0f));
            AirportRunway g = a.Runway;
            a.Runway = new AirportRunway(g.CentreX, g.CentreZ, g.HeadingDeg, g.LengthM, g.WidthM, 10f, 40f);   // 1 %
            a.Invalidate();
            var pieces = a.Layout.Pieces.Where(p => p.OnRunway).ToList();
            List<RunwayStroke> marks = RunwayMarks.Designators(a.Layout);
            Assert.IsNotEmpty(marks);
            foreach (RunwayStroke s in marks)
            {
                float x = (s.Line.X0 + s.Line.X1) * 0.5f;
                AirportPiece under = pieces.OrderBy(p => Math.Abs(p.X - x)).First();
                Assert.AreEqual(a.Layout.RunwayHeightAt(under), s.Elevation, 0.01f);
            }
        }

        [Test]
        public void EveryCharacterOfADesignatorHasStrokesInItsBox()
        {
            foreach (char c in "0123456789LCR")
            {
                Assert.That(RunwayMarks.Strokes(c).Count, Is.GreaterThan(1), c.ToString());
                foreach ((float u0, float v0, float u1, float v1) in RunwayMarks.Strokes(c)) Assert.That(new[] { u0, v0, u1, v1 }, Is.All.InRange(0f, 1f));
            }

            Assert.IsEmpty(RunwayMarks.Strokes('x'));
        }

        [Test]
        public void PairsThatCrossOrConvergeAreDrawnWhereTheyMeet()
        {
            RunwayPairMark cross = RunwayMarks.Pairs(Runways((-1500f, 0f, 1500f, 0f), (200f, -1500f, 200f, 1500f)).Layout).Single();
            Assert.AreEqual(RunwayLink.Crossing, cross.Pair.Link);
            Assert.AreEqual(PairStanding.Held, cross.Standing);
            Assert.AreEqual(200f, cross.Line.X0, 0.5f);
            Assert.AreEqual(0f, cross.Line.Z0, 0.5f);
            Assert.AreEqual(0, cross.Line.Length, 0.01);

            RunwayPairMark open = RunwayMarks.Pairs(Runways((-1500f, 0f, 1500f, 0f), (1600f, 300f, 3000f, 1900f)).Layout).Single();
            Assert.AreEqual(RunwayLink.Converging, open.Pair.Link);
            Assert.AreEqual(open.Pair.SeparationM, open.Line.Length, 1);

            Assert.AreEqual(PairStanding.Refused, RunwayMarks.StandingOf(RunwayLink.TooClose));
            Assert.IsEmpty(RunwayMarks.Pairs(Runways((-1500f, 0f, 1500f, 0f)).Layout));
        }

        [Test]
        public void TheAirspaceOverAPointIsToldOncePerKindRestrictedFirst()
        {
            Airport a = Runways((-1500f, 0f, 1500f, 0f));
            var restricted = new RestrictedAreaSet();
            restricted.Add(new RestrictedArea { Kind = RestrictedAreaKind.Danger, X = 4000f, Z = 0f, RadiusM = 800f, CeilingM = 1000f }, out _);
            restricted.Add(new RestrictedArea { Kind = RestrictedAreaKind.Prohibited, X = 4000f, Z = 0f, RadiusM = 500f, CeilingM = 1000f }, out _);
            List<AirspaceShape> shapes = AtcAirspace.Overlay(new[] { new AtcAirspace.Site(1, a.Runway) }, null, restricted);
            var path = new AirspaceShape { Kind = AirspaceShapeKind.TerminalArea, HalfWidthM = 1000f, FloorM = 200f, TopM = 3000f };
            path.Points.Add((0f, 0f));
            path.Points.Add((8000f, 0f));
            path.Points.Add((8000f, 8000f));
            shapes.Add(path);

            List<AirspaceShape> over = AirspaceLines.At(shapes, 4000f, 0f);
            Assert.That(over.Select(s => s.Kind), Is.EqualTo(new[] { AirspaceShapeKind.Restricted, AirspaceShapeKind.Restricted, AirspaceShapeKind.ControlZone, AirspaceShapeKind.TerminalArea }));
            Assert.AreEqual(RestrictedAreaKind.Prohibited, over[0].Restriction);
            Assert.IsEmpty(AirspaceLines.At(shapes, -60_000f, 0f));
            Assert.That(AirspaceLines.At(shapes, 8500f, 7000f).Select(s => s.Kind), Does.Contain(AirspaceShapeKind.TerminalArea));

            // A circle's edge closes; a path's has both sides and both ends.
            Assert.AreEqual(AtcAirspace.CircleCorners, AirspaceLines.EdgeOf(shapes[0]).Count);
            Assert.AreEqual(1 + 2 * 2 + 1, AirspaceLines.EdgeOf(path).Count);
            Assert.AreEqual(2000, AirspaceLines.EdgeOf(path)[0].Length, 0.1);
        }

        [Test]
        public void EveryRunwayHasItsFinalsInTheAirspaceAndAnAirportOneCircle()
        {
            Airport a = Runways((-1500f, 0f, 1500f, 0f), (200f, -1500f, 200f, 1500f)), b = Runways((-1500f, 40_000f, 1500f, 40_000f));
            b.Number = 2;
            List<AtcAirspace.Site> sites = AtcAirspace.SitesOf(new[] { a, b });
            Assert.That(sites.Select(s => s.Id), Is.EqualTo(new long[] { 1, 1, 2 }));
            List<AirspaceShape> shapes = AtcAirspace.Overlay(sites, null, null);
            Assert.AreEqual(2, shapes.Count(s => s.Points.Count == AtcAirspace.CircleCorners));
            Assert.AreEqual(6, shapes.Count(s => s.Points.Count == 4));
            // 12 km out on the crossing runway's final, outside the circle.
            Assert.That(AirspaceLines.At(shapes, 200f, -13_500f).Select(s => s.Kind), Is.EqualTo(new[] { AirspaceShapeKind.ControlZone }));
        }

        [Test]
        public void LongLinesAreDrawnInLongerPiecesSoTheirNumberIsBounded()
        {
            Assert.AreEqual(AirspaceLines.FinestStepM, AirspaceLines.StepFor(500, 4_000));
            Assert.AreEqual(0f, AirspaceLines.LiftFor(AirspaceLines.FinestStepM));
            Airport a = Runways((-1500f, 0f, 1500f, 0f));
            List<PlacingLine> zones = AtcPlacing.Zones(a.Layout, AtcPlacing.Place(a.Layout, AtcPlacing.Aid("radar"), 0, new List<(float, float)> { (0f, 500f) }));
            double total = zones.Sum(l => l.Length);
            float step = AirspaceLines.StepFor(total, 4_000);
            Assert.That(total / step, Is.LessThanOrEqualTo(4_001));
            Assert.That(step, Is.GreaterThan(AirspaceLines.FinestStepM));
        }

        // ---------------------------------------------------------------- the fuel panel (#1441)

        [Test]
        public void TheFuelPanelFillsItsTanksAndDaysAndWeighsDemandAgainstSupply()
        {
            Airport a = Preset("regional");
            foreach (AirportPart p in a.Plan.Parts.Where(p => p.Kind == AirportPartKind.FuelFarm || p.Kind == AirportPartKind.FuelRack || p.Kind == AirportPartKind.FuelPipeline).ToList()) a.Plan.Remove(p.Id);
            AirportFuelPanel none = AirportFuelPanel.Of(a.Plan, 10);
            Assert.IsFalse(none.HasFarm);
            Assert.IsEmpty(none.Tanks);
            Assert.IsEmpty(none.Days);

            var farm = new AirportPart { Kind = AirportPartKind.FuelFarm, Count = 4, Value = 12_000, Flags = AirportPart.Bunded };
            farm.Points.Add((0f, 900f));
            a.Plan.Add(farm);
            var rack = new AirportPart { Kind = AirportPartKind.FuelRack, Count = 1, Value = 4 };
            rack.Points.Add(farm.At);
            a.Plan.Add(rack);
            a.Plan.Fuel.StockL = AirportFuel.CapacityL(a.Plan, 10) * 5 / 8;
            a.Plan.Fuel.DemandAvgL = AirportFuel.CapacityL(a.Plan, 10) * 5 / 16;   // two days of cover
            AirportFuelPanel p2 = AirportFuelPanel.Of(a.Plan, 10);
            Assert.IsTrue(p2.HasFarm);
            Assert.AreEqual(625, p2.StockPermille);
            Assert.That(p2.Tanks, Is.EqualTo(new[] { 1000, 1000, 500, 0 }));
            Assert.AreEqual(2, p2.Status.CoverDays, 0.01);
            Assert.AreEqual(3, p2.Days.Length);
            Assert.That(p2.Days[0], Is.EqualTo(1000).Within(2));
            Assert.That(p2.Days[1], Is.EqualTo(1000).Within(20));
            Assert.That(p2.Days[2], Is.LessThan(20));
            Assert.AreEqual(1000, Math.Max(p2.DemandPermille, p2.RoadPermille));
            Assert.AreEqual(0, p2.PipelinePermille);
            Assert.AreEqual(p2.SupplyL >= p2.Status.DemandPerDayL, p2.KeepsUp);
            Assert.IsFalse(p2.RoadDown);

            AirportFuel.Disrupt(a.Plan, FuelReceiptMode.Road, 15);
            AirportFuelPanel cut = AirportFuelPanel.Of(a.Plan, 10);
            Assert.IsTrue(cut.RoadDown);
            Assert.AreEqual(0, cut.RoadPermille);
            Assert.IsFalse(cut.KeepsUp);

            // A farm of many tanks is drawn with ten, and before any demand every day is lit.
            farm.Count = 40;
            a.Plan.Fuel.DemandAvgL = 0;
            AirportFuelPanel big = AirportFuelPanel.Of(a.Plan, 10);
            Assert.AreEqual(AirportFuelPanel.MaxTanksDrawn, big.Tanks.Length);
            Assert.That(big.Days, Is.All.EqualTo(1000));
        }
    }
}
