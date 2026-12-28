using System.Collections.Generic;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the bridges under funiculars and monorails (<see cref="LineBridges"/>, #1765) with the roads' own designs and
    /// materials (<see cref="RoadMeshBuilder.AddLineDeck"/>); the track, the beams and the cars on them are the lines' own
    /// views'. Reads the simulation only.
    /// </summary>
    public sealed class LineBridgeView : MonoBehaviour
    {
        readonly RoadMeshBuilder m_Builder = new RoadMeshBuilder();
        readonly GroundWatch m_Ground = new GroundWatch();
        Mesh m_Mesh;
        World m_World;
        uint m_Version = uint.MaxValue;
        BridgeRules m_Rules;

        void Awake() => m_Mesh = new Mesh { name = "Line bridges" };

        void OnDestroy() => Destroy(m_Mesh);

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            Material[] materials = MovableOpenings.Materials;
            if (world == null || !world.IsCreated || materials == null) return;
            TerrainMap map = MapSession.Current;
            if (LineBridges.Version != m_Version || world != m_World || m_Rules != BridgeRules.Current || m_Ground.Moved(map))
            {
                m_Version = LineBridges.Version;
                m_World = world;
                m_Rules = BridgeRules.Current;
                using (m_Ground.Watching(map)) Rebuild(world.EntityManager);
            }

            for (int i = 0; i < m_Mesh.subMeshCount && i < materials.Length; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount == 0) continue;
                Graphics.RenderMesh(new RenderParams(materials[i]) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true }, m_Mesh, i, Matrix4x4.identity);
            }
        }

        void Rebuild(EntityManager em)
        {
            m_Builder.Clear();
            foreach (Entity e in LineBridges.Lines(em))
            {
                List<(float halfWidth, List<BridgeSpan> spans)> decks = LineBridges.Decks(LineBridges.Of(em, e));
                if (decks.Count == 0) continue;
                BridgePath path = LineBridges.DeckPath(em, e);
                foreach ((float half, List<BridgeSpan> spans) in decks) m_Builder.AddLineDeck(path, spans, half, seats: !em.HasComponent<Funicular>(e));
            }

            m_Builder.ToMesh(m_Mesh);
        }
    }
}
