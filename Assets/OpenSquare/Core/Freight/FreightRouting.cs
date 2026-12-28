using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// One freight line at a railway's end, as a firm may use it. <see cref="Work"/> is null for an old yard or a station
    /// standing in for one, which take every good without a cap. Rolling roads are never candidates.
    /// </summary>
    public struct RouteCandidate
    {
        public int Line;
        public long Key;
        public MapPoint Gate;
        public TerminalModel Work;

        /// <summary>It has no line there of its own and is reached by a sorting yard (#1364), where explosives never go.</summary>
        public bool ByYard;

        /// <summary>The classes whose wagons are too long for the trains to the yard or from it (<see cref="FreightRoute.TooLong"/>).</summary>
        public uint TooLong;
    }

    /// <summary>A line a terminal gets beside the one each railway end has.</summary>
    public struct TerminalService
    {
        public TerminalServiceKind Kind;
        public int Line;
        public long Terminal;
        public long End;
        public int Trains;
        public int HeadwaySeconds;
    }

    /// <summary>Which terminal takes a firm's goods, which lines the terminals get and which train they send next (#1363). Whole numbers in fixed orders.</summary>
    public static class FreightRouting
    {
        /// <summary>Railway ends tried for a terminal's line, nearest first.</summary>
        public const int EndsTried = 6;

        /// <summary>Terminal numbers stay below this, so each has a line number of its own.</summary>
        public const int MaxTerminalNumber = (1 << 22) - 1;

        /// <summary>Terminals' lines are numbered from here, above every railway end's own (<see cref="RailFreight.LineNumberFor"/>).</summary>
        public const int LineBase = RailFreight.LineNumberBase + (1 << 23);

        /// <summary>
        /// The one choice for whole goods: the firm's own siding, then the nearest gate, of those that take the good and have
        /// room (<paramref name="roomKg"/>, by terminal key; null: no caps); ties by the lowest key. Other firms' sidings and
        /// parcel terminals are passed over, and so are terminals not open yet (<see cref="TerminalModel.Missing"/>); an old yard always has room. -1: none takes it, or none has room.
        /// </summary>
        /// <param name="site">The firm's premises (<see cref="Firm.SiteId"/>), whose own siding comes first; -1: no firm's.</param>
        public static int Choose(IReadOnlyList<RouteCandidate> atEnd, GoodDef good, MapPoint firm, long site, FreightDirection direction, Func<long, GoodDef, long> roomKg)
        {
            int best = -1;
            bool bestOwn = false;
            long bestDistance = 0;
            for (int i = 0; atEnd != null && i < atEnd.Count; i++)
            {
                RouteCandidate c = atEnd[i];
                if (c.ByYard && good != null && !WagonloadChoice.MaySort(good.UnClasses)) continue;
                bool own = false;
                if (c.Work != null)
                {
                    own = c.Work.IsOwnOf(site);
                    if ((c.Work.Firm != 0 && !own) || c.Work.Missing != null || !c.Work.Takes(good, direction)) continue;
                    if (c.TooLong != 0 && (c.TooLong & (1u << (int)c.Work.StockOf(good, direction, null))) != 0) continue;
                    if (roomKg != null && roomKg(c.Key, good) <= 0) continue;
                }

                long d = DistanceSq(c.Gate, firm);
                if (best >= 0)
                {
                    if (bestOwn != own)
                    {
                        if (bestOwn) continue;
                    }
                    else if (d > bestDistance || (d == bestDistance && c.Key >= atEnd[best].Key))
                    {
                        continue;
                    }
                }

                best = i;
                bestOwn = own;
                bestDistance = d;
            }

            return best;
        }

        /// <summary>The nearest open parcel terminal that takes parcels of a good and has room; ties by the lowest key; -1 for none.</summary>
        public static int ChooseParcels(IReadOnlyList<RouteCandidate> atEnd, GoodDef good, MapPoint firm, Func<long, long> roomKg)
        {
            int best = -1;
            long bestDistance = 0;
            for (int i = 0; atEnd != null && i < atEnd.Count; i++)
            {
                RouteCandidate c = atEnd[i];
                if (c.Work == null || c.Work.Missing != null || !c.Work.TakesParcels(good) || (roomKg != null && roomKg(c.Key) <= 0)) continue;
                long d = DistanceSq(c.Gate, firm);
                if (best >= 0 && (d > bestDistance || (d == bestDistance && c.Key >= atEnd[best].Key))) continue;
                best = i;
                bestDistance = d;
            }

            return best;
        }

        static long DistanceSq(MapPoint a, MapPoint b)
        {
            long dx = (long)a.X - b.X, dz = (long)a.Z - b.Z;
            return dx * dx + dz * dz;
        }

        /// <summary>
        /// The lines beyond the one each railway end has already: goods terminals not in <paramref name="alreadyServed"/>,
        /// then rolling roads, parcel terminals and firms' sidings, each by key, each from the nearest end that
        /// <paramref name="reaches"/> it (terminal key, end id), of the <see cref="EndsTried"/> nearest. One that still
        /// lacks a place, a gate or its connection gets none.
        /// </summary>
        public static List<TerminalService> Services(IReadOnlyList<TerminalModel> terminals, HashSet<long> alreadyServed, IReadOnlyList<(long id, MapPoint at)> ends, Func<long, long, bool> reaches)
        {
            var services = new List<TerminalService>();
            if (terminals == null || ends == null || ends.Count == 0) return services;
            var byKey = new List<TerminalModel>(terminals);
            byKey.Sort((a, b) => a.Key.CompareTo(b.Key));
            FreightTrackRules rules = FreightTrackRules.Current;
            for (int pass = 0; pass < 4; pass++)
            {
                foreach (TerminalModel t in byKey)
                {
                    bool siding = t.Firm != 0, goods = GoodsOpen(t);
                    bool wanted = pass switch
                    {
                        0 => goods && !siding && !t.Parcels && (alreadyServed == null || !alreadyServed.Contains(t.Key)),
                        1 => t.RollingRoadOpen && !siding && !t.Parcels,
                        2 => t.Parcels && t.Missing == null,
                        _ => siding && goods,
                    };
                    if (!wanted) continue;
                    TerminalServiceKind kind = pass == 1 ? TerminalServiceKind.RollingRoad : pass == 2 ? TerminalServiceKind.Parcels : TerminalServiceKind.Goods;
                    foreach (int e in RailFreight.NearestFirst(ends, t.Gate).GetRange(0, Math.Min(EndsTried, ends.Count)))
                    {
                        if (reaches != null && !reaches(t.Key, ends[e].id)) continue;
                        int trains = siding ? 1 : TrainsOf(t, kind, rules);
                        services.Add(new TerminalService
                        {
                            Kind = kind, Line = LineOf(t.Number, kind), Terminal = t.Key, End = ends[e].id, Trains = trains, HeadwaySeconds = HeadwaySeconds(trains, siding),
                        });
                        break;
                    }
                }
            }

            return services;
        }

        static bool GoodsOpen(TerminalModel t) => t.HasGoodsPlaces && t.Missing == null;

        /// <summary>The trains of one service of a terminal (<see cref="Trains"/>), with the usual container train's sizes.</summary>
        /// <param name="lorries">False where its rolling road has no line, for want of a train or a way: its goods trains then share with none.</param>
        public static int TrainsOf(TerminalModel t, TerminalServiceKind kind, FreightTrackRules rules, bool lorries = true)
        {
            TerminalFigures goods = t.Figures(rules, RailFreight.LocoMetres, RailFreight.WagonMetres);
            if (t.Parcels) return Trains(goods.TrainsHeld, goods.UsableMetres, 0f).goods;
            TerminalFigures rolling = lorries && t.RollingRoadOpen ? t.RollingRoadFigures(rules, RailFreight.LocoMetres, RailFreight.WagonMetres) : default;
            bool open = GoodsOpen(t);
            int held = open ? goods.TrainsHeld : rolling.TrainsHeld;
            (int forGoods, int forRolling) = Trains(held, open ? goods.UsableMetres : 0f, rolling.UsableMetres);
            return kind == TerminalServiceKind.RollingRoad ? forRolling : forGoods;
        }

        /// <summary>
        /// Trains a terminal runs, one more than it holds, 2 to 6 [T5]; with both goods and a rolling road, at least one each
        /// and the rest by the metres of track each uses, goods first when even.
        /// </summary>
        public static (int goods, int rollingRoad) Trains(int trainsHeld, float goodsMetres, float rampMetres)
        {
            int total = Math.Max(2, Math.Min(6, Math.Max(0, trainsHeld) + 1));
            if (!(rampMetres > 0f)) return (total, 0);
            if (!(goodsMetres > 0f)) return (0, total);
            int goods = 1, rolling = 1;
            while (goods + rolling < total)
            {
                if (goodsMetres * (rolling + 1) >= rampMetres * (goods + 1)) goods++;
                else rolling++;
            }

            return (goods, rolling);
        }

        /// <summary>Seconds between a service's trains: an hour shared among them, 10 minutes at least; a siding's one train an hour. A rolling road's may need more (its round trip).</summary>
        public static int HeadwaySeconds(int trains, bool siding = false) => siding ? 3_600 : Math.Max(600, 3_600 / Math.Max(1, trains));

        /// <summary>
        /// The class an empty train is made up for next: of those it can send (<paramref name="canSend"/>), one that has
        /// waited longer than <paramref name="overdueTicks"/> first (the longest), else the one with the most kilograms
        /// here, else the one with the most at the other end; ties by the lowest class. None: leave the train as it is.
        /// </summary>
        /// <param name="here">What is ready at this end: class, kilograms, and the tick its oldest goods have waited since.</param>
        public static StockClass NextTrain(IReadOnlyList<(StockClass stock, long kg, ulong oldest)> here, IReadOnlyList<(StockClass stock, long kg, ulong oldest)> otherEnd,
            Func<StockClass, bool> canSend, ulong now, ulong overdueTicks)
        {
            StockClass overdue = StockClass.None;
            ulong since = 0;
            for (int i = 0; here != null && i < here.Count; i++)
            {
                (StockClass s, long kg, ulong oldest) = here[i];
                if (kg <= 0 || s == StockClass.None || oldest >= now || now - oldest <= overdueTicks || (canSend != null && !canSend(s))) continue;
                if (overdue != StockClass.None && (oldest > since || (oldest == since && s > overdue))) continue;
                overdue = s;
                since = oldest;
            }

            if (overdue != StockClass.None) return overdue;
            StockClass most = Most(here, canSend);
            return most != StockClass.None ? most : Most(otherEnd, canSend);
        }

        static StockClass Most(IReadOnlyList<(StockClass stock, long kg, ulong oldest)> loads, Func<StockClass, bool> canSend)
        {
            StockClass most = StockClass.None;
            long best = 0;
            for (int i = 0; loads != null && i < loads.Count; i++)
            {
                (StockClass s, long kg, ulong _) = loads[i];
                if (kg <= 0 || s == StockClass.None || kg < best || (kg == best && s > most) || (canSend != null && !canSend(s))) continue;
                most = s;
                best = kg;
            }

            return most;
        }

        /// <summary>The line number of a terminal's service, from the terminal's own number: another terminal going never shifts it.</summary>
        public static int LineOf(int terminalNumber, TerminalServiceKind kind)
        {
            if (terminalNumber < 1 || terminalNumber > MaxTerminalNumber) throw new ArgumentOutOfRangeException(nameof(terminalNumber));
            return LineBase + terminalNumber + (kind == TerminalServiceKind.RollingRoad ? 1 << 22 : 0);
        }
    }
}
