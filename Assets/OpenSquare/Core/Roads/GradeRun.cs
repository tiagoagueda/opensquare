// Keeping a road's or a track's heights within its steepest grade (#1293). OpenSquare's own (MIT). Free of Unity.

using System;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Holds the heights along a line within its steepest grade. A grade is the
    /// rise over the distance on the map, not along the slope: 12 % along the
    /// slope is 12.09 % on the map, which a 12 % limit then refused (#1293).
    /// </summary>
    public static class GradeRun
    {
        /// <summary>
        /// Evens out the heights between the two ends, which stay, until no step climbs more than
        /// <paramref name="maxGrade"/>. Ends that themselves lie a hair further apart than the limit
        /// allows (within <see cref="ImportGores.GradeSlack"/>: heights are rounded) share that out over
        /// the whole line instead of leaving it all in one step.
        /// </summary>
        /// <param name="height">The heights, changed in place.</param>
        /// <param name="run">The distance on the map from each point to the next: one fewer than the heights.</param>
        public static void Limit(float[] height, float[] run, float maxGrade)
        {
            int n = height.Length;
            if (n < 3) return;
            float total = 0f;
            for (int k = 0; k + 1 < n; k++) total += run[k];
            if (total <= 0f) return;
            float mean = Math.Abs(height[n - 1] - height[0]) / total;
            float grade = mean > maxGrade && mean <= maxGrade + ImportGores.GradeSlack ? mean : maxGrade;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int k = 1; k < n - 1; k++) height[k] = Near(height[k], height[k - 1], grade * run[k - 1]);
                for (int k = n - 2; k > 0; k--) height[k] = Near(height[k], height[k + 1], grade * run[k]);
            }
        }

        static float Near(float height, float neighbour, float rise) => Math.Max(neighbour - rise, Math.Min(neighbour + rise, height));
    }
}
