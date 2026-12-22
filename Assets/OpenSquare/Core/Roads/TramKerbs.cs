// Kerbs rounded off where a tram turns a street corner (#1325). OpenSquare's own (MIT). Free of Unity.

using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The inside of a tram corner (#1325). A tram's curve is never tighter than
    /// its gauge's street curve, so on a narrow street it would cross the corner
    /// of the pavement. There the kerb is rounded off: an arc touching both
    /// kerbs, no wider than keeps it <c>clearance</c> from the track's centre line
    /// (half a tram, what its middle swings in, and a margin), and the back of
    /// the pavement with it, so the pavement keeps its width. Where the kerb runs
    /// right beside the track, that arc is the track's own, a little smaller.
    /// And a street that bends with its tracks (<see cref="Bend"/>) is drawn with
    /// its strips on arcs too, so a bed of grass or ballast follows the rails.
    ///
    /// Plain maths on the ground plane (x east, y north), metres.
    /// </summary>
    public static class TramKerbs
    {
        /// <summary>How many pieces an arc is drawn in.</summary>
        public const int ArcSteps = 12;

        /// <summary>How far each side of a track's centre line its bed reaches, metres: half a street track's strip.</summary>
        public const float BedHalf = 1.65f;

        /// <summary>The kerb's radius is looked for in steps of this, metres.</summary>
        const float RadiusStep = 0.1f;

        const float Tolerance = 0.02f;

        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        /// <summary>How far <paramref name="p"/> lies over the line through <paramref name="corner"/> along <paramref name="side"/>, on the side of it that <paramref name="other"/> points to.</summary>
        static float Over(Vector2 p, Vector2 corner, Vector2 side, Vector2 other)
        {
            float c = Cross(side, other);
            return Cross(side, p - corner) * (c < 0f ? -1f : 1f);
        }

        /// <summary>Half the angle between two arms, radians.</summary>
        static double Half(Vector2 awayA, Vector2 awayB) => Math.Acos(Math.Max(-1f, Math.Min(1f, Vector2.Dot(awayA, awayB)))) * 0.5;

        /// <summary>
        /// The centre line of a track from one arm's end to another's, as the lane network lays it: one arc
        /// touching both, begun as near the corner as the nearer end, straight before it from the farther.
        /// <paramref name="awayA"/> and <paramref name="awayB"/> are unit vectors away from the junction. False
        /// where the two lines do not meet between the ends. Fills <paramref name="points"/>.
        /// </summary>
        public static bool Track(Vector2 endA, Vector2 awayA, Vector2 endB, Vector2 awayB, List<Vector2> points, out float radius)
        {
            points.Clear();
            radius = 0f;
            if (!JunctionCorners.Meet(endA, awayA, endB, awayB, float.MaxValue, out Vector2 meet)) return false;
            float tangent = Math.Min(Vector2.Distance(endA, meet), Vector2.Distance(endB, meet));
            if (tangent < 0.1f) return false;
            radius = tangent * (float)Math.Tan(Half(awayA, awayB));
            points.Add(endA);
            Arc(meet, awayA, awayB, radius, ArcSteps * 2, points);
            points.Add(endB);
            return true;
        }

        /// <summary>Adds the arc of <paramref name="radius"/> touching both sides of a corner, from the first side's to the second's, in <paramref name="steps"/> pieces; the corner itself, as many times, at radius 0.</summary>
        public static void Arc(Vector2 corner, Vector2 awayA, Vector2 awayB, float radius, int steps, List<Vector2> points)
        {
            double half = Half(awayA, awayB);
            if (radius <= 1e-3f || half < 1e-3 || half > Math.PI * 0.5 - 1e-3)
            {
                for (int i = 0; i <= steps; i++) points.Add(corner);
                return;
            }

            Vector2 bisector = Vector2.Normalize(awayA + awayB), centre = corner + bisector * (float)(radius / Math.Sin(half));
            Vector2 square = new Vector2(-bisector.Y, bisector.X);
            float side = Cross(bisector, awayA) >= 0f ? 1f : -1f;
            double sweep = Math.PI * 0.5 - half; // each side of the bisector
            for (int i = 0; i <= steps; i++)
            {
                double angle = sweep * (1.0 - 2.0 * i / steps);
                points.Add(centre + radius * ((float)-Math.Cos(angle) * bisector + (float)Math.Sin(angle) * side * square));
            }
        }

        /// <summary>
        /// The radius the kerb's corner at <paramref name="corner"/> is rounded off to: the least that keeps every
        /// track in <paramref name="tracks"/> (its centre line as points) <paramref name="clearance"/> from the
        /// pavement, or as far as it lies from the kerbs on its own straights where that is less. 0 where the
        /// corner is clear as it is; at most what the kerbs, <paramref name="runA"/> and <paramref name="runB"/> long, have room for.
        /// </summary>
        public static float Radius(Vector2 corner, Vector2 awayA, float runA, Vector2 awayB, float runB, IReadOnlyList<List<Vector2>> tracks, float clearance)
        {
            double half = Half(awayA, awayB);
            if (tracks.Count == 0 || half < 1e-2 || half > Math.PI * 0.5 - 1e-2) return 0f;
            float most = Math.Min(runA, runB) * (float)Math.Tan(half);
            float radius = 0f;
            foreach (List<Vector2> track in tracks)
            {
                if (track.Count < 2) continue;
                float need = Math.Min(clearance, Math.Min(FromWedge(track[0], corner, awayA, awayB), FromWedge(track[track.Count - 1], corner, awayA, awayB)));
                while (radius < most && !Clear(track, corner, awayA, awayB, half, radius, need - Tolerance)) radius += RadiusStep;
            }

            return Math.Min(radius, most);
        }

        /// <summary>How far a point is outside the pavement between two kerbs meeting in a sharp corner; 0 on it.</summary>
        static float FromWedge(Vector2 p, Vector2 corner, Vector2 awayA, Vector2 awayB)
        {
            Vector2 v = p - corner;
            float alongA = Vector2.Dot(v, awayA), alongB = Vector2.Dot(v, awayB);
            if (alongA <= 0f && alongB <= 0f) return v.Length();
            float a = -Over(p, corner, awayA, awayB), b = -Over(p, corner, awayB, awayA);
            if (a <= 0f && b <= 0f) return 0f;
            if (alongA > 0f && a > 0f) return alongB > 0f && b > 0f ? Math.Min(a, b) : a;
            return alongB > 0f && b > 0f ? b : v.Length();
        }

        static bool Clear(List<Vector2> track, Vector2 corner, Vector2 awayA, Vector2 awayB, double half, float radius, float need)
        {
            Vector2 centre = corner + Vector2.Normalize(awayA + awayB) * (float)(radius / Math.Sin(half));
            foreach (Vector2 p in track)
            {
                // The rounded corner is every point within the radius of the sharp corner behind it.
                if (FromWedge(p, centre, awayA, awayB) - radius < need) return false;
            }

            return true;
        }

        /// <summary>
        /// Rounds off the inside corner of a junction (<see cref="JunctionCorners.Corner"/>: from one arm's end,
        /// the corner, to the other's) for the tracks that turn past it. <paramref name="kerb"/> and
        /// <paramref name="back"/> keep as many points as each other. False, and nothing changed, where the corner is clear.
        /// </summary>
        public static bool Round(List<Vector2> kerb, List<Vector2> back, Vector2 awayA, Vector2 awayB, IReadOnlyList<List<Vector2>> tracks, float clearance)
        {
            if (kerb.Count != 3 || back.Count != 3) return false;
            Vector2 ka = kerb[0], corner = kerb[1], kb = kerb[2], ba = back[0], behind = back[1], bb = back[2];
            float radius = Radius(corner, awayA, Vector2.Distance(ka, corner), awayB, Vector2.Distance(kb, corner), tracks, clearance);
            if (radius < RadiusStep) return false;

            float paveA = Over(ba, corner, awayA, awayB), paveB = Over(bb, corner, awayB, awayA);
            bool meets = Math.Abs(Over(behind, corner, awayA, awayB) - paveA) < 0.05f && Math.Abs(Over(behind, corner, awayB, awayA) - paveB) < 0.05f;
            kerb.Clear();
            back.Clear();
            kerb.Add(ka);
            Arc(corner, awayA, awayB, radius, ArcSteps, kerb);
            kerb.Add(kb);
            back.Add(ba);
            Arc(behind, awayA, awayB, meets ? BackRadius(radius, paveA, paveB) : 0f, ArcSteps, back);
            back.Add(bb);
            return true;
        }

        /// <summary>The radius of the back of a pavement whose kerb is rounded to <paramref name="kerbRadius"/>: the same centre, so it keeps its width; a sharp corner where the pavement is wider than that.</summary>
        public static float BackRadius(float kerbRadius, float paveA, float paveB) => Math.Max(0f, kerbRadius - Math.Max(paveA, paveB));

        /// <summary>
        /// How far from the track's centre line the kerb inside a bend stays, metres: <paramref name="clearance"/>; but
        /// where the track lies in a bed cars cannot use (grass, ballast), as far as on the straight, so the lanes between keep their width.
        /// </summary>
        public static float BendClearance(bool bedDrivable, float trackToKerb, float clearance) => bedDrivable ? clearance : Math.Max(clearance, trackToKerb);

        /// <summary>One end of a street (or tram track) that bends at a node: in the direction of travel, offsets to the right.</summary>
        public struct End
        {
            /// <summary>Where its centre line ends, and the direction of travel there.</summary>
            public Vector2 Point, Along;

            /// <summary>The leftmost and the rightmost track's centre line.</summary>
            public Vector2 Tracks;

            /// <summary>The carriageway's edges.</summary>
            public Vector2 Kerbs;
        }

        /// <summary>
        /// The edges of a bending street's strips on arcs (#1325): in along <paramref name="into"/>, out along
        /// <paramref name="outOf"/>. <paramref name="edgesIn"/> and <paramref name="edgesOut"/> are the strips'
        /// edges, left to right, as offsets to the right of travel. The tracks' bed keeps to the tracks' curve; the
        /// kerb inside is rounded off as far as the trams need (<see cref="Radius"/>); the kerb outside keeps its
        /// corner; lines between change over evenly. With <paramref name="ownBed"/> (tram track of its own) every
        /// edge keeps to the tracks' curve. Fills <paramref name="lines"/> with as many points an edge; false where the bend has no such curve.
        /// </summary>
        public static bool Bend(in End into, in End outOf, IReadOnlyList<float> edgesIn, IReadOnlyList<float> edgesOut, bool ownBed, bool bedDrivable, float clearance, List<List<Vector2>> lines)
        {
            lines.Clear();
            int n = edgesIn.Count;
            if (n < 2 || edgesOut.Count != n) return false;
            Vector2 awayA = -Vector2.Normalize(into.Along), awayB = Vector2.Normalize(outOf.Along);
            Vector2 rightA = StripJoints.RightOf(into.Along), rightB = StripJoints.RightOf(outOf.Along);
            rightA = Vector2.Normalize(rightA);
            rightB = Vector2.Normalize(rightB);
            float side = Cross(into.Along, outOf.Along) < 0f ? 1f : -1f; // a right turn has its inside on the right
            bool right = side > 0f;
            float trackA = right ? into.Tracks.Y : into.Tracks.X, trackB = right ? outOf.Tracks.Y : outOf.Tracks.X;
            var track = new List<Vector2>();
            if (!Track(into.Point + rightA * trackA, awayA, outOf.Point + rightB * trackB, awayB, track, out float radius)) return false;

            // Measured inwards from the inner track's centre line, the mean of both ends.
            float kerbA = right ? into.Kerbs.Y : into.Kerbs.X, kerbB = right ? outOf.Kerbs.Y : outOf.Kerbs.X;
            float Inwards(float a, float b) => ((a - trackA) + (b - trackB)) * 0.5f * side;
            float kerb = Inwards(kerbA, kerbB);
            float outerTrack = Inwards(right ? into.Tracks.X : into.Tracks.Y, right ? outOf.Tracks.X : outOf.Tracks.Y);
            float outerKerb = Inwards(right ? into.Kerbs.X : into.Kerbs.Y, right ? outOf.Kerbs.X : outOf.Kerbs.Y);
            float kerbRadius = 0f;
            if (!ownBed)
            {
                Vector2 ka = into.Point + rightA * kerbA, kb = outOf.Point + rightB * kerbB;
                if (!JunctionCorners.Meet(ka, awayA, kb, awayB, float.MaxValue, out Vector2 corner)) return false;
                kerbRadius = Radius(corner, awayA, Vector2.Distance(ka, corner), awayB, Vector2.Distance(kb, corner), new[] { track }, BendClearance(bedDrivable, kerb, clearance));
            }

            for (int k = 0; k < n; k++)
            {
                float at = Inwards(edgesIn[k], edgesOut[k]), own = radius - at, r;
                if (ownBed || (at <= BedHalf + 0.05f && at >= outerTrack - BedHalf - 0.05f)) r = own;
                else if (at >= kerb - 0.01f) r = kerbRadius - (at - kerb);
                else if (at > 0f) r = Lerp(radius - BedHalf, kerbRadius, (at - BedHalf) / Math.Max(0.01f, kerb - BedHalf));
                else r = Lerp(radius - outerTrack + BedHalf, 0f, (outerTrack - BedHalf - at) / Math.Max(0.01f, outerTrack - BedHalf - outerKerb));

                Vector2 a = into.Point + rightA * edgesIn[k], b = outOf.Point + rightB * edgesOut[k];
                if (!JunctionCorners.Meet(a, awayA, b, awayB, float.MaxValue, out Vector2 m)) return false;
                float room = Math.Min(Vector2.Distance(a, m), Vector2.Distance(b, m)) * (float)Math.Tan(Half(awayA, awayB));
                var line = new List<Vector2>(ArcSteps + 3) { a };
                Arc(m, awayA, awayB, Math.Max(0f, Math.Min(r, room)), ArcSteps, line);
                line.Add(b);
                lines.Add(line);
            }

            return true;
        }

        static float Lerp(float a, float b, float f) => a + (b - a) * Math.Max(0f, Math.Min(1f, f));
    }
}
