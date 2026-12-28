using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>A place freight trains may be sent to: an old yard or a stand-in station, whose <see cref="Work"/> is null, or a drawn terminal.</summary>
    public struct FreightPlace
    {
        public long Key;
        public MapPoint At;
        public TerminalModel Work;
    }

    /// <summary>A freight line to run: its number, its yard and railway end by their keys, its trains and how often they leave.</summary>
    public struct FreightLinePlan
    {
        public int Number;
        public long Yard;
        public long End;
        public int Trains;
        public int HeadwaySeconds;

        /// <summary>What it runs for, a line for each: goods, parcels, or whole lorries with their drivers (<see cref="RollingRoadLines"/>).</summary>
        public TerminalServiceKind Service;

        /// <summary>Which part of a wagonload's way it is (#1364, <see cref="WagonloadPlan"/>); of a trip, <see cref="End"/> is the sorting yard's key.</summary>
        public WagonloadLeg Leg;

        /// <summary>The longest its trains may be, metres, where the wagons say how long they are: of a trip or a sorting yard's line; 0 for every other.</summary>
        public float TrainMetres;
    }

    /// <summary>
    /// Which freight lines a city has (#207, #1363). Every open goods terminal has a line of its own to the nearest railway end
    /// that reaches it, by the terminal's own number. Each railway end has a line to the nearest old yard or open terminal its
    /// trains reach, else to a station standing in for one: the terminal's own where that comes from this end, else one by the
    /// end's number. So a terminal's own line depends on nothing but the terminal and the track, and drawing or removing
    /// another never changes it. A firm's open siding has one likewise, with one train an hour, and is never an end's.
    /// Whole numbers in fixed orders.
    /// </summary>
    public static class FreightServicePlan
    {
        /// <summary>Yards tried for an end's own line, nearest first; stations likewise, in their order.</summary>
        public const int YardsTried = 6;

        /// <param name="yards">Old yards and drawn terminals, by key.</param>
        /// <param name="stations">Stations that stand in where no yard is reached, the first tried first.</param>
        /// <param name="ends">The railway ends, in order.</param>
        /// <param name="used">Line numbers taken already; those given here are added.</param>
        /// <param name="reaches">Whether trains run between a yard and an end, by their keys.</param>
        /// <param name="lorriesReach">The same for a rolling road's train and its ramp; null: as <paramref name="reaches"/>.</param>
        public static List<FreightLinePlan> Lines(IReadOnlyList<FreightPlace> yards, IReadOnlyList<FreightPlace> stations, IReadOnlyList<(long id, MapPoint at)> ends,
            HashSet<int> used, Func<long, long, bool> reaches, Func<long, long, bool> lorriesReach = null)
        {
            var lines = new List<FreightLinePlan>();
            var open = new List<FreightPlace>();
            var points = new List<(long key, MapPoint at)>();
            var terminals = new List<TerminalModel>();
            var apart = new List<TerminalModel>();
            foreach (FreightPlace y in yards)
            {
                if (y.Work != null && (y.Work.Firm != 0 || OpenForParcels(y.Work))) apart.Add(y.Work);
                if (y.Work != null && !OpenForGoods(y.Work)) continue;
                open.Add(y);
                points.Add((y.Key, y.At));
                if (y.Work != null) terminals.Add(y.Work);
            }

            var asked = new Dictionary<(long, long), bool>();
            bool Reaches(long yard, long end)
            {
                if (!asked.TryGetValue((yard, end), out bool yes)) asked[(yard, end)] = yes = reaches(yard, end);
                return yes;
            }

            // The rolling roads' lines come last (RollingRoadLines), under numbers of their own.
            // A firm's siding and a parcel terminal have a line of their own and are never an end's.
            var served = new List<TerminalModel>(terminals);
            served.AddRange(apart);
            List<TerminalService> services = FreightRouting.Services(served, null, ends, Reaches);
            services.RemoveAll(s => s.Kind != TerminalServiceKind.Goods && s.Kind != TerminalServiceKind.Parcels);
            foreach ((long id, MapPoint at) in ends)
            {
                int number = RailFreight.LineNumberFor(id);
                while (!used.Add(number)) number++;
                List<int> nearest = RailFreight.NearestFirst(points, at);
                bool found = false;
                for (int i = 0; !found && i < nearest.Count && i < YardsTried; i++) found = Add(open[nearest[i]], id, number);
                for (int i = 0; !found && i < stations.Count && i < YardsTried; i++) found = Add(stations[i], id, number);
            }

            bool Add(in FreightPlace yard, long end, int number)
            {
                if (!Reaches(yard.Key, end)) return false;
                for (int i = 0; yard.Work != null && i < services.Count; i++)
                {
                    if (services[i].Terminal != yard.Key || services[i].End != end || !used.Add(services[i].Line)) continue;
                    number = services[i].Line;
                    services.RemoveAt(i);
                    break;
                }

                lines.Add(new FreightLinePlan { Number = number, Yard = yard.Key, End = end, Trains = RailFreight.TrainsPerService, HeadwaySeconds = RailFreight.HeadwaySeconds });
                return true;
            }

            foreach (TerminalService s in services)
            {
                if (!used.Add(s.Line)) continue;
                lines.Add(new FreightLinePlan { Number = s.Line, Yard = s.Terminal, End = s.End, Trains = s.Trains, HeadwaySeconds = s.HeadwaySeconds, Service = s.Kind });
            }

            int goodsLines = lines.Count;
            RollingRoadLines.Add(lines, yards, ends, used, lorriesReach ?? Reaches);
            foreach (TerminalModel t in terminals) ShareTrains(lines, goodsLines, t);
            return lines;
        }

        /// <summary>Whether goods trains of the city's own lines call there: a terminal with a place for them, open, and neither a firm's siding nor for parcels.</summary>
        public static bool OpenForGoods(TerminalModel t) => t.Firm == 0 && !t.Parcels && t.HasGoodsPlaces && t.Missing == null;

        /// <summary>Whether parcel trains call there: a city's own parcel terminal, open. It has its own line and no other calls.</summary>
        public static bool OpenForParcels(TerminalModel t) => t != null && t.Firm == 0 && t.Parcels && t.Missing == null;

        // Its trains are the terminal's (2 to 6 by what it holds), also where several ends have their line to it: at least one each, the first lines the rest.
        // The lines from goodsLines on are the rolling roads': a terminal's goods trains share with its own, where that runs.
        static void ShareTrains(List<FreightLinePlan> lines, int goodsLines, TerminalModel t)
        {
            var mine = new List<int>();
            bool lorries = false;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Yard != t.Key) continue;
                if (i < goodsLines) mine.Add(i);
                else lorries = true;
            }

            if (mine.Count == 0) return;
            int trains = FreightRouting.TrainsOf(t, TerminalServiceKind.Goods, FreightTrackRules.Current, lorries);
            for (int k = 0; k < mine.Count; k++)
            {
                FreightLinePlan line = lines[mine[k]];
                line.Trains = Math.Max(1, trains / mine.Count + (k < trains % mine.Count ? 1 : 0));
                line.HeadwaySeconds = FreightRouting.HeadwaySeconds(line.Trains);
                lines[mine[k]] = line;
            }
        }
    }
}
