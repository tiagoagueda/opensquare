using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Follows the firms at their sidings (#1363). A firm moves in or out without any edit of the city, so each tick looks at
    /// the premises of the buildings with a siding, and only at those; whoever keeps something worked out from the terminals
    /// works it out again (<see cref="FreightQueries.Version"/>) when one of them changed. The buildings themselves are looked
    /// up again only after an edit of a terminal or a building. A city without a firm's siding pays for one comparison.
    /// </summary>
    internal sealed class FirmSidingWatch
    {
        readonly List<(long terminal, long building, Entity entity)> m_Sidings = new List<(long, long, Entity)>();
        readonly List<(long terminal, long building, LotFirm firm)> m_Now = new List<(long, long, LotFirm)>();
        int m_Terminals = -1;
        uint m_Buildings = uint.MaxValue;
        ulong m_Mark;

        public void Follow(EntityManager em)
        {
            bool edited = m_Terminals != FreightQueries.Version;
            if (!edited && m_Sidings.Count == 0) return;
            uint buildings = BuildingPlacement.Version(em);
            if (edited || buildings != m_Buildings || Stale(em))
            {
                FreightEditor.FollowLots(em);
                Find(em);
                m_Buildings = buildings;
            }

            m_Now.Clear();
            foreach ((long terminal, long building, Entity entity) in m_Sidings) m_Now.Add((terminal, building, FreightQueries.FirmIn(em, entity)));
            ulong mark = FirmLots.Mark(m_Now);
            if (mark != m_Mark) FreightQueries.Changed();
            m_Mark = mark;
            m_Terminals = FreightQueries.Version;
        }

        // A load puts other entities in the place of those found before.
        bool Stale(EntityManager em)
        {
            foreach ((long terminal, long building, Entity entity) in m_Sidings)
            {
                if (entity != Entity.Null && (long)PersistentIds.Of(em, entity) != building) return true;
            }

            return false;
        }

        void Find(EntityManager em)
        {
            m_Sidings.Clear();
            var ids = new HashSet<long>();
            List<Entity> terminals = FreightQueries.All<FreightTerminal>(em);
            foreach (Entity e in terminals)
            {
                long building = em.GetComponentData<FreightTerminal>(e).FirmBuilding;
                if (building != 0) ids.Add(building);
            }

            if (ids.Count == 0) return;
            Dictionary<long, Entity> standing = FreightQueries.BuildingsById(em, ids);
            foreach (Entity e in terminals)
            {
                long building = em.GetComponentData<FreightTerminal>(e).FirmBuilding;
                if (building != 0) m_Sidings.Add(((long)PersistentIds.Of(em, e), building, standing.TryGetValue(building, out Entity at) ? at : Entity.Null));
            }
        }
    }
}
