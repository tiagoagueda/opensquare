using System;
using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.People;
using OpenSquare.Core.Regions;

namespace OpenSquare.Core.Festivities
{
    /// <summary>The seasons a calendar names; which months they are depends on the hemisphere.</summary>
    public enum YearSeason : byte
    {
        Any,
        Spring,
        Summer,
        Autumn,
        Winter,
    }

    /// <summary>
    /// The days of the year something in a region's calendar is held on (issues
    /// #761, #785): dates by the rules public holidays use (<see cref="PublicHoliday"/>),
    /// a stretch from one date to another, every festival holiday of the ruleset,
    /// or a weekday every so many weeks, in a season or not. Pure.
    /// </summary>
    public sealed class CalendarDays
    {
        /// <summary>Longest stretch, days.</summary>
        public const int MaxDays = 120;

        /// <summary>The first day, or null when the days are weekly or the ruleset's festivals.</summary>
        public PublicHoliday First { get; internal set; }

        /// <summary>How many days from <see cref="First"/> on, 1 to <see cref="MaxDays"/>.</summary>
        public int Length { get; internal set; } = 1;

        /// <summary>The last day of a stretch between two dates (month and day; it may run over the new year); 0 for none.</summary>
        public int ToMonth { get; internal set; }
        public int ToDay { get; internal set; }

        /// <summary>On every holiday of celebrations of the ruleset in force.</summary>
        public bool Festivals { get; internal set; }

        /// <summary>For the ruleset's festivals: how many days before it begins.</summary>
        public int Before { get; internal set; }

        /// <summary>The weekday parts it falls on (<see cref="WeekShape.Part"/>, bit 0 Monday), for a weekly one; 0 otherwise.</summary>
        public int Parts { get; internal set; }

        /// <summary>In one week of this many.</summary>
        public int EveryWeeks { get; internal set; } = 1;

        /// <summary>For a weekly one: only in this season.</summary>
        public YearSeason Season { get; internal set; }

        /// <summary>For a weekly one: only in this week of its season, from 1; 0 for all of them.</summary>
        public int WeekOfSeason { get; internal set; }

        /// <summary>The first month of a season, 1 to 12.</summary>
        public static int FirstMonth(YearSeason season, bool southern)
        {
            int month = season switch { YearSeason.Spring => 3, YearSeason.Summer => 6, YearSeason.Autumn => 9, _ => 12 };
            return southern ? (month + 5) % 12 + 1 : month;
        }

        /// <summary>The first day of the season <paramref name="day"/> is in, or -1 when it is not in it.</summary>
        static int SeasonStart(YearSeason season, bool southern, int day)
        {
            GameCalendar.CivilFromDays(day, out int year, out int month, out _);
            int first = FirstMonth(season, southern);
            int into = (month - first + 12) % 12;
            if (into >= 3) return -1;
            return (int)GameCalendar.DaysFromCivil(month < first ? year - 1 : year, first, 1);
        }

        /// <summary>Whether <paramref name="day"/> (days since 1 January 1970) is one of them.</summary>
        /// <param name="southern">The city is south of the equator.</param>
        /// <param name="holidays">The ruleset's holidays.</param>
        public bool Holds(int day, bool southern, PublicHolidayCalendar holidays)
        {
            if (Festivals)
            {
                for (int ahead = 0; ahead <= Before; ahead++)
                {
                    PublicHoliday h = holidays?.On(day + ahead);
                    if (h != null && h.Festival) return true;
                }

                return false;
            }

            if (Parts != 0)
            {
                WeekShape week = RestDays.Current;
                if (!week.HoldsOn(Parts, RestDays.Weekday(day))) return false;
                if (EveryWeeks > 1 && (int)(GameCalendar.FloorDiv((long)day + 3, 7) % EveryWeeks + EveryWeeks) % EveryWeeks != 0) return false;
                if (Season == YearSeason.Any) return true;
                int start = SeasonStart(Season, southern, day);
                return start >= 0 && (WeekOfSeason == 0 || (day - start) / 7 == WeekOfSeason - 1);
            }

            if (First == null) return false;
            if (ToMonth > 0)
            {
                GameCalendar.CivilFromDays(day, out _, out int month, out int dom);
                int at = month * 100 + dom, from = First.Month * 100 + First.Day, to = ToMonth * 100 + ToDay;
                return from <= to ? at >= from && at <= to : at >= from || at <= to;
            }

            for (int back = 0; back < Length; back++)
            {
                if (First.FallsOn(day - back)) return true;
            }

            return false;
        }

