using System;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The water surface a terrain chunk draws beside the shore (issue #1210): roads on dry ground stay dry.</summary>
    public class WaterShoreLevelsTests
    {
        const float N = float.NaN;

        /// <summary>Builds the surface of a block, wet and ground each (cells + 3) square with their border, rows from the lowest z.</summary>
        static (float[] heights, bool[] isWet) Surface(float[] wet, float[] ground, int cells)
        {
            var heights = new float[(cells + 1) * (cells + 1)];
            var isWet = new bool[heights.Length];
            WaterShoreLevels.Fill(wet, ground, cells, cells, heights, isWet);
            return (heights, isWet);
        }

        // ------------------------------------------------------------------ the ground's look below the sea (#1820)

        [Test]
        public void ABedBelowTheSeaEndsWhereTheGroundComesOutOfTheWater()
        {
            // A polder at -4 m with a canal one sample wide along the middle column: surface -4.5 m, bed -6.5 m.
            const int cells = 4;
            var wet = new float[(cells + 3) * (cells + 3)];
            var ground = new float[wet.Length];
            for (int k = 0; k < wet.Length; k++)
            {
                bool canal = k % (cells + 3) == 3;
                wet[k] = canal ? -4.5f : N;
                ground[k] = canal ? -6.5f : -4f;
            }

            (float[] heights, bool[] _) = Surface(wet, ground, cells);
            float Over(int i) => WaterShoreLevels.OverGround(heights[i], ground[(cells + 3) + i + 1]);
            Assert.That(Over(2), Is.EqualTo(2f), "the canal");
            Assert.That(Over(1), Is.EqualTo(-0.5f), "its bank, not 0");
            Assert.That(Over(3), Is.EqualTo(-0.5f));
            Assert.That(Over(0), Is.LessThan(0f), "the polder");

            // Between the canal and its bank, as the triangles blend it: a bed just where the ground is under the water.
            for (float t = 0.01f; t < 1f; t += 0.02f)
            {
                float over = Over(2) + (Over(1) - Over(2)) * t, height = -6.5f + 2.5f * t;
                Assert.That(over > 0f, Is.EqualTo(height < -4.5f), "at " + t);
            }
        }

        [Test]
        public void LandBesideHigherWaterIsNoBed()
        {
            // A polder at -4 m whose next sample is the sea: its own sample stays dry.
            Assert.That(WaterShoreLevels.OverGround(WaterShoreLevels.DryLevel(-4f, 0f, N), -4f), Is.LessThan(0f));
            Assert.That(WaterShoreLevels.OverGround(N, -4f), Is.LessThan(0f), "no water round it");
            Assert.That(WaterShoreLevels.OverGround(0f, -0.4f), Is.GreaterThan(0f), "the sea bed, also where the tide lays it bare");
        }

        // ------------------------------------------------------------------ the A2 at Almada, junctions 252 to 254

        // A block of level 3 of the #1188 test's 78 km Lisbon map (64 m between samples), the first sample with
        // its border at x -2904, z -6872: a chain of ponds stepping up a small valley (38.4, 39.2, 45.4, 48.2,
        // 46.1 m) beside the A2. Rows from the lowest z.
        const float FixtureX = -2904f, FixtureZ = -6872f, FixtureSpacing = 64f;
        const int FixtureCells = 4;

        static readonly float[] FixtureGround =
        {
            46.4f, 50.7f, 55.3f, 58.3f, 57.3f, 57.2f, 51.1f,
            49.5f, 44.7f, 48.1f, 47.6f, 48.0f, 51.2f, 47.3f,
            47.2f, 44.1f, 46.2f, 45.6f, 50.1f, 48.4f, 43.0f,
            41.7f, 38.6f, 42.4f, 43.4f, 44.6f, 40.2f, 34.0f,
            36.4f, 37.7f, 37.2f, 41.0f, 40.2f, 35.1f, 31.2f,
            35.9f, 37.7f, 36.4f, 39.8f, 40.8f, 28.0f, 32.8f,
            32.1f, 32.9f, 30.4f, 33.2f, 37.7f, 25.0f, 24.4f,
        };

        static readonly float[] FixtureWater =
        {
            N, N, N, N, N, N, N,
            N, N, N, N, N, N, N,
            N, 46.1f, 48.2f, N, N, N, N,
            N, N, N, 45.4f, N, N, N,
            N, N, 39.2f, N, N, N, N,
            N, N, 38.4f, N, N, N, N,
            N, N, N, N, N, N, N,
        };

        // The two slip roads from junction 253 (x -2689, z -6598) south past the ponds (OSM ways 153244058 and
        // 186891189), x, z and the height of the road on the 8 m ground: x, z, y, ...
        static readonly float[] FixtureRoads =
        {
            -2689f, -6598f, 38.9f, -2679f, -6643f, 43.3f, -2675f, -6668f, 45.3f, -2672f, -6687f, 45.8f,
            -2669f, -6700f, 46.2f, -2666f, -6714f, 47.0f, -2661f, -6731f, 48.3f, -2658f, -6743f, 49.1f,
            -2655f, -6756f, 49.6f, -2652f, -6767f, 49.7f, -2649f, -6776f, 49.4f, -2643f, -6789f, 49.2f,
            -2682f, -6648f, 43.9f, -2681f, -6665f, 45.3f, -2681f, -6674f, 45.6f, -2680f, -6684f, 45.8f,
            -2680f, -6693f, 45.9f, -2681f, -6705f, 46.2f,
        };

        [Test]
        public void TheSlipRoadsBesideAChainOfPondsStayAboveTheCoarseWater()
        {
            (float[] heights, bool[] isWet) = Surface(FixtureWater, FixtureGround, FixtureCells);
            int under = 0, drawn = 0;
            for (int k = 0; k < FixtureRoads.Length; k += 3)
            {
                // The block's first vertex is one sample in from the border.
                float u = (FixtureRoads[k] - FixtureX) / FixtureSpacing - 1f, v = (FixtureRoads[k + 1] - FixtureZ) / FixtureSpacing - 1f;
                float water = WaterShoreLevels.SurfaceAt(heights, isWet, FixtureCells, FixtureCells, u, v);
                if (float.IsNaN(water)) continue;
                drawn++;
                if (water >= FixtureRoads[k + 2]) under++;
            }

            Assert.That(drawn, Is.GreaterThan(5), "the water is drawn beside the slip roads");
            Assert.That(under, Is.Zero, "a road point under the drawn water");
        }

        [Test]
        public void ADrySampleBetweenTwoPondsTakesTheOneUnderItsGround()
        {
            (float[] heights, bool[] _) = Surface(FixtureWater, FixtureGround, FixtureCells);
            // x -2712, z -6616: ground 41.0, beside ponds at 39.2, 38.4 and 45.4. It took 45.4 before #1210.
            Assert.That(heights[3 * (FixtureCells + 1) + 2], Is.EqualTo(39.2f));
            // x -2648, z -6616: ground 40.2, beside only the pond at 45.4: just under its ground.
            Assert.That(heights[3 * (FixtureCells + 1) + 3], Is.EqualTo(40.2f - WaterShoreLevels.UnderGround).Within(1e-4f));
        }

        // ------------------------------------------------------------------ a shore and a road along it

        /// <summary>
        /// An 8 m block of 16 cells: a lake (level 20) inside a pentagon to the west, ground rising from its bed
        /// to 21 m at the shore and on east; a road 6 m wide along the shore (a quay: its west edge on the
        /// shore line), graded into a cutting at 20.4 m; 7 m east of it a pond 4 m higher (level 24). Gives (wet, ground).
        /// </summary>
        static (float[] wet, float[] ground) ShoreBlock(out float[] road, out float spacing)
        {
            const int cells = 16, w = cells + 3;
            spacing = 8f;
            float[] lakeX = { -8f, 40f, 56f, 40f, -8f }, lakeZ = { -8f, -8f, 64f, 136f, 136f };
            var wet = new float[w * w];
            var ground = new float[w * w];
            float roadX(float z) => ShoreX(lakeX, lakeZ, z) + 3f;
            for (int j = 0; j < w; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    float x = (i - 1) * spacing, z = (j - 1) * spacing;
                    float shore = ShoreX(lakeX, lakeZ, z);
                    bool lake = x < shore;
                    bool pond = x >= roadX(z) + 10f && x <= roadX(z) + 42f && z >= 40f && z <= 88f;
                    wet[j * w + i] = lake ? 20f : pond ? 24f : N;
                    float g = lake ? 18f : pond ? 22f : 21f + (x - shore) * 0.05f;
                    if (Math.Abs(x - roadX(z)) <= 3f) g = 20.4f; // the road's cutting
                    ground[j * w + i] = g;
                }
            }

            // The road every metre along its length, x, z, y.
            var points = new System.Collections.Generic.List<float>();
            for (float z = 0f; z <= cells * spacing; z += 1f)
            {
                points.Add(roadX(z));
                points.Add(z);
                points.Add(20.4f);
            }

            road = points.ToArray();
            return (wet, ground);
        }

        /// <summary>Where a pentagon's east edge crosses the line at z (its west edge is off the block).</summary>
        static float ShoreX(float[] xs, float[] zs, float z)
        {
            for (int k = 1; k < 3; k++)
            {
                if (z >= zs[k] && z <= zs[k + 1])
                {
                    float t = (z - zs[k]) / (zs[k + 1] - zs[k]);
                    return xs[k] + t * (xs[k + 1] - xs[k]);
                }
            }

            return xs[1];
        }

        [Test]
        public void ARoadAlongTheShoreStaysAboveTheWaterAlongItsLength()
        {
            const int cells = 16;
            (float[] wet, float[] ground) = ShoreBlock(out float[] road, out float spacing);
            (float[] heights, bool[] isWet) = Surface(wet, ground, cells);
            int drawn = 0;
            for (int k = 0; k < road.Length; k += 3)
            {
                float water = WaterShoreLevels.SurfaceAt(heights, isWet, cells, cells, road[k] / spacing, road[k + 1] / spacing);
                if (float.IsNaN(water)) continue;
                drawn++;
                Assert.That(water, Is.LessThan(road[k + 2]), $"the road at x {road[k]}, z {road[k + 1]} is under the water");
            }

            Assert.That(drawn, Is.GreaterThan(10), "the lake's surface reaches in under the road");

            // The rule before #1210 (no ground to stay under): samples by the road borrow the pond's 24 m.
            (float[] before, bool[] beforeWet) = Surface(wet, null, cells);
            bool covered = false;
            for (int k = 0; k < road.Length && !covered; k += 3)
            {
                float water = WaterShoreLevels.SurfaceAt(before, beforeWet, cells, cells, road[k] / spacing, road[k + 1] / spacing);
                covered = !float.IsNaN(water) && water >= road[k + 2];
            }

            Assert.That(covered, Is.True, "the block shows the fault the ground fixes");
        }

        [Test]
        public void WithoutTheGroundTheUpperPondCoversTheSlipRoads()
        {
            // The rule before #1210 (no ground to stay under): the dry samples by the road borrow the upper pond's 45.4 m.
            (float[] heights, bool[] isWet) = Surface(FixtureWater, null, FixtureCells);
            bool covered = false;
            for (int k = 0; k < FixtureRoads.Length && !covered; k += 3)
            {
                float u = (FixtureRoads[k] - FixtureX) / FixtureSpacing - 1f, v = (FixtureRoads[k + 1] - FixtureZ) / FixtureSpacing - 1f;
                float water = WaterShoreLevels.SurfaceAt(heights, isWet, FixtureCells, FixtureCells, u, v);
                covered = !float.IsNaN(water) && water >= FixtureRoads[k + 2];
            }

            Assert.That(covered, Is.True, "the fixture shows the fault the ground fixes");
        }

        // ------------------------------------------------------------------ the rule itself

        [Test]
        public void AShoreAboveTheWaterStillHasTheSurfaceRunUnderIt()
        {
            Assert.That(WaterShoreLevels.DryLevel(25f, 20f, 20f), Is.EqualTo(20f));
            (float[] heights, bool[] isWet) = Surface(new[]
            {
                N, N, N, N,
                20f, 20f, N, N,
                20f, 20f, N, N,
                N, N, N, N,
            }, new[]
            {
                22f, 22f, 23f, 24f,
                18f, 18f, 23f, 24f,
                18f, 18f, 23f, 24f,
                22f, 22f, 23f, 24f,
            }, 1);
            Assert.That(isWet[0], Is.True);
            Assert.That(heights[1], Is.EqualTo(20f), "the dry shore sample beside the lake is drawn at the lake's level");
            Assert.That(isWet[1], Is.False);
        }

        [Test]
        public void ADrySampleWithNoWetNeighbourHasNoLevel()
        {
            Assert.That(WaterShoreLevels.DryLevel(25f, N, N), Is.NaN);
        }

        [Test]
        public void ADrySampleUnderEveryNeighbourDipsJustUnderItsGround()
        {
            Assert.That(WaterShoreLevels.DryLevel(15f, 20f, N), Is.EqualTo(15f - WaterShoreLevels.UnderGround).Within(1e-5f));
        }

        [Test]
        public void WithNoGroundTheHighestNeighbourIsTaken()
        {
            Assert.That(WaterShoreLevels.DryLevel(N, 20f, N), Is.EqualTo(20f));
        }

        [Test]
        public void TheTideDoesNotLiftTheSeaOverLowLandBehindADyke()
        {
            const float highWater = 1.4f;
            Assert.That(WaterShoreLevels.RisesWithTide(true, true, -2f, highWater), Is.True, "the sea itself");
            Assert.That(WaterShoreLevels.RisesWithTide(true, false, 3f, highWater), Is.True, "a shore above high water");
            Assert.That(WaterShoreLevels.RisesWithTide(true, false, 0.6f, highWater), Is.False, "low land the sea does not reach");
            Assert.That(WaterShoreLevels.RisesWithTide(false, true, -2f, highWater), Is.False, "a lake");
        }

        [Test]
        public void NoWaterIsDrawnOutsideTheBlock()
        {
            var heights = new float[4];
            var isWet = new[] { true, true, true, true };
            Assert.That(WaterShoreLevels.SurfaceAt(heights, isWet, 1, 1, -0.5f, 0.5f), Is.NaN);
            Assert.That(WaterShoreLevels.SurfaceAt(heights, isWet, 1, 1, 0.5f, 1.5f), Is.NaN);
        }
    }
}
