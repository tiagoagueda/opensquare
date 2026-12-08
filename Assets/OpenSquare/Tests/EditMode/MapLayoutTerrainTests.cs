using System;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.UI;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The invented map layouts on real ground (issue #892): the generator puts
    /// land and water where the layout's shape says, the same settings make the
    /// same heights, map.json keeps them and older ones load as before, and
    /// every layout has its road to the outside. The shapes alone are tested in
    /// .NET (<see cref="MapLayoutsTests"/>).
    /// </summary>
    public class MapLayoutTerrainTests
    {
        static ProceduralSettings Make(MapLayout layout, uint seed, float level = 0.25f, MapSides sides = MapSides.None)
        {
            ProceduralSettings s = ProceduralSettings.Default(seed);
            s.Layout = layout;
            s.Sides = sides;
            s.SeaShare = level;
            return s;
        }

        static MapLayout[] Layouts => ((MapLayout[])Enum.GetValues(typeof(MapLayout))).Where(l => l != MapLayout.Any).ToArray();

        [Test]
        public void TheGroundIsWetExactlyWhereTheLayoutPutsWater()
        {
            MapDefinition d = MapDefinition.Create(8000f, 6000f, 8f);
            foreach (MapLayout layout in Layouts)
            foreach (uint seed in new uint[] { 1, 7, 2026 })
            {
                ProceduralSettings s = Make(layout, seed, 0.4f, MapSides.South | MapSides.West);
                using var source = new ProceduralHeightSource(s);
                for (int j = 0; j < 30; j++)
                for (int i = 0; i < 40; i++)
                {
                    float x = (i + 0.5f) / 40f * d.Width - d.HalfWidth, z = (j + 0.5f) / 30f * d.Length - d.HalfLength;
                    bool wet = MapLayouts.Shore(s, d.Width, d.Length, x, z) < 0f;
                    float height = source.HeightAt(d, new float2(x, z));
                    Assert.That(height < d.SeaLevel, Is.EqualTo(wet), $"{layout} seed {seed} at ({x}, {z}): {height} m");
                }
            }
        }

        [Test]
        public void MountainsStandOnTheChosenSide()
        {
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            using var source = new ProceduralHeightSource(Make(MapLayout.Mountains, 5, 0f, MapSides.North));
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
        public void TheSameSeedAndSettingsMakeTheSameHeights()
        {
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            foreach (MapLayout layout in Layouts)
            {
                ProceduralSettings s = Make(layout, 42, 0.5f, MapSides.East);
                var a = new TerrainMap(d, new ProceduralHeightSource(s));
                var b = new TerrainMap(d, new ProceduralHeightSource(s));
                var other = new TerrainMap(d, new ProceduralHeightSource(Make(layout, 43, 0.5f, MapSides.East)));
                int top = a.LevelCount - 1;
                CollectionAssert.AreEqual(a.GetBaseTile(top, 0, 0).Heights, b.GetBaseTile(top, 0, 0).Heights, layout.ToString());
                CollectionAssert.AreNotEqual(a.GetBaseTile(top, 0, 0).Heights, other.GetBaseTile(top, 0, 0).Heights, layout.ToString());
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

            // map.json as written before layouts: no Layout, no Sides.
            string old = Regex.Replace(json, @"\s*""(Layout|Sides)"":\s*\d+,?", string.Empty);
            old = Regex.Replace(old, @",(\s*})", "$1"); // no comma left before a closing brace
            Assert.That(old, Does.Not.Contain("Layout"));
            TerrainMap loaded = MapStorage.FromDescription(old, null, out string name);
            Assert.That(name, Is.EqualTo("Invented"));
            var source = (ProceduralHeightSource)loaded.Source;
            Assert.That(source.Settings.Layout, Is.EqualTo(MapLayout.Any));
            Assert.That(source.Settings.Sides, Is.EqualTo(MapSides.None));
            for (int k = 0; k < 20; k++)
            {
                var at = new float2(k * 97f - 900f, k * 53f - 500f);
                Assert.That(source.HeightAt(d, at), Is.EqualTo(new ProceduralHeightSource(ProceduralSettings.Default(11)).HeightAt(d, at)));
            }

            invented.Dispose();
            loaded.Dispose();
        }

        [Test]
        public void AMapWithALayoutKeepsItInItsDescription()
        {
            MapDefinition d = MapDefinition.Create(4096f, 4096f, 8f);
            ProceduralSettings s = Make(MapLayout.Coast, 9, 0.6f, MapSides.North | MapSides.East);
            s.HillHeight = 150f;
            s.MountainHeight = 1200f;
            var invented = new TerrainMap(d, new ProceduralHeightSource(s));
            string json = MapStorage.Describe(invented, "Coast");
            Assert.That(json, Does.Contain("\"Version\": 2"), "a game from before layouts refuses it");
            TerrainMap loaded = MapStorage.FromDescription(json, null, out _);
            ProceduralSettings back = ((ProceduralHeightSource)loaded.Source).Settings;
            Assert.That(back.Layout, Is.EqualTo(MapLayout.Coast));
            Assert.That(back.Sides, Is.EqualTo(MapSides.North | MapSides.East));
            Assert.That(back.SeaShare, Is.EqualTo(0.6f));
            Assert.That(back.HillHeight, Is.EqualTo(150f));
            Assert.That(back.MountainHeight, Is.EqualTo(1200f));
            Assert.That(back.Seed, Is.EqualTo(9u));
            invented.Dispose();
            loaded.Dispose();
        }

        [Test]
        public void EveryLayoutHasARoadToTheOutside()
        {
            MapDefinition d = MapDefinition.Create(8000f, 8000f, 8f);
            foreach (MapLayout layout in Layouts)
            foreach (float level in new[] { 0.25f, 1f })
            {
                MapSides sides = layout == MapLayout.Coast ? MapSides.North | MapSides.East | MapSides.South : MapSides.None;
                using var source = new ProceduralHeightSource(Make(layout, 7, level, sides));
                Func<double, double, double> ground = (x, z) => source.HeightAt(d, new float2((float)x, (float)z)) - d.SeaLevel;
                OutsideRoadPlan plan = OutsideRoadPlan.Find(d.Width, d.Length, ground);
                Assert.That(plan, Is.Not.Null, $"{layout} at level {level}");
                (double X, double Z) end = plan.Points[plan.Points.Count - 1];
                Assert.That(ground(end.X, end.Z), Is.GreaterThanOrEqualTo(OutsideRoadPlan.DryHeight), $"{layout}: the road ends on dry land");
            }
        }

        [Test]
        public void TheNewGamePageOffersEveryLayoutAsAPictureWithItsNameOnMouseOver()
        {
            var page = new NewGamePage(() => new VisualElement(), NewGamePage.Source.Generated);
            VisualElement grid = page.Root.Q("newgame.layouts");
            Assert.That(grid, Is.Not.Null);
            foreach (MapLayout layout in (MapLayout[])Enum.GetValues(typeof(MapLayout)))
            {
                Button button = grid.Q<Button>("newgame.layout." + layout.ToString().ToLowerInvariant());
                Assert.That(button, Is.Not.Null, layout.ToString());
                Assert.That(button.Q<Image>()?.image, Is.Not.Null, layout + ": a picture");
                Assert.That(button.text, Is.Empty, layout + ": no text on the button");
                Assert.That(button.tooltip, Is.Not.Empty, layout + ": its name on mouse-over");
            }

            Assert.That(page.GeneratedGround.Layout, Is.EqualTo(MapLayout.Any), "today's maps by default");
            VisualElement sides = page.Root.Q("newgame.sides");
            Assert.That(sides.ClassListContains("os-hidden"), Is.True);

            page.ChooseLayout(MapLayout.Coast);
            Assert.That(page.GeneratedGround.Layout, Is.EqualTo(MapLayout.Coast));
            Assert.That(sides.ClassListContains("os-hidden"), Is.False, "a coast asks for its sides");
            Assert.That(page.Root.Q<Slider>("newgame.water"), Is.Not.Null);
            Assert.That(page.Root.Q<Slider>("newgame.hills"), Is.Not.Null);
            Assert.That(page.Root.Q<Slider>("newgame.mountains"), Is.Not.Null);
            Assert.That(grid.Q<Button>("newgame.layout.coast").ClassListContains("os-selected"), Is.True);
        }
    }
}
