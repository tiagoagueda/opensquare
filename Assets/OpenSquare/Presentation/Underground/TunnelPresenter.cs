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
    /// Draws what road tunnels show: a concrete portal (headwall and wing
    /// walls along the approach cutting) with a dark mouth per bore where a
    /// road goes into the ground, and the strip of lights along each bore's
    /// crown, which the underground view reveals when the ground is cut away;
    /// and the safety works along each run (#226): fan houses over the
    /// ventilation shafts, exit houses over the stair shafts, the shafts
    /// themselves and the cross-passages between twin bores.
    /// True scale, sized from the tunnel's bores. Presentation only.
    /// </summary>
    public sealed class TunnelPresenter : MonoBehaviour
    {
        /// <summary>Wing walls run this far out along the approach.</summary>
        public const float WingLength = 15f;

        /// <summary>Headwall thickness, and how far it stands above the ground over the mouth.</summary>
        public const float HeadwallThickness = 1.0f;
        public const float Parapet = 1.0f;

        /// <summary>The fan house over a ventilation shaft: its length (+Z) along the road, the stack at its +Z end (FanHouse* in TunnelWorks; Tools/assets/europe_underground.py).</summary>
        public const string FanHouseModel = "core.europe-underground/tunnel-fan-house";

        /// <summary>The exit house over a stair shaft: its door (+Z) towards the road above the tunnel.</summary>
        public const string ExitHouseModel = "core.europe-underground/tunnel-exit-house";

        const int ConcreteSubMesh = 0, MouthSubMesh = 1, LightSubMesh = 2;

        readonly List<Vector3> m_Vertices = new List<Vector3>();
        readonly List<Vector3> m_Normals = new List<Vector3>();
        readonly List<int>[] m_Triangles = { new List<int>(), new List<int>(), new List<int>() };

        Mesh m_Mesh;
        MeshFilter m_Filter;
        World m_World;
        EntityQuery m_NetworkQuery;
        EntityQuery m_TunnelQuery;
        uint m_BuiltVersion = uint.MaxValue;
        int m_BuiltRibbons;
        TerrainMap m_BuiltOn;
        readonly GroundWatch m_Ground = new GroundWatch();
        uint m_BuiltPower = uint.MaxValue;

        /// <summary>The houses drawn as their models: where, and turned how far (degrees from +Z).</summary>
        readonly List<(string model, Vector3 at, float yaw)> m_Houses = new List<(string, Vector3, float)>();

        /// <summary>Whether every house is drawn as its model (none waits as a box for the model to load).</summary>
        bool m_HousesReady = true;
        int m_Models = -1;

        /// <summary>Portals drawn at the last build.</summary>
        public int PortalCount { get; private set; }

        /// <summary>Shafts and cross-passages drawn at the last build.</summary>
        public int WorksCount { get; private set; }

        /// <summary>Junction chambers below ground (caverns and boxes, #1153) lit at the last build.</summary>
        public int ChamberCount { get; private set; }

        readonly List<Entity> m_Nodes = new List<Entity>();
        readonly HashSet<Entity> m_SeenNodes = new HashSet<Entity>();
        readonly List<Entity> m_ChamberArms = new List<Entity>();

        readonly List<TunnelWork> m_Works = new List<TunnelWork>();

        void Awake()
        {
            var go = new GameObject("Road Tunnels");
            go.transform.SetParent(transform, false);
            m_Filter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[]
            {
                CityMaterials.Lit(new Color(0.66f, 0.65f, 0.62f)),
                CityMaterials.Unlit(new Color(0.04f, 0.04f, 0.05f)),
                CityMaterials.Unlit(new Color(1.0f, 0.86f, 0.55f)),
            };
            renderer.shadowCastingMode = ShadowCastingMode.On;
            m_Mesh = new Mesh { name = "Road tunnels", indexFormat = IndexFormat.UInt32 };
            m_Filter.sharedMesh = m_Mesh;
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
                m_BuiltVersion = uint.MaxValue;
            }

            TerrainMap map = MapSession.Current;
            uint version = m_NetworkQuery.TryGetSingleton(out RoadNetwork network) ? network.Version : 0u;
            int ribbons = Roads.MotorwayRibbonDrawing.Version;
            // Until a house's model has loaded it is a box: build again as models arrive.
            bool modelsArrived = !m_HousesReady && AssetModels.Version != m_Models;
            // Every road at once: that waits for a city import's last batch of streets (issue #1100).
            bool waits = map == m_BuiltOn && TunnelPower.Version == m_BuiltPower && !modelsArrived && OpenSquare.Simulation.Roads.RoadImport.Holding(em);
            if ((version != m_BuiltVersion || ribbons != m_BuiltRibbons || map != m_BuiltOn || m_Ground.Moved(map) || TunnelPower.Version != m_BuiltPower || modelsArrived) && !waits)
            {
                m_BuiltPower = TunnelPower.Version;
                m_BuiltVersion = version;
                m_BuiltRibbons = ribbons;
                m_BuiltOn = map;
                m_Models = AssetModels.Version;
                using (m_Ground.Watching(map)) Rebuild(em, map); // the ground, only where it was read (issue #1028)
            }

            foreach ((string model, Vector3 at, float yaw) in m_Houses)
            {
                // Packages reloaded: back to boxes until the model is there again.
                if (!AssetModels.Draw(model, at, yaw)) m_HousesReady = false;
            }
        }

        void Rebuild(EntityManager em, TerrainMap map)
        {
            m_Vertices.Clear();
            m_Normals.Clear();
            foreach (List<int> t in m_Triangles) t.Clear();
            PortalCount = 0;
            WorksCount = 0;
            ChamberCount = 0;
            m_Nodes.Clear();
            m_SeenNodes.Clear();
            m_Houses.Clear();
            m_HousesReady = true;

            if (map != null)
            {
                using NativeArray<Entity> segments = m_TunnelQuery.ToEntityArray(Allocator.Temp);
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
            bool stretch = UndergroundTunnels.IsStretch(em, e);
            bool lit = TunnelPower.IsPowered(e);   // without power, a tunnel is dark
            // Portals and lights round the road as it is drawn (#1250); the tube and its shafts stay where they were dug.
            var drawn = new float3[profile.Length];
            for (int k = 0; k < drawn.Length; k++) drawn[k] = Roads.MotorwayRibbonDrawing.Drawn(e, profile[k]);
            bool tube = OpenSquare.Presentation.Roads.RoadMeshBuilder.IsTube(cross);   // a vacuum tube's bores show their rings (#1179)
            foreach ((int first, int last) in UndergroundTunnels.Runs(tunnel))
            {
                float length = 0f;
                for (int k = first + 1; k <= last; k++) length += math.distance(profile[k - 1].xz, profile[k].xz);
                TunnelSection bores = UndergroundTunnels.SectionOf(cross, how.Method, how.Layout, length, DigClass.Soil);

                // A run that stops short of the segment's end comes out of the ground there: a portal.
                // A tunnel stretch, split from its approaches, has its portals at its ends.
                if (first > 0 || (stretch && UndergroundTunnels.PortalAtEnd(em, e, atEnd: false)))
                {
                    AddPortal(drawn[first], math.normalizesafe(drawn[first + 1] - drawn[first]), bores, map, tube);
                }

                if (last < profile.Length - 1 || (stretch && UndergroundTunnels.PortalAtEnd(em, e, atEnd: true)))
                {
                    AddPortal(drawn[last], math.normalizesafe(drawn[last - 1] - drawn[last]), bores, map, tube);
                }

                for (int k = first + 1; k <= last && lit; k++)
                {
                    AddLights(drawn[k - 1], drawn[k], bores);
                }

                AddWorks(cross, profile, first, last, bores, map);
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
            if (!lit)
            {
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
                            AddBox(ConcreteSubMesh, p, along * half, across * half, crown, ground);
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
                            AddBox(ConcreteSubMesh, c, along * half, across * half, floor, ground);
                        }

                        // The adit from the bore's wall to the stairs.
                        float wall = bores.TotalWidth * 0.5f;
                        float3 adit = p + across * ((wall + offset - half) * 0.5f);
                        AddBox(ConcreteSubMesh, adit, across * ((offset - half - wall) * 0.5f + 0.1f), along * (TunnelWorks.CrossPassageWidth * 0.5f),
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

                        for (int b = 0; b + 1 < bores.Bores; b++)
                        {
                            float from = bores.BoreOffset(b) + bores.OuterWidth * 0.5f;
                            float to = bores.BoreOffset(b + 1) - bores.OuterWidth * 0.5f;
                            if (to - from < 0.1f)
                            {
                                continue;
                            }

                            WorksCount++;
                            float3 mid = p + across * ((from + to) * 0.5f);
                            AddBox(ConcreteSubMesh, mid, across * ((to - from) * 0.5f + 0.3f), along * (TunnelWorks.CrossPassageWidth * 0.5f),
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
        /// A portal at the road point <paramref name="p"/>, the tunnel running on along <paramref name="inward"/>;
        /// for a vacuum tube (<paramref name="tube"/>) in round bores, each bore's lining ring stands out of the headwall.
        /// </summary>
        void AddPortal(float3 p, float3 inward, in TunnelSection bores, TerrainMap map, bool tube = false)
        {
            PortalCount++;
            float3 along = math.normalizesafe(new float3(inward.x, 0f, inward.z));
            float3 across = new float3(along.z, 0f, -along.x);
            float half = bores.TotalWidth * 0.5f + 1.5f;
            float ground = map.HeightAt(p.xz);
            float bottom = p.y - 0.5f;
            float top = math.max(ground, p.y + bores.CentreAbove + bores.OuterHeight * 0.5f) + Parapet;

            // Headwall, its outer face at the portal.
            float3 wallCentre = p + along * (HeadwallThickness * 0.5f);
            AddBox(ConcreteSubMesh, wallCentre, along * (HeadwallThickness * 0.5f), across * half, bottom, top);

            // Wing walls along the cutting, stepping down to the ground.
            for (int side = -1; side <= 1; side += 2)
            {
                float3 c = p - along * (WingLength * 0.5f) + across * (side * (half - 0.4f));
                float wingTop = math.lerp(top, math.max(bottom + 1f, map.HeightAt((p - along * WingLength).xz) + 0.5f), 0.5f);
                AddBox(ConcreteSubMesh, c, along * (WingLength * 0.5f), across * 0.4f, bottom, wingTop);
            }

            // A dark mouth per bore, just in front of the headwall.
            int count = math.max(1, bores.Bores);
            for (int b = 0; b < count; b++)
            {
                float offset = bores.Shape == TunnelShape.Box && count > 1
                    ? (b - (count - 1) * 0.5f) * (bores.InnerWidth + TunnelProfiles.BoxGallery + TunnelProfiles.BoxInnerWall)
                    : bores.BoreOffset(b);
                float3 centre = p + across * offset - along * 0.02f;
                float w = bores.InnerWidth * 0.5f;
                float mouthTop = p.y + bores.CentreAbove + bores.InnerHeight * 0.5f;
                AddMouth(centre, across, -along, w, p.y - 0.1f, mouthTop, bores.Shape != TunnelShape.Box);
                if (tube && bores.Shape == TunnelShape.Circular)
                {
                    AddBoreRing(new float3(centre.x, p.y + bores.CentreAbove, centre.z), along, across, bores.InnerWidth * 0.5f, bores.OuterWidth * 0.5f, p.y - 0.5f);
                }
            }
        }

        /// <summary>How far a vacuum tube's bore ring stands out of the headwall, metres (#1179).</summary>
        public const float BoreRingOut = 3f;

        /// <summary>
        /// A vacuum tube's bored tunnel at its portal (#1179): the round lining,
        /// <see cref="BoreRingOut"/> long, standing out of the headwall round the
        /// bore's mouth, so the tubes are seen going into a round bore. Outside,
        /// inside and its front face; nothing under <paramref name="floor"/> (the cutting's floor).
        /// </summary>
        void AddBoreRing(float3 centre, float3 inward, float3 across, float inner, float outer, float floor)
        {
            const int Sides = 16;
            float3 up = new float3(0f, 1f, 0f), outward = -inward * BoreRingOut;
            for (int i = 0; i < Sides; i++)
            {
                math.sincos(2f * math.PI * i / Sides, out float s0, out float c0);
                math.sincos(2f * math.PI * (i + 1) / Sides, out float s1, out float c1);
                float3 d0 = across * c0 + up * s0, d1 = across * c1 + up * s1;
                if (centre.y + math.max(d0.y, d1.y) * outer < floor) continue;
                float3 normal = math.normalizesafe(d0 + d1);
                AddQuad(ConcreteSubMesh, centre + d0 * outer, centre + d1 * outer, centre + d1 * outer + outward, centre + d0 * outer + outward, normal);
                AddQuad(ConcreteSubMesh, centre + d0 * inner, centre + d1 * inner, centre + d1 * inner + outward, centre + d0 * inner + outward, -normal);
                AddQuad(ConcreteSubMesh, centre + d0 * outer + outward, centre + d1 * outer + outward, centre + d1 * inner + outward, centre + d0 * inner + outward, -inward);
            }
        }

        /// <summary>The opening's face, a rectangle or (round and horseshoe bores) a rectangle with an arched top.</summary>
        void AddMouth(float3 centre, float3 across, float3 facing, float halfWidth, float bottom, float top, bool arched)
        {
            float spring = arched ? math.max(bottom + 0.5f, top - halfWidth) : top;
            float3 Point(float x, float y) => new float3(centre.x, y, centre.z) + across * x;
            AddQuad(MouthSubMesh, Point(-halfWidth, bottom), Point(halfWidth, bottom), Point(halfWidth, spring), Point(-halfWidth, spring), facing);
            if (!arched)
            {
                return;
            }

            const int Steps = 8;
            float rise = top - spring;
            for (int i = 0; i < Steps; i++)
            {
                float a0 = math.PI * i / Steps, a1 = math.PI * (i + 1) / Steps;
                float3 p0 = Point(math.cos(a0) * halfWidth, spring + math.sin(a0) * rise);
                float3 p1 = Point(math.cos(a1) * halfWidth, spring + math.sin(a1) * rise);
                AddTriangle(MouthSubMesh, Point(0f, spring), p0, p1, facing);
            }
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
                float offset = bores.Shape == TunnelShape.Box && count > 1
                    ? (i - (count - 1) * 0.5f) * (bores.InnerWidth + TunnelProfiles.BoxGallery + TunnelProfiles.BoxInnerWall)
                    : bores.BoreOffset(i);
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
