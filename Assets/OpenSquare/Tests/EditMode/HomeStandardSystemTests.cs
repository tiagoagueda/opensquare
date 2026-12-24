using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Districts;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Homes improve when their needs are met, in the world (issue #660,
    /// <see cref="HomeStandardSystem"/>): the first look, months to rise and to
    /// fall, what neglect does, rents and quality, and saves. The ladder's own
    /// arithmetic is in <see cref="HomeStandardsTests"/>.
    /// </summary>
    public class HomeStandardSystemTests
    {
        readonly List<World> m_Worlds = new List<World>();

        [SetUp]
        public void SetUp() => Reset();

        [TearDown]
        public void TearDown()
        {
            Reset();
            foreach (World w in m_Worlds) w.Dispose();
            m_Worlds.Clear();
        }

        static void Reset()
        {
            CommandQueue.Clear();
            CityMarkets.Reset();
            PeopleEconomy.Disconnect();
            PolicySession.BeginGame();
            MapSession.Close();
        }

        World NewWorld()
        {
            var world = new World("Home standard test " + m_Worlds.Count);
            m_Worlds.Add(world);
            world.CreateSystem<SimClockSystem>();
            return world;
        }

        static Entity Block(EntityManager em, float2 at, int homes = 4, bool served = true, float shops = 0f)
        {
            Entity e = em.CreateEntity(typeof(Building));
            PersistentIds.Assign(em, e);
            em.SetComponentData(e, new Building
            {
                Plot = new Rect2(at, new float2(0f, -1f), new float2(10f, 10f)),
                Footprint = new Rect2(at, new float2(0f, -1f), new float2(8f, 8f)),
                Floors = 4,
                GroundFloorHeight = 3f,
                UpperFloorHeight = 3f,
                HousingArea = homes * 85f,
                ShopsArea = shops,
                Homes = homes,
                BuiltYear = 2030,
            });
            if (served) Serve(em, e);
            return e;
        }

        /// <summary>Power, water and drains, as a utility solve would leave them.</summary>
        static void Serve(EntityManager em, Entity e)
        {
            var on = new UtilityService { Power = PowerService.On, Water = WaterService.Ok, Sewage = DrainService.Ok };
            if (em.HasComponent<UtilityService>(e)) em.SetComponentData(e, on);
            else em.AddComponentData(e, on);
        }

        static SimClock Clock(int month = 0)
        {
            SimClock clock = SimClock.Create(1234u, GameCalendar.ToMilliseconds(2030, 1, 1));
            clock.Tick = (ulong)(month + 1) * 1000;
            return clock;
        }

        static HomeLevel Level(EntityManager em, Entity e) => em.GetComponentData<HomeStandard>(e).Level;

        [Test]
        public void ABuildingIsFirstSeenOnTheLevelItHasEarned()
        {
            EntityManager em = NewWorld().EntityManager;
            Entity served = Block(em, new float2(0f, 0f));
            Entity bare = Block(em, new float2(100f, 0f), served: false);
            Entity offices = Block(em, new float2(200f, 0f), homes: 0);
            Entity site = Block(em, new float2(300f, 0f));
            em.AddComponentData(site, new UnderConstruction { StartMs = 0, EndMs = long.MaxValue });

            uint before = HomeStandardSystem.Revision;
            HomeStandardSystem.Result result = HomeStandardSystem.Run(em, Clock());
            Assert.That(result.New, Is.EqualTo(2));
            Assert.That(Level(em, served), Is.EqualTo(HomeLevel.Basic), "power, water and drains, but no school");
            Assert.That(Level(em, bare), Is.EqualTo(HomeLevel.Bare));
            Assert.That(em.HasComponent<HomeStandard>(offices), Is.False, "nobody lives there");
            Assert.That(em.HasComponent<HomeStandard>(site), Is.False, "nor there yet");
            Assert.That(HomeStandardSystem.Revision, Is.Not.EqualTo(before));
        }

        [Test]
        public void SurroundingsSayWhatIsMet()
        {
            EntityManager em = NewWorld().EntityManager;
            Entity home = Block(em, new float2(0f, 0f));
            Entity far = Block(em, new float2(2000f, 0f));
            Block(em, new float2(200f, 0f), homes: 0, shops: 300f);

            var around = new HomeSurroundings(em);
            HomeNeeds met = around.MetBy(home, em.GetComponentData<Building>(home));
            Assert.That(met & HomeNeeds.Shops, Is.EqualTo(HomeNeeds.Shops), "a shop 200 m away");
            Assert.That(met & HomeNeeds.Power, Is.EqualTo(HomeNeeds.Power));
            Assert.That(met & HomeNeeds.School, Is.EqualTo(HomeNeeds.None));
            Assert.That(around.MetBy(far, em.GetComponentData<Building>(far)) & HomeNeeds.Shops, Is.EqualTo(HomeNeeds.None));
        }

        [Test]
        public void HomesRiseInTheirOwnTimeOnceServed()
        {
            EntityManager em = NewWorld().EntityManager;
            Entity e = Block(em, new float2(0f, 0f), served: false);
            HomeStandardSystem.Run(em, Clock());
            Serve(em, e);
            int rose = 0;
            for (int month = 1; month <= 120 && rose == 0; month++)
            {
                if (HomeStandardSystem.Run(em, Clock(month)).Risen > 0) rose = month;
            }

            Assert.That(rose, Is.GreaterThanOrEqualTo(HomeStandards.MonthsToRise));
            Assert.That(Level(em, e), Is.EqualTo(HomeLevel.Basic));
        }

        [Test]
        public void ADerelictBuildingIsNotImproved()
        {
            EntityManager em = NewWorld().EntityManager;
            Entity e = Block(em, new float2(0f, 0f), served: false);
            em.AddComponentData(e, new BuildingCondition { ConditionPermille = 200 });
            HomeStandardSystem.Run(em, Clock());
            Serve(em, e);
            for (int month = 1; month <= 60; month++) HomeStandardSystem.Run(em, Clock(month));
            Assert.That(Level(em, e), Is.EqualTo(HomeLevel.Bare));
        }

        [Test]
        public void HomesFallOnlyAfterMonthsWithout()
        {
            EntityManager em = NewWorld().EntityManager;
            Entity e = Block(em, new float2(0f, 0f));
            HomeStandardSystem.Run(em, Clock());
            em.SetComponentData(e, new UtilityService());
            for (int month = 1; month < HomeStandards.MonthsToFall; month++)
            {
                HomeStandardSystem.Run(em, Clock(month));
                Assert.That(Level(em, e), Is.EqualTo(HomeLevel.Basic), "month " + month);
            }

            Assert.That(HomeStandardSystem.Run(em, Clock(HomeStandards.MonthsToFall)).Fallen, Is.EqualTo(1));
            Assert.That(Level(em, e), Is.EqualTo(HomeLevel.Bare));
        }

        [Test]
        public void ADayBetweenMonthsLooksOnlyAtNewBuildings()
        {
            EntityManager em = NewWorld().EntityManager;
            Entity old = Block(em, new float2(0f, 0f));
            HomeStandardSystem.Run(em, Clock());
            em.SetComponentData(old, new UtilityService());
            Entity young = Block(em, new float2(100f, 0f));
            HomeStandardSystem.Result result = HomeStandardSystem.Run(em, Clock(1), newOnly: true);
            Assert.That(result.Looked, Is.EqualTo(1));
            Assert.That(Level(em, young), Is.EqualTo(HomeLevel.Basic));
            Assert.That(em.GetComponentData<HomeStandard>(old).State.MonthsMissing, Is.Zero, "its month is not up");
        }

        [Test]
        public void BetterHomesLetForMoreAndPleaseMore()
        {
            EntityManager em = NewWorld().EntityManager;
            Entity bare = Block(em, new float2(0f, 0f), served: false);
            Entity fine = Block(em, new float2(0f, 100f));
            em.AddComponentData(fine, new HomeStandard { State = new HomeStandardState { Level = HomeLevel.Fine } });
            ZonedHousingMarket market = HousingMarketSystem.Install(em);
            market.Refresh(force: true);
            int bareHome = HomeIds.ForBuilding(PersistentIds.Of(em, bare)), fineHome = HomeIds.ForBuilding(PersistentIds.Of(em, fine));
            Assert.That(market.LevelOf(fineHome), Is.EqualTo(HomeLevel.Fine));
            Assert.That(market.LevelOf(bareHome), Is.EqualTo(HomeLevel.Bare));
            Assert.That(market.AskingRent(fineHome), Is.EqualTo(market.AskingRent(bareHome) * 1050 / 1000).Within(1), "as good a plot, 5 % more");
            Assert.That(market.Get(fineHome).Quality, Is.EqualTo(market.Get(bareHome).Quality + 10));

            Household At(int home, Entity building) => new Household { Id = 1, HomeId = home, HomeBuilding = building, HomePosition = market.Get(home).Position };
            Assert.That(HouseholdMonthSystem.HomeQuality(At(fineHome, fine)), Is.EqualTo(HouseholdMonthSystem.HomeQuality(At(bareHome, bare)) + 10));
        }

        [Test]
        public void TheMapAveragesTheHomesRoundAPlace()
        {
            var map = new HomeStandardMap(new[]
            {
                new HomeStandardSpot(0f, 0f, 30, HomeLevel.Green), new HomeStandardSpot(20f, 0f, 10, HomeLevel.Bare), new HomeStandardSpot(900f, 0f, 40, HomeLevel.Basic),
            });
            Assert.That(map.City.Homes, Is.EqualTo(80));
            Assert.That(map.City.Mean, Is.EqualTo(2.0).Within(1e-9));
            Assert.That(map.At(10f, 0f).Mean, Is.EqualTo(3.0).Within(1e-9));
            Assert.That(map.At(400f, 0f).Homes, Is.Zero);
            var terrain = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(5f));
            NumberLayer layer = terrain.NumberLayers.GetOrCreateMetres(HomeStandardMap.LayerName, NumberLayerKind.Derived, HomeStandardMap.CellMetres, 0f, 0f, 100f, 1e-3f);
            Assert.That(map.Paint(layer), Is.GreaterThan(0));
            Assert.That(layer.Sample(900f, 0f), Is.GreaterThan(0f), "somebody lives there");
            Assert.That(layer.Sample(400f, 0f), Is.Zero);
        }

        [Test]
        public void EveryFocusPictureShips()
        {
            foreach (DistrictFocusKind focus in DistrictFocus.All) Assert.That(CorePicturesTests.HasGlyph(DistrictFocus.GlyphOf(focus)), Is.True, focus.ToString());
        }

        [Test]
        public void ATechnologyDistrictsHomesLetForMore()
        {
            EntityManager em = NewWorld().EntityManager;
            var map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(5f));
            MapSession.Open(map, "test");
            map.Districts.Create("Parque", null, out byte parque);
            DistrictLayer.Paint(map, new float2(500f, 0f), 60f, parque);
            Entity inside = Block(em, new float2(500f, 0f));
            int home = HomeIds.ForBuilding(PersistentIds.Of(em, inside));
            ZonedHousingMarket market = HousingMarketSystem.Install(em);
            market.Refresh(force: true);
            int plain = market.AskingRent(home);
            Assert.That(DistrictFocusSession.RentStamp(map), Is.Zero);

            PolicySession.Book.Enact(PolicyDefaults.DistrictFocus, parque, (int)DistrictFocusKind.Technology, 0);
            Assert.That(DistrictFocusSession.At(map, new float2(500f, 0f)), Is.EqualTo(DistrictFocusKind.Technology));
            Assert.That(DistrictFocusSession.At(map, new float2(-500f, 0f)), Is.EqualTo(DistrictFocusKind.None));
            market.Refresh();
            Assert.That(market.AskingRent(home), Is.EqualTo(plain * 1050 / 1000).Within(1), "read again without being told to");

            PolicySession.Book.Enact(PolicyDefaults.DistrictFocus, parque, (int)DistrictFocusKind.Port, 1);
            market.Refresh();
            Assert.That(market.AskingRent(home), Is.EqualTo(plain));
        }

        [Test]
        public void SavesKeepTheStandardAndAnOlderSaveHasNone()
        {
            SaveSection[] sections = { new BuildingSaveSection(), new HomeStandardSaveSection() };
            EntityManager ea = NewWorld().EntityManager;
            Entity e = Block(ea, new float2(0f, 0f));
            Block(ea, new float2(100f, 0f));
            ea.AddComponentData(e, new HomeStandard { State = new HomeStandardState { Level = HomeLevel.Connected, MonthsEarned = 2, MonthsMissing = 1 } });
            ulong id = PersistentIds.Of(ea, e);

            var warnings = new List<string>();
            List<SaveChunk> saved = WorldSaver.Capture(ea, sections, warnings);
            EntityManager eb = NewWorld().EntityManager;
            WorldSaver.Restore(eb, saved, sections, warnings);
            Assert.That(warnings, Is.Empty);
            using (EntityQuery query = eb.CreateEntityQuery(ComponentType.ReadOnly<HomeStandard>()))
            {
                Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
                Entity loaded = query.GetSingletonEntity();
                Assert.That(PersistentIds.Of(eb, loaded), Is.EqualTo(id));
                HomeStandardState s = eb.GetComponentData<HomeStandard>(loaded).State;
                Assert.That((s.Level, s.MonthsEarned, s.MonthsMissing), Is.EqualTo((HomeLevel.Connected, (byte)2, (byte)1)));
            }

            // A game saved before: only the buildings.
            List<SaveChunk> old = WorldSaver.Capture(ea, new SaveSection[] { new BuildingSaveSection() }, warnings);
            EntityManager ec = NewWorld().EntityManager;
            WorldSaver.Restore(ec, old, sections, warnings);
            using (EntityQuery none = ec.CreateEntityQuery(ComponentType.ReadOnly<HomeStandard>())) Assert.That(none.IsEmpty, Is.True);
            Assert.That(HomeStandardSystem.Run(ec, Clock(), newOnly: true).New, Is.EqualTo(2), "looked at on the first day");
        }
    }
}
