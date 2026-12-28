using System;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Freight
{
    public sealed partial class TerminalStock
    {
        /// <summary>
        /// Kilograms a terminal may still be promised of a good (<see cref="RoomKg(TerminalModel, StockClass, string)"/>), and for
        /// chilled and dangerous goods no more than fits where the flags they need are: goods that need fewer are moved out of
        /// their way, those that need the same or more are not.
        /// </summary>
        /// <param name="goods">The game's goods by id, for what lies there; null: none are known.</param>
        public long RoomKg(TerminalModel work, StockClass stock, GoodDef good, Func<string, GoodDef> goods)
        {
            long room = RoomKg(work, stock, good?.Id);
            PlaceFlags needs = FlaggedGoods.NeedsOf(good, stock);
            if (needs == PlaceFlags.None || room <= 0) return room;
            Span<long> lies = stackalloc long[FlaggedGoods.Kinds], comes = stackalloc long[FlaggedGoods.Kinds];
            lies.Clear();
            comes.Clear();
            if (m_Entries.TryGetValue((work.Key, stock), out Entry e))
            {
                foreach (Load l in e.Goods)
                {
                    int kind = FlaggedGoods.KindOf(FlaggedGoods.NeedsOf(l.Good.Length > 0 ? goods?.Invoke(l.Good) : null, stock));
                    lies[kind] += l.Stock;
                    comes[kind] += l.OnTheWay;
                }
            }

            // Goods of several kinds fit together when every set of kinds fits where any of that set may be. A set with goods that
            // need no flag may be anywhere: that is the room above.
            int own = 1 << FlaggedGoods.KindOf(needs);
            for (int kinds = 2; kinds < 1 << FlaggedGoods.Kinds; kinds += 2)
            {
                if ((kinds & own) == 0) continue;
                long there = 0, onTheWay = 0;
                for (int kind = 1; kind < FlaggedGoods.Kinds; kind++)
                {
                    if ((kinds & (1 << kind)) == 0) continue;
                    there += lies[kind];
                    onTheWay += comes[kind];
                }

                room = Math.Min(room, Room(work.CapKgFor(stock, kinds) * TurnsOf(work.Key), there, onTheWay));
            }

            return room;
        }
    }
}
