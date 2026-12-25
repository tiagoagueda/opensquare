using System;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A road's grading leaves out the map's cells it cannot change (issue #1100, <see cref="Terraformer.QuietCells"/>):
    /// the ground must come out exactly as when every detail sample of the corridor is worked out.
    /// </summary>
    public class RoadGradingQuietCellsTests
    {
        /// <summary>Rolling hills with a little roughness, so roads cut, fill and leave detail behind.</summary>
        sealed class Hills : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float x = gi * map.CellSize, z = gj * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 30f + 12f * math.sin(x * 0.004f) * math.cos(z * 0.003f) +
                                                           3f * math.sin(x * 0.02f + z * 0.013f) + (gi * 7 + gj * 13) % 5 * 0.3f;
                }
            }

            public void Dispose()
            {
            }
        }

        /// <summary>
        /// Many roads, crossing and running beside each other: on the ground, cut and filled at an even grade,
        /// on retaining walls, and partly on a viaduct. Returns a sum of everything each grading reported.
        /// </summary>
        static double GradeRoads(TerrainMap map, int seed, int count)
        {
            var random = new System.Random(seed);
            double sum = 0.0;
            for (int r = 0; r < count; r++)
            {
                int kind = r % 4;
                float length = 20f + (float)random.NextDouble() * 200f;
                float x = -600f + (float)random.NextDouble() * 1200f, z = -600f + (float)random.NextDouble() * 1200f;
                float angle = (float)(random.NextDouble() * Math.PI * 2.0);
                float start = map.HeightAt(new float2(x, z)) + (kind == 0 ? 0f : (float)(random.NextDouble() * 16.0 - 8.0));
                float end = start + (float)(random.NextDouble() * 6.0 - 3.0);
                int points = (int)math.ceil(length / 4f) + 1;
                var path = new float3[points];
                for (int i = 0; i < points; i++)
                {
                    float t = i / (float)(points - 1);
                    float2 p = new float2(x, z) + new float2(math.cos(angle), math.sin(angle)) * length * t + new float2(0f, 8f * math.sin(t * 3.14f));
                    path[i] = new float3(p.x, kind == 0 ? map.HeightAt(p) : math.lerp(start, end, t), p.y);
                }

                bool[] structure = null;
                if (kind == 3)
                {
                    structure = new bool[points];
                    for (int i = 0; i < points; i++) structure[i] = i > points / 3 && i < 2 * points / 3;
                }

                TerraformResult result = Terraformer.GradeRoadBed(map, path, structure, kind == 3 ? 1.5f : 0f, 3f + r % 3 * 2f,
                    TerraformContext.Game, double.PositiveInfinity, apply: true, walls: kind == 2);
                sum += result.Volume + 3.0 * result.Fill + 7.0 * result.Cost + (result.Applied ? 11.0 : 0.0);
            }

            return sum;
        }

        [Test]
        [Timeout(TestTimeouts.Slow)]
        [Category(TestCategories.Slow)]
        public void TheGroundComesOutTheSameWithAndWithoutTheQuietCells()
        {
            var definition = MapDefinition.Create(2048f, 2048f, 16f);
            using var quick = new TerrainMap(definition, new Hills());
            using var full = new TerrainMap(definition, new Hills());
            bool was = Terraformer.QuietCells;
            double quickSum, fullSum;
            try
            {
                Terraformer.QuietCells = false;
                fullSum = GradeRoads(full, 7, 160);
                Terraformer.QuietCells = true;
                quickSum = GradeRoads(quick, 7, 160);
            }
            finally
            {
                Terraformer.QuietCells = was;
            }

            Assert.That(full.Detail.TileCount, Is.GreaterThan(0), "the roads left detail behind");
            Assert.That(quickSum, Is.EqualTo(fullSum), "every grading reported the same earth, cost and whether it was applied");
            Assert.That(quick.DeltaRevision, Is.EqualTo(full.DeltaRevision));
            Assert.That(quick.Detail.TileCount, Is.EqualTo(full.Detail.TileCount));
            int differing = 0;
            for (float x = -900f; x <= 900f; x += 1.3f)
            {
                for (float z = -900f; z <= 900f; z += 1.7f)
                {
                    var p = new float2(x, z);
                    if (quick.HeightAt(p) != full.HeightAt(p) || quick.CoarseHeightAt(p) != full.CoarseHeightAt(p)) differing++;
                }
            }

            Assert.That(differing, Is.Zero, "heights that differ");
        }

        [Test]
        public void AStreetOnFlatGroundMovesNothing()
        {
            using var map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 16f), new FlatHeightSource(20f));
            var path = new float3[26];
            for (int i = 0; i < path.Length; i++) path[i] = new float3(-50f + 4f * i, 20f, 10f + 0.5f * i);
            TerraformResult result = Terraformer.GradeRoadBed(map, path, null, 0f, 6f, TerraformContext.Game);
            Assert.That(result.Volume, Is.Zero);
            Assert.That(result.Applied, Is.False);
            Assert.That(map.Detail.TileCount, Is.Zero);
        }
    }
}
