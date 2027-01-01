using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Zoned land inside an airport's grounds, where nothing new grows (issue #1728).</summary>
    public class AirportZoningTests
    {
        GameSetup m_Setup;
        World m_World;
        float m_Chance;
        int m_Starts;

        EntityManager Em => m_World.EntityManager;

        AirportBook Book => m_World.GetExistingSystemManaged<AirportSystem>().Book;

        SimClock Clock
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>();
            }
        }

        /// <summary>A zoned street from x -200 to 200, and no airport yet.</summary>
        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            AerodromeRules.Set(null, null);
            m_Chance = DevelopmentSystem.DailyChance;
            m_Starts = DevelopmentSystem.MaxStartsPerDay;
            ZoneCatalog.Set(new[]
            {
                new ZoneRules
                {
                    Index = 0, Id = "houses", Name = "Houses", Group = "residential", PlanClasses = new[] { LandUse.Residential },
                    MaxHeight = 10f, MaxFloorAreaRatio = 0.6f, MaxSiteCoverage = 0.4f, FrontSetback = 5f, SideSetback = 3f, RearSetback = 6f,
                    MinFrontage = 12f, MaxFrontage = 20f, MinDepth = 25f, MaxDepth = 40f, Uses = new[] { new UseShare(BuildingUse.Housing, 1000, 1000) },
                },
            }, new ConstructionRules());
            var map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(10f));
            map.LandUsePlan.Paint(float2.zero, 600f, (byte)LandUse.Residential);
            ZoningMap.Paint(map, float2.zero, 600f, ZoneCatalog.Zones[0]);
            MapSession.Open(map, "test");
            var roads = new RoadEdgeList();
            roads.AddStraight(new float3(-200f, 10f, 0f), new float3(200f, 10f, 0f));
            PlotService.RoadsOverride = roads;
            m_World = new World("Airport zoning test");
            m_World.CreateSystem<SimClockSystem>();
            m_World.CreateSystemManaged<AirportSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            DevelopmentSystem.DailyChance = m_Chance;
            DevelopmentSystem.MaxStartsPerDay = m_Starts;
            ZoneCatalog.Clear();
            PlotService.Clear();
            Rules.Clear();
            CommandQueue.Clear();
            MapSession.Close();
            AerodromeRules.Set(null, null);
            GameSetup.Current = m_Setup;
        }

        /// <summary>An airport whose outline begins at x 0 and goes east, ordered and not open yet.</summary>
        Airport EastOfTheMiddle(bool old)
        {
            AirportPreset preset = AirportPresets.Find("regional");
            Airport At(float x)
            {
                var runway = new AirportRunway(x, 0f, 0f, 2_500, 45f, 10f, 10f);
                return new Airport { TypeId = preset.TypeId, Runway = runway, Side = 1, Plan = old ? null : AirportPresets.Build(preset, runway, 1), OpensDay = long.MaxValue };
            }

            AirportArea area = At(0f).WholeLayout.Area;
            return Book.Add(At(area.HalfWidth - area.CentreX));
        }

        [Test]
        public void NothingNewGrowsInsideAnAirportsGroundsAndTheTownGrowsBesideThem([Values] bool old)
        {
            Airport airport = EastOfTheMiddle(old);
            DevelopmentSystem.DailyChance = 1f;
            DevelopmentSystem.MaxStartsPerDay = int.MaxValue;
            int free = 0, held = 0;
            foreach (Plot p in PlotService.Get(Em, MapSession.Current).Plots)
            {
                if (AirportEditor.GroundsHold(Em, p.Area)) held++;
                else free++;
            }

            Assert.That(held, Is.GreaterThan(5));
            Assert.That(free, Is.GreaterThan(5));
            Assert.That(DevelopmentSystem.Run(Em, Clock, MapSession.Current), Is.GreaterThan(0));
            using (EntityQuery q = Em.CreateEntityQuery(typeof(Building)))
            using (NativeArray<Building> grown = q.ToComponentDataArray<Building>(Allocator.Temp))
            {
                foreach (Building b in grown) Assert.That(b.Plot.Centre.x + b.Plot.HalfSize.x, Is.LessThan(0.2f), "west of the outline");
            }

            // With the airport gone, the land grows again.
            Book.Remove(airport.Number);
            Plot inside = FreePlot(100f);
            Assert.That(BuildingPlacement.Place(Em, inside, Clock, MapSession.Current), Is.Not.EqualTo(Entity.Null));
        }

        /// <summary>A free plot from <paramref name="x"/> on.</summary>
        Plot FreePlot(float x)
        {
            PlotLayout layout = PlotService.Get(Em, MapSession.Current);
            for (int i = PlotService.OccupiedCount; i < layout.Plots.Count; i++)
            {
                if (layout.Plots[i].Area.Centre.x > x) return layout.Plots[i];
            }

            Assert.Fail("no free plot");
            return default;
        }

        [Test]
        public void ADamsVillageIsNotPutThere()
        {
            EastOfTheMiddle(false);
            var dam = new Dam(5);   // at the middle, full at 0 m: the ground is at 10
            DamClearing.Current.Track(dam.Id);
            Assert.That(DamClearing.ChooseVillage(Em, dam, new float2(100f, 0f)), Is.EqualTo(GrowableFit.Text(GrowableRefusal.AirportGround)), "its homes would never be built");
            Assert.That(DamClearing.ChooseVillage(Em, dam, new float2(-DamVillageRules.MinRadiusM + 20f, 0f)), Is.EqualTo(GrowableFit.Text(GrowableRefusal.AirportGround)), "its middle is outside, but its land reaches in");
            Assert.That(DamClearing.ChooseVillage(Em, dam, new float2(-600f, 0f)), Is.Null);
        }

        [Test]
        public void ABuildingStartedThereByHandIsRefusedInWords()
        {
            Plot plot = FreePlot(100f);
            EastOfTheMiddle(false);
            string why = GrowableFit.Text(GrowableRefusal.AirportGround);
            var any = new PlaceBuildingCommand(plot.Area.Centre);
            any.Apply(Em, 1);
            Assert.That((any.Placed, any.Reason), Is.EqualTo((Entity.Null, why)));

            var files = new Dictionary<string, string>
            {
                ["assets/house/asset.toml"] = "id = \"house\"\ntype = \"residential\"\nzones = [\"residential\"]\nmodel = \"model.glb\"\nwidth_m = 6\ndepth_m = 9\nheight_m = 7\nstoreys = 3\n[capacity]\nhouseholds = 1\n",
                ["assets/house/model.glb"] = "glb",
            };
            using ModPackage package = ModPackage.FromMemory("id = \"test.town\"\nname = \"Test town\"\nversion = \"1.0.0\"\n", files);
            AssetCatalog before = AssetCatalog.Current;
            try
            {
                AssetCatalog.Use(AssetCatalog.Build(new[] { package }));
                var chosen = new PlaceBuildingCommand(plot.Area.Centre, "test.town/house") { Issuer = -1 };
                chosen.Apply(Em, 1);
                Assert.That((chosen.Placed, chosen.Reason), Is.EqualTo((Entity.Null, why)));
            }
            finally
            {
                AssetCatalog.Use(before);
            }
        }
    }
}
