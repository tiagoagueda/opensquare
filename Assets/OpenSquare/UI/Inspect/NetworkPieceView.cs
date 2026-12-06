using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenSquare.UI
{
    /// <summary>
    /// While the selected card shows a network piece (issues #411, #435),
    /// marks it in the city: both edges of a road or track, a ring round a
    /// junction, a band along a pipe, cable or wire. Rebuilt when the piece
    /// or the network changes. Asks for the piece's network lens meanwhile
    /// (<see cref="LensRules.Selected"/>). Reads the simulation only.
    /// </summary>
    public sealed class NetworkPieceView : MonoBehaviour
    {
        const float EdgeHalfWidth = 0.45f, Lift = 0.6f, StructureGap = 2f;

        static Color Mark => UiColours.Tone(UiTone.Accent);

        InspectPanel m_Panel;
        Mesh m_Mesh;
        Material m_Material;
        IInspector m_ShownInspector;
        InspectTarget m_Shown;
        uint m_ShownRevision = uint.MaxValue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<Presentation.Cameras.RtsCameraController>() == null || FindAnyObjectByType<NetworkPieceView>() != null) return;
            new GameObject("Network piece mark").AddComponent<NetworkPieceView>();
        }

        void Awake() => m_Mesh = new Mesh { name = "Network piece mark" };

        void OnDestroy()
        {
            Destroy(m_Mesh);
            LensRules.Select(null);
        }

        void LateUpdate()
        {
            if (m_Panel == null) m_Panel = FindAnyObjectByType<InspectPanel>();
            World world = World.DefaultGameObjectInjectionWorld;
            IInspector inspector = m_Panel != null && m_Panel.IsOpen ? m_Panel.Inspector : null;
            bool piece = inspector == RoadInspector.Instance || inspector == JunctionInspector.Instance || inspector == UtilityLineInspector.Instance;
            if (!piece || world == null || !world.IsCreated || !MapSession.HasMap)
            {
                m_ShownInspector = null;
                LensRules.Select(null);
                return;
            }

            EntityManager em = world.EntityManager;
            InspectTarget target = m_Panel.Target;
            if (!inspector.Exists(em, target))
            {
                m_ShownInspector = null;
                LensRules.Select(null);
                return;
            }

            uint revision = RevisionOf(em, target.Entity);
            if (inspector != m_ShownInspector || !target.Same(m_Shown) || revision != m_ShownRevision)
            {
                m_ShownInspector = inspector;
                m_Shown = target;
                m_ShownRevision = revision;
                Rebuild(em, inspector, target.Entity);
                // Its network's lens, while it is selected (#435): the HUD's lens follower puts it up and takes it down.
                LensRules.Select(NetworkPieceCard.PieceLens(em, inspector, target.Entity));
            }

            m_Material ??= CityMaterials.Unlit(Mark);
            if (m_Mesh.subMeshCount == 0 || m_Mesh.GetSubMesh(0).indexCount == 0) return;
            var rp = new RenderParams(m_Material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(rp, m_Mesh, 0, Matrix4x4.identity);
        }

        /// <summary>The road network's version (a road or a junction rebuilt moves its mark), or 0 for a line.</summary>
        static uint RevisionOf(EntityManager em, Entity e) =>
            em.HasComponent<RoadSegment>(e) ? em.GetComponentData<RoadSegment>(e).Revision
            : em.HasComponent<RoadNode>(e) ? em.GetComponentData<RoadNode>(e).Revision
            : 0u;

        void Rebuild(EntityManager em, IInspector inspector, Entity e)
        {
            var builder = new UtilityMeshBuilder(1);
            if (inspector == RoadInspector.Instance)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(e);
                CrossSection section = SegmentCrossSection.Read(em, e);
                float half = section != null ? section.HalfWidth : RoadSpec.HalfWidth;
                Bezier3 curve = data.Curve;
                int steps = math.clamp((int)math.ceil(data.Length / 6f), 2, 256);
                for (int i = 0; i < steps; i++)
                {
                    float t0 = i / (float)steps, t1 = (i + 1) / (float)steps;
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float3 a = curve.Position(t0) + curve.Right(t0) * half * side;
                        float3 b = curve.Position(t1) + curve.Right(t1) * half * side;
                        Edge(builder, a, b);
                    }
                }
            }
            else if (inspector == JunctionInspector.Instance)
            {
                float3 at = em.GetComponentData<RoadNode>(e).Position;
                float radius = 6f;
                foreach (NodeSegment arm in em.GetBuffer<NodeSegment>(e, isReadOnly: true))
                {
                    if (!em.HasComponent<RoadSegment>(arm.Segment)) continue;
                    RoadSegment s = em.GetComponentData<RoadSegment>(arm.Segment);
                    radius = math.max(radius, s.Start == e ? s.StartTrim : s.EndTrim);
                }

                builder.AddRing(0, at.xz, radius + 1f, EdgeHalfWidth, Lift);
            }
            else if (UtilityLineInspector.Ends(em, e, out float3 a, out float3 b))
            {
                builder.AddRibbon(0, a, b, 1.2f, Lift);
            }

            builder.ToMesh(m_Mesh);
        }

        /// <summary>One stretch of an edge: on the ground it follows the ground; on a viaduct or in a cutting, the road's own height.</summary>
        static void Edge(UtilityMeshBuilder builder, float3 a, float3 b)
        {
            float ga = MapSession.GroundHeight(a.x, a.z), gb = MapSession.GroundHeight(b.x, b.z);
            if (math.abs(a.y - ga) > StructureGap || math.abs(b.y - gb) > StructureGap)
            {
                builder.AddSpan(0, a + new float3(0f, Lift, 0f), b + new float3(0f, Lift, 0f), EdgeHalfWidth, false);
            }
            else
            {
                builder.AddRibbon(0, a, b, EdgeHalfWidth, Lift);
            }
        }
    }
}
