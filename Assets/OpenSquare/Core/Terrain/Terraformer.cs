using System;
using System.Collections.Generic;
using Unity.Mathematics;
using ImportPhases = OpenSquare.Core.Roads.ImportPhases;

namespace OpenSquare.Core.Terrain
{
    /// <summary>Who is reshaping the ground, which decides what it costs.</summary>
    public enum TerraformContext
    {
        /// <summary>The scenario editor: free.</summary>
        ScenarioEditor,

        /// <summary>A running game: priced per cubic metre moved, deliberately ruinous.</summary>
        Game,
    }

    public enum TerraformOperation
    {
        Raise,
        Lower,
        /// <summary>Moves the ground towards <see cref="TerraformBrush.TargetHeight"/>.</summary>
        Flatten,
        /// <summary>Evens out bumps.</summary>
        Smooth,
        /// <summary>
        /// Takes layer 1 and the detail layer back towards zero, restoring the
        /// original ground, whatever the brush's <see cref="TerraformBrush.DetailSpacing"/>.
        /// </summary>
        Restore,
    }

    public struct TerraformBrush
    {
        public float2 Centre;
        public float Radius;

        /// <summary>Metres per application at the centre of the brush (fraction 0-1 for Flatten, Smooth and Restore).</summary>
        public float Strength;

        public TerraformOperation Operation;
        public float TargetHeight;

        /// <summary>
        /// The resolution the brush works at (issue #130): 0 paints layer 1 on
        /// the map's own cells; 8, 4 or 2 shapes the detail layer at that many
        /// <em>half-metres</em> (4, 2 or 1 m; issue #1083: the detail layer's
        /// unit; see <see cref="TerrainDetail.SpacingForBrush"/>, which the
        /// terraform tool asks with its radius). Carried in the brush so a
        /// replayed command works at the same resolution.
        /// </summary>
        public int DetailSpacing;
    }

    public struct TerraformResult
    {
        /// <summary>Earth moved, in cubic metres (cut plus fill).</summary>
        public double Volume;

        /// <summary>What it costs in the context it was asked in.</summary>
        public double Cost;

        /// <summary>Of <see cref="Cost"/>, what relaying the roads and poles on the ground costs (<see cref="GroundRelay"/>): added by who knows what stands there.</summary>
        public double Relay;

        /// <summary>The same with that added, cents.</summary>
        public TerraformResult WithRelay(long cents)
        {
            TerraformResult r = this;
            r.Relay = cents / 100.0;
            r.Cost += r.Relay;
            return r;
        }

        /// <summary>False when it was only estimated, or refused because it cost more than the budget.</summary>
        public bool Applied;

        /// <summary>
        /// Of <see cref="Volume"/>, the earth dug out and the earth brought in,
        /// in cubic metres (issue #129): the hooks for pricing earthworks by
        /// geology (#232, #233; <c>Zoning.SlopedSite.EarthworksCost</c>), which
        /// prices cut by how hard the ground is to dig and fill at the ordinary rate.
        /// </summary>
        public double Cut;
        public double Fill;
    }

    /// <summary>
    /// The only way layer 1 changes. Layer 0 is never written: every operation
    /// changes the delta, so the original terrain can always be restored and
    /// saves only carry what players changed.
    /// </summary>
    public static class Terraformer
    {
        /// <summary>
        /// Price of moving one cubic metre of earth during a game. Real earthworks
        /// cost a few euros per cubic metre; this is meant to make terraforming a
        /// last resort, not a way to flatten a mountain.
        /// </summary>
        public const double GameCostPerCubicMetre = 400.0;

        /// <summary>Largest change one application may make to a sample, in metres.</summary>
        public const float MaxStepPerApplication = 5f;

        /// <summary>Largest change one application may make with the free-earthworks cheat (issue #894), in metres.</summary>
        public const float FreeStepPerApplication = 20f;

        static bool FreeEarthworks => OpenSquare.Core.Setup.GameSetup.Current?.Has(OpenSquare.Core.Setup.Cheats.FreeTerraform) ?? false;

        /// <summary>The largest change one application may make now: the usual step, or the cheat's.</summary>
        static float MaxStep => FreeEarthworks ? FreeStepPerApplication : MaxStepPerApplication;

        /// <summary>The same, for who works out beforehand what a brush would move (issue #1808).</summary>
        public static float MostPerStep => MaxStep;

        /// <param name="spared">Ground to work around (issue #1808), or null.</param>
        public static TerraformResult Estimate(TerrainMap map, in TerraformBrush brush, TerraformContext context, SparedGround spared = null) =>
            Run(map, brush, context, double.PositiveInfinity, apply: false, spared);

        /// <summary>Applies the brush if it costs no more than the budget.</summary>
        public static TerraformResult Apply(TerrainMap map, in TerraformBrush brush, TerraformContext context, double budget = double.PositiveInfinity, SparedGround spared = null) =>
            Run(map, brush, context, budget, apply: true, spared);

        public static double Price(double volume, TerraformContext context) =>
            context == TerraformContext.ScenarioEditor || FreeEarthworks ? 0.0 : volume * GameCostPerCubicMetre;

        /// <summary>
        /// Widest brush the terraformer runs, in metres: the same as
        /// <c>TerraformCommand.MaxRadius</c>, as a second line behind it (issue #1076).
        /// </summary>
        public const float MaxBrushRadius = 400f;

        /// <summary>
        /// Most samples one brush or one grading may visit (issue #1076): about
        /// 16 million, an 8 km square at 2 m. Larger work is refused, unpriced
        /// and unapplied, so no command can make every machine loop for minutes.
        /// </summary>
        public const long MaxSamples = 1L << 24;

        /// <summary>Whether a brush is one the terraformer runs: finite numbers and no wider than <see cref="MaxBrushRadius"/>.</summary>
        public static bool Runs(in TerraformBrush brush) =>
            math.all(math.isfinite(brush.Centre)) && math.isfinite(brush.Strength) && math.isfinite(brush.TargetHeight) &&
            brush.Radius >= 0f && brush.Radius <= MaxBrushRadius;

        static TerraformResult Run(TerrainMap map, TerraformBrush brush, TerraformContext context, double budget, bool apply, SparedGround spared)
        {
            if (!Runs(brush))
            {
                return default;
            }

            if (brush.Operation == TerraformOperation.Restore)
            {
                return Restore(map, brush, context, budget, apply, spared);
            }

            if (brush.DetailSpacing > 0 && map.Detail.Allows(brush.DetailSpacing))
            {
                return RunDetail(map, brush, context, budget, apply, spared);
            }

            return RunLayer1(map, brush, context, budget, apply, spared);
        }

