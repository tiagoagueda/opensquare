using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Underground
{
    /// <summary>
    /// Draws the tunnels (#1679). For every bore of <see cref="TunnelBoreRegistry"/>, whoever has it: its entrance, the ground
    /// cut open at the mouths near the camera (<see cref="TunnelEntranceDrawer"/>), and the inside of what can be looked into
    /// (<see cref="TunnelInsideDrawer"/>). It hands over the road and railway tunnels' own (<see cref="RoadTunnelBores"/>).
    /// For those also the safety works along each run (#226): fan houses over the ventilation shafts, exit houses over the
    /// stair shafts, always there; and the shafts, the cross-passages and the strips of lights along the crowns, which only
    /// the underground view shows. A floating tunnel's tube, with its cables or floats, is drawn in the open water.
    /// True scale, sized from the tunnel's bores. Presentation only.
    /// </summary>
    public sealed class TunnelPresenter : MonoBehaviour
    {
        /// <summary>The fan house over a ventilation shaft: its length (+Z) along the road, the stack at its +Z end (FanHouse* in TunnelWorks; Tools/assets/europe_underground.py).</summary>
        public const string FanHouseModel = "core.europe-underground/tunnel-fan-house";

        /// <summary>The exit house over a stair shaft: its door (+Z) towards the road above the tunnel.</summary>
        public const string ExitHouseModel = "core.europe-underground/tunnel-exit-house";

        // What stands in the open, and what is seen in the underground view alone.
        const int ConcreteSubMesh = 0, MouthSubMesh = 1, SteelSubMesh = 2, BuriedSubMesh = 3, LightSubMesh = 4, SubMeshes = 5;

        /// <summary>Metres between the cables or floats that hold a floating tunnel (estimate: none has been built; studies have 100 to 200).</summary>
        const float MooringSpacing = 150f;

        readonly List<Vector3> m_Vertices = new List<Vector3>();
        readonly List<Vector3> m_Normals = new List<Vector3>();
        readonly List<int>[] m_Triangles = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };

        Mesh m_Mesh;
        Material[] m_Materials;
        readonly RoadTunnelBores m_Bores = new RoadTunnelBores();
        TunnelEntranceDrawer m_Entrances;
        TunnelInsideDrawer m_Insides;
        World m_World;
        EntityQuery m_NetworkQuery;
        EntityQuery m_TunnelQuery;
        uint m_BuiltVersion = uint.MaxValue;
        TerrainMap m_BuiltOn;
        readonly GroundWatch m_Ground = new GroundWatch();
        uint m_BuiltPower = uint.MaxValue;
        EntityQuery m_RunningQuery;
        int m_BuiltWorks, m_WorksNow;
        float m_NextLook;
        int m_BuiltHalls;

        /// <summary>The houses drawn as their models: where, and turned how far (degrees from +Z).</summary>
        readonly List<(string model, Vector3 at, float yaw)> m_Houses = new List<(string, Vector3, float)>();

        /// <summary>Whether every house is drawn as its model (none waits as a box for the model to load).</summary>
        bool m_HousesReady = true;
        int m_Models = -1;

        /// <summary>Entrances of all bores; twin bores share one.</summary>
        public int PortalCount => m_Entrances?.Count ?? 0;

        /// <summary>Sections of bore whose inside was drawn last frame.</summary>
        public int InsideCount => m_Insides?.Drawn ?? 0;

        /// <summary>Whether the camera is in a tunnel.</summary>
        public static bool CameraInside { get; private set; }

        /// <summary>The bore the camera is in, or null: which tunnel is heard from there (#1932).</summary>
        public static TunnelBore CameraBore { get; private set; }

        static readonly int s_CameraInTunnel = Shader.PropertyToID("_OsCameraInTunnel");

        /// <summary>Shafts and cross-passages drawn at the last build.</summary>
        public int WorksCount { get; private set; }

        /// <summary>Junction chambers below ground (caverns and boxes, #1153) lit at the last build.</summary>
        public int ChamberCount { get; private set; }

        readonly List<Entity> m_Nodes = new List<Entity>();
        readonly HashSet<Entity> m_SeenNodes = new HashSet<Entity>();
        readonly List<Entity> m_ChamberArms = new List<Entity>();

        readonly HashSet<float2> m_LitRings = new HashSet<float2>();

        readonly List<TunnelWork> m_Works = new List<TunnelWork>();

        void Awake()
        {
            m_Materials = new[]
            {
                CityMaterials.Lit(new Color(0.66f, 0.65f, 0.62f)),
                CityMaterials.Unlit(new Color(0.04f, 0.04f, 0.05f)),
                CityMaterials.Lit(new Color(0.36f, 0.38f, 0.40f), 0.4f),
                CityMaterials.Lit(new Color(0.66f, 0.65f, 0.62f)),
                CityMaterials.Unlit(new Color(1.0f, 0.86f, 0.55f)),
            };
            m_Mesh = new Mesh { name = "Road tunnels", indexFormat = IndexFormat.UInt32 };
            var parts = new Material[TunnelMesh.Parts];
            parts[(int)TunnelPart.Concrete] = m_Materials[ConcreteSubMesh];
            parts[(int)TunnelPart.Stone] = CityMaterials.Lit(new Color(0.52f, 0.48f, 0.42f));
            parts[(int)TunnelPart.Dark] = m_Materials[MouthSubMesh];
            parts[(int)TunnelPart.Steel] = m_Materials[SteelSubMesh];
            m_Entrances = new TunnelEntranceDrawer(parts);
            m_Insides = new TunnelInsideDrawer();
        }

        void OnEnable() => TunnelBoreRegistry.Register(m_Bores);

        void OnDisable()
        {
            TunnelBoreRegistry.Unregister(m_Bores);
            m_Entrances?.Clear();
            m_Insides?.Clear();
            SceneDepth.Use(m_Insides, false);
            CameraInside = false;
            CameraBore = null;
            Shader.SetGlobalFloat(s_CameraInTunnel, 0f);
        }

        void OnDestroy()
        {
            m_Insides?.Destroy();
            Destroy(m_Mesh);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            CameraInside = false;
            CameraBore = null;
            TunnelBoreRegistry.Clear();
        }

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.Tunnels);
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            if (m_World != world)
            {
                m_World = world;
                m_NetworkQuery = em.CreateEntityQuery(typeof(RoadNetwork));
                m_TunnelQuery = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
                m_RunningQuery = em.CreateEntityQuery(ComponentType.ReadOnly<TunnelRunning>());
                m_BuiltVersion = uint.MaxValue;
            }

            TerrainMap map = MapSession.Current;
            uint version = m_NetworkQuery.TryGetSingleton(out RoadNetwork network) ? network.Version : 0u;
            // Until a house's model has loaded it is a box: build again as models arrive.
            bool modelsArrived = !m_HousesReady && AssetModels.Version != m_Models;
            // Stations change without the roads.
            int halls = StationHalls.Signature(em);
            // Every road at once: that waits for a city import's last batch of streets (issue #1100).
            bool waits = map == m_BuiltOn && TunnelPower.Version == m_BuiltPower && halls == m_BuiltHalls && !modelsArrived && OpenSquare.Simulation.Roads.RoadImport.Holding(em);
            if ((version != m_BuiltVersion || map != m_BuiltOn || m_Ground.Moved(map) || TunnelPower.Version != m_BuiltPower || halls != m_BuiltHalls || modelsArrived || EntranceWorks(em) != m_BuiltWorks) && !waits)
            {
                m_BuiltWorks = m_WorksNow;
                m_BuiltPower = TunnelPower.Version;
                m_BuiltHalls = halls;
                m_BuiltVersion = version;
                m_BuiltOn = map;
                m_Models = AssetModels.Version;
                using (m_Ground.Watching(map)) Rebuild(em, map); // the ground, only where it was read (issue #1028)
            }

            DrawWorks();
            DrawBores(map);

            foreach ((string model, Vector3 at, float yaw) in m_Houses)
            {
                // Packages reloaded: back to boxes until the model is there again.
                if (!AssetModels.Draw(model, at, yaw)) m_HousesReady = false;
            }
        }

        /// <summary>A number for the entrances being built now: another when works start or end. Looked up twice a second.</summary>
        int EntranceWorks(EntityManager em)
        {
            if (Time.unscaledTime < m_NextLook) return m_WorksNow;
            m_NextLook = Time.unscaledTime + 0.5f;
            m_WorksNow = 0;
            if (m_RunningQuery.IsEmptyIgnoreFilter) return 0;
            using NativeArray<Entity> segments = m_RunningQuery.ToEntityArray(Allocator.Temp);
            foreach (Entity e in segments)
            {
                TunnelRunning r = em.GetComponentData<TunnelRunning>(e);
                if (r.StartUntilMs == 0 && r.EndUntilMs == 0) continue;
                // Added up, whatever order they come in.
                m_WorksNow = unchecked(m_WorksNow + (int)math.hash(new int4(e.Index, r.StartUntilMs != 0 ? 1 + (int)r.StartKind : 0, r.EndUntilMs != 0 ? 1 + (int)r.EndKind : 0,
                    (int)(r.StartHood * 8f) * 4096 + (int)(r.EndHood * 8f))));
            }

            return m_WorksNow;
        }

        void DrawWorks()
        {
            bool buried = UndergroundView.Mode != UndergroundViewMode.Off;
            for (int i = 0; i < SubMeshes; i++)
            {
                if ((i >= BuriedSubMesh && !buried) || m_Mesh.subMeshCount <= i || m_Mesh.GetIndexCount(i) == 0) continue;
                var p = new RenderParams(m_Materials[i]) { layer = gameObject.layer, shadowCastingMode = i < BuriedSubMesh ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true };
                Graphics.RenderMesh(p, m_Mesh, i, Matrix4x4.identity);
            }
        }

        /// <summary>Entrances and insides, by where the camera is. A city without tunnels costs a look at an empty list.</summary>
        void DrawBores(TerrainMap map)
        {
            TunnelBoreRegistry.Refresh();
            Camera camera = Camera.main;
            if (camera == null || map == null) return;
            Vector3 eye = camera.transform.position;
            bool inside = TunnelBoreRegistry.TryLocate(new System.Numerics.Vector3(eye.x, eye.y, eye.z), 0.2f, out BoreSpot spot);
            CameraBore = spot.Bore;
            if (inside != CameraInside)
            {
                CameraInside = inside;
                Shader.SetGlobalFloat(s_CameraInTunnel, inside ? 1f : 0f);
            }

            m_Entrances.Update(map, eye);
            // The underground view shows the works by their outlines, over everything: the insides would only be in its way.
            bool insides = UndergroundView.Mode == UndergroundViewMode.Off || inside;
            m_Entrances.Draw(insides, gameObject.layer);
            if (insides) m_Insides.Draw(m_Entrances, inside ? spot.Bore : null, spot.Along, gameObject.layer);
            else m_Insides.Rest();
        }

        void Rebuild(EntityManager em, TerrainMap map)
        {
            m_Vertices.Clear();
            m_Normals.Clear();
            foreach (List<int> t in m_Triangles) t.Clear();
            WorksCount = 0;
            ChamberCount = 0;
            m_Nodes.Clear();
            m_SeenNodes.Clear();
            m_LitRings.Clear();
            m_Houses.Clear();
            m_HousesReady = true;

            if (map != null)
            {
                using NativeArray<Entity> segments = m_TunnelQuery.ToEntityArray(Allocator.Temp);
                m_Bores.Read(em, segments, map);
                foreach (Entity e in segments)
                {
                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    if (s.Vertical.Tunnels())
                    {
                        AddTunnel(em, e, s, map);
                        if (m_SeenNodes.Add(s.Start)) m_Nodes.Add(s.Start);
                        if (m_SeenNodes.Add(s.End)) m_Nodes.Add(s.End);
                    }
                }

                foreach (Entity node in m_Nodes)
                {
                    AddChamber(em, node, map);
                }
            }

            else
            {
                m_Bores.Clear();
            }

            m_Mesh.Clear();
            m_Mesh.SetVertices(m_Vertices);
            m_Mesh.SetNormals(m_Normals);
            m_Mesh.subMeshCount = m_Triangles.Length;
            for (int i = 0; i < m_Triangles.Length; i++)
            {
                m_Mesh.SetTriangles(m_Triangles[i], i, calculateBounds: false);
            }

            m_Mesh.RecalculateBounds();
        }

        void AddTunnel(EntityManager em, Entity e, in RoadSegment s, TerrainMap map)
        {
            CrossSection cross = SegmentCrossSection.Read(em, e);
            RoadTunnel how = em.HasComponent<RoadTunnel>(e)
                ? em.GetComponentData<RoadTunnel>(e)
                : new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = TunnelLayout.Auto };
            float3[] profile = RoadGrading.CurveProfile(s.Curve);
            bool[] tunnel = UndergroundTunnels.InTunnel(em, e, map, profile);
            bool lit = TunnelPower.IsPowered(e);   // without power, a tunnel is dark
            foreach ((int first, int last) in UndergroundTunnels.Runs(tunnel))
            {
                float length = 0f;
                for (int k = first + 1; k <= last; k++) length += math.distance(profile[k - 1].xz, profile[k].xz);
                TunnelSection bores = UndergroundTunnels.SectionOf(em, e, cross, how, length);

                for (int k = first + 1; k <= last && lit; k++)
                {
                    AddLights(profile[k - 1], profile[k], bores);
                }

                AddWorks(cross, profile, first, last, bores, map);
                if (how.Method == DigMethod.Floating) AddFloating(profile, first, last, bores, how.Mooring, map);
            }
        }

        /// <summary>
        /// The lights of a junction's chamber below ground (#1153): strips under
        /// its roof along its length, a bore's width apart, lit when one of the
        /// tunnels meeting there has power. The chamber itself is drawn by the
        /// underground view from its envelope, as the tubes are.
        /// </summary>
        void AddChamber(EntityManager em, Entity node, TerrainMap map)
        {
            JunctionChamber chamber = UndergroundTunnels.ChamberAt(em, node, map, m_ChamberArms);
            if (!chamber.Exists)
            {
                return;
            }

            ChamberCount++;
            bool lit = false;
            foreach (Entity arm in m_ChamberArms) lit |= TunnelPower.IsPowered(arm);
            if (!lit) return;
            if (chamber.IsRing)
            {
                // Once for the ring, whichever of its nodes comes first.
                if (!m_LitRings.Add(new float2(chamber.Centre.X, chamber.Centre.Y))) return;
                float radius = (chamber.CoreRadius + chamber.OuterRadius) * 0.5f, height = chamber.Roof - 0.6f;
                float3 On(int i, float r)
                {
                    math.sincos(2f * math.PI * i / ChamberOutlines.RingPoints, out float sin, out float cos);
                    return new float3(chamber.Centre.X + cos * r, height, chamber.Centre.Y + sin * r);
                }

                for (int i = 0; i < ChamberOutlines.RingPoints; i++) AddQuad(LightSubMesh, On(i, radius - 0.15f), On(i, radius + 0.15f), On(i + 1, radius + 0.15f), On(i + 1, radius - 0.15f), new float3(0f, -1f, 0f));
                return;
            }

            if (chamber.Slices != null)
            {
                // Along the middle of each piece, under its own crown.
                foreach (ChamberSlice s in chamber.Slices)
                {
                    float3 a0 = new float3(s.A.X, s.Roof - 0.6f, s.A.Y), b0 = new float3(s.B.X, s.Roof - 0.6f, s.B.Y);
                    float2 d = math.normalizesafe(b0.xz - a0.xz);
                    float3 r0 = new float3(d.y, 0f, -d.x) * 0.15f;
                    AddQuad(LightSubMesh, a0 - r0, a0 + r0, b0 + r0, b0 - r0, new float3(0f, -1f, 0f));
                }

                return;
            }

            var forward = new float3(chamber.Forward.X, 0f, chamber.Forward.Y);
            var across = new float3(chamber.Forward.Y, 0f, -chamber.Forward.X);
            var centre = new float3(chamber.Centre.X, 0f, chamber.Centre.Y);
            float crown = chamber.Kind == ChamberKind.Cavern ? math.min(TunnelJunctions.MaxCrownRise, chamber.Width * TunnelJunctions.CrownRiseShare) : 0f;
            float half = math.max(0.5f, chamber.Length * 0.5f - 1f);
            int strips = math.max(1, (int)math.round(chamber.Width / 6f));
            for (int i = 0; i < strips; i++)
            {
                float x = (i - (strips - 1) * 0.5f) * (chamber.Width / strips);
                // Higher towards the middle under a cavern's arched roof.
                float y = chamber.Roof - crown * (2f * math.abs(x) / math.max(1f, chamber.Width)) * 2f - 0.6f;
                y = math.max(y, chamber.Roof - crown - 0.6f);
                float3 a = centre + across * x - forward * half + new float3(0f, y, 0f);
                float3 b = centre + across * x + forward * half + new float3(0f, y, 0f);
                float3 r = across * 0.15f;
                AddQuad(LightSubMesh, a - r, a + r, b + r, b - r, new float3(0f, -1f, 0f));
            }
        }

        /// <summary>
        /// The run's safety works, placed as the rules equip it
        /// (<see cref="UndergroundTunnels.Works"/>): a ventilation shaft up from
        /// the crown to a fan house with its stack, a stair shaft beside a single
        /// bore to an exit house with a door, a passage between each pair of
        /// twin bores. The shafts and passages lie below ground, where the
        /// underground view shows them; lay-bys widen the bore and are left to
        /// the underground view's envelopes.
        /// </summary>
        void AddWorks(CrossSection cross, float3[] profile, int first, int last, in TunnelSection bores, TerrainMap map)
        {
            m_Works.Clear();
            UndergroundTunnels.Works(cross, profile, first, last, bores, m_Works);
            foreach (TunnelWork w in m_Works)
            {
                var p = new float3(w.Point.X, w.Point.Y, w.Point.Z);
                var along = new float3(w.Forward.X, 0f, w.Forward.Y);
                var across = new float3(w.Forward.Y, 0f, -w.Forward.X);
                float crown = p.y + bores.CentreAbove + bores.OuterHeight * 0.5f;
                switch (w.Kind)
                {
                    case TunnelWorkKind.VentilationShaft:
                    {
                        WorksCount++;
                        float ground = map.HeightAt(p.xz);
                        float half = TunnelWorks.VentilationShaftSize * 0.5f;
                        if (ground > crown + 0.5f)
                        {
                            AddBox(BuriedSubMesh, p, along * half, across * half, crown, ground);
                        }

                        if (AssetModels.TryGet(FanHouseModel, out _))
                        {
                            // The model's length runs along +Z, its stack at the +Z end quarter, as the box's stack below.
                            m_Houses.Add((FanHouseModel, new Vector3(p.x, ground, p.z), AssetModels.YawOf(along.xz)));
                            break;
                        }

                        m_HousesReady = false;   // a box while the model loads (or without core.europe-underground)
                        float3 hl = along * (TunnelWorks.FanHouseLength * 0.5f), hw = across * (TunnelWorks.FanHouseWidth * 0.5f);
                        float roof = ground + TunnelWorks.FanHouseHeight;
                        AddBox(ConcreteSubMesh, p, hl, hw, Footing(map, p, hl, hw), roof);

                        // The exhaust stack, its dark outlet on top, and louvres along the long sides.
                        float3 stack = p + along * (TunnelWorks.FanHouseLength * 0.25f);
                        float stackTop = roof + 6f;
                        AddBox(ConcreteSubMesh, stack, along * 2.5f, across * 2.5f, roof, stackTop);
                        AddQuad(MouthSubMesh, Lift(stack - along * 2f - across * 2f, stackTop + 0.02f), Lift(stack + along * 2f - across * 2f, stackTop + 0.02f),
                            Lift(stack + along * 2f + across * 2f, stackTop + 0.02f), Lift(stack - along * 2f + across * 2f, stackTop + 0.02f), new float3(0f, 1f, 0f));
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float3 face = p + across * (side * (TunnelWorks.FanHouseWidth * 0.5f + 0.02f));
                            float3 l = along * (TunnelWorks.FanHouseLength * 0.35f);
                            AddQuad(MouthSubMesh, Lift(face - l, roof - 3f), Lift(face + l, roof - 3f), Lift(face + l, roof - 1f), Lift(face - l, roof - 1f), across * side);
                        }

                        break;
                    }

                    case TunnelWorkKind.ExitShaft:
                    {
                        WorksCount++;
                        float offset = TunnelWorks.ExitShaftOffset(bores);
                        float3 c = p + across * offset;
                        float ground = map.HeightAt(c.xz);
                        float half = TunnelWorks.ExitShaftSize * 0.5f;
                        float floor = p.y - 0.5f;
                        if (ground > floor + 1f)
                        {
                            AddBox(BuriedSubMesh, c, along * half, across * half, floor, ground);
                        }

                        // The adit from the bore's wall to the stairs.
                        float wall = bores.RightFace;
                        float3 adit = p + across * ((wall + offset - half) * 0.5f);
                        AddBox(BuriedSubMesh, adit, across * ((offset - half - wall) * 0.5f + 0.1f), along * (TunnelWorks.CrossPassageWidth * 0.5f),
                            floor, floor + TunnelWorks.CrossPassageHeight);

                        // The exit house, its door facing the road above the tunnel.
                        if (AssetModels.TryGet(ExitHouseModel, out _))
                        {
                            m_Houses.Add((ExitHouseModel, new Vector3(c.x, ground, c.z), AssetModels.YawOf((-across).xz)));
                            break;
                        }

                        m_HousesReady = false;
                        float3 hh = along * (TunnelWorks.ExitHouseSize * 0.5f), hw = across * (TunnelWorks.ExitHouseSize * 0.5f);
                        AddBox(ConcreteSubMesh, c, hh, hw, Footing(map, c, hh, hw), ground + TunnelWorks.ExitHouseHeight);
                        float3 door = c - across * (TunnelWorks.ExitHouseSize * 0.5f + 0.02f);
                        AddQuad(MouthSubMesh, Lift(door - along * 0.6f, ground), Lift(door + along * 0.6f, ground),
                            Lift(door + along * 0.6f, ground + 2.2f), Lift(door - along * 0.6f, ground + 2.2f), -across);
                        break;
                    }

                    case TunnelWorkKind.CrossPassage:
                        if (bores.Shape == TunnelShape.Box)
                        {
                            break;   // the cells of a box share a wall: a door in it, nothing to draw outside
                        }

                        // Between twin bores, or from a single one to its service bore (as TunnelWorks.Volumes).
                        int passages = bores.Bores > 1 ? bores.Bores - 1 : bores.HasService ? 1 : 0;
                        for (int b = 0; b < passages; b++)
                        {
                            float from = bores.BoreOffset(b) + bores.OuterWidth * 0.5f;
                            float to = bores.Bores > 1 ? bores.BoreOffset(b + 1) - bores.OuterWidth * 0.5f : bores.ServiceOffset - bores.ServiceOuter * 0.5f;
                            if (to - from < 0.1f)
                            {
                                continue;
                            }

                            WorksCount++;
                            float3 mid = p + across * ((from + to) * 0.5f);
                            AddBox(BuriedSubMesh, mid, across * ((to - from) * 0.5f + 0.3f), along * (TunnelWorks.CrossPassageWidth * 0.5f),
                                p.y - 0.3f, p.y - 0.3f + TunnelWorks.CrossPassageHeight);
                        }

                        break;
                }
            }
        }

        /// <summary>The lowest ground under a building's corners, less half a metre, so it never floats on a slope.</summary>
        static float Footing(TerrainMap map, float3 c, float3 halfAlong, float3 halfAcross)
        {
            float low = map.HeightAt(c.xz);
            for (int i = -1; i <= 1; i += 2)
            {
                for (int j = -1; j <= 1; j += 2)
                {
                    low = math.min(low, map.HeightAt((c + halfAlong * i + halfAcross * j).xz));
                }
            }

            return low - 0.5f;
        }

        static float3 Lift(float3 p, float y) => new float3(p.x, y, p.z);

        /// <summary>
        /// A floating tunnel where it hangs in open water: its tube from outside, and what holds it (#1679). Slanted cables to
        /// the bed, or floats at the surface with a shaft down to the tube. Where it runs near or in the bed it is a bored tunnel.
        /// </summary>
        void AddFloating(float3[] profile, int first, int last, in TunnelSection bores, TunnelMooring mooring, TerrainMap map)
        {
            const int Sides = 16;
            float below = bores.CentreAbove - bores.OuterHeight * 0.5f, clearance = TunnelRules.Current.FloatingBedClearance, since = MooringSpacing * 0.5f;
            for (int k = first + 1; k <= last; k++)
            {
                float3 a = profile[k - 1], b = profile[k];
                if (map.HeightAt(a.xz) + clearance > a.y + below || map.HeightAt(b.xz) + clearance > b.y + below) continue;
                float2 way = math.normalizesafe(b.xz - a.xz, new float2(0f, 1f));
                var across = new float3(way.y, 0f, -way.x);
                float radius = bores.OuterHeight * 0.5f, wide = bores.OuterWidth * 0.5f;
                for (int bore = 0; bore < math.max(1, bores.Bores); bore++)
                {
                    float3 o = across * bores.BoreOffset(bore) + new float3(0f, bores.CentreAbove, 0f);
                    for (int i = 0; i < Sides; i++)
                    {
                        math.sincos(2f * math.PI * i / Sides, out float s0, out float c0);
                        math.sincos(2f * math.PI * (i + 1) / Sides, out float s1, out float c1);
                        float3 d0 = across * (c0 * wide) + new float3(0f, s0 * radius, 0f), d1 = across * (c1 * wide) + new float3(0f, s1 * radius, 0f);
                        AddQuad(ConcreteSubMesh, a + o + d0, a + o + d1, b + o + d1, b + o + d0, math.normalizesafe(d0 + d1));
                    }
                }

                since += math.distance(a.xz, b.xz);
                if (since < MooringSpacing) continue;
                since = 0f;
                float half = bores.TotalWidth * 0.5f;
                if (mooring == TunnelMooring.Pontoons)
                {
                    float surface = map.WaterSurfaceAt(b.xz);
                    if (float.IsNaN(surface)) continue;
                    float3 along = new float3(way.x, 0f, way.y);
                    AddBox(ConcreteSubMesh, b, along * 6f, across * (half + 6f), surface - 2.5f, surface + 1.5f);
                    AddBox(SteelSubMesh, b, along * 1.5f, across * 1.5f, b.y + bores.CentreAbove + radius - 0.2f, surface - 2.4f);
                }
                else
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float3 top = b + across * (side * half * 0.8f) + new float3(0f, bores.CentreAbove - radius * 0.5f, 0f);
                        for (int lean = 0; lean < 2; lean++)
                        {
                            // One upright, one leaning out by half its height.
                            float2 foot = (b + across * (side * (half + lean * 0.5f * (top.y - map.HeightAt(b.xz))))).xz;
                            AddCable(top, new float3(foot.x, map.HeightAt(foot) - 0.5f, foot.y), 0.4f);
                        }
                    }
                }
            }
        }

        /// <summary>A straight square cable or rod between two points.</summary>
        void AddCable(float3 a, float3 b, float thick)
        {
            float3 way = math.normalizesafe(b - a, new float3(0f, -1f, 0f));
            float3 u = math.normalizesafe(math.cross(way, math.abs(way.y) < 0.99f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f))) * (thick * 0.5f), v = math.cross(way, u);
            AddQuad(SteelSubMesh, a + u + v, a + u - v, b + u - v, b + u + v, u);
            AddQuad(SteelSubMesh, a - u + v, a - u - v, b - u - v, b - u + v, -u);
            AddQuad(SteelSubMesh, a + v + u, a + v - u, b + v - u, b + v + u, v);
            AddQuad(SteelSubMesh, a - v + u, a - v - u, b - v - u, b - v + u, -v);
        }

        /// <summary>The strip of lamps under the crown of each bore between two road points.</summary>
        void AddLights(float3 a, float3 b, in TunnelSection bores)
        {
            float2 dir = b.xz - a.xz;
            if (math.lengthsq(dir) < 1e-6f)
            {
                return;
            }

            float3 across = math.normalize(new float3(dir.y, 0f, -dir.x));
            float height = bores.CentreAbove + bores.InnerHeight * 0.5f - 0.4f;
            int count = math.max(1, bores.Bores);
            for (int i = 0; i < count; i++)
            {
                float offset = bores.BoreOffset(i);
                float3 o = across * offset + new float3(0f, height, 0f);
                float3 r = across * 0.15f;
                AddQuad(LightSubMesh, a + o - r, a + o + r, b + o + r, b + o - r, new float3(0f, -1f, 0f));
            }
        }

        void AddBox(int subMesh, float3 centre, float3 halfAlong, float3 halfAcross, float bottom, float top)
        {
            float3 c0 = new float3(centre.x, bottom, centre.z), c1 = new float3(centre.x, top, centre.z);
            float3[] corners = { -halfAlong - halfAcross, halfAlong - halfAcross, halfAlong + halfAcross, -halfAlong + halfAcross };
            for (int i = 0; i < 4; i++)
            {
                float3 a = corners[i], b = corners[(i + 1) % 4];
                float3 normal = math.normalizesafe(a + b);
                AddQuad(subMesh, c0 + a, c0 + b, c1 + b, c1 + a, normal);
            }

            AddQuad(subMesh, c1 + corners[0], c1 + corners[1], c1 + corners[2], c1 + corners[3], new float3(0f, 1f, 0f));
        }

        /// <summary>A quad facing <paramref name="normal"/>, whatever order the corners come in.</summary>
        void AddQuad(int subMesh, float3 p0, float3 p1, float3 p2, float3 p3, float3 normal)
        {
            AddTriangle(subMesh, p0, p1, p2, normal);
            AddTriangle(subMesh, p0, p2, p3, normal);
        }

        void AddTriangle(int subMesh, float3 p0, float3 p1, float3 p2, float3 normal)
        {
            if (math.dot(math.cross(p1 - p0, p2 - p0), normal) < 0f)
            {
                (p1, p2) = (p2, p1);
            }

            int i = m_Vertices.Count;
            m_Vertices.Add(p0);
            m_Vertices.Add(p1);
            m_Vertices.Add(p2);
            m_Normals.Add(normal);
            m_Normals.Add(normal);
            m_Normals.Add(normal);
            m_Triangles[subMesh].Add(i);
            m_Triangles[subMesh].Add(i + 1);
            m_Triangles[subMesh].Add(i + 2);
        }
    }
}
