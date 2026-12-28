using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The distance dangerous goods of a goods terminal keep (#1363): from buildings, streets and each other, both ways round,
    /// what is spared, and that nothing that stands is asked again. A track lies along x from 0 to 600; racks and tanks stand
    /// on its +z side.
    /// </summary>
    public class FreightZoneTests
    {
        World m_World;
        bool m_Editor;

        EntityManager Em => m_World.EntityManager;

        static float Hard => FreightPlaceRules.Current.DangerousZone.Hard;
        static float Preferred => FreightPlaceRules.Current.DangerousZone.Preferred;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("freight zones");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
            FreightFixtures.ResetRules();
            EconomySession.Reset();
            EconomySession.Prepare(FreightFixtures.Goods, null);
            Build(Bezier3.Line(float3.zero, new float3(600f, 0f, 0f)), Rail());
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.IsScenarioEditor = m_Editor;
            FreightFixtures.ResetRules();
            EconomySession.Reset();
            m_World.Dispose();
        }

        static CrossSection Rail()
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current).Id).Clone();
            section.SpeedLimit = 40f / 3.6f;
            return section;
        }

        static CrossSection Street => RoadPresets.Get(RoadPresets.LocalStreet);

        void Build(Bezier3 curve, CrossSection section) =>
            Assert.That(RoadNetworkEditor.BuildRoad(Em, curve, section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));

        RoadPlan Plan(Bezier3 curve, CrossSection section) => RoadNetworkEditor.Plan(Em, curve, section, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor);

        Entity Track => RoadNetworkEditor.FindSegment(Em, new float3(300f, 0f, 0f), RoadSpec.SnapRadius, out _);

        static Bezier3 Along(float z, float from = 200f, float to = 500f) => Bezier3.Line(new float3(from, 0f, z), new float3(to, 0f, z));

        LoadingPlaceRequest RackAt(float from, TankProduct product = TankProduct.Oil) =>
            new LoadingPlaceRequest { Kind = product == TankProduct.Gas ? LoadingPlaceKind.GasRack : LoadingPlaceKind.TankRack, Host = LoadingHost.Track, Product = product, From = from, To = from + 40f, Side = -1, Width = 10f };

        LoadingPlacePlan CheckRack(float from, TankProduct product = TankProduct.Oil) => FreightQueries.Check(Em, Track, RackAt(from, product));

        Entity Rack(float from = 300f, TankProduct product = TankProduct.Oil)
        {
            LoadingPlacePlan plan = CheckRack(from, product);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            return FreightEditor.AddPlace(Em, Track, plan, 1_000_00, 1_000_00);
        }

        static StorageRequest TankAt(float x, float z, TankProduct product = TankProduct.Oil) => new StorageRequest
        {
            Kind = product == TankProduct.Gas ? FreightStorageKind.GasTank : FreightStorageKind.Tank, Product = product, Step = 1_000,
            Ground = new Rect2(new float2(x, z), new float2(0f, 1f), new float2(7f, 7f)),
        };

        // The rectangle a place or store stands on.
        Rect2 GroundOf(Entity part)
        {
            List<Rect2> ground = FreightQueries.FreightHazards(Em).Where(p => p.Part == part).Select(p => p.Site.Footprint).ToList();
            Assert.That(ground.Count, Is.EqualTo(1), "beside straight track it is one piece");
            return ground[0];
        }

        float Back(Entity rack)
        {
            float4 b = GroundOf(rack).Bounds();
            return b.w;
        }

        static Rect2 House(float x, float z) => new Rect2(new float2(x, z), new float2(0f, -1f), new float2(8f, 8f));

        // A house whose front wall is this far behind the rack.
        Rect2 HouseBehind(Entity rack, float metres) => House(320f, Back(rack) + metres + 8f);

        void PutHouse(Rect2 at)
        {
            Entity e = Em.CreateEntity(typeof(Building));
            Em.SetComponentData(e, new Building { Plot = at, Footprint = at, Floors = 2, GroundFloorHeight = 3f, UpperFloorHeight = 3f, Homes = 1, HousingArea = 80f, BuiltYear = 2000 });
        }

        [Test]
        public void TheListHasEveryPlaceAndStoreAndIsRightAfterAnEdit()
        {
            var sites = new List<HazardSite>();
            FreightQueries.HazardSites(Em, sites);
            Assert.That(sites, Is.Empty);
            Entity rack = Rack();
            FreightQueries.HazardSites(Em, sites);
            Assert.That(sites.Count, Is.EqualTo(1));
            Assert.That(sites[0].Kind, Is.EqualTo(HazardSiteKind.Rack));
            Assert.That(sites[0].Classes, Is.Not.Zero);
            Assert.That(sites[0].Product, Is.EqualTo(TankProduct.Oil));
            Assert.That(sites[0].Terminal, Is.Not.Zero);

            // Asked again without a change it is the same list; a split of the track moves nothing.
            Assert.That(FreightQueries.FreightHazards(Em), Is.SameAs(FreightQueries.FreightHazards(Em)));
            Rect2 before = GroundOf(rack);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(100f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null));
            Assert.That(math.distance(GroundOf(rack).Centre, before.Centre), Is.LessThan(0.2f));

            FreightEditor.Remove(Em, rack);
            sites.Clear();
            FreightQueries.HazardSites(Em, sites);
            Assert.That(sites, Is.Empty);
        }

        [Test]
        public void ABuildingKeepsTheLimitDistance()
        {
            Entity rack = Rack();
            Assert.That(FreightZones.BuildingRefusal(Em, HouseBehind(rack, Hard - 0.5f)), Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(FreightZones.BuildingRefusal(Em, HouseBehind(rack, Hard + 0.1f)), Is.Null);
            Assert.That(FreightZones.BuildingRefusal(Em, GroundOf(rack)), Is.EqualTo(FreightZones.PartThere));
            Assert.That(OverheadStructures.BuildingRefusal(Em, HouseBehind(rack, 2f), 0f, 6f), Is.EqualTo(FreightPlaceRules.TooNearDanger), "services and the rest ask it there");
            Assert.That(FreightZones.PartRefusal(Em, HouseBehind(rack, 2f)), Is.Null, "a bench or a tree may stand there");
        }

        [Test]
        public void ARebuiltHouseMayStandAsNearAsTheOldOne()
        {
            Entity rack = Rack();
            Rect2 old = HouseBehind(rack, 3f);
            Assert.That(FreightZones.BuildingRefusal(Em, old, old), Is.Null);
            Assert.That(FreightZones.BuildingRefusal(Em, HouseBehind(rack, 4f), old), Is.Null);
            Assert.That(FreightZones.BuildingRefusal(Em, HouseBehind(rack, 1f), old), Is.EqualTo(FreightPlaceRules.TooNearDanger), "but no nearer");
        }

        [Test]
        public void FoodTanksHaveNoZone()
        {
            Entity rack = Rack(product: TankProduct.Food);
            Assert.That(FreightZones.BuildingRefusal(Em, HouseBehind(rack, 1f)), Is.Null);
            Assert.That(Plan(Along(Back(rack) + Street.HalfWidth + 1f), Street).PlatformReason, Is.Null.Or.Empty);
        }

        [Test]
        public void AStreetKeepsItAndATrackNeedNot()
        {
            Entity rack = Rack();
            RoadPlan near = Plan(Along(Back(rack) + Street.HalfWidth + Hard - 1f), Street);
            Assert.That(near.Issue, Is.EqualTo(RoadPlan.Problem.Platform));
            Assert.That(near.PlatformReason, Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(Plan(Along(Back(rack) + Street.HalfWidth + Hard + 0.5f), Street).PlatformReason, Is.Null.Or.Empty);
            Assert.That(Plan(Along(Back(rack) + 6f), Rail()).PlatformReason, Is.Null.Or.Empty, "track may");
        }

        [Test]
        public void AStreetOnABridgeOrInATunnelPasses()
        {
            Entity rack = Rack();
            Bezier3 over = Along(Back(rack) + Street.HalfWidth + 2f);
            float high = HazardZones.PassClearance + 0.5f;
            Assert.That(FreightZones.RoadRefusal(Em, over, high, high, true, Street.HalfWidth), Is.Null);
            Assert.That(FreightZones.RoadRefusal(Em, over, -high, -high, true, Street.HalfWidth), Is.Null);
            Assert.That(FreightZones.RoadRefusal(Em, over, 2f, 2f, true, Street.HalfWidth), Is.EqualTo(FreightPlaceRules.TooNearDanger), "too low");
            Assert.That(FreightZones.RoadRefusal(Em, over, high, high, false, Street.HalfWidth), Is.EqualTo(FreightPlaceRules.TooNearDanger), "on a hill it is no bridge");
        }

        [Test]
        public void AStreetIsNotWidenedIntoTheZoneButMayStayAndNarrow()
        {
            // The street is there first, nearer than the wide one may be.
            CrossSection avenue = RoadPresets.Get(RoadPresets.Avenue);
            Assert.That(avenue.HalfWidth, Is.GreaterThan(Street.HalfWidth + 1f));
            Entity rack = Rack();
            float z = Back(rack) + Street.HalfWidth + Hard + 0.5f;
            Build(Along(z), Street);
            Entity street = RoadNetworkEditor.FindSegment(Em, new float3(320f, 0f, z), RoadSpec.SnapRadius, out _);
            Assert.That(FreightGuard.SectionRefusal(Em, street, avenue), Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, street, avenue, TerraformContext.ScenarioEditor, out _), Is.False);
            Assert.That(FreightGuard.SectionRefusal(Em, street, Street), Is.Null);
        }

        [Test]
        public void ARoundaboutKeepsItToo()
        {
            Entity rack = Rack();
            float3 near = new float3(320f, 0f, Back(rack) + 23f), far = new float3(320f, 0f, Back(rack) + 120f);
            RoundaboutPlan plan = RoadNetworkEditor.PlanRoundabout(Em, near, RoundaboutSize.SingleLane);
            Assert.That(plan.Issue, Is.EqualTo(RoundaboutPlan.Problem.Platform));
            Assert.That(plan.PlatformRefusal, Is.EqualTo(FreightPlaceRules.TooNearDanger).Or.EqualTo(FreightGuard.CrossesPlace));
            Assert.That(RoadNetworkEditor.PlanRoundabout(Em, far, RoundaboutSize.SingleLane).PlatformRefusal, Is.Null.Or.Empty);
        }

        [Test]
        public void DrawnByAHouseARackIsWarnedAboutThenRefused()
        {
            Assert.That(CheckRack(300f).Warns, Is.False);
            Entity trial = Rack();
            float back = Back(trial);
            FreightEditor.Remove(Em, trial);
            PutHouse(House(330f, back + (Hard + Preferred) * 0.5f + 8f));
            LoadingPlacePlan plan = CheckRack(300f);
            Assert.That(plan.Allowed && plan.Warns, Is.True);
            Assert.That(plan.Reason, Is.EqualTo(FreightPlaceRules.NearOthers), "the rack is the danger, not the house");
            PutHouse(House(330f, back + Hard - 1f + 8f));
            plan = CheckRack(300f);
            Assert.That(plan.Allowed, Is.False);
            Assert.That(plan.Reason, Is.EqualTo(FreightPlaceRules.TooNearOthers));
            Assert.That(CheckRack(300f, TankProduct.Food).Allowed, Is.True, "milk may be loaded there");
            Assert.That(CheckRack(420f).Allowed, Is.True, "and oil further on");
        }

        [Test]
        public void DrawnByAStreetATankIsRefused()
        {
            Build(Along(80f), Street);
            float edge = 80f - Street.HalfWidth;
            Assert.That(FreightQueries.CheckStorage(Em, TankAt(300f, edge - Hard + 1f - 7f)).Reason, Is.EqualTo(FreightPlaceRules.TooNearOthers));
            FreightPartPlan warned = FreightQueries.CheckStorage(Em, TankAt(300f, edge - Hard - 1f - 7f));
            Assert.That(warned.Allowed, Is.True, warned.Reason);
            Assert.That(warned.Reason, Is.EqualTo(FreightPlaceRules.NearOthers));
        }

        [Test]
        public void ARackAndItsTankAreSparedButNotTwoRacksOrAnotherProduct()
        {
            Entity rack = Rack();
            float z = Back(rack) + 2f + 7f;
            FreightPartPlan own = FreightQueries.CheckStorage(Em, TankAt(320f, z));
            Assert.That(own.Allowed, Is.True, own.Reason);
            Assert.That(FreightQueries.CheckStorage(Em, TankAt(320f, z, TankProduct.Chemicals)).Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(CheckRack(341f).Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger), "two racks of oil");
            Assert.That(CheckRack(420f).Allowed, Is.True);
        }

        [Test]
        public void ARackMayBeResizedWhereItStoodTooNearAlready()
        {
            Entity rack = Rack();
            PutHouse(HouseBehind(rack, 2f));   // as an old city or a converted yard has it
            LoadingPlace p = Em.GetComponentData<LoadingPlace>(rack);
            LoadingPlacePlan longer = FreightQueries.CheckResize(Em, rack, p.From - 20f, p.To, p.Width);
            Assert.That(longer.Allowed, Is.True, longer.Reason);
            PutHouse(House(275f, Back(rack) + 2f + 8f));
            Assert.That(FreightQueries.CheckResize(Em, rack, p.From - 20f, p.To, p.Width).Reason, Is.EqualTo(FreightPlaceRules.TooNearOthers), "a house it was not near");
        }

        [Test]
        public void ConvertedPartsHaveAZoneButAreNotAskedThemselves()
        {
            Entity rack = Rack();
            LoadingPlace p = Em.GetComponentData<LoadingPlace>(rack);
            p.Flags |= PlaceFlags.Exempt | PlaceFlags.Legacy;
            FreightEditor.Restore(Em, rack, p);
            Assert.That(FreightZones.BuildingRefusal(Em, HouseBehind(rack, 2f)), Is.EqualTo(FreightPlaceRules.TooNearDanger));
            PutHouse(HouseBehind(rack, 2f));
            Assert.That(FreightQueries.RestoreRefusal(Em, rack, p), Is.Null, "it goes back where it stood");
        }

        void Convert(Entity rack)
        {
            LoadingPlace p = Em.GetComponentData<LoadingPlace>(rack);
            p.Flags |= PlaceFlags.Exempt | PlaceFlags.Legacy;
            FreightEditor.Restore(Em, rack, p);
        }

        // A hall and a bench, 8 and 2 m square, and a church as large as the hall that is a real landmark.
        static ModPackage Hall(out AssetCatalog catalog)
        {
            ModPackage package = ModPackage.FromMemory("id = \"test.town\"\nname = \"Test town\"\nversion = \"1.0.0\"\n", new Dictionary<string, string>
            {
                ["assets/hall/asset.toml"] = "id = \"hall\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 8\ndepth_m = 8\nheight_m = 6\n",
                ["assets/hall/model.glb"] = "glb",
                ["assets/church/asset.toml"] = "id = \"church\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 8\ndepth_m = 8\nheight_m = 6\n\n[landmark]\nunique = true\nreal_name = \"Church\"\n",
                ["assets/church/model.glb"] = "glb",
                ["assets/bench/asset.toml"] = "id = \"bench\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 2\ndepth_m = 2\nheight_m = 1\n",
                ["assets/bench/model.glb"] = "glb",
            });
            var errors = new List<string>();
            catalog = AssetCatalog.Build(new[] { package }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return package;
        }

        [Test]
        public void TheUndoOfABulldozedBuildingPutsItBackByAConvertedYard()
        {
            using ModPackage package = Hall(out AssetCatalog catalog);
            AssetCatalog.Use(catalog);
            try
            {
                Entity rack = Rack();
                var at = new float2(320f, Back(rack) + 2f + 4f);
                RestoreAreaPropsCommand Undo()
                {
                    var undo = new RestoreAreaPropsCommand(1, new[] { "test.town/hall" }, new[] { at }, new[] { 0f });
                    undo.Apply(Em, 1);
                    Assert.That(FreightZones.PuttingBack, Is.False);
                    return undo;
                }

                Assert.That(Undo().Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger), "the rack was drawn since");
                Convert(rack);
                var place = new PlaceAssetsCommand("test.town/hall", at, 0f);
                place.Apply(Em, 1);
                Assert.That(place.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger), "a new one keeps the distance");
                RestoreAreaPropsCommand back = Undo();
                Assert.That(back.Undone, Is.EqualTo(1), back.Reason);
            }
            finally
            {
                AssetCatalog.Use(null);
            }
        }

        [Test]
        public void ALandmarkProposedAtItsRealPlaceKeepsTheDistanceToo()
        {
            const double lat = 40.0, lon = -8.0;
            Entity rack = Rack();
            // Its real place is 2 m behind the rack.
            double north = lat + (Back(rack) + 2.0 + 5.0) / AssetLocation.MetresPerDegree;
            double east = lon + 320.0 / (AssetLocation.MetresPerDegree * System.Math.Cos(lat * System.Math.PI / 180.0));
            string place = System.FormattableString.Invariant($"latitude = {north}\nlongitude = {east}\n");
            using ModPackage package = ModPackage.FromMemory("id = \"test.towers\"\nname = \"Towers\"\nversion = \"1.0.0\"\n", new Dictionary<string, string>
            {
                ["assets/tower/asset.toml"] = "id = \"tower\"\nname = \"Tower\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 10.0\ndepth_m = 10.0\nheight_m = 60.0\n\n" +
                    "[landmark]\nunique = true\nreal_name = \"Tower\"\n\n[location]\n" + place,
                ["assets/tower/model.glb"] = "glb",
            });
            var errors = new List<string>();
            AssetCatalog catalog = AssetCatalog.Build(new[] { package }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Core.Blueprints.Blueprint blueprint = Core.Blueprints.Blueprint.Parse(System.FormattableString.Invariant($@"{{
  ""format"": 3, ""requires"": [""landmark"", ""units""], ""name"": ""Tower"",
  ""landmark"": {{""real_name"": ""Tower"", ""unique"": true, ""location"": {{""latitude"": {north}, ""longitude"": {east}}}, ""build_price_eur"": 1000}},
  ""units"": [{{""id"": ""tower"", ""asset"": ""test.towers/tower"", ""x"": 0, ""z"": 0, ""yaw"": 0}}]
}}"), errors, fromPackage: true);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            var blueprints = new Core.Blueprints.BlueprintCatalog();
            blueprints.Put(Core.Blueprints.BlueprintCatalog.Entry("test.towers", "blueprints/tower.json", blueprint, null));
            MapDefinition map = MapDefinition.Create(4096f, 4096f, 8f);
            map.CentreLatitude = lat;
            map.CentreLongitude = lon;
            try
            {
                AssetCatalog.Use(catalog);
                Core.Blueprints.BlueprintCatalog.Current = blueprints;
                MapSession.Open(new TerrainMap(map, new FlatHeightSource(0f)), "Real");
                var near = new PlaceBlueprintCommand("test.towers/blueprints/tower", true);
                near.Apply(Em, 1);
                Assert.That(near.Placed, Is.Zero);
                Assert.That(near.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger));

                FreightEditor.Remove(Em, rack);
                var free = new PlaceBlueprintCommand("test.towers/blueprints/tower", true);
                free.Apply(Em, 2);
                Assert.That(free.Placed, Is.EqualTo(1), free.Reason);
            }
            finally
            {
                Core.Blueprints.BlueprintCatalog.Current = null;
                AssetCatalog.Use(null);
                MapSession.Close();
            }
        }

        [Test]
        public void ALandmarkPutDownByHandKeepsTheDistanceToo()
        {
            using ModPackage package = Hall(out AssetCatalog catalog);
            AssetCatalog.Use(catalog);
            try
            {
                CatalogAsset church = catalog.Find("test.town/church");
                Entity rack = Rack();
                float2 near = new float2(320f, Back(rack) + 2f + 4f), far = new float2(320f, Back(rack) + 60f);
                string[] shown = PropSiting.Previewed(Em, church, new[] { near }, new[] { 0f });
                Assert.That(PropSiting.First(shown), Is.EqualTo(FreightPlaceRules.TooNearDanger));
                var place = new PlaceAssetsCommand("test.town/church", near, 0f);
                place.Apply(Em, 1);
                Assert.That(place.Placed, Is.Zero);
                Assert.That(place.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger));

                Assert.That(PropSiting.Previewed(Em, church, new[] { far }, new[] { 0f }), Is.Null);
                place = new PlaceAssetsCommand("test.town/church", far, 0f);
                place.Apply(Em, 1);
                Assert.That(place.Placed, Is.EqualTo(1), place.Reason);
                var move = new MovePlacedAssetCommand(place.FirstId, near, 0f);
                move.Apply(Em, 1);
                Assert.That(move.Moved, Is.False);
                Assert.That(move.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger));
            }
            finally
            {
                AssetCatalog.Use(null);
            }
        }

        [Test]
        public void WhoMovesTheGroundSeesTheTerminalsParts()
        {
            Entity rack = Rack();
            var tank = new PlaceFreightStorageCommand(new float2(320f, Back(rack) + 9f), new float2(14f, 14f), 0f, FreightStorageKind.Tank, 1_000, TankProduct.Oil, PlaceFlags.None);
            tank.Apply(Em, 1);
            Assert.That(tank.Reason, Is.Null);
            var all = new float4(0f, -100f, 600f, 200f);
            foreach (float2 at in new[] { GroundOf(rack).Centre, new float2(320f, Back(rack) + 9f) })
            {
                Assert.That(PropSiting.Obstacles(Em, all, terminals: true).Blocking(at.x, at.y, 0f, 0.1f, 0.1f), Is.EqualTo(PropBlock.Facility));
                Assert.That(PropSiting.Obstacles(Em, all).Blocking(at.x, at.y, 0f, 0.1f, 0.1f), Is.EqualTo(PropBlock.None), "what is put down has reasons of its own for them");
            }
        }

        [Test]
        public void TheUndoPutsAPortsTankFarmBackByAConvertedYard()
        {
            var farm = new AssetDefinition { WidthMetres = 20, DepthMetres = 20, Port = new PortSpec { Kind = PortKind.TankFarm, Handles = PortCargo.Liquid } };
            Entity rack = Rack();
            var at = new float2(320f, Back(rack) + 3f + 10f);
            string Again()
            {
                FreightZones.PuttingBack = true;
                try
                {
                    return FreightZones.PortRefusal(Em, farm, at, 0f);
                }
                finally
                {
                    FreightZones.PuttingBack = false;
                }
            }

            Assert.That(Again(), Is.EqualTo(FreightPlaceRules.TooNearDanger), "the rack was drawn since");
            Convert(rack);
            Assert.That(Again(), Is.Null);
            Assert.That(FreightZones.PortRefusal(Em, farm, at, 0f), Is.EqualTo(FreightPlaceRules.TooNearDanger), "a new one keeps the distance");
        }

        [Test]
        public void ThePropToolShowsWhatThePlacingRefuses()
        {
            using ModPackage package = Hall(out AssetCatalog catalog);
            AssetCatalog.Use(catalog);
            try
            {
                AssetDefinition hall = catalog.Find("test.town/hall").Definition, bench = catalog.Find("test.town/bench").Definition;
                Entity rack = Rack();
                float2 near = new float2(320f, Back(rack) + 2f + 4f), far = new float2(320f, Back(rack) + 60f);
                var points = new[] { near, far };
                var yaws = new[] { 0f, 0f };
                string[] shown = PropSiting.Previewed(Em, hall, points, yaws);
                Assert.That(shown, Is.Not.Null);
                Assert.That(shown[0], Is.EqualTo(FreightPlaceRules.TooNearDanger));
                Assert.That(shown[1], Is.Null);
                Assert.That(PropSiting.First(PropSiting.Previewed(Em, bench, points, yaws)), Is.Null, "a bench may stand there");
                Assert.That(PropSiting.First(PropSiting.Previewed(Em, bench, new[] { GroundOf(rack).Centre }, new[] { 0f })), Is.EqualTo(FreightZones.PartThere));
            }
            finally
            {
                AssetCatalog.Use(null);
            }
        }

        [Test]
        public void AParcelPlaceOnAPlatformKeepsOffDangerousGoodsToo()
        {
            Assert.That(StationEditor.CreatePlatform(Em, Track, 300f, 450f, -1, 6f, PlatformKind.Heavy, default), Is.Not.EqualTo(Entity.Null));
            var request = new LoadingPlaceRequest { Kind = LoadingPlaceKind.ParcelPlatform, Host = LoadingHost.Platform, From = 330f, To = 410f, Side = -1, Width = 6f };
            LoadingPlacePlan free = FreightQueries.CheckPlatform(Em, Track, request);
            Assert.That(free.Allowed, Is.True, free.Reason);
            // A tank this near the platform is refused by now (#1728): one of an older city, put down before the platform was.
            StationEditor.RemovePlatform(Em, StationQueries.Platforms(Em).Single());
            float back = LoadingPlaceChecks.StretchOf(StationQueries.Track(Em, Track), 0.6f, 0.65f, -1, 6f).Bounds().w;
            var tank = new PlaceFreightStorageCommand(new float2(370f, back + Hard - 2f + 7f), new float2(14f, 14f), 0f, FreightStorageKind.Tank, 1_000, TankProduct.Oil, PlaceFlags.None);
            tank.Apply(Em, 1);
            Assert.That(tank.Reason, Is.Null);
            StationEditor.CreatePlatform(Em, Track, 300f, 450f, -1, 6f, PlatformKind.Heavy, default);
            LoadingPlacePlan near = FreightQueries.CheckPlatform(Em, Track, request);
            Assert.That(near.Allowed, Is.False);
            Assert.That(near.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger));
        }

        // Where the back of a platform 6 m wide on the +z side is.
        float PlatformBack() => StationQueries.Check(Em, Track, 300f, 450f, -1, 6f).BackPoints[0].z;

        void Tank(float x, float z)
        {
            var tank = new PlaceFreightStorageCommand(new float2(x, z), new float2(14f, 14f), 0f, FreightStorageKind.Tank, 1_000, TankProduct.Oil, PlaceFlags.None);
            tank.Apply(Em, 1);
            Assert.That(tank.Reason, Is.Null);
        }

        [Test]
        public void APassengerPlatformKeepsItsDistanceToATank()
        {
            float back = PlatformBack();
            Tank(330f, back + Hard - 1f + 7f);
            var near = new DrawPlatformCommand(new float3(370f, 0f, 0f), 300f, 450f, -1, 6f);
            PlatformPlan plan = StationQueries.Check(Em, Track, 300f, 450f, -1, 6f);
            PlatformOffers.Judge(plan, PlatformSites.Offer(Em, Track, plan));
            Assert.That(plan.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger), "the tool");
            near.Apply(Em, 1);
            Assert.That(near.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger), "and the command");
            Assert.That(StationQueries.Platforms(Em), Is.Empty);
            var far = new DrawPlatformCommand(new float3(420f, 0f, 0f), 360f, 480f, -1, 6f);
            far.Apply(Em, 1);
            Assert.That(far.Reason, Is.Null, "further along the track");
        }

        [Test]
        public void APassengerPlatformIsWarnedAboutUnderThePreferredDistance()
        {
            Tank(330f, PlatformBack() + (Hard + Preferred) * 0.5f + 7f);
            PlatformPlan plan = StationQueries.Check(Em, Track, 300f, 450f, -1, 6f);
            PlatformOffer offer = PlatformSites.Offer(Em, Track, plan);
            Assert.That(offer.Danger.IsWarning, Is.True);
            Assert.That(offer.Danger.Reason, Is.EqualTo(FreightPlaceRules.NearDanger));
            PlatformOffers.Judge(plan, offer);
            Assert.That(plan.Allowed, Is.True);
        }

        [Test]
        public void ATankOrARackKeepsItsDistanceToAPassengerPlatform()
        {
            float back = PlatformBack();
            Assert.That(StationEditor.CreatePlatform(Em, Track, 300f, 450f, -1, 6f, PlatformKind.Heavy, default), Is.Not.EqualTo(Entity.Null));
            Assert.That(FreightQueries.CheckStorage(Em, TankAt(330f, back + Hard - 1f + 7f)).Reason, Is.EqualTo(FreightPlaceRules.TooNearPlatform));
            FreightPartPlan warned = FreightQueries.CheckStorage(Em, TankAt(330f, back + Hard + 1f + 7f));
            Assert.That(warned.Allowed, Is.True, warned.Reason);
            Assert.That(warned.Reason, Is.EqualTo(FreightPlaceRules.NearPlatform));
            Assert.That(FreightQueries.CheckStorage(Em, TankAt(330f, back + Preferred + 1f + 7f)).Reason, Is.Not.EqualTo(FreightPlaceRules.NearPlatform));
            Assert.That(CheckRack(255f).Reason, Is.EqualTo(FreightPlaceRules.TooNearPlatform), "a rack that ends 5 m from it");
            Assert.That(CheckRack(255f, TankProduct.Food).Allowed, Is.True);
        }

        [Test]
        public void AStandingPlatformMayBeReshapedButNoNearer()
        {
            Tank(480f, PlatformBack() + 3f + 7f);   // its near edge at x 473
            Entity platform = StationEditor.CreatePlatform(Em, Track, 300f, 470f, -1, 6f, PlatformKind.Heavy, default);   // as an older city has it
            Judgement Danger(float from, float to)
            {
                PlatformPlan plan = StationQueries.Check(Em, Track, from, to, -1, 6f);
                return PlatformSites.Offer(Em, Track, plan, platform).Danger;
            }

            Assert.That(Danger(300f, 470f).IsOk, Is.True, "as it stands");
            Assert.That(Danger(200f, 470f).IsOk, Is.True, "longer the other way");
            Assert.That(Danger(300f, 460f).IsRefused, Is.False, "shorter");
            Assert.That(Danger(300f, 480f).IsRefused, Is.True, "nearer");
        }

        [Test]
        public void WhatStoodByAPlatformComesBack()
        {
            Entity rack = Rack(255f);
            StationEditor.CreatePlatform(Em, Track, 300f, 450f, -1, 6f, PlatformKind.Heavy, default);   // 5 m from it, as in an older city
            LoadingPlace p = Em.GetComponentData<LoadingPlace>(rack);
            Assert.That(FreightQueries.RestoreRefusal(Em, rack, p), Is.Null, "a resize undone");
            LoadingPlacePlan longer = FreightQueries.CheckResize(Em, rack, p.From - 20f, p.To, p.Width);
            Assert.That(longer.Allowed, Is.True, longer.Reason);
        }

        [Test]
        public void TheCardOfAParcelPlaceSaysADangerousTankIsNear()
        {
            Assert.That(StationEditor.CreatePlatform(Em, Track, 300f, 450f, -1, 6f, PlatformKind.Heavy, default), Is.Not.EqualTo(Entity.Null));
            var draw = new DrawLoadingPlaceCommand(new float3(370f, 0f, 0f), 330f, 410f, -1, 6f, LoadingPlaceKind.ParcelPlatform, PlaceFlags.None, TankProduct.None);
            draw.Apply(Em, 1);
            Assert.That(draw.Reason, Is.Null);
            Entity parcels = FreightQueries.All<LoadingPlace>(Em).Single();
            string before = FreightQueries.WarningOf(Em, parcels);
            Assert.That(before, Is.Not.EqualTo(FreightPlaceRules.NearDanger));
            float back = LoadingPlaceChecks.StretchOf(StationQueries.Track(Em, Track), 0.6f, 0.65f, -1, 6f).Bounds().w;
            var tank = new PlaceFreightStorageCommand(new float2(370f, back + (Hard + Preferred) * 0.5f + 7f), new float2(14f, 14f), 0f, FreightStorageKind.Tank, 1_000, TankProduct.Oil, PlaceFlags.None);
            tank.Apply(Em, 1);
            Assert.That(tank.Reason, Is.Null);
            Assert.That(FreightQueries.WarningOf(Em, parcels), Is.EqualTo(before ?? FreightPlaceRules.NearDanger));
        }

        [Test]
        public void AStairHeadAndAStreetLiftCountAsBuildingsForARack()
        {
            Entity trial = Rack();
            float back = Back(trial);
            FreightEditor.Remove(Em, trial);
            Entity station = Em.CreateEntity();
            Em.AddBuffer<StationEntrance>(station).Add(new StationEntrance { Position = new float3(320f, 0f, back + 5f) });
            Assert.That(CheckRack(300f).Reason, Is.EqualTo(FreightPlaceRules.TooNearOthers), "a stair head");
            Em.DestroyEntity(station);
            Assert.That(CheckRack(300f).Warns, Is.False);

            Entity lift = Em.CreateEntity(typeof(StreetLift));
            Em.SetComponentData(lift, new StreetLift { Type = StreetLifts.Types[0].Id, Bottom = new float3(320f, 0f, back + 5f), Top = new float3(320f, 8f, back + 15f) });
            Assert.That(CheckRack(300f).Reason, Is.EqualTo(FreightPlaceRules.TooNearOthers), "a lift");
        }

        [Test]
        public void TheAreaBulldozersUndoAsksWhatWasBuiltSince()
        {
            Rack();
            RestoreAreaFreightCommand Clear()
            {
                List<AreaBulldoze.Item> chosen = AreaBulldoze.Find(Em, AreaSelection.Drag(250f, -40f, 400f, 100f)).Select(DemolitionFilter.Transport, out _);
                UndoEntry<ISimCommand> entry = AreaClearUndo.EntriesFor(chosen, 1, 5.0).Find(e => e.Kind == UndoKind.AreaClearFreight);
                foreach (AreaBulldoze.Item item in chosen)
                {
                    item.Command.Apply(Em, 1);
                    UndoLedger.Note(Em, item.Command, 0);
                }

                var restore = (RestoreAreaFreightCommand)entry.Inverse;
                restore.Issuer = 0;
                return restore;
            }

            Rect2 house = HouseBehind(FreightQueries.All<LoadingPlace>(Em)[0], 3f);
            RestoreAreaFreightCommand undo = Clear();
            Assert.That(FreightQueries.Any(Em), Is.False);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);

            undo = Clear();
            PutHouse(house);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.Zero);
            Assert.That(undo.Reason, Is.EqualTo(FreightPlaceRules.TooNearOthers));
        }

        [Test]
        public void AFlaggedRampHasAZoneAndAnUnflaggedOneNone()
        {
            LoadingPlaceRequest Ramp(PlaceFlags flags) =>
                new LoadingPlaceRequest { Kind = LoadingPlaceKind.RollingRoadRamp, Host = LoadingHost.Track, From = 570f, To = 600f, Side = 1, Width = FreightPlaceRules.Current.Of(LoadingPlaceKind.RollingRoadRamp).Width.Preferred, Flags = flags };
            LoadingPlacePlan plain = FreightQueries.Check(Em, Track, Ramp(PlaceFlags.None)), flagged = FreightQueries.Check(Em, Track, Ramp(PlaceFlags.DangerousGoods));
            Assert.That(plain.Allowed && flagged.Allowed, Is.True, plain.Reason + flagged.Reason);
            Assert.That(plain.Request.Classes, Is.Zero);
            Assert.That(flagged.Request.Classes, Is.Not.Zero);
            Assert.That(flagged.Request.Classes & UnClassSet.Class1, Is.Zero, "explosives never ride");
        }

        // ---- the mark on parts that stand (#1695) -----------------------------------------------

        // A rolling road's ramp at the end of the track and a lorry park well behind it, both without the mark.
        Entity RampAndPark(out Entity ramp, out Entity park)
        {
            LoadingPlacePlan plan = FreightQueries.Check(Em, Track, new LoadingPlaceRequest
            {
                Kind = LoadingPlaceKind.RollingRoadRamp, Host = LoadingHost.Track, From = 570f, To = 600f, Side = 1, Width = FreightPlaceRules.Current.Of(LoadingPlaceKind.RollingRoadRamp).Width.Preferred,
            });
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            ramp = FreightEditor.AddPlace(Em, Track, plan, 1_000_00, 1_000_00);
            Entity terminal = FreightQueries.TerminalOf(Em, ramp);
            park = FreightEditor.AddStorage(Em, new FreightStorage { Terminal = terminal, Kind = FreightStorageKind.LorryPark, Centre = new float2(560f, -90f), Size = new float2(60f, 40f), Yaw = 180f });
            return terminal;
        }

        bool Marked(Entity part) => (FreightQueries.MarksOn(Em, part) & PlaceFlags.DangerousGoods) != 0;

        SetDangerousGoodsCommand SetMarks(Entity terminal, bool takes)
        {
            var command = new SetDangerousGoodsCommand(Em.GetComponentData<FreightTerminal>(terminal).Number, takes);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        UndoBuildCommand UndoMarks(SetDangerousGoodsCommand command)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock));
            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(command, q.GetSingleton<Core.SimClock>().CalendarMs, 1, 0.0);
            Assert.That(entry?.Kind, Is.EqualTo(UndoKind.DangerousGoodsMark));
            Assert.That(entry.CostCents, Is.Zero, "the mark is free");
            var undo = (UndoBuildCommand)entry.Inverse;
            undo.Apply(Em, 1);
            return undo;
        }

        [Test]
        public void ATerminalIsSetToTakeDangerousGoodsAndBack()
        {
            Entity terminal = RampAndPark(out Entity ramp, out Entity park);
            Assert.That(FreightQueries.TryModel(Em, terminal, out TerminalModel before) && !before.RollingRoadTakesDangerous, Is.True);
            DangerousMarks marks = FreightQueries.MarksOf(Em, terminal);
            Assert.That((marks.Able, marks.Marked, marks.Free, marks.Reason), Is.EqualTo((2, 0, 2, (string)null)));

            SetDangerousGoodsCommand on = SetMarks(terminal, true);
            Assert.That(on.Reason, Is.Null);
            Assert.That(on.UndoPoints.Length, Is.EqualTo(2));
            Assert.That(Marked(ramp) && Marked(park), Is.True);
            Assert.That(FreightQueries.TryModel(Em, terminal, out TerminalModel after) && after.RollingRoadTakesDangerous, Is.True, "its trains know");
            Assert.That(FreightZones.BuildingRefusal(Em, House(GroundOf(park).Centre.x, GroundOf(park).Bounds().y - 1f - 8f)), Is.EqualTo(FreightPlaceRules.TooNearDanger), "and it has a zone now");

            Assert.That(UndoMarks(on).Undone, Is.EqualTo(2));
            Assert.That(Marked(ramp) || Marked(park), Is.False);

            SetMarks(terminal, true);
            SetDangerousGoodsCommand off = SetMarks(terminal, false);
            Assert.That(off.UndoPoints.Length, Is.EqualTo(2));
            Assert.That(Marked(ramp) || Marked(park), Is.False);
            Assert.That(SetMarks(terminal, false).UndoPoints, Is.Empty, "nothing left to change");
        }

        [Test]
        public void APartTooNearAHouseStaysWithoutTheMark()
        {
            Entity terminal = RampAndPark(out Entity ramp, out Entity park);
            float4 b = GroundOf(park).Bounds();
            PutHouse(House(GroundOf(park).Centre.x, b.y - Hard + 1f - 8f));
            DangerousMarks marks = FreightQueries.MarksOf(Em, terminal);
            Assert.That((marks.Able, marks.Marked, marks.Free, marks.Reason), Is.EqualTo((2, 0, 1, FreightPlaceRules.TooNearOthers)),
                "able, marked, free, why not: the ramp may have it, the park not, though it stood by the house without it");
            SetDangerousGoodsCommand on = SetMarks(terminal, true);
            Assert.That(on.Reason, Is.Null, "the ramp has it");
            Assert.That((Marked(ramp), Marked(park)), Is.EqualTo((true, false)), "ramp and park");

            SetDangerousGoodsCommand again = SetMarks(terminal, true);
            Assert.That(again.Reason, Is.EqualTo(FreightPlaceRules.TooNearOthers), "why nothing changed");
            Assert.That(again.UndoPoints, Is.Empty);
        }

        [Test]
        public void APartBesideAStreetOrAPlatformStaysWithoutTheMark([Values] bool platform)
        {
            RampAndPark(out _, out Entity park);
            float4 b = GroundOf(park).Bounds();
            Assert.That(FreightQueries.MarkRefusal(Em, park), Is.Null, "nothing near yet");
            if (platform)
            {
                // On the park's side of a second track: its back is a metre or two inside the limit.
                float z = b.y - Hard - 6f;
                Build(Along(z, 100f, 800f), Rail());
                var draw = new DrawPlatformCommand(new float3(560f, 0f, z), 400f, 520f, -1, 6f);
                draw.Apply(Em, 0);
                Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            }
            else
            {
                Build(Along(b.y - Hard + 1f - Street.HalfWidth, 300f, 800f), Street);
            }

            Assert.That(FreightQueries.MarkRefusal(Em, park), Is.EqualTo(platform ? FreightPlaceRules.TooNearPlatform : FreightPlaceRules.TooNearOthers));
        }

        [Test]
        public void AMarkedPartThatStandsByAHouseIsNotAskedAboutItAgain()
        {
            RampAndPark(out _, out Entity park);
            FreightEditor.PutDangerousGoods(Em, park, true);
            PutHouse(House(GroundOf(park).Centre.x, GroundOf(park).Bounds().y - Hard + 1f - 8f));   // as an older city has it
            Assert.That(FreightQueries.MarkBackRefusal(Em, park), Is.Null, "it holds such goods there already");
            FreightEditor.PutDangerousGoods(Em, park, false);
            Assert.That(FreightQueries.MarkBackRefusal(Em, park), Is.EqualTo(FreightPlaceRules.TooNearOthers), "but it may not start again");
        }

        [Test]
        public void TheUndoAsksWhatWasBuiltNearSince()
        {
            Entity terminal = RampAndPark(out Entity ramp, out Entity park);
            SetMarks(terminal, true);
            // Another day, for the undo names a change by its time.
            using (EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock)))
                Em.SetComponentData(q.GetSingletonEntity(), Core.SimClock.Create(1, GameCalendar.DefaultStartMs + 86_400_000));
            SetDangerousGoodsCommand off = SetMarks(terminal, false);
            PutHouse(House(GroundOf(park).Centre.x, GroundOf(park).Bounds().y - Hard + 1f - 8f));
            UndoBuildCommand undo = UndoMarks(off);
            Assert.That((undo.Undone, undo.Reason), Is.EqualTo((1, FreightPlaceRules.TooNearOthers)), "parts put back, why not the other: the ramp's mark is back, the park has a house by it now");
            Assert.That((Marked(ramp), Marked(park)), Is.EqualTo((true, false)), "ramp and park");
        }

        [Test]
        public void ATerminalOfTankRacksHasNothingToMark()
        {
            Entity terminal = FreightQueries.TerminalOf(Em, Rack());
            Assert.That(FreightQueries.MarksOf(Em, terminal).Able, Is.Zero);
            Assert.That(SetMarks(terminal, true).Reason, Is.EqualTo(FreightQueries.NothingToMark));
            Assert.That(SetMarks(terminal, false).UndoPoints, Is.Empty);
        }

        [Test]
        public void AResizeUndoneKeepsTheMarkPutOnSince()
        {
            RampAndPark(out Entity ramp, out _);
            LoadingPlace before = Em.GetComponentData<LoadingPlace>(ramp);
            FreightEditor.PutDangerousGoods(Em, ramp, true);
            FreightEditor.RestoreSize(Em, ramp, before);
            Assert.That(Marked(ramp), Is.True);
        }

        [Test]
        public void ANewAirportFuelFarmKeepsAwayAndAnOldOneIsASite()
        {
            Entity rack = Rack();
            var farm = new AirportPart { Id = 1, Kind = AirportPartKind.FuelFarm, SizeX = 20f, SizeZ = 20f, Value = 500 };
            farm.Points.Add((320f, Back(rack) + 3f + 10f));
            HazardSite site = FreightQueries.FuelSite(farm);
            Assert.That(site.Terminal, Is.Zero);
            Assert.That(site.Classes, Is.EqualTo(HazardSources.JetFuel));
            Assert.That(HazardZones.Site(site, FreightQueries.FreightHazards(Em).ConvertAll(p => p.Site)).IsRefused, Is.True);
        }

        /// <summary>An airport whose runway runs along x at some z, with a lorry yard elsewhere.</summary>
        static Airport AirportAt(float runwayZ, float2 yard)
        {
            var plan = new AirportPlan { Ground = AirportGround.Counted };
            plan.Add(new AirportPart { Kind = AirportPartKind.Runway, WidthM = 45f, Letter = CodeLetter.E, Points = { (-1500f, runwayZ), (1500f, runwayZ) } });
            plan.Add(new AirportPart { Kind = AirportPartKind.LorryYard, Count = 12, Points = { (yard.x, yard.y) } });
            return new Airport { Number = 1, TypeId = "airport.regional", Runway = new AirportRunway(0f, runwayZ, 90f, 3_000, 45f, 20f, 20f), Side = 1, Plan = plan };
        }

        // ---- airport fuel (#1728) ---------------------------------------------------------------

        /// <summary>That airport with a fuel farm, away from its runway and from the track.</summary>
        static Airport AirportWithFuel(out Rect2 farm, AirportPartKind kind = AirportPartKind.FuelFarm)
        {
            Airport a = AirportAt(-4_000f, new float2(0f, -3_000f));
            AirportPart p = a.Plan.Add(new AirportPart { Kind = kind, Value = 500, Points = { (300f, 600f) } });
            farm = AirportEditor.FootprintOf(p);
            return a;
        }

        AirportBook Airports()
        {
            m_World.CreateSystemManaged<AirportSystem>();
            return AirportEditor.Book(Em);
        }

        static Rect2 HouseNorthOf(Rect2 of, float metres) => House(of.Centre.x, of.Bounds().w + metres + 8f);

        [TestCase(AirportPartKind.FuelFarm)]
        [TestCase(AirportPartKind.FuelRack)]
        public void NewAirportFuelKeepsItsDistanceToHousesAndStreets(AirportPartKind kind)
        {
            Airport a = AirportWithFuel(out Rect2 farm, kind);
            Assert.That(FreightZones.AirportRefusal(Em, a.WholeLayout, null), Is.Null, "on empty ground");
            PutHouse(HouseNorthOf(farm, Hard + 0.5f));
            Build(Along(farm.Bounds().y - Hard - 0.5f - Street.HalfWidth, 100f, 500f), Street);
            Assert.That(FreightZones.AirportRefusal(Em, a.WholeLayout, null), Is.Null, "just outside the limit");
            PutHouse(HouseNorthOf(farm, Hard - 0.5f));
            Assert.That(FreightZones.AirportRefusal(Em, a.WholeLayout, null), Is.EqualTo(FreightPlaceRules.TooNearOthers), "a house");
            using (EntityQuery houses = Em.CreateEntityQuery(typeof(Building))) Em.DestroyEntity(houses);
            Build(Along(farm.Bounds().w + Hard - 0.5f + Street.HalfWidth, 100f, 500f), Street);
            Assert.That(FreightZones.AirportRefusal(Em, a.WholeLayout, null), Is.EqualTo(FreightPlaceRules.TooNearOthers), "a street");
        }

        [Test]
        public void NewHousesAndStreetsKeepTheirDistanceToAirportFuel()
        {
            Airport a = Airports().Add(AirportWithFuel(out Rect2 farm));
            Rect2 near = HouseNorthOf(farm, Hard - 0.5f), far = HouseNorthOf(farm, Hard + 0.5f);
            Assert.That(FreightZones.BuildingRefusal(Em, near), Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(FreightZones.BuildingRefusal(Em, far), Is.Null);
            Assert.That(FreightZones.BuildingRefusal(Em, near, near), Is.Null, "in the place of one as near");
            Assert.That(FreightZones.BuildingRefusal(Em, near, null, a), Is.Null, "the airport's own building");

            float edge = farm.Bounds().w + Street.HalfWidth;
            Assert.That(Plan(Along(edge + Hard - 0.5f, 100f, 500f), Street).PlatformReason, Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(Plan(Along(edge + Hard + 0.5f, 100f, 500f), Street).Valid, Is.True);
            Assert.That(Plan(Along(edge + Hard - 0.5f, 100f, 500f), Rail()).PlatformReason, Is.Null, "a track may");
        }

        [Test]
        public void ThePropToolShowsWhatAirportFuelRefuses()
        {
            using ModPackage package = Hall(out AssetCatalog catalog);
            AssetCatalog.Use(catalog);
            try
            {
                AssetDefinition hall = catalog.Find("test.town/hall").Definition, bench = catalog.Find("test.town/bench").Definition;
                Airports().Add(AirportWithFuel(out Rect2 farm));   // and no goods terminal in the city
                float2 near = new float2(farm.Centre.x, farm.Bounds().w + 2f + 4f), far = new float2(farm.Centre.x, farm.Bounds().w + 60f);
                string[] shown = PropSiting.Previewed(Em, hall, new[] { near, far }, new[] { 0f, 0f });
                Assert.That(PropSiting.First(shown), Is.EqualTo(FreightPlaceRules.TooNearDanger));
                Assert.That(shown[1], Is.Null);
                Assert.That(PropSiting.First(PropSiting.Previewed(Em, bench, new[] { near }, new[] { 0f })), Is.Null, "a bench may stand there");
                var place = new PlaceAssetsCommand("test.town/hall", near, 0f);
                place.Apply(Em, 1);
                Assert.That(place.Placed, Is.Zero);
                Assert.That(place.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger), "the command says the same");
            }
            finally
            {
                AssetCatalog.Use(null);
            }
        }

        [Test]
        public void WhatStoodByAirportFuelComesBackAndIsNotAskedAgain()
        {
            Airport a = AirportWithFuel(out Rect2 farm);
            Rect2 house = HouseNorthOf(farm, 2f);
            float street = farm.Bounds().y - 3f - Street.HalfWidth;
            PutHouse(house);
            Build(Along(street, 100f, 500f), Street);
            Entity road = RoadNetworkEditor.FindSegment(Em, new float3(300f, 0f, street), RoadSpec.SnapRadius, out _);
            Airports().Add(a);   // as an older city has it

            AirportPlan more = a.Plan.Clone();
            more.Add(new AirportPart { Kind = AirportPartKind.LorryYard, Count = 12, Points = { (0f, -2_500f) } });
            Assert.That(FreightZones.AirportRefusal(Em, new AirportLayout(a.Type, a.Runway, more), a), Is.Null, "a part added elsewhere");
            AirportPlan larger = a.Plan.Clone();
            larger.First(AirportPartKind.FuelFarm).Count = 6;
            Assert.That(FreightZones.AirportRefusal(Em, new AirportLayout(a.Type, a.Runway, larger), a), Is.Null, "the farm made larger: they were too near before");

            Assert.That(FreightZones.WideningRefusal(Em, road, RoadPresets.Get(RoadPresets.Avenue)), Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(FreightZones.RoadRefusal(Em, Along(street), 0f, 0f, false, Street.HalfWidth, asItStood: true), Is.Null);
            Assert.That(FreightZones.RoadAgainRefusal(Em, Along(street), 0f, 0f, false, Street.HalfWidth, null), Is.Null);
            FreightZones.PuttingBack = true;
            try
            {
                Assert.That(FreightZones.BuildingRefusal(Em, house), Is.Null, "an undo");
                Assert.That(FreightZones.WideningRefusal(Em, road, RoadPresets.Get(RoadPresets.Avenue)), Is.Null);
            }
            finally
            {
                FreightZones.PuttingBack = false;
            }
        }

        [Test]
        public void TheStationInTheTerminalIsTheAirportsOwn()
        {
            Airport a = AirportWithFuel(out Rect2 farm);
            Rect2 station = HouseNorthOf(farm, 3f);
            Assert.That(FreightZones.BuildingRefusal(Em, station), Is.Null);
            AirportBook airports = Airports();
            airports.Add(a);
            Assert.That(FreightZones.BuildingRefusal(Em, station), Is.EqualTo(FreightPlaceRules.TooNearDanger));
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.RailHub, Points = { (station.Centre.x, station.Centre.y) } });
            airports.Touch(a);
            Assert.That(FreightZones.BuildingRefusal(Em, station), Is.Null);
        }

        [Test]
        public void AnAirportsLorryYardDoesNotLieOverATerminalsPart()
        {
            float2 at = GroundOf(Rack()).Centre;
            Assert.That(FreightZones.AirportRefusal(Em, AirportAt(-4_000f, at).WholeLayout, null), Is.EqualTo("A part of a goods terminal stands there"));
            Assert.That(FreightZones.AirportRefusal(Em, AirportAt(-4_000f, at + new float2(0f, 200f)).WholeLayout, null), Is.Null, "and keeps no distance: it is no building");
        }

        // That airport with a car park of some levels beside its lorry yard, which is well away.
        static Airport AirportWithCarPark(float2 at, int levels)
        {
            Airport a = AirportAt(-4_000f, new float2(0f, -3_000f));
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.CarPark, Count = 100, Value = levels, Points = { (at.x, at.y) } });
            return a;
        }

        [Test]
        public void AnAirportsCarParkDoesNotLieOverATerminalsPart()
        {
            float2 at = GroundOf(Rack()).Centre;
            const string there = "A part of a goods terminal stands there";
            Assert.That(FreightZones.AirportRefusal(Em, AirportWithCarPark(at, 1).WholeLayout, null), Is.EqualTo(there), "one level: open ground (#1695)");
            Assert.That(FreightZones.AirportRefusal(Em, AirportWithCarPark(at, 3).WholeLayout, null), Is.EqualTo(there), "a building");
            Assert.That(FreightZones.AirportRefusal(Em, AirportWithCarPark(at + new float2(0f, 200f), 1).WholeLayout, null), Is.Null, "away from it");
        }

        [Test]
        public void ATerminalsPartDoesNotLieOnAnAirportsCarPark()
        {
            Airports().Add(AirportWithCarPark(new float2(320f, 12f), 1));
            Assert.That(CheckRack(300f).Allowed, Is.False);
            Assert.That(CheckRack(420f).Allowed, Is.True, "beside it");
        }

        [Test]
        public void AnAirportThatStandsIsAskedOnlyAboutTheGroundOfItsNewParts()
        {
            float2 at = GroundOf(Rack()).Centre;
            Airport a = AirportAt(-4_000f, new float2(0f, -3_000f));
            string With(float x)
            {
                AirportPlan plan = a.Plan.Clone();
                plan.Add(new AirportPart { Kind = AirportPartKind.Apron, Points = { (x - 60f, at.y - 100f), (x + 60f, at.y - 100f), (x + 60f, at.y + 100f), (x - 60f, at.y + 100f) } });
                var layout = new AirportLayout(a.Type, a.Runway, plan);
                Assert.That(layout.Area.Contains(at.x, at.y, 0f), Is.True, "the outline grows over the terminal");
                return FreightZones.AirportRefusal(Em, layout, a);
            }

            Assert.That(With(at.x + 600f), Is.Null, "an apron well beside it");
            Assert.That(With(at.x), Is.EqualTo("A part of a goods terminal stands there"));
        }

        [Test]
        public void ATerminalsPartDoesNotLieOnAnAirportOrItsLorryYard()
        {
            m_World.CreateSystemManaged<AirportSystem>();
            AirportBook airports = AirportEditor.Book(Em);
            Assert.That(CheckRack(300f).Allowed, Is.True);
            Airport yard = airports.Add(AirportAt(-4_000f, new float2(320f, 12f)));
            Assert.That(CheckRack(300f).Allowed, Is.False, "over the lorry yard, outside the fence");
            Assert.That(CheckRack(420f).Allowed, Is.True, "beside it");
            airports.Remove(yard.Number);
            Assert.That(CheckRack(300f).Allowed, Is.True);
            airports.Add(AirportAt(0f, new float2(320f, 4_000f)));
            Assert.That(CheckRack(300f).Allowed, Is.False, "inside the fence");
        }

        [Test]
        public void ACityWithoutTerminalsPaysNothing()
        {
            Assert.That(FreightZones.BuildingRefusal(Em, House(0f, 5f)), Is.Null);
            Assert.That(FreightZones.RoadRefusal(Em, Along(5f), 0f, 0f, false, 4f), Is.Null);
            Assert.That(FreightZones.PortRefusal(Em, null, float2.zero, 0f), Is.Null);
        }
    }
}