        /// <summary>
        /// Restore works on both layers at once: layer 1 back towards zero as
        /// ever, and the detail layer's residuals faded towards zero in the
        /// same circle, priced together and refused together.
        /// </summary>
        static TerraformResult Restore(TerrainMap map, in TerraformBrush brush, TerraformContext context, double budget, bool apply, SparedGround spared)
        {
            TerraformResult coarse = RunLayer1(map, brush, context, double.PositiveInfinity, apply: false, spared);
            List<(int spacing, int sx, int sz, float residual)> fine = RestoreDetailChanges(map, brush, spared, out double fineVolume, out double fineFill);
            double volume = coarse.Volume + fineVolume;
            double fill = coarse.Fill + fineFill;
            var result = new TerraformResult { Volume = volume, Cost = Price(volume, context), Cut = volume - fill, Fill = fill };
            if (!apply || result.Cost > budget || volume <= 0.0)
            {
                return result;
            }

            // Layer 1 first: residuals sit over it, so they keep their meaning.
            RunLayer1(map, brush, context, double.PositiveInfinity, apply: true, spared);
            if (fine.Count > 0)
            {
                // Coarse grids first, so a sample that refines a block interpolates its new coarse samples.
                foreach (int grid in TerrainDetail.Spacings)
                {
                    foreach ((int spacing, int sx, int sz, float residual) in fine)
                    {
                        if (spacing == grid) map.Detail.SetResidual(spacing, sx, sz, residual);
                    }
                }

                map.CommitDeltas(new float4(brush.Centre - brush.Radius, brush.Centre + brush.Radius));
            }

            result.Applied = true;
            return result;
        }

        /// <summary>A residual Restore brings this close to zero is cleared, so the tile can be dropped.</summary>
        const float RestoreSnap = RestoreMoves.SnapM;

        /// <summary>
        /// The detail samples in the brush with their faded residuals, each at
        /// the coarsest grid that holds it (so a coarser neighbouring block
        /// is refined only where it must be) and each once, however many blocks
        /// share it; and the earth that moves. In a fixed order: block by
        /// block (<see cref="TerrainDetail.BlocksIn"/>), samples row by row.
        /// </summary>
        static List<(int, int, int, float)> RestoreDetailChanges(TerrainMap map, in TerraformBrush brush, SparedGround spared, out double volume, out double fill)
        {
            var changes = new List<(int, int, int, float)>();
            volume = fill = 0.0;
            TerrainDetail detail = map.Detail;
            if (detail.TileCount == 0)
            {
                return changes;
            }

            float radius = math.max(brush.Radius, 1f);
            Func<float, float, float, float> limit = GroundMoves.RestoreLimit(map, brush, spared);
            var seen = new HashSet<long>();
            var blocks = new List<DetailBlock>();
            detail.BlocksIn(brush.Centre.x - radius, brush.Centre.y - radius, brush.Centre.x + radius, brush.Centre.y + radius, blocks);
            foreach (DetailBlock block in blocks)
            {
                float2 corner = new float2(detail.MinX + block.MinU, detail.MinZ + block.MinV);
                float2 nearest = math.clamp(brush.Centre, corner, corner + block.SizeMetres);
                if (math.distance(nearest, brush.Centre) > radius)
                {
                    continue;
                }

                int s = block.Spacing, n = block.SamplesPerSide;
                float step = TerrainDetail.Metres(s);
                for (int z = 0; z < n; z++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float residual = block[x, z];
                        if (residual == 0f) continue;
                        int hx = block.X + x * s, hz = block.Z + z * s; // half-metres from the map's corner
                        float distance = math.distance(new float2(detail.MinX + hx * 0.5f, detail.MinZ + hz * 0.5f), brush.Centre);
                        if (distance > radius || !seen.Add(((long)hz << 32) | (uint)hx)) continue;

                        float weight = 1f - math.smoothstep(radius * 0.5f, radius, distance);
                        float next = residual * (1f - math.saturate(brush.Strength * weight));
                        if (math.abs(next) < RestoreSnap) next = 0f;
                        if (limit != null)
                        {
                            float whole = next - residual, some = limit(detail.MinX + hx * 0.5f, detail.MinZ + hz * 0.5f, whole);
                            if (some != whole) next = residual + some;
                        }

                        if (next == residual) continue;

                        int write = TerrainDetail.GridOf(hx, hz);
                        changes.Add((write, hx / write, hz / write, next));
                        volume += math.abs(residual - next) * step * step;
                        if (next > residual) fill += (next - residual) * step * step;
                    }
                }
            }

            return changes;
        }

        /// <summary>
        /// A small brush (issue #130): the same operations on the detail layer
        /// at the brush's spacing, through <see cref="GradeDetail"/>, so they
        /// are priced per sample like any terraforming. Layer 1 is not touched.
        /// </summary>
        static TerraformResult RunDetail(TerrainMap map, TerraformBrush brush, TerraformContext context, double budget, bool apply, SparedGround spared)
        {
            int spacing = brush.DetailSpacing;
            float step = TerrainDetail.Metres(spacing);
            brush.Radius = math.max(brush.Radius, 2f * step);
            float2 centre = brush.Centre;
            float radius = brush.Radius, strength = brush.Strength, target = brush.TargetHeight;
            TerraformOperation operation = brush.Operation;
            var area = new float4(centre - radius, centre + radius);
            return GradeDetail(map, area, spacing, (p, ground) =>
            {
                float distance = math.distance(p, centre);
                if (distance > radius) return ground;
                float weight = 1f - math.smoothstep(radius * 0.5f, radius, distance);
                float s = strength * weight;
                float change;
                switch (operation)
                {
                    case TerraformOperation.Raise: change = s; break;
                    case TerraformOperation.Lower: change = -s; break;
                    case TerraformOperation.Flatten: change = (target - ground) * math.saturate(s); break;
                    case TerraformOperation.Smooth:
                        float average = (map.HeightAt(p + new float2(step, 0f)) + map.HeightAt(p - new float2(step, 0f)) +
                                         map.HeightAt(p + new float2(0f, step)) + map.HeightAt(p - new float2(0f, step))) * 0.25f;
                        change = (average - ground) * math.saturate(s);
                        break;
                    default: change = 0f; break;
                }

                change = math.clamp(change, -MaxStep, MaxStep);
                return ground + (spared?.Limit(p.x, p.y, change, SparedGround.ReachOf(step)) ?? change);
            }, context, budget, apply);
        }

        /// <summary>A large brush (or one with no detail spacing): layer 1 on the map's own cells.</summary>
        static TerraformResult RunLayer1(TerrainMap map, TerraformBrush brush, TerraformContext context, double budget, bool apply, SparedGround spared)
        {
            MapDefinition d = map.Definition;
            float cell = d.CellSize;
            float reach = GroundMoves.CoarseReach(cell, brush);
            brush.Radius = math.max(brush.Radius, cell);

            int2 lo = (int2)math.floor((brush.Centre - brush.Radius - d.Min) / cell);
            int2 hi = (int2)math.ceil((brush.Centre + brush.Radius - d.Min) / cell);
            lo = math.max(lo, 0);
            hi = math.min(hi, new int2(d.SamplesX - 1, d.SamplesZ - 1));
            if (math.any(hi < lo))
            {
                return default;
            }

            int width = hi.x - lo.x + 1;
            int height = hi.y - lo.y + 1;
            if ((long)width * height > MaxSamples)
            {
                return default;
            }

            var newDelta = new float[width * height];
            double volume = 0.0, fill = 0.0;

            for (int j = lo.y; j <= hi.y; j++)
            {
                for (int i = lo.x; i <= hi.x; i++)
                {
                    float2 p = d.Min + new float2(i, j) * cell;
                    float distance = math.distance(p, brush.Centre);
                    float delta = map.Delta(i, j);
                    int index = (j - lo.y) * width + (i - lo.x);
                    newDelta[index] = delta;
                    if (distance > brush.Radius)
                    {
                        continue;
                    }

                    // Soft edge: full effect in the middle, none at the rim.
                    float weight = 1f - math.smoothstep(brush.Radius * 0.5f, brush.Radius, distance);
                    float ground = map.BaseSample(0, i, j) + delta;
                    float change = Change(map, brush, i, j, ground, delta, weight);
                    change = math.clamp(change, -MaxStep, MaxStep);
                    if (spared != null) change = spared.Limit(p.x, p.y, change, reach);
                    newDelta[index] = delta + change;
                    volume += math.abs(change) * cell * cell;
                    if (change > 0f) fill += change * cell * cell;
                }
            }

            var result = new TerraformResult { Volume = volume, Cost = Price(volume, context), Cut = volume - fill, Fill = fill };
            if (!apply || result.Cost > budget || volume <= 0.0)
            {
                return result;
            }

            for (int j = lo.y; j <= hi.y; j++)
            {
                for (int i = lo.x; i <= hi.x; i++)
                {
                    map.SetDelta(i, j, newDelta[(j - lo.y) * width + (i - lo.x)]);
                }
            }

            map.CommitDeltas(new float4(d.Min + (float2)lo * cell, d.Min + (float2)hi * cell));
            result.Applied = true;
            return result;
        }

