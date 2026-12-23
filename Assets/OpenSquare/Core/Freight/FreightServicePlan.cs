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
    }

    /// <summary>
    /// Which freight lines a city has (#207, #1363). Each railway end keeps a line of its own, to the nearest old yard or open
    /// goods terminal its trains reach, else to a station standing in for one. Then every open goods terminal without a line
    /// gets one from the nearest end that reaches it, by the terminal's own number. Whole numbers in fixed orders.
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
        public static List<FreightLinePlan> Lines(IReadOnlyList<FreightPlace> yards, IReadOnlyList<FreightPlace> stations, IReadOnlyList<(long id, MapPoint at)> ends,
            HashSet<int> used, Func<long, long, bool> reaches)
        {
            var lines = new List<FreightLinePlan>();
            var open = new List<FreightPlace>();
            var points = new List<(long key, MapPoint at)>();
            var terminals = new List<TerminalModel>();
            foreach (FreightPlace y in yards)
            {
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

            var served = new HashSet<long>();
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
                if (yard.Work != null) served.Add(yard.Key);
                lines.Add(new FreightLinePlan { Number = number, Yard = yard.Key, End = end, Trains = RailFreight.TrainsPerService, HeadwaySeconds = RailFreight.HeadwaySeconds });
                return true;
            }

            foreach (TerminalService s in FreightRouting.Services(terminals, served, ends, Reaches))
            {
                // A rolling road's line is phase 2's (#1363).
                if (s.Kind != TerminalServiceKind.Goods || !used.Add(s.Line)) continue;
                lines.Add(new FreightLinePlan { Number = s.Line, Yard = s.Terminal, End = s.End, Trains = s.Trains, HeadwaySeconds = s.HeadwaySeconds });
            }

            foreach (TerminalModel t in terminals) ShareTrains(lines, t);
            return lines;
        }

        /// <summary>Whether goods trains of the city's own lines call there: a terminal with a place for them, open, and neither a firm's siding nor for parcels.</summary>
        public static bool OpenForGoods(TerminalModel t) => t.Firm == 0 && !t.Parcels && t.HasGoodsPlaces && t.Missing == null;

        // Its trains are the terminal's (2 to 6 by what it holds), also where several ends have their line to it: at least one each, the first lines the rest.
        static void ShareTrains(List<FreightLinePlan> lines, TerminalModel t)
        {
            var mine = new List<int>();
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Yard == t.Key) mine.Add(i);
            }

            if (mine.Count == 0) return;
            int trains = FreightRouting.TrainsOf(t, TerminalServiceKind.Goods, FreightTrackRules.Current);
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
