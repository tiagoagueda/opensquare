using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Freight;

namespace OpenSquare.Core.Transport
{
    /// <summary>What a port line's ships brought, took and paid in one month (#2124), by <see cref="StockClass"/>.</summary>
    public sealed class PortMonth
    {
        public readonly long[] OffKg = new long[StockClasses.Count], OnKg = new long[StockClasses.Count];

        /// <summary>Harbour dues, cents.</summary>
        public long DuesCents;
    }

    /// <summary>
    /// The figures of each port line for this month and the one before (#2124, the port's card): goods lifted off and on by kind and the
    /// harbour dues. Months are counted since January 1970 (<see cref="Calendar.GameCalendar.MonthNumber"/>). Saved with the ports
    /// (<see cref="PortFacilities.Write"/>).
    /// </summary>
    public sealed class PortLedger
    {
        sealed class Entry
        {
            public long Number;
            public PortMonth Now = new PortMonth(), Before = new PortMonth();
        }

        static readonly PortMonth s_None = new PortMonth();

        readonly SortedDictionary<int, Entry> m_Lines = new SortedDictionary<int, Entry>();

        /// <summary>Goods lifted off a ship (<paramref name="off"/>) or on to it at a line.</summary>
        public void Lift(int line, long month, StockClass stock, long kg, bool off)
        {
            if (kg <= 0 || !StockClasses.IsValid(stock)) return;
            PortMonth m = At(line, month);
            (off ? m.OffKg : m.OnKg)[(int)stock] += kg;
        }

        public void Pay(int line, long month, long cents)
        {
            if (cents > 0) At(line, month).DuesCents += cents;
        }

        PortMonth At(int line, long month)
        {
            if (!m_Lines.TryGetValue(line, out Entry e)) m_Lines[line] = e = new Entry { Number = month };
            if (month > e.Number)
            {
                e.Before = month == e.Number + 1 ? e.Now : new PortMonth();
                e.Now = new PortMonth();
                e.Number = month;
            }

            return e.Now;
        }

        /// <summary>A line's figures in a month: this one or the one before; nothing for any other.</summary>
        public PortMonth Of(int line, long month)
        {
            if (!m_Lines.TryGetValue(line, out Entry e)) return s_None;
            return month == e.Number ? e.Now : month == e.Number - 1 ? e.Before : s_None;
        }

        /// <summary>Forgets the lines that are gone.</summary>
        public void Keep(Func<int, bool> stands)
        {
            foreach (int line in m_Lines.Keys.Where(id => !stands(id)).ToList()) m_Lines.Remove(line);
        }

        public void Clear() => m_Lines.Clear();

        /// <summary>By line: its id, the month, then that month and the one before: the dues and the kinds of goods there were (class, off, on).</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_Lines.Count);
            foreach (KeyValuePair<int, Entry> kv in m_Lines)
            {
                w.Write(kv.Key);
                w.Write(kv.Value.Number);
                Write(w, kv.Value.Now);
                Write(w, kv.Value.Before);
            }
        }

        static void Write(BinaryWriter w, PortMonth m)
        {
            w.Write(m.DuesCents);
            w.Write((byte)Enumerable.Range(0, StockClasses.Count).Count(i => m.OffKg[i] != 0 || m.OnKg[i] != 0));
            for (int i = 0; i < StockClasses.Count; i++)
            {
                if (m.OffKg[i] == 0 && m.OnKg[i] == 0) continue;
                w.Write((byte)i);
                w.Write(m.OffKg[i]);
                w.Write(m.OnKg[i]);
            }
        }

        public void Read(BinaryReader r)
        {
            m_Lines.Clear();
            int lines = r.ReadInt32();
            for (int i = 0; i < lines; i++)
            {
                int id = r.ReadInt32();
                m_Lines[id] = new Entry { Number = r.ReadInt64(), Now = ReadMonth(r), Before = ReadMonth(r) };
            }
        }

        static PortMonth ReadMonth(BinaryReader r)
        {
            var m = new PortMonth { DuesCents = r.ReadInt64() };
            int kinds = r.ReadByte();
            for (int k = 0; k < kinds; k++)
            {
                int i = r.ReadByte();
                long off = r.ReadInt64(), on = r.ReadInt64();
                if (i >= StockClasses.Count) continue;
                m.OffKg[i] = off;
                m.OnKg[i] = on;
            }

            return m;
        }
    }
}
