using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The shore pass on a whole map (issue #1085): through <see cref="MapStorage.BuildShoreDetail"/>, read by <c>HeightAt</c>.</summary>
    public class ShoreDetailMapTests
    {
        /// <summary>The sea west of x = 3, land rising 1 in 40 to the east.</summary>
        sealed class Shore : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    float x = map.Min.x + gi * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = (x - 3f) / 40f;
                }
            }

            public void Dispose()
            {
            }
        }

        static TerrainMap Map() => new TerrainMap(MapDefinition.Create(1024f, 1024f, 8f), new Shore());

        [Test]
        public void ANewMapsShoreGetsFinerGroundAndNothingElseDoes()
        {
            TerrainMap map = Map();
            ShoreDetail.Result result = MapStorage.BuildShoreDetail(map);
            Assert.That(result.ShoreCells, Is.EqualTo(128), "one cell per 8 m of a 1024 m coast");
            Assert.That(map.DetailTileCount, Is.GreaterThan(0));
            int spacing = map.Detail.SpacingAt(4f, 100f);
            Assert.That(spacing == TerrainDetail.OneMetre || spacing == TerrainDetail.TwoMetres, Is.True, "1 or 2 m, by the land cover");
            Assert.That(map.Detail.SpacingAt(300f, 100f), Is.EqualTo(0), "nothing inland");
            Assert.That(map.HeightAt(new float2(5f, 100f)), Is.GreaterThan(map.CoarseHeightAt(new float2(5f, 100f))), "the bank stands clearer of the sea");
            Assert.That(map.IsWater(new float2(-20f, 100f)), Is.True);
        }

        [Test]
        public void TheShoreIsTheSameEveryTime()
        {
            byte[] Saved()
            {
                TerrainMap map = Map();
                MapStorage.BuildShoreDetail(map);
                using var stream = new MemoryStream();
                using (var writer = new BinaryWriter(stream)) MapStorage.WriteDetail(map, writer);
                return stream.ToArray();
            }

            Assert.That(Saved(), Is.EqualTo(Saved()));
        }
    }
}
