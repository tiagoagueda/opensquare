using System;
using NUnit.Framework;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The natural land cover of invented maps (issue #956), Unity-free.</summary>
    public class LandCoverTests
    {
        static readonly CoverClimate Temperate = CoverClimate.Temperate;

        // A rolling lowland 0 to 60 m high, gentle slopes, no water near, fair soil.
        static LandCoverKind Lowland(float x, float z, WoodsAmount amount, in CoverClimate climate, uint seed = 7) =>
            LandCover.At(x, z, seed, amount, climate, 30f, 0.05f, 2000f, 0.6f, GeologyUnit.MarlBasin, false);

        static float Share(LandCoverKind kind, WoodsAmount amount, CoverClimate climate)
        {
            int hits = 0, n = 0;
            for (float z = 0f; z < 8000f; z += 40f)
            for (float x = 0f; x < 8000f; x += 40f)
            {
                n++;
                if (Lowland(x, z, amount, climate) == kind) hits++;
            }

            return hits / (float)n;
        }

        [Test]
        public void WoodsPlantedOnOpenLandAreWoodsInAnExportedMap()
        {
            const byte natural = 6, isProtected = 7;
            byte open = (byte)LandCoverKind.Open + 1, woods = (byte)LandCoverKind.Woods + 1, sand = (byte)LandCoverKind.Sand + 1;
            Assert.That(LandCover.CoverWithPlanted(open, natural, 0), Is.EqualTo(woods));
            Assert.That(LandCover.CoverWithPlanted(open, isProtected, 1), Is.EqualTo(woods));
            Assert.That(LandCover.CoverWithPlanted(open, natural, natural), Is.EqualTo(open), "a meadow that always was one");
            Assert.That(LandCover.CoverWithPlanted(open, 1, 0), Is.EqualTo(open));
            Assert.That(LandCover.CoverWithPlanted(sand, natural, 0), Is.EqualTo(sand));
            // As trees read it once the plan is the map's own.
            Assert.That(LandCover.TreePlan(natural, LandCover.CoverWithPlanted(open, natural, 0), natural), Is.EqualTo(natural));
        }

        [Test]
        public void TheSameSeedGivesTheSameCover()
        {
            for (float x = 0f; x < 3000f; x += 37f)
            {
                Assert.That(Lowland(x, 1234f, WoodsAmount.Some, Temperate), Is.EqualTo(Lowland(x, 1234f, WoodsAmount.Some, Temperate)));
            }

            int differ = 0;
            for (float x = 0f; x < 3000f; x += 37f)
            {
                if (Lowland(x, 1234f, WoodsAmount.Much, Temperate, 7) != Lowland(x, 1234f, WoodsAmount.Much, Temperate, 8)) differ++;
            }

            Assert.That(differ, Is.GreaterThan(0), "another seed, other woods");
        }

        [Test]
        public void BareMapsHaveNoCover()
        {
            for (float x = 0f; x < 4000f; x += 50f)
            {
                Assert.That(Lowland(x, 900f, WoodsAmount.Bare, Temperate), Is.EqualTo(LandCoverKind.Open));
                Assert.That(LandCover.At(x, 900f, 7, WoodsAmount.Bare, Temperate, 2500f, 1.5f, 10f, 0.1f, GeologyUnit.Granite, false), Is.EqualTo(LandCoverKind.Open));
            }

            Assert.That(LandCover.At(10f, 10f, 7, WoodsAmount.Much, Temperate, -2f, 0f, 0f, 0f, GeologyUnit.Alluvium, true), Is.EqualTo(LandCoverKind.Water));
        }

        [Test]
        public void MoreWoodsWhenAskedAndPatchesNotSquares()
        {
            float some = Share(LandCoverKind.Woods, WoodsAmount.Some, Temperate);
            float much = Share(LandCoverKind.Woods, WoodsAmount.Much, Temperate);
            Assert.That(some, Is.InRange(0.08f, 0.45f), "some woods");
            Assert.That(much, Is.GreaterThan(some + 0.1f), "much more woods");
            Assert.That(much, Is.LessThan(0.9f), $"never all of it (some {some}, much {much})");

            // A wood's edge does not run along a grid line: along a straight line the cover changes at many places, not at 64 m steps.
            int changes = 0, onStep = 0;
            LandCoverKind last = Lowland(0f, 3001f, WoodsAmount.Some, Temperate);
            for (float x = 4f; x < 8000f; x += 4f)
            {
                LandCoverKind k = Lowland(x, 3001f, WoodsAmount.Some, Temperate);
                if (k == last) continue;
                changes++;
                if (x % 64f < 4f) onStep++;
                last = k;
            }

            Assert.That(changes, Is.GreaterThan(4));
            Assert.That(onStep, Is.LessThan(changes), "edges fall anywhere");
        }

        [Test]
        public void TheClimateDecidesNotTheCode()
        {
            var desert = new CoverClimate(24f, 34f, 120f, 0f);
            Assert.That(Share(LandCoverKind.Woods, WoodsAmount.Much, desert), Is.EqualTo(0f), "no woods under 250 mm of rain");
            Assert.That(Share(LandCoverKind.Heath, WoodsAmount.Much, desert), Is.GreaterThan(0.1f), "desert scrub instead");

            var tropical = new CoverClimate(26f, 28f, 2000f, 0f);
            Assert.That(Share(LandCoverKind.Woods, WoodsAmount.Some, tropical), Is.GreaterThan(0.05f), "woods in the wet tropics too");

            // Above the tree line: heath, then bare rock; cold climates lower the line.
            Assert.That(LandCover.At(100f, 100f, 7, WoodsAmount.Much, Temperate, 1700f, 0.1f, 5000f, 0.5f, GeologyUnit.GlacialTill, false),
                Is.EqualTo(LandCoverKind.Heath).Or.EqualTo(LandCoverKind.Rock));
            Assert.That(LandCover.At(100f, 100f, 7, WoodsAmount.Much, Temperate, 2600f, 0.1f, 5000f, 0.5f, GeologyUnit.GlacialTill, false), Is.EqualTo(LandCoverKind.Rock));
            var arctic = new CoverClimate(-8f, 7f, 300f, 0f);
            Assert.That(Share(LandCoverKind.Woods, WoodsAmount.Much, arctic), Is.EqualTo(0f), "tundra: a warmest month under 10 °C grows no trees");
        }

        [Test]
        public void CliffsAreRockAndTheLowWaterSideIsWet()
        {
            for (float x = 0f; x < 2000f; x += 50f)
            {
                Assert.That(LandCover.At(x, 50f, 7, WoodsAmount.Some, Temperate, 80f, 1.5f, 400f, 0.4f, GeologyUnit.Limestone, false), Is.EqualTo(LandCoverKind.Rock), "a cliff");
            }

            int wet = 0, n = 0;
            for (float x = 0f; x < 4000f; x += 25f)
            {
                n++;
                if (LandCover.At(x, 50f, 7, WoodsAmount.Some, Temperate, 1.5f, 0.01f, 20f, 0.7f, GeologyUnit.Alluvium, false) == LandCoverKind.Wetland) wet++;
            }

            Assert.That(wet, Is.EqualTo(n), "low, flat land by the water is wetland");
            Assert.That(LandCover.At(80f, 50f, 7, WoodsAmount.Some, Temperate, 30f, 0.01f, 20f, 0.7f, GeologyUnit.Alluvium, false), Is.Not.EqualTo(LandCoverKind.Wetland), "not up on a terrace");
        }

        [Test]
        public void ThePlanGetsNaturalLandOnly()
        {
            Assert.That(LandCover.PlanClass(LandCoverKind.Woods), Is.EqualTo(6));
            Assert.That(LandCover.PlanClass(LandCoverKind.Heath), Is.EqualTo(6));
            Assert.That(LandCover.PlanClass(LandCoverKind.Wetland), Is.EqualTo(6));
            Assert.That(LandCover.PlanClass(LandCoverKind.Rock), Is.EqualTo(6));
            Assert.That(LandCover.PlanClass(LandCoverKind.Sand), Is.EqualTo(6), "#961");
            Assert.That(LandCover.PlanClass(LandCoverKind.Salt), Is.EqualTo(6));
            Assert.That(LandCover.PlanClass(LandCoverKind.Open), Is.EqualTo(0), "open land stays unplanned, free to zone");
            Assert.That(LandCover.PlanClass(LandCoverKind.Water), Is.EqualTo(0));
        }

        [Test]
        public void TheGroundGridKnowsSlopesAndHowFarTheWaterIs()
        {
            // The sea west of x = 200, land rising 5 % eastwards.
            var g = new LandCoverGround(0f, 0f, 4000f, 4000f, (x, z) => (x * 0.05f - 10f, x < 200f), parallel: false);
            Assert.That(g.Cell, Is.EqualTo(16f));
            Assert.That(g.WaterAt(100f, 700f), Is.True);
            Assert.That(g.WaterAt(1000f, 700f), Is.False);
            Assert.That(g.WaterDistanceAt(1200f, 1000f), Is.EqualTo(1200f - 192f).Within(20f), "metres to the shore");
            Assert.That(g.GradeAt(2000f, 2000f), Is.EqualTo(0.05f).Within(1e-3f));
            Assert.That(g.HeightAt(2000f, 2000f), Is.EqualTo(90f).Within(0.01f));

            var dry = new LandCoverGround(0f, 0f, 1000f, 1000f, (x, z) => (5f, false), parallel: false);
            Assert.That(dry.WaterDistanceAt(500f, 500f), Is.EqualTo(float.MaxValue), "no water on the map");

            var a = new LandCoverGround(0f, 0f, 2000f, 2000f, (x, z) => ((float)Math.Sin(x / 300f) * 40f, z < 100f));
            var b = new LandCoverGround(0f, 0f, 2000f, 2000f, (x, z) => ((float)Math.Sin(x / 300f) * 40f, z < 100f), parallel: false);
            for (float x = 0f; x < 2000f; x += 111f)
            {
                Assert.That(a.GradeAt(x, 777f), Is.EqualTo(b.GradeAt(x, 777f)), "threads do not change the bytes");
                Assert.That(a.WaterDistanceAt(x, 777f), Is.EqualTo(b.WaterDistanceAt(x, 777f)));
            }
        }

        static float ReserveShare(ReserveAmount amount, uint seed)
        {
            int hits = 0, n = 0;
            for (float z = 0f; z < 16000f; z += 80f)
            for (float x = 0f; x < 16000f; x += 80f)
            {
                n++;
                if (LandCover.ReserveAt(x, z, seed, amount, 0f, 0f, 16000f, 16000f)) hits++;
            }

            return hits / (float)n;
        }

        [Test]
        public void AFewReservesLieOutOfTownAndManyMore()
        {
            for (uint seed = 1; seed <= 4; seed++)
            {
                Assert.That(ReserveShare(ReserveAmount.None, seed), Is.EqualTo(0f), "none");
                float few = ReserveShare(ReserveAmount.AFew, seed), many = ReserveShare(ReserveAmount.Many, seed);
                Assert.That(few, Is.GreaterThan(0.01f).And.LessThan(0.2f), $"a few, seed {seed}");
                Assert.That(many, Is.GreaterThan(few * 1.4f).And.LessThan(0.4f), $"many, seed {seed}");
            }

            float clear = LandCover.ReserveClearance(16000f, 16000f);
            for (float a = 0f; a < 6.28f; a += 0.05f)
            for (float r = 0f; r < clear; r += 100f)
            {
                float x = 8000f + r * (float)Math.Cos(a), z = 8000f + r * (float)Math.Sin(a);
                Assert.That(LandCover.ReserveAt(x, z, 3, ReserveAmount.Many, 0f, 0f, 16000f, 16000f), Is.False, "none where the town grows");
            }
        }

        [Test]
        public void ReservesAreTheSameForTheSameSeed()
        {
            int same = 0, n = 0;
            for (float x = 0f; x < 16000f; x += 97f)
            {
                n++;
                bool a = LandCover.ReserveAt(x, 1500f, 9, ReserveAmount.AFew, 0f, 0f, 16000f, 16000f);
                Assert.That(LandCover.ReserveAt(x, 1500f, 9, ReserveAmount.AFew, 0f, 0f, 16000f, 16000f), Is.EqualTo(a));
                if (a == LandCover.ReserveAt(x, 1500f, 10, ReserveAmount.AFew, 0f, 0f, 16000f, 16000f)) same++;
            }

            Assert.That(same, Is.LessThan(n), "another seed lays them elsewhere");
        }
    }
}
