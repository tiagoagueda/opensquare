using System;
using System.Linq;
using System.Text.RegularExpressions;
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
    /// Invented maps laid out side by side on real ground (issue #892): the
    /// generator puts land and water where each side's kind says, rivers fall
    /// to their end and are on the map as water lines, the same settings make
    /// the same heights, map.json keeps the sides and older ones load as
    /// before, and the road to the outside is found. The shapes alone are
    /// tested in .NET (<see cref="MapLayoutsTests"/>).
    /// </summary>
    [Category(TestCategories.Slow)]
    public class MapLayoutTerrainTests
    {
        static ProceduralSettings Make(uint seed, float level, SideKind north, SideKind east, SideKind south, SideKind west,
            MiddleKind middle = MiddleKind.Land)
        {
            ProceduralSettings s = ProceduralSettings.Default(seed);
            s.Layout = MapLayout.Sides;
            s.SeaShare = level;
            s.North = north;
            s.East = east;
            s.South = south;
            s.West = west;
            s.Middle = middle;
            return s;
        }

        // A spread of side combinations with no river, so that every wet sample is the sea's or a lake's.
        static readonly ProceduralSettings[] Dry =
        {
            Make(1, 0.4f, SideKind.Land, SideKind.Land, SideKind.Sea, SideKind.Land),
            Make(7, 0.4f, SideKind.Sea, SideKind.Sea, SideKind.Sea, SideKind.Sea),
            Make(2026, 0.6f, SideKind.Sea, SideKind.Mountains, SideKind.Sea, SideKind.Sea),
            Make(3, 0.3f, SideKind.Mountains, SideKind.Land, SideKind.Mountains, SideKind.Land, MiddleKind.Lake),
            Make(5, 0.5f, SideKind.Land, SideKind.Land, SideKind.Land, SideKind.Land),
        };

        static readonly ProceduralSettings[] Rivers =
        {
            Make(1, 0.4f, SideKind.River, SideKind.Mountains, SideKind.Sea, SideKind.Land),
            Make(7, 0.5f, SideKind.River, SideKind.River, SideKind.Land, SideKind.River),
            Make(11, 0.4f, SideKind.Land, SideKind.Land, SideKind.Land, SideKind.River, MiddleKind.Lake),
            Make(13, 0.6f, SideKind.Mountains, SideKind.River, SideKind.Mountains, SideKind.Land),
        };

        [Test]
        public void TheGroundIsWetExactlyWhereTheSidesPutWater()
        {
            MapDefinition d = MapDefinition.Create(8000f, 6000f, 8f);
            foreach (ProceduralSettings s in Dry)
            {
                using var source = new ProceduralHeightSource(s);
                for (int j = 0; j < 30; j++)
                for (int i = 0; i < 40; i++)
                {
                    float x = (i + 0.5f) / 40f * d.Width - d.HalfWidth, z = (j + 0.5f) / 30f * d.Length - d.HalfLength;
                    bool wet = MapLayouts.Shore(s, d.Width, d.Length, x, z) < 0f;
                    float height = source.HeightAt(d, new float2(x, z));
                    float surface = source.WaterSurfaceAt(d, new float2(x, z));
                    // A lake's outlet is a river, not a shore: its water lies where the lines put it (#892).
                    InventedRivers rivers = source.RiversFor(d);
                    float river = rivers == null ? float.NaN
                        : rivers.SurfaceAt(d, new float2(x, z), ProceduralHeightSource.Evaluate(s, d, new float2(x, z)));
                    if (!wet && !float.IsNaN(river))
                    {
                        Assert.That(river, Is.GreaterThan(height), $"seed {s.Seed} at ({x}, {z}): the outlet's water stands over its bed");
                        continue;
                    }

                    // A lake's water stands above the sea, so it is the water surface that says where it is.
                    Assert.That(!float.IsNaN(surface), Is.EqualTo(wet), $"seed {s.Seed} at ({x}, {z}): {height} m");
                    if (!wet) Assert.That(height, Is.GreaterThanOrEqualTo(d.SeaLevel), $"seed {s.Seed} at ({x}, {z}): dry ground is not under the sea");
                }
            }
        }

        [Test]
        public void ALakeStandsAboveTheSeaAndItsOutletFallsAwayFromIt()
        {
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            foreach (ProceduralSettings s in new[]
                     {
                         Make(3, 0.3f, SideKind.Mountains, SideKind.Land, SideKind.Mountains, SideKind.Land, MiddleKind.Lake),
                         Make(11, 0.4f, SideKind.Land, SideKind.Land, SideKind.Land, SideKind.River, MiddleKind.Lake),
                         Make(5, 0.5f, SideKind.Sea, SideKind.Land, SideKind.Land, SideKind.River, MiddleKind.Lake),
                     })
            {
                TerrainMap map = ProceduralHeightSource.NewMap(d, s);
                var source = (ProceduralHeightSource)map.Source;
                float level = MapLayouts.LakeLevel(s, d.Width, d.Length);
                Assert.That(level, Is.GreaterThan(1f), $"seed {s.Seed}");
                (float cx, float cz) = (0f, 0f);
                float surface = source.WaterSurfaceAt(d, new float2(cx, cz));
                Assert.That(surface, Is.GreaterThan(d.SeaLevel + 1f).And.EqualTo(d.SeaLevel + level).Within(1e-3f), $"seed {s.Seed}: the lake stands above the sea");
                Assert.That(source.HeightAt(d, new float2(cx, cz)), Is.LessThan(surface), $"seed {s.Seed}: the lake has a bed");

                // The outlet is a river that starts at the lake's level and ends near the sea's; its line may be cut
                // where tributaries join it, the first piece first.
                var paths = MapLayouts.RiverPaths(s, d.Width, d.Length);
                int outletRiver = paths.FindIndex(p => p.End == RiverEnd.Outlet);
                Assert.That(outletRiver, Is.GreaterThanOrEqualTo(0), $"seed {s.Seed}");
                float[] outlet = Course(source.RiversFor(d), map, outletRiver);
                Assert.That(outlet.First(), Is.EqualTo(d.SeaLevel + level).Within(0.05f), $"seed {s.Seed}: it leaves at the lake's level");
                Assert.That(outlet.Last(), Is.LessThan(d.SeaLevel + 2f), $"seed {s.Seed}: it ends at the sea's level");
                for (int k = 1; k < outlet.Length; k++)
                {
                    Assert.That(outlet[k], Is.LessThanOrEqualTo(outlet[k - 1] + 1e-3f), $"seed {s.Seed}: it never rises");
                }

                // The rivers into the lake end at its level.
                for (int i = 0; i < paths.Count; i++)
                {
                    if (paths[i].End != RiverEnd.Lake) continue;
                    Assert.That(Course(source.RiversFor(d), map, i).Last(), Is.EqualTo(d.SeaLevel + level).Within(1e-3f), $"seed {s.Seed}: into the lake at its level");
                }

                // The lake's tiles say the same as the point query.
                Assert.That(map.WaterSurfaceAt(new float2(cx, cz)), Is.EqualTo(surface).Within(0.05f), $"seed {s.Seed}: the water source agrees");
                map.Dispose();
            }
        }

        // A river's water surface from its start to its end, over the pieces its line is cut into where tributaries join.
        static float[] Course(InventedRivers rivers, TerrainMap map, int river)
        {
            var surface = new System.Collections.Generic.List<float>();
            for (int i = 0; i < map.WaterLines.Count; i++)
            {
                if (rivers.RiverOf(i) != river) continue;
                float[] piece = map.WaterLines[i].Surface;
                for (int k = surface.Count == 0 ? 0 : 1; k < piece.Length; k++) surface.Add(piece[k]);
            }

            return surface.ToArray();
        }

        [Test]
        public void RiversJoinTheLakeAndEachOtherAtTheirWatersLevel()
        {
            // Layouts where rivers join a bigger one or run into the lake (#957): the water never steps up downstream.
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            int joined = 0;
            foreach (ProceduralSettings s in new[]
                     {
                         Make(1, 0.3f, SideKind.River, SideKind.River, SideKind.Sea, SideKind.Sea),
                         Make(2, 0.3f, SideKind.Sea, SideKind.River, SideKind.River, SideKind.Sea),
                         Make(3, 0.3f, SideKind.River, SideKind.Sea, SideKind.Sea, SideKind.River),
                         Make(3, 0.3f, SideKind.Land, SideKind.Sea, SideKind.River, SideKind.River),
                         Make(1, 0.3f, SideKind.Land, SideKind.Sea, SideKind.Land, SideKind.River, MiddleKind.Lake),
                         Make(9, 0.5f, SideKind.River, SideKind.River, SideKind.Sea, SideKind.River, MiddleKind.Lake),
                     })
            {
                TerrainMap map = ProceduralHeightSource.NewMap(d, s);
                var source = (ProceduralHeightSource)map.Source;
                InventedRivers rivers = source.RiversFor(d);
                var paths = MapLayouts.RiverPaths(s, d.Width, d.Length);
                float lake = d.SeaLevel + MapLayouts.LakeLevel(s, d.Width, d.Length);
                for (int i = 0; i < paths.Count; i++)
                {
                    float[] course = Course(rivers, map, i);
                    string why = $"seed {s.Seed}, the {paths[i].Side} river ({paths[i].End})";
                    for (int k = 1; k < course.Length; k++) Assert.That(course[k], Is.LessThanOrEqualTo(course[k - 1] + 1e-3f), $"{why}: never rises downstream");
                    if (paths[i].End == RiverEnd.Lake) Assert.That(course.Last(), Is.EqualTo(lake).Within(1e-3f), $"{why}: ends at the lake's level");
                    if (paths[i].End == RiverEnd.Outlet) Assert.That(course.First(), Is.EqualTo(lake).Within(0.05f), $"{why}: leaves at the lake's level");
                    if (paths[i].End != RiverEnd.Joins) continue;
                    joined++;

                    // A tributary ends at the level of the river it joins, there.
                    RiverPath into = paths[paths[i].Into];
                    (int seg, float t) = MapLayouts.Nearest(into, paths[i].X[paths[i].Count - 1], paths[i].Z[paths[i].Count - 1]);
                    float2 at = new float2(into.X[seg] + (into.X[seg + 1] - into.X[seg]) * t, into.Z[seg] + (into.Z[seg + 1] - into.Z[seg]) * t);
                    float[] main = Course(rivers, map, paths[i].Into);
                    Assert.That(course.Last(), Is.GreaterThanOrEqualTo(main.Last() - 1e-3f), $"{why}: not below where the bigger river ends");
                    Assert.That(course.Last(), Is.LessThanOrEqualTo(main.First() + 1e-3f), $"{why}: not above where the bigger river starts");
                    Assert.That(float.IsNaN(source.WaterSurfaceAt(d, at)), Is.False, $"{why}: water where it joins");
                }

                // Below a tributary the bigger river is wider.
                for (int line = paths.Count; line < map.WaterLines.Count; line++)
                {
                    Assert.That(map.WaterLines[line].Width, Is.GreaterThan(MapLayouts.RiverWidth(s.SeaShare)), $"seed {s.Seed}: wider below a tributary");
                }

                map.Dispose();
            }

            Assert.That(joined, Is.GreaterThanOrEqualTo(3), "the layouts tried have tributaries");
        }

        [Test]
        public void MountainsStandOnTheirSides()
        {
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            using var source = new ProceduralHeightSource(Make(5, 0f, SideKind.Mountains, SideKind.Land, SideKind.Land, SideKind.Land));
            float north = 0f, south = 0f;
            for (int i = 0; i < 40; i++)
            {
                float x = (i + 0.5f) / 40f * d.Width - d.HalfWidth;
                north += source.HeightAt(d, new float2(x, 3700f));
                south += source.HeightAt(d, new float2(x, -3700f));
            }

            Assert.That(north / 40f, Is.GreaterThan(south / 40f + 200f));
        }

        [Test]
        public void RiversFallAlongTheirPathsAndAreOnTheMap()
        {
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            foreach (ProceduralSettings s in Rivers)
            {
                TerrainMap map = ProceduralHeightSource.NewMap(d, s);
                var source = (ProceduralHeightSource)map.Source;
                Assert.That(map.WaterLines.Count, Is.GreaterThan(0), $"seed {s.Seed}: the rivers are water lines");
                Assert.That(map.WaterSource, Is.InstanceOf<InventedWaterSource>(), $"seed {s.Seed}: the rivers have water");
                InventedRivers rivers = source.RiversFor(d);
                for (int river = 0; river < MapLayouts.RiverPaths(s, d.Width, d.Length).Count; river++)
                {
                    float[] course = Course(rivers, map, river);
                    Assert.That(course.First(), Is.GreaterThan(course.Last()), $"seed {s.Seed}: the river falls");
                }

                foreach (WaterLine line in map.WaterLines)
                {
                    Assert.That(line.Kind, Is.EqualTo("river"));
                    for (int k = 1; k < line.Surface.Length; k++)
                    {
                        Assert.That(line.Surface[k], Is.LessThanOrEqualTo(line.Surface[k - 1] + 1e-3f), $"seed {s.Seed}: never rises downstream");
                    }

                    Assert.That(line.Surface.Min(), Is.GreaterThanOrEqualTo(d.SeaLevel - 1e-3f));
                    float2 middle = line.Points[line.Points.Length / 2];
                    float surface = source.WaterSurfaceAt(d, middle);
                    Assert.That(float.IsNaN(surface), Is.False, $"seed {s.Seed}: water along the river at {middle}");
                    Assert.That(source.HeightAt(d, middle), Is.LessThan(surface), $"seed {s.Seed}: the bed lies under the water");
                }

                map.Dispose();
            }
        }

        [Test]
        [Timeout(TestTimeouts.Slow)]
        public void TheSameSeedAndSettingsMakeTheSameHeights()
        {
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            foreach (ProceduralSettings s in Dry.Concat(Rivers))
            {
                ProceduralSettings next = s;
                next.Seed = s.Seed + 1;
                TerrainMap a = ProceduralHeightSource.NewMap(d, s);
                TerrainMap b = ProceduralHeightSource.NewMap(d, s);
                TerrainMap other = ProceduralHeightSource.NewMap(d, next);
                int top = a.LevelCount - 1;
                CollectionAssert.AreEqual(a.GetBaseTile(top, 0, 0).Heights, b.GetBaseTile(top, 0, 0).Heights, $"seed {s.Seed}");
                CollectionAssert.AreNotEqual(a.GetBaseTile(top, 0, 0).Heights, other.GetBaseTile(top, 0, 0).Heights, $"seed {s.Seed}");
                a.Dispose();
                b.Dispose();
                other.Dispose();
            }
        }

        [Test]
        public void AnOldMapFileWithNoLayoutLoadsAsBefore()
        {
            MapDefinition d = MapDefinition.Create(4096f, 4096f, 8f);
            var invented = new TerrainMap(d, new ProceduralHeightSource(ProceduralSettings.Default(11)));
            string json = MapStorage.Describe(invented, "Invented");
            Assert.That(json, Does.Contain("\"Version\": 1"), "a map with no layout keeps version 1");

            // map.json as written before layouts: none of the layout's fields.
            string old = Regex.Replace(json, @"\s*""(Layout|North|East|South|West|Middle)"":\s*\d+,?", string.Empty);
            old = Regex.Replace(old, @",(\s*})", "$1");
            Assert.That(old, Does.Not.Contain("Layout"));
            Assert.That(old, Does.Not.Contain("Middle"));
            TerrainMap loaded = MapStorage.FromDescription(old, null, out string name);
            Assert.That(name, Is.EqualTo("Invented"));
            var source = (ProceduralHeightSource)loaded.Source;
            Assert.That(source.Settings.Layout, Is.EqualTo(MapLayout.Any));
            Assert.That(loaded.WaterLines, Is.Empty);
            for (int k = 0; k < 20; k++)
            {
                var at = new float2(k * 97f - 900f, k * 53f - 500f);
                Assert.That(source.HeightAt(d, at), Is.EqualTo(new ProceduralHeightSource(ProceduralSettings.Default(11)).HeightAt(d, at)));
            }

            invented.Dispose();
            loaded.Dispose();
        }

        [Test]
        public void AMapLaidOutBySideKeepsItInItsDescription()
        {
            MapDefinition d = MapDefinition.Create(4096f, 4096f, 8f);
            ProceduralSettings s = Make(9, 0.6f, SideKind.Sea, SideKind.River, SideKind.Mountains, SideKind.Land, MiddleKind.Lake);
            s.HillHeight = 150f;
            s.MountainHeight = 1200f;
            TerrainMap invented = ProceduralHeightSource.NewMap(d, s);
            string json = MapStorage.Describe(invented, "Sides");
            Assert.That(json, Does.Contain("\"Version\": 2"), "a game from before layouts refuses it");
            TerrainMap loaded = MapStorage.FromDescription(json, null, out _);
            ProceduralSettings back = ((ProceduralHeightSource)loaded.Source).Settings;
            Assert.That(back.Layout, Is.EqualTo(MapLayout.Sides));
            Assert.That(back.North, Is.EqualTo(SideKind.Sea));
            Assert.That(back.East, Is.EqualTo(SideKind.River));
            Assert.That(back.South, Is.EqualTo(SideKind.Mountains));
            Assert.That(back.West, Is.EqualTo(SideKind.Land));
            Assert.That(back.Middle, Is.EqualTo(MiddleKind.Lake));
            Assert.That(back.SeaShare, Is.EqualTo(0.6f));
            Assert.That(back.HillHeight, Is.EqualTo(150f));
            Assert.That(back.MountainHeight, Is.EqualTo(1200f));
            Assert.That(back.Seed, Is.EqualTo(9u));
            Assert.That(loaded.WaterLines.Count, Is.EqualTo(invented.WaterLines.Count), "the peer's map has the same rivers");
            Assert.That(loaded.WaterSource, Is.InstanceOf<InventedWaterSource>());
            invented.Dispose();
            loaded.Dispose();
        }

        [Test]
        public void EveryCombinationTriedHasARoadToTheOutside()
        {
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            foreach (ProceduralSettings s in Dry.Concat(Rivers))
            foreach (float level in new[] { 0.25f, 1f })
            {
                ProceduralSettings at = s;
                at.SeaShare = level;
                using var source = new ProceduralHeightSource(at);
                Func<double, double, double> ground = MapCreation.GroundForRoad(source, d);
                OutsideRoadPlan plan = OutsideRoadPlan.Find(d.Width, d.Length, ground);
                Assert.That(plan, Is.Not.Null, $"seed {s.Seed} at level {level}");
                (double X, double Z) end = plan.Points[plan.Points.Count - 1];
                Assert.That(ground(end.X, end.Z), Is.GreaterThanOrEqualTo(OutsideRoadPlan.DryHeight), $"seed {s.Seed}: the road ends on dry land");
            }
        }

        [Test]
        public void TheNewGamePageOffersEachSideAsPicturesWithNamesOnMouseOver()
        {
            var page = new NewGamePage(() => new VisualElement(), NewGamePage.Source.Generated);
            VisualElement ground = page.Root.Q("newgame.ground");
            Assert.That(ground, Is.Not.Null);
            foreach (MapSides side in new[] { MapSides.North, MapSides.East, MapSides.South, MapSides.West })
            foreach (SideKind kind in (SideKind[])Enum.GetValues(typeof(SideKind)))
            {
                string name = "newgame.side." + side.ToString().ToLowerInvariant() + "." + kind.ToString().ToLowerInvariant();
                Button button = ground.Q<Button>(name);
                Assert.That(button, Is.Not.Null, name);
                Assert.That(button.Q<Image>()?.image, Is.Not.Null, name + ": a picture");
                Assert.That(button.text, Is.Empty, name + ": no text on the button");
                Assert.That(button.tooltip, Is.Not.Empty, name + ": its name on mouse-over");
            }

            Button any = ground.Q<Button>("newgame.layout.any");
            Button lake = ground.Q<Button>("newgame.middle.lake");
            Assert.That(any, Is.Not.Null);
            Assert.That(lake, Is.Not.Null);
            Assert.That(page.GeneratedGround.Layout, Is.EqualTo(MapLayout.Any), "today's maps by default");
            Assert.That(any.ClassListContains("os-selected"), Is.True);

            page.ChooseSide(MapSides.East, SideKind.River);
            Assert.That(page.GeneratedGround.Layout, Is.EqualTo(MapLayout.Sides));
            Assert.That(page.GeneratedGround.East, Is.EqualTo(SideKind.River));
            Assert.That(ground.Q<Button>("newgame.side.east.river").ClassListContains("os-selected"), Is.True);
            Assert.That(ground.Q<Button>("newgame.side.east.land").ClassListContains("os-selected"), Is.False);
            Assert.That(any.ClassListContains("os-selected"), Is.False);

            page.ChooseMiddle(MiddleKind.Lake);
            Assert.That(page.GeneratedGround.Middle, Is.EqualTo(MiddleKind.Lake));
            Assert.That(lake.ClassListContains("os-selected"), Is.True);

            page.ChooseAnyGround();
            Assert.That(page.GeneratedGround.Layout, Is.EqualTo(MapLayout.Any));
            Assert.That(page.Root.Q<Slider>("newgame.water"), Is.Not.Null);
            Assert.That(page.Root.Q<Slider>("newgame.hills"), Is.Not.Null);
            Assert.That(page.Root.Q<Slider>("newgame.mountains"), Is.Not.Null);
        }
    }
}
