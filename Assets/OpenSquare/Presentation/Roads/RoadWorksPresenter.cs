using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Road works as they are (issue #730): what the works close (<see cref="RoadWorksSystem.ClosedStrips"/>,
    /// the half being worked on, or the whole road) is dug up to its gravel bed and marked off with
    /// cones, barrier boards, barriers round a closed pavement and signs (<see cref="RoadWorksLayout"/>);
    /// when the works move on to the other half, so do they. A road being built lies on its gravel
    /// for the first half of the works, and has its surface behind the boards in the second.
    /// Inspections, bridge repairs and clearances close lanes without digging. Nothing is drawn in
    /// tunnels or on railway track. Models from core.europe-starter and core.europe-signs, or the
    /// region kit's; laid out again only when some works start, move on or end, or the roads change.
    /// Reads the simulation only.
    /// </summary>
    public sealed class RoadWorksPresenter : MonoBehaviour
    {
        public const string ConeModel = "core.europe-starter/traffic-cone", BarrierModel = "core.europe-starter/works-barrier";
        public const string PedestrianBarrierModel = "core.europe-starter/pedestrian-barrier";
        public const string WorksSignModel = "core.europe-signs/warning-road-works", WorksSignLeftModel = "core.europe-signs/warning-road-works-lh";
        public const string NoEntryModel = "core.europe-signs/no-entry", RoadClosedModel = "core.europe-signs/road-closed";

        /// <summary>Seconds of real time between two looks at the works; they change by the day.</summary>
        const float LookSeconds = 0.5f;

        /// <summary>How far the dug-up bed lies over the surface it replaces, metres: over its markings.</summary>
        const float BedLift = 0.05f;

        const float PieceMetres = 4f;

        readonly ModelSet m_Models = new();
        readonly RoadMeshBuilder m_Beds = new();
        readonly GroundWatch m_Ground = new();
        Mesh m_BedMesh;
        Material m_BedMaterial;
        float m_NextLook;
        ulong m_Built;
        int m_BuiltCatalog = -1;
        World m_World;
        EntityQuery m_Works, m_Clock;

        /// <summary>Stretches of road under works drawn, and what stands at them, for the debug overlay and tests.</summary>
        public int StretchCount { get; private set; }
        public int PropCount { get; private set; }

        void Awake()
        {
            m_BedMesh = new Mesh { name = "Road works beds" };
            m_BedMaterial = RoadMeshPresenter.CreateRoadMaterials()[RoadMeshBuilder.GravelSubMesh];
        }

        void OnDestroy() => Destroy(m_BedMesh);

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || !MapSession.HasMap) return;
            EntityManager em = world.EntityManager;
            if (world != m_World)
            {
                m_World = world;
                m_Works = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadWorks>());
                m_Clock = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
                Clear(); // nothing of the old world stays
                m_NextLook = 0f;
            }

            if (Time.unscaledTime >= m_NextLook)
            {
                m_NextLook = Time.unscaledTime + LookSeconds;
                Look(em);
            }

            m_Models.Draw();
            if (m_BedMesh.vertexCount > 0) Graphics.RenderMesh(new RenderParams(m_BedMaterial) { receiveShadows = true }, m_BedMesh, RoadMeshBuilder.GravelSubMesh, Matrix4x4.identity);
        }

        void Look(EntityManager em)
        {
            if (m_Works.IsEmptyIgnoreFilter)
            {
                if (m_Built == 0) return;
                Clear();
                return;
            }

            long now = m_Clock.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
            using NativeArray<Entity> entities = m_Works.ToEntityArray(Allocator.Temp);
            ulong stamp = 1469598103934665603UL;
            void Mix(long v) => stamp = (stamp ^ (ulong)v) * 1099511628211UL;
            Mix(RoadNetworkEditor.GetVersion(em));
            foreach (Entity e in entities)
            {
                RoadWorks w = em.GetComponentData<RoadWorks>(e);
                Mix(e.Index);
                Mix((long)w.Kind << 8 | (w.Open ? 4L : 0L) | (w.Phased ? 2L : 0L) | w.Phase);
                Mix(HalfOf(w, now));
                if (RoadMeshPresenter.StagesOf(em, e, now, out BridgeStages stages)) Mix(stages.Stamp); // #1765
            }

            TerrainMap map = MapSession.Current;
            if (stamp == m_Built && AssetCatalog.Generation == m_BuiltCatalog && !m_Ground.Moved(map)) return;
            m_Built = stamp;
            m_BuiltCatalog = AssetCatalog.Generation;
            using (m_Ground.Watching(map)) Build(em, entities, now);
        }

        void Clear()
        {
            m_Built = 0;
            m_Models.Clear();
            m_Beds.Clear();
            m_Beds.ToMesh(m_BedMesh);
            StretchCount = PropCount = 0;
        }

        static int HalfOf(in RoadWorks works, long now) => RoadWorksRules.PhaseAt(works.Days, (now - works.StartMs) / (double)GameCalendar.MsPerDay);

        /// <summary>Whether the works have the closed strips dug up now.</summary>
        static bool Digs(in RoadWorks works, long now) => works.Kind switch
        {
            RoadWorksKind.Construction => HalfOf(works, now) == 0, // then its surface is laid
            RoadWorksKind.Rebuild => true,
            RoadWorksKind.Repair => true,
            RoadWorksKind.DamageRepair => true,
            _ => false,
        };

        static uint Key(string fullId) => AssetCatalog.Current?.Find(fullId)?.Key ?? 0;

        void Build(EntityManager em, NativeArray<Entity> entities, long now)
        {
            m_Models.Clear();
            m_Beds.Clear();
            StretchCount = PropCount = 0;
            var keys = new uint[6];
            keys[(int)RoadWorksPropKind.Cone] = Key(RegionKitCatalog.Model("traffic_cone", ConeModel));
            keys[(int)RoadWorksPropKind.Barrier] = Key(RegionKitCatalog.Model("works_barrier", BarrierModel));
            keys[(int)RoadWorksPropKind.PedestrianBarrier] = Key(RegionKitCatalog.Model("pedestrian_barrier", PedestrianBarrierModel));
            uint worksLeft = Key(RegionKitCatalog.Model("road_works", WorksSignLeftModel)), worksRight = Key(RegionKitCatalog.Model("road_works", WorksSignModel));
            keys[(int)RoadWorksPropKind.NoEntrySign] = Key(RegionKitCatalog.Model("no_entry", NoEntryModel));
            keys[(int)RoadWorksPropKind.RoadClosedSign] = Key(RegionKitCatalog.Model("road_closed", RoadClosedModel));
            foreach (Entity e in entities)
            {
                RoadWorks works = em.GetComponentData<RoadWorks>(e);
                if (works.Open) continue; // night works by day: the road is open and cleared (#1745)
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (section == null || section.Network != TrackNetwork.Road || section.Lanes.Count == 0) continue;
                bool leftHand = SegmentSides.Of(em, e).Road == TrafficSide.Left; // #1729
                keys[(int)RoadWorksPropKind.WorksSign] = leftHand ? worksLeft : worksRight;
                RoadSegment road = em.GetComponentData<RoadSegment>(e);
                float t0 = road.StartT, t1 = road.EndT, length = road.Length * (t1 - t0);
                var widths = new List<float>();
                var types = new List<LaneType>();
                var directions = new List<LaneDirection>();
                foreach (LaneSpec lane in section.Lanes)
                {
                    widths.Add(lane.Width);
                    types.Add(lane.Type);
                    directions.Add(lane.Direction);
                }

                RoadWorksLayout layout = RoadWorksLayout.Of(new RoadWorksLayout.Stretch
                {
                    Widths = widths, Types = types, Directions = directions, Length = length, SpeedLimit = section.SpeedLimit, LeftHand = leftHand,
                    Closed = works.Phased ? RoadWorksSystem.ClosedStrips(section, works.Phase) : null,
                });
                if (layout.Props.Count == 0) continue;
                StretchCount++;
                var along = new AlongCurve(road.Curve, t0, t1);
                float tunnelFrom = UndergroundTunnels.TunnelFrom(em, e);
                DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, e);
                float2 kerbs = section.CarriagewayEdges();
                bool partial = RoadMeshPresenter.StagesOf(em, e, now, out BridgeStages stages); // #1765: nothing stands where its bridge has no deck
                foreach (RoadWorksProp prop in layout.Props)
                {
                    uint key = keys[(int)prop.Kind];
                    if (key == 0) continue;
                    float t = along.At(prop.Along);
                    if (!Surface(road, spans, t, tunnelFrom, out bool deck) || (partial && RoadMeshPresenter.DeckMissing(em, e, stages, t))) continue;
                    float3 right = road.Curve.Right(t), at = road.Curve.Position(t);
                    float y = at.y;
                    at += right * prop.Across;
                    at.y = (deck ? y : MapSession.GroundHeight(at.x, at.z)) +
                        (prop.Across > kerbs.x && prop.Across < kerbs.y ? RoadMeshBuilder.AsphaltY : RoadMeshBuilder.PavementY);
                    // A model faces its +Z; the right of the road is its direction turned a quarter.
                    float3 on = new float3(-right.z, 0f, right.x);
                    float3 facing = prop.Facing == 0 ? right : on * prop.Facing;
                    m_Models.Add(key, (Vector3)at, AssetModels.YawOf(math.normalizesafe(facing.xz, new float2(0f, 1f))));
                    PropCount++;
                }

                if (partial || !Digs(works, now)) continue;
                foreach (RoadWorksBand band in layout.Bands) Bed(road, spans, along, length, tunnelFrom, band);
            }

            m_Beds.ToMesh(m_BedMesh);
        }

        /// <summary>The gravel bed of a closed band, between the ends of the works.</summary>
        void Bed(in RoadSegment road, DynamicBuffer<RoadBridgeSpan> spans, AlongCurve along, float length, float tunnelFrom, in RoadWorksBand band)
        {
            float y = (band.Pavement ? RoadMeshBuilder.PavementY : RoadMeshBuilder.AsphaltY) + BedLift;
            float from = RoadWorksLayout.EndSpace, to = length - RoadWorksLayout.EndSpace;
            int pieces = math.max(1, (int)math.ceil((to - from) / PieceMetres));
            for (int i = 0; i < pieces; i++)
            {
                float a = along.At(math.lerp(from, to, i / (float)pieces)), b = along.At(math.lerp(from, to, (i + 1) / (float)pieces));
                if (!Surface(road, spans, (a + b) * 0.5f, tunnelFrom, out bool deck)) continue;
                float3 pa = road.Curve.Position(a), pb = road.Curve.Position(b), ra = road.Curve.Right(a), rb = road.Curve.Right(b);
                m_Beds.AddPatch(RoadMeshBuilder.GravelSubMesh, pa + ra * band.Left, pa + ra * band.Right, pb + rb * band.Right, pb + rb * band.Left, y, deck);
            }
        }

        /// <summary>Whether a road is in the open at <paramref name="t"/>, and whether it is on a structure there.</summary>
        static bool Surface(in RoadSegment road, DynamicBuffer<RoadBridgeSpan> spans, float t, float tunnelFrom, out bool deck)
        {
            float3 p = road.Curve.Position(t);
            float ground = MapSession.GroundHeight(p.x, p.z);
            deck = KeptBridges.OnStructure(road, spans, t, ground);
            return !road.InTunnelAt(t, ground, tunnelFrom);
        }

        /// <summary>The curve's parameter by metres along it, from a table: cones stand evenly in curves too.</summary>
        readonly struct AlongCurve
        {
            const int Steps = 32;
            readonly float[] m_Metres;
            readonly float m_T0, m_T1;

            public AlongCurve(in Bezier3 curve, float t0, float t1)
            {
                m_T0 = t0;
                m_T1 = t1;
                m_Metres = new float[Steps + 1];
                float3 last = curve.Position(t0);
                for (int i = 1; i <= Steps; i++)
                {
                    float3 p = curve.Position(math.lerp(t0, t1, i / (float)Steps));
                    m_Metres[i] = m_Metres[i - 1] + math.distance(last, p);
                    last = p;
                }
            }

            public float At(float metres)
            {
                int i = 1;
                while (i < Steps && m_Metres[i] < metres) i++;
                float step = m_Metres[i] - m_Metres[i - 1];
                float share = step > 1e-4f ? math.saturate((metres - m_Metres[i - 1]) / step) : 0f;
                return math.lerp(m_T0, m_T1, (i - 1 + share) / Steps);
            }
        }
    }
}
