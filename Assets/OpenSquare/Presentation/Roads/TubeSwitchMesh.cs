using System.Collections.Generic;
using OpenSquare.Core.Rail;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The widened tubes of a vacuum tube's switches (#1179) as one mesh: along
    /// each switch, the outline round its two roads' tubes
    /// (<see cref="TubeProfile.Capsule"/>) at each of <see cref="TubeSwitch"/>'s
    /// cross-sections, smooth all round, closed at both ends by a flat plate
    /// the tubes run into. Built by <see cref="RailSwitchPresenter"/>.
    /// </summary>
    public sealed class TubeSwitchMesh
    {
        /// <summary>Points round the widened tube's outline: a half circle of nine round each tube.</summary>
        public const int Sides = TubeProfile.Sides + 2;

        /// <summary>The widened tube's radius round each tube, metres: clear of the stiffeners.</summary>
        public const float Radius = TubeProfile.Radius + TubeProfile.SwitchClearance;

        readonly List<Vector3> m_Vertices = new List<Vector3>();
        readonly List<Vector3> m_Normals = new List<Vector3>();
        readonly List<int> m_Triangles = new List<int>();
        readonly List<System.Numerics.Vector2> m_Points = new List<System.Numerics.Vector2>();
        readonly List<System.Numerics.Vector2> m_PointNormals = new List<System.Numerics.Vector2>();

        public IReadOnlyList<Vector3> Vertices => m_Vertices;
        public IReadOnlyList<int> Triangles => m_Triangles;

        public void Clear()
        {
            m_Vertices.Clear();
            m_Normals.Clear();
            m_Triangles.Clear();
        }

        /// <summary>One switch's widened tube from its cross-sections; nothing for fewer than two.</summary>
        public void Add(List<TubeSwitchRing> rings)
        {
            if (rings == null || rings.Count < 2) return;
            int previous = -1;
            float3 forward = default;
            for (int i = 0; i < rings.Count; i++)
            {
                TubeSwitchRing ring = rings[i];
                float3 middle = Of(ring.Middle) + new float3(0f, TubeProfile.RunningLevelOverLine + TubeProfile.CentreHeight, 0f);
                float3 across = Of(ring.Across);
                TubeProfile.Capsule(ring.HalfSpread, Radius, Sides, m_Points, m_PointNormals);
                int first = m_Vertices.Count;
                for (int k = 0; k < Sides; k++)
                {
                    m_Vertices.Add(middle + across * m_Points[k].X + new float3(0f, m_Points[k].Y, 0f));
                    m_Normals.Add(math.normalizesafe(across * m_PointNormals[k].X + new float3(0f, m_PointNormals[k].Y, 0f)));
                }

                if (previous >= 0)
                {
                    for (int k = 0; k < Sides; k++)
                    {
                        int k1 = (k + 1) % Sides;
                        float3 outward = (float3)m_Normals[first + k] + (float3)m_Normals[first + k1];
                        Quad(previous + k, first + k, first + k1, previous + k1, outward);
                    }
                }

                // Which way the switch runs here, for the end plates.
                float3 next = i + 1 < rings.Count ? Of(rings[i + 1].Middle) : Of(ring.Middle);
                float3 last = i > 0 ? Of(rings[i - 1].Middle) : Of(ring.Middle);
                forward = math.normalizesafe(new float3(next.x - last.x, 0f, next.z - last.z), forward);
                if (i == 0 || i == rings.Count - 1) Plate(first, i == 0 ? -forward : forward);
                previous = first;
            }
        }

        /// <summary>A flat plate over a cross-section's outline (convex: a fan from its middle), facing <paramref name="outward"/>.</summary>
        void Plate(int first, float3 outward)
        {
            float3 middle = float3.zero;
            for (int k = 0; k < Sides; k++) middle += (float3)m_Vertices[first + k];
            middle /= Sides;
            int start = m_Vertices.Count;
            for (int k = 0; k < Sides; k++)
            {
                m_Vertices.Add(m_Vertices[first + k]);
                m_Normals.Add(outward);
            }

            int centre = m_Vertices.Count;
            m_Vertices.Add(middle);
            m_Normals.Add(outward);
            for (int k = 0; k < Sides; k++) Triangle(start + k, start + (k + 1) % Sides, centre, outward);
        }

        void Quad(int i0, int i1, int i2, int i3, float3 outward)
        {
            Triangle(i0, i1, i2, outward);
            Triangle(i0, i2, i3, outward);
        }

        void Triangle(int i0, int i1, int i2, float3 outward)
        {
            float3 p0 = m_Vertices[i0], p1 = m_Vertices[i1], p2 = m_Vertices[i2];
            // Unity's front faces wind clockwise, which makes cross(p1-p0, p2-p0) the outward normal.
            if (math.dot(math.cross(p1 - p0, p2 - p0), outward) < 0f) (i1, i2) = (i2, i1);
            m_Triangles.Add(i0);
            m_Triangles.Add(i1);
            m_Triangles.Add(i2);
        }

        public void ToMesh(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = m_Vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(m_Vertices);
            mesh.SetNormals(m_Normals);
            mesh.SetTriangles(m_Triangles, 0, calculateBounds: true);
        }

        static float3 Of(System.Numerics.Vector3 v) => new float3(v.X, v.Y, v.Z);
    }
}
