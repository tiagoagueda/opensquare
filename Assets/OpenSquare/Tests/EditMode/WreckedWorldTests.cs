using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What wrecked stops, depots, car parks and landmarks do in the city (#1816), and a line split in two where its road is
    /// closed by damage: made, saved, loaded and joined again.
    /// </summary>
    public class WreckedWorldTests
    {
        World m_World;
        AssetCatalog m_CatalogBefore;
        ModPackage m_Package;

        EntityManager Em => m_World.EntityManager;

        static World NewWorld(string name)
        {
            var world = new World(name);
            Entity clock = world.EntityManager.CreateEntity(typeof(SimClock));
            world.EntityManager.SetComponentData(clock, SimClock.Create(7, GameCalendar.ToMilliseconds(2027, 4, 14, 12)));
            world.CreateSystemManaged<LaneNetworkSystem>();
            world.CreateSystemManaged<TrafficSystem>();
            world.CreateSystemManaged<TransportSystem>();
            return world;
        }

        [SetUp]
        public void SetUp()
        {
            m_World = NewWorld("Wrecked");
            DisasterDamage.Reset();
            TransportRules.Current = null;
            NotificationFeed.Clear();
            m_CatalogBefore = AssetCatalog.Current;
        }

        [TearDown]
        public void TearDown()
        {
            AssetCatalog.Current = m_CatalogBefore;
            m_Package?.Dispose();
            m_Package = null;
            m_World.Dispose();
            DisasterDamage.Reset();
            NotificationFeed.Clear();
            TransportRules.Current = null;
        }

        void Apply(ISimCommand command) => command.Apply(Em, 0);

        void Step(World world)
        {
            world.GetExistingSystemManaged<LaneNetworkSystem>().Update();
            world.GetExistingSystemManaged<TrafficSystem>().Update();
            world.GetExistingSystemManaged<TransportSystem>().Update();
        }

        Entity Place(string type, float3 at, float yaw = 0f)
        {
            var c = new PlaceTransportFacilityCommand(type, at, yaw, 0, editor: true);
            Apply(c);
            Assert.That(c.Placed, Is.Not.EqualTo(Entity.Null), c.Reason);
            return c.Placed;
        }

        float3 At(Entity e) => Em.GetComponentData<TransportFacility>(e).Position;

        /// <summary>A street in three pieces from x = -600 to 600, a depot at each end (the far one when asked) and a line through four stops, two each side of the middle piece.</summary>
        int City(bool farDepot, out Entity depot, out Entity[] stops)
        {
            for (int i = -1; i <= 1; i++)
            {
                Apply(new BuildRoadCommand(Bezier3.Line(new float3(i * 400 - 200, 0, 0), new float3(i * 400 + 200, 0, 0)), Lanes.RoadPresets.Get(Lanes.RoadPresets.LocalStreetParking)));
            }

            RoadWorksSystem.FinishAll(Em);
            depot = Place("bus.depot", new float3(-400, 0, 60), math.PI);
            if (farDepot) Place("bus.depot", new float3(400, 0, 60), math.PI);
            stops = new[] { -500f, -250f, 250f, 500f }.Select(x => Place("bus.stop", new float3(x, 0, -15))).ToArray();
            Step(m_World);
            var line = new AddBusLineCommand(At(depot), stops.Select(At).ToArray(), 6, 5f, editor: true, kind: TransitMode.Bus);
            Apply(line);
            Assert.That(line.Number, Is.EqualTo(1), line.Reason);
            Step(m_World);
            return line.Number;
        }

        Entity Middle()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return all.ToArray().OrderBy(e => math.abs(Em.GetComponentData<RoadSegment>(e).Curve.Position(0.5f).x)).First();
        }

        static int[] LineStops(EntityManager em, int number)
        {
            DynamicBuffer<BusLineStop> stops = em.GetBuffer<BusLineStop>(TransportEditor.FindLine(em, number), true);
            var at = new List<int>();
            foreach (BusLineStop s in stops) at.Add((int)math.round(em.GetComponentData<TransportFacility>(s.Stop).Position.x / 50f) * 50);
            return at.ToArray();
        }

        [Test]
        public void ALineCutByDamageIsSplitSavedAndJoinedOnceTheRoadIsRepaired()
        {
            int number = City(farDepot: true, out _, out _);
            var early = new SplitBusLineCommand(number);
            Apply(early);
            Assert.That(early.Reason, Does.Contain("nothing to split"));

            Entity road = Middle();
            DisasterDamage.Hit(Em, road, 900, DisasterHazard.Ground, 1);
            Step(m_World);
            TransportSystem transport = TransportSystem.Of(m_World);
            Assert.That(transport.Buses.LineByNumber(number).Suspended, Is.True);
            Notification news = NotificationFeed.Items.Last(n => n.Area == NotificationArea.Transport);
            Assert.That(news.Actions.Select(a => a.Kind), Is.EqualTo(new[] { NoticeActionKind.SplitLine, NoticeActionKind.OpenLine }), "suspended, or split");

            var split = new SplitBusLineCommand(number);
            Apply(split);
            Assert.That(split.Reason, Is.Null);
            Assert.That(TransportEditor.Lines(Em).Count, Is.EqualTo(2));
            Assert.That(LineStops(Em, 1), Is.EqualTo(new[] { -500, -250 }));
            Assert.That(LineStops(Em, 2), Is.EqualTo(new[] { 250, 500 }));
            Assert.That(TransportEditor.Lines(Em).Sum(l => l.line.Buses), Is.EqualTo(6));
            Step(m_World);
            Assert.That(transport.Buses.LineByNumber(1).Suspended, Is.False);
            Assert.That(transport.Buses.LineByNumber(2).Suspended, Is.False);
            var again = new SplitBusLineCommand(2);
            Apply(again);
            Assert.That(again.Reason, Does.Contain("already"));
            Assert.That(TransportEditor.JoinSplitLines(Em), Is.Empty, "the road is still closed");

            // Saved and loaded: the same city, and still one line to be.
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, SaveRegistry.Sections, warnings);
            using World loaded = NewWorld("Loaded");
            WorldSaver.Restore(loaded.EntityManager, chunks, SaveRegistry.Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(loaded.EntityManager.HasComponent<SplitLine>(TransportEditor.FindLine(loaded.EntityManager, 1)), Is.True);
            foreach (World world in new[] { m_World, loaded })
            {
                EntityManager em = world.EntityManager;
                RoadWorksSystem.FinishAll(em);
                Step(world);
                Assert.That(TransportEditor.JoinSplitLines(em), Is.EqualTo(new[] { 1 }), world.Name);
                Assert.That(TransportEditor.Lines(em).Count, Is.EqualTo(1));
                Assert.That(LineStops(em, 1), Is.EqualTo(new[] { -500, -250, 250, 500 }));
                Assert.That(TransportEditor.Lines(em)[0].line.Buses, Is.EqualTo(6));
                Step(world);
                Assert.That(TransportSystem.Of(world).Buses.LineByNumber(1).Suspended, Is.False);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheVehiclesAFullDepotHadNoRoomForComeBackWithTheJoinedLine(bool changed)
        {
            int number = City(farDepot: true, out _, out _);
            // The far depot is nearly full with a line of its own.
            float3 far = new float3(400, 0, 60);
            Entity farDepot = TransportEditor.FindFacility(Em, far, 40f);
            int free = TransportEditor.FreeBays(Em, farDepot, Entity.Null);
            Entity[] stops = new[] { 280f, 340f }.Select(x => Place("bus.stop", new float3(x, 0, -15))).ToArray();
            Step(m_World);
            var local = new AddBusLineCommand(At(farDepot), stops.Select(At).ToArray(), free - 1, 5f, editor: true, kind: TransitMode.Bus);
            Apply(local);
            Assert.That(local.Reason, Is.Null);
            DisasterDamage.Hit(Em, Middle(), 900, DisasterHazard.Ground, 1);
            Step(m_World);
            var split = new SplitBusLineCommand(number);
            Apply(split);
            Assert.That(split.Reason, Is.Null);
            SplitLine parts = Em.GetComponentData<SplitLine>(TransportEditor.FindLine(Em, number));
            Assert.That((parts.Buses, parts.FirstBuses, parts.SecondBuses), Is.EqualTo((6, 3, 1)), "room for one");
            if (changed) Assert.That(TransportEditor.SetLineBuses(Em, number, 2), Is.Null);

            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, SaveRegistry.Sections, warnings);
            using World loaded = NewWorld("Loaded");
            WorldSaver.Restore(loaded.EntityManager, chunks, SaveRegistry.Sections, warnings);
            Assert.That(warnings, Is.Empty);
            foreach (World world in new[] { m_World, loaded })
            {
                RoadWorksSystem.FinishAll(world.EntityManager);
                Step(world);
                Assert.That(TransportEditor.JoinSplitLines(world.EntityManager), Is.EqualTo(new[] { number }), world.Name);
                BusLine whole = world.EntityManager.GetComponentData<BusLine>(TransportEditor.FindLine(world.EntityManager, number));
                Assert.That(whole.Buses, Is.EqualTo(changed ? 3 : 6), world.Name);
            }
        }

        [Test]
        public void ASplitLineIsNotJoinedOntoADepotStillWrecked()
        {
            int number = City(farDepot: true, out Entity depot, out _);
            DisasterDamage.Hit(Em, Middle(), 900, DisasterHazard.Ground, 1);
            Step(m_World);
            var split = new SplitBusLineCommand(number);
            Apply(split);
            Assert.That(split.Reason, Is.Null);
            DisasterDamage.Hit(Em, depot, 900, DisasterHazard.Shaking, 1);
            Assert.That(DisasterDamage.IsCut(depot), Is.True);
            RoadWorksSystem.FinishAll(Em);
            Step(m_World);
            Assert.That(TransportEditor.JoinSplitLines(Em), Is.Empty, "the road is repaired, the depot is not");
            Assert.That(TransportEditor.Lines(Em).Count, Is.EqualTo(2));

            DisasterDamage.Restore(Em, depot, DisasterDamage.City.Records.Single(r => r.Id == PersistentIds.Of(Em, depot)), 2027);
            Step(m_World);
            Assert.That(TransportEditor.JoinSplitLines(Em), Is.EqualTo(new[] { number }), "both are");
        }

        [Test]
        public void ALineWithADepotOnOneSideOnlyStaysSuspended()
        {
            int number = City(farDepot: false, out _, out _);
            DisasterDamage.Hit(Em, Middle(), 900, DisasterHazard.Ground, 1);
            Step(m_World);
            var split = new SplitBusLineCommand(number);
            Apply(split);
            Assert.That(split.Reason, Does.Contain("No depot reaches both sides"));
            Assert.That(TransportEditor.Lines(Em).Count, Is.EqualTo(1));
            Notification news = NotificationFeed.Items.Last(n => n.Area == NotificationArea.Transport);
            Assert.That(news.Actions.Select(a => a.Kind), Is.EqualTo(new[] { NoticeActionKind.OpenLine }), "no split on offer");
        }

        [Test]
        public void APartThePlayerChangedStaysALineOfItsOwn()
        {
            int number = City(farDepot: true, out _, out Entity[] stops);
            DisasterDamage.Hit(Em, Middle(), 900, DisasterHazard.Ground, 1);
            Step(m_World);
            Apply(new SplitBusLineCommand(number));
            var turned = new SetBusLineStopsCommand(2, new[] { At(stops[3]), At(stops[2]) });
            Apply(turned);
            Assert.That(turned.Reason, Is.Null);
            RoadWorksSystem.FinishAll(Em);
            Step(m_World);
            Assert.That(TransportEditor.JoinSplitLines(Em), Is.Empty);
            Assert.That(TransportEditor.Lines(Em).Count, Is.EqualTo(2));
            Assert.That(Em.HasComponent<SplitLine>(TransportEditor.FindLine(Em, 1)), Is.False);
        }

        [Test]
        public void AWreckedStopIsPassedByAndAnotherLoadKnowsIt()
        {
            City(farDepot: false, out Entity depot, out Entity[] stops);
            TransportSystem transport = TransportSystem.Of(m_World);
            long key = (long)PersistentIds.Of(Em, stops[1]), depotKey = (long)PersistentIds.Of(Em, depot);
            DisasterDamage.Hit(Em, stops[1], 900, DisasterHazard.Shaking, 1);
            DisasterDamage.Hit(Em, depot, 900, DisasterHazard.Shaking, 1);
            Assert.That(transport.Buses.Wrecked, Is.EquivalentTo(new[] { key, depotKey }), "at once");
            Assert.That(transport.Buses.LineByNumber(1).Suspended, Is.False, "its road is whole");
            Step(m_World);
            Assert.That(NotificationFeed.Items.Count(n => n.Area == NotificationArea.Transport), Is.EqualTo(1), "one notice for both");
            TransportEditor.Touch(Em);
            Step(m_World);
            Assert.That(transport.Buses.Wrecked.Count, Is.EqualTo(2), "a rebuild keeps them");

            List<SaveChunk> chunks = WorldSaver.Capture(Em, SaveRegistry.Sections, new List<string>());
            using World loaded = NewWorld("Loaded");
            WorldSaver.Restore(loaded.EntityManager, chunks, SaveRegistry.Sections, new List<string>());
            Assert.That(TransportSystem.Of(loaded).Buses.Wrecked, Is.EquivalentTo(new[] { key, depotKey }));
        }

        [Test]
        public void ARepairedStopIsCalledAtAgain()
        {
            City(farDepot: false, out _, out Entity[] stops);
            DisasterDamage.Hit(Em, stops[1], 900, DisasterHazard.Shaking, 1);
            DamageRecord record = DisasterDamage.City.Records.Single();
            DisasterDamage.Restore(Em, stops[1], record, 2027);
            Assert.That(TransportSystem.Of(m_World).Buses.Wrecked, Is.Empty);
        }

        [Test]
        public void AWreckedStopStaysShutUntilItsRepairIsDone()
        {
            City(farDepot: false, out _, out Entity[] stops);
            TransportSystem transport = TransportSystem.Of(m_World);
            long key = (long)PersistentIds.Of(Em, stops[1]);
            DisasterDamage.Hit(Em, stops[1], 900, DisasterHazard.Shaking, 1);
            DamageSystem system = m_World.GetOrCreateSystemManaged<DamageSystem>();
            bool half = false;
            for (int day = 0; day < 2_000 && DisasterDamage.City.Count > 0; day++)
            {
                Assert.That(transport.Buses.Wrecked, Is.EquivalentTo(new[] { key }), $"day {day}");
                if (!half && DisasterDamage.City.Records.Single().State < DamageState.Unusable)
                {
                    // Half repaired: another game that loads now knows it shut as well.
                    half = true;
                    List<SaveChunk> chunks = WorldSaver.Capture(Em, SaveRegistry.Sections, new List<string>());
                    using World loaded = NewWorld("Loaded");
                    WorldSaver.Restore(loaded.EntityManager, chunks, SaveRegistry.Sections, new List<string>());
                    Assert.That(TransportSystem.Of(loaded).Buses.Wrecked, Is.EquivalentTo(new[] { key }));
                }

                system.Run(Em, SimClock.Create(7, GameCalendar.ToMilliseconds(2027, 4, 14, 12) + day * GameCalendar.MsPerDay));
            }

            Assert.That(half, Is.True);
            Assert.That(DisasterDamage.City.Count, Is.Zero);
            Assert.That(transport.Buses.Wrecked, Is.Empty, "repaired: open");
        }

        [Test]
        public void ALineWhoseDepotAloneIsCutOffRunsWholeFromAnother()
        {
            City(farDepot: true, out Entity depot, out _);
            Entity[] stops = new[] { 280f, 340f, 460f, 520f }.Select(x => Place("bus.stop", new float3(x, 0, -15))).ToArray();
            Step(m_World);
            var line = new AddBusLineCommand(At(depot), stops.Select(At).ToArray(), 2, 5f, editor: true, kind: TransitMode.Bus);
            Apply(line);
            Assert.That(line.Reason, Is.Null);
            Step(m_World);
            DisasterDamage.Hit(Em, Middle(), 900, DisasterHazard.Ground, 1);
            Step(m_World);
            TransportSystem transport = TransportSystem.Of(m_World);
            Assert.That(transport.Buses.LineByNumber(line.Number).Suspended, Is.True, "its depot is on the other side");
            Assert.That(transport.SplitReason(line.Number, out bool fromAnother), Is.Null);
            Assert.That(fromAnother, Is.True);

            Apply(new SplitBusLineCommand(line.Number));
            Assert.That(TransportEditor.Lines(Em).Count, Is.EqualTo(2), "no line more");
            Entity e = TransportEditor.FindLine(Em, line.Number);
            Assert.That(Em.GetComponentData<BusLine>(e).Depot, Is.Not.EqualTo(depot));
            Assert.That(Em.GetBuffer<BusLineStop>(e).Length, Is.EqualTo(4));
            Step(m_World);
            Assert.That(transport.Buses.LineByNumber(line.Number).Suspended, Is.False);
            var again = new SplitBusLineCommand(line.Number);
            Apply(again);
            Assert.That(again.Reason, Does.Contain("another depot already"));
            Assert.That(TransportEditor.JoinSplitLines(Em), Is.Empty, "the road is still closed");

            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, SaveRegistry.Sections, warnings);
            using World loaded = NewWorld("Loaded");
            WorldSaver.Restore(loaded.EntityManager, chunks, SaveRegistry.Sections, warnings);
            Assert.That(warnings, Is.Empty);
            foreach (World world in new[] { m_World, loaded })
            {
                EntityManager em = world.EntityManager;
                RoadWorksSystem.FinishAll(em);
                Step(world);
                Assert.That(TransportEditor.JoinSplitLines(em), Is.EqualTo(new[] { line.Number }), world.Name);
                Entity back = TransportEditor.FindLine(em, line.Number);
                Assert.That(em.HasComponent<SplitLine>(back), Is.False);
                Assert.That(em.GetComponentData<TransportFacility>(em.GetComponentData<BusLine>(back).Depot).Position.x, Is.LessThan(0f), "its own depot again");
            }
        }

        [Test]
        public void DamageElsewhereIsNotToldAsTheCauseOfACut()
        {
            City(farDepot: true, out _, out _);
            Apply(new BuildRoadCommand(Bezier3.Line(new float3(-200, 0, 500), new float3(200, 0, 500)), Lanes.RoadPresets.Get(Lanes.RoadPresets.LocalStreetParking)));
            RoadWorksSystem.FinishAll(Em);
            Entity elsewhere = RoadNetworkEditor.FindSegment(Em, new float3(0, 0, 500), 5f, out _);
            DisasterDamage.Hit(Em, elsewhere, 900, DisasterHazard.Ground, 1);
            Step(m_World);
            NotificationFeed.Clear();
            var bulldoze = new BulldozeRoadCommand(new float3(0, 0, 0));
            Apply(bulldoze);
            Assert.That(bulldoze.Removed, Is.True, bulldoze.Reason);
            Step(m_World);
            Assert.That(TransportSystem.Of(m_World).Buses.LineByNumber(1).Suspended, Is.True);
            Notification news = NotificationFeed.Items.Last(n => n.Area == NotificationArea.Transport);
            Assert.That(news.Body, Does.Not.Contain("repair"), "no repair brings that road back");
        }

        [Test]
        public void AWreckedCarParkTakesNoCars()
        {
            City(farDepot: false, out _, out _);
            Entity park = Place("parking.surface", new float3(0, 0, 25), math.PI);
            Step(m_World);
            long key = (long)PersistentIds.Of(Em, park);
            TransportSystem transport = TransportSystem.Of(m_World);
            Assert.That(transport.Parking.Supply.ByKey(key).Closed, Is.False);
            DisasterDamage.Hit(Em, park, 900, DisasterHazard.Shaking, 1);
            Assert.That(transport.Parking.Supply.ByKey(key).Closed, Is.True);
            TransportEditor.Touch(Em);
            Step(m_World);
            Assert.That(transport.Parking.Supply.ByKey(key).Closed, Is.True, "after a rebuild too");
            DisasterDamage.Restore(Em, park, DisasterDamage.City.Records.Single(), 2027);
            Assert.That(transport.Parking.Supply.ByKey(key).Closed, Is.False);
        }

        [Test]
        public void AWreckedLandmarkDrawsNobodyAndLetsNoShops()
        {
            var files = new Dictionary<string, string>
            {
                ["assets/hall/asset.toml"] = "id = \"hall\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 40\ndepth_m = 40\nheight_m = 30\n[attraction]\npoints = 50\n",
                ["assets/hall/model.glb"] = "x",
            };
            m_Package = ModPackage.FromMemory("id = \"test.wreck\"\nname = \"w\"\nversion = \"1.0.0\"\n", files);
            AssetCatalog.Current = AssetCatalog.Build(new[] { m_Package }, new List<string>());
            PlacedAssets.Place(Em, AssetCatalog.Current.Find("test.wreck/hall").Key, new float2(0f, 300f), 0f);
            using EntityQuery q = Em.CreateEntityQuery(typeof(PlacedAsset));
            Entity hall = q.GetSingletonEntity();
            Em.AddBuffer<CommerceUnit>(hall).Add(new CommerceUnit { SiteId = 77, FirmId = -1, FloorAreaM2 = 200 });
            int id = Em.GetComponentData<PlacedAsset>(hall).Id;
            bool Visited() => TourismSystem.Attractions(Em).Any(a => a.Id == id);
            bool Let() => AssetCommerceUnits.TryFindUnit(Em, "commercial", 0, 50, new MapPoint(0, 300), out _, out _);
            Assert.That(Let(), Is.True);
            Assert.That(Visited(), Is.True);

            DisasterDamage.Hit(Em, hall, 900, DisasterHazard.Shaking, 1);
            Assert.That(WreckedAssets.Ids(Em), Is.EquivalentTo(new[] { id }));
            Assert.That(Visited(), Is.False);
            Assert.That(Let(), Is.False);
            Assert.That(AssetCommerceUnits.TryGetUnit(Em, 77, out _), Is.False, "and no rent is paid");

            DisasterDamage.Restore(Em, hall, DisasterDamage.City.Records.Single(), 2027);
            Assert.That(WreckedAssets.Ids(Em), Is.Null);
            Assert.That(Visited(), Is.True);
            Assert.That(Let(), Is.True, "all back after the repair");
        }
    }
}
