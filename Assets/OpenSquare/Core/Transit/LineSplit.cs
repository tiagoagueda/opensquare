using System;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// How a line whose way is cut could run as two until the repair (#1816): the longest first part, from its first stop,
    /// and the longest second part, to its last, that each have a depot whose vehicles reach every stop of the part and get
    /// back. Stops between the two are left out for now. No split when a part would have a single stop or no depot reaches
    /// it: the line stays suspended. Pure.
    /// </summary>
    public static class LineSplit
    {
        /// <summary>The fewest stops of a line.</summary>
        public const int FewestStops = 2;

        public readonly struct Part
        {
            /// <summary>The place of its first stop on the whole line, from 0.</summary>
            public readonly int From;

            public readonly int Count;

            /// <summary>The place of its depot in the list tried.</summary>
            public readonly int Depot;

            public Part(int from, int count, int depot)
            {
                From = from;
                Count = count;
                Depot = depot;
            }
        }

        /// <summary>
        /// Plans the two parts of a line of <paramref name="stops"/> stops. <paramref name="runs"/> says whether vehicles
        /// of a depot (by its place among <paramref name="depots"/>, tried in order: the line's own first) can serve so many
        /// stops from one on. Of depots that reach as many stops the first is taken.
        /// </summary>
        public static bool TryPlan(int stops, int depots, Func<int, int, int, bool> runs, out Part first, out Part second)
        {
            second = default;
            // The first part leaves at least a second one's stops.
            first = Longest(stops - FewestStops, depots, (depot, count) => runs(depot, 0, count), count => 0);
            if (first.Count == 0) return false;
            int rest = stops - first.Count;
            second = Longest(rest, depots, (depot, count) => runs(depot, stops - count, count), count => stops - count);
            return second.Count > 0;
        }

        /// <summary>
        /// The first depot whose vehicles serve the whole line, by its place among <paramref name="depots"/>, or -1: then only
        /// the way to its own depot is cut, and it need not be split at all.
        /// </summary>
        public static int WholeFrom(int depots, Func<int, bool> runsWhole)
        {
            for (int depot = 0; depot < depots; depot++)
            {
                if (runsWhole(depot)) return depot;
            }

            return -1;
        }

        /// <summary>How the line's vehicles are shared by the parts' stops: at least one each, so a line of one vehicle needs a second.</summary>
        public static (int first, int second) Share(int vehicles, int firstStops, int secondStops)
        {
            int first = (int)Math.Round((double)vehicles * firstStops / Math.Max(1, firstStops + secondStops), MidpointRounding.AwayFromZero);
            first = Math.Max(1, Math.Min(first, vehicles - 1));
            return (first, Math.Max(1, vehicles - first));
        }

        /// <summary>
        /// The vehicles of the line joined again: all it had (<paramref name="whole"/>), even where a part's depot had room
        /// for fewer. When the player gave a part another number than it got at the split, those of both parts.
        /// </summary>
        public static int Joined(int whole, int firstGiven, int secondGiven, int first, int second) =>
            whole > 0 && first == firstGiven && second == secondGiven ? whole : first + second;

        static Part Longest(int most, int depots, Func<int, int, bool> runs, Func<int, int> from)
        {
            int best = 0, by = 0;
            for (int depot = 0; depot < depots && best < most; depot++)
            {
                // Vehicles that cannot serve one stop more than another depot's, or the fewest, are no better.
                int good = Math.Max(best + 1, FewestStops);
                if (good > most || !runs(depot, good)) continue;
                int bad = most + 1;
                while (bad - good > 1)
                {
                    int middle = (good + bad) / 2;
                    if (runs(depot, middle)) good = middle;
                    else bad = middle;
                }

                best = good;
                by = depot;
            }

            return best == 0 ? default : new Part(from(best), best, by);
        }
    }
}
