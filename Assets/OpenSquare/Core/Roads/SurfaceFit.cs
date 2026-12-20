using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The heights of a road's curve where the road lies on the ground (#1329). A cubic does not
    /// pass through its inner control points, so giving them the ground's heights leaves the curve
    /// metres under a hill's top; here they are chosen so the curve itself runs as near the ground
    /// as one can.
    /// </summary>
    public static class SurfaceFit
    {
        /// <summary>
        /// <paramref name="curve"/> with the heights of its inner control points that bring it nearest to
        /// <paramref name="profile"/>, points at even steps of its parameter (least squares). Its ends, and
        /// its way on the map, stay. It is never made steeper than the profile's steepest step: what reads
        /// a gradient off the curve must not find a hill the road does not have.
        /// </summary>
        public static Bezier3 Heights(Bezier3 curve, float3[] profile)
        {
            float start = curve.A.y, rise = curve.D.y - curve.A.y;

            // How far each control point leaves the even slope between the ends. The small weight on both settles a road too short to say.
            float aa = 1e-4f, ab = 0f, bb = 1e-4f, ay = 0f, by = 0f;
            int last = profile == null ? 0 : profile.Length - 1;
            for (int k = 1; k < last; k++)
            {
                float t = k / (float)last, u = 1f - t;
                float a = 3f * u * u * t, b = 3f * u * t * t, off = profile[k].y - (start + rise * t);
                aa += a * a;
                ab += a * b;
                bb += b * b;
                ay += a * off;
                by += b * off;
            }

            float det = aa * bb - ab * ab;
            float first = (ay * bb - by * ab) / det, second = (by * aa - ay * ab) / det;

            float steepest = 0f;
            for (int k = 0; k < last; k++)
            {
                float run = math.distance(profile[k].xz, profile[k + 1].xz);
                if (run > 0.01f) steepest = math.max(steepest, math.abs(profile[k + 1].y - profile[k].y) / run);
            }

            float keep = 1f;
            const int Samples = 32;
            for (int i = 0; i <= Samples; i++)
            {
                float t = i / (float)Samples, u = 1f - t;
                float most = steepest * math.length(curve.Derivative(t).xz);
                float bend = 3f * u * u * first + 6f * u * t * (second - first) - 3f * t * t * second;
                float room = most - (bend > 0f ? rise : -rise);
                // Where the even slope alone is as steep as that there is nothing to keep to.
                if (math.abs(bend) > 1e-4f && room > 0f) keep = math.min(keep, room / math.abs(bend));
            }

            curve.B.y = start + rise / 3f + first * keep;
            curve.C.y = start + rise * 2f / 3f + second * keep;
            return curve;
        }
    }
}
