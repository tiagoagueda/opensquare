using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Colours the tracks by their freight role while a freight tool is in hand (#1363): a strip between the rails, each role
    /// in its colour of the palette in use, with an amber edge where no train waits though the track is for that (#1760).
    /// Without one in hand it does nothing.
    /// </summary>
    public sealed class FreightRoleOverlay : MonoBehaviour
    {
        const int Barred = (int)FreightTrackRole.Depot + 1, Buckets = Barred + 1;

        /// <summary>Half as wide as the strip and the amber under it, and how high they lie, metres.</summary>
        const float Half = 0.6f, BarredHalf = 1.1f, High = 0.25f, BarredHigh = 0.2f;

        /// <summary>Tools that do not know of roles split and move tracks: looked at again this often, seconds.</summary>
        const float Again = 1f;

        static readonly int s_BaseColour = Shader.PropertyToID("_BaseColor");
        static readonly Material[] s_Materials = new Material[Buckets];
        static bool s_Listening;

        Mesh m_Mesh;
        readonly PlatformSweep m_Sweep = new PlatformSweep(Buckets);
        readonly List<Vector3> m_Vertices = new List<Vector3>(), m_Normals = new List<Vector3>();
        readonly List<float3> m_Left = new List<float3>(), m_Right = new List<float3>();
        readonly Dictionary<long, WaitBar> m_Barred = new Dictionary<long, WaitBar>();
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
                if (m_Sweep.Triangles[i].Count > 0) Graphics.RenderMesh(new RenderParams(i == Barred ? ViewColours.Unlit(ViewTone.Warn) : MaterialOf((FreightTrackRole)i)), m_Mesh, i, Matrix4x4.identity);
            }
        }

        void Rebuild(EntityManager em)
        {
            m_Version = FreightQueries.Version;
            m_Built = Time.unscaledTime;
            m_Sweep.Clear();
            m_Barred.Clear();
            TransportSystem.Of(em.World)?.Buses.AddBarred(m_Barred);
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTrack>(), ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            using (NativeArray<FreightTrack> tracks = query.ToComponentDataArray<FreightTrack>(Allocator.Temp))
            using (NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp))
            {
                for (int i = 0; i < tracks.Length; i++)
                {
                    if (m_Barred.ContainsKey((long)PersistentIds.Of(em, entities[i]))) Add(segments[i].Curve, Barred, BarredHalf, BarredHigh);
                    Add(segments[i].Curve, (int)tracks[i].Role, Half, High);
                }
            }

            if (m_Mesh == null)
            {
                m_Mesh = new Mesh { name = "Freight roles", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m_Mesh.MarkDynamic();
            }

            FreightTool.Fill(m_Mesh, m_Sweep, m_Vertices, m_Normals);
        }

        void Add(in Bezier3 curve, int bucket, float half, float high)
        {
            m_Left.Clear();
            m_Right.Clear();
            int pieces = math.clamp((int)math.ceil(curve.Length() / 10f), 1, 200);
            for (int i = 0; i <= pieces; i++)
            {
                float t = i / (float)pieces;
                float3 p = curve.Position(t) + new float3(0f, high, 0f), right = curve.Right(t) * half;
                m_Left.Add(p - right);
                m_Right.Add(p + right);
            }

            m_Sweep.Add(m_Left, m_Right, 0.05f, _ => bucket);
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
