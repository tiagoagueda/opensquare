using System;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// How far a brush or an even slope would move the ground, before it does
    /// (issue #1808): what <see cref="GroundStanding.Judge"/> is asked with. The
    /// same shapes as <see cref="Terraformer"/>'s, at the same samples.
    /// </summary>
    public static class GroundMoves
    {
        /// <summary>One application of a brush.</summary>
        /// <param name="spared">Ground it works around, or null.</param>
        public static MovedGround Of(TerrainMap map, TerraformBrush brush, SparedGround spared = null)
        {
            MovedGround moved = Layer(map, brush, spared);
            // Restore puts the detail layer back at the same time, in the circle as that layer takes it.
            return brush.Operation == TerraformOperation.Restore && map.Detail.TileCount > 0 && Terraformer.Runs(brush)
                ? RestoreMoves.Both(moved, map.Detail, brush.Centre.x, brush.Centre.y, math.max(brush.Radius, 1f), brush.Strength, RestoreLimit(map, brush, spared))
                : moved;
        }

        /// <summary>How near to a spared plot the map's own samples stay: a cell's diagonal, and for Restore one of the finer grid both its layers are judged on (<see cref="RestoreMoves"/>).</summary>
        internal static float CoarseReach(float cell, in TerraformBrush brush) =>
            SparedGround.ReachOf(brush.Operation == TerraformOperation.Restore ? cell + RestoreMoves.StepBeside(cell, math.max(brush.Radius, 1f)) : cell);

        /// <summary>How much of a residual's change Restore makes beside spared ground, on top of what the map's own cells do; null when nothing is spared.</summary>
        internal static Func<float, float, float, float> RestoreLimit(TerrainMap map, in TerraformBrush brush, SparedGround spared)
        {
            if (spared == null || spared.None) return null;
            MovedGround coarse = Layer(map, brush, spared);
            float reach = SparedGround.ReachOf(TerrainDetail.Metres(TerrainDetail.CoarsestSpacing) + RestoreMoves.StepBeside(map.Definition.CellSize, math.max(brush.Radius, 1f)));
            return (x, z, change) => spared.Limit(x, z, change, reach, coarse.At(x, z));
        }

        /// <summary>The move of the layer a brush shapes; for Restore the map's own.</summary>
        static MovedGround Layer(TerrainMap map, TerraformBrush brush, SparedGround spared)
        {
            float cell = map.Definition.CellSize;
            float2 corner = map.Definition.Min;
            if (!Terraformer.Runs(brush)) return new MovedGround(corner.x, corner.y, cell);
            bool restore = brush.Operation == TerraformOperation.Restore;
            bool fine = !restore && brush.DetailSpacing > 0 && map.Detail.Allows(brush.DetailSpacing);
            float step = fine ? TerrainDetail.Metres(brush.DetailSpacing) : cell;
            brush.Radius = math.max(brush.Radius, fine ? 2f * step : cell);
            float most = Terraformer.MostPerStep;
            float reach = fine ? SparedGround.ReachOf(step) : CoarseReach(cell, brush);
            TerraformBrush b = brush;
            float Ground(float2 p) => fine ? map.HeightAt(p) : map.CoarseHeightAt(p); // the layer it shapes
            var area = new float4(b.Centre - b.Radius, b.Centre + b.Radius);
            float Made(float2 p) => spared?.Limit(p.x, p.y, Change(p), reach) ?? Change(p);
            MovedGround moved = Shaped(map, area, step, Made);
            if (!fine || spared == null || spared.None) return moved;

            // Beside a plot the move may end between two samples, so it is looked at where the ground really has them: finer in finer blocks.
            int finest = map.Detail.FinestSpacingIn(area.x, area.y, area.z, area.w);
            for (int s = b.DetailSpacing / 2; finest > 0 && s >= math.max(finest, TerrainDetail.OneMetre); s /= 2)
            {
                MovedGround coarser = moved;
                int spacing = s;
                moved = Shaped(map, area, TerrainDetail.Metres(s), p => map.Detail.BlockAt(p.x, p.y) is DetailBlock block && block.Spacing <= spacing ? Made(p) : coarser.At(p.x, p.y));
            }

            return moved;

            float Change(float2 p)
            {
                float distance = math.distance(p, b.Centre);
                if (distance > b.Radius) return 0f;
                float s = b.Strength * (1f - math.smoothstep(b.Radius * 0.5f, b.Radius, distance));
                switch (b.Operation)
                {
                    case TerraformOperation.Raise: return math.min(s, most);
                    case TerraformOperation.Lower: return -math.min(s, most);
                    case TerraformOperation.Flatten: return math.clamp((b.TargetHeight - Ground(p)) * math.saturate(s), -most, most);
                    case TerraformOperation.Smooth:
                        float average = (Ground(p + new float2(step, 0f)) + Ground(p - new float2(step, 0f)) +
                                         Ground(p + new float2(0f, step)) + Ground(p - new float2(0f, step))) * 0.25f;
                        return math.clamp((average - Ground(p)) * math.saturate(s), -most, most);
                    case TerraformOperation.Restore:
                        return math.clamp((map.BaseHeightAt(p) - map.CoarseHeightAt(p)) * math.saturate(s), -most, most);
                    default: return 0f;
                }
            }
        }

        /// <summary>An even slope between two points (<see cref="Terraformer.GradeSlope"/>).</summary>
        public static MovedGround Slope(TerrainMap map, float2 from, float2 to, float halfWidth)
        {
            float cell = map.Definition.CellSize;
            float length = math.distance(from, to);
            if (!(length >= SlopeRun.MinLength) || !(length <= SlopeRun.MaxLength)) return new MovedGround(0f, 0f, cell);
            float y0 = map.HeightAt(from), y1 = map.HeightAt(to);
            float reach = halfWidth + Terraformer.MaxEmbankmentWidth;
            // Fine enough to see what stands between two of the map's cells; a long wide strip is still under a million samples.
            float step = math.clamp((length + 2f * reach) / 500f, 2f, math.max(2f, cell));
            return Shaped(map, new float4(math.min(from, to) - reach, math.max(from, to) + reach), step, p =>
            {
                float distance = CorridorShape.Locate(p.x, p.y, from.x, from.y, to.x, to.y, false, false, out float t, out _, out _);
                if (distance > reach) return 0f;
                float ground = map.HeightAt(p);
                float slack = CorridorShape.Slack(distance, distance, 0f, halfWidth);
                return CorridorShape.Height(ground, SlopeRun.Height(y0, y1, t), slack, false, 0f) - ground;
            });
        }

        /// <summary>The moves at the map's own places: samples lie where the map's do, so none falls between two of them.</summary>
        static MovedGround Shaped(TerrainMap map, float4 area, float step, Func<float2, float> metres)
        {
            float2 min = map.Definition.Min, max = map.Definition.Max;
            var moved = new MovedGround(min.x, min.y, step);
            int2 lo = (int2)math.floor((math.clamp(area.xy, min, max) - min) / step), hi = (int2)math.ceil((math.clamp(area.zw, min, max) - min) / step);
            for (int j = lo.y; j <= hi.y; j++)
            for (int i = lo.x; i <= hi.x; i++) moved.Set(i, j, metres(min + new float2(i, j) * step));
            return moved;
        }
    }
}
