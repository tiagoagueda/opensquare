using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>Movable spans that stick (#1765): one that does stands as it is, with the road and the boats waiting, until its machinery is mended.</summary>
    public partial class MovableBridgeSystem
    {
        /// <summary>The road each movable span is on, by the bridge's number; placed assets are not in it: they never stick.</summary>
        readonly Dictionary<int, Entity> m_Roads = new Dictionary<int, Entity>();
        readonly Dictionary<int, int> m_Openings = new Dictionary<int, int>();
        uint m_RoadsRevision = uint.MaxValue;

        void FindRoads(MovableBridges bridges)
        {
            if (bridges.Revision == m_RoadsRevision && !m_SitesMoved) return;
            m_RoadsRevision = bridges.Revision;
            m_Roads.Clear();
            var byKey = new Dictionary<string, Entity>();
            using (EntityQuery query = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadBridgeSpan>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities) byKey[LaneNetworkSystem.SegmentKey(EntityManager, e).ToString()] = e;
            }

            foreach (MovableBridge b in bridges.All)
            {
                string[] parts = (b.Site.Key ?? string.Empty).Split(':');
                if (parts.Length == 3 && parts[0] == "road" && byKey.TryGetValue(parts[1], out Entity road)) m_Roads[b.Id] = road;
            }
        }

        bool Stuck(MovableBridge b) => m_Roads.TryGetValue(b.Id, out Entity road) && BridgeOperations.IsStuck(road);

        /// <summary>Notes the openings before a second's step, so that nothing hangs on when the game was loaded.</summary>
        void CountOpenings(MovableBridges bridges)
        {
            foreach (MovableBridge b in bridges.All) m_Openings[b.Id] = b.Openings;
        }

        /// <summary>Rolls for every span that began to open this second.</summary>
        void RollFailures(MovableBridges bridges, uint seed, long nowMs)
        {
            foreach (MovableBridge b in bridges.All)
            {
                if (m_Openings.TryGetValue(b.Id, out int before) && b.Openings > before && m_Roads.TryGetValue(b.Id, out Entity road) && EntityManager.Exists(road))
                    BridgeOperations.Sticks(EntityManager, road, b.Openings, seed, nowMs, BridgeUpkeep.Current);
            }
        }
    }
}
