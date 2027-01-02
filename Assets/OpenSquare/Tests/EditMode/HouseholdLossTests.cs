using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Services;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Households after a death, a separation and a birth (issue #1866), and
    /// what newcomers judge a city with an economy by (issue #1865).
    /// </summary>
    public class HouseholdLossTests
    {
        World m_World;
        int m_Today;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Household loss test");
            CommandQueue.Clear();
            CityMarkets.Reset();
            PeopleEconomy.Disconnect();
            EconomySession.Reset();
            m_World.CreateSystem<SimClockSystem>();
            PeopleWorld.Ensure(Em);
            m_Today = HouseholdOps.Today(Em, 0);
            new AddStubHomesAndJobsCommand(200, 0).Apply(Em, 0);
        }

        [TearDown]
        public void TearDown()
        {
            CommandQueue.Clear();
            CityMarkets.Reset();
            PeopleEconomy.Disconnect();
            EconomySession.Reset();
            m_World.Dispose();
        }

        /// <summary>A person first counted in household <paramref name="family"/>.</summary>
        Person Member(uint family, ushort serial, int years, HouseholdRole role, Sex sex = Sex.Female) => new Person
        {
            Id = PersonIds.Make(family, serial),
            BirthDay = m_Today - years * 366,
            Role = role,
            Sex = sex,
            JobId = -1,
            Health = 90,
            Activity = years < Demography.AdultAge ? Activity.Pupil : Activity.Retired,
        };

        Entity Settle(uint id, int bedrooms, long cash, params Person[] people)
        {
            var search = new HomeSearch { HouseholdId = id, MinBedrooms = bedrooms, MaxRentCents = int.MaxValue };
            Assert.That(CityMarkets.Housing.TryMoveIn(search, out HomeOffer home), Is.True);
            Entity e = Em.CreateEntity(typeof(Household), typeof(Person));
            Em.SetComponentData(e, new Household
            {
                Id = id, HomeId = home.HomeId, HomePosition = home.Position, MonthlyRentCents = home.RentCents, MonthlyIncomeCents = 10_000_00, CashCents = cash,
            });
            DynamicBuffer<Person> members = Em.GetBuffer<Person>(e);
            foreach (Person p in people) members.Add(p);
            return e;
        }

        Household Of(Entity e) => Em.GetComponentData<Household>(e);
        PopulationStats Stats() => Em.GetComponentData<PopulationStats>(PeopleWorld.Ensure(Em));

        int Die(Entity e, params ulong[] people)
        {
            var dead = new List<PersonDeath>();
            foreach (ulong id in people) dead.Add(new PersonDeath { Household = e, PersonId = id });
            return HouseholdLosses.Die(Em, dead, m_Today);
        }

        /// <summary>Everyone's savings, and how many people there are.</summary>
        (long cash, int people) Total()
        {
            long cash = 0;
            int people = 0;
            using NativeArray<Entity> all = HouseholdOps.SortedHouseholds(Em, Allocator.Temp);
            foreach (Entity e in all)
            {
                cash += Of(e).CashCents;
                people += Em.GetBuffer<Person>(e, true).Length;
            }

            return (cash, people);
        }

        // ---------- After a death ----------

        [Test]
        public void ThePartnerHeadsTheHouseholdAfterTheHeadDies()
        {
            Person head = Member(1, 1, 45, HouseholdRole.Head, Sex.Male), partner = Member(1, 2, 44, HouseholdRole.Partner), child = Member(1, 3, 9, HouseholdRole.Child);
            Entity e = Settle(1, 2, 1_000_00, head, partner, child);
            Assert.That(Die(e, head.Id, head.Id), Is.EqualTo(1), "someone named twice dies once");
            DynamicBuffer<Person> left = Em.GetBuffer<Person>(e, true);
            Assert.That(left.Length, Is.EqualTo(2));
            Assert.That(left[0].Id, Is.EqualTo(partner.Id));
            Assert.That(left[0].Role, Is.EqualTo(HouseholdRole.Head));
            Assert.That(left[1].Role, Is.EqualTo(HouseholdRole.Child));
            Assert.That(Of(e).Kind, Is.EqualTo(HouseholdKind.SingleParent));
            Assert.That(Of(e).CashCents, Is.EqualTo(1_000_00));
            Assert.That(Stats().DeathsThisMonth, Is.EqualTo(1));
        }

        [Test]
        public void AGrownUpChildHeadsTheHouseholdWhenNoParentIsLeft()
        {
            Person parent = Member(1, 1, 60, HouseholdRole.Head), older = Member(1, 2, 25, HouseholdRole.Child), younger = Member(1, 3, 10, HouseholdRole.Child);
            Entity e = Settle(1, 2, 0, parent, younger, older);
            Die(e, parent.Id);
            DynamicBuffer<Person> left = Em.GetBuffer<Person>(e, true);
            Assert.That(left[0].Role, Is.EqualTo(HouseholdRole.Child));
            Assert.That(left[1].Role, Is.EqualTo(HouseholdRole.Head), "the sister of 25");
            Assert.That(Em.Exists(e), Is.True);
        }

        [Test]
        public void ChildrenLeftAloneGoToTheirFamilyWithWhatTheyOwn()
        {
            Person parent = Member(1, 1, 50, HouseholdRole.Head), small = Member(1, 3, 6, HouseholdRole.Child), smaller = Member(1, 4, 4, HouseholdRole.Child);
            Entity home = Settle(1, 3, 7_500_01, parent, small, smaller);
            Entity stranger = Settle(5, 4, 900_00, Member(5, 1, 40, HouseholdRole.Head));
            // The brother moved out years ago, to a small flat.
            Entity brother = Settle(9, 1, -200_00, Member(1, 2, 23, HouseholdRole.Head, Sex.Male));
            (long cash, int people) = Total();
            int vacant = CityMarkets.Housing.VacantHomes;

            Die(home, parent.Id);
            Assert.That(Em.Exists(home), Is.False, "nobody lives there alone at six");
            Assert.That(CityMarkets.Housing.VacantHomes, Is.EqualTo(vacant + 1));
            Assert.That(Em.GetBuffer<Person>(stranger, true).Length, Is.EqualTo(1));
            DynamicBuffer<Person> family = Em.GetBuffer<Person>(brother, true);
            Assert.That(family.Length, Is.EqualTo(3));
            Assert.That(family[1].Id, Is.EqualTo(small.Id));
            Assert.That(family[1].School.IsSet, Is.True, "a school near the new home");
            Assert.That(Of(brother).CashCents, Is.EqualTo(7_500_01 - 200_00));
            (long cashAfter, int peopleAfter) = Total();
            Assert.That(cashAfter, Is.EqualTo(cash), "no cent made or lost");
            Assert.That(peopleAfter, Is.EqualTo(people - 1));
            Assert.That(Stats().DeparturesThisMonth, Is.Zero);
        }

        [Test]
        public void WithoutFamilyAHouseholdWithRoomTakesThemIn()
        {
            Person parent = Member(1, 1, 50, HouseholdRole.Head), child = Member(1, 2, 6, HouseholdRole.Child);
            Entity home = Settle(1, 2, 100_00, parent, child);
            Entity full = Settle(2, 1, 0, Member(2, 1, 40, HouseholdRole.Head));
            Entity old = Settle(3, 4, 0, Member(3, 1, 80, HouseholdRole.Head));
            Entity indebted = Settle(4, 4, -1, Member(4, 1, 40, HouseholdRole.Head));
            Entity able = Settle(5, 4, 0, Member(5, 1, 40, HouseholdRole.Head));
            Die(home, parent.Id);
            foreach (Entity e in new[] { full, old, indebted }) Assert.That(Em.GetBuffer<Person>(e, true).Length, Is.EqualTo(1));
            Assert.That(Em.GetBuffer<Person>(able, true).Length, Is.EqualTo(2));
            Assert.That(Of(able).Kind, Is.EqualTo(HouseholdKind.SingleParent));
        }

        [Test]
        public void WithNobodyHereTheChildrenLeaveTheCityAndAreCounted()
        {
            Person parent = Member(1, 1, 50, HouseholdRole.Head);
            Entity home = Settle(1, 2, 100_00, parent, Member(1, 2, 6, HouseholdRole.Child), Member(1, 3, 8, HouseholdRole.Child));
            Die(home, parent.Id);
            Assert.That(Em.Exists(home), Is.False);
            Assert.That(Stats().DeparturesThisMonth, Is.EqualTo(2));
            Assert.That(Stats().HouseholdsLeftThisMonth, Is.EqualTo(1));
            Assert.That(CityMarkets.Housing.VacantHomes, Is.EqualTo(200));
        }

        [Test]
        public void EveryDeathOutsideTheLifeTableReachesDeathcareOnce()
        {
            DeathcareSystem deathcare = m_World.GetOrCreateSystemManaged<DeathcareSystem>();
            Person head = Member(1, 1, 45, HouseholdRole.Head), partner = Member(1, 2, 44, HouseholdRole.Partner), child = Member(1, 3, 20, HouseholdRole.Child);
            Entity e = Settle(1, 2, 0, head, partner, child);
            Die(e, head.Id);
            Assert.That(deathcare.Ledger.Stats.Deaths, Is.EqualTo(1));
            DisasterCasualties.Die(Em, new List<(Entity household, ulong person, float x, float z)> { (e, partner.Id, 10f, 20f) }, m_Today, tidy: false);
            Assert.That(deathcare.Ledger.Stats.Deaths, Is.EqualTo(2));
            Assert.That(Em.GetBuffer<Person>(e, true)[0].Role, Is.EqualTo(HouseholdRole.Child), "not settled before the last blow");
            DisasterCasualties.Tidy(Em);
            Assert.That(Em.GetBuffer<Person>(e, true)[0].Role, Is.EqualTo(HouseholdRole.Head));
            HouseholdLosses.Settle(Em, m_Today);
            Assert.That(deathcare.Ledger.Stats.Deaths, Is.EqualTo(2), "settling again tells nobody again");
            Assert.That(Stats().DeathsThisMonth, Is.EqualTo(2));
        }

        // ---------- Moving out, apart and together ----------

        static int Leave(Household h, DynamicBuffer<Person> members, int today, int seeds)
        {
            var all = new List<Person>();
            foreach (Person p in members) all.Add(p);
            int left = 0;
            for (int s = 1; s <= seeds; s++)
            {
                var movers = new List<HouseholdMonthSystem.Mover>();
                Random random = Random.CreateFromIndex((uint)s);
                HouseholdMonthSystem.LeaveHome(h, members, ref random, today, movers);
                left += movers.Count;
                bool adult = false;
                foreach (Person p in members) adult |= HouseholdRules.IsAdult(p, today);
                Assert.That(adult, Is.True, $"seed {s}: a grown-up stays");
                members.Clear();
                foreach (Person p in all) members.Add(p);
            }

            return left;
        }

        [Test]
        public void TheLastGrownUpNeverLeaves()
        {
            // A widowed partner of an older save, still a partner by role.
            Entity widowed = Settle(1, 2, 0, Member(1, 2, 40, HouseholdRole.Partner), Member(1, 3, 7, HouseholdRole.Child));
            Assert.That(Leave(Of(widowed), Em.GetBuffer<Person>(widowed), m_Today, 20_000), Is.Zero);
            Person heir = Member(2, 3, 31, HouseholdRole.Child);
            heir.Activity = Activity.Working;
            Entity alone = Settle(2, 1, 0, heir);
            Assert.That(Leave(Of(alone), Em.GetBuffer<Person>(alone), m_Today, 2_000), Is.Zero);
            // With a parent at home the same person does move out, and couples do part.
            Entity family = Settle(3, 2, 0, Member(3, 1, 60, HouseholdRole.Head), heir);
            Assert.That(Leave(Of(family), Em.GetBuffer<Person>(family), m_Today, 2_000), Is.GreaterThan(0));
            Entity couple = Settle(4, 2, 0, Member(4, 1, 40, HouseholdRole.Head), Member(4, 2, 40, HouseholdRole.Partner));
            Assert.That(Leave(Of(couple), Em.GetBuffer<Person>(couple), m_Today, 20_000), Is.GreaterThan(0));
        }

        [TestCase(10_000_01, 5_000_00)]
        [TestCase(-3_000_00, -1_500_00)]
        public void WhoSeparatesTakesHalfOfTheSavings(long cash, long half)
        {
            Entity stays = Settle(1, 2, cash, Member(1, 1, 40, HouseholdRole.Head));
            Person leaves = Member(1, 2, 40, HouseholdRole.Partner);
            leaves.MonthlyWageCents = 5_000_00;
            var ids = Em.GetComponentData<PeopleIds>(PeopleWorld.Ensure(Em));
            ids.NextHouseholdId = 50;
            Em.SetComponentData(PeopleWorld.Ensure(Em), ids);
            var movers = new List<HouseholdMonthSystem.Mover> { new HouseholdMonthSystem.Mover { Person = leaves, FromHousehold = 1, Separated = true } };
            Assert.That(HouseholdMonthSystem.SettleMovers(Em, movers, m_Today, Em.GetComponentData<PeopleSettings>(PeopleWorld.Ensure(Em))), Is.EqualTo(1));
            Assert.That(Of(stays).CashCents, Is.EqualTo(cash - half));
            Assert.That(Of(stays).Kind, Is.EqualTo(HouseholdKind.Single));
            Assert.That(Total(), Is.EqualTo((cash, 2)), "together they have what the couple had");
        }

        [Test]
        public void NobodyPairsUpInTheMonthOfALoss()
        {
            var all = new List<Entity>();
            for (uint i = 1; i <= 60; i++)
            {
                Entity e = Settle(i, 1, 100_00, Member(i, 1, 30, HouseholdRole.Head, i % 4 < 2 ? Sex.Female : Sex.Male));
                all.Add(e);
            }

            // Month by month, with the same draws: first as they are, then after a loss.
            for (int month = 0; month < 24; month++)
            {
                foreach (Entity e in all)
                {
                    Household h = Of(e);
                    h.LostMember = true;
                    Em.SetComponentData(e, h);
                }

                PairUp(month);
                foreach (Entity e in all)
                {
                    Assert.That(Em.GetBuffer<Person>(e, true).Length, Is.EqualTo(1), $"month {month}");
                    Assert.That(Of(e).LostMember, Is.False, "one month, not for ever");
                }
            }

            for (int month = 0; month < 24; month++) PairUp(month);
            int couples = 0;
            foreach (Entity e in all)
            {
                DynamicBuffer<Person> members = Em.GetBuffer<Person>(e, true);
                if (members.Length != 2) continue;
                couples++;
                Assert.That(members[0].Role, Is.EqualTo(HouseholdRole.Head));
                Assert.That(members[1].Role, Is.EqualTo(HouseholdRole.Partner));
            }

            Assert.That(couples, Is.GreaterThan(0));
        }

        void PairUp(int month)
        {
            using NativeArray<Entity> households = HouseholdOps.SortedHouseholds(Em, Allocator.Temp);
            HouseholdMonthSystem.PairUp(Em, households, new List<Entity>(), m_Today, 7u, month);
        }

        // ---------- Births and kinds ----------

        [Test]
        public void TenMonthsPassBetweenTwoBirths()
        {
            PeopleSettings settings = PeopleSettings.Default;
            settings.FertilityPercent = 400;
            settings.MortalityPercent = 0;
            using var events = new NativeQueue<LifeEvent>(Allocator.TempJob);
            int second = 0;
            for (uint id = 1; id <= 60; id++)
            {
                Entity e = Settle(id, 1, 0, Member(id, 1, 28, HouseholdRole.Head), Member(id, 2, 28, HouseholdRole.Partner, Sex.Male));
                Household h = Of(e);
                h.NextMemberSerial = 2;
                DynamicBuffer<Person> members = Em.GetBuffer<Person>(e);
                for (int day = 0; day < 1500; day++) LifeCycle.StepDay(ref h, members, m_Today + day, 7u, settings, PeopleFigures.Default, 1000, events.AsParallelWriter());
                var births = new List<int>();
                foreach (Person p in members)
                {
                    if (p.Role == HouseholdRole.Child) births.Add(p.BirthDay);
                }

                births.Sort();
                for (int i = 1; i < births.Count; i++)
                {
                    Assert.That(births[i] - births[i - 1], Is.GreaterThanOrEqualTo(Demography.DaysBetweenBirths), $"household {id}");
                    second++;
                }
            }

            Assert.That(second, Is.GreaterThan(5), "families do have a second child");
        }

        [Test]
        public void AGrownUpChildAtHomeIsStillTheirChild()
        {
            HouseholdKind Kind(params Person[] people)
            {
                using var members = new NativeArray<Person>(people, Allocator.Temp);
                return HouseholdRules.Classify(members, m_Today);
            }

            Person head = Member(1, 1, 45, HouseholdRole.Head), partner = Member(1, 2, 45, HouseholdRole.Partner);
            Person grown = Member(1, 3, 20, HouseholdRole.Child), lodger = Member(2, 1, 30, HouseholdRole.Other);
            Assert.That(Kind(head), Is.EqualTo(HouseholdKind.Single));
            Assert.That(Kind(head, partner), Is.EqualTo(HouseholdKind.Couple));
            Assert.That(Kind(head, partner, grown), Is.EqualTo(HouseholdKind.CoupleWithChildren));
            Assert.That(Kind(head, grown), Is.EqualTo(HouseholdKind.SingleParent));
            Assert.That(Kind(grown), Is.EqualTo(HouseholdKind.Single));
            Assert.That(Kind(head, lodger), Is.EqualTo(HouseholdKind.Other));
        }

        // ---------- What newcomers judge by (issue #1865) ----------

        [Test]
        public void TheEconomysVacanciesAreOpenJobs()
        {
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "parts", Name = "Parts", Cargo = CargoClass.General, WorldPriceCents = 100_00 });
            var works = new IndustryDef { Id = "works", Name = "Works" };
            works.Outputs.Add(new GoodRate(0, 1_000));
            catalog.Add(works);
            EconomySession.Prepare(catalog, new FixedFiscalRules());
            EconomyWorld economy = EconomySession.Start(42, GameCalendar.ToMilliseconds(2026, 1, 1), false);
            PeopleEconomy.Connect(m_World);
            Assert.That(HouseholdMonthSystem.OpenJobs(), Is.Zero);
            economy.Labour[(int)SkillLevel.Skilled].Vacancies = 7;
            economy.Labour[(int)SkillLevel.Basic].Vacancies = 5;
            Assert.That(CityMarkets.Jobs.OpenJobs(SkillLevel.Skilled), Is.EqualTo(7));
            Assert.That(HouseholdMonthSystem.OpenJobs(), Is.EqualTo(12));
        }

        [Test]
        public void TheHomesOwnQualityOfLifeDrawsNewcomers()
        {
            int Attraction()
            {
                HouseholdMonthSystem.NewcomerHouseholds(Em, Em.GetComponentData<PeopleSettings>(PeopleWorld.Ensure(Em)), 100, out _, out int attraction);
                return attraction;
            }

            void Judge(int quality, int households)
            {
                PopulationStats s = Stats();
                s.AverageHomeQuality = quality;
                s.HomeQualityHouseholds = households;
                Em.SetComponentData(PeopleWorld.Ensure(Em), s);
            }

            Judge(0, 0);
            int unjudged = Attraction();
            Judge(PopulationStats.NeutralHomeQuality, 10);
            Assert.That(Attraction(), Is.EqualTo(unjudged), "an ordinary town until someone lives there");
            Judge(65, 10);
            Assert.That(Attraction(), Is.EqualTo(unjudged + 15));
            Judge(35, 10);
            Assert.That(Attraction(), Is.EqualTo(unjudged - 15));
        }

        [Test]
        public void TheMonthlyStepRemembersTheHomesAverageQuality()
        {
            for (uint i = 1; i <= 5; i++) Settle(i, 1, 100_000_00, Member(i, 1, 70, HouseholdRole.Head));
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            HouseholdMonthSystem.RunMonth(Em, q.GetSingleton<SimClock>(), newcomers: false);
            PopulationStats s = Stats();
            Assert.That(s.HomeQualityHouseholds, Is.EqualTo(5));
            Assert.That(s.AverageHomeQuality, Is.EqualTo(CityMarkets.Life.QualityOfLife(float3.zero)));
            // The daily count keeps it.
            PopulationStatsSystem.RecountNow = true;
            m_World.GetOrCreateSystemManaged<PopulationStatsSystem>().Update();
            Assert.That(Stats().HomeQualityHouseholds, Is.EqualTo(5));
        }
    }
}
