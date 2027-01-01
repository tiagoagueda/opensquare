using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// How long wagons wait in the sorting yards (#1364): a yard sorts one wagon after another at its rate, by the trains'
    /// clock, so what comes in while it is busy waits its turn. It knows how many wagons each yard has sorted and when each lot
    /// still in hand is done, nothing of the wagons themselves. When the rate changes the rest is worked out again
    /// (<see cref="Retime"/>). Saved with the goods (<see cref="Transit.RailFreightBook"/>).
    /// </summary>
    public sealed class SortingQueue
    {
        const long SecondsPerDay = 86_400;

        // Wagons sorted together: when they came, when they are done, and at how many a day that was reckoned.
        struct Lot
        {
            public ulong From, Ready;
            public int PerDay;
        }

        sealed class Yard
        {
            public ulong FreeAt;
            public long Sorted;

            /// <summary>What is still to be done, in turn; each is done later than the one before it.</summary>
            public readonly List<Lot> Lots = new List<Lot>();
        }

        readonly SortedDictionary<long, Yard> m_Yards = new SortedDictionary<long, Yard>();

        /// <summary>
        /// Wagons a yard sorts in a day with the share of its posts that is filled (<see cref="TerminalModel.Staffing"/>): never less
        /// than a quarter of them, as at any terminal (<see cref="TerminalModel.StaffingMilli"/>), and one at least where it sorts at all.
        /// </summary>
        public static int RateOf(int wagonsPerDay, float staffing) => wagonsPerDay <= 0 ? 0 : (int)Math.Max(1, (long)wagonsPerDay * TerminalModel.MilliOf(staffing) / 1_000);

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
            m_Yards.TryGetValue(yard, out Yard y);
            if (wagons <= 0) return Math.Max(now, y?.FreeAt ?? 0);
            if (y == null) m_Yards[yard] = y = new Yard();
            y.FreeAt = Math.Max(now, y.FreeAt) + TicksOf(wagons, wagonsPerDay);
            y.Sorted += wagons;
            y.Lots.Add(new Lot { From = now, Ready = y.FreeAt, PerDay = wagonsPerDay });
            return y.FreeAt;
        }

        /// <summary>
        /// Works out again when a yard's lots are done, at the rate it has from now on: what is left of the one in hand and all
        /// behind it, none before it is there. Null when nothing changes; else the new tick of each lot by the old one, which no
        /// two lots share.
        /// </summary>
        public Dictionary<ulong, ulong> Retime(long yard, int wagonsPerDay, ulong now)
        {
            if (wagonsPerDay <= 0 || !m_Yards.TryGetValue(yard, out Yard y)) return null;
            y.Lots.RemoveAll(l => l.Ready <= now);
            if (y.Lots.TrueForAll(l => l.PerDay == wagonsPerDay)) return null;
            var changed = new Dictionary<ulong, ulong>();
            ulong before = 0, last = 0;
            for (int i = 0; i < y.Lots.Count; i++)
            {
                Lot lot = y.Lots[i];
                ulong left = lot.Ready - Math.Max(now, Math.Max(lot.From, before));
                before = lot.Ready;
                ulong took = Math.Max(1, (left * (ulong)lot.PerDay + (ulong)wagonsPerDay - 1) / (ulong)wagonsPerDay);
                last = Math.Max(Math.Max(now, lot.From), last) + took;
                changed[lot.Ready] = last;
                y.Lots[i] = new Lot { From = lot.From, Ready = last, PerDay = wagonsPerDay };
            }

            y.FreeAt = last;
            return changed;
        }

        /// <summary>Seconds until a yard has sorted all it was given; 0 when it is idle.</summary>
        public long WaitSeconds(long yard, ulong now) =>
            m_Yards.TryGetValue(yard, out Yard y) && y.FreeAt > now ? (long)((y.FreeAt - now + SimConstants.TicksPerSecond - 1) / SimConstants.TicksPerSecond) : 0;

        /// <summary>Wagons a yard was given to sort so far.</summary>
        public long Sorted(long yard) => m_Yards.TryGetValue(yard, out Yard y) ? y.Sorted : 0;

        /// <summary>
        /// Gives a yard another key, with what it has in hand (#2123). Where a yard has that key, the two are one from then on:
        /// each lot is done when it was to be, and a new rate (<see cref="Retime"/>) counts the work of both.
        /// </summary>
        public void Move(long from, long to)
        {
            if (from == to || !m_Yards.TryGetValue(from, out Yard y)) return;
            m_Yards.Remove(from);
            m_Yards[to] = m_Yards.TryGetValue(to, out Yard there) ? Both(there, y) : y;
        }

        // Two queues worked beside each other, as one: until the next lot is done either way, at the rates of both.
        static Yard Both(Yard a, Yard b)
        {
            var both = new Yard { Sorted = a.Sorted + b.Sorted, FreeAt = Math.Max(a.FreeAt, b.FreeAt) };
            int i = 0, k = 0;
            while (i < a.Lots.Count || k < b.Lots.Count)
            {
                Lot? x = i < a.Lots.Count ? a.Lots[i] : (Lot?)null, z = k < b.Lots.Count ? b.Lots[k] : (Lot?)null;
                ulong ready = Math.Min(x?.Ready ?? ulong.MaxValue, z?.Ready ?? ulong.MaxValue);
                bool first = x?.Ready == ready, second = z?.Ready == ready;
                both.Lots.Add(new Lot
                {
                    From = Math.Min(first ? x.Value.From : ulong.MaxValue, second ? z.Value.From : ulong.MaxValue),
                    Ready = ready,
                    PerDay = (x?.PerDay ?? 0) + (z?.PerDay ?? 0),
                });
                if (first) i++;
                if (second) k++;
            }

            // An idle yard may have been free later than the other's last lot was done; both are past then.
            if (both.Lots.Count > 0) both.FreeAt = both.Lots[both.Lots.Count - 1].Ready;
            return both;
        }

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

        /// <summary>The bytes of one yard without its lots: its key, the tick it is free, the wagons it has sorted and how many lots; and those of a lot.</summary>
        const int YardBytes = 8 + 8 + 8 + 4, LotBytes = 8 + 8 + 4;

        /// <summary>Writes the yards by key.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_Yards.Count);
            foreach (KeyValuePair<long, Yard> kv in m_Yards)
            {
                w.Write(kv.Key);
                w.Write(kv.Value.FreeAt);
                w.Write(kv.Value.Sorted);
                w.Write(kv.Value.Lots.Count);
                foreach (Lot lot in kv.Value.Lots)
                {
                    w.Write(lot.From);
                    w.Write(lot.Ready);
                    w.Write(lot.PerDay);
                }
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
                var yard = new Yard { FreeAt = r.ReadUInt64(), Sorted = r.ReadInt64() };
                bool good = yard.Sorted >= 0 && !m_Yards.ContainsKey(key);
                int lots = BoundedRead.Count(r, LotBytes, what: "a sorting yard's lots");
                ulong before = 0;
                for (int k = 0; k < lots; k++)
                {
                    var lot = new Lot { From = r.ReadUInt64(), Ready = r.ReadUInt64(), PerDay = r.ReadInt32() };
                    good &= lot.PerDay > 0 && lot.Ready > lot.From && lot.Ready > before;
                    before = lot.Ready;
                    yard.Lots.Add(lot);
                }

                if (!good || (lots > 0 && before != yard.FreeAt)) throw new InvalidDataException("The save is damaged (a sorting yard's queue).");
                m_Yards.Add(key, yard);
            }
        }
    }
}
