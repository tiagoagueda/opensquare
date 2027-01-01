using System;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>What an invented map offers a town, the dice, and the lines of its picture (issue #1822). Unity-free.</summary>
    public class MapSurveyTests
    {
        const int Side = 80;
        const double Map = 8000.0;

        static MapSurvey Survey(Func<double, double, double> aboveSea)
        {
            var heights = new float[Side * Side];
            for (int c = 0; c < heights.Length; c++)
            {
                heights[c] = (float)aboveSea((c % Side + 0.5) / Side * Map - Map / 2, (c / Side + 0.5) / Side * Map - Map / 2);
            }

            return MapSurvey.Of(heights, Side, Side, Map, Map);
        }

        [Test]
        public void ALevelPlainHasRoomForATown()
        {
            MapSurvey plain = Survey((x, z) => 20.0);
            Assert.That(plain.Problems, Is.EqualTo(MapProblem.None));
            Assert.That((plain.DryShare, plain.LevelShare), Is.EqualTo((1.0, 1.0)));
            Assert.That(plain.TownArea, Is.EqualTo(Map * Map).Within(1.0));
            Assert.That(plain.RoadOut, Is.Null, "not looked for yet");
            plain.SetRoad(true);
            Assert.That(plain.Problems, Is.EqualTo(MapProblem.None));
            plain.SetRoad(false);
            Assert.That(plain.Problems, Is.EqualTo(MapProblem.NoRoadOut));
        }

        [Test]
        public void ASlopeIsDryButNotLevelAndAShoreIsNoSlope()
        {
            MapSurvey slope = Survey((x, z) => 1000.0 + 0.3 * x * 0.8);
            Assert.That(slope.DryShare, Is.EqualTo(1.0));
            Assert.That(slope.LevelShare, Is.EqualTo(0.0));
            MapSurvey shore = Survey((x, z) => x < 0.0 ? -1.0 : 40.0);
            Assert.That(shore.LevelShare, Is.EqualTo(0.5).Within(0.001), "a plain to the water's edge");
        }

        [Test]
        public void AMapOfWaterAndAnIsletHaveNoRoom()
        {
            MapSurvey sea = Survey((x, z) => -1.0);
            Assert.That(sea.Problems, Is.EqualTo(MapProblem.NearlyAllWater | MapProblem.NoRoomForATown));
            MapSurvey islet = Survey((x, z) => x * x + z * z < 300.0 * 300.0 ? 10.0 : -1.0);
            Assert.That(islet.Problems, Is.EqualTo(MapProblem.NearlyAllWater | MapProblem.NoRoomForATown));
            // Half the map is land, but only along its edge: nothing near the middle, where the city starts.
            MapSurvey rim = Survey((x, z) => x * x + z * z > 3000.0 * 3000.0 ? 10.0 : -1.0);
            Assert.That(rim.DryShare, Is.GreaterThan(MapSurvey.LeastDry));
            Assert.That(rim.Problems, Is.EqualTo(MapProblem.NoRoomForATown));
        }

        [Test]
        public void TheDicePassOverPoorSeedsTheSameWayEachTime()
        {
            MapSurvey good = Survey((x, z) => 20.0), sea = Survey((x, z) => -1.0), noRoad = Survey((x, z) => 20.0);
            noRoad.SetRoad(false);
            int looked = 0;
            uint Roll(uint first) => MapSurvey.Roll(first, 20, s => s % 3 == 0 ? sea : good, s =>
            {
                looked++;
                return s % 5 == 0 ? noRoad : good;
            });
            foreach (uint first in new uint[] { 0, 3, 15, 30, uint.MaxValue })
            {
                uint seed = Roll(first);
                Assert.That(seed % 3, Is.Not.EqualTo(0u));
                Assert.That(seed % 5, Is.Not.EqualTo(0u));
                Assert.That(seed, Is.InRange(1u, (uint)int.MaxValue), "it fits the field");
                Assert.That(Roll(first), Is.EqualTo(seed));
            }

            Assert.That(Roll(7), Is.EqualTo(7u), "a good first roll is kept");
            Assert.That(looked, Is.GreaterThan(0));
        }

        [Test]
        public void WhenNoSeedPassesTheDriestIsGiven()
        {
            MapSurvey sea = Survey((x, z) => -1.0), islet = Survey((x, z) => x * x + z * z < 300.0 * 300.0 ? 10.0 : -1.0);
            var seen = new System.Collections.Generic.List<uint>();
            MapSurvey.Roll(9, 6, s => { seen.Add(s); return sea; }, s => throw new InvalidOperationException("a hopeless seed is not looked at closely"));
            Assert.That(seen.Distinct().Count(), Is.EqualTo(6));
            uint driest = seen[4];
            Assert.That(MapSurvey.Roll(9, 6, s => s == driest ? islet : sea, s => sea), Is.EqualTo(driest));
        }

        [Test]
        public void ANarrowRiverShowsWholeOnALargeMap()
        {
            // 10 m of river on a map of 50 km: 200 pixels of 250 m.
            var lines = new PictureLines(200, 200, 50_000.0, 50_000.0);
            Assert.That(lines.Cover, Is.Null);
            lines.Add(-25_000.0, -10_000.0, 25_000.0, 12_000.0, 10.0, 1.5);
            for (int i = 0; i < 200; i++)
            {
                float across = 0f, most = 0f;
                for (int j = 0; j < 200; j++)
                {
                    across += lines.Cover[j * 200 + i];
                    most = Math.Max(most, lines.Cover[j * 200 + i]);
                }

                Assert.That(most, Is.GreaterThan(0.6f), "no gap at " + i);
                Assert.That(across, Is.InRange(1f, 3f), "and no broad band");
            }
        }

        [Test]
        public void AWideRiverKeepsItsWidth()
        {
            var lines = new PictureLines(100, 100, 1000.0, 1000.0);
            lines.Add(-500.0, 0.0, 500.0, 0.0, 200.0, 1.5);
            float across = 0f;
            for (int j = 0; j < 100; j++) across += lines.Cover[j * 100 + 50];
            Assert.That(across, Is.EqualTo(20f).Within(1.1f));
        }
    }
}
