using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Follows the tracks of freight terminals (#1363): after an edit of the network, whoever keeps something worked out from
    /// the terminals works it out again (<see cref="FreightQueries.Version"/>), for a yard may have gained or lost its way
    /// to the line; a converted yard whose own tracks reach the line now gives up the old yard's stopping place; and one whose
    /// facility was taken away goes with it (<see cref="FreightEditor.FollowFacilities"/>).
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    public sealed partial class FreightTerminalSystem : SystemBase
    {
        uint m_Roads = uint.MaxValue, m_Transport = uint.MaxValue;
        int m_Terminals = -1;

        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate() => Follow(EntityManager, ref m_Roads, ref m_Transport, ref m_Terminals);

        /// <summary>One look at the city; <paramref name="roads"/>, <paramref name="transport"/> and <paramref name="terminals"/> are the versions seen last.</summary>
        internal static void Follow(EntityManager em, ref uint roads, ref uint transport, ref int terminals)
        {
            uint now = RoadNetworkEditor.GetVersion(em), facilities = TransportEditor.Version(em);
            if (now == roads && facilities == transport && FreightQueries.Version == terminals) return;
            if (facilities != transport) FreightEditor.FollowFacilities(em);
            transport = TransportEditor.Version(em);
            if (now != roads && FreightQueries.Any(em)) FreightQueries.Changed();
            roads = now;
            GiveUpOldAccess(em);
            terminals = FreightQueries.Version;
        }

        static void GiveUpOldAccess(EntityManager em)
        {
            bool any = false;
            foreach (Entity e in FreightQueries.All<FreightTerminal>(em)) any |= em.GetComponentData<FreightTerminal>(e).LegacyAccess != 0;
            if (!any) return;
            foreach ((Entity e, TerminalModel model) in FreightQueries.ModelsOf(em))
            {
                if (!model.LegacyAccess || !model.Connected) continue;
                FreightTerminal t = em.GetComponentData<FreightTerminal>(e);
                t.LegacyAccess = 0;
                em.SetComponentData(e, t);
                FreightQueries.Changed();
            }
        }
    }
}
