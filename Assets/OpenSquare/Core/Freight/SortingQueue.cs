using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// How long wagons wait in the sorting yards (#1364): a yard sorts one wagon after another at its rate, by the trains'
    /// clock, so what comes in while it is busy waits its turn. It knows when each yard is free again and how many wagons it
    /// has sorted, nothing of the wagons themselves.
    /// </summary>
    public sealed class SortingQueue
    {
        const long SecondsPerDay = 86_400;

        readonly Dictionary<long, (ulong freeAt, long sorted)> m_Yards = new Dictionary<long, (ulong, long)>();

        /// <summary>Wagons a yard sorts in a day with the share of its posts that is filled (<see cref="TerminalModel.Staffing"/>), one at least where it sorts at all.</summary>
        public static int RateOf(int wagonsPerDay, float staffing)
        {
            if (wagonsPerDay <= 0) return 0;
            long perTenThousand = Math.Max(0, Math.Min(10_000, (long)Math.Round(staffing * 10_000f)));
            return (int)Math.Max(1, wagonsPerDay * perTenThousand / 10_000);
        }

        /// <summary>Ticks of the movement clock that wagons take at a rate, rounded up.</summary>
        public static ulong TicksOf(int wagons, int wagonsPerDay)
        {
            if (wagons <= 0) return 0;
            if (wagonsPerDay <= 0) throw new ArgumentOutOfRangeException(nameof(wagonsPerDay), "a yard that sorts no wagons has no queue");
            long work = wagons * SecondsPerDay * SimConstants.TicksPerSecond;
            return (ulong)((work + wagonsPerDay - 1) / wagonsPerDay);
        }

        /// <summary>Puts wagons at the end of a yard's queue; the tick at which the last of them is sorted.</summary>
        public ulong Sort(long yard, int wagons, int wagonsPerDay, ulong now)
        {
            m_Yards.TryGetValue(yard, out (ulong freeAt, long sorted) y);
            if (wagons <= 0) return Math.Max(now, y.freeAt);
            ulong ready = Math.Max(now, y.freeAt) + TicksOf(wagons, wagonsPerDay);
            m_Yards[yard] = (ready, y.sorted + wagons);
            return ready;
        }

        /// <summary>Seconds until a yard has sorted all it was given; 0 when it is idle.</summary>
        public long WaitSeconds(long yard, ulong now) =>
            m_Yards.TryGetValue(yard, out (ulong freeAt, long sorted) y) && y.freeAt > now ? (long)((y.freeAt - now + SimConstants.TicksPerSecond - 1) / SimConstants.TicksPerSecond) : 0;

        /// <summary>Wagons a yard was given to sort so far.</summary>
        public long Sorted(long yard) => m_Yards.TryGetValue(yard, out (ulong freeAt, long sorted) y) ? y.sorted : 0;

        /// <summary>Forgets a yard that is gone or switched off.</summary>
        public void Forget(long yard) => m_Yards.Remove(yard);
    }
}
