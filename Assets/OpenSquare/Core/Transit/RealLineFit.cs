using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Where a line's vehicles cannot get on: between two stops of it by their place in the line, from 1, or a stop and
    /// its depot, 0. <see cref="Whole"/> when nothing cuts it; a line refused for something other than its way is
    /// <see cref="NotItsWay"/>.
    /// </summary>
    public readonly struct LineCut
    {
        public readonly int From, To;
        readonly bool m_Cut;

        public LineCut(int from, int to)
        {
            From = from;
            To = to;
            m_Cut = true;
        }

        public static LineCut Whole => default;

        public static LineCut NotItsWay => new LineCut(-1, -1);

        public bool IsWhole => !m_Cut;

        /// <summary>The depot's vehicles do not get to the line, or not back: another depot may do.</summary>
        public bool AtDepot => m_Cut && From >= 0 && (From == 0 || To == 0);

        /// <summary>Between two stops.</summary>
        public bool BetweenStops => m_Cut && From > 0 && To > 0;
    }

    /// <summary>
    /// How an imported real line is made to run on the streets and tracks there are (#1272): the part of it nothing cuts,
    /// and the depot it runs from. Free of Unity.
    /// </summary>
    public static class RealLineFit
    {
        /// <summary>Most parts of one line tried.</summary>
        public const int MostParts = 12;

        /// <summary>Most depots there already that one part of a line is tried from.</summary>
        public const int MostDepots = 6;

        /// <summary>
        /// Opens the longest part of a line of <paramref name="stops"/> stops its vehicles can run: the whole line, else,
        /// cut between two stops (track that ends at the map's edge, a street not joined), the longer of the parts each
        /// side of the cut, and so on. Cut at the depot from every depot tried, the end stop the vehicles cannot get to
        /// (or back from) is left out. <paramref name="open"/> is given a part's first stop (from 0) and its number of
        /// stops, opens it and returns <see cref="LineCut.Whole"/>, or says where it is cut (its stops counted from 1).
        /// False when no part of two stops or more opens.
        /// </summary>
        public static bool Open(int stops, Func<int, int, LineCut> open, out int first, out int count)
        {
            first = 0;
            count = 0;
            var parts = new List<(int first, int count)>();
            var seen = new HashSet<(int, int)>();
            void Add(int at, int n)
            {
                if (n >= 2 && seen.Add((at, n))) parts.Add((at, n));
            }

            Add(0, stops);
            for (int tries = 0; parts.Count > 0 && tries < MostParts; tries++)
            {
                // The longest part left, the first of them along the line.
                int best = 0;
                for (int i = 1; i < parts.Count; i++)
                {
                    if (parts[i].count > parts[best].count || (parts[i].count == parts[best].count && parts[i].first < parts[best].first)) best = i;
                }

                (int at, int n) = parts[best];
                parts.RemoveAt(best);
                LineCut cut = open(at, n);
                if (cut.IsWhole)
                {
                    first = at;
                    count = n;
                    return true;
                }

                if (cut.AtDepot)
                {
                    if (cut.From == 0) Add(at + 1, n - 1);
                    else Add(at, n - 1);
                }
                else if (cut.BetweenStops)
                {
                    int low = Math.Min(cut.From, cut.To), high = Math.Max(cut.From, cut.To);
                    if (high - low == 1)
                    {
                        Add(at, low);
                        Add(at + low, n - low);
                    }
                    else
                    {
                        // The way back from the last stop to the first: one end is past where they can turn.
                        Add(at, n - 1);
                        Add(at + 1, n - 1);
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// The depots to try for a line of <paramref name="vehicles"/> vehicles, as indexes into <paramref name="depots"/>
        /// (metres from the line, free bays): those with room for all of them nearest first, then those with room for some,
        /// at most <see cref="MostDepots"/>.
        /// </summary>
        public static List<int> DepotOrder(IReadOnlyList<(float metres, int freeBays)> depots, int vehicles)
        {
            var order = new List<int>();
            for (int i = 0; i < depots.Count; i++)
            {
                if (depots[i].freeBays > 0) order.Add(i);
            }

            order.Sort((a, b) =>
            {
                bool roomA = depots[a].freeBays >= vehicles, roomB = depots[b].freeBays >= vehicles;
                if (roomA != roomB) return roomA ? -1 : 1;
                int c = depots[a].metres.CompareTo(depots[b].metres);
                return c != 0 ? c : a.CompareTo(b);
            });
            if (order.Count > MostDepots) order.RemoveRange(MostDepots, order.Count - MostDepots);
            return order;
        }
    }
}
