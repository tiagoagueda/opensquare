using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Colours the tracks by their freight role while a freight tool is in hand (#1363): a strip between the rails, each role
    /// in its colour of the palette in use. Without one in hand it does nothing.
    /// </summary>
    public sealed class FreightRoleOverlay : MonoBehaviour
    {
        const int Buckets = (int)FreightTrackRole.Depot + 1;

        /// <summary>Tools that do not know of roles split and move tracks: looked at again this often, seconds.</summary>
        const float Again = 1f;

        static readonly int s_BaseColour = Shader.PropertyToID("_BaseColor");
        static readonly Material[] s_Materials = new Material[Buckets];
        static bool s_Listening;

        Mesh m_Mesh;
        readonly PlatformSweep m_Sweep = new PlatformSweep(Buckets);
        readonly List<Vector3> m_Vertices = new List<Vector3>(), m_Normals = new List<Vector3>();
        readonly List<float3> m_Left = new List<float3>(), m_Right = new List<float3>();
        int m_Version;
        float m_Built = float.NegativeInfinity;

        /// <summary>The unlit material of a role; it follows the palette.</summary>
        public static Material MaterialOf(FreightTrackRole role)
        {
            if (!s_Listening)
            {
                s_Listening = true;
                ColourPalettes.Changed += Recolour;
            }

            int i = (int)role;
            if (s_Materials[i] == null)
            {
                s_Materials[i] = new Material(ViewColours.Unlit(ViewTone.Neutral)) { name = "Freight role " + role };
                Colour(i);
            }

            return s_Materials[i];
        }

        static void Colour(int role) => s_Materials[role].SetColor(s_BaseColour, ViewColours.Of(FreightDrawing.ColourOf(ColourPalettes.Current, (FreightTrackRole)role)));

        static void Recolour()
        {
            for (int i = 0; i < Buckets; i++)
            {
                if (s_Materials[i] != null) Colour(i);
            }
        }

        void OnDestroy()
        {
            if (m_Mesh != null) Destroy(m_Mesh);
        }

        void LateUpdate()
        {
            if (!FreightTool.InHand)
            {
                m_Built = float.NegativeInfinity;
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            if (m_Version != FreightQueries.Version || Time.unscaledTime - m_Built > Again) Rebuild(world.EntityManager);
            for (int i = 0; i < Buckets; i++)
            {
                if (m_Sweep.Triangles[i].Count > 0) Graphics.RenderMesh(new RenderParams(MaterialOf((FreightTrackRole)i)), m_Mesh, i, Matrix4x4.identity);
            }
        }

        void Rebuild(EntityManager em)
        {
            m_Version = FreightQueries.Version;
            m_Built = Time.unscaledTime;
            m_Sweep.Clear();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTrack>(), ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<FreightTrack> tracks = query.ToComponentDataArray<FreightTrack>(Allocator.Temp))
            using (NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp))
            {
                for (int i = 0; i < tracks.Length; i++) Add(segments[i].Curve, (int)tracks[i].Role);
            }

            if (m_Mesh == null)
            {
                m_Mesh = new Mesh { name = "Freight roles", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m_Mesh.MarkDynamic();
            }

            FreightTool.Fill(m_Mesh, m_Sweep, m_Vertices, m_Normals);
        }

        void Add(in Bezier3 curve, int role)
        {
            m_Left.Clear();
            m_Right.Clear();
            int pieces = math.clamp((int)math.ceil(curve.Length() / 10f), 1, 200);
            for (int i = 0; i <= pieces; i++)
            {
                float t = i / (float)pieces;
                float3 p = curve.Position(t) + new float3(0f, 0.25f, 0f), right = curve.Right(t) * 0.6f;
                m_Left.Add(p - right);
                m_Right.Add(p + right);
            }

            m_Sweep.Add(m_Left, m_Right, 0.05f, _ => role);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            ColourPalettes.Changed -= Recolour;
            s_Listening = false;
            System.Array.Clear(s_Materials, 0, s_Materials.Length);
        }
    }
}
