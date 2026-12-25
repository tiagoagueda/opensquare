using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// How a foot or cycle path drawn in tunnel mode dips under the roads and railways it would
    /// otherwise meet on the level (#1679). The path keeps its even grade, and before each of them
    /// ramps down to a level stretch under it and up again; the bends become nodes of the path, like
    /// those of a road that dives under water (<see cref="TunnelDive"/>). Two crossings too close
    /// for a ramp up between them are passed in one dip. Pure: metres along the path.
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

            // The level stretches, the ones the drawn line already clears left out.
            var flats = new List<(float a, float b, float level)>();
            foreach (Under u in crossings)
            {
                float half = Math.Max(u.Reach, minPiece * 0.5f);
                if (Math.Max(Line(u.S - u.Reach), Line(u.S + u.Reach)) > u.Level + 1e-3f) flats.Add((u.S - half, u.S + half, u.Level));
            }

            if (flats.Count == 0 || grade - Math.Abs(slope) <= 1e-4f)
            {
                return false;
            }

            flats.Sort((x, y) => x.a.CompareTo(y.a));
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
