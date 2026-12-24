using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Sky
{
    /// <summary>
    /// Street lamps along every road: a pole on the outer walking strip, verge or
    /// shoulder of the road's own cross-section (<see cref="FurnitureSiting"/>, never in a
    /// lane) every <see cref="Spacing"/> metres, staggered from side to side (one row on a
    /// path), with an arm over the carriageway, at real size (8 m high, as EN 13201 residential
    /// streets). At dusk the lamps glow and throw a pool of warm light on
    /// whatever lies under them (a light volume reading the scene depth, so
    /// the light follows the road over slopes, kerbs and junctions with no
    /// seams between segments). Each lamp is the street light column of
    /// core.europe-starter (<see cref="ColumnModel"/>), drawn instanced from
    /// the model's meshes with no GameObject per lamp; a plain pole, arm and
    /// head of boxes stands in while the model loads or when the pack is
    /// missing. A road with automatic lamps (#1146) has them only along the stretches the simulation
    /// lights (<see cref="Simulation.Roads.StreetLighting.LitSpans"/>): through towns, near junctions and
    /// at tunnels, none across open country. No lamps stand over a tunnel; a tunnel is lit inside, a ceiling
    /// row of lights brighter and closer at its portals (road and tram tunnels) or
    /// walkway lights on its wall (railway tunnels, #1152). Reads the road graph, never writes it.
    /// </summary>
    public sealed class StreetLampPresenter : MonoBehaviour
    {
        /// <summary>Distance between lamps on the same side of the road, metres.</summary>
        public const float Spacing = 32f;

        /// <summary>Height of the lamp head above the ground, metres.</summary>
        public const float HeadHeight = 8f;

        /// <summary>How far the arm reaches over the road from the pole, metres: the middle of the column model's LED head.</summary>
        public const float ArmReach = 1.5f;

        /// <summary>
        /// The lamp model: an 8 m column on its origin with its arm and head
        /// reaching along +Z (its front), turned to face the road. Along Z, so
        /// the game's mirroring of glTF X does not change it.
        /// </summary>
        public const string ColumnModel = "core.europe-starter/street-lamp-column";

        const float PoolRadius = 12f;

        /// <summary>Tunnel lights: how far apart along the road (metres), how close in the threshold zone at each portal and how far that reaches.</summary>
        const float TunnelStep = 6f, ThresholdReach = 30f;
        const int InnerEvery = 2;

        /// <summary>A tunnel light's glow radius inside the tunnel and in a threshold zone, and the radius of its pool of light, metres.</summary>
        const float TunnelGlow = 1.2f, ThresholdGlow = 2.0f, TunnelPoolRadius = 7f;

        /// <summary>How far below the tunnel roof a light hangs, metres; and where a railway tunnel's walkway lights are: height above the rails and in from the wall.</summary>
        const float CeilingDrop = 0.4f, WalkwayHeight = 1.5f, WalkwayInset = 0.35f, WalkwayStep = 24f;

        /// <summary>The pool's light volume reaches this far below the road and up to the lamp head.</summary>
        const float PoolBelow = 3f;
        const float HeadGlowRadius = 1.4f;

        Mesh m_Pole, m_Quad, m_Box;
        Material m_PoleMaterial, m_PoolMaterial, m_HeadMaterial;
        readonly List<Matrix4x4> m_Poles = new List<Matrix4x4>();
        readonly List<Matrix4x4> m_Pools = new List<Matrix4x4>();
        readonly List<Matrix4x4> m_Heads = new List<Matrix4x4>();

        /// <summary>Lights inside tunnels: the fixtures (drawn by day too), their glow and their pools of light (at night, with the street lights).</summary>
        readonly List<Matrix4x4> m_Fixtures = new List<Matrix4x4>();
        readonly List<Matrix4x4> m_TunnelHeads = new List<Matrix4x4>();
        readonly List<Matrix4x4> m_TunnelPools = new List<Matrix4x4>();
        Material m_FixtureMaterial;
        readonly List<SitingStrip> m_Strips = new List<SitingStrip>();
        readonly List<(float3 position, float3 direction, bool inside)> m_Samples = new List<(float3, float3, bool)>();

        /// <summary>Each lamp's column model placement, and from it each of the model's parts' matrices (rebuilt with the lamps or the model).</summary>
        readonly List<Matrix4x4> m_Columns = new List<Matrix4x4>();
        AssetModel m_Column;

        /// <summary>The road and the place along it of each lamp of <see cref="Columns"/>, for what hangs on the columns (festive lights, #785).</summary>
        readonly List<(Entity road, int along)> m_ColumnSites = new List<(Entity road, int along)>();

        /// <summary>Where each lamp column stands: its foot, +Z towards the road.</summary>
        internal IReadOnlyList<Matrix4x4> Columns => m_Columns;

        internal IReadOnlyList<(Entity road, int along)> ColumnSites => m_ColumnSites;

        /// <summary>Changes when the lamps are placed again.</summary>
        internal int ColumnsVersion { get; private set; }

        /// <summary>
        /// The same instances sorted into map chunks for drawing (issue #1124), set again when the lamps are placed
        /// again (<see cref="m_ListsDirty"/>) or the column model changes.
        /// </summary>
        readonly ChunkedInstances m_PoleChunks = new ChunkedInstances(), m_PoolChunks = new ChunkedInstances(), m_HeadChunks = new ChunkedInstances();
        readonly ChunkedInstances m_FixtureChunks = new ChunkedInstances(), m_TunnelPoolChunks = new ChunkedInstances(), m_TunnelHeadChunks = new ChunkedInstances();
        readonly List<ChunkedInstances> m_ColumnPartChunks = new List<ChunkedInstances>();
        bool m_ListsDirty = true;

        /// <summary>
        /// Lamp columns and tunnel fixtures farther than this from the camera are not drawn, metres (issue #1124):
        /// there an 8 m column is about four pixels high and a tenth of one wide at 1080p. Their glow and pools of
        /// light are drawn at any distance, so a lit city still shows from afar.
        /// </summary>
        public const float DetailDistance = 2000f;
        uint m_ColumnKey;
        int m_ColumnCatalog = -1;
        int m_ColumnKit = -1; // RegionKitCatalog.InForceVersion the column was picked for (#962)
        bool m_ColumnPartsDirty = true;

        World m_World;
        EntityQuery m_NetworkQuery, m_SegmentQuery;
        uint m_BuiltVersion;
        uint m_BuiltCoverage;
        TerrainMap m_BuiltOn;
        readonly GroundWatch m_Ground = new GroundWatch();

        void Awake()
        {
            m_Pole = BuildPoleMesh();
            m_Quad = BuildQuad();
            m_Box = BuildBox();
            m_PoleMaterial = CityMaterials.Lit(new Color(0.24f, 0.25f, 0.27f), 0.3f);
            Shader glow = Resources.Load<Shader>("Shaders/LampGlow");
            m_PoolMaterial = new Material(Resources.Load<Shader>("Shaders/LampPool")) { name = "Lamp pool", enableInstancing = true };
            m_PoolMaterial.SetColor("_Color", new Color(1f, 0.78f, 0.52f));
            m_PoolMaterial.SetFloat("_Intensity", 0.22f);
            m_PoolMaterial.SetFloat("_Falloff", 1.6f);
            m_HeadMaterial = new Material(glow) { name = "Lamp head", enableInstancing = true };
            m_HeadMaterial.SetColor("_Color", new Color(1f, 0.86f, 0.66f));
            m_HeadMaterial.SetFloat("_Intensity", 1.6f);
            m_HeadMaterial.SetFloat("_Billboard", 1f);
            m_HeadMaterial.SetFloat("_Falloff", 2.5f);
            m_FixtureMaterial = CityMaterials.Unlit(new Color(1f, 0.93f, 0.8f));
        }

        void OnDestroy()
        {
            Destroy(m_Pole);
            Destroy(m_Quad);
            Destroy(m_Box);
            UseDepth(false);
            Destroy(m_PoolMaterial);
            Destroy(m_HeadMaterial);
        }

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.Lamps);
            Rebuild();
            if (m_ListsDirty) ChunkLists();
            bool anyLight = m_Poles.Count > 0 || m_Fixtures.Count > 0;
            bool lit = SkyPresenter.StreetLights > 0.01f && anyLight;
            UseDepth(lit);
            if (m_Fixtures.Count > 0)
            {
                Draw(m_Box, 0, m_FixtureMaterial, m_FixtureChunks, ShadowCastingMode.Off, DetailDistance);
            }

            if (m_Poles.Count == 0)
            {
                if (lit)
                {
                    Draw(m_Box, 0, m_PoolMaterial, m_TunnelPoolChunks, ShadowCastingMode.Off);
                    Draw(m_Quad, 0, m_HeadMaterial, m_TunnelHeadChunks, ShadowCastingMode.Off);
                }

                return;
            }

            AssetModel column = Column();
            if (column != m_Column)
            {
                m_Column = column;
                m_ColumnPartsDirty = true;
            }

            if (m_Column != null)
            {
                if (m_ColumnPartsDirty) BuildColumnParts();
                for (int i = 0; i < m_Column.Parts.Count && i < m_ColumnPartChunks.Count; i++)
                {
                    AssetModel.Part part = m_Column.Parts[i];
                    if (part.Mesh != null && part.Material != null) Draw(part.Mesh, part.SubMesh, part.Material, m_ColumnPartChunks[i], ShadowCastingMode.On, DetailDistance);
                }
            }
            else
            {
                Draw(m_Pole, 0, m_PoleMaterial, m_PoleChunks, ShadowCastingMode.On, DetailDistance);
            }

            if (lit)
            {
                Draw(m_Box, 0, m_PoolMaterial, m_PoolChunks, ShadowCastingMode.Off);
                Draw(m_Quad, 0, m_HeadMaterial, m_HeadChunks, ShadowCastingMode.Off);
                Draw(m_Box, 0, m_PoolMaterial, m_TunnelPoolChunks, ShadowCastingMode.Off);
                Draw(m_Quad, 0, m_HeadMaterial, m_TunnelHeadChunks, ShadowCastingMode.Off);
            }
        }

        /// <summary>
        /// The lamps' and tunnel lights' matrices sorted into map chunks (issue #1124), once each time they are
        /// placed again: each frame only the chunks in view are drawn, instead of every lamp of the map.
        /// </summary>
        void ChunkLists()
        {
            m_ListsDirty = false;
            m_PoleChunks.Set(m_Pole, m_Poles);
            m_PoolChunks.Set(m_Box, m_Pools);
            m_HeadChunks.Set(m_Quad, m_Heads);
            m_FixtureChunks.Set(m_Box, m_Fixtures);
            m_TunnelPoolChunks.Set(m_Box, m_TunnelPools);
            m_TunnelHeadChunks.Set(m_Quad, m_TunnelHeads);
        }

        /// <summary>The pools read the camera's depth texture, which costs a little: asked for only while the lamps are lit.</summary>
        void UseDepth(bool on) => SceneDepth.Use(this, on);

        /// <summary>The lamp column model once loaded (starts loading it), null before then or without the pack.</summary>
        AssetModel Column()
        {
            if (AssetCatalog.Current == null) return null;
            if (m_ColumnCatalog != AssetCatalog.Generation || m_ColumnKit != Core.Regions.RegionKitCatalog.InForceVersion)
            {
                m_ColumnCatalog = AssetCatalog.Generation;
                m_ColumnKit = Core.Regions.RegionKitCatalog.InForceVersion;
                // The region kit's lamp column where it names one (#962, [models] lamp), drawn in the same frame.
                m_ColumnKey = AssetCatalog.Current.Find(Core.Regions.RegionKitCatalog.Model("lamp", ColumnModel))?.Key ?? 0;
            }

            return m_ColumnKey != 0 && AssetModels.TryGet(m_ColumnKey, out AssetModel model) ? model : null;
        }

        /// <summary>Every lamp's matrix for each part of the column model, sorted into map chunks.</summary>
        void BuildColumnParts()
        {
            m_ColumnPartsDirty = false;
            var scratch = new List<Matrix4x4>(m_Columns.Count);
            for (int i = 0; i < m_Column.Parts.Count; i++)
            {
                AssetModel.Part part = m_Column.Parts[i];
                scratch.Clear();
                foreach (Matrix4x4 world in m_Columns) scratch.Add(world * part.Local);
                if (m_ColumnPartChunks.Count <= i) m_ColumnPartChunks.Add(new ChunkedInstances());
                m_ColumnPartChunks[i].Set(part.Mesh, scratch);
            }

            for (int i = m_Column.Parts.Count; i < m_ColumnPartChunks.Count; i++) m_ColumnPartChunks[i].Clear();
        }

        static void Draw(Mesh mesh, int subMesh, Material material, ChunkedInstances instances, ShadowCastingMode shadows, float maxDistance = float.PositiveInfinity)
        {
            var rp = new RenderParams(material) { shadowCastingMode = shadows, receiveShadows = shadows == ShadowCastingMode.On };
            instances.Draw(rp, mesh, subMesh, maxDistance);
        }

        void Rebuild()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            if (m_World != world)
            {
                m_World = world;
                m_NetworkQuery = world.EntityManager.CreateEntityQuery(typeof(RoadNetwork));
                m_SegmentQuery = world.EntityManager.CreateEntityQuery(typeof(RoadSegment));
                m_BuiltVersion = 0;
                m_Poles.Clear();
                m_Columns.Clear();
                m_ColumnSites.Clear();
                ColumnsVersion++;
                m_Pools.Clear();
                m_Heads.Clear();
                ClearTunnelLights();
                m_ColumnPartsDirty = true;
                m_ListsDirty = true;
            }

            TerrainMap map = MapSession.Current;
            if (!m_NetworkQuery.TryGetSingleton(out RoadNetwork network))
            {
                return;
            }

            // The ground, only where the lamps read it (issue #1028); and the automatic roads' lit stretches,
            // which change as the town grows along them (#1146).
            if (network.Version == m_BuiltVersion && map == m_BuiltOn && !m_Ground.Moved(map) &&
                Simulation.Roads.StreetLighting.CoverageVersion(m_World.EntityManager) == m_BuiltCoverage)
            {
                return;
            }

            // Every road at once: that waits for a city import's last batch of streets (issue #1100).
            if (map == m_BuiltOn && OpenSquare.Simulation.Roads.RoadImport.Holding(m_World.EntityManager))
            {
                return;
            }

            m_BuiltVersion = network.Version;
            m_BuiltCoverage = Simulation.Roads.StreetLighting.CoverageVersion(m_World.EntityManager);
            m_BuiltOn = map;
            m_Poles.Clear();
            m_Columns.Clear();
            m_ColumnSites.Clear();
            ColumnsVersion++;
            m_Pools.Clear();
            m_Heads.Clear();
            ClearTunnelLights();
            m_ColumnPartsDirty = true;
            m_ListsDirty = true;

            using GroundWatches.ReadScope reading = m_Ground.Watching(map);
            EntityManager em = m_World.EntityManager;
            bool hasMap = MapSession.HasMap;
            using NativeArray<RoadSegment> segments = m_SegmentQuery.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            using NativeArray<Entity> segmentEntities = m_SegmentQuery.ToEntityArray(Allocator.Temp);
            for (int si = 0; si < segments.Length; si++)
            {
                RoadSegment segment = segments[si];
                Entity entity = segmentEntities[si];
                // A landmark's decks (#591) are lit by the lamps its model draws.
                CrossSection section = SegmentCrossSection.Read(em, entity);
                if (section == null || section.Lanes.Count == 0 || Simulation.Roads.RoadNetworkEditor.IsLandmarkDeck(em, entity))
                {
                    continue;
                }

                // How far under the ground the road is in its tunnel: never (infinity) for a road in the open.
                float tunnelFrom = hasMap ? Simulation.Underground.UndergroundTunnels.TunnelFrom(em, entity) : float.PositiveInfinity;
                bool tunnelled = !float.IsPositiveInfinity(tunnelFrom) && segment.Vertical.Tunnels();
                if (tunnelled && !section.Unlit)
                {
                    AddTunnelLights(segment, section, tunnelFrom);
                }

                // Railways and tram track of their own are not lit like streets, nor a road whose lamps
                // the player turned off (#435); an automatic road only along its lit stretches (#1146).
                if (section.Lit)
                {
                    IReadOnlyList<LampCoverage.LitSpan> spans = section.LampsAuto ? Simulation.Roads.StreetLighting.LitSpans(em, entity) : null;
                    if (spans == null || spans.Count > 0)
                    {
                        AddLamps(entity, segment, section, hasMap, tunnelled ? tunnelFrom : float.PositiveInfinity, spans);
                    }
                }
            }
        }

        /// <summary>
        /// The street lamps of a road: staggered from side to side, a lamp every half spacing, on the
        /// outer strip of the road's own cross-section (<see cref="FurnitureSiting"/>); a path has one row on
        /// one side. None where the road is in a tunnel (<paramref name="tunnelFrom"/>, infinity for none),
        /// and on a viaduct they stand on the deck. With <paramref name="spans"/> (an automatic road's lit
        /// stretches, fractions of its whole curve), only within them.
        /// </summary>
        void AddLamps(Entity road, in RoadSegment segment, CrossSection section, bool hasMap, float tunnelFrom, IReadOnlyList<LampCoverage.LitSpan> spans)
        {
            Bezier3 curve = segment.TrimmedCurve;
            float length = curve.Length();
            if (length < Spacing * 0.5f)
            {
                return;
            }

            m_Strips.Clear();
            foreach (LaneSpec lane in section.Lanes) m_Strips.Add(new SitingStrip(lane.Type, lane.Width));
            bool single = FurnitureSiting.SingleRow(m_Strips);
            float rightOffset = FurnitureSiting.PoleOffset(m_Strips, true), leftOffset = FurnitureSiting.PoleOffset(m_Strips, false);
            float rowSide = FurnitureSiting.RowOnRight(m_Strips) ? 1f : -1f;

            float each = single ? Spacing : Spacing * 0.5f;
            int count = Mathf.Max(1, Mathf.FloorToInt(length / each));
            float step = length / count;
            for (int i = 0; i < count; i++)
            {
                float t = (i + 0.5f) * step / length;
                float side = single ? rowSide : i % 2 == 0 ? 1f : -1f;
                // The trimmed curve's t on the whole curve, where the lit stretches are measured.
                if (spans != null && !LampCoverage.Covers(spans, segment.StartT + t * (segment.EndT - segment.StartT)))
                {
                    continue;
                }

                float3 centre = curve.Position(t);
                if (hasMap && segment.Vertical.Tunnels() && MapSession.GroundHeight(centre.x, centre.z) - centre.y >= tunnelFrom)
                {
                    continue;
                }

                float3 direction = curve.Direction(t);
                float3 right = Bezier3.RightOf(direction) * side;
                float3 pole = centre + right * (side > 0f ? rightOffset : leftOffset);
                float ground = MapSession.GroundHeight(pole.x, pole.z);
                // On a viaduct the lamp stands on the deck, not on the ground far below it.
                bool onDeck = hasMap && segment.Vertical.Elevates() && centre.y - MapSession.GroundHeight(centre.x, centre.z) >= RoadEngineering.ViaductFrom;
                if (onDeck)
                {
                    ground = centre.y;
                }

                Vector3 basePosition = new Vector3(pole.x, ground, pole.z);
                // The stand-in pole's arm is its local -X; point it back over the road.
                Quaternion rotation = Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.z), Vector3.up)
                                      * Quaternion.Euler(0f, side < 0f ? 180f : 0f, 0f);
                m_Poles.Add(Matrix4x4.TRS(basePosition, rotation, Vector3.one));
                // The column model's arm is its +Z: towards the road.
                m_Columns.Add(Matrix4x4.TRS(basePosition, Quaternion.LookRotation(new Vector3(-right.x, 0f, -right.z), Vector3.up), Vector3.one));
                m_ColumnSites.Add((road, i));

                float3 head = pole - right * ArmReach;
                float roadHeight = onDeck ? centre.y : MapSession.GroundHeight(head.x, head.z);
                m_Heads.Add(Matrix4x4.TRS(new Vector3(head.x, ground + HeadHeight - 0.2f, head.z), Quaternion.identity, Vector3.one * HeadGlowRadius));
                // A box from below the road up to the lamp head, the pool's radius across.
                float top = ground + HeadHeight, bottom = roadHeight - PoolBelow;
                m_Pools.Add(Matrix4x4.TRS(new Vector3(head.x, (top + bottom) * 0.5f, head.z), Quaternion.identity,
                    new Vector3(PoolRadius, (top - bottom) * 0.5f, PoolRadius)));
            }
        }

        /// <summary>
        /// Lights inside a tunnel (#1152). A road or tram tunnel has two rows of fixtures under its roof, over
        /// the carriageway, every other sample (12 m) inside and at every sample (6 m) and larger in the
        /// threshold zone at each portal, as tunnel lighting is. A railway tunnel has only walkway lights, low on
        /// its wall, every <see cref="WalkwayStep"/> metres, alternating sides.
        /// </summary>
        void AddTunnelLights(in RoadSegment segment, CrossSection section, float tunnelFrom)
        {
            Bezier3 curve = segment.TrimmedCurve;
            float length = curve.Length();
            if (length < 1f)
            {
                return;
            }

            bool rail = section.Network == Core.Roads.Lanes.TrackNetwork.Rail;
            float step = rail ? WalkwayStep : TunnelStep;
            int count = Mathf.Max(1, Mathf.RoundToInt(length / step));
            step = length / count;
            m_Samples.Clear();
            for (int i = 0; i <= count; i++)
            {
                float t = i * step / length;
                float3 p = curve.Position(t);
                float3 d = curve.Direction(t);
                bool inside = MapSession.GroundHeight(p.x, p.z) - p.y >= tunnelFrom;
                m_Samples.Add((p, d, inside));
            }

            float2 edges = section.CarriagewayEdges();
            float clearance = RoadEngineering.MinClearance(section.Class);
            int reach = Mathf.CeilToInt(ThresholdReach / step);
            for (int i = 0; i < m_Samples.Count; i++)
            {
                (float3 p, float3 d, bool inside) = m_Samples[i];
                if (!inside)
                {
                    continue;
                }

                float3 right = Bezier3.RightOf(d);
                if (rail)
                {
                    // Walkway lights: on the wall, one side then the other.
                    float x = (i % 2 == 0 ? 1f : -1f) * (section.HalfWidth - WalkwayInset);
                    float3 at = p + right * x;
                    AddTunnelLight(at + new float3(0f, WalkwayHeight, 0f), d, TunnelGlow * 0.6f, 4f, 0.5f);
                    continue;
                }

                bool threshold = false;
                for (int k = Mathf.Max(0, i - reach); k <= Mathf.Min(m_Samples.Count - 1, i + reach) && !threshold; k++)
                {
                    threshold = !m_Samples[k].inside;
                }

                if (!threshold && i % InnerEvery != 0)
                {
                    continue;
                }

                float glow = threshold ? ThresholdGlow : TunnelGlow;
                float roof = p.y + math.max(4.5f, clearance) - CeilingDrop;
                for (int row = 0; row < 2; row++)
                {
                    float x = math.lerp(edges.x, edges.y, row == 0 ? 0.25f : 0.75f);
                    float3 at = p + right * x;
                    AddTunnelLight(new float3(at.x, roof, at.z), d, glow, roof - p.y + 1f, 0.3f);
                }
            }
        }

        /// <summary>One tunnel light: a flat fixture along the road, its glow and a pool of light below it down to <paramref name="below"/> metres.</summary>
        void AddTunnelLight(float3 at, float3 direction, float glow, float below, float fixtureHalfLength)
        {
            Quaternion yaw = Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.z) + Vector3.forward * 1e-4f, Vector3.up);
            m_Fixtures.Add(Matrix4x4.TRS(new Vector3(at.x, at.y, at.z), yaw, new Vector3(0.12f, 0.04f, fixtureHalfLength)));
            m_TunnelHeads.Add(Matrix4x4.TRS(new Vector3(at.x, at.y - 0.1f, at.z), Quaternion.identity, Vector3.one * glow));
            float top = at.y, bottom = at.y - below;
            m_TunnelPools.Add(Matrix4x4.TRS(new Vector3(at.x, (top + bottom) * 0.5f, at.z), Quaternion.identity,
                new Vector3(TunnelPoolRadius, (top - bottom) * 0.5f, TunnelPoolRadius)));
        }

        void ClearTunnelLights()
        {
            m_Fixtures.Clear();
            m_TunnelHeads.Clear();
            m_TunnelPools.Clear();
        }

        /// <summary>A unit quad from -1 to 1 in X and Y, UVs 0 to 1.</summary>
        static Mesh BuildQuad()
        {
            var mesh = new Mesh { name = "Glow quad" };
            mesh.SetVertices(new List<Vector3> { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            mesh.RecalculateBounds();
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
            return mesh;
        }

        /// <summary>A cube from -1 to 1, for light volumes (the pools, the cursor spotlight).</summary>
        internal static Mesh BuildBox()
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            AddBox(vertices, normals, triangles, Vector3.zero, Vector3.one * 2f);
            var mesh = new Mesh { name = "Light volume" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// The stand-in while the column model loads: a pole from the ground to
        /// the head height, with an arm along local -X reaching over the road
        /// and a flat lamp housing at its end.
        /// </summary>
        static Mesh BuildPoleMesh()
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            AddBox(vertices, normals, triangles, new Vector3(0f, HeadHeight * 0.5f, 0f), new Vector3(0.16f, HeadHeight, 0.16f));
            AddBox(vertices, normals, triangles, new Vector3(-ArmReach * 0.5f, HeadHeight - 0.05f, 0f), new Vector3(ArmReach, 0.08f, 0.08f));
            AddBox(vertices, normals, triangles, new Vector3(-ArmReach, HeadHeight - 0.12f, 0f), new Vector3(0.6f, 0.12f, 0.3f));
            var mesh = new Mesh { name = "Street lamp" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static void AddBox(List<Vector3> v, List<Vector3> n, List<int> t, Vector3 centre, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            Vector3[] faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (Vector3 normal in faces)
            {
                Vector3 a = normal.x != 0f ? Vector3.up : Vector3.right;
                Vector3 b = Vector3.Cross(normal, a);
                int start = v.Count;
                for (int i = 0; i < 4; i++)
                {
                    float sa = i == 0 || i == 3 ? -1f : 1f;
                    float sb = i < 2 ? -1f : 1f;
                    Vector3 p = normal + a * sa + b * sb;
                    v.Add(centre + Vector3.Scale(p, h));
                    n.Add(normal);
                }

                t.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            }
        }
    }
}
