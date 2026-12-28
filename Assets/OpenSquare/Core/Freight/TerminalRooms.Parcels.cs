using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// The share of a trade that goes as parcels and mail (#1363, 2.19): where the railway's end has an open parcel terminal
    /// with room, <see cref="ParcelTraffic.PartKg"/> of a load is booked there and the rest at the terminal
    /// <see cref="FreightRouting.Choose"/> gives, so one trade makes two bookings at most. With no terminal for the whole
    /// goods only the share goes. A full or closed parcel terminal leaves the share with the rest, and nothing is split off
    /// what leaves or reaches a firm by its own siding.
    /// </summary>
    public partial class TerminalRooms
    {
        /// <summary>The least room a parcel terminal counts as having: a van's few cages, where whole goods ask for <see cref="LeastRoomKg"/>.</summary>
        public const long LeastParcelRoomKg = 100;

        // Room of the parcel terminal with this key for the good asked about.
        Func<long, long> m_ParcelRoomAt;

        long ParcelRoom(long key)
        {
            if (!m_Works.TryGetValue(key, out TerminalModel work)) return 0;
            long kg = m_Stock.RoomKg(work, StockClass.Parcels, m_Good.Id);
            return kg < Math.Max(LeastParcelRoomKg, LeastPartKg(m_Good)) ? 0 : kg;
        }

        // The economy counts in thousandths of a unit: less than one of a very heavy good is nothing.
        static long LeastPartKg(GoodDef good) => (good.MassKgPerUnit + EconomyMath.MilliPerUnit - 1) / EconomyMath.MilliPerUnit;

        bool AskParcels(int linkId, GoodDef good, MapPoint firm, bool withRoom, out RouteCandidate chosen)
        {
            chosen = default;
            if (ParcelTraffic.ShareBp(good) <= 0) return false;
            List<RouteCandidate> at = At(linkId);
            m_Good = good;
            int i = FreightRouting.ChooseParcels(at, good, firm, withRoom ? m_ParcelRoomAt ??= ParcelRoom : null);
            if (i >= 0) chosen = at[i];
            return i >= 0;
        }

        // Whether what was chosen for a firm is a siding: the choice gives a firm no siding but its own.
        static bool IsOwn(in RouteCandidate c, bool taken) => taken && c.Work != null && c.Work.Firm != 0;

        // Room for the goods whole at what was chosen for them: none when nothing takes them, no end at an old yard.
        long WholeRoomKg(in RouteCandidate c, bool taken, GoodDef good) =>
            !taken ? 0 : c.Work == null ? long.MaxValue : Room(c.Work, ClassWithRoom(c.Work), good);

        // The parcels of a load: its share, or more where the rest would not fit whole (overKg), never more than there is room for.
        long ParcelPartKg(int linkId, GoodDef good, MapPoint firm, long kg, long overKg, out RouteCandidate at)
        {
            if (!AskParcels(linkId, good, firm, true, out at)) return 0;
            long room = ParcelRoom(at.Key), part = Math.Min(room, Math.Max(ParcelTraffic.PartKg(good, kg, room), overKg));
            return part < LeastPartKg(good) ? 0 : part;
        }

        // Books the parcels of a load, before the rest; false when none go apart.
        bool BookParcels(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction, long kg, List<TerminalBooking> into, out long parcelsKg)
        {
            parcelsKg = 0;
            if (kg <= 0 || ParcelTraffic.ShareBp(good) <= 0) return false;
            if (!Ask(linkId, good, firm, building, direction, true, out RouteCandidate c, out bool taken) || IsOwn(c, taken)) return false;
            long whole = WholeRoomKg(c, taken, good);
            parcelsKg = Math.Min(kg, ParcelPartKg(linkId, good, firm, kg, whole == long.MaxValue ? 0 : kg - whole, out RouteCandidate at));
            if (parcelsKg <= 0) return false;
            m_Stock.AddOnTheWay(at.Key, StockClass.Parcels, good.Id, parcelsKg);
            into.Add(new TerminalBooking { Terminal = at.Key, Stock = StockClass.Parcels, Kg = parcelsKg, Days = DaysBy(at, firm, linkId) });
            return true;
        }
    }
}
