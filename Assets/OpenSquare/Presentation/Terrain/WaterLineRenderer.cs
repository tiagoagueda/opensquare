using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Terrain
{
    /// <summary>
    /// Draws streams, ditches and small rivers as ribbons at their true width.
    /// They are narrower than the terrain grid, so the water raster cannot show
    /// them; the importer dips the ground under them instead. Ribbons are
    /// grouped into 1 km cells, built when the camera comes near and dropped
    /// when it leaves.
    /// </summary>
    public sealed class WaterLineRenderer : MonoBehaviour
    {
        const float CellSize = 1000f;

        [Tooltip("Ribbons are drawn within this distance of the camera's focus, in metres.")]
        [SerializeField] float m_DrawDistance = 6000f;

        struct Run
        {
            public WaterLine Line;
            public int First;
            public int Last;
        }

        readonly Dictionary<int2, List<Run>> m_Runs = new Dictionary<int2, List<Run>>();
        readonly Dictionary<int2, Mesh> m_Meshes = new Dictionary<int2, Mesh>();
        readonly List<int2> m_Drop = new List<int2>();
        TerrainMap m_Map;
        Material m_Material;

        // The roads on the ground, as x and z pairs, with the road network's version they were read at: a stream goes under them in a culvert (#1109).
        readonly List<float[]> m_Roads = new List<float[]>();
        World m_RoadWorld;
        EntityQuery m_NetworkQuery, m_SegmentQuery;
        uint m_RoadVersion = uint.MaxValue;

        void Awake()
        {
            m_Material = new Material(Resources.Load<Shader>("Shaders/Water")) { name = "Water lines" };
            // Ponds are drawn to their outline beside the streams (#1117).
            if (GetComponent<WaterPondRenderer>() == null) gameObject.AddComponent<WaterPondRenderer>();
        }

        void OnDestroy()
        {
            Clear();
            Destroy(m_Material);
        }

        void Clear()
        {
            foreach (Mesh mesh in m_Meshes.Values) Destroy(mesh);
            m_Meshes.Clear();
            m_Runs.Clear();
            m_Roads.Clear();
            m_RoadVersion = uint.MaxValue;
        }

        void Index(TerrainMap map)
        {
            Clear();
            m_Map = map;
            if (map == null) return;

            float ribbonBelow = WaterFeatures.RibbonBelowWidth(map.Definition.CellSize);
            foreach (WaterLine line in map.WaterLines)
            {
                if (line.Width >= ribbonBelow || line.Points.Length < 2 || line.IsDry) continue; // a dry bed has no water to draw (#961)

                int start = 0;
                int2 cell = CellOf((line.Points[0] + line.Points[1]) * 0.5f);
                for (int k = 2; k < line.Points.Length; k++)
                {
                    int2 next = CellOf((line.Points[k - 1] + line.Points[k]) * 0.5f);
                    if (!next.Equals(cell))
                    {
                        Add(cell, new Run { Line = line, First = start, Last = k - 1 });
                        start = k - 1;
                        cell = next;
                    }
                }

                Add(cell, new Run { Line = line, First = start, Last = line.Points.Length - 1 });
            }
        }

        void Add(int2 cell, Run run)
        {
            if (!m_Runs.TryGetValue(cell, out List<Run> list)) m_Runs[cell] = list = new List<Run>();
            list.Add(run);
        }

        static int2 CellOf(float2 p) => (int2)math.floor(p / CellSize);

        void LateUpdate()
        {
            if (MapSession.Current != m_Map) Index(MapSession.Current);
            Camera camera = Camera.main;
            if (m_Map == null || camera == null || m_Runs.Count == 0 || !WaterView.Draws(WaterSurfaceKind.Lines)) return;

            // Only near the ground: from high up a 3 m stream is less than a pixel.
            float3 position = camera.transform.position;
            float height = position.y - m_Map.HeightAt(position.xz);
            if (height > m_DrawDistance) return;
            FollowWater();
            FollowRoads();

            int2 centre = CellOf(position.xz);
            int reach = (int)math.ceil(m_DrawDistance / CellSize);
            var renderParams = new RenderParams(m_Material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            for (int z = -reach; z <= reach; z++)
            {
                for (int x = -reach; x <= reach; x++)
                {
                    int2 cell = centre + new int2(x, z);
                    if (!m_Runs.ContainsKey(cell)) continue;
                    if (!m_Meshes.TryGetValue(cell, out Mesh mesh)) m_Meshes[cell] = mesh = Build(cell);
                    Graphics.RenderMesh(renderParams, mesh, 0, Matrix4x4.Translate(new Vector3(cell.x * CellSize, 0f, cell.y * CellSize)));
                }
            }

            // Forget cells well out of range.
            m_Drop.Clear();
            foreach (int2 cell in m_Meshes.Keys)
            {
                if (math.cmax(math.abs(cell - centre)) > reach + 2) m_Drop.Add(cell);
            }

            foreach (int2 cell in m_Drop)
            {
                Destroy(m_Meshes[cell]);
                m_Meshes.Remove(cell);
            }
        }

        // The play-time water when the meshes were built: a reservoir filling or emptying builds them again, at most every few seconds.
        uint m_WaterRevision;
        float m_NextWaterCheck;

        void FollowWater()
        {
            if (m_Map == null || Time.unscaledTime < m_NextWaterCheck) return;
            m_NextWaterCheck = Time.unscaledTime + 3f;
            uint revision = m_Map.WaterRevision;
            if (revision == m_WaterRevision) return;
            m_WaterRevision = revision;
            foreach (Mesh mesh in m_Meshes.Values) Destroy(mesh);
            m_Meshes.Clear();
        }

        /// <summary>Reads the roads again when the network has changed, and drops the meshes then, so new roads cut the streams.</summary>
        void FollowRoads()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            if (m_RoadWorld != world)
            {
                m_RoadWorld = world;
                m_NetworkQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<RoadNetwork>());
                m_SegmentQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
                m_RoadVersion = uint.MaxValue;
            }

            if (!m_NetworkQuery.TryGetSingleton(out RoadNetwork network) || network.Version == m_RoadVersion) return;
            // Not while a city import is still laying its streets (#1100): one read when it is done.
            if (OpenSquare.Simulation.Roads.RoadImport.Holding(world.EntityManager)) return;
            m_RoadVersion = network.Version;
            m_Roads.Clear();
            using NativeArray<RoadSegment> segments = m_SegmentQuery.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            foreach (RoadSegment segment in segments)
            {
                // A bridge or a tunnel leaves the stream open beside it.
                if (segment.Vertical.Elevates() || segment.Vertical.Tunnels()) continue;
                int steps = math.clamp((int)(segment.Length / 8f) + 1, 1, 64);
                var line = new float[(steps + 1) * 2];
                for (int k = 0; k <= steps; k++)
                {
                    float3 p = segment.Curve.Position(k / (float)steps);
                    line[2 * k] = p.x;
                    line[2 * k + 1] = p.z;
                }

                m_Roads.Add(line);
            }

            foreach (Mesh mesh in m_Meshes.Values) Destroy(mesh);
            m_Meshes.Clear();
        }

        /// <summary>For each point of a run, the play-time body standing over the line's own water there (0 for none).</summary>
        int[] Drowned(in Run run)
        {
            int n = run.Last - run.First + 1;
            var xs = new float[n];
            var zs = new float[n];
            var surface = new float[n];
            for (int k = 0; k < n; k++)
            {
                xs[k] = run.Line.Points[run.First + k].x;
                zs[k] = run.Line.Points[run.First + k].y;
                surface[k] = run.Line.Surface[run.First + k];
            }

            TerrainMap map = m_Map;
            return RiverMap.Drowned(xs, zs, map.PlayWaterBodyAt, surface);
        }

        Mesh Build(int2 cell)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tidal = new List<Vector2>();
            var indices = new List<int>();
            float highWater = m_Map.Definition.SeaLevel + m_Map.Definition.Tide.MaxRise;
            float2 origin = (float2)cell * CellSize;

            foreach (Run run in m_Runs[cell])
            {
                float2[] p = run.Line.Points;
                float half = run.Line.Width * 0.5f;
                int baseIndex = vertices.Count;
                for (int k = run.First; k <= run.Last; k++)
                {
                    float2 back = k > 0 ? p[k] - p[k - 1] : p[k + 1] - p[k];
                    float2 ahead = k + 1 < p.Length ? p[k + 1] - p[k] : back;
                    float2 dir = math.normalizesafe(math.normalizesafe(back) + math.normalizesafe(ahead), new float2(1f, 0f));
                    float2 right = new float2(dir.y, -dir.x) * half;
                    float y = run.Line.Surface[k] + 0.05f;
                    float2 l = p[k] - right - origin, r = p[k] + right - origin;
                    vertices.Add(new Vector3(l.x, y, l.y));
                    vertices.Add(new Vector3(r.x, y, r.y));
                    normals.Add(Vector3.up);
                    normals.Add(Vector3.up);
                    // Near the mouth the river rises with the tide.
                    var flag = new Vector2(WaterShoreLevels.StreamRisesWithTide(run.Line.Surface[k], m_Map.Definition.SeaLevel, highWater) ? 2f : 0f, 0f);
                    tidal.Add(flag);
                    tidal.Add(flag);
                }

                // A reservoir that drowns the stream hides it there (#581): its water stands over the old line.
                int[] drowned = Drowned(run);
                for (int k = 0; k < run.Last - run.First; k++)
                {
                    if (drowned[k] != 0 || drowned[k + 1] != 0) continue;
                    // A road on the ground over the stream: it runs in a culvert there (#1109).
                    float2 s0 = p[run.First + k], s1 = p[run.First + k + 1];
                    if (WaterCulverts.Crosses(s0.x, s0.y, s1.x, s1.y, m_Roads, WaterCulverts.DefaultRoadHalfWidth)) continue;
                    int a = baseIndex + 2 * k;
                    // left0, left1, right0 / right0, left1, right1, clockwise from above for travel in any direction:
                    // check orientation per quad to keep faces up.
                    Vector3 l0 = vertices[a], r0 = vertices[a + 1], l1 = vertices[a + 2];
                    bool up = Vector3.Cross(l1 - l0, r0 - l0).y > 0f;
                    if (up)
                    {
                        indices.Add(a); indices.Add(a + 2); indices.Add(a + 1);
                        indices.Add(a + 1); indices.Add(a + 2); indices.Add(a + 3);
                    }
                    else
                    {
                        indices.Add(a); indices.Add(a + 1); indices.Add(a + 2);
                        indices.Add(a + 1); indices.Add(a + 3); indices.Add(a + 2);
                    }
                }
            }

            var mesh = new Mesh { name = $"Streams {cell.x},{cell.y}" };
            if (vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, tidal);
            mesh.SetTriangles(indices, 0, calculateBounds: true);
            return mesh;
        }
    }
}
