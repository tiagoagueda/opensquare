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

    /// <summary>
    /// Where the street clock stands (#711), anchored to the calendar: when a city opens (a new game, a
    /// loaded save, whatever tick it carries) and when the pace turns from a slow one to a fast one, the
    /// street clock starts at the calendar's hour, then runs its own day of <see cref="StreetClock.StreetDaySeconds"/>.
    /// So the sky agrees with the top bar's hour at those moments, instead of standing wherever the tick
    /// alone would put it. One per sky view; <see cref="Reset"/> when another city opens.
    /// </summary>
    public sealed class StreetClockAnchor
    {
        /// <summary>More ticks than this between two frames is a game opened, not play: a street day's worth.</summary>
        public const ulong LeapTicks = (ulong)(StreetClock.StreetDaySeconds * SimConstants.TicksPerSecond);

        bool m_Anchored;
        CalendarPace m_Pace;
        ulong m_LastTick;

        /// <summary>The street clock's hour at tick 0 that the current anchor gives (milliseconds of the day).</summary>
        public long StartMs { get; private set; } = StreetClock.FirstHourMs;

        /// <summary>The calendar moment to draw the sky at, anchoring first where it must.</summary>
        public long Shown(long calendarMs, CalendarPace pace, ulong tick)
        {
            // A tick that runs backwards, or leaps more than a street day at once, is another game opened in the same world.
            bool reopened = m_Anchored && (tick < m_LastTick || tick - m_LastTick > LeapTicks);
            bool turnedFast = m_Anchored && StreetClock.IsDecoupled(pace) && !StreetClock.IsDecoupled(m_Pace);
            if (!m_Anchored || reopened || turnedFast)
            {
                Anchor(tick, MsOfDay(calendarMs));
            }

            m_Pace = pace;
            m_LastTick = tick;
            return StreetClock.ShownMs(calendarMs, pace, tick, StartMs);
        }

        /// <summary>Turns the street clock to <paramref name="msOfDay"/> at <paramref name="tick"/> (-ostime, or the calendar's hour).</summary>
        public void Anchor(ulong tick, long msOfDay)
        {
            StartMs = StreetClock.StartFor(tick, msOfDay);
            m_Anchored = true;
            m_LastTick = tick;
        }

        /// <summary>Forgets the anchor: the next frame anchors to the calendar again (another city opened).</summary>
        public void Reset() => m_Anchored = false;

        static long MsOfDay(long calendarMs)
        {
            long ms = calendarMs % GameCalendar.MsPerDay;
            return ms < 0 ? ms + GameCalendar.MsPerDay : ms;
        }
    }
}
