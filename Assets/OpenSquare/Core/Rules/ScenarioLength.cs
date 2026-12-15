using System;
using OpenSquare.Core.Calendar;

namespace OpenSquare.Core.Rules
{
    /// <summary>
    /// How long a scenario takes to play (#652), for its card: from its start
    /// to its latest objective deadline, at its calendar pace, at 4× speed.
    /// Computed, never written in the scenario file, so it cannot go stale.
    /// </summary>
    public static class ScenarioLength
    {
        /// <summary>The game speed the card's length is given at.</summary>
        public const int CardSpeed = 4;

        /// <summary>
        /// Hours of play at <see cref="CardSpeed"/>, or null when it cannot be
        /// worked out: no deadline, no start, or a deadline before the start.
        /// <paramref name="pace"/> is the scenario's (simulated days per hour
        /// of play at 1×); without one the new game's default, a month an hour.
        /// </summary>
        public static double? HoursAtCardSpeed(long? startMs, long? latestDeadlineMs, CalendarPace? pace)
        {
            if (startMs is not long start || latestDeadlineMs is not long end || end <= start)
            {
                return null;
            }

            double days = (end - start) / (double)GameCalendar.MsPerDay;
            int daysPerHour = (int)(pace ?? CalendarPace.MonthPerHour);
            return days / (daysPerHour * (double)CardSpeed);
        }

        /// <summary>
        /// The hours rounded for a card: whole hours from 1 up, halves below
        /// (never 0: "half an hour" is the least). Null stays null.
        /// </summary>
        public static double? Rounded(double? hours)
        {
            if (hours is not double h || double.IsNaN(h) || double.IsInfinity(h) || h <= 0)
            {
                return null;
            }

            return h >= 1 ? Math.Round(h, MidpointRounding.AwayFromZero) : Math.Max(0.5, Math.Round(h * 2, MidpointRounding.AwayFromZero) / 2);
        }
    }
}
