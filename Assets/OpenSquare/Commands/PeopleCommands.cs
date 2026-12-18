using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.People;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Adds homes and jobs to the stand-in housing and job markets. The flats
    /// are only offered while the city has no zoned homes (they are the
    /// zoned market's fallback); jobs only while firms do not provide them
    /// (<see cref="CityMarkets"/>). Also shelter beds for the homeless
    /// (issue #268) while services do not provide shelters. A developer command.
    /// </summary>
    public sealed class AddStubHomesAndJobsCommand : ISimCommand
    {
        public readonly int Homes;
        public readonly int Jobs;

        /// <summary>Shelter beds to add (<see cref="StubShelters"/>).</summary>
        public readonly int ShelterBeds;

        /// <summary>False if zoning provides homes or jobs and the stubs were not used.</summary>
        public bool Applied { get; private set; }

        public AddStubHomesAndJobsCommand(int homes, int jobs, int shelterBeds = 0)
        {
            Homes = homes;
            Jobs = jobs;
            ShelterBeds = shelterBeds;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            // The stand-in flats are the zoned market's fallback: offered only while the city has no zoned homes.
            StubHousingMarket stub = CityMarkets.StubHousing;
            bool homes = stub != null;
            bool jobs = CityMarkets.Jobs is StubJobMarket;
            if (homes && Homes > 0) stub.AddHomes(Homes);
            if (jobs && Jobs > 0) ((StubJobMarket)CityMarkets.Jobs).AddJobs(Jobs);
            bool shelters = CityMarkets.Shelters is StubShelters;
            if (shelters && ShelterBeds > 0) ((StubShelters)CityMarkets.Shelters).AddBeds(ShelterBeds);
            Applied = homes || jobs || (shelters && ShelterBeds > 0);
        }
    }

    /// <summary>
    /// Settles households with a resident's profile (a spread-out age
    /// structure, as a census would show) in vacant homes. A developer command
    /// until imported maps bring their population from census data.
    /// </summary>
    public sealed class SettleHouseholdsCommand : ISimCommand
    {
        public readonly int Households;

        public int PeopleSettled { get; private set; }
        public int HouseholdsSettled { get; private set; }

        public SettleHouseholdsCommand(int households)
        {
            Households = households;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            using EntityQuery query = entityManager.CreateEntityQuery(typeof(SimClock));
            if (!query.TryGetSingleton(out SimClock clock))
            {
                return;
            }

            PeopleSettled = HouseholdOps.Settle(entityManager, Households, false, (int)clock.DayNumber, clock.WorldSeed, (long)tick, out int households);
            HouseholdsSettled = households;
            PopulationStatsSystem.RecountNow = true;
        }
    }

    /// <summary>
    /// The fill cheat (issue #879, <see cref="Cheats.FillBuildings"/>): the
    /// buildings within <see cref="Radius"/> of <see cref="Centre"/> fill at
    /// once. Every vacant home there gets a household of newcomers, as the
    /// city's growth would bring them, whatever the rent. Then the open posts
    /// of the workplaces there (firms, public services) are taken: by the
    /// city's job seekers first, nearest first whatever the commute, and while
    /// posts stay open and homes are free elsewhere, by newcomers settled in
    /// the free homes nearest. They are ordinary people: they age, move, work
    /// and vote like the rest. Refused without the cheat; the scenario editor may.
    /// The second constructor fills a dragged rectangle instead of a disc (the area
    /// version, <see cref="FillArea"/>): the same rules, over the buildings inside it.
    /// </summary>
    public sealed class FillBuildingsCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>Stream for the households it brings, apart from newcomers' and the census's.</summary>
        public const uint StreamId = 0x50454F06u;

        /// <summary>The largest area it fills at once: a district, metres.</summary>
        public const float MaxRadius = 2000f;

        /// <summary>Rounds of newcomers for the workplaces: each settles as many households as posts are open, then hires.</summary>
        const int WorkerRounds = 4;

        public readonly float3 Centre;
        public readonly float Radius;

        /// <summary>True for a dragged rectangle: <see cref="FromX"/>... are its corners and <see cref="Angle"/> its turn; <see cref="Centre"/> and <see cref="Radius"/> then hold its middle and half diagonal.</summary>
        public readonly bool IsRectangle;
        public readonly float FromX, FromZ, ToX, ToZ, Angle;

        public int HouseholdsSettled { get; private set; }
        public int PeopleSettled { get; private set; }
        public int Hired { get; private set; }

        /// <summary>Why nothing was done (untranslated), or null.</summary>
        public string Reason { get; private set; }

        public FillBuildingsCommand(float3 centre, float radius)
        {
            Centre = centre;
            Radius = radius;
        }

        /// <summary>Every building inside the rectangle dragged from (<paramref name="fromX"/>, <paramref name="fromZ"/>) to the opposite corner, turned by <paramref name="angleDegrees"/>.</summary>
        public FillBuildingsCommand(float fromX, float fromZ, float toX, float toZ, float angleDegrees)
        {
            FillArea area = FillArea.Rectangle(fromX, fromZ, toX, toZ, angleDegrees);
            IsRectangle = true;
            FromX = fromX;
            FromZ = fromZ;
            ToX = toX;
            ToZ = toZ;
            Angle = angleDegrees;
            Centre = new float3(area.CentreX, 0f, area.CentreZ);
            Radius = area.Reach;
        }

        /// <summary>The ground it covers: the rectangle, or the disc.</summary>
        FillArea Area() => IsRectangle ? FillArea.Rectangle(FromX, FromZ, ToX, ToZ, Angle) : FillArea.Disc(Centre.x, Centre.z, Radius);

        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Range("x", Centre.x, -1e6f, 1e6f), CommandLimits.Range("z", Centre.z, -1e6f, 1e6f),
            CommandLimits.Range("radius", Radius, 0f, MaxRadius),
            CommandLimits.Range("fromX", FromX, -1e6f, 1e6f), CommandLimits.Range("fromZ", FromZ, -1e6f, 1e6f),
            CommandLimits.Range("toX", ToX, -1e6f, 1e6f), CommandLimits.Range("toZ", ToZ, -1e6f, 1e6f),
            CommandLimits.Range("angle", Angle, -360f, 360f));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!GameSession.IsScenarioEditor && !(GameSetup.Current?.Has(Cheats.FillBuildings) ?? false))
            {
                Reason = Core.Localization.Translations.Mark("Filling buildings is a cheat: turn it on when starting the game.");
                return;
            }

            using EntityQuery query = entityManager.CreateEntityQuery(typeof(SimClock));
            if (!query.TryGetSingleton(out SimClock clock))
            {
                return;
            }

            ZonedHousingMarket market = HousingMarketSystem.Install(entityManager);
            market.Refresh(force: true);
            Entity singleton = PeopleWorld.Ensure(entityManager);
            PeopleSettings settings = entityManager.GetComponentData<PeopleSettings>(singleton);
            int today = (int)clock.DayNumber;
            var people = new List<Person>();
            int drawn = 0;

            Entity Bring(uint id, HomeOffer home)
            {
                Random random = SimRandom.ForKey(clock.WorldSeed, StreamId, (long)tick, ((ulong)id << 32) | (uint)drawn++);
                long wealth = HouseholdGenerator.Generate(id, today, true, settings, ref random, people);
                Entity settled = HouseholdOps.Spawn(entityManager, id, people, home, wealth, today, true, (ushort)people.Count, settings);
                Simulation.Zoning.HomeSalesOps.Settled(entityManager, settled, market, true);
                HouseholdsSettled++;
                PeopleSettled += people.Count;
                return settled;
            }

            // Every vacant home in the area, buildings in home number order.
            var buildings = new List<int>();
            market.HomeNumbers(buildings);
            FillArea area = Area();
            foreach (int homeId in buildings)
            {
                float2 at2 = market.Get(homeId).Position.xz;
                if (!area.Contains(at2.x, at2.y)) continue;
                while (market.TryMoveInto(homeId, out HomeOffer home)) Bring(HouseholdOps.NextHouseholdId(entityManager), home);
            }

            // The workplaces: the city's job seekers, then newcomers in the free homes nearest.
            EconomyWorld economy = EconomySession.Current;
            if (economy != null)
            {
                var at = new MapPoint((int)math.round(Centre.x), (int)math.round(Centre.z));
                long reach = (long)math.ceil(Radius);
                var open = new int[GoodDef.SkillCount];
                System.Func<MapPoint, bool> inside = IsRectangle ? pt => area.Contains(pt.X, pt.Z) : (System.Func<MapPoint, bool>)null;
                Hired += economy.StaffNow(at, reach, inside);
                for (int round = 0; round < WorkerRounds && economy.OpenPostsWithin(at, reach, open, inside) > 0; round++)
                {
                    int wanted = 0;
                    foreach (int n in open) wanted += n;
                    int brought = 0;
                    var search = new HomeSearch { MaxRentCents = int.MaxValue, NearPosition = Centre, HasNearPosition = true };
                    for (; brought < wanted; brought++)
                    {
                        // The id is taken before the search, as the market reserves the home for it; a failed search wastes one.
                        search.HouseholdId = HouseholdOps.NextHouseholdId(entityManager);
                        if (!market.TryMoveIn(search, out HomeOffer home)) break;
                        Bring(search.HouseholdId, home);
                    }

                    Hired += economy.StaffNow(at, reach, inside);
                    if (brought == 0) break;
                }
            }

            if (HouseholdsSettled == 0 && Hired == 0)
            {
                Reason = Core.Localization.Translations.Mark("No vacant homes or open posts here.");
            }

            PopulationStatsSystem.RecountNow = true;
        }
    }
}
