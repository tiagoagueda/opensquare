using System.Collections.Generic;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Surfaces
{
    /// <summary>
    /// Draws the surface layer (issues #701 and #702; docs/SURFACES.md): plazas, painted areas,
    /// strips and stamps, one mesh for each <see cref="SurfaceLayer.ChunkMetres"/> square with
    /// anything in it, a submesh for each material. A square is built again when something in it
    /// changed, when the ground under it did, and, with anything painted on a road in it, when the
    /// roads did; a few a frame, so a large change never holds a frame up.
    /// </summary>
    public sealed class SurfaceLayerPresenter : MonoBehaviour
    {
        /// <summary>How many squares are built in one frame.</summary>
        const int ChunksAFrame = 4;

        sealed class Chunk
        {
            public GameObject Object;
            public Mesh Mesh;
            public MeshRenderer Renderer;

            /// <summary>Smallest box round what is drawn (min x, min z, max x, max z).</summary>
            public float4 Box;

            /// <summary>Whether anything in it lies on a road or junction.</summary>
            public bool OnRoads;
        }

        readonly Dictionary<int2, Chunk> m_Chunks = new Dictionary<int2, Chunk>();
        readonly HashSet<int2> m_Stale = new HashSet<int2>();
        readonly List<int2> m_Changed = new List<int2>(), m_Now = new List<int2>();
        readonly List<ChangedArea> m_Ground = new List<ChangedArea>();
        SurfaceLayer m_Layer;
        uint m_Version, m_Roads, m_Terrain;
        TerrainMap m_Map;
        Transform m_Root;

        /// <summary>How many squares are drawn now.</summary>
        public int ChunkCount => m_Chunks.Count;

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            SurfaceLayer layer = world != null && world.IsCreated ? SurfaceLayerState.Find(world.EntityManager) : null;
            if (layer != m_Layer || MapSession.Current != m_Map)
            {
                ClearAll();
                m_Layer = layer;
                m_Map = MapSession.Current;
                m_Version = 0;
                m_Terrain = m_Map?.DeltaRevision ?? 0;
                if (layer != null) m_Roads = SurfaceRoads.Version(world.EntityManager);
            }

            if (layer == null || layer.Count == 0 && m_Chunks.Count == 0 && m_Version == layer.Version) return;
            EntityManager em = world.EntityManager;
            if (m_Version != layer.Version)
            {
                layer.ChangedSince(m_Version, m_Changed);
                foreach (int2 chunk in m_Changed) m_Stale.Add(chunk);
                m_Version = layer.Version;
            }

            if (RoadImport.Holding(em)) return; // the streets are still coming: once, when they are all there
            uint roads = SurfaceRoads.Version(em);
            if (roads != m_Roads)
            {
                m_Roads = roads;
                foreach (KeyValuePair<int2, Chunk> c in m_Chunks)
                {
                    if (c.Value.OnRoads) m_Stale.Add(c.Key);
                }
            }

            if (m_Map != null && m_Map.DeltaRevision != m_Terrain)
            {
                m_Ground.Clear();
                bool known = m_Map.Changes.Since(m_Terrain, m_Map.DeltaRevision, m_Ground);
                m_Terrain = m_Map.DeltaRevision;
                foreach (KeyValuePair<int2, Chunk> c in m_Chunks)
                {
                    float4 b = c.Value.Box;
                    if (!known || TerrainChanges.AnyMeets(m_Ground, b.x, b.y, b.z, b.w)) m_Stale.Add(c.Key);
                }
            }

            if (m_Stale.Count == 0) return;
            m_Now.Clear();
            foreach (int2 chunk in m_Stale)
            {
                m_Now.Add(chunk);
                if (m_Now.Count == ChunksAFrame) break;
            }

            SurfaceFrame frame = SurfaceRoads.Frame(em);
            foreach (int2 chunk in m_Now)
            {
                m_Stale.Remove(chunk);
                Build(chunk, layer.InChunk(chunk), frame);
            }
        }

        void Build(int2 key, List<SurfaceItem> items, SurfaceFrame frame)
        {
            if (items.Count == 0)
            {
                if (m_Chunks.TryGetValue(key, out Chunk gone))
                {
                    Drop(gone);
                    m_Chunks.Remove(key);
                }

                return;
            }

            var origin = new float2(key.x, key.y) * SurfaceLayer.ChunkMetres;
            var mesher = new SurfaceMesher(frame, origin);
            var box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            bool onRoads = false;
            foreach (SurfaceItem item in items)
            {
                mesher.Add(item);
                float4 b = item.Bounds();
                box = new float4(math.min(box.xy, b.xy), math.max(box.zw, b.zw));
                onRoads |= item.Anchor.Kind != SurfaceAnchorKind.Ground;
            }

            if (!m_Chunks.TryGetValue(key, out Chunk chunk)) m_Chunks[key] = chunk = Create(key, origin);
            chunk.Box = box;
            chunk.OnRoads = onRoads;
            SurfaceMeshes.Fill(chunk.Mesh, chunk.Renderer, mesher);
        }

        Chunk Create(int2 key, float2 origin)
        {
            if (m_Root == null)
            {
                m_Root = new GameObject("Surface layer").transform;
                m_Root.SetParent(transform, false);
            }

            var go = new GameObject($"Surfaces {key.x} {key.y}");
            go.transform.SetParent(m_Root, false);
            go.transform.position = new Vector3(origin.x, 0f, origin.y);
            var mesh = new Mesh { name = go.name };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // flat on the ground
            return new Chunk { Object = go, Mesh = mesh, Renderer = renderer };
        }

        static void Drop(Chunk chunk)
        {
            Destroy(chunk.Mesh);
            Destroy(chunk.Object);
        }

        void ClearAll()
        {
            foreach (Chunk chunk in m_Chunks.Values) Drop(chunk);
            m_Chunks.Clear();
            m_Stale.Clear();
        }

        void OnDestroy() => ClearAll();
    }
}
