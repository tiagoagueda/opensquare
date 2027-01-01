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
    /// harbour dues. An entry knows the sections of its line (<see cref="Settle"/>), so its figures go with them when the line gets
    /// another number: where two lines join they are added together. Months are counted since January 1970 (<see cref="Calendar.GameCalendar.MonthNumber"/>). Saved with the ports
    /// (<see cref="PortFacilities.Write"/>).
    /// </summary>
    public sealed class PortLedger
    {
        sealed class Entry
        {
            public long Number;
            public PortMonth Now = new PortMonth(), Before = new PortMonth();

            /// <summary>The facilities along its line when it was last settled, in order.</summary>
            public int[] Sections = Array.Empty<int>();

            public PortMonth Of(long month) => month == Number ? Now : month == Number - 1 ? Before : null;
        }

        readonly SortedDictionary<int, Entry> m_Lines = new SortedDictionary<int, Entry>();

        /// <summary>Goods lifted off a ship (<paramref name="off"/>) or on to it at a line.</summary>
        public void Lift(PortLine line, long month, StockClass stock, long kg, bool off)
        {
            if (kg <= 0 || !StockClasses.IsValid(stock)) return;
            PortMonth m = At(line, month);
            (off ? m.OffKg : m.OnKg)[(int)stock] += kg;
        }

        public void Pay(PortLine line, long month, long cents)
        {
            if (cents > 0) At(line, month).DuesCents += cents;
        }

        PortMonth At(PortLine line, long month)
        {
            if (!m_Lines.TryGetValue(line.Id, out Entry e)) m_Lines[line.Id] = e = new Entry { Number = month, Sections = line.Facilities.ToArray() };
            if (month > e.Number)
            {
                e.Before = month == e.Number + 1 ? e.Now : new PortMonth();
                e.Now = new PortMonth();
                e.Number = month;
            }

            return e.Now;
        }

        /// <summary>A line's figures in a month: this one or the one before; nothing for any other. Those of lines that have joined it since the last tick are in it already.</summary>
        public PortMonth Of(PortFacilities ports, int line, long month)
        {
            var sum = new PortMonth();
            foreach (KeyValuePair<int, Entry> kv in m_Lines)
            {
                if (LineNow(ports, kv.Key, kv.Value) == line) Add(sum, kv.Value.Of(month));
            }

            return sum;
        }

        static void Add(PortMonth to, PortMonth more)
        {
            if (more == null) return;
            to.DuesCents += more.DuesCents;
            for (int i = 0; i < StockClasses.Count; i++)
            {
                to.OffKg[i] += more.OffKg[i];
                to.OnKg[i] += more.OnKg[i];
            }
        }

        /// <summary>The line an entry's figures are of now: its own while that stands, else the one the first of its sections left is on; 0 when none is.</summary>
        static int LineNow(PortFacilities ports, int line, Entry e)
        {
            if (ports.Line(line) != null) return line;
            foreach (int id in e.Sections)
            {
                if (ports.LineOf(id) is PortLine now) return now.Id;
            }

            return 0;
        }

        /// <summary>
        /// Moves the figures to the lines as they are now, and forgets those of lines that are gone and of months after
        /// <paramref name="month"/>. Part of the simulation's tick only (<see cref="PortFacilities.Settle"/>).
        /// </summary>
        internal void Settle(PortFacilities ports, long month)
        {
            foreach (int later in m_Lines.Where(kv => kv.Value.Number > month).Select(kv => kv.Key).ToList()) m_Lines.Remove(later);
            foreach (KeyValuePair<int, Entry> kv in m_Lines.ToList())
            {
                int line = LineNow(ports, kv.Key, kv.Value);
                if (line == kv.Key) continue;
                m_Lines.Remove(kv.Key);
                if (line == 0) continue;
                if (m_Lines.TryGetValue(line, out Entry to))
                {
                    long number = Math.Max(to.Number, kv.Value.Number);
                    PortMonth now = new PortMonth(), before = new PortMonth();
                    foreach (Entry e in new[] { to, kv.Value })
                    {
                        Add(now, e.Of(number));
                        Add(before, e.Of(number - 1));
                    }

                    m_Lines[line] = new Entry { Number = number, Now = now, Before = before };
                }
                else
                {
                    m_Lines[line] = kv.Value;
                }
            }

            foreach (KeyValuePair<int, Entry> kv in m_Lines) kv.Value.Sections = ports.Line(kv.Key).Facilities.ToArray();
        }

        public void Clear() => m_Lines.Clear();

        /// <summary>By line: its id, its sections, the month, then that month and the one before: the dues and the kinds of goods there were (class, off, on).</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_Lines.Count);
            foreach (KeyValuePair<int, Entry> kv in m_Lines)
            {
                w.Write(kv.Key);
                w.Write(kv.Value.Sections.Length);
                foreach (int id in kv.Value.Sections) w.Write(id);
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
                var sections = new int[r.ReadInt32()];
                for (int k = 0; k < sections.Length; k++) sections[k] = r.ReadInt32();
                m_Lines[id] = new Entry { Sections = sections, Number = r.ReadInt64(), Now = ReadMonth(r), Before = ReadMonth(r) };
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
