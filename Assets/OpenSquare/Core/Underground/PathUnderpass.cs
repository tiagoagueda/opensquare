using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// How a path, road or railway drawn in tunnel mode dips under the roads and railways it would
    /// otherwise meet on the level (#1679, #1763). It keeps its even grade, and before each of them
    /// ramps down to a level stretch under it and up again; the bends become nodes of its own, like
    /// those of a road that dives under water (<see cref="TunnelDive"/>). Two crossings too close
    /// for a ramp up between them are passed in one dip. Pure: metres along the way.
    /// </summary>
    public static class PathUnderpass
    {
        /// <summary>A road or railway to pass under.</summary>
        public struct Under
        {
            /// <summary>Where the middle of it is met, and how far it reaches along the path to each side.</summary>
            public float S;
            public float Reach;

            /// <summary>The path's surface must lie at least this low there.</summary>
            public float Level;
        }

        /// <summary>What became of a dip (<see cref="Fit"/>).</summary>
        public struct Result
        {
            /// <summary>Something is met that the drawn line does not already pass under.</summary>
            public bool Needed;

            /// <summary>There is room for the ramps: the bends were added.</summary>
            public bool Fits;

            /// <summary>The slope of the ramps, a fraction (when it fits).</summary>
            public float Grade;

            /// <summary>
            /// When it does not fit: metres the steepest ramps to be had need before the middle of the first crossing and
            /// after the middle of the last one.
            /// </summary>
            public float Before, After;
        }

        /// <summary>
        /// Dips with the first of <see cref="TunnelGrades.Slopes"/> that fits and keeps to <paramref name="limits"/>:
        /// left to the game, as gentle as the drawn length allows.
        /// </summary>
        public static Result Fit(IReadOnlyList<Under> crossings, float length, float start, float end, in GradeLimits limits, RampSlope slope,
            float minPiece, List<(float s, float height)> into)
        {
            var result = new Result { Needed = crossings != null && Flats(crossings, length, start, end, minPiece).Count > 0 };
            if (!result.Needed) return result;

            result.Before = result.After = float.PositiveInfinity;
            var bends = new List<(float s, float height)>();
            foreach (float grade in TunnelGrades.Slopes(limits, slope))
            {
                bends.Clear();
                if (Bends(crossings, length, start, end, grade, minPiece, bends) && TunnelGrades.Allows(limits, bends, length, start, end))
                {
                    into.AddRange(bends);
                    result.Fits = true;
                    result.Grade = grade;
                    result.Before = result.After = 0f;
                    return result;
                }

                if (Room(crossings, length, start, end, grade, limits, minPiece, out float before, out float after) && before + after < result.Before + result.After)
                {
                    (result.Before, result.After) = (before, after);
                }
            }

            return result;
        }

        /// <summary>The level stretches under what is met, in order; those the drawn line already clears left out.</summary>
        static List<(float a, float b, float level)> Flats(IReadOnlyList<Under> crossings, float length, float start, float end, float minPiece)
        {
            float slope = (end - start) / Math.Max(length, 1e-3f);
            float Line(float s) => start + slope * s;
            var flats = new List<(float a, float b, float level)>();
            foreach (Under u in crossings)
            {
                float half = Math.Max(u.Reach, minPiece * 0.5f);
                if (Math.Max(Line(u.S - u.Reach), Line(u.S + u.Reach)) > u.Level + 1e-3f) flats.Add((u.S - half, u.S + half, u.Level));
            }

            flats.Sort((x, y) => x.a.CompareTo(y.a));
            return flats;
        }

        /// <summary>
        /// What ramps of <paramref name="grade"/> need before the middle of the first crossing and after that of the last,
        /// from the ground there; false when a ramp would be longer than so steep a one may be.
        /// </summary>
        static bool Room(IReadOnlyList<Under> crossings, float length, float start, float end, float grade, in GradeLimits limits, float minPiece,
            out float before, out float after)
        {
            before = after = 0f;
            List<(float a, float b, float level)> flats = Flats(crossings, length, start, end, minPiece);
            if (grade <= 0f || flats.Count == 0) return false;
            (float a, float b, float level) first = flats[0], last = flats[0];
            foreach ((float a, float b, float level) f in flats) if (f.b > last.b) last = f;
            float down = Math.Max(0f, start - first.level) / grade, up = Math.Max(0f, end - last.level) / grade;
            if (grade > limits.Normal && Math.Max(down, up) > limits.ShortLength) return false;
            before = (first.b - first.a) * 0.5f + Math.Max(minPiece, down);
            after = (last.b - last.a) * 0.5f + Math.Max(minPiece, up);
            return true;
        }

        /// <summary>
        /// The bends (distance along, height), in order, of the path from <paramref name="start"/> to
        /// <paramref name="end"/> high. False, adding none, when there is nothing to pass under or a
        /// ramp of <paramref name="grade"/> does not fit before an end.
        /// </summary>
        /// <param name="minPiece">Shortest piece between two bends; a ramp that starts closer to the path's end starts at the end.</param>
        public static bool Bends(IReadOnlyList<Under> crossings, float length, float start, float end, float grade, float minPiece,
            List<(float s, float height)> into)
        {
            if (crossings == null || crossings.Count == 0 || grade <= 0f || length < 3f * minPiece)
            {
                return false;
            }

            float slope = (end - start) / length;
            float Line(float s) => start + slope * s;

            List<(float a, float b, float level)> flats = Flats(crossings, length, start, end, minPiece);
            if (flats.Count == 0 || grade - Math.Abs(slope) <= 1e-4f)
            {
                return false;
            }

            float Down(int i) => flats[i].a - Math.Max(0f, Line(flats[i].a) - flats[i].level) / (grade + slope);
            float Up(int i) => flats[i].b + Math.Max(0f, Line(flats[i].b) - flats[i].level) / (grade - slope);

            // Neighbours without room to come up between them share the lower level.
            for (int i = 1; i < flats.Count;)
            {
                if (Down(i) - Up(i - 1) >= minPiece)
                {
                    i++;
                    continue;
                }

                (float a, float b, float level) p = flats[i - 1], q = flats[i];
                flats[i - 1] = (p.a, Math.Max(p.b, q.b), Math.Min(p.level, q.level));
                flats.RemoveAt(i);
                if (i > 1) i--;
            }

            var bends = new List<(float s, float height)>();
            for (int i = 0; i < flats.Count; i++)
            {
                (float a, float b, float level) = flats[i];
                float down = Down(i), up = Up(i);
                if (down < -1e-3f || up > length + 1e-3f || a < minPiece || length - b < minPiece)
                {
                    return false;
                }

                if (down >= minPiece && a - down >= minPiece) bends.Add((down, Line(down)));
                bends.Add((a, level));
                bends.Add((b, level));
                if (length - up >= minPiece && up - b >= minPiece) bends.Add((up, Line(up)));
            }

            into.AddRange(bends);
            return true;
        }
    }
}
