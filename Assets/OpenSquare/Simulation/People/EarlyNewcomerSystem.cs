using OpenSquare.Core;
using OpenSquare.Core.People;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Simulation.People
{
    /// <summary>
    /// The first residents of a small town (issue #975): while it has fewer than
    /// <see cref="EarlyNewcomers.SmallTownResidents"/> residents, newcomers are looked for every day, the
    /// month's share cut into days (<see cref="EarlyNewcomers.DailyWanted"/>), because at the default pace a
    /// month is an hour of play and a new town would have no resident for its first hour. The monthly step
    /// leaves newcomers out meanwhile (<see cref="HouseholdMonthSystem"/>), so nothing is counted twice; from
    /// 500 residents on it does it, as before. Nothing is saved by it, and its draws come from the world seed
    /// and the day, so every machine of a shared game agrees. A newcomer judges the town by the last
    /// monthly step's average quality of life at its homes, as in a larger one, and by the neutral 50 until
    /// there is one (<see cref="PopulationStats.HomeQuality"/>, issue #1865).
    /// </summary>
    [UpdateInGroup(typeof(PeopleSystemGroup))]
    [UpdateAfter(typeof(HouseholdMonthSystem))]
    public partial class EarlyNewcomerSystem : SystemBase
    {
        /// <summary>Keeps the daily draws apart from the monthly ones of <see cref="HouseholdOps.Settle"/>.</summary>
        const long PeriodBase = 1L << 40;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewDay)
            {
                return;
            }

            CompleteDependency();
            RunDay(EntityManager, clock);
        }

        /// <summary>One day's newcomers of a small town; 0 when the town is past the phase. Public so tests and commands can run it.</summary>
        public static int RunDay(EntityManager em, SimClock clock)
        {
            Entity singleton = PeopleWorld.Ensure(em);
            PopulationStats stats = em.GetComponentData<PopulationStats>(singleton);
            if (!EarlyNewcomers.Applies(stats.Residents))
            {
                return 0;
            }

            int vacant = CityMarkets.Housing.VacantHomes;
            if (vacant <= 0)
            {
                if (SimTickRateManager.Log != null) Debug.Log($"OpenSquare early newcomers: day {clock.DayNumber}, {stats.Residents} residents, no vacant home");
                return 0;
            }

            PeopleSettings settings = em.GetComponentData<PeopleSettings>(singleton);
            HouseholdMonthSystem.NewcomerHouseholds(em, settings, vacant, out int monthlyShare, out int attraction);
            int today = (int)clock.DayNumber;
            int wanted = EarlyNewcomers.DailyWanted(monthlyShare, attraction, stats.Residents, vacant, clock.WorldSeed, today);
            int arrived = HouseholdOps.Settle(em, wanted, true, today, clock.WorldSeed, PeriodBase + today, out int arrivedHouseholds);
            if (SimTickRateManager.Log != null)
            {
                // With -osticklog, what each day of the phase found: why nobody came shows here (#975).
                Debug.Log($"OpenSquare early newcomers: day {today}, {stats.Residents} residents, {vacant} vacant homes, attraction {attraction}, month's share {monthlyShare}, wanted {wanted}, arrived {arrived} in {arrivedHouseholds} households");
            }

            if (arrived > 0)
            {
                stats = em.GetComponentData<PopulationStats>(singleton);
                stats.ArrivalsThisMonth += arrived;
                stats.ArrivalsThisYear += arrived;
                stats.HouseholdsArrivedThisMonth += arrivedHouseholds;
                em.SetComponentData(singleton, stats);
            }

            return arrived;
        }
    }
}
