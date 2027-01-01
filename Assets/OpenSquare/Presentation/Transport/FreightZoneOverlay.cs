using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The lines on the ground round dangerous goods (#1363) while a freight tool or a tool that builds is in hand: amber at
    /// the distance to keep, red at the limit (<see cref="HazardRings"/>), round every site of
    /// <see cref="FreightQueries.HazardSites"/> and round the part being drawn. The sites are asked for again only after an
    /// edit and every two seconds, and the lines are made again only when a site, the ground or the sort of part in hand
    /// changed. With neither tool in hand it does nothing.
    /// </summary>
    public sealed class FreightZoneOverlay : MonoBehaviour
    {
        /// <summary>Ports and airports have edits of their own: their sites are looked at again this often, seconds.</summary>
        const float Again = 2f;

        const float HalfWidthM = 0.35f, LiftM = 0.35f;

        Mesh m_There, m_Drawn;
        FreightTool m_Tool;
        readonly List<HazardSite> m_Sites = new List<HazardSite>();
        World m_World;
        int m_Version, m_Look;
        uint m_Transport, m_Ground;
        float m_Asked = float.NegativeInfinity;
        ulong m_Mark, m_DrawnMark;
        bool m_HasThere, m_HasDrawn;

        void OnDestroy()
        {
            if (m_There != null) Destroy(m_There);
            if (m_Drawn != null) Destroy(m_Drawn);
        }

        void LateUpdate()
        {
            if (!MapSession.HasMap || !(FreightTool.InHand || ToolCoordinator.BuildsInHand))
            {
                m_Asked = float.NegativeInfinity;
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            uint transport = TransportEditor.Version(em), ground = MapSession.Current?.DeltaRevision ?? 0;
            bool asked = world != m_World || m_Version != FreightQueries.Version || m_Transport != transport || Time.unscaledTime - m_Asked > Again;
            if (asked)
            {
                m_World = world;
                m_Version = FreightQueries.Version;
                m_Transport = transport;
                m_Asked = Time.unscaledTime;
                m_Sites.Clear();
                FreightQueries.HazardSites(em, m_Sites);
            }

            int look = 0;
            if (FreightTool.InHand)
            {
                if (m_Tool == null) m_Tool = FindAnyObjectByType<FreightTool>();
                if (m_Tool != null) look = m_Tool.Draft.Looks;
            }

            // Nothing moved since the last frame: the same two meshes.
            if (asked || look != m_Look || ground != m_Ground) Renew(look, ground);
            Draw(m_There, m_HasThere);
            Draw(m_Drawn, m_HasDrawn);
        }

        void Renew(int look, uint ground)
        {
            m_Look = look;
            m_Ground = ground;
            HazardSite? drawn = null;
            IReadOnlyList<HazardSite> parts = System.Array.Empty<HazardSite>();
            if (FreightTool.InHand && m_Tool != null)
            {
                parts = m_Tool.Draft.Zones;
                if (parts.Count > 0) drawn = Sort(parts[0]);
            }

            // The ground is in the marks, for the lines lie on it.
            Build(ref m_There, ref m_Mark, ref m_HasThere, m_Sites, drawn, ground);
            Build(ref m_Drawn, ref m_DrawnMark, ref m_HasDrawn, parts, null, ground);
        }

        // What decides the distances to the part in hand; where it is does not.
        static HazardSite Sort(HazardSite part) => new HazardSite { Kind = part.Kind, Id = part.Id, Terminal = part.Terminal, Classes = part.Classes, Food = part.Food, Product = part.Product };

        static void Build(ref Mesh mesh, ref ulong shown, ref bool any, IReadOnlyList<HazardSite> sites, HazardSite? drawn, uint ground)
        {
            ulong mark = HazardRings.MarkOf(sites, drawn) * 31UL + ground;
            if (mesh != null && mark == shown) return;
            if (mesh == null)
            {
                mesh = new Mesh { name = "Danger zones" };
                mesh.MarkDynamic();
            }

            shown = mark;
            List<HazardRingPiece> pieces = HazardRings.Pieces(sites, drawn);
            any = pieces.Count > 0;
            var builder = new UtilityMeshBuilder(2);
            foreach (HazardRingPiece p in pieces) builder.AddRibbon(p.Limit ? 1 : 0, new float3(p.A.x, 0f, p.A.y), new float3(p.B.x, 0f, p.B.y), HalfWidthM, LiftM);
            builder.ToMesh(mesh);
        }

        static void Draw(Mesh mesh, bool any)
        {
            if (!any || mesh == null) return;
            for (int i = 0; i < 2; i++)
            {
                if (mesh.GetSubMesh(i).indexCount == 0) continue;
                var rp = new RenderParams(ViewColours.Unlit(i == 0 ? ViewTone.Warn : ViewTone.Invalid)) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, mesh, i, Matrix4x4.identity);
            }
        }
    }
}
