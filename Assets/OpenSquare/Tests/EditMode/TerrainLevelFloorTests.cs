using System;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A coarse level of the terrain never stands above a road graded into the ground (issue #1202): the
    /// 8 m chunks of an imported motorway's cutting hid the road in pieces, or all of it.
    /// </summary>
    public class TerrainLevelFloorTests
    {
        // The same 1000 m by 600 m map as TerrainDetailLevelsTests, 8 m cells, centred on the origin.
        static TerrainDetail Detail() => new TerrainDetail(-500f, -300f, 1000f, 600f, 8f);

        // A hillside rising 10 % to the east.
        static float Hillside(float x, float z) => 100f + 0.1f * x;

        /// <summary>A ramp's bed cut 2 m into the hillside, 6 m wide (x 10 to 16) and 40 m long (z 0 to 40), at 1 m.</summary>
        static TerrainDetail Cutting()
        {
            TerrainDetail d = Detail();
            for (int sz = 300; sz <= 340; sz++)
            {
                for (int sx = 510; sx <= 516; sx++)
                {
                    d.SetResidual(TerrainDetail.OneMetre, sx, sz, -2f);
                }
            }

            d.Commit();
            return d;
        }

        const float X0 = -16f, Z0 = -16f, Spacing = 8f;
        const int Width = 10, Height = 10;

        static float[] Vertices(TerrainDetail d)
        {
            var heights = new float[Width * Height];
            for (int j = 0; j < Height; j++)
            {
                for (int i = 0; i < Width; i++)
                {
                    heights[j * Width + i] = Hillside(X0 + i * Spacing, Z0 + j * Spacing);
                }
            }

            TerrainDetailLevels.AddResiduals(d, X0, Z0, Spacing, Width, Height, heights);
            return heights;
        }

        /// <summary>The highest corner of the 8 m cell over a point: the most its triangles can stand there.</summary>
        static float HighestCorner(float[] heights, float x, float z)
        {
            int i = (int)Math.Floor((x - X0) / Spacing), j = (int)Math.Floor((z - Z0) / Spacing);
            return Math.Max(Math.Max(heights[j * Width + i], heights[j * Width + i + 1]),
                Math.Max(heights[(j + 1) * Width + i], heights[(j + 1) * Width + i + 1]));
        }

        [Test]
        public void ACoarseLevelNeverCoversTheBedOfACutting()
        {
            TerrainDetail d = Cutting();
            float[] heights = Vertices(d);

            // As drawn before: the cell corners on the banks stand above the bed, and hide the road.
            bool hidden = false;
            for (float z = 1f; z <= 39f; z += 0.5f)
            {
                for (float x = 11f; x <= 15f; x += 0.5f)
                {
                    hidden |= HighestCorner(heights, x, z) > Hillside(x, z) + d.ResidualAt(x, z) + 0.25f;
                }
            }

            Assert.That(hidden, Is.True, "the cutting is hidden by the coarse level without the floor");

            float[] scratch = null;
            float lowered = TerrainLevelFloor.Lower(d, X0, Z0, Spacing, Width, Height, heights, Hillside, ref scratch);
            Assert.That(lowered, Is.GreaterThan(1f));
            for (float z = 1f; z <= 39f; z += 0.5f)
            {
                for (float x = 11f; x <= 15f; x += 0.5f)
                {
                    float bed = Hillside(x, z) + d.ResidualAt(x, z);
                    Assert.That(HighestCorner(heights, x, z), Is.LessThanOrEqualTo(bed + 1e-3f), $"the bed at ({x}, {z})");
                }
            }
        }

        [Test]
        public void GroundAwayFromTheCuttingKeepsItsShape()
        {
            TerrainDetail d = Cutting();
            float[] heights = Vertices(d);
            float[] before = (float[])heights.Clone();
            float[] scratch = null;
            TerrainLevelFloor.Lower(d, X0, Z0, Spacing, Width, Height, heights, Hillside, ref scratch);
            for (int j = 0; j < Height; j++)
            {
                for (int i = 0; i < Width; i++)
                {
                    float x = X0 + i * Spacing, z = Z0 + j * Spacing;
                    Assert.That(heights[j * Width + i], Is.LessThanOrEqualTo(before[j * Width + i]), "only ever lowered");
                    // Further than a cell from the cutting's 1 m block (x 8 to 16, z 0 to 40), nothing moves.
                    if (x < -8f || x > 32f || z < -16f || z > 56f)
                    {
                        Assert.That(heights[j * Width + i], Is.EqualTo(before[j * Width + i]), $"vertex {i},{j}");
                    }
                }
            }
        }

        [Test]
        public void NothingChangesWithoutFinerDetail()
        {
            float[] scratch = null;
            float[] heights = Vertices(Detail());
            float[] before = (float[])heights.Clone();
            Assert.That(TerrainLevelFloor.Lower(Detail(), X0, Z0, Spacing, Width, Height, heights, Hillside, ref scratch), Is.EqualTo(0f));
            Assert.That(heights, Is.EqualTo(before), "no detail");
            Assert.That(TerrainLevelFloor.Lower(null, X0, Z0, Spacing, Width, Height, heights, Hillside, ref scratch), Is.EqualTo(0f));

            // A 1 m chunk over 1 m detail is already as fine as the ground: its vertices are the ground.
            TerrainDetail d = Cutting();
            var fine = new float[17 * 17];
            for (int k = 0; k < fine.Length; k++) fine[k] = Hillside(8f + (k % 17), (k / 17));
            TerrainDetailLevels.AddResiduals(d, 8f, 0f, 1f, 17, 17, fine);
            float[] fineBefore = (float[])fine.Clone();
            Assert.That(TerrainLevelFloor.Lower(d, 8f, 0f, 1f, 17, 17, fine, Hillside, ref scratch), Is.EqualTo(0f));
            Assert.That(fine, Is.EqualTo(fineBefore));
        }
    }
}
