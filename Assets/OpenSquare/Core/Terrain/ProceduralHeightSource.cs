using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain
{
    /// <summary>Where layer 0 (the original terrain) comes from.</summary>
    public interface IHeightSource : IDisposable
    {
        /// <summary>
        /// Fills a tile of the pyramid. Level L sample (i, j) of tile (tx, tz) is the
        /// height at level-0 sample ((tx * 256 + i) * 2^L, (tz * 256 + j) * 2^L),
        /// clamped to the map edge. Every level is a point sample of the same
        /// surface, so coarse and fine terrain agree where their samples meet.
        /// </summary>
        void FillTile(in MapDefinition map, TileKey key, float[] heights);
    }

    /// <summary>
    /// Layer 0 made from noise: rolling plains, hills, mountain ridges and a sea.
    /// Deterministic from the seed and works for any map size without storing
    /// anything, because every tile is generated on demand.
    /// </summary>
    public sealed class ProceduralHeightSource : IHeightSource
    {
        public readonly ProceduralSettings Settings;

        /// <summary>The landforms the map was made with (issue #961), or null for none.</summary>
        public readonly LandformSet Landforms;

        /// <param name="landforms">The landforms of the map's climate (<see cref="LandformSet.For"/>), used when the settings ask for them; null for none.</param>
        public ProceduralHeightSource(ProceduralSettings settings, LandformSet landforms = null)
        {
            Settings = settings;
            Landforms = settings.Landforms == LandformsChoice.On && Drains(settings) ? LandformSet.Clean(landforms) : null;
        }

        /// <summary>Where the map's landforms lie (issue #961), or null when it has none.</summary>
        public LandformField LandformsFor(in MapDefinition map)
        {
            if (Landforms == null || DrainageFor(map) == null) return null;
            return m_Drainage.Landforms;
        }

        // The rivers of a map laid out by side (issue #892), made once for the map's size.
        readonly object m_RiversLock = new object();
        InventedRivers m_Rivers;
        float4 m_RiversFor = new float4(float.NaN);

        /// <summary>The rivers for a map of this size, or null when the layout has none.</summary>
        internal InventedRivers RiversFor(in MapDefinition map)
        {
            bool drains = Drains(Settings);
            if (!drains && Settings.Layout != MapLayout.Sides) return null;
            if (!drains && MapLayouts.SidesOf(Settings, SideKind.River) == MapSides.None && Settings.Middle != MiddleKind.Lake) return null; // a lake has its outlet
            var size = new float4(map.Width, map.Length, map.CellSize, map.SeaLevel);
            TerrainDrainage drainage = drains ? DrainageFor(map) : null;
            LandformField landforms = LandformsFor(map);
            lock (m_RiversLock)
            {
                if (!math.all(size == m_RiversFor))
                {
                    MapDefinition d = map;
                    ProceduralSettings s = Settings;
                    m_Rivers = drains
                        ? InventedRivers.FromDrainage(s, d, drainage, xz => WornAt(s, d, drainage, landforms, xz), landforms)
                        : InventedRivers.Build(s, d, xz => Evaluate(s, d, xz));
                    m_RiversFor = size;
                }

                return m_Rivers;
            }
        }

        /// <summary>
        /// True when the ground is worn by water and its rivers and lakes come from where the water drains
        /// (issues #958, #959): maps laid out by the seed made from <see cref="ProceduralSettings.Shape"/> 1 on, and
        /// maps laid out by side from <see cref="ProceduralSettings.Shape"/> 3 on.
        /// </summary>
        internal static bool Drains(in ProceduralSettings s) =>
            (s.Shape >= 1 && s.Layout == MapLayout.Any) || (s.Shape >= 3 && s.Layout == MapLayout.Sides);

        /// <summary>The drainage grid's spacing for a map, metres: 256 cells across its longer side, at least 16 m.</summary>
        internal static float DrainageCell(in MapDefinition map) => math.max(16f, math.max(map.Width, map.Length) / 256f);

        // The drainage of the map, made once for its size; read without a lock once made.
        sealed class DrainageCache
        {
            public float4 Size;
            public TerrainDrainage Drainage;
            public LandformField Landforms; // null for none (issue #961)
        }

        readonly object m_DrainageLock = new object();
        volatile DrainageCache m_Drainage;

        /// <summary>
        /// The map's ground worn by water and its drainage (<see cref="TerrainDrainage"/>), worked out once from the
        /// noise on a coarse grid, or null when the map is not made so (<see cref="Drains"/>).
        /// </summary>
        internal TerrainDrainage DrainageFor(in MapDefinition map)
        {
            if (!Drains(Settings)) return null;
            var size = new float4(map.Width, map.Length, map.CellSize, map.SeaLevel);
            DrainageCache cache = m_Drainage;
            if (cache != null && math.all(cache.Size == size)) return cache.Drainage;
            lock (m_DrainageLock)
            {
                cache = m_Drainage;
                if (cache != null && math.all(cache.Size == size)) return cache.Drainage;
                float cell = DrainageCell(map);
                int width = (int)math.ceil(map.Width / cell) + 1, length = (int)math.ceil(map.Length / cell) + 1;
                var raw = new float[width * length];
                ProceduralSettings s = Settings;
                MapDefinition d = map;
                // Each sample on its own, so the threads cannot change the bytes; the wearing itself runs in one thread.
                System.Threading.Tasks.Parallel.For(0, length, j =>
                {
                    for (int i = 0; i < width; i++) raw[j * width + i] = Evaluate(s, d, d.Min + new float2(i, j) * cell);
                });
                DrainageOptions options = DrainageOptions.For(s.SeaShare, s.Shape, s.Seed);
                DrainageInputs inputs = s.Layout == MapLayout.Sides ? SideInputs(s, d, width, length, cell, options) : null;
                LandformField landforms = null;
                if (Landforms != null)
                {
                    // Landforms (issue #961): on the noise before the water wears it, between the wearing and the drainage, and on the worn ground.
                    landforms = new LandformField(Landforms, s.Seed, d.SeaLevel, d.Min.x, d.Min.y, d.Width, d.Length, width, length, cell, raw,
                        new Geology.GeologyGenerator(Layers.GeologyLayer.SeedFor(s), d.SeaLevel, (x, z) => 0f).ProvinceAt);
                    if (s.Layout == MapLayout.Sides && s.Middle == MiddleKind.Lake) landforms.MiddleLake = landforms.Middle;
                    LandformField field = landforms;
                    System.Threading.Tasks.Parallel.For(0, length, j =>
                    {
                        for (int i = 0; i < width; i++) raw[j * width + i] = field.Before(d.Min.x + i * cell, d.Min.y + j * cell, raw[j * width + i]);
                    });
                    inputs ??= new DrainageInputs();
                    inputs.Shaper = landforms;
                }

                TerrainDrainage drainage = TerrainDrainage.Build(width, length, cell, map.SeaLevel, raw, options, inputs);
                landforms?.Finish(drainage);
                m_Drainage = new DrainageCache { Size = size, Drainage = drainage, Landforms = landforms };
                return drainage;
            }
        }

        /// <summary>How much a river side's river brings in from beyond the map, as a share of the area a river begins at (#958): four times a source's width.</summary>
        internal const float SideRiverInflow = 16f;

        /// <summary>
        /// What a map laid out by side gives its drainage (issue #958): each river side's river comes in from beyond
        /// the map at the side's entry point, carrying the water of <see cref="SideRiverInflow"/> times the area a
        /// river begins at, and that side's edge keeps the water in, so the river finds its own way across. With no
        /// sea, the water leaves by the lowest side (<see cref="MapLayouts.LakeOutlet"/>), which brings none in. Null
        /// when no river comes in.
        /// </summary>
        internal static DrainageInputs SideInputs(in ProceduralSettings s, in MapDefinition map, int width, int length, float cell, in DrainageOptions options)
        {
            MapSides rivers = MapLayouts.SidesOf(s, SideKind.River), sea = MapLayouts.SidesOf(s, SideKind.Sea);
            MapSides exit = sea == MapSides.None ? MapLayouts.LakeOutlet(s) : MapSides.None;
            MapSides inflow = rivers & ~exit;
            if (inflow == MapSides.None) return null;
            var inputs = new DrainageInputs { Closed = new bool[width * length], Inflow = new float[width * length] };
            for (int k = 0; k < 4; k++)
            {
                var side = (MapSides)(1 << k);
                if ((inflow & side) == 0) continue;
                for (int j = 0; j < length; j++)
                {
                    for (int i = 0; i < width; i++)
                    {
                        bool on = side switch
                        {
                            MapSides.North => j == length - 1,
                            MapSides.South => j == 0,
                            MapSides.East => i == width - 1,
                            _ => i == 0,
                        };
                        if (on) inputs.Closed[j * width + i] = true;
                    }
                }

                (float ex, float ez) = MapLayouts.EdgePoint(s.Seed, side, map.Width, map.Length);
                int ci = math.clamp((int)math.round((ex - map.Min.x) / cell), 0, width - 1);
                int cj = math.clamp((int)math.round((ez - map.Min.y) / cell), 0, length - 1);
                inputs.Inflow[cj * width + ci] += SideRiverInflow * options.RiverArea;
            }

            return inputs;
        }

        /// <summary>The ground before the rivers: the noise, worn by water where the map is made so.</summary>
        static float WornAt(in ProceduralSettings s, in MapDefinition map, TerrainDrainage drainage, LandformField landforms, float2 xz)
        {
            float h = Evaluate(s, map, xz);
            if (drainage == null) return h;
            if (landforms != null) h = landforms.Before(xz.x, xz.y, h);
            h += drainage.CorrectionAt((xz.x - map.Min.x) / drainage.Cell, (xz.y - map.Min.y) / drainage.Cell);
            return landforms == null ? h : landforms.After(xz.x, xz.y, h);
        }

        /// <summary>The lake in a hollow (issue #959) at a point, or -1: each lake has its own number, the same everywhere.</summary>
        internal int HollowLakeIdAt(in MapDefinition map, float2 xz)
        {
            TerrainDrainage drainage = DrainageFor(map);
            if (drainage == null) return -1;
            return drainage.LakeAt((xz.x - map.Min.x) / drainage.Cell, (xz.y - map.Min.y) / drainage.Cell);
        }

        /// <summary>The level of a lake in a hollow (issue #959) where the ground at a point is below it, else NaN.</summary>
        internal float HollowLakeAt(in MapDefinition map, float2 xz, float ground)
        {
            TerrainDrainage drainage = DrainageFor(map);
            if (drainage == null) return float.NaN;
            float level = drainage.LakeLevelNear((xz.x - map.Min.x) / drainage.Cell, (xz.y - map.Min.y) / drainage.Cell);
            return ground < level ? level : float.NaN;
        }

        /// <summary>The surface of the lake in the middle (above the sea) at a point in it, else NaN.</summary>
        internal float LakeSurfaceAt(in MapDefinition map, float2 xz)
        {
            if (Settings.Layout != MapLayout.Sides || Settings.Middle != MiddleKind.Lake) return float.NaN;
            if (Drains(Settings)) return float.NaN; // worn by water (#958): the lake stands in its hollow at the level it spills at
            if (!(MapLayouts.LakeShoreAt(Settings, map.Width, map.Length, xz.x, xz.y) < 0f)) return float.NaN;
            return map.SeaLevel + MapLayouts.LakeLevel(Settings, map.Width, map.Length);
        }

        /// <summary>The rivers' lines, for <see cref="TerrainMap.WaterLines"/>; empty when there are none.</summary>
        public System.Collections.Generic.IReadOnlyList<Import.WaterLine> RiverLines(in MapDefinition map) =>
            (System.Collections.Generic.IReadOnlyList<Import.WaterLine>)RiversFor(map)?.Water.Lines ?? Array.Empty<Import.WaterLine>();

        /// <summary>
        /// An invented map with these settings: its ground, and with rivers
        /// their water (<see cref="InventedWaterSource"/>) and lines. <paramref name="climateName"/> is the climate it
        /// takes: its shores read the land cover, which is worked out once, so it has to be known here (issue #1822).
        /// </summary>
        public static TerrainMap NewMap(in MapDefinition definition, ProceduralSettings settings, LandformSet landforms = null, string climateName = null)
        {
            var source = new ProceduralHeightSource(settings, landforms);
            var map = new TerrainMap(definition, source, source.WaterFor(definition));
            map.WaterLines = source.RiverLines(definition);
            map.ClimateName = string.IsNullOrEmpty(climateName) ? null : climateName;
            MapStorage.BuildShoreDetail(map); // finer ground along its shores (issue #1085)
            return map;
        }

        /// <summary>The water source a map from this generator needs: null (the sea alone) unless it has rivers or lakes in hollows.</summary>
        public IWaterSource WaterFor(in MapDefinition map) =>
            RiversFor(map) != null || DrainageFor(map)?.LakeLevels.Count > 0 ? new InventedWaterSource(this) : null;

        public void FillTile(in MapDefinition map, TileKey key, float[] heights)
        {
            using var output = new NativeArray<float>(HeightTile.Size * HeightTile.Size, Allocator.TempJob,
                NativeArrayOptions.UninitializedMemory);
            new GenerateJob
            {
                Settings = Settings,
                Map = map,
                Key = key,
                Heights = output,
            }.Schedule(output.Length, 1024).Complete();
            output.CopyTo(heights);
            TerrainDrainage drainage = DrainageFor(map);
            if (drainage != null)
            {
                // Worn by water (issue #958): the coarse correction, added to the noise sample by sample.
                int step = 1 << key.Level;
                LandformField landforms = LandformsFor(map);
                for (int index = 0; index < heights.Length; index++)
                {
                    int i = math.min(((key.X << HeightTile.Shift) + (index & HeightTile.Mask)) * step, map.SamplesX - 1);
                    int j = math.min(((key.Z << HeightTile.Shift) + (index >> HeightTile.Shift)) * step, map.SamplesZ - 1);
                    float x = map.Min.x + i * map.CellSize, z = map.Min.y + j * map.CellSize;
                    if (landforms != null) heights[index] = landforms.Before(x, z, heights[index]);
                    heights[index] += drainage.CorrectionAt(i * map.CellSize / drainage.Cell, j * map.CellSize / drainage.Cell);
                    if (landforms != null) heights[index] = landforms.After(x, z, heights[index]);
                }
            }

            InventedRivers rivers = RiversFor(map);
            if (rivers != null) rivers.Apply(map, key, heights, new float[heights.Length], true);
        }

        /// <summary>
        /// The ground before water wears it and rivers cut it: quick, and near enough to pass over seeds that are nearly
        /// all sea (<see cref="Setup.MapSurvey.Roll"/>, issue #1822).
        /// </summary>
        public float RoughHeightAt(in MapDefinition map, float2 xz) => Evaluate(Settings, map, xz);

        /// <summary>Height of the ground at a world position (rivers carved in), for tests and tools.</summary>
        public float HeightAt(in MapDefinition map, float2 xz) => GroundAt(map, xz, out _);

        /// <summary>The water surface at a world position: a river's, the lake's, the sea's where the ground is below it, else NaN.</summary>
        public float WaterSurfaceAt(in MapDefinition map, float2 xz)
        {
            GroundAt(map, xz, out float surface);
            return surface;
        }

        /// <summary>
        /// The ground at a world position (<see cref="HeightAt"/>) and its water surface (<see cref="WaterSurfaceAt"/>)
        /// together, the ground worked out once: for pictures and searches that need both at every point.
        /// </summary>
        public float GroundAt(in MapDefinition map, float2 xz, out float surface)
        {
            float ground = WornAt(Settings, map, DrainageFor(map), LandformsFor(map), xz);
            surface = float.NaN;
            InventedRivers rivers = RiversFor(map);
            if (rivers != null) ground = rivers.GroundAt(map, xz, ground, out surface);
            if (!float.IsNaN(surface)) return ground;
            surface = LakeSurfaceAt(map, xz);
            if (float.IsNaN(surface)) surface = HollowLakeAt(map, xz, ground);
            if (float.IsNaN(surface) && ground < map.SeaLevel) surface = map.SeaLevel;
            return ground;
        }

        public void Dispose()
        {
        }

        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        struct GenerateJob : IJobParallelFor
        {
            public ProceduralSettings Settings;
            public MapDefinition Map;
            public TileKey Key;
            [WriteOnly] public NativeArray<float> Heights;

            public void Execute(int index)
            {
                int step = 1 << Key.Level;
                int i = ((Key.X << HeightTile.Shift) + (index & HeightTile.Mask)) * step;
                int j = ((Key.Z << HeightTile.Shift) + (index >> HeightTile.Shift)) * step;
                i = math.min(i, Map.SamplesX - 1);
                j = math.min(j, Map.SamplesZ - 1);
                float2 xz = Map.Min + new float2(i, j) * Map.CellSize;
                Heights[index] = Evaluate(Settings, Map, xz);
            }
        }

        internal static float Evaluate(in ProceduralSettings s, in MapDefinition map, float2 xz)
        {
            // Each seed lands somewhere else in the noise field.
            uint h = math.hash(new uint2(s.Seed, 0x7E44A1u));
            float2 offset = new float2(h & 0xFFFF, h >> 16) * 0.37f;

            float2 p = xz / math.max(s.FeatureSize, 1f) + offset;

            // Domain warp: bends coastlines and ridges so they do not look like noise.
            float2 warp = new float2(Fbm(p * 0.5f + 11.7f, 3), Fbm(p * 0.5f - 23.1f, 3)) * 0.7f;
            float2 q = p + warp;

            if (s.Layout != MapLayout.Any)
            {
                return map.SeaLevel + LayoutHeight(s, map, xz, q);
            }

            float continent = Fbm(q * 0.22f + 3.3f, 4);
            float seaBias = math.lerp(0.45f, -0.45f, math.saturate(s.SeaShare));
            if (s.Coast != CoastKind.Beach || s.BaseElevation > 0f) return map.SeaLevel + ShapedHeight(s, xz, q, continent, seaBias);

            float land = math.smoothstep(-0.08f, 0.12f, continent + seaBias);

            float plains = (Fbm(q * 0.8f, 4) * 0.5f + 0.5f) * s.HillHeight * 0.4f;
            float hills = math.max(0f, Fbm(q * 1.7f + 5.1f, 5)) * s.HillHeight;
            float mountainMask = math.smoothstep(0.15f, 0.55f, Fbm(q * 0.13f - 7.7f, 3) + (continent + seaBias) * 0.3f);
            float ridges = Ridged(q * 0.9f + 1.9f, 5) * s.MountainHeight * mountainMask;

            float coast = 2f + math.saturate((continent + seaBias) * 4f) * 8f;
            float landHeight = coast + plains + hills * (0.3f + mountainMask) + ridges;
            float seaFloor = -5f - math.saturate(-(continent + seaBias) * 3f) * 60f;

            return map.SeaLevel + math.lerp(seaFloor, landHeight, land);
        }

        /// <summary>
        /// The ground of a map laid out by the seed with a coast other than a beach or a base elevation (issue
        /// #960): the shore is where the noise puts it, as on every such map, but the ground is shaped by how far
        /// it is from the shore, in metres, as on maps laid out by side (<see cref="CoastHeight"/>), and the land
        /// rises to the base elevation over the first 1.5 km inland. Inlets cut long bays into the land first.
        /// </summary>
        static float ShapedHeight(in ProceduralSettings s, float2 xz, float2 q, float continent, float seaBias)
        {
            bool inlets = s.Coast == CoastKind.Inlets;
            float c = continent + seaBias - (inlets ? InletCut(q, continent + seaBias) : 0f);

            // Metres from the shore: the noise over how fast it changes there, good near the shore where it matters.
            const float Probe = 20f;
            float step = Probe / math.max(s.FeatureSize, 1f);
            float2 qx = q + new float2(step, 0f), qz = q + new float2(0f, step);
            float cx = Fbm(qx * 0.22f + 3.3f, 4) + seaBias, cz = Fbm(qz * 0.22f + 3.3f, 4) + seaBias;
            if (inlets)
            {
                cx -= InletCut(qx, cx);
                cz -= InletCut(qz, cz);
            }

            float gradient = math.max(math.length(new float2(cx - c, cz - c)) / Probe, 2e-5f);
            float shore = c / gradient;

            float plains = (Fbm(q * 0.8f, 4) * 0.5f + 0.5f) * s.HillHeight * 0.4f;
            float hills = math.max(0f, Fbm(q * 1.7f + 5.1f, 5)) * s.HillHeight;
            float mountainMask = math.smoothstep(0.15f, 0.55f, Fbm(q * 0.13f - 7.7f, 3) + c * 0.3f);
            float ridges = Ridged(q * 0.9f + 1.9f, 5) * s.MountainHeight * mountainMask;
            float landHeight = 2f + math.saturate(c * 4f) * 8f + plains + hills * (0.3f + mountainMask) + ridges
                + math.max(0f, s.BaseElevation) * math.smoothstep(0f, 1500f, shore);
            return CoastHeight(s, shore, landHeight, xz, q);
        }

        /// <summary>
        /// Long bays (issue #960): narrow winding lines of the noise, lowering the land near the shore so the sea
        /// runs in along them. <paramref name="c"/> is the land's noise there; far inland nothing is cut.
        /// </summary>
        static float InletCut(float2 q, float c)
        {
            return 0.35f * InletLine(q) * (1f - math.smoothstep(0.05f, 0.4f, c));
        }

        /// <summary>
        /// The ground at <paramref name="shore"/> metres from the shore (positive on land) for the map's coast
        /// (issue #960), given the land's height away from it. A beach rises from 0.4 m over 150 m, and the sea
        /// floor falls from 0.6 m under the water to 60 m, as before. Cliffs rise 20 to 80 m (the noise picks)
        /// between 12 and 40 m from the water, over a narrow shore at 1.5 m, and the sea is deep close in. A rocky
        /// shore rises 3 to 10 m over its first 20 m, broken by boulders. Inlets are beaches, deep in their bays.
        /// </summary>
        static float CoastHeight(in ProceduralSettings s, float shore, float landHeight, float2 xz, float2 q)
        {
            float pick = Fbm(q * 0.6f + 41.3f, 2) * 0.5f + 0.5f;
            if (shore >= 0f)
            {
                switch (s.Coast)
                {
                    case CoastKind.Cliffs:
                        return math.lerp(1.5f, landHeight, math.smoothstep(0f, 150f, shore)) + (20f + 60f * pick) * math.smoothstep(12f, 40f, shore);
                    case CoastKind.Rocky:
                        float boulders = math.abs(noise.snoise(xz / 14f)) * 2.5f * (1f - math.smoothstep(40f, 120f, shore));
                        return math.lerp(0.8f, landHeight, math.smoothstep(0f, 150f, shore)) + (3f + 7f * pick) * math.smoothstep(0f, 20f, shore) + boulders;
                    default:
                        return math.lerp(0.4f, landHeight, math.smoothstep(0f, 150f, shore));
                }
            }

            float near = s.Coast == CoastKind.Cliffs ? 30f : s.Coast == CoastKind.Rocky ? 60f : 120f;
            float seaFloor = s.Coast == CoastKind.Inlets
                ? -8f - math.saturate(-shore / 600f) * 52f
                : -5f - math.saturate(-shore / 1500f) * 55f;
            return math.lerp(-0.6f, seaFloor, math.smoothstep(0f, near, -shore));
        }

        /// <summary>
        /// A layout's ground over the sea (issue #892): <see cref="MapLayouts"/>
        /// says where the shore is and where its mountains rise; the noise
        /// gives the plains, hills and ridges on the land, but never moves a
        /// shore. Land rises from 0.4 m at the shore and the sea floor falls
        /// from 0.6 m under it, so land and water are exactly where the
        /// layout's shape puts them.
        /// </summary>
        static float LayoutHeight(in ProceduralSettings s, in MapDefinition map, float2 xz, float2 q)
        {
            bool lake = s.Middle == MiddleKind.Lake; // above the sea (issue #892); the sea alone is the shore here
            // Worn by water (#958): the lakes stand in the hollows the water fills, not in the ponds' noise.
            bool worn = s.Shape >= 3;
            float shore = lake || worn ? MapLayouts.SeaShore(s, map.Width, map.Length, xz.x, xz.y) : MapLayouts.Shore(s, map.Width, map.Length, xz.x, xz.y);
            // The base elevation (#960): the land rises to it over the first 1.5 km from the sea, everywhere with no sea.
            float lift = worn ? math.max(0f, s.BaseElevation) * math.smoothstep(0f, 1500f, shore) : 0f;
            float ridge = MapLayouts.Ridge(s, map.Width, map.Length, xz.x, xz.y);

            float plains = (Fbm(q * 0.8f, 4) * 0.5f + 0.5f) * s.HillHeight * 0.4f;
            float hills = math.max(0f, Fbm(q * 1.7f + 5.1f, 5)) * s.HillHeight;
            float mountainMask = MapLayouts.HasRidges(s)
                ? ridge
                : math.smoothstep(0.15f, 0.55f, Fbm(q * 0.13f - 7.7f, 3));
            float ridges = Ridged(q * 0.9f + 1.9f, 5) * s.MountainHeight * mountainMask;
            float massif = ridge * s.MountainHeight * 0.35f;
            float landHeight = 2f + plains + hills * (0.3f + mountainMask) + ridges + massif + lift;
            if (lake) landHeight += MapLayouts.LakeUplift(s, map.Width, map.Length, xz.x, xz.y);

            if (s.Coast == CoastKind.Inlets) shore -= 900f * InletLine(q) * (1f - math.smoothstep(0f, 1500f, shore)); // long bays (#960)
            if (shore >= 0f)
            {
                float ground = s.Coast == CoastKind.Beach
                    ? math.lerp(0.4f, landHeight, math.smoothstep(0f, 150f, shore))
                    : CoastHeight(s, shore, landHeight, xz, q); // the coast chosen (#960)
                if (!lake) return ground;

                // The lake stands at its level: a rim a little above it, and a bed under it.
                float level = MapLayouts.LakeLevel(s, map.Width, map.Length) + lift;
                float edge = MapLayouts.LakeShoreBeside(s, map.Width, map.Length, xz.x, xz.y, shore);
                if (edge >= 0f) return math.max(ground, math.lerp(level + 0.4f, ground, math.smoothstep(0f, 150f, edge)));
                float depth = 3f + 12f * math.saturate(-edge / 1500f);
                return level - 0.4f - depth * math.smoothstep(0f, 120f, -edge);
            }

            if (s.Coast != CoastKind.Beach) return CoastHeight(s, shore, landHeight, xz, q);
            float seaFloor = -5f - math.saturate(-shore / 1500f) * 55f;
            return math.lerp(-0.6f, seaFloor, math.smoothstep(0f, 120f, -shore));
        }

        /// <summary>The winding lines inlets follow, 0 to 1 (1 on the line): the same as <see cref="InletCut"/>'s.</summary>
        static float InletLine(float2 q)
        {
            float line = 1f - math.abs(noise.snoise(q * 3f + 71.1f));
            line *= line;
            line *= line;
            return line * line;
        }

        static float Fbm(float2 p, int octaves)
        {
            float sum = 0f, amplitude = 0.5f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += noise.snoise(p) * amplitude;
                norm += amplitude;
                p = p * 2.03f + 17.17f;
                amplitude *= 0.5f;
            }

            return sum / norm;
        }

        static float Ridged(float2 p, int octaves)
        {
            float sum = 0f, amplitude = 0.5f, norm = 0f, weight = 1f;
            for (int o = 0; o < octaves; o++)
            {
                float n = 1f - math.abs(noise.snoise(p));
                n *= n * weight;
                weight = math.saturate(n * 1.5f);
                sum += n * amplitude;
                norm += amplitude;
                p = p * 2.07f + 9.31f;
                amplitude *= 0.5f;
            }

            return sum / norm;
        }
    }

    /// <summary>Layer 0 that is the same height everywhere; for tests and the empty sandbox.</summary>
    public sealed class FlatHeightSource : IHeightSource
    {
        readonly float m_Height;

        public FlatHeightSource(float height = 0f) => m_Height = height;

        /// <summary>The height of the whole map, in metres.</summary>
        public float Height => m_Height;

        public void FillTile(in MapDefinition map, TileKey key, float[] heights)
        {
            for (int i = 0; i < heights.Length; i++)
            {
                heights[i] = m_Height;
            }
        }

        public void Dispose()
        {
        }
    }
}
