using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Commands.Net;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Modding;
using OpenSquare.Core.People;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A landmark in several pieces put down as one blueprint (#1623, the first trial of format 3; #1587): a new game on
    /// a real map places the whole and not its pieces a second time, the whole is remembered and saved, nobody moves
    /// or removes one unit, the whole goes as one, it draws its visitors once, and the loose pieces of an older save
    /// are grouped.
    /// </summary>
    public class PlacedBlueprintTests
    {
        const string Manifest = "id = \"test.spans\"\nname = \"Spans\"\nversion = \"2.1.0\"\n";
        const string Key = "test.spans/blueprints/two-spans";

        // The map: 4 km across, centred where the two spans meet.
        const double Lat = 40.0, Lon = -8.0;

        static readonly double HalfSpan = 100.0 / AssetLocation.MetresPerDegree;

        static string Span(string id, double lat, double height, string preset = "core.motorway") => FormattableString.Invariant($@"id = ""{id}""
name = ""Span {id}""
type = ""landmark""
model = ""model.glb""
width_m = 20.0
depth_m = 200.0
height_m = {height}

[landmark]
unique = true
real_name = ""Span""

[location]
latitude = {lat}
longitude = {Lon}
heading_deg = 0.0

[deck-road]
network = ""road""
preset = ""{preset}""
lanes = [2, 2]
line = [[0.0, 20.0, -100.0], [0.0, 20.0, 100.0]]
");

        // A third real thing on the map that is no part of the blueprint, and a bench.
        static readonly string Tower = FormattableString.Invariant($@"id = ""tower""
name = ""Tower""
type = ""landmark""
model = ""model.glb""
width_m = 10.0
depth_m = 10.0
height_m = 60.0

[landmark]
unique = true
real_name = ""Tower""

[location]
latitude = {Lat}
longitude = {Lon + 0.01}
");

        const string Bench = "id = \"bench\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 1.8\ndepth_m = 0.6\nheight_m = 0.9\n";

        const string TwoSpans = @"{
  ""format"": 3, ""requires"": [""landmark"", ""units""], ""name"": ""Two spans"",
  ""real_map"": {""off_map"": ""clip""},
  ""landmark"": {""real_name"": ""Two Spans"", ""unique"": true, ""location"": {""latitude"": 40.0, ""longitude"": -8.0}},
  ""units"": [
    {""id"": ""north"", ""asset"": ""test.spans/a"", ""x"": 0, ""z"": 100, ""yaw"": 0},
    {""id"": ""south"", ""asset"": ""test.spans/b"", ""x"": 0, ""z"": -100, ""yaw"": 0}
  ]
}";

        World m_World;
        ModPackage m_Package;
        EntityManager Em => m_World.EntityManager;
        Core.Setup.GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            m_Setup = Core.Setup.GameSetup.Current;
            m_World = new World("Placed Blueprint Test World");
            m_Clock = Entity.Null;
            MapDefinition d = MapDefinition.Create(4096f, 4096f, 8f);
            d.CentreLatitude = Lat;
            d.CentreLongitude = Lon;
            MapSession.Open(new TerrainMap(d, new FlatHeightSource(0f)), "Real");

            Spans("core.motorway");

            var problems = new List<string>();
            Blueprint blueprint = Blueprint.Parse(TwoSpans, problems, fromPackage: true);
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            var catalog = new BlueprintCatalog();
            BlueprintEntry entry = BlueprintCatalog.Entry("test.spans", "blueprints/two-spans.json", blueprint, null);
            entry.PackageVersion = "2.1.0";
            catalog.Put(entry);
            BlueprintCatalog.Current = catalog;
        }

        /// <summary>
        /// The package's assets, the two spans carrying a road of <paramref name="preset"/>: the state's motorway as the
        /// fixture starts, or one of the city's own (<see cref="CitysSpans"/>). Who owns what a landmark carries builds
        /// it and pays it (#1665).
        /// </summary>
        void Spans(string preset)
        {
            m_Package?.Dispose();
            var files = new Dictionary<string, string>
            {
                ["assets/a/asset.toml"] = Span("a", Lat + HalfSpan, 30.0, preset),
                ["assets/b/asset.toml"] = Span("b", Lat - HalfSpan, 90.0, preset), // the taller one draws more visitors
                ["assets/tower/asset.toml"] = Tower,
                ["assets/bench/asset.toml"] = Bench,
            };
            foreach (string id in new[] { "a", "b", "tower", "bench" }) files[$"assets/{id}/model.glb"] = "glb";
            m_Package = ModPackage.FromMemory(Manifest, files);
            var errors = new List<string>();
            AssetCatalog.Use(AssetCatalog.Build(new[] { m_Package }, errors));
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        /// <summary>The two spans carry an avenue of the city's: the landmark is the city's to build and to pay.</summary>
        void CitysSpans() => Spans("core.avenue");

        [TearDown]
        public void TearDown()
        {
            BlueprintCatalog.Current = null;
            Core.Economy.EconomySession.Reset();
            Core.Setup.GameSetup.Current = m_Setup;
            AssetCatalog.Use(null);
            m_Package.Dispose();
            m_Package = null;
            MapSession.Close();
            m_World.Dispose();
        }

        /// <summary>
        /// God mode: the only game in which a real landmark, or one of its pieces, goes by hand (#1665). The scenario
        /// editor is the other place, where its ground is free.
        /// </summary>
        static void GodMode() => Core.Setup.GameSetup.Current = new Core.Setup.GameSetup { Cheats = Core.Setup.Cheats.GodModeGovernment };

        PlaceAssetsCommand PlaceByHand(float2 at, float yaw = 0f)
        {
            var place = new PlaceAssetsCommand("test.spans/tower", at, yaw);
            place.Apply(Em, 1);
            return place;
        }

        /// <summary>A piece standing by itself, as a game before blueprints placed it.</summary>
        PlaceAssetsCommand Loose(string asset, float2 at, float yaw)
        {
            var place = new PlaceAssetsCommand(asset, at, yaw) { AsBuilt = true };
            place.Apply(Em, 1);
            return place;
        }

        [Test]
        public void ALandmarkInOnePieceBringsItsGroundWhereverItIsPutDown()
        {
            TowerOnAHill(TowerPad);
            GodMode();
            var at = new float2(300f, 200f); // the hillside stands at 60 m here
            Assert.That(PlaceAssetsCommand.GroundCents(Em, "test.spans/tower", at, 45f), Is.GreaterThan(0L));
            PlaceAssetsCommand place = PlaceByHand(at, 45f);
            Assert.That(place.Placed, Is.EqualTo(1), place.Reason);
            Assert.That(place.Earth.Cost, Is.GreaterThan(0.0), "priced as terraforming");
            for (int d = -20; d <= 20; d += 5) Assert.That(MapSession.GroundHeight(at.x + d, at.y - d), Is.EqualTo(60f).Within(Step), $"flat {d} m along its side");

            PlacedBlueprints.Record record = PlacedBlueprints.All(Em).Single();
            Assert.That(record.Key, Is.EqualTo(TowerKey));
            Assert.That(record.OnePiece, Is.True);
            Assert.That(PlacedBlueprints.UnitIds(Em), Is.Empty, "it is the whole, not a piece");
            Assert.That(PlacedBlueprints.UnitIds(Em, onePiece: true), Is.EquivalentTo(new[] { place.FirstId }));

            // Moved, it levels the ground there too; what it leaves stays level.
            var there = new float2(-300f, 100f);
            var move = new MovePlacedAssetCommand(place.FirstId, there, 0f);
            move.Apply(Em, 2);
            Assert.That(move.Moved, Is.True, move.Reason);
            Assert.That(MapSession.GroundHeight(there.x, there.y + 25f), Is.EqualTo(40f).Within(Step));
            Assert.That(MapSession.GroundHeight(at.x, at.y + 25f), Is.EqualTo(60f).Within(Step));
            Assert.That(PlacedBlueprints.All(Em).Single().Holds(place.FirstId), Is.True);

            // The removal tool takes it as any other placed asset, and the record goes with it.
            var remove = new RemovePlacedAssetsCommand(there, 5f);
            remove.Apply(Em, 3);
            Assert.That(remove.Removed, Is.EqualTo(1), remove.Reason);
            Assert.That(PlacedBlueprints.All(Em), Is.Empty);
        }

        [Test]
        public void MovedALittleItsOldPlaceIsNotInItsWay()
        {
            TowerOnAHill(TowerPad);
            GodMode();
            PlaceAssetsCommand place = PlaceByHand(new float2(300f, 200f));
            var move = new MovePlacedAssetCommand(place.FirstId, new float2(300f, 260f), 0f);
            move.Apply(Em, 2);
            Assert.That(move.Moved, Is.True, move.Reason);
            float middle = MapSession.GroundHeight(300f, 260f);
            for (int z = 235; z <= 285; z += 10) Assert.That(MapSession.GroundHeight(300f, z), Is.EqualTo(middle).Within(0.03f), $"flat at {z}");
        }

        [Test]
        public void ALandmarkWithShapedGroundStandsAtItsRealPlaceWhereverThePlayerPoints()
        {
            TowerOnAHill(@"{""mode"": ""shape"", ""datum"": ""sea"", ""x"": -40, ""z"": -40, ""spacing_m"": 4, ""columns"": 21, ""rows"": 21, ""blend_m"": 20, ""absolute"": true, ""heights"": """ +
                Convert.ToBase64String(GroundPatch.Encode(Enumerable.Repeat(30f, 441).ToArray())) + "\"}", Prices);

            // A real landmark is proposed, never put down (#1665): without the money it does not stand, with it the city pays its build price.
            Core.Economy.MunicipalBudget budget = City(1_000_000_00);
            PlaceAssetsCommand poor = PlaceByHand(new float2(300f, 200f), 45f);
            Assert.That(poor.Placed, Is.EqualTo(0));
            Assert.That(Core.Economy.WaysOut.IsMoneyRefusal(poor.Reason), Is.True, poor.Reason);
            budget.Receive("grants:test", 2_000_000_00);
            PlaceAssetsCommand place = PlaceByHand(new float2(300f, 200f), 45f);
            Assert.That(place.Placed, Is.EqualTo(1), place.Reason);
            Assert.That(budget.BalanceCents, Is.EqualTo(500_000_00), "its build price, its ground in it");
            PlacedAsset stands = PlacedAssets.All(Em).Single();
            Assert.That(math.length(stands.Position), Is.LessThan(0.1f));
            Assert.That(MapSession.GroundHeight(0f, 0f), Is.EqualTo(30f).Within(0.03f));
            Assert.That(MapSession.GroundHeight(300f, 200f), Is.EqualTo(60f).Within(0.03f), "nothing moves where they pointed");

            var move = new MovePlacedAssetCommand(place.FirstId, new float2(300f, 200f), 0f);
            move.Apply(Em, 2);
            Assert.That(move.Moved, Is.False);
            Assert.That(move.Reason, Does.Contain("real landmark"));
        }

        [Test]
        public void ALandmarksHillIsRockThatNoRainBringsDown()
        {
            TowerOnAHill(@"{""id"": ""hill"", ""mode"": ""shape"", ""datum"": ""sea"", ""absolute"": true, ""height_m"": 120, ""outline"": [[-60, -60], [60, -60], [60, 60], [-60, 60]], ""blend_m"": 30}");
            Assert.That(PlaceTower().Placed, Is.EqualTo(1));
            Assert.That(MapSession.GroundHeight(0f, 0f), Is.EqualTo(120f).Within(Step));
            Assert.That(WeakestOnTheHill(LandslideRisk.Soaked), Is.GreaterThan(LandslideTriggers.WatchFs), "soaked to the surface, no slope of the hill is near giving way");

            // The same hill as loose fill gives way in dry weather: what the rock is for.
            CategoryLayer rock = MapSession.Current.Layer(GeologyOverrides.RockLayerName);
            Assert.That(GeologyPainting.PaintArea(rock, new float4(-200f, -200f, 200f, 200f), GeologyOverrides.Natural), Is.GreaterThan(0));
            Assert.That(WeakestOnTheHill(0f), Is.LessThan(LandslideTriggers.SlideFs));
        }

        /// <summary>The lowest factor of safety on the 120 m square of the hill: the ramp round it has soft ground of its own that may give way.</summary>
        static float WeakestOnTheHill(float waterRise)
        {
            LandslideHazard hazard = LandslideSession.Instance.Hazard;
            float weakest = LandslideRisk.MaxFs;
            for (int n = 0; n < hazard.Count; n++)
            {
                int key = hazard.KeyAt(n);
                if (math.abs(hazard.CellX(hazard.IOf(key))) > 60f || math.abs(hazard.CellZ(hazard.JOf(key))) > 60f) continue;
                weakest = math.min(weakest, LandslideRisk.FactorOfSafety(hazard.SurfaceAt(n), waterRise, 0f));
            }

            return weakest;
        }

        [Test]
        public void ALevelPadIsNotRock()
        {
            TowerOnAHill(TowerPad);
            Assert.That(PlaceTower().Placed, Is.EqualTo(1));
            Assert.That(MapSession.Current.Layer(GeologyOverrides.RockLayerName).At(float2.zero), Is.EqualTo(GeologyOverrides.Natural));
        }

        /// <summary>Ground at 20 m on the line z = 0, rising 20 % northwards.</summary>
        sealed class Ramp : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    heights[(j << HeightTile.Shift) + i] = 20f + 0.2f * (map.Min.y + gj * map.CellSize);
                }
            }

            public void Dispose()
            {
            }
        }

        /// <summary>A map keeps heights in decimetres (MapDefinition.HeightStep).</summary>
        const float Step = 0.11f;

        const string TowerKey = "test.spans/blueprints/tower";

        /// <summary>The tower as a blueprint with ground of its own, on a hillside.</summary>
        void TowerOnAHill(string ground, string landmark = null)
        {
            MapDefinition d = MapSession.Current.Definition;
            MapSession.Open(new TerrainMap(d, new Ramp()), "Real");
            var problems = new List<string>();
            Blueprint blueprint = Blueprint.Parse(FormattableString.Invariant($@"{{
  ""format"": 3, ""requires"": [""landmark"", ""units"", ""ground""], ""name"": ""Tower"",
  ""landmark"": {{""real_name"": ""Tower"", ""unique"": true, ""location"": {{""latitude"": {Lat}, ""longitude"": {Lon}}}{(landmark == null ? "" : ", " + landmark)}}},
  ""units"": [{{""id"": ""tower"", ""asset"": ""test.spans/tower"", ""x"": 0, ""z"": 0, ""yaw"": 0}}],
  ""ground"": [{ground}]
}}"), problems, fromPackage: true);
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            BlueprintCatalog.Current.Put(BlueprintCatalog.Entry("test.spans", "blueprints/tower.json", blueprint, null));
            BlueprintCatalog.Current = BlueprintCatalog.Current; // a changed catalogue, as packages loaded again
        }

        const string TowerPad = @"{""id"": ""pad"", ""mode"": ""level"", ""outline"": [[-40, -40], [40, -40], [40, 40], [-40, 40]], ""blend_m"": 10}";

        PlaceBlueprintCommand PlaceTower(TerraformContext context = TerraformContext.ScenarioEditor)
        {
            var place = new PlaceBlueprintCommand(TowerKey, context);
            place.Apply(Em, 1);
            return place;
        }

        [Test]
        public void ItsGroundIsLevelledBeforeItStands()
        {
            TowerOnAHill(TowerPad);
            TerrainMap map = MapSession.Current;
            float outside = map.HeightAt(new float2(0f, 60f));
            Assert.That(map.HeightAt(new float2(0f, 25f)), Is.EqualTo(25f).Within(0.05f), "a hillside");

            PlaceBlueprintCommand place = PlaceTower();
            Assert.That(place.Reason, Is.Null);
            Assert.That(place.Placed, Is.EqualTo(1));
            Assert.That(place.Earth.Applied, Is.True);
            Assert.That(place.Earth.Volume, Is.GreaterThan(1000.0));
            Assert.That(place.Earth.Cost, Is.Zero, "it lies so in reality");
            for (int x = -28; x <= 28; x += 7)
            for (int z = -28; z <= 28; z += 7)
                Assert.That(map.HeightAt(new float2(x, z)), Is.EqualTo(20f).Within(Step), $"flat at {x}, {z}");
            Assert.That(map.HeightAt(new float2(0f, 60f)), Is.EqualTo(outside).Within(0.01f), "the hillside stays outside");
            float before = map.HeightAt(new float2(0f, 41f));
            Assert.That(before, Is.EqualTo(28.2f).Within(0.1f), "and meets it at the outline");
        }

        [Test]
        public void InAGameItsGroundIsPriced()
        {
            TowerOnAHill(TowerPad);
            double spent = OpenSquare.Core.GameSession.TerraformSpent;
            GodMode(); // by hand in a game: only there (#1688)
            PlaceBlueprintCommand place = PlaceTower(TerraformContext.Game);
            Assert.That(place.Earth.Cost, Is.EqualTo(Terraformer.Price(place.Earth.Volume, TerraformContext.Game)).Within(1.0));
            Assert.That(OpenSquare.Core.GameSession.TerraformSpent - spent, Is.EqualTo(place.Earth.Cost).Within(1.0));

            // Removal leaves the ground (decision 34), so putting it back moves next to nothing.
            new RemoveBlueprintCommand(place.BlueprintId).Apply(Em, 2);
            Assert.That(MapSession.GroundHeight(0f, 25f), Is.EqualTo(20f).Within(Step));
            Assert.That(PlaceTower(TerraformContext.Game).Earth.Volume, Is.LessThan(place.Earth.Volume * 0.02));
        }

        [Test]
        public void ASiteTooSteepForAPadKeepsItsGroundAndTheLandmark()
        {
            TowerOnAHill(@"{""id"": ""pad"", ""mode"": ""level"", ""outline"": [[-400, -400], [400, -400], [400, 400], [-400, 400]], ""blend_m"": 1}");
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("too steep for a flat pad"));
            PlaceBlueprintCommand place = PlaceTower();
            Assert.That(place.Placed, Is.EqualTo(1));
            Assert.That(place.Earth.Applied, Is.False);
            Assert.That(MapSession.GroundHeight(0f, 25f), Is.EqualTo(25f).Within(0.05f));
        }

        [Test]
        public void ARoadUnderAPadKeepsItsGround()
        {
            TowerOnAHill(TowerPad);
            // The spans of the other blueprint stand on the ground here: any facility or building would do as well.
            OpenSquare.Simulation.Assets.PlacedAssets.Place(Em, AssetCatalog.Current.Find("test.spans/tower").Key, new float2(20f, 20f), 0f);
            float before = MapSession.GroundHeight(20f, 20f);
            AssetDefinition tower = AssetCatalog.Current.Find("test.spans/tower").Definition;
            bool unique = tower.Unique;
            tower.Unique = false; // a second one may stand
            try
            {
                Assert.That(PlaceTower().Placed, Is.EqualTo(1));
            }
            finally
            {
                tower.Unique = unique;
            }

            Assert.That(MapSession.GroundHeight(20f, 20f), Is.EqualTo(before).Within(0.02f), "what stood there keeps its ground");
            Assert.That(MapSession.GroundHeight(-20f, 20f), Is.EqualTo(20f).Within(Step));
        }

        [Test]
        public void ShapedGroundThatMeetsWhatStandsRefusesTheWhole()
        {
            var heights = new float[4];
            TowerOnAHill(@"{""mode"": ""shape"", ""datum"": ""sea"", ""x"": -2, ""z"": -2, ""spacing_m"": 4, ""columns"": 2, ""rows"": 2, ""blend_m"": 0, ""absolute"": true, ""heights"": """ +
                Convert.ToBase64String(GroundPatch.Encode(heights)) + "\"}");
            OpenSquare.Simulation.Assets.PlacedAssets.Place(Em, AssetCatalog.Current.Find("test.spans/tower").Key, new float2(4f, 0f), 0f);
            AssetDefinition tower = AssetCatalog.Current.Find("test.spans/tower").Definition;
            tower.Unique = false;
            GodMode(); // by hand in a game: only there (#1688)
            try
            {
                PlaceBlueprintCommand place = PlaceTower(TerraformContext.Game);
                Assert.That(place.Placed, Is.Zero);
                Assert.That(place.Reason, Is.Not.Null);
                Assert.That(MapSession.GroundHeight(0f, 0f), Is.EqualTo(20f).Within(0.02f), "nothing moved");

                // A new game's own landmark is never missing because of its ground: it stands on it as it lies.
                UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("its ground is left as it is"));
                place = PlaceTower();
                Assert.That(place.Placed, Is.EqualTo(1), place.Reason);
                Assert.That(MapSession.GroundHeight(0f, 0f), Is.EqualTo(20f).Within(0.02f), "nothing moved");
            }
            finally
            {
                tower.Unique = true;
            }
        }

        int DeckSegments()
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>(), ComponentType.ReadOnly<RoadSegment>());
            return q.CalculateEntityCount();
        }

        /// <summary>As a new game on a real map places it: free, with the rules' own context.</summary>
        PlaceBlueprintCommand Place()
        {
            var place = new PlaceBlueprintCommand(Key, TerraformContext.ScenarioEditor);
            place.Apply(Em, 1);
            return place;
        }

        [Test]
        public void TheWholeIsPutDownAtItsRealPlaceAndRemembered()
        {
            PlaceBlueprintCommand place = Place();
            Assert.That(place.Reason, Is.Null);
            Assert.That(place.Placed, Is.EqualTo(2));
            Assert.That(place.BlueprintId, Is.EqualTo(1));

            List<PlacedAsset> all = PlacedAssets.All(Em);
            Assert.That(all.Count, Is.EqualTo(2));
            Assert.That(all[0].AssetKey, Is.EqualTo(AssetCatalog.KeyOf("test.spans/a")));
            Assert.That(all[0].Position.x, Is.EqualTo(0f).Within(0.02f));
            Assert.That(all[0].Position.y, Is.EqualTo(100f).Within(0.02f));
            Assert.That(all[1].Position.y, Is.EqualTo(-100f).Within(0.02f));
            Assert.That(DeckSegments(), Is.GreaterThanOrEqualTo(2), "each unit's deck is a road");

            // Exactly where a new game placed the two assets by themselves.
            var alone = AssetCatalog.Current.LocatedOn(Lat, Lon, 4096, 4096);
            foreach (PlacedAsset a in all)
            {
                (CatalogAsset _, double x, double z, double heading) = alone.Single(l => l.Asset.Key == a.AssetKey);
                Assert.That(a.Position, Is.EqualTo(PlacedAssets.Snap(new float2((float)x, (float)z))));
                Assert.That(a.Yaw, Is.EqualTo(PlacedAssets.SnapYaw((float)heading)));
            }

            PlacedBlueprints.Record record = PlacedBlueprints.All(Em).Single();
            Assert.That(record.Id, Is.EqualTo(1));
            Assert.That(record.Key, Is.EqualTo(Key));
            Assert.That(record.Version, Is.EqualTo("2.1.0"));
            Assert.That(record.Name, Is.EqualTo("Two spans"));
            Assert.That(record.Units, Is.EqualTo(new[] { ("north", all[0].Id), ("south", all[1].Id) }));
            Assert.That(PlacedBlueprints.OfAsset(Em, all[1].Id).Id, Is.EqualTo(1));
            Assert.That(PlacedBlueprints.OfAsset(Em, 999), Is.Null);
            Assert.That(PlacedBlueprints.UnitIds(Em), Is.EquivalentTo(new[] { all[0].Id, all[1].Id }));
        }

        [Test]
        public void ItStandsOnceAndAllOrNothing()
        {
            Assert.That(Place().Placed, Is.EqualTo(2));
            PlaceBlueprintCommand again = Place();
            Assert.That(again.Placed, Is.EqualTo(0));
            Assert.That(again.Reason, Does.Contain("Two spans"));
            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(2));
            Assert.That(PlacedBlueprints.All(Em).Count, Is.EqualTo(1));

            // An unknown key, and a key no record could keep.
            var unknown = new PlaceBlueprintCommand("test.spans/blueprints/none");
            unknown.Apply(Em, 2);
            Assert.That(unknown.Placed, Is.EqualTo(0));
            Assert.That(unknown.Reason, Is.Not.Null);
            Assert.That(new PlaceBlueprintCommand(null).Validate(), Is.Not.Null);
            Assert.That(new PlaceBlueprintCommand(string.Empty).Validate(), Is.Not.Null);
            Assert.That(new PlaceBlueprintCommand(new string('k', PlacedBlueprints.MaxKeyChars + 1)).Validate(), Is.Not.Null);
            Assert.That(new PlaceBlueprintCommand(Key).Validate(), Is.Null);
            Assert.That(new RemoveBlueprintCommand(0).Validate(), Is.Not.Null);
            Assert.That(new RemoveBlueprintCommand(1).Validate(), Is.Null);
        }

        [Test]
        public void APieceAlreadyStandingRefusesTheWhole()
        {
            PlaceAssetsCommand piece = Loose("test.spans/b", new float2(500f, 500f), 0f);
            Assert.That(piece.Placed, Is.EqualTo(1));

            PlaceBlueprintCommand place = Place();
            Assert.That(place.Placed, Is.EqualTo(0), "not one span without the other");
            Assert.That(place.Reason, Does.Contain("Span b"));
            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(1));
            Assert.That(PlacedBlueprints.All(Em), Is.Empty);
        }

        [Test]
        public void ItStandsOnlyOnAMapOfItsRealPlace()
        {
            MapSession.Close();
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 8f), new FlatHeightSource(0f)), "Invented");
            PlaceBlueprintCommand place = Place();
            Assert.That(place.Placed, Is.EqualTo(0));
            Assert.That(place.Reason, Is.Not.Null);
            Assert.That(PlacedAssets.All(Em), Is.Empty);
        }

        [Test]
        public void ANewGameOnARealMapPlacesTheWholeAndNotItsPiecesAgain()
        {
            using (CommandQueue.Isolate())
            {
                // The blueprint, and the tower that is no part of it: not the two spans by themselves as well.
                Assert.That(PlaceAssetsCommand.EnqueueRealWorld(), Is.EqualTo(2));
                Assert.That(CommandQueue.PendingCount, Is.EqualTo(2));
            }

            var stoodIn = new HashSet<uint>();
            using (CommandQueue.Isolate())
            {
                Assert.That(PlaceBlueprintCommand.EnqueueRealWorld(MapSession.Current.Definition, stoodIn), Is.EqualTo(1));
            }

            Assert.That(stoodIn, Is.EquivalentTo(new[] { AssetCatalog.KeyOf("test.spans/a"), AssetCatalog.KeyOf("test.spans/b") }));

            // Without the blueprint the three are placed one by one, as before.
            BlueprintCatalog.Current = null;
            using (CommandQueue.Isolate())
            {
                Assert.That(PlaceAssetsCommand.EnqueueRealWorld(), Is.EqualTo(3));
            }
        }

        [Test]
        public void WhatANewGamePlacesIsNotThePlayersToUndo() // #1661
        {
            On(2020, 1);
            World before = World.DefaultGameObjectInjectionWorld;
            World.DefaultGameObjectInjectionWorld = m_World;
            CommandQueue.Clear();
            BuildUndo.Listen();
            BuildUndo.Clear();
            try
            {
                var apply = m_World.CreateSystemManaged<ApplyCommandsSystem>();
                Assert.That(PlaceAssetsCommand.EnqueueRealWorld(), Is.EqualTo(2)); // the blueprint, and the tower by itself
                apply.Update();
                Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(3));
                Assert.That(CommandQueue.History.Select(e => e.Issuer), Is.EqualTo(new[] { Core.Politics.GovernanceActors.Rules, Core.Politics.GovernanceActors.Rules }));
                Assert.That(BuildUndo.CanUndo, Is.False);

                // What the player puts down afterwards is theirs to undo.
                CommandQueue.Enqueue(new PlaceAssetsCommand("test.spans/bench", new float2(300f, 200f), 0f));
                apply.Update();
                Assert.That(BuildUndo.CanUndo, Is.True);
            }
            finally
            {
                BuildUndo.Clear();
                CommandQueue.Clear();
                World.DefaultGameObjectInjectionWorld = before;
            }
        }

        [Test]
        public void ALandmarkBuiltThroughOneOfItsPiecesIsNotUndone() // #1661
        {
            CitysSpans();
            Hold(Prices);
            City(10_000_000_00);
            var piece = new PlaceAssetsCommand("test.spans/a", new float2(500f, 500f), 0f);
            piece.Apply(Em, 1);
            Assert.That(piece.Placed, Is.EqualTo(2), piece.Reason);
            Assert.That(PlacedBlueprints.All(Em).Single().Key, Is.EqualTo(Key), "the whole of it, at its real place");
            Assert.That(piece.BuiltLandmark, Is.True);
            Assert.That(BuildUndo.EntryFor(piece, 0, 1, 0), Is.Null);

            var bench = new PlaceAssetsCommand("test.spans/bench", new float2(300f, 200f), 0f);
            bench.Apply(Em, 2);
            Assert.That(bench.BuiltLandmark, Is.False);
            Assert.That(BuildUndo.EntryFor(bench, 0, 2, 0), Is.Not.Null);
        }

        [Test]
        public void NobodyMovesOrRemovesOneUnit()
        {
            Place();
            List<PlacedAsset> units = PlacedAssets.All(Em);
            var bench = new PlaceAssetsCommand("test.spans/bench", units[0].Position + new float2(30f, 0f), 0f);
            bench.Apply(Em, 2);
            Assert.That(bench.Placed, Is.EqualTo(1));

            // The removal tool over a unit and a bench takes the bench and leaves the unit.
            Assert.That(RemovePlacedAssetsCommand.IdsNear(Em, units[0].Position, 50f), Is.EquivalentTo(new[] { bench.FirstId }));
            Assert.That(RemovePlacedAssetsCommand.WholeNear(Em, units[0].Position, 50f).Id, Is.EqualTo(1));
            var remove = new RemovePlacedAssetsCommand(units[0].Position, 50f);
            remove.Apply(Em, 3);
            Assert.That(remove.Removed, Is.EqualTo(1));
            Assert.That(remove.Reason, Is.Null);
            Assert.That(PlacedAssets.All(Em).Select(a => a.Id), Is.EquivalentTo(units.Select(a => a.Id)));

            // Over a unit alone it takes nothing and says why.
            int decks = DeckSegments();
            remove = new RemovePlacedAssetsCommand(units[0].Position, 50f);
            remove.Apply(Em, 4);
            Assert.That(remove.Removed, Is.EqualTo(0));
            Assert.That(remove.Reason, Does.Contain("Two spans"));
            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(2));
            Assert.That(DeckSegments(), Is.EqualTo(decks));

            var move = new MovePlacedAssetCommand(units[1].Id, new float2(800f, 800f), 45f);
            move.Apply(Em, 5);
            Assert.That(move.Moved, Is.False);
            Assert.That(move.Reason, Does.Contain("Two spans"));
            Assert.That(PlacedAssets.All(Em)[1].Position, Is.EqualTo(units[1].Position));

            Assert.That(RemovePlacedAssetsCommand.WholeNear(Em, new float2(1500f, 1500f), 50f), Is.Null, "nothing of it is there");
        }

        [Test]
        public void TheWholeIsRemovedAsOne()
        {
            int id = Place().BlueprintId;
            var tower = new PlaceAssetsCommand("test.spans/tower", new float2(900f, 0f), 0f);
            tower.Apply(Em, 2);

            var none = new RemoveBlueprintCommand(7);
            none.Apply(Em, 3);
            Assert.That(none.Removed, Is.EqualTo(0));
            Assert.That(none.Reason, Is.Not.Null);

            var remove = new RemoveBlueprintCommand(id);
            Assert.That(remove.PlacesIn(Em).Count(), Is.EqualTo(2));
            remove.Apply(Em, 4);
            Assert.That(remove.Reason, Is.Null);
            Assert.That(remove.Removed, Is.EqualTo(2));
            Assert.That(PlacedAssets.All(Em).Select(a => a.AssetKey), Is.EqualTo(new[] { AssetCatalog.KeyOf("test.spans/tower") }), "what is no part of it stays");
            Assert.That(PlacedBlueprints.All(Em), Is.Empty);
            Assert.That(DeckSegments(), Is.EqualTo(0));

            // Gone, it can be put down again, under a new number.
            PlaceBlueprintCommand again = Place();
            Assert.That(again.Placed, Is.EqualTo(2));
            Assert.That(again.BlueprintId, Is.EqualTo(2), "a number is never used twice");
        }

        [Test]
        public void ARecordNeverNamesWhatNoLongerStands()
        {
            Place();
            List<PlacedAsset> units = PlacedAssets.All(Em);

            // A disaster takes one unit (damage is per unit): the whole stays, with the unit it has left.
            Assert.That(PlacedAssets.Remove(Em, new[] { units[0].Id }), Is.EqualTo(1));
            PlacedBlueprints.Record record = PlacedBlueprints.All(Em).Single();
            Assert.That(record.Units, Is.EqualTo(new[] { ("south", units[1].Id) }));

            // With its last unit the record goes.
            uint version = PlacedBlueprints.Version(Em);
            Assert.That(PlacedAssets.Remove(Em, new[] { units[1].Id }), Is.EqualTo(1));
            Assert.That(PlacedBlueprints.All(Em), Is.Empty);
            Assert.That(PlacedBlueprints.Version(Em), Is.GreaterThan(version));

            // Clearing every asset clears every record.
            Place();
            Assert.That(PlacedBlueprints.All(Em).Count, Is.EqualTo(1));
            new ClearPlacedAssetsCommand().Apply(Em, 9);
            Assert.That(PlacedAssets.All(Em), Is.Empty);
            Assert.That(PlacedBlueprints.All(Em), Is.Empty);
        }

        [Test]
        public void ItComesBackFromASave()
        {
            Place();
            List<PlacedAsset> units = PlacedAssets.All(Em);
            var sections = new SaveSection[] { new PlacedAssetSaveSection(), new PlacedBlueprintSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, warnings);
            Assert.That(chunks.Select(c => c.Id), Does.Contain("blueprints.placed"));

            using var loaded = new World("Placed blueprint loaded");
            WorldSaver.Restore(loaded.EntityManager, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
            PlacedBlueprints.Record back = PlacedBlueprints.All(loaded.EntityManager).Single();
            Assert.That(back.Id, Is.EqualTo(1));
            Assert.That(back.Key, Is.EqualTo(Key));
            Assert.That(back.Version, Is.EqualTo("2.1.0"));
            Assert.That(back.Units, Is.EqualTo(new[] { ("north", units[0].Id), ("south", units[1].Id) }));

            // The same city saves to the same bytes.
            List<SaveChunk> twice = WorldSaver.Capture(loaded.EntityManager, sections, warnings);
            Assert.That(twice.Single(c => c.Id == "blueprints.placed").Data, Is.EqualTo(chunks.Single(c => c.Id == "blueprints.placed").Data));

            // Numbers go on from where the save left them.
            var remove = new RemoveBlueprintCommand(1);
            remove.Apply(loaded.EntityManager, 2);
            Assert.That(remove.Removed, Is.EqualTo(2));
            var again = new PlaceBlueprintCommand(Key, TerraformContext.ScenarioEditor);
            again.Apply(loaded.EntityManager, 3);
            Assert.That(again.BlueprintId, Is.EqualTo(2));
        }

        [Test]
        public void TheLoosePiecesOfAnOlderSaveAreGroupedAtLoad()
        {
            // As a game before blueprints placed them: each asset by itself at its real place.
            foreach ((CatalogAsset asset, double x, double z, double heading) in AssetCatalog.Current.LocatedOn(Lat, Lon, 4096, 4096))
            {
                Loose(asset.FullId, new float2((float)x, (float)z), (float)heading);
            }

            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(3));
            Assert.That(PlacedBlueprints.All(Em), Is.Empty);

            // That save has no section of placed blueprints.
            var old = new SaveSection[] { new PlacedAssetSaveSection() };
            var now = new SaveSection[] { new PlacedAssetSaveSection(), new PlacedBlueprintSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, old, warnings);

            using var loaded = new World("Older save loaded");
            WorldSaver.Restore(loaded.EntityManager, chunks, now, warnings);
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
            Assert.That(PlacedAssets.All(loaded.EntityManager).Count, Is.EqualTo(3), "nothing moves, nothing is added");
            PlacedBlueprints.Record record = PlacedBlueprints.All(loaded.EntityManager).Single();
            Assert.That(record.Key, Is.EqualTo(Key));
            Assert.That(record.Units.Select(u => u.Unit), Is.EqualTo(new[] { "north", "south" }));
            Assert.That(PlacedBlueprints.GroupLoose(loaded.EntityManager), Is.EqualTo(0), "once");

            // A piece the player had moved away, or removed, leaves the rest loose: only a whole bridge is one.
            PlacedBlueprints.Clear(loaded.EntityManager);
            PlacedAsset south = PlacedAssets.All(loaded.EntityManager).Single(a => a.AssetKey == AssetCatalog.KeyOf("test.spans/b"));
            Assert.That(PlacedAssets.Move(loaded.EntityManager, south.Id, south.Position + new float2(40f, 0f), south.Yaw, out _), Is.True);
            Assert.That(PlacedBlueprints.GroupLoose(loaded.EntityManager), Is.EqualTo(0));
            Assert.That(PlacedBlueprints.All(loaded.EntityManager), Is.Empty);
        }

        [Test]
        public void TheWholeDrawsItsVisitorsOnceAtItsMostVisitedUnit()
        {
            // Loose, each span is an attraction of its own.
            foreach ((CatalogAsset asset, double x, double z, double heading) in AssetCatalog.Current.LocatedOn(Lat, Lon, 4096, 4096))
            {
                if (asset.Definition.Id != "tower") Loose(asset.FullId, new float2((float)x, (float)z), (float)heading);
            }

            Assert.That(TourismSystem.Attractions(Em).Count(a => a.Source == AttractionSource.Landmark), Is.EqualTo(2));

            // As one blueprint they are one, at the taller span.
            Assert.That(PlacedBlueprints.GroupLoose(Em), Is.EqualTo(1));
            List<Attraction> attractions = TourismSystem.Attractions(Em).Where(a => a.Source == AttractionSource.Landmark).ToList();
            Assert.That(attractions.Count, Is.EqualTo(1));
            PlacedAsset tall = PlacedAssets.All(Em).Single(a => a.AssetKey == AssetCatalog.KeyOf("test.spans/b"));
            Assert.That(attractions[0].Id, Is.EqualTo(tall.Id));
            Assert.That(TourismSystem.LeadUnit(AssetCatalog.Current, PlacedBlueprints.All(Em).Single(), PlacedAssets.All(Em)), Is.EqualTo(tall.Id));
        }

        // ---------- Proposed by the player: at its real place, for its build price (#1665) ----------

        /// <summary>The two spans with more in their landmark block: its dates and its prices.</summary>
        void Hold(string landmark)
        {
            var problems = new List<string>();
            Blueprint blueprint = Blueprint.Parse(TwoSpans.Replace(@"""longitude"": -8.0}}", @"""longitude"": -8.0}, " + landmark + "}"), problems, fromPackage: true);
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            var catalog = new BlueprintCatalog();
            BlueprintEntry entry = BlueprintCatalog.Entry("test.spans", "blueprints/two-spans.json", blueprint, null);
            entry.PackageVersion = "2.1.0";
            catalog.Put(entry);
            BlueprintCatalog.Current = catalog;
        }

        const string Prices = @"""since"": ""1998-03"", ""build_price_eur"": 2500000, ""rebuild_price_eur"": 3000000";

        /// <summary>A city with <paramref name="cents"/> in hand.</summary>
        static Core.Economy.MunicipalBudget City(long cents)
        {
            Core.Economy.EconomySession.Prepare(new Core.Economy.GoodsCatalog(), new Core.Economy.FixedFiscalRules());
            Core.Economy.MunicipalBudget budget = Core.Economy.EconomySession.Start(42, Core.Calendar.GameCalendar.DefaultStartMs, false).Budget;
            if (budget.BalanceCents > cents) budget.Pay("test:spent", budget.BalanceCents - cents);
            else budget.Receive("grants:test", cents - budget.BalanceCents);
            Assert.That(budget.BalanceCents, Is.EqualTo(cents));
            return budget;
        }

        PlaceBlueprintCommand Propose(ulong tick = 1)
        {
            var place = new PlaceBlueprintCommand(Key, true);
            Assert.That(place.Validate(), Is.Null);
            place.Apply(Em, tick);
            return place;
        }

        [Test]
        public void ProposedItIsBuiltAtItsRealPlaceForItsBuildPrice()
        {
            CitysSpans();
            Hold(Prices);
            Core.Economy.MunicipalBudget budget = City(10_000_000_00);
            Assert.That(PlaceBlueprintCommand.IsOnThisMap(Key), Is.True);
            Assert.That(PlaceBlueprintCommand.PlacesOnMap(Key).Count, Is.EqualTo(2));
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, Key, out long price), Is.Null);
            Assert.That(price, Is.EqualTo(2_500_000_00), "what its file says, in cents");

            PlaceBlueprintCommand place = Propose();
            Assert.That(place.Reason, Is.Null);
            Assert.That(place.Proposed, Is.True);
            Assert.That(place.Placed, Is.EqualTo(2));
            Assert.That(place.CostCents, Is.EqualTo(2_500_000_00));
            Assert.That(place.Payer, Is.EqualTo(Core.Transport.TransportOwner.Municipal));
            Assert.That(budget.BalanceCents, Is.EqualTo(7_500_000_00));
            Assert.That(budget.Current.Expenses[PlaceBlueprintCommand.BuildLine], Is.EqualTo(2_500_000_00));

            // Where it stands in reality, not where anyone pointed: the spans 100 m north and south of the map's middle.
            List<PlacedAsset> all = PlacedAssets.All(Em);
            Assert.That(all[0].Position.x, Is.EqualTo(0f).Within(0.02f));
            Assert.That(all[0].Position.y, Is.EqualTo(100f).Within(0.02f));
            Assert.That(all[1].Position.y, Is.EqualTo(-100f).Within(0.02f));
            Assert.That(PlacedBlueprints.All(Em).Single().Key, Is.EqualTo(Key));
            Assert.That(RoadNetworkEditor.LandmarkDeckEnds(Em).Count(e => !e.Free), Is.EqualTo(1), "the two spans meet in one node");

            // It stands once: a second proposal is refused and costs nothing.
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, Key, out _), Does.Contain("Two spans"));
            PlaceBlueprintCommand again = Propose(2);
            Assert.That(again.Placed, Is.EqualTo(0));
            Assert.That(again.CostCents, Is.EqualTo(0));
            Assert.That(budget.BalanceCents, Is.EqualTo(7_500_000_00));

            // A landmark is not undone: it goes as a landmark goes.
            Assert.That(BuildUndo.EntryOf(place, 0, 1, 0.0), Is.Null);
        }

        [Test]
        public void ANewGamePlacesItFree()
        {
            Hold(Prices);
            Core.Economy.MunicipalBudget budget = City(10_000_000_00);
            PlaceBlueprintCommand place = Place();
            Assert.That(place.Placed, Is.EqualTo(2));
            Assert.That(place.Proposed, Is.False);
            Assert.That(place.CostCents, Is.EqualTo(0));
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00), "nothing leaves the budget");
        }

        [Test]
        public void ByHandItIsRefusedInAnOrdinaryGameWhoeverSendsIt()
        {
            // Put down by hand it is free: in an ordinary game that is a landmark for nothing (#1688).
            Core.Setup.GameSetup.Current = new Core.Setup.GameSetup();
            CitysSpans();
            Hold(Prices);
            Core.Economy.MunicipalBudget budget = City(10_000_000_00);
            PlaceBlueprintCommand Sent(PlaceBlueprintCommand command) => (PlaceBlueprintCommand)CommandCodec.Decode(CommandCodec.Encode(command));
            foreach (PlaceBlueprintCommand hand in new[]
                     {
                         new PlaceBlueprintCommand(Key), // the console
                         Sent(new PlaceBlueprintCommand(Key)),
                         Sent(new PlaceBlueprintCommand(Key, TerraformContext.ScenarioEditor) { AsBuilt = true }), // a changed client that claims to be a new game
                     })
            {
                hand.Apply(Em, 1);
                Assert.That(hand.Placed, Is.Zero);
                Assert.That(hand.Reason, Is.EqualTo(PlaceBlueprintCommand.NotByHand));
            }

            Assert.That(PlacedAssets.All(Em), Is.Empty);
            Assert.That(PlacedBlueprints.All(Em), Is.Empty);

            // Proposed, it is built and paid.
            Assert.That(Propose(2).Placed, Is.EqualTo(2));
            Assert.That(budget.BalanceCents, Is.EqualTo(7_500_000_00));
        }

        [Test]
        public void ByHandItGoesInGodModeAndInTheScenarioEditor()
        {
            GodMode();
            PlaceBlueprintCommand god = (PlaceBlueprintCommand)CommandCodec.Decode(CommandCodec.Encode(new PlaceBlueprintCommand(Key)));
            god.Apply(Em, 1);
            Assert.That(god.Placed, Is.EqualTo(2), god.Reason);
            new RemoveBlueprintCommand(god.BlueprintId).Apply(Em, 2);

            Core.Setup.GameSetup.Current = new Core.Setup.GameSetup();
            bool editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = true;
            try
            {
                var place = new PlaceBlueprintCommand(Key);
                place.Apply(Em, 3);
                Assert.That(place.Placed, Is.EqualTo(2), place.Reason);
            }
            finally
            {
                Core.GameSession.IsScenarioEditor = editor;
            }
        }

        [Test]
        public void ShortOfMoneyItIsRefusedWithTheSentenceTheWaysOutAnswer()
        {
            CitysSpans();
            Hold(Prices);
            Core.Economy.MunicipalBudget budget = City(1_000_000_00);
            string why = PlaceBlueprintCommand.WhyNotProposed(Em, Key, out long price);
            Assert.That(price, Is.EqualTo(2_500_000_00), "the price is known all the same, for the loan to cover");
            Assert.That(Core.Economy.WaysOut.IsMoneyRefusal(why), Is.True, why);

            PlaceBlueprintCommand place = Propose();
            Assert.That(place.Placed, Is.EqualTo(0));
            Assert.That(Core.Economy.WaysOut.IsMoneyRefusal(place.Reason), Is.True, place.Reason);
            Assert.That(PlacedAssets.All(Em), Is.Empty, "all or nothing");
            Assert.That(PlacedBlueprints.All(Em), Is.Empty);
            Assert.That(budget.BalanceCents, Is.EqualTo(1_000_000_00));

            // With the money found (a loan), the same proposal is built.
            budget.Receive("loan:test", 2_000_000_00);
            PlaceBlueprintCommand funded = Propose(2);
            Assert.That(funded.Placed, Is.EqualTo(2));
            Assert.That(budget.BalanceCents, Is.EqualTo(500_000_00));
        }

        [Test]
        public void WithoutABuildPriceItCannotBeProposedButANewGameStillPlacesIt()
        {
            City(10_000_000_00);
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, Key, out long price), Does.Contain("no build price"));
            Assert.That(price, Is.EqualTo(0));
            Assert.That(Propose().Placed, Is.EqualTo(0));
            Assert.That(Place().Placed, Is.EqualTo(2));
        }

        [Test]
        public void ItIsNotProposedBeforeItWasBuiltNorAfterItWasDestroyed()
        {
            Hold(@"""since"": ""1973-04"", ""until"": ""2001-09"", ""build_price_eur"": 0, ""rebuild_price_eur"": 0");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            void On(int year, int month) => Em.SetComponentData(clock, new Core.SimClock { CalendarMs = Core.Calendar.GameCalendar.ToMilliseconds(year, month, 15) });

            On(1973, 3);
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, Key, out _), Does.Contain("does not stand in this year"));
            Assert.That(Propose().Placed, Is.EqualTo(0));
            Assert.That(Place().Placed, Is.EqualTo(0), "a new game dated before it was built does not have it");

            On(2001, 9);
            Assert.That(Propose(2).Placed, Is.EqualTo(0), "from the month it was destroyed it is gone");

            On(1990, 6);
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, Key, out long price), Is.Null);
            Assert.That(price, Is.EqualTo(0), "a price of nothing");
            Assert.That(Propose(3).Placed, Is.EqualTo(2));
        }

        [Test]
        public void ALandmarkOnTheStatesMotorwayIsTheStatesToBuildAndToPay()
        {
            // Decided 25 Dec 2026 (#1665): the owner of what a landmark carries builds it and pays it.
            Hold(Prices);
            BlueprintEntry bridge = BlueprintCatalog.Current.Find(Key);
            Assert.That(PlaceBlueprintCommand.OwnerOf(bridge, out bool rail), Is.EqualTo(Core.Transport.TransportOwner.State));
            Assert.That(rail, Is.False);
            Assert.That(PlaceBlueprintCommand.StatePermission(bridge), Is.EqualTo(Core.Politics.Permissions.StateRoads));
            Assert.That(new PlaceBlueprintCommand(Key, true).PermissionIn(Em), Is.EqualTo(Core.Politics.Permissions.StateRoads), "proposing it is the state's");
            Assert.That(new PlaceBlueprintCommand(Key).PermissionIn(Em), Is.EqualTo(Core.Politics.Permissions.PropsPlace), "a new game's own is nobody's proposal");
            Assert.That(LobbyForLandmarkCommand.TargetOf(bridge), Is.EqualTo(Core.Politics.PoliticsWorld.LandmarkTarget));
            Assert.That(LobbyForLandmarkCommand.PlaceOf(Key, out Core.Economy.MapPoint at), Is.True);
            Assert.That((at.X, at.Z), Is.EqualTo((0, 0)), "the middle of its two spans");

            // The city's money is not what builds it: with none in hand the state's office still does, and the state pays.
            Core.Economy.MunicipalBudget budget = City(0);
            double before = Core.GameSession.StateRoadSpent;
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, Key, out long price), Is.Null);
            Assert.That(price, Is.EqualTo(2_500_000_00));

            // Through one of its pieces, whose permission is the city's, it is refused.
            var piece = new PlaceAssetsCommand("test.spans/a", new float2(500f, 500f), 0f);
            piece.Apply(Em, 1);
            Assert.That(piece.Placed, Is.EqualTo(0));
            Assert.That(piece.Reason, Does.Contain("the state's to build"));

            PlaceBlueprintCommand place = Propose();
            Assert.That(place.Placed, Is.EqualTo(2), place.Reason);
            Assert.That(place.Payer, Is.EqualTo(Core.Transport.TransportOwner.State));
            Assert.That(place.CostCents, Is.EqualTo(2_500_000_00));
            Assert.That(budget.BalanceCents, Is.EqualTo(0), "nothing leaves the city's budget");
            Assert.That(Core.GameSession.StateRoadSpent - before, Is.EqualTo(2_500_000.0).Within(0.01), "the state's total has it");

            // A landmark that carries nothing is the city's own.
            TowerOnAHill(TowerPad, Prices);
            BlueprintEntry tower = BlueprintCatalog.Current.Find(TowerKey);
            Assert.That(PlaceBlueprintCommand.OwnerOf(tower, out _), Is.EqualTo(Core.Transport.TransportOwner.Municipal));
            Assert.That(PlaceBlueprintCommand.StatePermission(tower), Is.Null);
            Assert.That(new PlaceBlueprintCommand(TowerKey, true).PermissionIn(Em), Is.EqualTo(Core.Politics.Permissions.PropsPlace));
        }

        [Test]
        public void TheCitysOwnBridgeIsTheCitys()
        {
            CitysSpans();
            Hold(Prices);
            BlueprintEntry bridge = BlueprintCatalog.Current.Find(Key);
            Assert.That(PlaceBlueprintCommand.OwnerOf(bridge, out _), Is.EqualTo(Core.Transport.TransportOwner.Municipal));
            Assert.That(new PlaceBlueprintCommand(Key, true).PermissionIn(Em), Is.EqualTo(Core.Politics.Permissions.PropsPlace));
            Assert.That(new LobbyForLandmarkCommand(Key, 1_000).Validate(), Is.Null);
            Assert.That(new LobbyForLandmarkCommand(Key, 10_001).Validate(), Is.Not.Null);
            Assert.That(new LobbyForLandmarkCommand(null).Validate(), Is.Not.Null);
        }

        [Test]
        public void TheStateBuildsTheLandmarkItGrantedAndPaysIt()
        {
            Hold(Prices);
            Core.Economy.MunicipalBudget budget = City(0);
            double before = Core.GameSession.StateRoadSpent;
            var works = new StateLandmarkCommand(Key);
            Assert.That(works.Validate(), Is.Null);
            Assert.That(works.Permission, Is.EqualTo(Core.Politics.Permissions.StateRoads));
            Assert.That(works.PayloadId, Is.EqualTo("state.landmark"));

            // Kept with a waiting request, it comes back the same.
            var bytes = new System.IO.MemoryStream();
            using (var o = new System.IO.BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) works.WritePayload(o);
            bytes.Position = 0;
            var back = (StateLandmarkCommand)Core.Politics.ProposalPayloads.Reader("state.landmark")(new System.IO.BinaryReader(bytes));
            Assert.That(back.Key, Is.EqualTo(Key));

            back.Apply(Em, 1);
            Assert.That(back.Reason, Is.Null);
            Assert.That(back.Placed, Is.EqualTo(2));
            Assert.That(PlacedBlueprints.All(Em).Single().Key, Is.EqualTo(Key));
            Assert.That(budget.BalanceCents, Is.EqualTo(0));
            Assert.That(Core.GameSession.StateRoadSpent - before, Is.EqualTo(2_500_000.0).Within(0.01));

            // It stands once: granted again, the state cannot build it and says why.
            var again = new StateLandmarkCommand(Key);
            again.Apply(Em, 2);
            Assert.That(again.Placed, Is.EqualTo(0));
            Assert.That(again.Reason, Is.Not.Null);
        }

        // ---------- A package's own version takes the shipped one's place from its date, as an upgrade (#1677) ----------

        const string RailKey = "test.spans/blueprints/two-spans-rail";

        /// <summary>The package's own version of the two spans: the same pieces, named as standing in for the shipped blueprint.</summary>
        void OwnVersion(string landmark)
        {
            var problems = new List<string>();
            Blueprint blueprint = Blueprint.Parse(TwoSpans.Replace("Two spans", "Two spans with a railway")
                .Replace(@"""longitude"": -8.0}}", @"""longitude"": -8.0}, ""stands_in_for"": [""" + Key + @"""], " + landmark + "}"), problems, fromPackage: true);
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            BlueprintCatalog.Current.Put(BlueprintCatalog.Entry("test.spans", "blueprints/two-spans-rail.json", blueprint, null));
            BlueprintCatalog.Current = BlueprintCatalog.Current; // a changed catalogue, as packages loaded again: who stands in for whom is worked out anew
        }

        const string RailPrices = @"""since"": ""2030"", ""build_price_eur"": 4000000, ""rebuild_price_eur"": 4000000, ""upgrade_price_eur"": 900000";

        Entity m_Clock;

        void On(int year, int month)
        {
            if (m_Clock == Entity.Null) m_Clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(m_Clock, new Core.SimClock { CalendarMs = Core.Calendar.GameCalendar.ToMilliseconds(year, month, 15) });
        }

        LandmarkDeckEnd NorthEnd()
        {
            LandmarkDeckEnd north = default;
            foreach (LandmarkDeckEnd end in RoadNetworkEditor.LandmarkDeckEnds(Em))
            {
                if (north.Node == Entity.Null || end.Position.z > north.Position.z) north = end;
            }

            return north;
        }

        [Test]
        public void ItsOwnVersionTakesItsPlaceFromItsDateAndIsBuiltOverItForItsUpgradePrice()
        {
            CitysSpans();
            Hold(Prices);
            OwnVersion(RailPrices);
            Core.Economy.MunicipalBudget budget = City(10_000_000_00);

            // 2010: the shipped spans are the ones offered and built; the package's version is not built yet.
            On(2010, 6);
            Assert.That(AssetCalendar.Landmarks(Em).Of("test.spans/a").Key, Is.EqualTo(Key));
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, RailKey, out _), Does.Contain("does not stand in this year"));
            PlaceBlueprintCommand first = Propose();
            Assert.That(first.Placed, Is.EqualTo(2), first.Reason);
            Assert.That(first.Upgraded, Is.EqualTo(0));
            Assert.That(budget.BalanceCents, Is.EqualTo(7_500_000_00));
            int decks = DeckSegments();

            // A road of the city's is built up to its north end.
            LandmarkDeckEnd north = NorthEnd();
            Assert.That(north.Free, Is.True);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(north.Position, new float3(north.Position.x, 0f, north.Position.z + 900f)),
                RoadNetworkEditor.DeckApproachSection(Em, north), RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _, null,
                Core.Underground.TunnelLayout.Auto, new RoadShape(Core.Roads.Bridges.BridgeStyle.Auto, 0f, north.Position.y)), Is.GreaterThan(0));
            Assert.That(NorthEnd().Free, Is.False);
            int roads = Segments();

            // 2030: the package's version has the tile and the pieces; the shipped one is not built any more.
            On(2030, 1);
            Assert.That(AssetCalendar.Landmarks(Em).Entries.Select(e => e.Key), Is.EqualTo(new[] { RailKey }));
            Assert.That(AssetCalendar.Landmarks(Em).Of("test.spans/a").Key, Is.EqualTo(RailKey));
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, Key, out _), Does.Contain("Two spans with a railway stands in for it"));
            Assert.That(PlaceBlueprintCommand.Replaces(Em, BlueprintCatalog.Current.Find(RailKey)).Single().Key, Is.EqualTo(Key));

            // It is built over the spans that stand, for its upgrade price, and not for its build price.
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, RailKey, out long price, out bool upgrade), Is.Null);
            Assert.That(upgrade, Is.True);
            Assert.That(price, Is.EqualTo(900_000_00));
            var over = new PlaceBlueprintCommand(RailKey, true);
            over.Apply(Em, 5);
            Assert.That(over.Reason, Is.Null);
            Assert.That(over.Placed, Is.EqualTo(2));
            Assert.That(over.Upgraded, Is.EqualTo(2), "the two spans that stood went");
            Assert.That(over.CostCents, Is.EqualTo(900_000_00));
            Assert.That(budget.BalanceCents, Is.EqualTo(6_600_000_00));
            Assert.That(PlacedBlueprints.All(Em).Single().Key, Is.EqualTo(RailKey));
            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(2), "in the place of the old ones, not beside them");
            Assert.That(DeckSegments(), Is.EqualTo(decks));
            Assert.That(Segments(), Is.EqualTo(roads), "the road built up to it stays");
            Assert.That(NorthEnd().Free, Is.False, "and the new deck joins it");

            // It stands once. Removed, it is built new for its build price.
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, RailKey, out _), Does.Contain("already stands"));
            new RemoveBlueprintCommand(PlacedBlueprints.All(Em).Single().Id).Apply(Em, 6);
            Assert.That(PlacedBlueprints.All(Em), Is.Empty);
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, RailKey, out price, out upgrade), Is.Null);
            Assert.That(upgrade, Is.False);
            Assert.That(price, Is.EqualTo(4_000_000_00));
        }

        [Test]
        public void ASpanStandingPastTheDateItWasDestroyedIsBuiltOverByTheNextAndWhatALossLeftByNobody()
        {
            // #1667: destroyed in 1999 in reality, spared in this city; the one of 2030 names it.
            CitysSpans();
            Hold(@"""since"": ""1965"", ""until"": ""1999-04"", ""build_price_eur"": 2500000, ""rebuild_price_eur"": 2500000");
            City(10_000_000_00);
            On(1990, 1);
            Assert.That(Propose().Placed, Is.EqualTo(2));
            OwnVersion(RailPrices);
            On(2005, 1);
            Assert.That(PlacedBlueprints.All(Em).Single().Key, Is.EqualTo(Key), "nothing takes it down by itself");
            Assert.That(PlaceBlueprintCommand.Replaces(Em, BlueprintCatalog.Current.Find(RailKey)), Is.Empty);
            On(2030, 1);
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, RailKey, out long price, out bool upgrade), Is.Null);
            Assert.That(upgrade, Is.True);
            Assert.That(price, Is.EqualTo(900_000_00));
            var over = new PlaceBlueprintCommand(RailKey, true);
            over.Apply(Em, 5);
            Assert.That(over.Upgraded, Is.EqualTo(2), over.Reason);
            Assert.That(PlacedBlueprints.All(Em).Single().Key, Is.EqualTo(RailKey));
            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(2));

            new RemoveBlueprintCommand(PlacedBlueprints.All(Em).Single().Id).Apply(Em, 6);
            OwnVersion(@"""since"": ""2030"", ""loss"": true, ""rebuild_price_eur"": 4000000");
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, RailKey, out _), Does.Contain("nobody builds it"));
        }

        int Segments()
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            return q.CalculateEntityCount();
        }

        [Test]
        public void WithoutAnUpgradePriceTheUpgradeCostsTheBuildPriceAndAnOlderSaveIsUpgradedToo()
        {
            // An older save: the two spans stand, built before the other package was added. No date: it stands in for them always.
            CitysSpans();
            Hold(Prices);
            Core.Economy.MunicipalBudget budget = City(10_000_000_00);
            Assert.That(Place().Placed, Is.EqualTo(2));
            OwnVersion(@"""since"": ""1998"", ""build_price_eur"": 4000000, ""rebuild_price_eur"": 4000000");

            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, RailKey, out long price, out bool upgrade), Is.Null);
            Assert.That(upgrade, Is.True);
            Assert.That(price, Is.EqualTo(4_000_000_00), "no upgrade price in the file: the whole build price");
            Assert.That(PlaceBlueprintCommand.PriceCents(BlueprintCatalog.Current.Find(RailKey).Blueprint.Landmark, true), Is.EqualTo(4_000_000_00));

            // Short of money the upgrade is refused whole: the spans that stand stay.
            budget.Pay("test:spent", 7_000_000_00);

            // Refused, it is still told as the upgrade it is, with its price (#1702).
            string why = PlaceBlueprintCommand.WhyNotProposed(Em, RailKey, out price, out upgrade);
            Assert.That(Core.Economy.WaysOut.IsMoneyRefusal(why), Is.True, why);
            Assert.That(upgrade, Is.True, "short of money it is an upgrade all the same");
            Assert.That(price, Is.EqualTo(4_000_000_00));

            var poor = new PlaceBlueprintCommand(RailKey, true);
            poor.Apply(Em, 2);
            Assert.That(poor.Placed, Is.EqualTo(0));
            Assert.That(poor.Upgraded, Is.EqualTo(0));
            Assert.That(PlacedBlueprints.All(Em).Single().Key, Is.EqualTo(Key));
            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(2), "both of its spans");

            // A new game's own placing, free, replaces as well; and the shipped spans are not built again.
            var free = new PlaceBlueprintCommand(RailKey, TerraformContext.ScenarioEditor);
            free.Apply(Em, 3);
            Assert.That(free.Placed, Is.EqualTo(2), free.Reason);
            Assert.That(free.Upgraded, Is.EqualTo(2));
            Assert.That(free.CostCents, Is.EqualTo(0));
            Assert.That(PlacedBlueprints.All(Em).Single().Key, Is.EqualTo(RailKey));
            Assert.That(Place().Placed, Is.EqualTo(0));
            Assert.That(Propose(4).Reason, Does.Contain("stands in for it"));
        }

        [Test]
        public void TheStateIsAskedForTheUpgradeAtItsUpgradePriceAndBuildsItOverTheStandingOne()
        {
            // The spans carry the state's motorway: the upgrade is the state's to build, asked of it as a national project.
            Hold(Prices);
            OwnVersion(RailPrices);
            Core.Economy.MunicipalBudget budget = City(0);
            On(2030, 1);
            Assert.That(Place().Placed, Is.EqualTo(0), "the shipped spans give way from 2030");
            On(2029, 6);
            Assert.That(Place().Placed, Is.EqualTo(2));
            On(2030, 1);

            long start = Core.Calendar.GameCalendar.ToMilliseconds(2030, 1, 1);
            var w = new Core.Politics.PoliticsWorld(new Core.Politics.SimpleRules(), new Core.Politics.PoliticsServices { Voters = new Core.Politics.StubVoters { Count = () => 800, Seed = 5 } }, 5, start);
            w.StepDay(start);
            Core.Politics.PoliticsSession.Use(w);
            try
            {
                new LobbyForLandmarkCommand(Key).Apply(Em, 1);
                Assert.That(w.Lobbies, Is.Empty, "the one that gave way is not asked for");
                new LobbyForLandmarkCommand(RailKey).Apply(Em, 2);
                Core.Politics.LobbyRequest asked = w.Lobbies.Single();
                Assert.That(asked.CostCents, Is.EqualTo(900_000_00), "its upgrade price, not its build price");
                Assert.That(asked.Target, Is.EqualTo(Core.Politics.PoliticsWorld.LandmarkTarget));
            }
            finally
            {
                Core.Politics.PoliticsSession.Use(null);
            }

            // Granted, the state builds it over the spans that stand and pays the upgrade.
            double before = Core.GameSession.StateRoadSpent;
            var works = new StateLandmarkCommand(RailKey);
            works.Apply(Em, 3);
            Assert.That(works.Reason, Is.Null);
            Assert.That(works.Placed, Is.EqualTo(2));
            Assert.That(PlacedBlueprints.All(Em).Single().Key, Is.EqualTo(RailKey));
            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(2));
            Assert.That(budget.BalanceCents, Is.EqualTo(0));
            Assert.That(Core.GameSession.StateRoadSpent - before, Is.EqualTo(900_000.0).Within(0.01));
        }

        [Test]
        public void AProposalTravelsAsOne()
        {
            var place = (PlaceBlueprintCommand)CommandCodec.Decode(CommandCodec.Encode(new PlaceBlueprintCommand(Key, true)));
            Assert.That(place.Key, Is.EqualTo(Key));
            Assert.That(place.Proposed, Is.True);
            Assert.That(((PlaceBlueprintCommand)CommandCodec.Decode(CommandCodec.Encode(new PlaceBlueprintCommand(Key)))).Proposed, Is.False);
            Assert.That(new PlaceBlueprintCommand(null, true).Validate(), Is.Not.Null);
        }

        [Test]
        public void TheCommandsTravelByNameAlone()
        {
            var place = (PlaceBlueprintCommand)CommandCodec.Decode(CommandCodec.Encode(new PlaceBlueprintCommand(Key)));
            Assert.That(place.Key, Is.EqualTo(Key));
            var remove = (RemoveBlueprintCommand)CommandCodec.Decode(CommandCodec.Encode(new RemoveBlueprintCommand(3) { AsState = true }));
            Assert.That(remove.Id, Is.EqualTo(3));
            Assert.That(remove.AsState, Is.True);
            Assert.That(((PlaceBlueprintCommand)CommandCodec.Decode(CommandCodec.Encode(new PlaceBlueprintCommand(Key, TerraformContext.Game)))).Context, Is.EqualTo(TerraformContext.Game));
            Assert.That(CommandCodec.Encode(new PlaceBlueprintCommand(Key)).Length, Is.LessThan(256), "it names the blueprint; every machine reads the file");
        }

        [Test]
        public void ATextIsCutToFitWithoutBreakingACharacter()
        {
            Assert.That(PlacedBlueprints.Fit("north", 60), Is.EqualTo("north"));
            Assert.That(PlacedBlueprints.Fit(null, 60), Is.Empty);
            Assert.That(PlacedBlueprints.Fit(new string('a', 80), 60).Length, Is.EqualTo(60));
            Assert.That(System.Text.Encoding.UTF8.GetByteCount(PlacedBlueprints.Fit(new string('ç', 80), 61)), Is.EqualTo(60), "two bytes each, never half of one");
            Assert.That(PlacedBlueprints.KeyFits(Key), Is.True);
            Assert.That(PlacedBlueprints.KeyFits(new string('ç', 200)), Is.True);
            Assert.That(PlacedBlueprints.KeyFits(new string('漢', 200)), Is.False, "600 bytes");
        }
    }
}
