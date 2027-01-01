using System;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>What a call made of a train (#1363): the train it leaves as, the class it carries, how long it stands and how its wagons were worked.</summary>
    public struct TerminalVisit
    {
        public TransitVehicleType Train;
        public StockClass Stock;
        public int Seconds;
        public FreightCall Call;

        /// <summary>How many real trains it stands for as it leaves (#1694).</summary>
        public int RealTrains;
    }

    /// <summary>
    /// The calls of a drawn terminal's trains, at the terminal and at the map's edge (#1363): what is for that end comes off,
    /// an empty train is made up for what waits (<see cref="TerminalTrains.Next"/>), and goods of its class alone go on.
    /// </summary>
    public static partial class TerminalVisits
    {
        /// <param name="work">The terminal, or null at the map's edge, where the yard beyond works a train as a station does.</param>
        /// <param name="train">The train as it pulls in, made up for <paramref name="stock"/>.</param>
        /// <param name="closedSeconds">Seconds until the terminal opens: the train stands so long before it is worked.</param>
        /// <param name="real">How many real trains it stands for as it pulls in (#1694).</param>
        /// <param name="pace">How many it stands for once empty: how many times as fast as the trains the calendar runs.</param>
        public static TerminalVisit Call(RailFreightBook book, TerminalTrains trains, TerminalModel work, int line, int run, long here, long otherEnd, ulong tick,
            TransitVehicleType train, StockClass stock, int closedSeconds = 0, int real = 1, int pace = 1)
        {
            if (stock == StockClass.None) stock = trains.Usual;
            if (work == null) closedSeconds = 0;
            if (real > 1 || pace > 1) return Several(book, trains, work, line, run, here, otherEnd, tick, train, stock, closedSeconds, real, pace);
            long before = book.AboardKg(line, run), offKg = book.KgToUnload(line, run, here);
            int off = work != null ? TerminalCalls.OffSeconds(work, stock, train, offKg) : AtEdge(train, offKg, trains.PositionsBeyond(stock));
            ulong unloaded = tick + (ulong)(Math.Max(0, closedSeconds) + (long)off) * (ulong)SimConstants.TicksPerSecond;
            book.Unload(line, run, here, unloaded);
            TransitVehicleType leaves = train;
            StockClass next = stock;
            if (book.AboardKg(line, run) == 0)
            {
                StockClass wanted = TerminalTrains.Next(book.Waiting, line, here, otherEnd, unloaded);
                if (wanted != StockClass.None) next = wanted;
                // Also for the same goods: the terminal's tracks may have room for another length now.
                leaves = trains.Train(next);
            }

            long onKg = Load(book, line, run, here, unloaded, leaves, next);
            var visit = new TerminalVisit { Train = leaves, Stock = next, RealTrains = 1 };
            if (work != null)
            {
                visit.Call = TerminalCalls.Call(work, tick, train, stock, before, offKg, leaves, next, onKg, out visit.Seconds, closedSeconds);
                return visit;
            }

            int positions = trains.PositionsBeyond(next);
            visit.Seconds = off + AtEdge(leaves, onKg, positions);
            bool remade = leaves.Id != train.Id;
            visit.Call = new FreightCall(tick, remade ? 0 : before, remade ? 0 : offKg, onKg, FreightTrains.WagonKg(leaves), FreightTrains.SecondsPerWagon(leaves, RailFreight.SecondsPerWagon), positions, off);
            return visit;
        }

        /// <summary>
        /// The goods handed in while a train stood go with it as it leaves. An empty one may take another class than it was made
        /// up for where the same wagons carry it; <paramref name="stock"/> is then that.
        /// </summary>
        public static long LoadLate(RailFreightBook book, TerminalTrains trains, int line, int run, long here, long otherEnd, ulong tick, TransitVehicleType train, ref StockClass stock, int real = 1)
        {
            if (book.AboardKg(line, run) == 0)
            {
                StockClass wanted = TerminalTrains.Next(book.Waiting, line, here, otherEnd, tick);
                if (wanted != StockClass.None && trains.Train(wanted).Id == train.Id) stock = wanted;
                else if (real > 1) return 0; // drawn as another train: they wait for the next
            }

            if (real > 1) return LoadSeveral(book, trains, line, run, here, tick, train, stock, real);
            return Load(book, line, run, here, tick, train, stock);
        }

        static long Load(RailFreightBook book, int line, int run, long key, ulong tick, TransitVehicleType train, StockClass stock)
        {
            (int axles, float metres) = WagonOf(train);
            return book.Load(line, run, key, tick, FreightTrains.CargoKg(train), stock, TerminalCalls.WagonsOf(train), FreightTrains.WagonKg(train), axles, metres);
        }

        /// <summary>
        /// Loads the train of an old yard, or of a station standing in for one, with what waits there (<paramref name="only"/>: of
        /// that cargo): by its weight as ever, and by its real wagons where explosives must keep their distance. As much as
        /// <paramref name="real"/> such trains take (#1694).
        /// </summary>
        public static long LoadOld(RailFreightBook book, int line, int run, long key, ulong tick, TransitVehicleType train, CargoClass? only, int real = 1)
        {
            (int axles, float metres) = WagonOf(train);
            return book.Load(line, run, key, tick, FreightTrains.CargoKg(train) * Math.Max(1, real), only, train == null ? 0 : TerminalCalls.WagonsOf(train), FreightTrains.WagonKg(train) * Math.Max(1, real), axles, metres);
        }

        // A wagon's axles and length; the container wagon's where its model is not loaded.
        static (int axles, float metres) WagonOf(TransitVehicleType train)
        {
            AssetDefinition wagon = AssetCatalog.Current?.Find(train?.MiddleAssetId ?? string.Empty)?.Definition;
            return (wagon != null && wagon.Spec.Axles > 0 ? wagon.Spec.Axles : 4, wagon != null && wagon.DepthMetres > 0 ? (float)wagon.DepthMetres : RailFreight.WagonMetres);
        }

        static int AtEdge(TransitVehicleType train, long kg, int positions) =>
            RailFreight.HandlingSeconds(kg, FreightTrains.SecondsPerWagon(train, RailFreight.SecondsPerWagon), FreightTrains.WagonKg(train), positions);
    }
}
