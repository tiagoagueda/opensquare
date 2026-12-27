using System;

namespace OpenSquare.Core.Underground
{
    /// <summary>When a foot or cycle tunnel is shut at night (#1679). Minutes of the day.</summary>
    public static class NightClosing
    {
        public const int MinutesPerDay = 24 * 60;

        /// <summary>
        /// Whether it is shut at a minute of the day: from <paramref name="from"/> up to
        /// <paramref name="to"/>, over midnight when that is earlier. The same minute twice never shuts it.
        /// </summary>
        public static bool IsShut(int from, int to, int minute)
        {
            from = Wrap(from);
            to = Wrap(to);
            minute = Wrap(minute);
            return from < to ? minute >= from && minute < to : from > to && (minute >= from || minute < to);
        }

        static int Wrap(int minute) => ((minute % MinutesPerDay) + MinutesPerDay) % MinutesPerDay;

        /// <summary>"22:00" or "22" as minutes of the day.</summary>
        public static bool TryParse(string text, out int minute)
        {
            minute = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split(':');
            if (parts.Length > 2 || !int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int hour) || hour > 23) return false;
            int m = 0;
            if (parts.Length == 2 && (!int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out m) || m > 59)) return false;
            minute = hour * 60 + m;
            return true;
        }
    }
}
