using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// A road carried through a node strip by strip, instead of a junction
    /// plate (#1130, #1141): where two arms of one road meet (a bend) or a road
    /// crosses track on the level, its pavements, median, cycle lanes and lane
    /// lines run on through the node. Plain maths on the ground plane (x east,
    /// y north), so it is tested without Unity.
    ///
    /// The two arms are seen in the direction of travel: in along the first
    /// (its end, and its direction <em>into</em> the node), out along the second.
    /// A strip's edges are offsets to the right of travel. Every edge's two
    /// lines meet on one line through the corner of the centre lines, the
    /// mitre: <see cref="Mitre"/>.
    /// </summary>
    public static class StripJoints
    {
        /// <summary>The sharpest bend carried through: a turn of about 105 degrees. Sharper bends keep the junction plate.</summary>
        public const float MinStraightness = 0.4f;

        /// <summary>How far a strip's corner may lie ahead of an arm's end (the arms' trims come from curves, the mitre from straight lines), metres.</summary>
        public const float AheadTolerance = 0.5f;

        /// <summary>Right of a direction of travel, on the ground plane.</summary>
        public static Vector2 RightOf(Vector2 direction) => new Vector2(direction.Y, -direction.X);

        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        /// <summary>
        /// The mitre of a bend: <paramref name="corner"/> where the two centre
        /// lines meet (the middle of the ends where they run straight on), and
        /// <paramref name="across"/>, such that the edge at offset o of both arms
        /// meets at corner + across × o. <paramref name="endIn"/> is the first
        /// arm's end, <paramref name="into"/> its direction into the node;
        /// <paramref name="endOut"/> and <paramref name="outOf"/> the second's.
        /// False for a bend sharper than <see cref="MinStraightness"/> allows.
        /// </summary>
        public static bool Mitre(Vector2 endIn, Vector2 into, Vector2 endOut, Vector2 outOf, out Vector2 corner, out Vector2 across)
        {
            corner = (endIn + endOut) * 0.5f;
            across = default;
            into = Vector2.Normalize(into);
            outOf = Vector2.Normalize(outOf);
            Vector2 rightIn = RightOf(into), rightOut = RightOf(outOf);
            float straightness = 1f + Vector2.Dot(rightIn, rightOut);
            if (!(straightness >= MinStraightness))
            {
                return false;
            }

            across = (rightIn + rightOut) / straightness;
            float denominator = Cross(into, outOf);
            if (Math.Abs(denominator) > 1e-4f)
            {
                // endIn + into × s = endOut − outOf × t
                Vector2 q = endOut - endIn;
                float s = Cross(q, outOf) / denominator;
                corner = endIn + into * s;
            }

            return true;
        }

        /// <summary>
        /// Whether the edge at offset <paramref name="offsetIn"/> of the first arm and
        /// <paramref name="offsetOut"/> of the second meet at their mitre point
        /// (at their mean offset) without it lying ahead of either end: the
        /// strip's two pieces do not fold back on themselves.
        /// </summary>
        public static bool Unfolded(Vector2 endIn, Vector2 into, Vector2 endOut, Vector2 outOf, Vector2 corner, Vector2 across, float offsetIn, float offsetOut)
        {
            into = Vector2.Normalize(into);
            outOf = Vector2.Normalize(outOf);
            Vector2 a = endIn + RightOf(into) * offsetIn;
            Vector2 b = endOut + RightOf(outOf) * offsetOut;
            Vector2 m = corner + across * ((offsetIn + offsetOut) * 0.5f);
            return Vector2.Dot(m - a, into) >= -AheadTolerance && Vector2.Dot(b - m, outOf) >= -AheadTolerance;
        }

        /// <summary>
        /// Whether the strips of two arms, both listed left to right in the
        /// direction of travel, line up one to one: as many, of the same kind
        /// each, raised or not alike. Their widths may differ (a median that
        /// changes width tapers through the node).
        /// </summary>
        public static bool LineUp<T>(IReadOnlyList<T> stripsIn, IReadOnlyList<T> stripsOut, IReadOnlyList<bool> raisedIn, IReadOnlyList<bool> raisedOut)
            where T : IEquatable<T>
        {
            if (stripsIn.Count == 0 || stripsIn.Count != stripsOut.Count || raisedIn.Count != stripsIn.Count || raisedOut.Count != stripsOut.Count)
            {
                return false;
            }

            for (int k = 0; k < stripsIn.Count; k++)
            {
                if (!stripsIn[k].Equals(stripsOut[k]) || raisedIn[k] != raisedOut[k])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Where the segment from <paramref name="a"/> to <paramref name="b"/> runs
        /// through a band (a track crossing the road): the band's middle line
        /// passes through <paramref name="bandPoint"/> along
        /// <paramref name="bandAlong"/>, <paramref name="halfWidth"/> to each
        /// side. <paramref name="enter"/> and <paramref name="leave"/> are fractions
        /// of the segment, clamped to it (equal where it misses the band). False
        /// when the segment runs along the band, never crossing it.
        /// </summary>
        public static bool Band(Vector2 a, Vector2 b, Vector2 bandPoint, Vector2 bandAlong, float halfWidth, out float enter, out float leave)
        {
            enter = leave = 0f;
            Vector2 across = RightOf(Vector2.Normalize(bandAlong));
            float da = Vector2.Dot(a - bandPoint, across), db = Vector2.Dot(b - bandPoint, across);
            float span = db - da;
            if (Math.Abs(span) < 1e-5f)
            {
                return false;
            }

            float t0 = (-halfWidth - da) / span, t1 = (halfWidth - da) / span;
            if (t0 > t1)
            {
                (t0, t1) = (t1, t0);
            }

            enter = Clamp01(t0);
            leave = Clamp01(t1);
            return true;
        }

        static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

        /// <summary>
        /// The dashes of a lane line along a joint <paramref name="length"/> long, as
        /// fractions of it: a whole number of dashes of <paramref name="dash"/> with
        /// <paramref name="gap"/> between, stretched or squeezed a little to fit and
        /// half a gap at each end, as along a segment, so the line runs on through
        /// the node with an even gap. None on a joint shorter than half a period.
        /// </summary>
        public static List<(float From, float To)> Dashes(float length, float dash, float gap)
        {
            var dashes = new List<(float, float)>();
            float period = dash + gap;
            if (!(length >= period * 0.5f))
            {
                return dashes;
            }

            int count = Math.Max(1, (int)Math.Round(length / period));
            float fit = length / (count * period);
            for (int n = 0; n < count; n++)
            {
                float d = (n * period + gap * 0.5f) * fit;
                dashes.Add((d / length, (d + dash * fit) / length));
            }

            return dashes;
        }
    }
}
