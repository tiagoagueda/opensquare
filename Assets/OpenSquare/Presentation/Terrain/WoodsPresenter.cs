using System.Collections.Generic;
using System.Diagnostics;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using AirportBook = OpenSquare.Core.Air.AirportBook;

namespace OpenSquare.Presentation.Terrain
{
    /// <summary>
    /// Draws the land cover (issue #956): the wild trees of the woods, the shrubs of heath and scrub, the reeds of
    /// marshes and the boulders of bare rock, as the models of core.nature that the map's climate calls for
    /// (<see cref="VegetationCatalog"/>, vegetation/*.toml), and from afar the canopy as a tint of the ground
    /// (Terrain.shader's <c>_OsCoverTex</c>). On invented maps the cover is the generator's
    /// (<see cref="TerrainMap.GeneratedCover"/>); on real maps the import's <c>cover</c> layer, or Natural and
    /// Protected land in the plan where an older map has none. Only natural and protected land is drawn, and open
    /// land not yet planned gets a lone tree now and then. Trees follow their stands (<see cref="ForestStands"/>):
    /// young ones small, felled ones gone. Roads, buildings, services, airports and placed things hide the trees where
    /// they stand (<see cref="GroundClearing"/>); building does not fell the stand.
    /// The map is drawn in blocks of <see cref="BlockSize"/> metres, each two still model sets (one tree in three
    /// out to <see cref="WoodsLayout.FarDistance"/>, the rest to <see cref="WoodsLayout.NearShare"/> of it, both
    /// set by the graphics detail), filled a few at a time, nearest first, and filled again when what they show
    /// changes. Reads the simulation, never writes it.
    /// </summary>
    public sealed class WoodsPresenter : MonoBehaviour
    {
        /// <summary>The side of a block, metres.</summary>
        public const float BlockSize = 512f;

        /// <summary>How long filling blocks and the tint may take a frame, milliseconds.</summary>
        const double BudgetMs = 3.0;

        /// <summary>How far round roads, buildings and services the trees stand back, metres.</summary>
        const float RoadMargin = 2.5f, BuildingMargin = 2f;

        sealed class Block
        {
            public int I, J;
            public Bounds Bounds;
            public int Built = -1;
            public readonly ModelSet Far = new ModelSet { Still = true }, Near = new ModelSet { Still = true };
        }

        readonly Dictionary<long, Block> m_Blocks = new Dictionary<long, Block>();
        readonly List<Block> m_Dirty = new List<Block>();
        readonly List<long> m_Gone = new List<long>();
        readonly List<WildPlant> m_Plants = new List<WildPlant>();
        readonly GroundClearing m_Clearing = new GroundClearing();
        readonly Stopwatch m_Watch = new Stopwatch();

        /// <summary>Bumped whenever what the blocks show may have changed: a block built at an older one is filled again.</summary>
        int m_Generation;

        TerrainMap m_Map;
        VegetationCatalog m_Catalog;
        Biome m_Biome;
        int m_AssetCatalog = -1;
        uint m_Plan = uint.MaxValue, m_Ground = uint.MaxValue, m_Stands = uint.MaxValue;
        uint m_Roads = uint.MaxValue, m_Buildings = uint.MaxValue, m_Services = uint.MaxValue, m_Placed = uint.MaxValue, m_Airports = uint.MaxValue;
        int m_Terminals = int.MinValue;
        AirportBook m_AirportBook;
        readonly uint[][] m_Keys = new uint[6][];

        // The tint: one texel per TintCell metres, filled a few rows a frame.
        Texture2D m_Tint;
        Color32[] m_TintPixels;
        float m_TintCell;
        int m_TintRow = -1, m_TintGeneration = -1;

        static readonly int s_CoverActive = Shader.PropertyToID("_OsCoverActive");
        static readonly int s_CoverRect = Shader.PropertyToID("_OsCoverRect");
        static readonly int s_CoverFade = Shader.PropertyToID("_OsCoverFade");
        static readonly int s_CoverTex = Shader.PropertyToID("_OsCoverTex");

        /// <summary>Wild plants in the blocks drawn last frame (for the debug overlay and checks).</summary>
        public int PlantsDrawn { get; private set; }

        void OnDisable() => Shader.SetGlobalFloat(s_CoverActive, 0f);

        void OnDestroy()
        {
            Shader.SetGlobalFloat(s_CoverActive, 0f);
            if (m_Tint != null) Destroy(m_Tint);
        }

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.Props);
            TerrainMap map = MapSession.Current;
            World world = World.DefaultGameObjectInjectionWorld;
            if (map == null || world == null || !world.IsCreated)
            {
                Forget();
                return;
            }

