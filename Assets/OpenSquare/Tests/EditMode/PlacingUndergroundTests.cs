using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Commands.Net;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Undo;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Placing a landmark or a building over what is below ground already (issue #1688, <see cref="PlacingUnderground"/>):
    /// refused by hand, proposed, moved, in god mode, in the scenario editor and in a new game, at no cost, naming what is
    /// in the way and where; pipes and cables are moved at a price, which undoing gives back; what stands already is not
    /// asked. Public service buildings and copies answer as the rest does.
    /// </summary>
    public class PlacingUndergroundTests
    {
        const double Lat = 40.0, Lon = -8.0;
        const string Key = "test.below/blueprints/vaults", DeepKey = "test.below/blueprints/vaults-deep";

        /// <summary>Ground at 20 m with a hill 40 m high at the origin.</summary>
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

        static string Asset(string id, string type, double depth, string more = "", string room = "footprint = [[-15.0, -15.0], [15.0, -15.0], [15.0, 15.0], [-15.0, 15.0]]") => FormattableString.Invariant($@"id = ""{id}""
name = ""{id}""
type = ""{type}""
model = ""model.glb""
width_m = 30.0
depth_m = 30.0
height_m = 4.0

[underground]
basement_levels = 1
depth_m = {depth:0.0}
{room}
{more}");

        /// <summary>A real landmark <paramref name="z"/> metres north of the map's middle.</summary>
        static string Real(double z) => FormattableString.Invariant($@"
[landmark]
unique = true
real_name = ""Real""

[location]
latitude = {Lat + z / AssetLocation.MetresPerDegree}
longitude = {Lon}
heading_deg = 0.0
");

        const string Deck = @"
[deck-road]
network = ""road""
preset = ""core.avenue""
lanes = [2, 2]
line = [[0.0, 20.0, -15.0], [0.0, 20.0, 15.0]]
";

        static string Vaults(string name, string north, string south, string landmark) => @"{
  ""format"": 3, ""requires"": [""landmark"", ""units""], ""name"": """ + name + @""",
  ""landmark"": {""real_name"": """ + name + @""", ""unique"": true, ""location"": {""latitude"": 40.0, ""longitude"": -8.0}, " + landmark + @"},
  ""units"": [
    {""id"": ""north"", ""asset"": ""test.below/" + north + @""", ""x"": 0, ""z"": 300, ""yaw"": 0},
    {""id"": ""south"", ""asset"": ""test.below/" + south + @""", ""x"": 0, ""z"": -300, ""yaw"": 0}
  ]
}";

        World m_World;
        ModPackage m_Package;
        AssetCatalog m_Catalog;
        GameSetup m_OldSetup;
        ServiceRegistry m_OldServices;
        EntityManager Em => m_World.EntityManager;

        /// <summary>Stands for works of the city below ground, wherever a test wants them; the index lists it as any other source.</summary>
        readonly List<UndergroundVolume> m_There = new List<UndergroundVolume>();

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Placing Underground Test World");
            m_OldSetup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_OldServices = ServiceRegistry.Current;
            ServiceRegistry.Current = new ServiceRegistry();
            ServiceRegistry.Current.Register(new ServiceCategory("education", "Education"));
            ServiceRegistry.Current.Register(new ServiceType { Id = "test.school", Name = "School", CategoryId = "education", BuildCostCents = SchoolCents, AssetIds = { "test.below/school" } });
            GameSession.IsScenarioEditor = false;
            NotificationFeed.Clear();
            MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
            d.CentreLatitude = Lat;
            d.CentreLongitude = Lon;
            MapSession.Open(new TerrainMap(d, new Hill()), "Hill");

            var files = new Dictionary<string, string>
            {
                ["assets/hall/asset.toml"] = Asset("hall", "utility", 55.0), // from the hill top at 60 m, the tunnel at about 20 m
                ["assets/cellar/asset.toml"] = Asset("cellar", "utility", 8.0),
                ["assets/school/asset.toml"] = Asset("school", "service", 8.0),
                ["assets/fort/asset.toml"] = Asset("fort", "landmark", 8.0),
                ["assets/bench/asset.toml"] = Asset("bench", "prop", 55.0),
                ["assets/crypt/asset.toml"] = Asset("crypt", "landmark", 8.0, Real(600)),
                ["assets/bridge/asset.toml"] = Asset("bridge", "landmark", 55.0, Real(-600) + Deck, "foundations = [[0.0, 0.0, 10.0, 5.0, 55.0]]"),
                ["assets/north/asset.toml"] = Asset("north", "landmark", 8.0, Real(300)),
                ["assets/south/asset.toml"] = Asset("south", "landmark", 8.0, Real(-300)),
                ["assets/north-deep/asset.toml"] = Asset("north-deep", "landmark", 30.0, Real(300)),
                ["assets/south-deep/asset.toml"] = Asset("south-deep", "landmark", 30.0, Real(-300)),
            };
            foreach (string toml in files.Keys.ToList()) files[toml.Replace("asset.toml", "model.glb")] = "glb";
            m_Package = ModPackage.FromMemory("id = \"test.below\"\nname = \"t\"\nversion = \"1.0.0\"\n", files);
            var errors = new List<string>();
            m_Catalog = AssetCatalog.Build(new[] { m_Package }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            AssetCatalog.Use(m_Catalog);

            var catalog = new BlueprintCatalog();
            void Put(string file, string json)
            {
                var problems = new List<string>();
                Blueprint blueprint = Blueprint.Parse(json, problems, fromPackage: true);
                Assert.That(problems, Is.Empty, string.Join("\n", problems));
                BlueprintEntry entry = BlueprintCatalog.Entry("test.below", file, blueprint, null);
                entry.PackageVersion = "1.0.0";
                catalog.Put(entry);
            }

            Put("blueprints/vaults.json", Vaults("Vaults", "north", "south", @"""since"": ""1998"", ""build_price_eur"": 1000000, ""rebuild_price_eur"": 1000000"));
            Put("blueprints/vaults-deep.json", Vaults("Deep vaults", "north-deep", "south-deep",
                @"""since"": ""2030"", ""build_price_eur"": 1000000, ""rebuild_price_eur"": 1000000, ""upgrade_price_eur"": 500000, ""stands_in_for"": [""" + Key + @"""]"));
            BlueprintCatalog.Current = catalog;
            On(2020);

            m_There.Clear();
            UndergroundIndex.Register("99 test", (em, into) => into.AddRange(m_There));
        }

        [TearDown]
        public void TearDown()
        {
            UndergroundIndex.Unregister("99 test");
            NotificationFeed.Clear();
            GameSession.IsScenarioEditor = false;
            GameSetup.Current = m_OldSetup;
            ServiceRegistry.Current = m_OldServices;
            BlueprintCatalog.Current = null;
            EconomySession.Reset();
            AssetCatalog.Use(null);
            m_Package?.Dispose();
            m_Package = null;
            MapSession.Close();
            GroundModel.Current = null;
            RoadEngineering.Reset();
            m_World.Dispose();
        }

        void On(int year)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            Entity clock = q.IsEmpty ? Em.CreateEntity(typeof(SimClock)) : q.GetSingletonEntity();
            Em.SetComponentData(clock, new SimClock { CalendarMs = Core.Calendar.GameCalendar.ToMilliseconds(year, 6, 15) });
        }

        static MunicipalBudget City(long cents)
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, Core.Calendar.GameCalendar.DefaultStartMs, false).Budget;
            if (budget.BalanceCents > cents) budget.Pay("test:spent", budget.BalanceCents - cents);
            else budget.Receive("grants:test", cents - budget.BalanceCents);
            return budget;
        }

        static float Ground(float2 p) => MapSession.GroundHeight(p.x, p.y);

        /// <summary>Something 4 m thick and 100 m long across x, its middle <paramref name="depth"/> metres under the ground at a point.</summary>
        void Lies(UndergroundKind kind, long id, float2 at, float depth, int detail = 0) => m_There.Add(new UndergroundVolume(new UndergroundOwner(kind, id, detail),
            new Vector3(at.x - 47f, Ground(at) - depth, at.y), new Vector3(at.x + 53f, Ground(at) - depth, at.y), 2f, 2f));

        /// <summary>A pipe a metre and a half down; seven of its 5 m pieces lie under a room 30 m wide at the point.</summary>
        void Pipe(long id, float2 at) => m_There.Add(new UndergroundVolume(new UndergroundOwner(UndergroundKind.UtilityLine, id, 1),
            new Vector3(at.x - 47f, Ground(at) - 1.5f, at.y), new Vector3(at.x + 53f, Ground(at) - 1.5f, at.y), 0.4f, 0.4f));

        const long SchoolCents = 1_000_000_00;

        const long PipeCents = (7 * 5 + 20) * ClashCheck.RelocatePerMetreCents;

        PlaceAssetsCommand ByHand(string id, float2 at, bool asBuilt = false)
        {
            var place = new PlaceAssetsCommand("test.below/" + id, at, 0f) { AsBuilt = asBuilt };
            place.Apply(Em, 1);
            return place;
        }

        PlaceBlueprintCommand Propose(string key = Key)
        {
            var place = new PlaceBlueprintCommand(key, true);
            place.Apply(Em, 1);
            return place;
        }

        void Tunnel()
        {
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0)), null, RoadVerticalMode.ConstantSlopeTunnel,
                TerraformContext.ScenarioEditor, out _, out _);
            Assert.That(built, Is.GreaterThan(0));
        }

        [Test]
        public void ABuildingOverATunnelIsRefusedForEverybodyAndCostsNothing()
        {
            Tunnel();
            MunicipalBudget budget = City(10_000_000_00);
            void Refused(string who)
            {
                PlaceAssetsCommand place = ByHand("hall", float2.zero);
                Assert.That(place.Placed, Is.Zero, who);
                Assert.That(place.Skipped, Is.EqualTo(1), who);
                Assert.That(place.Reason, Is.EqualTo("A road tunnel is in the way below ground."), who);
                Assert.That(PlacedAssets.All(Em), Is.Empty, who);
                Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00), who);
            }

            Refused("in a game");
            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            Refused("in god mode");
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = true;
            Refused("in the scenario editor");
            GameSession.IsScenarioEditor = false;

            Assert.That(ByHand("cellar", float2.zero).Placed, Is.EqualTo(1), "8 m deep, it stands over the tunnel");
            Assert.That(ByHand("bench", new float2(40f, 0f)).Placed, Is.EqualTo(1), "a prop keeps nothing below ground");
        }

        [Test]
        public void TheToolSaysItBeforeTheClickAndWhere()
        {
            Tunnel();
            CatalogAsset hall = AssetCatalog.Current.Find("test.below/hall");
            var points = new[] { new float2(5f, 0f), new float2(0f, 200f) };
            var where = new List<InTheWay>();
            string[] refused = PropSiting.Below(Em, hall, points, new[] { 0f, 0f }, 0, null, where, out long lines);
            Assert.That(refused[0], Is.EqualTo("A road tunnel is in the way below ground."));
            Assert.That(refused[1], Is.Null);
            Assert.That(lines, Is.Zero);
            Assert.That(where.Count, Is.GreaterThan(0));
            Assert.That(where[0].At.X, Is.InRange(-10.1f, 20.1f));
            Assert.That(where[0].At.Z, Is.EqualTo(0f).Within(1f));
        }

        [Test]
        public void EachKindIsNamed()
        {
            foreach ((UndergroundKind kind, int detail, string text) in new[]
                     {
                         (UndergroundKind.Station, UndergroundStations.BoxDetail, "An underground station is in the way below ground."),
                         (UndergroundKind.Station, UndergroundMalls.OwnerDetail, "An underground shopping level is in the way below ground."),
                         (UndergroundKind.CarPark, 0, "An underground car park is in the way below ground."),
                         (UndergroundKind.Gallery, 0, "A utility gallery is in the way below ground."),
                         (UndergroundKind.Tunnel, 0, "A tunnel is in the way below ground."),
                     })
            {
                m_There.Clear();
                Lies(kind, 900, new float2(200f, 200f), 5f, detail);
                Assert.That(ByHand("cellar", new float2(200f, 200f)).Reason, Is.EqualTo(text));
            }
        }

        [Test]
        public void RescuePlatformsAreNotCalledAStation()
        {
            var at = new float2(200f, 200f);
            float y = Ground(at) - 8f;
            Entity hall = Em.CreateEntity(typeof(TunnelHall), typeof(PersistentId));
            Em.SetComponentData(hall, new PersistentId { Value = PersistentIds.Take(Em) });
            DynamicBuffer<TunnelHallPoint> way = Em.AddBuffer<TunnelHallPoint>(hall);
            way.Add(new TunnelHallPoint { Position = new float3(at.x, y, at.y - 20f) });
            way.Add(new TunnelHallPoint { Position = new float3(at.x, y, at.y + 20f) });
            Em.AddBuffer<StationEntrance>(hall);
            string Refused(TunnelHallKind kind)
            {
                Em.SetComponentData(hall, new TunnelHall
                {
                    Shape = new TunnelHallShape { Kind = kind, Length = 40f, WayHalf = 5f, BoreHalf = 5.5f, Bottom = -1.5f, Top = 6f, PlatformLeft = true, PlatformRight = true },
                });
                return ByHand("cellar", at).Reason;
            }

            Assert.That(Refused(TunnelHallKind.Rescue), Is.EqualTo("The rescue platforms of a railway tunnel are in the way below ground."));
            Assert.That(Refused(TunnelHallKind.StopLanes), Is.EqualTo("An underground station is in the way below ground."), "buses stop there");
        }

        [Test]
        public void APublicServicesBasementsAnswerAsAnyBuildings()
        {
            var at = new float2(200f, 200f);
            Lies(UndergroundKind.Tunnel, 900, at, 5f);
            Pipe(901, at);
            MunicipalBudget budget = City(10_000_000_00);
            ServiceType type = ServiceRegistry.Current.Find("test.school");
            CatalogAsset school = AssetCatalog.Current.Find("test.below/school");
            void Refused(string who, bool editor)
            {
                var place = new PlaceServiceBuildingCommand("test.school", at, 0f, editor);
                place.Apply(Em, 1);
                Assert.That(place.Placed, Is.Zero, who);
                Assert.That(place.Reason, Is.EqualTo("A tunnel is in the way below ground."), who);
                Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00), who);
                Assert.That(ServiceBuildings.All(Em), Is.Empty, who);

                // The tool says it before the click, and where.
                var where = new List<InTheWay>();
                Assert.That(ServiceTool.Check(Em, type, school, at, 0f, editor, out _, out long none, null, where), Is.EqualTo("A tunnel is in the way below ground."), who);
                Assert.That(where.Single().At.Z, Is.EqualTo(200f).Within(1f), who);
                Assert.That(none, Is.Zero, who);
            }

            Refused("in a game", false);
            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            Refused("in god mode", false);
            GameSetup.Current = new GameSetup();
            Refused("in the scenario editor", true);

            // Over the pipe alone it is built, at a price that holds moving it.
            m_There.RemoveAll(v => v.Owner.Id == 900);
            Assert.That(PlaceServiceBuildingCommand.LineCost(type, PlaceServiceBuildingCommand.Below(Em, school, at, 0f)), Is.EqualTo(PipeCents));
            budget.Pay("test:spent", budget.BalanceCents - (SchoolCents + PipeCents - 1));
            var poor = new PlaceServiceBuildingCommand("test.school", at, 0f, false);
            poor.Apply(Em, 2);
            Assert.That(poor.Placed, Is.Zero);
            Assert.That(WaysOut.IsMoneyRefusal(poor.Reason), Is.True, poor.Reason);
            budget.Receive("grants:test", 1);
            var built = new PlaceServiceBuildingCommand("test.school", at, 0f, false);
            built.Apply(Em, 3);
            Assert.That(built.Placed, Is.GreaterThan(0), built.Reason);
            Assert.That(built.LineCents, Is.EqualTo(PipeCents));
            Assert.That(built.CostCents, Is.EqualTo(SchoolCents + PipeCents));
            Assert.That(budget.BalanceCents, Is.Zero);

            // Undone, all of it comes back.
            UndoLedger.Note(Em, built, Me);
            UndoBuildCommand undo = UndoOf(built, out UndoEntry<ISimCommand> entry);
            Assert.That(entry.CostCents, Is.EqualTo(SchoolCents + PipeCents), "as the button says");
            undo.Apply(Em, 4);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(SchoolCents + PipeCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(SchoolCents + PipeCents));
        }

        const int Me = 0, Other = 1;

        /// <summary>The undo the player's machine keeps of a command just applied.</summary>
        UndoBuildCommand UndoOf(ISimCommand command, out UndoEntry<ISimCommand> entry)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            SimClock clock = q.GetSingleton<SimClock>();
            entry = BuildUndo.EntryOf(command, clock.CalendarMs, clock.Tick, 0.0);
            return entry.Inverse as UndoBuildCommand;
        }

        [Test]
        public void UndoingABuildingGivesBackWhatMovingTheLinesCostOnceAndOnlyToItsPlayer()
        {
            var at = new float2(200f, 200f);
            Pipe(901, at);
            MunicipalBudget budget = City(10_000_000_00);
            PlaceAssetsCommand place = ByHand("cellar", at);
            UndoLedger.Note(Em, place, Me);
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00 - PipeCents));

            UndoBuildCommand undo = UndoOf(place, out UndoEntry<ISimCommand> entry);
            Assert.That(entry.CostCents, Is.EqualTo(PipeCents), "as the button says");
            undo.Apply(Em, 2);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(PipeCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00));

            // The same undo sent again, and one of a building whose player it was not: nothing more comes back.
            UndoOf(place, out _).Apply(Em, 3);
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00));
            place = ByHand("cellar", at);
            UndoLedger.Note(Em, place, Me);
            UndoBuildCommand theirs = UndoOf(place, out _);
            theirs.Issuer = Other;
            theirs.Apply(Em, 4);
            Assert.That(theirs.RefundCents, Is.Zero);
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00 - PipeCents));

            // One the bulldozer took since gives nothing back: its undo finds it gone.
            budget.Receive("grants:test", PipeCents);
            place = ByHand("cellar", at);
            UndoLedger.Note(Em, place, Me);
            new RemovePlacedAssetsCommand(at, 1f).Apply(Em, 5);
            UndoBuildCommand late = UndoOf(place, out _);
            late.Apply(Em, 6);
            Assert.That(late.Undone, Is.Zero);
            Assert.That(late.RefundCents, Is.Zero);

            // One that moved no line costs and refunds nothing, as before.
            Assert.That(UndoOf(ByHand("cellar", new float2(300f, -200f)), out entry), Is.Not.Null);
            Assert.That(entry.CostCents, Is.Zero);
        }

        [Test]
        public void UndoingAMoveGivesBackWhatMovingTheLinesCostOnceAndOnlyToItsPlayer()
        {
            float2 from = new float2(200f, 200f), to = new float2(300f, -200f);
            Pipe(901, from);
            Pipe(902, to);
            MunicipalBudget budget = City(10_000_000_00);
            int id = ByHand("cellar", from).FirstId;
            long before = 10_000_000_00 - PipeCents;
            Assert.That(budget.BalanceCents, Is.EqualTo(before));

            MovePlacedAssetCommand Move(float2 at, ulong tick)
            {
                var move = new MovePlacedAssetCommand(id, at, 90f);
                move.Apply(Em, tick);
                Assert.That(move.Moved, Is.True, move.Reason);
                UndoLedger.Note(Em, move, Me);
                return move;
            }

            UndoMoveAssetCommand Undo(MovePlacedAssetCommand move, ulong tick, int issuer, out UndoEntry<ISimCommand> entry)
            {
                UndoOf(move, out entry);
                // As a peer has it.
                var undo = (UndoMoveAssetCommand)CommandCodec.Decode(CommandCodec.Encode(entry.Inverse));
                Assert.That(undo.Validate(), Is.Null);
                undo.Issuer = issuer;
                undo.Apply(Em, tick);
                return undo;
            }

            MovePlacedAssetCommand moved = Move(to, 2);
            Assert.That(moved.LineCents, Is.EqualTo(PipeCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(before - PipeCents));

            // Another player's undo of it does nothing.
            UndoMoveAssetCommand theirs = Undo(moved, 3, Other, out _);
            Assert.That(theirs.Undone, Is.Zero);
            Assert.That(theirs.Reason, Is.EqualTo(UndoLedger.NotYours));
            Assert.That(math.distance(PlacedAssets.All(Em).Single().Position, to), Is.LessThan(0.01f));

            UndoMoveAssetCommand undo = Undo(moved, 4, Me, out UndoEntry<ISimCommand> entry);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.Move));
            Assert.That(entry.CostCents, Is.EqualTo(PipeCents), "as the button says");
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(PipeCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(before), "the pipe it stood on was moved for it before and is not paid again");
            PlacedAsset back = PlacedAssets.All(Em).Single();
            Assert.That(math.distance(back.Position, from), Is.LessThan(0.01f));
            Assert.That(back.Yaw, Is.Zero);

            // Sent again it does nothing more.
            Assert.That(Undo(moved, 5, Me, out _).Undone, Is.Zero);
            Assert.That(budget.BalanceCents, Is.EqualTo(before));

            // Moved on since, it stays where it is and nothing comes back.
            moved = Move(to, 6);
            Move(to + new float2(0f, 3f), 7);
            UndoMoveAssetCommand late = Undo(moved, 8, Me, out _);
            Assert.That(late.Undone, Is.Zero);
            Assert.That(late.Reason, Is.Not.Null);
            Assert.That(budget.BalanceCents, Is.EqualTo(before - PipeCents));

            // A tunnel dug since where it stood refuses it: it stays, and what it paid stays paid.
            moved = Move(new float2(-300f, 200f), 9);
            Lies(UndergroundKind.Tunnel, 900, to, 5f);
            UndoMoveAssetCommand refused = Undo(moved, 10, Me, out _);
            Assert.That(refused.Undone, Is.Zero);
            Assert.That(refused.Reason, Is.EqualTo("A tunnel is in the way below ground."));
            Assert.That(refused.Answer, Is.EqualTo(UndoAnswer.Refused));
            Assert.That(budget.BalanceCents, Is.EqualTo(before - PipeCents));

            // The tunnel gone, the same undo goes through (#2006), once.
            m_There.RemoveAll(v => v.Owner.Id == 900);
            UndoMoveAssetCommand done = Undo(moved, 11, Me, out _);
            Assert.That(done.Undone, Is.EqualTo(1), done.Reason);
            Assert.That(done.Answer, Is.EqualTo(UndoAnswer.Applied));
            Assert.That(math.distance(PlacedAssets.All(Em).Single().Position, to + new float2(0f, 3f)), Is.LessThan(0.01f));
            UndoMoveAssetCommand twice = Undo(moved, 12, Me, out _);
            Assert.That(twice.Undone, Is.Zero);
            Assert.That(twice.Answer, Is.EqualTo(UndoAnswer.Gone));
            Assert.That(budget.BalanceCents, Is.EqualTo(before - PipeCents));
        }

        [Test]
        public void ARefusedUndoStaysTheNextStepOfThePlayer() // #2006
        {
            World before = World.DefaultGameObjectInjectionWorld;
            World.DefaultGameObjectInjectionWorld = m_World;
            CommandQueue.Clear();
            BuildUndo.Listen();
            BuildUndo.Clear();
            try
            {
                var apply = m_World.CreateSystemManaged<ApplyCommandsSystem>();
                void Press()
                {
                    BuildUndo.Undo();
                    BuildUndo.Tick();
                }

                float2 from = new float2(200f, 200f), to = new float2(300f, -200f);
                CommandQueue.Enqueue(new PlaceAssetsCommand("test.below/bench", new float2(-300f, 200f), 0f));
                CommandQueue.Enqueue(new PlaceAssetsCommand("test.below/cellar", from, 0f));
                apply.Update();
                int id = PlacedAssets.All(Em).Single(a => a.AssetKey == AssetCatalog.KeyOf("test.below/cellar")).Id;
                CommandQueue.Enqueue(new MovePlacedAssetCommand(id, to, 0f));
                apply.Update();
                float2 At() => PlacedAssets.All(Em).Single(a => a.Id == id).Position;
                Assert.That(math.distance(At(), to), Is.LessThan(0.01f));
                Assert.That(BuildUndo.Next.Kind, Is.EqualTo(UndoKind.Move));

                // A tunnel dug since where it stood. Pressed twice in a hurry: the move is refused, and the building stays built.
                Lies(UndergroundKind.Tunnel, 900, from, 5f);
                Press();
                Assert.That(BuildUndo.Next.Kind, Is.EqualTo(UndoKind.Props), "what a further press asks for");
                Press();
                apply.Update();
                BuildUndo.Tick();
                apply.Update();
                Assert.That(math.distance(At(), to), Is.LessThan(0.01f));
                Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(2), "no older step was undone in its stead");
                Assert.That(BuildUndo.Next.Kind, Is.EqualTo(UndoKind.Move));

                // The tunnel gone, a press takes the move back, and the next ones what was built before it.
                m_There.Clear();
                Press();
                Press();
                apply.Update();
                Assert.That(math.distance(At(), from), Is.LessThan(0.01f));
                BuildUndo.Tick();
                apply.Update();
                Assert.That(PlacedAssets.All(Em).Single().AssetKey, Is.EqualTo(AssetCatalog.KeyOf("test.below/bench")));
                Press();
                apply.Update();
                Assert.That(PlacedAssets.All(Em), Is.Empty);
                Assert.That(BuildUndo.CanUndo, Is.False);
            }
            finally
            {
                BuildUndo.Clear();
                CommandQueue.Clear();
                World.DefaultGameObjectInjectionWorld = before;
            }
        }

        [Test]
        public void APublicBuildingIsJudgedAgainstATunnelByItsDepth() // #2006
        {
            ServiceRegistry.Current.Register(new ServiceType { Id = "test.hospital", Name = "Hospital", CategoryId = "education", BuildCostCents = SchoolCents, AssetIds = { "test.below/hall" } });
            Tunnel();
            string Tool(string type, string asset, float2 at, List<InTheWay> where) => ServiceTool.Check(Em, ServiceRegistry.Current.Find(type), AssetCatalog.Current.Find(asset), at, 0f, true, out _, out _, null, where);
            string Command(string type, float2 at)
            {
                var place = new PlaceServiceBuildingCommand(type, at, 0f, true);
                place.Apply(Em, 1);
                Assert.That(place.Placed > 0, Is.EqualTo(place.Reason == null));
                return place.Reason;
            }

            // On top of the hill the ground is nearly level: 55 m of basements reach the tunnel, 8 m do not.
            var there = new List<InTheWay>();
            Assert.That(Tool("test.hospital", "test.below/hall", float2.zero, there), Is.EqualTo("A road tunnel is in the way below ground."));
            Assert.That(there, Is.Not.Empty, "marked where it is");
            Assert.That(Command("test.hospital", float2.zero), Is.EqualTo("A road tunnel is in the way below ground."));
            there.Clear();
            Assert.That(Tool("test.school", "test.below/school", float2.zero, there), Is.Null, "it stands over the tunnel");
            Assert.That(there, Is.Empty);

            // Where the road runs on the ground it is refused as before.
            Assert.That(Tool("test.school", "test.below/school", new float2(385f, 0f), there), Is.EqualTo("A road runs through it."));
            var over = new Core.Zoning.Rect2(float2.zero, new float2(0f, 1f), new float2(15f, 15f));
            Assert.That(TransportEditor.OverlapsRoad(Em, over, underDecks: true), Is.True, "in plan it runs through");
            Assert.That(TransportEditor.OverlapsRoad(Em, over, underDecks: true, overTunnels: true), Is.False);
            over.Centre = new float2(385f, 0f);
            Assert.That(TransportEditor.OverlapsRoad(Em, over, underDecks: true, overTunnels: true), Is.True);
            Assert.That(Command("test.school", float2.zero), Is.Null);
        }

        [Test]
        public void ATunnelShowsWhereItMeetsABasement() // #2006
        {
            int school = ServiceBuildings.Place(Em, ServiceRegistry.Current.Find("test.school"), AssetCatalog.KeyOf("test.below/hall"), float2.zero, 0f, 0);
            RoadPlan plan = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-400, 0, 5), new float3(400, 0, 5)), null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game);
            Assert.That(plan.Tunnel.Problem, Is.EqualTo("Runs into the basement of a public building: School."));
            InTheWay mark = plan.Tunnel.Blocking.Single();
            Assert.That(mark.Owner.Id, Is.EqualTo(school));
            Assert.That(mark.At.X, Is.InRange(-15.1f, 15.1f));
            Assert.That(mark.At.Z, Is.EqualTo(5f).Within(10f));
            Assert.That(mark.Volumes, Is.Not.Empty, "the basement, for the underground view");

            // The lines that are not roads: funiculars, monorails and canals plan with the same call.
            var route = new List<Vector3>();
            for (int x = -300; x <= 300; x += 5) route.Add(new Vector3(x, 22f, 0f));
            Core.Transit.FunicularType hill = Core.Transit.Funiculars.Type("funicular.hill");
            LineTunnelPlan line = LineTunnels.Plan(Em, route, TunnelUse.Funicular, 25f, Core.Transit.FunicularTunnels.TunnelFrom(hill), Core.Transit.FunicularTunnels.Bore(hill), null, default);
            Assert.That(line.Problem, Is.EqualTo("Runs into the basement of a public building: School."));
            Assert.That(line.Blocking.Single().Owner.Id, Is.EqualTo(school));
            Assert.That(line.Blocking.Single().At.Z, Is.EqualTo(0f).Within(5f));

            Assert.That(ServiceBuildings.Remove(Em, school), Is.True);
            plan = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-400, 0, 5), new float3(400, 0, 5)), null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game);
            Assert.That(plan.Tunnel.Problem, Is.Null);
            Assert.That(plan.Tunnel.Blocking, Is.Null);
            line = LineTunnels.Plan(Em, route, TunnelUse.Funicular, 25f, Core.Transit.FunicularTunnels.TunnelFrom(hill), Core.Transit.FunicularTunnels.Bore(hill), null, default);
            Assert.That(line.Problem, Is.Null);
            Assert.That(line.Blocking, Is.Null);
        }

        [Test]
        public void ThePublicBuildingsStreetIsTheOneItsFrontFaces() // #2006
        {
            // Its front is 15 m north of its middle: a street 45 m north is in reach of its front, though not of its middle, and one 45 m south is not.
            var at = new float2(300f, -200f);
            int id = ServiceBuildings.Place(Em, ServiceRegistry.Current.Find("test.school"), AssetCatalog.KeyOf("test.below/school"), at, 0f, 0);
            ServiceBuilding school = ServiceBuildings.All(Em).Single(b => b.Id == id);
            void Street(float z) => Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(200f, 0f, z), new float3(400f, 0f, z)), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Street(at.y - 45f);
            Assert.That(ServiceUnderground.StreetOf(Em, school), Is.EqualTo(Entity.Null));
            Street(at.y + 45f);
            Assert.That(ServiceUnderground.StreetOf(Em, school), Is.EqualTo(RoadNetworkEditor.FindSegment(Em, new float3(at.x, 0f, at.y + 45f), 5f, out _)));
            school.Yaw = 180f;
            Assert.That(ServiceUnderground.StreetOf(Em, school), Is.EqualTo(RoadNetworkEditor.FindSegment(Em, new float3(at.x, 0f, at.y - 45f), 5f, out _)), "turned round");
        }

        [Test]
        public void AnUndoOfAMoveNeedsAProofAndTheOfficeOfTheMove()
        {
            City(10_000_000_00);
            int id = ByHand("cellar", new float2(200f, 200f)).FirstId;
            var forged = new UndoMoveAssetCommand(0, id, new float2(-300f, 200f), 0f, new float2(200f, 200f), 0f);
            forged.Apply(Em, 2);
            Assert.That(forged.Undone, Is.Zero);
            Assert.That(forged.Reason, Is.EqualTo(UndoLedger.NotYours));
            Assert.That(CommandPermissions.AllFor(forged, Em).ToArray(), Is.EqualTo(new[] { Core.Politics.Permissions.PropsPlace }));
            Assert.That(forged.PlacesIn(Em), Is.EquivalentTo(new[] { new float2(-300f, 200f), new float2(200f, 200f) }), "where it stands and where it goes");

            // One that did not move leaves nothing to undo.
            var off = new MovePlacedAssetCommand(id, new float2(9000f, 0f), 0f);
            off.Apply(Em, 3);
            Assert.That(off.Moved, Is.False);
            Assert.That(MoveUndo.EntryFor(off, 0, 3, 0.0), Is.Null);
        }

        [Test]
        public void ATunnelMayNotBeDugThroughAPublicBuildingsBasement()
        {
            ServiceRegistry.Current.Register(new ServiceType { Id = "test.hospital", Name = "Hospital", CategoryId = "education", BuildCostCents = SchoolCents, AssetIds = { "test.below/hall" } });
            RoadPlan Plan(float z) => RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-400, 0, z), new float3(400, 0, z)), null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game);
            int Roads()
            {
                using EntityQuery roads = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
                return roads.CalculateEntityCount();
            }

            // As in an older save: the tunnel is there and the hospital stands over it. Both stay.
            Tunnel();
            int before = Roads();
            MunicipalBudget budget = City(10_000_000_00);
            int hospital = ServiceBuildings.Place(Em, ServiceRegistry.Current.Find("test.hospital"), AssetCatalog.KeyOf("test.below/hall"), float2.zero, 0f, 0);
            UndergroundVolume room = UndergroundIndex.Collect(Em).Single(v => AssetUnderground.IsService(v.Owner));
            Assert.That(room.Owner.Id, Is.EqualTo(hospital));
            Assert.That(room.Bottom, Is.LessThan(60f - 55f));

            void Refused(string who)
            {
                RoadPlan plan = Plan(18f);
                Assert.That(plan.Valid, Is.False, who);
                Assert.That(plan.Tunnel.Problem, Is.EqualTo("Runs into the basement of a public building: Hospital."), who);
            }

            Refused("in a game");
            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            Refused("in god mode");
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = true;
            Refused("in the scenario editor");
            GameSession.IsScenarioEditor = false;
            using (PlacedUnderground.AsMapped()) Refused("in a real map's import");

            Assert.That(Roads(), Is.EqualTo(before), "what clashed already stays");
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00), "and nobody pays for it");

            // Gone, it is in nobody's way.
            Assert.That(ServiceBuildings.Remove(Em, hospital), Is.True);
            Assert.That(UndergroundIndex.Collect(Em).Exists(v => AssetUnderground.IsService(v.Owner)), Is.False);
        }

        [Test]
        public void ARefusalNamesThePublicBuildingAndItsStreet()
        {
            var at = new float2(300f, -200f);
            var built = new PlaceServiceBuildingCommand("test.school", at, 0f, true);
            built.Apply(Em, 1);
            Assert.That(built.Placed, Is.GreaterThan(0), built.Reason);
            string Judged(UndergroundKind works)
            {
                UndergroundVolume[] box = { UndergroundVolume.Box(new UndergroundOwner(works, -1), at.x, at.y, new Vector2(1f, 0f), 20f, 20f, Ground(at), Ground(at) - 6f) };
                ClashVerdict verdict = UndergroundIndex.Judge(Em, box, works);
                Assert.That(verdict.Blocked, Is.True, works.ToString());
                return UndergroundIndex.BlockedText(verdict.BlockedBy);
            }

            foreach (UndergroundKind works in new[] { UndergroundKind.CarPark, UndergroundKind.Station, UndergroundKind.Tunnel, UndergroundKind.Gallery, UndergroundKind.UtilityLine })
            {
                Assert.That(Judged(works), Is.EqualTo("Runs into the basement of a public building: School."), works.ToString());
            }

            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(200f, 0f, at.y + 32f), new float3(400f, 0f, at.y + 32f)), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Entity street = RoadNetworkEditor.FindSegment(Em, new float3(at.x, 0f, at.y + 32f), 5f, out _);   // it faces north
            Assert.That(StreetNameEditor.Set(Em, street, "Rua Direita"), Is.True);
            Assert.That(Judged(UndergroundKind.CarPark), Is.EqualTo("Runs into the basement of a public building: School, Rua Direita."));

            // Basements are kept apart above ground, as ever.
            Assert.That(ByHand("cellar", at + new float2(0f, -60f)).Placed, Is.EqualTo(1));
        }

        [Test]
        public void PuttingABulldozedBuildingBackIsFreeOfItsLinesOnlyWithItsPlayersProof()
        {
            var at = new float2(200f, 200f);
            Pipe(901, at);
            MunicipalBudget budget = City(10_000_000_00);
            RestoreAreaPropsCommand Restore(int issuer, ulong tick)
            {
                var restore = new RestoreAreaPropsCommand(0, new[] { "test.below/cellar" }, new[] { at }, new[] { 0f }) { Issuer = issuer };
                restore.Apply(Em, tick);
                return restore;
            }

            // Made up: nothing was bulldozed, so it is built and paid as by hand.
            Assert.That(Restore(Me, 1).Undone, Is.EqualTo(1));
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00 - PipeCents));

            var remove = new RemovePlacedAssetsCommand(at, 1f);
            remove.Apply(Em, 2);
            Assert.That(remove.Removed, Is.EqualTo(1));
            UndoLedger.Note(Em, remove, Me);
            RestoreAreaPropsCommand back = Restore(Me, 3);
            Assert.That(back.Undone, Is.EqualTo(1), back.Reason);
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00 - PipeCents), "its lines were moved when it was built");

            // Another player's removal is no proof, nor is one used up.
            remove = new RemovePlacedAssetsCommand(at, 1f);
            remove.Apply(Em, 4);
            UndoLedger.Note(Em, remove, Me);
            Assert.That(Restore(Other, 5).Undone, Is.EqualTo(1));
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00 - 2 * PipeCents));
        }

        [Test]
        public void ACopySaysWhatItWouldMeetBeforeItIsPutDown()
        {
            float2 tunnel = new float2(200f, 200f), pipe = new float2(-300f, 200f), school = new float2(300f, -200f);
            Lies(UndergroundKind.CarPark, 900, tunnel, 5f);
            Pipe(901, pipe);
            Lies(UndergroundKind.Station, 902, school, 5f, UndergroundStations.BoxDetail);
            MunicipalBudget budget = City(10_000_000_00);
            var paste = new PasteBlueprintCommand(null, null, null, new[] { new PlaceServiceBuildingCommand("test.school", school, 0f, false) },
                new[] { new PlaceAssetsCommand("test.below/cellar", new[] { tunnel, pipe }, new[] { 0f, 0f }), new PlaceAssetsCommand("test.below/bench", tunnel + 40f, 0f) });
            PropSiting.PasteBelow below = PropSiting.Below(Em, paste);
            Assert.That(below.Refused, Is.EqualTo(2));
            Assert.That(below.Reason, Is.EqualTo("An underground station is in the way below ground."), "the first left out, in the order they are built");
            Assert.That(below.InTheWay.Select(w => w.Owner.Id), Is.EquivalentTo(new long[] { 900, 902 }));
            Assert.That(below.LineCents, Is.EqualTo(PipeCents));
            Assert.That(PropSiting.Below(Em, (PasteBlueprintCommand)null).Refused, Is.Zero);

            paste.Apply(Em, 1);
            Assert.That(PlacedAssets.All(Em).Count(a => a.AssetKey == AssetCatalog.KeyOf("test.below/cellar")), Is.EqualTo(1), "as it said");
            Assert.That(ServiceBuildings.All(Em), Is.Empty);
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00 - PipeCents));

            // Its undo gives the lines' price back too.
            UndoLedger.Note(Em, paste, Me);
            UndoOf(paste, out UndoEntry<ISimCommand> entry);
            Assert.That(entry.CostCents, Is.EqualTo(PipeCents));
            var undo = (UndoBlueprintCommand)entry.Inverse;
            undo.Apply(Em, 2);
            Assert.That(undo.RefundCents, Is.EqualTo(PipeCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00));
        }

        [Test]
        public void TheToolTakesTheGroundAsTheLandmarkLevelsIt()
        {
            var problems = new List<string>();
            Blueprint fort = Blueprint.Parse(@"{
  ""format"": 3, ""requires"": [""landmark"", ""units"", ""ground""], ""name"": ""Fort"", ""landmark"": {""real_name"": ""Fort""},
  ""units"": [{""id"": ""fort"", ""asset"": ""test.below/fort"", ""x"": 0, ""z"": 0, ""yaw"": 0}],
  ""ground"": [{""id"": ""pad"", ""mode"": ""level"", ""outline"": [[-22, -22], [22, -22], [22, 22], [-22, 22]], ""blend_m"": 5}]
}", problems, fromPackage: true);
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            BlueprintEntry entry = BlueprintCatalog.Entry("test.below", "blueprints/fort.json", fort, null);
            entry.PackageVersion = "1.0.0";
            BlueprintCatalog.Current.Put(entry);

            CatalogAsset asset = AssetCatalog.Current.Find("test.below/fort");
            var at = new float2(170f, 0f); // on the side of the hill, which falls some 4 m across the fort; it stands wholly on the flat part of its pad
            void TunnelAt(float top)
            {
                m_There.Clear();
                m_There.Add(new UndergroundVolume(new UndergroundOwner(UndergroundKind.Tunnel, 900), new Vector3(at.x - 50f, top - 2f, at.y), new Vector3(at.x + 50f, top - 2f, at.y), 2f, 2f));
            }

            string Shown() => PropSiting.First(PropSiting.Below(Em, asset, new[] { at }, new[] { 0f }, 0, null, new List<InTheWay>(), out _));

            // The lowest tunnel, by the height of its roof, that the ghost shows as in the way.
            float lowest = Ground(at);
            for (float top = lowest; top > lowest - 20f; top -= 0.25f)
            {
                TunnelAt(top);
                if (Shown() == null) break;
                lowest = top;
            }

            float corner = math.min(Ground(at + new float2(15f, 15f)), Ground(at + new float2(15f, -15f)));
            Assert.That(lowest, Is.GreaterThan(corner - 8f + 1f), "not from its lowest corner as the hill lies now");

            TunnelAt(lowest);
            PlaceAssetsCommand refused = ByHand("fort", at);
            Assert.That(refused.Placed, Is.Zero);
            Assert.That(refused.Reason, Is.EqualTo("A tunnel is in the way below ground."), "as shown");
            TunnelAt(lowest - 0.25f);
            PlaceAssetsCommand placed = ByHand("fort", at);
            Assert.That(placed.Placed, Is.EqualTo(1), placed.Reason);
            Assert.That(placed.Earth.Applied, Is.True, "it levelled its ground");

            // The same for a move of it.
            int id = placed.FirstId;
            at = new float2(-170f, 0f);
            TunnelAt(Ground(at) - 6f);
            string shown = PropSiting.First(PropSiting.Below(Em, asset, new[] { at }, new[] { 0f }, id, null, new List<InTheWay>(), out _));
            var move = new MovePlacedAssetCommand(id, at, 0f);
            move.Apply(Em, 5);
            Assert.That(move.Reason, Is.EqualTo(shown));
            Assert.That(shown, Is.EqualTo("A tunnel is in the way below ground."));
        }

        [Test]
        public void ALinesTunnelCountsAtItsDugSizeAndIsNamedByWhatRunsInIt()
        {
            LineTunnels.Touch(); // the index knows of them once they are used
            Entity line = Em.CreateEntity();
            float2 at = new float2(300f, 300f);
            float y = Ground(at) - 6f;
            Em.AddBuffer<LineTunnel>(line).Add(new LineTunnel { Use = TunnelUse.Funicular, Section = TunnelProfiles.Rail(Core.Rail.RailKind.Heavy, 1, Core.Rail.Electrification.None, Core.Rail.RailRules.StandardGaugeMm, TunnelShape.Circular, TunnelLayout.TwinBore, 120f, DigClass.SoftRock), Points = 2 });
            DynamicBuffer<LineTunnelPoint> points = Em.AddBuffer<LineTunnelPoint>(line);
            points.Add(new LineTunnelPoint { At = new float3(at.x - 60f, y, at.y) });
            points.Add(new LineTunnelPoint { At = new float3(at.x + 60f, y, at.y) });
            Assert.That(ByHand("cellar", at).Reason, Is.EqualTo("A funicular tunnel is in the way below ground."));
        }

        [Test]
        public void PipesInTheWayAreMovedAtAPriceShownBefore()
        {
            var at = new float2(200f, 200f);
            Pipe(901, at);
            CatalogAsset cellar = AssetCatalog.Current.Find("test.below/cellar");
            MunicipalBudget budget = City(PipeCents - 1);
            string[] refused = PropSiting.Below(Em, cellar, new[] { at }, new[] { 0f }, 0, null, new List<InTheWay>(), out long shown);
            Assert.That(refused, Is.Null);
            Assert.That(shown, Is.EqualTo(PipeCents));

            PlaceAssetsCommand poor = ByHand("cellar", at);
            Assert.That(poor.Placed, Is.Zero);
            Assert.That(WaysOut.IsMoneyRefusal(poor.Reason), Is.True, poor.Reason);
            Assert.That(budget.BalanceCents, Is.EqualTo(PipeCents - 1));

            budget.Receive("grants:test", 1);
            PlaceAssetsCommand place = ByHand("cellar", at);
            Assert.That(place.Placed, Is.EqualTo(1), place.Reason);
            Assert.That(place.LineCents, Is.EqualTo(PipeCents));
            Assert.That(budget.BalanceCents, Is.Zero);
        }

        [Test]
        public void InTheScenarioEditorTheLinesAreFree()
        {
            var at = new float2(200f, 200f);
            Pipe(901, at);
            MunicipalBudget budget = City(1_000_00);
            GameSession.IsScenarioEditor = true;
            PlaceAssetsCommand place = ByHand("cellar", at);
            Assert.That(place.Placed, Is.EqualTo(1), place.Reason);
            Assert.That(place.LineCents, Is.Zero);
            Assert.That(budget.BalanceCents, Is.EqualTo(1_000_00));
        }

        [Test]
        public void AMovedBuildingIsRefusedWhereATunnelIsAndPaysForNewLinesOnly()
        {
            var at = new float2(200f, 200f);
            var over = new float2(-300f, 200f);
            var free = new float2(300f, -200f);
            MunicipalBudget budget = City(10_000_000_00);
            int id = ByHand("cellar", at).FirstId;
            Lies(UndergroundKind.Tunnel, 900, over, 5f);
            Pipe(901, free);

            var move = new MovePlacedAssetCommand(id, over, 0f);
            move.Apply(Em, 2);
            Assert.That(move.Moved, Is.False);
            Assert.That(move.Reason, Is.EqualTo("A tunnel is in the way below ground."));
            Assert.That(math.distance(PlacedAssets.All(Em).Single().Position, at), Is.LessThan(0.01f), "it stays where it was");
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00));

            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            move = new MovePlacedAssetCommand(id, over, 0f);
            move.Apply(Em, 3);
            Assert.That(move.Moved, Is.False, "in god mode too");
            GameSetup.Current = new GameSetup();

            move = new MovePlacedAssetCommand(id, free, 0f);
            move.Apply(Em, 4);
            Assert.That(move.Moved, Is.True, move.Reason);
            Assert.That(move.LineCents, Is.EqualTo(PipeCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00 - PipeCents));

            move = new MovePlacedAssetCommand(id, free + new float2(0f, 3f), 0f);
            move.Apply(Em, 5);
            Assert.That(move.Moved, Is.True, move.Reason);
            Assert.That(move.LineCents, Is.Zero, "that pipe was moved out of its way already");
        }

        [Test]
        public void AProposedLandmarkIsRefusedForAnyOfItsUnitsAndCostsNothing()
        {
            MunicipalBudget budget = City(10_000_000_00);
            Lies(UndergroundKind.CarPark, 900, new float2(0f, -300f), 5f);
            string why = PlaceBlueprintCommand.WhyNotProposed(Em, Key, out _, out _, out SitingVerdict below);
            Assert.That(why, Is.EqualTo("An underground car park is in the way below ground."));
            Assert.That(below.Blocking.Single().At.Z, Is.EqualTo(-300f).Within(1f), "under its second unit");

            PlaceBlueprintCommand place = Propose();
            Assert.That(place.Reason, Is.EqualTo("An underground car park is in the way below ground."));
            Assert.That(place.Placed, Is.Zero);
            Assert.That(PlacedAssets.All(Em), Is.Empty, "all or nothing");
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00));
            Assert.That(NotificationFeed.Items, Is.Empty, "the player asked: the tool answers");

            // The player clears the place and builds it.
            m_There.Clear();
            Assert.That(Propose().Placed, Is.EqualTo(2));
            Assert.That(budget.BalanceCents, Is.EqualTo(9_000_000_00));
        }

        [Test]
        public void AProposedLandmarksPriceHoldsTheLinesItMoves()
        {
            MunicipalBudget budget = City(10_000_000_00);
            Pipe(901, new float2(0f, 300f));
            Pipe(902, new float2(0f, -300f));
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, Key, out long cents, out _, out SitingVerdict below), Is.Null);
            Assert.That(below.RelocateCents, Is.EqualTo(2 * PipeCents));
            Assert.That(cents, Is.EqualTo(1_000_000_00 + 2 * PipeCents));
            PlaceBlueprintCommand place = Propose();
            Assert.That(place.Placed, Is.EqualTo(2), place.Reason);
            Assert.That(place.LineCents, Is.EqualTo(2 * PipeCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(10_000_000_00 - cents));
        }

        [Test]
        public void AnUpgradeAnswersForItsNewRoomsOnly()
        {
            City(10_000_000_00);
            Assert.That(Propose().Placed, Is.EqualTo(2));
            // An older save: a tunnel and a pipe run through what stands, and nothing asks about them.
            Lies(UndergroundKind.Tunnel, 900, new float2(0f, 300f), 5f);
            Pipe(901, new float2(0f, 300f));
            On(2031);
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, DeepKey, out long price, out bool upgrade, out _), Is.Null);
            Assert.That(upgrade, Is.True);
            Assert.That(price, Is.EqualTo(500_000_00), "no line is paid for twice");

            // A tunnel under the old vaults is in the way of the deeper ones.
            Lies(UndergroundKind.Tunnel, 903, new float2(0f, -300f), 20f);
            PlaceBlueprintCommand refused = Propose(DeepKey);
            Assert.That(refused.Reason, Is.EqualTo("A tunnel is in the way below ground."));
            Assert.That(PlacedBlueprints.All(Em).Single().Key, Is.EqualTo(Key), "what stood stays");

            m_There.RemoveAll(v => v.Owner.Id == 903);
            PlaceBlueprintCommand built = Propose(DeepKey);
            Assert.That(built.Placed, Is.EqualTo(2), built.Reason);
            Assert.That(built.Upgraded, Is.EqualTo(2));
        }

        [Test]
        public void ANewGameLeavesAClashingLandmarkOutAndSaysWhichAndWhyOnce()
        {
            Lies(UndergroundKind.Station, 900, new float2(0f, 300f), 5f, UndergroundStations.BoxDetail);
            var whole = new PlaceBlueprintCommand(Key, TerraformContext.ScenarioEditor) { AsBuilt = true };
            whole.Apply(Em, 1);
            Assert.That(whole.Placed, Is.Zero);
            Notification said = NotificationFeed.Items.Single();
            Assert.That(said.Body, Does.Contain("Vaults").And.Contain("An underground station is in the way below ground."));
            Assert.That(said.HasLocation, Is.True);
            Assert.That(said.Location.z, Is.EqualTo(300f).Within(20f));

            Assert.That(ByHand("crypt", new float2(0f, 600f), asBuilt: true).Placed, Is.EqualTo(1), "the others stand");
            Assert.That(NotificationFeed.Items.Count, Is.EqualTo(1));
        }

        [Test]
        public void TheCityImportLeavesOutTheLandmarksItsOwnTunnelsRunUnder()
        {
            Assert.That(ByHand("crypt", new float2(0f, 600f), asBuilt: true).Placed, Is.EqualTo(1));
            Assert.That(ByHand("bridge", new float2(0f, -600f), asBuilt: true).Placed, Is.EqualTo(1));
            int[] landmarks = LeaveOutClashingLandmarksCommand.Standing(Em);
            Assert.That(landmarks.Length, Is.EqualTo(2));
            int players = ByHand("cellar", new float2(300f, 300f)).FirstId;

            var none = new LeaveOutClashingLandmarksCommand(landmarks);
            Assert.That(none.Validate(), Is.Null);
            none.Apply(Em, 2);
            Assert.That(none.Removed, Is.Zero);
            Assert.That(NotificationFeed.Items, Is.Empty);

            // What the import dug.
            Lies(UndergroundKind.Tunnel, 900, new float2(0f, 600f), 5f);
            Lies(UndergroundKind.Tunnel, 901, new float2(0f, -600f), 5f);
            Lies(UndergroundKind.Tunnel, 902, new float2(300f, 300f), 5f);
            var look = new LeaveOutClashingLandmarksCommand(landmarks);
            look.Apply(Em, 3);
            Assert.That(look.Removed, Is.EqualTo(1));
            Assert.That(look.Kept, Is.EqualTo(1), "the bridge, whose road the imported streets run over");
            Assert.That(look.KeptIds.Count, Is.EqualTo(1));
            List<PlacedAsset> left = PlacedAssets.All(Em);
            Assert.That(left.Exists(a => a.AssetKey == AssetCatalog.KeyOf("test.below/crypt")), Is.False);
            Assert.That(left.Exists(a => a.AssetKey == AssetCatalog.KeyOf("test.below/bridge")), Is.True);
            Assert.That(left.Exists(a => a.Id == players), Is.True, "what the player built is not looked at");
            Assert.That(NotificationFeed.Items.Count, Is.EqualTo(2));
            Assert.That(NotificationFeed.Items.Count(n => n.Body.Contains("crypt")), Is.EqualTo(1));
            Notification stays = NotificationFeed.Items.Single(n => n.Title.Contains("bridge"));
            Assert.That(stays.Body, Is.EqualTo("A tunnel is in the way below ground."));
            Assert.That(stays.HasLocation, Is.True);
            Assert.That(stays.Location.z, Is.EqualTo(-600f).Within(10f), "where the two meet");

            look = new LeaveOutClashingLandmarksCommand(landmarks.Where(id => !look.KeptIds.Contains(id)).ToArray());
            look.Apply(Em, 4);
            Assert.That(NotificationFeed.Items.Count, Is.EqualTo(2), "each said once");
        }

        [Test]
        public void AFinishedImportGoesOnWithTheLandmarksNothingIsUnder()
        {
            int crypt = ByHand("crypt", new float2(0f, 600f), asBuilt: true).FirstId, bridge = ByHand("bridge", new float2(0f, -600f), asBuilt: true).FirstId;
            int[] landmarks = LeaveOutClashingLandmarksCommand.Standing(Em);
            Assert.That(LeaveOutClashingLandmarksCommand.Unclashing(Em, landmarks), Is.EqualTo(landmarks));

            // The player's own tunnel, dug in god mode after the import had looked at its streets and was left unfinished.
            Lies(UndergroundKind.Tunnel, 900, new float2(0f, 600f), 5f);
            Pipe(901, new float2(0f, -600f));
            int[] rest = LeaveOutClashingLandmarksCommand.Unclashing(Em, landmarks);
            Assert.That(rest, Is.EqualTo(new[] { bridge }), "a pipe is no clash");
            var look = new LeaveOutClashingLandmarksCommand(rest);
            look.Apply(Em, 3);
            Assert.That(look.Removed, Is.Zero);
            Assert.That(PlacedAssets.All(Em).Exists(a => a.Id == crypt), Is.True, "what stands stays");
            Assert.That(NotificationFeed.Items, Is.Empty);
            Assert.That(LeaveOutClashingLandmarksCommand.Unclashing(Em, null), Is.Empty);

            // Saved while the import's own lines were opening, it is the other way round: what clashed then is looked at.
            Assert.That(LeaveOutClashingLandmarksCommand.Clashing(Em, landmarks), Is.EqualTo(new[] { crypt }));
            Assert.That(LeaveOutClashingLandmarksCommand.Clashing(Em, new[] { bridge }), Is.Empty);
            Assert.That(LeaveOutClashingLandmarksCommand.Clashing(Em, null), Is.Empty);
        }

        static OsmStreetProfile Way(params string[] tags)
        {
            var read = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) read[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(read);
        }

        /// <summary>A mapped road through the hill in a tunnel 800 m long, <paramref name="z"/> metres north of its top, with its approaches, and with <paramref name="bridge"/> a street on a bridge across the top.</summary>
        static OsmStreetNetwork Mapped(float z, bool bridge = true)
        {
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-600, z), [2] = new Vector2(-400, z), [3] = new Vector2(400, z), [4] = new Vector2(600, z),
                [5] = new Vector2(0, -15), [6] = new Vector2(0, 15),
            };
            var ways = new List<(long, OsmStreetProfile, long[])>
            {
                (10, Way("highway", "secondary"), new long[] { 1, 2 }),
                (11, Way("highway", "secondary", "tunnel", "yes", "layer", "-1"), new long[] { 2, 3 }),
                (12, Way("highway", "secondary"), new long[] { 3, 4 }),
            };
            if (bridge) ways.Add((13, Way("highway", "secondary", "bridge", "yes", "layer", "1"), new long[] { 5, 6 }));
            return OsmStreetNetwork.FromWays(ways, positions, new Vector2(-1000, -1000), new Vector2(1000, 1000));
        }

        [Test]
        public void ABridgeInAMappedTunnelsWayIsLeftOutBeforeTheStreetsAreLaid()
        {
            int id = ByHand("bridge", float2.zero, asBuilt: true).FirstId;
            Assert.That(id, Is.GreaterThan(0));
            OsmStreetNetwork map = Mapped(0f);
            LeaveOutClashingLandmarksCommand look = LeaveOutClashingLandmarksCommand.Ahead(Em, new[] { id }, map.Pieces);
            Assert.That(look, Is.Not.Null);
            Assert.That(look.ToCome.All(p => p.WayId == 11), Is.True, "the tunnel alone is looked at");
            Assert.That(look.Validate(), Is.Null);
            look.Apply(Em, 2);
            Assert.That(look.Removed, Is.EqualTo(1));
            Assert.That(look.Kept, Is.Zero);
            Assert.That(PlacedAssets.All(Em), Is.Empty);
            Notification said = NotificationFeed.Items.Single();
            Assert.That(said.Body, Does.Contain("bridge").And.Contain("A road tunnel is in the way below ground."));
            Assert.That(said.HasLocation, Is.True);

            var streets = new ImportStreetsCommand(map);
            streets.Apply(Em, 3);
            Assert.That(streets.Built, Is.GreaterThan(0));
            Assert.That(streets.Carried, Is.Zero, "no deck takes the mapped bridge's place");
        }

        [Test]
        public void ABridgeBesideAMappedTunnelStays()
        {
            int id = ByHand("bridge", float2.zero, asBuilt: true).FirstId;
            Assert.That(LeaveOutClashingLandmarksCommand.Ahead(Em, new[] { id }, Mapped(150f).Pieces), Is.Null, "none comes near");
            Assert.That(LeaveOutClashingLandmarksCommand.Ahead(Em, new int[0], Mapped(0f).Pieces), Is.Null, "no landmark to look at");
            LeaveOutClashingLandmarksCommand look = LeaveOutClashingLandmarksCommand.Ahead(Em, new[] { id }, Mapped(45f).Pieces);
            Assert.That(look, Is.Not.Null);
            look.Apply(Em, 2);
            Assert.That(look.Removed, Is.Zero);
            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(1));
            Assert.That(NotificationFeed.Items, Is.Empty);
        }

        [Test]
        public void AMappedTunnelIsPlannedAsItWillBeDugAndItsMouthsPassABridge()
        {
            TunnelsToCome tunnels = new ImportStreetsCommand(Mapped(0f, bridge: false)).PlanTunnels(Em);
            Assert.That(tunnels.Volumes, Is.Not.Empty);
            Assert.That(tunnels.Uses, Is.All.EqualTo(TunnelUse.Road));
            Assert.That(tunnels.Mouths.Values.Sum(m => m.Count), Is.EqualTo(2), "one at each side of the hill");
            using (EntityQuery roads = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>())) Assert.That(roads.CalculateEntityCount(), Is.Zero, "nothing is built");

            AssetDefinition bridge = AssetCatalog.Current.Find("test.below/bridge").Definition;
            bool Blocked(float2 p)
            {
                var rooms = new List<UndergroundVolume>();
                PlacingUnderground.AddRooms(bridge, p, 0f, PlacementFrame.Identity, 1f, PlacingUnderground.Ground, rooms);
                return PlacingUnderground.CheckPlanned(rooms, tunnels.Volumes, tunnels.Mouths).Blocked;
            }

            Assert.That(Blocked(float2.zero), Is.True);
            foreach (List<float3> mouths in tunnels.Mouths.Values)
            {
                foreach (float3 mouth in mouths) Assert.That(Blocked(mouth.xz), Is.False, "its mouth is at the bridge's end (#1686)");
            }
        }

        [Test]
        public void ABridgeMayStandWhereATunnelsMouthMeetsItButNotOnTheTunnel()
        {
            Tunnel();
            AssetDefinition bridge = AssetCatalog.Current.Find("test.below/bridge").Definition;
            SitingVerdict At(float2 p)
            {
                var rooms = new List<UndergroundVolume>();
                PlacingUnderground.AddRooms(bridge, p, 0f, PlacementFrame.Identity, 1f, PlacingUnderground.Ground, rooms);
                return new PlacingUnderground(Em).Check(rooms);
            }

            Assert.That(At(float2.zero).Blocked, Is.True, "a pier on the bore");
            bool any = false;
            using EntityQuery query = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using Unity.Collections.NativeArray<Entity> segments = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in segments)
            {
                if (!UndergroundTunnels.IsTunnel(Em, e) || !UndergroundTunnels.PortalAtEnd(Em, e, false)) continue;
                any = true;
                Assert.That(At(Em.GetComponentData<RoadSegment>(e).Curve.Position(0f).xz).Blocked, Is.False, "the tunnel starts at the bridge's end");
            }

            Assert.That(any, Is.True);
        }

        [Test]
        public void TheImportsCommandIsTheRulesOnly()
        {
            var command = new LeaveOutClashingLandmarksCommand(new[] { 1 });
            Assert.That(CommandPermissions.Ungoverned, Has.Member(nameof(LeaveOutClashingLandmarksCommand)));
            Assert.That(CommandPermissions.ChangesRules[nameof(LeaveOutClashingLandmarksCommand)], Is.EqualTo(Cheats.None));
            Assert.That(CommandPermissions.UsesConsoleTool(command, 0), Is.False, "a new game on a real map is no cheat");
            Assert.That(new LeaveOutClashingLandmarksCommand(null).Validate(), Is.Null);
        }
    }
}
