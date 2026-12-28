using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    // Trade between two firms in town that both have a siding of their own (#1364).
    public partial class TerminalRooms
    {
        // The sidings with trips to a sorting yard, by key.
        readonly List<FreightRoute> m_Sidings = new List<FreightRoute>();
        ulong m_Now;

        void RefreshBetween(ulong now)
        {
            m_Now = now;
            m_Sidings.Clear();
            foreach (FreightRoute r in m_Book.Routes)
            {
                if (r.Leg == WagonloadLeg.Trip && r.IsSiding && r.Work.Missing == null) m_Sidings.Add(r);
            }

            m_Sidings.Sort((a, b) => a.YardKey.CompareTo(b.YardKey));
        }

        public bool TryBetween(GoodDef good, long seller, long buyer, out SidingTrip trip)
        {
            trip = default;
            if (m_Sidings.Count < 2 || good == null || seller < 0 || buyer < 0 || seller == buyer || !WagonloadChoice.MaySort(good.UnClasses)) return false;
            bool found = false;
            foreach (FreightRoute from in m_Sidings)
            {
                if (!from.Work.IsOwnOf(seller)) continue;
                foreach (FreightRoute to in m_Sidings)
                {
                    if (to.EdgeKey != from.EdgeKey || to.YardKey == from.YardKey || !to.Work.IsOwnOf(buyer)) continue;
                    long metres = from.Yard.DistanceTo(from.Edge) + from.Edge.DistanceTo(to.Yard);
                    if (found && metres >= trip.Metres) continue;
                    StockClass stock = SharedClass(good, from, to, out long kg);
                    if (stock == StockClass.None) continue;
                    found = true;
                    trip = new SidingTrip
                    {
                        From = from.YardKey, To = to.YardKey, Stock = stock, RoomKg = kg, Metres = metres,
                        Days = DeliveryTimes.Days(m_Book.BetweenSeconds(from, to), Pace),
                        RebateCents = (int)Math.Max(0, m_HandlingCents() - FreightPlaceRules.Current.SidingHandlingCents),
                    };
                }
            }

            return found;
        }

        // What the good travels as when one siding sends it and the other takes it, in the order of TerminalModel.StockOf; the first
        // with room at both and at the yard. None: neither way.
        StockClass SharedClass(GoodDef good, in FreightRoute from, in FreightRoute to, out long kg)
        {
            StockClass own = StockClasses.Of(good, false);
            for (int i = 0; i < 3; i++)
            {
                StockClass s = i == 0 ? StockClass.Box : i == 1 ? StockClass.Trailer : own;
                if (!from.Work.TakesAs(good, s, FreightDirection.Export) || !to.Work.TakesAs(good, s, FreightDirection.Import)) continue;
                kg = Math.Min(Math.Min(Room(from.Work, s, good), Room(to.Work, s, good)), m_Book.YardRoomKg(from.EdgeKey, s, m_Now));
                if (kg >= LeastRoom(good)) return s;
            }

            kg = 0;
            return StockClass.None;
        }

        public void BookBetween(GoodDef good, in SidingTrip trip, long kg)
        {
            m_Stock.AddOnTheWay(trip.From, trip.Stock, good.Id, kg);
            m_Stock.AddOnTheWay(trip.To, trip.Stock, good.Id, kg);
        }
    }
}
