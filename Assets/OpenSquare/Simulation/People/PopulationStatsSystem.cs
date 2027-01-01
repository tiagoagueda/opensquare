using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.People
{
    /// <summary>
    /// Recounts the population every calendar day (and when asked): residents,
    /// what they do, education, skills, religion, health, the age pyramid and
    /// household income. Counts are exact, person by person.
    /// </summary>
    [UpdateInGroup(typeof(PeopleSystemGroup))]
    [UpdateAfter(typeof(DayPlanSystem))]
    public partial class PopulationStatsSystem : SystemBase
    {
        EntityQuery m_Households;

        /// <summary>
        /// Set by commands and other simulation code, which run at the same tick
        /// on every machine, to recount before the next day. Internal so the
        /// interface cannot set it (#1016): a panel that wants today's numbers
        /// asks <see cref="Count"/>, which writes nothing.
        /// </summary>
        internal static bool RecountNow;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            RequireForUpdate<PeopleSingleton>();
            m_Households = GetEntityQuery(ComponentType.ReadOnly<Household>(), ComponentType.ReadOnly<Person>());
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewDay && !RecountNow)
            {
                return;
            }

            RecountNow = false;
            Entity singleton = SystemAPI.GetSingletonEntity<PeopleSingleton>();
            var totals = new NativeReference<PopulationStats>(Allocator.TempJob);
            var pyramid = new NativeArray<AgePyramidBand>(AgePyramidBand.Count, Allocator.TempJob);
            var incomes = new NativeList<int>(Allocator.TempJob);
            var sums = new NativeArray<long>(4, Allocator.TempJob);

            new CountJob
            {
                Today = (int)clock.DayNumber,
                Totals = totals,
                Pyramid = pyramid,
                Incomes = incomes,
                Sums = sums,
            }.Run(m_Households);

            PopulationStats s = totals.Value;
            Finish(ref s, (int)clock.DayNumber, incomes, sums, SystemAPI.GetComponent<PopulationStats>(singleton));
            SystemAPI.SetComponent(singleton, s);

            DynamicBuffer<AgePyramidBand> bands = SystemAPI.GetBuffer<AgePyramidBand>(singleton);
            bands.CopyFrom(pyramid);

            totals.Dispose();
            pyramid.Dispose();
            incomes.Dispose();
            sums.Dispose();
        }

        /// <summary>
        /// The population counted now, as the daily count would count it, for
        /// panels (#1016): it writes nothing, so opening a panel never changes
        /// what is saved or what the simulation reads. The month's and year's
        /// births, deaths and moves are the saved ones. Fills
        /// <paramref name="pyramid"/> (<see cref="AgePyramidBand.Count"/> long) when
        /// given. False when the world has no people yet.
        /// </summary>
        public static bool Count(EntityManager em, out PopulationStats stats, AgePyramidBand[] pyramid = null)
        {
            stats = default;
            using EntityQuery clocks = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            using EntityQuery people = em.CreateEntityQuery(ComponentType.ReadOnly<PeopleSingleton>(), ComponentType.ReadOnly<PopulationStats>());
            if (!clocks.TryGetSingleton(out SimClock clock) || !people.TryGetSingletonEntity<PeopleSingleton>(out Entity singleton))
            {
                return false;
            }

            int today = (int)clock.DayNumber;
            using EntityQuery households = em.CreateEntityQuery(ComponentType.ReadOnly<Household>(), ComponentType.ReadOnly<Person>());
            using NativeArray<Entity> entities = households.ToEntityArray(Allocator.Temp);
            var bands = new NativeArray<AgePyramidBand>(AgePyramidBand.Count, Allocator.Temp);
            var incomes = new NativeList<int>(entities.Length, Allocator.Temp);
            var sums = new NativeArray<long>(4, Allocator.Temp);
            PopulationStats s = default;
            foreach (Entity e in entities)
            {
                Add(today, ref s, bands, incomes, sums, em.GetComponentData<Household>(e), em.GetBuffer<Person>(e, isReadOnly: true));
            }

            Finish(ref s, today, incomes, sums, em.GetComponentData<PopulationStats>(singleton));
            stats = s;
            if (pyramid != null)
            {
                for (int i = 0; i < pyramid.Length && i < bands.Length; i++) pyramid[i] = bands[i];
            }

            bands.Dispose();
            incomes.Dispose();
            sums.Dispose();
            return true;
        }

        /// <summary>The averages and the median from the sums, and the event counters carried from the last count.</summary>
        static void Finish(ref PopulationStats s, int today, NativeList<int> incomes, NativeArray<long> sums, in PopulationStats old)
        {
            s.Day = today;
            s.AverageHealth = s.Residents > 0 ? (int)(sums[0] / s.Residents) : 0;
            s.AverageAgeTenths = s.Residents > 0 ? (int)(sums[1] * 10 / s.Residents) : 0;
            s.AverageSatisfaction = s.Households > 0 ? (int)(sums[2] / s.Households) : 0;
            int commuters = (int)(sums[3] >> 32);
            s.AverageCommuteMinutes = commuters > 0 ? (int)((sums[3] & 0xFFFFFFFFL) / commuters) : 0;
            incomes.Sort();
            s.MedianHouseholdIncomeCents = incomes.Length > 0 ? incomes[incomes.Length / 2] : 0;

            // Event counters live across recounts.
            s.BirthsThisMonth = old.BirthsThisMonth;
            s.DeathsThisMonth = old.DeathsThisMonth;
            s.ArrivalsThisMonth = old.ArrivalsThisMonth;
            s.DeparturesThisMonth = old.DeparturesThisMonth;
            s.BirthsThisYear = old.BirthsThisYear;
            s.DeathsThisYear = old.DeathsThisYear;
            s.ArrivalsThisYear = old.ArrivalsThisYear;
            s.DeparturesThisYear = old.DeparturesThisYear;
            s.HouseholdsArrivedThisMonth = old.HouseholdsArrivedThisMonth;
            s.HouseholdsLeftThisMonth = old.HouseholdsLeftThisMonth;

            // The monthly step's own average (issue #1865) too.
            s.AverageHomeQuality = old.AverageHomeQuality;
            s.HomeQualityHouseholds = old.HomeQualityHouseholds;
        }

        /// <summary>One household into the count: the daily job and <see cref="Count"/> share it, so both count alike.</summary>
        static void Add(int today, ref PopulationStats s, NativeArray<AgePyramidBand> pyramid, NativeList<int> incomes, NativeArray<long> sums,
            in Household household, in DynamicBuffer<Person> members)
        {
            s.Households++;
            if (household.IsHomeless) s.Homeless++;
            s.Cars += household.Cars;
            s.ElectricCars += household.ElectricCars;
            if (!household.IsHomeless && household.Cars == 0) s.CarFreeHouseholds++;
            incomes.Add(household.MonthlyIncomeCents);
            sums[2] += household.Satisfaction;
            bool commutes = false;

            for (int i = 0; i < members.Length; i++)
            {
                Person p = members[i];
                int age = Demography.AgeOn(p.BirthDay, today);
                s.Residents++;
                switch (p.Activity)
                {
                    case Activity.Infant: s.Infants++; break;
                    case Activity.Pupil: s.Pupils++; commutes = true; break;
                    case Activity.Student: s.Students++; commutes = true; break;
                    case Activity.Working: s.Workers++; commutes = true; break;
                    case Activity.JobSeeking: s.JobSeekers++; break;
                    case Activity.Retired: s.Retired++; break;
                }

                if (age >= Demography.AdultAge)
                {
                    s.Adults++;
                    switch (p.Education)
                    {
                        case Education.None: s.EducationNone++; break;
                        case Education.Basic: s.EducationBasic++; break;
                        case Education.Secondary: s.EducationSecondary++; break;
                        default: s.EducationTertiary++; break;
                    }
                }

                if (p.Activity == Activity.Working || p.Activity == Activity.JobSeeking)
                {
                    switch (p.Skill)
                    {
                        case SkillLevel.Basic: s.SkillBasic++; break;
                        case SkillLevel.Skilled: s.SkillSkilled++; break;
                        case SkillLevel.Professional: s.SkillProfessional++; break;
                        default: s.SkillExpert++; break;
                    }
                }

                if (p.IsReligious) s.Religious++;
                sums[0] += p.Health;
                sums[1] += age;

                int band = age / AgePyramidBand.Years;
                if (band >= AgePyramidBand.Count) band = AgePyramidBand.Count - 1;
                AgePyramidBand b = pyramid[band];
                if (p.Sex == Sex.Male) b.Male++;
                else b.Female++;
                pyramid[band] = b;
            }

            if (commutes && household.CommuteMinutes > 0)
            {
                sums[3] += (1L << 32) + household.CommuteMinutes;
            }
        }

        [BurstCompile]
        partial struct CountJob : IJobEntity
        {
            public int Today;
            public NativeReference<PopulationStats> Totals;
            public NativeArray<AgePyramidBand> Pyramid;
            public NativeList<int> Incomes;

            /// <summary>Health, age, satisfaction, and commuters (high 32 bits) with their minutes (low).</summary>
            public NativeArray<long> Sums;

            void Execute(in Household household, in DynamicBuffer<Person> members)
            {
                PopulationStats s = Totals.Value;
                Add(Today, ref s, Pyramid, Incomes, Sums, household, members);
                Totals.Value = s;
            }
        }
    }
}
