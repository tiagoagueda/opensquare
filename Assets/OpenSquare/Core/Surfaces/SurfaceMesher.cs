using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Surfaces
{
    /// <summary>Triangles of one material: places relative to the mesher's origin, clockwise seen from above (Unity's front).</summary>
    public sealed class SurfaceMesh
    {
        public readonly List<float3> Positions = new List<float3>();

        /// <summary>Metres across and along the pattern for a surface; the place in the atlas for a stamp.</summary>
        public readonly List<float2> Uvs = new List<float2>();

        /// <summary>How much each corner shines (stamps only).</summary>
        public readonly List<float> Gloss = new List<float>();
        public readonly List<int> Triangles = new List<int>();
    }

    /// <summary>
    /// Lays items on the ground: cut into pieces small enough to follow it, each a little above
    /// what it lies on so it does not flicker. Unity-free; the presenter turns the result into meshes.
    /// </summary>
    public sealed class SurfaceMesher
    {
        /// <summary>How far the lowest item lies above the ground and above a road, and what each level adds, metres. All stay under the paving of a road (0.25 m above the ground).</summary>
        public const float GroundLift = 0.05f, RoadSurfaceLift = 0.03f, LevelLift = 0.013f, RoadLevelLift = 0.006f;

        /// <summary>A stamp lies this much above its level.</summary>
        public const float StampLift = 0.006f;

        /// <summary>The largest piece, metres, and the smallest the ground's shape cuts it to.</summary>
        public const float CoarseMetres = 16f, FineMetres = 2f;

        /// <summary>How far flat pieces may be off the ground before they are cut smaller, metres.</summary>
        public const float Tolerance = 0.015f;

        readonly ISurfaceFrame m_Frame;
        readonly float2 m_Origin;
        readonly SurfacePrimitives m_Primitives = new SurfacePrimitives();

        /// <summary>By material key.</summary>
        public readonly Dictionary<string, SurfaceMesh> Surfaces = new Dictionary<string, SurfaceMesh>();
        public readonly SurfaceMesh Stamps = new SurfaceMesh();

        public SurfaceMesher(ISurfaceFrame frame, float2 origin)
        {
            m_Frame = frame;
            m_Origin = origin;
        }

        /// <summary>Lays one item. Call in drawing order (<see cref="SurfaceLayer.InChunk"/>).</summary>
        public void Add(SurfaceItem item)
        {
            SurfaceKindDef kind = SurfaceKinds.Of(item.Kind);
            if (kind == null || item.World == null || item.World.Length == 0) return;
            m_Primitives.Clear();
            kind.Build(item, m_Frame, m_Primitives);
            foreach (SurfacePolygon polygon in m_Primitives.Polygons)
            {
                if (SurfaceMaterials.Of(polygon.Material) == null) continue; // a mod's that is not here
                if (!Surfaces.TryGetValue(polygon.Material, out SurfaceMesh mesh)) Surfaces[polygon.Material] = mesh = new SurfaceMesh();
                Lay(polygon.Ring, polygon.Yaw, item, mesh);
            }

            foreach (SurfaceDecal decal in m_Primitives.Decals) Lay(decal, item);
        }

        float Lift(SurfaceItem item) => item.Anchor.Kind == SurfaceAnchorKind.Ground
            ? GroundLift + item.Level * LevelLift
            : RoadSurfaceLift + item.Level * RoadLevelLift;

        void Lay(float2[] ring, float yaw, SurfaceItem item, SurfaceMesh mesh)
        {
            float turn = math.radians(yaw), lift = Lift(item);
            float2 along = new float2(math.sin(turn), math.cos(turn));
            foreach (List<float2> piece in Pieces(ring, item.Anchor))
            {
                int first = mesh.Positions.Count;
                foreach (float2 p in piece)
                {
                    mesh.Positions.Add(Local(p, item.Anchor, lift));
                    float2 l = p - m_Origin;
                    mesh.Uvs.Add(new float2(l.x * along.y - l.y * along.x, l.x * along.x + l.y * along.y));
                    mesh.Gloss.Add(0f);
                }

                // The piece runs anticlockwise in (x, z), which from above is Unity's back: turn it over.
                for (int i = 2; i < piece.Count; i++)
                {
                    mesh.Triangles.Add(first);
                    mesh.Triangles.Add(first + i);
                    mesh.Triangles.Add(first + i - 1);
                }
            }
        }

        float3 Local(float2 p, SurfaceAnchor anchor, float lift) =>
            new float3(p.x - m_Origin.x, m_Frame.HeightAt(anchor, p) + lift, p.y - m_Origin.y);

        void Lay(SurfaceDecal decal, SurfaceItem item)
        {
            if (!SurfaceStamps.TryTile(decal.Stamp, out float4 tile)) return;
            float turn = math.radians(decal.Yaw), lift = Lift(item) + StampLift;
            float2 up = new float2(math.sin(turn), math.cos(turn)), right = new float2(up.y, -up.x);
            int nx = math.clamp((int)math.ceil(decal.Size.x), 1, 16), ny = math.clamp((int)math.ceil(decal.Size.y), 1, 16);
            float gloss = SurfaceStamps.Of(decal.Stamp).Gloss;
            int first = Stamps.Positions.Count;
            for (int y = 0; y <= ny; y++)
            {
                for (int x = 0; x <= nx; x++)
                {
                    float u = x / (float)nx, v = y / (float)ny;
                    float2 p = decal.Centre + right * ((u - 0.5f) * decal.Size.x) + up * ((v - 0.5f) * decal.Size.y);
                    Stamps.Positions.Add(Local(p, item.Anchor, lift));
                    Stamps.Uvs.Add(new float2(math.lerp(tile.x, tile.z, u), math.lerp(tile.y, tile.w, v)));
                    Stamps.Gloss.Add(gloss);
                }
            }

            for (int y = 0; y < ny; y++)
            {
                for (int x = 0; x < nx; x++)
                {
                    int a = first + y * (nx + 1) + x, b = a + 1, c = a + nx + 1, d = c + 1;
                    Stamps.Triangles.Add(a);
                    Stamps.Triangles.Add(c);
                    Stamps.Triangles.Add(d);
                    Stamps.Triangles.Add(a);
                    Stamps.Triangles.Add(d);
                    Stamps.Triangles.Add(b);
                }
            }
        }

        /// <summary>A polygon cut to follow what it lies on: convex pieces, anticlockwise in (x, z).</summary>
        public List<List<float2>> Pieces(IReadOnlyList<float2> ring, SurfaceAnchor anchor)
        {
            var pieces = new List<List<float2>>();
            List<int> triangles = SurfaceGeometry.Triangulate(ring);
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                var triangle = new List<float2> { ring[triangles[i]], ring[triangles[i + 1]], ring[triangles[i + 2]] };
                Cut(triangle, CoarseMetres, anchor, pieces);
            }

            return pieces;
        }

        void Cut(List<float2> piece, float side, SurfaceAnchor anchor, List<List<float2>> into)
        {
            float2 lo = piece[0], hi = piece[0];
            foreach (float2 p in piece)
            {
                lo = math.min(lo, p);
                hi = math.max(hi, p);
            }

            var column = new List<float2>();
            var half = new List<float2>();
            for (float x = math.floor(lo.x / side) * side; x < hi.x; x += side)
            {
                SurfaceGeometry.ClipAxis(piece, true, x, true, half);
                SurfaceGeometry.ClipAxis(half, true, x + side, false, column);
                if (column.Count < 3) continue;
                for (float z = math.floor(lo.y / side) * side; z < hi.y; z += side)
                {
                    var cell = new List<float2>();
                    SurfaceGeometry.ClipAxis(column, false, z, true, half);
                    SurfaceGeometry.ClipAxis(half, false, z + side, false, cell);
                    if (cell.Count < 3 || SurfaceGeometry.Area(cell) < 1e-5) continue;
                    // Halved until each piece is as flat as the ground under it.
                    if (side <= FineMetres || Flat(cell, anchor)) into.Add(cell);
                    else Cut(cell, side * 0.5f, anchor, into);
                }
            }
        }

        /// <summary>Whether the ground under a piece is as flat as the piece.</summary>
        bool Flat(List<float2> piece, SurfaceAnchor anchor)
        {
            float2 a = piece[0];
            float ha = m_Frame.HeightAt(anchor, a);
            for (int i = 2; i < piece.Count; i++)
            {
                float2 b = piece[i - 1], c = piece[i];
                float hb = m_Frame.HeightAt(anchor, b), hc = m_Frame.HeightAt(anchor, c);
                const int steps = 4;
                for (int u = 0; u <= steps; u++)
                {
                    for (int v = 0; v <= steps - u; v++)
                    {
                        float s = u / (float)steps, t = v / (float)steps;
                        float2 p = a + (b - a) * s + (c - a) * t;
                        if (math.abs(m_Frame.HeightAt(anchor, p) - (ha + (hb - ha) * s + (hc - ha) * t)) > Tolerance) return false;
                    }
                }
            }

            return true;
        }
    }
}
