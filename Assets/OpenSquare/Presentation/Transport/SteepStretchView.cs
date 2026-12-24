using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Marks on the map, in red, the streets too steep for a line's vehicles (#1339): the one that refused what the player
    /// just asked for, for a while; those of the line open in the lines panel; and every stopped line's while the
    /// lines overlay is on. Reads the simulation only.
    /// </summary>
    public sealed class SteepStretchView : MonoBehaviour
    {
        /// <summary>The number of the line open in the lines panel, 0 for none (set by the panel).</summary>
        public static Func<int> OpenLine;

        /// <summary>How long the street that refused a line stays marked, real seconds.</summary>
        const float RefusalSeconds = 45f;

        const float HalfWidth = 3.4f, Lift = 2.2f;

        SteepStretch m_Refused;
        float m_RefusedUntil;
        readonly List<SteepStretch> m_Drawn = new List<SteepStretch>();
        readonly List<SteepStretch> m_Now = new List<SteepStretch>();
        UtilityMeshBuilder m_Builder;
        Mesh m_Mesh;
        Material m_Material;
        Rgb m_Tone;
        uint m_Terrain;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => OpenLine = null;

        void OnEnable() => SentCommands.RefusalRaised += OnRefused;

        void OnDisable() => SentCommands.RefusalRaised -= OnRefused;

        void OnDestroy()
        {
            if (m_Mesh != null) Destroy(m_Mesh);
        }

        // Any refusal of the player's own commands comes here: a line drawn, its vehicle or its stops changed.
        void OnRefused(string reason)
        {
            SteepStretch steep = TransportEditor.SteepOf(reason);
            if (steep == null) return;
            m_Refused = steep;
            m_RefusedUntil = Time.unscaledTime + RefusalSeconds;
        }

        void LateUpdate()
        {
            Collect();
            if (m_Now.Count == 0)
            {
                m_Drawn.Clear();
                return;
            }

            uint terrain = MapSession.Current?.DeltaRevision ?? 0;
            if (terrain != m_Terrain || !Same(m_Now, m_Drawn))
            {
                m_Terrain = terrain;
                m_Drawn.Clear();
                m_Drawn.AddRange(m_Now);
                Build();
            }

            Rgb tone = ColourPalettes.Tone(UiTone.Bad);
            if (m_Material == null || !tone.Equals(m_Tone))
            {
                m_Tone = tone;
                m_Material = CityMaterials.Unlit(ViewColours.Of(tone));
            }

            if (m_Mesh.GetSubMesh(0).indexCount == 0) return;
            var rp = new RenderParams(m_Material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(rp, m_Mesh, 0, Matrix4x4.identity);
        }

        void Collect()
        {
            m_Now.Clear();
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                m_Refused = null;
                return;
            }

            if (m_Refused != null && Time.unscaledTime < m_RefusedUntil) m_Now.Add(m_Refused);
            else m_Refused = null;

            int open = OpenLine?.Invoke() ?? 0;
            if (open == 0 && !LineMapView.Shown) return;
            BusService service = TransportSystem.Of(world)?.Buses;
            if (service == null) return;
            foreach (BusService.Line line in service.Lines)
            {
                if (line.CutSteep != null && (LineMapView.Shown || line.Number == open)) m_Now.Add(line.CutSteep);
            }
        }

        static bool Same(List<SteepStretch> a, List<SteepStretch> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (!ReferenceEquals(a[i], b[i])) return false;
            }

            return true;
        }

        void Build()
        {
            if (m_Mesh == null)
            {
                m_Mesh = new Mesh { name = "Streets too steep" };
                m_Mesh.MarkDynamic();
                m_Builder = new UtilityMeshBuilder(1);
            }

            m_Builder.Clear();
            foreach (SteepStretch steep in m_Drawn)
            {
                foreach (IReadOnlyList<float3> part in steep.Parts)
                {
                    for (int k = 0; k + 1 < part.Count; k++)
                    {
                        float3 a = part[k], b = part[k + 1];
                        if (a.y > MapSession.GroundHeight(a.x, a.z) + 2f && b.y > MapSession.GroundHeight(b.x, b.z) + 2f)
                        {
                            // On a bridge or viaduct: along the deck, not the ground under it.
                            m_Builder.AddSpan(0, a + new float3(0f, Lift, 0f), b + new float3(0f, Lift, 0f), HalfWidth, false);
                        }
                        else
                        {
                            m_Builder.AddRibbon(0, a, b, HalfWidth, Lift);
                        }
                    }
                }
            }

            m_Builder.ToMesh(m_Mesh);
        }
    }
}
