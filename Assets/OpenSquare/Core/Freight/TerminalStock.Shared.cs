using System;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// Stores two classes of goods share (#1695): a shed keeps general and chilled goods, and holds its kilograms once, whichever
    /// lie there. Its limit counts for each class (<see cref="TerminalModel.CapKg"/>); what is here counts it for both together.
    /// </summary>
    public sealed partial class TerminalStock
    {
        // The sets of kinds of goods (bits of 1 << FlaggedGoods.KindOf) worth asking: with a kind also every kind that needs its
        // flags and more, for those fit nowhere else. General goods are of any kind, chilled ones always need cold.
        static readonly int[] s_GeneralSets = { 0b1000, 0b1010, 0b1100, 0b1110, 0b1111 };
        static readonly int[] s_ChilledSets = { 0b1000, 0b1010 };

        static int[] SetsOf(StockClass stock) => stock == StockClass.Chilled ? s_ChilledSets : s_GeneralSets;

        /// <summary>
        /// Kilograms a terminal may still be promised of goods of a class that need these flags, by the stores it shares with
        /// another class: goods of both fit together when every set of their kinds fits where any of the set may be.
        /// <see cref="long.MaxValue"/> for a class with stores of its own, or while none of the other is there or coming.
        /// </summary>
        long SharedRoomKg(TerminalModel work, StockClass stock, PlaceFlags needs, Func<string, GoodDef> goods, bool lying = false)
        {
            StockClass other = FreightStorageKinds.SharesWith(stock);
            if (other == StockClass.None || work.Parcels || !m_Entries.TryGetValue((work.Key, other), out Entry e) || (e.Stock <= 0 && e.OnTheWay <= 0)) return long.MaxValue;
            Span<long> lies = stackalloc long[FlaggedGoods.Kinds], comes = stackalloc long[FlaggedGoods.Kinds];
            Span<long> otherLies = stackalloc long[FlaggedGoods.Kinds], otherComes = stackalloc long[FlaggedGoods.Kinds];
            ByKind(work.Key, stock, goods, lies, comes);
            ByKind(work.Key, other, goods, otherLies, otherComes);
            int own = 1 << FlaggedGoods.KindOf(needs), turns = TurnsOf(work.Key);
            long room = long.MaxValue;
            foreach (int kinds in SetsOf(stock))
            {
                if ((kinds & own) == 0) continue;
                foreach (int otherKinds in SetsOf(other))
                {
                    long there = Sum(lies, kinds) + Sum(otherLies, otherKinds), onTheWay = Sum(comes, kinds) + Sum(otherComes, otherKinds);
                    long cap = work.CapKgShared(stock, kinds, other, otherKinds) * turns;
                    room = Math.Min(room, lying ? cap - there : Room(cap, there, onTheWay));
                }
            }

            return room;
        }

        /// <summary>
        /// The most of a class a terminal keeps while what lies there of the class that shares its stores stays: its whole room
        /// (<see cref="TerminalModel.CapKg"/>) when none does, and as much as lies there of it once the stores are full. Both count by the terminal's turns (<see cref="TurnsOf"/>).
        /// </summary>
        public long CapBesideKg(TerminalModel work, StockClass stock)
        {
            long cap = work.CapKg(stock, null) * TurnsOf(work.Key);
            long room = SharedRoomKg(work, stock, FlaggedGoods.NeedsOf(null, stock), null, true);
            return room == long.MaxValue ? cap : Math.Max(0, Math.Min(cap, Kg(work.Key, stock) + room));
        }

        // What lies there and is on its way of a class, by the flags it needs.
        void ByKind(long terminal, StockClass stock, Func<string, GoodDef> goods, Span<long> lies, Span<long> comes)
        {
            lies.Clear();
            comes.Clear();
            if (!m_Entries.TryGetValue((terminal, stock), out Entry e)) return;
            foreach (Load l in e.Goods)
            {
                int kind = FlaggedGoods.KindOf(FlaggedGoods.NeedsOf(l.Good.Length > 0 ? goods?.Invoke(l.Good) : null, stock));
                lies[kind] += l.Stock;
                comes[kind] += l.OnTheWay;
            }
        }

        static long Sum(Span<long> kg, int kinds)
        {
            long sum = 0;
            for (int kind = 0; kind < kg.Length; kind++)
            {
                if ((kinds & (1 << kind)) != 0) sum += kg[kind];
            }

            return sum;
        }
    }
}
