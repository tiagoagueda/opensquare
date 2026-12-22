using System;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Finer ground along natural shores (issue #1085): where the shore pass
    /// writes detail, at which spacing, the bank it shapes, and that it is the
    /// same on every run.
    /// </summary>
    public class ShoreDetailTests
    {
        /// <summary>A map given by functions: its ground at the samples, the sea below <see cref="Sea"/>, the land cover's kind.</summary>
        internal sealed class Ground : IShoreGround
        {
            public readonly TerrainDetail Detail;
            public Func<float, float, float> Height;
            public Func<float, float, ShoreKind> Cover = (x, z) => ShoreKind.Beach;
            public float Sea = 0f;

            public Ground(float minX, float minZ, float width, float length, float cell, Func<float, float, float> height)
            {
                Detail = new TerrainDetail(minX, minZ, width, length, cell);
                Height = height;
            }

            float At(int i, int j) => Height(Detail.MinX + i * Detail.CellSize, Detail.MinZ + j * Detail.CellSize);

            public void Fill(int i0, int j0, int width, int height, float[] ground, float[] water)
            {
                for (int j = 0; j < height; j++)
                {
                    for (int i = 0; i < width; i++)
                    {
                        float h = At(i0 + i, j0 + j);
                        ground[j * width + i] = h;
                        water[j * width + i] = h < Sea ? Sea : float.NaN;
                    }
                }
            }

            public float Coarse(float x, float z)
            {
                float u = (x - Detail.MinX) / Detail.CellSize, v = (z - Detail.MinZ) / Detail.CellSize;
                int i = (int)Math.Floor(u), j = (int)Math.Floor(v);
                float fx = u - i, fz = v - j;
                float a = At(i, j) + (At(i + 1, j) - At(i, j)) * fx, b = At(i, j + 1) + (At(i + 1, j + 1) - At(i, j + 1)) * fx;
                return a + (b - a) * fz;
            }

            public ShoreKind Kind(float x, float z) => Cover(x, z);

            /// <summary>The ground with its detail, as <c>TerrainMap.HeightAt</c> reads it.</summary>
            public float HeightAt(float x, float z) => Coarse(x, z) + Detail.ResidualAt(x, z);
        }

        // A coast along x = 3 (between samples, so the waterline crosses a cell): sea to the west, land rising to the east.
        static Ground Coast(Func<float, float, ShoreKind> cover = null, float rise = 1f / 8f)
        {
            var g = new Ground(0f, 0f, 512f, 512f, 8f, (x, z) => (x - 3f) * rise);
            if (cover != null) g.Cover = cover;
            return g;
        }

        [Test]
        public void ABeachIsShapedAtOneMetreAlongTheWaterlineOnly()
        {
            Ground g = Coast(rise: 1f / 40f); // flatter than a beach face, which the pass steepens
            ShoreDetail.Result result = ShoreDetail.Build(g.Detail, g);
            Assert.That(result.ShoreCells, Is.EqualTo(64), "one map cell per 8 m of a 512 m coast");
            Assert.That(result.Samples, Is.GreaterThan(0));
            Assert.That(g.Detail.SpacingAt(3f, 100f), Is.EqualTo(TerrainDetail.OneMetre), "a beach at 1 m");
            Assert.That(g.Detail.SpacingAt(100f, 100f), Is.EqualTo(0), "nothing far inland");
            Assert.That(g.Detail.SpacingAt(300f, 300f), Is.EqualTo(0));
            Assert.That(g.Detail.ResidualAt(3f + ShoreDetail.StripMetres + ShoreDetail.TaperMetres + 8f, 100f), Is.EqualTo(0f));
            Assert.That(g.Detail.TilesX * g.Detail.TilesZ, Is.GreaterThan(g.Detail.TileCount * 4), "only the tiles along the coast");
        }

        [Test]
        public void TheBankStandsClearOfTheWaterAtItsProfile()
        {
            Ground g = Coast((x, z) => ShoreKind.Urban);
            ShoreDetail.Build(g.Detail, g);
            ShoreDetail.Profile urban = ShoreDetail.ProfileFor(ShoreKind.Urban);
            for (float z = 4f; z < 500f; z += 37f)
            {
                // The waterline stays where the cells put it, x = 3; a metre inland the edge is a metre clear of the sea.
                Assert.That(g.HeightAt(4f, z), Is.GreaterThanOrEqualTo(g.Sea + urban.Slope * 1f - 1e-3f), "z " + z);
                Assert.That(g.HeightAt(2f, z), Is.LessThanOrEqualTo(g.Sea - urban.Slope * 1f + 1e-3f), "z " + z);
                Assert.That(g.HeightAt(7f, z), Is.EqualTo(g.Sea + urban.Rise).Within(1e-3f), "the top of the edge");
                Assert.That(g.HeightAt(40f, z), Is.EqualTo(g.Coarse(40f, z)), "beyond the strip, the cells' ground");
            }
        }

        [Test]
        public void RockyAndWoodedBanksAreAtTwoMetres()
        {
            Ground g = Coast((x, z) => z < 256f ? ShoreKind.Rocky : ShoreKind.Wooded);
            ShoreDetail.Build(g.Detail, g);
            Assert.That(g.Detail.SpacingAt(3f, 100f), Is.EqualTo(TerrainDetail.TwoMetres));
            Assert.That(g.Detail.SpacingAt(3f, 400f), Is.EqualTo(TerrainDetail.TwoMetres));
            Assert.That(g.Detail.FinestSpacingIn(0f, 0f, 512f, 512f), Is.EqualTo(TerrainDetail.TwoMetres));
            Assert.That(ShoreDetail.SpacingFor(ShoreKind.Beach), Is.EqualTo(TerrainDetail.OneMetre));
            Assert.That(ShoreDetail.SpacingFor(ShoreKind.Urban), Is.EqualTo(TerrainDetail.OneMetre));
        }

        [Test]
        public void TheKindComesFromTheLandBesideTheWater()
        {
            // The cover is urban on the sea too: the water side takes the land's kind, so a beach stays a beach to the bed.
            Ground g = Coast((x, z) => x > 3f ? ShoreKind.Beach : ShoreKind.Urban);
            ShoreDetail.Build(g.Detail, g);
            ShoreDetail.Profile beach = ShoreDetail.ProfileFor(ShoreKind.Beach);
            Assert.That(g.HeightAt(1f, 200f), Is.EqualTo(g.Coarse(1f, 200f)).Within(1e-3f), "the cells' bed is already deeper than a beach's");
            Assert.That(g.HeightAt(5f, 200f), Is.EqualTo(g.Coarse(5f, 200f)).Within(1e-3f), "and its land already higher");
            Assert.That(beach.Slope, Is.LessThan(1f / 8f));
        }

        [Test]
        public void ADryOrDrownedMapGetsNothing()
        {
            var dry = new Ground(0f, 0f, 300f, 300f, 8f, (x, z) => 5f);
            ShoreDetail.Build(dry.Detail, dry);
            Assert.That(dry.Detail.TileCount, Is.EqualTo(0));
            var sea = new Ground(0f, 0f, 300f, 300f, 8f, (x, z) => -5f);
            ShoreDetail.Build(sea.Detail, sea);
            Assert.That(sea.Detail.TileCount, Is.EqualTo(0));
        }

        [Test]
        public void ALakeAcrossWindowsIsTheSameEveryTimeAndHasNoSteps()
        {
            // A round lake 150 m across, centred on a corner of the pass's 256 m windows, on a 4 m map, on flat land.
            static float Lake(float x, float z) =>
                Math.Max(-2f, Math.Min(0.3f, ((float)Math.Sqrt((x - 256f) * (x - 256f) + (z - 256f) * (z - 256f)) - 75f) / 40f));
            byte[] Saved()
            {
                var g = new Ground(0f, 0f, 512f, 512f, 4f, Lake);
                g.Cover = (x, z) => x < 256f ? ShoreKind.Beach : ShoreKind.Rocky;
                ShoreDetail.Build(g.Detail, g);
                using var stream = new MemoryStream();
                using (var writer = new BinaryWriter(stream)) g.Detail.Write(writer);
                return stream.ToArray();
            }

            byte[] first = Saved();
            Assert.That(first.Length, Is.GreaterThan(100));
            Assert.That(Saved(), Is.EqualTo(first), "deterministic");

            var lake = new Ground(0f, 0f, 512f, 512f, 4f, Lake) { Cover = (x, z) => x < 256f ? ShoreKind.Beach : ShoreKind.Rocky };
            ShoreDetail.Build(lake.Detail, lake);
            Assert.That(lake.Detail.SpacingAt(256f - 75f, 256f), Is.EqualTo(TerrainDetail.OneMetre), "the beach side");
            Assert.That(lake.Detail.SpacingAt(256f + 75f, 256f), Is.EqualTo(TerrainDetail.TwoMetres), "the rocky side");
            // Across both shores, and along the north shore over a window's edge (x = 256): the residual changes
            // smoothly, with no step between blocks or windows.
            foreach (float z in new[] { 256f, 331f })
            {
                float last = lake.Detail.ResidualAt(150f, z);
                for (float x = 150.25f; x < 362f; x += 0.25f)
                {
                    float r = lake.Detail.ResidualAt(x, z);
                    Assert.That(Math.Abs(r - last), Is.LessThan(0.2f), "x " + x + ", z " + z);
                    last = r;
                }
            }
        }
    }
}
