using System;
using System.Collections.Generic;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Core.Setup
{
    /// <summary>Why an invented map makes a poor start (issue #1822).</summary>
    [Flags]
    public enum MapProblem
    {
        None = 0,

        /// <summary>Less than <see cref="MapSurvey.LeastDry"/> of the map is dry land.</summary>
        NearlyAllWater = 1,

        /// <summary>No piece of dry land big enough for a town reaches near the middle, where the road and the city start.</summary>
        NoRoomForATown = 2,

        /// <summary>No road can lead from the middle to the edge (<see cref="OutsideRoadPlan.Find"/>).</summary>
        NoRoadOut = 4,
    }

    /// <summary>
    /// What an invented map has to offer before it is played (issue #1822): how much of it is dry, how much of that is
    /// level enough for every kind of building, and how much dry land hangs together near the middle, from a grid of
    /// heights. The New game page shows it under the preview, and its dice pass over seeds with a
    /// <see cref="Problems"/>. Pure arithmetic: the same ground gives the same survey. Tested in .NET.
    /// </summary>
    public sealed class MapSurvey
    {
        /// <summary>The share of the map that has to be dry land for it not to be called nearly all water.</summary>
        public const double LeastDry = 0.25;

        /// <summary>
        /// Dry land a town needs, m²: what an island needs for the road to start on it
        /// (<see cref="OutsideRoadPlan.MinIslandArea"/>), or on a small map a tenth of it.
        /// </summary>
        public static double LeastTown(double width, double length) => Math.Min(OutsideRoadPlan.MinIslandArea, 0.1 * width * length);

        /// <summary>
        /// The steepest ground called level, rise over run: what sheds and factories build on, the least of any use
        /// (<see cref="SlopedSite.MaxSlopeByUse"/>).
        /// </summary>
        public static readonly double LevelGrade = SlopedSite.MaxSlope(3); // BuildingUse.Industry

        /// <summary>Dry land and level dry land, shares of the whole map, 0 to 1.</summary>
        public double DryShare { get; private set; }

        public double LevelShare { get; private set; }

        /// <summary>The biggest piece of dry land that reaches near the middle, m².</summary>
        public double TownArea { get; private set; }

        /// <summary>Whether a road leads out of the middle; null until it was looked for (<see cref="SetRoad"/>).</summary>
        public bool? RoadOut { get; private set; }

        public MapProblem Problems { get; private set; }

        public void SetRoad(bool found)
        {
            RoadOut = found;
            if (!found) Problems |= MapProblem.NoRoadOut;
        }

        /// <param name="aboveSea">
        /// The ground above the sea, metres, at the middle of <paramref name="columns"/> x <paramref name="rows"/> cells,
        /// row by row from the south-west; under any water, a number below 0.
        /// </param>
        public static MapSurvey Of(float[] aboveSea, int columns, int rows, double width, double length)
        {
            int n = columns * rows;
            if (aboveSea == null || aboveSea.Length < n || n == 0) throw new ArgumentException("no ground to survey", nameof(aboveSea));
            double stepX = width / columns, stepZ = length / rows, cell = stepX * stepZ;
            bool Dry(int c) => aboveSea[c] >= OutsideRoadPlan.DryHeight;
            int dry = 0, level = 0;
            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < columns; i++)
                {
                    int c = j * columns + i;
                    if (!Dry(c)) continue;
                    dry++;
                    if (Slope(aboveSea, columns, rows, i, j, stepX, stepZ) <= LevelGrade) level++;
                }
            }

            var survey = new MapSurvey { DryShare = dry / (double)n, LevelShare = level / (double)n };

            // Pieces of dry land, side by side; as near the middle as a road may start (OutsideRoadPlan.Find).
            double reach = Math.Min(width, length) / 3.0;
            var seen = new bool[n];
            var open = new Stack<int>();
            for (int start = 0; start < n; start++)
            {
                if (seen[start] || !Dry(start)) continue;
                int cells = 0;
                bool near = false;
                seen[start] = true;
                open.Push(start);
                while (open.Count > 0)
                {
                    int c = open.Pop(), i = c % columns, j = c / columns;
                    cells++;
                    double x = (i + 0.5) * stepX - width * 0.5, z = (j + 0.5) * stepZ - length * 0.5;
                    near |= x * x + z * z <= reach * reach;
                    void Next(bool inside, int to)
                    {
                        if (!inside || seen[to] || !Dry(to)) return;
                        seen[to] = true;
                        open.Push(to);
                    }

                    Next(i > 0, c - 1);
                    Next(i < columns - 1, c + 1);
                    Next(j > 0, c - columns);
                    Next(j < rows - 1, c + columns);
                }

                if (near) survey.TownArea = Math.Max(survey.TownArea, cells * cell);
            }

            if (survey.DryShare < LeastDry) survey.Problems |= MapProblem.NearlyAllWater;
            if (survey.TownArea < LeastTown(width, length)) survey.Problems |= MapProblem.NoRoomForATown;
            return survey;
        }

        // The slope from a cell to its neighbours on dry land; the fall into the water is a shore, not a hillside.
        static double Slope(float[] h, int columns, int rows, int i, int j, double stepX, double stepZ)
        {
            int c = j * columns + i;
            double Fall(bool inside, int to, double step) =>
                inside && h[to] >= OutsideRoadPlan.DryHeight ? Math.Abs(h[to] - h[c]) / step : 0.0;
            double x = Math.Max(Fall(i > 0, c - 1, stepX), Fall(i < columns - 1, c + 1, stepX));
            double z = Math.Max(Fall(j > 0, c - columns, stepZ), Fall(j < rows - 1, c + columns, stepZ));
            return Math.Sqrt(x * x + z * z);
        }

        /// <summary>
        /// Rolls for a seed (issue #1822): the first of up to <paramref name="tries"/> seeds, from
        /// <paramref name="first"/> on in a fixed order, whose map has no <see cref="Problems"/>; when none passes, the
        /// one with the most dry land. <paramref name="quick"/> passes over the hopeless ones cheaply;
        /// <paramref name="whole"/> looks properly at what is left.
        /// </summary>
        public static uint Roll(uint first, int tries, Func<uint, MapSurvey> quick, Func<uint, MapSurvey> whole)
        {
            uint seed = Playable(first), best = seed;
            double most = -1.0;
            for (int k = 0; k < tries; k++)
            {
                MapSurvey survey = quick(seed);
                if (survey.Problems == MapProblem.None)
                {
                    survey = whole(seed);
                    if (survey.Problems == MapProblem.None) return seed;
                }

                // Of the poor ones, those with room for a town come first.
                double worth = survey.DryShare + ((survey.Problems & MapProblem.NoRoomForATown) == 0 ? 1.0 : 0.0);
                if (worth > most)
                {
                    most = worth;
                    best = seed;
                }

                seed = Playable(unchecked(seed * 1664525u + 1013904223u));
            }

            return best;
        }

        // What the seed field holds: 1 to int.MaxValue.
        static uint Playable(uint seed)
        {
            seed &= int.MaxValue;
            return seed == 0 ? 1u : seed;
        }
    }
}