        /// <summary>
        /// Nature reshaping the ground (issue #354: lava setting over it):
        /// adds <paramref name="change"/>(sample position) metres to layer 1 at
        /// every map sample in <paramref name="area"/> (min x, min z, max x,
        /// max z), free: nobody pays for nature's earthworks. Samples in
        /// order, one commit. Returns the samples changed.
        /// </summary>
        public static int Deposit(TerrainMap map, float4 area, Func<float2, float> change) => Deposit(map, area, change, out _);

        /// <summary>
        /// The same, handing back how far the ground moved at each sample
        /// (<paramref name="moved"/>, null when nothing changed): the after-deposit
        /// hook a disaster passes on to what stands on that ground, to re-seat or
        /// wreck it (<c>GroundSettling.Settle</c>, issue #838).
        /// </summary>
        public static int Deposit(TerrainMap map, float4 area, Func<float2, float> change, out Disasters.GroundChange moved)
        {
            moved = null;
            if (map == null || change == null) return 0;
            MapDefinition d = map.Definition;
            float cell = d.CellSize;
            int2 lo = math.max((int2)math.floor((area.xy - d.Min) / cell), 0);
            int2 hi = math.min((int2)math.ceil((area.zw - d.Min) / cell), new int2(d.SamplesX - 1, d.SamplesZ - 1));
            if (math.any(hi < lo)) return 0;
            int changed = 0;
            Disasters.GroundChange field = null;
            for (int j = lo.y; j <= hi.y; j++)
            {
                for (int i = lo.x; i <= hi.x; i++)
                {
                    float c = change(d.Min + new float2(i, j) * cell);
                    if (!(math.abs(c) > 0f)) continue;
                    map.SetDelta(i, j, map.Delta(i, j) + c);
                    field ??= new Disasters.GroundChange(d.Min.x + lo.x * cell, d.Min.y + lo.y * cell, cell, hi.x - lo.x + 1, hi.y - lo.y + 1);
                    field.Set(i - lo.x, j - lo.y, c);
                    changed++;
                }
            }

            moved = field;

            if (changed > 0) map.CommitDeltas(new float4(d.Min + (float2)lo * cell, d.Min + (float2)hi * cell));
            return changed;
        }

        static float Change(TerrainMap map, in TerraformBrush brush, int i, int j, float ground, float delta, float weight)
        {
            float strength = brush.Strength * weight;
            switch (brush.Operation)
            {
                case TerraformOperation.Raise:
                    return strength;
                case TerraformOperation.Lower:
                    return -strength;
                case TerraformOperation.Flatten:
                    return (brush.TargetHeight - ground) * math.saturate(strength);
                case TerraformOperation.Restore:
                    return -delta * math.saturate(strength);
                case TerraformOperation.Smooth:
                    float average = (map.Sample(0, i - 1, j) + map.Sample(0, i + 1, j) +
                                     map.Sample(0, i, j - 1) + map.Sample(0, i, j + 1)) * 0.25f;
                    return (average - ground) * math.saturate(strength);
                default:
                    return 0f;
            }
        }

        /// <summary>Cut and fill slopes beside a graded road: metres of height per metre sideways (1:1.5).</summary>
        public const float EmbankmentSlope = CorridorShape.EmbankmentSlope;

        /// <summary>Furthest a road's cuttings and embankments reach beyond its flat strip, in metres.</summary>
        public const float MaxEmbankmentWidth = 45f;

        /// <summary>
        /// Half-metres between the detail samples roads and building pads
        /// grade (issue #129; 2 m): embankments, cuttings, the road bed and
        /// plinths keep edges this sharp, whatever the map's cells. 2 m keeps a
        /// whole built-up 5 by 5 km city at about 26 MB of detail (1 m would be
        /// four times that); where a block is already finer, its spacing is
        /// used, and where a kerb or a plinth stands a step above or below the
        /// ground beside it, a band of 0.5 m blocks along it (issue #1083,
        /// <see cref="EdgeStep"/>).
        /// </summary>
        public const int GradingDetailSpacing = TerrainDetail.TwoMetres;

        /// <summary>
        /// The smallest step, in metres, between a kerb or plinth and the ground
        /// beside it that gets 0.5 m detail along the edge (issue #1083): a
        /// cutting or embankment starting at the kerb, a plinth on a slope.
        /// Level ground keeps its 2 m blocks, which is most of a city.
        /// </summary>
        public const float EdgeStep = 0.25f;

        /// <summary>Half the width of the 0.5 m band along a kerb or plinth edge, in metres.</summary>
        public const float EdgeBand = 0.75f;

        /// <summary>
        /// The detail spacing (half-metres) grading works at on this map: <see cref="GradingDetailSpacing"/>,
        /// or 0 when the map's cells are already that fine (then only layer 1 is graded).
        /// </summary>
        public static int GradingSpacing(TerrainMap map) =>
            map.Detail.Allows(GradingDetailSpacing) ? GradingDetailSpacing : 0;

        /// <summary>
        /// Grades the ground along a path for a road: flat across
        /// <paramref name="flatHalfWidth"/> either side of the centre line at the
        /// path's heights, with 1:1.5 cuttings and embankments beyond. Written to
        /// layer 1 and the detail layer, and priced like any other terraforming.
        /// </summary>
        public static TerraformResult GradeCorridor(TerrainMap map, float3[] path, float flatHalfWidth,
            TerraformContext context, double budget = double.PositiveInfinity, bool apply = true) =>
            GradeCorridor(map, path, null, 0f, flatHalfWidth, context, budget, apply);

        /// <summary>
        /// An even slope from one point's ground height to the other's (issue
        /// #699): flat across <paramref name="halfWidth"/> either side of the
        /// straight line between them, rising or falling evenly, with the 1:1.5
        /// cuttings and embankments of <see cref="GradeCorridor(TerrainMap, float3[], float, TerraformContext, double, bool)"/>.
        /// The heights are the ground's as it is when applied.
        /// </summary>
        public static TerraformResult GradeSlope(TerrainMap map, float2 from, float2 to, float halfWidth,
            TerraformContext context, double budget = double.PositiveInfinity, bool apply = true)
        {
            float length = math.distance(from, to);
            if (!(length >= SlopeRun.MinLength)) return default; // also NaN
            float y0 = map.HeightAt(from), y1 = map.HeightAt(to);
            int pieces = SlopeRun.Pieces(length);
            var path = new float3[pieces + 1];
            for (int k = 0; k <= pieces; k++)
            {
                float t = k / (float)pieces;
                float2 p = math.lerp(from, to, t);
                path[k] = new float3(p.x, SlopeRun.Height(y0, y1, t), p.y);
            }

            return GradeCorridor(map, path, null, 0f, halfWidth, context, budget, apply);
        }

