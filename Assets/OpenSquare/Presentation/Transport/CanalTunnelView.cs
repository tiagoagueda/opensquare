using System.Collections.Generic;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The water and the towpaths of the canal tunnels (#1679), from open water to open water: a level sheet, as the map's
    /// own water does not reach in. The bore round them is the tunnel view's.
    /// </summary>
    public sealed class CanalTunnelView : MonoBehaviour
    {
        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(2);
        Mesh m_Mesh;
        Material[] m_Materials;
        World m_World;
        uint m_Version = uint.MaxValue;
        bool m_Any;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Canal tunnels" };
            m_Materials = new[] { CityMaterials.Lit(new Color(0.10f, 0.20f, 0.22f), 0.9f), CityMaterials.Lit(new Color(0.55f, 0.52f, 0.47f)) };
        }

        void OnDestroy() => Destroy(m_Mesh);

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            if (world != m_World || CanalTunnelLines.Version != m_Version)
            {
                m_World = world;
                m_Version = CanalTunnelLines.Version;
                Rebuild(world.EntityManager);
            }

            if (!m_Any) return;
            for (int i = 0; i < m_Materials.Length; i++)
            {
                if (m_Mesh.subMeshCount > i && m_Mesh.GetSubMesh(i).indexCount > 0) Graphics.RenderMesh(new RenderParams(m_Materials[i]), m_Mesh, i, Matrix4x4.identity);
            }
        }

        void Rebuild(EntityManager em)
        {
            m_Builder.Clear();
            m_Any = false;
            foreach ((Entity e, CanalTunnel t) in CanalTunnelLines.All(em))
            {
                if (LineTunnels.UnderConstruction(em, e) || !CanalTunnels.IsClass(t.Boat)) continue;
                float half = TunnelLineProfiles.CanalWaterWidth(TunnelLineProfiles.CanalBoats[t.Boat], t.TwoWay) * 0.5f;
                List<System.Numerics.Vector3> route = CanalTunnels.Route(CanalTunnelLines.Line(em, e), t.Level, 20f);
                System.Numerics.Vector3[] path = t.Towpath ? LineTunnelBores.Beside(route, half + TunnelLineProfiles.TowpathWidth * 0.5f) : null;
                for (int i = 1; i < route.Count; i++)
                {
                    m_Builder.AddSpan(0, At(route[i - 1], 0.01f), At(route[i], 0.01f), half, false);
                    if (path != null) m_Builder.AddSpan(1, At(path[i - 1], TunnelLineProfiles.TowpathAbove), At(path[i], TunnelLineProfiles.TowpathAbove), TunnelLineProfiles.TowpathWidth * 0.5f, false);
                }

                m_Any = true;
            }

            m_Builder.ToMesh(m_Mesh);
        }

        static float3 At(System.Numerics.Vector3 v, float up) => new float3(v.X, v.Y + up, v.Z);
    }
}
