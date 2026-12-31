using System;
using OpenSquare.Core.Calendar;

namespace OpenSquare.Core.Sky
{
    /// <summary>Summer-time rule of a time zone.</summary>
    public enum DaylightSaving : byte
    {
        None,

        /// <summary>European Union: last Sunday of March to last Sunday of October, at 01:00 UTC.</summary>
        European,

        /// <summary>United States and Canada: second Sunday of March to first Sunday of November, at 02:00 local.</summary>
        NorthAmerican,

        // The order below is Tools/climate/build_time_zones.py's too: the shipped table stores these numbers.

        /// <summary>South-eastern Australia: first Sunday of October to first Sunday of April, at 02:00 standard time.</summary>
        Australian,

        /// <summary>New Zealand: last Sunday of September to first Sunday of April, at 02:00 standard time (14:00 UTC, on the Chathams too).</summary>
        NewZealand,

        /// <summary>Chile: the Sundays after the first Saturdays of September (04:00 UTC) and April (03:00 UTC).</summary>
        Chilean,

        /// <summary>Cuba: the North American days, at midnight standard time.</summary>
        Cuban,

        /// <summary>Egypt: last Friday of April to last Thursday of October, at midnight.</summary>
        Egyptian,

        /// <summary>Israel: the Friday before the last Sunday of March to the last Sunday of October, at 02:00 local.</summary>
        Israeli,

        /// <summary>Lebanon: last Sunday of March to last Sunday of October, at midnight.</summary>
        Lebanese,
    }

    /// <summary>A place's civil time: standard offset from UTC and summer-time rule.</summary>
    public readonly struct MapTimeZone
    {
        public readonly int StandardOffsetMinutes;
        public readonly DaylightSaving Saving;

        public MapTimeZone(int standardOffsetMinutes, DaylightSaving saving)
        {
            StandardOffsetMinutes = standardOffsetMinutes;
            Saving = saving;
        }

        public static MapTimeZone Utc => new MapTimeZone(0, DaylightSaving.None);
    }

    /// <summary>
    /// The game's calendar shows local civil time, the time on the clocks of the
    /// place the map is made from. The sun and the moon need UTC.
    ///
    /// Offline: the shipped map of zones (<see cref="WorldTimeZones"/>) has
    /// the IANA zone of every place on land, with its standard offset and
    /// summer-time rule; out at sea it falls back to the nautical zone
    /// (longitude / 15, "Etc/GMT-1" and so on), with no summer time. Countries
    /// of Central Europe that keep the same clocks share "CET". A real map
    /// stores its zone's name in map.json (<see cref="ForMap"/>); one made
    /// before the shipped map knew its place, and so left with the nautical
    /// zone, gets the place's (<see cref="Known"/>).
    /// </summary>
    public static class TimeZones
    {
        /// <summary>The zone invented maps use: they sit in Lisbon.</summary>
        public const string DefaultId = "Europe/Lisbon";

        readonly struct Zone
        {
            public readonly string Id;
            public readonly MapTimeZone Rules;

            public Zone(string id, int offsetMinutes, DaylightSaving saving)
            {
                Id = id;
                Rules = new MapTimeZone(offsetMinutes, saving);
            }
        }

        const DaylightSaving Eu = DaylightSaving.European, Na = DaylightSaving.NorthAmerican, No = DaylightSaving.None;

        // Names older maps may have stored that the shipped map does not use, and a few for a build without it.
        static readonly Zone[] s_Zones =
        {
            new Zone("Etc/UTC", 0, No),
            new Zone("WET", 0, Eu),
            new Zone("CET", 60, Eu),
            new Zone("EET", 120, Eu),
            new Zone("Europe/Lisbon", 0, Eu),
            new Zone("Atlantic/Azores", -60, Eu),
            new Zone("Atlantic/Madeira", 0, Eu),
            new Zone("Atlantic/Canary", 0, Eu),
            new Zone("Atlantic/Faroe", 0, Eu),
            new Zone("Atlantic/Reykjavik", 0, No),
            new Zone("Europe/London", 0, Eu),
            new Zone("Europe/Dublin", 0, Eu),
            new Zone("Europe/Madrid", 60, Eu),
            new Zone("Europe/Paris", 60, Eu),
            new Zone("Europe/Rome", 60, Eu),
            new Zone("Europe/Berlin", 60, Eu),
            new Zone("Europe/Copenhagen", 60, Eu),
            new Zone("Europe/Oslo", 60, Eu),
            new Zone("Europe/Stockholm", 60, Eu),
            new Zone("Europe/Warsaw", 60, Eu),
            new Zone("Europe/Tirane", 60, Eu),
            new Zone("Europe/Skopje", 60, Eu),
            new Zone("Arctic/Longyearbyen", 60, Eu),
            new Zone("Africa/Casablanca", 60, No),
            new Zone("Africa/Algiers", 60, No),
            new Zone("Africa/Tunis", 60, No),
            new Zone("Africa/Tripoli", 120, No),
            new Zone("Europe/Helsinki", 120, Eu),
            new Zone("Europe/Tallinn", 120, Eu),
            new Zone("Europe/Riga", 120, Eu),
            new Zone("Europe/Vilnius", 120, Eu),
            new Zone("Europe/Kyiv", 120, Eu),
            new Zone("Europe/Chisinau", 120, Eu),
            new Zone("Europe/Bucharest", 120, Eu),
            new Zone("Europe/Sofia", 120, Eu),
            new Zone("Europe/Athens", 120, Eu),
            new Zone("Asia/Nicosia", 120, Eu),
            new Zone("Europe/Kaliningrad", 120, No),
            new Zone("Europe/Minsk", 180, No),
            new Zone("Europe/Istanbul", 180, No),
            new Zone("Europe/Moscow", 180, No),
            new Zone("Asia/Tbilisi", 240, No),
            new Zone("Asia/Yerevan", 240, No),
            new Zone("Asia/Baku", 240, No),
            new Zone("America/New_York", -300, Na),
            new Zone("America/Chicago", -360, Na),
            new Zone("America/Denver", -420, Na),
            new Zone("America/Phoenix", -420, No),
            new Zone("America/Los_Angeles", -480, Na),
        };

