using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// What lies at each terminal and what is on its way there (#1363), kilograms by terminal, class and good. Worked out
    /// from the freight book and the lorries, never saved; whole numbers in a fixed order.
    /// </summary>
    public sealed partial class TerminalStock
    {
        struct Load
        {
            public string Good;
            public long Stock, OnTheWay;
        }

        // One class at one terminal: the sums, asked for each quote, and its goods by id.
        sealed class Entry
        {
            public long Stock, OnTheWay;
            public readonly List<Load> Goods = new List<Load>();
        }

        readonly Dictionary<(long terminal, StockClass stock), Entry> m_Entries = new Dictionary<(long, StockClass), Entry>();

        /// <summary>Kilograms lying at a terminal: of a class, or of one good of it.</summary>
        public long Kg(long terminal, StockClass stock, string goodId = null) => Get(terminal, stock, goodId).stock;

        /// <summary>Kilograms on their way there or away, not arrived yet.</summary>
        public long OnTheWayKg(long terminal, StockClass stock, string goodId = null) => Get(terminal, stock, goodId).onTheWay;

        (long stock, long onTheWay) Get(long terminal, StockClass stock, string goodId)
        {
            if (!m_Entries.TryGetValue((terminal, stock), out Entry e)) return default;
            if (goodId == null) return (e.Stock, e.OnTheWay);
            int i = Find(e, goodId, out bool found);
            return found ? (e.Goods[i].Stock, e.Goods[i].OnTheWay) : default;
        }

        static int Find(Entry e, string good, out bool found)
        {
            found = false;
            int i = 0;
            for (; i < e.Goods.Count; i++)
            {
                int c = string.CompareOrdinal(e.Goods[i].Good, good);
                if (c < 0) continue;
                found = c == 0;
                break;
            }

            return i;
        }

        public void Clear()
        {
            m_Entries.Clear();
            m_Turns.Clear();
        }

        readonly Dictionary<long, int> m_Turns = new Dictionary<long, int>();

        /// <summary>
        /// How many times over a terminal is filled and emptied while one drawn train comes and goes (#1694): so many times its
        /// caps count. The most of those given, for a terminal with several services.
        /// </summary>
        public void SetTurns(long terminal, int turns) => m_Turns[terminal] = Math.Max(TurnsOf(terminal), turns);

        /// <summary>What <see cref="SetTurns"/> gave; 1 where nothing did.</summary>
        public int TurnsOf(long terminal) => m_Turns.TryGetValue(terminal, out int turns) ? Math.Max(1, turns) : 1;

        public void AddStock(long terminal, StockClass stock, string goodId, long kg) => Add(terminal, stock, goodId, kg, 0);

        public void AddOnTheWay(long terminal, StockClass stock, string goodId, long kg) => Add(terminal, stock, goodId, 0, kg);

        void Add(long terminal, StockClass stock, string goodId, long kg, long onTheWay)
        {
            if (!m_Entries.TryGetValue((terminal, stock), out Entry e)) m_Entries[(terminal, stock)] = e = new Entry();
            goodId ??= string.Empty;
            int i = Find(e, goodId, out bool found);
            Load had = found ? e.Goods[i] : new Load { Good = goodId };
            had.Stock += kg;
            had.OnTheWay += onTheWay;
            if (found) e.Goods[i] = had;
            else e.Goods.Insert(i, had);
            e.Stock += kg;
            e.OnTheWay += onTheWay;
        }

        /// <summary>The good of a class that lies there with the most kilograms, the first by id among equals; null when none does (whose silo it is).</summary>
        public string MostOf(long terminal, StockClass stock)
        {
            string most = null;
            long best = 0;
            if (!m_Entries.TryGetValue((terminal, stock), out Entry e)) return null;
            foreach (Load l in e.Goods)
            {
                if (l.Stock <= best) continue;
                best = l.Stock;
                most = l.Good;
            }

            return most;
        }

        /// <summary>
        /// Kilograms a terminal may still be promised: what its cap leaves, and never more on the way than a cap over its
        /// stock, so trains keep coming with the next load while the last is fetched.
        /// </summary>
        public static long Room(long capKg, long stockKg, long onTheWayKg) => Math.Max(0, Math.Min(capKg - stockKg, 2 * capKg - stockKg - onTheWayKg));

        // Used while a question is answered, kept so that asking makes no garbage.
        readonly List<TerminalStore> m_Silos = new List<TerminalStore>();
        readonly List<(string good, long kg)> m_Loads = new List<(string, long)>();

        /// <summary>
        /// The same for one good at a terminal. A class's goods share its stockpiles, stacks and the room beside its places;
        /// a silo or tank holds one good until it is empty, so those are given out by what lies there, the largest load
        /// first, and a good gets no room in another's.
        /// </summary>
        public long RoomKg(TerminalModel work, StockClass stock, string goodId)
        {
            if (work == null || stock == StockClass.None) return 0;
            int turns = TurnsOf(work.Key);
            long cap = work.CapKg(stock, null) * turns;
            m_Entries.TryGetValue((work.Key, stock), out Entry e);
            m_Silos.Clear();
            long shared = cap;
            foreach (TerminalStore s in work.Stores)
            {
                if (!FreightStorageKinds.IsStepped(s.Kind) || !FreightStorageKinds.Keeps(s.Kind, s.Product, stock, work.Parcels)) continue;
                m_Silos.Add(s);
                shared -= s.CapKg * turns;
            }

            if (m_Silos.Count == 0) return Room(cap, e?.Stock ?? 0, e?.OnTheWay ?? 0);
            m_Silos.Sort((a, b) => a.Id.CompareTo(b.Id));
            goodId ??= string.Empty;
            return Math.Max(0, Math.Min(Free(e, goodId, shared, 1, turns), Free(e, goodId, shared, 2, turns)));
        }

        // Kilograms free for a good with every store counted so many times: once for what lies there, twice with what is on its way
        // (the shared room is counted by the terminal's turns already).
        long Free(Entry e, string good, long shared, int times, int turns)
        {
            m_Loads.Clear();
            if (e != null)
            {
                foreach (Load l in e.Goods)
                {
                    long kg = times == 1 ? l.Stock : l.Stock + l.OnTheWay;
                    if (kg > 0) m_Loads.Add((l.Good, kg));
                }
            }

            m_Loads.Sort((a, b) => a.kg != b.kg ? b.kg.CompareTo(a.kg) : string.CompareOrdinal(a.good, b.good));
            long left = shared * times, own = 0;
            int silo = 0;
            foreach ((string of, long load) in m_Loads)
            {
                long kg = load;
                while (kg > 0 && silo < m_Silos.Count) kg -= m_Silos[silo++].CapKg * times * turns;
                if (kg > 0) left -= kg;
                else if (of == good) own = -kg;
            }

            long free = own + Math.Max(0, left);
            while (silo < m_Silos.Count) free += m_Silos[silo++].CapKg * times * turns;
            return free;
        }
    }
}
