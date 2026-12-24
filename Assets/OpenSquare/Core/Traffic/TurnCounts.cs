using System;

namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// How many road users a junction let through on each turn (issue #728): which way the
    /// traffic of each road goes, for the junction card's advice (<see cref="JunctionAdvice"/>).
    /// Counted beside <see cref="ApproachWaits"/>; statistics only: the traffic never reads
    /// them, they start again with the traffic (a road edit, a load) and are not saved.
    /// </summary>
    public sealed class TurnCounts
    {
        readonly int[] m_Count;

        public TurnCounts(int turns) => m_Count = new int[Math.Max(0, turns)];

        /// <summary>Notes one road user let through on <paramref name="turn"/>.</summary>
        public void Record(int turn)
        {
            if ((uint)turn < (uint)m_Count.Length && m_Count[turn] < int.MaxValue) m_Count[turn]++;
        }

        /// <summary>How many went through on a turn since the traffic was made or loaded.</summary>
        public int At(int turn) => (uint)turn < (uint)m_Count.Length ? m_Count[turn] : 0;
    }

    /// <summary>What the roads into a junction carry at their busiest, from the hours kept (<see cref="WaitHistory{TKey}"/>).</summary>
    public static class JunctionFlows
    {
        /// <summary>The shortest stretch a flow is measured over, seconds of movement: at a fast calendar an hour is a few seconds, too short to say.</summary>
        public const double WindowSeconds = 300;

        /// <summary>
        /// The busiest stretch of at least <see cref="WindowSeconds"/> (or all there is) in the hours of a
        /// junction's roads, oldest first. <paramref name="secondsPerHour"/> is how long traffic moves in one calendar
        /// hour, so a flow is vehicles per hour of movement, the hour signals and gaps are timed in.
        /// </summary>
        /// <param name="vehicles">Per road, the vehicles through in each hour.</param>
        /// <param name="perHour">Filled with each road's flow, vehicles an hour.</param>
        /// <returns>False when nobody has come through in any hour.</returns>
        public static bool Busiest(int[][] vehicles, double secondsPerHour, double[] perHour)
        {
            if (vehicles == null || vehicles.Length == 0 || secondsPerHour <= 0) return false;
            int hours = vehicles[0].Length, first = hours;
            var all = new long[hours];
            for (int h = 0; h < hours; h++)
            {
                foreach (int[] road in vehicles) all[h] += road[h];
                if (all[h] > 0 && first == hours) first = h;
            }

            if (first == hours) return false;
            int span = hours - first;
            int window = (int)Math.Min(span, Math.Max(1, Math.Ceiling(WindowSeconds / secondsPerHour)));
            long sum = 0, best = -1;
            int start = first;
            for (int h = first; h < hours; h++)
            {
                sum += all[h];
                if (h >= first + window) sum -= all[h - window];
                if (h >= first + window - 1 && sum > best)
                {
                    best = sum;
                    start = h - window + 1;
                }
            }

            for (int r = 0; r < vehicles.Length; r++)
            {
                long through = 0;
                for (int h = start; h < start + window; h++) through += vehicles[r][h];
                perHour[r] = through * 3600.0 / (window * secondsPerHour);
            }

            return true;
        }
    }
}
