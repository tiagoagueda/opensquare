using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// What the freight book asks of the trains and yards when it settles which goods are sorted (#1364). Whoever runs the trains
    /// sets it with the services; left as it is, wagons and trains are the usual container train's.
    /// </summary>
    public sealed class WagonloadTerms
    {
        /// <summary>What a wagon for a class carries in a yard's trains, kilograms, by the yard's key.</summary>
        public Func<long, StockClass, long> WagonKg = (yard, stock) => RailFreight.KgPerWagon;

        /// <summary>What a direct train of a terminal carries of a class, by the terminal's key.</summary>
        public Func<long, StockClass, long> DirectTrainKg = (terminal, stock) => RailFreight.TrainKg;

        /// <summary>The share of a yard's posts that is filled now, 0 to 1.</summary>
        public Func<long, float> Staffing = yard => 1f;

        /// <summary>How many times as fast as the trains the calendar runs (#1694): a yard sorts by the calendar, and a wagon that stands there stands for as many.</summary>
        public Func<int> Pace = () => 1;
    }

    // Goods by a sorting yard (#1364): the terminals' trips to the yard and the yards' own trains, which goods take them, and what
    // happens in between. Goods keep one entry all the way: it says the terminal and the railway's end, and the train they take
    // next. Off the one train they wait at the yard until they are sorted, then for the other.
    public sealed partial class RailFreightBook
    {
        readonly SortedDictionary<long, SortingYard> m_Yards = new SortedDictionary<long, SortingYard>();

        WagonloadTerms m_Terms = new WagonloadTerms();

        // What WagonsBound counted, by yard, until goods move or the wagons are others: asked for each goods handed in and each pair of sidings.
        readonly Dictionary<long, long> m_Bound = new Dictionary<long, long>();

        /// <summary>See <see cref="WagonloadTerms"/>.</summary>
        public WagonloadTerms Terms
        {
            get => m_Terms;
            set
            {
                m_Terms = value;
                m_Bound.Clear();
            }
        }

        /// <summary>The sorting yards whose lines run, set before the services (<see cref="SetRoutes"/>); the queue of any other is forgotten.</summary>
        public void SetYards(IEnumerable<SortingYard> yards)
        {
            m_Yards.Clear();
            if (yards != null)
            {
                foreach (SortingYard y in yards)
                {
                    if (y.Sorts) m_Yards[y.Key] = y;
                }
            }

            Sorting.KeepOnly(m_Yards.ContainsKey);
        }

        /// <summary>The sorting yard with a key, if its lines run.</summary>
        public bool TryYard(long key, out SortingYard yard) => m_Yards.TryGetValue(key, out yard);

        // ---- the ways ------------------------------------------------------------------

        /// <summary>A terminal's whole way by a sorting yard to the railway's end at <paramref name="end"/>; null: to the first its yard has.</summary>
        public bool TryByYard(long terminal, MapPoint? end, out FreightRoute way)
        {
            if (!TryLegs(terminal, end, out way, out FreightRoute through)) return false;
            way.WaySeconds = DeliveryTimes.ByYardSeconds(way, through, (int)Math.Min(int.MaxValue, (long)SortedPerDay(through.YardKey)));
            way.EdgeKey = through.EdgeKey;
            way.Edge = through.Edge;
            way.TooLong |= through.TooLong;
            return true;
        }

        bool TryLegs(long terminal, MapPoint? end, out FreightRoute trip, out FreightRoute through)
        {
            through = default;
            if (!TryRoute(r => r.Leg == WagonloadLeg.Trip && r.YardKey == terminal, out trip)) return false;
            long yard = trip.EdgeKey;
            return TryRoute(r => r.Leg == WagonloadLeg.Through && r.YardKey == yard && (end == null || Near(r.Edge, end.Value)), out through);
        }

        // A terminal whose goods all go by the yard takes nothing whose wagon is too long for its trips; one with a direct line
        // does, by that. Each says so on its card (TerminalModel.TooLong).
        void NoteTooLong()
        {
            foreach (FreightRoute r in m_Routes)
            {
                if (r.Work != null && r.Leg != WagonloadLeg.Through) r.Work.TooLong = 0;
            }

            foreach (FreightRoute r in m_Routes)
            {
                if (r.Work == null || r.Leg != WagonloadLeg.Trip) continue;
                if (!m_Routes.Exists(d => d.Leg == WagonloadLeg.Direct && d.YardKey == r.YardKey && d.Service == TerminalServiceKind.Goods)) r.Work.TooLong = r.TooLong;
            }
        }

        bool TryRoute(Predicate<FreightRoute> which, out FreightRoute route)
        {
            int i = m_Routes.FindIndex(which);
            route = i < 0 ? default : m_Routes[i];
            return i >= 0;
        }

        static bool Near(MapPoint a, MapPoint b)
        {
            long dx = (long)a.X - b.X, dz = (long)a.Z - b.Z;
            return dx * dx + dz * dz <= (long)EdgeSnapMetres * EdgeSnapMetres;
        }

        void AddByYard(List<RouteCandidate> at, MapPoint link)
        {
            foreach (FreightRoute r in m_Routes)
            {
                if (r.Leg != WagonloadLeg.Trip || at.Exists(c => c.Key == r.YardKey) || !TryLegs(r.YardKey, link, out _, out FreightRoute through)) continue;
                at.Add(new RouteCandidate { Line = r.Line, Key = r.YardKey, Gate = r.Yard, Work = r.Work, ByYard = true, TooLong = r.TooLong | through.TooLong });
            }
        }

        // ---- which way goods take --------------------------------------------------------

        // Goods handed in: by the service they were booked for, or the one there is now, and by the yard where that is the better way.
        bool TakeIn(ref Consignment c)
        {
            if (!Carries(c) && !(BookedByYard(c) && TryAnew(null, ref c)) && !TryMove(null, ref c, out _, out _)) return TryAnew(null, ref c);
            Choose(ref c);
            return true;
        }

        // Goods not handed in yet that were booked for the whole way by a yard (TryByYard): a direct line of their terminal may go
        // to another railway end than theirs.
        bool BookedByYard(Consignment c)
        {
            long end = c.IsImport ? c.BoardKey : c.AlightKey;
            return !c.ByYard && !c.Between && (m_Routes.Exists(r => r.Leg == WagonloadLeg.Through && r.EdgeKey == end) || (TryLine(c.Line, out FreightRoute way) && way.Leg != WagonloadLeg.Direct));
        }

        // Direct or by the yard (WagonloadChoice), for goods on a direct line. Once enough wait for a train of their own, those
        // that wait beside them for the yard's go with it; once one order fills a train alone, the rest of that order does.
        void Choose(ref Consignment c)
        {
            if (m_Yards.Count == 0 || c.ByYard || !TryLine(c.Line, out FreightRoute direct) || direct.Work == null || direct.Service != TerminalServiceKind.Goods) return;
            if (!TryLegs(direct.YardKey, direct.Edge, out FreightRoute trip, out FreightRoute through) || !trip.Fits(c.Stock) || !through.Fits(c.Stock)) return;
            long yard = through.YardKey, waiting = c.MassKg;
            foreach (Consignment w in m_Waiting)
            {
                if (Beside(w, c, direct, through)) waiting += w.MassKg;
            }

            int pace = Math.Max(1, Terms.Pace());
            var question = new WagonloadCase
            {
                Stock = c.Stock,
                UnClasses = ClassesOf(c),
                WaitingKg = waiting,
                OrderKg = OrderKg(c, direct, through),
                DirectTrainKg = Math.Max(1, Terms.DirectTrainKg(direct.YardKey, c.Stock)),
                RealTrains = pace,
                HasTrip = true,
                YardHasRoom = m_Yards[yard].HasRoom((int)Math.Min(int.MaxValue, WagonsBound(yard) / pace), (WagonsOf(yard, c) + pace - 1) / pace),
                QueueSeconds = Sorting.WaitSeconds(yard, c.ReadyTick),
            };
            if (WagonloadChoice.ByYard(question))
            {
                TakeLegs(ref c, trip, through);
                return;
            }

            bool all = WagonloadChoice.WholeTrain(question);
            if (!all && !WagonloadChoice.WholeOrder(question)) return;
            m_Bound.Clear();
            for (int i = 0; i < m_Waiting.Count; i++)
            {
                Consignment w = m_Waiting[i];
                if (!w.ByYard || !Beside(w, c, direct, through) || !(all || SameOrder(w, c))) continue;
                AsWhole(ref w);
                PutOn(ref w, direct);
                m_Waiting[i] = w;
            }
        }

        // All of the order these goods are of: an export comes by many lorries. With them what waits beside them, is still on the
        // road or has left on the direct train before them.
        long OrderKg(in Consignment c, in FreightRoute direct, in FreightRoute through)
        {
            long kg = c.MassKg;
            foreach (Consignment w in m_Waiting)
            {
                if (SameOrder(w, c) && Beside(w, c, direct, through)) kg += w.MassKg;
            }

            foreach (Consignment w in m_Lorries.Values)
            {
                if (SameOrder(w, c)) kg += w.MassKg;
            }

            foreach (List<Consignment> aboard in m_Aboard.Values)
            {
                foreach (Consignment w in aboard)
                {
                    if (w.Line == direct.Line && SameOrder(w, c)) kg += w.MassKg;
                }
            }

            return kg;
        }

        // Shipments count from 1.
        static bool SameOrder(in Consignment a, in Consignment b) => a.Shipment != 0 && a.Shipment == b.Shipment && a.Stock == b.Stock;

        // Whether goods wait where others do, for the same way and of the same class: by either train, not sorted yet.
        static bool Beside(in Consignment w, in Consignment c, in FreightRoute direct, in FreightRoute through)
        {
            if (w.Stock != c.Stock || w.IsImport != c.IsImport) return false;
            if (!w.ByYard) return w.Line == direct.Line;
            return w.TerminalKey == direct.YardKey && w.EndKey == through.EdgeKey && w.BoardKey == (w.IsImport ? w.EndKey : w.TerminalKey);
        }

        static void TakeLegs(ref Consignment c, in FreightRoute trip, in FreightRoute through)
        {
            At(ref c, trip.Yard);
            c.TerminalKey = trip.YardKey;
            c.EndKey = through.EdgeKey;
            c.Line = c.IsImport ? through.Line : trip.Line;
            c.BoardKey = c.IsImport ? c.EndKey : c.TerminalKey;
            c.AlightKey = trip.EdgeKey;
        }

        static void PutOn(ref Consignment c, in FreightRoute direct)
        {
            At(ref c, direct.Yard);
            c.Line = direct.Line;
            c.BoardKey = c.IsImport ? direct.EdgeKey : direct.YardKey;
            c.AlightKey = c.IsImport ? direct.YardKey : direct.EdgeKey;
        }

        // The terminal's gate, which at a firm's siding is the firm's own place too.
        static void At(ref Consignment c, MapPoint gate)
        {
            if (c.IsImport && c.AtSiding) c.To = gate;
            c.Yard = gate;
        }

        // Without its trains: from the terminal to the railway's end, or the other way.
        static void AsWhole(ref Consignment c)
        {
            if (!c.ByYard) return;
            c.BoardKey = c.IsImport ? c.EndKey : c.TerminalKey;
            c.AlightKey = c.IsImport ? c.TerminalKey : c.EndKey;
            c.TerminalKey = c.EndKey = 0;
        }

        // Whether goods that change trains at the end of this one find the other there.
        bool GoesOn(Consignment c) => c.AlightKey == c.LastKey || (c.IsImport
            ? m_Routes.Exists(r => r.Leg == WagonloadLeg.Trip && r.YardKey == c.TerminalKey && r.EdgeKey == c.AlightKey)
            : m_Routes.Exists(r => r.Leg == WagonloadLeg.Through && r.YardKey == c.AlightKey));

        // An export the terminal has nothing more to do with.
        static bool LeftByYard(in Consignment c) => c.ByYard && !c.IsImport && c.BoardKey != c.TerminalKey;

        // On from the yard they are at.
        bool NextLeg(ref Consignment c, long yard)
        {
            long terminal = c.TerminalKey, end = c.EndKey;
            if (c.IsImport)
            {
                if (!TryRoute(r => r.Leg == WagonloadLeg.Trip && r.YardKey == terminal && r.EdgeKey == yard, out FreightRoute trip)) return false;
                At(ref c, trip.Yard);
                c.Line = trip.Line;
                c.AlightKey = terminal;
            }
            else
            {
                if (!TryRoute(r => r.Leg == WagonloadLeg.Through && r.YardKey == yard && r.EdgeKey == end, out FreightRoute through)
                    && !TryRoute(r => r.Leg == WagonloadLeg.Through && r.YardKey == yard, out through)) return false;
                c.Line = through.Line;
                c.AlightKey = c.EndKey = through.EdgeKey;
            }

            c.BoardKey = yard;
            return true;
        }

        /// <summary>
        /// Goods whose way by a yard is gone, or whose direct line is while there is one by a yard: on from the yard they are at
        /// where they can, else from the start again, to the same railway end where there is a way. False: there is none.
        /// </summary>
        bool TryAnew(List<FreightRoute> before, ref Consignment c)
        {
            bool byYard = c.ByYard, import = c.IsImport;
            if (byYard && c.BoardKey != (import ? c.EndKey : c.TerminalKey) && NextLeg(ref c, c.BoardKey)) return true;
            if (c.Stock == StockClass.Parcels) return false;
            if (c.Between)
            {
                // Between two sidings: by another yard they now share, or by road.
                if (!byYard || !TryBetween(c.EndKey, c.TerminalKey, out FreightRoute first, out FreightRoute second)) return false;
                PutBetween(ref c, first, second);
                return true;
            }

            long terminal = byYard ? c.TerminalKey : import ? c.AlightKey : c.BoardKey, end = byYard ? c.EndKey : import ? c.BoardKey : c.AlightKey;
            MapPoint? at = EndAt(before, end) ?? EndAt(m_Routes, end);
            bool maySort = WagonloadChoice.MaySort(ClassesOf(c));
            for (int pass = at.HasValue ? 0 : 1; pass < 2; pass++)
            {
                MapPoint? to = pass == 0 ? at : null;
                if (byYard && TryRoute(r => r.Leg == WagonloadLeg.Direct && r.YardKey == terminal && r.Work != null && r.Service == TerminalServiceKind.Goods && (to == null || Near(r.Edge, to.Value)), out FreightRoute direct))
                {
                    AsWhole(ref c);
                    PutOn(ref c, direct);
                    return true;
                }

                if (!maySort || !TryLegs(terminal, to, out FreightRoute trip, out FreightRoute through) || !trip.Fits(c.Stock) || !through.Fits(c.Stock)) continue;
                TakeLegs(ref c, trip, through);
                return true;
            }

            return false;
        }

        static MapPoint? EndAt(List<FreightRoute> routes, long key)
        {
            int i = routes == null ? -1 : routes.FindIndex(r => r.Leg != WagonloadLeg.Trip && r.EdgeKey == key);
            return i < 0 ? (MapPoint?)null : routes[i].Edge;
        }

        // ---- at the yard -----------------------------------------------------------------

        int WagonsOf(long yard, in Consignment c) => WagonBlocks.WagonsOf(c.MassKg, Math.Max(1, Terms.WagonKg(yard, c.Stock)));

        // Wagons that stand at a yard or are bound for it.
        long WagonsBound(long yard)
        {
            if (m_Bound.TryGetValue(yard, out long wagons)) return wagons;
            foreach (Consignment c in m_Waiting)
            {
                if (c.ByYard && (c.BoardKey == yard || c.AlightKey == yard)) wagons += WagonsOf(yard, c);
            }

            foreach (List<Consignment> aboard in m_Aboard.Values)
            {
                foreach (Consignment c in aboard)
                {
                    if (c.ByYard && c.AlightKey == yard) wagons += WagonsOf(yard, c);
                }
            }

            m_Bound[yard] = wagons;
            return wagons;
        }

        /// <summary>Wagons standing at a sorting yard, by where they go next and their class: the blocks on its tracks.</summary>
        public List<WagonBlock> BlocksAt(long yard)
        {
            var lots = new List<WagonLot>();
            foreach (Consignment c in m_Waiting)
            {
                if (c.ByYard && c.BoardKey == yard) lots.Add(LotOf(c));
            }

            return WagonBlocks.Of(lots, s => Math.Max(1, Terms.WagonKg(yard, s)));
        }

        static WagonLot LotOf(in Consignment c) => new WagonLot { Shipment = c.Shipment, Kg = c.MassKg, Stock = c.Stock, Next = c.AlightKey, ReadyTick = c.ReadyTick };

        /// <summary>Wagons a yard sorts in a day of the trains' clock, as it is staffed now: as many as in the days of the calendar that pass meanwhile.</summary>
        int SortedPerDay(long yard) => m_Yards.TryGetValue(yard, out SortingYard y)
            ? (int)Math.Min(int.MaxValue, (long)SortingQueue.RateOf(y.WagonsPerDay, Terms.Staffing(yard)) * Math.Max(1, Terms.Pace())) : 0;

        /// <summary>Works out again when the wagons at the yards are sorted, where a yard's staff or the calendar's pace has changed. Asked every minute.</summary>
        public void KeepSorting(ulong now)
        {
            foreach (long yard in m_Yards.Keys)
            {
                Dictionary<ulong, ulong> changed = Sorting.Retime(yard, SortedPerDay(yard), now);
                for (int i = 0; changed != null && i < m_Waiting.Count; i++)
                {
                    Consignment c = m_Waiting[i];
                    if (!c.ByYard || c.BoardKey != yard || !changed.TryGetValue(c.ReadyTick, out ulong ready)) continue;
                    c.ReadyTick = ready;
                    m_Waiting[i] = c;
                }
            }
        }

        /// <summary>
        /// Goods off a train at a yard are sorted one wagon after another and then wait for the train on. A cut of wagons for one
        /// place that fills the share of a train from which goods go direct needs no sorting: it is put behind the next locomotive
        /// as it came, so whole loads for a siding whose trains all run to the yard do not wait for the single wagons. Goods of
        /// many orders must fill that share of every real train; one order alone is a train of its own when it fills it of one.
        /// </summary>
        /// <param name="real">How many real trains the one they came on stands for (#1694): each brings its share of the wagons.</param>
        void Sort(List<Consignment> off, long yard, ulong doneTick, int real)
        {
            int perDay = SortedPerDay(yard);
            m_Yards.TryGetValue(yard, out SortingYard y);
            var cuts = new Dictionary<long, long>();
            var orders = new Dictionary<(long last, long shipment, StockClass stock), Consignment>();
            foreach (Consignment c in off)
            {
                cuts[c.LastKey] = (cuts.TryGetValue(c.LastKey, out long had) ? had : 0) + WagonsOf(yard, c);
                // All of an order there is on the train, by however many lorries it came.
                Consignment all = c;
                if (orders.TryGetValue((c.LastKey, c.Shipment, c.Stock), out Consignment before)) all.MassKg += before.MassKg;
                orders[(c.LastKey, c.Shipment, c.Stock)] = all;
            }

            double oneTrain = y.TrainWagons * (double)FreightTrackRules.Current.WagonloadDirectShare;
            bool Whole(in Consignment c) => y.TrainWagons > 0
                && (cuts[c.LastKey] >= oneTrain * Math.Max(1, real) || WagonsOf(yard, c.Shipment == 0 ? c : orders[(c.LastKey, c.Shipment, c.Stock)]) >= oneTrain);
            foreach (Consignment of in off)
            {
                Consignment c = of;
                c.ReadyTick = perDay <= 0 || Whole(c) ? doneTick : Sorting.Sort(yard, WagonsOf(yard, c), perDay, doneTick);
                if (NextLeg(ref c, yard) || TryAnew(null, ref c)) WaitAgain(c);
                else Release(c);
            }
        }

        // ---- mixed trains ------------------------------------------------------------------

        /// <summary>Wagons of a class a train has goods in: each sender's fill wagons of their own.</summary>
        public int WagonsAboard(int line, int run, StockClass stock, long wagonKg)
        {
            int wagons = 0;
            if (!m_Aboard.TryGetValue((line, run), out List<Consignment> list)) return 0;
            foreach (Consignment c in list)
            {
                if (c.Stock == stock) wagons += WagonBlocks.WagonsOf(c.MassKg, wagonKg);
            }

            return wagons;
        }

        /// <summary>The longest wagon, millimetres, of the goods ready at a stop for a service; 0 when none are.</summary>
        public int LongestWaiting(int line, long stopKey, ulong now, Func<StockClass, int> wagonMm)
        {
            int longest = 0;
            foreach (Consignment c in m_Waiting)
            {
                if (c.Line == line && c.BoardKey == stopKey && c.ReadyTick <= now) longest = Math.Max(longest, wagonMm(c.Stock));
            }

            return longest;
        }

        /// <summary>
        /// Loads a train of a trip or of a yard at a stop with the wagons ready there for its service (<see cref="WagonBlocks.MakeUp"/>):
        /// the oldest goods first, as many wagons and metres as it may have. What does not fit waits for the next.
        /// Its classes share one real train, but no distance is kept in it (<see cref="TrainFormation"/>): only explosives need
        /// one, and nothing of class 1 goes by a yard (<see cref="WagonloadChoice.MaySort"/>). If that changes, the distances here
        /// must count the goods of every class aboard, not those of one as <see cref="LoadsOf"/> does for a train of one class.
        /// </summary>
        /// <param name="only">Goods of this class alone; None: any.</param>
        public WagonTrain LoadWagons(int line, int run, long stopKey, ulong now, Func<StockClass, long> wagonKg, Func<StockClass, int> wagonMm, int maxWagons, int maxMm, StockClass only = StockClass.None)
        {
            var lots = new List<WagonLot>();
            var from = new List<int>();
            long next = 0;
            for (int i = 0; i < m_Waiting.Count; i++)
            {
                Consignment c = m_Waiting[i];
                if (c.Line != line || c.BoardKey != stopKey || (only != StockClass.None && c.Stock != only)) continue;
                // A line has two ends, so all that waits at one goes to the other.
                next = c.AlightKey;
                lots.Add(LotOf(c));
                from.Add(i);
            }

            WagonTrain train = WagonBlocks.MakeUp(lots, next, now, wagonKg, wagonMm, maxWagons, maxMm);
            if (train.Taken.Count == 0) return train;
            m_Bound.Clear();
            if (!m_Aboard.TryGetValue((line, run), out List<Consignment> aboard)) m_Aboard[(line, run)] = aboard = new List<Consignment>();
            var gone = new List<int>();
            foreach ((int lot, long kg) in train.Taken)
            {
                Consignment c = m_Waiting[from[lot]], part = c;
                part.MassKg = kg;
                aboard.Add(part);
                if (kg >= c.MassKg)
                {
                    gone.Add(from[lot]);
                    continue;
                }

                c.MassKg -= kg;
                m_Waiting[from[lot]] = c;
                m_Splits.Add(c.Shipment);
                Stats.Splits++;
            }

            gone.Sort();
            for (int i = gone.Count - 1; i >= 0; i--) m_Waiting.RemoveAt(gone[i]);
            Stats.Loadings++;
            return train;
        }
    }
}
