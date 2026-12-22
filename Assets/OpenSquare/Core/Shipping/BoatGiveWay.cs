using System;
using System.Numerics;

namespace OpenSquare.Core.Shipping
{
    /// <summary>
    /// The geometry of boats meeting (issue #955), in a simple form of the
    /// collision regulations: which side the other boat is on, where two
    /// courses meet, how close two boats on straight courses come, and the
    /// crossing rule (the boat that has the other on its starboard side, its
    /// right, gives way). Headings are unit vectors on the map's plane
    /// (x east, y north): starboard of north is east.
    /// </summary>
    public static class BoatGiveWay
    {
        /// <summary>The unit vector to the right of a heading.</summary>
        public static Vector2 Starboard(Vector2 heading) => new Vector2(heading.Y, -heading.X);

        /// <summary>Whether something at <paramref name="offset"/> from a boat lies on its starboard (right) side.</summary>
        public static bool OnStarboard(Vector2 heading, Vector2 offset) => Vector2.Dot(offset, Starboard(heading)) > 0f;

        /// <summary>
        /// Metres along the first course (from <paramref name="p"/> along
        /// <paramref name="h"/>) to where it meets the line of the second; NaN
        /// when the courses are (nearly) parallel.
        /// </summary>
        public static float ToTrack(Vector2 p, Vector2 h, Vector2 q, Vector2 g)
        {
            float denom = Cross(h, g);
            if (Math.Abs(denom) < 1e-3f) return float.NaN;
            return Cross(q - p, g) / denom;
        }

        /// <summary>
        /// The closest two boats on straight courses come: in how many seconds
        /// (<paramref name="seconds"/>, negative when it is past) and how far
        /// apart then (<paramref name="miss"/>). False when they keep the same
        /// distance (no relative motion).
        /// </summary>
        public static bool ClosestApproach(Vector2 p, Vector2 velocityP, Vector2 q, Vector2 velocityQ, out float seconds, out float miss)
        {
            Vector2 d = q - p;
            Vector2 v = velocityQ - velocityP;
            float vv = Vector2.Dot(v, v);
            if (vv < 1e-6f)
            {
                seconds = float.PositiveInfinity;
                miss = d.Length();
                return false;
            }

            seconds = -Vector2.Dot(d, v) / vv;
            miss = (d + v * seconds).Length();
            return true;
        }

        /// <summary>
        /// The crossing rule: whether the first boat (at <paramref name="p"/>,
        /// heading <paramref name="h"/>, sailing at <paramref name="speed"/>)
        /// must give way to the second. It must when the second is on its
        /// starboard side, their courses cross ahead of it, and on their
        /// courses they would come within <paramref name="clearance"/> metres
        /// in the next <paramref name="horizon"/> seconds. Then
        /// <paramref name="toTrack"/> is the metres it has before the other's
        /// course line, where it slows to let the other pass.
        /// </summary>
        public static bool MustGiveWay(Vector2 p, Vector2 h, float speed, Vector2 q, Vector2 g, float otherSpeed, float clearance, float horizon, out float toTrack)
        {
            toTrack = float.NaN;
            if (!OnStarboard(h, q - p)) return false;
            if (!ClosestApproach(p, h * speed, q, g * otherSpeed, out float t, out float miss)) return false;
            if (t <= 0f || t > horizon || miss > clearance) return false;
            toTrack = ToTrack(p, h, q, g);
            return toTrack > 0f;
        }

        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    }
}
