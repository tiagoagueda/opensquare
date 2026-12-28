using OpenSquare.Core.Roads;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Flat strips along roads and rings on the ground in a few meanings' colours, for the map modes
    /// that say something of whole streets (issues #735 and #736). One mesh a colour, laid again by
    /// the owner when what it shows changes.
    /// </summary>
    public sealed class StreetStrips
    {
        readonly RoadMeshBuilder[] m_Builders;
        readonly Mesh[] m_Meshes;
        readonly ViewTone[] m_Tones;

        public StreetStrips(string name, params ViewTone[] tones)
        {
            m_Tones = tones;
            m_Builders = new RoadMeshBuilder[tones.Length];
            m_Meshes = new Mesh[tones.Length];
            for (int i = 0; i < tones.Length; i++)
            {
                m_Builders[i] = new RoadMeshBuilder();
                m_Meshes[i] = new Mesh { name = name + " " + tones[i] };
            }
        }

        /// <summary>The meshes, for the owner to destroy with itself.</summary>
        public void Destroy()
        {
            foreach (Mesh mesh in m_Meshes) Object.Destroy(mesh);
        }

        public void Clear()
        {
            foreach (RoadMeshBuilder b in m_Builders) b.Clear();
        }

        /// <summary>A strip the length of a road, <paramref name="lift"/> above the ground, or above its deck where it is on a viaduct.</summary>
        public void Road(int tone, EntityManager em, Entity segment, in RoadSegment road, float halfWidth, float lift) =>
            Lay(m_Builders[tone], em, segment, road, halfWidth, lift);

        /// <summary>As <see cref="Road"/>, on a mesh of the caller's.</summary>
        public static void Lay(RoadMeshBuilder builder, EntityManager em, Entity segment, in RoadSegment road, float halfWidth, float lift)
        {
            if (!road.Vertical.Elevates())
            {
                builder.AddFlatStrip(road.Curve, road.Length, lift, halfWidth);
                return;
            }

            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            int pieces = math.max(1, (int)math.ceil(road.Length / 3f));
            for (int i = 0; i < pieces; i++)
            {
                float a = i / (float)pieces, b = (i + 1) / (float)pieces, mid = (a + b) * 0.5f;
                float3 m = road.Curve.Position(mid), pa = road.Curve.Position(a), pb = road.Curve.Position(b);
                float3 ra = road.Curve.Right(a) * halfWidth, rb = road.Curve.Right(b) * halfWidth;
                builder.AddPatch(RoadMeshBuilder.AsphaltSubMesh, pa - ra, pa + ra, pb + rb, pb - rb, lift,
                    KeptBridges.OnStructure(road, spans, mid, MapSession.GroundHeight(m.x, m.z)));
            }
        }

        public void Disc(int tone, float3 at, float radius, float lift) => m_Builders[tone].AddDisc(at, radius, lift);

        /// <summary>A line from point to point.</summary>
        public void Line(int tone, float3 a, float3 b, float halfWidth, float lift)
        {
            float length = math.distance(a.xz, b.xz);
            if (length > 0.5f) m_Builders[tone].AddFlatStrip(Bezier3.Line(a, b), length, lift, halfWidth);
        }

        /// <summary>Puts what was laid since <see cref="Clear"/> on the meshes.</summary>
        public void Lay()
        {
            for (int i = 0; i < m_Meshes.Length; i++) m_Builders[i].ToMesh(m_Meshes[i]);
        }

        public void Draw()
        {
            for (int i = 0; i < m_Meshes.Length; i++)
            {
                if (m_Meshes[i].vertexCount == 0) continue;
                var parameters = new RenderParams(ViewColours.Unlit(m_Tones[i])) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(parameters, m_Meshes[i], RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
            }
        }
    }
}
