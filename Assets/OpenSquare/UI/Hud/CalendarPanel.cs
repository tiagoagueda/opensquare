using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Festivities;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The calendar (issues #761, #773, #785), opened by clicking the date on the
    /// status bar: the month as a grid, its rest days shaded, public holidays
    /// marked, and a picture for each city event and stretch of festive lights;
    /// names are on mouse-over. A click on an event shows it below: its last crowd
    /// and money, and what the player decides, whether it is held and where.
    /// </summary>
    public sealed class CalendarPanel
    {
        public const string PanelId = "calendar";

        /// <summary>Six weeks: any month, whichever weekday it starts on.</summary>
        const int Cells = 42;

        /// <summary>The class of what is drawn over its siblings on purpose, which the layout check skips.</summary>
        const string UiLayoutOverlay = "os-overlay";

        /// <summary>Most pictures in one day; the rest are in its tooltip.</summary>
        const int PicturesPerDay = 3;

        readonly PanelFrame m_Frame;
        readonly Func<SimClock?> m_Clock;

        /// <summary>The month shown, counted from the current one.</summary>
        int m_Ahead;
        string m_Selected = string.Empty;
        (int day, int ahead, string selected, int events, int calendar, long log, uint places, bool may, object language) m_Shown;
        bool m_Filled;

        /// <summary>The whole frame, hosted by the HUD.</summary>
        public VisualElement Root => m_Frame.Root;

        public bool IsOpen => m_Frame.IsOpen;

        public CalendarPanel(Func<SimClock?> clock)
        {
            m_Clock = clock;
            // TRANSLATORS: The title of the calendar panel. Short text: keep the translation short too
            m_Frame = new PanelFrame(PanelId, HudSlot.Manage, IconKind.Calendar, "Calendar");
            m_Frame.SetHelp();
            m_Frame.Root.AddToClassList("os-calendar");
            m_Frame.Root.schedule.Execute(Refresh).Every(500);
        }

        public void Toggle()
        {
            if (m_Frame.IsOpen)
            {
                m_Frame.Close();
                return;
            }

            m_Ahead = 0;
            m_Filled = false;
            m_Frame.Open();
            Refresh();
        }

        /// <summary>The picture of an event of a kind.</summary>
        static Icon Picture(CityEventKind kind) => kind switch
        {
            CityEventKind.Market => new Icon(IconKind.Shop),
            CityEventKind.Concert => new Icon(IconKind.Music),
            CityEventKind.Race => new Icon("footprints"),
            _ => new Icon("sparkles"),
        };

        /// <summary>What the date's tooltip says of a day: the holiday, a rest day, the events on; empty for an ordinary day.</summary>
        public static string About(EntityManager em, int day)
        {
            var parts = new List<string>();
            PublicHoliday holiday = PublicHolidayCalendar.Current.On(day);
            if (holiday != null) parts.Add(Translations.T(holiday.Name));
            // TRANSLATORS: A weekly day off (a Saturday or Sunday in many countries), in the tooltip of a day of the calendar
            else if (RestDays.IsRest(day)) parts.Add(Translations.T("Rest day"));
            CityEventLog log = CityEventSystem.LogOrNull(em);
            if (log != null)
            {
                foreach (CityEventRecord r in log.Recent)
                {
                    if (r.Day == day) parts.Add(Translations.T(r.Name));
                }
            }

            return string.Join(", ", parts);
        }

        void Refresh()
        {
            if (!m_Frame.IsOpen) return;
            SimClock? clock = m_Clock();
            World world = World.DefaultGameObjectInjectionWorld;
            if (clock == null || world == null || !world.IsCreated)
            {
                m_Frame.Body.Clear();
                m_Filled = false;
                return;
            }

            EntityManager em = world.EntityManager;
            CityEventLog log = CityEventSystem.LogOrNull(em) ?? new CityEventLog();
            int today = (int)clock.Value.DayNumber;
            var now = (today, m_Ahead, m_Selected, log.Events, RegionCalendars.Version, log.Changes,
                ServiceBuildings.Version(em), GovernanceSession.LocalMay(Permissions.ServicesLevel), (object)Translations.Language);
            if (m_Filled && now.Equals(m_Shown)) return;
            m_Shown = now;
            m_Filled = true;
            Fill(em, log, today);
        }

        void Fill(EntityManager em, CityEventLog log, int today)
        {
            VisualElement body = m_Frame.Body;
            body.Clear();
            bool southern = CityEventSystem.Southern;
            long population = CityEventSystem.Population(em);

            GameCalendar.CivilFromDays(today, out int year, out int month, out _);
            int months = year * 12 + month - 1 + m_Ahead;
            year = months / 12;
            month = months % 12 + 1;
            BuildMonth(body, year, month);
            BuildDays(body, log, today, year, month, southern, population);
            BuildEvents(body, log, today, southern, population);
            CityEventSpec selected = RegionCalendars.FindEvent(m_Selected);
            if (selected != null) BuildEvent(body, em, log, selected, today, southern, population);
        }

        /// <summary>The month's name between two arrows; a click on the name goes back to today's.</summary>
        void BuildMonth(VisualElement body, int year, int month)
        {
            var row = Ui.Box("os-row", "os-cal-month");
            Button previous = Ui.IconButton(IconKind.Previous, "The month before", () => Turn(-1));
            previous.name = "calendar.previous";
            previous.SetEnabled(m_Ahead > -12);
            row.Add(previous);
            // TRANSLATORS: The heading of the calendar panel. {0} is the month's name; {1} is the year
            Button name = Ui.Plain(new Button(() => Turn(-m_Ahead)) { text = Translations.TC("date", "{0} {1}", GameDates.MonthName(month), year.ToString("0", System.Globalization.CultureInfo.InvariantCulture)) });
            name.AddToClassList("os-grow");
            name.AddToClassList("os-cal-name");
            row.Add(name);
            Button next = Ui.IconButton(IconKind.Next, "The month after", () => Turn(1));
            next.name = "calendar.next";
            next.SetEnabled(m_Ahead < 24);
            row.Add(next);
            body.Add(row);
        }

        void Turn(int by)
        {
            m_Ahead = math.clamp(m_Ahead + by, -12, 24);
            Refresh();
        }

        void BuildDays(VisualElement body, CityEventLog log, int today, int year, int month, bool southern, long population)
        {
            int first = (int)GameCalendar.DaysFromCivil(year, month, 1);
            int length = GameCalendar.DaysInMonth(year, month);
            int start = first - GameDates.Weekday(first);
            // One row per week: a wrapping box did not know its height, and the events lay over the days (#1993).
            var grid = Ui.Box("os-cal-grid");
            var week = Ui.Box("os-cal-week");
            grid.Add(week);
            for (int d = 0; d < 7; d++)
            {
                Label weekday = Ui.Raw(GameDates.WeekdayName(start + d), "os-cal-weekday", "os-dim");
                weekday.EnableInClassList("os-cal-rest", RestDays.IsRest(start + d));
                week.Add(weekday);
            }

            for (int i = 0; i < Cells; i++)
            {
                int day = start + i;
                if (i >= 35 && day >= first + length) break;
                if (i % 7 == 0) grid.Add(week = Ui.Box("os-cal-week"));
                week.Add(day < first || day >= first + length ? Ui.Box("os-cal-day", "os-cal-outside") : Day(log, day, day - first + 1, today, southern, population));
            }

            body.Add(grid);
        }

        VisualElement Day(CityEventLog log, int day, int number, int today, bool southern, long population)
        {
            var cell = Ui.Box("os-cal-day");
            cell.name = "calendar.day." + number;
            cell.EnableInClassList("os-cal-rest", RestDays.IsRest(day));
            cell.EnableInClassList("os-cal-today", day == today);
            var said = new List<string> { GameDates.Day(day * GameCalendar.MsPerDay) };

            PublicHoliday holiday = PublicHolidayCalendar.Current.On(day);
            cell.EnableInClassList("os-cal-holiday", holiday != null);
            if (holiday != null) said.Add(Translations.T(holiday.Name));
            // TRANSLATORS: A weekly day off (a Saturday or Sunday in many countries), in the tooltip of a day of the calendar
            else if (RestDays.IsRest(day)) said.Add(Translations.T("Rest day"));

            FestivePeriod lights = RegionCalendars.FestiveOn(day, southern);
            cell.EnableInClassList("os-cal-lights", lights != null);
            cell.Add(Ui.Raw(number.ToString(System.Globalization.CultureInfo.InvariantCulture), "os-cal-number"));

            var pictures = Ui.Box("os-cal-pictures");
            int shown = 0;
            foreach (CityEventSpec spec in RegionCalendars.Events)
            {
                CityEventRecord held = day <= today ? log.Find(spec.Id, day) : null;
                if (held == null && (day < today || !log.IsOn(spec.Id) || !CityEvents.IsDue(spec, day, southern, PublicHolidayCalendar.Current, population))) continue;
                said.Add(Translations.T(spec.Name));
                if (shown++ >= PicturesPerDay) continue;
                Icon icon = Picture(spec.Kind).Classes("os-cal-picture");
                icon.SetSelected(spec.Id == m_Selected);
                pictures.Add(icon);
            }

            if (lights != null) said.Add(Translations.T(lights.Name));
            cell.Add(pictures);
            cell.tooltip = string.Join("\n", said);
            return cell;
        }

        /// <summary>Every event of the region as a picture; those switched off are dimmed. A click shows one below.</summary>
        void BuildEvents(VisualElement body, CityEventLog log, int today, bool southern, long population)
        {
            var row = Ui.Box("os-row", "os-wrap-items", "os-cal-events");
            foreach (CityEventSpec spec in RegionCalendars.Events)
            {
                string id = spec.Id;
                Button button = Ui.Plain(new Button(() =>
                {
                    m_Selected = m_Selected == id ? string.Empty : id;
                    Refresh();
                }));
                button.name = "calendar.event." + id;
                button.AddToClassList("os-cal-event");
                button.Add(Picture(spec.Kind));
                bool off = !log.IsOn(id) || population < spec.MinPopulation;
                button.EnableInClassList("os-cal-off", off);
                if (off)
                {
                    // A stroke as well as the fading (#1993).
                    var stroke = Ui.Box("os-cal-stroke", UiLayoutOverlay);
                    stroke.pickingMode = PickingMode.Ignore;
                    button.Add(stroke);
                }
                button.SetSelected(id == m_Selected);
                button.tooltip = Translations.T(spec.Name) + "\n" + When(log, spec, today, southern, population);
                row.Add(button);
            }

            body.Add(row);
        }

        static string When(CityEventLog log, CityEventSpec spec, int today, bool southern, long population)
        {
            // TRANSLATORS: Of a city event such as a street market, in the calendar panel: the player has turned it off, so it is not held
            if (!log.IsOn(spec.Id)) return Translations.T("Not held");
            // TRANSLATORS: Why a city event is not held yet. {0} is a number of people
            if (population < spec.MinPopulation) return Translations.T("Held from {0} residents on", DisplayUnits.Count(spec.MinPopulation));
            if (log.Find(spec.Id, today) != null) return Translations.T("Today");
            int next = CityEvents.NextDay(spec, today, southern, PublicHolidayCalendar.Current, population);
            return next < 0 ? Translations.T("No date in the coming year") : GameDates.Day(next * GameCalendar.MsPerDay);
        }

        void BuildEvent(VisualElement body, EntityManager em, CityEventLog log, CityEventSpec spec, int today, bool southern, long population)
        {
            var card = Ui.Box("os-col", "os-cal-card");
            var top = Ui.Box("os-row");
            top.Add(Picture(spec.Kind).Classes("os-lead"));
            top.Add(Ui.Raw(Translations.T(spec.Name), "os-grow", "os-h3"));
            bool may = GovernanceSession.LocalMay(Permissions.ServicesLevel);
            string refusal = may ? null : GovernanceText.Missing(Permissions.ServicesLevel);
            Toggle on = Ui.CheckboxRaw(value: log.IsOn(spec.Id));
            on.name = "calendar.on";
            on.tooltip = refusal ?? Translations.T("Hold this event");
            on.SetEnabled(may);
            on.RegisterValueChangedCallback(e => CommandQueue.Enqueue(new SetCityEventCommand(spec.Id, e.newValue)));
            top.Add(on);
            card.Add(top);

            int from = spec.StartMinute, to = (spec.StartMinute + spec.DurationMinutes) % 1440;
            // TRANSLATORS: When a city event is held, in the calendar panel. {0} is a date, "Today" or "Not held"; {1} and {2} are times, such as 09:00
            card.Add(Ui.Raw(Translations.T("{0}, {1} to {2}", When(log, spec, today, southern, population), $"{from / 60:00}:{from % 60:00}", $"{to / 60:00}:{to % 60:00}"), "os-note"));

            // Where: the game picks, or one of the city's places of a kind that may hold it.
            var places = new List<EventHost>();
            foreach (EventHost h in CityEventSystem.Hosts(em))
            {
                foreach (string place in spec.Places)
                {
                    if (place == h.Place) places.Add(h);
                }
            }

            if (places.Count == 0)
            {
                card.Add(Ui.Text("The city has no open square or park to hold it in.", "os-wrap", "os-dim"));
            }
            else
            {
                // TRANSLATORS: The first choice of where a city event is held. Short text: keep the translation short too
                var choices = new List<(string, bool)> { (Translations.T("The game picks the place"), true) };
                var numbers = new Dictionary<uint, int>();
                foreach (EventHost h in places)
                {
                    ServiceType type = ServiceBuildings.TryFind(em, h.Id, out _, out ServiceBuilding b) ? ServiceRegistry.Current.Find(b.TypeKey) : null;
                    numbers.TryGetValue(b.TypeKey, out int n);
                    numbers[b.TypeKey] = ++n;
                    choices.Add((type == null ? "-" : Translations.T(type.Name) + " " + DisplayUnits.Count(n), true));
                }

                var where = Ui.Box("os-row");
                Button choose = Ui.Dropdown(choices, () => Math.Max(0, places.FindIndex(h => h.Id == log.HostOf(spec.Id)) + 1),
                    i => CommandQueue.Enqueue(new SetCityEventHostCommand(spec.Id, i <= 0 ? 0 : places[i - 1].Id)));
                choose.name = "calendar.place";
                choose.AddToClassList("os-grow");
                choose.tooltip = refusal ?? Translations.T("Where it is held");
                choose.SetEnabled(may);
                where.Add(choose);
                int host = log.HostOf(spec.Id) != 0 ? log.HostOf(spec.Id) : Last(log, spec.Id)?.HostId ?? 0;
                if (host != 0 && ServiceBuildings.TryFind(em, host, out _, out ServiceBuilding at))
                {
                    float2 spot = at.Position;
                    where.Add(Ui.IconButton(IconKind.Focus, "Show the place", () =>
                        UnityEngine.Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(new float3(spot.x, 0f, spot.y))));
                }

                card.Add(where);
            }

            CityEventRecord last = Last(log, spec.Id);
            if (last != null)
            {
                var stats = Ui.Box("os-row", "os-wrap-items");
                // TRANSLATORS: A tooltip in the calendar panel. {0} is the date the event was last held; {1} is the number of residents who came; {2} is the number of visitors from outside the city
                stats.Add(Stat(IconKind.Residents, DisplayUnits.Count(last.Attendance), Translations.T("{0}: {1} residents and {2} visitors came", GameDates.Day(last.Day * GameCalendar.MsPerDay), DisplayUnits.Count(last.Residents), DisplayUnits.Count(last.Visitors))));
                // TRANSLATORS: A tooltip in the calendar panel, of an event's money. {0} is what it brought in; {1} is what it cost
                stats.Add(Stat(IconKind.Money, DisplayUnits.Money((last.IncomeCents - last.CostCents) / 100.0), Translations.T("Brought in {0}, cost {1}", DisplayUnits.Money(last.IncomeCents / 100.0), DisplayUnits.Money(last.CostCents / 100.0))));
                if (last.Roads.Length > 0)
                {
                    string closed = Translations.T("Streets closed to vehicles while it was on");
                    // TRANSLATORS: Part of a tooltip in the calendar panel, of a run through the streets. {0} is the length of its route
                    if (last.RouteMetres > 0) closed += "\n" + Translations.T("Route: {0}", DisplayUnits.Length(last.RouteMetres));
                    stats.Add(Stat(IconKind.Road, DisplayUnits.Count(last.Roads.Length), closed));
                }

                if (!last.Covered) stats.Add(Stat(IconKind.Warning, string.Empty, Translations.T("Half of the crowd stayed away: there is no police or health service near.")));
                card.Add(stats);
            }

            body.Add(card);
        }

        static CityEventRecord Last(CityEventLog log, string id)
        {
            for (int i = log.Recent.Count - 1; i >= 0; i--)
            {
                if (log.Recent[i].EventId == id) return log.Recent[i];
            }

            return null;
        }

        static VisualElement Stat(IconKind icon, string value, string tooltip)
        {
            var stat = Ui.Box("os-fc-stat");
            stat.Add(new Icon(icon).Classes("os-icon-sm"));
            if (value.Length > 0) stat.Add(Ui.Raw(value, "os-fc-value"));
            stat.tooltip = tooltip;
            return stat;
        }
    }
}
