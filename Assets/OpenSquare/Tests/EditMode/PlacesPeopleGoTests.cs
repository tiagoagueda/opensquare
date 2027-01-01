using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Services;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The places a household is given (#1863): the city's own, a neighbouring town's or none, never a fixed point of the map.</summary>
    public class PlacesPeopleGoTests
    {
        const int Today = 20_000;

        ServiceRegistry m_Services;
        World m_World;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            EconomySession.Reset();
            m_Services = ServiceRegistry.Current;
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("education.primary", "Primary schools"));
            r.Register(new ServiceCategory("civic", "Civic buildings"));
            r.Register(new ServiceType
            {
                Id = "education.primary", CategoryId = "education.primary", Demand = ServiceDemand.PrimaryPupils, Capacity = 300, RangeMetres = 1000,
                Effects = { new ServiceEffect(ServiceEffects.School, 20) },
            });
            r.Register(new ServiceType
            {
                Id = "civic.library", CategoryId = "civic", Capacity = 5000, RangeMetres = 1000,
                Effects = { new ServiceEffect(ServiceEffects.Leisure, 30), new ServiceEffect(ServiceEffects.Learning, 5) },
            });
            ServiceRegistry.Current = r;
            m_World = new World("Places people go");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(1, GameCalendar.DefaultStartMs));
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            ServiceRegistry.Current = m_Services;
            EconomySession.Reset();
        }

        [Test]
        public void AnOpenSchoolIsNeverWorseThanNone()
        {
            var life = new ServiceCityLife(Em, new StubCityLife());
            var home = new float3(5000f, 0f, 5000f);
            PlaceRef none = life.SchoolFor(home, SchoolLevel.Primary, out int without);
            Assert.That(none.IsSet, Is.False, "no school and no way out of the map: no place, not one at a fixed point");
            Assert.That(without, Is.EqualTo(Schooling.StandInQuality));

            int school = ServiceBuildings.Place(Em, ServiceRegistry.Current.Find("education.primary"), 0, new float2(5100f, 5000f), 0f, Today);
            PlaceRef place = life.SchoolFor(home, SchoolLevel.Primary, out int with);
            Assert.That((place.Kind, place.Id), Is.EqualTo((PlaceKind.School, school)));
            Assert.That(with, Is.EqualTo(without), "20 points are fewer than a place outside gives");

            ServiceBuildings.Place(Em, ServiceRegistry.Current.Find("civic.library"), 0, new float2(4900f, 5000f), 0f, Today);
            life.SchoolFor(home, SchoolLevel.Primary, out int read);
            Assert.That(read, Is.EqualTo(with + 5), "a library near home helps");
        }

        [Test]
        public void WithNothingInReachThePlacesAreAtHome()
        {
            var life = new ServiceCityLife(Em, new StubCityLife());
            var home = new float3(-7000f, 0f, 3000f);
            PlaceRef shops = life.Shops(home), leisure = life.Leisure(home);
            Assert.That((shops.Id, leisure.Id), Is.EqualTo((TripDestinations.NoPlace, TripDestinations.NoPlace)));
            Assert.That(math.distance(shops.Position, home), Is.EqualTo(0f));
            Assert.That(math.distance(leisure.Position, home), Is.EqualTo(0f));

            int library = ServiceBuildings.Place(Em, ServiceRegistry.Current.Find("civic.library"), 0, new float2(-7000f, 3400f), 0f, Today);
            Assert.That(life.Leisure(home).Id, Is.EqualTo(library));
        }

        [Test]
        public void AShopNextDoorNotTheMiddleOfTheMapDecidesHowManyCars()
        {
            using var members = new NativeArray<Person>(2, Allocator.Temp) { [0] = new Person { Id = 1, BirthDay = Today - 40 * 366 }, [1] = new Person { Id = 2, BirthDay = Today - 41 * 366 } };
            int near = 0, far = 0;
            for (uint id = 1; id <= 300; id++)
            {
                var household = new Household { Id = id, HomePosition = new float3(9000f, 0f, 9000f), MonthlyIncomeCents = 2600_00 };
                household.Shops = new PlaceRef(PlaceKind.Shops, 4, new float3(9100f, 0f, 9000f));
                near += HouseholdOps.CarTarget(household, members, Today);
                household.Shops = new PlaceRef(PlaceKind.Shops, TripDestinations.NoPlace, household.HomePosition);
                far += HouseholdOps.CarTarget(household, members, Today);
            }

            Assert.That(near, Is.LessThan(far * 3 / 4), "no shop in reach is the country, however near the place at home is");
        }
    }
}
