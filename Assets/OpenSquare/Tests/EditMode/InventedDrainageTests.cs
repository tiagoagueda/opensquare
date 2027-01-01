using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.UI;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Default invented maps worn by water, with rivers and lakes where their water drains (issues #958, #959), and
    /// the New game page's terrain choices (issue #960), on real ground. The drainage alone is tested in .NET
    /// (<see cref="TerrainDrainageTests"/>).
    /// </summary>
    public class InventedDrainageTests
    {
        static readonly uint[] Seeds = { 2026, 1, 7, 99 }; // maps with land near the middle (85638 is nearly all sea)

        static MapDefinition Map => MapDefinition.Create(8000f, 8000f, 8f);

        // A river's water surface from its start to its end, over the pieces its line is cut into as it widens.
        static float[] Course(InventedRivers rivers, IReadOnlyList<WaterLine> lines, int river)
        {
            var surface = new List<float>();
            for (int i = 0; i < lines.Count; i++)
            {
                if (rivers.RiverOf(i) != river) continue;
                float[] piece = lines[i].Surface;
                for (int k = surface.Count == 0 ? 0 : 1; k < piece.Length; k++) surface.Add(piece[k]);
            }

            return surface.ToArray();
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void DefaultMapsGetRiversFromTheirDrainage()
        {
            MapDefinition d = Map;
            int withRivers = 0;
            foreach (uint seed in Seeds)
            {
                ProceduralSettings s = ProceduralSettings.Fresh(seed);
                Assert.That(s.Layout, Is.EqualTo(MapLayout.Any));
                using var source = new ProceduralHeightSource(s);
                TerrainDrainage drainage = source.DrainageFor(d);
                Assert.That(drainage, Is.Not.Null, $"seed {seed}: worn by water");
                if (source.RiverLines(d).Count == 0) continue;
                withRivers++;
                Assert.That(source.WaterFor(d), Is.InstanceOf<InventedWaterSource>(), $"seed {seed}: the rivers have water");
                foreach (WaterLine line in source.RiverLines(d))
                {
                    Assert.That(line.Kind, Is.EqualTo("river"));
                    Assert.That(line.Width, Is.GreaterThanOrEqualTo(MapLayouts.DrainageSourceWidth(s)));
                    Assert.That(line.Width, Is.LessThanOrEqualTo(MapLayouts.DrainageSourceWidth(s) * 4f + 1e-3f));
                    int mid = line.Points.Length / 2;
                    float2 middle = line.Points[mid];
                    float surface = source.WaterSurfaceAt(d, middle);
                    if (line.Width >= WaterFeatures.RibbonBelowWidth(d.CellSize))
                    {
                        Assert.That(float.IsNaN(surface), Is.False, $"seed {seed}: water along the river at {middle}");
                        Assert.That(source.HeightAt(d, middle), Is.LessThan(surface), $"seed {seed}: the bed lies under the water at {middle}");
                    }
                    else
                    {
                        // A narrow river is drawn as a ribbon over its bed, as a real map's streams are.
                        Assert.That(source.HeightAt(d, middle), Is.LessThan(line.Surface[mid] + 0.01f), $"seed {seed}: the bed lies under the ribbon at {middle}");
                    }
                }
            }

            Assert.That(withRivers, Is.GreaterThanOrEqualTo(Seeds.Length - 1), "most default maps have rivers");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void RiversNeverRiseDownstreamAndEndInTheirWater()
        {
            MapDefinition d = Map;
            foreach (uint seed in Seeds)
            {
                using var source = new ProceduralHeightSource(ProceduralSettings.Fresh(seed));
                TerrainDrainage drainage = source.DrainageFor(d);
                InventedRivers rivers = source.RiversFor(d);
                if (rivers == null) continue;
                IReadOnlyList<WaterLine> lines = source.RiverLines(d);
                for (int r = 0; r < drainage.Rivers.Count; r++)
                {
                    DrainageRiver river = drainage.Rivers[r];
                    float[] course = Course(rivers, lines, r);
                    string why = $"seed {seed}, river {r} ({river.End})";
                    Assert.That(course.Length, Is.GreaterThan(1), why);
                    for (int k = 1; k < course.Length; k++) Assert.That(course[k], Is.LessThanOrEqualTo(course[k - 1] + 1e-3f), $"{why}: never rises downstream");
                    Assert.That(course.Min(), Is.GreaterThanOrEqualTo(d.SeaLevel - 1e-3f), why);
                    switch (river.End)
                    {
                        case DrainageEnd.Sea:
                            Assert.That(course.Last(), Is.EqualTo(d.SeaLevel).Within(1e-3f), $"{why}: reaches the sea");
                            break;
                        case DrainageEnd.Lake:
                            Assert.That(course.Last(), Is.EqualTo(drainage.LakeLevels[river.Into]).Within(1e-3f), $"{why}: ends at the lake's level");
                            break;
                        case DrainageEnd.Joins:
                            float[] main = Course(rivers, lines, river.Into);
                            Assert.That(course.Last(), Is.GreaterThanOrEqualTo(main.Last() - 1e-3f), $"{why}: not below where the bigger river ends");
                            Assert.That(course.Last(), Is.LessThanOrEqualTo(main.First() + 1e-3f), $"{why}: not above where the bigger river starts");
                            break;
                    }

                    if (river.FromLake >= 0) Assert.That(course.First(), Is.LessThanOrEqualTo(drainage.LakeLevels[river.FromLake] + 1e-3f), $"{why}: no higher than the lake it leaves");
                }
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void LakesStandInTheirHollowsAtTheLevelTheySpillAt()
        {
            MapDefinition d = Map;
            int lakes = 0;
            foreach (uint seed in Seeds)
            foreach (float water in new[] { 0.25f, 0.8f })
            {
                ProceduralSettings s = ProceduralSettings.Fresh(seed);
                s.SeaShare = water;
                using var source = new ProceduralHeightSource(s);
                TerrainDrainage drainage = source.DrainageFor(d);
                for (int lake = 0; lake < drainage.LakeLevels.Count; lake++)
                {
                    // The lake's deepest cell.
                    int deepest = -1;
                    for (int c = 0; c < drainage.LakeOf.Length; c++)
                    {
                        if (drainage.LakeOf[c] == lake && (deepest < 0 || drainage.Ground[c] < drainage.Ground[deepest])) deepest = c;
                    }

                    float2 at = d.Min + new float2(deepest % drainage.Width, deepest / drainage.Width) * drainage.Cell;
                    if (math.any(at > d.Max)) continue;
                    lakes++;
                    float level = drainage.LakeLevels[lake];
                    Assert.That(level, Is.GreaterThan(d.SeaLevel), $"seed {seed}: a lake above the sea");
                    Assert.That(source.HeightAt(d, at), Is.LessThan(level), $"seed {seed}: the lake's bed at {at}");
                    Assert.That(source.WaterSurfaceAt(d, at), Is.EqualTo(level).Within(1e-3f), $"seed {seed}: water at the lake's level at {at}");
                }
            }

            Assert.That(lakes, Is.GreaterThan(0), "some of the maps tried have lakes in their hollows");
        }

        [Test]
        public void TheSameSeedMakesTheSameWater()
        {
            MapDefinition d = Map;
            using var a = new ProceduralHeightSource(ProceduralSettings.Fresh(2026));
            using var b = new ProceduralHeightSource(ProceduralSettings.Fresh(2026));
            Assert.That(b.DrainageFor(d).Ground, Is.EqualTo(a.DrainageFor(d).Ground));
            Assert.That(b.DrainageFor(d).LakeLevels, Is.EqualTo(a.DrainageFor(d).LakeLevels));
            IReadOnlyList<WaterLine> la = a.RiverLines(d), lb = b.RiverLines(d);
            Assert.That(lb.Count, Is.EqualTo(la.Count));
            for (int i = 0; i < la.Count; i++)
            {
                Assert.That(lb[i].Points, Is.EqualTo(la[i].Points));
                Assert.That(lb[i].Surface, Is.EqualTo(la[i].Surface));
                Assert.That(lb[i].Width, Is.EqualTo(la[i].Width));
            }

            for (int k = 0; k < 50; k++)
            {
                var at = new float2(-3900f + k * 157f, 3800f - k * 151f);
                Assert.That(b.HeightAt(d, at), Is.EqualTo(a.HeightAt(d, at)));
            }
        }

        [Test]
        public void OldMapsAndMapsLaidOutBySideBeforeShapeThreeAreNotWorn()
        {
            MapDefinition d = Map;
            using var old = new ProceduralHeightSource(ProceduralSettings.Default(2026));
            Assert.That(old.DrainageFor(d), Is.Null, "a map made before keeps its ground");
            ProceduralSettings sides = ProceduralSettings.Fresh(2026);
            sides.Shape = 2; // laid out by side before #958's side drainage
            sides.Layout = MapLayout.Sides;
            sides.West = SideKind.Sea;
            using var laid = new ProceduralHeightSource(sides);
            Assert.That(laid.DrainageFor(d), Is.Null, "a map laid out by side before shape 3 keeps its own rivers");
            ProceduralSettings before = ProceduralSettings.Default(2026);
            before.Layout = MapLayout.Sides;
            before.West = SideKind.Sea;
            using var plain = new ProceduralHeightSource(before);
            var at = new float2(1234f, -567f);
            Assert.That(laid.HeightAt(d, at), Is.EqualTo(plain.HeightAt(d, at)));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheRoadToTheOutsideIsFoundAndTheStarterAreaIsDry()
        {
            MapDefinition d = Map;
            foreach (uint seed in Seeds)
            {
                using var source = new ProceduralHeightSource(ProceduralSettings.Fresh(seed));
                Func<double, double, double> ground = MapCreation.GroundForRoad(source, d);
                OutsideRoadPlan plan = OutsideRoadPlan.Find(d.Width, d.Length, ground);
                Assert.That(plan, Is.Not.Null, $"seed {seed}");
                (double X, double Z) start = plan.Points[0], end = plan.Points[plan.Points.Count - 1];
                Assert.That(ground(start.X, start.Z), Is.GreaterThanOrEqualTo(OutsideRoadPlan.DryHeight), $"seed {seed}: the road starts on dry land");
                Assert.That(ground(end.X, end.Z), Is.GreaterThanOrEqualTo(OutsideRoadPlan.DryHeight), $"seed {seed}: the road ends on dry land");
                for (int i = 1; i < plan.Points.Count; i++)
                {
                    if (plan.IsBridged(i)) continue;
                    (double X, double Z) a = plan.Points[i - 1], b = plan.Points[i];
                    for (int k = 0; k <= 8; k++)
                    {
                        double x = a.X + (b.X - a.X) * k / 8.0, z = a.Z + (b.Z - a.Z) * k / 8.0;
                        Assert.That(ground(x, z), Is.GreaterThan(0.0), $"seed {seed}: piece {i} on land or bridged, at ({x:0}, {z:0})");
                    }
                }

                foreach (OutsideRoadPlan.StarterPatch patch in plan.StarterArea(d.Width, d.Length, ground))
                foreach ((double x, double z) in patch.Centres)
                {
                    Assert.That(ground(x, z), Is.GreaterThanOrEqualTo(OutsideRoadPlan.DryHeight), $"seed {seed}: the starter area's {patch.Use} at ({x:0}, {z:0}) is dry");
                }
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void EveryCoastLeavesARoadOutAndAStarterArea()
        {
            // Issue #960: cliffs, rocky shores and inlets, as beaches, on maps laid out by the seed and by side.
            MapDefinition d = Map;
            foreach (CoastKind coast in new[] { CoastKind.Beach, CoastKind.Cliffs, CoastKind.Rocky, CoastKind.Inlets })
            foreach (bool bySide in new[] { false, true })
            foreach (uint seed in new uint[] { 2026, 7 })
            {
                ProceduralSettings s = ProceduralSettings.Fresh(seed);
                s.Coast = coast;
                if (bySide)
                {
                    Assert.That(MapLayoutSpec.TryParse(new[] { "llsl" }, 0, ref s, out string error), Is.True, error);
                    s.BaseElevation = 300f;
                }

                using var source = new ProceduralHeightSource(s);
                Func<double, double, double> ground = MapCreation.GroundForRoad(source, d);
                OutsideRoadPlan plan = OutsideRoadPlan.Find(d.Width, d.Length, ground);
                string what = $"{coast}, {(bySide ? "sea to the south" : "by the seed")}, seed {seed}";
                Assert.That(plan, Is.Not.Null, what);
                Assert.That(plan.StarterArea(d.Width, d.Length, ground), Is.Not.Empty, what);
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void MapJsonKeepsTheChoicesAndOlderMapsLoadAsBefore()
        {
            MapDefinition d = Map;
            ProceduralSettings s = ProceduralSettings.Fresh(31);
            s.Coast = CoastKind.Cliffs;
            s.BaseElevation = 250f;
            s.Rivers = RiverSize.Wide;
            s.FeatureSize = 3000f;
            using (var map = new TerrainMap(d, new ProceduralHeightSource(s)))
            {
                string json = MapStorage.Describe(map, "Shaped");
                Assert.That(json, Does.Contain("\"Version\": 6"), "a game from before refuses it (version 6 since generator 4, #1822)");
                using TerrainMap loaded = MapStorage.FromDescription(json, null, out _);
                ProceduralSettings back = ((ProceduralHeightSource)loaded.Source).Settings;
                Assert.That((back.Shape, back.Coast, back.BaseElevation, back.Rivers, back.FeatureSize), Is.EqualTo((s.Shape, s.Coast, s.BaseElevation, s.Rivers, s.FeatureSize)));
            }

            // Generator 3's maps are written and read as 0.1.0-rc.1 does: with landforms or without, on the ground they had.
            foreach (bool shaped in new[] { false, true })
            {
                ProceduralSettings before = s;
                before.Shape = 3;
                var forms = new LandformSet { Forms = new[] { new Landform { Id = "red-earth", Form = LandformForm.Weathering, Share = 0.6f, Size = 5000f } }, Annual = 26f, Warmest = 28f, Rain = 1500f };
                before.Landforms = shaped ? LandformsChoice.On : LandformsChoice.Off;
                using var source = new ProceduralHeightSource(before, forms);
                using var map = new TerrainMap(d, source);
                string json = MapStorage.Describe(map, "Released");
                Assert.That(json, Does.Contain(shaped ? "\"Version\": 5" : "\"Version\": 4"));
                using TerrainMap loaded = MapStorage.FromDescription(json, null, out _);
                var again = (ProceduralHeightSource)loaded.Source;
                Assert.That(again.Settings.Shape, Is.EqualTo(3), "a released map keeps its generator");
                for (int k = 0; k < 40; k++)
                {
                    float2 at = d.Min + new float2((k * 0.61803f % 1f) * d.Width, (k + 0.5f) / 40f * d.Length);
                    Assert.That(again.HeightAt(d, at), Is.EqualTo(source.HeightAt(d, at)), "and its ground");
                }

                using var now = new ProceduralHeightSource(s, shaped ? forms : null);
                using var newMap = new TerrainMap(d, now);
                Assert.That(MapStorage.Describe(newMap, "New"), Does.Contain("\"Version\": 6"), "generator 4 with landforms or without");
            }

            using (var map = new TerrainMap(d, new ProceduralHeightSource(ProceduralSettings.Default(31))))
            {
                string json = MapStorage.Describe(map, "Old");
                Assert.That(json, Does.Contain("\"Version\": 1"), "a map made before keeps version 1");
                using TerrainMap loaded = MapStorage.FromDescription(json, null, out _);
                Assert.That(((ProceduralHeightSource)loaded.Source).Settings.Shape, Is.EqualTo(0), "a map made before keeps its generator");
            }

            Assert.Throws<System.IO.InvalidDataException>(() => MapStorage.FromDescription("{\"Version\": 7, \"Source\": \"procedural\"}", null, out _));
            string unknown = "{\"Version\": 6, \"Source\": \"procedural\", \"Procedural\": {\"Shape\": " + (ProceduralSettings.CurrentShape + 1) + "}}";
            Assert.Throws<System.IO.InvalidDataException>(() => MapStorage.FromDescription(unknown, null, out _), "a generator this game does not have");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void CliffsRiseSteeplyFromANarrowShore()
        {
            MapDefinition d = Map;
            int found = 0;
            foreach (uint seed in Seeds)
            {
                ProceduralSettings beach = ProceduralSettings.Fresh(seed), cliffs = beach;
                cliffs.Coast = CoastKind.Cliffs;
                using var b = new ProceduralHeightSource(beach);
                using var c = new ProceduralHeightSource(cliffs);
                // Walk inland from wherever a line across the map meets the sea; 80 m in, cliffs stand far higher than a beach.
                for (int row = 0; row < 16; row++)
                {
                    float z = -3750f + row * 500f;
                    for (float x = -3990f; x < 3990f; x += 10f)
                    {
                        if (!(c.HeightAt(d, new float2(x, z)) < d.SeaLevel) || !(c.HeightAt(d, new float2(x + 10f, z)) >= d.SeaLevel)) continue;
                        float inland = x + 90f;
                        if (inland > 3990f || c.HeightAt(d, new float2(inland, z)) < d.SeaLevel) continue;
                        Assert.That(c.HeightAt(d, new float2(inland, z)) - d.SeaLevel, Is.GreaterThan(15f), $"seed {seed}: a cliff at ({inland}, {z})");
                        found++;
                        break;
                    }
                }
            }

            Assert.That(found, Is.GreaterThan(5), "shores were found to look at");
        }

        [Test]
        public void TheBaseElevationRaisesTheLandAndTheTerrainScaleItsHills()
        {
            MapDefinition d = Map;
            ProceduralSettings low = ProceduralSettings.Fresh(5);
            low.SeaShare = 0f; // little or no sea
            ProceduralSettings high = low;
            high.BaseElevation = 800f;
            using var a = new ProceduralHeightSource(low);
            using var b = new ProceduralHeightSource(high);
            var raised = new List<float>();
            for (int j = 0; j < 20; j++)
            for (int i = 0; i < 20; i++)
            {
                var at = new float2(-3800f + i * 400f, -3800f + j * 400f);
                if (a.HeightAt(d, at) > d.SeaLevel + 5f) raised.Add(b.HeightAt(d, at) - a.HeightAt(d, at));
            }

            raised.Sort();
            Assert.That(raised.Count, Is.GreaterThan(100));
            Assert.That(raised[raised.Count / 2], Is.GreaterThan(600f), "the land stands near the base elevation");

            // Broad land changes less between neighbouring points than tight, broken hills.
            float Roughness(float size)
            {
                ProceduralSettings s = ProceduralSettings.Default(5);
                s.FeatureSize = size;
                using var source = new ProceduralHeightSource(s);
                float sum = 0f;
                for (int k = 0; k < 400; k++)
                {
                    var at = new float2(-3800f + (k % 20) * 400f, -3800f + (k / 20) * 400f);
                    sum += math.abs(source.HeightAt(d, at + new float2(100f, 0f)) - source.HeightAt(d, at));
                }

                return sum;
            }

            Assert.That(Roughness(ProceduralSettings.MinFeatureSize), Is.GreaterThan(Roughness(ProceduralSettings.MaxFeatureSize)));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheRiverWidthChoiceWidensTheRivers()
        {
            MapDefinition d = Map;
            foreach (uint seed in Seeds)
            {
                ProceduralSettings narrow = ProceduralSettings.Fresh(seed), wide = narrow;
                narrow.Rivers = RiverSize.Narrow;
                wide.Rivers = RiverSize.Wide;
                using var n = new ProceduralHeightSource(narrow);
                using var w = new ProceduralHeightSource(wide);
                if (n.RiverLines(d).Count == 0) continue;
                Assert.That(w.RiverLines(d).Max(l => l.Width), Is.GreaterThan(n.RiverLines(d).Max(l => l.Width)), $"seed {seed}");
                return;
            }

            Assert.Fail("none of the seeds has rivers");
        }

        [Test]
        public void TheNewGamePageOffersTheShapeOfTheLand()
        {
            var page = new NewGamePage(() => new VisualElement(), NewGamePage.Source.Generated);
            Assert.That(page.Root.Q<Slider>("newgame.scale"), Is.Not.Null);
            Assert.That(page.Root.Q<Slider>("newgame.base"), Is.Not.Null);
            Assert.That(page.Root.Q("newgame.coast"), Is.Not.Null);
            Assert.That(page.Root.Q("newgame.rivers"), Is.Not.Null);
            Assert.That(page.GeneratedGround.Shape, Is.EqualTo(ProceduralSettings.CurrentShape), "a new map is worn by water");
        }
    }
}
