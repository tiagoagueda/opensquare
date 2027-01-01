using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Replacing in an area in the world (issue #692): what the finder takes
    /// from a rectangle, and roads, placed trees and natural woodland each
    /// replaced through their command and given back by undo.
    /// </summary>
    public class AreaReplaceCommandTests
    {
        const string Lime = "test.green/tree-lime", Oak = "test.green/tree-oak", Bench = "test.green/bench";

        World m_World;
        ModPackage m_Package;
        AssetCatalog m_CatalogBefore;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("area replace");
            MapSession.Open(new TerrainMap(MapDefinition.Create(1024f, 1024f, 8f), new FlatHeightSource(0f)), "Area replace");
            m_CatalogBefore = AssetCatalog.Current;
            var files = new Dictionary<string, string>();
            foreach (string id in new[] { "tree-lime", "tree-oak", "bench" })
            {
                files[$"assets/{id}/asset.toml"] = $"id = \"{id}\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 1\n";
                files[$"assets/{id}/model.glb"] = "x";
            }

            m_Package = ModPackage.FromMemory("id = \"test.green\"\nname = \"t\"\nversion = \"1.0.0\"\n", files);
            AssetCatalog.Current = AssetCatalog.Build(new[] { m_Package }, new List<string>());
        }

        [TearDown]
        public void TearDown()
        {
            AssetCatalog.Current = m_CatalogBefore;
            m_Package.Dispose();
            ForestrySession.Reset();
            MapSession.Close();
            m_World.Dispose();
        }

        static CrossSection Preset(string id) => RoadPresets.Get(id, GameSetup.Current.TrafficSides);

        static AreaSelection Everything => AreaSelection.Drag(-450f, -450f, 450f, 450f);

        void Road(string preset, float z) =>
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-100f, 0f, z), new float3(100f, 0f, z)), Preset(preset), TerraformContext.ScenarioEditor, out _),
                Is.GreaterThan(0));

        CrossSection At(float z) =>
            SegmentCrossSection.Read(Em, RoadNetworkEditor.FindSegment(Em, new float3(0f, 0f, z), RoadSpec.SnapRadius, out _));

        /// <summary>The undo the game keeps for a command that applied at tick 0, with the proof every machine notes.</summary>
        ISimCommand Undo(ISimCommand command, UndoKind kind, int count)
        {
            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(command, 0, 0, 0.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Kind, Is.EqualTo(kind));
            Assert.That(entry.Count, Is.EqualTo(count));
            Assert.That(UndoLedger.NeedsProof(entry.Inverse), Is.True);
            Assert.That(((IValidatedCommand)entry.Inverse).Validate(), Is.Null);
            UndoLedger.Keep(Em, GovernanceActors.LocalPlayer, 0, entry.Inverse);
            entry.Inverse.Apply(Em, 1);
            return entry.Inverse;
        }

        [Test]
        public void TheRectanglesStreetsBecomeAvenuesAndComeBack()
        {
            Road(RoadPresets.LocalStreet, 0f);
            Road(RoadPresets.LocalStreet, 100f);
            Road(RoadPresets.OneWayStreet, 200f);
            AreaReplaceFinder.Found found = AreaReplaceFinder.Find(Em, Everything);
            var streets = new ReplaceKey(ReplaceKind.Roads, RoadPresets.LocalStreet);
            Assert.That(found.Rows.Count, Is.EqualTo(2));
            Assert.That(found.Rows.Single(r => r.Key.Equals(streets)).Count, Is.EqualTo(found.Of(streets).Count));
            Assert.That(AreaReplaceFinder.Find(Em, AreaSelection.Drag(-50f, -450f, 450f, 450f)).Rows, Is.Empty, "a road counts when all of it is inside");

            float3[] points = found.Of(streets).Select(i => i.Point).ToArray();
            var replace = new ReplaceRoadsCommand(points, Preset(RoadPresets.Avenue), TerraformContext.ScenarioEditor);
            Assert.That(replace.Validate(), Is.Null);
            replace.Apply(Em, 0);
            Assert.That(replace.Reason, Is.Null);
            Assert.That(replace.Changed, Is.EqualTo(points.Length));
            Assert.That(At(0f).Id, Is.EqualTo(RoadPresets.Avenue));
            Assert.That(At(100f).Id, Is.EqualTo(RoadPresets.Avenue));
            Assert.That(At(200f).Id, Is.EqualTo(RoadPresets.OneWayStreet), "another row stays");

            var undo = (UndoNetworkEditCommand)Undo(replace, UndoKind.SectionChange, points.Length);
            Assert.That(undo.Reason, Is.Null);
            Assert.That(undo.Undone, Is.EqualTo(points.Length));
            Assert.That(At(0f).Id, Is.EqualTo(RoadPresets.LocalStreet));
            Assert.That(At(100f).Id, Is.EqualTo(RoadPresets.LocalStreet));
        }

        [Test]
        public void AStreetDoesNotBecomeTrackAndTheSameAgainChangesNothing()
        {
            Road(RoadPresets.LocalStreet, 0f);
            var point = new[] { new float3(0f, 0f, 0f) };
            var track = new ReplaceRoadsCommand(point, Preset(RoadPresets.TramTrack), TerraformContext.ScenarioEditor);
            track.Apply(Em, 0);
            Assert.That(track.Changed, Is.EqualTo(0));
            Assert.That(track.Skipped, Is.EqualTo(1));
            Assert.That(track.Reason, Is.Not.Null);
            Assert.That(At(0f).Id, Is.EqualTo(RoadPresets.LocalStreet));
            Assert.That(BuildUndo.EntryOf(track, 0, 0, 0.0), Is.Null);

            var same = new ReplaceRoadsCommand(point, Preset(RoadPresets.LocalStreet), TerraformContext.ScenarioEditor);
            same.Apply(Em, 0);
            Assert.That(same.Changed, Is.EqualTo(0));
            Assert.That(same.Reason, Is.Not.Null);
        }

        [Test]
        public void ReplacingRoadsNeedsTheOfficeOfWhatTheyBecome()
        {
            Road(RoadPresets.LocalStreet, 0f);
            var point = new[] { new float3(0f, 0f, 0f) };
            Assert.That(new ReplaceRoadsCommand(point, Preset(RoadPresets.Avenue)).PermissionsIn(Em).ToArray(), Is.EqualTo(new[] { Permissions.RoadsBuild }));
            CrossSection motorway = Preset(RoadPresets.Motorway);
            string needed = RoadCosts.IsState(motorway) ? RoadCosts.StatePermission(motorway) : Permissions.RoadsBuild;
            Assert.That(new ReplaceRoadsCommand(point, motorway).PermissionsIn(Em).ToArray(), Is.EqualTo(new[] { needed }));
        }

        [Test]
        public void MoreThanOneGoHoldsIsRefusedAndAFullGoCanBeUndone()
        {
            CrossSection avenue = Preset(RoadPresets.Avenue);
            Assert.That(new ReplaceRoadsCommand(new float3[AreaSelection.MaxItems], avenue).Validate(), Is.Null);
            Assert.That(new ReplaceRoadsCommand(new float3[AreaSelection.MaxItems + 1], avenue).Validate(), Is.Not.Null);
            Assert.That(new ReplaceRoadsCommand(new float3[1], null).Validate(), Is.Not.Null);
            Assert.That(new ReplacePlacedAssetsCommand(new int[AreaSelection.MaxItems + 1], Lime, Oak).Validate(), Is.Not.Null);
            Assert.That(new ReplacePlacedAssetsCommand(new[] { 1 }, null, Oak).Validate(), Is.Not.Null);

            var edits = new List<SectionEdit>();
            for (int i = 0; i < AreaSelection.MaxItems; i++) edits.Add(new SectionEdit(new float3(i, 0f, 0f), avenue, avenue, 0, 0));
            Assert.That(UndoNetworkEditCommand.ForSections(1, edits, TerraformContext.Game).Validate(), Is.Null);
        }

        [Test]
        public void TreesBecomeAnotherSpeciesWhereTheyStandAndComeBack()
        {
            uint lime = AssetCatalog.Current.Find(Lime).Key;
            int first = PlacedAssets.Place(Em, lime, new float2(10f, 10f), 30f, PlacementFrame.Identity, 1.1f);
            int second = PlacedAssets.Place(Em, lime, new float2(20f, 10f), 0f);
            int bench = PlacedAssets.Place(Em, AssetCatalog.Current.Find(Bench).Key, new float2(30f, 10f), 0f);
            AreaReplaceFinder.Found found = AreaReplaceFinder.Find(Em, Everything);
            var limes = new ReplaceKey(ReplaceKind.Trees, Lime);
            Assert.That(found.Of(limes).Select(i => i.PlacedId), Is.EquivalentTo(new[] { first, second }));
            Assert.That(found.Rows.Select(r => r.Key), Has.Member(new ReplaceKey(ReplaceKind.Props, Bench)));

            uint version = PlacedAssets.Version(Em);
            var replace = new ReplacePlacedAssetsCommand(new[] { first, second, bench }, Lime, Oak);
            Assert.That(CommandPermissions.For(replace), Is.EqualTo(Permissions.PropsPlace));
            Assert.That(replace.PlacesIn(Em).Count(), Is.EqualTo(3));
            replace.Apply(Em, 0);
            Assert.That(replace.Reason, Is.Null);
            Assert.That(replace.SwappedIds, Is.EquivalentTo(new[] { first, second }), "the bench is no lime tree");
            Assert.That(PlacedAssets.Version(Em), Is.GreaterThan(version), "the view follows");
            PlacedAsset now = PlacedAssets.All(Em).Single(a => a.Id == first);
            Assert.That(now.AssetKey, Is.EqualTo(AssetCatalog.Current.Find(Oak).Key));
            Assert.That(now.Yaw, Is.EqualTo(30f));
            Assert.That(now.SizeFactor, Is.EqualTo(1.1f).Within(0.001f));

            PlacedAssets.Remove(Em, new[] { second });
            var undo = (UndoReplacedAssetsCommand)Undo(replace, UndoKind.AreaReplace, 2);
            Assert.That(undo.Undone, Is.EqualTo(1), "one is gone since");
            Assert.That(PlacedAssets.All(Em).Single(a => a.Id == first).AssetKey, Is.EqualTo(lime));
            undo.Apply(Em, 2);
            Assert.That(undo.Reason, Is.EqualTo(UndoLedger.NotYours), "once only");
        }

        [Test]
        public void ATreeStaysWhereTheNewOneMayNotStand()
        {
            uint lime = AssetCatalog.Current.Find(Lime).Key;
            int free = PlacedAssets.Place(Em, lime, new float2(0f, 60f), 0f);
            int blocked = PlacedAssets.Place(Em, lime, new float2(0f, 0f), 0f);
            Road(RoadPresets.LocalStreet, 0f);
            var replace = new ReplacePlacedAssetsCommand(new[] { free, blocked }, Lime, Oak);
            replace.Apply(Em, 0);
            Assert.That(replace.SwappedIds, Is.EqualTo(new[] { free }));
            Assert.That(replace.Skipped, Is.EqualTo(1));
            Assert.That(replace.Reason, Is.EqualTo("There is a road or a track in the way."));
            Assert.That(PlacedAssets.All(Em).Single(a => a.Id == blocked).AssetKey, Is.EqualTo(lime));

            var wrong = new ReplacePlacedAssetsCommand(new[] { blocked }, Lime, Bench);
            wrong.Apply(Em, 0);
            Assert.That(wrong.SwappedIds, Is.Empty, "a tree for a tree");
            Assert.That(wrong.Reason, Is.Not.Null);
        }

        // ---- Natural woodland -------------------------------------------------

        static ForestStands Woods()
        {
            ForestStands forest = ForestrySession.Current;
            forest.Sync((x, z) => 6, null, null); // natural land everywhere
            return forest;
        }

        [Test]
        public void TheStatesOfficeSwapsTheWoodsAndUndoesIt()
        {
            ForestStands forest = Woods();
            var all = new SwapWoodlandCommand(-200f, -200f, 200f, 200f, 0f, TreeKind.Conifer);
            all.Apply(Em, 0);
            AreaSelection area = WoodlandPermit.Area(-200f, -200f, 200f, 200f, 0f);
            int stands = WoodlandClearing.Find(forest, area, out _).Count;
            Assert.That(stands, Is.GreaterThan(0));
            Assert.That(WoodlandSwap.Find(forest, area, TreeKind.Conifer, out _), Is.Empty);

            var swap = new SwapWoodlandCommand(-200f, -200f, 200f, 200f, 0f, TreeKind.Broadleaf);
            swap.Apply(Em, 0);
            Assert.That(swap.Reason, Is.Null);
            Assert.That(swap.Stands.Length, Is.EqualTo(stands));
            AreaReplaceFinder.Found found = AreaReplaceFinder.Find(Em, area);
            Assert.That(found.Rows.Single().Key, Is.EqualTo(new ReplaceKey(ReplaceKind.Woodland, "broadleaf")));
            Assert.That(found.Rows.Single().Count, Is.EqualTo(stands));

            var undo = (UndoWoodlandSwapCommand)Undo(swap, UndoKind.AreaReplace, stands);
            Assert.That(undo.Undone, Is.EqualTo(stands));
            Assert.That(WoodlandSwap.Find(forest, area, TreeKind.Conifer, out _), Is.Empty);

            var again = new SwapWoodlandCommand(-200f, -200f, 200f, 200f, 0f, TreeKind.Conifer);
            again.Apply(Em, 0);
            Assert.That(again.Reason, Is.Not.Null, "they are that already");
            Assert.That(BuildUndo.EntryOf(again, 0, 0, 0.0), Is.Null);
        }

        [Test]
        public void SwappingWoodsIsTheStatesAndAskedForLikeClearingThem()
        {
            Assert.That(CommandPermissions.For(new SwapWoodlandCommand(0f, 0f, 100f, 100f, 0f, TreeKind.Conifer)), Is.EqualTo(Permissions.StateOversight));
            Assert.That(CommandPermissions.For(new StateSwapWoodlandCommand(0f, 0f, 100f, 100f, 0f, TreeKind.Conifer)), Is.EqualTo(Permissions.StateOversight));
            Assert.That(CommandPermissions.For(new LobbyForWoodlandSwapCommand(0f, 0f, 100f, 100f, 0f, TreeKind.Conifer)), Is.EqualTo(Permissions.PoliticsLobby));
            Assert.That(new LobbyForWoodlandSwapCommand(0f, 0f, 100f, 100f, 0f, TreeKind.Conifer, 20000).Validate(), Is.Not.Null, "a share over 100 %");
            Assert.That(new SwapWoodlandCommand(0f, 0f, Core.Terrain.MapDefinition.MaxSide * 2f, 100f, 0f, TreeKind.Conifer).Validate(), Is.Not.Null, "off the map");
            Assert.That(new SwapWoodlandCommand(0f, 0f, 100f, 100f, 0f, (TreeKind)7).Validate(), Is.Not.Null, "no such trees");
        }

        [Test]
        public void TheMayorsRequestsReachTheStateWithTheCityPayingTheFee()
        {
            // The state took no request whose whole cost is the city's: neither permit could be asked for.
            Woods();
            new SwapWoodlandCommand(-200f, -200f, 200f, 200f, 0f, TreeKind.Conifer).Apply(Em, 0);
            long start = Core.Calendar.GameCalendar.ToMilliseconds(2026, 1, 1);
            var w = new PoliticsWorld(new SimpleRules(), new PoliticsServices { Voters = new StubVoters { Count = () => 800, Seed = 5 } }, 5, start);
            w.StepDay(start);
            PoliticsSession.Use(w);
            try
            {
                new LobbyForWoodlandSwapCommand(-200f, -200f, 200f, 200f, 0f, TreeKind.Broadleaf).Apply(Em, 1);
                new LobbyForWoodlandCommand(-200f, -200f, 200f, 200f, 0f).Apply(Em, 1);
                Assert.That(w.Lobbies.Select(r => r.Target), Is.EquivalentTo(new[] { WoodlandSwapPermit.Target, WoodlandPermit.Target }));
                Assert.That(w.Lobbies.All(r => r.StateShareCents == 0 && r.CityShareCents == r.CostCents), Is.True);
            }
            finally
            {
                PoliticsSession.Use(null);
            }
        }

        [Test]
        public void TheStatesSwapKeepsItsAreaAndKindInASavedProposal()
        {
            var payload = new StateSwapWoodlandCommand(10f, 20f, 300f, 400f, 30f, TreeKind.Broadleaf);
            Assert.That(payload.PayloadId, Is.EqualTo("state.woodland-swap"));
            using var ms = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(ms)) payload.WritePayload(w);
            byte[] bytes = ms.ToArray();
            using var r = new System.IO.BinaryReader(new System.IO.MemoryStream(bytes));
            var back = (StateSwapWoodlandCommand)ProposalPayloads.Reader(payload.PayloadId)(r);
            Assert.That(new[] { back.X0, back.Z0, back.X1, back.Z1, back.AngleDegrees }, Is.EqualTo(new[] { 10f, 20f, 300f, 400f, 30f }));
            Assert.That(back.To, Is.EqualTo(TreeKind.Broadleaf));
        }
    }
}
