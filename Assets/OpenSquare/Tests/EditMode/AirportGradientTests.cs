using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The gradients of airports' parts on sloped ground and the ground levelled for them (issue #1429): preferred values
    /// warn, limits refuse, and what is levelled passes the same checks.
    /// </summary>
    public class AirportGradientTests
    {
        [SetUp]
        public void SetUp() => AerodromeRules.Set(null, null);

        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        /// <summary>Ground on a map's samples, straight between them, that can be levelled.</summary>
        sealed class Ground
        {
            public const float Cell = 8f;
            const int Side = 900;
            const float Corner = -Side * Cell / 2f;
            readonly float[] m_Heights = new float[Side * Side];

            public Ground(Func<float, float, float> shape)
            {
                for (int j = 0; j < Side; j++)
                {
                    for (int i = 0; i < Side; i++) m_Heights[j * Side + i] = shape(Corner + i * Cell, Corner + j * Cell);
                }
            }

            public float At(float x, float z)
            {
                float u = (x - Corner) / Cell, v = (z - Corner) / Cell;
                int i = Math.Max(0, Math.Min(Side - 2, (int)u)), j = Math.Max(0, Math.Min(Side - 2, (int)v));
                float s = u - i, t = v - j;
                float a = m_Heights[j * Side + i] * (1 - s) + m_Heights[j * Side + i + 1] * s;
                float b = m_Heights[(j + 1) * Side + i] * (1 - s) + m_Heights[(j + 1) * Side + i + 1] * s;
                return a * (1 - t) + b * t;
            }

            public GradingVolume Level(AirportGrading grading, bool apply = true)
            {
                var changes = new List<(int at, float y)>();
                GradingVolume v = grading.Run(Corner, Corner, Cell, Side, Side, (i, j) => m_Heights[j * Side + i], (i, j, y) => changes.Add((j * Side + i, y)));
                if (apply) foreach ((int at, float y) in changes) m_Heights[at] = y;
                return v;
            }
        }

        static List<float> Along(AirportRunway flat, Func<float, float, float> ground)
        {
            var list = new List<float>();
            int steps = (int)Math.Ceiling(flat.LengthM / Airports.SurveyStepM);
            for (int i = 0; i <= steps; i++)
            {
                flat.ToWorld(-flat.LengthM * 0.5f + flat.LengthM * i / steps, 0f, out float x, out float z);
                list.Add(ground(x, z));
            }

            return list;
        }

        /// <summary>A preset round the map's middle on a runway along X, its ends where the ground (or the levelled grade) puts them.</summary>
        static AirportLayout Preset(string id, Func<float, float, float> ground, bool level)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.That(p, Is.Not.Null, id);
            int length = AirportPresets.ClampRunway(p, 0);
            List<float> along = Along(new AirportRunway(0f, 0f, 90f, length, 45f, 0f, 0f), ground);
            (float a, float b) = level ? AirportGrading.RunwayEnds(length, along, true) : Airports.Grade(along);
            var runway = new AirportRunway(0f, 0f, 90f, length, 45f, a, b);
            return new AirportLayout(Airports.Type(p.TypeId), runway, AirportPresets.Build(p, runway, 1));
        }

        static List<AirportFinding> Of(List<AirportFinding> found, FindingLevel level) => found.Where(f => f.Level == level).ToList();

        static AirportPart Taxiway(CodeLetter letter, params (float x, float z)[] points)
        {
            var p = new AirportPart { Kind = AirportPartKind.Taxiway, Letter = letter };
            p.Points.AddRange(points);
            return p;
        }

        static AirportPart Stand(float x, float z, float heading = 30f)
        {
            var p = new AirportPart { Kind = AirportPartKind.Stand, Letter = CodeLetter.C, Stand = StandKind.Remote, HeadingDeg = heading };
            p.Points.Add((x, z));
            return p;
        }

        /// <summary>The findings about one part added to a regional airport on flat ground, on the ground given.</summary>
        static List<AirportFinding> Added(AirportPart part, Func<float, float, float> ground)
        {
            AirportLayout at = Preset("regional", (x, z) => 0f, false);
            AirportPlan plan = at.Plan.Clone();
            int id = plan.Add(part.Clone()).Id;
            return AirportGradients.Check(new AirportLayout(at.Type, at.Runway, plan), ground, null, id);
        }

        // ---------------------------------------------------------------- the rules

        [Test]
        public void TheRunwaysValuesFollowItsCodeNumber()
        {
            AerodromeRules r = AerodromeRules.Default;
            Assert.That(r.RunwayGradientPreferred(1), Is.EqualTo(2));
            Assert.That(r.RunwayGradientPreferred(3), Is.EqualTo(1));
            Assert.That(r.RunwayGradientPreferred(4), Is.EqualTo(0.8), "an even grade has its end quarters' gradient too");
            Assert.That(r.RunwayGradientLimit(2), Is.EqualTo(3));
            Assert.That(r.RunwayGradientLimit(3), Is.EqualTo(1.5));
            Assert.That(r.RunwayGradientLimit(4), Is.EqualTo(1.25));

            var own = new AerodromeRules();
            own.Apply("max_gradient_pct", "2");
            own.Apply("end_gradient_pct", "2");
            Assert.That(own.RunwayGradientLimit(4), Is.EqualTo(2), "a limit is never under the preferred value");
            foreach (string key in AerodromeRules.GradientKeys) own.Apply(key, "2.5");
            Assert.That(own.TaxiwayGradientLimit(CodeLetter.A), Is.EqualTo(2.5));
            Assert.Throws<FormatException>(() => own.Apply("gradient_limit_pct", "90"));
        }

        [Test]
        public void ARunwayWarnsOverThePreferredClimbAndIsRefusedOverTheLimit()
        {
            // 3 000 m, code 4: 0.8 % preferred, 1.25 % at most.
            string Refused(double pct) => AirportGradients.RunwayRefusal(3_000, new[] { 0f, (float)(pct * 15), (float)(pct * 30) });
            Assert.That(Refused(0.7), Is.Null);
            Assert.That(Refused(1.2), Is.Null, "over the preferred value, under the limit: built with a warning");
            Assert.That(Refused(1.3), Does.Contain("slopes too much"));
            Assert.That(AirportGradients.RunwayRefusal(1_100, new[] { 0f, 13.75f, 27.5f }), Is.Null, "code 2 takes 2.5 %");

            AirportLayout gentle = Preset("international", (x, z) => x * 0.007f, false), steep = Preset("international", (x, z) => x * 0.011f, false);
            Assert.That(AirportGradients.Check(gentle, (x, z) => 0f).Any(f => f.Message.Contains("runway climbs")), Is.False);
            AirportFinding warned = AirportGradients.Check(steep, (x, z) => 0f).Single(f => f.Message.Contains("runway climbs"));
            Assert.That(warned.Level, Is.EqualTo(FindingLevel.Warn));
            Assert.That(warned.English, Is.EqualTo("The runway climbs 1.1%: at most 0.8% is better."));
        }

        [Test]
        public void ATaxiwayIsCheckedAlongItsLineByItsLetter()
        {
            Func<float, float, float> Slope(float pct) => (x, z) => z * pct / 100f;
            AirportPart up = Taxiway(CodeLetter.C, (0f, 400f), (0f, 700f)), across = Taxiway(CodeLetter.C, (0f, 400f), (300f, 400f));
            Assert.That(Added(up, Slope(1.4f)), Is.Empty);
            Assert.That(Added(up, Slope(2f)).Single().Level, Is.EqualTo(FindingLevel.Warn));
            Assert.That(Added(up, Slope(3.5f)).Single().Level, Is.EqualTo(FindingLevel.Refuse));
            Assert.That(Added(across, Slope(3.5f)), Is.Empty, "along the hill it does not climb");
            Assert.That(Added(Taxiway(CodeLetter.B, (0f, 400f), (0f, 700f)), Slope(2.9f)), Is.Empty, "small aircraft climb 3 %");

            // A steep piece in the middle of a line that ends where it starts.
            Func<float, float, float> hill = (x, z) => Math.Max(0f, 10f - Math.Abs(z - 550f) * 0.1f);
            Assert.That(Added(up, hill).Single().Level, Is.EqualTo(FindingLevel.Refuse));
        }

        [Test]
        public void AStandIsRefusedOverOnePercentAndTheUsWantsItToDrain()
        {
            Assert.That(Added(Stand(0f, 600f), (x, z) => x * 0.006f + z * 0.006f), Is.Empty, "0.85 % the steepest way");
            Assert.That(Added(Stand(0f, 600f), (x, z) => x * 0.009f + z * 0.009f).Single().Level, Is.EqualTo(FindingLevel.Refuse), "1.27 %");
            Assert.That(Added(Stand(0f, 600f), (x, z) => 5f), Is.Empty);

            var us = new AerodromeRules { StandSlopeMinPct = 0.5 };
            AerodromeRules.Set(us, null);
            AirportFinding flat = Added(Stand(0f, 600f), (x, z) => 5f).Single();
            Assert.That(flat.Level, Is.EqualTo(FindingLevel.Warn));
            Assert.That(flat.English, Does.Contain("0.5%"));
        }

        [Test]
        public void OnlyTheGroundsRefusalsOfferLevelling()
        {
            Assert.That(AirportGradients.LevellingHelps(AirportGradients.RunwayRefusal(3_000, new[] { 0f, 100f })), Is.True);
            Assert.That(AirportGradients.LevellingHelps(AirportGradients.RunwayRefusal(3_000, new[] { 0f, 10f, 0f })), Is.True);
            Assert.That(AirportGradients.LevellingHelps(null), Is.False);
            Assert.That(AirportGradients.LevellingHelps("Buildings are in the way."), Is.False);
        }

        // ---------------------------------------------------------------- the ground levelled

        [Test]
        public void AnAirportOnAHillsideIsRefusedAndPassesOnLevelledGround([Values("ga-airfield", "regional", "international")] string id, [Values(false, true)] bool drains)
        {
            if (drains) AerodromeRules.Set(new AerodromeRules { StandSlopeMinPct = 0.5 }, null);
            // 1.6 % along the runway, 1.5 % across it, and waves of 3 m.
            var ground = new Ground((x, z) => 100f + x * 0.016f + z * 0.015f + 3f * (float)(Math.Sin(x / 90) * Math.Cos(z / 70)));
            List<AirportFinding> before = AirportGradients.Check(Preset(id, ground.At, false), ground.At);
            Assert.That(Of(before, FindingLevel.Refuse), Is.Not.Empty);

            AirportLayout layout = Preset(id, ground.At, true);
            AirportGrading grading = AirportGrading.ForAirport(layout, 2f + Ground.Cell);
            GradingVolume moved = ground.Level(grading);
            Assert.That(moved.Cut, Is.GreaterThan(0));
            Assert.That(moved.Fill, Is.GreaterThan(0));
            Assert.That(moved.DeepestM, Is.LessThan(AirportGrading.MaxDepthM));
            Assert.That(AirportGradients.Check(layout, ground.At).Select(f => f.ToString()), Is.Empty, "levelled, nothing is refused and nothing warns");

            // The ground is the runway's grade under it, and levelling it again moves nothing.
            foreach (float along in new[] { -0.45f, 0f, 0.45f })
            {
                layout.Runway.ToWorld(layout.Runway.LengthM * along, 0f, out float x, out float z);
                Assert.That(ground.At(x, z), Is.EqualTo(layout.Runway.HeightAt(layout.Runway.LengthM * along)).Within(0.05f));
            }

            Assert.That(ground.Level(grading, false).Total, Is.LessThan(moved.Total * 0.001));
        }

        [Test]
        public void APartIsLevelledWhereItLies()
        {
            AirportPart taxiway = Taxiway(CodeLetter.C, (0f, 400f), (0f, 700f), (200f, 900f)), stand = Stand(-300f, 600f);
            foreach (AirportPart part in new[] { taxiway, stand })
            {
                var ground = new Ground((x, z) => z * 0.04f + 2f * (float)Math.Sin(x / 60));
                float far = ground.At(900f, 600f);
                Assert.That(Added(part, ground.At).Single().Level, Is.EqualTo(FindingLevel.Refuse), part.Kind.ToString());
                GradingVolume moved = ground.Level(AirportGrading.ForPart(part, ground.At, 2f + Ground.Cell));
                Assert.That(moved.Total, Is.GreaterThan(0));
                Assert.That(Added(part, ground.At), Is.Empty, part.Kind + " levelled");
                Assert.That(ground.At(900f, 600f), Is.EqualTo(far), "ground out of reach is left alone");
            }

            Assert.That(AirportGrading.ForPart(new AirportPart { Kind = AirportPartKind.Tower }, (x, z) => 0f, 10f), Is.Null, "no gradient is checked for a tower");
        }

        [Test]
        public void ARunwayPartIsLevelledToItsBestEvenGrade()
        {
            var part = new AirportPart { Kind = AirportPartKind.Runway, Letter = CodeLetter.C };
            part.Points.Add((-900f, 0f));
            part.Points.Add((900f, 0f));
            var ground = new Ground((x, z) => x * 0.03f);
            List<float> along = Along(part.RunwayGeometry(0f).Value, ground.At);
            Assert.That(AirportGradients.RunwayRefusal(1_800, along), Is.Not.Null);
            (float a, float b) = AirportGrading.RunwayEnds(1_800, along, false);
            Assert.That((a + b) / 2, Is.EqualTo(0f).Within(0.01f), "about its middle: as much cut as fill");
            Assert.That((b - a) / 18.0, Is.EqualTo(0.72).Within(0.01), "nine tenths of the preferred 0.8 %");
            part.SetRunwayHeights(a, b);
            GradingVolume moved = ground.Level(AirportGrading.ForPart(part, ground.At, 10f));
            Assert.That(moved.Cut, Is.EqualTo(moved.Fill).Within(moved.Fill * 0.05));
            Assert.That(AirportGradients.RunwayRefusal(1_800, Along(part.RunwayGeometry(0f).Value, ground.At)), Is.Null);
        }

        [Test]
        public void GentleGroundIsLeftAsItIsAndSteepPiecesAreEased()
        {
            float[] gentle = AirportGrading.Eased(new[] { 0f, 0.1f, 0.25f, 0.2f }, 15, 1.35);
            Assert.That(gentle, Is.EqualTo(new[] { 0f, 0.1f, 0.25f, 0.2f }).Within(1e-5f));
            float[] step = AirportGrading.Eased(new[] { 0f, 0f, 0f, 3f, 3f, 3f }, 15, 1);
            for (int i = 1; i < step.Length; i++) Assert.That(Math.Abs(step[i] - step[i - 1]), Is.LessThanOrEqualTo(0.1501f));
            Assert.That(step.Average(), Is.EqualTo(1.5f).Within(0.01f), "as much cut as fill");
        }

        [Test]
        public void ATaxiwayUpAHillLeavesTheRunwayItStartsOnAsItIs()
        {
            // Level by the runway, then 10 % up to a plateau 8 m higher.
            Func<float, float, float> hill = (x, z) => Math.Max(0f, Math.Min(8f, (z - 60f) * 0.1f));
            var ground = new Ground(hill);
            AirportLayout airport = Preset("regional", (x, z) => 0f, false);
            AirportPart up = Taxiway(CodeLetter.C, (0f, 0f), (0f, 800f));
            Assert.That(Added(up, ground.At).Single().Level, Is.EqualTo(FindingLevel.Refuse));

            ground.Level(AirportGrading.ForPart(up, ground.At, 2f + Ground.Cell, airport));
            Assert.That(Added(up, ground.At), Is.Empty);
            foreach (float x in new[] { -200f, 0f, 200f })
            {
                foreach (float z in new[] { -20f, 0f, 20f }) Assert.That(ground.At(x, z), Is.EqualTo(0f), "no earth on the runway");
            }

            // Another taxiway on the plateau, 130 m from the runway: 8 m cannot be climbed between the two.
            AirportPlan plan = airport.Plan.Clone();
            plan.Add(Taxiway(CodeLetter.C, (-200f, 150f), (200f, 150f)));
            var both = new AirportLayout(airport.Type, airport.Runway, plan);
            AirportPart link = Taxiway(CodeLetter.C, (0f, 0f), (0f, 150f));
            Assert.That(AirportGrading.ForPart(link, hill, 10f, both), Is.Null);
            Assert.That(AirportGrading.ForPart(link, hill, 10f, airport), Is.Not.Null, "with nothing at its other end that is lowered");
        }

        [Test]
        public void LevellingBesideAPadLeavesThePadsGroundAsItIs()
        {
            AirportLayout airport = Preset("regional", (x, z) => 0f, false);
            Func<float, float, float> hill = (x, z) => x * 0.04f;
            float At(AirportPart heli)
            {
                AirportPlan plan = airport.Plan.Clone();
                if (heli != null) plan.Add(heli);
                var ground = new Ground(hill);
                ground.Level(AirportGrading.ForPart(Stand(0f, 1_600f), hill, 10f, new AirportLayout(airport.Type, airport.Runway, plan)));
                Assert.That(Math.Abs(ground.At(-24f, 1_600f) - hill(-24f, 1_600f)), Is.GreaterThan(0.2f), "the stand is levelled");
                return ground.At(32f, 1_600f);
            }

            Assert.That(Math.Abs(At(null) - hill(32f, 1_600f)), Is.GreaterThan(0.2f), "without a pad there the ground moves");
            foreach ((AirportPartKind kind, float d, float up) in new[] { (AirportPartKind.HeliPad, 13f, 0f), (AirportPartKind.HeliPad, 13f, 12f), (AirportPartKind.HeliStand, 13f, 0f), (AirportPartKind.HeliFireCover, 0f, 0f) })
            {
                var p = new AirportPart { Kind = kind, SizeX = d, SizeZ = up };
                p.Points.Add((28f + HeliportCatalog.Size(p).x * 0.5f, 1_600f));   // in the banks beside the stand
                Assert.That(At(p), Is.EqualTo(hill(32f, 1_600f)).Within(0.05f), $"{kind} {up}");
            }

            var path = new AirportPart { Kind = AirportPartKind.HeliApproach };
            path.Points.Add((26f, 1_600f));
            Assert.That(At(path), Is.EqualTo(At(null)), "a path takes no ground");
        }

        [Test]
        public void PinnedPointsKeepTheirHeightOrNothingFits()
        {
            var ground = new[] { 0f, 0f, 3f, 3f, 3f, 3f };
            float[] eased = AirportGrading.Eased(ground, 15, 2, new[] { true, false, false, false, false, false });
            Assert.That(eased[0], Is.EqualTo(0f));
            for (int i = 1; i < eased.Length; i++) Assert.That(Math.Abs(eased[i] - eased[i - 1]), Is.LessThanOrEqualTo(0.3001f));
            Assert.That(AirportGrading.Eased(ground, 15, 2, new[] { true, false, false, false, false, true }), Is.Null, "3 m in 75 m at 2 %");
        }

        [Test]
        public void ALevellingOfTooManySamplesIsNotRun()
        {
            AirportGrading grading = AirportGrading.ForPart(Stand(0f, 0f), (x, z) => x * 0.04f, 10f);
            GradingVolume v = grading.Run(-1_000f, -1_000f, 0.02f, 100_000, 100_000, (i, j) => throw new InvalidOperationException());
            Assert.That(v.TooLarge, Is.True);
            Assert.That(v.Total, Is.EqualTo(0));
        }

        [Test]
        public void TheBanksBesideABedAreNoSteeperThanARoads()
        {
            var ground = new Ground((x, z) => 12f);
            AirportPart stand = Stand(0f, 0f, 0f);
            AirportGrading grading = AirportGrading.ForPart(stand, (x, z) => 0f, 10f);
            ground.Level(grading);
            Assert.That(ground.At(0f, 0f), Is.EqualTo(0f).Within(0.01f));
            for (float x = 0f; x < 100f; x += 8f) Assert.That(Math.Abs(ground.At(x + 8f, 0f) - ground.At(x, 0f)), Is.LessThanOrEqualTo(8f / 1.5f + 0.01f));
            Assert.That(ground.At(100f, 0f), Is.EqualTo(12f), "the hill beyond the bank stands");
        }
    }
}