            Watch(map, world.EntityManager);
            m_Watch.Restart();
            FillTint();
            float far = WoodsLayout.FarDistance(GraphicsQuality.NearestDetail(QualitySettings.lodBias));
            float near = far * WoodsLayout.NearShare;
            Shader.SetGlobalVector(s_CoverFade, new Vector4(near, far, 0f, 0f));
            FillBlocks(map, far);
            Draw(far, near);
        }

        /// <summary>Drops everything drawn (no map, or another one).</summary>
        void Forget()
        {
            if (m_Map == null) return;
            m_Map = null;
            m_Blocks.Clear();
            m_Clearing.Clear();
            m_TintPixels = null;
            m_TintRow = -1;
            m_Plan = m_Ground = m_Stands = uint.MaxValue;
            m_Roads = m_Buildings = m_Services = m_Placed = m_Airports = uint.MaxValue;
            m_Terminals = int.MinValue;
            Shader.SetGlobalFloat(s_CoverActive, 0f);
        }

        /// <summary>Notes what changed since the blocks were filled, and bumps the generation if anything did.</summary>
        void Watch(TerrainMap map, EntityManager em)
        {
            bool changed = false;
            if (map != m_Map)
            {
                Forget();
                m_Map = map;
                m_Biome = null;
                changed = true;
            }

            if (m_Catalog != VegetationCatalog.Current || AssetCatalog.Generation != m_AssetCatalog || m_Biome == null)
            {
                m_Catalog = VegetationCatalog.Current;
                m_AssetCatalog = AssetCatalog.Generation;
                m_Biome = m_Catalog.For(ClimateOf(map));
                for (int r = 0; r < m_Keys.Length; r++) m_Keys[r] = KeysOf(m_Biome, (WildRole)r);
                changed = true;
            }

            uint plan = map.LandUsePlan.Revision, ground = map.DeltaRevision;
            ForestStands stands = ForestrySession.Current;
            uint standsRevision = stands?.Revision ?? 0u;
            if (plan != m_Plan || ground != m_Ground || standsRevision != m_Stands)
            {
                if (plan != m_Plan) m_TintRow = 0; // the tint follows the plan
                m_Plan = plan;
                m_Ground = ground;
                m_Stands = standsRevision;
                changed = true;
            }

            uint roads = RoadVersion(em), buildings = BuildingPlacement.Version(em), services = ServiceBuildings.Version(em), placed = PlacedAssets.Version(em);
            AirportBook book = AirportSystem.Of(em.World)?.Book;
            uint airports = book?.Revision ?? 0u;
            if (roads != m_Roads || buildings != m_Buildings || services != m_Services || placed != m_Placed || airports != m_Airports || book != m_AirportBook || m_Terminals != FreightQueries.Version)
            {
                m_Terminals = FreightQueries.Version;
                m_Airports = airports;
                m_AirportBook = book;
                m_Roads = roads;
                m_Buildings = buildings;
                m_Services = services;
                m_Placed = placed;
                Clear(map, em);
                changed = true;
            }

            if (changed) m_Generation++;
            if (m_TintPixels == null) StartTint(map);
        }

        static CoverClimate ClimateOf(TerrainMap map)
        {
            MapDefinition d = map.Definition;
            bool geographic = d.IsGeographic;
            Climate climate = ClimateCatalog.ForMap(map.Climate, map.ClimateName,
                geographic ? d.CentreLatitude : ClimateCatalog.DefaultLatitude, geographic ? d.CentreLongitude : ClimateCatalog.DefaultLongitude);
            return CoverClimate.From(climate);
        }

        static uint[] KeysOf(Biome biome, WildRole role)
        {
            var keys = new List<uint>();
            if (biome != null && AssetCatalog.Current != null)
            {
                foreach (string id in biome.Models(role))
                {
                    CatalogAsset asset = AssetCatalog.Current.Find(id);
                    if (asset != null) keys.Add(asset.Key);
                }
            }

            return keys.ToArray();
        }

        // ---------- What hides the trees ----------

        /// <summary>Metres of ground over a tunnel's road from which trees stand over it (estimate: the bore, two metres of cover and their roots).</summary>
        const float WoodsOverTunnel = 12f;

        /// <summary>Metres of clearing to each side for each metre a tunnelled road lies under the ground before its mouth (estimate: a cutting's slope).</summary>
        const float CuttingSlope = 1.5f;

        void Clear(TerrainMap map, EntityManager em)
        {
            m_Clearing.Clear();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            using (NativeArray<RoadSegment> segments = q.ToComponentDataArray<RoadSegment>(Allocator.Temp))
            {
                for (int i = 0; i < segments.Length; i++)
                {
                    RoadSegment s = segments[i];
                    float half = SegmentCrossSection.HalfWidth(em, entities[i]) + RoadMargin;
                    int pieces = math.clamp((int)math.ceil(s.Length / 30f), 1, 128);
                    float3 from = s.Curve.Position(0f);
                    for (int p = 1; p <= pieces; p++)
                    {
                        float3 to = s.Curve.Position(p / (float)pieces);
                        // Woods grow on over a tunnel with a hill above it (#1679).
                        float overFrom = map.HeightAt(from.xz) - from.y, overTo = map.HeightAt(to.xz) - to.y;
                        bool deep = s.Vertical.Tunnels() && overFrom > WoodsOverTunnel && overTo > WoodsOverTunnel;
                        // Towards a mouth the road lies in a cutting, between walls or under an entrance: no tree stands on its slopes.
                        float cutting = s.Vertical.Tunnels() ? (math.clamp(overFrom, 0f, WoodsOverTunnel) + math.clamp(overTo, 0f, WoodsOverTunnel)) * 0.5f * CuttingSlope : 0f;
                        if (!deep) m_Clearing.AddSegment(from.x, from.z, to.x, to.z, half + cutting);
                        from = to;
                    }
                }
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Building> buildings = q.ToComponentDataArray<Building>(Allocator.Temp))
            {
                for (int i = 0; i < buildings.Length; i++)
                {
                    Building b = buildings[i];
                    Rect2 r = b.Plot.HalfSize.x > 0f && b.Plot.HalfSize.y > 0f ? b.Plot : b.Footprint;
                    if (r.HalfSize.x > 0f && r.HalfSize.y > 0f)
                        m_Clearing.AddRect(r.Centre.x, r.Centre.y, r.HalfSize.y + BuildingMargin, r.HalfSize.x + BuildingMargin, r.Forward.x, r.Forward.y);
                }
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<ServiceBuilding>()))
            using (NativeArray<ServiceBuilding> services = q.ToComponentDataArray<ServiceBuilding>(Allocator.Temp))
            {
                for (int i = 0; i < services.Length; i++) ClearAsset(services[i].AssetKey, services[i].Position, services[i].Yaw, 1f, 0f);
            }

            foreach (PlacedAsset a in PlacedAssets.All(em)) ClearAsset(a.AssetKey, a.Position, a.Yaw, a.SizeFactor, 25f);

            FreightQueries.Clear(em, m_Clearing, BuildingMargin); // goods terminals (#1749)

            // Airports, from the day they are ordered (issue #1703).
            if (m_AirportBook == null) return;
            foreach (Core.Air.Airport a in m_AirportBook.All) Core.Air.AirportClearing.Add(a, m_Clearing);
        }

        /// <summary>Hides the trees under a model at a place: its width and depth, turned with it; none smaller than <paramref name="minArea"/> m² (a bench, a planted tree).</summary>
        void ClearAsset(uint key, float2 position, float yaw, float size, float minArea)
        {
            AssetDefinition definition = AssetCatalog.Current?.Find(key)?.Definition;
            if (definition == null) return;
            float s = size > 0f ? size : 1f;
            float width = (float)definition.WidthMetres * s, depth = (float)definition.DepthMetres * s;
            if (width * depth < minArea || width <= 0f || depth <= 0f) return;
            float radians = math.radians(yaw);
            m_Clearing.AddRect(position.x, position.y, depth * 0.5f + BuildingMargin, width * 0.5f + BuildingMargin, math.sin(radians), math.cos(radians));
        }

        static uint RoadVersion(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(RoadNetwork));
            return q.TryGetSingleton(out RoadNetwork n) ? n.Version : 0u;
        }

        // ---------- The cover ----------

        /// <summary>What a point shows: its cover where the plan keeps it natural, a lone tree's open land where nothing is planned yet, else water (nothing).</summary>
        static LandCoverKind CoverAt(TerrainMap map, CategoryLayer coverLayer, float x, float z)
        {
            var p = new float2(x, z);
            byte plan = map.LandUsePlan.At(p);
            bool natural = plan == (byte)LandUse.Natural || plan == (byte)LandUse.Protected;
            if (!natural && plan != (byte)LandUse.Unplanned) return LandCoverKind.Water;
            LandCoverKind kind;
            GeneratedLandUseSource generated = map.GeneratedCover;
            if (generated != null) kind = generated.CoverAt(x, z);
            else if (coverLayer != null && coverLayer.At(p) is byte value && value > 0) kind = LandCover.KindOf(value);
            else kind = natural ? LandCoverKind.Woods : LandCoverKind.Open;
            if (natural) return kind == LandCoverKind.Open || kind == LandCoverKind.Water ? LandCoverKind.Woods : kind;
            return kind == LandCoverKind.Open ? LandCoverKind.Open : LandCoverKind.Water;
        }

        // ---------- Blocks ----------

        void FillBlocks(TerrainMap map, float far)
        {
            MapDefinition d = map.Definition;
            int i0 = (int)math.floor(d.Min.x / BlockSize), j0 = (int)math.floor(d.Min.y / BlockSize);
            int i1 = (int)math.floor((d.Min.x + d.Width - 0.01f) / BlockSize), j1 = (int)math.floor((d.Min.y + d.Length - 0.01f) / BlockSize);
            m_Dirty.Clear();
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                long key = ((long)i << 32) ^ (uint)j;
                var bounds = new Bounds(new Vector3((i + 0.5f) * BlockSize, d.SeaLevel, (j + 0.5f) * BlockSize), new Vector3(BlockSize, 4000f, BlockSize));
                float distance = ViewCulling.Distance(bounds);
                if (distance > far * 1.25f)
                {
                    if (m_Blocks.ContainsKey(key)) m_Gone.Add(key); // out of reach: let its batches go
                    continue;
                }

                if (!m_Blocks.TryGetValue(key, out Block block)) m_Blocks[key] = block = new Block { I = i, J = j, Bounds = bounds };
                if (block.Built != m_Generation) m_Dirty.Add(block);
            }

            foreach (long key in m_Gone) m_Blocks.Remove(key);
            m_Gone.Clear();
            if (m_Dirty.Count == 0) return;
            m_Dirty.Sort((a, b) => ViewCulling.Distance(a.Bounds).CompareTo(ViewCulling.Distance(b.Bounds)));
            CategoryLayer coverLayer = map.GeneratedCover == null ? map.Layer(LandCover.LayerName) : null;
            ForestStands stands = ForestrySession.Current;
            uint seed = map.Source is ProceduralHeightSource invented ? invented.Settings.Seed : 0x51EDu;
            foreach (Block block in m_Dirty)
            {
                if (m_Watch.Elapsed.TotalMilliseconds > BudgetMs) break;
                Fill(block, map, coverLayer, stands, seed);
            }
        }

        void Fill(Block block, TerrainMap map, CategoryLayer coverLayer, ForestStands stands, uint seed)
        {
            block.Built = m_Generation;
            block.Far.Clear();
            block.Near.Clear();
            MapDefinition d = map.Definition;
            float x0 = block.I * BlockSize, z0 = block.J * BlockSize;
            int cells = (int)(BlockSize / WoodsLayout.Cell);
            float low = float.MaxValue, high = float.MinValue;
            for (int cj = 0; cj < cells; cj++)
            for (int ci = 0; ci < cells; ci++)
            {
                float cx = x0 + ci * WoodsLayout.Cell, cz = z0 + cj * WoodsLayout.Cell;
                float mx = cx + WoodsLayout.Cell * 0.5f, mz = cz + WoodsLayout.Cell * 0.5f;
                if (mx < d.Min.x || mz < d.Min.y || mx > d.Min.x + d.Width || mz > d.Min.y + d.Length) continue;
                LandCoverKind kind = CoverAt(map, coverLayer, mx, mz);
                if (kind == LandCoverKind.Water) continue;
                float growth = -1f;
                bool broadleaf = ((((int)math.floor(cx / 64f) * 73856093) ^ ((int)math.floor(cz / 64f) * 19349663)) & 1) == 0;
                if (stands != null && stands.TryGetAt(mx, mz, out Stand stand) && stand.Use != StandUse.None)
                {
                    growth = (float)TreeKinds.Curve(stand.Kind, stand.AgeYears);
                    broadleaf = stand.Kind == TreeKind.Broadleaf;
                }

                m_Plants.Clear();
                WoodsLayout.Fill(cx, cz, kind, seed, growth, broadleaf, m_Plants);
                foreach (WildPlant plant in m_Plants)
                {
                    uint[] keys = m_Keys[(int)plant.Role];
                    if (keys == null || keys.Length == 0 || m_Clearing.Covers(plant.X, plant.Z)) continue;
                    float y = map.HeightAt(new float2(plant.X, plant.Z));
                    if (y < d.SeaLevel + DryLand.ClearOfShore && !DryLand.PlantsGrow(y - d.SeaLevel, map.WaterSurfaceRound(new float2(plant.X, plant.Z)) - d.SeaLevel)) continue;
                    uint key = keys[plant.Pick % keys.Length];
                    Matrix4x4 m = Matrix4x4.TRS(new Vector3(plant.X, y - 0.15f, plant.Z), Quaternion.Euler(0f, plant.Yaw, 0f), Vector3.one * plant.Scale);
                    (plant.Far ? block.Far : block.Near).Add(key, m);
                    low = math.min(low, y);
                    high = math.max(high, y);
                }
            }

            if (low <= high) block.Bounds = new Bounds(new Vector3(x0 + BlockSize * 0.5f, (low + high) * 0.5f + 15f, z0 + BlockSize * 0.5f), new Vector3(BlockSize + 20f, high - low + 50f, BlockSize + 20f));
        }

        void Draw(float far, float near)
        {
            int drawn = 0;
            foreach (Block block in m_Blocks.Values)
            {
                if (block.Built < 0 || block.Far.Count + block.Near.Count == 0 || !ViewCulling.InView(block.Bounds)) continue;
                float distance = ViewCulling.Distance(block.Bounds);
                if (distance > far) continue;
                block.Far.Draw();
                drawn += block.Far.Count;
                if (distance > near) continue;
                block.Near.Draw();
                drawn += block.Near.Count;
            }

            PlantsDrawn = drawn;
        }

        // ---------- The tint ----------

        void StartTint(TerrainMap map)
        {
            MapDefinition d = map.Definition;
            m_TintCell = math.max(32f, math.max(d.Width, d.Length) / 1024f);
            int w = math.max(1, (int)math.ceil(d.Width / m_TintCell)), h = math.max(1, (int)math.ceil(d.Length / m_TintCell));
            if (m_Tint == null || m_Tint.width != w || m_Tint.height != h)
            {
                if (m_Tint != null) Destroy(m_Tint);
                m_Tint = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Land cover tint", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            }

            m_TintPixels = new Color32[w * h];
            m_TintRow = 0;
            Shader.SetGlobalFloat(s_CoverActive, 0f);
        }

        /// <summary>Fills a few rows of the tint within the frame's budget; uploads it when whole.</summary>
        void FillTint()
        {
            if (m_TintPixels == null || m_TintRow < 0 || m_Map == null) return;
            MapDefinition d = m_Map.Definition;
            int w = m_Tint.width, h = m_Tint.height;
            CategoryLayer coverLayer = m_Map.GeneratedCover == null ? m_Map.Layer(LandCover.LayerName) : null;
            ForestStands stands = ForestrySession.Current;
            while (m_TintRow < h && m_Watch.Elapsed.TotalMilliseconds < BudgetMs * 0.5)
            {
                float z = d.Min.y + (m_TintRow + 0.5f) * m_TintCell;
                for (int i = 0; i < w; i++)
                {
                    float x = d.Min.x + (i + 0.5f) * m_TintCell;
                    LandCoverKind kind = CoverAt(m_Map, coverLayer, x, z);
                    bool broadleaf = stands != null && stands.TryGetAt(x, z, out Stand s) && s.Kind == TreeKind.Broadleaf;
                    m_TintPixels[m_TintRow * w + i] = Tint(kind, broadleaf);
                }

                m_TintRow++;
            }

            if (m_TintRow < h) return;
            m_TintRow = -1;
            m_Tint.SetPixels32(m_TintPixels);
            m_Tint.Apply(false);
            Shader.SetGlobalTexture(s_CoverTex, m_Tint);
            Shader.SetGlobalVector(s_CoverRect, new Vector4(d.Min.x, d.Min.y, 1f / (w * m_TintCell), 1f / (h * m_TintCell)));
            Shader.SetGlobalFloat(s_CoverActive, 1f);
        }

        /// <summary>The canopy's colour from afar and how much of the ground it covers.</summary>
        internal static Color32 Tint(LandCoverKind kind, bool broadleaf) => kind switch
        {
            LandCoverKind.Woods => broadleaf ? new Color32(62, 96, 40, 230) : new Color32(34, 64, 38, 235),
            LandCoverKind.Heath => new Color32(96, 92, 62, 150),
            LandCoverKind.Wetland => new Color32(88, 104, 64, 140),
            LandCoverKind.Rock => new Color32(122, 118, 110, 150),
            _ => new Color32(0, 0, 0, 0),
        };
    }
}
