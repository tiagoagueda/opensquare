using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// What happens to a drawn street stop after it is drawn (#1401, #1402): its street's cross-section changing under it,
    /// the crossing it leaves behind when it goes, and which lines may call there.
    /// </summary>
    public static partial class TransportEditor
    {
        // ---- the crossing left behind --------------------------------------------------------------------------

        /// <summary>
        /// A stop with a crossing of its own goes, or loses its drawing (#1402): the crossing's node goes back to the game's,
        /// but only while it is still in-line (a road joined there since makes it a junction, whose settings are the
        /// player's), and only when no other island stop is reached by it: that one keeps the crossing as its own, so it goes
        /// with the last of them. <paramref name="leaving"/> is the stop's road when that is being removed (its node has lost
        /// that arm already).
        /// </summary>
        static void ReleaseCrossing(EntityManager em, Entity stop, in StreetStopIsland island, Entity leaving)
        {
            Entity node = island.Node;
            if (!island.NewCrossing || node == Entity.Null || !em.Exists(node) || !em.HasComponent<RoadNode>(node) || !em.HasBuffer<NodeSegment>(node)) return;
            int streets = em.GetBuffer<NodeSegment>(node, true).Length;
            if (streets == 0) return; // it goes with its last street
            if (leaving != Entity.Null && em.Exists(leaving) && em.HasComponent<RoadSegment>(leaving) && !JunctionArmsMeet(em, node, leaving))
            {
                RoadSegment road = em.GetComponentData<RoadSegment>(leaving);
                if (road.Start == node || road.End == node) streets++;
            }

            if (streets > 2) return;
            Entity next = OtherStopAtCrossing(em, stop, node);
            if (next != Entity.Null)
            {
                StreetStopIsland keeps = em.GetComponentData<StreetStopIsland>(next);
                if (keeps.NewCrossing) return;
                keeps.Crossing = island.Crossing;
                keeps.Node = node;
                em.SetComponentData(next, keeps);
                return;
            }

            JunctionEditor.Reset(em, node);
        }

        /// <summary>Another drawn island stop reached by the crossing at <paramref name="node"/>, the first in persistent-id order, or Null.</summary>
        static Entity OtherStopAtCrossing(EntityManager em, Entity stop, Entity node)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<StreetStop>(), ComponentType.ReadOnly<StreetStopIsland>());
            using NativeArray<Entity> stops = query.ToEntityArray(Allocator.Temp);
            Entity first = Entity.Null;
            foreach (Entity e in stops)
            {
                if (e == stop || !IsDrawnStreetStop(em, e)) continue;
                StreetStopIsland island = em.GetComponentData<StreetStopIsland>(e);
                Entity at = island.Node;
                if (island.Crossing == IslandCrossingKind.Junction)
                {
                    RoadSegment road = em.GetComponentData<RoadSegment>(em.GetComponentData<StreetStop>(e).Segment);
                    at = island.End < 0 ? road.Start : road.End;
                }
                else if (!island.NewCrossing)
                {
                    continue;
                }

                if (at == node && (first == Entity.Null || PersistentIds.Of(em, e).CompareTo(PersistentIds.Of(em, first)) < 0)) first = e;
            }

            return first;
        }
    }
}
