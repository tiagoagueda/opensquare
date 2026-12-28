using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// How long wagons wait in the sorting yards (#1364): a yard sorts one wagon after another at its rate, by the trains'
    /// clock, so what comes in while it is busy waits its turn. It knows when each yard is free again and how many wagons it
    /// has sorted, nothing of the wagons themselves. Saved with the goods (<see cref="Transit.RailFreightBook"/>).
    /// </summary>
    public sealed class SortingQueue
    {
        const long SecondsPerDay = 86_400;

        readonly SortedDictionary<long, (ulong freeAt, long sorted)> m_Yards = new SortedDictionary<long, (ulong, long)>();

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

        /// <summary>Forgets every yard but those given.</summary>
        public void KeepOnly(Predicate<long> yard)
        {
            foreach (long key in new List<long>(m_Yards.Keys))
            {
                if (!yard(key)) m_Yards.Remove(key);
            }
        }

        public void Clear() => m_Yards.Clear();

        /// <summary>The bytes of one yard: its key, the tick it is free and the wagons it has sorted.</summary>
        const int YardBytes = 8 + 8 + 8;

        /// <summary>Writes the yards by key.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_Yards.Count);
            foreach (KeyValuePair<long, (ulong freeAt, long sorted)> kv in m_Yards)
            {
                w.Write(kv.Key);
                w.Write(kv.Value.freeAt);
                w.Write(kv.Value.sorted);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote, in place of what there was.</summary>
        public void Read(BinaryReader r)
        {
            m_Yards.Clear();
            int count = BoundedRead.Count(r, YardBytes, what: "the sorting yards");
            for (int i = 0; i < count; i++)
            {
                long key = r.ReadInt64();
                ulong freeAt = r.ReadUInt64();
                long sorted = r.ReadInt64();
                if (sorted < 0 || m_Yards.ContainsKey(key)) throw new InvalidDataException("The save is damaged (a sorting yard's queue).");
                m_Yards.Add(key, (freeAt, sorted));
            }
        }
    }
}
