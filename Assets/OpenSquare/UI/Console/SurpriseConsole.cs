using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Simulation.People;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>surprise</c> console command (issue #789): when the next rare
    /// surprise comes, and a preview of one's line in the feed (developer).
    /// The preview is a line only: it brings no visitors and changes nothing.
    /// </summary>
    public static class SurpriseConsole
    {
        public static void Register() => ConsoleCommands.Register(new ConsoleCommand
        {
            Name = "surprise",
            Usage = "[now [film|balloons|mural|dancers|circus|birds|tallships|aurora|meteors]]",
            Help = "Shows the rare surprise on now or coming next; now previews a surprise's line in the feed (developer).",
            Run = Run,
        });

        // After the console's own commands (SubsystemRegistration).
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();

        static string Run(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Translations.T("No game is running.");
            EntityManager em = world.EntityManager;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (!query.TryGetSingleton(out SimClock clock)) return Translations.T("No game is running.");

            SurpriseSite site = CityNewsFeed.Site();
            bool on = RareSurprises.TryOn(clock.WorldSeed, clock.DayNumber, site, out Surprise surprise);
            if (!on) surprise = RareSurprises.Next(clock.WorldSeed, clock.DayNumber, site);

            if (args.Length == 0)
            {
                GameCalendar.CivilFromDays(surprise.StartDay, out int year, out int month, out int day);
                string date = $"{year:0000}-{month:00}-{day:00}";
                string title = Translations.T(surprise.Kind.Title);
                string line = on
                    // TRANSLATORS: Console output. {0} is the date; {1} is the surprise's heading
                    ? Translations.T("On since {0}: {1}.", date, title)
                    // TRANSLATORS: Console output. {0} is the date; {1} is the surprise's heading
                    : Translations.T("Next, on {0}: {1}.", date, title);
                return CityNewsFeed.Residents(em) >= RareSurprises.MinResidents ? line
                    // TRANSLATORS: Console output. {0} is a number of residents
                    : line + " " + Translations.T("Only from {0} residents on.", RareSurprises.MinResidents);
            }

            if (!string.Equals(args[0], "now", System.StringComparison.OrdinalIgnoreCase))
            {
                return Translations.T("Use: surprise, or surprise now film");
            }

            if (args.Length > 1)
            {
                SurpriseKind kind = RareSurprises.Find(args[1]);
                if (kind == null) return Translations.T("Use: surprise, or surprise now film");
                surprise = new Surprise { Kind = kind, StartDay = clock.DayNumber };
            }

            CityNewsFeed.Announce(em, clock, surprise);
            return Translations.T(surprise.Kind.Title);
        }
    }
}
