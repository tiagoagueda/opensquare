using System.Collections.Generic;
using System.Diagnostics;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Terrain;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace OpenSquare.Presentation.Underground
{
    /// <summary>
    /// The entrances of every bore in the registry (#1679): the models of those within <see cref="DrawFrom"/>, each a mesh of
    /// its own built once and again only when its bores or the ground round it change; and the ground cut open at those
    /// within <see cref="OpenFrom"/>. Further away a mouth is a dark face, as nobody can look in.
    /// </summary>
    public sealed class TunnelEntranceDrawer
    {
        /// <summary>Metres from the camera within which an entrance is drawn, and within which its mouth is open.</summary>
        public const float DrawFrom = 5000f, OpenFrom = 800f;

        /// <summary>Milliseconds a frame for building entrances that came near; one at least.</summary>
        const double BudgetMs = 2.0;

        sealed class Drawn
        {
            public SharedEntrance Entrance;
            public Mesh Mesh, Plug;
            public readonly GroundWatch Ground = new GroundWatch();
            public List<HolePiece> Holes;
            public MaterialPropertyBlock HoleValues;
            public bool Open;
            public float Distance;
        }

        readonly Material[] m_Materials;
        readonly List<Drawn> m_All = new List<Drawn>();
        readonly TunnelMesh m_Build = new TunnelMesh();
        readonly List<Vector3> m_Vertices = new List<Vector3>(), m_Normals = new List<Vector3>();
        readonly Stopwatch m_Watch = new Stopwatch();
        readonly List<Drawn> m_Open = new List<Drawn>();
        uint m_For = uint.MaxValue;
        TerrainMap m_Map;

        /// <param name="materials">By <see cref="TunnelPart"/>; earth's is the ground's own.</param>
        public TunnelEntranceDrawer(Material[] materials) => m_Materials = materials;

        public int Count => m_All.Count;

        public void Clear()
        {
            foreach (Drawn d in m_All) Forget(d);
            m_All.Clear();
            if (m_Open.Count > 0) GroundHoles.Replace(new HolePiece[0]);
            m_Open.Clear();
            m_For = uint.MaxValue;
        }

        static void Forget(Drawn d)
        {
            if (d.Mesh != null) Object.Destroy(d.Mesh);
            if (d.Plug != null) Object.Destroy(d.Plug);
            d.Mesh = d.Plug = null;
            d.Holes = null;
        }

        /// <summary>The ways into the ground that are open now, nearest first.</summary>
        public void OpenMouths(List<(TunnelBore bore, bool atEnd)> into)
        {
            foreach (Drawn d in m_Open) into.AddRange(d.Entrance.Mouths);
        }

        public void Update(TerrainMap map, Vector3 camera)
        {
            if (map != m_Map) Clear();
            m_Map = map;
            if (map == null) return;
            bool changed = false;
            if (m_For != TunnelBoreRegistry.Version)
            {
                m_For = TunnelBoreRegistry.Version;
                Gather();
                changed = true;
            }

            m_Watch.Restart();
            bool built = false;
            foreach (Drawn d in m_All)
            {
                var at = new Vector3(d.Entrance.At.X, d.Entrance.At.Y, d.Entrance.At.Z);
                d.Distance = Vector3.Distance(at, camera);
                if (d.Distance > DrawFrom * 1.2f)
                {
                    if (d.Mesh != null) Forget(d);
                }
                else if (d.Distance < DrawFrom && (d.Mesh == null || d.Ground.Moved(map)) && (!built || m_Watch.Elapsed.TotalMilliseconds < BudgetMs))
                {
                    Build(d, map);
                    built = true;
                    changed |= d.Open;
                }

                bool open = d.Mesh != null && d.Distance < (d.Open ? OpenFrom * 1.1f : OpenFrom);
                changed |= open != d.Open;
                d.Open = open;
            }

            if (changed) Cut();
        }

        /// <summary>The entrances of the bores there are now; those whose bores are the same keep their models.</summary>
        void Gather()
        {
            var old = new Dictionary<int, Drawn>();
            foreach (Drawn d in m_All) old[d.Entrance.Key] = d;
            m_All.Clear();
            foreach (SharedEntrance e in SharedEntrance.Of(TunnelBoreRegistry.All))
            {
                if (old.TryGetValue(e.Key, out Drawn d) && Same(d.Entrance, e)) old.Remove(e.Key);
                else d = new Drawn { Entrance = e };
                m_All.Add(d);
            }

            foreach (Drawn d in old.Values) Forget(d);
        }

        static bool Same(SharedEntrance a, SharedEntrance b)
        {
            if (a.Mouths.Count != b.Mouths.Count) return false;
            for (int i = 0; i < a.Mouths.Count; i++)
            {
                if (!ReferenceEquals(a.Mouths[i].bore, b.Mouths[i].bore) || a.Mouths[i].atEnd != b.Mouths[i].atEnd) return false;
            }

            return true;
        }

        void Cut()
        {
            m_Open.Clear();
            foreach (Drawn d in m_All)
            {
                if (d.Open) m_Open.Add(d);
            }

            m_Open.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            var pieces = new List<HolePiece>();
            foreach (Drawn d in m_Open) pieces.AddRange(d.Holes);
            GroundHoles.Replace(pieces);
        }

        void Build(Drawn d, TerrainMap map)
        {
            SharedEntrance e = d.Entrance;
            m_Build.Clear();
            using (d.Ground.Watching(map))   // built again only when the ground it stands in moves (#1028)
            {
                e.Site.Ground = (x, z) =>
                {
                    System.Numerics.Vector3 w = e.World(x, 0f, z);
                    return map.HeightAt(new float2(w.X, w.Z)) - e.At.Y;
                };
                TunnelEntrances.Build(e.Site, m_Build);
                d.Holes = e.Holes();
            }

            if (d.Mesh == null) d.Mesh = new Mesh { name = "Tunnel entrance", indexFormat = IndexFormat.UInt32 };
            Fill(d.Mesh, e);
            d.HoleValues ??= new MaterialPropertyBlock();
            GroundHoles.Set(d.HoleValues, d.Holes);

            // The dark faces shown while the mouths are shut: before the entrance's plane, and a hood's at its front.
            m_Build.Clear();
            for (int i = 0; i < e.Site.Openings.Count; i++)
            {
                EntranceOpening o = e.Site.Openings[i];
                bool hood = (e.Site.Kind == TunnelPortalKind.Hood || e.Site.Kind == TunnelPortalKind.VentedHood) && e.Site.Hood > 0f;
                BoreOutline outline = hood ? TunnelEntrances.HoodOutline(e.Site, i) : o.Outline;
                float z = hood && outline.HalfWidth > o.Outline.HalfWidth ? 0.1f - e.Site.Hood : -0.03f;
                List<System.Numerics.Vector2> ring = outline.Ring(10);
                var middle = new System.Numerics.Vector3(o.X, o.Y + outline.SpringTop, z);
                for (int k = 0; k < ring.Count; k++)
                {
                    System.Numerics.Vector2 p = ring[k], q = ring[(k + 1) % ring.Count];
                    m_Build.Triangle(TunnelPart.Dark, middle, new System.Numerics.Vector3(o.X + p.X, o.Y + p.Y, z), new System.Numerics.Vector3(o.X + q.X, o.Y + q.Y, z), -System.Numerics.Vector3.UnitZ);
                }
            }

            if (d.Plug == null) d.Plug = new Mesh { name = "Tunnel mouth" };
            Fill(d.Plug, e);
        }

        void Fill(Mesh mesh, SharedEntrance e)
        {
            m_Vertices.Clear();
            m_Normals.Clear();
            var right = new Vector3(e.Inward.Y, 0f, -e.Inward.X);
            var inward = new Vector3(e.Inward.X, 0f, e.Inward.Y);
            foreach (System.Numerics.Vector3 v in m_Build.Vertices) m_Vertices.Add(right * v.X + Vector3.up * v.Y + inward * v.Z);
            foreach (System.Numerics.Vector3 n in m_Build.Normals) m_Normals.Add(right * n.X + Vector3.up * n.Y + inward * n.Z);
            mesh.Clear();
            mesh.SetVertices(m_Vertices);
            mesh.SetNormals(m_Normals);
            mesh.subMeshCount = TunnelMesh.Parts;
            for (int i = 0; i < TunnelMesh.Parts; i++) mesh.SetTriangles(m_Build.Triangles[i], i, calculateBounds: false);
            mesh.RecalculateBounds();
        }

        /// <param name="insides">Whether the bores' insides are drawn behind the open mouths; if not, the mouths are dark faces.</param>
        public void Draw(bool insides, int layer)
        {
            foreach (Drawn d in m_All)
            {
                if (d.Mesh == null) continue;
                Matrix4x4 at = Matrix4x4.Translate(new Vector3(d.Entrance.At.X, d.Entrance.At.Y, d.Entrance.At.Z));
                for (int i = 0; i < TunnelMesh.Parts; i++)
                {
                    if (d.Mesh.GetIndexCount(i) == 0) continue;
                    bool earth = i == (int)TunnelPart.Earth;
                    // In the slice of the underground view the ground is cut away, and the earth with it.
                    if (earth && (GroundHoles.Material == null || TerrainRenderer.CutMaterial != null)) continue;
                    var p = new RenderParams(earth ? GroundHoles.Material : m_Materials[i])
                    {
                        layer = layer, receiveShadows = true, shadowCastingMode = d.Distance < 1500f ? ShadowCastingMode.On : ShadowCastingMode.Off, matProps = earth ? d.HoleValues : null,
                    };
                    Graphics.RenderMesh(p, d.Mesh, i, at);
                }

                if (d.Open && insides) continue;
                var dark = new RenderParams(m_Materials[(int)TunnelPart.Dark]) { layer = layer, shadowCastingMode = ShadowCastingMode.Off };
                Graphics.RenderMesh(dark, d.Plug, (int)TunnelPart.Dark, at);
            }
        }
    }
}
