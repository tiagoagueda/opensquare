using System.Collections.Generic;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Underground
{
    /// <summary>
    /// Shows where something below ground is in the way of a landmark or a building about to be placed (#1688), or of a
    /// tunnel about to be dug (#2006): a red ring on the ground over each place where they meet, seen through the building
    /// that stands on it, and, with the underground view on, the pieces in the way themselves in red. Drawn for a frame at a time by the tool that found them.
    /// </summary>
    public sealed class InTheWayMarks
    {
        /// <summary>The ring's radius against the half width of what runs in under it, and its smallest, metres.</summary>
        const float RingShare = 1.2f, SmallestRing = 6f;

        /// <summary>How much larger than the piece itself a red box is, metres to each side, so that it covers the view's own.</summary>
        const float Proud = 0.15f;

        static readonly int s_BaseColour = Shader.PropertyToID("_BaseColor");

        readonly RoadMeshBuilder m_Builder = new RoadMeshBuilder();
        Mesh m_Rings, m_Cube;
        Material m_Red;

        public void Draw(IReadOnlyList<InTheWay> clashes)
        {
            if (clashes == null || clashes.Count == 0 || !MapSession.HasMap) return;
            if (m_Rings == null) m_Rings = new Mesh { name = "In the way below ground" };
            m_Builder.Clear();
            foreach (InTheWay c in clashes)
            {
                float radius = math.max(SmallestRing, c.HalfWidth * RingShare);
                m_Builder.AddRing(new float3(c.At.X, MapSession.GroundHeight(c.At.X, c.At.Z), c.At.Z), radius, radius * 0.15f, 0.4f);
            }

            m_Builder.ToMesh(m_Rings);
            // A tunnel meets a building under its floor: the walls would hide a ring that is only drawn where nothing is in front.
            if (m_Red == null) m_Red = new Material(Resources.Load<Shader>("Shaders/Underground")) { name = "In the way below ground" };
            m_Red.SetColor(s_BaseColour, ViewColours.Of(ViewTone.Bad));
            var red = new RenderParams(m_Red);
            Graphics.RenderMesh(red, m_Rings, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
            if (UndergroundView.Mode == UndergroundViewMode.Off) return;

            if (m_Cube == null) m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            foreach (InTheWay c in clashes)
            {
                foreach (UndergroundVolume v in c.Volumes)
                {
                    var a = new Vector3(v.A.X, v.A.Y, v.A.Z);
                    var b = new Vector3(v.B.X, v.B.Y, v.B.Z);
                    Vector3 along = b - a;
                    float length = along.magnitude;
                    Quaternion turn = length > 0.01f ? Quaternion.LookRotation(along / length, Vector3.up) : Quaternion.identity;
                    var size = new Vector3(2f * (v.HalfWidth + Proud), 2f * (v.HalfHeight + Proud), length + 2f * Proud);
                    Graphics.RenderMesh(red, m_Cube, 0, Matrix4x4.TRS((a + b) * 0.5f, turn, size));
                }
            }
        }

        public void Destroy()
        {
            if (m_Rings != null) Object.Destroy(m_Rings);
            if (m_Red != null) Object.Destroy(m_Red);
            m_Rings = null;
            m_Red = null;
        }
    }
}
