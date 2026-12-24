using System.Collections.Generic;
using OpenSquare.Core.Air;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// Levels a map's ground to an <see cref="AirportGrading"/> (issue #1429): layer 1 at the map's samples, priced per
    /// cubic metre as any terraforming (<see cref="Terraformer.Price"/>), and the detail layer cleared on the beds so
    /// an old road's bank does not stand on them.
    /// </summary>
    public static class TerrainGrading
    {
        /// <summary>Measures and prices the levelling, and does it with <paramref name="apply"/>. <paramref name="deepestM"/>: the most the ground moves under a part (infinite: too large to level).</summary>
        public static TerraformResult Grade(TerrainMap map, AirportGrading grading, TerraformContext context, bool apply, out float deepestM)
        {
            deepestM = 0f;
            if (map == null || grading == null) return default;
            MapDefinition d = map.Definition;
            float Ground(int i, int j) => map.BaseSample(0, i, j) + map.Delta(i, j);
            var changes = apply ? new List<(int i, int j, float delta)>() : null;
            GradingVolume volume = grading.Run(d.Min.x, d.Min.y, d.CellSize, d.SamplesX, d.SamplesZ, Ground,
                apply ? (i, j, y) => changes.Add((i, j, y - map.BaseSample(0, i, j))) : (System.Action<int, int, float>)null);
            deepestM = volume.TooLarge ? float.PositiveInfinity : volume.DeepestM;
            if (volume.TooLarge) return default;
            var result = new TerraformResult { Volume = volume.Total, Cost = Terraformer.Price(volume.Total, context), Cut = volume.Cut, Fill = volume.Fill };
            if (!apply) return result;

            foreach ((int i, int j, float delta) in changes) map.SetDelta(i, j, delta);
            bool cleared = ClearDetail(map, grading);
            if (changes.Count == 0 && !cleared) return result;
            map.CommitDeltas(new float4(math.max(new float2(grading.MinX, grading.MinZ), d.Min), math.min(new float2(grading.MaxX, grading.MaxZ), d.Max)));
            result.Applied = true;
            return result;
        }

        /// <summary>Clears the detail layer's residuals on the beds, block by block in the layer's fixed order.</summary>
        static bool ClearDetail(TerrainMap map, AirportGrading grading)
        {
            TerrainDetail detail = map.Detail;
            if (detail.TileCount == 0) return false;
            var blocks = new List<DetailBlock>();
            detail.BlocksIn(grading.MinX, grading.MinZ, grading.MaxX, grading.MaxZ, blocks);
            var clear = new List<(int spacing, int sx, int sz)>();
            foreach (DetailBlock block in blocks)
            {
                int s = block.Spacing, n = block.SamplesPerSide;
                for (int z = 0; z < n; z++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        if (block[x, z] == 0f) continue;
                        int hx = block.X + x * s, hz = block.Z + z * s; // half-metres from the map's corner
                        if (!grading.OnBed(detail.MinX + hx * 0.5f, detail.MinZ + hz * 0.5f)) continue;
                        int grid = TerrainDetail.GridOf(hx, hz);
                        clear.Add((grid, hx / grid, hz / grid));
                    }
                }
            }

            // Coarse grids first, so a sample that refines a block interpolates its new coarse samples (as Terraformer's Restore).
            foreach (int grid in TerrainDetail.Spacings)
            {
                foreach ((int spacing, int sx, int sz) in clear)
                {
                    if (spacing == grid) detail.SetResidual(spacing, sx, sz, 0f);
                }
            }

            return clear.Count > 0;
        }
    }
}
