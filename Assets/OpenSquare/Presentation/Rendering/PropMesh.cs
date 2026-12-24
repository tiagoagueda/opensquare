using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Rendering
{
    /// <summary>
    /// A small mesh of boxes and flat shapes put together in code, one submesh
    /// for each material: the props homes get as they improve (issue #660), the
    /// banners of a district (issue #751). Flat shaded.
    /// </summary>
    public sealed class PropMesh
    {
        readonly List<Vector3> m_Vertices = new List<Vector3>();
        readonly List<Vector3> m_Normals = new List<Vector3>();
        readonly List<List<int>> m_Triangles = new List<List<int>>();

        public PropMesh(int materials)
        {
            for (int i = 0; i < materials; i++) m_Triangles.Add(new List<int>());
        }

        public bool IsEmpty => m_Vertices.Count == 0;

        public void Clear()
        {
            m_Vertices.Clear();
            m_Normals.Clear();
            foreach (List<int> t in m_Triangles) t.Clear();
        }

        /// <summary>A box about its centre; <paramref name="forward"/> is its depth's direction on the ground, sizes are whole ones (width, height, depth).</summary>
        public void Box(int material, float3 centre, float2 forward, float3 size)
        {
            float3 z = new float3(forward.x, 0f, forward.y) * (size.z * 0.5f);
            float3 x = new float3(forward.y, 0f, -forward.x) * (size.x * 0.5f);
            float3 y = new float3(0f, size.y * 0.5f, 0f);
            Face(material, centre + z, x, y);
            Face(material, centre - z, x, y);
            Face(material, centre + x, z, y);
            Face(material, centre - x, z, y);
            Face(material, centre + y, x, z);
            Face(material, centre - y, x, z);

            // A face about the middle m, spanned by a and b, seen from outside the box.
            void Face(int bucket, float3 m, float3 a, float3 b)
            {
                float3 normal = math.normalizesafe(m - centre, new float3(0f, 1f, 0f));
                Quad(bucket, m - a - b, m + a - b, m + a + b, m - a + b, normal);
            }
        }

        /// <summary>A rounded crown of leaves: a faceted ball squashed or stretched to its size.</summary>
        public void Crown(int material, float3 centre, float radius, float height)
        {
            const int Sides = 6;
            float half = height * 0.5f;
            for (int i = 0; i < Sides; i++)
            {
                math.sincos(i * 2f * math.PI / Sides, out float s0, out float c0);
                math.sincos((i + 1) * 2f * math.PI / Sides, out float s1, out float c1);
                float3 a = new float3(c0, 0f, s0) * radius, b = new float3(c1, 0f, s1) * radius;
                float3 up = new float3(0f, half, 0f), ring = new float3(0f, half * 0.45f, 0f);
                float3 side = math.normalize(a + b);
                Quad(material, centre + a - ring, centre + b - ring, centre + b + ring, centre + a + ring, side);
                Triangle(material, centre + a + ring, centre + b + ring, centre + up, math.normalize(side + new float3(0f, 1f, 0f)));
                Triangle(material, centre + a - ring, centre + b - ring, centre - up, math.normalize(side - new float3(0f, 1f, 0f)));
            }
        }

        /// <summary>A flat four-cornered shape whose front faces <paramref name="normal"/>.</summary>
        public void Quad(int material, float3 p0, float3 p1, float3 p2, float3 p3, float3 normal)
        {
            Triangle(material, p0, p1, p2, normal);
            Triangle(material, p0, p2, p3, normal);
        }

        /// <summary>A triangle whose front faces <paramref name="normal"/>.</summary>
        public void Triangle(int material, float3 p0, float3 p1, float3 p2, float3 normal)
        {
            // Unity's front faces wind clockwise seen from the front: cross(p1-p0, p2-p0) points out.
            if (math.dot(math.cross(p1 - p0, p2 - p0), normal) < 0f) (p1, p2) = (p2, p1);
            int i = m_Vertices.Count;
            m_Vertices.Add(p0);
            m_Vertices.Add(p1);
            m_Vertices.Add(p2);
            for (int k = 0; k < 3; k++) m_Normals.Add(normal);
            List<int> t = m_Triangles[material];
            t.Add(i);
            t.Add(i + 1);
            t.Add(i + 2);
        }

        /// <summary>Puts it all in a mesh, replacing what it held.</summary>
        public void Fill(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(m_Vertices);
            mesh.SetNormals(m_Normals);
            mesh.subMeshCount = m_Triangles.Count;
            for (int i = 0; i < m_Triangles.Count; i++) mesh.SetTriangles(m_Triangles[i], i, calculateBounds: false);
            mesh.RecalculateBounds();
        }

        /// <summary>Draws the submeshes that hold anything, each with its material.</summary>
        public static void Draw(Mesh mesh, IReadOnlyList<Material> materials)
        {
            for (int i = 0; i < mesh.subMeshCount && i < materials.Count; i++)
            {
                if (mesh.GetSubMesh(i).indexCount == 0) continue;
                var rp = new RenderParams(materials[i]) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, worldBounds = mesh.bounds };
                Graphics.RenderMesh(rp, mesh, i, Matrix4x4.identity);
            }
        }
    }
}