        static readonly string[] s_Keys =
        {
            "date", "from", "to", "easter", "islamic", "chinese_new_year", "diwali", "month", "weekday", "week", "days", "on", "before",
            "day", "every_weeks", "season", "week_of_season",
        };

        /// <summary>The keys of an entry that say when it is.</summary>
        public static IReadOnlyList<string> Keys => s_Keys;

        /// <summary>Reads the days an entry names; null, with the reason, when they are not sound.</summary>
        internal static CalendarDays Read(Dictionary<string, object> t, out string bad)
        {
            bad = null;
            var d = new CalendarDays();
            if (!Whole(t, "days", 1, 1, MaxDays, out int length, out bad)) return null;
            d.Length = length;
            if (!Whole(t, "before", 0, 0, 30, out int before, out bad)) return null;
            d.Before = before;

            if (t.TryGetValue("on", out object on))
            {
                if (!(on is string onText) || onText != "festivals")
                {
                    bad = "'on' must be \"festivals\"";
                    return null;
                }

                d.Festivals = true;
                return d;
            }

            if (t.TryGetValue("day", out object dayValue))
            {
                d.Parts = PartsOf(dayValue as string);
                if (d.Parts == 0)
                {
                    bad = "'day' must be \"main_rest\", \"other_rest\", \"rest\", \"eve\", \"workday\" or \"any\"";
                    return null;
                }

                if (!Whole(t, "every_weeks", 1, 1, 52, out int every, out bad)) return null;
                d.EveryWeeks = every;
                if (t.TryGetValue("season", out object season))
                {
                    if (!(season is string seasonText) || !Enum.TryParse(seasonText, true, out YearSeason s) || s == YearSeason.Any || !char.IsLetter(seasonText[0]))
                    {
                        bad = "'season' must be \"spring\", \"summer\", \"autumn\" or \"winter\"";
                        return null;
                    }

                    d.Season = s;
                }

                if (!Whole(t, "week_of_season", 0, 0, 13, out int week, out bad)) return null;
                if (week > 0 && d.Season == YearSeason.Any)
                {
                    bad = "'week_of_season' needs a 'season'";
                    return null;
                }

                d.WeekOfSeason = week;
                return d;
            }

            if (t.TryGetValue("from", out object from) || t.TryGetValue("date", out from))
            {
                if (!MonthDay(from, false, out int month, out int day))
                {
                    bad = "'from' and 'date' must be a date \"MM-DD\"";
                    return null;
                }

                d.First = PublicHoliday.OnDate(string.Empty, month, day);
                if (t.TryGetValue("to", out object to))
                {
                    if (!MonthDay(to, false, out month, out day))
                    {
                        bad = "'to' must be a date \"MM-DD\"";
                        return null;
                    }

                    d.ToMonth = month;
                    d.ToDay = day;
                }

                return d;
            }

            if (t.TryGetValue("islamic", out object islamic))
            {
                if (!MonthDay(islamic, true, out int month, out int day))
                {
                    bad = "'islamic' must be an Islamic date \"MM-DD\"";
                    return null;
                }

                d.First = PublicHoliday.OnIslamicDate(string.Empty, month, day);
                return d;
            }

            if (t.ContainsKey("easter"))
            {
                if (!Whole(t, "easter", 0, -120, 120, out int offset, out bad)) return null;
                d.First = PublicHoliday.FromEaster(string.Empty, offset);
                return d;
            }

            if (t.ContainsKey("chinese_new_year"))
            {
                if (!Whole(t, "chinese_new_year", 0, -20, 60, out int offset, out bad)) return null;
                d.First = PublicHoliday.FromChineseNewYear(string.Empty, offset);
                return d;
            }

            if (t.ContainsKey("diwali"))
            {
                if (!Whole(t, "diwali", 0, -60, 40, out int offset, out bad)) return null;
                d.First = PublicHoliday.FromDiwali(string.Empty, offset);
                return d;
            }

            if (t.TryGetValue("weekday", out object weekday))
            {
                int w = WeekShape.WeekdayOf(weekday as string);
                if (w < 0 || !Whole(t, "month", 0, 1, 12, out int month, out bad) || !Whole(t, "week", 0, -1, 4, out int week, out bad) || month == 0 || week == 0)
                {
                    bad = "'weekday' goes with a 'month' (1 to 12) and a 'week' (1 to 4, or -1 for the last)";
                    return null;
                }

                d.First = PublicHoliday.OnWeekday(string.Empty, month, w, week);
                return d;
            }

            bad = "it does not say when it is";
            return null;
        }

