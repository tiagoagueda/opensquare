using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.UI;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The default generated map does not drift (issue #892): with no layout
    /// chosen, seed 2026 on the default 8 km map gives the heights the
    /// generator gave before layouts (computed from the wave 3 code,
    /// 1443942a). The in-game checks build at fixed points on this map.
    /// </summary>
    public class DefaultMapHeightsTests
    {
        static readonly (float x, float z, float height)[] Pinned =
        {
            (0f, 0f, -1.9350076f),
            (846f, 1184f, 39.59178f),
            (1000f, -1500f, -34.420113f),
            (-2500f, 2000f, -17.123213f),
            (3118f, -1259f, -49.131298f),
            (-3900f, -3900f, -45.56238f),
        };

        [Test]
        public void TheDefaultMapHasTheHeightsItHadBeforeLayouts()
        {
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            ProceduralSettings s = ProceduralSettings.Default(2026);
            Assert.That(s.Layout, Is.EqualTo(MapLayout.Any));
            using var source = new ProceduralHeightSource(s);
            foreach ((float x, float z, float height) in Pinned)
            {
                Assert.That(source.HeightAt(d, new float2(x, z)), Is.EqualTo(height).Within(1e-3f), $"at ({x}, {z})");
                Assert.That(float.IsNaN(source.WaterSurfaceAt(d, new float2(x, z))), Is.EqualTo(height >= 0f), $"water at ({x}, {z})");
            }

            Assert.That(source.RiverLines(d), Is.Empty);
            Assert.That(source.WaterFor(d), Is.Null, "the sea alone, as before");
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
