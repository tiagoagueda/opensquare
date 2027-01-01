using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>One class of goods at a terminal, for its card: kilograms lying there and on their way, and the most it keeps in the days between trains.</summary>
    public struct TerminalUse
    {
        public StockClass Stock;
        public long Kg;
        public long OnTheWayKg;

        /// <summary>The most it keeps of the class: less where goods of another class lie in the same sheds (<see cref="TerminalStock.CapBesideKg"/>), so a full shed shows full for both.</summary>
        public long CapKg;

        /// <summary>The whole room of the stores the class shares with another, for both together; 0 when it shares none.</summary>
        public long SharedCapKg;

        /// <summary>How many times over the caps count (<see cref="TerminalStock.TurnsOf"/>): the store itself keeps a cap divided by this at once; 0 or 1 when they count once.</summary>
        public int Turns;
    }

    /// <summary>
    /// The terminals the freight trains serve, as the economy asks them (#1363): which one takes a firm's goods at a rail
    /// link, how much more it takes, and the booking. A full terminal is passed over for the next one at the link; with
    /// none left the link has no room and the firm takes another link, or waits [T1]. What lies where is counted from the
    /// freight book each time the economy turns (<see cref="Refresh"/>), and what it books in between is added. Old yards
    /// and stations take everything [T3].
    /// </summary>
    public partial class TerminalRooms : IFreightTerminals
    {
        /// <summary>Room for less than this counts as none: no lorry is sent for the last kilograms, and the next terminal gets the goods.</summary>
        public const long LeastRoomKg = 1_000;

        /// <summary>Where a rail link is; false for one that is not by rail.</summary>
        public delegate bool LinkAt(int linkId, out MapPoint at);

        readonly RailFreightBook m_Book;
        readonly LinkAt m_LinkAt;
        readonly Func<long> m_HandlingCents;
        readonly TerminalStock m_Stock = new TerminalStock();
        readonly Dictionary<int, List<RouteCandidate>> m_AtLink = new Dictionary<int, List<RouteCandidate>>();
        readonly Dictionary<long, TerminalModel> m_Works = new Dictionary<long, TerminalModel>();

        // The question being answered: the functions read it, so that asking makes no garbage.
        TerminalModel m_Asked;
        List<RouteCandidate> m_AskedOf;
        GoodDef m_Good;
        FreightDirection m_Direction;
        readonly Func<long, GoodDef, long> m_RoomAt;
        readonly Func<StockClass, long> m_RoomFor;

        /// <param name="handlingCents">What a tonne's handling costs by any carrier (<see cref="EconomyTuning.HandlingCentsPerTonne"/>).</param>
        public TerminalRooms(RailFreightBook book, LinkAt linkAt, Func<long> handlingCents)
        {
            m_Book = book ?? throw new ArgumentNullException(nameof(book));
            m_LinkAt = linkAt ?? throw new ArgumentNullException(nameof(linkAt));
            m_HandlingCents = handlingCents ?? throw new ArgumentNullException(nameof(handlingCents));
            m_RoomAt = RoomAt;
            m_RoomFor = stock => Room(m_Asked, stock, m_Good);
        }

        /// <summary>
        /// How many times as fast as the trains the calendar runs (<see cref="TransitSampling.Factor"/>, #1694): the days a delivery
        /// takes and the room at the terminals go by it. Not saved: the carrier sets it before each <see cref="Refresh"/>.
        /// </summary>
        public int Pace = 1;

        // The one place that says what room is. The economy counts in thousandths of a unit, so room for less than one of a
        // very heavy good is none either.
        long Room(TerminalModel work, StockClass stock, GoodDef good)
        {
            long kg = m_Stock.RoomKg(work, stock, good, m_Book.Goods);
            return kg < LeastRoom(good) ? 0 : kg;
        }

        static long LeastRoom(GoodDef good) => Math.Max(LeastRoomKg, (good.MassKgPerUnit + EconomyMath.MilliPerUnit - 1) / EconomyMath.MilliPerUnit);

        /// <summary>Counts what lies at the terminals and is on its way, from the book and the lorries, and takes over the services as they are now.</summary>
        public void Refresh(ulong now)
        {
            CountAll(m_Stock, now);
            RefreshBetween(now);
            m_AtLink.Clear();
            m_Works.Clear();
            foreach (FreightRoute r in m_Book.Routes)
            {
                if (r.Work != null && r.Leg != WagonloadLeg.Through) m_Works[r.YardKey] = r.Work;
            }
        }

        // Between two trains days of the calendar pass, in which lorries bring and fetch more than lies there at one time: a
        // terminal counts for as many of itself as a delivery takes days, and one more (#1694).
        void CountAll(TerminalStock into, ulong now)
        {
            into.Clear();
            foreach (FreightRoute r in m_Book.Routes)
            {
                if (r.Work == null || r.Leg == WagonloadLeg.Through) continue;
                bool byYard = false;
                foreach (FreightRoute t in m_Book.Routes)
                {
                    // The longest way counts (SetTurns), of all the ends its yard has trains to.
                    if (r.Leg != WagonloadLeg.Trip || t.Leg != WagonloadLeg.Through || t.YardKey != r.EdgeKey || !m_Book.TryByYard(r.YardKey, t.Edge, out FreightRoute whole)) continue;
                    byYard = true;
                    into.SetTurns(r.YardKey, 1 + DeliveryTimes.RailDays(whole, r.Yard, Pace));
                }

                if (!byYard) into.SetTurns(r.YardKey, 1 + DeliveryTimes.RailDays(r, r.Yard, Pace));
            }

            Count(into, now);
        }

        /// <summary>Adds everything at the terminals and on its way: here the book's; a carrier with lorries of its own adds theirs.</summary>
        protected virtual void Count(TerminalStock into, ulong now) => m_Book.AddTo(into, now);

        /// <summary>What a terminal holds now by class, for its card; counted afresh, apart from the economy's turn. Classes it neither keeps nor has are left out.</summary>
        public void Uses(TerminalModel work, ulong now, List<TerminalUse> into)
        {
            if (work == null) return;
            var stock = new TerminalStock();
            CountAll(stock, now);
            Uses(work, stock, into);
        }

        /// <summary>Counts what lies at every terminal afresh, for whoever shows them all; the economy's own count stays as it is.</summary>
        public void Recount(TerminalStock into, ulong now) => CountAll(into, now);

        /// <summary>The same as <see cref="Uses(TerminalModel, ulong, List{TerminalUse})"/> from a count made already (<see cref="Recount"/>).</summary>
        public static void Uses(TerminalModel work, TerminalStock stock, List<TerminalUse> into)
        {
            if (work == null) return;
            for (StockClass s = StockClass.Box; StockClasses.IsValid(s); s++)
            {
                var use = new TerminalUse { Stock = s, Kg = stock.Kg(work.Key, s), OnTheWayKg = stock.OnTheWayKg(work.Key, s), CapKg = stock.CapBesideKg(work, s), Turns = stock.TurnsOf(work.Key) };
                StockClass other = FreightStorageKinds.SharesWith(s);
                if (other != StockClass.None && !work.Parcels) use.SharedCapKg = work.CapKgShared(s, ~0, other, ~0) * stock.TurnsOf(work.Key);
                // One whose shed another class fills keeps its bar, a full one.
                if (use.CapKg > 0 || use.Kg > 0 || use.OnTheWayKg > 0 || (use.SharedCapKg > 0 && work.CapKg(s, null) > 0)) into.Add(use);
            }
        }

        // What the good asked about travels as from a terminal: the first class with room, else the first taken. Never one whose
        // wagons are too long for the trains that go there, for the choice, the room and the booking alike.
        StockClass ClassWithRoom(in RouteCandidate c)
        {
            m_Asked = c.Work;
            return c.Work.StockOf(m_Good, m_Direction, m_RoomFor, c.TooLong);
        }

        // Room at the candidate with a key, of those asked about: one terminal may have other trains to another railway end.
        long RoomAt(long key, GoodDef good)
        {
            foreach (RouteCandidate c in m_AskedOf)
            {
                if (c.Key == key && c.Work != null) return Room(c.Work, ClassWithRoom(c), good);
            }

            return 0;
        }

        static readonly Predicate<RouteCandidate> s_ForAll = c => c.Work == null || c.Work.Firm == 0;

        List<RouteCandidate> At(int linkId)
        {
            if (m_AtLink.TryGetValue(linkId, out List<RouteCandidate> at)) return at;
            at = m_LinkAt(linkId, out MapPoint link) ? m_Book.CandidatesAt(link) : new List<RouteCandidate>();
            m_AtLink[linkId] = at;
            return at;
        }

        // The one choice every answer comes from; false: the link is not known here. Nor is one where only firms' own sidings
        // are served and none of them can have the goods: it is as if they were not there. One that a rolling road leaves by is known
        // then and takes nothing: its trains carry lorries, which are for goods priced by road (#2126).
        bool Ask(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction, bool withRoom, out RouteCandidate chosen, out bool taken)
        {
            chosen = default;
            taken = false;
            List<RouteCandidate> at = At(linkId);
            if (at.Count == 0) return LorriesOnly(linkId);
            m_AskedOf = at;
            m_Good = good;
            m_Direction = direction;
            int i = FreightRouting.Choose(at, good, firm, building, direction, withRoom ? m_RoomAt : null);
            taken = i >= 0;
            if (taken) chosen = at[i];
            if (taken || at.Exists(s_ForAll)) return true;
            // Its own siding would have them but is full: they wait, or go another way.
            return LorriesOnly(linkId) || (withRoom && FreightRouting.Choose(at, good, firm, building, direction, null) >= 0);
        }

        bool LorriesOnly(int linkId) => m_LinkAt(linkId, out MapPoint link) && m_Book.HasLorryTrains(link) && RoadLeavesMap;

        /// <summary>
        /// Whether the city trades with the world beyond the map by road. Without, no goods are priced by road and no lorry sets
        /// out, so a railway end that only rolling roads leave by takes everything, as one without any service does (#2126).
        /// </summary>
        protected virtual bool RoadLeavesMap => true;

        /// <summary>A full terminal still carries the good: the goods wait for room, and nobody is told that nothing brings them.</summary>
        public bool Carries(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction) =>
            !Ask(linkId, good, firm, building, direction, false, out _, out bool taken) || taken || AskParcels(linkId, good, firm, false, out _);

        /// <summary>With a parcel terminal at the link also the share that goes there (TerminalRooms.Parcels.cs).</summary>
        public long RoomKg(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction, long wantedKg)
        {
            if (!Ask(linkId, good, firm, building, direction, true, out RouteCandidate c, out bool taken)) return long.MaxValue;
            long whole = WholeRoomKg(c, taken, good);
            return whole == long.MaxValue || IsOwn(c, taken) ? whole : whole + ParcelPartKg(linkId, good, firm, wantedKg, 0, out _);
        }

        public void Book(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction, long kg, List<TerminalBooking> into, bool shareTaken = false)
        {
            if (!shareTaken && BookParcels(linkId, good, firm, building, direction, kg, into, out long parcelsKg) && (kg -= parcelsKg) <= 0) return;
            var booking = new TerminalBooking { Kg = kg };
            if (Ask(linkId, good, firm, building, direction, true, out RouteCandidate c, out bool taken) && taken)
            {
                booking.Terminal = c.Key;
                booking.Days = DaysBy(c, firm, linkId);
                if (c.Work != null)
                {
                    booking.Stock = ClassWithRoom(c);
                    m_Stock.AddOnTheWay(c.Key, booking.Stock, good.Id, kg);
                }
            }

            into.Add(booking);
        }

        public int Days(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction) =>
            (Ask(linkId, good, firm, building, direction, true, out RouteCandidate c, out bool taken) && taken) || AskParcels(linkId, good, firm, true, out c) ? DaysBy(c, firm, linkId) : 0;

        // Calendar days by the service of a candidate between a firm and the link asked about.
        int DaysBy(in RouteCandidate c, MapPoint firm, int linkId)
        {
            MapPoint? end = m_LinkAt(linkId, out MapPoint at) ? at : (MapPoint?)null;
            foreach (FreightRoute r in m_Book.Routes)
            {
                if (r.Line == c.Line) return DeliveryTimes.RailDays(c.ByYard && m_Book.TryByYard(c.Key, end, out FreightRoute whole) ? whole : r, firm, Pace);
            }

            return 0;
        }

        public int HandlingRebateCents(int linkId, GoodDef good, MapPoint firm, long building, FreightDirection direction) =>
            Ask(linkId, good, firm, building, direction, true, out RouteCandidate c, out bool taken) && taken && c.Work != null && c.Work.Firm != 0
                ? (int)Math.Max(0, m_HandlingCents() - FreightPlaceRules.Current.SidingHandlingCents)
                : 0;
    }
}
