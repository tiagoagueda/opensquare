using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Invented maps that start with woods, heath, wetland and rock in their land-use plan (issue #956), on real
    /// ground. The rules alone are tested in .NET (<see cref="LandCoverTests"/>).
    /// </summary>
    public class InventedLandCoverTests
    {
        static TerrainMap NewMap(ProceduralSettings s) => ProceduralHeightSource.NewMap(MapDefinition.Create(4000f, 4000f, 8f), s);

        static int[] Count(TerrainMap map, out int samples)
        {
            var counts = new int[256];
            samples = 0;
            MapDefinition d = map.Definition;
            for (float z = d.Min.y + 20f; z < d.Max.y; z += 80f)
            for (float x = d.Min.x + 20f; x < d.Max.x; x += 80f)
            {
                counts[map.LandUsePlan.At(new float2(x, z))]++;
                samples++;
            }

            return counts;
        }

        [Test]
        public void ANewMapStartsWithNaturalLandAndAnOldOneBare()
        {
            ProceduralSettings fresh = ProceduralSettings.Fresh(2026);
            Assert.That(fresh.Woods, Is.EqualTo(WoodsAmount.Some));
            using (TerrainMap map = NewMap(fresh))
            {
                int[] counts = Count(map, out int n);
                Assert.That(counts[(int)LandUse.Natural], Is.GreaterThan(n / 20), "woods, heath and wetland in the plan");
                Assert.That(counts[(int)LandUse.Unplanned], Is.GreaterThan(n / 5), "open land left to plan");
                Assert.That(counts[(int)LandUse.Natural] + counts[(int)LandUse.Unplanned], Is.EqualTo(n), "nothing else");
            }

            using (TerrainMap old = NewMap(ProceduralSettings.Default(2026)))
            {
                int[] counts = Count(old, out int n);
                Assert.That(counts[(int)LandUse.Unplanned], Is.EqualTo(n), "a map made before stays unplanned");
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void MuchWoodsMakesMoreNaturalLandAndTheSameSeedTheSamePlan()
        {
            ProceduralSettings some = ProceduralSettings.Fresh(7), much = some;
            much.Woods = WoodsAmount.Much;
            using TerrainMap a = NewMap(some), b = NewMap(some), c = NewMap(much);
            int[] ca = Count(a, out _), cb = Count(b, out _), cc = Count(c, out _);
            Assert.That(cb, Is.EqualTo(ca), "the same seed, the same plan");
            Assert.That(cc[(int)LandUse.Natural], Is.GreaterThan(ca[(int)LandUse.Natural]));
        }

        [Test]
        public void OnlyChangesToTheStartingPlanAreSaved()
        {
            using TerrainMap map = NewMap(ProceduralSettings.Fresh(2026));
            CategoryLayer plan = map.LandUsePlan;
            Assert.That(plan.Overrides, Is.Empty, "the plan from the seed is not saved");
            MapDefinition d = map.Definition;
            float2 centre = (d.Min + d.Max) * 0.5f;
            plan.Paint(centre, 100f, (byte)LandUse.Residential);
            Assert.That(plan.Overrides, Is.Not.Empty);
            Assert.That(plan.At(centre), Is.EqualTo((byte)LandUse.Residential), "the starter area or a player's plan clears the woods");
        }
    }
}
