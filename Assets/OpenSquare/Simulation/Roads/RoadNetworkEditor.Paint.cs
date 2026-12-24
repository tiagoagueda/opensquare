using OpenSquare.Core.Roads;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// Revisions given for paint have this bit, so they never equal one <see cref="Commit"/> gives (the network's
        /// version), and a road is drawn again after either.
        /// </summary>
        const uint PaintRevision = 0x8000_0000;

        /// <summary>A number that changes with every road edit, paint alone included (<see cref="GetVersion"/> does not count that).</summary>
        public static uint GetDrawnVersion(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(RoadNetwork));
            return query.TryGetSingleton(out RoadNetwork network) ? unchecked(network.Version + network.PaintVersion * 65_599u) : 0u;
        }

        /// <summary>
        /// Has a road and the junctions at its ends drawn again after a change of paint alone (#1406). The network's version
        /// stays, so the lanes, routes and traffic are not worked out again.
        /// </summary>
        internal static void Repaint(EntityManager em, Entity segment)
        {
            Entity holder = GetOrCreateNetwork(em);
            RoadNetwork network = em.GetComponentData<RoadNetwork>(holder);
            network.PaintVersion++;
            em.SetComponentData(holder, network);
            uint revision = PaintRevision | network.PaintVersion;

            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            road.Revision = revision;
            em.SetComponentData(segment, road);
            foreach (Entity end in new[] { road.Start, road.End })
            {
                if (!em.Exists(end) || !em.HasComponent<RoadNode>(end)) continue;
                RoadNode node = em.GetComponentData<RoadNode>(end);
                node.Revision = revision;
                em.SetComponentData(end, node);
            }
        }
    }
}