        /// <summary>
        /// As <see cref="GradeCorridor(TerrainMap, float3[], float, TerraformContext, double, bool)"/>,
        /// but where <paramref name="onStructure"/> marks a path point (a viaduct),
        /// the pieces of path next to it only cut: the ground is lowered to
        /// <paramref name="structureDepth"/> under the path, never raised.
        /// </summary>
        public static TerraformResult GradeCorridor(TerrainMap map, float3[] path, bool[] onStructure, float structureDepth,
            float flatHalfWidth, TerraformContext context, double budget = double.PositiveInfinity, bool apply = true) =>
            Corridor(map, path, onStructure, structureDepth, flatHalfWidth, flatHalfWidth, context, budget, apply);

        /// <summary>
        /// What <see cref="GradeCorridor(TerrainMap, float3[], bool[], float, float, TerraformContext, double, bool)"/> along
        /// <paramref name="path"/> would move once the ground is graded along <paramref name="first"/> (#1709, an island's
        /// two cuttings): ground both would cut is only the first one's. The same as grading the first and measuring the
        /// second then, but nothing is written.
        /// </summary>
        public static TerraformResult MeasureCorridorAfter(TerrainMap map, float3[] first, bool[] firstOnStructure, float firstFlatHalfWidth,
            float3[] path, bool[] onStructure, float structureDepth, float flatHalfWidth, TerraformContext context) =>
            Corridor(map, path, onStructure, structureDepth, flatHalfWidth, flatHalfWidth, context, double.PositiveInfinity, apply: false,
                graded: (xz, ground) => CorridorHeight(first, firstOnStructure, structureDepth, firstFlatHalfWidth, firstFlatHalfWidth + MaxEmbankmentWidth, xz, ground, false));

        /// <summary>
        /// Grades a road bed (issue #129): as
        /// <see cref="GradeCorridor(TerrainMap, float3[], bool[], float, float, TerraformContext, double, bool)"/>
        /// for a road <paramref name="halfWidth"/> metres either side of its
        /// centre line. Layer 1 stays flat half a cell beyond the kerbs (so the
        /// ground between its samples never rises over the pavement); the
        /// detail layer, at <see cref="GradingSpacing"/>, only half a detail
        /// sample beyond them, so its cuttings and embankments start at the kerb. <paramref name="depths"/>, when given, is how
        /// deep the structure is at each path point (#1765) instead of <paramref name="structureDepth"/> all along.
        /// Past its ends it leaves the <paramref name="hills"/> over tunnel mouths alone (#1763).
        /// </summary>
        public static TerraformResult GradeRoadBed(TerrainMap map, float3[] path, bool[] onStructure, float structureDepth,
            float halfWidth, TerraformContext context, double budget = double.PositiveInfinity, bool apply = true, bool walls = false, float[] depths = null, HillOverMouth[] hills = null)
        {
            int spacing = GradingSpacing(map);
            float coarseFlat = halfWidth + map.Definition.CellSize * 0.5f;
            float detailFlat = spacing > 0 ? halfWidth + TerrainDetail.Metres(spacing) * 0.5f : coarseFlat;
            // Past the road's ends the bed does not go on flat, so it leaves the next piece's bed alone (#1207, CorridorShape).
            return Corridor(map, path, onStructure, structureDepth, coarseFlat, detailFlat, context, budget, apply, walls, kerb: halfWidth, ends: true, depths: depths, hills: hills);
        }

        /// <summary>
        /// The ground <see cref="GradeRoadBed"/> leaves along a path on the ground, by the point and its height now, changing
        /// nothing: for a look at what the cuttings of works would take away (#1763). <paramref name="reach"/>: how far to each side
        /// of the path it moves any.
        /// </summary>
        public static Func<float2, float, float> RoadBedGround(TerrainMap map, float3[] path, float halfWidth, bool walls, out float reach)
        {
            float flat = RoadBedFlat(map, halfWidth), most = flat + MaxEmbankmentWidth;
            reach = most;
            return (xz, ground) => CorridorHeight(path, null, 0f, flat, most, xz, ground, walls, null, ends: true);
        }

        /// <summary>Half the width <see cref="GradeRoadBed"/> leaves flat for a road <paramref name="halfWidth"/> metres either side of its centre line, metres.</summary>
        public static float RoadBedFlat(TerrainMap map, float halfWidth)
        {
            int spacing = GradingSpacing(map);
            return halfWidth + (spacing > 0 ? TerrainDetail.Metres(spacing) : map.Definition.CellSize) * 0.5f;
        }

        /// <summary>
        /// The height a corridor grades the ground at, or <paramref name="ground"/>
        /// beyond its reach. With <paramref name="walls"/> (issue #571) the
        /// road's cuttings and embankments stand on retaining walls instead of
        /// slopes: the ground is the road's level across the flat strip and left
        /// as it is beyond, a step the wall holds (up to
        /// <see cref="Waterworks.MaxStepWallM"/>; a higher step keeps its slope).
        /// </summary>
        static float CorridorHeight(float3[] path, bool[] onStructure, float structureDepth, float flatHalfWidth, float reach,
            float2 xz, float ground, bool walls, List<int> candidates = null, bool ends = false, float[] depths = null, HillOverMouth[] hills = null)
        {
            float best = float.MaxValue, level = 0f, past = 0f, across = 0f;
            bool structure = false;
            int count = candidates?.Count ?? path.Length - 1;
            for (int c = 0; c < count; c++)
            {
                int k = (candidates != null ? candidates[c] : c) + 1;
                float dist = CorridorShape.Locate(xz.x, xz.y, path[k - 1].x, path[k - 1].z, path[k].x, path[k].z,
                    ends && k == 1, ends && k == path.Length - 1, out float t, out float beyond, out float side);
                if (dist < best)
                {
                    best = dist;
                    past = beyond;
                    across = side;
                    level = math.lerp(path[k - 1].y, path[k].y, t);
                    structure = onStructure != null && (onStructure[k - 1] || onStructure[k]);
                    if (depths != null) structureDepth = math.lerp(depths[k - 1], depths[k], t);
                }
            }

            if (best > reach || (past > 0f && HillOverMouth.Holds(hills, xz.x, xz.y)))
            {
                return ground;
            }

            if (walls && !structure && math.abs(ground - level) <= Waterworks.MaxStepWallM)
            {
                return CorridorShape.OnBed(best, past, flatHalfWidth) ? level : ground;
            }

            float slack = CorridorShape.Slack(best, across, past, flatHalfWidth);
            return CorridorShape.Height(ground, level, slack, structure, structureDepth);
        }

