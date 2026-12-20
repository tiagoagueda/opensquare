using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The noise walls along roads and railways that have them (issue #111,
    /// <c>CrossSection.NoiseWalls</c>): grey-green absorbent panels on steel
    /// posts about every <see cref="PostSpacing"/> metres, the same panels
    /// the noise is screened by (<see cref="NoiseSystem.AddWalls"/>). Display
    /// only; rebuilt when the roads or the ground change.
    /// </summary>
    public sealed class NoiseWallPresenter : MonoBehaviour
    {
        /// <summary>Distance between posts, metres; panel and post thickness, metres; how far the wall goes down into the ground.</summary>
        public const float PostSpacing = 4f, PanelThickness = 0.15f, PostThickness = 0.22f, Footing = 0.4f;

        const int Panel = 0, Post = 1, Buckets = 2;

        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(Buckets);
        readonly List<NoiseWall> m_Walls = new List<NoiseWall>();

        /// <summary>The walls' free ends at each node, by segment: where two segments of one road meet, they are joined (#837).</summary>
        readonly Dictionary<Entity, List<(Entity segment, float3 top, float height)>> m_Ends = new Dictionary<Entity, List<(Entity, float3, float)>>();
        readonly List<Entity> m_EndNodes = new List<Entity>();
        Mesh m_Mesh;
        Material m_PanelMaterial;
        Material m_PostMaterial;
        uint m_BuiltVersion = uint.MaxValue;
        int m_BuiltRibbons;
        readonly GroundWatch m_Ground = new GroundWatch();

        void Awake()
        {
            m_Mesh = new Mesh { name = "Noise walls" };
            m_Mesh.MarkDynamic();
            m_PanelMaterial = CityMaterials.Lit(new Color(0.47f, 0.55f, 0.50f));
            m_PostMaterial = CityMaterials.Lit(new Color(0.35f, 0.37f, 0.38f));
        }

        void OnDestroy() => Destroy(m_Mesh);

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.NoiseWalls);
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || !MapSession.HasMap)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            uint version = RoadNetworkEditor.GetVersion(em);
            TerrainMap map = MapSession.Current;
            // Every road at once: that waits for a city import's last batch of streets (issue #1100). The ground only
            // where the walls read it (issue #1028).
            if ((version != m_BuiltVersion || MotorwayRibbonDrawing.Version != m_BuiltRibbons || m_Ground.Moved(map)) && !OpenSquare.Simulation.Roads.RoadImport.Holding(em))
            {
                m_BuiltVersion = version;
                m_BuiltRibbons = MotorwayRibbonDrawing.Version;
                using (m_Ground.Watching(map)) Rebuild(em);
            }

            if (m_Mesh.subMeshCount < Buckets) return;
            if (m_Mesh.GetSubMesh(Panel).indexCount > 0) Graphics.RenderMesh(new RenderParams(m_PanelMaterial), m_Mesh, Panel, Matrix4x4.identity);
            if (m_Mesh.GetSubMesh(Post).indexCount > 0) Graphics.RenderMesh(new RenderParams(m_PostMaterial), m_Mesh, Post, Matrix4x4.identity);
        }

        void Rebuild(EntityManager em)
        {
            m_Builder.Clear();
            TerrainMap map = MapSession.Current;
            using EntityQuery query = em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadCrossSectionInfo));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (List<(Entity, float3, float)> list in m_Ends.Values) list.Clear();
            m_EndNodes.Clear();
            for (int i = 0; i < entities.Length; i++)
            {
                m_Walls.Clear();
                float height = NoiseSystem.AddWalls(em, entities[i], map, m_Walls);
                if (height <= 0f)
                {
                    continue;
                }

                // Beside the road as it is drawn (#1250); the noise they keep out is worked out where they were built.
                for (int w = 0; w < m_Walls.Count; w++)
                {
                    NoiseWall built = m_Walls[w];
                    float3 a = MotorwayRibbonDrawing.Drawn(entities[i], new float3(built.X0, 0f, built.Z0)), b = MotorwayRibbonDrawing.Drawn(entities[i], new float3(built.X1, 0f, built.Z1));
                    m_Walls[w] = new NoiseWall(a.x, a.z, built.Top0, b.x, b.z, built.Top1);
                }

                foreach (NoiseWall wall in m_Walls)
                {
                    AddPanel(wall, height);
                }

                NoteEnds(em, entities[i], height);
            }

            JoinEnds(em);

            m_Builder.ToMesh(m_Mesh);
        }

        /// <summary>Notes the free ends of a segment's walls (<see cref="m_Walls"/>) at the node each is nearer.</summary>
        void NoteEnds(EntityManager em, Entity segment, float height)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            if (!em.Exists(s.Start) || !em.Exists(s.End)) return;
            float3 start = em.GetComponentData<RoadNode>(s.Start).Position, end = em.GetComponentData<RoadNode>(s.End).Position;
            for (int i = 0; i < m_Walls.Count; i++)
            {
                for (int side = 0; side < 2; side++)
                {
                    NoiseWall w = m_Walls[i];
                    var p = side == 0 ? new float3(w.X0, w.Top0, w.Z0) : new float3(w.X1, w.Top1, w.Z1);
                    bool shared = false;
                    for (int j = 0; j < m_Walls.Count && !shared; j++)
                    {
                        if (j == i) continue;
                        NoiseWall o = m_Walls[j];
                        shared = math.distancesq(p.xz, new float2(o.X0, o.Z0)) < 1e-4f || math.distancesq(p.xz, new float2(o.X1, o.Z1)) < 1e-4f;
                    }

                    if (shared) continue;
                    Entity node = math.distancesq(p.xz, start.xz) <= math.distancesq(p.xz, end.xz) ? s.Start : s.End;
                    if (!m_Ends.TryGetValue(node, out List<(Entity, float3, float)> list)) m_Ends[node] = list = new List<(Entity, float3, float)>();
                    if (list.Count == 0) m_EndNodes.Add(node);
                    list.Add((segment, p, height));
                }
            }
        }

        /// <summary>
        /// Where only two segments meet, each wall runs on into the other's on the
        /// same side: the corner of a bend gets a panel from one wall's end to the
        /// other's, instead of a gap (#837). Walls at junctions end there.
        /// </summary>
        void JoinEnds(EntityManager em)
        {
            foreach (Entity node in m_EndNodes)
            {
                if (!em.Exists(node) || !em.HasBuffer<NodeSegment>(node) || em.GetBuffer<NodeSegment>(node, isReadOnly: true).Length != 2) continue;
                List<(Entity segment, float3 top, float height)> ends = m_Ends[node];
                float3 at = em.GetComponentData<RoadNode>(node).Position;
                for (int a = 0; a < ends.Count; a++)
                {
                    // The nearest end of the other segment's walls, if it is on the same side (nearer than the road is wide).
                    int best = -1;
                    float bestSq = float.MaxValue;
                    for (int b = 0; b < ends.Count; b++)
                    {
                        if (ends[b].segment == ends[a].segment) continue;
                        float d = math.distancesq(ends[a].top.xz, ends[b].top.xz);
                        if (d < bestSq) (best, bestSq) = (b, d);
                    }

                    // Each pair once, and only where the walls do not already meet.
                    if (best < a || bestSq < 1e-4f) continue;
                    float reach = math.distance(ends[a].top.xz, at.xz);
                    if (bestSq > reach * reach) continue;
                    float height = math.min(ends[a].height, ends[best].height);
                    AddPanel(new NoiseWall(ends[a].top.x, ends[a].top.z, ends[a].top.y, ends[best].top.x, ends[best].top.z, ends[best].top.y), height);
                }
            }
        }

        /// <summary>One straight stretch of wall: panels between posts, each panel's foot at the road's height there.</summary>
        void AddPanel(in NoiseWall wall, float height)
        {
            var a = new float3(wall.X0, wall.Top0 - height, wall.Z0);
            var b = new float3(wall.X1, wall.Top1 - height, wall.Z1);
            float2 d = b.xz - a.xz;
            float length = math.length(d);
            if (length < 0.05f)
            {
                return;
            }

            float yaw = math.atan2(d.x, d.y);
            int bays = math.max(1, (int)math.round(length / PostSpacing));
            for (int k = 0; k < bays; k++)
            {
                float3 p0 = math.lerp(a, b, k / (float)bays), p1 = math.lerp(a, b, (k + 1) / (float)bays);
                float3 mid = (p0 + p1) * 0.5f;
                float foot = math.min(p0.y, p1.y) - Footing;
                float top = math.max(p0.y, p1.y) + height;
                m_Builder.AddBoxAt(Panel, mid, foot, yaw, new float3(PanelThickness, top - foot, length / bays));
                m_Builder.AddBoxAt(Post, p0, p0.y - Footing, yaw, new float3(PostThickness, height + Footing + 0.1f, PostThickness));
            }

            m_Builder.AddBoxAt(Post, b, b.y - Footing, yaw, new float3(PostThickness, height + Footing + 0.1f, PostThickness));
        }
    }
}
