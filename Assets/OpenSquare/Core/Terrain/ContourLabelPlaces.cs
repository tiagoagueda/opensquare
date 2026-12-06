using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// Where the heights of the contour lines are written on the map (issue #413). From a point on the ground,
    /// it walks up or down the slope to the nearest major line and returns the point on it and its height, so a
    /// label sits on its line. The HUD seeds a few points over the screen and keeps the labels apart.
    /// Unity-free, tested in .NET (<c>LensLayersTests</c>).
    /// </summary>
    public static class ContourLabelPlaces
    {
        /// <summary>Steps taken along the slope within the reach.</summary>
        const int Steps = 16;

        /// <summary>Halvings that bring the point onto the line.</summary>
        const int Refinements = 12;

        /// <summary>The major interval for a minor one: a major line every <see cref="ContourIntervals.MajorEvery"/>.</summary>
        public static float Major(float minor) => minor * ContourIntervals.MajorEvery;

        /// <summary>
        /// Finds the major contour line nearest in height to the ground at (<paramref name="x"/>,
        /// <paramref name="z"/>), walking along the slope at most <paramref name="reach"/> metres.
        /// <paramref name="height"/> gives the ground's height above the sea at a point. False on flat ground,
        /// where there is no line within reach, or when the interval is not a number above zero.
        /// </summary>
        public static bool TryFind(Func<float, float, float> height, float x, float z, float major, float reach,
            out float atX, out float atZ, out float value)
        {
            atX = x;
            atZ = z;
            value = 0f;
            if (height == null || !(major > 0f) || !(reach > 0f)) return false;

            float h0 = height(x, z);
            if (float.IsNaN(h0)) return false;
            float target = (float)Math.Round(h0 / major) * major;
            value = target;
            float off = h0 - target;
            if (off == 0f) return true;

            // The slope's direction, from the heights a little to either side.
            float step = reach / Steps;
            float d = Math.Max(step * 0.5f, 0.01f);
            float gx = (height(x + d, z) - height(x - d, z)) / (2f * d);
            float gz = (height(x, z + d) - height(x, z - d)) / (2f * d);
            float g = (float)Math.Sqrt(gx * gx + gz * gz);
            if (float.IsNaN(g) || g < 1e-5f) return false;

            // Uphill when the line is above, downhill when below.
            float sign = off < 0f ? 1f : -1f;
            float dx = sign * gx / g, dz = sign * gz / g;
            float before = 0f, beforeOff = off;
            for (int k = 1; k <= Steps; k++)
            {
                float t = k * step;
                float now = height(x + dx * t, z + dz * t) - target;
                if (float.IsNaN(now)) return false;
                if (now == 0f || (now > 0f) != (beforeOff > 0f))
                {
                    float lo = before, hi = t;
                    for (int r = 0; r < Refinements; r++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        float m = height(x + dx * mid, z + dz * mid) - target;
                        if ((m > 0f) == (beforeOff > 0f)) lo = mid; else hi = mid;
                    }

                    float at = (lo + hi) * 0.5f;
                    atX = x + dx * at;
                    atZ = z + dz * at;
                    return true;
                }

                before = t;
                beforeOff = now;
            }

            return false;
        }

        /// <summary>Whether a point is at least <paramref name="apart"/> from every point already labelled.</summary>
        public static bool FarFromAll(IReadOnlyList<(float x, float z)> placed, float x, float z, float apart)
        {
            float apartSquared = apart * apart;
            for (int i = 0; i < placed.Count; i++)
            {
                float dx = placed[i].x - x, dz = placed[i].z - z;
                if (dx * dx + dz * dz < apartSquared) return false;
            }

            return true;
        }
    }
}
