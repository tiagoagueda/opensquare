using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Saving;
using OpenSquare.Simulation;
using OpenSquare.Simulation.People;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The <c>people.households</c> save section on its own: households, their
    /// people, and everything waiting for them come back from a save, and the
    /// loaded city goes on exactly as the original.
    /// </summary>
    public class HouseholdSaveTests
    {
        static readonly SaveSection[] Sections = { new HouseholdSaveSection() };
        static readonly long Monday = GameCalendar.ToMilliseconds(2026, 2, 16);

        readonly List<World> m_Worlds = new List<World>();

        [SetUp]
        public void SetUp()
        {
            CommandQueue.Clear();
            CityMarkets.Reset();
            PeopleEconomy.Disconnect();
        }

        [TearDown]
        public void TearDown()
        {
            CommandQueue.Clear();
            CityMarkets.Reset();
            PeopleEconomy.Disconnect();
            foreach (World w in m_Worlds) w.Dispose();
            m_Worlds.Clear();
        }

        World NewWorld()
        {
            var world = new World("Household save test " + m_Worlds.Count);
            m_Worlds.Add(world);
            world.CreateSystem<SimClockSystem>();
            return world;
        }

        /// <summary>Runs the people systems and the clock for one tick, in tick order.</summary>
        static void Tick(World w)
        {
            w.GetOrCreateSystem<PeopleCalendarSystem>().Update(w.Unmanaged);
            w.GetOrCreateSystemManaged<LifeCycleSystem>().Update();
            w.GetOrCreateSystemManaged<HouseholdMonthSystem>().Update();
            w.GetOrCreateSystemManaged<DayPlanSystem>().Update();
            w.GetOrCreateSystemManaged<PopulationStatsSystem>().Update();
            w.GetOrCreateSystem<TripDispatchSystem>().Update(w.Unmanaged);
            w.GetOrCreateSystem<TripStandInSystem>().Update(w.Unmanaged);
            w.GetOrCreateSystem<TripOutcomeSystem>().Update(w.Unmanaged);
            w.GetOrCreateSystem<SimClockSystem>().Update(w.Unmanaged);
        }

        static void SetClock(World w, long calendarMs)
        {
            using EntityQuery q = w.EntityManager.CreateEntityQuery(typeof(SimClock));
            Entity e = q.GetSingletonEntity();
            w.EntityManager.SetComponentData(e, SimClock.Create(q.GetSingleton<SimClock>().WorldSeed, calendarMs, CalendarPace.DayPerHour));
        }

        /// <summary>Puts the clock just before <paramref name="ms"/> and ticks across it, so the next tick's systems see the new day.</summary>
        static void CrossInto(World w, long ms)
        {
            SetClock(w, ms - 400);
            Tick(w);
        }

        static Entity People(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(PeopleSingleton));
            return q.GetSingletonEntity();
        }

        static void Settle(World w, int homes, int jobs, int households)
        {
            new AddStubHomesAndJobsCommand(homes, jobs).Apply(w.EntityManager, 0);
            PeopleWorld.Ensure(w.EntityManager);
            var settle = new SettleHouseholdsCommand(households);
            settle.Apply(w.EntityManager, 0);
            Assert.That(settle.HouseholdsSettled, Is.EqualTo(households));
        }

        static List<SaveChunk> Save(World w)
        {
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(w.EntityManager, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            return chunks;
        }

        static void Load(World w, List<SaveChunk> chunks)
        {
            var warnings = new List<string>();
            WorldSaver.Restore(w.EntityManager, chunks, Sections, warnings);
            Assert.That(warnings, Is.Empty);
        }

        static void AssertSameBytes(List<SaveChunk> expected, List<SaveChunk> actual)
        {
            Assert.That(actual.Count, Is.EqualTo(expected.Count));
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.That(actual[i].Id, Is.EqualTo(expected[i].Id));
                Assert.That(actual[i].Data, Is.EqualTo(expected[i].Data), expected[i].Id);
            }
        }

        struct Saved
        {
            public ulong PersistentId;
            public Household Household;
            public Person[] Members;
        }

        static Dictionary<uint, Saved> Households(EntityManager em)
        {
            var all = new Dictionary<uint, Saved>();
            using EntityQuery q = em.CreateEntityQuery(typeof(Household), typeof(Person));
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                Household h = em.GetComponentData<Household>(e);
                all.Add(h.Id, new Saved
                {
                    PersistentId = PersistentIds.Of(em, e),
                    Household = h,
                    Members = em.GetBuffer<Person>(e, true).AsNativeArray().ToArray(),
                });
            }

            return all;
        }

        /// <summary>A trip with its household as a persistent id, so trips of two worlds compare.</summary>
        static (ulong household, TripRequest trip) Portable(EntityManager em, TripRequest t)
        {
            ulong id = PersistentIds.Of(em, t.Household);
            t.Household = Entity.Null;
            return (id, t);
        }

        static List<(ulong, TripRequest)> Schedule(EntityManager em)
        {
            var list = new List<(ulong, TripRequest)>();
            foreach (ScheduledTrip s in em.GetBuffer<ScheduledTrip>(People(em), true)) list.Add(Portable(em, s.Trip));
            return list;
        }

        static List<(ulong, TripRequest)> Requests(EntityManager em)
        {
            var list = new List<(ulong, TripRequest)>();
            foreach (TripRequest t in em.GetBuffer<TripRequest>(People(em), true)) list.Add(Portable(em, t));
            return list;
        }

        static int[] OpenJobs()
        {
            var open = new int[4];
            for (int s = 0; s < 4; s++) open[s] = CityMarkets.Jobs.OpenJobs((SkillLevel)s);
            return open;
        }

        /// <summary>The afternoon and the next morning, played the same way on any world.</summary>
        static void PlayOn(World w)
        {
            SetClock(w, Monday + 18 * GameCalendar.MsPerHour);
            Tick(w);
            CrossInto(w, Monday + GameCalendar.MsPerDay);
            Tick(w);
            SetClock(w, Monday + GameCalendar.MsPerDay + 9 * GameCalendar.MsPerHour);
            Tick(w);
        }

        [Test]
        public void HouseholdsPeopleAndTheirPlansComeBack()
        {
            World a = NewWorld();
            EntityManager ea = a.EntityManager;
            Settle(a, 300, 200, 80);
            CrossInto(a, Monday);
            Tick(a); // every household plans its Monday

            // Traffic has taken over: the morning's trips wait in the request buffer for it.
            Entity people = People(ea);
            TripExchange exchange = ea.GetComponentData<TripExchange>(people);
            exchange.ExternalTraffic = 1;
            ea.SetComponentData(people, exchange);
            SetClock(a, Monday + 9 * GameCalendar.MsPerHour);
            Tick(a);
            Assert.That(ea.GetBuffer<TripRequest>(people).Length, Is.GreaterThan(10));

            // A trip traffic finished that the people model has not read yet.
            TripRequest finished = ea.GetBuffer<TripRequest>(people)[0];
            ea.GetBuffer<TripOutcome>(people).Add(new TripOutcome
            {
                TripId = finished.TripId, Household = finished.Household, HouseholdId = finished.HouseholdId,
                PersonId = finished.PersonId, Purpose = finished.Purpose, Mode = TravelMode.Bike, TravelSeconds = 900, Arrived = 1,
            });

            // A household with trips still to make leaves the city: its trips stay planned, and are dropped when due.
            exchange = ea.GetComponentData<TripExchange>(people);
            DynamicBuffer<ScheduledTrip> planned = ea.GetBuffer<ScheduledTrip>(people);
            Entity leaving = Entity.Null;
            for (int i = exchange.Cursor; i < planned.Length && leaving == Entity.Null; i++)
            {
                if (planned[i].Trip.Household != finished.Household) leaving = planned[i].Trip.Household;
            }

            Assert.That(leaving, Is.Not.EqualTo(Entity.Null));
            int settled = Households(ea).Count;
            HouseholdOps.Remove(ea, leaving);

            Dictionary<uint, Saved> households = Households(ea);
            List<(ulong, TripRequest)> schedule = Schedule(ea);
            List<(ulong, TripRequest)> requests = Requests(ea);
            TripOutcome[] outcomes = ea.GetBuffer<TripOutcome>(people, true).AsNativeArray().ToArray();
            PopulationStats stats = ea.GetComponentData<PopulationStats>(people);
            PeopleIds ids = ea.GetComponentData<PeopleIds>(people);
            int vacant = CityMarkets.Housing.VacantHomes;
            int[] open = OpenJobs();
            Assert.That(schedule.Exists(t => t.Item1 == 0), "some planned trips belong to the household that left");
            Assert.That(households.Count, Is.EqualTo(settled - 1));

            List<SaveChunk> saved = Save(a);
            PlayOn(a);
            ulong expected = WorldSaver.StateHash(ea, Sections);
            Dictionary<uint, Saved> playedHouseholds = Households(ea);
            List<(ulong, TripRequest)> playedSchedule = Schedule(ea);
            List<(ulong, TripRequest)> playedRequests = Requests(ea);
            TripExchange playedExchange = ea.GetComponentData<TripExchange>(people);
            PopulationStats playedStats = ea.GetComponentData<PopulationStats>(people);
            PeopleIds playedIds = ea.GetComponentData<PeopleIds>(people);
            int playedVacant = CityMarkets.Housing.VacantHomes;
            int[] playedOpen = OpenJobs();

            // A new game starts with empty markets; the save brings back the homes and jobs taken.
            CityMarkets.Reset();
            World b = NewWorld();
            EntityManager eb = b.EntityManager;
            Load(b, saved);

            Dictionary<uint, Saved> loaded = Households(eb);
            Assert.That(loaded.Keys, Is.EquivalentTo(households.Keys));
            foreach (KeyValuePair<uint, Saved> h in households)
            {
                Assert.That(loaded[h.Key].PersistentId, Is.EqualTo(h.Value.PersistentId), "household " + h.Key);
                Assert.That(loaded[h.Key].Household, Is.EqualTo(h.Value.Household), "household " + h.Key);
                Assert.That(loaded[h.Key].Members, Is.EqualTo(h.Value.Members), "people of household " + h.Key);
            }

            Entity loadedPeople = People(eb);
            Assert.That(Schedule(eb), Is.EqualTo(schedule), "today's planned trips");
            Assert.That(Requests(eb), Is.EqualTo(requests), "trips handed to traffic");
            Assert.That(eb.GetBuffer<TripOutcome>(loadedPeople, true).Length, Is.EqualTo(outcomes.Length));
            TripOutcome outcome = eb.GetBuffer<TripOutcome>(loadedPeople, true)[0];
            Assert.That(eb.GetComponentData<Household>(outcome.Household).Id, Is.EqualTo(outcome.HouseholdId), "outcomes point at their household");
            Assert.That(eb.GetComponentData<TripExchange>(loadedPeople), Is.EqualTo(exchange));
            Assert.That(eb.GetComponentData<PopulationStats>(loadedPeople), Is.EqualTo(stats));
            Assert.That(eb.GetComponentData<PeopleIds>(loadedPeople), Is.EqualTo(ids));
            Assert.That(CityMarkets.Housing.VacantHomes, Is.EqualTo(vacant));
            Assert.That(OpenJobs(), Is.EqualTo(open));

            AssertSameBytes(saved, Save(b));

            PlayOn(b);

            // Part by part first, so a difference says where it is.
            Dictionary<uint, Saved> played = Households(eb);
            Assert.That(played.Keys, Is.EquivalentTo(playedHouseholds.Keys), "the same households after playing on");
            foreach (KeyValuePair<uint, Saved> h in playedHouseholds)
            {
                Assert.That(played[h.Key].Household, Is.EqualTo(h.Value.Household), "household " + h.Key + " after playing on");
                Assert.That(played[h.Key].Members, Is.EqualTo(h.Value.Members), "people of household " + h.Key + " after playing on");
            }

            Entity playedPeople = People(eb);
            Assert.That(Schedule(eb), Is.EqualTo(playedSchedule), "planned trips after playing on");
            Assert.That(Requests(eb), Is.EqualTo(playedRequests), "trips handed to traffic after playing on");
            Assert.That(eb.GetComponentData<TripExchange>(playedPeople), Is.EqualTo(playedExchange), "trip exchange after playing on");
            Assert.That(eb.GetComponentData<PopulationStats>(playedPeople), Is.EqualTo(playedStats), "population stats after playing on");
            Assert.That(eb.GetComponentData<PeopleIds>(playedPeople), Is.EqualTo(playedIds), "id counters after playing on");
            Assert.That(CityMarkets.Housing.VacantHomes, Is.EqualTo(playedVacant), "vacant homes after playing on");
            Assert.That(OpenJobs(), Is.EqualTo(playedOpen), "open jobs after playing on");

            Assert.That(WorldSaver.StateHash(eb, Sections), Is.EqualTo(expected), "the loaded city went on exactly like the original");
        }

        [Test]
        public void JobLeaversTheEconomyHasNotHeardAboutComeBack()
        {
            World a = NewWorld();
            EntityManager ea = a.EntityManager;
            Settle(a, 300, 0, 40);
            HouseholdDirectory directory = PeopleEconomy.Connect(a);
            var seekers = new List<JobSeeker>();
            directory.GetJobSeekers(seekers);
            JobSeeker hired = seekers[0];
            directory.SetEmployment(hired.PersonId, 42, new MapPoint(1000, 200), 1500_00);

            // The worker's household leaves before the economy's next day.
            using (EntityQuery q = ea.CreateEntityQuery(typeof(Household), typeof(Person)))
            {
                foreach (Entity e in q.ToEntityArray(Allocator.Temp))
                {
                    if (ea.GetComponentData<Household>(e).Id == (uint)hired.HouseholdId) HouseholdOps.Remove(ea, e);
                }
            }

            var before = new List<HouseholdView>();
            directory.GetHouseholds(before);
            List<SaveChunk> saved = Save(a);

            PeopleEconomy.Disconnect();
            CityMarkets.Reset();
            World b = NewWorld();
            Load(b, saved);
            AssertSameBytes(saved, Save(b));

            // The first tick connects the economy, which then hears about the leaver once.
            HouseholdDirectory loaded = PeopleEconomy.Connect(b);
            var after = new List<HouseholdView>();
            loaded.GetHouseholds(after);
            Assert.That(after.ConvertAll(h => h.Id), Is.EqualTo(before.ConvertAll(h => h.Id)), "the economy sees the same households");
            var leavers = new List<JobLeaver>();
            loaded.TakeLeavers(leavers);
            Assert.That(leavers.Exists(l => l.PersonId == hired.PersonId && l.FirmId == 42));
            leavers.Clear();
            loaded.TakeLeavers(leavers);
            Assert.That(leavers, Is.Empty);
        }

        [Test]
        public void ASaveFromBeforePeopleWereSavedOpensWithNobody()
        {
            World b = NewWorld();
            Settle(b, 100, 100, 20);
            Load(b, new List<SaveChunk>());

            using EntityQuery q = b.EntityManager.CreateEntityQuery(typeof(Household));
            Assert.That(q.CalculateEntityCount(), Is.Zero);
            Assert.That(b.EntityManager.GetComponentData<PeopleIds>(People(b.EntityManager)).NextHouseholdId, Is.EqualTo(1u));
            Assert.That(CityMarkets.Housing.VacantHomes, Is.Zero);
        }

        /// <summary>A town of one household that lost someone, judged last month, with numbers that are easy to find in the bytes.</summary>
        World AfterALoss(out uint id, out PopulationStats stats)
        {
            World a = NewWorld();
            EntityManager em = a.EntityManager;
            Settle(a, 10, 10, 1);
            using EntityQuery q = em.CreateEntityQuery(typeof(Household), typeof(Person));
            Entity e = q.GetSingletonEntity();
            Household h = em.GetComponentData<Household>(e);
            h.LostMember = true;
            h.MortgagePaymentCents = 0x5A17C3E9;
            em.SetComponentData(e, h);
            id = h.Id;
            stats = em.GetComponentData<PopulationStats>(People(em));
            stats.AverageHomeQuality = 0x6B2D91F3;
            stats.HomeQualityHouseholds = 0x7C3E82A5;
            em.SetComponentData(People(em), stats);
            return a;
        }

        /// <summary>Where a number stands in the bytes; there must be one such place.</summary>
        static int Find(byte[] data, int value)
        {
            byte[] bytes = System.BitConverter.GetBytes(value);
            int found = -1;
            for (int i = 0; i + 4 <= data.Length; i++)
            {
                if (data[i] != bytes[0] || data[i + 1] != bytes[1] || data[i + 2] != bytes[2] || data[i + 3] != bytes[3]) continue;
                Assert.That(found, Is.EqualTo(-1), "one place only");
                found = i;
            }

            Assert.That(found, Is.GreaterThanOrEqualTo(0));
            return found;
        }

        [Test]
        public void ALossAndTheHomesQualityComeBack()
        {
            World a = AfterALoss(out uint id, out PopulationStats stats);
            List<SaveChunk> chunks = Save(a);
            World b = NewWorld();
            Load(b, chunks);
            Assert.That(Households(b.EntityManager)[id].Household.LostMember, Is.True);
            Assert.That(b.EntityManager.GetComponentData<PopulationStats>(People(b.EntityManager)), Is.EqualTo(stats));
            AssertSameBytes(chunks, Save(b));
        }

        /// <summary>The nine settings at the start of the section, and the figures of people after them: how many, and the numbers (issue #1870).</summary>
        const int SettingsBytes = 9 * sizeof(int), FiguresBytes = (1 + PeopleFigures.Count) * sizeof(int);

        [Test]
        public void ACitysFiguresOfPeopleAreItsOwnForGood()
        {
            // Issue #1870: the figures are in the save, so a package with new ones never changes a running city.
            World a = NewWorld();
            Settle(a, 10, 10, 1);
            PeopleFigures nigeria = PeopleFigures.Default;
            nigeria.BuiltIn = 0;
            nigeria.Country = "NG";
            nigeria.LifeMen = 543;
            nigeria.NaturalChange = 210;
            nigeria.HomesLivedIn = 88;
            a.EntityManager.SetComponentData(People(a.EntityManager), nigeria);
            List<SaveChunk> chunks = Save(a);

            World b = NewWorld();
            Load(b, chunks);
            PeopleFigures read = b.EntityManager.GetComponentData<PeopleFigures>(People(b.EntityManager));
            Assert.That(read, Is.EqualTo(nigeria));
            Assert.That(read.Country, Is.EqualTo("NG"));
            AssertSameBytes(chunks, Save(b));

            // A damaged figure is put back; the others stay.
            byte[] broken = (byte[])chunks[0].Data.Clone();
            System.BitConverter.GetBytes(-7).CopyTo(broken, SettingsBytes + sizeof(int) * (1 + PeopleFigures.First));
            World c = NewWorld();
            Load(c, new List<SaveChunk> { new SaveChunk(chunks[0].Id, chunks[0].Version, broken) });
            read = c.EntityManager.GetComponentData<PeopleFigures>(People(c.EntityManager));
            Assert.That(read.LifeMen, Is.EqualTo(PeopleFigures.Default.LifeMen));
            Assert.That(read.NaturalChange, Is.EqualTo(210));
        }

        [Test]
        public void ASaveOfVersion9KeepsTheFiguresItWasPlayedWith()
        {
            World a = AfterALoss(out uint id, out PopulationStats stats);
            SaveChunk now = Save(a)[0];
            var old = new List<byte>(now.Data);
            old.RemoveRange(SettingsBytes, FiguresBytes);

            World b = NewWorld();
            PeopleFigures other = PeopleFigures.Default;
            other.BuiltIn = 0;
            other.LifeMen = 543;
            b.EntityManager.SetComponentData(PeopleWorld.Ensure(b.EntityManager), other); // what the game chose before it read the save
            Load(b, new List<SaveChunk> { new SaveChunk(now.Id, 9, old.ToArray()) });
            Entity people = People(b.EntityManager);
            Assert.That(b.EntityManager.GetComponentData<PeopleFigures>(people), Is.EqualTo(PeopleFigures.Default));
            Assert.That(b.EntityManager.GetComponentData<PopulationStats>(people), Is.EqualTo(stats), "the rest is where it was");
            Assert.That(Households(b.EntityManager)[id].Household.LostMember, Is.True);
        }

        [Test]
        public void ASaveOfVersion8IsReadWithoutThem()
        {
            // Version 9 added a byte after the mortgage's instalment and eight at the end of the statistics (issues #1865 and #1866).
            World a = AfterALoss(out uint id, out PopulationStats stats);
            SaveChunk now = Save(a)[0];
            var old = new List<byte>(now.Data);
            int loss = Find(now.Data, 0x5A17C3E9) + 4, quality = Find(now.Data, 0x6B2D91F3);
            Assert.That(quality, Is.LessThan(loss));
            Assert.That(now.Data[loss], Is.EqualTo(1));
            old.RemoveAt(loss);
            old.RemoveRange(quality, PopulationStats.HomeQualityFieldsBytes);
            old.RemoveRange(SettingsBytes, FiguresBytes); // version 10's figures of people (issue #1870)

            World b = NewWorld();
            Load(b, new List<SaveChunk> { new SaveChunk(now.Id, 8, old.ToArray()) });
            Saved read = Households(b.EntityManager)[id];
            Saved written = Households(a.EntityManager)[id];
            Assert.That(read.Household.LostMember, Is.False);
            Assert.That(read.Household.MortgagePaymentCents, Is.EqualTo(0x5A17C3E9));
            Assert.That(read.Household.CashCents, Is.EqualTo(written.Household.CashCents));
            Assert.That(read.Members.Length, Is.EqualTo(written.Members.Length));
            for (int i = 0; i < read.Members.Length; i++) Assert.That(read.Members[i].Id, Is.EqualTo(written.Members[i].Id));
            PopulationStats s = b.EntityManager.GetComponentData<PopulationStats>(People(b.EntityManager));
            Assert.That(s.HomeQuality, Is.EqualTo(PopulationStats.NeutralHomeQuality), "nobody has judged the town yet");
            stats.AverageHomeQuality = stats.HomeQualityHouseholds = 0;
            Assert.That(s, Is.EqualTo(stats), "every other number is where it was");
        }

        [Test]
        public void APanelCountAtNoonWritesNothingAndCountsAsTheDailyCount()
        {
            // #1016: opening the People panel or Statistics at noon used to recount into the
            // saved numbers on that machine only, and the game reported a desync.
            World a = NewWorld();
            EntityManager ea = a.EntityManager;
            Settle(a, 300, 200, 80);
            CrossInto(a, Monday);
            Tick(a);
            SetClock(a, Monday + 8 * GameCalendar.MsPerHour);
            Tick(a);
            SetClock(a, Monday + 12 * GameCalendar.MsPerHour);
            Tick(a);

            ulong before = WorldSaver.StateHash(ea, Sections);
            PopulationStats saved = ea.GetComponentData<PopulationStats>(People(ea));
            var pyramid = new AgePyramidBand[AgePyramidBand.Count];
            Assert.That(PopulationStatsSystem.Count(ea, out PopulationStats shown, pyramid), Is.True);
            Assert.That(shown.Residents, Is.GreaterThan(0));
            Assert.That(WorldSaver.StateHash(ea, Sections), Is.EqualTo(before), "a panel's count changes nothing that is saved");
            Assert.That(ea.GetComponentData<PopulationStats>(People(ea)), Is.EqualTo(saved));

            // The simulation's own recount (a command's) gives the same numbers.
            PopulationStatsSystem.RecountNow = true;
            a.GetOrCreateSystemManaged<PopulationStatsSystem>().Update();
            Assert.That(PopulationStatsSystem.RecountNow, Is.False);
            Assert.That(ea.GetComponentData<PopulationStats>(People(ea)), Is.EqualTo(shown));
            DynamicBuffer<AgePyramidBand> bands = ea.GetBuffer<AgePyramidBand>(People(ea), true);
            Assert.That(bands.Length, Is.EqualTo(pyramid.Length));
            for (int i = 0; i < bands.Length; i++)
            {
                Assert.That(pyramid[i].Male, Is.EqualTo(bands[i].Male));
                Assert.That(pyramid[i].Female, Is.EqualTo(bands[i].Female));
            }
        }
    }
}
