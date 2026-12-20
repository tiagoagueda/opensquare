using NUnit.Framework;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Many road beds graded at once (#1238, <see cref="Terraformer.GradeBeds"/>) give the ground that grading them one
    /// after the other gives, within its tolerance, and commit the map once.
    /// </summary>
    public class GradeBedsTests
    {
        /// <summary>A hillside rising 1 m in 10 to the north, with a bump.</summary>
        sealed class Hill : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    float x = map.Min.x + math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1) * map.CellSize;
                    float z = map.Min.y + math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + z * 0.1f + 3f * math.exp(-math.lengthsq(new float2(x - 30f, z - 20f)) / 400f);
                }
            }

            public void Dispose()
            {
            }
        }

        static KeptBeds.Strip Strip(float3 a, float3 b, float half)
        {
            const int n = 41;
            var strip = new KeptBeds.Strip { X = new float[n], Y = new float[n], Z = new float[n], HalfWidth = half };
            for (int k = 0; k < n; k++)
            {
                float3 p = math.lerp(a, b, k / (n - 1f));
                strip.X[k] = p.x;
                strip.Y[k] = p.y;
                strip.Z[k] = p.z;
            }

            return strip;
        }

        static Terraformer.Bed[] Beds()
        {
            // A carriageway across the hill on a level, and a slip road beside it climbing away: their slopes meet.
            KeptBeds.Strip main = Strip(new float3(-150f, 22f, 0f), new float3(150f, 22f, 10f), 7f);
            KeptBeds.Strip link = Strip(new float3(-60f, 22f, 16f), new float3(120f, 30f, 40f), 4f);
            var beds = new Terraformer.Bed[2];
            KeptBeds.Strip[] strips = { main, link };
            for (int b = 0; b < 2; b++)
            {
                var keep = new KeptBeds(strips[b], Terraformer.MaxEmbankmentWidth);
                keep.Add(strips[1 - b]);
                var line = new float3[strips[b].X.Length];
                for (int k = 0; k < line.Length; k++) line[k] = new float3(strips[b].X[k], strips[b].Y[k], strips[b].Z[k]);
                beds[b] = new Terraformer.Bed { Line = line, HalfWidth = strips[b].HalfWidth, Keep = keep };
            }

            return beds;
        }

        [Test]
        public void TheBedsAtOnceGiveTheGroundOfOneAfterTheOther()
        {
            var one = new TerrainMap(MapDefinition.Create(1024f, 1024f, 8f), new Hill());
            var once = new TerrainMap(MapDefinition.Create(1024f, 1024f, 8f), new Hill());
            foreach (Terraformer.Bed bed in Beds()) Terraformer.GradeRoadBed(one, bed.Line, null, 0f, bed.HalfWidth, TerraformContext.ScenarioEditor, keep: bed.Keep);
            uint revision = once.DeltaRevision;
            Assert.That(Terraformer.GradeBeds(once, Beds()), Is.True);
            Assert.That(once.DeltaRevision, Is.EqualTo(revision + 1), "committed once");

            float worst = 0f;
            int off = 0, samples = 0;
            for (float z = -60f; z <= 100f; z += 0.5f)
            {
                for (float x = -210f; x <= 210f; x += 0.5f)
                {
                    var p = new float2(x, z);
                    float a = one.HeightAt(p), b = once.HeightAt(p);
                    worst = math.max(worst, math.abs(a - b));
                    if (math.abs(a - b) > Terraformer.BedTolerance) off++;
                    samples++;
                }
            }

            Assert.That(worst, Is.LessThan(0.5f), "nowhere far off: where a block is finer the one after the other way, as an earlier bed left it");
            Assert.That(off, Is.LessThan(samples / 200), "within the tolerance nearly everywhere");
            Assert.That(once.HeightAt(new float2(0f, 5f)), Is.EqualTo(22f).Within(0.05f), "the carriageway's bed is level");
            Assert.That(once.HeightAt(new float2(30f, 26f)), Is.EqualTo(one.HeightAt(new float2(30f, 26f))).Within(0.05f), "the slip road's too");
            TestContext.WriteLine($"largest difference {worst:0.000} m, {off} of {samples} samples off by more than {Terraformer.BedTolerance} m");
        }
    }
}
