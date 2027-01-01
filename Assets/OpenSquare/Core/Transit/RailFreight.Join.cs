using System;
using System.Collections.Generic;
using OpenSquare.Core.Freight;

namespace OpenSquare.Core.Transit
{
    // Goods terminals that become one, and come apart again when that is undone (#2123): goods and services know a terminal by
    // its key, so those of the one that goes get the key of the one that stays.
    public sealed partial class RailFreightBook
    {
        // Terminals that got some of another's goods since the services were set: whose services those goods were booked by.
        readonly HashSet<(long from, long to)> m_Handed = new HashSet<(long, long)>();

        bool WasOf(in FreightRoute was, long yard) => was.YardKey == yard || m_Handed.Contains((was.YardKey, yard));

        /// <summary>
        /// Adds the shipments a terminal has in hand, each once and rising: booked there, waiting, aboard, on a lorry, or off the
        /// train and not fetched. Those without a number are not named.
        /// </summary>
        public void ShipmentsAt(long terminal, ICollection<long> into)
        {
            void Add(in Consignment c)
            {
                if (TerminalOf(c) == terminal && c.Shipment != 0) into.Add(c.Shipment);
            }

            foreach (Consignment c in m_Waiting) Add(c);
            foreach (List<Consignment> aboard in m_Aboard.Values)
            {
                foreach (Consignment c in aboard) Add(c);
            }

            foreach (FreightUnloaded u in m_Unloaded) Add(u.Goods);
            foreach (Consignment c in m_Lorries.Values) Add(c);
        }

        static long TerminalOf(in Consignment c) => c.ByYard ? c.TerminalKey : c.IsImport ? c.AlightKey : c.BoardKey;

        /// <summary>
        /// Hands the goods of the terminal <paramref name="from"/> to <paramref name="to"/>. Until the services are set again
        /// (<see cref="SetRoutes"/>) those of the one are the other's; only then do the goods find their new trains.
        /// </summary>
        /// <param name="which">The shipments to hand on; null for all, when the first terminal goes.</param>
        /// <param name="yard">Whether its sorting of wagons goes with them: the wagons there and its queue. It always does when the terminal goes.</param>
        public void Hand(long from, long to, Predicate<long> which, bool yard)
        {
            if (from == to || from == 0 || to == 0) return;
            yard |= which == null;
            m_Bound.Clear();
            if (which != null)
            {
                // Goods handed on twice were booked by the services of the first.
                foreach ((long first, long then) in new List<(long, long)>(m_Handed))
                {
                    if (then == from) m_Handed.Add((first, to));
                }

                m_Handed.Add((from, to));
            }

            for (int i = 0; i < m_Routes.Count; i++)
            {
                FreightRoute r = m_Routes[i];
                if (r.YardKey == from && (r.Leg == WagonloadLeg.Through ? yard : which == null)) r.YardKey = to;
                if (yard && r.Leg == WagonloadLeg.Trip && r.EdgeKey == from) r.EdgeKey = to;
                m_Routes[i] = r;
            }

            if (yard)
            {
                Sorting.Move(from, to);
                if (m_Yards.TryGetValue(from, out SortingYard y))
                {
                    m_Yards.Remove(from);
                    y.Key = to;
                    m_Yards.TryAdd(to, y);
                }
            }

            for (int i = 0; i < m_Waiting.Count; i++)
            {
                Consignment c = m_Waiting[i];
                bool there = Hand(ref c, from, to, which, yard);
                if (!there)
                {
                    m_Waiting[i] = c;
                    continue;
                }

                Arrive(c);
                m_Waiting.RemoveAt(i--);
            }

            foreach ((int line, int run) k in new List<(int, int)>(m_Aboard.Keys))
            {
                List<Consignment> aboard = m_Aboard[k];
                for (int i = 0; i < aboard.Count; i++)
                {
                    Consignment c = aboard[i];
                    bool there = Hand(ref c, from, to, which, yard);
                    aboard[i] = c;
                    if (!there) continue;
                    Arrive(c);
                    aboard.RemoveAt(i--);
                }

                if (aboard.Count == 0) m_Aboard.Remove(k);
            }

            for (int i = 0; i < m_Unloaded.Count; i++)
            {
                FreightUnloaded u = m_Unloaded[i];
                Hand(ref u.Goods, from, to, which, yard);
                m_Unloaded[i] = u;
            }

            foreach (int agent in new List<int>(m_Lorries.Keys))
            {
                Consignment c = m_Lorries[agent];
                Hand(ref c, from, to, which, yard);
                m_Lorries[agent] = c;
            }
        }

        // True when goods for the terminal were on their way there from the yard it now is itself: they have arrived.
        static bool Hand(ref Consignment c, long from, long to, Predicate<long> which, bool yard)
        {
            bool mine = TerminalOf(c) == from && (which == null || which(c.Shipment));
            if (!c.ByYard)
            {
                if (!mine) return false;
                if (c.IsImport) c.AlightKey = to;
                else c.BoardKey = to;
                return false;
            }

            bool last = c.AlightKey == c.LastKey;
            long sorts = last ? c.BoardKey : c.AlightKey;
            bool sorted = yard && sorts == from;
            if (!mine && !sorted) return false;
            if (sorted) sorts = to;
            if (mine)
            {
                c.TerminalKey = to;
                if (c.IsImport && last) c.AlightKey = to;
                if (!c.IsImport && !last) c.BoardKey = to;
            }

            if (sorted && last) c.BoardKey = to;
            if (sorted && !last) c.AlightKey = to;
            if (c.TerminalKey != sorts) return false;
            // The terminal and its yard are one: one train takes them all the way.
            AsWhole(ref c);
            return c.IsImport && last;
        }

        void Arrive(in Consignment c)
        {
            Stats.KgCarried += c.MassKg;
            m_Unloaded.Add(new FreightUnloaded { Goods = c, Tick = c.ReadyTick });
        }

        /// <summary>
        /// Gives the goods aboard a train to another service's, where that runs on under it (two terminals with a train each
        /// became one): its railway end <paramref name="fromEnd"/> is <paramref name="toEnd"/> there. Called before <see cref="SetRoutes"/>.
        /// </summary>
        public void MoveTrain((int line, int run) from, (int line, int run) to, long fromEnd, long toEnd)
        {
            if (from == to || !m_Aboard.TryGetValue(from, out List<Consignment> aboard)) return;
            m_Aboard.Remove(from);
            m_Bound.Clear();
            if (!m_Aboard.TryGetValue(to, out List<Consignment> there)) m_Aboard[to] = there = new List<Consignment>();
            foreach (Consignment of in aboard)
            {
                Consignment c = of;
                c.Line = to.line;
                if (c.BoardKey == fromEnd) c.BoardKey = toEnd;
                if (c.AlightKey == fromEnd) c.AlightKey = toEnd;
                if (c.EndKey == fromEnd) c.EndKey = toEnd;
                there.Add(c);
            }
        }
    }
}
