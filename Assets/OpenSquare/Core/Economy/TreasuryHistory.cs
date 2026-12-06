using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Economy
{
    /// <summary>The balance at the start of one game day, in cents.</summary>
    public readonly struct BalanceDay
    {
        public readonly int Day;
        public readonly long Cents;

        public BalanceDay(int day, long cents)
        {
            Day = day;
            Cents = cents;
        }
    }

    /// <summary>One big payment or receipt, for the treasury's list of recent movements. <see cref="Cents"/> is signed: money in is positive.</summary>
    public readonly struct LargeMovement
    {
        public readonly int Day;
        public readonly string Line;
        public readonly long Cents;

        public LargeMovement(int day, string line, long cents)
        {
            Day = day;
            Line = line ?? string.Empty;
            Cents = cents;
        }
    }

    /// <summary>
    /// What the treasury view (issue #415) needs that the monthly budget
    /// history does not hold: the balance at the start of each day, for the
    /// last <see cref="MaxDays"/> days, and the last <see cref="MaxMovements"/>
    /// big movements of money. Unity-free, deterministic (noted from the
    /// economy's own clock) and saved with the economy (version 13).
    /// </summary>
    public sealed class TreasuryHistory
    {
        /// <summary>Two years of days.</summary>
        public const int MaxDays = 732;

        public const int MaxMovements = 24;

        /// <summary>Days a trend is measured over.</summary>
        public const int TrendDays = 30;

        /// <summary>Fewest days a trend needs before it is shown.</summary>
        public const int MinTrendDays = 3;

        readonly List<BalanceDay> m_Days = new List<BalanceDay>();
        readonly List<LargeMovement> m_Movements = new List<LargeMovement>();

        /// <summary>The smallest movement kept, in cents. Not saved: the economy sets it from its rules.</summary>
        public long LargeCents { get; set; } = 25_000_00;

        /// <summary>The balance at the start of each day, oldest first.</summary>
        public IReadOnlyList<BalanceDay> Days => m_Days;

        /// <summary>The big movements, oldest first.</summary>
        public IReadOnlyList<LargeMovement> Movements => m_Movements;

        /// <summary>Notes the balance at the start of <paramref name="day"/>. A day already noted is written again; an earlier one is ignored.</summary>
        public void NoteDay(int day, long balanceCents)
        {
            int n = m_Days.Count;
            if (n > 0 && m_Days[n - 1].Day == day)
            {
                m_Days[n - 1] = new BalanceDay(day, balanceCents);
                return;
            }

            if (n > 0 && m_Days[n - 1].Day > day) return;
            m_Days.Add(new BalanceDay(day, balanceCents));
            if (m_Days.Count > MaxDays) m_Days.RemoveAt(0);
        }

        /// <summary>Notes money that moved (signed). Small ones are left out; the same line the same day adds up.</summary>
        public void NoteMovement(int day, string line, long signedCents)
        {
            if (signedCents == 0 || Math.Abs(signedCents) < LargeCents) return;
            int n = m_Movements.Count;
            if (n > 0)
            {
                LargeMovement last = m_Movements[n - 1];
                if (last.Day == day && last.Line == line && Math.Sign(last.Cents) == Math.Sign(signedCents))
                {
                    m_Movements[n - 1] = new LargeMovement(day, line, last.Cents + signedCents);
                    return;
                }
            }

            m_Movements.Add(new LargeMovement(day, line, signedCents));
            if (m_Movements.Count > MaxMovements) m_Movements.RemoveAt(0);
        }

        /// <summary>The balance at the start of the latest day noted at or before <paramref name="day"/>, or null when there is none.</summary>
        public long? BalanceOn(int day)
        {
            for (int i = m_Days.Count - 1; i >= 0; i--)
            {
                if (m_Days[i].Day <= day) return m_Days[i].Cents;
            }

            return null;
        }

        /// <summary>
        /// The average change of the balance a day over the last <see cref="TrendDays"/>
        /// days, in cents, from the oldest day noted in that window to now;
        /// null with fewer than <see cref="MinTrendDays"/> days to go by.
        /// </summary>
        public long? DailyChange(int today, long balanceNowCents)
        {
            BalanceDay? from = null;
            for (int i = 0; i < m_Days.Count; i++)
            {
                if (m_Days[i].Day >= today - TrendDays && m_Days[i].Day < today)
                {
                    from = m_Days[i];
                    break;
                }
            }

            if (from == null || today - from.Value.Day < MinTrendDays) return null;
            return (balanceNowCents - from.Value.Cents) / (today - from.Value.Day);
        }

        /// <summary>
        /// Days until the balance reaches zero at <paramref name="dailyChangeCents"/> a day;
        /// null when it is not falling or is already below zero.
        /// </summary>
        public static int? DaysUntilEmpty(long balanceCents, long? dailyChangeCents)
        {
            if (dailyChangeCents == null || dailyChangeCents.Value >= 0 || balanceCents <= 0) return null;
            long days = balanceCents / -dailyChangeCents.Value;
            return days > 36_500 ? (int?)null : (int)days;
        }

        public void Clear()
        {
            m_Days.Clear();
            m_Movements.Clear();
        }

        public void Write(BinaryWriter w)
        {
            w.Write(m_Days.Count);
            foreach (BalanceDay d in m_Days)
            {
                w.Write(d.Day);
                w.Write(d.Cents);
            }

            w.Write(m_Movements.Count);
            foreach (LargeMovement m in m_Movements)
            {
                w.Write(m.Day);
                w.Write(m.Line);
                w.Write(m.Cents);
            }
        }

        public void Read(BinaryReader r)
        {
            Clear();
            int days = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 0, MaxDays, "the treasury's days");
            for (int i = 0; i < days; i++)
            {
                int day = r.ReadInt32();
                m_Days.Add(new BalanceDay(day, r.ReadInt64()));
            }

            int movements = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 0, MaxMovements, "the treasury's movements");
            for (int i = 0; i < movements; i++)
            {
                int day = r.ReadInt32();
                string line = r.ReadString();
                m_Movements.Add(new LargeMovement(day, line, r.ReadInt64()));
            }
        }
    }
}
