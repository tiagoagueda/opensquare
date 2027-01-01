using System.Collections.Generic;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation;
using OpenSquare.Presentation.Rendering;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Marks the homes without a building of the service the coverage map mode
    /// shows (<see cref="ServiceCoverageOverlay"/>, #1864): a ring on the
    /// ground round those in reach of a building that is full, a disc under
    /// those out of reach of all, so that the two differ in shape and not by
    /// colour alone. Larger where more people live. Drawn while the map mode is
    /// up; worked out only when it is redrawn.
    /// </summary>
    public sealed class ServiceGapView : MonoBehaviour
    {
        const float SmallestRadius = 11f, LargestRadius = 28f, AboveGround = 0.8f;
        const int Sides = 24, Batch = 500;

        readonly List<Matrix4x4> m_Full = new List<Matrix4x4>(), m_OutOfReach = new List<Matrix4x4>();
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[Batch];
        Mesh m_Ring, m_Disc;

        static ViewTone ToneOf(ServiceGap gap) => gap == ServiceGap.Full ? ViewTone.Warn : ViewTone.Bad;

        /// <summary>A mark's colour, for the legend.</summary>
        public static Color ColourOf(ServiceGap gap) => ViewColours.Of(ToneOf(gap));

        void Awake()
        {
            m_Ring = Flat("Full service mark", 0.72f);
            m_Disc = Flat("Out of reach mark", 0f);
        }

        void OnDestroy()
        {
            Destroy(m_Ring);
            Destroy(m_Disc);
        }

        /// <summary>A flat ring of radius 1 facing up, or a disc when <paramref name="inner"/> is 0.</summary>
        static Mesh Flat(string meshName, float inner)
        {
            var vertices = new Vector3[2 * Sides];
            var normals = new Vector3[2 * Sides];
            var triangles = new int[6 * Sides];
            for (int i = 0; i < Sides; i++)
            {
                float a = i * 2f * Mathf.PI / Sides;
                var way = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                vertices[2 * i] = way * inner;
                vertices[2 * i + 1] = way;
                normals[2 * i] = normals[2 * i + 1] = Vector3.up;
                int next = (i + 1) % Sides, t = 6 * i;
                triangles[t] = 2 * i;
                triangles[t + 1] = 2 * i + 1;
                triangles[t + 2] = 2 * next + 1;
                triangles[t + 3] = 2 * i;
                triangles[t + 4] = 2 * next + 1;
                triangles[t + 5] = 2 * next;
            }

            var mesh = new Mesh { name = meshName, vertices = vertices, normals = normals, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Marks these homes instead of those before.</summary>
        public void Mark(IReadOnlyList<(ServiceSite site, ServiceGap gap)> homes)
        {
            m_Full.Clear();
            m_OutOfReach.Clear();
            foreach ((ServiceSite site, ServiceGap gap) in homes)
            {
                float radius = Mathf.Clamp(SmallestRadius + Mathf.Sqrt(site.Residents), SmallestRadius, LargestRadius);

                // Laid on the slope, so that one side is not under the ground.
                float east = Ground(site.X + radius, site.Z) - Ground(site.X - radius, site.Z);
                float north = Ground(site.X, site.Z + radius) - Ground(site.X, site.Z - radius);
                Vector3 up = new Vector3(-east, 2f * radius, -north).normalized;
                var at = new Vector3(site.X, (site.OnDeck ? site.DeckHeight : Ground(site.X, site.Z)) + AboveGround, site.Z);
                (gap == ServiceGap.Full ? m_Full : m_OutOfReach).Add(Matrix4x4.TRS(at, Quaternion.FromToRotation(Vector3.up, up), new Vector3(radius, 1f, radius)));
            }
        }

        static float Ground(float x, float z) => MapSession.GroundHeight(x, z);

        void LateUpdate()
        {
            if (!ServiceCoverageOverlay.Shown || !MapSession.HasMap) return;
            Draw(m_Full, m_Ring, ServiceGap.Full);
            Draw(m_OutOfReach, m_Disc, ServiceGap.OutOfReach);
        }

        void Draw(List<Matrix4x4> marks, Mesh mesh, ServiceGap gap)
        {
            if (marks.Count == 0) return;
            var parameters = new RenderParams(ViewColours.Unlit(ToneOf(gap)));
            for (int start = 0; start < marks.Count; start += Batch)
            {
                int count = Mathf.Min(Batch, marks.Count - start);
                marks.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = InstanceBounds.Of(mesh, marks, start, count);
                GraphicsGuard.RenderMeshInstanced(parameters, mesh, 0, m_Buffer, count);
            }
        }
    }
}
