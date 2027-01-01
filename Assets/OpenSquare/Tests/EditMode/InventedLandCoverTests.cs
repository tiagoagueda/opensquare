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
                // Expectation changed with the reserves (#956): their natural land is planned Protected.
                Assert.That(counts[(int)LandUse.Natural] + counts[(int)LandUse.Protected] + counts[(int)LandUse.Unplanned], Is.EqualTo(n), "nothing else");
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
            Assert.That(cc[(int)LandUse.Natural] + cc[(int)LandUse.Protected], Is.GreaterThan(ca[(int)LandUse.Natural] + ca[(int)LandUse.Protected]));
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

        // Big enough for reserves well away from the middle, where the town grows.
        // The shores of a new map read its cover before the climate was set, so its woods were the default climate's until it was saved and opened (#1822).
        [Test]
        [Category(TestCategories.Slow)]
        public void ANewMapHasTheWoodsOfItsClimateAtOnceAndWhenOpened()
        {
            ProceduralSettings s = ProceduralSettings.Fresh(2026);
            using TerrainMap made = OpenSquare.UI.MapCreation.Generate(4000f, 4000f, 8f, s, "desert"), mild = OpenSquare.UI.MapCreation.Generate(4000f, 4000f, 8f, s, "temperate");
            using TerrainMap opened = MapStorage.FromDescription(MapStorage.Describe(made, "Desert"), null, out _);
            int[] a = Count(made, out _), b = Count(opened, out _), c = Count(mild, out _);
            Assert.That(b, Is.EqualTo(a), "as it was made");
            Assert.That(c, Is.Not.EqualTo(a), "another climate, other woods");
        }

        // Terraformed ground is written out without its generator, and the woods, reserves and cover with it (#1821).
        [Test]
        [Category(TestCategories.Slow)]
        public void AnExportedMapKeepsItsWoodsReservesAndCover()
        {
            ProceduralSettings s = ProceduralSettings.Fresh(11);
            s.Reserves = ReserveAmount.Many;
            using TerrainMap map = ProceduralHeightSource.NewMap(MapDefinition.Create(6000f, 6000f, 16f), s);
            map.SetDelta(100, 100, 3f);
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "os_invented_" + System.Guid.NewGuid().ToString("N"));
            try
            {
                MapStorage.WriteEdited(folder, map, "Exported", null);
                using TerrainMap opened = MapStorage.Load(folder, out _);
                Assert.That(opened.GeneratedCover, Is.Null, "tiles, no generator");
                Assert.That(opened.ImportedCover, Is.Not.Null);
                MapDefinition d = map.Definition;
                int natural = 0, reserve = 0;
                var kinds = new System.Collections.Generic.HashSet<LandCoverKind>();
                CategoryLayer plan = map.LandUsePlan;
                for (int j = 3; j < plan.CellsZ(0); j += 11)
                for (int i = 3; i < plan.CellsX(0); i += 11)
                {
                    float2 p = plan.CellPosition(0, i, j);
                    byte use = plan.At(p);
                    Assert.That(opened.LandUsePlan.At(p), Is.EqualTo(use), "plan at " + p);
                    Assert.That(ProtectedAreas.At(opened, p), Is.EqualTo(ProtectedAreas.At(map, p)), "reserves at " + p);
                    LandCoverKind kind = map.GeneratedCover.CoverAt(p.x, p.y);
                    Assert.That(LandCover.KindOf(opened.ImportedCover.At(p)), Is.EqualTo(kind), "cover at " + p);
                    Assert.That(TerrainMap.TreePlanAt(opened.LandUsePlan, opened.CoverForTrees, p), Is.EqualTo(TerrainMap.TreePlanAt(plan, map.CoverForTrees, p)), "trees at " + p);
                    kinds.Add(kind);
                    if (use == (byte)LandUse.Natural) natural++;
                    if (use == (byte)LandUse.Protected) reserve++;
                }

                Assert.That(natural, Is.GreaterThan(0));
                Assert.That(reserve, Is.GreaterThan(0));
                Assert.That(kinds.Count, Is.GreaterThan(2));
            }
            finally
            {
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            }
        }

        static TerrainMap NewBigMap(ProceduralSettings s) => ProceduralHeightSource.NewMap(MapDefinition.Create(12000f, 12000f, 16f), s);

        [Test]
        [Category(TestCategories.Slow)]
        public void AFewNatureReservesAreProtectedAsOnRealMaps()
        {
            ProceduralSettings fresh = ProceduralSettings.Fresh(2026);
            Assert.That(fresh.Reserves, Is.EqualTo(ReserveAmount.AFew), "on by default");
            using TerrainMap map = NewBigMap(fresh);
            MapDefinition d = map.Definition;
            float2 middle = (d.Min + d.Max) * 0.5f;
            float clear = LandCover.ReserveClearance(d.Width, d.Length);
            int reserve = 0, natural = 0;
            float2 inReserve = float.NaN;
            for (float z = d.Min.y + 40f; z < d.Max.y; z += 160f)
            for (float x = d.Min.x + 40f; x < d.Max.x; x += 160f)
            {
                var p = new float2(x, z);
                byte plan = map.LandUsePlan.At(p);
                bool nature = (ProtectedAreas.At(map, p) & ProtectedKind.Nature) != 0;
                Assert.That(nature, Is.EqualTo(plan == (byte)LandUse.Protected), $"the plan and the protected areas agree at {p}");
                if (plan == (byte)LandUse.Natural) natural++;
                if (plan != (byte)LandUse.Protected) continue;
                reserve++;
                Assert.That(math.distance(p, middle), Is.GreaterThanOrEqualTo(clear - 20f), "none where the town grows");
                inReserve = p;
            }

            Assert.That(reserve, Is.GreaterThan(0), "a few reserves");
            Assert.That(reserve, Is.LessThan(natural), "most natural land is not a reserve");
            Assert.That(ProtectedAreas.ZoneRefusal(map, "residential", inReserve), Is.Not.Null, "no zoning in a reserve");
            Assert.That(ProtectedAreas.BuildingRefusal(map, inReserve, ProtectedBuilding.PublicService, false), Is.Not.Null, "no service buildings");
            Assert.That(map.ProtectedCells.Overrides, Is.Empty, "the reserves from the seed are not saved");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ManyReservesProtectMoreAndNoneOrAMapMadeBeforeHasNone()
        {
            ProceduralSettings few = ProceduralSettings.Fresh(11), many = few, none = few, before = ProceduralSettings.Default(11);
            many.Reserves = ReserveAmount.Many;
            none.Reserves = ReserveAmount.None;
            before.Woods = WoodsAmount.Some; // a map made before the reserves, with woods
            int Reserves(ProceduralSettings s)
            {
                using TerrainMap map = NewBigMap(s);
                MapDefinition d = map.Definition;
                int n = 0;
                for (float z = d.Min.y + 40f; z < d.Max.y; z += 160f)
                for (float x = d.Min.x + 40f; x < d.Max.x; x += 160f)
                {
                    var p = new float2(x, z);
                    if ((ProtectedAreas.At(map, p) & ProtectedKind.Nature) != 0) n++;
                    if (map.LandUsePlan.At(p) == (byte)LandUse.Protected) n++;
                }

                return n;
            }

            int f = Reserves(few);
            Assert.That(Reserves(many), Is.GreaterThan(f));
            Assert.That(Reserves(none), Is.EqualTo(0));
            Assert.That(Reserves(before), Is.EqualTo(0), "maps made before keep no reserves");
        }
    }
}
