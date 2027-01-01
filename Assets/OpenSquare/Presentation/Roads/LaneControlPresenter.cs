using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Reversible lanes and roads taken in turns (issue #926), as <see cref="LaneControlSystem"/>
    /// runs them: a lane signal on a gantry over each end of a reversible lane (green going in,
    /// red against the oncoming, amber flashing while it clears), the moveable barrier between the
    /// two directions where a road's reversible lanes have one (it stands where the lanes run now,
    /// so it moves across when one changes its way), and a signal post at each end of a road taken
    /// in turns, green for the way let through. Boxes, in the palette's tones
    /// (<see cref="ViewColours"/>), so the colour-blind palettes reach them. Reads the simulation only.
    /// </summary>
    public sealed class LaneControlPresenter : MonoBehaviour
    {
        const float GantryHeight = 6f, PostHeight = 3.2f, BlockLength = 1.2f, BlockGap = 0.15f;

        Mesh m_Cube;
        uint m_BarrierRevision = uint.MaxValue;
        readonly List<Matrix4x4> m_Blocks = new List<Matrix4x4>();
        readonly List<Matrix4x4> m_Frames = new List<Matrix4x4>();
        readonly List<Matrix4x4> m_Go = new List<Matrix4x4>(), m_Stop = new List<Matrix4x4>(), m_Clearing = new List<Matrix4x4>();
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[1023];

        void Awake() => m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            LaneControlSystem system = world.GetExistingSystemManaged<LaneControlSystem>();
            if (system == null) return;

            if (system.BarrierRevision != m_BarrierRevision)
            {
                m_BarrierRevision = system.BarrierRevision;
                BuildBarriers(system.Barriers);
            }

            m_Frames.Clear();
            m_Go.Clear();
            m_Stop.Clear();
            m_Clearing.Clear();
            bool flash = (Time.time % 1f) < 0.5f;
            foreach (LaneSignal s in system.Signals)
            {
                AddSignal(s, flash);
            }

            Render(m_Blocks, ViewColours.Lit(ViewTone.Neutral), true);
            Render(m_Frames, ViewColours.Lit(ViewTone.Guide), true);
            Render(m_Go, ViewColours.UnlitInFog(ViewTone.Good), false);
            Render(m_Stop, ViewColours.UnlitInFog(ViewTone.Bad), false);
            Render(m_Clearing, ViewColours.UnlitInFog(ViewTone.Warn), false);
        }

        /// <summary>Low concrete blocks end to end along each barrier line.</summary>
        void BuildBarriers(List<Bezier3> lines)
        {
            m_Blocks.Clear();
            foreach (Bezier3 line in lines)
            {
                float length = line.Length();
                int count = math.max(1, (int)math.floor(length / (BlockLength + BlockGap)));
                for (int i = 0; i < count; i++)
                {
                    float t = (i + 0.5f) / count;
                    float3 p = line.Position(t);
                    float3 d = line.Direction(t);
                    d.y = 0f;
                    if (math.lengthsq(d) < 1e-6f) continue;
                    Quaternion turn = Quaternion.LookRotation((Vector3)math.normalize(d), Vector3.up);
                    m_Blocks.Add(Matrix4x4.TRS(p + new float3(0f, 0.4f, 0f), turn, new Vector3(0.45f, 0.8f, BlockLength)));
                }
            }
        }

        /// <summary>A signal: on a gantry over its lane, or on a post beside it; its lamp faces the traffic coming up to it.</summary>
        void AddSignal(in LaneSignal s, bool flash)
        {
            if (math.lengthsq(s.Facing) < 1e-6f) return;
            Quaternion facing = Quaternion.LookRotation(-(Vector3)s.Facing, Vector3.up);
            float3 up = new float3(0f, 1f, 0f);
            float height = s.Overhead ? GantryHeight : PostHeight;
            if (s.Overhead)
            {
                // The gantry's beam across the lane, and the signal head under it.
                m_Frames.Add(Matrix4x4.TRS(s.At + up * (height + 0.45f), facing, new Vector3(math.max(1f, s.Width), 0.2f, 0.25f)));
            }
            else
            {
                m_Frames.Add(Matrix4x4.TRS(s.At + up * (height * 0.5f), Quaternion.identity, new Vector3(0.15f, height, 0.15f)));
            }

            m_Frames.Add(Matrix4x4.TRS(s.At + up * height, facing, new Vector3(0.6f, 0.6f, 0.2f)));
            float3 lamp = s.At + up * height - s.Facing * 0.12f;
            var size = new Vector3(0.4f, 0.4f, 0.08f);
            switch (s.Light)
            {
                case LaneSignalLight.Go:
                    m_Go.Add(Matrix4x4.TRS(lamp, facing, size));
                    break;
                case LaneSignalLight.Stop:
                    m_Stop.Add(Matrix4x4.TRS(lamp, facing, size));
                    break;
                default:
                    if (flash) m_Clearing.Add(Matrix4x4.TRS(lamp, facing, size));
                    break;
            }
        }

        void Render(List<Matrix4x4> matrices, Material material, bool lit)
        {
            if (matrices.Count == 0 || m_Cube == null || material == null) return;
            var parameters = new RenderParams(material)
            {
                shadowCastingMode = lit ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = lit,
            };
            for (int start = 0; start < matrices.Count; start += m_Buffer.Length)
            {
                int count = Mathf.Min(m_Buffer.Length, matrices.Count - start);
                matrices.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = InstanceBounds.Of(m_Cube, m_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, m_Cube, 0, m_Buffer, count);
            }
        }
    }
}
