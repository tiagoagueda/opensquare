using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// Keeps a coarse level of the terrain from covering a road graded into the ground (issue #1202).
    ///
    /// Roads are laid on the ground as it is (<c>TerrainMap.HeightAt</c>, the detail layer included):
    /// a road graded into a slope lies on a bed cut a metre or two into it, its banks rising beside it.
    /// The terrain renderer draws the ground in levels by distance, and a chunk coarser than the detail
    /// under it has vertices only every 4, 8, 16 or more metres: its triangles run from the top of one
    /// bank to the other, above the bed, and hide the road in pieces with smooth edges, or all of it.
    /// The same happens wherever a coarse chunk stands in for a fine one not built yet.
    ///
    /// Here each vertex of such a chunk is lowered to the lowest ground within one spacing of it, read
    /// every spacing / <see cref="Steps"/> where there is detail finer than the chunk: a triangle's
    /// corners then never stand above the graded ground inside it, so the road always shows. Ground
    /// with no finer detail, or only flat blocks of it (no road, no grading), keeps its shape. Free of
    /// Unity: tested in .NET (<c>TerrainLevelFloorTests</c>).
    /// </summary>
    public static class TerrainLevelFloor
    {
        /// <summary>How many times between two vertices of a level the ground is read, each way.</summary>
        public const int Steps = 4;

        /// <summary>
        /// Lowers the heights of a grid of vertices (row-major, <paramref name="width"/> a row, vertex
        /// (i, j) at (x0 + i * spacing, z0 + j * spacing), the detail residuals already added) to the
        /// lowest finer ground within one spacing of each: <paramref name="coarseHeight"/> (layers 0 + 1)
        /// plus the residual, where the detail is finer than <paramref name="spacing"/> and not flat. Nothing changes
        /// where there is none. Returns the most a vertex was lowered (0 when none was), for the skirts.
        /// <paramref name="scratch"/> is reused between calls.
        /// </summary>
        public static float Lower(TerrainDetail detail, float x0, float z0, float spacing, int width, int height,
            float[] heights, Func<float, float, float> coarseHeight, ref float[] scratch)
        {
            if (detail == null || detail.TileCount == 0 || heights == null || coarseHeight == null || width < 1 || height < 1 || !(spacing > 0f))
            {
                return 0f;
            }

            float maxX = x0 + (width - 1) * spacing, maxZ = z0 + (height - 1) * spacing;
            int finest = detail.FinestSpacingIn(Math.Min(x0, maxX), Math.Min(z0, maxZ), Math.Max(x0, maxX), Math.Max(z0, maxZ));
            if (finest == 0 || !IsFiner(finest, spacing))
            {
                return 0f;
            }

            int fw = (width - 1) * Steps + 1, fh = (height - 1) * Steps + 1;
            int need = fw * fh + fh * width;
            if (scratch == null || scratch.Length < need) scratch = new float[need];
            float[] ground = scratch;
            int rowMins = fw * fh;
            float step = spacing / Steps;

            // The finer ground every step, +infinity where the detail is no finer than the level.
            DetailBlock block = null;
            float bx0 = 0f, bz0 = 0f, bx1 = -1f, bz1 = -1f;
            bool any = false;
            for (int j = 0; j < fh; j++)
            {
                float z = z0 + j * step;
                float oz = Clamp(z - detail.MinZ, 0f, detail.Length);
                for (int i = 0; i < fw; i++)
                {
                    float x = x0 + i * step;
                    float ox = Clamp(x - detail.MinX, 0f, detail.Width);
                    if (block == null || ox < bx0 || ox >= bx1 || oz < bz0 || oz >= bz1)
                    {
                        block = detail.BlockAt(x, z);
                        if (block != null)
                        {
                            bx0 = block.MinU;
                            bz0 = block.MinV;
                            bx1 = bx0 + block.SizeMetres;
                            bz1 = bz0 + block.SizeMetres;
                        }
                    }

                    float g = float.PositiveInfinity;
                    if (block != null && !block.IsFlat && IsFiner(block.Spacing, spacing))
                    {
                        g = coarseHeight(x, z) + block.Sample(ox - bx0, oz - bz0);
                        if (float.IsNaN(g)) g = float.PositiveInfinity;
                        else any = true;
                    }

                    ground[j * fw + i] = g;
                }
            }

            if (!any)
            {
                return 0f;
            }

            // The lowest along each fine row within one spacing of each vertex's column, then down the columns.
            for (int j = 0; j < fh; j++)
            {
                for (int k = 0; k < width; k++)
                {
                    int c = k * Steps;
                    float m = float.PositiveInfinity;
                    for (int i = Math.Max(0, c - Steps); i <= Math.Min(fw - 1, c + Steps); i++)
                    {
                        float g = ground[j * fw + i];
                        if (g < m) m = g;
                    }

                    ground[rowMins + j * width + k] = m;
                }
            }

            float lowered = 0f;
            for (int l = 0; l < height; l++)
            {
                int c = l * Steps;
                for (int k = 0; k < width; k++)
                {
                    float m = float.PositiveInfinity;
                    for (int j = Math.Max(0, c - Steps); j <= Math.Min(fh - 1, c + Steps); j++)
                    {
                        float g = ground[rowMins + j * width + k];
                        if (g < m) m = g;
                    }

                    int v = l * width + k;
                    if (m < heights[v])
                    {
                        lowered = Math.Max(lowered, heights[v] - m);
                        heights[v] = m;
                    }
                }
            }

            return lowered;
        }

        /// <summary>Whether detail at <paramref name="halves"/> half-metres is finer than a level's spacing in metres.</summary>
        static bool IsFiner(int halves, float spacing) => halves > 0 && TerrainDetail.Metres(halves) < spacing - 1e-4f;

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
