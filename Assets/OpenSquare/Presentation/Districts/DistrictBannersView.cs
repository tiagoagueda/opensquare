using System.Collections.Generic;
using OpenSquare.Core.Districts;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Sky;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Districts
{
    /// <summary>
    /// Banners on the lamp posts of a district that has a focus (issue #751):
    /// the district's own colour with a pale emblem of what it is about, a
    /// camera, a chip, an anchor or an ear of wheat. They hang on every second
    /// lamp of each side of its streets, sited as <see cref="StreetLampPresenter"/>
    /// sites the lamps, above the height a lorry needs. Reads the roads, the
    /// districts and the policies, never writes them.
    /// </summary>
    public sealed class DistrictBannersView : MonoBehaviour
    {
        /// <summary>The banner's lower edge above the ground, its height, width and distance from the post's middle, metres.</summary>
        const float Bottom = 4.7f, High = 1.7f, Wide = 0.65f, Off = 0.12f;

        /// <summary>Beyond this from the camera a district's banners are not drawn, metres.</summary>
        const float Range = 700f;

        /// <summary>The least time between two rebuilds, seconds: a district being painted changes every frame.</summary>
        const float Pause = 0.5f;

        const int Cloth = 0, Emblem = 1;

        struct Key
        {
            public uint Roads, Lamps, Cells, Districts, Policies;
            public TerrainMap Map;

            public bool Is(in Key o) => Roads == o.Roads && Lamps == o.Lamps && Cells == o.Cells && Districts == o.Districts && Policies == o.Policies && Map == o.Map;
        }

        /// <summary>One district's banners.</summary>
        sealed class Set
        {
            public Mesh Mesh;
            public Material[] Materials;
        }

        readonly List<Set> m_Sets = new List<Set>();
        readonly Dictionary<byte, PropMesh> m_Building = new Dictionary<byte, PropMesh>();
        readonly List<SitingStrip> m_Strips = new List<SitingStrip>();
        readonly GroundWatch m_Ground = new GroundWatch();
        Material m_Pale;
        World m_World;
        EntityQuery m_Network, m_Segments;
        Key m_Built;
        bool m_Any;
        float m_Next;

        void Awake() => m_Pale = CityMaterials.Lit(new Color(0.94f, 0.93f, 0.89f));

        void OnDestroy() => Clear();

        void Clear()
        {
            foreach (Set s in m_Sets) Destroy(s.Mesh);
            m_Sets.Clear();
        }

        void LateUpdate()
        {
            Refresh();
            if (m_Sets.Count == 0) return;
            Camera camera = Camera.main;
            if (camera == null) return;
            Vector3 eye = camera.transform.position;
            foreach (Set s in m_Sets)
            {
                if (s.Mesh.bounds.SqrDistance(eye) <= Range * Range) PropMesh.Draw(s.Mesh, s.Materials);
            }
        }

        void Refresh()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            TerrainMap map = MapSession.Current;
            if (world == null || !world.IsCreated || map == null)
            {
                Clear();
                m_Built = default;
                return;
            }

            if (m_World != world)
            {
                m_World = world;
                m_Network = world.EntityManager.CreateEntityQuery(typeof(RoadNetwork));
                m_Segments = world.EntityManager.CreateEntityQuery(typeof(RoadSegment));
                m_Built = default;
            }

            EntityManager em = world.EntityManager;
            if (Time.unscaledTime < m_Next || !m_Network.TryGetSingleton(out RoadNetwork network)) return;
            var key = new Key
            {
                Roads = network.Version,
                Lamps = Simulation.Roads.StreetLighting.CoverageVersion(em),
                Cells = map.DistrictCells.Revision,
                Districts = map.Districts.Revision,
                Policies = PolicySession.Book.Revision,
                Map = map,
            };
            if (key.Is(m_Built) && !(m_Any && m_Ground.Moved(map))) return;
            // As the lamps do: a city import's last batch of streets first (issue #1100).
            if (m_Built.Map == map && Simulation.Roads.RoadImport.Holding(em)) return;
            m_Built = key;
            m_Next = Time.unscaledTime + Pause;
            Clear();
            m_Any = false;
            for (int d = 1; d <= byte.MaxValue && !m_Any; d++) m_Any = DistrictFocusSession.Of((byte)d) != DistrictFocusKind.None;
            if (m_Any) Build(em, map);
        }

        void Build(EntityManager em, TerrainMap map)
        {
            m_Building.Clear();
            using GroundWatches.ReadScope reading = m_Ground.Watching(map);
            using NativeArray<Entity> entities = m_Segments.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = m_Segments.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++) AlongRoad(em, map, entities[i], segments[i]);

            foreach (KeyValuePair<byte, PropMesh> e in m_Building)
            {
                var mesh = new Mesh { name = "District banners" };
                e.Value.Fill(mesh);
                Color32 colour = DistrictLayer.Colour(map.Districts, e.Key);
                colour.a = byte.MaxValue; // cloth, not the see-through map colour
                m_Sets.Add(new Set { Mesh = mesh, Materials = new[] { CityMaterials.Lit(colour), m_Pale } });
            }

            m_Building.Clear();
        }

        /// <summary>The banners of one road, on the posts <see cref="StreetLampPresenter"/> puts there.</summary>
        void AlongRoad(EntityManager em, TerrainMap map, Entity entity, in RoadSegment segment)
        {
            CrossSection section = SegmentCrossSection.Read(em, entity);
            if (section == null || section.Lanes.Count == 0 || !section.Lit || Simulation.Roads.RoadNetworkEditor.IsLandmarkDeck(em, entity)) return;
            IReadOnlyList<LampCoverage.LitSpan> spans = section.LampsAuto ? Simulation.Roads.StreetLighting.LitSpans(em, entity) : null;
            if (spans != null && spans.Count == 0) return;
            Bezier3 curve = segment.TrimmedCurve;
            float length = curve.Length();
            if (length < StreetLampPresenter.Spacing * 0.5f) return;

            float tunnelFrom = segment.Vertical.Tunnels() ? Simulation.Underground.UndergroundTunnels.TunnelFrom(em, entity) : float.PositiveInfinity;
            m_Strips.Clear();
            foreach (LaneSpec lane in section.Lanes) m_Strips.Add(new SitingStrip(lane.Type, lane.Width));
            bool single = FurnitureSiting.SingleRow(m_Strips);
            float rightOffset = FurnitureSiting.PoleOffset(m_Strips, true), leftOffset = FurnitureSiting.PoleOffset(m_Strips, false);
            float rowSide = FurnitureSiting.RowOnRight(m_Strips) ? 1f : -1f;
            int count = math.max(1, (int)math.floor(length / (single ? StreetLampPresenter.Spacing : StreetLampPresenter.Spacing * 0.5f)));
            HungDeck hung = segment.Vertical.Elevates() ? Simulation.Roads.RoadNetworkEditor.HungDeckOf(em, entity) : null;
            for (int i = 0; i < count; i++)
            {
                // Every second lamp of each row.
                if (single ? i % 2 != 0 : i % 4 > 1) continue;
                float t = (i + 0.5f) / count;
                if (spans != null && !LampCoverage.Covers(spans, segment.StartT + t * (segment.EndT - segment.StartT))) continue;
                float side = single ? rowSide : i % 2 == 0 ? 1f : -1f;
                float3 centre = curve.Position(t);
                float3 direction = curve.Direction(t);
                float3 right = Bezier3.RightOf(direction) * side;
                float3 pole = centre + right * (side > 0f ? rightOffset : leftOffset);
                byte district = DistrictLayer.At(map, pole.xz);
                DistrictFocusKind focus = DistrictFocusSession.Of(district);
                if (focus == DistrictFocusKind.None) continue;

                float under = MapSession.GroundHeight(centre.x, centre.z);
                if (under - centre.y >= tunnelFrom) continue;
                bool onDeck = KeptBridges.OnStructure(em, entity, segment, segment.StartT + t * (segment.EndT - segment.StartT), under);
                if (onDeck && hung != null) centre.y -= hung.SagAt(segment.StartT + t * (segment.EndT - segment.StartT));
                float ground = onDeck ? centre.y : MapSession.GroundHeight(pole.x, pole.z);
                if (!m_Building.TryGetValue(district, out PropMesh props)) m_Building[district] = props = new PropMesh(2);
                Banner(props, new float3(pole.x, ground, pole.z), -right, focus);
            }
        }

        /// <summary>A banner on the post at <paramref name="foot"/>, hung out over the road (<paramref name="towardsRoad"/>), its two faces to the traffic.</summary>
        static void Banner(PropMesh props, float3 foot, float3 towardsRoad, DistrictFocusKind focus)
        {
            float2 across = math.normalizesafe(towardsRoad.xz, new float2(1f, 0f));
            var along = new float2(-across.y, across.x);
            float3 a3 = new float3(across.x, 0f, across.y), n3 = new float3(along.x, 0f, along.y);
            float3 middle = foot + a3 * (Off + Wide * 0.5f) + new float3(0f, Bottom + High * 0.5f, 0f);
            props.Box(Cloth, middle, along, new float3(Wide, High, 0.03f));
            // The rods that hold it, top and bottom.
            for (int end = -1; end <= 1; end += 2)
            {
                float3 rod = foot + a3 * ((Off + Wide) * 0.5f) + new float3(0f, Bottom + High * 0.5f + end * (High * 0.5f), 0f);
                props.Box(Emblem, rod, along, new float3(Off + Wide + 0.05f, 0.04f, 0.04f));
            }

            for (int face = -1; face <= 1; face += 2)
            {
                float3 normal = n3 * face;
                // Read from the front, left to right: x runs to the reader's right.
                float3 x = math.cross(new float3(0f, 1f, 0f), -normal);
                new Pen { Props = props, Middle = middle, X = x, Normal = normal }.Draw(focus);
            }
        }

        /// <summary>Draws an emblem on one face of a banner, in metres from its middle.</summary>
        struct Pen
        {
            public PropMesh Props;
            public float3 Middle, X, Normal;

            float3 At(float2 p, int layer) => Middle + X * p.x + new float3(0f, p.y, 0f) + Normal * (0.02f + 0.006f * layer);

            void Four(int material, int layer, float2 a, float2 b, float2 c, float2 d) =>
                Props.Quad(material, At(a, layer), At(b, layer), At(c, layer), At(d, layer), Normal);

            void Rect(int material, int layer, float x, float y, float wide, float high)
            {
                float w = wide * 0.5f, h = high * 0.5f;
                Four(material, layer, new float2(x - w, y - h), new float2(x + w, y - h), new float2(x + w, y + h), new float2(x - w, y + h));
            }

            void Disc(int material, int layer, float x, float y, float radius)
            {
                const int Sides = 10;
                var centre = new float2(x, y);
                for (int i = 0; i < Sides; i++)
                {
                    math.sincos(i * 2f * math.PI / Sides, out float s0, out float c0);
                    math.sincos((i + 1) * 2f * math.PI / Sides, out float s1, out float c1);
                    Props.Triangle(material, At(centre, layer), At(centre + new float2(c0, s0) * radius, layer), At(centre + new float2(c1, s1) * radius, layer), Normal);
                }
            }

            public void Draw(DistrictFocusKind focus)
            {
                switch (focus)
                {
                    case DistrictFocusKind.Tourism: // a camera
                        Rect(Emblem, 0, 0f, 0f, 0.48f, 0.3f);
                        Rect(Emblem, 0, 0f, 0.18f, 0.2f, 0.08f);
                        Disc(Cloth, 1, 0f, 0f, 0.11f);
                        Disc(Emblem, 2, 0f, 0f, 0.06f);
                        break;
                    case DistrictFocusKind.Technology: // a chip
                        Rect(Emblem, 0, 0f, 0f, 0.32f, 0.32f);
                        Rect(Cloth, 1, 0f, 0f, 0.18f, 0.18f);
                        for (int k = -1; k <= 1; k++)
                        {
                            Rect(Emblem, 0, k * 0.1f, 0.2f, 0.04f, 0.09f);
                            Rect(Emblem, 0, k * 0.1f, -0.2f, 0.04f, 0.09f);
                            Rect(Emblem, 0, 0.2f, k * 0.1f, 0.09f, 0.04f);
                            Rect(Emblem, 0, -0.2f, k * 0.1f, 0.09f, 0.04f);
                        }

                        break;
                    case DistrictFocusKind.Port: // an anchor
                        Disc(Emblem, 0, 0f, 0.24f, 0.08f);
                        Disc(Cloth, 1, 0f, 0.24f, 0.04f);
                        Rect(Emblem, 0, 0f, -0.03f, 0.06f, 0.4f);
                        Rect(Emblem, 0, 0f, 0.1f, 0.26f, 0.05f);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            Four(Emblem, 0, new float2(0f, -0.29f), new float2(s * 0.2f, -0.16f), new float2(s * 0.2f, -0.07f), new float2(0f, -0.21f));
                            Four(Emblem, 0, new float2(s * 0.13f, -0.11f), new float2(s * 0.26f, -0.14f), new float2(s * 0.24f, -0.02f), new float2(s * 0.2f, -0.02f));
                        }

                        break;
                    case DistrictFocusKind.Farming: // an ear of wheat
                        Rect(Emblem, 0, 0f, -0.12f, 0.03f, 0.4f);
                        Four(Emblem, 0, new float2(0f, 0.18f), new float2(0.05f, 0.27f), new float2(0f, 0.38f), new float2(-0.05f, 0.27f));
                        for (int row = 0; row < 4; row++)
                        {
                            float y = -0.08f + row * 0.08f;
                            for (int s = -1; s <= 1; s += 2)
                                Four(Emblem, 0, new float2(s * 0.02f, y), new float2(s * 0.13f, y + 0.05f), new float2(s * 0.14f, y + 0.14f), new float2(s * 0.03f, y + 0.07f));
                        }

                        break;
                }
            }
        }
    }
}
