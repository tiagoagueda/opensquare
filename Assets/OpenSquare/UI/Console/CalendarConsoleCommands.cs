using System;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Festivities;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Services;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>
    /// The region's calendar in the console (issues #761, #773, #785; docs/COMMANDS.md):
    /// <c>calendar</c>, <c>events</c> and <c>festive</c>.
    /// </summary>
    static class CalendarConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "calendar", Usage = "[days]",
                Help = "Lists the rest days, public holidays, city events and festive lights of the coming days (30 by default).",
                Run = Calendar,
            });
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "events", Usage = "[on|off <event>]",
                Help = "Lists the city's events: when each is next held, whether it is on, and the latest with their crowds, money and closed streets. With on or off, lets an event be held or not.",
                Run = Events,
            });
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "festive", Usage = "[auto|on|off]",
                Help = "Shows the festive lights hanging now; on hangs them today, off takes them down, auto follows the region's calendar.",
                Run = Festive,
            });
        }

        static bool TryClock(out EntityManager em, out SimClock clock)
        {
            em = default;
            clock = default;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            em = world.EntityManager;
            using EntityQuery q = em.CreateEntityQuery(typeof(SimClock));
            return q.TryGetSingleton(out clock);
        }

        static string Calendar(string[] args)
        {
            if (!TryClock(out EntityManager em, out SimClock clock)) return Translations.T("No city is open.");
            int days = 30;
            if (args.Length > 0 && (!int.TryParse(args[0], out days) || days < 1 || days > 366)) return Translations.T("Usage: calendar [1 to 366 days]");
            bool southern = CityEventSystem.Southern;
            long population = CityEventSystem.Population(em);
            CityEventLog log = CityEventSystem.LogOrNull(em) ?? new CityEventLog();
            var sb = new StringBuilder();
            // TRANSLATORS: Console output of the calendar command. {0} is the id of the calendar in force; {1} is a list of short weekday names
            sb.AppendLine(Translations.T("Calendar {0}. Rest days: {1}.", RegionCalendars.InForce?.Id ?? "-", GameDates.WeekdayList(RestDays.Current.RestMask)));
            int today = (int)clock.DayNumber;
            for (int day = today; day < today + days; day++)
            {
                var line = new StringBuilder();
                PublicHoliday holiday = PublicHolidayCalendar.Current.On(day);
                if (holiday != null) line.Append(Translations.T(holiday.Name));
                foreach (CityEventSpec spec in RegionCalendars.Events)
                {
                    if (!log.IsOn(spec.Id) || !CityEvents.IsDue(spec, day, southern, PublicHolidayCalendar.Current, population)) continue;
                    if (line.Length > 0) line.Append(", ");
                    line.Append(Translations.T(spec.Name));
                }

                FestivePeriod lights = RegionCalendars.FestiveOn(day, southern);
                if (lights != null && (day == today || RegionCalendars.FestiveOn(day - 1, southern) != lights))
                {
                    if (line.Length > 0) line.Append(", ");
                    line.Append(Translations.T(lights.Name));
                }

                if (line.Length > 0) sb.Append(GameDates.Day(day * GameCalendar.MsPerDay)).Append(": ").Append(line).AppendLine();
            }

            return sb.ToString().TrimEnd();
        }

        static string Events(string[] args)
        {
            if (!TryClock(out EntityManager em, out SimClock clock)) return Translations.T("No city is open.");
            if (args.Length > 0)
            {
                bool on = args[0] == "on";
                if (args.Length != 2 || (!on && args[0] != "off")) return Translations.T("Usage: events [on|off <event>]");
                CityEventSpec spec = RegionCalendars.FindEvent(args[1]);
                // TRANSLATORS: Console output of the events command. {0} is the id the player typed
                if (spec == null) return Translations.T("There is no event '{0}' in this region's calendar.", args[1]);
                CommandQueue.Enqueue(new SetCityEventCommand(spec.Id, on));
                // TRANSLATORS: Console output of the events command. {0} is the event's name
                return on ? Translations.T("{0}: held from its next day on.", Translations.T(spec.Name)) : Translations.T("{0}: no longer held.", Translations.T(spec.Name));
            }

            bool southern = CityEventSystem.Southern;
            long population = CityEventSystem.Population(em);
            CityEventLog log = CityEventSystem.LogOrNull(em) ?? new CityEventLog();
            var sb = new StringBuilder();
            foreach (CityEventSpec spec in RegionCalendars.Events)
            {
                int next = CityEvents.NextDay(spec, (int)clock.DayNumber, southern, PublicHolidayCalendar.Current, population);
                sb.Append(spec.Id).Append(": ").Append(Translations.T(spec.Name)).Append(", ");
                // TRANSLATORS: Of a city event such as a street market, in a list in the console: the player has turned it off, so it is not held
                sb.AppendLine(!log.IsOn(spec.Id) ? Translations.T("switched off")
                    : next >= 0 ? GameDates.Day(next * GameCalendar.MsPerDay)
                    // TRANSLATORS: Console output of the events command. {0} is a number of people
                    : population < spec.MinPopulation ? Translations.T("from {0} residents on", DisplayUnits.Count(spec.MinPopulation)) : "-");
            }

            for (int i = log.Recent.Count - 1; i >= 0 && i >= log.Recent.Count - 10; i--)
            {
                CityEventRecord r = log.Recent[i];
                // TRANSLATORS: Console output of the events command. {0} is a date; {1} is the event's name; {2} is a number of people; {3} and {4} are amounts of money; {5} is a number of streets
                sb.AppendLine(Translations.T("{0}: {1}, {2} people, cost {3}, income {4}, {5} streets closed", GameDates.Day(r.Day * GameCalendar.MsPerDay), Translations.T(r.Name),
                    DisplayUnits.Count(r.Attendance), DisplayUnits.Money(r.CostCents / 100.0), DisplayUnits.Money(r.IncomeCents / 100.0), r.Roads.Length));
            }

            return sb.ToString().TrimEnd();
        }

        static string Festive(string[] args)
        {
            if (args.Length > 0)
            {
                if (!Enum.TryParse(args[0], true, out FestiveMode mode) || !char.IsLetter(args[0][0]) || !Enum.IsDefined(typeof(FestiveMode), mode)) return Translations.T("Usage: festive [auto|on|off]");
                FestiveLighting.Set(mode);
            }

            if (!TryClock(out _, out SimClock clock)) return Translations.T("No city is open.");
            FestivePeriod now = FestiveLighting.Now((int)clock.DayNumber, CityEventSystem.Southern);
            // TRANSLATORS: Console output of the festive command. {0} is the name of the festive lights that hang now, such as Christmas lights
            return now == null ? Translations.T("No festive lights hang now.") : Translations.T("Hanging now: {0}.", Translations.T(now.Name));
        }
    }
}
