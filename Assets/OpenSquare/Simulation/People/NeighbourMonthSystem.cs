using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.People;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Territory;
using Unity.Entities;

namespace OpenSquare.Simulation.People
{
    /// <summary>
    /// Once a calendar month, before the households decide (they compare the
    /// city with the neighbours, <see cref="NeighbourMigration"/>), the
    /// neighbouring municipalities move on a month (<see cref="NeighbourSet.AdvanceMonth"/>,
    /// issue #334). The governed city takes part in the region's average
    /// attractiveness with its residents and with what its own newcomers go by
    /// (issue #1865): its unemployment, last month's average quality of life at
    /// its homes, its open jobs and its job seekers. The
    /// neighbours are seeded from the map's territory the first time, and
    /// installed as <see cref="CityMarkets.Neighbours"/> for migration.
    /// </summary>
    [UpdateInGroup(typeof(PeopleSystemGroup))]
    [UpdateBefore(typeof(HouseholdMonthSystem))]
    public partial class NeighbourMonthSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewMonth || !MapSession.HasMap)
            {
                return;
            }

            int governedAttractiveness = -1, governedPopulation = 0;
            if (SystemAPI.TryGetSingleton(out PopulationStats stats) && stats.Residents > 0)
            {
                governedPopulation = stats.Residents;
                governedAttractiveness = NeighbourSet.Attraction(stats.UnemploymentPermille, stats.HomeQuality, HouseholdMonthSystem.OpenJobs(), stats.JobSeekers);
            }

            // The region's births and deaths are its country's (issue #1870).
            int natural = SystemAPI.TryGetSingleton(out PeopleFigures figures) ? figures.NaturalChange : PeopleFigures.Default.NaturalChange;
            Advance(clock, governedAttractiveness, governedPopulation, natural);
        }

        /// <summary>One month of the neighbours. Public so tests and commands can run it.</summary>
        public static void Advance(SimClock clock, int governedAttractiveness = -1, int governedPopulation = 0, int naturalPer10000 = NeighbourSet.NaturalGrowthPermillePerYear * 10)
        {
            TerrainMap map = MapSession.Current;
            if (map == null) return;
            NeighbourSet neighbours = NeighbourSession.For(map, map.Territory, clock.WorldSeed);
            neighbours.AdvanceMonth(clock.WorldSeed, GameCalendar.MonthNumber(clock.CalendarMs), governedAttractiveness, governedPopulation, naturalPer10000);
            CityMarkets.Neighbours = neighbours;
        }
    }
}
