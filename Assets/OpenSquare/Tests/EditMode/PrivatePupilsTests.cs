using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Simulation;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Pupils of a private school take no place of the city's schools (issue #1869): not in the count, and they go to the firm.</summary>
    public class PrivatePupilsTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Private pupils test");
            CityMarkets.Reset();
            PeopleEconomy.Disconnect();
            EconomySession.Reset();
            m_World.CreateSystem<SimClockSystem>();
            PeopleWorld.Ensure(Em);
        }

        [TearDown]
        public void TearDown()
        {
            CityMarkets.Reset();
            PeopleEconomy.Disconnect();
            EconomySession.Prepare(null, null);
            EconomySession.Reset();
            m_World.Dispose();
        }

        Entity Family(uint id, float3 home, int today)
        {
            Entity e = Em.CreateEntity(typeof(Household), typeof(Person));
            Em.SetComponentData(e, new Household { Id = id, HomeId = (int)id, HomePosition = home, MonthlyIncomeCents = 10_000_00 });
            DynamicBuffer<Person> members = Em.GetBuffer<Person>(e);
            members.Add(new Person { Id = PersonIds.Make(id, 1), BirthDay = today - 40 * 366, Role = HouseholdRole.Head, JobId = -1, Health = 90, Activity = Activity.Retired });
            members.Add(new Person { Id = PersonIds.Make(id, 2), BirthDay = today - 9 * 366, Role = HouseholdRole.Child, JobId = -1, Health = 90, Activity = Activity.Pupil });
            members.Add(new Person { Id = PersonIds.Make(id, 3), BirthDay = today - 16 * 366, Role = HouseholdRole.Child, JobId = -1, Health = 90, Activity = Activity.Pupil });
            return e;
        }

        /// <summary>A world with one private school near the origin, teaching the pupils of one household.</summary>
        static Firm OpenSchool(int household)
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            c.Add(new GoodDef
            {
                Id = "tuition", Sector = GoodSector.Service, Cargo = CargoClass.None, Unit = "h", WorldPriceCents = 4_00,
                Private = new PrivateServiceDef { Effect = PrivateServices.School, Points = 80, Clients = PrivateClients.Pupils, MuPerClientDay = 100, FromIncomeMilli = 500, FullIncomeMilli = 800, MaxSharePermille = 1000 },
            });
            int tuition = c.Good("tuition").Index;
            var industry = new IndustryDef { Id = "school", Kind = IndustryKind.Service, LandUse = "commercial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 3, MinWorkers = 1, MaxWorkers = 50 };
            industry.Outputs.Add(new GoodRate(tuition, 25_000));
            c.Add(industry);
            long now = GameCalendar.ToMilliseconds(2026, 1, 1);
            EconomySession.Prepare(c, new FixedFiscalRules());
            EconomySession.Services.Households = new SyntheticHouseholds(200, new MapPoint(0, 0), 1500, 7);
            EconomySession.Services.Sites = new VirtualSites();
            EconomyWorld w = EconomySession.Start(7, now, false);
            ((VirtualSites)w.Services.Sites).TryFindSite("commercial", 0, 200, null, new MapPoint(100, 0), out FirmSite site);
            Firm school = w.Found(c.Industry("school"), site);
            for (int h = 0; h < 24 * 10; h++) w.Step(now += EconomyMath.MsPerHour);
            for (int d = 0; d < PrivateServices.EnrolledDays; d++) w.PrivateUse.Served(household, tuition);
            w.PrivateUse.CloseMonth();
            return school;
        }

        [Test]
        public void TheyAreNotCountedForTheCitysSchoolsAndGoToTheFirm()
        {
            int today = HouseholdOps.Today(Em, 0);
            const uint enrolled = 100_000, other = 100_001; // none of the synthetic ones
            Firm school = OpenSchool((int)enrolled);
            Entity paying = Family(enrolled, new float3(0f, 0f, 0f), today);
            Family(other, new float3(40f, 0f, 0f), today);

            int pupils = 0, primary = 0, secondary = 0, residents = 0;
            foreach (ServiceSite s in ServiceMonthSystem.Sites(Em))
            {
                pupils += s.Pupils;
                primary += s.PrimaryPupils;
                secondary += s.SecondaryPupils;
                residents += s.Residents;
            }

            Assert.That((pupils, primary, secondary), Is.EqualTo((2, 1, 1)), "only the other family's");
            Assert.That(residents, Is.EqualTo(6), "they still live here");

            Household h = Em.GetComponentData<Household>(paying);
            DynamicBuffer<Person> members = Em.GetBuffer<Person>(paying);
            HouseholdOps.UsePlaces(ref h, members, today);
            for (int i = 1; i < members.Length; i++)
            {
                Assert.That(members[i].School.Kind, Is.EqualTo(PlaceKind.School));
                Assert.That(members[i].School.Id, Is.EqualTo(-1 - school.Id), "below zero: never a city building's id");
            }
        }
    }
}
