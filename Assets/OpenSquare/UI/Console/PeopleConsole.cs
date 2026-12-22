using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Naming;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.People;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>The <c>people</c> console command: population figures, one household, and developer stand-ins for homes, jobs and residents.</summary>
    public static class PeopleConsole
    {
        public static void Register() => ConsoleCommands.Register(new ConsoleCommand
        {
            Name = "people",
            Usage = "[household <id> | stub <homes> <jobs> | shelter <beds> | settle <households>]",
            Help = "Shows the population, or one household; stub adds stand-in homes and jobs, shelter adds stand-in shelter beds for the homeless, settle moves households in.",
            Run = Run,
        });

        // After the console's own commands (SubsystemRegistration).
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();

        static string Run(string[] args)
        {
            string sub = args.Length > 0 ? args[0].ToLowerInvariant() : string.Empty;
            switch (sub)
            {
                case "stub":
                    if (args.Length < 3 || !TryInt(args[1], out int homes) || !TryInt(args[2], out int jobs))
                    {
                        return Translations.T("Use: people stub 500 400");
                    }

                    CommandQueue.Enqueue(new AddStubHomesAndJobsCommand(homes, jobs));
                    // TRANSLATORS: Console output in the people console. {0} is the homes; {1} is the jobs
                    return Translations.T("Stand-in homes to add: {0}. Stand-in jobs to add: {1}. They last until zoning builds real ones.", homes, jobs);

                case "shelter":
                    if (args.Length < 2 || !TryInt(args[1], out int beds))
                    {
                        return Translations.T("Use: people shelter 50");
                    }

                    CommandQueue.Enqueue(new AddStubHomesAndJobsCommand(0, 0, beds));
                    // TRANSLATORS: Console output in the people console. {0} is the count
                    return Translations.N(beds, "{0} shelter bed to add for the homeless. They last until services build real shelters.",
                        "{0} shelter beds to add for the homeless. They last until services build real shelters.");

                case "settle":
                    if (args.Length < 2 || !TryInt(args[1], out int households))
                    {
                        return Translations.T("Use: people settle 200");
                    }

                    CommandQueue.Enqueue(new SettleHouseholdsCommand(households));
                    // TRANSLATORS: Console output in the people console. {0} is the count
                    return Translations.N(households, "Up to {0} household will move into vacant homes.", "Up to {0} households will move into vacant homes.");

                case "household":
                    return args.Length < 2 || !uint.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id)
                        ? Translations.T("Use: people household 12")
                        : Household(id);

                case "":
                    return Summary();

                default:
                    return Translations.T("Use: people, people household <id>, people stub <homes> <jobs>, people shelter <beds> or people settle <households>.");
            }
        }

        static bool TryInt(string s, out int value) =>
            int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= 0 && value <= 1_000_000;

        static bool TryWorld(out EntityManager em, out Entity people)
        {
            em = default;
            people = Entity.Null;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            em = world.EntityManager;
            using EntityQuery query = em.CreateEntityQuery(typeof(PeopleSingleton));
            return query.TryGetSingletonEntity<PeopleSingleton>(out people);
        }

        static string Summary()
        {
            if (!TryWorld(out EntityManager em, out Entity people))
            {
                return Translations.T("No game is running.");
            }

            PopulationStats s = em.GetComponentData<PopulationStats>(people);
            TripExchange trips = em.GetComponentData<TripExchange>(people);
            // TRANSLATORS: Console output in the people console. {0} is a number; {1} is a number
            return Translations.T("Residents: {0}. Households: {1}.", DisplayUnits.Count(s.Residents), DisplayUnits.Count(s.Households))
                   // TRANSLATORS: Console output in the people console. {0} is a number; {1} is a number; {2} is a percentage; {3} is a number; {4} is a number; {5} is a number
                   + "\n" + Translations.T("Working: {0}. Looking for work: {1} ({2}). Pupils: {3}. Students: {4}. Retired: {5}.",
                       DisplayUnits.Count(s.Workers), DisplayUnits.Count(s.JobSeekers), DisplayUnits.Permille(s.UnemploymentPermille),
                       DisplayUnits.Count(s.Pupils), DisplayUnits.Count(s.Students), DisplayUnits.Count(s.Retired))
                   // TRANSLATORS: Console output in the people console. {0} is the births this month; {1} is the deaths this month; {2} is the arrivals this month; {3} is the departures this month
                   + "\n" + Translations.T("This month: births {0}, deaths {1}, moved in {2}, moved away {3}.",
                       s.BirthsThisMonth, s.DeathsThisMonth, s.ArrivalsThisMonth, s.DeparturesThisMonth)
                   // TRANSLATORS: Console output in the people console. {0} is a number; {1} is a number; {2} is the sample every; {3} is a number
                   + "\n" + Translations.T("Trips today: planned {0}, handed to traffic {1} (1 in {2} driven), finished {3}.",
                       DisplayUnits.Count(trips.PlannedToday), DisplayUnits.Count(trips.RequestedToday), trips.SampleEvery, DisplayUnits.Count(trips.CompletedToday))
                   // TRANSLATORS: Console output in the people console. {0} is a number; {1} is a number; {2} is a number
                   + "\n" + Translations.T("Cars owned: {0} ({1} electric), parked at home when not in use. Households without a car: {2}.",
                       DisplayUnits.Count(s.Cars), DisplayUnits.Count(s.ElectricCars), DisplayUnits.Count(s.CarFreeHouseholds))
                   // TRANSLATORS: Console output in the people console. {0} is a number
                   + "\n" + Translations.T("Vacant homes: {0}.", DisplayUnits.Count(CityMarkets.Housing.VacantHomes))
                   // TRANSLATORS: Console output in the people console. {0} is a number; {1} is a number
                   + "\n" + Translations.T("Homeless households: {0}. Shelter beds: {1}.", DisplayUnits.Count(s.Homeless), DisplayUnits.Count(CityMarkets.Shelters?.Beds ?? 0));
        }

        static string Household(uint id)
        {
            if (!TryWorld(out EntityManager em, out Entity people))
            {
                return Translations.T("No game is running.");
            }

            using EntityQuery query = em.CreateEntityQuery(typeof(Household), typeof(Person));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using EntityQuery clockQuery = em.CreateEntityQuery(typeof(Core.SimClock));
            int today = clockQuery.TryGetSingleton(out Core.SimClock clock) ? (int)clock.DayNumber : 0;
            if (clockQuery.TryGetSingleton(out Core.SimClock seeded)) ResidentNames.Use(seeded.WorldSeed);
            foreach (Entity e in entities)
            {
                Household h = em.GetComponentData<Household>(e);
                if (h.Id != id)
                {
                    continue;
                }

                var text = new StringBuilder();
                string family = ResidentNames.Household(h.Id);
                // TRANSLATORS: Console output in the people console. {0} is the family
                if (family.Length > 0) text.Append(Translations.T("The {0} household.", family)).Append('\n');
                // TRANSLATORS: Console output in the people console. {0} is a value; {1} is the kind; {2} is the home id; {3} is an amount of money; {4} is an amount of money; {5} is an amount of money; {6} is the satisfaction; {7} is the commute minutes
                text.Append(Translations.T("Household {0}: {1}, home {2}, income {3}/month, rent {4}, savings {5}, happiness {6}, commute {7} min",
                    h.Id, h.Kind, h.HomeId, DisplayUnits.Money(h.MonthlyIncomeCents / 100.0), DisplayUnits.Money(h.MonthlyRentCents / 100.0),
                    DisplayUnits.Money(h.CashCents / 100.0), h.Satisfaction, h.CommuteMinutes));
                // TRANSLATORS: Console output in the people console. {0} is the cars; {1} is the electric cars
                text.Append(", ").Append(Translations.T("cars {0} ({1} electric)", h.Cars, h.ElectricCars));
                if (h.IsHomeless)
                {
                    text.Append(", ").Append(h.Sheltered
                        // TRANSLATORS: Console output in the people console. {0} is the homeless months
                        ? Translations.T("in a shelter, homeless {0} months", h.HomelessMonths)
                        // TRANSLATORS: Console output in the people console. {0} is the homeless months
                        : Translations.T("sleeping rough, homeless {0} months", h.HomelessMonths));
                }
                DynamicBuffer<Person> members = em.GetBuffer<Person>(e, true);
                for (int i = 0; i < members.Length; i++)
                {
                    Person p = members[i];
                    // TRANSLATORS: Console output in the people console. {0} is a value; {1} is the role; {2} is the age on; {3} is the sex; {4} is the activity; {5} is the education; {6} is the skill; {7} is the health; {8} is the is religious
                    text.Append('\n').Append(Translations.T("  {0}: {1}, {2} years, {3}, {4}, {5}, {6}, health {7}, {8}",
                        p.Id, p.Role, Demography.AgeOn(p.BirthDay, today), p.Sex, p.Activity, p.Education, p.Skill, p.Health,
                        // TRANSLATORS: "religious": Console output in the people console. Short text: keep the translation short too | "not religious": Console output in the people console. Short text: keep the translation short too
                        p.IsReligious ? Translations.T("religious") : Translations.T("not religious")));
                    string name = ResidentNames.Person(h.Id, p.Id, p.Sex, p.Role);
                    if (name.Length > 0) text.Append(" - ").Append(name);
                }

                return text.ToString();
            }

            // TRANSLATORS: Console output in the people console. {0} is a value
            return Translations.T("No household {0}.", id);
        }
    }
}