        /// <summary>The weekday parts of a named day: the main rest day, the others, the last working day...; 0 when it is none.</summary>
        static int PartsOf(string day) => day switch
        {
            "main_rest" => 1 << 6,
            "other_rest" => 1 << 5,
            "rest" => (1 << 5) | (1 << 6),
            "eve" => 1 << 4,
            "workday" => 0x1F,
            "any" => 0x7F,
            _ => 0,
        };

        internal static bool Whole(Dictionary<string, object> t, string key, int fallback, int min, int max, out int value, out string bad)
        {
            value = fallback;
            bad = null;
            if (!t.TryGetValue(key, out object raw)) return true;
            if (raw is long n && n >= min && n <= max)
            {
                value = (int)n;
                return true;
            }

            bad = $"'{key}' must be a whole number from {min} to {max}";
            return false;
        }

        static bool MonthDay(object raw, bool islamic, out int month, out int day)
        {
            month = day = 0;
            string[] parts = (raw as string ?? string.Empty).Split('-');
            return parts.Length == 2
                && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out month)
                && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out day)
                && month >= 1 && month <= 12 && day >= 1 && day <= (islamic ? 30 : GameCalendar.DaysInMonth(2024, month));
        }
    }

    /// <summary>A stretch of the year the streets are decorated for (issue #785).</summary>
    public sealed class FestivePeriod
    {
        /// <summary>Most motifs one period hangs.</summary>
        public const int MaxMotifs = 6;

        /// <summary>English, translated when shown ("Christmas lights").</summary>
        public string Name { get; internal set; } = string.Empty;

        public CalendarDays Days { get; internal set; }

        /// <summary>The models hung on the lamp columns (full asset ids), in turn along a street.</summary>
        public IReadOnlyList<string> Motifs { get; internal set; } = Array.Empty<string>();

        /// <summary>The prefix of the lights strung over a street (its spans' models are the prefix and a length of <see cref="FestiveLighting.Spans"/>); empty for none.</summary>
        public string Strings { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// A region's calendar (issues #761, #785): the festive lights of its year and
    /// the events its cities hold, from a package's <c>calendars/*.toml</c>. A region
    /// kit names its calendar (<c>calendar = "package/id"</c>, docs/MODDING.md
    /// "Region calendars"); rest days and public holidays stay in the ruleset. Pure.
    /// </summary>
    public sealed class RegionCalendar
    {
        public const string Folder = "calendars/";

        /// <summary>Most periods or events a calendar lists.</summary>
        public const int MaxEntries = 40;

        /// <summary>The package's id, '/' and the calendar's own.</summary>
        public string Id { get; private set; } = string.Empty;

        /// <summary>The festive periods, the first of two on a day before the other.</summary>
        public IReadOnlyList<FestivePeriod> Festive => m_Festive;

        public IReadOnlyList<CityEventSpec> Events => m_Events;

        /// <summary>The countries (ISO codes, upper case) that take it when no region kit of theirs names a calendar.</summary>
        public IReadOnlyList<string> Countries => m_Countries;

        readonly List<string> m_Countries = new List<string>();
        readonly List<FestivePeriod> m_Festive = new List<FestivePeriod>();
        readonly List<CityEventSpec> m_Events = new List<CityEventSpec>();

        /// <summary>Reads one file; null, with the reason in <paramref name="errors"/>, when it is not sound.</summary>
        public static RegionCalendar Parse(string package, string path, string text, List<string> errors)
        {
            RegionCalendar Fail(string why)
            {
                errors?.Add($"{package}: {path}: {why}");
                return null;
            }

            Dictionary<string, object> root;
            try
            {
                root = TomlLite.Parse(text);
            }
            catch (TomlLite.ParseException e)
            {
                return Fail(e.Message);
            }

            foreach (string key in root.Keys)
            {
                if (key != "id" && key != "countries" && key != "festive" && key != "event") return Fail($"unknown key '{key}'");
            }

            if (!(root.TryGetValue("id", out object id) && id is string idText && RegionKit.IsId(idText)))
            {
                return Fail("'id' must be 1 to 40 lower case letters, digits and '-'");
            }

            var calendar = new RegionCalendar { Id = package + "/" + idText };
            if (root.TryGetValue("countries", out object countries))
            {
                if (!(countries is List<object> codes)) return Fail("'countries' must be a list of ISO 3166 codes such as \"KW\"");
                foreach (object code in codes)
                {
                    if (!(code is string c) || c.Length != 2 || !(c[0] >= 'A' && c[0] <= 'Z' && c[1] >= 'A' && c[1] <= 'Z')) return Fail($"country '{code}' is not an ISO 3166 code of two capital letters");
                    calendar.m_Countries.Add(c);
                }
            }

            foreach (Dictionary<string, object> t in Tables(root, "festive"))
            {
                FestivePeriod period = ReadFestive(t, out string bad);
                if (period == null) return Fail($"[[festive]] {calendar.m_Festive.Count + 1}: {bad}");
                calendar.m_Festive.Add(period);
            }

            foreach (Dictionary<string, object> t in Tables(root, "event"))
            {
                CityEventSpec spec = CityEventSpec.Read(t, out string bad);
                if (spec == null) return Fail($"[[event]] {calendar.m_Events.Count + 1}: {bad}");
                foreach (CityEventSpec e in calendar.m_Events)
                {
                    if (e.Id == spec.Id) return Fail($"[[event]] '{spec.Id}' is listed twice");
                }

                calendar.m_Events.Add(spec);
            }

            if (calendar.m_Festive.Count > MaxEntries || calendar.m_Events.Count > MaxEntries) return Fail($"at most {MaxEntries} periods and {MaxEntries} events");
            return calendar;
        }

        static IEnumerable<Dictionary<string, object>> Tables(Dictionary<string, object> root, string key)
        {
            if (!root.TryGetValue(key, out object value)) yield break;
            if (value is System.Collections.IEnumerable list && !(value is string))
            {
                foreach (object item in list)
                {
                    if (item is Dictionary<string, object> t) yield return t;
                }
            }
        }

        static FestivePeriod ReadFestive(Dictionary<string, object> t, out string bad)
        {
            foreach (string key in t.Keys)
            {
                if (key == "name" || key == "motifs" || key == "strings" || Contains(CalendarDays.Keys, key)) continue;
                bad = $"unknown key '{key}'";
                return null;
            }

            var period = new FestivePeriod();
            if (!Text(t, "name", true, out string name, out bad)) return null;
            period.Name = name;
            period.Days = CalendarDays.Read(t, out bad);
            if (period.Days == null) return null;
            if (!Text(t, "strings", false, out string strings, out bad)) return null;
            period.Strings = strings;
            if (t.TryGetValue("motifs", out object raw))
            {
                var motifs = new List<string>();
                if (raw is List<object> list)
                {
                    foreach (object item in list)
                    {
                        if (item is string s && s.IndexOf('/') > 0) motifs.Add(s);
                    }

                    if (motifs.Count != list.Count) motifs.Clear();
                }

                if (motifs.Count == 0 || motifs.Count > FestivePeriod.MaxMotifs)
                {
                    bad = $"'motifs' must be 1 to {FestivePeriod.MaxMotifs} full asset ids, such as \"core.festive/motif-star\"";
                    return null;
                }

                period.Motifs = motifs;
            }

            if (period.Motifs.Count == 0 && period.Strings.Length == 0)
            {
                bad = "it needs 'motifs', 'strings' or both";
                return null;
            }

            return period;
        }

        internal static bool Contains(IReadOnlyList<string> list, string key)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == key) return true;
            }

            return false;
        }

        internal static bool Text(Dictionary<string, object> t, string key, bool required, out string value, out string bad)
        {
            value = string.Empty;
            bad = null;
            if (!t.TryGetValue(key, out object raw))
            {
                if (required) bad = $"'{key}' is needed";
                return !required;
            }

            if (raw is string s && s.Trim().Length > 0 && s.Length <= 200)
            {
                value = s.Trim();
                return true;
            }

            bad = $"'{key}' must be a text of at most 200 characters";
            return false;
        }
    }

    /// <summary>
    /// The calendars of the loaded packages, and the one in force: the region kit's
    /// (<see cref="RegionKit.Calendar"/>), else one that lists the country, else the
    /// world region's (<see cref="For"/>); without one, <see cref="WorldId"/>.
    /// Its events are the world's with the region's over them (the same id replaces).
    /// </summary>
    public sealed class RegionCalendars
    {
        /// <summary>The calendar of a place whose region has none.</summary>
        public const string WorldId = "core.festive/world";

        readonly SortedDictionary<string, RegionCalendar> m_ById = new SortedDictionary<string, RegionCalendar>(StringComparer.Ordinal);

        /// <summary>The running game's calendars; empty until its packages are loaded.</summary>
        public static RegionCalendars Current { get; private set; } = new RegionCalendars();

        /// <summary>Changes when the calendar in force may have changed.</summary>
        public static int Version { get; private set; }

        static string s_InForce = string.Empty;
        static IReadOnlyList<CityEventSpec> s_Events;

        public int Count => m_ById.Count;

        public void Add(RegionCalendar calendar)
        {
            if (calendar != null) m_ById[calendar.Id] = calendar;
        }

        public RegionCalendar Get(string id) => id != null && m_ById.TryGetValue(id, out RegionCalendar c) ? c : null;

        /// <summary>Every <c>calendars/*.toml</c> of the packages in load order. A broken file is left out and reported.</summary>
        public static RegionCalendars Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            var all = new RegionCalendars();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in package.ListFiles())
                {
                    if (!path.StartsWith(RegionCalendar.Folder, StringComparison.Ordinal) || !path.EndsWith(".toml", StringComparison.Ordinal)) continue;
                    all.Add(RegionCalendar.Parse(package.Id, path, package.ReadText(path), errors));
                }
            }

            return all;
        }

        /// <summary>Makes calendars the running game's.</summary>
        public static void Use(RegionCalendars calendars)
        {
            Current = calendars ?? new RegionCalendars();
            Changed();
        }

        /// <summary>
        /// The calendar of a game's place: its country's kit's (a kit that names none keeps the
        /// world's); without a kit, the one that lists the country; else the first active region's:
        /// its own kit's, or without one the calendar most of its countries' kits name. Empty for the world's.
        /// </summary>
        public string For(RegionKitCatalog kits, string country, IReadOnlyList<string> regions)
        {
            RegionKit own = kits?.ForCountry(country);
            if (own != null) return own.Calendar;
            string code = (country ?? string.Empty).Trim().ToUpperInvariant();
            if (code.Length > 0)
            {
                foreach (RegionCalendar c in m_ById.Values)
                {
                    if (RegionCalendar.Contains(c.Countries, code)) return c.Id;
                }
            }

            if (kits == null || regions == null || regions.Count == 0) return string.Empty;
            RegionKit region = kits.ForRegion(regions[0]);
            if (region != null) return region.Calendar;
            var named = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (RegionKit kit in kits.All)
            {
                if (RegionKitCatalog.RegionOf(kit) != regions[0]) continue;
                named.TryGetValue(kit.Calendar, out int n);
                named[kit.Calendar] = n + 1;
            }

            string most = string.Empty;
            int count = 0;
            foreach (KeyValuePair<string, int> kv in named)
            {
                if (kv.Value <= count) continue;
                most = kv.Key;
                count = kv.Value;
            }

            return most;
        }

        /// <summary>Picks the calendar in force for a game's country and active regions.</summary>
        public static void Choose(string country, IReadOnlyList<string> regions) => Force(Current.For(RegionKitCatalog.Current, country, regions));

        /// <summary>Puts a calendar in force by its id (empty: the world's).</summary>
        public static void Force(string id)
        {
            s_InForce = id ?? string.Empty;
            Changed();
        }

        static void Changed()
        {
            s_Events = null;
            Version++;
        }

        /// <summary>The calendar in force, or null when no package has one.</summary>
        public static RegionCalendar InForce => Current.Get(s_InForce) ?? Current.Get(WorldId);

        /// <summary>The events of the calendar in force, the world's first; one of the region's with the same id takes its place.</summary>
        public static IReadOnlyList<CityEventSpec> Events
        {
            get
            {
                if (s_Events != null) return s_Events;
                var events = new List<CityEventSpec>();
                RegionCalendar world = Current.Get(WorldId), own = InForce;
                if (world != null) events.AddRange(world.Events);
                if (own != null && own != world)
                {
                    foreach (CityEventSpec e in own.Events)
                    {
                        int at = events.FindIndex(w => w.Id == e.Id);
                        if (at >= 0) events[at] = e;
                        else events.Add(e);
                    }
                }

                s_Events = events;
                return events;
            }
        }

        /// <summary>The event with an id, or null.</summary>
        public static CityEventSpec FindEvent(string id)
        {
            foreach (CityEventSpec e in Events)
            {
                if (e.Id == id) return e;
            }

            return null;
        }

        /// <summary>What the streets are decorated for on a day: the first period of the calendar in force that holds it (the world's, when it has none of its own); null for none.</summary>
        public static FestivePeriod FestiveOn(int day, bool southern, PublicHolidayCalendar holidays = null)
        {
            RegionCalendar calendar = InForce;
            if (calendar == null) return null;
            if (calendar.Festive.Count == 0) calendar = Current.Get(WorldId);
            if (calendar == null) return null;
            foreach (FestivePeriod p in calendar.Festive)
            {
                if (p.Days.Holds(day, southern, holidays ?? PublicHolidayCalendar.Current)) return p;
            }

            return null;
        }
    }
}
