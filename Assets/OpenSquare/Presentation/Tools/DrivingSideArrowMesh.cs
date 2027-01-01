using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The arrows on every road and track while the driving-side brush is open (issue #1729): a pair, each lying in the half
    /// of the road its traffic keeps to, one on a one-way road; those whose side is not the map's in another colour. Only
    /// what is in view is drawn, about as many arrows whatever the height: they grow with it, one to a patch of ground
    /// (<see cref="DrivingSideArrows"/>). Made again when the roads change or the camera has moved enough to matter.
    /// </summary>
    sealed class DrivingSideArrowMesh
    {
        /// <summary>The most places with arrows at once: a view full of streets has far fewer.</summary>
        const int MaxPlaces = 3000;

        /// <summary>How far off arrows are drawn, as a multiple of the distance to what the camera looks at.</summary>
        const float Reach = 5f;

        /// <summary>The least time between two makings while the camera moves, seconds.</summary>
        const float Pause = 0.15f;

        /// <summary>What the arrows of one segment show, read once until the roads change.</summary>
        struct Look
        {
            public bool Shown, Forward, Back, OffMap;
            public TrafficSide Side;
            public float HalfWidth;
        }

        readonly List<(Entity segment, Bounds bounds)> m_Segments = new List<(Entity, Bounds)>();
        readonly Dictionary<Entity, Look> m_Looks = new Dictionary<Entity, Look>();
        readonly List<Entity> m_InView = new List<Entity>();
        readonly HashSet<(int2 patch, int heading)> m_Taken = new HashSet<(int2, int)>();
        readonly List<Vector3> m_Vertices = new List<Vector3>();
        readonly List<int> m_AsMap = new List<int>(), m_OffMap = new List<int>();
        readonly Plane[] m_Planes = new Plane[6];

        Mesh m_Mesh;
        Material m_AsMapMaterial, m_OffMapMaterial;
        World m_World;
        uint m_Version;
        TrafficSides m_MapSides;
        Vector3 m_At;
        Quaternion m_Turn;
        float m_MadeAt;
        bool m_Made;

        /// <summary>Draws the arrows for a camera, making them again first where that is due.</summary>
        public void Draw(EntityManager em, Camera camera)
        {
            if (m_Mesh == null)
            {
                m_Mesh = new Mesh { name = "Driving side arrows", indexFormat = IndexFormat.UInt32 };
                m_Mesh.MarkDynamic();
                m_AsMapMaterial = ViewColours.Unlit(ViewTone.Guide);
                m_OffMapMaterial = ViewColours.Unlit(ViewTone.Special);
            }

            uint version = RoadNetworkEditor.GetVersion(em);
            TrafficSides mapSides = SegmentSides.OfMap;
            if (!m_Made || m_World != em.World || m_Version != version || !m_MapSides.Equals(mapSides))
            {
                m_World = em.World;
                m_Version = version;
                m_MapSides = mapSides;
                ReadSegments(em);
                Make(em, camera);
            }
            else if (Time.unscaledTime - m_MadeAt > Pause)
            {
                Transform at = camera.transform;
                if ((at.position - m_At).magnitude > ViewDistance(camera) * 0.08f || Quaternion.Angle(at.rotation, m_Turn) > 2f) Make(em, camera);
            }

            if (m_Vertices.Count == 0) return;
            Graphics.RenderMesh(new RenderParams(m_AsMapMaterial) { shadowCastingMode = ShadowCastingMode.Off }, m_Mesh, 0, Matrix4x4.identity);
            Graphics.RenderMesh(new RenderParams(m_OffMapMaterial) { shadowCastingMode = ShadowCastingMode.Off }, m_Mesh, 1, Matrix4x4.identity);
        }

        /// <summary>Drops what was read, when the brush closes.</summary>
        public void Forget()
        {
            m_Made = false;
            m_World = null;
            m_Segments.Clear();
            m_Looks.Clear();
        }

        public void Destroy()
        {
            Forget();
            if (m_Mesh != null) Object.Destroy(m_Mesh);
            m_Mesh = null;
        }

        void ReadSegments(EntityManager em)
        {
            m_Segments.Clear();
            m_Looks.Clear();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using Unity.Collections.NativeArray<Entity> entities = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            using Unity.Collections.NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Unity.Collections.Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                Bezier3 c = segments[i].Curve;
                float3 lo = math.min(math.min(c.A, c.B), math.min(c.C, c.D)), hi = math.max(math.max(c.A, c.B), math.max(c.C, c.D));
                m_Segments.Add((entities[i], new Bounds((lo + hi) * 0.5f, hi - lo + new float3(20f, 40f, 20f))));
            }
        }

        /// <summary>From the camera to about what it looks at, metres.</summary>
        static float ViewDistance(Camera camera)
        {
            Vector3 p = camera.transform.position;
            float height = math.max(10f, p.y - MapSession.GroundHeight(p.x, p.z));
            return height / math.max(0.3f, -camera.transform.forward.y);
        }

        void Make(EntityManager em, Camera camera)
        {
            m_Made = true;
            m_MadeAt = Time.unscaledTime;
            m_At = camera.transform.position;
            m_Turn = camera.transform.rotation;
            m_Vertices.Clear();
            m_AsMap.Clear();
            m_OffMap.Clear();
            m_Taken.Clear();
            m_InView.Clear();

            float distance = ViewDistance(camera), length = DrivingSideArrows.Length(distance);
            float reach = distance * Reach;
            GeometryUtility.CalculateFrustumPlanes(camera, m_Planes);
            foreach ((Entity segment, Bounds bounds) in m_Segments)
            {
                if (bounds.SqrDistance(m_At) > reach * reach) continue;
                Bounds near = bounds;
                near.Expand(distance * 0.2f); // a little past the edge: the camera moves before they are made again
                if (GeometryUtility.TestPlanesAABB(m_Planes, near)) m_InView.Add(segment);
            }

            // Those off the map's side first, so none of them gives way to a neighbour that keeps it.
            Add(em, length, offMap: true);
            Add(em, length, offMap: false);

            m_Mesh.Clear();
            m_Mesh.SetVertices(m_Vertices);
            m_Mesh.subMeshCount = 2;
            m_Mesh.SetTriangles(m_AsMap, 0);
            m_Mesh.SetTriangles(m_OffMap, 1);
            m_Mesh.RecalculateBounds();
        }

        void Add(EntityManager em, float length, bool offMap)
        {
            float patch = DrivingSideArrows.Spacing(length) * 0.6f;
            foreach (Entity segment in m_InView)
            {
                if (m_Taken.Count >= MaxPlaces) return;
                if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) continue;
                Look look = LookOf(em, segment);
                if (!look.Shown || look.OffMap != offMap) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                int n = DrivingSideArrows.Along(data.Length, length);
                for (int i = 0; i < n; i++)
                {
                    float t = (i + 0.5f) / n;
                    float3 at = data.Curve.Position(t);
                    float3 along = data.Curve.Direction(t);
                    int heading = (int)math.round(math.atan2(along.z, along.x) / (math.PI * 0.5f)) & (look.Forward && look.Back ? 1 : 3); // both roads of a dual carriageway show
                    if (!m_Taken.Add(((int2)math.floor(at.xz / patch), heading))) continue;
                    if (look.Forward) Arrow(at, along, DrivingSideArrows.Across(look.Side, true, look.HalfWidth, length), length, offMap);
                    if (look.Back) Arrow(at, -along, -DrivingSideArrows.Across(look.Side, false, look.HalfWidth, length), length, offMap);
                }
            }
        }

        Look LookOf(EntityManager em, Entity segment)
        {
            if (m_Looks.TryGetValue(segment, out Look look)) return look;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            if (section != null && section.Class != RoadClass.Footway)
            {
                TrafficSides sides = SegmentSides.Of(em, segment);
                look.Shown = true;
                look.Side = SegmentSides.LaidFor(section, sides);
                look.OffMap = PaintDrivingSideCommand.Differ(section, sides, m_MapSides);
                look.HalfWidth = SegmentCrossSection.HalfWidth(em, segment);
                foreach (LaneSpec lane in section.Lanes)
                {
                    if (!lane.Type.IsForMovingVehicles() || lane.Type == LaneType.Biking) continue;
                    look.Forward |= lane.Direction != LaneDirection.Backward;
                    look.Back |= lane.Direction != LaneDirection.Forward;
                }

                if (!look.Forward && !look.Back) look.Forward = look.Back = true; // a cycle track
            }

            m_Looks[segment] = look;
            return look;
        }

        /// <summary>One flat arrow pointing <paramref name="along"/>, <paramref name="right"/> metres to the right of the point as it points.</summary>
        void Arrow(float3 at, float3 along, float right, float length, bool offMap)
        {
            float3 f = math.normalizesafe(new float3(along.x, 0f, along.z), new float3(0f, 0f, 1f));
            float3 r = new float3(f.z, 0f, -f.x);
            float half = length * 0.5f, shaft = DrivingSideArrows.Width(length) * 0.17f, wing = DrivingSideArrows.Width(length) * 0.5f, neck = length * 0.08f;
            float slope = along.y / math.max(0.05f, math.length(along.xz));
            List<int> triangles = offMap ? m_OffMap : m_AsMap;
            int v = m_Vertices.Count;
            Vertex(-half, -shaft);
            Vertex(neck, -shaft);
            Vertex(neck, shaft);
            Vertex(-half, shaft);
            Vertex(neck, -wing);
            Vertex(half, 0f);
            Vertex(neck, wing);
            // Clockwise from above: they face up.
            triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 2);
            triangles.Add(v); triangles.Add(v + 2); triangles.Add(v + 3);
            triangles.Add(v + 4); triangles.Add(v + 5); triangles.Add(v + 6);

            void Vertex(float forwards, float sideways)
            {
                float3 p = at + f * forwards + r * (right + sideways);
                p.y = math.max(at.y + slope * forwards, MapSession.GroundHeight(p.x, p.z)) + 0.6f + length * 0.02f; // over a bridge's deck, or the ground over a tunnel
                m_Vertices.Add(p);
            }
        }
    }
}
