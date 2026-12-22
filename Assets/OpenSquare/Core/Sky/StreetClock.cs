using System;
using OpenSquare.Core.Calendar;

namespace OpenSquare.Core.Sky
{
    /// <summary>
    /// Day and night at their own speed (#711). At the faster calendar paces a
    /// calendar day passes in a couple of minutes, so a sky and street lights
    /// that followed the calendar would flicker between day and night. The
    /// street clock keeps the hour of day moving at no more than one day in
    /// <see cref="StreetDaySeconds"/> of play, whatever the calendar pace;
    /// the date (season, sun's height for the time of year) still follows the
    /// calendar. It is a view of the movement clock, never read by the
    /// simulation, so it cannot change what is saved or simulated.
    /// </summary>
    public static class StreetClock
    {
        /// <summary>Seconds of play one street day lasts when the calendar is faster than that.</summary>
        public const double StreetDaySeconds = 480.0;

        /// <summary>The hour of day the street clock had at tick 0: eight in the morning.</summary>
        public const long FirstHourMs = 8L * GameCalendar.MsPerHour;

        /// <summary>True when the street day is slower than the calendar day at this pace.</summary>
        public static bool IsDecoupled(CalendarPace pace) => CalendarDaySeconds(pace) < StreetDaySeconds;

        /// <summary>Seconds of play one calendar day lasts at this pace.</summary>
        public static double CalendarDaySeconds(CalendarPace pace)
        {
            int perHour = Math.Max(1, (int)pace);
            return 3600.0 / perHour;
        }

        /// <summary>
        /// The calendar moment to draw the sky and lights at. At paces whose day
        /// lasts <see cref="StreetDaySeconds"/> or more, the calendar moment itself.
        /// Faster, the calendar's day with the hour of the street clock, which
        /// turns once in <see cref="StreetDaySeconds"/> from the day the clock
        /// had at tick 0 (<paramref name="startMsOfDay"/>) and does not jump at midnight.
        /// </summary>
        public static long ShownMs(long calendarMs, CalendarPace pace, ulong tick, long startMsOfDay)
        {
            if (!IsDecoupled(pace)) return calendarMs;
            return GameCalendar.DayNumber(calendarMs) * GameCalendar.MsPerDay + StreetMsOfDay(tick, startMsOfDay);
        }

        /// <summary>Millisecond of the street day after <paramref name="tick"/> ticks.</summary>
        public static long StreetMsOfDay(ulong tick, long startMsOfDay)
        {
            double seconds = tick / (double)SimConstants.TicksPerSecond;
            double fraction = (seconds % StreetDaySeconds) / StreetDaySeconds;
            long ms = startMsOfDay + (long)(fraction * GameCalendar.MsPerDay);
            return ms % GameCalendar.MsPerDay;
        }

        /// <summary>
        /// The start hour that puts the street clock at <paramref name="msOfDay"/> after
        /// <paramref name="tick"/> ticks, so a time asked for (-ostime) shows at the fast
        /// paces too, where moving the calendar alone leaves the sky at the street clock's hour.
        /// </summary>
        public static long StartFor(ulong tick, long msOfDay)
        {
            long turned = StreetMsOfDay(tick, 0);
            long start = (msOfDay - turned) % GameCalendar.MsPerDay;
            return start < 0 ? start + GameCalendar.MsPerDay : start;
        }
    }
}
