using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Utilities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Draws the aircraft noise rings on the ground (issue #1435) while the map mode is shown (<see cref="AirportNoiseOverlay"/>)
    /// or a zone with homes is in hand (<see cref="ZoningTool.ZonesHomes"/>). The rings are cut again only when the layer or the rules change.
    /// </summary>
    public sealed class AirportNoiseRingsView : MonoBehaviour
    {
        const float HalfWidthM = 6f, LiftM = 2.5f;

        Mesh m_Mesh;
        Material[] m_Materials;
        ColourPalette m_Palette;
        NumberLayer m_Layer;
        uint m_Revision;
        NoiseRules m_Rules;
        ZoningTool m_Zoning;
        float m_LookAgain;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Aircraft noise rings" };
            m_Mesh.MarkDynamic();
        }

        void OnDestroy() => Destroy(m_Mesh);

        bool ZonesHomes()
        {
            if (m_Zoning == null && Time.unscaledTime >= m_LookAgain)
            {
                m_LookAgain = Time.unscaledTime + 1f;
                m_Zoning = FindAnyObjectByType<ZoningTool>();
            }

            return m_Zoning != null && m_Zoning.ZonesHomes;
        }

        void LateUpdate()
        {
            if (!MapSession.HasMap || (!AirportNoiseOverlay.Shown && !ZonesHomes())) return;
            NumberLayer layer = AirportNoiseOverlay.Layer;
            if (layer == null || layer.IsEmpty) return;

            NoiseRules rules = AerodromeRules.NoiseNow;
            if (layer != m_Layer || layer.Revision != m_Revision || !ReferenceEquals(rules, m_Rules))
            {
                m_Layer = layer;
                m_Revision = layer.Revision;
                m_Rules = rules;
                m_Materials = null;
                Build(layer, rules);
            }

            if (m_Materials == null || m_Palette != ColourPalettes.Current)
            {
                m_Palette = ColourPalettes.Current;
                m_Materials = new Material[m_Mesh.subMeshCount];
                for (int i = 0; i < m_Materials.Length; i++) m_Materials[i] = CityMaterials.Unlit(AirportNoiseOverlay.ColourOf(i, m_Materials.Length));
            }

            for (int i = 0; i < m_Materials.Length; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount == 0) continue;
                var rp = new RenderParams(m_Materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
            }
        }

        void Build(NumberLayer layer, NoiseRules rules)
        {
            List<double> levels = AirportNoiseRings.Levels(rules);
            var builder = new UtilityMeshBuilder(levels.Count);
            foreach (NoiseRingPiece p in AirportNoiseRings.Pieces(layer, levels))
            {
                builder.AddRibbon(p.Level, new float3(p.X0, 0f, p.Z0), new float3(p.X1, 0f, p.Z1), HalfWidthM, LiftM);
            }

            builder.ToMesh(m_Mesh);
        }
    }
}
