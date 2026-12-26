using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A tunnel may not be driven through a landmark that lies below ground, nor under a building put down by hand
    /// (issue #1684, <see cref="PlacedUnderground"/>): the road tool refuses it and says why, a deeper tunnel passes,
    /// the scenario editor and god mode may pierce it, and a real map's import builds its lines as mapped.
    /// </summary>
    public class PlacedUndergroundTests
    {
        /// <summary>Ground at 20 m with a hill 40 m high centred on the origin (as <see cref="UndergroundTests"/>).</summary>
        sealed class Hill : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + 40f * math.exp(-math.lengthsq(p) / (120f * 120f));
                }
            }

            public void Dispose()
            {
            }
        }

        static string Asset(string id, string type, double depth) => "id = \"" + id + "\"\nname = \"" + id + "\"\ntype = \"" + type + @"""
model = ""model.glb""
width_m = 30.0
depth_m = 30.0
height_m = 4.0

[underground]
basement_levels = 1
depth_m = " + depth.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + @"
footprint = [[-15.0, -15.0], [15.0, -15.0], [15.0, 15.0], [-15.0, 15.0]]
";

        static readonly Bezier3 ThroughTheHill = Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0));

        World m_World;
        EntityManager Em => m_World.EntityManager;
        AssetCatalog m_OldCatalog, m_Catalog;
        GameSetup m_OldSetup;
        ModPackage m_Package;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Placed Underground Test World");
            m_OldCatalog = AssetCatalog.Current;
            m_OldSetup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = false;
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Hill()), "Hill");
            var files = new Dictionary<string, string>();
            foreach ((string id, string type, double depth) in new[]
                     {
                         ("catacombs", "landmark", 55.0), // the hill top is at 60 m, the tunnel at about 20 m
                         ("crypt", "landmark", 8.0),
                         ("pumping-hall", "utility", 55.0),
                         ("old-oak", "prop", 55.0),
                     })
            {
                files["assets/" + id + "/asset.toml"] = Asset(id, type, depth);
                files["assets/" + id + "/model.glb"] = "x";
            }

            // Bridges along z, over the tunnel along x (#1686): one with a pier on its line, one with it between two, one that floats and one that does not say.
            foreach ((string id, string foundations) in new[]
                     {
                         ("bridge-on-it", "foundations = [[0.0, 0.0, 10.0, 5.0, 55.0]]"),
                         ("bridge-over-it", "foundations = [[0.0, -40.0, 10.0, 5.0, 55.0], [0.0, 40.0, 10.0, 5.0, 55.0]]"),
                         ("bridge-afloat", "foundations = []"),
                         ("bridge-unsaid", "footprint = [[-15.0, -15.0], [15.0, -15.0], [15.0, 15.0], [-15.0, 15.0]]"),
                     })
            {
                files["assets/" + id + "/asset.toml"] = Asset(id, "landmark", 55.0).Replace("footprint = [[-15.0, -15.0], [15.0, -15.0], [15.0, 15.0], [-15.0, 15.0]]",
                    foundations) + "\n[deck-road]\nnetwork = \"road\"\npreset = \"core.motorway\"\nlanes = [2, 2]\nline = [[0.0, 20.0, -15.0], [0.0, 20.0, 15.0]]\n";
                files["assets/" + id + "/model.glb"] = "x";
            }

            m_Package = ModPackage.FromMemory("id = \"test.below\"\nname = \"t\"\nversion = \"1.0.0\"\n", files);
            var errors = new List<string>();
            m_Catalog = AssetCatalog.Build(new[] { m_Package }, errors);
            Assert.That(errors, Is.Empty);
            AssetCatalog.Current = m_Catalog;
        }

        [TearDown]
        public void TearDown()
        {
            GameSession.IsScenarioEditor = false;
            GameSetup.Current = m_OldSetup;
            AssetCatalog.Current = m_OldCatalog;
            m_Package?.Dispose();
            m_Package = null;
            MapSession.Close();
            GroundModel.Current = null;
            RoadEngineering.Reset();
            m_World.Dispose();
        }

        void Place(string id) => PlacedAssets.Place(Em, m_Catalog.FindLoose(id).Key, float2.zero, 0f);

        RoadPlan Tunnel() => RoadNetworkEditor.Plan(Em, ThroughTheHill, null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game);

        [Test]
        public void ATunnelThroughAnUndergroundLandmarkIsRefusedAndSaysWhy()
        {
            RoadPlan free = Tunnel();
            Assert.That(free.Valid, Is.True, free.Issue + " " + free.Tunnel.Problem);

            Place("catacombs");
            RoadPlan plan = Tunnel();
            Assert.That(plan.Valid, Is.False);
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.Tunnel));
            Assert.That(plan.Tunnel.Problem, Is.EqualTo("Runs into what a landmark keeps below ground."));
            Assert.That(plan.Tunnel.BlockedBy, Is.EqualTo(UndergroundKind.Foundation));
            int built = RoadNetworkEditor.BuildRoad(Em, ThroughTheHill, null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, out _, out _);
            Assert.That(built, Is.LessThanOrEqualTo(0), "nothing is built through it");
        }

        [Test]
        public void ATunnelUnderAShallowLandmarkPasses()
        {
            Place("crypt"); // 8 m deep under a hill top 40 m over the tunnel
            RoadPlan plan = Tunnel();
            Assert.That(plan.Valid, Is.True, plan.Issue + " " + plan.Tunnel.Problem);
        }

        [Test]
        public void ABuildingPutDownByHandKeepsItsBasementAndAPropKeepsNothing()
        {
            Place("old-oak");
            RoadPlan underATree = Tunnel();
            Assert.That(underATree.Valid, Is.True, underATree.Issue + " " + underATree.Tunnel.Problem);

            Place("pumping-hall");
            RoadPlan plan = Tunnel();
            Assert.That(plan.Valid, Is.False);
            Assert.That(plan.Tunnel.Problem, Is.EqualTo("Runs into the basement of a building."));
        }

        [Test]
        public void GodModeAndTheScenarioEditorMayPierceIt()
        {
            Place("catacombs");
            Assert.That(Tunnel().Valid, Is.False);

            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            RoadPlan god = Tunnel();
            Assert.That(god.Valid, Is.True, god.Issue + " " + god.Tunnel.Problem);

            GameSetup.Current = new GameSetup();
            Assert.That(Tunnel().Valid, Is.False);
            GameSession.IsScenarioEditor = true;
            RoadPlan editor = Tunnel();
            Assert.That(editor.Valid, Is.True, editor.Issue + " " + editor.Tunnel.Problem);
        }

        [Test]
        public void ARealMapsImportBuildsItsLineAsMapped()
        {
            Place("catacombs");
            using (PlacedUnderground.AsMapped())
            {
                RoadPlan mapped = Tunnel();
                Assert.That(mapped.Valid, Is.True, mapped.Issue + " " + mapped.Tunnel.Problem);
                int built = RoadNetworkEditor.BuildRoad(Em, ThroughTheHill, null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, out _, out _);
                Assert.That(built, Is.GreaterThan(0));
            }

            // The mapped tunnel stays; a second one beside it, through the same landmark, is the player's and is refused.
            Bezier3 beside = Bezier3.Line(new float3(-400, 0, 10), new float3(400, 0, 10));
            RoadPlan later = RoadNetworkEditor.Plan(Em, beside, null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game);
            Assert.That(later.Valid, Is.False);
        }

        [Test]
        public void ATunnelRunsBetweenAPlacedBridgesFoundationsButNotThroughOne()
        {
            foreach (string id in new[] { "bridge-over-it", "bridge-afloat", "bridge-unsaid" })
            {
                Place(id);
                RoadPlan passes = Tunnel();
                Assert.That(passes.Valid, Is.True, id + ": " + passes.Issue + " " + passes.Tunnel.Problem);
            }

            Assert.That(UndergroundIndex.Collect(Em).FindAll(v => AssetUnderground.IsBridge(v.Owner)).Count, Is.EqualTo(2), "of the first only");

            Place("bridge-on-it");
            RoadPlan plan = Tunnel();
            Assert.That(plan.Valid, Is.False);
            Assert.That(plan.Tunnel.Problem, Is.EqualTo("Runs into the foundations of a bridge."));

            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            Assert.That(Tunnel().Valid, Is.True, "in god mode");
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = true;
            Assert.That(Tunnel().Valid, Is.True, "in the scenario editor");
            GameSession.IsScenarioEditor = false;
            using (PlacedUnderground.AsMapped()) Assert.That(Tunnel().Valid, Is.True, "as a real map has it");
        }

        [Test]
        public void TheIndexListsItAndTheViewShowsItEvenWherePierced()
        {
            Place("catacombs");
            Place("old-oak");
            List<UndergroundVolume> placed = UndergroundIndex.Collect(Em).FindAll(v => AssetUnderground.IsPlaced(v.Owner));
            Assert.That(placed.Count, Is.EqualTo(1), "the landmark, not the tree");
            Assert.That(AssetUnderground.IsLandmark(placed[0].Owner), Is.True);
            Assert.That(placed[0].Top, Is.EqualTo(60f).Within(0.5f));
            Assert.That(placed[0].Bottom, Is.LessThan(60f - 55f));

            // Other works are refused in it too, and say the same.
            UndergroundVolume[] carPark = { UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.CarPark, -1), 0f, 0f, new NVector2(1f, 0f), 20f, 20f, 60f, 50f) };
            ClashVerdict verdict = UndergroundIndex.Judge(Em, carPark, UndergroundKind.CarPark);
            Assert.That(verdict.Blocked, Is.True);
            Assert.That(UndergroundIndex.BlockedText(verdict.BlockedBy), Is.EqualTo("Runs into what a landmark keeps below ground."));

            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            Assert.That(UndergroundIndex.Collect(Em).Exists(v => AssetUnderground.IsPlaced(v.Owner)), Is.False, "a check does not see it in god mode");
            using (PlacedUnderground.Shown())
            {
                Assert.That(UndergroundIndex.Collect(Em).Exists(v => AssetUnderground.IsPlaced(v.Owner)), Is.True, "the underground view does");
            }
        }
    }
}
