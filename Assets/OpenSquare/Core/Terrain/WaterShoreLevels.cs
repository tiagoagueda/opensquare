using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The heights of the water surface a terrain chunk draws over its block of samples (issue #1210). Wet
    /// samples sit at their water level. A dry sample beside water borrows a level so the surface runs a
    /// little under the shore instead of stopping short of it; that borrowed level never stands above the
    /// sample's own ground. Before #1210 it was simply the highest neighbouring level: at a coarse level,
    /// where a sample is 64 m or more from the next, the dry sample between two ponds of a chain took the
    /// upper pond's level, and a flat sheet of water was drawn over the road in the valley below it (the A2
    /// south of Lisbon, junctions 252 to 254 of the #1188 test). Plain numbers only, so it is tested without Unity.
    /// </summary>
    public static class WaterShoreLevels
    {
        /// <summary>How far under its ground a dry sample's borrowed surface stays, metres: enough not to flicker with it.</summary>
        public const float UnderGround = 0.1f;

        /// <summary>
        /// The level a dry sample borrows: the highest neighbouring water level at least
        /// <see cref="UnderGround"/> under the sample's ground; if every neighbour stands higher than that,
        /// just under the ground. NaN when no neighbour is wet. A NaN ground puts no cap on it.
        /// </summary>
        public static float DryLevel(float ground, float highest, float highestUnderGround)
        {
            if (float.IsNaN(highest)) return float.NaN;
            if (float.IsNaN(ground)) return highest;
            if (!float.IsNaN(highestUnderGround)) return highestUnderGround;
            return ground - UnderGround;
        }

        /// <summary>
        /// Fills the surface heights of a block of cellsX by cellsZ cells ((cellsX + 1) by (cellsZ + 1)
        /// samples, row by row from the lowest z) and which of them are wet. <paramref name="wet"/> is the
        /// water level of each sample with a one-sample border, (cellsX + 3) by (cellsZ + 3), NaN where dry;
        /// <paramref name="ground"/> is the drawn ground in the same layout (null: no cap). A sample that is
        /// dry with no wet neighbour is NaN.
        /// </summary>
        public static void Fill(float[] wet, float[] ground, int cellsX, int cellsZ, float[] heights, bool[] isWet)
        {
            int w = cellsX + 3, row = cellsX + 1;
            for (int j = 0; j <= cellsZ; j++)
            {
                for (int i = 0; i <= cellsX; i++)
                {
                    int at = (j + 1) * w + i + 1;
                    float v = wet[at];
                    isWet[j * row + i] = !float.IsNaN(v);
                    if (float.IsNaN(v))
                    {
                        float g = ground != null ? ground[at] : float.NaN;
                        float cap = g - UnderGround;
                        float highest = float.NaN, under = float.NaN;
                        for (int dz = 0; dz <= 2; dz++)
                        {
                            for (int dx = 0; dx <= 2; dx++)
                            {
                                float n = wet[(j + dz) * w + i + dx];
                                if (float.IsNaN(n)) continue;
                                if (float.IsNaN(highest) || n > highest) highest = n;
                                if (n <= cap && (float.IsNaN(under) || n > under)) under = n;
                            }
                        }

                        v = DryLevel(g, highest, under);
                    }

                    heights[j * row + i] = v;
                }
            }
        }

        /// <summary>
        /// How far the drawn surface stands over a sample's ground, metres, for the ground's look (issue #1820): under 0 on
        /// a dry sample, so between it and a wet one it passes 0 exactly where the ground comes out of the water, however
        /// far apart the samples are. <paramref name="surface"/> is a height of <see cref="Fill"/>.
        /// </summary>
        public static float OverGround(float surface, float ground) => float.IsNaN(surface) ? -UnderGround : surface - ground;

        /// <summary>
        /// Whether a sample of the surface moves with the tide. The sea is stored at mean sea level and drawn at
        /// the tide's level; a dry sample beside it whose ground is under high water (low land behind a dyke or
        /// a ridge, which the sea does not reach) keeps the stored level, or the tide would lift the sea over it.
        /// </summary>
        public static bool RisesWithTide(bool tidalLevel, bool wet, float ground, float highWater) =>
            tidalLevel && (wet || float.IsNaN(ground) || ground >= highWater);

        /// <summary>
        /// Whether a stream drawn as a ribbon rises with the tide: near its mouth, where its surface lies between the
        /// sea and high water. Water below the sea is inland, behind a dyke or in a basin (issue #1820), and the tide
        /// would lift it over the land.
        /// </summary>
        public static bool StreamRisesWithTide(float surface, float seaLevel, float highWater) =>
            surface > seaLevel - 0.06f && surface < highWater;

        /// <summary>
        /// The drawn surface at (u, v) cells from the first sample of the block, as the chunk's triangles give
        /// it (each cell split from its (1, 0) corner to its (0, 1) corner); NaN where no water is drawn (a cell
        /// with a corner that has no level, or with no wet corner).
        /// </summary>
        public static float SurfaceAt(float[] heights, bool[] isWet, int cellsX, int cellsZ, float u, float v)
        {
            if (u < 0f || v < 0f || u > cellsX || v > cellsZ) return float.NaN;
            int i = Math.Min((int)u, cellsX - 1), j = Math.Min((int)v, cellsZ - 1);
            float fu = u - i, fv = v - j;
            int row = cellsX + 1;
            int a = j * row + i, b = a + 1, c = a + row, d = c + 1;
            if (float.IsNaN(heights[a]) || float.IsNaN(heights[b]) || float.IsNaN(heights[c]) || float.IsNaN(heights[d])) return float.NaN;
            if (!(isWet[a] || isWet[b] || isWet[c] || isWet[d])) return float.NaN;
            return fu + fv <= 1f
                ? heights[a] + fu * (heights[b] - heights[a]) + fv * (heights[c] - heights[a])
                : heights[d] + (1f - fu) * (heights[c] - heights[d]) + (1f - fv) * (heights[b] - heights[d]);
        }
    }
}
