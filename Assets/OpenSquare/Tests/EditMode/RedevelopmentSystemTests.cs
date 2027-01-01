using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.People;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Buildings level up by redevelopment (RedevelopmentSystem, issue #259).</summary>
    public class RedevelopmentSystemTests
    {
        static ZoneRules Houses(float maxHeight, float floorAreaRatio, float coverage) => new ZoneRules
        {
            Index = 0,
            Id = "houses",
            Name = "Houses",
            Group = "residential",
            PlanClasses = new[] { LandUse.Residential },
            MaxHeight = maxHeight,
            MaxFloorAreaRatio = floorAreaRatio,
            MaxSiteCoverage = coverage,
            FrontSetback = 5f,
            SideSetback = 3f,
            RearSetback = 6f,
            MinFrontage = 12f,
            MaxFrontage = 20f,
            MinDepth = 25f,
            MaxDepth = 40f,
            Uses = new[] { new UseShare(BuildingUse.Housing, 1000, 1000) },
        };

        GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            RedevelopmentSystem.ChanceScale = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Setup;
            RedevelopmentSystem.ChanceScale = 1f;
            ZoneCatalog.Clear();
            PlotService.Clear();
            Rules.Clear();
            CommandQueue.Clear();
            MapSession.Close();
        }

        /// <summary>A finished, full house on the first plot of a zoned street, built long ago.</summary>
        static Entity OldHouse(EntityManager em, out EntityQuery clockQuery, int households)
        {
            ZoneCatalog.Set(new[] { Houses(7f, 0.3f, 0.3f) }, new ConstructionRules());
            var map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(10f));
            map.LandUsePlan.Paint(float2.zero, 600f, (byte)LandUse.Residential);
            ZoningMap.Paint(map, float2.zero, 600f, ZoneCatalog.Zones[0]);
            MapSession.Open(map, "test");
            var roads = new RoadEdgeList();
            roads.AddStraight(new float3(-200f, 10f, 0f), new float3(200f, 10f, 0f));
            PlotService.RoadsOverride = roads;
            em.World.CreateSystem<SimClockSystem>();
            clockQuery = em.CreateEntityQuery(typeof(SimClock));
            SimClock clock = clockQuery.GetSingleton<SimClock>();

            PlotLayout layout = PlotService.Get(em, MapSession.Current);
            Entity e = Entity.Null;
            for (int i = 0; i < layout.Plots.Count && e == Entity.Null; i++) e = BuildingPlacement.Place(em, layout.Plots[i], clock, MapSession.Current);
            Assert.That(e, Is.Not.EqualTo(Entity.Null));
            UnderConstruction site = em.GetComponentData<UnderConstruction>(e);
            clock.CalendarMs = site.EndMs;
            ConstructionSystem.Run(em, clock, MapSession.Current);
            Assert.That(em.HasComponent<UnderConstruction>(e), Is.False, "finished");

            Building b = em.GetComponentData<Building>(e);
            b.BuiltYear = (short)(GameCalendar.YearOf(clock.CalendarMs) - 40);
            em.SetComponentData(e, b);
            for (int i = 0; i < households; i++)
            {
                Entity h = em.CreateEntity(typeof(Household));
                em.SetComponentData(h, new Household { Id = (uint)(i + 1), HomeId = 1, HomeBuilding = e });
            }

            return e;
        }

        static SimClock NextDay(ref SimClock clock)
        {
            clock.Tick += 1000;
            clock.CalendarMs += GameCalendar.MsPerDay;
            return clock;
        }

        [Test]
        public void NothingHappensWhileTheZoneAllowsNothingBigger()
        {
            using var world = new World("Redevelopment test");
            EntityManager em = world.EntityManager;
            Entity e = OldHouse(em, out EntityQuery clockQuery, 4);
            SimClock clock = clockQuery.GetSingleton<SimClock>();
            // As big as anything the zone would let replace it.
            Building b = em.GetComponentData<Building>(e);
            b.HousingArea = 100000f;
            em.SetComponentData(e, b);
            RedevelopmentSystem.ChanceScale = 1e6f;
            int started = 0;
            for (int day = 0; day < 10; day++) started += RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current);
            Assert.That(started, Is.Zero);
            Assert.That(em.HasComponent<UnderDemolition>(e), Is.False);
        }

        [Test]
        public void AnUpzonedOldHouseIsPulledDownAndABiggerBuildingGoesUpOnItsPlot()
        {
            using var world = new World("Redevelopment test");
            EntityManager em = world.EntityManager;
            Entity e = OldHouse(em, out EntityQuery clockQuery, 4);
            SimClock clock = clockQuery.GetSingleton<SimClock>();
            Building old = em.GetComponentData<Building>(e);

            // The zone is raised: taller and denser on the same plots.
            ZoneCatalog.Set(new[] { Houses(30f, 2.5f, 0.5f) }, new ConstructionRules());
            RedevelopmentSystem.ChanceScale = 1e6f;
            Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current), Is.EqualTo(1));
            UnderDemolition work = em.GetComponentData<UnderDemolition>(e);
            Assert.That(work.RedevelopZone, Is.EqualTo(old.Zone));
            Assert.That(work.RedevelopFromFloorArea, Is.EqualTo(old.FloorArea));
            Assert.That(work.EndMs, Is.GreaterThan(work.StartMs), "it comes down over real time");

            clock.CalendarMs = work.EndMs;
            ConstructionSystem.Run(em, clock, MapSession.Current);
            Assert.That(em.Exists(e), Is.False, "the old building is gone");
            using EntityQuery buildings = em.CreateEntityQuery(typeof(Building));
            using NativeArray<Building> all = buildings.ToComponentDataArray<Building>(Allocator.Temp);
            using NativeArray<Entity> entities = buildings.ToEntityArray(Allocator.Temp);
            Assert.That(all.Length, Is.EqualTo(1));
            Assert.That(all[0].PlotKey, Is.EqualTo(old.PlotKey), "on the same plot");
            Assert.That(all[0].FloorArea, Is.GreaterThan(old.FloorArea * Redevelopment.MinGain - 1f), "bigger");
            Assert.That(em.HasComponent<UnderConstruction>(entities[0]), Is.True, "a new building site");
        }

        /// <summary>Gives the old house an owner, and the household in it a deed and savings.</summary>
        static Entity Own(EntityManager em, Entity house, OwnerKind owner, HomeTenure tenure, long mortgage)
        {
            if (em.HasComponent<BuildingOwner>(house)) em.SetComponentData(house, new BuildingOwner { Kind = owner });
            else em.AddComponentData(house, new BuildingOwner { Kind = owner });
            using EntityQuery households = em.CreateEntityQuery(typeof(Household));
            using NativeArray<Entity> entities = households.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                Household h = em.GetComponentData<Household>(e);
                h.Tenure = tenure;
                h.CashCents = 500_00;
                h.MortgageCents = mortgage;
                em.SetComponentData(e, h);
            }

            return entities[0];
        }

        [Test]
        public void TheDeveloperPaysTheOwnersBeforeTheyLoseTheirHomes()
        {
            // Issue #1866: owners lost their homes for nothing, and their mortgage with them.
            using var world = new World("Redevelopment test");
            EntityManager em = world.EntityManager;
            Entity e = OldHouse(em, out EntityQuery clockQuery, 1);
            SimClock clock = clockQuery.GetSingleton<SimClock>();
            const long Owed = 10_000_00;
            Entity owner = Own(em, e, OwnerKind.OwnerOccupiers, HomeTenure.Owner, Owed);
            long price = OwnerPayments.PurchaseCents(em, e);
            Assert.That(price, Is.GreaterThan(Owed));
            int homes = em.GetComponentData<Building>(e).Homes;
            long share = price / homes;

            RedevelopmentSystem.Start(em, e, em.GetComponentData<Building>(e).Zone, 1f, clock);
            Household paid = em.GetComponentData<Household>(owner);
            Assert.That(paid.CashCents, Is.EqualTo(500_00 + share - Owed), "the price, less the mortgage, once");
            Assert.That(paid.MortgageCents, Is.Zero);
            Assert.That(paid.Tenure, Is.EqualTo(HomeTenure.Tenant), "the deed is sold");
            Assert.That(em.GetComponentData<BuildingOwner>(e).BalanceCents, Is.EqualTo(price - share), "other flats' owners: nothing of the price is lost");
        }

        [Test]
        public void AnOwnerGetsTheAskingPriceWhereHomesHaveAMarket()
        {
            using var world = new World("Redevelopment test");
            EntityManager em = world.EntityManager;
            Entity e = OldHouse(em, out EntityQuery clockQuery, 1);
            try
            {
                Entity owner = Own(em, e, OwnerKind.OwnerOccupiers, HomeTenure.Owner, 0);
                ZonedHousingMarket market = HousingMarketSystem.Install(em);
                market.Refresh(force: true);
                long asking = market.AskingPrice(HomeIds.ForBuilding(PersistentIds.Of(em, e)));
                Assert.That(asking, Is.GreaterThan(0));
                RedevelopmentSystem.Start(em, e, em.GetComponentData<Building>(e).Zone, 1f, clockQuery.GetSingleton<SimClock>());
                Assert.That(em.GetComponentData<Household>(owner).CashCents, Is.EqualTo(500_00 + asking), "what any buyer would pay");
            }
            finally
            {
                CityMarkets.Reset();
            }
        }

        [TestCase(OwnerKind.Municipality, false)]
        [TestCase(OwnerKind.State, false)]
        [TestCase(OwnerKind.Landlord, true)]
        public void SocialHousingAndPublicBuildingsAreNotForDevelopers(OwnerKind kind, bool social)
        {
            // Issue #1868.
            using var world = new World("Redevelopment test");
            EntityManager em = world.EntityManager;
            Entity e = OldHouse(em, out EntityQuery clockQuery, 4);
            SimClock clock = clockQuery.GetSingleton<SimClock>();
            Own(em, e, kind, HomeTenure.Tenant, 0);
            int homeId = HomeIds.ForBuilding(em.GetComponentData<PersistentId>(e).Value);
            if (social) SocialHousingOps.Add(em, homeId);
            ZoneCatalog.Set(new[] { Houses(30f, 2.5f, 0.5f) }, new ConstructionRules());
            RedevelopmentSystem.ChanceScale = 1e6f;
            for (int day = 0; day < 5; day++) Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current), Is.Zero);

            // The same building in private hands is replaced.
            Own(em, e, OwnerKind.Landlord, HomeTenure.Tenant, 0);
            if (social) SocialHousingOps.Remove(em, homeId);
            Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current), Is.EqualTo(1));
        }

        [Test]
        public void AHouseInsideAnAirportsGroundsStaysAndIsReplacedLikeAnyOther()
        {
            // Issue #1728: only new building stops there.
            using var world = new World("Redevelopment test");
            EntityManager em = world.EntityManager;
            Entity e = OldHouse(em, out EntityQuery clockQuery, 4);
            SimClock clock = clockQuery.GetSingleton<SimClock>();
            Building old = em.GetComponentData<Building>(e);
            world.CreateSystemManaged<AirportSystem>().Book.Add(new Airport { TypeId = "airport.regional", Runway = new AirportRunway(0f, 0f, 90f, 2_500, 45f, 10f, 10f), Side = 1 });
            Assert.That(AirportEditor.GroundsHold(em, old.Plot), Is.True);

            ZoneCatalog.Set(new[] { Houses(30f, 2.5f, 0.5f) }, new ConstructionRules());
            RedevelopmentSystem.ChanceScale = 1e6f;
            Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current), Is.EqualTo(1));
            clock.CalendarMs = em.GetComponentData<UnderDemolition>(e).EndMs;
            ConstructionSystem.Run(em, clock, MapSession.Current);
            using EntityQuery buildings = em.CreateEntityQuery(typeof(Building));
            Assert.That(buildings.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(buildings.GetSingleton<Building>().PlotKey, Is.EqualTo(old.PlotKey), "the bigger one stands on its plot");
        }

        [Test]
        public void AFarmingDistrictsFarmBuildingsStay()
        {
            using var world = new World("Redevelopment test");
            EntityManager em = world.EntityManager;
            Entity e = OldHouse(em, out EntityQuery clockQuery, 4);
            SimClock clock = clockQuery.GetSingleton<SimClock>();
            Building b = em.GetComponentData<Building>(e);
            b.FarmingArea = b.HousingArea;
            b.HousingArea = 0f;
            em.SetComponentData(e, b);
            ZoneCatalog.Set(new[] { Houses(30f, 2.5f, 0.5f) }, new ConstructionRules());
            RedevelopmentSystem.ChanceScale = 1e6f;
            TerrainMap map = MapSession.Current;
            map.Districts.Create("Veiga", null, out byte veiga);
            DistrictLayer.Paint(map, b.Footprint.Centre, 60f, veiga);
            try
            {
                Core.Politics.Policies.PolicySession.Book.Enact(Core.Politics.Policies.PolicyDefaults.DistrictFocus, veiga, (int)Core.Districts.DistrictFocusKind.Farming, 0);
                Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), map), Is.Zero, "a farming district keeps its farms (#751)");
                Core.Politics.Policies.PolicySession.Book.Repeal(Core.Politics.Policies.PolicyDefaults.DistrictFocus, veiga);
                Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), map), Is.EqualTo(1), "without the focus it goes like any other");
            }
            finally
            {
                Core.Politics.Policies.PolicySession.BeginGame();
            }
        }

        /// <summary>#1728: until then it stayed, for its whole plot was measured. The tank stands so far behind the plot, or that far in it.</summary>
        [TestCase(3f)]
        [TestCase(-4f)]
        public void AHouseByAnOilTankMakesWayForOneNoNearer(float behindPlot)
        {
            using var world = new World("Redevelopment test");
            EntityManager em = world.EntityManager;
            Entity e = OldHouse(em, out EntityQuery clockQuery, 4);
            SimClock clock = clockQuery.GetSingleton<SimClock>();
            Building old = em.GetComponentData<Building>(e);
            Rect2 plot = old.Plot;
            ZoneCatalog.Set(new[] { Houses(30f, 2.5f, 0.5f) }, new ConstructionRules());
            RedevelopmentSystem.ChanceScale = 1e6f;
            FreightFixtures.ResetRules();
            EconomySession.Reset();
            EconomySession.Prepare(FreightFixtures.Goods, null);
            try
            {
                // Of a converted yard.
                Entity terminal = em.CreateEntity(typeof(FreightTerminal)), tank = em.CreateEntity(typeof(FreightStorage));
                em.SetComponentData(tank, new FreightStorage
                {
                    Kind = FreightStorageKind.Tank, Product = TankProduct.Oil, Flags = PlaceFlags.Exempt | PlaceFlags.Legacy, Terminal = terminal, Step = 1_000,
                    Centre = plot.Centre - plot.Forward * (plot.HalfSize.y + behindPlot + 7f), Size = new float2(14f, 14f), Yaw = math.degrees(math.atan2(plot.Forward.x, plot.Forward.y)),
                });
                Assert.That(FreightZones.BuildingRefusal(em, plot), Is.EqualTo(behindPlot < 0f ? FreightZones.PartThere : FreightPlaceRules.TooNearDanger), "the plot as a whole is refused");
                Rect2 danger = FreightQueries.FreightHazards(em)[0].Site.Footprint;
                Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current), Is.EqualTo(1));
                clock.CalendarMs = em.GetComponentData<UnderDemolition>(e).EndMs;
                ConstructionSystem.Run(em, clock, MapSession.Current);
                using EntityQuery buildings = em.CreateEntityQuery(typeof(Building));
                using NativeArray<Building> all = buildings.ToComponentDataArray<Building>(Allocator.Temp);
                Assert.That(all.Length, Is.EqualTo(1), "the plot does not stay empty");
                Assert.That(all[0].FloorArea, Is.GreaterThan(old.FloorArea), "bigger");
                float least = math.min(FreightPlaceRules.Current.DangerousZone.Hard, HazardZones.Distance(old.Footprint, danger));
                Assert.That(HazardZones.Distance(all[0].Footprint, danger), Is.GreaterThanOrEqualTo(least - 0.05f), "no nearer than before, or outside the limit");
            }
            finally
            {
                EconomySession.Reset();
            }
        }

        [Test]
        public void AHouseThatLeavesNoRoomByAnOilTankStays()
        {
            using var world = new World("Redevelopment test");
            EntityManager em = world.EntityManager;
            Entity e = OldHouse(em, out EntityQuery clockQuery, 4);
            SimClock clock = clockQuery.GetSingleton<SimClock>();
            Rect2 house = em.GetComponentData<Building>(e).Footprint;
            ZoneCatalog.Set(new[] { Houses(30f, 2.5f, 0.5f) }, new ConstructionRules());
            RedevelopmentSystem.ChanceScale = 1e6f;
            FreightFixtures.ResetRules();
            EconomySession.Reset();
            EconomySession.Prepare(FreightFixtures.Goods, null);
            try
            {
                // An older city's, on the very ground: nothing new may stand there.
                Entity terminal = em.CreateEntity(typeof(FreightTerminal)), tank = em.CreateEntity(typeof(FreightStorage));
                em.SetComponentData(tank, new FreightStorage
                {
                    Kind = FreightStorageKind.Tank, Product = TankProduct.Oil, Flags = PlaceFlags.Exempt | PlaceFlags.Legacy, Terminal = terminal, Step = 1_000,
                    Centre = house.Centre, Size = new float2(4f, 4f),
                });
                Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current), Is.Zero, "the plot would stay empty");
                Assert.That(em.HasComponent<UnderDemolition>(e), Is.False);
                em.DestroyEntity(tank);
                Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current), Is.EqualTo(1), "without it, it goes like any other");
            }
            finally
            {
                EconomySession.Reset();
            }
        }

        [Test]
        public void EmptyHomesOrAYoungBuildingKeepDevelopersAway()
        {
            using var world = new World("Redevelopment test");
            EntityManager em = world.EntityManager;
            Entity e = OldHouse(em, out EntityQuery clockQuery, 0);
            SimClock clock = clockQuery.GetSingleton<SimClock>();
            ZoneCatalog.Set(new[] { Houses(30f, 2.5f, 0.5f) }, new ConstructionRules());
            RedevelopmentSystem.ChanceScale = 1e6f;
            Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current), Is.Zero, "nobody wants more homes while these stand empty");

            for (int i = 0; i < em.GetComponentData<Building>(e).Homes; i++)
            {
                Entity h = em.CreateEntity(typeof(Household));
                em.SetComponentData(h, new Household { Id = (uint)(i + 1), HomeId = 1, HomeBuilding = e });
            }

            Building b = em.GetComponentData<Building>(e);
            b.BuiltYear = (short)GameCalendar.YearOf(clock.CalendarMs);
            em.SetComponentData(e, b);
            Assert.That(RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current), Is.Zero, "too new to pull down");
        }

        [Test]
        public void RedevelopmentIsTheSameEveryTime()
        {
            long Once()
            {
                using var world = new World("Redevelopment test");
                EntityManager em = world.EntityManager;
                Entity e = OldHouse(em, out EntityQuery clockQuery, 4);
                SimClock clock = clockQuery.GetSingleton<SimClock>();
                ZoneCatalog.Set(new[] { Houses(30f, 2.5f, 0.5f) }, new ConstructionRules());
                RedevelopmentSystem.ChanceScale = 300f; // about one chance in four a day: likely within days, not certain on the first
                for (int day = 0; day < 400; day++)
                {
                    if (RedevelopmentSystem.Run(em, NextDay(ref clock), MapSession.Current) > 0) return (long)clock.Tick;
                }

                return -1;
            }

            long first = Once();
            PlotService.Clear();
            long second = Once();
            Assert.That(first, Is.GreaterThan(0));
            Assert.That(second, Is.EqualTo(first));
        }
    }
}
