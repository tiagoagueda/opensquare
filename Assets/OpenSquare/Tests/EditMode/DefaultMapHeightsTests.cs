using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.UI;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The default generated map does not drift (issue #892): with no layout
    /// chosen, the generator gives exactly the ground it gave before layouts.
    /// The reference below is the wave 3 generator (1443942a), copied
    /// unchanged and run in the same runtime with the same Unity.Mathematics,
    /// so any change to the formula for a map with no layout fails here. The
    /// in-game checks build at fixed points on this map (seed 2026, 8 km).
    /// </summary>
    public class DefaultMapHeightsTests
    {
        [Test]
        public void TheDefaultMapHasTheHeightsItHadBeforeLayouts()
        {
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            foreach (uint seed in new uint[] { 2026, 1, 85638 })
            {
                ProceduralSettings s = ProceduralSettings.Default(seed);
                Assert.That(s.Layout, Is.EqualTo(MapLayout.Any));
                using var source = new ProceduralHeightSource(s);
                for (int j = 0; j < 25; j++)
                for (int i = 0; i < 25; i++)
                {
                    var at = new float2((i + 0.5f) / 25f * d.Width - d.HalfWidth, (j + 0.5f) / 25f * d.Length - d.HalfLength);
                    float before = d.SeaLevel + Wave3.Height(s, at);
                    Assert.That(source.HeightAt(d, at), Is.EqualTo(before), $"seed {seed} at {at}");
                    Assert.That(float.IsNaN(source.WaterSurfaceAt(d, at)), Is.EqualTo(before >= d.SeaLevel), $"seed {seed}: water at {at}");
                }

                Assert.That(source.RiverLines(d), Is.Empty);
                Assert.That(source.WaterFor(d), Is.Null, "the sea alone, as before");
            }
        }

        [Test]
        public void TheDefaultMapsTilesAreTheGroundItHadBeforeLayouts()
        {
            // The tiles come from the Burst job: the same formula. Burst and Mono round floats
            // differently, and the domain warp magnifies that to some cm (12 cm seen on CI), so this
            // checks the tiles follow the formula within 0.5 m; a change to the formula moves the
            // ground by metres. The managed test above pins the formula exactly.
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            ProceduralSettings s = ProceduralSettings.Default(2026);
            using var map = new TerrainMap(d, new ProceduralHeightSource(s));
            float[] heights = map.GetBaseTile(0, 0, 0).Heights;
            float worst = 0f;
            float2 worstAt = default;
            for (int k = 0; k < heights.Length; k += 7)
            {
                float2 at = d.Min + new float2(k & HeightTile.Mask, k >> HeightTile.Shift) * d.CellSize;
                float off = math.abs(heights[k] - (d.SeaLevel + Wave3.Height(s, at)));
                if (off > worst) { worst = off; worstAt = at; }
            }

            Assert.That(worst, Is.LessThan(0.5f), $"worst at {worstAt}");
        }

        [Test]
        public void TheTilesAreNeverSoFarBelowTheManagedHeightThatTheRoadSearchsDryGroundIsWet()
        {
            // The two paths round apart (#1630: 92 cm seen on seed 99, sea 0.3, 12 km, 16 m cells). The road to the
            // outside is searched on the managed heights, DryHeight above the sea; this measures what the tiles do.
            MapDefinition d = MapDefinition.Create(12000f, 12000f, 16f);
            ProceduralSettings s = ProceduralSettings.Default(99);
            s.SeaShare = 0.3f;
            var source = new ProceduralHeightSource(s);
            using var map = new TerrainMap(d, source);
            double sum = 0, lowest = 0;
            int count = 0;
            float2 lowestAt = default;
            for (int z = 0; z < d.SamplesZ; z += 9)
            {
                for (int x = 0; x < d.SamplesX; x += 9)
                {
                    float2 at = d.Min + new float2(x, z) * d.CellSize;
                    float off = map.BaseHeightAt(at) - source.HeightAt(d, at);
                    sum += math.abs(off);
                    count++;
                    if (off < lowest) { lowest = off; lowestAt = at; }
                }
            }

            TestContext.WriteLine($"mean {sum / count:0.000} m, lowest tile {lowest:0.000} m at {lowestAt}");
            Assert.That(-lowest, Is.LessThan(OutsideRoadPlan.DryHeight - MapCreation.TileHeightMargin), $"at {lowestAt}");
        }

        /// <summary>The generator before layouts (1443942a), unchanged: do not edit.</summary>
        static class Wave3
        {
            public static float Height(in ProceduralSettings s, float2 xz)
            {
                uint h = math.hash(new uint2(s.Seed, 0x7E44A1u));
                float2 offset = new float2(h & 0xFFFF, h >> 16) * 0.37f;
                float2 p = xz / math.max(s.FeatureSize, 1f) + offset;
                float2 warp = new float2(Fbm(p * 0.5f + 11.7f, 3), Fbm(p * 0.5f - 23.1f, 3)) * 0.7f;
                float2 q = p + warp;

                float continent = Fbm(q * 0.22f + 3.3f, 4);
                float seaBias = math.lerp(0.45f, -0.45f, math.saturate(s.SeaShare));
                float land = math.smoothstep(-0.08f, 0.12f, continent + seaBias);

                float plains = (Fbm(q * 0.8f, 4) * 0.5f + 0.5f) * s.HillHeight * 0.4f;
                float hills = math.max(0f, Fbm(q * 1.7f + 5.1f, 5)) * s.HillHeight;
                float mountainMask = math.smoothstep(0.15f, 0.55f, Fbm(q * 0.13f - 7.7f, 3) + (continent + seaBias) * 0.3f);
                float ridges = Ridged(q * 0.9f + 1.9f, 5) * s.MountainHeight * mountainMask;

                float coast = 2f + math.saturate((continent + seaBias) * 4f) * 8f;
                float landHeight = coast + plains + hills * (0.3f + mountainMask) + ridges;
                float seaFloor = -5f - math.saturate(-(continent + seaBias) * 3f) * 60f;

                return math.lerp(seaFloor, landHeight, land);
            }

            static float Fbm(float2 p, int octaves)
            {
                float sum = 0f, amplitude = 0.5f, norm = 0f;
                for (int o = 0; o < octaves; o++)
                {
                    sum += noise.snoise(p) * amplitude;
                    norm += amplitude;
                    p = p * 2.03f + 17.17f;
                    amplitude *= 0.5f;
                }

                return sum / norm;
            }

            static float Ridged(float2 p, int octaves)
            {
                float sum = 0f, amplitude = 0.5f, norm = 0f, weight = 1f;
                for (int o = 0; o < octaves; o++)
                {
                    float n = 1f - math.abs(noise.snoise(p));
                    n *= n * weight;
                    weight = math.saturate(n * 1.5f);
                    sum += n * amplitude;
                    norm += amplitude;
                    p = p * 2.07f + 9.31f;
                    amplitude *= 0.5f;
                }

                return sum / norm;
            }
        }

        [Test]
        public void AFreshMachineStartsWithTheDefaultGround()
        {
            ProceduralSettings fresh = MapLayoutSpec.Clean(new UserSettings().LastGround);
            ProceduralSettings expected = ProceduralSettings.Default(fresh.Seed);
            Assert.That(fresh.Layout, Is.EqualTo(MapLayout.Any));
            Assert.That(fresh.SeaShare, Is.EqualTo(expected.SeaShare));
            Assert.That(fresh.HillHeight, Is.EqualTo(expected.HillHeight));
            Assert.That(fresh.MountainHeight, Is.EqualTo(expected.MountainHeight));
            Assert.That(fresh.FeatureSize, Is.EqualTo(expected.FeatureSize));
        }
    }
}
