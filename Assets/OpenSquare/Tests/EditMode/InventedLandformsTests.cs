using System;
using NUnit.Framework;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Terrain.Layers;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Invented maps with the landforms of their climate and rock (issue #961): their ground, water, geology, cover and
    /// map.json together. The shapes alone are tested in .NET (<see cref="LandformsTests"/>).
    /// </summary>
    public class InventedLandformsTests
    {
        static MapDefinition Map => MapDefinition.Create(12000f, 12000f, 16f);

        // Shapes with the shipped files' numbers, on any rock, so the test does not hang on where a seed puts its rock.
        static LandformSet Desert => new LandformSet
        {
            Forms = new[]
            {
                new Landform { Id = "dunes", Form = LandformForm.Dunes, Share = 0.6f, Size = 220f, Height = 14f },
                new Landform { Id = "wadis", Form = LandformForm.Wadis },
                new Landform { Id = "salt-flats", Form = LandformForm.SaltFlats, Share = 1f, Size = 900f, Height = 9f },
            },
            Annual = 26f, Warmest = 36f, Rain = 100f, StationHeight = 600f, WindX = 1f,
        };

        static ProceduralSettings Settings(uint seed)
        {
            ProceduralSettings s = ProceduralSettings.Fresh(seed);
            s.SeaShare = 0.3f;
            return s;
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ADesertHasDunesPansAndDryBeds()
        {
            int dry = 0, sand = 0, salt = 0;
            foreach (uint seed in new uint[] { 2026, 7, 99 })
            {
                using TerrainMap map = ProceduralHeightSource.NewMap(Map, Settings(seed), Desert);
                Assert.That(map.Landforms, Is.Not.Null);
                foreach (WaterLine line in map.WaterLines)
                {
                    if (!line.IsDry) continue;
                    dry++;
                    float2 mid = line.Points[line.Points.Length / 2];
                    Assert.That(float.IsNaN(map.WaterSurfaceAt(mid)) || map.WaterSurfaceAt(mid) <= map.Definition.SeaLevel + 0.1f, Is.True, $"seed {seed}: no water in a dry bed at {mid}");
                }

                MapDefinition d = map.Definition;
                for (float z = d.Min.y + 100f; z < d.Max.y; z += 200f)
                for (float x = d.Min.x + 100f; x < d.Max.x; x += 200f)
                {
                    GeologyUnit unit = map.GeologyGenerator.UnitAt(x, z);
                    if (unit == GeologyUnit.DuneSand) sand++;
                    if (unit == GeologyUnit.SaltFlat) salt++;
                    Assert.That((GeologyUnit)map.Geology.At(new float2(x, z)), Is.Not.EqualTo(GeologyUnit.Unknown));
                }
            }

            Assert.That(dry, Is.GreaterThan(0), "dry river beds");
            Assert.That(sand, Is.GreaterThan(50), "dunes");
            Assert.That(salt, Is.GreaterThan(0), "salt flats");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheDunesOfANewDesertHoldNoTreesAndThoseOfAnOldOneKeepThem()
        {
            // Issue #1651. The map.json of a map made before says nothing of it.
            using TerrainMap old = ProceduralHeightSource.NewMap(Map, Settings(2026), Desert);
            string before = MapStorage.Describe(old, "Dry").Replace("\"TreelessGround\": false", "\"Unknown\": false");
            Assert.That(before, Does.Not.Contain("TreelessGround"));
            using TerrainMap oldLoaded = MapStorage.FromDescription(before, null, out _);
            Assert.That(old.CoverForTrees, Is.Null);
            Assert.That(oldLoaded.CoverForTrees, Is.Null, "a game saved before keeps its stands");

            LandformSet desert = Desert;
            desert.TreelessGround = true;
            using TerrainMap made = ProceduralHeightSource.NewMap(Map, Settings(2026), desert);
            string json = MapStorage.Describe(made, "Dry");
            ProceduralSettings released = Settings(2026);
            released.Shape = 3;
            using TerrainMap madeBefore = ProceduralHeightSource.NewMap(Map, released, desert);
            Assert.That(MapStorage.Describe(madeBefore, "Dry"), Does.Contain("\"Version\": 5"), "no new version for the trees: a game from before still opens it");
            using TerrainMap loaded = MapStorage.FromDescription(json, null, out _);
            Assert.That(made.ImportedCover, Is.Null);
            foreach (TerrainMap map in new[] { made, loaded }) Assert.That(map.AllLayers, Has.None.SameAs(map.CoverForTrees), "worked out, never saved");

            MapDefinition d = Map;
            int bare = 0, natural = 0, differs = 0, n = 0;
            for (float z = d.Min.y + 32f; z < d.Max.y; z += 64f)
            for (float x = d.Min.x + 32f; x < d.Max.x; x += 64f)
            {
                var at = new float2(x, z);
                byte plan = made.LandUsePlan.At(at), trees = TerrainMap.TreePlanAt(made.LandUsePlan, made.CoverForTrees, at);
                Assert.That(old.LandUsePlan.At(at), Is.EqualTo(plan), "the plan itself is the same");
                Assert.That(TerrainMap.TreePlanAt(old.LandUsePlan, old.CoverForTrees, at), Is.EqualTo(plan));
                Assert.That(TerrainMap.TreePlanAt(loaded.LandUsePlan, loaded.CoverForTrees, at), Is.EqualTo(trees), "the same on every machine that opens it");
                if (plan != (byte)LandUse.Natural && plan != (byte)LandUse.Protected) continue;
                n++;
                if (trees == 0) bare++;
                else natural++;
                // The plan's cells are 32 m here: compare with what is drawn at the cell's own middle.
                CategoryLayer layer = made.CoverForTrees;
                int2 cell = layer.Grid.CellAt(at, 0);
                float2 mid = layer.CellPosition(0, cell.x, cell.y);
                LandCoverKind drawn = made.GeneratedCover.CoverAt(mid.x, mid.y);
                if ((drawn == LandCoverKind.Sand || drawn == LandCoverKind.Salt) != (trees == 0)) differs++;
            }

            // Read without the plan, its tiles are worked out on their own: the same cells.
            using TerrainMap alone = MapStorage.FromDescription(json, null, out _);
            for (float z = d.Min.y + 40f; z < d.Max.y; z += 150f)
            for (float x = d.Min.x + 40f; x < d.Max.x; x += 150f)
                Assert.That(alone.CoverForTrees.At(new float2(x, z)), Is.EqualTo(made.CoverForTrees.At(new float2(x, z))));

            Assert.That(bare, Is.GreaterThan(50), "dunes and pans");
            Assert.That(natural, Is.GreaterThan(0), "the rest of the natural land may be wooded");
            Assert.That(differs, Is.EqualTo(0), $"of {n} stands: bare where the ground is drawn as sand or salt, and only there");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void WithoutLandformsTheMapIsAsBefore()
        {
            ProceduralSettings on = Settings(7), off = on;
            off.Landforms = LandformsChoice.Off;
            using TerrainMap none = ProceduralHeightSource.NewMap(Map, on), switchedOff = ProceduralHeightSource.NewMap(Map, off, Desert), shaped = ProceduralHeightSource.NewMap(Map, on, Desert);
            Assert.That(none.Landforms, Is.Null);
            Assert.That(switchedOff.Landforms, Is.Null, "off: whatever the climate offers");
            int differs = 0;
            MapDefinition d = Map;
            for (float z = d.Min.y; z < d.Max.y; z += 170f)
            for (float x = d.Min.x; x < d.Max.x; x += 170f)
            {
                var at = new float2(x, z);
                Assert.That(switchedOff.BaseHeightAt(at), Is.EqualTo(none.BaseHeightAt(at)));
                if (math.abs(shaped.BaseHeightAt(at) - none.BaseHeightAt(at)) > 0.5f) differs++;
            }

            Assert.That(differs, Is.GreaterThan(100));
            Assert.That(switchedOff.WaterLines.Count, Is.EqualTo(none.WaterLines.Count));
            Assert.That(shaped.BaseHeightAt((d.Min + d.Max) * 0.5f), Is.EqualTo(none.BaseHeightAt((d.Min + d.Max) * 0.5f)).Within(6f), "the middle, where the town starts, is much as it was");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void MapJsonKeepsTheLandforms()
        {
            using TerrainMap map = ProceduralHeightSource.NewMap(Map, Settings(31), Desert);
            string json = MapStorage.Describe(map, "Dry");
            Assert.That(json, Does.Contain("\"Version\": 6"), "a game from before would make other ground, so it refuses the map");
            using TerrainMap loaded = MapStorage.FromDescription(json, null, out _);
            LandformSet back = ((ProceduralHeightSource)loaded.Source).Landforms;
            Assert.That(back.Forms.Length, Is.EqualTo(3));
            MapDefinition d = Map;
            for (float z = d.Min.y; z < d.Max.y; z += 330f)
            for (float x = d.Min.x; x < d.Max.x; x += 330f)
                Assert.That(loaded.BaseHeightAt(new float2(x, z)), Is.EqualTo(map.BaseHeightAt(new float2(x, z))), "the same ground, whatever the packages say now");
            Assert.That(MapStorage.Describe(loaded, "Dry"), Is.EqualTo(json));

            // Up to generator 3 the landforms alone say so (issue #1822).
            ProceduralSettings released = Settings(31);
            released.Shape = 3;
            using TerrainMap before = ProceduralHeightSource.NewMap(Map, released, Desert);
            Assert.That(MapStorage.Describe(before, "Dry"), Does.Contain("\"Version\": 5"));
            using TerrainMap plain = ProceduralHeightSource.NewMap(Map, released);
            Assert.That(MapStorage.Describe(plain, "Plain"), Does.Contain("\"Version\": 4"), "none fitted: as version 4");
        }

        [Test]
        public void ThePreviewAndTheTilesShowTheSameGround()
        {
            // The noise itself comes out a little different in the tiles' Burst job and in managed code: the landforms may add nothing to that.
            var source = new ProceduralHeightSource(Settings(99), Desert);
            var plain = new ProceduralHeightSource(Settings(99));
            MapDefinition d = Map;
            using TerrainMap map = new TerrainMap(d, source), bare = new TerrainMap(d, plain);
            for (float t = 0.1f; t < 0.95f; t += 0.02f)
            {
                float2 at = math.round((d.Min + (d.Max - d.Min) * new float2(t, 1f - t)) / d.CellSize) * d.CellSize;
                float already = math.abs(bare.BaseHeightAt(at) - plain.HeightAt(d, at));
                Assert.That(already, Is.LessThan(1f), $"without landforms, at {at}");
                Assert.That(map.BaseHeightAt(at), Is.EqualTo(source.HeightAt(d, at)).Within(already + 0.05f), $"at {at}");
            }
        }
    }
}
