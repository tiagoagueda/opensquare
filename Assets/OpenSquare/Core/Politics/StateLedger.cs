using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// The state's books for the lines it runs at the town's request (issue #893): what the national operator spends
    /// on trains and on running them, and the fares it keeps, by line and by calendar month. The town's own budget
    /// sees none of it; the state tab shows it. Months are counted from January 1970
    /// (<see cref="Calendar.GameCalendar.MonthNumber"/>); the last <see cref="KeptMonths"/> are kept. Saved from
    /// politics version 13.
    /// </summary>
    public sealed class StateLedger
    {
        /// <summary>How many months the ledger keeps, the newest last: three years.</summary>
        public const int KeptMonths = 36;

        /// <summary>The most entries a saved ledger may have (a line a month, for many lines).</summary>
        const int MaxSavedEntries = 100_000;

        /// <summary>One line's month: trains bought, running them (energy, crews, maintenance, repairs, insurance) and fares, cents.</summary>
        public struct Entry
        {
            public int Line;
            public int Month;
            public long TrainsCents;
            public long RunningCents;
            public long FaresCents;

            /// <summary>Fares less what was spent: what the line made (or cost) the state.</summary>
            public long NetCents => FaresCents - TrainsCents - RunningCents;
        }

        readonly List<Entry> m_Entries = new List<Entry>();

        /// <summary>The month whose fixed costs of the state's trains (maintenance, insurance) are booked; 0 for none (January 1970).</summary>
        public int FixedBookedMonth { get; set; }

        /// <summary>Every line's months, oldest first, then by line.</summary>
        public IReadOnlyList<Entry> Entries => m_Entries;

        /// <summary>Whether anything is booked.</summary>
        public bool IsEmpty => m_Entries.Count == 0;

        /// <summary>Books money to line <paramref name="line"/> in <paramref name="month"/>; negative or no money is ignored.</summary>
        public void Book(int line, int month, long trainsCents = 0, long runningCents = 0, long faresCents = 0)
        {
            trainsCents = Math.Max(0, trainsCents);
            runningCents = Math.Max(0, runningCents);
            faresCents = Math.Max(0, faresCents);
            if (trainsCents == 0 && runningCents == 0 && faresCents == 0) return;
            int i = Find(line, month, out bool found);
            Entry e = found ? m_Entries[i] : new Entry { Line = line, Month = month };
            e.TrainsCents += trainsCents;
            e.RunningCents += runningCents;
            e.FaresCents += faresCents;
            if (found) m_Entries[i] = e;
            else m_Entries.Insert(i, e);
            Prune(month);
        }

        /// <summary>All lines' totals for a month (its <see cref="Entry.Line"/> 0).</summary>
        public Entry Month(int month) => Sum(e => e.Month == month, month);

        /// <summary>All lines' totals for the calendar year <paramref name="year"/>.</summary>
        public Entry Year(int year) => Sum(e => e.Month >= 0 && 1970 + e.Month / 12 == year, 0);

        /// <summary>Each line's figures for a month, by line.</summary>
        public List<Entry> Lines(int month) => m_Entries.FindAll(e => e.Month == month);

        /// <summary>One line's figures for a month (zeros when none).</summary>
        public Entry Of(int line, int month)
        {
            int i = Find(line, month, out bool found);
            return found ? m_Entries[i] : new Entry { Line = line, Month = month };
        }

        Entry Sum(Predicate<Entry> which, int month)
        {
            var total = new Entry { Month = month };
            foreach (Entry e in m_Entries)
            {
                if (!which(e)) continue;
                total.TrainsCents += e.TrainsCents;
                total.RunningCents += e.RunningCents;
                total.FaresCents += e.FaresCents;
            }

            return total;
        }

        int Find(int line, int month, out bool found)
        {
            int lo = 0, hi = m_Entries.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                Entry e = m_Entries[mid];
                int c = e.Month != month ? e.Month.CompareTo(month) : e.Line.CompareTo(line);
                if (c == 0)
                {
                    found = true;
                    return mid;
                }

                if (c < 0) lo = mid + 1;
                else hi = mid;
            }

            found = false;
            return lo;
        }

        void Prune(int newest)
        {
            int oldest = newest - KeptMonths + 1;
            int drop = 0;
            while (drop < m_Entries.Count && m_Entries[drop].Month < oldest) drop++;
            if (drop > 0) m_Entries.RemoveRange(0, drop);
        }

        // ---------- saving (politics version 13) ----------

        internal void Write(BinaryWriter o)
        {
            o.Write(FixedBookedMonth);
            o.Write(m_Entries.Count);
            foreach (Entry e in m_Entries)
            {
                o.Write(e.Line);
                o.Write(e.Month);
                o.Write(e.TrainsCents);
                o.Write(e.RunningCents);
                o.Write(e.FaresCents);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote. A save from before the ledger has no month booked (0) and no entries.</summary>
        internal void Read(BinaryReader i)
        {
            m_Entries.Clear();
            FixedBookedMonth = i.ReadInt32();
            int count = i.ReadInt32();
            if (count < 0 || count > MaxSavedEntries)
            {
                throw new InvalidDataException($"politics save has {count} entries in the state's ledger");
            }

            for (int k = 0; k < count; k++)
            {
                var e = new Entry
                {
                    Line = i.ReadInt32(),
                    Month = i.ReadInt32(),
                    TrainsCents = i.ReadInt64(),
                    RunningCents = i.ReadInt64(),
                    FaresCents = i.ReadInt64(),
                };
                if (e.Line < 0 || e.TrainsCents < 0 || e.RunningCents < 0 || e.FaresCents < 0)
                {
                    throw new InvalidDataException($"politics save has a bad entry in the state's ledger (line {e.Line}, month {e.Month})");
                }

                int at = Find(e.Line, e.Month, out bool found);
                if (found)
                {
                    throw new InvalidDataException($"politics save books line {e.Line} twice in month {e.Month}");
                }

                m_Entries.Insert(at, e);
            }
        }
    }

    public sealed partial class PoliticsWorld
    {
        /// <summary>The state's books for the lines it runs at the town's request (issue #893).</summary>
        public StateLedger StateLedger { get; } = new StateLedger();
    }
}
