using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using OpenSquare.Simulation.People;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>People who live by their country's figures (issue #1870): chosen as a game starts, and used by the daily step.</summary>
    public class PeopleCountryTests
    {
        static readonly int Today = (int)GameCalendar.DaysFromCivil(2026, 1, 1);

        PeopleCatalog m_Catalog;
        PeopleTable m_OfRuleset;
        GameSetup m_Setup;

        [SetUp]
        public void Tables()
        {
            m_Catalog = PeopleCatalog.Current;
            m_OfRuleset = PeopleCatalog.OfRuleset;
            m_Setup = GameSetup.Current;
            PeopleCatalog.OfRuleset = null;
            PeopleCatalog.Current = new PeopleCatalog();
            PeopleCatalog.Current.Read("test", @"
[world]
life_expectancy = { v = [710, 760] }
[NG]
life_expectancy = { v = [543, 549] }
births = { v = [85, 190, 230, 205, 130, 55, 20] }
[JP]
life_expectancy = { v = [819, 879] }
births = { v = [2, 16, 70, 97, 49, 11, 0] }
", null);
        }

        [TearDown]
        public void PutBack()
        {
            PeopleCatalog.Current = m_Catalog;
            PeopleCatalog.OfRuleset = m_OfRuleset;
            GameSetup.Current = m_Setup;
        }

        [Test]
        public void ANewGameTakesItsCountrysFiguresAndKeepsThem()
        {
            using var world = new World("People of a country");
            EntityManager em = world.EntityManager;
            PeopleFigures Now() => em.GetComponentData<PeopleFigures>(PeopleWorld.Ensure(em));
            Assert.That(Now(), Is.EqualTo(PeopleFigures.Default), "before any game");
            PeopleWorld.Begin(em, "NG");
            Assert.That(Now().LifeMen, Is.EqualTo(543));
            PeopleWorld.Begin(em, string.Empty);
            Assert.That(Now().LifeMen, Is.EqualTo(710), "an invented map has the world's");

            PeopleCatalog.OfRuleset = new PeopleTable();
            PeopleCatalog.OfRuleset.Set("life_expectancy", new[] { 650, 700 });
            PeopleWorld.Begin(em, "NG");
            PeopleFigures ruled = Now();
            Assert.That(new[] { ruled.LifeMen, ruled.Births25 }, Is.EqualTo(new[] { 650, 230 }));

            // Neither new tables nor a change of the regions shown touch a running city.
            PeopleCatalog.Current = new PeopleCatalog();
            GameSetup.Current = new GameSetup { Mode = GameMode.Sandbox, MapCountry = "JP" };
            new SetWorldRegionsCommand(null, true, false).Apply(em, 0);
            Core.Saving.GameRegions.Apply(null);
            Assert.That(Now(), Is.EqualTo(ruled));
        }

        [Test]
        public void ARulesetMaySetItsOwnFigures()
        {
            SimClock clock = SimClock.Create(1, GameCalendar.DefaultStartMs);
            using (Ruleset r = Ruleset.FromSource("a.mod", "return { id = \"x\", people = { life_expectancy = { 650, 700 }, religious = 40 } }", "r.lua", clock))
            {
                Assert.That(r.People.Get("life_expectancy"), Is.EqualTo(new[] { 650, 700 }));
                Assert.That(r.People.Get("religious"), Is.EqualTo(new[] { 40 }));
                Assert.That(r.People.Get("births"), Is.Null);
            }

            using (Ruleset r = Ruleset.FromSource("a.mod", "return { id = \"x\" }", "r.lua", clock)) Assert.That(r.People, Is.Null);
            foreach (string bad in new[] { "lifespan = 80", "life_expectancy = { 65, 70 }", "life_expectancy = { 650 }", "religious = 40.5", "religious = \"many\"" })
            {
                Assert.Throws<ScriptException>(() => Ruleset.FromSource("a.mod", "return { id = \"x\", people = { " + bad + " } }", "r.lua", clock), bad);
            }
        }

        /// <summary>Of this many babies, how many die before their first birthday.</summary>
        static int InfantDeaths(in PeopleFigures figures, int babies)
        {
            using var world = new World("Infants");
            EntityManager em = world.EntityManager;
            DynamicBuffer<Person> members = em.AddBuffer<Person>(em.CreateEntity());
            for (uint i = 1; i <= babies; i++) members.Add(new Person { Id = i, BirthDay = Today, Sex = i % 2 == 0 ? Sex.Male : Sex.Female, Role = HouseholdRole.Child, Health = 90, JobId = -1 });
            var household = new Household { Id = 1 };
            using var events = new NativeQueue<LifeEvent>(Allocator.TempJob);
            for (int day = 1; day < 365; day++) LifeCycle.StepDay(ref household, members, Today + day, 7u, PeopleSettings.Default, figures, 1000, events.AsParallelWriter());
            return babies - members.Length;
        }

        [Test]
        public void TheDailyStepDiesByTheCountrysTable()
        {
            // About 85 in a thousand at 54.6 years, about 4 at 84.9; today's rules have 3 everywhere.
            Assert.That(InfantDeaths(PeopleCatalog.Current.For("NG"), 1000), Is.InRange(50, 120));
            Assert.That(InfantDeaths(PeopleCatalog.Current.For("JP"), 1000), Is.InRange(0, 12));
            Assert.That(InfantDeaths(PeopleFigures.Default, 1000), Is.InRange(0, 12));
        }

        [Test]
        public void AGeneratedTownHasItsCountrysBirths()
        {
            using var world = new World("Births");
            EntityManager em = world.EntityManager;
            foreach (string country in new[] { "NG", "JP" })
            {
                PeopleFigures figures = PeopleCatalog.Current.For(country);
                var towns = new System.Collections.Generic.List<Entity>();
                var people = new System.Collections.Generic.List<Person>();
                long expected = 0, given = 0;
                for (uint id = 1; id <= 3000; id++)
                {
                    var random = SimRandom.ForKey(1u, HouseholdGenerator.StreamId, 0, id);
                    HouseholdGenerator.Generate(id, Today, false, PeopleSettings.Default, ref random, people);
                    Entity e = em.CreateEntity();
                    DynamicBuffer<Person> members = em.AddBuffer<Person>(e);
                    foreach (Person p in people) members.Add(p);
                    towns.Add(e);
                    Demography.AddBirthBalance(members, Today, figures, ref expected, ref given);
                }

                int balance = BirthRates.BalancePermille(expected, given);
                double births = 0, national = 0;
                foreach (Entity e in towns)
                {
                    DynamicBuffer<Person> members = em.GetBuffer<Person>(e);
                    bool partner = false;
                    int children = 0;
                    for (int i = 0; i < members.Length; i++)
                    {
                        partner |= members[i].Role == HouseholdRole.Partner;
                        if (members[i].Role == HouseholdRole.Child && Demography.AgeOn(members[i].BirthDay, Today) < Demography.AdultAge) children++;
                    }

                    for (int i = 0; i < members.Length; i++)
                    {
                        Person p = members[i];
                        if (p.Sex != Sex.Female) continue;
                        int age = Demography.AgeOn(p.BirthDay, Today);
                        national += BirthRates.Daily(figures, age);
                        if (p.Role == HouseholdRole.Head || p.Role == HouseholdRole.Partner) births += Demography.BirthThreshold(age, partner, children, 100, figures, balance);
                    }
                }

                Assert.That(births, Is.EqualTo(national).Within(national * 0.05), country);
            }
        }

        [Test]
        public void ACityOfBeforeHasTheBirthsAndDeathsItHad()
        {
            var p = new Person { Sex = Sex.Female, Health = 70 };
            PeopleFigures old = PeopleFigures.Default;
            old.LifeWomen = 500; // nothing in the figures matters while they are the built-in ones
            Assert.That(Demography.DeathThreshold(p, 60, 100, old), Is.EqualTo(Demography.DeathThreshold(p, 60, 100)));
            Assert.That(Demography.BirthThreshold(30, true, 2, 100, old, 1700), Is.EqualTo(Demography.BirthThreshold(30, true, 2, 100)));
        }
    }
}