        static TerraformResult Corridor(TerrainMap map, float3[] path, bool[] onStructure, float structureDepth,
            float flatHalfWidth, float detailFlatHalfWidth, TerraformContext context, double budget, bool apply, bool walls = false, float kerb = 0f, bool ends = false,
            Func<float2, float, float> graded = null, float[] depths = null, HillOverMouth[] hills = null)
        {
            MapDefinition d = map.Definition;
            float cell = d.CellSize;
            float reach = flatHalfWidth + MaxEmbankmentWidth;

            float2 min = new float2(float.MaxValue), max = new float2(float.MinValue);
            foreach (float3 p in path)
            {
                min = math.min(min, p.xz);
                max = math.max(max, p.xz);
            }

            int2 lo = math.max((int2)math.floor((min - reach - d.Min) / cell), 0);
            int2 hi = math.min((int2)math.ceil((max + reach - d.Min) / cell), new int2(d.SamplesX - 1, d.SamplesZ - 1));
            if (math.any(hi < lo) || path.Length < 2)
            {
                return default;
            }

            var changes = new List<(int i, int j, float delta)>();
            double volume = 0.0, fill = 0.0;
            for (int j = lo.y; j <= hi.y; j++)
            {
                for (int i = lo.x; i <= hi.x; i++)
                {
                    float2 xz = d.Min + new float2(i, j) * cell;
                    float delta = map.Delta(i, j);
                    float ground = map.BaseSample(0, i, j) + delta;
                    if (graded != null) ground = graded(xz, ground); // #1709: measured as if another grading were done already
                    float target = CorridorHeight(path, onStructure, structureDepth, flatHalfWidth, reach, xz, ground, walls, null, ends, depths, hills);
                    if (math.abs(target - ground) < 0.01f)
                    {
                        continue;
                    }

                    changes.Add((i, j, delta + target - ground));
                    volume += math.abs(target - ground) * cell * cell;
                    if (target > ground) fill += (target - ground) * cell * cell;
                }
            }

            // The detail layer: the same corridor, sample by sample, from the ground as it is now.
            int spacing = GradingSpacing(map);
            float detailReach = detailFlatHalfWidth + MaxEmbankmentWidth;
            HashSet<long> coarseChanged = null;
            if (changes.Count > 0)
            {
                coarseChanged = new HashSet<long>();
                foreach ((int i, int j, float _) in changes) coarseChanged.Add(CellKey(i, j));
            }

            long detailClock = ImportPhases.Start();
            List<DetailTarget> fine = spacing > 0
                ? CorridorDetail(map, path, onStructure, structureDepth, detailFlatHalfWidth, detailReach, math.max(reach, detailReach) + cell * 1.5f, spacing, walls, coarseChanged, kerb, ends, graded, depths, hills)
                : null;
            ImportPhases.Stop("grading: detail samples worked out", detailClock);
            if (fine != null)
            {
                // The detail is the earth that really moves; layer 1 is its coarse outline.
                Measure(fine, out volume, out fill);
            }

            var result = new TerraformResult { Volume = volume, Cost = Price(volume, context), Cut = volume - fill, Fill = fill };
            if (!apply || result.Cost > budget || (changes.Count == 0 && volume <= 0.0))
            {
                return result;
            }

            long writeClock = ImportPhases.Start();
            GroundRecord record = map.Recording;   // #1536: what a platform's cutting changed, for its undo
            if (record != null) map.LookBefore(record, new float4(d.Min + (float2)lo * cell, d.Min + (float2)hi * cell));
            foreach ((int i, int j, float delta) in changes)
            {
                record?.NoteCoarse(i, j, map.Delta(i, j), delta);
                map.SetDelta(i, j, delta);
            }

            float4 area = new float4(d.Min + (float2)lo * cell, d.Min + (float2)hi * cell);
            if (fine != null)
            {
                area = Union(area, ApplyDetail(map, fine));
            }

            map.CommitDeltas(area);
            record?.NoteCells(map);
            ImportPhases.Stop("grading: ground written and committed", writeClock);
            result.Applied = true;
            return result;
        }

        /// <summary>
        /// Whether a road's grading leaves out the map's cells it cannot change (issue #1100, <see cref="QuietCell"/>);
        /// the ground comes out the same either way, so tests turn it off to compare.
        /// </summary>
        public static bool QuietCells = true;

        static long CellKey(int i, int j) => ((long)i << 32) | (uint)j;

