using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Transit
{
    /// <summary>Goods going by air from or to an airport with a cargo shed: all or part of one shipment, handled one way.</summary>
    public struct AirGoods
    {
        public long Shipment;
        public long MassKg;

        /// <summary>The good's id, and what a lorry carries it as (packed for the hold: never loose or in tanks).</summary>
        public string Good;
        public CargoClass Cargo;

        public AirTreatment Treatment;

        /// <summary>Goes on freighters only.</summary>
        public bool FreighterOnly;

        /// <summary>The buying firm in town (flown in), or -1 (flown out).</summary>
        public int ToFirm;

        /// <summary>The economy's link the goods were sent by.</summary>
        public int LinkId;

        /// <summary>Where the buyer is (flown in).</summary>
        public MapPoint To;

        /// <summary><see cref="Airport.Number"/>.</summary>
        public int Airport;

        /// <summary>Movement tick from which they may be loaded.</summary>
        public ulong ReadyTick;

        /// <summary>The calendar day they were handed in, for <see cref="AirFreightBook.RoadFeederDays"/>.</summary>
        public long Day;

        /// <summary>The order they were handed in: first loaded first among their like.</summary>
        public long Sequence;

        public readonly bool IsImport => ToFirm >= 0;
    }

    /// <summary>Goods off a plane or handed on, for the carrier: imports by lorry from the docks to the buyer, exports and <see cref="Released"/> ones delivered.</summary>
    public struct AirGoodsOff
    {
        public AirGoods Goods;
        public ulong Tick;

        /// <summary>Their airport is gone: they are handed on at once.</summary>
        public bool Released;

        /// <summary>The truck docks they leave by.</summary>
        public MapPoint Docks;
    }

    /// <summary>What air cargo has done since the game started (saved).</summary>
    public sealed class AirFreightStats
    {
        public int Shipments, Loadings, Splits, Released;

        /// <summary>Kilograms flown, and kilograms no plane took in time that went by road to another airport (<see cref="AirFreightBook.RoadFeederDays"/>).</summary>
        public long KgFlown, KgByRoad;
    }

    /// <summary>
    /// The air trade of the airports with a cargo shed (issue #1421;
    /// docs/ECONOMY.md "Air cargo"), after the cargo ships' (<see cref="SeaFreight"/>):
    /// what the sheds take of a trade (<see cref="IAirTrade"/>), the goods waiting
    /// for a plane and those aboard each one (<see cref="IAirFreight"/>), and the
    /// lorries to the truck docks (<see cref="Landside"/>). A shipment is as many
    /// goods as it has treatments; they fly on different planes and are split when
    /// a hold is full, and each split is told once (<see cref="TakeOff"/>), so a
    /// shipment is delivered when its last part is. Goods whose airport goes are
    /// handed on, never lost. An airport is its number throughout, since the
    /// economy's links are numbered again when airports come and go. Whole-number
    /// bookkeeping in fixed orders, so runs replay the same.
    /// </summary>
    public sealed partial class AirFreightBook : IAirFreight, IAirTrade
    {
        /// <summary>Airports' line numbers for the lorries to them start here, above the ships'.</summary>
        public const int LineNumberBase = 1 << 26;

        /// <summary>
        /// The most goods the sheds hold for flights out, in days of what they handle, and as many again waiting beyond the map for
        /// flights in: beyond that they take no more. Where drawn planes come more days apart, as many days as those.
        /// </summary>
        public const int StoreDays = 2;

        /// <summary>
        /// Goods no plane took within these calendar days go by lorry to or from another airport (a road feeder service), so that
        /// none stay for ever; never before two planes that take them should have come (<see cref="StandsFor"/>).
        /// </summary>
        public const int RoadFeederDays = 3;

        /// <summary>Where freighters still come among the passenger planes, one flight in so many is one [E].</summary>
        const int FlightsPerFreighter = 8;

        /// <summary>A share of a trade smaller than this is not sent by air on its own, kilograms.</summary>
        public const long LeastShareKg = 50;

        public static bool IsAirLine(int line) => line >= LineNumberBase && line < LineNumberBase * 2;

        /// <summary>The line number of the lorries to an airport's docks.</summary>
        public static int LineNumberFor(int airport) => LineNumberBase + airport % LineNumberBase;

        /// <summary>An airport's cargo desk: what its sheds took today and did.</summary>
        sealed class Desk
        {
            public int Airport;
            public MapPoint Docks;
            public int Gates = 1;

            /// <summary>Whether the operator, not the city, earns its fees; kept so that the last hour's are paid when the airport goes.</summary>
            public bool Concession;

            // As of the last Refresh, not saved: every trade comes after one.
            public AirCargoCapacity Capacity = new AirCargoCapacity();
            public long FreighterRoomKg, StoredInKg, StoredOutKg;

            /// <summary>Calendar days between the drawn planes that land for its goods, and between its freighters; 0: none come.</summary>
            public double FlightDays, FreighterDays;

            // Taken today.
            public long Day = long.MinValue, UsedKg, UsedFreighterKg;
            public readonly long[] UsedPools = new long[AirCargoCapacity.Pools];

            // Handled and not in a day's figures yet, and the last day's figures. A drawn plane brings the goods of many days at
            // once, so where they come more than a day apart each day has its part of them (AverageDays).
            public AirCargoLoad InToday = new AirCargoLoad(), OutToday = new AirCargoLoad(), InLast = new AirCargoLoad(), OutLast = new AirCargoLoad();

            /// <summary>What of the goods handled, and of the last day's, went by road.</summary>
            public long RoadToday, RoadLast;

            public int AverageDays => Math.Max(1, (int)Math.Ceiling(FlightDays - 1e-9));

            /// <summary>The most it stores for one way, kilograms.</summary>
            public long StoreKg => (long)Math.Round(Math.Max(StoreDays, FlightDays) * Capacity.KgPerDay);

            /// <summary>The whole days goods wait for a plane before they go by road.</summary>
            public int WaitDays(bool freighterOnly) => Math.Max(RoadFeederDays, (int)Math.Ceiling(2 * (freighterOnly ? FreighterDays : FlightDays) - 1e-9));

            /// <summary>Goods that flew and whose fee is not charged yet.</summary>
            public long FeeKg;
        }

        sealed class Hold
        {
            public readonly List<AirGoods> In = new List<AirGoods>(), Out = new List<AirGoods>();
        }

        /// <summary>How the goods of an export still on lorries are handled.</summary>
        sealed class Booked
        {
            public AirCargoLoad Left;
            public bool FreighterOnly;
            public AirTreatment Whole;
        }

        readonly SortedDictionary<int, Desk> m_Desks = new SortedDictionary<int, Desk>();
        readonly SortedDictionary<int, long> m_RentDays = new SortedDictionary<int, long>();
        readonly List<AirGoods> m_Waiting = new List<AirGoods>();
        readonly SortedDictionary<long, Hold> m_Aboard = new SortedDictionary<long, Hold>();
        readonly List<AirGoodsOff> m_Off = new List<AirGoodsOff>();
        readonly List<long> m_Splits = new List<long>();
        readonly SortedDictionary<long, Booked> m_Booked = new SortedDictionary<long, Booked>();
        long m_Sequence;
        long m_Day;

        public AirFreightStats Stats { get; } = new AirFreightStats();

        /// <summary>The lorries on their way to the docks, and the docks' gates (its trains and waiting goods stay empty).</summary>
        public RailFreightBook Landside { get; } = new RailFreightBook();

        /// <summary>The movement tick now; null: 0.</summary>
        public Func<ulong> Clock;

        /// <summary>
        /// The real flights a drawn plane stands for (<see cref="AirTraffic.StandsFor"/>): the planes keep the movement clock, so at a
        /// faster calendar they come more days apart, each with the goods of as many more. Not saved: whoever refreshes the book sets it.
        /// </summary>
        public int StandsFor = 1;

        ulong Now => Clock?.Invoke() ?? 0;

        /// <summary>Goods waiting for a plane, both ways, in the order they were handed in.</summary>
        public IReadOnlyList<AirGoods> WaitingGoods => m_Waiting;

        /// <summary>Kilograms aboard planes.</summary>
        public long AboardKg
        {
            get
            {
                long kg = 0;
                foreach (KeyValuePair<long, Hold> kv in m_Aboard) kg += KgOf(kv.Value.In) + KgOf(kv.Value.Out);
                return kg;
            }
        }

        /// <summary>Kilograms off planes that the carrier has not taken over yet.</summary>
        public long OffKg
        {
            get
            {
                long kg = 0;
                foreach (AirGoodsOff o in m_Off) kg += o.Goods.MassKg;
                return kg;
            }
        }

        static long KgOf(List<AirGoods> goods)
        {
            long kg = 0;
            foreach (AirGoods g in goods) kg += g.MassKg;
            return kg;
        }

        /// <summary>Whether an airport's sheds trade here (its first one has opened).</summary>
        public bool HasDesk(int airport) => m_Desks.ContainsKey(airport);

        // ---------------------------------------------------------------- the airports, once an hour

        /// <summary>
        /// Brings the desks up to the city's airports, before the firms trade: what the sheds take now, a new day's
        /// counters, goods of an airport that went handed on, goods no plane took in time sent by road, and the handling
        /// fees and rent paid into <paramref name="budget"/> (null: they wait).
        /// </summary>
        public void Refresh(AirportBook airports, MunicipalBudget budget, long day)
        {
            m_Day = day;
            var routes = new List<FreightRoute>();
            var there = new HashSet<int>();
            if (airports != null)
            {
                foreach (Airport a in airports.All)
                {
                    if (a.Plan == null || !a.Plan.Cargo.ShedOpened) continue;
                    there.Add(a.Number);
                    if (!m_Desks.TryGetValue(a.Number, out Desk d)) m_Desks[a.Number] = d = new Desk { Airport = a.Number };
                    var site = a.ToSite();
                    d.Docks = site.CargoPosition;
                    d.Capacity = AirportCargo.CapacityOf(a);
                    d.Gates = Math.Max(1, d.Capacity.TruckDocks);
                    d.Concession = a.Plan.Ownership == AirportOwnership.Concession;
                    d.FreighterRoomKg = FreighterRoomOf(a);
                    SetFlightDays(d, AirportCargo.LiftOf(a));
                }
            }

            var gone = new List<int>();
            foreach (KeyValuePair<int, Desk> kv in m_Desks)
            {
                Desk d = kv.Value;
                PayFee(d, budget);
                if (!there.Contains(kv.Key))
                {
                    gone.Add(kv.Key);
                    continue;
                }

                NewDay(d, day);
                routes.Add(RouteOf(d));
            }

            foreach (int number in gone) m_Desks.Remove(number);
            Landside.SetRoutes(routes);
            PayRents(airports, budget, day);
            DropBooked();
            HandOn();
            CountStored();
        }

        static FreightRoute RouteOf(Desk d) => new FreightRoute { Line = LineNumberFor(d.Airport), YardKey = d.Airport, Yard = d.Docks, EdgeKey = -1L - d.Airport, Edge = d.Docks, LorryGates = d.Gates };

        /// <summary>
        /// How many calendar days lie between the drawn planes that carry an airport's goods: half its movements land, and each
        /// drawn plane stands for <see cref="StandsFor"/> of them.
        /// </summary>
        void SetFlightDays(Desk d, in AirLift lift)
        {
            double each = 2.0 * Math.Max(1, StandsFor), passenger = lift.PassengerMovementsPerDay > 0 ? each / lift.PassengerMovementsPerDay : 0;
            d.FreighterDays = lift.FreighterMovementsPerDay > 0 ? each / lift.FreighterMovementsPerDay : d.FreighterRoomKg > 0 ? passenger * FlightsPerFreighter : 0;
            // Passenger planes and freighters by what they lift: many small holds take little of what the freighters come for.
            d.FlightDays = lift.KgPerDay > 0 ? (passenger * lift.BellyKgPerDay + d.FreighterDays * lift.FreighterKgPerDay) / lift.KgPerDay : 0;
        }

        static void NewDay(Desk d, long day)
        {
            if (d.Day == day) return;
            // A day at a time; after a year without any, nothing is left to share out.
            for (long passed = d.Day == long.MinValue || d.Day > day ? 1 : Math.Min(366, day - d.Day); passed > 0; passed--)
            {
                d.InLast = PartOf(d.InToday, d.AverageDays);
                d.OutLast = PartOf(d.OutToday, d.AverageDays);
                d.RoadLast = PartOf(d.RoadToday, d.AverageDays);
                d.RoadToday -= d.RoadLast;
            }

            d.UsedKg = d.UsedFreighterKg = 0;
            Array.Clear(d.UsedPools, 0, d.UsedPools.Length);
            d.Day = day;
        }

        static long PartOf(long kg, int days) => (kg + days - 1) / days;

        /// <summary>Takes a day's part of the goods handled out of <paramref name="kept"/>.</summary>
        static AirCargoLoad PartOf(AirCargoLoad kept, int days)
        {
            var part = new AirCargoLoad();
            for (int i = 0; i < AirTreatments.Count; i++)
            {
                var t = (AirTreatment)i;
                part[t] = PartOf(kept[t], days);
                kept[t] -= part[t];
            }

            return part;
        }

        /// <summary>
        /// What freighters take from an airport in a day, both ways: what its freighter stands lift, and none at one whose
        /// freighter stands are shut. Before its first freighter stand, one narrow freighter a day, there and back, where a
        /// stand is large enough for it (decision T13).
        /// </summary>
        public static long FreighterRoomOf(Airport airport)
        {
            long lift = AirportCargo.LiftOf(airport).FreighterKgPerDay;
            if (lift > 0 || airport?.Plan == null || airport.Plan.Cargo.FreighterStandOpened) return lift;
            foreach (AirportPart s in airport.Plan.Stands())
            {
                if (s.Letter >= CodeLetter.C && s.IsOpenOn(airport.Today) && AirportCargo.StandTakes(airport.Plan, s, true) && (airport.Layout?.Ground?.Opens(s) ?? true))
                    return (long)Math.Round(2 * AerodromeRules.Current.Cargo.FreighterTNarrow * 1_000);
            }

            return 0;
        }

        static void PayFee(Desk d, MunicipalBudget budget)
        {
            if (budget == null || d.FeeKg <= 0) return;
            AirCargoCharges.Pay(budget, d.Concession, AirCargoCharges.FeeCents(d.FeeKg));
            d.FeeKg = 0;
        }

        /// <summary>The rent of every airport's cargo buildings, a day at a time: the days' parts of a year's rent add up to it to the cent. A building is charged from the day after the airport's first one.</summary>
        void PayRents(AirportBook airports, MunicipalBudget budget, long day)
        {
            if (airports == null || budget == null) return;
            var seen = new HashSet<int>();
            foreach (Airport a in airports.All)
            {
                if (a.Plan == null) continue;
                bool known = m_RentDays.TryGetValue(a.Number, out long last);
                if (known && last == day)
                {
                    seen.Add(a.Number);
                    continue;
                }

                long rent = AirCargoCharges.RentCentsPerYear(a);
                if (rent <= 0) continue; // forgotten: the days without a building are not charged when one opens
                seen.Add(a.Number);
                m_RentDays[a.Number] = day;
                if (known && day > last) AirCargoCharges.Pay(budget, a.Plan.Ownership == AirportOwnership.Concession, RentUntil(rent, day) - RentUntil(rent, last));
            }

            var gone = new List<int>();
            foreach (int number in m_RentDays.Keys)
            {
                if (!seen.Contains(number)) gone.Add(number);
            }

            foreach (int number in gone) m_RentDays.Remove(number);
        }

        static long RentUntil(long centsPerYear, long day)
        {
            const long Days = 365;
            long years = day / Days, rest = day % Days;
            if (rest < 0)
            {
                rest += Days;
                years--;
            }

            return years * centsPerYear + centsPerYear * rest / Days;
        }

        /// <summary>Adds the exports on their way to the sheds in vehicles that are not drawn (#1694), which <see cref="Landside"/> does not know; null: none.</summary>
        public Action<HashSet<long>> AddOnTheWay { get; set; }

        /// <summary>Forgets how exports were to be handled once no lorry carries any of them (the traffic lost it and delivered them).</summary>
        void DropBooked()
        {
            if (m_Booked.Count == 0) return;
            var driving = new HashSet<long>();
            foreach (int agent in Landside.LorryAgents)
            {
                if (Landside.TryLorry(agent, out Consignment c)) driving.Add(c.Shipment);
            }

            AddOnTheWay?.Invoke(driving);
            var done = new List<long>();
            foreach (long id in m_Booked.Keys)
            {
                if (!driving.Contains(id)) done.Add(id);
            }

            foreach (long id in done) m_Booked.Remove(id);
        }

        void HandOn()
        {
            for (int i = 0; i < m_Waiting.Count; i++)
            {
                AirGoods g = m_Waiting[i];
                if (!m_Desks.TryGetValue(g.Airport, out Desk d))
                {
                    Release(g);
                }
                else if (m_Day - g.Day > d.WaitDays(g.FreighterOnly))
                {
                    Stats.KgByRoad += g.MassKg;
                    d.RoadToday += g.MassKg;
                    Handled(d, g, flew: false);
                }
                else
                {
                    continue;
                }

                m_Waiting.RemoveAt(i--);
            }
        }

        /// <summary>What waits for planes, each way. Goods still on lorries are in no shed: the day's bookings hold them down.</summary>
        void CountStored()
        {
            foreach (KeyValuePair<int, Desk> kv in m_Desks) kv.Value.StoredInKg = kv.Value.StoredOutKg = 0;
            foreach (AirGoods g in m_Waiting)
            {
                if (!m_Desks.TryGetValue(g.Airport, out Desk d)) continue;
                if (g.IsImport) d.StoredInKg += g.MassKg;
                else d.StoredOutKg += g.MassKg;
            }
        }

        static int AirportOf(in Consignment c) => (int)(c.IsImport ? c.AlightKey : c.BoardKey);

        /// <summary>Goods an airport has dealt with: off at the docks for the buyer, or sold beyond the map; its day's count, and its fee on what flew (issue #1728).</summary>
        void Handled(Desk d, AirGoods g, bool flew = true)
        {
            (g.IsImport ? d.InToday : d.OutToday)[g.Treatment] += g.MassKg;
            if (flew) d.FeeKg += g.MassKg;
            m_Off.Add(new AirGoodsOff { Goods = g, Tick = Now, Docks = d.Docks });
        }

        void Release(AirGoods g)
        {
            m_Off.Add(new AirGoodsOff { Goods = g, Tick = Now, Released = true });
            Stats.Released++;
        }

        // ---------------------------------------------------------------- what the sheds take

        struct Quote
        {
            public AirSlice Slice;
            public long OwnKg, GeneralKg;

            public readonly long Kg => OwnKg + GeneralKg;
        }

        readonly List<Quote> m_Quotes = new List<Quote>();
        readonly long[] m_Taken = new long[AirCargoCapacity.Pools];

        bool Open(int airport, bool abroad, out Desk d) =>
            m_Desks.TryGetValue(airport, out d) && d.Capacity.KgPerDay > 0 && MayGo(d, abroad) > 0;

        /// <summary>The share of a trade that customs let go by an airport: all of it, or without a working bonded zone only what stays inside the country (#1693).</summary>
        static double MayGo(Desk d, bool abroad)
        {
            AirCargoRules rules = AerodromeRules.Current.Cargo;
            return !abroad || d.Capacity.Bonded || !rules.NeedsBonded ? 1 : rules.DomesticShare;
        }

        public bool Carries(int airport, GoodDef good, bool abroad)
        {
            if (!Open(airport, abroad, out Desk d)) return false;
            foreach (AirSlice s in AirFreightShares.Of(good))
            {
                if (s.TakenBy(d.Capacity) && (!s.FreighterOnly || d.FreighterRoomKg > 0)) return true;
            }

            return false;
        }

        public long RoomKg(int airport, GoodDef good, bool abroad, bool import, long wantedKg, bool sharesOnly) => Ask(airport, good, abroad, import, wantedKg, sharesOnly, out _);

        /// <summary>Fills <see cref="m_Quotes"/> with what the sheds take of each slice of a trade; returns it together, 0 when it is not worth sending.</summary>
        long Ask(int airport, GoodDef good, bool abroad, bool import, long wantedKg, bool sharesOnly, out Desk d)
        {
            m_Quotes.Clear();
            if (!Open(airport, abroad, out d)) return 0;
            double mayGo = MayGo(d, abroad);
            if (mayGo < 1) wantedKg = (long)(wantedKg * mayGo);
            if (wantedKg <= 0) return 0;
            AirCargoCapacity c = d.Capacity;
            long left = Math.Min(c.KgPerDay - d.UsedKg, d.StoreKg - (import ? d.StoredInKg : d.StoredOutKg));
            long freighter = d.FreighterRoomKg - d.UsedFreighterKg, rest = wantedKg, sum = 0;
            bool whole = false;
            Array.Clear(m_Taken, 0, m_Taken.Length);
            foreach (AirSlice s in AirFreightShares.Of(good))
            {
                long want = s.Rest ? rest : EconomyMath.MulDiv(wantedKg, s.Bp, 10_000);
                rest -= want;
                if (s.Rest && sharesOnly) continue;
                if (!s.TakenBy(c)) continue;
                want = Math.Min(want, left);
                if (s.FreighterOnly) want = Math.Min(want, freighter);
                if (want <= 0) continue;
                var q = new Quote { Slice = s, OwnKg = Take(d, s.Pool, want) };
                if (s.Spills && s.Pool != AirCargoPool.General) q.GeneralKg = Take(d, AirCargoPool.General, want - q.OwnKg);
                if (q.Kg <= 0) continue;
                left -= q.Kg;
                if (s.FreighterOnly) freighter -= q.Kg;
                sum += q.Kg;
                whole |= s.Rest;
                m_Quotes.Add(q);
            }

            if (whole || sum >= LeastShareKg) return sum;
            m_Quotes.Clear();
            return 0;
        }

        long Take(Desk d, AirCargoPool pool, long want)
        {
            long kg = Math.Max(0, Math.Min(want, d.Capacity.PoolKg(pool) - d.UsedPools[(int)pool] - m_Taken[(int)pool]));
            m_Taken[(int)pool] += kg;
            return kg;
        }

        public AirCargoLoad Book(int airport, GoodDef good, bool abroad, bool import, long kg, long wantedKg, bool sharesOnly)
        {
            var load = new AirCargoLoad();
            if (kg <= 0) return load;
            long sum = Ask(airport, good, abroad, import, wantedKg, sharesOnly, out Desk d), left = kg;
            // Less than was offered (the firm cannot pay for more): each slice in proportion, the odd kilograms to the first with room.
            var parts = new long[m_Quotes.Count];
            for (int i = 0; i < parts.Length; i++) left -= parts[i] = kg >= sum ? m_Quotes[i].Kg : EconomyMath.MulDiv(m_Quotes[i].Kg, kg, sum);
            for (int i = 0; i < parts.Length && left > 0; i++)
            {
                long more = Math.Min(left, m_Quotes[i].Kg - parts[i]);
                parts[i] += more;
                left -= more;
            }

            for (int i = 0; i < parts.Length; i++)
            {
                Quote q = m_Quotes[i];
                load[q.Slice.Treatment] += parts[i];
                long own = Math.Min(parts[i], q.OwnKg);
                d.UsedPools[(int)q.Slice.Pool] += own;
                d.UsedPools[(int)AirCargoPool.General] += parts[i] - own;
                if (q.Slice.FreighterOnly) d.UsedFreighterKg += parts[i];
            }

            // More than was asked for: the goods are sold already, so they go all the same.
            if (left > 0) load[AirFreightShares.WholeOf(good)] += left;
            if (d != null)
            {
                d.UsedKg += kg;
                if (import) d.StoredInKg += kg;
                else d.StoredOutKg += kg;
            }

            return load;
        }

        // ---------------------------------------------------------------- goods handed in

        static bool ByFreighter(GoodDef good, AirTreatment t) => t == AirTreatment.Outsize || (good?.CargoAircraftOnly ?? false);

        /// <summary>A shipment's treatments made to add up to its mass: what is missing is handled as the whole good is, what is too much is cut from the last.</summary>
        static AirCargoLoad Fitted(in Shipment s, GoodDef good, long massKg)
        {
            AirCargoLoad load = s.ByAir?.Clone() ?? new AirCargoLoad();
            long off = massKg - load.TotalKg;
            AirTreatment whole = good == null ? AirTreatment.General : AirFreightShares.WholeOf(good);
            if (off > 0) load[whole] += off;
            for (int t = AirTreatments.Count - 1; t >= 0 && off < 0; t--)
            {
                long cut = Math.Min(-off, load[(AirTreatment)t]);
                load[(AirTreatment)t] -= cut;
                off += cut;
            }

            return load;
        }

        static CargoClass Packed(GoodDef good) => good != null && good.Cargo == CargoClass.Refrigerated ? CargoClass.Refrigerated : CargoClass.General;

        /// <summary>Goods bought beyond the map wait there for a plane in. Returns the parts the shipment arrives in.</summary>
        public int ConsignImport(in Shipment s, GoodDef good)
        {
            Stats.Shipments++;
            AirCargoLoad load = Fitted(s, good, Math.Max(1, s.MassKg));
            int parts = 0;
            for (int t = 0; t < AirTreatments.Count; t++)
            {
                long kg = load[(AirTreatment)t];
                if (kg <= 0) continue;
                parts++;
                m_Waiting.Add(new AirGoods
                {
                    Shipment = s.Id, MassKg = kg, Good = good?.Id ?? string.Empty, Cargo = Packed(good), Treatment = (AirTreatment)t,
                    FreighterOnly = ByFreighter(good, (AirTreatment)t), ToFirm = Math.Max(0, s.ToFirm), LinkId = s.LinkId, To = s.To,
                    Airport = (int)s.Terminal, ReadyTick = Now, Day = m_Day, Sequence = m_Sequence++,
                });
            }

            return parts;
        }

        /// <summary>
        /// Goods sold beyond the map, about to go by lorry to the airport's docks: what each lorry carries for
        /// (<see cref="RailFreightBook.AddLorry"/> on <see cref="Landside"/>), to hand in when it is unloaded (<see cref="HandIn"/>).
        /// False when the airport has no desk (it was just removed).
        /// </summary>
        public bool TryExport(in Shipment s, GoodDef good, out Consignment byLorry)
        {
            byLorry = default;
            if (!m_Desks.TryGetValue((int)s.Terminal, out Desk d)) return false;
            Stats.Shipments++;
            long kg = Math.Max(1, s.MassKg);
            m_Booked[s.Id] = new Booked { Left = Fitted(s, good, kg), FreighterOnly = good?.CargoAircraftOnly ?? false, Whole = good == null ? AirTreatment.General : AirFreightShares.WholeOf(good) };
            FreightRoute r = RouteOf(d);
            byLorry = new Consignment
            {
                Shipment = s.Id, MassKg = kg, Good = good?.Id ?? string.Empty, Cargo = Packed(good), ToFirm = -1, LinkId = s.LinkId, To = s.To,
                Yard = d.Docks, Line = r.Line, BoardKey = r.YardKey, AlightKey = r.EdgeKey, ReadyTick = Now,
            };
            return true;
        }

        /// <summary>A lorry's goods are at the docks, unloaded by <see cref="Consignment.ReadyTick"/>: they wait for a plane out, by treatment.</summary>
        public void HandIn(in Consignment c)
        {
            long left = Math.Max(1, c.MassKg);
            int parts = 0;
            m_Booked.TryGetValue(c.Shipment, out Booked b);
            for (int t = 0; t < AirTreatments.Count && b != null && left > 0; t++)
            {
                long kg = Math.Min(left, b.Left[(AirTreatment)t]);
                if (kg <= 0) continue;
                b.Left[(AirTreatment)t] -= kg;
                left -= kg;
                Wait(c, (AirTreatment)t, b.FreighterOnly, kg, ref parts);
            }

            if (left > 0) Wait(c, b?.Whole ?? AirTreatment.General, b?.FreighterOnly ?? false, left, ref parts);
            if (b != null && b.Left.IsEmpty) m_Booked.Remove(c.Shipment);
        }

        void Wait(in Consignment c, AirTreatment t, bool freighterOnly, long kg, ref int parts)
        {
            // The lorry was one part of its shipment; what it brought is as many as its treatments.
            if (parts++ > 0) m_Splits.Add(c.Shipment);
            m_Waiting.Add(new AirGoods
            {
                Shipment = c.Shipment, MassKg = kg, Good = c.Good ?? string.Empty, Cargo = c.Cargo, Treatment = t, FreighterOnly = freighterOnly || t == AirTreatment.Outsize,
                ToFirm = -1, LinkId = c.LinkId, To = c.To, Airport = AirportOf(c), ReadyTick = c.ReadyTick, Day = m_Day, Sequence = m_Sequence++,
            });
        }

        // ---------------------------------------------------------------- the flights

        static bool Suits(in AirGoods g, AirCargoOffer offer) => offer == AirCargoOffer.Freighter || g.FreighterOnly == (offer == AirCargoOffer.FreighterOnly);

        public AirCargoLoad Waiting(int airport, bool inbound, AirCargoOffer offer)
        {
            var load = new AirCargoLoad();
            ulong now = Now;
            foreach (AirGoods g in m_Waiting)
            {
                if (g.Airport == airport && g.IsImport == inbound && g.ReadyTick <= now && Suits(g, offer)) load[g.Treatment] += g.MassKg;
            }

            return load;
        }

        // First what only a freighter takes (on one), then what is in a hurry, then the rest.
        static int Turn(in AirGoods g) => g.FreighterOnly ? 0 : g.Treatment == AirTreatment.Express || g.Treatment == AirTreatment.Mail ? 1 : 2;

        public AirCargoLoad Board(in AirFlight flight, bool inbound)
        {
            var load = new AirCargoLoad();
            m_Aboard.TryGetValue(flight.PlaneId, out Hold hold);
            long room = flight.RoomKg - (hold == null ? 0 : KgOf(inbound ? hold.In : hold.Out));
            AirCargoOffer offer = flight.Freighter ? AirCargoOffer.Freighter : AirCargoOffer.Belly;
            ulong now = Now;
            for (int turn = 0; turn < 3; turn++)
            {
                for (int i = 0; i < m_Waiting.Count && room > 0; i++)
                {
                    AirGoods g = m_Waiting[i];
                    if (g.Airport != flight.Airport || g.IsImport != inbound || g.ReadyTick > now || Turn(g) != turn || !Suits(g, offer)) continue;
                    if (hold == null) m_Aboard[flight.PlaneId] = hold = new Hold();
                    if (g.MassKg <= room)
                    {
                        m_Waiting.RemoveAt(i--);
                    }
                    else
                    {
                        // The hold is full: what does not fit keeps its place for the next plane.
                        AirGoods stays = g;
                        stays.MassKg -= room;
                        m_Waiting[i] = stays;
                        g.MassKg = room;
                        m_Splits.Add(g.Shipment);
                        Stats.Splits++;
                    }

                    (inbound ? hold.In : hold.Out).Add(g);
                    load[g.Treatment] += g.MassKg;
                    room -= g.MassKg;
                }
            }

            if (!load.IsEmpty) Stats.Loadings++;
            return load;
        }

        public void Unload(in AirFlight flight)
        {
            if (!m_Aboard.TryGetValue(flight.PlaneId, out Hold hold)) return;
            m_Desks.TryGetValue(flight.Airport, out Desk d);
            foreach (AirGoods g in hold.In)
            {
                AirGoods off = g;
                off.Airport = flight.Airport; // after a diversion, not the one they were for
                Stats.KgFlown += off.MassKg;
                if (d == null) Release(off);
                else Handled(d, off);
            }

            hold.In.Clear();
            if (hold.Out.Count == 0) m_Aboard.Remove(flight.PlaneId);
        }

        public void Depart(in AirFlight flight)
        {
            if (!m_Aboard.TryGetValue(flight.PlaneId, out Hold hold)) return;
            foreach (AirGoods g in hold.Out)
            {
                Stats.KgFlown += g.MassKg;
                if (m_Desks.TryGetValue(g.Airport, out Desk d)) Handled(d, g);
                else Release(g);
            }

            hold.Out.Clear();
            Lost(flight.PlaneId); // what it brought and never put down is still to come
        }

        public void Lost(long planeId)
        {
            if (!m_Aboard.TryGetValue(planeId, out Hold hold)) return;
            m_Aboard.Remove(planeId);
            foreach (AirGoods g in hold.In) WaitAgain(g);
            foreach (AirGoods g in hold.Out) WaitAgain(g);
        }

        void WaitAgain(in AirGoods g)
        {
            int at = m_Waiting.Count;
            while (at > 0 && m_Waiting[at - 1].Sequence > g.Sequence) at--;
            m_Waiting.Insert(at, g);
        }

        /// <summary>Puts the goods of planes that no longer fly back to waiting (a loaded game whose traffic does not have them): none stay aboard nothing.</summary>
        public void KeepPlanes(Func<long, bool> flies)
        {
            if (flies == null || m_Aboard.Count == 0) return;
            var gone = new List<long>();
            foreach (long plane in m_Aboard.Keys)
            {
                if (!flies(plane)) gone.Add(plane);
            }

            foreach (long plane in gone) Lost(plane);
        }

        public AirCargoUse UseOf(int airport)
        {
            var use = new AirCargoUse();
            if (m_Desks.TryGetValue(airport, out Desk d))
            {
                use.In.Add(d.InLast);
                use.Out.Add(d.OutLast);
                use.ByRoadKg = d.RoadLast;
            }

            foreach (AirGoods g in m_Waiting)
            {
                if (g.Airport != airport || g.IsImport) continue;
                use.Waiting[g.Treatment] += g.MassKg;
                if (g.FreighterOnly) use.WaitingForFreighterKg += g.MassKg;
            }

            return use;
        }

        // ---------------------------------------------------------------- to the carrier

        /// <summary>
        /// Adds what came off since the last call, in that order, and the shipments split since (one entry a split: one more
        /// part of that shipment to arrive). Forgets them.
        /// </summary>
        public void TakeOff(List<AirGoodsOff> into, List<long> splits)
        {
            into.AddRange(m_Off);
            m_Off.Clear();
            splits.AddRange(m_Splits);
            m_Splits.Clear();
        }

        /// <summary>Everything gone (a new game).</summary>
        public void Clear()
        {
            m_Desks.Clear();
            m_RentDays.Clear();
            m_Waiting.Clear();
            m_Aboard.Clear();
            m_Off.Clear();
            m_Splits.Clear();
            m_Booked.Clear();
            m_Sequence = 0;
            m_Day = 0;
            Stats.Shipments = Stats.Loadings = Stats.Splits = Stats.Released = 0;
            Stats.KgFlown = Stats.KgByRoad = 0;
            Landside.Clear();
        }
    }
}
