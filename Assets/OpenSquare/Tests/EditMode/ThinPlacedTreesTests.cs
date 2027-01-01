using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Simulation.Assets;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The forest brush thins trees and nothing else, the same trees on every machine (issue #698). Unity only.</summary>
    public class ThinPlacedTreesTests
    {
        static AssetCatalog Catalog(out ModPackage package)
        {
            var files = new Dictionary<string, string>
            {
                ["assets/tree-oak/asset.toml"] = "id = \"tree-oak\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 6\ndepth_m = 6\nheight_m = 12\n",
                ["assets/tree-oak/model.glb"] = "glb",
                ["assets/bench/asset.toml"] = "id = \"bench\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 2\ndepth_m = 0.6\nheight_m = 1\n",
                ["assets/bench/model.glb"] = "glb",
            };
            package = ModPackage.FromMemory("id = \"test.wood\"\nname = \"Test wood\"\nversion = \"1.0.0\"\n", files);
            var errors = new List<string>();
            AssetCatalog c = AssetCatalog.Build(new[] { package }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return c;
        }

        [TearDown]
        public void TearDown() => AssetCatalog.Use(null);

        static List<int> ThinOnce(int seed)
        {
            using var world = new World("thin trees");
            EntityManager em = world.EntityManager;
            var points = new List<float2>();
            var yaws = new List<float>();
            for (int i = 0; i < 40; i++)
            {
                points.Add(new float2(i % 8 * 4f, i / 8 * 4f));
                yaws.Add(0f);
            }

            new PlaceAssetsCommand("test.wood/tree-oak", points.ToArray(), yaws.ToArray()).Apply(em, 0);
            new PlaceAssetsCommand("test.wood/bench", new[] { new float2(2f, 2f), new float2(6f, 6f) }, new[] { 0f, 0f }).Apply(em, 0);
            Assert.That(PlacedAssets.All(em).Count, Is.EqualTo(42));

            // 50 trees a hectare over a 20 m brush keep 6 of the 40 (all inside it: they stand within 16 m of the middle).
            var thin = new ThinPlacedTreesCommand(new float2(14f, 8f), 20f, 50f, seed);
            Assert.That(thin.Validate(), Is.Null);
            thin.Apply(em, 0);
            List<PlacedAsset> left = PlacedAssets.All(em);
            Assert.That(thin.Removed, Is.EqualTo(40 - ForestBrush.Target(20f, 50f)));
            Assert.That(left.Count, Is.EqualTo(42 - thin.Removed));
            uint bench = AssetCatalog.KeyOf("test.wood/bench");
            Assert.That(left.Count(a => a.AssetKey == bench), Is.EqualTo(2), "only trees are thinned");
            return left.Select(a => a.Id).ToList();
        }

        [Test]
        public void ThinningTakesSomeTreesAndTheSameOnesForTheSameSeed()
        {
            AssetCatalog c = Catalog(out ModPackage package);
            using (package)
            {
                AssetCatalog.Use(c);
                List<int> a = ThinOnce(11);
                List<int> b = ThinOnce(11);
                Assert.That(b, Is.EqualTo(a));
            }
        }

        [Test]
        public void ThinningWhereNoTreeStandsDoesNothingAndSaysNothing()
        {
            using var world = new World("thin nothing");
            var thin = new ThinPlacedTreesCommand(new float2(14f, 8f), 20f, 50f, 1);
            thin.Apply(world.EntityManager, 0);
            Assert.That(Core.Notifications.CommandRefusalText.Of(thin), Is.Null);
            Assert.That(thin.DidSomething, Is.False, "no sound of its own (#1931)");
        }

        [Test]
        public void ARadiusOrShareOutOfBoundsIsRefused()
        {
            var thin = new ThinPlacedTreesCommand(float2.zero, 20f, 300f, 1);
            Assert.That(thin.Validate(), Is.Null);
            typeof(ThinPlacedTreesCommand).GetField("Density").SetValue(thin, 1e9f);
            Assert.That(thin.Validate(), Is.Not.Null);
            typeof(ThinPlacedTreesCommand).GetField("Density").SetValue(thin, 300f);
            typeof(ThinPlacedTreesCommand).GetField("Radius").SetValue(thin, 5000f);
            Assert.That(thin.Validate(), Is.Not.Null);
        }
    }
}
