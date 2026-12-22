using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The terrain renderer's levels finer than the map's cells (issue #128).
    /// The renderer's chunk quadtree numbers pyramid levels from 0 (the map's
    /// cells) up; the detail levels continue below 0: level -1 has half the
    /// cell spacing, -2 a quarter, down to 0.5 m (on an 8 m map: 4, 2, 1 and
    /// 0.5 m; issue #1083). A chunk only splits into them where
    /// <see cref="TerrainDetail"/> has blocks finer than the chunk's own
    /// spacing (issue #1084: blocks, not whole tiles), so the rest of the map costs
    /// nothing. Their vertices are layers 0 + 1 bilinear (as
    /// <c>TerrainMap.CoarseHeightAt</c>) plus the detail residuals; chunks at
    /// level 0 and above add the residuals at their own vertices too, so where
    /// a fine chunk meets a coarse one their shared vertices agree and only
    /// the T-junctions in between are left to the skirts.
    /// Pure C#: tested in .NET (<c>TerrainDetailLevelsTests</c>).
    /// </summary>
    public static class TerrainDetailLevels
    {
        /// <summary>Levels below 0 down to 0.5 m: 4 on an 8 m map, 3 on a 4 m map, 5 on a 16 m map.</summary>
        public static int FineLevelCount(float cellSize)
        {
            int count = 0;
            for (float s = cellSize * 0.5f; s >= TerrainDetail.Metres(TerrainDetail.FinestSpacing) - 1e-4f; s *= 0.5f)
            {
                count++;
            }

            return count;
        }

        /// <summary>Metres between samples at a level: cellSize * 2^level, negative levels finer.</summary>
        public static float Spacing(float cellSize, int level) =>
            level >= 0 ? cellSize * (1 << level) : cellSize / (1 << -level);

        /// <summary>
        /// Samples along an axis at a level below 0, given the map's level-0
        /// samples on it: every cell splits into 2^-level, edges included.
        /// </summary>
        public static int FineSamples(int levelZeroSamples, int level) =>
            ((levelZeroSamples - 1) << -level) + 1;

        /// <summary>
        /// Whether a chunk of <paramref name="spacing"/> metres over a world
        /// rectangle should split into finer chunks: the detail layer holds a
        /// block in it finer than that spacing.
        /// </summary>
        public static bool HasFinerDetail(TerrainDetail detail, float spacing, float minX, float minZ, float maxX, float maxZ)
        {
            if (detail == null || detail.TileCount == 0)
            {
                return false;
            }

            int finest = detail.FinestSpacingIn(minX, minZ, maxX, maxZ);
            return finest > 0 && TerrainDetail.Metres(finest) < spacing - 1e-4f;
        }

        /// <summary>
        /// Adds the detail residual to a grid of heights: element (i, j) of
        /// <paramref name="heights"/> (row-major, <paramref name="width"/> a
        /// row) is the point (x0 + i * spacing, z0 + j * spacing), clamped to
        /// the map. Returns the largest |residual| added (0 when none), which
        /// the renderer adds to its skirts and bounds. Finds each block once
        /// per run of points in it.
        /// </summary>
        public static float AddResiduals(TerrainDetail detail, float x0, float z0, float spacing, int width, int height, float[] heights)
        {
            if (detail == null || detail.TileCount == 0)
            {
                return 0f;
            }

            float maxX = x0 + (width - 1) * spacing, maxZ = z0 + (height - 1) * spacing;
            if (detail.FinestSpacingIn(Math.Min(x0, maxX), Math.Min(z0, maxZ), Math.Max(x0, maxX), Math.Max(z0, maxZ)) == 0)
            {
                return 0f;
            }

            float largest = 0f;
            DetailBlock block = null;
            int lastX = int.MinValue, lastZ = int.MinValue;
            bool noTile = false;
            float bx0 = 0f, bz0 = 0f, bx1 = -1f, bz1 = -1f; // the block's extent in metres from the map's corner
            for (int j = 0; j < height; j++)
            {
                float oz = Clamp(z0 + j * spacing - detail.MinZ, 0f, detail.Length);
                int tz = Math.Min((int)Math.Floor(oz / TerrainDetail.TileSize), detail.TilesZ - 1);
                for (int i = 0; i < width; i++)
                {
                    float ox = Clamp(x0 + i * spacing - detail.MinX, 0f, detail.Width);
                    int tx = Math.Min((int)Math.Floor(ox / TerrainDetail.TileSize), detail.TilesX - 1);
                    bool sameTile = tx == lastX && tz == lastZ;
                    if (sameTile && noTile) continue;
                    if (!sameTile || block == null || ox < bx0 || ox >= bx1 || oz < bz0 || oz >= bz1)
                    {
                        DetailTile tile = detail.GetTile(tx, tz);
                        lastX = tx;
                        lastZ = tz;
                        noTile = tile == null;
                        block = tile?.BlockAt(ox * 2f, oz * 2f);
                        if (block != null)
                        {
                            bx0 = block.MinU;
                            bz0 = block.MinV;
                            bx1 = bx0 + block.SizeMetres;
                            bz1 = bz0 + block.SizeMetres;
                        }
                    }

                    if (block == null)
                    {
                        continue;
                    }

                    float r = block.Sample(ox - bx0, oz - bz0);
                    heights[j * width + i] += r;
                    if (Math.Abs(r) > largest) largest = Math.Abs(r);
                }
            }

            return largest;
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
