using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    // Drawn trains that stand for several real ones (#1694). Where the calendar runs faster than the trains, one that comes and goes
    // is as many as would in the calendar's time: it takes what they all would, in trains for one class each, and is worked as fast as
    // the calendar runs. It is drawn as one of them, of the class most of the goods are.
    public static partial class TerminalVisits
    {
        /// <summary>What each of so many real trains has of some goods, kilograms, the last one's share counted whole.</summary>
        public static long Each(long kg, int real) => real <= 1 ? Math.Max(0, kg) : (Math.Max(0, kg) + real - 1) / real;

        /// <summary>The fewest trains of a capacity that carry some goods, at least one and no more than <paramref name="real"/>.</summary>
        public static int Needed(long kg, long capacityKg, int real) =>
            (int)Math.Max(1, Math.Min(Math.Max(1, real), (Math.Max(0, kg) + Math.Max(1, capacityKg) - 1) / Math.Max(1, capacityKg)));

        /// <summary>
        /// Of the goods aboard a train that stands for <paramref name="real"/>, what the one drawn carries: its share of those
        /// that ride in trains such as it.
        /// </summary>
        public static long DrawnKg(RailFreightBook book, TerminalTrains trains, int line, int run, TransitVehicleType train, int real)
        {
            if (real <= 1) return book.AboardKg(line, run);
            long kg = trains == null ? book.AboardKg(line, run) : Alike(trains, train, book.AboardByClass(line, run));
            return Each(kg, Needed(kg, FreightTrains.CargoKg(train), real));
        }

        static TerminalVisit Several(RailFreightBook book, TerminalTrains trains, TerminalModel work, int line, int run, long here, long otherEnd, ulong tick,
            TransitVehicleType train, StockClass stock, int closedSeconds, int real, int pace)
        {
            long[] before = book.AboardByClass(line, run), off = book.ToUnloadByClass(line, run, here);
            long offWork = WorkSeconds(trains, work, off, real, false);
            long offLead = Sum(off) <= 0 ? 0 : LeadSeconds(work, train);
            long shut = Math.Max(0, closedSeconds);
            ulong unloaded = tick + (ulong)(shut + offLead + offWork) * (ulong)SimConstants.TicksPerSecond;
            book.Unload(line, run, here, unloaded);
            var visit = new TerminalVisit { Train = train, Stock = stock, RealTrains = Math.Max(1, real) };
            long[] left = book.AboardByClass(line, run);
            if (Sum(left) == 0)
            {
                // Empty: it goes on as the trains of the calendar as it runs now.
                visit.RealTrains = Math.Max(1, pace);
                StockClass wanted = TerminalTrains.Next(book.Waiting, line, here, otherEnd, unloaded);
                if (wanted != StockClass.None) visit.Stock = wanted;
                visit.Train = trains.Train(visit.Stock);
            }

            LoadSeveral(book, trains, line, run, here, unloaded, visit.Train, visit.Stock, visit.RealTrains);
            long[] on = book.AboardByClass(line, run);
            for (int i = 0; i < on.Length; i++) on[i] -= left[i];
            long onWork = WorkSeconds(trains, work, on, visit.RealTrains, true);
            // As for one train (TerminalCalls): just unloaded, a terminal shunts it no more; beyond the map it is shunted each way.
            long onLead = Sum(on) <= 0 ? 0 : work != null && Sum(off) > 0 ? 0 : LeadSeconds(work, visit.Train);
            if (offLead + offWork + onLead + onWork <= 0) shut = 0;
            visit.Seconds = Whole(shut + offLead + offWork + onLead + onWork);

            // Drawn: one of the trains, with its share of what rides in such as it.
            bool remade = visit.Train.Id != train.Id;
            long beforeKg = Alike(trains, train, before), offKg = Alike(trains, train, off), leftKg = Alike(trains, visit.Train, left), onKg = Alike(trains, visit.Train, on);
            int cameAs = Needed(beforeKg, FreightTrains.CargoKg(train), real), leavesAs = Needed(leftKg + onKg, FreightTrains.CargoKg(visit.Train), visit.RealTrains);
            (beforeKg, offKg, leftKg, onKg) = (Each(beforeKg, cameAs), Each(offKg, cameAs), Each(leftKg, leavesAs), Each(onKg, leavesAs));
            FreightWork unloading = FreightWork.Over(shut + offLead, offWork, Positions(trains, work, stock, false, train), beforeKg - offKg, beforeKg, FreightTrains.WagonKg(train));
            FreightWork loading = FreightWork.Over(onLead, onWork, Positions(trains, work, visit.Stock, true, visit.Train), leftKg, leftKg + onKg, FreightTrains.WagonKg(visit.Train));
            visit.Call = new FreightCall(tick, remade ? 0 : beforeKg, remade ? 0 : offKg, onKg, FreightTrains.WagonKg(visit.Train), Whole(shut + offLead + offWork), unloading, loading);
            return visit;
        }

        /// <summary>
        /// Loads the class a train is drawn for, then the others that wait, the longest waiting first, each in as many of the real
        /// trains as it needs, while any are left. Returns the kilograms loaded.
        /// </summary>
        static long LoadSeveral(RailFreightBook book, TerminalTrains trains, int line, int run, long key, ulong tick, TransitVehicleType train, StockClass stock, int real)
        {
            var classes = new List<(StockClass stock, long kg, ulong oldest)>(TerminalTrains.Waiting(book.Waiting, line, key, tick));
            classes.Sort((a, b) => (a.stock == stock) != (b.stock == stock) ? (a.stock == stock ? -1 : 1) : a.oldest != b.oldest ? a.oldest.CompareTo(b.oldest) : a.stock.CompareTo(b.stock));
            long loaded = 0;
            foreach ((StockClass its, long _, ulong _) in classes)
            {
                long[] aboard = book.AboardByClass(line, run);
                long free = real;
                for (int i = 0; i < aboard.Length; i++)
                {
                    if (i != (int)its && aboard[i] > 0) free -= Needed(aboard[i], FreightTrains.CargoKg(trains.Train((StockClass)i)), real);
                }

                if (free <= 0) continue;
                TransitVehicleType of = its == stock ? train : trains.Train(its);
                (int axles, float metres) = WagonOf(of);
                loaded += book.Load(line, run, key, tick, Sum(aboard) - aboard[(int)its] + free * FreightTrains.CargoKg(of), its, TerminalCalls.WagonsOf(of), free * FreightTrains.WagonKg(of), axles, metres);
            }

            return loaded;
        }

        // Seconds the goods of all the classes take one way, each at its own speed and as fast as the calendar runs.
        static long WorkSeconds(TerminalTrains trains, TerminalModel work, long[] kg, int real, bool loading)
        {
            long seconds = 0;
            for (int i = 1; i < kg.Length; i++)
            {
                if (kg[i] <= 0) continue;
                var s = (StockClass)i;
                TransitVehicleType train = trains.Train(s);
                long each = Each(kg[i], real);
                seconds += work != null ? RailFreight.SecondsAt(each, work.KgPerHour(s, loading, TerminalCalls.WagonsOf(train))) : AtEdge(train, each, trains.PositionsBeyond(s)) - EdgeLead;
            }

            return seconds;
        }

        const long EdgeLead = RailFreight.ShuntMinutes * 60L;

        static long LeadSeconds(TerminalModel work, TransitVehicleType train) => work == null ? EdgeLead : TerminalCalls.LeadSeconds(work, train);

        static int Positions(TerminalTrains trains, TerminalModel work, StockClass stock, bool loading, TransitVehicleType train) =>
            work == null ? trains.PositionsBeyond(stock) : work.PositionsOf(stock, loading, TerminalCalls.WagonsOf(train));

        // The kilograms of the classes that ride in trains such as this one.
        static long Alike(TerminalTrains trains, TransitVehicleType train, long[] kg)
        {
            long sum = 0;
            for (int i = 0; i < kg.Length; i++)
            {
                if (kg[i] > 0 && trains.Train((StockClass)i).Id == train.Id) sum += kg[i];
            }

            return sum;
        }

        static long Sum(long[] kg)
        {
            long sum = 0;
            foreach (long k in kg) sum += k;
            return sum;
        }

        static int Whole(long seconds) => (int)Math.Min(int.MaxValue, seconds);
    }
}
