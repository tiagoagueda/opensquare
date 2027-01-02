using NUnit.Framework;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.People;
using OpenSquare.Simulation.Chronicle;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The citizens' news and the running game's systems (issue #759); the rules are in <see cref="FeedNewsTests"/>.</summary>
    public class FeedNewsWorldTests
    {
        [Test]
        public void ASecondWorldThatGoesLeavesTheGamesNewsAlone()
        {
            World before = World.DefaultGameObjectInjectionWorld;
            using var game = new World("FeedNews game");
            try
            {
                World.DefaultGameObjectInjectionWorld = game;
                game.GetOrCreateSystemManaged<ChronicleSystem>();
                using (var replay = new World("FeedNews replay")) replay.GetOrCreateSystemManaged<ChronicleSystem>();

                LifeNews.Teller.Offer(new LifeNewsItem { Kind = LifeNewsKind.MovedIn, Day = 10, Key = 1, People = 3 }, 1);
                NotificationFeed.Clear();
                Assert.That(LifeNews.Teller.TryTell(1, 10, out _), Is.False, "another game's events are forgotten");
            }
            finally
            {
                World.DefaultGameObjectInjectionWorld = before;
                LifeNews.Teller.Reset();
            }
        }

        [Test]
        public void ADegreeSaysWhereAndWhetherTheyPassed()
        {
            const int Today = 200_000;
            using var world = new World("FeedNews students");
            EntityManager em = world.EntityManager;
            DynamicBuffer<Person> members = em.AddBuffer<Person>(em.CreateEntity());
            int birthDay = Today;
            while (Demography.AgeOn(birthDay, Today) < Demography.DegreeAge) birthDay--;
            for (uint i = 1; i <= 100; i++)
            {
                members.Add(new Person { Id = i, BirthDay = birthDay, Sex = Sex.Male, Activity = Activity.Student, Education = Education.Secondary });
            }

            var household = new Household { Id = 1, HomePosition = new float3(10f, 2f, 30f) };
            using var events = new NativeQueue<LifeEvent>(Allocator.TempJob);
            LifeCycle.StepDay(ref household, members, Today, 1, PeopleSettings.Default, PeopleFigures.Default, 1000, events.AsParallelWriter());

            int passed = 0, degrees = 0;
            foreach (Person p in members) degrees += p.Education == Education.Tertiary ? 1 : 0;
            while (events.TryDequeue(out LifeEvent e))
            {
                if (e.Kind != LifeEventKind.Graduated) continue;
                Assert.That(e.Home, Is.EqualTo(household.HomePosition));
                passed += e.Passed;
            }

            Assert.That(degrees, Is.GreaterThan(0));
            Assert.That(passed, Is.EqualTo(degrees));
        }
    }
}
