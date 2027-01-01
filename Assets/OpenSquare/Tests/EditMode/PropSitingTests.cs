using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Props and trees stay off roads, junctions, buildings and facilities (issue #841). Unity only.</summary>
    public class PropSitingTests
    {
        static AssetCatalog Catalog(out ModPackage package)
        {
            var files = new Dictionary<string, string>
            {
                ["assets/tree/asset.toml"] = "id = \"tree\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 8\ndepth_m = 8\nheight_m = 12\n",
                ["assets/tree/model.glb"] = "glb",
            };
            package = ModPackage.FromMemory("id = \"test.town\"\nname = \"Test town\"\nversion = \"1.0.0\"\n", files);
            var errors = new List<string>();
            AssetCatalog c = AssetCatalog.Build(new[] { package }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return c;
        }

        [TearDown]
        public void TearDown() => AssetCatalog.Use(null);

        /// <summary>A local street along x through the origin: 7 m of carriageway, pavements to 6 m each side.</summary>
        static void BuildStreet(EntityManager em) =>
            RoadNetworkEditor.BuildRoad(em, Bezier3.Line(new float3(-100, 0, 0), new float3(100, 0, 0)),
                RoadPresets.Get(RoadPresets.LocalStreet), TerraformContext.ScenarioEditor, out _);

        [Test]
        public void ARowAcrossARoadPlantsNoneOnTheCarriagewayAndKeepsBothSides()
        {
            AssetCatalog c = Catalog(out ModPackage package);
            using (package)
            {
                AssetCatalog.Use(c);
                using var world = new World("prop siting");
                EntityManager em = world.EntityManager;
                BuildStreet(em);

                var points = new List<float2>();
                var yaws = new List<float>();
                for (int i = 0; i <= 20; i++)
                {
                    points.Add(new float2(50f, -20f + 2f * i));
                    yaws.Add(0f);
                }

                var row = new PlaceAssetsCommand("test.town/tree", points.ToArray(), yaws.ToArray());
                row.Apply(em, 1);

                List<PlacedAsset> placed = PlacedAssets.All(em);
                Assert.That(placed.Count, Is.EqualTo(row.Placed));
                Assert.That(row.Skipped, Is.GreaterThan(0), "some points fell on the road");
                Assert.That(row.Placed + row.Skipped, Is.EqualTo(points.Count));
                Assert.That(row.Reason, Is.Not.Null.And.Not.Empty);
                Assert.That(row.DidSomething, Is.True, "done in part: it sounds done (#1931)");
                foreach (PlacedAsset p in placed)
                {
                    Assert.That(math.abs(p.Position.y), Is.GreaterThan(3.5f), $"a tree stands on the carriageway at z {p.Position.y}");
                    Assert.That(math.round(p.Position.y) % 2f, Is.EqualTo(0f), "the spacing along the row is kept");
                }

                Assert.That(placed.Exists(p => p.Position.y < 0f), Is.True, "trees remain on one side");
                Assert.That(placed.Exists(p => p.Position.y > 0f), Is.True, "and on the other");
            }
        }

        [Test]
        public void OneTreeOnTheRoadIsRefusedWithAReasonAndOneOnThePavementIsPlaced()
        {
            AssetCatalog c = Catalog(out ModPackage package);
            using (package)
            {
                AssetCatalog.Use(c);
                using var world = new World("prop siting");
                EntityManager em = world.EntityManager;
                BuildStreet(em);

                var onRoad = new PlaceAssetsCommand("test.town/tree", new float2(50f, 0f), 0f);
                onRoad.Apply(em, 1);
                Assert.That(onRoad.Placed, Is.EqualTo(0));
                Assert.That(onRoad.DidSomething, Is.False, "refused (#1931)");
                Assert.That(onRoad.Reason, Is.Not.Null.And.Not.Empty);
                Assert.That(PlacedAssets.All(em), Is.Empty);

                var onPavement = new PlaceAssetsCommand("test.town/tree", new float2(50f, 4.8f), 0f);
                onPavement.Apply(em, 2);
                Assert.That(onPavement.Placed, Is.EqualTo(1), "street trees still work");
                Assert.That(onPavement.Reason, Is.Null);
                Assert.That(onPavement.DidSomething, Is.True);
            }
        }

        [Test]
        public void ThePreviewAsksTheSameQuestionAsTheCommand()
        {
            AssetCatalog c = Catalog(out ModPackage package);
            using (package)
            {
                AssetCatalog.Use(c);
                using var world = new World("prop siting");
                EntityManager em = world.EntityManager;
                BuildStreet(em);

                AssetDefinition tree = c.Find("test.town/tree").Definition;
                string[] refused = PropSiting.Refusals(em, tree, new[] { new float2(0f, 0f), new float2(0f, 5f) }, new[] { 0f, 0f });
                Assert.That(refused, Is.Not.Null);
                Assert.That(refused[0], Is.Not.Null, "on the road");
                Assert.That(refused[1], Is.Null, "on the pavement");
                Assert.That(PropSiting.First(refused), Is.EqualTo(refused[0]));
            }
        }
    }
}
