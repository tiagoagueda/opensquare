using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Fits a road to the ground: a height profile that follows the terrain
    /// smoothly, meets its junctions at their heights and never climbs more
    /// than <see cref="MaxGrade"/>; then the ground is graded to it through
    /// layer 1 and, at <see cref="Terraformer.GradingSpacing"/>, the detail
    /// layer (issue #129: <see cref="Terraformer.GradeRoadBed"/>), at
    /// terraforming prices.
    /// </summary>
    public static class RoadGrading
    {
        /// <summary>Steepest slope a road is built at (10 %); steeper ground is cut or filled.</summary>
        public const float MaxGrade = 0.10f;

        /// <summary>Distance between profile points, in metres.</summary>
        public const float Step = 4f;

        /// <summary>Profile smoothing reaches this many points each way (about 28 m).</summary>
        const int SmoothRadius = 7;

        /// <summary>The road's centre line with heights, from the start node's height to the end node's.</summary>
        public static float3[] Profile(TerrainMap map, in Bezier3 curve, float startHeight, float endHeight) =>
            Profile(map, curve, startHeight, endHeight, MaxGrade);

        /// <summary>As <see cref="Profile(TerrainMap, in Bezier3, float, float)"/>, never steeper than <paramref name="maxGrade"/>.</summary>
        public static float3[] Profile(TerrainMap map, in Bezier3 curve, float startHeight, float endHeight, float maxGrade)
        {
            float length = curve.Length();
            int n = math.max(2, (int)math.ceil(length / Step)) + 1;
            var points = new float3[n];
            var ground = new float[n];
            for (int k = 0; k < n; k++)
            {
                points[k] = curve.Position(k / (float)(n - 1));
                ground[k] = map.HeightAt(points[k].xz);
            }

            // Smooth the ground so the road does not follow every bump.
            var smooth = new float[n];
            for (int k = 0; k < n; k++)
            {
                float sum = 0f;
                int count = 0;
                for (int m = math.max(0, k - SmoothRadius); m <= math.min(n - 1, k + SmoothRadius); m++)
                {
                    sum += ground[m];
                    count++;
                }

                smooth[k] = sum / count;
            }

            // Bend the ends onto the junction heights.
            float startOffset = startHeight - smooth[0];
            float endOffset = endHeight - smooth[n - 1];
            var height = new float[n];
            for (int k = 0; k < n; k++)
            {
                height[k] = smooth[k] + math.lerp(startOffset, endOffset, k / (float)(n - 1));
            }

            // Limit the grade, keeping both ends where the junctions are: over the distance on the map, as it is measured (#1293).
            height[0] = startHeight;
            height[n - 1] = endHeight;
            var run = new float[n - 1];
            for (int k = 0; k + 1 < n; k++) run[k] = math.distance(points[k].xz, points[k + 1].xz);
            GradeRun.Limit(height, run, maxGrade);
            for (int k = 0; k < n; k++)
            {
                points[k].y = height[k];
            }

            return points;
        }

        /// <summary>
        /// The centre line of a constant-slope road: heights rise evenly along the
        /// curve from <paramref name="startHeight"/> to <paramref name="endHeight"/>,
        /// whatever the ground does. Sampled like <see cref="Profile(TerrainMap, in Bezier3, float, float)"/>.
        /// </summary>
        public static float3[] ConstantProfile(in Bezier3 curve, float startHeight, float endHeight)
        {
            float length = curve.Length();
            int n = math.max(2, (int)math.ceil(length / Step)) + 1;
            var points = new float3[n];
            for (int k = 0; k < n; k++)
            {
                float t = k / (float)(n - 1);
                points[k] = curve.Position(t);
                points[k].y = math.lerp(startHeight, endHeight, t);
            }

            return points;
        }

        /// <summary>The profile of a segment as built: its curve's own heights.</summary>
        public static float3[] CurveProfile(in Bezier3 curve)
        {
            float length = curve.Length();
            int n = math.max(2, (int)math.ceil(length / Step)) + 1;
            var points = new float3[n];
            for (int k = 0; k < n; k++)
            {
                points[k] = curve.Position(k / (float)(n - 1));
            }

            return points;
        }

        /// <summary>Which profile points an elevated road carries on a viaduct: those high enough above the ground.</summary>
        public static bool[] OnStructure(TerrainMap map, float3[] profile)
        {
            var result = new bool[profile.Length];
            for (int k = 0; k < profile.Length; k++)
            {
                result[k] = profile[k].y - map.HeightAt(profile[k].xz) >= RoadEngineering.ViaductFrom;
            }

            return result;
        }

        /// <summary>Half the thickness of an abutment, metres (as <c>RoadMeshBuilder.AddAbutment</c> draws it).</summary>
        public const float AbutmentHalf = 1.5f;

        /// <summary>
        /// A profile whose bank runs up to the back of each abutment (#1765). The step a bridge starts or ends in is a
        /// structure's from end to end otherwise, and the ground would fall away a whole step (4 m) behind the wall. Points on
        /// structures stay flagged; without any, the profile is given back as it is.
        /// </summary>
        public static void BankToAbutments(ref float3[] profile, ref bool[] onStructure, ref bool[] inTunnel)
        {
            if (onStructure == null || System.Array.IndexOf(onStructure, true) < 0 || System.Array.IndexOf(onStructure, false) < 0) return;
            var points = new List<float3>(profile.Length + 4);
            var structure = new List<bool>(profile.Length + 4);
            List<bool> tunnel = inTunnel != null ? new List<bool>(profile.Length + 4) : null;
            for (int k = 0; k < profile.Length; k++)
            {
                if (k > 0 && onStructure[k] != onStructure[k - 1])
                {
                    int wall = onStructure[k] ? k : k - 1, bank = onStructure[k] ? k - 1 : k;
                    float step = math.distance(profile[wall].xz, profile[bank].xz);
                    if (step > AbutmentHalf + 0.5f)
                    {
                        points.Add(math.lerp(profile[wall], profile[bank], AbutmentHalf / step));
                        structure.Add(false);
                        tunnel?.Add(inTunnel[bank]);
                    }
                }

                points.Add(profile[k]);
                structure.Add(onStructure[k]);
                tunnel?.Add(inTunnel[k]);
            }

            profile = points.ToArray();
            onStructure = structure.ToArray();
            if (tunnel != null) inTunnel = tunnel.ToArray();
        }

        /// <summary>
        /// Ends a road's bank at the bridge that starts where the road does (<paramref name="atStart"/>, <paramref name="atEnd"/>;
        /// #1765): the ground past that end is under the bridge's deck, so it is only cut clear of it, never filled. Else the bank
        /// would run out over what the bridge passes over. Nothing changes at an end already on a structure of the road's own.
        /// </summary>
        public static void StopAtBridges(ref float3[] profile, ref bool[] onStructure, ref bool[] inTunnel, ref float[] depths, bool atStart, bool atEnd)
        {
            int n = profile.Length;
            if (n < 2) return;
            atStart &= onStructure == null || !onStructure[0];
            atEnd &= onStructure == null || !onStructure[n - 1];
            if (!atStart && !atEnd) return;
            float thin = Core.Roads.Bridges.BridgeRules.Current.ThinnestDeck();
            var points = new List<float3>(n + 2);
            var structure = new List<bool>(n + 2);
            List<bool> tunnel = inTunnel != null ? new List<bool>(n + 2) : null;
            List<float> deep = depths != null ? new List<float>(n + 2) : null;
            void Past(float3 end, float3 inside)
            {
                float2 on = end.xz + math.normalizesafe(end.xz - inside.xz);
                points.Add(new float3(on.x, end.y, on.y));
                structure.Add(true);
                tunnel?.Add(false);
                deep?.Add(thin);
            }

            if (atStart) Past(profile[0], profile[1]);
            for (int k = 0; k < n; k++)
            {
                points.Add(profile[k]);
                structure.Add(onStructure != null && onStructure[k]);
                tunnel?.Add(inTunnel[k]);
                deep?.Add(depths[k]);
            }

            if (atEnd) Past(profile[n - 1], profile[n - 2]);
            profile = points.ToArray();
            onStructure = structure.ToArray();
            if (tunnel != null) inTunnel = tunnel.ToArray();
            if (deep != null) depths = deep.ToArray();
        }

        /// <summary>
        /// How deep the bridges of a road are under its surface at each point of a profile (#1765): each span's own depth
        /// (<see cref="Core.Roads.Bridges.OverheadClearance.DepthUnder(in Core.Roads.Bridges.BridgeSpan, float, Core.Roads.Bridges.BridgeRules)"/>),
        /// so the ground is cut clear of a deep girder; of an arch under the deck only its crown's, as it springs from the ground.
        /// A plain deck's elsewhere. <paramref name="spans"/> are in metres along the profile.
        /// </summary>
        public static float[] StructureDepths(float3[] profile, IEnumerable<Core.Roads.Bridges.BridgeSpan> spans)
        {
            Core.Roads.Bridges.BridgeRules rules = Core.Roads.Bridges.BridgeRules.Current;
            float[] along = new BridgePath(profile).Along;
            var depths = new float[profile.Length];
            for (int k = 0; k < depths.Length; k++) depths[k] = RoadEngineering.DeckDepth;
            foreach (Core.Roads.Bridges.BridgeSpan span in spans)
            {
                bool arch = span.Type == Core.Roads.Bridges.BridgeType.Arch && !span.Above;
                for (int k = 0; k < depths.Length; k++)
                {
                    if (along[k] < span.From - 1e-3f || along[k] > span.To + 1e-3f || span.Length <= 0f) continue;
                    depths[k] = math.max(depths[k], arch ? rules.DepthAt(span.Type, span.Length, span.Form)
                        : Core.Roads.Bridges.OverheadClearance.DepthUnder(span, (along[k] - span.From) / span.Length, rules));
                }
            }

            return depths;
        }

        /// <summary>Steepest grade between neighbouring profile points, as a fraction.</summary>
        public static float SteepestGrade(float3[] profile)
        {
            float steepest = 0f;
            for (int k = 1; k < profile.Length; k++)
            {
                float run = math.distance(profile[k].xz, profile[k - 1].xz);
                if (run > 1e-3f)
                {
                    steepest = math.max(steepest, math.abs(profile[k].y - profile[k - 1].y) / run);
                }
            }

            return steepest;
        }

        /// <summary>What a road along a profile costs to carry on structures.</summary>
        public struct StructureResult
        {
            /// <summary>Length of viaduct, in metres.</summary>
            public double Length;

            /// <summary>Its price in the context it was asked in.</summary>
            public double Cost;

            /// <summary>What building its designed bridges involves (#153); empty for viaducts priced by length only, and for widened decks.</summary>
            public OpenSquare.Core.Roads.Bridges.BridgeQuantities Bridges;

            /// <summary>Of <see cref="Cost"/>, retaining walls: they keep a price of their own for what comes back (#1765).</summary>
            public double Walls;

            public static StructureResult operator +(StructureResult a, StructureResult b) =>
                new StructureResult { Length = a.Length + b.Length, Cost = a.Cost + b.Cost, Bridges = a.Bridges + b.Bridges, Walls = a.Walls + b.Walls };
        }

        /// <summary>Viaduct length and price for the parts of a profile on structures, <paramref name="width"/> metres wide.</summary>
        public static StructureResult Structures(TerrainMap map, float3[] profile, bool[] onStructure, float width, TerraformContext context)
        {
            var result = new StructureResult();
            for (int k = 1; k < profile.Length; k++)
            {
                if (!onStructure[k - 1] && !onStructure[k])
                {
                    continue;
                }

                float run = math.distance(profile[k].xz, profile[k - 1].xz);
                float height = (profile[k].y - map.HeightAt(profile[k].xz) + profile[k - 1].y - map.HeightAt(profile[k - 1].xz)) * 0.5f;
                result.Length += run;
                if (context == TerraformContext.Game)
                {
                    result.Cost += RoadEngineering.ViaductCost(run, width, height);
                }
            }

            return result;
        }

        /// <summary>
        /// Grades the ground along a profile <paramref name="halfWidth"/> each side
        /// of the centre line: cut and fill everywhere, or (with <paramref name="onStructure"/>)
        /// only cuttings under the viaduct parts, down to <paramref name="depths"/> under the road
        /// (<see cref="StructureDepths"/>; null for a plain deck's). The <paramref name="hills"/> over tunnel mouths past its ends stay (#1763).
        /// </summary>
        public static TerraformResult GradeProfile(TerrainMap map, float3[] profile, bool[] onStructure, float halfWidth,
            TerraformContext context, bool apply, bool walls = false, float[] depths = null, HillOverMouth[] hills = null)
        {
            // Cuttings priced by the ground they go through (issue #233), read before it is graded.
            int dig = CuttingDigCostBp(map, profile, onStructure, RoadEngineering.DeckDepth, depths);
            return ByGeology(Terraformer.GradeRoadBed(map, profile, onStructure, RoadEngineering.DeckDepth, halfWidth, context, double.PositiveInfinity, apply, walls, depths, hills), dig);
        }

        /// <summary>
        /// The retaining walls a road graded with walls (issue #571) stands
        /// between, from the ground as it is now (call before grading), priced
        /// and, when <paramref name="apply"/>, built into the waterworks.
        /// Profile points on structures or in tunnels have none. Returns their
        /// cost (nothing in the scenario editor). <paramref name="groundAt"/>, when
        /// given, is the ground the walls hold instead of the map's (a road
        /// narrowed, whose old walls held the ground further out).
        /// </summary>
        public static long RoadWalls(TerrainMap map, float3[] profile, bool[] onStructure, bool[] inTunnel, float halfWidth, TerraformContext context,
            long nowMs, bool apply, ulong roadId = 0, System.Func<float, float, float> groundAt = null)
        {
            groundAt ??= (x, z) => map.HeightAt(new float2(x, z));
            if (map == null || profile == null || profile.Length < 2) return 0;
            long cents = 0;
            int start = -1;
            for (int k = 0; k <= profile.Length; k++)
            {
                bool open = k < profile.Length && (onStructure == null || !onStructure[k]) && (inTunnel == null || !inTunnel[k]);
                if (open && start < 0) start = k;
                if (open || start < 0) continue;
                int n = k - start;
                if (n >= 2)
                {
                    var xs = new float[n];
                    var zs = new float[n];
                    var ys = new float[n];
                    for (int m = 0; m < n; m++)
                    {
                        xs[m] = profile[start + m].x;
                        zs[m] = profile[start + m].z;
                        ys[m] = profile[start + m].y;
                    }

                    cents += OpenSquare.Simulation.Utilities.WaterworksSession.RoadWalls(xs, zs, ys, halfWidth,
                        groundAt, nowMs, context == TerraformContext.ScenarioEditor, apply, roadId);
                }

                start = -1;
            }

            return cents;
        }

        /// <summary>
        /// As <see cref="GradeProfile"/>, leaving the ground alone over the parts of
        /// the profile in a tunnel (<paramref name="inTunnel"/>, null for none): each
        /// open run is graded on its own, so the approaches get their cuttings and the
        /// hill stays over the tunnel.
        /// </summary>
        public static TerraformResult GradeOutsideTunnels(TerrainMap map, float3[] profile, bool[] onStructure, bool[] inTunnel, float halfWidth,
            TerraformContext context, bool apply, bool walls = false, float[] depths = null, HillOverMouth[] hills = null)
        {
            if (inTunnel == null || System.Array.IndexOf(inTunnel, true) < 0)
            {
                return GradeProfile(map, profile, onStructure, halfWidth, context, apply, walls, depths, hills);
            }

            var total = new TerraformResult();
            int start = -1;
            for (int k = 0; k <= profile.Length; k++)
            {
                bool open = k < profile.Length && !inTunnel[k];
                if (open && start < 0) start = k;
                if (!open && start >= 0)
                {
                    if (k - start >= 2)
                    {
                        float3[] run = new float3[k - start];
                        System.Array.Copy(profile, start, run, 0, run.Length);
                        bool[] structure = null;
                        if (onStructure != null)
                        {
                            structure = new bool[run.Length];
                            System.Array.Copy(onStructure, start, structure, 0, run.Length);
                        }

                        float[] deep = null;
                        if (depths != null)
                        {
                            deep = new float[run.Length];
                            System.Array.Copy(depths, start, deep, 0, run.Length);
                        }

                        TerraformResult r = GradeProfile(map, run, structure, halfWidth, context, apply, walls, deep, hills);
                        total.Volume += r.Volume;
                        total.Cost += r.Cost;
                        total.Cut += r.Cut;
                        total.Fill += r.Fill;
                        total.Applied |= r.Applied;
                    }

                    start = -1;
                }
            }

            return total;
        }

        /// <summary>Grades the ground for one segment of the original 12 m road. Returns what it moved and cost.</summary>
        public static TerraformResult Grade(TerrainMap map, in RoadSegment segment, float startHeight, float endHeight,
            TerraformContext context, out float3[] profile) =>
            Grade(map, segment, RoadSpec.HalfWidth, startHeight, endHeight, context, out profile);

        /// <summary>
        /// Grades the ground for one segment as wide as its cross-section
        /// (<paramref name="halfWidth"/> each side of the centre line). Returns what it moved and cost;
        /// with <paramref name="apply"/> false only what it would (a rebuild's bill, issue #886).
        /// </summary>
        public static TerraformResult Grade(TerrainMap map, in RoadSegment segment, float halfWidth, float startHeight, float endHeight,
            TerraformContext context, out float3[] profile, bool walls = false, bool apply = true, HillOverMouth[] hills = null)
        {
            profile = Profile(map, segment.Curve, startHeight, endHeight);
            int dig = CuttingDigCostBp(map, profile, null, 0f);
            // Flat a little beyond the kerbs, so the ground between samples never rises over the pavement.
            return ByGeology(Terraformer.GradeRoadBed(map, profile, null, 0f, halfWidth, context, double.PositiveInfinity, apply, walls, hills: hills), dig);
        }

        /// <summary>
        /// How hard the ground is to dig in the cuttings along a profile, basis
        /// points of ordinary ground (issue #233, <see cref="OpenSquare.Core.Geology.Trenches.CuttingDigCostBp"/>):
        /// at each point, the ground from the surface down to the road bed (the
        /// deck's underside on structures), weighted by how deep it is cut.
        /// Read before the ground is graded, so preview and build agree. 10 000
        /// with no geology.
        /// </summary>
        public static int CuttingDigCostBp(TerrainMap map, float3[] profile, bool[] onStructure, float structureDepth, float[] depths = null)
        {
            OpenSquare.Core.Geology.GeologyModel geology = OpenSquare.Core.Geology.MapGeology.Current;
            if (geology == null || map == null || profile == null)
            {
                return 10_000;
            }

            var cuts = new (float x, float z, float cut)[profile.Length];
            for (int k = 0; k < profile.Length; k++)
            {
                float bed = profile[k].y - (onStructure != null && onStructure[k] ? depths != null ? depths[k] : structureDepth : 0f);
                cuts[k] = (profile[k].x, profile[k].z, math.max(0f, map.HeightAt(profile[k].xz) - bed));
            }

            return OpenSquare.Core.Geology.Trenches.CuttingDigCostBp(geology.ColumnAt, cuts);
        }

        /// <summary>Earthworks with their cut repriced at <paramref name="digCostBp"/> of the ordinary rate, fill unchanged (issue #233).</summary>
        static TerraformResult ByGeology(TerraformResult result, int digCostBp)
        {
            result.Cost = OpenSquare.Core.Geology.Trenches.EarthworksCost(result.Cost, result.Cut, result.Fill, digCostBp);
            return result;
        }
    }
}
