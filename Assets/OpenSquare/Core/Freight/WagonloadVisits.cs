using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>What a call made of a train of single wagons (#1364): the train it leaves as, how long it stands, and how its wagons were worked.</summary>
    public struct WagonloadVisit
    {
        public TransitVehicleType Train;

        /// <summary>The class of its first wagons: of all of them, unless it is mixed.</summary>
        public StockClass Stock;

        public int Seconds;

        /// <summary>How many real trains it stands for as it leaves (#1694).</summary>
        public int RealTrains;

        /// <summary>A call for each of the train's groups of wagons; one for a train of one class.</summary>
        public FreightCall[] Calls;
    }

    /// <summary>
    /// The calls of the trains to and from a sorting yard (#1364). At a terminal the goods go off and on at its places, class
    /// after class, as they do for its other trains. At the yard and beyond the map wagons change trains and no goods are
    /// touched: a locomotive leaves the wagons it brought and takes others, a shunting each way. An empty train is made up
    /// at every call of the wagons that are ready, the longest waiting first, and without any takes its own back empty.
    /// How many real trains it stands for (#1694) is settled then too, by the calendar's pace at that moment: at a yard every
    /// wagon is uncoupled, so nothing of the train that came goes on, and goods wait there as goods, not as shares of a train.
    /// Only one that keeps goods aboard stays what it was.
    /// </summary>
    public static class WagonloadVisits
    {
        /// <param name="work">The terminal; null at the yard and at the map's edge.</param>
        /// <param name="train">The train as it pulls in, and the class its wagons are for if they are all of one.</param>
        /// <param name="metres">How long the service's trains are at most.</param>
        /// <param name="real">How many real trains it stands for as it pulls in (#1694).</param>
        /// <param name="pace">How many it stands for once empty.</param>
        /// <param name="closedSeconds">Seconds until the terminal opens.</param>
        public static WagonloadVisit Call(RailFreightBook book, WagonloadTrains trains, TerminalModel work, int line, int run, long here, ulong tick,
            TransitVehicleType train, StockClass stock, float metres, int real = 1, int pace = 1, int closedSeconds = 0)
        {
            real = Math.Max(1, real);
            long[] before = book.AboardByClass(line, run), off = book.ToUnloadByClass(line, run, here);
            WagonGroup[] came = WagonloadTrains.GroupsOf(train, stock);
            long offWork = WorkSeconds(work, trains, off, real, false), offLead = Any(off) ? Lead(work, train) : 0;
            long shut = work == null ? 0 : Math.Max(0, closedSeconds);
            ulong unloaded = tick + (ulong)(shut + offLead + offWork) * (ulong)SimConstants.TicksPerSecond;
            book.Unload(line, run, here, unloaded, real);

            long[] left = book.AboardByClass(line, run);
            if (!Any(left)) real = Math.Max(1, pace);
            Load(book, trains, line, run, here, unloaded, metres, real);
            long[] on = book.AboardByClass(line, run);
            TransitVehicleType leaves = train.LengthMetres > metres + 0.01f && metres > trains.LocoMetres ? trains.Usual(metres) : train;
            if (Any(on)) leaves = trains.Make(WagonsAboard(book, trains, line, run), metres);
            for (int i = 0; i < on.Length; i++) on[i] -= left[i];
            var visit = new WagonloadVisit { Train = leaves, RealTrains = real, Stock = leaves.Id == train.Id ? stock : leaves.WagonGroups == null ? OnlyClass(book.AboardByClass(line, run), trains.UsualStock) : leaves.WagonGroups[0].Stock };

            long onWork = WorkSeconds(work, trains, on, real, true);
            // Just unloaded, a terminal shunts it no more; elsewhere the wagons it takes are others.
            long onLead = !Any(on) || (work != null && Any(off)) ? 0 : Lead(work, leaves);
            if (!Any(off) && !Any(on)) shut = 0;
            visit.Seconds = Whole(shut + offLead + offWork + onLead + onWork);
            // With no wagons to leave or take its locomotive still goes round to the other end.
            if (work == null) visit.Seconds = Math.Max(visit.Seconds, Whole(Lead(null, leaves)));
            visit.Calls = Drawn(work, tick, came, WagonloadTrains.GroupsOf(leaves, visit.Stock), leaves.Id == train.Id, before, off, left, on, shut + offLead, offWork, onLead, onWork);
            return visit;
        }

        /// <summary>The goods made ready while a train stood go with it as it leaves, in the wagons it has: only of their classes, as many as are free.</summary>
        public static long LoadLate(RailFreightBook book, WagonloadTrains trains, int line, int run, long here, ulong tick, TransitVehicleType train, StockClass stock, int real = 1)
        {
            long had = book.AboardKg(line, run);
            foreach (WagonGroup g in WagonloadTrains.GroupsOf(train, stock))
            {
                long free = (long)g.Wagons * Math.Max(1, real) - book.WagonsAboard(line, run, g.Stock, trains.WagonKg(g.Stock));
                if (free > 0) book.LoadWagons(line, run, here, tick, trains.WagonKg, trains.WagonMm, (int)Math.Min(int.MaxValue, free), int.MaxValue, g.Stock);
            }

            return book.AboardKg(line, run) - had;
        }

        // As many wagons as the real trains have room for, each at least for the longest of those that wait: none waits for ever.
        static void Load(RailFreightBook book, WagonloadTrains trains, int line, int run, long here, ulong tick, float metres, int real)
        {
            int wagons = 0;
            long mm = 0;
            foreach ((StockClass stock, int its) in WagonsAboard(book, trains, line, run))
            {
                wagons += its;
                mm += (long)its * trains.WagonMm(stock);
            }

            long most = (long)RailFreight.MaxWagons * real - wagons, room = (long)Math.Max(trains.RoomMm(metres), book.LongestWaiting(line, here, tick, trains.WagonMm)) * real - mm;
            if (most > 0 && room > 0) book.LoadWagons(line, run, here, tick, trains.WagonKg, trains.WagonMm, (int)Math.Min(int.MaxValue, most), (int)Math.Min(int.MaxValue, room));
        }

        // What is aboard as wagons, by class.
        static List<(StockClass stock, int wagons)> WagonsAboard(RailFreightBook book, WagonloadTrains trains, int line, int run)
        {
            var groups = new List<(StockClass, int)>();
            for (int i = 0; i < StockClasses.Count; i++)
            {
                int wagons = book.WagonsAboard(line, run, (StockClass)i, trains.WagonKg((StockClass)i));
                if (wagons > 0) groups.Add(((StockClass)i, wagons));
            }

            return groups;
        }

        static StockClass OnlyClass(long[] aboard, StockClass none)
        {
            int i = Array.FindIndex(aboard, kg => kg > 0);
            return i < 0 ? none : (StockClass)i;
        }

        // Seconds a terminal's places take for the goods, class after class, as fast as the calendar runs.
        static long WorkSeconds(TerminalModel work, WagonloadTrains trains, long[] kg, int real, bool loading)
        {
            long seconds = 0;
            for (int i = 1; work != null && i < kg.Length; i++)
            {
                if (kg[i] <= 0) continue;
                long each = TerminalVisits.Each(kg[i], real);
                seconds += RailFreight.SecondsAt(each, work.KgPerHour((StockClass)i, loading, WagonBlocks.WagonsOf(each, trains.WagonKg((StockClass)i))));
            }

            return seconds;
        }

        static long Lead(TerminalModel work, TransitVehicleType train) =>
            work != null ? TerminalCalls.LeadSeconds(work, train) : FreightPlaceRules.Current.ShuntSeconds(LoadingPlaceKind.None);

        // The call as the view draws it: at a terminal the wagons emptied from the last group forwards and filled from the first back;
        // at a yard and beyond the map the wagons it leaves with, loaded as they are. A train made up afresh is drawn as its new wagons.
        static FreightCall[] Drawn(TerminalModel work, ulong tick, WagonGroup[] came, WagonGroup[] leaves, bool same, long[] before, long[] off, long[] left, long[] on,
            long offFrom, long offWork, long onFrom, long onWork)
        {
            int n = leaves.Length;
            var calls = new FreightCall[n];
            var kg = new (long before, long off, long left, long on)[n];
            long offAll = 0, onAll = 0;
            for (int g = 0; g < n; g++)
            {
                int s = (int)leaves[g].Stock;
                long after = WagonloadTrains.DrawnKg(leaves[g], left[s] + on[s]), stay = left[s] == 0 ? 0 : Math.Min(after, WagonloadTrains.DrawnKg(leaves[g], left[s]));
                bool unloads = work != null && same && g < came.Length;
                long had = unloads ? WagonloadTrains.DrawnKg(leaves[g], before[s]) : stay;
                kg[g] = work == null ? (after, 0, after, 0) : (had, unloads && off[s] > 0 ? Math.Max(0, had - stay) : 0, stay, after - stay);
                offAll += kg[g].off;
                onAll += kg[g].on;
            }

            var unloading = new FreightWork[n];
            double at = offFrom;
            for (int g = n - 1; g >= 0; g--)
            {
                double its = offAll > 0 ? offWork * (double)kg[g].off / offAll : 0;
                unloading[g] = FreightWork.Over(at, its, Positions(work, leaves[g], false), kg[g].before - kg[g].off, kg[g].before, leaves[g].WagonKg);
                at += its;
            }

            at = onFrom;
            for (int g = 0; g < n; g++)
            {
                double its = onAll > 0 ? onWork * (double)kg[g].on / onAll : 0;
                calls[g] = new FreightCall(tick, kg[g].before, kg[g].off, kg[g].on, leaves[g].WagonKg, Whole(offFrom + offWork), unloading[g],
                    FreightWork.Over(at, its, Positions(work, leaves[g], true), kg[g].left, kg[g].left + kg[g].on, leaves[g].WagonKg));
                at += its;
            }

            return calls;
        }

        static int Positions(TerminalModel work, in WagonGroup group, bool loading) => work == null ? 1 : work.PositionsOf(group.Stock, loading, group.Wagons);

        static bool Any(long[] kg) => Array.Exists(kg, k => k > 0);

        static int Whole(long seconds) => (int)Math.Min(int.MaxValue, seconds);
    }
}
