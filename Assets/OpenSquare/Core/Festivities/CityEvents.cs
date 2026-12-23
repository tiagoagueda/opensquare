using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.People;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Festivities
{
    /// <summary>What a city event is (issue #761).</summary>
    public enum CityEventKind : byte
    {
        Festival,
        Market,
        Concert,

        /// <summary>A run round the streets: they close along its route.</summary>
        Race,
    }

    /// <summary>The kinds of place that hold city events: a service type names its own (<c>holds = "square"</c>, docs/RULESETS.md).</summary>
    public static class EventPlaces
    {
        public const string Square = "square";
        public const string Park = "park";

        public static bool IsKnown(string place) => place == Square || place == Park;
    }

    /// <summary>
    /// One event of a region's calendar (issue #761), as data (<c>[[event]]</c> in
    /// <c>calendars/*.toml</c>, docs/MODDING.md "Region calendars"): when it is held,
    /// where, who comes, the streets it closes and what it costs the city.
    /// </summary>
    public sealed class CityEventSpec
    {
        /// <summary>Lower case letters, digits and '-'; saves and the player's choices name it.</summary>
        public string Id { get; internal set; } = string.Empty;

        /// <summary>English, translated when shown ("Weekly market").</summary>
        public string Name { get; internal set; } = string.Empty;

        public CityEventKind Kind { get; internal set; }

        public CalendarDays Days { get; internal set; }

        /// <summary>When it opens, minutes after midnight.</summary>
        public int StartMinute { get; internal set; } = 10 * 60;

        /// <summary>How long it lasts, minutes.</summary>
        public int DurationMinutes { get; internal set; } = 6 * 60;

        /// <summary>How long one person stays, minutes; as long as the event for a concert or a race.</summary>
        public int StayMinutes { get; internal set; } = 90;

        /// <summary>Thousandths of the residents in reach (aged 12 and over) who go.</summary>
        public int DrawPermille { get; internal set; } = 50;

        /// <summary>People from outside, per cent of the residents who go.</summary>
        public int VisitorsPercent { get; internal set; }

        /// <summary>The most people it holds, residents and visitors.</summary>
        public int Capacity { get; internal set; } = 5000;

        /// <summary>How far its residents come from, metres in a straight line; 0 for the whole city.</summary>
        public int CatchmentMetres { get; internal set; }

        /// <summary>The city holds it from this many residents on.</summary>
        public int MinPopulation { get; internal set; }

        /// <summary>The places that may hold it (<see cref="EventPlaces"/>), the first the best.</summary>
        public IReadOnlyList<string> Places { get; internal set; } = new[] { EventPlaces.Square, EventPlaces.Park };

        /// <summary>The streets within this distance of the place close to vehicles while it is on, metres; 0 for none.</summary>
        public int ClosesMetres { get; internal set; }

        /// <summary>For a race: about how long its route is, metres.</summary>
        public int RouteMetres { get; internal set; }

        /// <summary>The service categories it should have near ("police", "health"); without one of them it draws half the people.</summary>
        public IReadOnlyList<string> Needs { get; internal set; } = Array.Empty<string>();

        /// <summary>What it costs the city each day: stewards, stages, cleaning; and more for each person who comes.</summary>
        public long CostCents { get; internal set; }
        public long CostCentsPerHead { get; internal set; }

        /// <summary>What stalls, licences and entries bring in for each person who comes.</summary>
        public long IncomeCentsPerHead { get; internal set; }

        /// <summary>Held on the same day most weeks: worth no notice of its own.</summary>
        public bool Regular => Days != null && Days.Parts != 0 && Days.WeekOfSeason == 0 && Days.EveryWeeks <= 2;

        /// <summary>The latest an event may end, minutes from the start of its day: 02:00 the next night.</summary>
        public const int LatestEnd = 26 * 60;

        static readonly string[] s_Keys =
        {
            "id", "name", "kind", "start", "hours", "stay", "draw", "visitors", "capacity", "catchment", "population", "places", "closes",
            "route", "needs", "cost", "cost_per_head", "income_per_head",
        };

        /// <summary>Reads one <c>[[event]]</c>; null, with the reason, when it is not sound.</summary>
        internal static CityEventSpec Read(Dictionary<string, object> t, out string bad)
        {
            foreach (string key in t.Keys)
            {
                if (RegionCalendar.Contains(s_Keys, key) || RegionCalendar.Contains(CalendarDays.Keys, key)) continue;
                bad = $"unknown key '{key}'";
                return null;
            }

            var e = new CityEventSpec();
            if (!RegionCalendar.Text(t, "id", true, out string id, out bad)) return null;
            if (!Regions.RegionKit.IsId(id))
            {
                bad = $"'{id}' is not an id: lower case letters, digits and '-'";
                return null;
            }

            e.Id = id;
            if (!RegionCalendar.Text(t, "name", true, out string name, out bad)) return null;
            e.Name = name;
            if (!RegionCalendar.Text(t, "kind", true, out string kindText, out bad)) return null;
            if (!char.IsLetter(kindText[0]) || !Enum.TryParse(kindText, true, out CityEventKind kind) || !Enum.IsDefined(typeof(CityEventKind), kind))
            {
                bad = "'kind' must be \"festival\", \"market\", \"concert\" or \"race\"";
                return null;
            }

            e.Kind = kind;
            e.Days = CalendarDays.Read(t, out bad);
            if (e.Days == null) return null;

            if (!RegionCalendar.Text(t, "start", true, out string startText, out bad)) return null;
            string[] parts = startText.Split(':');
            if (parts.Length != 2
                || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int hour)
                || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minute)
                || hour > 23 || minute > 59)
            {
                bad = "'start' must be a time \"HH:MM\"";
                return null;
            }

            e.StartMinute = hour * 60 + minute;
            if (!Number(t, "hours", 6, 0.5, 18, out double hours, out bad)) return null;
            e.DurationMinutes = (int)Math.Round(hours * 60, MidpointRounding.ToEven);
            if (e.StartMinute + e.DurationMinutes > LatestEnd)
            {
                bad = "it must end by 02:00";
                return null;
            }

            bool whole = kind == CityEventKind.Concert || kind == CityEventKind.Race;
            if (!CalendarDays.Whole(t, "stay", whole ? e.DurationMinutes : Math.Min(90, e.DurationMinutes), 15, 18 * 60, out int stay, out bad)) return null;
            e.StayMinutes = Math.Min(stay, e.DurationMinutes);
            if (!CalendarDays.Whole(t, "draw", 50, 0, 1000, out int draw, out bad)) return null;
            e.DrawPermille = draw;
            if (!CalendarDays.Whole(t, "visitors", 0, 0, 500, out int visitors, out bad)) return null;
            e.VisitorsPercent = visitors;
            if (!CalendarDays.Whole(t, "capacity", 5000, 1, 1_000_000, out int capacity, out bad)) return null;
            e.Capacity = capacity;
            if (!CalendarDays.Whole(t, "catchment", 0, 0, 200_000, out int catchment, out bad)) return null;
            e.CatchmentMetres = catchment;
            if (!CalendarDays.Whole(t, "population", 0, 0, 100_000_000, out int population, out bad)) return null;
            e.MinPopulation = population;
            if (!CalendarDays.Whole(t, "closes", 0, 0, 500, out int closes, out bad)) return null;
            e.ClosesMetres = closes;
            if (!CalendarDays.Whole(t, "route", 0, 0, RaceRoute.MaxMetres, out int route, out bad)) return null;
            if ((kind == CityEventKind.Race) != (route > 0))
            {
                bad = "'route' (metres) goes with a race, and a race needs it";
                return null;
            }

            e.RouteMetres = route;
            if (!Number(t, "cost", 0, 0, 1e9, out double cost, out bad)) return null;
            if (!Number(t, "cost_per_head", 0, 0, 1e4, out double perHead, out bad)) return null;
            if (!Number(t, "income_per_head", 0, 0, 1e4, out double income, out bad)) return null;
            e.CostCents = (long)Math.Round(cost * 100, MidpointRounding.ToEven);
            e.CostCentsPerHead = (long)Math.Round(perHead * 100, MidpointRounding.ToEven);
            e.IncomeCentsPerHead = (long)Math.Round(income * 100, MidpointRounding.ToEven);

            if (!Words(t, "places", out List<string> places, out bad)) return null;
            if (places != null)
            {
                foreach (string place in places)
                {
                    if (EventPlaces.IsKnown(place)) continue;
                    bad = "'places' must be a list of \"square\" and \"park\"";
                    return null;
                }

                if (places.Count == 0)
                {
                    bad = "'places' must name a place";
                    return null;
                }

                e.Places = places;
            }

            if (!Words(t, "needs", out List<string> needs, out bad)) return null;
            if (needs != null) e.Needs = needs;
            return e;
        }

        static bool Words(Dictionary<string, object> t, string key, out List<string> words, out string bad)
        {
            words = null;
            bad = null;
            if (!t.TryGetValue(key, out object raw)) return true;
            if (raw is List<object> list && list.Count <= 8)
            {
                words = new List<string>();
                foreach (object item in list)
                {
                    if (item is string s && s.Length > 0 && s.Length <= 40 && !words.Contains(s)) words.Add(s);
                }

                if (words.Count == list.Count) return true;
            }

            bad = $"'{key}' must be a list of names";
            return false;
        }

        static bool Number(Dictionary<string, object> t, string key, double fallback, double min, double max, out double value, out string bad)
        {
            value = fallback;
            bad = null;
            if (!t.TryGetValue(key, out object raw)) return true;
            if (raw is long l) value = l;
            else if (raw is double d) value = d;
            else value = double.NaN;
            if (value >= min && value <= max) return true;
            bad = $"'{key}' must be a number from {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)}";
            return false;
        }
    }

    /// <summary>A place of the city that can hold events: a town square, a park.</summary>
    public struct EventHost
    {
        /// <summary>The service building's id.</summary>
        public int Id;

        /// <summary>Which kind of place (<see cref="EventPlaces"/>).</summary>
        public string Place;

        /// <summary>How many it serves at once: the larger is chosen first.</summary>
        public int Capacity;
    }

    /// <summary>
    /// The rules of city events (issue #761), pure and whole-numbered so every
    /// machine holds the same events with the same crowds: when one is held,
    /// where, how many come and when they travel. Who goes is drawn as for
    /// sports events (<c>SportsEvents.Choose</c>).
    /// </summary>
    public static class CityEvents
    {
        /// <summary>Whether an event is on its calendar on <paramref name="day"/> in a city of <paramref name="population"/>.</summary>
        public static bool IsDue(CityEventSpec spec, int day, bool southern, PublicHolidayCalendar holidays, long population) =>
            spec?.Days != null && population >= spec.MinPopulation && spec.Days.Holds(day, southern, holidays);

        /// <summary>
        /// The place that holds an event, or 0 for none: the player's choice
        /// while it stands and is of a kind that may hold it; else the first
        /// kind it asks for that the city has, the largest of them not busy
        /// today, the lower id of two alike. Where all are busy, it shares.
        /// </summary>
        public static int ChooseHost(CityEventSpec spec, IReadOnlyList<EventHost> hosts, int preferred, ICollection<int> busy)
        {
            if (spec == null || hosts == null) return 0;
            foreach (EventHost h in hosts)
            {
                if (preferred != 0 && h.Id == preferred && RegionCalendar.Contains(spec.Places, h.Place)) return h.Id;
            }

            for (int pass = 0; pass < 2; pass++)
            {
                foreach (string place in spec.Places)
                {
                    EventHost best = default;
                    foreach (EventHost h in hosts)
                    {
                        if (h.Place != place || (pass == 0 && busy != null && busy.Contains(h.Id))) continue;
                        if (best.Id == 0 || h.Capacity > best.Capacity || (h.Capacity == best.Capacity && h.Id < best.Id)) best = h;
                    }

                    if (best.Id != 0) return best.Id;
                }
            }

            return 0;
        }

        /// <summary>
        /// How many come: the event's draw of the <paramref name="interested"/>
        /// residents in reach and visitors from outside on top, cut by bad
        /// weather (<paramref name="weatherPercent"/>: half of the cut in
        /// leisure trips, as at an open-air match), halved without the services
        /// it needs near, and kept within its capacity, residents first.
        /// </summary>
        public static (int residents, int visitors) Attendance(CityEventSpec spec, int interested, int weatherPercent, bool covered)
        {
            if (spec == null || interested <= 0) return (0, 0);
            long percent = (100 + Math.Max(0, Math.Min(100, weatherPercent))) / 2;
            long residents = (long)interested * spec.DrawPermille / 1000 * percent / 100;
            if (!covered) residents /= 2;
            long visitors = residents * spec.VisitorsPercent / 100;
            residents = Math.Min(residents, spec.Capacity);
            visitors = Math.Min(visitors, spec.Capacity - residents);
            return ((int)residents, (int)visitors);
        }

        /// <summary>When someone gets there, minutes from the start of the day: spread over the event so that they stay their time; to a concert or a race, up to half an hour before it starts.</summary>
        public static int ArriveMinute(CityEventSpec spec, ulong draw)
        {
            int slack = spec.DurationMinutes - spec.StayMinutes;
            return slack <= 0 ? spec.StartMinute - (int)(draw % 31) : spec.StartMinute + (int)(draw % (ulong)(slack + 1));
        }

        /// <summary>When they set off from home.</summary>
        public static int LeaveMinute(CityEventSpec spec, int travelSeconds, ulong draw) =>
            Math.Max(5 * 60, ArriveMinute(spec, draw) - (travelSeconds + 59) / 60);

        /// <summary>When they set off home again: after their stay, never before the end of a concert or a race.</summary>
        public static int BackMinute(CityEventSpec spec, ulong draw) =>
            spec.StayMinutes >= spec.DurationMinutes
                ? spec.StartMinute + spec.DurationMinutes + (int)((draw >> 8) % 25)
                : ArriveMinute(spec, draw) + spec.StayMinutes;

        /// <summary>The visitors from outside, in waves over the event so they do not all come at its opening: start minute and people of each.</summary>
        public static List<(int startMinute, int people)> VisitorWaves(int startMinute, int durationMinutes, int stayMinutes, int visitors)
        {
            var waves = new List<(int, int)>();
            if (visitors <= 0) return waves;
            int count = Math.Max(1, Math.Min(6, durationMinutes / Math.Max(1, stayMinutes)));
            for (int i = 0; i < count; i++)
            {
                int people = visitors * (i + 1) / count - visitors * i / count;
                if (people > 0) waves.Add((startMinute + i * stayMinutes, people));
            }

            return waves;
        }

        /// <summary>What an event's draws are told apart by: the same on every machine, and none of a sports venue's (small numbers).</summary>
        public static int Salt(string eventId)
        {
            uint hash = 2166136261;
            foreach (char c in eventId ?? string.Empty) hash = unchecked((hash ^ c) * 16777619);
            return (int)(hash & 0xFFFFFF) + 1000;
        }

        /// <summary>The next day after <paramref name="today"/>, up to a year on, an event is due; -1 for none.</summary>
        public static int NextDay(CityEventSpec spec, int today, bool southern, PublicHolidayCalendar holidays, long population)
        {
            for (int d = today + 1; d <= today + 366; d++)
            {
                if (IsDue(spec, d, southern, holidays, population)) return d;
            }

            return -1;
        }
    }

    /// <summary>One city event held: where, when, the crowd, the money and the streets it closes.</summary>
    public sealed class CityEventRecord
    {
        /// <summary>How long before it opens its streets close, and how long after it ends they stay shut, minutes.</summary>
        public const int CloseBeforeMinutes = 60, CloseAfterMinutes = 30;

        /// <summary>Most segments one event closes.</summary>
        public const int MaxRoads = 2000;

        public int Day;

        /// <summary>The event's <see cref="CityEventSpec.Id"/>, and its name when it was held (its region's calendar may be gone when it is shown).</summary>
        public string EventId = string.Empty;
        public string Name = string.Empty;
        public CityEventKind Kind;

        /// <summary>The service building that held it.</summary>
        public int HostId;
        public int StartMinute;
        public int DurationMinutes;
        public int StayMinutes;
        public int Residents;
        public int Visitors;

        /// <summary>Resident trips there sent to traffic (the sample at faster paces).</summary>
        public int Trips;
        public long CostCents;
        public long IncomeCents;

        /// <summary>The services it needs were near.</summary>
        public bool Covered = true;

        /// <summary>A race's route, metres.</summary>
        public int RouteMetres;

        /// <summary>The road segments it closes, by persistent id.</summary>
        public ulong[] Roads = Array.Empty<ulong>();

        /// <summary>They are closed now.</summary>
        public bool Shut;

        public int Attendance => Residents + Visitors;

        public long OpensMs => Day * GameCalendar.MsPerDay + StartMinute * GameCalendar.MsPerMinute;
        public long EndsMs => OpensMs + DurationMinutes * GameCalendar.MsPerMinute;

        /// <summary>Whether its streets should be closed at a moment.</summary>
        public bool ShutAt(long calendarMs) =>
            Roads.Length > 0
            && calendarMs >= OpensMs - CloseBeforeMinutes * GameCalendar.MsPerMinute
            && calendarMs < EndsMs + CloseAfterMinutes * GameCalendar.MsPerMinute;

        /// <summary>Whether it is on at a moment.</summary>
        public bool OnAt(long calendarMs) => calendarMs >= OpensMs && calendarMs < EndsMs;
    }

    /// <summary>
    /// The city's events so far and the player's choices about them (issue
    /// #761): kinds switched off, places picked by hand, the latest held with
    /// the streets they close, and totals. Saved (<c>events.city</c>).
    /// </summary>
    public sealed class CityEventLog
    {
        /// <summary>Latest events kept.</summary>
        public const int RecentCount = 40;

        readonly SortedSet<string> m_Off = new SortedSet<string>(StringComparer.Ordinal);
        readonly SortedDictionary<string, int> m_Hosts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly List<CityEventRecord> m_Recent = new List<CityEventRecord>();

        /// <summary>The last day events were held for (a loaded game does not hold a day twice); int.MinValue for none.</summary>
        public int LastDay { get; set; } = int.MinValue;

        public int Events { get; private set; }
        public long Attendance { get; private set; }
        public long CostCents { get; private set; }
        public long IncomeCents { get; private set; }

        /// <summary>Changes with every event held and every choice of the player's, so a panel knows when to draw again. Not saved.</summary>
        public long Changes { get; private set; }

        /// <summary>Oldest first.</summary>
        public IReadOnlyList<CityEventRecord> Recent => m_Recent;

        /// <summary>Whether the player lets an event be held.</summary>
        public bool IsOn(string eventId) => !m_Off.Contains(eventId);

        public void SetOn(string eventId, bool on)
        {
            Changes++;
            if (on) m_Off.Remove(eventId);
            else m_Off.Add(eventId);
        }

        /// <summary>The place the player picked for an event, 0 when the game picks.</summary>
        public int HostOf(string eventId) => m_Hosts.TryGetValue(eventId, out int id) ? id : 0;

        public void SetHost(string eventId, int hostId)
        {
            Changes++;
            if (hostId <= 0) m_Hosts.Remove(eventId);
            else m_Hosts[eventId] = hostId;
        }

        public void Add(CityEventRecord r)
        {
            Changes++;
            Events++;
            Attendance += r.Attendance;
            CostCents += r.CostCents;
            IncomeCents += r.IncomeCents;
            m_Recent.Add(r);
            // The oldest go, but none whose streets are still to open again.
            while (m_Recent.Count > RecentCount && !m_Recent[0].Shut) m_Recent.RemoveAt(0);
        }

        /// <summary>
        /// Closes and opens streets for the moment: true when a record's
        /// streets changed, so the lanes must be laid again.
        /// </summary>
        public bool Update(long calendarMs)
        {
            bool changed = false;
            foreach (CityEventRecord r in m_Recent)
            {
                bool shut = r.ShutAt(calendarMs);
                if (shut == r.Shut) continue;
                r.Shut = shut;
                changed = true;
            }

            return changed;
        }

        /// <summary>The event with an id on a day, or null.</summary>
        public CityEventRecord Find(string eventId, int day)
        {
            for (int i = m_Recent.Count - 1; i >= 0; i--)
            {
                if (m_Recent[i].Day == day && m_Recent[i].EventId == eventId) return m_Recent[i];
            }

            return null;
        }

        const int FormatVersion = 1;

        public void Write(BinaryWriter o)
        {
            o.Write(FormatVersion);
            o.Write(LastDay);
            o.Write(Events);
            o.Write(Attendance);
            o.Write(CostCents);
            o.Write(IncomeCents);
            o.Write(m_Off.Count);
            foreach (string id in m_Off) o.Write(id);
            o.Write(m_Hosts.Count);
            foreach (KeyValuePair<string, int> kv in m_Hosts)
            {
                o.Write(kv.Key);
                o.Write(kv.Value);
            }

            o.Write(m_Recent.Count);
            foreach (CityEventRecord r in m_Recent)
            {
                o.Write(r.Day);
                o.Write(r.EventId ?? string.Empty);
                o.Write(r.Name ?? string.Empty);
                o.Write((byte)r.Kind);
                o.Write(r.HostId);
                o.Write(r.StartMinute);
                o.Write(r.DurationMinutes);
                o.Write(r.StayMinutes);
                o.Write(r.Residents);
                o.Write(r.Visitors);
                o.Write(r.Trips);
                o.Write(r.CostCents);
                o.Write(r.IncomeCents);
                o.Write(r.Covered);
                o.Write(r.RouteMetres);
                o.Write(r.Shut);
                o.Write(r.Roads.Length);
                foreach (ulong road in r.Roads) o.Write(road);
            }
        }

        public static CityEventLog Read(BinaryReader i)
        {
            int version = i.ReadInt32();
            if (version < 1 || version > FormatVersion) throw new InvalidDataException($"city events format {version} is newer than this game reads");
            var log = new CityEventLog
            {
                LastDay = i.ReadInt32(),
                Events = i.ReadInt32(),
                Attendance = i.ReadInt64(),
                CostCents = i.ReadInt64(),
                IncomeCents = i.ReadInt64(),
            };
            int off = BoundedRead.Count(i, 1, 10_000, "the events switched off");
            for (int k = 0; k < off; k++) log.m_Off.Add(i.ReadString());
            int hosts = BoundedRead.Count(i, 5, 10_000, "the events' places");
            for (int k = 0; k < hosts; k++)
            {
                string id = i.ReadString();
                log.m_Hosts[id] = i.ReadInt32();
            }

            int recent = BoundedRead.Count(i, 60, 10_000, "the city's events");
            for (int k = 0; k < recent; k++)
            {
                var r = new CityEventRecord
                {
                    Day = i.ReadInt32(),
                    EventId = i.ReadString(),
                    Name = i.ReadString(),
                    Kind = (CityEventKind)i.ReadByte(),
                    HostId = i.ReadInt32(),
                    StartMinute = i.ReadInt32(),
                    DurationMinutes = i.ReadInt32(),
                    StayMinutes = i.ReadInt32(),
                    Residents = i.ReadInt32(),
                    Visitors = i.ReadInt32(),
                    Trips = i.ReadInt32(),
                    CostCents = i.ReadInt64(),
                    IncomeCents = i.ReadInt64(),
                    Covered = i.ReadBoolean(),
                    RouteMetres = i.ReadInt32(),
                    Shut = i.ReadBoolean(),
                };
                r.Roads = new ulong[BoundedRead.Count(i, 8, CityEventRecord.MaxRoads, "an event's streets")];
                for (int n = 0; n < r.Roads.Length; n++) r.Roads[n] = i.ReadUInt64();
                log.m_Recent.Add(r);
            }

            return log;
        }
    }
}
