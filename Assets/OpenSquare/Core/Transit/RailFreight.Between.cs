using System;
using OpenSquare.Core.Freight;

namespace OpenSquare.Core.Transit
{
    // Goods from one firm's own siding to another's (#1364): two trips, with the sorting yard both go to in between. In the book
    // they are goods the buyer gets, as an import is, whose other end is the seller's siding and not a railway's end.
    public sealed partial class RailFreightBook
    {
        /// <summary>The trips from one siding to another by the sorting yard both have trains to: <paramref name="first"/> to it, <paramref name="second"/> from it. False when they share none.</summary>
        public bool TryBetween(long from, long to, out FreightRoute first, out FreightRoute second)
        {
            second = default;
            if (!TryRoute(r => r.Leg == WagonloadLeg.Trip && r.YardKey == from && r.IsSiding, out first) || from == to) return false;
            long yard = first.EdgeKey;
            return TryRoute(r => r.Leg == WagonloadLeg.Trip && r.YardKey == to && r.EdgeKey == yard && r.IsSiding, out second);
        }

        /// <summary>Seconds of the movement clock from one siding to the other by their yard.</summary>
        public int BetweenSeconds(in FreightRoute first, in FreightRoute second) => DeliveryTimes.ByYardSeconds(first, second, SortedPerDay(first.EdgeKey));

        /// <summary>
        /// Kilograms of a class a sorting yard still takes for goods that can as well go by road: the wagons that have track there,
        /// and nothing while its queue is longer than goods with a direct train would wait (<see cref="FreightTrackRules.SortingWaitSeconds"/>).
        /// </summary>
        public long YardRoomKg(long yard, StockClass stock, ulong now)
        {
            if (!m_Yards.TryGetValue(yard, out SortingYard y) || Sorting.WaitSeconds(yard, now) > FreightTrackRules.Current.SortingWaitSeconds) return 0;
            int pace = Math.Max(1, Terms.Pace());
            return Math.Max(0, y.WagonsHeld - WagonsBound(yard) / pace) * pace * Math.Max(1, Terms.WagonKg(yard, stock));
        }

        /// <summary>Sets goods on their way between two sidings, waiting at the first.</summary>
        internal static void PutBetween(ref Consignment c, in FreightRoute first, in FreightRoute second)
        {
            c.To = c.Yard = second.Yard;
            c.TerminalKey = second.YardKey;
            c.EndKey = first.YardKey;
            c.Line = first.Line;
            c.BoardKey = first.YardKey;
            c.AlightKey = first.EdgeKey;
        }

        // The other train of goods that take two; false for goods that take one, or when it no longer runs.
        bool TryOther(in Consignment c, out FreightRoute other)
        {
            other = default;
            if (!c.ByYard) return false;
            bool last = c.AlightKey == c.LastKey;
            long yard = last ? c.BoardKey : c.AlightKey, terminal = c.TerminalKey, end = c.EndKey;
            // An import's last train, and an export's first, is the terminal's trip.
            if (c.IsImport != last) return TryRoute(r => r.Leg == WagonloadLeg.Trip && r.YardKey == terminal && r.EdgeKey == yard, out other);
            return c.Between
                ? TryRoute(r => r.Leg == WagonloadLeg.Trip && r.YardKey == end && r.EdgeKey == yard, out other)
                : TryRoute(r => r.Leg == WagonloadLeg.Through && r.YardKey == yard && r.EdgeKey == end, out other);
        }
    }
}
