using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Terrain
{
    /// <summary>
    /// Draws small water bodies (ponds) to their outline, level at their own water level, instead of as squares of
    /// the 8 m water grid (issue #1117). <see cref="TerrainRenderer"/> leaves the pond's samples out of its own water
    /// mesh. A pond smaller than <see cref="WaterPonds.MinDrawnArea"/> is not drawn at all. Ponds are grouped into
    /// 1 km cells, built when the camera comes near and dropped when it leaves, as <see cref="WaterLineRenderer"/> does.
    /// An island in a pond (an inner ring) is cut out of the picture, and the grid leaves it dry too.
    /// </summary>
    public sealed class WaterPondRenderer : MonoBehaviour
    {
        const float CellSize = 1000f;

        /// <summary>A little above the grid's water, so the pond's edge is not lost in it where the two meet.</summary>
        const float Lift = 0.02f;

        [Tooltip("Ponds are drawn within this distance of the camera, in metres.")]
        [SerializeField] float m_DrawDistance = 8000f;

        readonly Dictionary<int2, List<WaterPond>> m_Cells = new Dictionary<int2, List<WaterPond>>();
        readonly Dictionary<int2, Mesh> m_Meshes = new Dictionary<int2, Mesh>();
        readonly List<int2> m_Drop = new List<int2>();
        readonly List<int> m_Triangles = new List<int>();
        readonly List<float> m_Points = new List<float>();
        TerrainMap m_Map;
        Material m_Material;

        void Awake() => m_Material = new Material(Resources.Load<Shader>("Shaders/Water")) { name = "Water ponds" };

        void OnDestroy()
        {
            Clear();
            Destroy(m_Material);
        }

        void Clear()
        {
            foreach (Mesh mesh in m_Meshes.Values) Destroy(mesh);
            m_Meshes.Clear();
            m_Cells.Clear();
        }

        void Index(TerrainMap map)
        {
            Clear();
            m_Map = map;
            if (map == null) return;

            foreach (WaterPond pond in map.WaterPonds)
            {
                if (pond.OuterArea < WaterPonds.MinDrawnArea) continue;
                int2 cell = (int2)math.floor(new float2((pond.MinX + pond.MaxX) * 0.5f, (pond.MinZ + pond.MaxZ) * 0.5f) / CellSize);
                if (!m_Cells.TryGetValue(cell, out List<WaterPond> list)) m_Cells[cell] = list = new List<WaterPond>();
                list.Add(pond);
            }
        }

        void LateUpdate()
        {
            if (MapSession.Current != m_Map) Index(MapSession.Current);
            Camera camera = Camera.main;
            if (m_Map == null || camera == null || m_Cells.Count == 0 || !WaterView.Draws(WaterSurfaceKind.Ponds)) return;

            float3 position = camera.transform.position;
            int2 centre = (int2)math.floor(position.xz / CellSize);
            int reach = (int)math.ceil(m_DrawDistance / CellSize);
            var renderParams = new RenderParams(m_Material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            foreach (int2 cell in m_Cells.Keys)
            {
                if (math.cmax(math.abs(cell - centre)) > reach) continue;
                if (!m_Meshes.TryGetValue(cell, out Mesh mesh)) m_Meshes[cell] = mesh = Build(cell);
                if (mesh == null) continue;
                Graphics.RenderMesh(renderParams, mesh, 0, Matrix4x4.Translate(new Vector3(cell.x * CellSize, 0f, cell.y * CellSize)));
            }

            m_Drop.Clear();
            foreach (int2 cell in m_Meshes.Keys)
            {
                if (math.cmax(math.abs(cell - centre)) > reach + 2) m_Drop.Add(cell);
            }

            foreach (int2 cell in m_Drop)
            {
                if (m_Meshes[cell] != null) Destroy(m_Meshes[cell]);
                m_Meshes.Remove(cell);
            }
        }

        Mesh Build(int2 cell)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tidal = new List<Vector2>();
            var indices = new List<int>();
            float2 origin = (float2)cell * CellSize;

            foreach (WaterPond pond in m_Cells[cell])
            {
                m_Triangles.Clear();
                m_Points.Clear();
                if (!WaterPonds.Triangulate(pond, m_Points, m_Triangles)) continue;

                int count = m_Points.Count / 2;
                int baseIndex = vertices.Count;
                float y = pond.Surface + Lift;
                var flag = new Vector2(m_Map.Definition.IsTidal(pond.Surface) ? 1f : 0f, 0f);
                for (int i = 0; i < count; i++)
                {
                    vertices.Add(new Vector3(m_Points[2 * i] - origin.x, y, m_Points[2 * i + 1] - origin.y));
                    normals.Add(Vector3.up);
                    tidal.Add(flag);
                }

                foreach (int index in m_Triangles) indices.Add(baseIndex + index);
            }

            if (indices.Count == 0) return null;
            var mesh = new Mesh { name = $"Ponds {cell.x},{cell.y}" };
            if (vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, tidal);
            mesh.SetTriangles(indices, 0, calculateBounds: true);
            return mesh;
        }
    }
}
