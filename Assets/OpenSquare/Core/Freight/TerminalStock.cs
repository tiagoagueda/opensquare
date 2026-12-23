using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// What lies at each terminal and what is on its way there (#1363), kilograms by terminal, class and good. Worked out
    /// from the freight book and the lorries, never saved; whole numbers in a fixed order.
    /// </summary>
    public sealed class TerminalStock
    {
        sealed class ByKey : IComparer<(long terminal, StockClass stock, string good)>
        {
            public int Compare((long terminal, StockClass stock, string good) a, (long terminal, StockClass stock, string good) b)
            {
                int c = a.terminal.CompareTo(b.terminal);
                if (c != 0) return c;
                c = ((byte)a.stock).CompareTo((byte)b.stock);
                return c != 0 ? c : string.CompareOrdinal(a.good, b.good);
            }
        }

        readonly SortedDictionary<(long terminal, StockClass stock, string good), (long stock, long onTheWay)> m_Kg =
            new SortedDictionary<(long, StockClass, string), (long, long)>(new ByKey());

        // The same summed over the goods, asked for each quote.
        readonly Dictionary<(long, StockClass), (long stock, long onTheWay)> m_Sums = new Dictionary<(long, StockClass), (long, long)>();

        /// <summary>Kilograms lying at a terminal: of a class, or of one good of it.</summary>
        public long Kg(long terminal, StockClass stock, string goodId = null) => Get(terminal, stock, goodId).stock;

        /// <summary>Kilograms on their way there or away, not arrived yet.</summary>
        public long OnTheWayKg(long terminal, StockClass stock, string goodId = null) => Get(terminal, stock, goodId).onTheWay;

        (long stock, long onTheWay) Get(long terminal, StockClass stock, string goodId)
        {
            (long, long) kg;
            if (goodId == null) m_Sums.TryGetValue((terminal, stock), out kg);
            else m_Kg.TryGetValue((terminal, stock, goodId), out kg);
            return kg;
        }

        public void Clear()
        {
            m_Kg.Clear();
            m_Sums.Clear();
        }

        public void AddStock(long terminal, StockClass stock, string goodId, long kg) => Add(terminal, stock, goodId, kg, 0);

        public void AddOnTheWay(long terminal, StockClass stock, string goodId, long kg) => Add(terminal, stock, goodId, 0, kg);

        void Add(long terminal, StockClass stock, string goodId, long kg, long onTheWay)
        {
            (long, StockClass, string) key = (terminal, stock, goodId ?? string.Empty);
            m_Kg.TryGetValue(key, out (long stock, long onTheWay) had);
            m_Kg[key] = (had.stock + kg, had.onTheWay + onTheWay);
            m_Sums.TryGetValue((terminal, stock), out (long stock, long onTheWay) sum);
            m_Sums[(terminal, stock)] = (sum.stock + kg, sum.onTheWay + onTheWay);
        }

        /// <summary>The good of a class that lies there with the most kilograms, the first by id among equals; null when none does (whose silo it is).</summary>
        public string MostOf(long terminal, StockClass stock)
        {
            string most = null;
            long best = 0;
            foreach (KeyValuePair<(long terminal, StockClass stock, string good), (long stock, long onTheWay)> kv in m_Kg)
            {
                if (kv.Key.terminal != terminal || kv.Key.stock != stock || kv.Value.stock <= best) continue;
                best = kv.Value.stock;
                most = kv.Key.good;
            }

            return most;
        }

        /// <summary>
        /// Kilograms a terminal may still be promised: what its cap leaves, and never more on the way than a cap over its
        /// stock, so trains keep coming with the next load while the last is fetched.
        /// </summary>
        public static long Room(long capKg, long stockKg, long onTheWayKg) => Math.Max(0, Math.Min(capKg - stockKg, 2 * capKg - stockKg - onTheWayKg));
    }
}
