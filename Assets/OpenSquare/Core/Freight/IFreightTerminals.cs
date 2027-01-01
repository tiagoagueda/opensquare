using System.Collections.Generic;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Freight
{
    /// <summary>Which way goods go by rail, as the city sees it.</summary>
    public enum FreightDirection : byte
    {
        Export = 0,
        Import = 1,
    }

    /// <summary>Goods booked at a terminal: what they travel as, and how much. Terminal 0: no terminal, the carrier picks the yard.</summary>
    public struct TerminalBooking
    {
        public long Terminal;
        public StockClass Stock;
        public long Kg;

        /// <summary>Calendar days until they are at the firm (<see cref="DeliveryTimes"/>, #1694), so that it orders as far ahead; 0: within the day, or not known.</summary>
        public int Days;

        /// <summary>By air (#1421): how the goods are handled; <see cref="Terminal"/> is then the airport's number.</summary>
        public Air.AirCargoLoad ByAir;
    }

    /// <summary>A way by rail from one firm's own siding to another's (#1364): the two, by their keys, and what the economy needs to compare it with the road.</summary>
    public struct SidingTrip
    {
        public long From;
        public long To;
        public StockClass Stock;

        /// <summary>Kilograms both sidings and the sorting yard between them still take.</summary>
        public long RoomKg;

        /// <summary>Straight metres from the one to the yard and from there to the other.</summary>
        public long Metres;

        /// <summary>Calendar days until they are at the buyer's door (<see cref="DeliveryTimes"/>).</summary>
        public int Days;

        /// <summary>Handling saved, cents a tonne: they are handled at sidings alone, and paid for once.</summary>
        public int RebateCents;
    }

    /// <summary>
    /// The city's freight terminals as the economy asks them (#1363): whether a rail link takes a good for a firm and how
    /// much more, before any money moves. Every answer comes from one choice of terminal, so what is quoted is what is
    /// booked. Null in <see cref="EconomyServices"/>: every link takes everything. A link an implementation does not know
    /// answers true and <see cref="long.MaxValue"/>.
    /// </summary>
    public interface IFreightTerminals
    {
        /// <param name="building">The firm's premises (<see cref="Firm.SiteId"/>, not the building's persistent id), whose own siding comes first; -1 for none.</param>
        bool Carries(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction);

        /// <summary>Kilograms the chosen terminal still takes. <paramref name="wantedKg"/>: what the firm would move, of which a parcel share is a part.</summary>
        long RoomKg(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction, long wantedKg);

        /// <summary>Calendar days goods take by the chosen terminal (<see cref="TerminalBooking.Days"/>), before anything is booked; 0: within the day, or none takes them.</summary>
        int Days(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction);

        /// <summary>
        /// Books <paramref name="kg"/> and adds one booking to <paramref name="into"/>, or two with a parcel share first; their
        /// kilograms add up to it. The economy sends a shipment for each; a part that rounds to no quantity joins the other.
        /// </summary>
        /// <param name="shareTaken">The trade has given its parcel share at this link already: all of this goes whole.</param>
        void Book(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction, long kg, List<TerminalBooking> into, bool shareTaken = false);

        /// <summary>Handling saved, cents a tonne: above 0 only while the firm's own siding is what would take the good.</summary>
        int HandlingRebateCents(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction);

        /// <summary>
        /// Whether goods go by rail between two firms in town, by their premises (<see cref="Firm.SiteId"/>): both have a siding of
        /// their own that handles the good, with trains to one sorting yard, and there is room.
        /// </summary>
        bool TryBetween(GoodDef good, long seller, long buyer, out SidingTrip trip);

        /// <summary>Books kilograms on such a way.</summary>
        void BookBetween(GoodDef good, in SidingTrip trip, long kg);
    }
}
