using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests
{
    /// <summary>The levels of a real place's rivers, lakes and inland seas (issue #1820), Unity-free.</summary>
    public class WaterLevelsTests
    {
        static float[] Flow(float[] ground, bool[] reached, float drop = 0.5f)
        {
            var surface = new float[ground.Length];
            WaterLevels.Flowing(ground, reached, drop, 0f, surface);
            return surface;
        }

        static float[] Ground(int n, Func<int, float> at)
        {
            var g = new float[n];
            for (int i = 0; i < n; i++) g[i] = at(i);
            return g;
        }

        // ---------------------------------------------------------------- rivers and canals

        [Test]
        public void ACanalInAPolderStandsUnderThePolderNotAtTheSea()
        {
            foreach (float level in Flow(Ground(40, i => -4f), new bool[40])) Assert.That(level, Is.EqualTo(-4.5f));
        }

        [Test]
        public void ARiverToTheSeaEndsAtTheSeaAndNeverRises()
        {
            var reached = new bool[60];
            for (int i = 50; i < 60; i++) reached[i] = true;
            float[] s = Flow(Ground(60, i => i < 50 ? 10f - i * 0.2f : 0f), reached);
            Assert.That(s[0], Is.EqualTo(10f - 4 * 0.2f - 0.5f).Within(1e-4f), "under the lowest ground close by");
            for (int i = 1; i < 60; i++) Assert.That(s[i], Is.LessThanOrEqualTo(s[i - 1]));
            Assert.That(s[59], Is.EqualTo(0f), "the tidal sea");
        }

        [Test]
        public void GroundALittleUnderTheSeaByTheMouthStaysTheMouth()
        {
            var reached = new bool[30];
            reached[29] = true;
            foreach (float level in Flow(Ground(30, i => -0.2f), reached)) Assert.That(level, Is.EqualTo(0f));
        }

        [Test]
        public void ADitchPumpedOutToTheSeaKeepsThePoldersLevelUntilTheDyke()
        {
            // A polder at -4 m, its dyke, the sea.
            var reached = new bool[60];
            for (int i = 50; i < 60; i++) reached[i] = true;
            float[] s = Flow(Ground(60, i => i < 35 ? -4f : i < 50 ? 5f : 0f), reached);
            for (int i = 0; i < 35; i++) Assert.That(s[i], Is.EqualTo(-4.5f), "point " + i);
            for (int i = 40; i < 60; i++) Assert.That(s[i], Is.GreaterThanOrEqualTo(0f), "point " + i);
            Assert.That(s[59], Is.EqualTo(0f));
        }

        [Test]
        public void ARiverCrossesAShallowPitBeforeItsMouthAtSeaLevel()
        {
            // At +1 m, a pit of 1.5 m under the sea, more ground at +1 m, then the sea.
            var reached = new bool[100];
            for (int i = 90; i < 100; i++) reached[i] = true;
            float[] s = Flow(Ground(100, i => i >= 90 ? 0f : i >= 30 && i < 33 ? -1.5f : 1f), reached);
            Assert.That(s[0], Is.EqualTo(0.5f));
            for (int i = 1; i < 100; i++)
            {
                Assert.That(s[i], Is.GreaterThanOrEqualTo(0f), "point " + i);
                Assert.That(s[i], Is.LessThanOrEqualTo(s[i - 1]), "point " + i);
            }

            // Low land all the way to the mouth: no step there either.
            s = Flow(Ground(100, i => i >= 90 ? 0f : i < 30 ? 1f : -1.5f), reached);
            for (int i = 30; i < 100; i++) Assert.That(s[i], Is.EqualTo(0f), "point " + i);
        }

        [Test]
        public void ADitchOfAShallowPolderIsLiftedAtItsDyke()
        {
            // A polder at -1.5 m, its dyke, land at +1 m, the sea.
            var reached = new bool[100];
            for (int i = 90; i < 100; i++) reached[i] = true;
            float[] s = Flow(Ground(100, i => i >= 90 ? 0f : i < 30 ? -1.5f : i < 45 ? 5f : 1f), reached);
            for (int i = 0; i < 30; i++) Assert.That(s[i], Is.EqualTo(-2f), "point " + i);
            for (int i = 34; i < 100; i++) Assert.That(s[i], Is.GreaterThanOrEqualTo(0f), "point " + i);
        }

        [Test]
        public void InlandWaterIsNeverSoNearSeaLevelThatItCountsAsTheSea()
        {
            for (float ground = -1f; ground <= 1.5f; ground += 0.05f)
            {
                foreach (float level in Flow(new[] { ground, ground, ground }, new bool[3]))
                {
                    Assert.That(Math.Abs(level), Is.GreaterThanOrEqualTo(0.0999f), "ground " + ground);
                    Assert.That(level, Is.LessThanOrEqualTo(ground + 0.101f), "ground " + ground);
                }
            }
        }

        [Test]
        public void ARiverFromPastTheDataTakesItsLevelFromTheGroundThatIsKnown()
        {
            // Its source lies off the tiles: no ground, not the sea floor.
            float[] s = Flow(Ground(40, i => i < 20 ? float.NaN : 100f), new bool[40]);
            foreach (float level in s) Assert.That(level, Is.EqualTo(99.5f));
            foreach (float level in Flow(Ground(9, i => float.NaN), new bool[9])) Assert.That(level, Is.EqualTo(-0.1f), "nothing known at all");
        }

        // ---------------------------------------------------------------- lakes

        static StillWaterSurvey Square(float cx, float cz, float half, Func<float, float, float> ground, Func<float, float, bool> reached) => new StillWaterSurvey
        {
            MinX = cx - half, MaxX = cx + half, MinZ = cz - half, MaxZ = cz + half,
            Contains = (x, z) => Math.Abs(x - cx) <= half && Math.Abs(z - cz) <= half,
            Shore = new[] { (cx - half, cz - half), (cx + half, cz - half), (cx + half, cz + half), (cx - half, cz + half) },
            Ground = ground, Reached = reached, HalfWidth = 10000f, HalfLength = 10000f,
        };

        static readonly Func<float, float, bool> Never = (x, z) => false;

        [Test]
        public void ALakeTenTimesTheMapKeepsItsLevel()
        {
            // Lake Michigan by Chicago: 200 km of lake, a map of 20 km, tiles 60 km round it.
            StillWaterSurvey lake = Square(95000f, 0f, 100000f, (x, z) => Math.Abs(x) < 30000f && Math.Abs(z) < 30000f ? 176f : float.NaN, Never);
            Assert.That(lake.Level(), Is.EqualTo(176f));
        }

        [Test]
        public void ALakeHalfOffTheTilesKeepsItsLevel()
        {
            StillWaterSurvey lake = Square(0f, 0f, 5000f, (x, z) => x < 0f ? 1134f : float.NaN, Never);
            Assert.That(lake.Level(), Is.EqualTo(1134f));
        }

        [Test]
        public void ALakeWithNoGroundInsideTakesItsShoreThenItsTag()
        {
            StillWaterSurvey lake = Square(0f, 0f, 5000f, (x, z) => Math.Abs(x) >= 5000f ? (x < 0f ? 181f : 177f) : float.NaN, Never);
            lake.Contains = (x, z) => Math.Abs(x) < 5000f && Math.Abs(z) < 5000f;
            Assert.That(lake.Level(), Is.EqualTo(177f), "the lowest shore");

            lake = Square(0f, 0f, 5000f, (x, z) => float.NaN, Never);
            lake.Ele = 176f;
            Assert.That(lake.Level(), Is.EqualTo(176f), "the tag");
            lake.Ele = float.NaN;
            Assert.That(lake.Level(), Is.EqualTo(0f), "nothing known: the sea, as before");
        }

        [Test]
        public void TheDeadSeaAndAPolderLakeStandBelowTheSea()
        {
            Assert.That(Square(0f, 0f, 5000f, (x, z) => -430f, Never).Level(), Is.EqualTo(-430f));
            Assert.That(Square(0f, 0f, 400f, (x, z) => -4f, Never).Level(), Is.EqualTo(-4f));
            StillWaterSurvey pond = Square(0f, 0f, 30f, (x, z) => x > 20f ? -5f : -4f, Never);
            pond.LowestRim = true;
            Assert.That(pond.Level(), Is.EqualTo(-5f), "a pond at its lowest rim");
        }

        [Test]
        public void ALagoonTheSeaReachesIsTheSeaAndWhereNothingIsKnownNoLakeStandsBelowIt()
        {
            Assert.That(Square(0f, 0f, 400f, (x, z) => 0f, (x, z) => true).Level(), Is.EqualTo(0f));
            Assert.That(Square(0f, 0f, 400f, (x, z) => -3f, null).Level(), Is.EqualTo(0f));
            Assert.That(Square(0f, 0f, 400f, (x, z) => 0f, Never).Level(), Is.EqualTo(-0.1f), "flat ground at 0 m the sea does not reach");
        }

        [TestCase("176", 176f)]
        [TestCase("-430.5 m", -430.5f)]
        [TestCase("577 ft", 175.87f)]
        [TestCase("high", float.NaN)]
        [TestCase("99999", float.NaN)]
        [TestCase(null, float.NaN)]
        public void AnElevationTagReads(string text, float expected)
        {
            float v = WaterLevels.ParseElevation(text);
            if (float.IsNaN(expected)) Assert.That(v, Is.NaN);
            else Assert.That(v, Is.EqualTo(expected).Within(0.01f));
        }

        [Test]
        public void ADamsLakeKeepsItsLevelWhereHalfOfItHasNoGround()
        {
            string xml = "<osm><way id=\"1\"><nd lat=\"0\" lon=\"0\"/><nd lat=\"0\" lon=\"0.02\"/><nd lat=\"0.02\" lon=\"0.02\"/><nd lat=\"0.02\" lon=\"0\"/><nd lat=\"0\" lon=\"0\"/>" +
                         "<tag k=\"natural\" v=\"water\"/><tag k=\"water\" v=\"reservoir\"/><tag k=\"ele\" v=\"300\"/></way></osm>";
            OsmDams osm = OsmDams.Read(new MemoryStream(Encoding.UTF8.GetBytes(xml)), 0, 0);
            osm.ComputeLevels((x, z) => x < 1000f ? 310f : float.NaN, 8f, 0f, Never, 5000f, 5000f);
            Assert.That(osm.Reservoirs[0].Level, Is.EqualTo(310f));
            osm.ComputeLevels((x, z) => float.NaN, 8f, 0f, Never, 5000f, 5000f);
            Assert.That(osm.Reservoirs[0].Level, Is.EqualTo(300f), "its tag");
            osm.ComputeLevels((x, z) => -210f, 8f, 0f, Never, 5000f, 5000f);
            Assert.That(osm.Reservoirs[0].Level, Is.EqualTo(-210f), "the Sea of Galilee's dam");
        }

        // ---------------------------------------------------------------- the Caspian

        // Land rising to the west of x = 0, the Caspian to the east; the coastline runs north, land on its left.
        static float Caspian(float x, float z) => x < 0f ? -28f - x * 0.02f + 0.5f : -28f;

        [Test]
        public void ACoastlineAt28MetresBelowTheSeaIsAnInlandSeas()
        {
            var found = new List<(float x, float z, float ground)>();
            Assert.That(InlandSea.Beside(0f, -1000f, 0f, 1000f, Caspian, Never, 0f, found), Is.True);
            InlandSea sea = InlandSea.Fill(found, 4000f, 4000f, Caspian);
            Assert.That(sea, Is.Not.Null);
            Assert.That(sea.Level, Is.EqualTo(-28f));
            Assert.That(sea.Covers(1500f, 1500f, -28f), Is.True, "all the flat water, past the end of the coastline too");
            Assert.That(sea.Covers(-500f, 0f, Caspian(-500f, 0f)), Is.False, "the land beside it");
        }

        [Test]
        public void TheOpenSeasCoastlineIsNotEvenBeforeAPolder()
        {
            var found = new List<(float x, float z, float ground)>();
            // A polder at -5 m on the land side, the sea at 0 m on the other.
            Assert.That(InlandSea.Beside(0f, -1000f, 0f, 1000f, (x, z) => x < 0f ? -5f : 0f, (x, z) => x >= 0f, 0f, found), Is.False);
            Assert.That(InlandSea.Beside(0f, -1000f, 0f, 1000f, (x, z) => 40f, Never, 0f, found), Is.False, "a cliff the data blurs over the sea");
            Assert.That(found, Is.Empty);
            Assert.That(InlandSea.Fill(found, 4000f, 4000f, Caspian), Is.Null);
        }
    }
}
