using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Distance along a <see cref="Bezier3"/> and its curve parameter t, both ways (#1387): a table of the
    /// polyline length at evenly spaced t, about one sample a metre (at least 16, at most <see cref="MaxSteps"/>),
    /// so a point "40 m along the track" and the t of a curve meet within centimetres. Measured in 3D, as
    /// <c>RoadSegment.Length</c> is, from the curve's start (t = 0), trims included. Platforms keep their
    /// ends as metres along their segment and turn them into t through this; every lane that places
    /// something along track uses the same table so they agree.
    /// </summary>
    public sealed class ArcLength
    {
        /// <summary>The most samples a table takes (2 km of track at a metre each).</summary>
        public const int MaxSteps = 2048;

        readonly float[] m_Table;

        /// <summary>Length of the whole curve, metres.</summary>
        public readonly float Length;

        /// <summary>Samples in the table (steps of t).</summary>
        public int Steps => m_Table.Length - 1;

        /// <summary>A table for <paramref name="curve"/>, one sample every <paramref name="spacing"/> metres of its control polygon.</summary>
        public ArcLength(in Bezier3 curve, float spacing = 1f)
        {
            float rough = math.distance(curve.A, curve.B) + math.distance(curve.B, curve.C) + math.distance(curve.C, curve.D);
            int steps = math.clamp((int)math.ceil(rough / math.max(0.05f, spacing)), 16, MaxSteps);
            m_Table = new float[steps + 1];
            float3 previous = curve.A;
            for (int i = 1; i <= steps; i++)
            {
                float3 p = curve.Position(i / (float)steps);
                m_Table[i] = m_Table[i - 1] + math.distance(previous, p);
                previous = p;
            }

            Length = m_Table[steps];
        }

        public static ArcLength Of(in Bezier3 curve) => new ArcLength(curve);

        /// <summary>Metres from the start to the point at <paramref name="t"/> (clamped to 0..1).</summary>
        public float DistanceAt(float t)
        {
            int steps = Steps;
            if (!(t > 0f)) return 0f;
            if (t >= 1f) return Length;
            float at = t * steps;
            int lo = math.min(steps - 1, (int)math.floor(at));
            return math.lerp(m_Table[lo], m_Table[lo + 1], at - lo);
        }

        /// <summary>The t of the point <paramref name="distance"/> metres from the start (clamped to the curve).</summary>
        public float TAt(float distance)
        {
            int steps = Steps;
            if (!(distance > 0f)) return 0f;
            if (distance >= Length) return 1f;
            int lo = 0, hi = steps;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (m_Table[mid] <= distance) lo = mid;
                else hi = mid;
            }

            float span = m_Table[hi] - m_Table[lo];
            float f = span > 0f ? (distance - m_Table[lo]) / span : 0f;
            return (lo + f) / steps;
        }

        /// <summary>The t <paramref name="distance"/> metres along <paramref name="curve"/> (builds a table: keep one when asking often).</summary>
        public static float TAt(in Bezier3 curve, float distance) => new ArcLength(curve).TAt(distance);

        /// <summary>Metres along <paramref name="curve"/> to <paramref name="t"/>.</summary>
        public static float DistanceAt(in Bezier3 curve, float t) => new ArcLength(curve).DistanceAt(t);
    }
}
