using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>Which part of the way a freight line runs (#1364).</summary>
    public enum WagonloadLeg : byte
    {
        /// <summary>Terminal to railway end and back, as every line does without a sorting yard.</summary>
        Direct = 0,

        /// <summary>Sorting yard to railway end and back, with wagons for many terminals.</summary>
        Through = 1,

        /// <summary>Terminal to sorting yard and back.</summary>
        Trip = 2,
    }

    /// <summary>A sorting yard as the freight lines know it (#1364).</summary>
    public struct SortingYard
    {
        /// <summary>The key goods and trains know it by, and its terminal's number.</summary>
        public long Key;
        public int Number;
        public MapPoint At;

        /// <summary>The player switched it on, and it has its track to the line and all it needs.</summary>
        public bool Open;

        /// <summary>Wagons it sorts a day (<see cref="FreightTrackRules.WagonsSorted"/>), whole trains and single wagons its tracks hold.</summary>
        public int WagonsPerDay;
        public int TrainsHeld;
        public int WagonsHeld;

        /// <summary>Wagons of its longest train; 0 when not known.</summary>
        public int TrainWagons;

        /// <summary>The longest its trains and those of the trips to it may be, metres; 0 for the rules' own length.</summary>
        public float TrainMetres;

        /// <summary>
        /// The sorting yard a terminal is, for the lines: what its tracks sort and hold, and its trains as long as two of its
        /// arrival and departure tracks, one for a train that comes and one for the next.
        /// </summary>
        /// <param name="trains">Its trains; null where no stock runs on its track, and it stays shut.</param>
        public static SortingYard Of(TerminalModel yard, MapPoint at, WagonloadTrains trains, FreightTrackRules rules)
        {
            rules ??= FreightTrackRules.Current;
            List<StandTrack> tracks = TerminalStands.YardTracks(yard, rules);
            float metres = Math.Min(rules.TrainLength, TerminalStands.MetresFor(tracks, 2)), all = 0f;
            foreach (TerminalTrack t in yard.Tracks)
            {
                if (YardTracks.IsSorting(t.Role) || t.Role == FreightTrackRole.Holding) all += t.Length;
            }

            return new SortingYard
            {
                Key = yard.Key,
                Number = yard.Number,
                At = at,
                Open = yard.Sorts && yard.SortingMissing == null && trains != null && metres > trains.LocoMetres,
                WagonsPerDay = yard.Figures(rules, 0f, 0f).WagonsSortedPerDay,
                TrainsHeld = TerminalStands.Count(tracks, metres, false),
                WagonsHeld = trains == null ? 0 : (int)(all * 1000f / trains.WagonMm(trains.UsualStock)),
                TrainWagons = trains == null ? 0 : trains.UsualWagons(metres),
                TrainMetres = metres,
            };
        }

        /// <summary>Whether its lines run: a yard with tracks for sorting stays an ordinary one until it is switched on.</summary>
        public readonly bool Sorts => Open && WagonsPerDay > 0;

        /// <summary>Whether so many wagons more have track there.</summary>
        public readonly bool HasRoom(int standing, int more) => (long)standing + more <= WagonsHeld;
    }

    /// <summary>
    /// The freight lines of a city with sorting yards (#1364), made from those it has without them
    /// (<see cref="FreightServicePlan"/>). Each yard switched on has a line to every railway end it reaches, of the nearest
    /// six. Each terminal has one to the nearest such yard its trains reach, in place of all but one of its direct trains, and a firm's
    /// siding in place of its one train. Without a yard switched on nothing is changed or asked. Whole numbers in fixed orders.
    /// </summary>
    public static class WagonloadPlan
    {
        /// <summary>
        /// The line numbers of a terminal's trips and a yard's first railway end, from the top of the two bands terminals' lines
        /// have (<see cref="FreightRouting.LineOf"/>) downwards: they would meet terminals' own only past two million of them.
        /// </summary>
        public static int TripLineOf(int terminalNumber) => FromTop(terminalNumber, FreightRouting.LineBase + (1 << 22));

        /// <summary>See <see cref="TripLineOf"/>.</summary>
        public static int ThroughLineOf(int yardNumber) => FromTop(yardNumber, FreightRouting.LineBase + (1 << 23));

        static int FromTop(int number, int top) =>
            number >= 1 && number <= FreightRouting.MaxTerminalNumber ? top - number : throw new ArgumentOutOfRangeException(nameof(number));

        /// <param name="sorting">The city's sorting yards; null, or none that sorts: the lines are those of <see cref="FreightServicePlan.Lines"/>.</param>
        /// <param name="reaches">Whether trains run between a yard or terminal and a railway end, by their keys.</param>
        /// <param name="trips">Whether trains run between a terminal and a sorting yard, by their keys.</param>
        /// <param name="staysDirect">Terminals whose lines stay as they are: the player chose their train, or their goods may not be sorted.</param>
        /// <param name="tooLong">
        /// The classes whose wagons are too long for trips of a length, metres, to a yard and for the yard's own trains, as bits, by
        /// the yard's key (<see cref="WagonloadTrains.TooLong"/>). A siding that would lose one its places work keeps its direct
        /// train. Null: none are.
        /// </param>
        public static List<FreightLinePlan> Lines(IReadOnlyList<FreightPlace> yards, IReadOnlyList<FreightPlace> stations, IReadOnlyList<(long id, MapPoint at)> ends, HashSet<int> used,
            Func<long, long, bool> reaches, Func<long, long, bool> lorriesReach, IReadOnlyList<SortingYard> sorting, Func<long, long, bool> trips, Func<TerminalModel, bool> staysDirect = null, Func<long, float, uint> tooLong = null)
        {
            List<FreightLinePlan> lines = FreightServicePlan.Lines(yards, stations, ends, used, reaches, lorriesReach);
            var open = new List<SortingYard>();
            for (int i = 0; sorting != null && i < sorting.Count; i++)
            {
                if (sorting[i].Sorts) open.Add(sorting[i]);
            }

            if (open.Count == 0) return lines;
            int direct = lines.Count;
            open.Sort((a, b) => a.Key.CompareTo(b.Key));
            var points = new List<(long key, MapPoint at)>();
            foreach (SortingYard y in open)
            {
                if (AddThrough(lines, y, ends, used, reaches)) points.Add((y.Key, y.At));
            }

            if (points.Count == 0) return lines;
            var served = new List<TerminalModel>();
            foreach (FreightPlace p in yards)
            {
                if (p.Work != null && p.Work.HasGoodsPlaces && !p.Work.Parcels && p.Work.Missing == null && (staysDirect == null || !staysDirect(p.Work))) served.Add(p.Work);
            }

            served.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (TerminalModel t in served)
            {
                // A yard with loading places of its own needs no trip to itself.
                if (points.Exists(p => p.key == t.Key)) continue;
                List<int> nearest = RailFreight.NearestFirst(points, t.Gate);
                for (int i = 0; i < nearest.Count && i < FreightServicePlan.YardsTried; i++)
                {
                    long yard = points[nearest[i]].key;
                    SortingYard to = open.Find(y => y.Key == yard);
                    // Its direct train stands divided on all its tracks (#1760), a trip on one of them: another yard may still do.
                    if (t.Firm != 0 && lines.FindIndex(0, direct, l => l.Yard == t.Key && l.Service == TerminalServiceKind.Goods) >= 0 && Lost(t, to, 1, tooLong) != 0) continue;
                    if (!trips(t.Key, yard)) continue;
                    AddTrip(lines, direct, t, to, used, tooLong);
                    break;
                }
            }

            return lines;
        }

        /// <summary>The yard a terminal's trips go to; false when it has none.</summary>
        public static bool TryYardOf(IReadOnlyList<FreightLinePlan> lines, long terminal, out long yard)
        {
            foreach (FreightLinePlan l in lines)
            {
                if (l.Leg != WagonloadLeg.Trip || l.Yard != terminal) continue;
                yard = l.End;
                return true;
            }

            yard = 0;
            return false;
        }

        // The yard's trains, two to six by what it holds, shared among its railways: at least one each, the nearest the rest.
        static bool AddThrough(List<FreightLinePlan> lines, in SortingYard yard, IReadOnlyList<(long id, MapPoint at)> ends, HashSet<int> used, Func<long, long, bool> reaches)
        {
            var reached = new List<long>();
            List<int> nearest = RailFreight.NearestFirst(ends, yard.At);
            for (int i = 0; i < nearest.Count && i < FreightRouting.EndsTried; i++)
            {
                if (reaches(yard.Key, ends[nearest[i]].id)) reached.Add(ends[nearest[i]].id);
            }

            int trains = FreightRouting.Trains(yard.TrainsHeld, 1f, 0f).goods;
            for (int k = 0; k < reached.Count; k++)
            {
                int number = k == 0 ? ThroughLineOf(yard.Number) : RailFreight.LineNumberFor(reached[k]);
                while (!used.Add(number)) number += k == 0 ? -1 : 1;
                int its = Math.Max(1, trains / reached.Count + (k < trains % reached.Count ? 1 : 0));
                lines.Add(new FreightLinePlan { Number = number, Yard = yard.Key, End = reached[k], Trains = its, HeadwaySeconds = FreightRouting.HeadwaySeconds(its), Leg = WagonloadLeg.Through, TrainMetres = MetresOf(yard) });
            }

            return reached.Count > 0;
        }

        static float MetresOf(in SortingYard yard) => yard.TrainMetres > 0f ? yard.TrainMetres : FreightTrackRules.Current.TrainLength;

        // As long as so many trains have a track each at the terminal, and one at the yard. A terminal drawn without a track that is
        // measured keeps the yard's length.
        static float TripMetres(TerminalModel t, in SortingYard yard, int trains)
        {
            float there = TerminalStands.MetresFor(TerminalStands.Tracks(t, FreightTrackRules.Current), trains);
            return there > 0f ? Math.Min(there, MetresOf(yard)) : MetresOf(yard);
        }

        // The classes its places work, and a wagon carries, that so many trips are too short for.
        static uint Lost(TerminalModel t, in SortingYard yard, int trains, Func<long, float, uint> tooLong) =>
            tooLong == null ? 0 : tooLong(yard.Key, TripMetres(t, yard, trains)) & t.Wagons & t.Worked;

        static void AddTrip(List<FreightLinePlan> lines, int direct, TerminalModel t, in SortingYard yard, HashSet<int> used, Func<long, float, uint> tooLong)
        {
            var mine = new List<int>();
            for (int i = 0; i < direct; i++)
            {
                if (lines[i].Yard == t.Key && lines[i].Service == TerminalServiceKind.Goods) mine.Add(i);
            }

            bool siding = t.Firm != 0;
            if (siding && mine.Count > 0)
            {
                // Its track has room for one train an hour: that goes to the yard, under the same number.
                FreightLinePlan line = lines[mine[0]];
                line.End = yard.Key;
                line.Leg = WagonloadLeg.Trip;
                line.TrainMetres = TripMetres(t, yard, line.Trains);
                lines[mine[0]] = line;
                return;
            }

            int trains = 0;
            foreach (int i in mine)
            {
                FreightLinePlan line = lines[i];
                trains += line.Trains - 1;
                line.Trains = 1;
                line.HeadwaySeconds = FreightRouting.HeadwaySeconds(1);
                lines[i] = line;
            }

            // One no railway end reaches has its trips alone. Never more than have a track there at once: one at the yard could wait for
            // a track the terminal's other trains hold while these wait for the yard's.
            if (mine.Count == 0) trains = siding ? 1 : FreightRouting.TrainsOf(t, TerminalServiceKind.Goods, FreightTrackRules.Current) - 1;
            trains = Math.Max(1, trains);
            // Without a direct train nothing else takes what the trips are too short for: fewer of them, on its longest tracks.
            if (mine.Count == 0)
            {
                uint least = Lost(t, yard, 1, tooLong);
                while (trains > 1 && Lost(t, yard, trains, tooLong) != least) trains--;
            }

            int number = siding ? FreightRouting.LineOf(t.Number, TerminalServiceKind.Goods) : TripLineOf(t.Number);
            while (!used.Add(number)) number--;
            lines.Add(new FreightLinePlan { Number = number, Yard = t.Key, End = yard.Key, Trains = trains, HeadwaySeconds = FreightRouting.HeadwaySeconds(trains, siding), Leg = WagonloadLeg.Trip, TrainMetres = TripMetres(t, yard, trains) });
        }
    }
}
