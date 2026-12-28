using System.Collections.Generic;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Shipping;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The canal bridges (#1765): trough, piers and abutments as the road bridges are drawn (<see cref="RoadMeshBuilder"/>),
    /// as far as they are built (<see cref="BridgeStages"/>), with their water in while they are in use, and the water in the cuttings that lead to them.
    /// </summary>
    public sealed class CanalBridgeView : MonoBehaviour
    {
        readonly RoadMeshBuilder m_Builder = new RoadMeshBuilder();
        readonly UtilityMeshBuilder m_Water = new UtilityMeshBuilder(1);
        readonly GroundWatch m_Ground = new GroundWatch();   // their piers stand on the ground, which can be dug or come in later
        Mesh m_Mesh, m_WaterMesh;
        Material[] m_Materials;
        World m_World;
        uint m_Version = uint.MaxValue;
        bool m_Any;
        float m_NextLook;

        // By bridge, in the order of their numbers: how much of it stands, as drawn and as it is now.
        readonly List<BridgeStages> m_Drawn = new List<BridgeStages>(), m_Stages = new List<BridgeStages>();

        void Awake()
        {
            m_Mesh = new Mesh { name = "Canal bridges" };
            m_WaterMesh = new Mesh { name = "Canal bridge cuttings" };
            m_Materials = RoadMeshPresenter.CreateRoadMaterials();
        }

        void OnDestroy()
        {
            Destroy(m_Mesh);
            Destroy(m_WaterMesh);
        }

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            TerrainMap map = MapSession.Current;
            bool changed = world != m_World || CanalBridgeLines.Version != m_Version || m_Ground.Moved(map);
            if (changed || Time.unscaledTime >= m_NextLook)
            {
                // Once a second, how far their works are and whether one fell.
                m_NextLook = Time.unscaledTime + 1f;
                m_World = world;
                m_Version = CanalBridgeLines.Version;
                EntityManager em = world.EntityManager;
                m_Stages.Clear();
                foreach ((Entity e, CanalBridge b) in CanalBridgeLines.All(em)) m_Stages.Add(StageOf(em, e, b));
                bool same = m_Drawn.Count == m_Stages.Count;
                for (int i = 0; same && i < m_Drawn.Count; i++) same = m_Drawn[i].Equals(m_Stages[i]);
                if (changed || !same)
                {
                    m_Drawn.Clear();
                    m_Drawn.AddRange(m_Stages);
                    using (m_Ground.Watching(map)) Rebuild(em);
                }
            }

            if (!m_Any) return;
            for (int i = 0; i < m_Materials.Length && i < m_Mesh.subMeshCount; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount == 0) continue;
                var parameters = new RenderParams(m_Materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true, worldBounds = m_Mesh.bounds };
                Graphics.RenderMesh(parameters, m_Mesh, i, Matrix4x4.identity);
            }

            if (m_WaterMesh.GetSubMesh(0).indexCount > 0) Graphics.RenderMesh(new RenderParams(m_Materials[RoadMeshBuilder.WaterSubMesh]), m_WaterMesh, 0, Matrix4x4.identity);
        }

        /// <summary>As much of it as is built, a span down where it is destroyed.</summary>
        static BridgeStages StageOf(EntityManager em, Entity e, in CanalBridge b)
        {
            DynamicBuffer<CanalBridgeSpan> spans = em.GetBuffer<CanalBridgeSpan>(e, true);
            if (b.UnderConstruction)
            {
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
                double done = q.CalculateEntityCount() == 1 ? (q.GetSingleton<Core.SimClock>().CalendarMs - b.WorksStartMs) / (double)(b.WorksDays * Core.Calendar.GameCalendar.MsPerDay) : 0.0;
                return BridgeStages.Building(spans.Length, done);
            }

            if (DisasterDamage.StateOf(em, e) != Core.Disasters.DamageState.Destroyed) return BridgeStages.Whole(spans.Length);
            var lengths = new List<float>();
            foreach (CanalBridgeSpan s in spans) lengths.Add(s.To - s.From);
            return BridgeStages.FallenOf(lengths);
        }

        void Rebuild(EntityManager em)
        {
            int index = 0;
            m_Builder.Clear();
            m_Builder.DeckEdgeDepth = RoadMeshBuilder.SlabDepth;
            m_Water.Clear();
            m_Any = false;
            foreach ((Entity e, CanalBridge b) in CanalBridgeLines.All(em))
            {
                BridgeStages stages = m_Drawn[index++];
                if (CanalBridgeLines.Shape(em, e) is not CanalBridgeShape s || s.Spans.Count == 0) continue;
                m_Builder.BridgeRulesUsed = s.Rules;
                m_Builder.Trough = s.Section;
                m_Builder.TroughEmpty = !CanalBridgeLines.Holds(em, e, b);
                m_Builder.Stages = stages;
                m_Builder.AddBridges(s.Path, s.Spans, s.HalfWidth);
                m_Any = true;
                if (b.UnderConstruction) continue;

                // Up to the stop gates the canal keeps its water, whatever becomes of the trough.
                float at = s.From - CanalBridges.Step;
                foreach (BridgeSpan span in s.Spans)
                {
                    Strip(s, at, span.From);
                    at = span.To;
                }

                Strip(s, at, s.To + CanalBridges.Step);
            }

            m_Builder.Stages = null;
            m_Builder.BridgeRulesUsed = null;
            m_Builder.Trough = null;
            m_Builder.TroughEmpty = false;
            m_Builder.ToMesh(m_Mesh);
            m_Water.ToMesh(m_WaterMesh);
        }

        void Strip(CanalBridgeShape s, float from, float to)
        {
            if (to - from > 0.05f) m_Water.AddSpan(0, s.Path.PositionAt(from) + new float3(0f, 0.01f, 0f), s.Path.PositionAt(to) + new float3(0f, 0.01f, 0f), s.Section.HalfWater, false);
        }
    }
}