        /// <summary>The zone of a place.</summary>
        public static MapTimeZone ForPlace(double latitude, double longitude) =>
            TryFromId(IdForPlace(latitude, longitude), out MapTimeZone zone) ? zone : MapTimeZone.Utc;

        /// <summary>
        /// The zone of a map: the one its map.json names when this version
        /// knows it, else the one of its place.
        /// </summary>
        public static MapTimeZone ForMap(string id, double latitude, double longitude) =>
            TryFromId(id, out MapTimeZone zone) ? zone : ForPlace(latitude, longitude);

        /// <summary>
        /// The IANA name of a place's zone, such as "Europe/Lisbon"; the
        /// nautical "Etc/GMT-1" style name out at sea; "Etc/UTC"
        /// for no place.
        /// </summary>
        public static string IdForPlace(double latitude, double longitude)
        {
            if (double.IsNaN(latitude) || double.IsNaN(longitude))
            {
                return "Etc/UTC";
            }

            return WorldTimeZones.Shipped?.At(latitude, longitude) ?? Nautical(longitude);
        }

        /// <summary>
        /// The zone name a map stored, or its place's own when all it stored was
        /// the nautical zone, as maps did before the game knew the zones
        /// outside Europe and the United States (issue #1819).
        /// </summary>
        public static string Known(string id, double latitude, double longitude) =>
            !double.IsNaN(latitude) && !double.IsNaN(longitude) && string.Equals(id, Nautical(longitude), StringComparison.OrdinalIgnoreCase)
                ? IdForPlace(latitude, longitude)
                : id;

