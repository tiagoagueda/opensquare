using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rendering;
using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Assets
{
    /// <summary>
    /// Draws the hand-placed assets (trees, street furniture) as their package
    /// models, standing on the ground, or on the deck of a quay (#2125). Reads the simulation only. Placed again
    /// when the props change, a model or the catalogue arrives, or the ground
    /// moves under a prop (issue #1028: not on a timer), so props follow terraforming.
    /// A landmark or structure longer than the map (the Ponte 25 de Abril's
    /// approach viaduct, #1110) is drawn only as far as the map goes: its
    /// still parts cut along the map's edge (<see cref="MapEdgeClip"/>), its
    /// lamps beyond the edge left out, as its decks are built only that far.
    /// The rest are kept in map chunks (issue #698, <see cref="PropDrawing"/>): a
    /// chunk no camera sees costs nothing, a far one is drawn still from batches
    /// made once, and only the near ones are drawn tree by tree, swaying.
    /// </summary>
    public sealed class PlacedAssetPresenter : MonoBehaviour
    {
        readonly List<(uint key, Matrix4x4 world)> m_Instances = new List<(uint, Matrix4x4)>();

        /// <summary>One map chunk of <see cref="m_Instances"/> (issue #698): its run of <see cref="m_Ordered"/>, its bounds, and its still drawing for afar.</summary>
        sealed class Chunk
        {
            public int Start, Count;
            public Bounds Bounds;

            /// <summary>What its instances were when <see cref="Still"/> was filled: unchanged, its batches are kept (a dab of the brush elsewhere makes none again).</summary>
            public ulong Signature;
            public readonly ModelSet Still = new ModelSet { Still = true };
        }

        readonly List<Chunk> m_Chunks = new List<Chunk>();
        readonly Dictionary<(int x, int z), Chunk> m_ChunkAt = new Dictionary<(int x, int z), Chunk>();
        readonly HashSet<(int x, int z)> m_ChunksSeen = new HashSet<(int x, int z)>();
        readonly List<(int x, int z)> m_ChunksGone = new List<(int x, int z)>();
        readonly List<(uint key, Matrix4x4 world)> m_Ordered = new List<(uint, Matrix4x4)>();
        readonly List<(float reach, float height)> m_Extents = new List<(float, float)>();
        readonly InstanceChunks m_Grouping = new InstanceChunks();
        readonly List<float> m_X = new List<float>(), m_Z = new List<float>();

        /// <summary>Chunks drawn in the last frame, near and far (for the timings and the debug overlay).</summary>
        public int NearChunksDrawn { get; private set; }
        public int FarChunksDrawn { get; private set; }
        uint m_BuiltVersion = uint.MaxValue;
        TerrainMap m_BuiltMap;
        int m_BuiltModels = -1, m_BuiltCatalog = -1;

        /// <summary>Whether a structure cut at the map's edge waited for its model at the last build: one arriving builds again.</summary>
        bool m_WaitingForModels;
        readonly GroundWatch m_Ground = new GroundWatch();

        /// <summary>One still part of a structure cut at the map's edge: its mesh (cut, or the model's own when wholly on the map) and where it is drawn.</summary>
        readonly struct CutPart
        {
            public readonly Mesh Mesh;
            public readonly Material Material;
            public readonly Matrix4x4 World;

            /// <summary>Whether <see cref="Mesh"/> was made here (and is destroyed here), not the model's own.</summary>
            public readonly bool Made;

            public CutPart(Mesh mesh, Material material, Matrix4x4 world, bool made)
            {
                Mesh = mesh;
                Material = material;
                World = world;
                Made = made;
            }
        }

        /// <summary>A structure cut at the map's edge: its still parts, and its lamps on the map.</summary>
        sealed class Clipped
        {
            public uint Key;
            public Matrix4x4 World;
            public TerrainMap Map;
            public int ModelsVersion;
            public readonly List<CutPart> Parts = new List<CutPart>();
            public readonly List<Matrix4x4> Lamps = new List<Matrix4x4>(), Beacons = new List<Matrix4x4>();
        }

        /// <summary>The structures cut at the edge, by placed asset id; kept while they stand where they did.</summary>
        readonly Dictionary<int, Clipped> m_Clipped = new Dictionary<int, Clipped>();
        readonly List<Clipped> m_ClippedNow = new List<Clipped>();
        readonly HashSet<int> m_Seen = new HashSet<int>();
        readonly List<int> m_Gone = new List<int>();

        public int Count => m_Instances.Count + m_ClippedNow.Count;

        World m_ClockWorld;
        EntityQuery m_Clock;

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.Props);
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || !MapSession.HasMap) return;
            EntityManager em = world.EntityManager;
            uint version = PlacedAssets.Version(em);
            TerrainMap map = MapSession.Current;
            if (version != m_BuiltVersion || map != m_BuiltMap || (m_WaitingForModels && AssetModels.Version != m_BuiltModels) || AssetCatalog.Generation != m_BuiltCatalog
                || m_Ground.Moved(map) || DecksMoved(em))
            {
                using (m_Ground.Watching(map)) Rebuild(em);
                m_BuiltVersion = version;
                m_BuiltMap = map;
                m_BuiltModels = AssetModels.Version;
                m_BuiltCatalog = AssetCatalog.Generation;
            }

            // Swings, roundabouts, gates and sails move with the clock.
            if (m_ClockWorld != world)
            {
                m_ClockWorld = world;
                m_Clock = em.CreateEntityQuery(typeof(SimClock));
            }

            ModelPose pose = ModelPose.Standing(m_Clock.TryGetSingleton(out SimClock clock) ? clock : default);
            DrawChunks(pose);

            foreach (Clipped c in m_ClippedNow)
            {
                DrawClipped(c, pose);
            }
        }

        QuayDecks m_Decks;
        uint m_DeckRoads;

        /// <summary>Whether a road edit changed the height of a quay's deck (#2125).</summary>
        bool DecksMoved(EntityManager em)
        {
            if (m_Decks == null || !m_Decks.Any) return false;
            uint roads = Simulation.Roads.RoadNetworkEditor.GetVersion(em);
            if (roads == m_DeckRoads) return false;
            m_DeckRoads = roads;
            return !m_Decks.SameAs(PortSession.Decks(em));
        }

        /// <summary>
        /// Where a hand-placed thing is drawn (#2125): on the ground or the deck of the quay there, and a quay (<paramref name="id"/>)
        /// at its own deck's height, sloping along it as the deck does; its bollards stay upright.
        /// </summary>
        internal static Matrix4x4 Standing(QuayDecks decks, int id, float x, float z, float yaw, float size = 1f)
        {
            bool quay = false;
            float y = 0f, slope = 0f;
            if (decks != null) quay = decks.TryQuay(id, out y, out slope);
            if (!quay) y = PortSession.StandingHeight(decks, x, z);
            Matrix4x4 world = Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one * size);
            if (slope == 0f) return world;
            Matrix4x4 rise = Matrix4x4.identity;
            rise.m10 = slope;
            return world * rise;
        }

        void Rebuild(EntityManager em)
        {
            m_Instances.Clear();
            m_Extents.Clear();
            m_ClippedNow.Clear();
            m_Seen.Clear();
            m_WaitingForModels = false;
            MapDefinition map = MapSession.Current.Definition;
            // What stands on a quay stands on its deck, over the ground (#2125): the ground under the decks counts as read here.
            QuayDecks decks = m_Decks = PortSession.Decks(em);
            m_DeckRoads = Simulation.Roads.RoadNetworkEditor.GetVersion(em);
            if (decks != null)
            {
                foreach ((float minX, float minZ, float maxX, float maxZ) in decks.Boxes()) m_Ground.Footprint.AddBox(minX, minZ, maxX, maxZ);
            }

            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                // On the ground, but for a structure drawn in heights above sea level (a bridge, a viaduct).
                AssetDefinition definition = AssetCatalog.Current?.Find(a.AssetKey)?.Definition;
                Matrix4x4 world = Standing(decks, a.Id, a.Position.x, a.Position.y, a.Yaw, a.SizeFactor);
                world.m13 = StructureSpec.BaseHeight(definition, world.m13, map.SeaLevel);
                world *= FrameMatrix(a.Frame);
                bool cut = CutAtEdge(definition);
                if (cut && !AssetModels.TryGet(a.AssetKey, out _)) m_WaitingForModels = true;
                if (cut && TryClip(a, world, map, out Clipped clipped))
                {
                    m_Seen.Add(a.Id);
                    if (clipped != null) m_ClippedNow.Add(clipped);
                    continue;
                }

                m_Instances.Add((a.AssetKey, world));
                (double width, double depth, double height) = definition != null ? (definition.WidthMetres, definition.DepthMetres, definition.HeightMetres) : (0.0, 0.0, 0.0);
                m_Extents.Add((PropDrawing.Reach(width, depth, a.SizeFactor), PropDrawing.Height(height + Mathf.Abs(world.m10) * width, a.SizeFactor)));
            }

            GroupChunks();

            // Forget the cut meshes of structures taken away, or now wholly on the map.
            m_Gone.Clear();
            foreach (int id in m_Clipped.Keys)
            {
                if (!m_Seen.Contains(id)) m_Gone.Add(id);
            }

            foreach (int id in m_Gone)
            {
                Release(m_Clipped[id]);
                m_Clipped.Remove(id);
            }
        }

        /// <summary>Sorts the instances into map chunks (<see cref="InstanceChunks"/>), each with bounds that hold its models and a still drawing of them.</summary>
        void GroupChunks()
        {
            m_X.Clear();
            m_Z.Clear();
            foreach ((uint _, Matrix4x4 m) in m_Instances)
            {
                m_X.Add(m.m03);
                m_Z.Add(m.m23);
            }

            m_Grouping.Group(m_X, m_Z, m_Instances.Count, PropDrawing.ChunkSize);
            int[] order = m_Grouping.Order;
            m_Ordered.Clear();
            for (int i = 0; i < order.Length; i++) m_Ordered.Add(m_Instances[order[i]]);
            m_Chunks.Clear();
            m_ChunksSeen.Clear();
            foreach (InstanceChunks.Chunk run in m_Grouping.Chunks)
            {
                var cell = (run.X, run.Z);
                m_ChunksSeen.Add(cell);
                if (!m_ChunkAt.TryGetValue(cell, out Chunk c)) m_ChunkAt[cell] = c = new Chunk();
                m_Chunks.Add(c);
                c.Start = run.Start;
                c.Count = run.Count;
                ulong signature = 1469598103934665603UL;
                for (int n = run.Start; n < run.Start + run.Count; n++)
                {
                    (uint key, Matrix4x4 m) = m_Ordered[n];
                    signature = Mix(signature, key);
                    signature = Mix(signature, (uint)m.m03.GetHashCode());
                    signature = Mix(signature, (uint)m.m13.GetHashCode());
                    signature = Mix(signature, (uint)m.m23.GetHashCode());
                    signature = Mix(signature, (uint)m.m00.GetHashCode());
                    signature = Mix(signature, (uint)m.m02.GetHashCode());
                    signature = Mix(signature, (uint)m.m10.GetHashCode());
                }

                bool refill = signature != c.Signature || c.Still.Count != run.Count;
                c.Signature = signature;
                if (refill) c.Still.Clear();
                Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                for (int n = run.Start; n < run.Start + run.Count; n++)
                {
                    (uint key, Matrix4x4 m) = m_Ordered[n];
                    (float reach, float height) = m_Extents[order[n]];
                    min = Vector3.Min(min, new Vector3(m.m03 - reach, m.m13 - 1f, m.m23 - reach));
                    max = Vector3.Max(max, new Vector3(m.m03 + reach, m.m13 + height, m.m23 + reach));
                    if (refill) c.Still.Add(key, m);
                }

                c.Bounds = new Bounds((min + max) * 0.5f, max - min);
            }

            // Chunks left empty go, with their batches.
            m_ChunksGone.Clear();
            foreach ((int x, int z) cell in m_ChunkAt.Keys)
            {
                if (!m_ChunksSeen.Contains(cell)) m_ChunksGone.Add(cell);
            }

            foreach ((int x, int z) cell in m_ChunksGone) m_ChunkAt.Remove(cell);
        }

        static ulong Mix(ulong h, uint v) => (h ^ v) * 1099511628211UL;

        /// <summary>
        /// Draws the chunks some camera sees: near ones model by model, posed and swaying;
        /// far ones (<see cref="PropDrawing.DrawStill"/>) from their still batches.
        /// </summary>
        void DrawChunks(in ModelPose pose)
        {
            NearChunksDrawn = 0;
            FarChunksDrawn = 0;
            foreach (Chunk c in m_Chunks)
            {
                if (!ViewCulling.InView(c.Bounds)) continue;
                if (PropDrawing.DrawStill(ViewCulling.Distance(c.Bounds)))
                {
                    c.Still.Draw(pose);
                    FarChunksDrawn++;
                    continue;
                }

                for (int n = c.Start; n < c.Start + c.Count; n++)
                {
                    (uint key, Matrix4x4 m) = m_Ordered[n];
                    AssetModels.Draw(key, m, pose);
                }

                NearChunksDrawn++;
            }
        }

        /// <summary>
        /// A real map's projection at a located asset's place (issue #951,
        /// <see cref="PlacedAsset.Frame"/>) in the model's own axes, so its
        /// model and lamps land where the real place is on the map; the
        /// identity for everything else.
        /// </summary>
        internal static Matrix4x4 FrameMatrix(Unity.Mathematics.float4 frame)
        {
            if (frame.Equals(Unity.Mathematics.float4.zero)) return Matrix4x4.identity;
            Matrix4x4 m = Matrix4x4.identity;
            m.m00 = 1f + frame.x;
            m.m02 = frame.y;
            m.m20 = frame.z;
            m.m22 = 1f + frame.w;
            return m;
        }

        /// <summary>Whether an asset is cut at the map's edge when it runs past it: landmarks and structures with decks, not trees or benches.</summary>
        static bool CutAtEdge(AssetDefinition definition) =>
            definition != null && (definition.Type == BuildingType.Landmark || (definition.Decks != null && definition.Decks.Count > 0));

        /// <summary>
        /// The cut drawing of a structure at <paramref name="world"/> that runs past the map's edge: true with it
        /// (made now, or kept from before), true with null when it lies wholly off the map (nothing drawn); false
        /// when it lies wholly on the map, or its model is not loaded yet or cannot be read (drawn whole).
        /// </summary>
        bool TryClip(in PlacedAsset a, in Matrix4x4 world, MapDefinition map, out Clipped clipped)
        {
            clipped = null;
            if (!AssetModels.TryGet(a.AssetKey, out AssetModel model)) return false;
            if (m_Clipped.TryGetValue(a.Id, out Clipped kept) && kept.Key == a.AssetKey && kept.World == world && kept.Map == MapSession.Current &&
                kept.ModelsVersion == AssetModels.Version)
            {
                clipped = kept;
                return true;
            }

            float minX = map.Min.x, minZ = map.Min.y, maxX = map.Max.x, maxZ = map.Max.y;
            bool any = false, inside = true;
            foreach (AssetModel.Part part in model.Parts)
            {
                if (part.Mesh == null) continue;
                Bounds b = WorldBounds(part.Mesh.bounds, world * part.Local);
                MapEdgeClip.Fit fit = MapEdgeClip.FitOf(b.min.x, b.min.z, b.max.x, b.max.z, minX, minZ, maxX, maxZ);
                if (fit != MapEdgeClip.Fit.Inside) inside = false;
                if (fit != MapEdgeClip.Fit.Outside) any = true;
                // A part that cannot be read cannot be cut: the whole is drawn instead.
                if (fit == MapEdgeClip.Fit.Across && !AssetModels.IsPosed(part) &&
                    (!part.Mesh.isReadable || part.Mesh.GetTopology(part.SubMesh) != MeshTopology.Triangles)) return false;
            }

            if (inside) return false;
            if (kept != null)
            {
                Release(kept);
                m_Clipped.Remove(a.Id);
            }

            if (!any) return true;

            clipped = new Clipped { Key = a.AssetKey, World = world, Map = MapSession.Current, ModelsVersion = AssetModels.Version };
            foreach (AssetModel.Part part in model.Parts)
            {
                // Moving parts (a movable bridge's leaves) are posed each frame and drawn whole (DrawClipped).
                if (part.Mesh == null || AssetModels.IsPosed(part)) continue;
                Matrix4x4 partWorld = world * part.Local;
                Bounds b = WorldBounds(part.Mesh.bounds, partWorld);
                MapEdgeClip.Fit fit = MapEdgeClip.FitOf(b.min.x, b.min.z, b.max.x, b.max.z, minX, minZ, maxX, maxZ);
                if (fit == MapEdgeClip.Fit.Outside) continue;
                if (fit == MapEdgeClip.Fit.Inside)
                {
                    clipped.Parts.Add(new CutPart(part.Mesh, part.Material, partWorld, false));
                    continue;
                }

                Mesh cut = Cut(part.Mesh, part.SubMesh, partWorld, minX, minZ, maxX, maxZ);
                if (cut != null) clipped.Parts.Add(new CutPart(cut, part.Material, partWorld, true));
            }

            // Lamps and beacons on the map only.
            var lamps = new List<Matrix4x4>();
            var beacons = new List<Matrix4x4>();
            AssetModels.QueueLights(model, world, default, lamps, beacons);
            foreach (Matrix4x4 m in lamps)
            {
                if (OnMap(m, minX, minZ, maxX, maxZ)) clipped.Lamps.Add(m);
            }

            foreach (Matrix4x4 m in beacons)
            {
                if (OnMap(m, minX, minZ, maxX, maxZ)) clipped.Beacons.Add(m);
            }

            m_Clipped[a.Id] = clipped;
            return true;
        }

        static bool OnMap(in Matrix4x4 m, float minX, float minZ, float maxX, float maxZ) =>
            m.m03 >= minX && m.m03 <= maxX && m.m23 >= minZ && m.m23 <= maxZ;

        static void DrawClipped(Clipped c, in ModelPose pose)
        {
            foreach (CutPart part in c.Parts)
            {
                Material material = AssetModels.MaterialFor(part.Material, default, FireMark.None);
                if (!AssetModels.ParamsFor(part.Mesh, material, out RenderParams parameters)) continue;
                parameters.worldBounds = WorldBounds(part.Mesh.bounds, part.World);
                Graphics.RenderMesh(parameters, part.Mesh, 0, part.World);
            }

            // Its moving parts and living effects, posed as the whole model's would be, and its lamps on the map.
            AssetModels.DrawPosed(c.Key, c.World, pose, default, FireMark.None);
            AssetModels.AddLights(c.Lamps, c.Beacons);
            AssetModelRenderer.EnsureExists();
        }

        /// <summary>A part's mesh cut along the map's edge, in the part's own space, one submesh; null when nothing of it is on the map.</summary>
        static Mesh Cut(Mesh source, int subMesh, in Matrix4x4 partWorld, float minX, float minZ, float maxX, float maxZ)
        {
            Vector3[] positions = source.vertices;
            Vector3[] normals = source.normals;
            Vector4[] tangents = source.tangents;
            Color[] colours = source.colors;
            var uv0 = new List<Vector2>();
            var uv1 = new List<Vector2>();
            var uv2 = new List<Vector2>();
            source.GetUVs(0, uv0);
            source.GetUVs(1, uv1);
            source.GetUVs(2, uv2);
            int n = positions.Length;
            bool hasNormals = normals.Length == n, hasTangents = tangents.Length == n, hasColours = colours.Length == n;
            bool has0 = uv0.Count == n, has1 = uv1.Count == n, has2 = uv2.Count == n;

            // Each row: x and z on the map, then the vertex as stored.
            var rows = new List<float[]>(n);
            var row = new List<float>(24);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = positions[i], w = partWorld.MultiplyPoint3x4(p);
                row.Clear();
                row.Add(w.x);
                row.Add(w.z);
                row.Add(p.x);
                row.Add(p.y);
                row.Add(p.z);
                if (hasNormals) Add(row, normals[i].x, normals[i].y, normals[i].z);
                if (hasTangents) Add(row, tangents[i].x, tangents[i].y, tangents[i].z, tangents[i].w);
                if (has0) Add(row, uv0[i].x, uv0[i].y);
                if (has1) Add(row, uv1[i].x, uv1[i].y);
                if (has2) Add(row, uv2[i].x, uv2[i].y);
                if (hasColours) Add(row, colours[i].r, colours[i].g, colours[i].b, colours[i].a);
                rows.Add(row.ToArray());
            }

            var outRows = new List<float[]>();
            var triangles = new List<int>();
            MapEdgeClip.Clip(rows, source.GetTriangles(subMesh), minX, minZ, maxX, maxZ, outRows, triangles);
            if (triangles.Count == 0) return null;

            int count = outRows.Count;
            var outPositions = new Vector3[count];
            Vector3[] outNormals = hasNormals ? new Vector3[count] : null;
            Vector4[] outTangents = hasTangents ? new Vector4[count] : null;
            Color[] outColours = hasColours ? new Color[count] : null;
            List<Vector2> out0 = has0 ? new List<Vector2>(count) : null, out1 = has1 ? new List<Vector2>(count) : null, out2 = has2 ? new List<Vector2>(count) : null;
            for (int i = 0; i < count; i++)
            {
                float[] r = outRows[i];
                int k = 2;
                outPositions[i] = new Vector3(r[k], r[k + 1], r[k + 2]);
                k += 3;
                if (hasNormals)
                {
                    outNormals[i] = new Vector3(r[k], r[k + 1], r[k + 2]).normalized;
                    k += 3;
                }

                if (hasTangents)
                {
                    Vector3 t = new Vector3(r[k], r[k + 1], r[k + 2]).normalized;
                    outTangents[i] = new Vector4(t.x, t.y, t.z, r[k + 3] < 0f ? -1f : 1f);
                    k += 4;
                }

                if (has0)
                {
                    out0.Add(new Vector2(r[k], r[k + 1]));
                    k += 2;
                }

                if (has1)
                {
                    out1.Add(new Vector2(r[k], r[k + 1]));
                    k += 2;
                }

                if (has2)
                {
                    out2.Add(new Vector2(r[k], r[k + 1]));
                    k += 2;
                }

                if (hasColours) outColours[i] = new Color(r[k], r[k + 1], r[k + 2], r[k + 3]);
            }

            var mesh = new Mesh { name = source.name + " (cut at the map's edge)" };
            if (count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = outPositions;
            if (outNormals != null) mesh.normals = outNormals;
            if (outTangents != null) mesh.tangents = outTangents;
            if (outColours != null) mesh.colors = outColours;
            if (out0 != null) mesh.SetUVs(0, out0);
            if (out1 != null) mesh.SetUVs(1, out1);
            if (out2 != null) mesh.SetUVs(2, out2);
            mesh.SetTriangles(triangles, 0, true);
            mesh.UploadMeshData(true);
            return mesh;
        }

        static void Add(List<float> row, params float[] values) => row.AddRange(values);

        /// <summary>Local bounds carried by a matrix, as an axis-aligned box in the world.</summary>
        static Bounds WorldBounds(Bounds local, in Matrix4x4 m)
        {
            Vector3 centre = m.MultiplyPoint3x4(local.center), e = local.extents;
            var extents = new Vector3(
                Mathf.Abs(m.m00) * e.x + Mathf.Abs(m.m01) * e.y + Mathf.Abs(m.m02) * e.z,
                Mathf.Abs(m.m10) * e.x + Mathf.Abs(m.m11) * e.y + Mathf.Abs(m.m12) * e.z,
                Mathf.Abs(m.m20) * e.x + Mathf.Abs(m.m21) * e.y + Mathf.Abs(m.m22) * e.z);
            return new Bounds(centre, extents * 2f);
        }

        /// <summary>Destroys the meshes made for a cut structure; the model's own are kept.</summary>
        static void Release(Clipped c)
        {
            foreach (CutPart part in c.Parts)
            {
                if (part.Made && part.Mesh != null) Destroy(part.Mesh);
            }

            c.Parts.Clear();
        }

        void OnDestroy()
        {
            foreach (Clipped c in m_Clipped.Values) Release(c);
            m_Clipped.Clear();
        }
    }
}
