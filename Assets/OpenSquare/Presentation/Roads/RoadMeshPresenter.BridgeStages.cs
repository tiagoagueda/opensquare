using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>Bridges that are not whole (#1765): drawn as far as they are built, or with the span that fell (<see cref="BridgeStages"/>).</summary>
    public sealed partial class RoadMeshPresenter
    {
        readonly Dictionary<Entity, BridgeStages> m_Stages = new Dictionary<Entity, BridgeStages>();
        int m_StagesStamp;

        /// <summary>Bridges whose piers are guarded against ships (<see cref="BridgeGuards"/>), and what they were read at.</summary>
        readonly HashSet<Entity> m_Guarded = new HashSet<Entity>();
        (uint session, uint roads, long day) m_GuardedAt;

        /// <summary>Reads again whose guards stand when something of the bridges, the roads or the day changed.</summary>
        void ReadGuards(EntityManager em, long nowMs)
        {
            long day = nowMs / GameCalendar.MsPerDay;
            var now = (BridgeUpkeepSession.Version, RoadNetworkEditor.GetVersion(em), day);
            if (now == m_GuardedAt) return;
            m_GuardedAt = now;
            m_Guarded.Clear();
            foreach (KeyValuePair<Entity, BridgeCell> kv in BridgeUpkeepSession.Cells)
            {
                if (kv.Value.Guarded(day)) m_Guarded.Add(kv.Key);
            }
        }

        /// <summary>What stands of a segment's bridge now; false for one that is whole, a second deck or a road on none.</summary>
        internal static bool StagesOf(EntityManager em, Entity segment, long nowMs, out BridgeStages stages)
        {
            stages = default;
            if (!em.HasBuffer<RoadBridgeSpan>(segment) || RoadNetworkEditor.IsCarriedDeck(em, segment, out _)) return false;
            DynamicBuffer<RoadBridgeSpan> spans = em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true);
            if (spans.Length == 0) return false;
            // A movable span is drawn by its own view, which knows no stages.
            foreach (RoadBridgeSpan s in spans)
            {
                if (s.Type.IsMovable()) return false;
            }

            if (em.HasComponent<DamageMark>(segment) && em.GetComponentData<DamageMark>(segment) is { State: DamageState.Destroyed } mark && mark.RepairedPercent < 50)
            {
                float length = em.GetComponentData<RoadSegment>(segment).Length;
                var lengths = new List<float>(spans.Length);
                foreach (RoadBridgeSpan s in spans) lengths.Add((s.T1 - s.T0) * length);
                stages = BridgeStages.FallenOf(lengths);
                return true;
            }

            if (!em.HasComponent<RoadWorks>(segment)) return false;
            RoadWorks works = em.GetComponentData<RoadWorks>(segment);
            if (works.Kind != RoadWorksKind.Construction && works.Kind != RoadWorksKind.BridgeReplacement) return false;
            stages = BridgeStages.Building(spans.Length, (nowMs - works.StartMs) / math.max(1.0, works.Days * (double)GameCalendar.MsPerDay));
            return !stages.IsWhole;
        }

        /// <summary>Whether a road's deck is missing at <paramref name="t"/>, for what is drawn on it.</summary>
        internal static bool DeckMissing(EntityManager em, Entity segment, in BridgeStages stages, float t)
        {
            DynamicBuffer<RoadBridgeSpan> spans = em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true);
            for (int i = 0; i < spans.Length; i++)
            {
                if (t >= spans[i].T0 && t <= spans[i].T1) return !stages.Stands(i);
            }

            return false;
        }

        /// <summary>Looks at every bridge under works or damaged; true when one looks another way than it was drawn.</summary>
        bool StagesChanged(EntityManager em)
        {
            m_Stages.Clear();
            long now = 0;
            using (EntityQuery clock = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                if (clock.TryGetSingleton(out SimClock c)) now = c.CalendarMs;
            }

            ReadGuards(em, now);
            int stamp = 17;
            foreach (Entity e in m_Guarded) stamp = unchecked(stamp + e.Index * 486187739); // in any order
            using (EntityQuery query = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadBridgeSpan>() },
                Any = new[] { ComponentType.ReadOnly<RoadWorks>(), ComponentType.ReadOnly<DamageMark>() },
            }))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    if (!StagesOf(em, e, now, out BridgeStages stages)) continue;
                    m_Stages[e] = stages;
                    stamp = unchecked((stamp * 31 + e.Index) * 31 + stages.Stamp);
                }
            }

            bool changed = stamp != m_StagesStamp;
            m_StagesStamp = stamp;
            return changed;
        }

        /// <summary>Adds the spans that do not stand to the deck's gaps (<see cref="m_Gaps"/>), and gives a stamp of them and of the guards at its piers, 0 for none.</summary>
        int StageGaps(EntityManager em, Entity segment, in RoadSegment s)
        {
            int guards = m_Guarded.Contains(segment) ? 1_000_003 : 0;
            if (!m_Stages.TryGetValue(segment, out BridgeStages stages)) return guards;
            float t0 = s.StartT, range = math.max(1e-4f, s.EndT - t0);
            DynamicBuffer<RoadBridgeSpan> spans = em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true);
            for (int i = 0; i < spans.Length; i++)
            {
                if (!stages.Stands(i)) m_Gaps.Add(new float2(math.saturate((spans[i].T0 - t0) / range), math.saturate((spans[i].T1 - t0) / range)));
            }

            return stages.Stamp + guards;
        }
    }
}
