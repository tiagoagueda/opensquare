using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Festivities;
using OpenSquare.Core.People;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// City events in a world (issue #761): a Sunday market in the square draws the
    /// residents, shuts the street beside it for the time and is saved; the player
    /// switches it off or moves it. The rules alone are in CityEventsTests.
    /// </summary>
    public class CityEventSystemTests
    {
        static readonly int Sunday = (int)GameCalendar.DaysFromCivil(2026, 2, 15);

        World m_World;
        GameSetup m_Setup;
        ServiceRegistry m_Services;
        RegionCalendars m_Calendars;
        ServiceType m_Square, m_Park;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_Services = ServiceRegistry.Current;
            m_Calendars = RegionCalendars.Current;
            CityMarkets.Reset();
            PeopleEconomy.Disconnect();
            RestDays.Reset();

            var services = new ServiceRegistry();
            services.Register(new ServiceCategory("parks", "Parks"));
            services.Register(new ServiceCategory("police", "Police"));
            services.Register(m_Square = new ServiceType { Id = "parks.plaza", Name = "Town square", CategoryId = "parks", Capacity = 500, Holds = "square" });
            services.Register(m_Park = new ServiceType { Id = "parks.large", Name = "Town park", CategoryId = "parks", Capacity = 900, Holds = "park" });
            ServiceRegistry.Current = services;

            m_World = new World("City Events Test World");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Sunday * GameCalendar.MsPerDay));
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            GameSetup.Current = m_Setup;
            ServiceRegistry.Current = m_Services;
            RegionCalendars.Use(m_Calendars);
            CityMarkets.Reset();
            PeopleEconomy.Disconnect();
        }

        static void UseMarket(string more = "")
        {
            var errors = new List<string>();
            var all = new RegionCalendars();
            all.Add(RegionCalendar.Parse("core.festive", "w", "id = \"world\"\n[[event]]\nid = \"market\"\nname = \"Market\"\nkind = \"market\"\nday = \"main_rest\"\nstart = \"10:00\"\nhours = 4\nstay = 60\ndraw = 500\nplaces = [\"square\", \"park\"]\ncloses = 60\ncost = 100\n" + more, errors));
            Assert.That(errors, Is.Empty);
            RegionCalendars.Use(all);
            RegionCalendars.Force(string.Empty);
        }

        SimClock Clock(int day) => SimClock.Create(7, day * GameCalendar.MsPerDay);

        void People(int households)
        {
            new AddStubHomesAndJobsCommand(households, households).Apply(Em, 0);
            PeopleWorld.Ensure(Em);
            new SettleHouseholdsCommand(households).Apply(Em, 0);
        }

        int Place(ServiceType type, float x) => ServiceBuildings.Place(Em, type, 0, new float2(x, 40f), 0f, Sunday - 100);

        [Test]
        public void ASundayMarketDrawsResidentsThereAndBack()
        {
            UseMarket();
            People(100);
            int square = Place(m_Square, 0f);
            CityEventRecord r = CityEventSystem.RunDay(Em, Clock(Sunday)).Single();
            Assert.That(r.HostId, Is.EqualTo(square));
            Assert.That(r.Residents, Is.GreaterThan(20));
            Assert.That(r.Trips, Is.EqualTo(r.Residents), "a day an hour sends everyone");
            using EntityQuery q = Em.CreateEntityQuery(typeof(PeopleSingleton));
            List<TripRequest> trips = Em.GetBuffer<ScheduledTrip>(q.GetSingletonEntity()).AsNativeArray().Select(t => t.Trip).ToList();
            Assert.That(trips.Count, Is.EqualTo(r.Residents * 2));
            Assert.That(trips.Count(t => t.To.Id == square && t.Purpose == TripPurpose.Leisure), Is.EqualTo(r.Residents));
            Assert.That(trips.Select(t => t.DepartCalendarMs), Is.Ordered);

            Assert.That(CityEventSystem.RunDay(Em, Clock(Sunday)), Is.Empty, "a day is held once");
            Assert.That(CityEventSystem.RunDay(Em, Clock(Sunday + 1)), Is.Empty, "not on a Monday");
        }

        [Test]
        public void ThePlayerSwitchesItOffAndMovesIt()
        {
            UseMarket();
            People(20);
            int square = Place(m_Square, 0f), park = Place(m_Park, 500f);
            new SetCityEventHostCommand("market", park).Apply(Em, 0);
            Assert.That(CityEventSystem.RunDay(Em, Clock(Sunday)).Single().HostId, Is.EqualTo(park));

            var nowhere = new SetCityEventHostCommand("market", 999);
            nowhere.Apply(Em, 0);
            Assert.That(nowhere.Done, Is.False);
            Assert.That(nowhere.Reason, Is.Not.Null);
            Assert.That(CityEventSystem.Log(Em).HostOf("market"), Is.EqualTo(park));

            ServiceBuildings.Remove(Em, park);
            Assert.That(CityEventSystem.RunDay(Em, Clock(Sunday + 7)).Single().HostId, Is.EqualTo(square), "its place is gone: the game picks");

            new SetCityEventCommand("market", false).Apply(Em, 0);
            Assert.That(CityEventSystem.RunDay(Em, Clock(Sunday + 14)), Is.Empty);
            new SetCityEventCommand("market", true).Apply(Em, 0);
            Assert.That(CityEventSystem.RunDay(Em, Clock(Sunday + 21)), Is.Not.Empty);
        }

        [Test]
        public void ItsStreetsShutToVehiclesForTheTimeAndPeopleWalkThrough()
        {
            UseMarket();
            People(20);
            Place(m_Square, 0f);
            CrossSection section = RoadPresets.Get(RoadPresets.LocalStreet);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-40, 0, 0), new float3(40, 0, 0)), section, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-40, 0, 600), new float3(40, 0, 600)), section, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            Entity beside = RoadNetworkEditor.FindSegment(Em, float3.zero, 5f, out _);

            CityEventRecord r = CityEventSystem.RunDay(Em, Clock(Sunday)).Single();
            Assert.That(r.Roads, Is.EqualTo(new[] { PersistentIds.Of(Em, beside) }));
            long At(int hour, int minute) => Sunday * GameCalendar.MsPerDay + (hour * 60 + minute) * GameCalendar.MsPerMinute;
            uint version = RoadNetworkEditor.GetVersion(Em);
            Assert.That(CityEventSystem.UpdateStreets(Em, At(8, 59)), Is.False);
            Assert.That(RoadWorksSystem.Closures(Em), Is.Empty);
            Assert.That(CityEventSystem.UpdateStreets(Em, At(9, 0)), Is.True);
            Assert.That(RoadNetworkEditor.GetVersion(Em), Is.GreaterThan(version), "the lanes are laid again");

            Dictionary<Entity, bool[]> closed = RoadWorksSystem.Closures(Em);
            Assert.That(closed.Keys, Is.EqualTo(new[] { beside }));
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                Assert.That(closed[beside][i], Is.EqualTo(section.Lanes[i].Type == LaneType.Driving), section.Lanes[i].Type.ToString());
            }

            Assert.That(CityEventSystem.UpdateStreets(Em, At(14, 29)), Is.False);
            Assert.That(CityEventSystem.UpdateStreets(Em, At(14, 30)), Is.True);
            Assert.That(RoadWorksSystem.Closures(Em), Is.Empty);
        }

        [Test]
        public void WithoutThePoliceNearHalfTheCrowdStaysAway()
        {
            UseMarket();
            People(100);
            Place(m_Square, 0f);
            int all = CityEventSystem.RunDay(Em, Clock(Sunday)).Single().Residents;
            UseMarket("needs = [\"police\", \"clowns\"]\n");
            CityEventRecord r = CityEventSystem.RunDay(Em, Clock(Sunday + 7)).Single();
            Assert.That(r.Covered, Is.False, "the city has no police; a service no package has is not missed");
            Assert.That(r.Residents, Is.InRange(all / 2 - 1, all / 2 + 1));
        }

        [Test]
        public void TheLogComesBackFromASave()
        {
            UseMarket();
            People(20);
            Place(m_Square, 0f);
            CityEventSystem.RunDay(Em, Clock(Sunday));
            new SetCityEventCommand("market", false).Apply(Em, 0);
            var warnings = new List<string>();
            var sections = new SaveSection[] { new CityEventSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, warnings);
            CityEventSystem.Replace(Em, null);
            Assert.That(CityEventSystem.Log(Em).Events, Is.EqualTo(0));
            WorldSaver.Restore(Em, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty);
            CityEventLog log = CityEventSystem.Log(Em);
            Assert.That(log.Events, Is.EqualTo(1));
            Assert.That(log.IsOn("market"), Is.False);
            Assert.That(log.LastDay, Is.EqualTo(Sunday));
        }
    }
}
