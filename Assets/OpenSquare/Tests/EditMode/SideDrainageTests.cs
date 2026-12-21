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
    /// Maps laid out by side worn by water (issue #958, <see cref="ProceduralSettings.Shape"/> 3): the river sides'
    /// rivers come in where the player put them and the drainage picks their way across, with more streams and lakes
    /// where the water gathers; and such maps at a base elevation (issue #960). The drainage alone is tested in .NET
    /// (<see cref="TerrainDrainageTests"/>).
    /// </summary>
    public class SideDrainageTests
    {
        static MapDefinition Map => MapDefinition.Create(8000f, 8000f, 8f);

        // A map laid out by side, made now: sides as -osnewmap gives them (north, east, south, west: l, s, r, m).
        static ProceduralSettings Sides(uint seed, string sides, bool lake = false)
        {
            ProceduralSettings s = ProceduralSettings.Fresh(seed);
            string[] parts = { sides, lake ? "lake" : "land" };
            Assert.That(MapLayoutSpec.TryParse(parts, 0, ref s, out string error), Is.True, error);
            return s;
        }

        static readonly (string sides, bool lake)[] Layouts =
        {
            ("lrls", false), // a river from the east to a sea in the west
            ("rlll", true),  // a river from the north into a lake, the lake's water out by the land
            ("rrrr", false), // rivers on every side: one of them is where the water leaves
            ("rmsl", true),  // a river into the lake, mountains east, the sea south
        };

        [Test]
        [Category(TestCategories.Slow)]
        public void TheRiverSidesRiversComeInWhereChosenAndFindTheirWay()
        {
            MapDefinition d = Map;
            foreach ((string sides, bool lake) in Layouts)
            {
                ProceduralSettings s = Sides(2026, sides, lake);
                using var source = new ProceduralHeightSource(s);
                TerrainDrainage drainage = source.DrainageFor(d);
                Assert.That(drainage, Is.Not.Null, $"{sides}: worn by water");
                IReadOnlyList<WaterLine> lines = source.RiverLines(d);
                Assert.That(lines.Count, Is.GreaterThan(0), $"{sides}: it has rivers");
                Assert.That(source.WaterFor(d), Is.InstanceOf<InventedWaterSource>(), $"{sides}: the rivers have water");

                MapSides sea = MapLayouts.SidesOf(s, SideKind.Sea);
                MapSides exit = sea == MapSides.None ? MapLayouts.LakeOutlet(s) : MapSides.None;
                MapSides inflow = MapLayouts.SidesOf(s, SideKind.River) & ~exit;
                for (int k = 0; k < 4; k++)
                {
                    var side = (MapSides)(1 << k);
                    if ((inflow & side) == 0) continue;
                    (float ex, float ez) = MapLayouts.EdgePoint(s.Seed, side, d.Width, d.Length);
                    var entry = new float2(ex, ez);
                    float nearest = lines.Min(l => math.distance(l.Points[0], entry));
                    Assert.That(nearest, Is.LessThan(3f * drainage.Cell), $"{sides}: a river comes in at the {side} side where it was put");
                }

                // Every river's water never rises downstream.
                foreach (WaterLine line in lines)
                {
                    for (int i = 1; i < line.Surface.Length; i++)
                    {
                        Assert.That(line.Surface[i], Is.LessThanOrEqualTo(line.Surface[i - 1] + 1e-3f), $"{sides}: never rises downstream");
                    }
                }

                if (lake)
                {
                    Assert.That(drainage.LakeLevels.Count, Is.GreaterThan(0), $"{sides}: the lake stands in its hollow");
                    Assert.That(float.IsNaN(source.LakeSurfaceAt(d, float2.zero)), Is.True, "the drainage's lake, not the layout's level");
                }
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void MoreWaterMakesMoreStreams()
        {
            MapDefinition d = Map;
            // No sea side: on a map with one the water level also sets how far the sea reaches (MapLayouts.SeaShore),
            // and a wetter map's wider sea takes the land its streams would run on.
            ProceduralSettings dry = Sides(7, "lrll");
            dry.SeaShare = 0.05f;
            ProceduralSettings wet = dry;
            wet.SeaShare = 0.9f;
            using var a = new ProceduralHeightSource(dry);
            using var b = new ProceduralHeightSource(wet);
            Assert.That(b.DrainageFor(d).Rivers.Count, Is.GreaterThan(a.DrainageFor(d).Rivers.Count), "the water level sets how many streams form");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheSameSidesMakeTheSameGround()
        {
            MapDefinition d = Map;
            ProceduralSettings s = Sides(99, "lrls", true);
            using var a = new ProceduralHeightSource(s);
            using var b = new ProceduralHeightSource(s);
            for (int k = 0; k < 50; k++)
            {
                var at = new float2(-3900f + k * 157f, 3100f - k * 131f);
                Assert.That(b.HeightAt(d, at), Is.EqualTo(a.HeightAt(d, at)));
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheRoadToTheOutsideIsFoundOnMapsLaidOutBySide()
        {
            MapDefinition d = Map;
            foreach ((string sides, bool lake) in Layouts)
            {
                foreach (uint seed in new uint[] { 1, 2026 })
                {
                    using var source = new ProceduralHeightSource(Sides(seed, sides, lake));
                    OutsideRoadPlan plan = OutsideRoadPlan.Find(d.Width, d.Length, MapCreation.GroundForRoad(source, d));
                    Assert.That(plan, Is.Not.Null, $"{sides} {(lake ? "with" : "without")} the lake, seed {seed}");
                }
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ALandlockedMapLaidOutBySideStandsAtItsBaseElevation()
        {
            MapDefinition d = Map;
            ProceduralSettings plain = Sides(5, "lllm");
            ProceduralSettings plateau = plain;
            plateau.BaseElevation = 900f;
            using var a = new ProceduralHeightSource(plain);
            using var b = new ProceduralHeightSource(plateau);
            var raised = new List<float>();
            for (int k = 0; k < 100; k++)
            {
                var at = new float2(-3000f + (k % 10) * 600f, -3000f + (k / 10) * 600f);
                raised.Add(b.HeightAt(d, at) - a.HeightAt(d, at));
            }

            raised.Sort();
            Assert.That(raised[raised.Count / 2], Is.GreaterThan(700f), "with no sea, the whole map stands near its base elevation");

            // The geology reckons its uplands from the base: a plateau is not all mountain rock.
            using var map = new TerrainMap(d, b);
            Assert.That(map.GeologyGenerator.Base, Is.EqualTo(900f));
            using var before = new TerrainMap(d, new ProceduralHeightSource(ProceduralSettings.Default(5)));
            Assert.That(before.GeologyGenerator.Base, Is.EqualTo(0f), "maps made before keep their geology");
        }

        [Test]
        public void ThePageOffersTheBaseElevationForMapsLaidOutBySide()
        {
            var page = new NewGamePage(() => new VisualElement(), NewGamePage.Source.Generated);
            page.ChooseSide(MapSides.North, SideKind.River);
            Assert.That(page.GeneratedGround.Layout, Is.EqualTo(MapLayout.Sides));
            Assert.That(page.GeneratedGround.Shape, Is.EqualTo(ProceduralSettings.CurrentShape), "laid out by side and worn by water");
            Slider slider = page.Root.Q<Slider>("newgame.base");
            Assert.That(slider, Is.Not.Null);
            for (VisualElement e = slider; e != null; e = e.parent) Assert.That(e.enabledSelf, Is.True, "the base elevation is offered for a map laid out by side");
        }
    }
}