        static string Nautical(double longitude)
        {
            int hours = (int)Math.Round(longitude / 15.0);
            // POSIX signs: Etc/GMT-1 is one hour ahead of UTC.
            return hours == 0 ? "Etc/GMT" : "Etc/GMT" + (hours > 0 ? "-" : "+") + Math.Abs(hours).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The rules of a named zone: one of the shipped map's or the table's, "UTC", "Etc/UTC", "Etc/GMT" or "Etc/GMT±N". False for others.</summary>
        public static bool TryFromId(string id, out MapTimeZone zone)
        {
            zone = MapTimeZone.Utc;
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }

            id = id.Trim();
            if (WorldTimeZones.Shipped != null && WorldTimeZones.Shipped.TryRules(id, out zone))
            {
                return true;
            }

            foreach (Zone z in s_Zones)
            {
                if (string.Equals(z.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    zone = z.Rules;
                    return true;
                }
            }

            if (string.Equals(id, "UTC", StringComparison.OrdinalIgnoreCase) || string.Equals(id, "Etc/GMT", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            const string prefix = "Etc/GMT";
            if (id.Length > prefix.Length + 1 && id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                (id[prefix.Length] == '+' || id[prefix.Length] == '-') &&
                int.TryParse(id.Substring(prefix.Length + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int hours) &&
                hours <= 14)
            {
                zone = new MapTimeZone((id[prefix.Length] == '-' ? hours : -hours) * 60, DaylightSaving.None);
                return true;
            }

            return false;
        }

        /// <summary>"UTC+1", "UTC-3:30", "UTC" for an offset in minutes.</summary>
        public static string OffsetText(int offsetMinutes)
        {
            if (offsetMinutes == 0)
            {
                return "UTC";
            }

            int abs = Math.Abs(offsetMinutes);
            string text = "UTC" + (offsetMinutes > 0 ? "+" : "-") + (abs / 60).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return abs % 60 == 0 ? text : text + ":" + (abs % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Minutes to add to UTC to get local time at a local calendar moment.</summary>
        public static int OffsetMinutes(in MapTimeZone zone, long localMs)
        {
            return zone.StandardOffsetMinutes + (IsSummerTime(zone, localMs) ? 60 : 0);
        }

        /// <summary>UTC milliseconds for a local calendar moment.</summary>
        public static long ToUtc(in MapTimeZone zone, long localMs) => localMs - OffsetMinutes(zone, localMs) * GameCalendar.MsPerMinute;

        /// <summary>Local calendar milliseconds for a UTC moment.</summary>
        public static long ToLocal(in MapTimeZone zone, long utcMs)
        {
            long standard = utcMs + zone.StandardOffsetMinutes * GameCalendar.MsPerMinute;
            return InSummer(zone, standard, standard) ? standard + GameCalendar.MsPerHour : standard;
        }

        /// <summary>Whether the clocks are an hour ahead at a local calendar moment (the hour that comes twice in autumn is the first of the two).</summary>
        public static bool IsSummerTime(in MapTimeZone zone, long localMs) => InSummer(zone, localMs, localMs - GameCalendar.MsPerHour);

        /// <summary>Whether summer time has begun at one moment and not ended at another, both in standard time.</summary>
        static bool InSummer(in MapTimeZone zone, long begunMs, long endedMs)
        {
            if (zone.Saving == DaylightSaving.None)
            {
                return false;
            }

            const long hour = GameCalendar.MsPerHour, day = GameCalendar.MsPerDay;
            int year = GameCalendar.YearOf(begunMs);
            long utc = zone.StandardOffsetMinutes * GameCalendar.MsPerMinute; // UTC's hours in local standard time
            long start, end; // in local standard time
            switch (zone.Saving)
            {
                case DaylightSaving.European:
                    start = LastSunday(year, 3) * day + hour + utc;
                    end = LastSunday(year, 10) * day + hour + utc;
                    break;
                case DaylightSaving.Australian:
                    start = NthSunday(year, 10, 1) * day + 2 * hour;
                    end = NthSunday(year, 4, 1) * day + 2 * hour;
                    break;
                case DaylightSaving.NewZealand:
                    start = LastSunday(year, 9) * day - 10 * hour + utc;
                    end = NthSunday(year, 4, 1) * day - 10 * hour + utc;
                    break;
                case DaylightSaving.Chilean:
                    start = SundayFrom(year, 9, 2) * day + 4 * hour + utc;
                    end = SundayFrom(year, 4, 2) * day + 3 * hour + utc;
                    break;
                case DaylightSaving.Cuban:
                    start = NthSunday(year, 3, 2) * day;
                    end = NthSunday(year, 11, 1) * day;
                    break;
                case DaylightSaving.Egyptian:
                    start = LastOf(year, 4, 5) * day;
                    end = LastOf(year, 10, 4) * day + 23 * hour;
                    break;
                case DaylightSaving.Israeli:
                    start = (LastSunday(year, 3) - 2) * day + 2 * hour;
                    end = LastSunday(year, 10) * day + hour;
                    break;
                case DaylightSaving.Lebanese:
                    start = LastSunday(year, 3) * day;
                    end = LastSunday(year, 10) * day - hour;
                    break;
                default:
                    start = NthSunday(year, 3, 2) * day + 2 * hour;
                    end = NthSunday(year, 11, 1) * day + hour;
                    break;
            }

            // In the south summer time runs over the new year.
            return start < end ? begunMs >= start && endedMs < end : begunMs >= start || endedMs < end;
        }

        /// <summary>Day number (days since 1970) of the last Sunday of a month.</summary>
        static long LastSunday(int year, int month) => LastOf(year, month, 0);

        /// <summary>The last day of a month that is a given weekday (0 = Sunday).</summary>
        static long LastOf(int year, int month, int weekday)
        {
            long last = GameCalendar.DaysFromCivil(year, month, GameCalendar.DaysInMonth(year, month));
            return last - (DayOfWeek(last) - weekday + 7) % 7;
        }

        static long NthSunday(int year, int month, int n) => SundayFrom(year, month, 1) + 7 * (n - 1);

        /// <summary>The first Sunday from a day of a month on.</summary>
        static long SundayFrom(int year, int month, int day)
        {
            long from = GameCalendar.DaysFromCivil(year, month, day);
            return from + (7 - DayOfWeek(from)) % 7;
        }

        /// <summary>0 = Sunday. 1 January 1970 was a Thursday.</summary>
        static long DayOfWeek(long dayNumber) => ((dayNumber + 4) % 7 + 7) % 7;
    }
}
