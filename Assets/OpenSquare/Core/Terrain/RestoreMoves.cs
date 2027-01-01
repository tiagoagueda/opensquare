using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// How far the Restore brush moves the ground where the map has a detail
    /// layer (issue #1808). It puts both layers back at once: the map's own
    /// cells, whose move reaches up to a cell beyond the brush's rim, and the
    /// detail's samples, each block at its own spacing. Pure.
    /// </summary>
    public static class RestoreMoves
    {
        /// <summary>A residual brought this close to nothing is cleared, metres.</summary>
        public const float SnapM = 0.01f;

        /// <summary>Both layers' moves together, on a grid that has the map's own samples among its own.</summary>
        /// <param name="coarse">The move of the map's own samples.</param>
        /// <param name="radius">The brush's radius as the detail layer takes it.</param>
        /// <param name="limit">How much of a residual's change (x, z, metres) is made, or null for all of it.</param>
        public static MovedGround Both(MovedGround coarse, TerrainDetail detail, float centreX, float centreZ, float radius, float strength, Func<float, float, float, float> limit = null)
        {
            float cell = coarse.Cell;
            float step = limit == null ? StepOf(cell, radius) : StepBeside(cell, radius), reach = radius + TerrainDetail.Metres(TerrainDetail.CoarsestSpacing);
            float minX = centreX - reach, minZ = centreZ - reach, maxX = centreX + reach, maxZ = centreZ + reach;
            if (!coarse.None)
            {
                minX = Math.Min(minX, coarse.MinX);
                minZ = Math.Min(minZ, coarse.MinZ);
                maxX = Math.Max(maxX, coarse.MaxX);
                maxZ = Math.Max(maxZ, coarse.MaxZ);
            }

            var both = new MovedGround(coarse.OriginX, coarse.OriginZ, step);
            int i0 = (int)Math.Floor((minX - coarse.OriginX) / step), i1 = (int)Math.Ceiling((maxX - coarse.OriginX) / step);
            int j0 = (int)Math.Floor((minZ - coarse.OriginZ) / step), j1 = (int)Math.Ceiling((maxZ - coarse.OriginZ) / step);
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    float x = coarse.OriginX + i * step, z = coarse.OriginZ + j * step;
                    both.Set(i, j, coarse.At(x, z) + Fine(detail, x, z, centreX, centreZ, radius, strength, limit));
                }
            }

            return both;
        }

        /// <summary>Metres between the samples of <see cref="Both"/>: a whole part of a cell, finer for a small brush.</summary>
        public static float StepOf(float cell, float radius) => cell / Math.Max(1, (int)Math.Ceiling(cell / Math.Max(1f, Math.Min(cell, radius / 32f))));

        /// <summary>The same beside spared plots, where a move may end between two samples: whole metres where the cell is, so on the detail's own samples.</summary>
        public static float StepBeside(float cell, float radius) => cell / Math.Max(1, (int)Math.Ceiling(cell / (radius < 32f ? 1f : 2f)));

        /// <summary>The detail layer's own move at a point: between its block's samples, as the ground is.</summary>
        public static float Fine(TerrainDetail detail, float x, float z, float centreX, float centreZ, float radius, float strength, Func<float, float, float, float> limit = null)
        {
            DetailBlock block = detail.BlockAt(x, z);
            if (block == null) return 0f;
            float step = TerrainDetail.Metres(block.Spacing);
            int most = block.SamplesPerSide - 2;
            float u = (x - detail.MinX - block.MinU) / step, v = (z - detail.MinZ - block.MinV) / step;
            int i = Math.Max(0, Math.Min(most, (int)Math.Floor(u))), j = Math.Max(0, Math.Min(most, (int)Math.Floor(v)));
            float tx = Math.Max(0f, Math.Min(1f, u - i)), tz = Math.Max(0f, Math.Min(1f, v - j));

            float Sample(int a, int b)
            {
                float residual = block[a, b];
                if (residual == 0f) return 0f;
                float dx = detail.MinX + block.MinU + a * step - centreX, dz = detail.MinZ + block.MinV + b * step - centreZ;
                float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                if (distance > radius) return 0f;
                float t = Math.Max(0f, Math.Min(1f, (distance - radius * 0.5f) / (radius * 0.5f)));
                float fade = Math.Max(0f, Math.Min(1f, strength * (1f - t * t * (3f - 2f * t))));
                float next = residual * (1f - fade);
                float change = (Math.Abs(next) < SnapM ? 0f : next) - residual;
                return limit?.Invoke(centreX + dx, centreZ + dz, change) ?? change;
            }

            float low = Sample(i, j) * (1f - tx) + Sample(i + 1, j) * tx, high = Sample(i, j + 1) * (1f - tx) + Sample(i + 1, j + 1) * tx;
            return low * (1f - tz) + high * tz;
        }
    }
}
