using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A city import's road mapped through a real landmark's pier (issue #1212, RoadNetworkEditor.ImportLandmarks.cs).
    /// The Águas Livres Aqueduct's piers are spaced by estimate along its OSM outline, and two of them stood on the
    /// Eixo Norte-Sul and its slip road at Campo Grande, which pass between the real ones: both were refused (a pier,
    /// and a bridge asked to clear the pier's top) and 279 routes of the wave 2 run broke there. An import builds the
    /// road as mapped and warns; the player's road through the same pier is still refused.
    /// </summary>
    public class OsmImportLandmarkPierTests
    {
        /// <summary>A landmark that is one pier, 6 m square and 30 m tall, at its origin.</summary>
        const string Pier = @"id = ""arcade""
name = ""An arcade""
type = ""landmark""
model = ""model.glb""
width_m = 6.0
depth_m = 6.0
height_m = 30.0

[clearance]
solids = [[0.0, 0.0, 3.0, 3.0, 30.0]]
";

        World m_World;
        EntityManager Em => m_World.EntityManager;
        AssetCatalog m_OldCatalog;
        ModPackage m_Package;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("OSM Import Landmark Pier Test World");
            m_OldCatalog = AssetCatalog.Current;
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Flat");
            var files = new Dictionary<string, string>
            {
                ["assets/arcade/asset.toml"] = Pier,
                ["assets/arcade/model.glb"] = "x",
            };
            m_Package = ModPackage.FromMemory("id = \"test.arcades\"\nname = \"t\"\nversion = \"1.0.0\"\n", files);
            var errors = new List<string>();
            AssetCatalog catalog = AssetCatalog.Build(new[] { m_Package }, errors);
            Assert.That(errors, Is.Empty);
            AssetCatalog.Current = catalog;
            CatalogAsset asset = catalog.FindLoose("arcade");
            Assert.That(asset?.Definition.Clearance, Is.Not.Null);
            PlacedAssets.Place(Em, asset.Key, float2.zero, 0f);
        }

        [TearDown]
        public void TearDown()
        {
            ImportStreetsCommand.KeepRefusals = false;
            AssetCatalog.Current = m_OldCatalog;
            m_Package?.Dispose();
            m_Package = null;
            MapSession.Close();
            BridgeRules.Current = null;
            m_World.Dispose();
        }

        static OsmStreetProfile Street(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        /// <summary>A trunk road 800 m long on the X axis, through the pier at the origin: its middle 300 m with <paramref name="middle"/>'s tags.</summary>
        static OsmStreetNetwork Through(params string[] middle)
        {
            var positions = new Dictionary<long, NVector2>
            {
                [1] = new NVector2(-400, 0), [2] = new NVector2(-150, 0), [3] = new NVector2(150, 0), [4] = new NVector2(400, 0),
            };
            var ways = new List<(long, OsmStreetProfile, long[])>
            {
                (10, Street("highway", "trunk"), new long[] { 1, 2 }),
                (11, Street(middle), new long[] { 2, 3 }),
                (12, Street("highway", "trunk"), new long[] { 3, 4 }),
            };
            return OsmStreetNetwork.FromWays(ways, positions, new NVector2(-1000, -1000), new NVector2(1000, 1000));
        }

        [Test]
        public void ThePlayersRoadThroughALandmarksPierIsRefused()
        {
            RoadPlan ground = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-300f, 0f, 0f), new float3(300f, 0f, 0f)), null,
                RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor);
            Assert.That(ground.Issue, Is.EqualTo(RoadPlan.Problem.Pier));
            Assert.That(ground.ThroughLandmark, Is.False);

            RoadPlan lifted = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-300f, 0f, 0f), new float3(300f, 0f, 0f)), null,
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, shape: new RoadShape(BridgeStyle.Auto, 8f, 8f));
            Assert.That(lifted.Valid, Is.False, "a viaduct below the pier's top runs into it");
        }

        [TestCase("highway", "trunk")]
        [TestCase("highway", "trunk", "bridge", "yes", "layer", "1")]
        public void AnImportedRoadMappedThroughALandmarksPierIsBuiltWithAWarning(params string[] tags)
        {
            string what = string.Join(" ", tags);
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(Through(tags));
            command.Apply(Em, 0);
            Assert.That(command.Refused, Is.Zero, what + ": " + string.Join(", ", command.Refusals.Select(r => r.First + " " + r.FirstDetail)));
            Assert.That(command.Segments, Is.GreaterThan(0), what);
            Assert.That(command.OverLimit.Select(r => r.First), Has.Member(RoadPlan.Problem.Pier), what + ": the audit is told");
            Assert.That(command.OverLimit.Single(r => r.First == RoadPlan.Problem.Pier).FirstDetail, Is.EqualTo(ImportStreetsCommand.ThroughLandmarkDetail));
            Assert.That(RoadNetworkEditor.TakeThroughLandmark(), Is.False, what + ": the import took its note");

            // The player's road tool is back to its own rules once the import is done.
            RoadPlan after = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(0f, 0f, -300f), new float3(0f, 0f, 300f)), null,
                RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor);
            Assert.That(after.Valid, Is.False, what);
            Assert.That(after.ThroughLandmark, Is.False, what);
        }

        [Test]
        public void AnImportedRoadBesideALandmarksPierHasNoWarning()
        {
            var positions = new Dictionary<long, NVector2> { [1] = new NVector2(-300, 40), [2] = new NVector2(300, 40) };
            var ways = new List<(long, OsmStreetProfile, long[])> { (10, Street("highway", "trunk"), new long[] { 1, 2 }) };
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(OsmStreetNetwork.FromWays(ways, positions, new NVector2(-1000, -1000), new NVector2(1000, 1000)));
            command.Apply(Em, 0);
            Assert.That(command.Refused, Is.Zero);
            Assert.That(command.OverLimit, Is.Empty);
        }
    }
}
