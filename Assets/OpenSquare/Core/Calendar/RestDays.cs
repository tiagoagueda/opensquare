using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Calendar
{
    /// <summary>
    /// One country's week (issue #773): which weekdays are rest days and which of
    /// them is the main one (Sunday in most of the world, Friday in most Arab
    /// countries, Saturday in Israel and Nepal). Weekdays are Monday = 0 to
    /// Sunday = 6. Immutable.
    /// <para>The rules of the simulation are written for a week that ends in a
    /// Saturday and a Sunday (timetables, opening hours, demand, matches, nights
    /// out). So each real weekday has a <em>part</em> in that week,
    /// <see cref="Part"/>: the main rest day plays the Sunday, any other rest day
    /// the Saturday, the last working day the Friday, the first the Monday. With
    /// Saturday and Sunday off, every day plays itself.</para>
    /// </summary>
    public sealed class WeekShape
    {
        /// <summary>Most rest days a week may have.</summary>
        public const int MaxRestDays = 3;

        /// <summary>Saturday and Sunday, Sunday the main one: what a place without data keeps.</summary>
        public static readonly WeekShape SaturdaySunday = new WeekShape((1 << 5) | (1 << 6), 6);

        readonly byte[] m_Part = new byte[7];
        readonly byte[] m_Night = new byte[7];

        /// <summary>The rest days: bit 0 Monday to bit 6 Sunday.</summary>
        public int RestMask { get; }

        /// <summary>The main rest day: shops shut, the Sunday timetable runs.</summary>
        public int Main { get; }

        /// <param name="restMask">Bit 0 Monday to bit 6 Sunday: one to <see cref="MaxRestDays"/> days.</param>
        /// <param name="main">One of them; -1 for <see cref="UsualMain"/>.</param>
        public WeekShape(int restMask, int main = -1)
        {
            int count = 0;
            for (int d = 0; d < 7; d++) count += (restMask >> d) & 1;
            if ((restMask & ~0x7F) != 0 || count < 1 || count > MaxRestDays) throw new ArgumentOutOfRangeException(nameof(restMask), "a week has one to three rest days");
            if (main < 0) main = UsualMain(restMask);
            if (main > 6 || (restMask & (1 << main)) == 0) throw new ArgumentOutOfRangeException(nameof(main), "the main rest day must be a rest day");
            RestMask = restMask;
            Main = main;
            for (int d = 0; d < 7; d++)
            {
                bool rest = IsRest(d), restTomorrow = IsRest((d + 1) % 7);
                m_Part[d] = (byte)(rest ? (d == main ? 6 : 5) : WorkPart(d));
                // An evening is a Friday's before a rest day, a Saturday's between two, and a Sunday's at the end of them.
                m_Night[d] = (byte)(rest ? (restTomorrow ? 5 : 6) : m_Part[d]);
            }
        }

        /// <summary>The main rest day when none is named: Sunday if it is a rest day, else Friday, else the first from Monday.</summary>
        public static int UsualMain(int restMask)
        {
            if ((restMask & (1 << 6)) != 0) return 6;
            if ((restMask & (1 << 4)) != 0) return 4;
            for (int d = 0; d < 7; d++)
            {
                if ((restMask & (1 << d)) != 0) return d;
            }

            return 6;
        }

        int WorkPart(int d)
        {
            int since = 1, until = 1;
            while (!IsRest((d + 7 - since) % 7)) since++;
            while (!IsRest((d + until) % 7)) until++;
            if (until == 1) return 4;
            if (since == 1) return 0;
            if (until == 2) return 3;
            return since == 2 ? 1 : 2;
        }

        /// <summary>Whether a weekday (Monday = 0) is a rest day.</summary>
        public bool IsRest(int weekday) => (RestMask & (1 << weekday)) != 0;

        /// <summary>The part a weekday plays in a week of Monday to Friday, Saturday and Sunday: 0 to 4 for working days, 5 and 6 for rest days.</summary>
        public int Part(int weekday) => m_Part[weekday];

        /// <summary>The weekday whose nights out this weekday's evening is like.</summary>
        public int NightPart(int weekday) => m_Night[weekday];

        /// <summary>The real weekdays (bit 0 Monday) that play any of the parts in <paramref name="parts"/>: "Monday to Saturday" opening hours are Saturday to Thursday where Friday is the main rest day.</summary>
        public int RealDays(int parts)
        {
            int days = 0;
            for (int d = 0; d < 7; d++)
            {
                if ((parts & (1 << Part(d))) != 0) days |= 1 << d;
            }

            return days;
        }

        /// <summary>
        /// Whether something held on the days in <paramref name="parts"/> (a match on Saturdays) is held on a
        /// weekday: as <see cref="RealDays"/>, but where the only rest day plays the Sunday, it has the Saturday's too.
        /// </summary>
        public bool HoldsOn(int parts, int weekday) =>
            (parts & (1 << Part(weekday))) != 0 || (weekday == Main && RestMask == 1 << Main && (parts & (1 << 5)) != 0);

        /// <summary>Reads a weekday's English name ("friday" or "fri", any case); -1 when it is none.</summary>
        public static int WeekdayOf(string name)
        {
            string s = (name ?? string.Empty).Trim().ToLowerInvariant();
            for (int d = 0; d < 7; d++)
            {
                if (s == s_Names[d] || s == s_Names[d].Substring(0, 3)) return d;
            }

            return -1;
        }

        static readonly string[] s_Names = { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" };

        /// <summary>A weekday's English name, lower case, as in rulesets.</summary>
        public static string NameOf(int weekday) => s_Names[weekday];

        /// <summary>
        /// Reads rest days as rulesets name them. Null, with the reason in
        /// <paramref name="bad"/>, when they are not sound.
        /// </summary>
        public static WeekShape Read(IEnumerable<string> restDays, string main, out string bad)
        {
            bad = null;
            int mask = 0;
            foreach (string name in restDays)
            {
                int d = WeekdayOf(name);
                if (d < 0)
                {
                    bad = $"'{name}' is not a day of the week";
                    return null;
                }

                mask |= 1 << d;
            }

            int count = 0;
            for (int d = 0; d < 7; d++) count += (mask >> d) & 1;
            if (count < 1 || count > MaxRestDays)
            {
                bad = $"a week has 1 to {MaxRestDays} rest days";
                return null;
            }

            int mainDay = -1;
            if (!string.IsNullOrEmpty(main))
            {
                mainDay = WeekdayOf(main);
                if (mainDay < 0 || (mask & (1 << mainDay)) == 0)
                {
                    bad = $"the main rest day '{main}' is not one of the rest days";
                    return null;
                }
            }

            return new WeekShape(mask, mainDay);
        }
    }

    /// <summary>
    /// The rest days in force (issue #773): the ruleset's <c>rest_days</c>, one
    /// week for everywhere or a table of regions by country, taken for the
    /// ruleset's country, else the map's (docs/RULESETS.md "Rest days"). They
    /// follow from the ruleset and the map, so nothing is saved.
    /// </summary>
    public static class RestDays
    {
        static WeekShape s_Default;
        static Dictionary<string, WeekShape> s_ByCountry;
        static string s_RulesetCountry = string.Empty;
        static string s_MapCountry = string.Empty;
        static WeekShape s_Current = WeekShape.SaturdaySunday;

        /// <summary>The week in force.</summary>
        public static WeekShape Current => s_Current;

        /// <summary>The country the week and the public holidays are taken for: the ruleset's, else the map's (ISO code); empty when neither is known.</summary>
        public static string Country { get; private set; } = string.Empty;

        /// <summary>Changes with the week or the country in force, so an answer kept from it knows to look again.</summary>
        public static int Version { get; private set; }

        /// <summary>Sets a ruleset's rest days: <paramref name="all"/> for countries no region names (null: Saturday and Sunday).</summary>
        public static void Set(WeekShape all, IReadOnlyDictionary<string, WeekShape> byCountry, string rulesetCountry)
        {
            s_Default = all;
            s_RulesetCountry = Clean(rulesetCountry);
            s_ByCountry = null;
            if (byCountry != null && byCountry.Count > 0)
            {
                s_ByCountry = new Dictionary<string, WeekShape>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, WeekShape> kv in byCountry) s_ByCountry[Clean(kv.Key)] = kv.Value;
            }

            Choose();
        }

        /// <summary>The country of the running game's map (ISO code), used where the ruleset has none; empty when unknown.</summary>
        public static void SetMapCountry(string country)
        {
            s_MapCountry = Clean(country);
            Choose();
        }

        /// <summary>Back to Saturday and Sunday, with no map.</summary>
        public static void Reset()
        {
            s_MapCountry = string.Empty;
            Set(null, null, null);
        }

        /// <summary>The week of a game in <paramref name="country"/> under the ruleset in force.</summary>
        public static WeekShape For(string country) =>
            s_ByCountry != null && s_ByCountry.TryGetValue(Clean(country), out WeekShape shape) ? shape : s_Default ?? WeekShape.SaturdaySunday;

        static void Choose()
        {
            string country = s_RulesetCountry.Length > 0 ? s_RulesetCountry : s_MapCountry;
            WeekShape shape = For(country);
            if (ReferenceEquals(shape, s_Current) && country == Country) return;
            s_Current = shape;
            Country = country;
            Version++;
        }

        static string Clean(string country) => (country ?? string.Empty).Trim().ToUpperInvariant();

        /// <summary>The real weekday of a day (days since 1 January 1970, a Thursday): Monday = 0 to Sunday = 6.</summary>
        public static int Weekday(long day) => (int)(((day + 3) % 7 + 7) % 7);

        /// <summary>The part a day plays in the week (<see cref="WeekShape.Part"/>): what every rule asks instead of its weekday.</summary>
        public static int Part(long day) => s_Current.Part(Weekday(day));

        /// <summary>Whether a day is a weekly rest day (public holidays are <c>PublicHolidayCalendar</c>'s).</summary>
        public static bool IsRest(long day) => s_Current.IsRest(Weekday(day));
    }
}