        /// <summary>
        /// Whether no detail sample of the map's cell (i, j) can be written by a corridor (issue #1100): the ground there
        /// is layers 0 + 1 between its four corners' heights plus the detail's residuals, within the range of the detail
        /// tiles over it; none of those corners is in <paramref name="coarseChanged"/>, so the ground under it does not
        /// move (a sample whose target is its ground is written only then, pinned); and the cell
        /// is far enough from the path that <see cref="CorridorHeight"/> gives back the ground itself, whatever the
        /// path's level and whichever of its pieces is nearest. Such a sample's target is its ground, so it moves no earth
        /// and is not written: leaving it out changes nothing. Every bound is taken with a margin far above rounding.
        /// </summary>
        static bool QuietCell(TerrainMap map, int i, int j, float3[] path, bool anyStructure, float structureDepth,
            float flatHalfWidth, float reach, float pathLow, float pathHigh, bool walls, HashSet<long> coarseChanged)
        {
            const float margin = 0.02f;
            MapDefinition d = map.Definition;
            float cell = d.CellSize;
            int lastX = d.SamplesX - 1, lastZ = d.SamplesZ - 1;
            int i0 = math.clamp(i, 0, lastX), i1 = math.clamp(i + 1, 0, lastX), j0 = math.clamp(j, 0, lastZ), j1 = math.clamp(j + 1, 0, lastZ);
            if (coarseChanged != null &&
                (coarseChanged.Contains(CellKey(i0, j0)) || coarseChanged.Contains(CellKey(i1, j0)) ||
                 coarseChanged.Contains(CellKey(i0, j1)) || coarseChanged.Contains(CellKey(i1, j1))))
            {
                return false;
            }

            float2 low = d.Min + new float2(i, j) * cell, high = low + cell;

            // The nearest any point of the cell comes to the path.
            float2 centre = (low + high) * 0.5f;
            float nearest = float.MaxValue;
            for (int k = 1; k < path.Length; k++)
            {
                float2 a = path[k - 1].xz, ab = path[k].xz - a;
                float t = math.saturate(math.dot(centre - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
                nearest = math.min(nearest, math.distance(centre, a + ab * t));
            }

            nearest -= cell * 0.70711f + margin;
            if (nearest > reach)
            {
                return true;
            }

            if (walls && nearest <= flatHalfWidth)
            {
                return false;
            }

            // The ground in the cell: layers 0 + 1 between its corners, and the detail's residuals over it (a little beyond).
            float h00 = map.Sample(0, i0, j0), h10 = map.Sample(0, i1, j0), h01 = map.Sample(0, i0, j1), h11 = map.Sample(0, i1, j1);
            map.Detail.ResidualRangeIn(low.x - 0.5f, low.y - 0.5f, high.x + 0.5f, high.y + 0.5f, out float residualLow, out float residualHigh);
            float groundLow = math.min(math.min(h00, h10), math.min(h01, h11)) + residualLow - margin;
            float groundHigh = math.max(math.max(h00, h10), math.max(h01, h11)) + residualHigh + margin;
            float slack = math.max(0f, nearest - flatHalfWidth) * EmbankmentSlope;
            if (groundLow < pathHigh - slack || groundHigh > pathLow + slack)
            {
                return false;
            }

            return !anyStructure || groundHigh <= pathLow - structureDepth + slack;
        }

        /// <summary>
        /// One detail sample a grading writes: where it is (its grid in
        /// half-metres and index there, <see cref="DetailPoint"/>), the ground
        /// it stands for, the height it goes to, and the ground and the coarse
        /// surface under it before.
        /// </summary>
        struct DetailTarget
        {
            public int Grid, Sx, Sz, Spacing;
            public int CellX, CellZ;
            public float Footprint;
            public float Target, Before, CoarseBefore;
        }

        /// <summary>
        /// The detail samples within <paramref name="pin"/> metres of a
        /// corridor's path, each once, with the height the corridor grades it
        /// to; samples beyond its reach keep the ground they have (they are
        /// pinned there, so the coarse change under them does not show through).
        /// The 8 m cells visited are the merged spans of the path pieces' boxes,
        /// row by row, so a long diagonal road does not walk its whole bounding
        /// box; each at <paramref name="spacing"/> or its block's finer one
        /// (issue #1084), and at 0.5 m along a <paramref name="kerb"/> that
        /// stands a step off the ground beside it (issue #1083, <see cref="KerbCell"/>).
        /// </summary>
        static List<DetailTarget> CorridorDetail(TerrainMap map, float3[] path, bool[] onStructure, float structureDepth,
            float flatHalfWidth, float reach, float pin, int spacing, bool walls = false, HashSet<long> coarseChanged = null, float kerb = 0f, bool ends = false,
            Func<float2, float, float> graded = null, float[] depths = null, HillOverMouth[] hills = null)
        {
            TerrainDetail detail = map.Detail;
            int pieces = path.Length - 1;
            var boxMin = new float2[pieces];
            var boxMax = new float2[pieces];
            float2 min = new float2(float.MaxValue), max = new float2(float.MinValue);
            for (int k = 0; k < pieces; k++)
            {
                boxMin[k] = math.min(path[k].xz, path[k + 1].xz) - pin;
                boxMax[k] = math.max(path[k].xz, path[k + 1].xz) + pin;
                min = math.min(min, boxMin[k]);
                max = math.max(max, boxMax[k]);
            }

            var targets = new List<DetailTarget>();
            float cellMetres = TerrainDetail.Metres(TerrainDetail.CellHalves);
            var pieceSpans = new List<(int first, int last)>();
            void Rows(int cj, List<(int first, int last)> spans)
            {
                float z0 = detail.MinZ + cj * cellMetres, z1 = z0 + cellMetres;
                pieceSpans.Clear();
                for (int k = 0; k < pieces; k++)
                {
                    if (z1 < boxMin[k].y || z0 > boxMax[k].y) continue;
                    pieceSpans.Add(((int)math.floor((boxMin[k].x - detail.MinX) / cellMetres), (int)math.floor((boxMax[k].x - detail.MinX) / cellMetres)));
                }

                pieceSpans.Sort((u, v) => u.first != v.first ? u.first.CompareTo(v.first) : u.last.CompareTo(v.last));
                foreach ((int first, int last) in pieceSpans)
                {
                    if (spans.Count > 0 && first <= spans[spans.Count - 1].last + 1)
                    {
                        (int a, int b) = spans[spans.Count - 1];
                        spans[spans.Count - 1] = (a, math.max(b, last));
                    }
                    else
                    {
                        spans.Add((first, last));
                    }
                }
            }

            Func<float, float, int> finer = null;
            if (kerb > 0f) finer = (x, z) => KerbCell(map, path, onStructure, kerb, new float2(x, z) + cellMetres * 0.5f, cellMetres) ? TerrainDetail.HalfMetre : 0;
            var points = new List<DetailPoint>();
            detail.Plan(min.x, min.y, max.x, max.y, spacing, points.Add, finer, Rows);

            // Whole cells of the map whose samples the corridor leaves as they are (issue #1100, QuietCell), asked once each.
            MapDefinition d = map.Definition;
            var quiet = new Dictionary<long, bool>();
            bool anyStructure = false;
            float pathLow = float.MaxValue, pathHigh = float.MinValue;
            for (int k = 0; k < path.Length; k++)
            {
                anyStructure |= onStructure != null && onStructure[k];
                pathLow = math.min(pathLow, path[k].y);
                pathHigh = math.max(pathHigh, path[k].y);
            }

            float deepest = structureDepth;
            for (int k = 0; depths != null && k < depths.Length; k++) deepest = math.max(deepest, depths[k]);
            var near = new List<int>();
            foreach (DetailPoint point in points)
            {
                float2 p = map.DetailSamplePosition(point.Grid, point.Sx, point.Sz);
                if (QuietCells && math.all(p >= d.Min) && math.all(p <= d.Max))
                {
                    // As TerrainMap.CoarseHeightAt finds the cell under the sample.
                    float2 g = (d.Clamp(p) - d.Min) / d.CellSize;
                    int ci = (int)math.floor(g.x), cj = (int)math.floor(g.y);
                    long key = CellKey(ci, cj);
                    if (!quiet.TryGetValue(key, out bool still))
                    {
                        still = QuietCell(map, ci, cj, path, anyStructure, deepest, flatHalfWidth, reach, pathLow, pathHigh, walls, coarseChanged);
                        quiet.Add(key, still);
                    }

                    if (still) continue;
                }

                near.Clear();
                for (int k = 0; k < pieces; k++)
                {
                    if (p.x >= boxMin[k].x && p.x <= boxMax[k].x && p.y >= boxMin[k].y && p.y <= boxMax[k].y) near.Add(k);
                }

                if (near.Count == 0) continue; // beyond every piece's pin: left as it is
                float coarse = map.CoarseHeightAt(p);
                float before = map.HeightOver(p, coarse); // map.HeightAt(p), the coarse ground read once
                if (graded != null) before = graded(p, before);
                float target = CorridorHeight(path, onStructure, structureDepth, flatHalfWidth, reach, p, before, walls, near, ends, depths, hills);
                targets.Add(new DetailTarget { Grid = point.Grid, Sx = point.Sx, Sz = point.Sz, Spacing = point.Spacing, Footprint = point.Footprint, Target = target, Before = before, CoarseBefore = coarse, CellX = point.CellX, CellZ = point.CellZ });
            }

            return TerrainDetail.CoarseFirst(targets, t => t.Grid);
        }

        /// <summary>
        /// Whether an 8 m cell (its centre and side) holds a stretch of kerb
        /// that wants 0.5 m detail (issue #1083): the road's edge passes through
        /// or near it, off a viaduct, and the ground just beyond the kerb stands
        /// at least <see cref="EdgeStep"/> above or below the road there.
        /// </summary>
        static bool KerbCell(TerrainMap map, float3[] path, bool[] onStructure, float kerb, float2 centre, float side)
        {
            float best = float.MaxValue, level = 0f;
            float2 foot = centre;
            bool structure = false;
            for (int k = 1; k < path.Length; k++)
            {
                float2 a = path[k - 1].xz, ab = path[k].xz - a;
                float t = math.saturate(math.dot(centre - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
                float2 q = a + ab * t;
                float dist = math.distance(centre, q);
                if (dist < best)
                {
                    best = dist;
                    foot = q;
                    level = math.lerp(path[k - 1].y, path[k].y, t);
                    structure = onStructure != null && (onStructure[k - 1] || onStructure[k]);
                }
            }

            if (structure || best < 1e-3f) return false;
            float2 across = (centre - foot) / best;
            // The cell reaches half its side along the road's normal, more when the road runs diagonally across it.
            if (math.abs(best - kerb) > (math.abs(across.x) + math.abs(across.y)) * side * 0.5f + EdgeBand) return false;
            float2 beyond = foot + across * (kerb + EdgeBand);
            return math.abs(map.HeightAt(beyond) - level) >= EdgeStep;
        }

        /// <summary>Earth a detail grading moves (|change| x the ground each sample stands for), and how much of it is fill.</summary>
        static void Measure(List<DetailTarget> targets, out double volume, out double fill)
        {
            volume = 0.0;
            fill = 0.0;
            foreach (DetailTarget t in targets)
            {
                float change = t.Target - t.Before;
                if (!(math.abs(change) >= 0.001f)) continue;
                volume += math.abs(change) * t.Footprint;
                if (change > 0f) fill += change * t.Footprint;
            }
        }

        /// <summary>
        /// Writes a grading's detail samples, after its layer-1 changes: those
        /// that move, and those whose coarse ground moved under them (pinned
        /// back to where they were). Returns the area written (min.xy, max.xy).
        /// </summary>
        static float4 ApplyDetail(TerrainMap map, List<DetailTarget> targets)
        {
            var area = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);

            // Each block that gets a sample first goes to the spacing the plan chose for its cell, while it
            // still reads as it did, so a sample on a coarse grid never leaves its block coarser than the
            // grading asked and the samples nobody writes stay the ground they were.
            foreach (DetailTarget t in targets)
            {
                float2 p = map.DetailSamplePosition(t.Grid, t.Sx, t.Sz);
                if (!(math.abs(t.Target - t.Before) >= 0.001f) && map.CoarseHeightAt(p) == t.CoarseBefore) continue;
                if (t.Spacing > 0)
                {
                    float2 inCell = CellCentre(map.Detail, t.CellX, t.CellZ);
                    map.Detail.RefineAt(inCell.x, inCell.y, t.Spacing);
                }
            }

            foreach (DetailTarget t in targets)
            {
                float2 p = map.DetailSamplePosition(t.Grid, t.Sx, t.Sz);
                if (!(math.abs(t.Target - t.Before) >= 0.001f) && map.CoarseHeightAt(p) == t.CoarseBefore) continue;
                map.SetDetailHeight(t.Grid, t.Sx, t.Sz, math.abs(t.Target - t.Before) >= 0.001f ? t.Target : t.Before);
                area = Union(area, new float4(p, p));
            }

            return area;
        }

        /// <summary>
        /// A point inside the planning cell whose minimum corner is (<paramref name="cellX"/>, <paramref name="cellZ"/>)
        /// half-metres from the map's corner (issue #1121). A sample on the edge between two cells is planned in one
        /// of them; asking for the block under the sample itself would find the other cell's block, and refine it to
        /// a spacing its own samples are not written at (the saw-tooth edge of the ground beside a graded road or railway).
        /// </summary>
        static float2 CellCentre(TerrainDetail detail, int cellX, int cellZ) =>
            new float2(detail.MinX + (cellX + TerrainDetail.CellHalves * 0.5f) * 0.5f, detail.MinZ + (cellZ + TerrainDetail.CellHalves * 0.5f) * 0.5f);

        static float4 Union(float4 a, float4 b) => new float4(math.min(a.xy, b.xy), math.max(a.zw, b.zw));

        /// <summary>
        /// Grades a building pad into the ground (issue #262): the ground
        /// inside <paramref name="plot"/> moves towards
        /// <paramref name="groundLevel"/> under the footprint, with 1:1.5
        /// batters back to the natural ground around it, as
        /// <see cref="Zoning.SlopedSite.PadHeight"/> says. Nothing outside the
        /// plot changes. Written to layer 1 (its samples inside the plot) and,
        /// at <see cref="GradingSpacing"/>, to the detail layer (issue #129),
        /// which keeps the plinth's edges sharp and pins the ground around the
        /// plot where layer 1's change would show through; priced like any
        /// terraforming, by the detail where there is some. With
        /// <paramref name="walls"/> (issue #571) the cut is level to the plot's
        /// edge, where retaining walls hold the step, instead of battered.
        /// </summary>
        public static TerraformResult GradePad(TerrainMap map, in Zoning.Rect2 plot, in Zoning.Rect2 footprint, float groundLevel,
            TerraformContext context, double budget = double.PositiveInfinity, bool apply = true, bool walls = false)
        {
            Zoning.Rect2 lot = plot, shape = footprint;
            float side = TerrainDetail.Metres(TerrainDetail.CellHalves);
            // 0.5 m along a plinth's edge that stands a step off the ground.
            return GradeArea(map, plot.Bounds(), (p, ground) => PadHeight(lot, shape, groundLevel, p, ground, walls), context, budget, apply,
                (x, z) => PlinthCell(map, shape, groundLevel, new float2(x, z) + side * 0.5f, side) ? TerrainDetail.HalfMetre : 0);
        }

        /// <summary>
        /// Grades the ground inside <paramref name="bounds"/> (world min.xy, max.xy) to
        /// <paramref name="shape"/>(position, current height), which returns the current height where the ground stays as
        /// it is: a building's pad (<see cref="GradePad"/>) or a blueprint's ground (#1656). Written to layer 1 (its
        /// samples inside the bounds) and, at <see cref="GradingSpacing"/>, to the detail layer, which keeps edges sharp
        /// and pins the ground around where layer 1's change would show through; finer in the cells where
        /// <paramref name="finer"/>(min x, min z) names a spacing. In one go, past the brushes' step, and priced like any
        /// terraforming, by the detail where there is some. Nothing is done for more than <see cref="MaxSamples"/>.
        /// </summary>
        public static TerraformResult GradeArea(TerrainMap map, float4 bounds, Func<float2, float, float> shape,
            TerraformContext context, double budget = double.PositiveInfinity, bool apply = true, Func<float, float, int> finer = null)
        {
            if (!math.all(math.isfinite(bounds))) return default;
            float4 inside = new float4(math.max(bounds.xy, map.Definition.Min), math.min(bounds.zw, map.Definition.Max));
            if (math.any(inside.zw < inside.xy)) return default;
            float finest = TerrainDetail.Metres(GradingDetailSpacing);
            if ((double)(inside.z - inside.x) * (inside.w - inside.y) / (finest * finest) > MaxSamples) return default; // issue #1076

            MapDefinition d = map.Definition;
            float cell = d.CellSize;
            int2 lo = math.max((int2)math.ceil((bounds.xy - d.Min) / cell), 0);
            int2 hi = math.min((int2)math.floor((bounds.zw - d.Min) / cell), new int2(d.SamplesX - 1, d.SamplesZ - 1));

            var changes = new List<(int i, int j, float delta)>();
            double volume = 0.0, fill = 0.0;
            for (int j = lo.y; j <= hi.y; j++)
            {
                for (int i = lo.x; i <= hi.x; i++)
                {
                    float2 xz = d.Min + new float2(i, j) * cell;
                    float delta = map.Delta(i, j);
                    float ground = map.BaseSample(0, i, j) + delta;
                    float graded = shape(xz, ground);
                    if (math.abs(graded - ground) < 0.01f) continue;
                    changes.Add((i, j, delta + graded - ground));
                    volume += math.abs(graded - ground) * cell * cell;
                    if (graded > ground) fill += (graded - ground) * cell * cell;
                }
            }

            // The detail layer: the area and a cell around it (where layer 1's change reaches), at 2 m,
            // finer where a block already is and where the caller asks for it.
            int spacing = GradingSpacing(map);
            List<DetailTarget> fine = null;
            if (spacing > 0)
            {
                float4 pin = new float4(bounds.xy - cell, bounds.zw + cell);
                fine = new List<DetailTarget>();
                map.Detail.Plan(pin.x, pin.y, pin.z, pin.w, spacing, point =>
                {
                    float2 p = map.DetailSamplePosition(point.Grid, point.Sx, point.Sz);
                    float before = map.HeightAt(p);
                    fine.Add(new DetailTarget
                    {
                        Grid = point.Grid, Sx = point.Sx, Sz = point.Sz, Spacing = point.Spacing, Footprint = point.Footprint, CellX = point.CellX, CellZ = point.CellZ, Before = before, CoarseBefore = map.CoarseHeightAt(p),
                        Target = shape(p, before),
                    });
                }, finer);
                fine = TerrainDetail.CoarseFirst(fine, t => t.Grid);

                Measure(fine, out volume, out fill);
            }

            var result = new TerraformResult { Volume = volume, Cost = Price(volume, context), Cut = volume - fill, Fill = fill };
            if (!apply || result.Cost > budget || (changes.Count == 0 && volume <= 0.0))
            {
                return result;
            }

            foreach ((int i, int j, float delta) in changes)
            {
                map.SetDelta(i, j, delta);
            }

            float4 area = new float4(d.Min + (float2)lo * cell, d.Min + (float2)hi * cell);
            if (fine != null)
            {
                area = Union(area, ApplyDetail(map, fine));
            }

            map.CommitDeltas(area);
            result.Applied = true;
            return result;
        }

        /// <summary>
        /// Whether an 8 m cell (its centre and side) holds a stretch of a
        /// building's plinth edge that wants 0.5 m detail (issue #1083): the
        /// footprint's outline passes through or near it, and the ground
        /// there stands at least <see cref="EdgeStep"/> off the pad's level.
        /// </summary>
        static bool PlinthCell(TerrainMap map, in Zoning.Rect2 footprint, float groundLevel, float2 centre, float side)
        {
            float2 local = centre - footprint.Centre;
            float2 off = math.abs(new float2(math.dot(local, footprint.Right), math.dot(local, footprint.Forward))) - footprint.HalfSize;
            float signed = math.length(math.max(off, 0f)) + math.min(math.max(off.x, off.y), 0f);
            float2 normal = off.x > off.y ? footprint.Right : footprint.Forward; // across the nearest side
            if (math.abs(signed) > (math.abs(normal.x) + math.abs(normal.y)) * side * 0.5f + EdgeBand) return false;
            return math.abs(map.HeightAt(centre) - groundLevel) >= EdgeStep;
        }

        /// <summary>The height a pad grades the ground at a point: <paramref name="ground"/> outside the plot and on its street edge.</summary>
        public static float PadHeight(in Zoning.Rect2 plot, in Zoning.Rect2 footprint, float groundLevel, float2 xz, float ground, bool walls = false)
        {
            // Keep off the plot's street edge: the road graded that ground already.
            float2 rel = xz - plot.Centre;
            bool inPlot = plot.Contains(xz) && math.dot(rel, plot.Forward) < plot.HalfSize.y - 1f;
            if (!inPlot) return ground;

            float2 local = xz - footprint.Centre;
            float2 off = math.abs(new float2(math.dot(local, footprint.Right), math.dot(local, footprint.Forward))) - footprint.HalfSize;
            float outside = math.length(math.max(off, 0f));
            return Zoning.SlopedSite.PadHeight(ground, groundLevel, outside, true, walls);
        }

        /// <summary>Largest change <see cref="GradeDetail"/> may make to a detail sample, in metres.</summary>
        public const float MaxDetailChange = 50f;

        /// <summary>
        /// Reshapes the ground finer than the map's cells, in the detail layer
        /// (issue #127). Every detail sample of <paramref name="spacing"/>
        /// <em>half-metres</em> (8, 4, 2 or 1: 4 m to 0.5 m, issue #1083,
        /// finer than the map's cells: see <see cref="TerrainDetail.Allows"/>)
        /// inside <paramref name="area"/> (world min.xy, max.xy) goes to
        /// <paramref name="shape"/>(position, current height); return the
        /// current height to leave a sample alone. Where a block of the area
        /// is already finer, its finer spacing is used there (issue #1084), so
        /// no sample of it is skipped. Earth moved is |change| x the ground a
        /// sample stands for, priced like any terraforming. Layer 1 is not
        /// touched: write it first if a coarse change goes with this one.
        /// </summary>
        public static TerraformResult GradeDetail(TerrainMap map, float4 area, int spacing, Func<float2, float, float> shape,
            TerraformContext context, double budget = double.PositiveInfinity, bool apply = true)
        {
            TerrainDetail detail = map.Detail;
            if (!detail.Allows(spacing))
            {
                throw new ArgumentOutOfRangeException(nameof(spacing), spacing, $"Detail is 8, 4, 2 or 1 half-metres and finer than this map's {map.Definition.CellSize} m cells.");
            }

            if (!math.all(math.isfinite(area)))
            {
                return default;
            }

            int finest = detail.FinestSpacingIn(area.x, area.y, area.z, area.w);
            int densest = finest > 0 && finest < spacing ? finest : spacing;
            if (!detail.SampleRange(densest, area.x, area.y, area.z, area.w, out int sx0, out int sz0, out int sx1, out int sz1))
            {
                return default;
            }

            if ((long)(sx1 - sx0 + 1) * (sz1 - sz0 + 1) > MaxSamples)
            {
                return default; // issue #1076: too much work for one command
            }

            var changes = new List<(int grid, int sx, int sz, float height, int spacing, int cellX, int cellZ)>();
            double volume = 0.0, fill = 0.0;
            detail.Plan(area.x, area.y, area.z, area.w, spacing, point =>
            {
                float2 p = map.DetailSamplePosition(point.Grid, point.Sx, point.Sz);
                float ground = map.HeightAt(p);
                float change = math.clamp(shape(p, ground) - ground, -MaxDetailChange, MaxDetailChange);
                if (!(math.abs(change) >= 0.001f)) return; // also skips NaN
                changes.Add((point.Grid, point.Sx, point.Sz, ground + change, point.Spacing, point.CellX, point.CellZ));
                volume += math.abs(change) * point.Footprint;
                if (change > 0f) fill += change * point.Footprint;
            });
            changes = TerrainDetail.CoarseFirst(changes, c => c.grid);

            var result = new TerraformResult { Volume = volume, Cost = Price(volume, context), Cut = volume - fill, Fill = fill };
            if (!apply || result.Cost > budget || changes.Count == 0)
            {
                return result;
            }

            // Blocks first go to the spacing the plan chose for their cell, while they still read as before,
            // so a sample on a coarse grid never leaves its block coarser than asked.
            foreach ((int _, int _, int _, float _, int cellSpacing, int cellX, int cellZ) in changes)
            {
                float2 inCell = CellCentre(detail, cellX, cellZ);
                detail.RefineAt(inCell.x, inCell.y, cellSpacing);
            }

            foreach ((int grid, int sx, int sz, float height, int _, int _, int _) in changes)
            {
                map.SetDetailHeight(grid, sx, sz, height);
            }

            map.CommitDeltas(new float4(map.DetailSamplePosition(densest, sx0, sz0), map.DetailSamplePosition(densest, sx1, sz1)));
            result.Applied = true;
            return result;
        }
    }
}
