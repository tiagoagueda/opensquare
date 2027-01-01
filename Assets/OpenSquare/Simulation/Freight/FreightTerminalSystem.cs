using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Follows the tracks of freight terminals (#1363): when an edit of the network changes a terminal's tracks or its way to
    /// the line (<see cref="TerminalModel.TracksMark"/>), whoever keeps something worked out from the terminals works it out
    /// again (<see cref="FreightQueries.Version"/>), its trains in the same tick; an edit elsewhere changes nothing. A converted yard whose own tracks reach the line now gives up the old yard's stopping place; and one whose
    /// facility was taken away goes with it (<see cref="FreightEditor.FollowFacilities"/>). Tracks that make a sorting yard get a terminal of their own (<see cref="FreightEditor.FollowYards"/>).
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    [UpdateBefore(typeof(TransportSystem))]
    public sealed partial class FreightTerminalSystem : SystemBase
    {
        uint m_Roads = uint.MaxValue, m_Transport = uint.MaxValue;
        int m_Terminals = -1;
        ulong m_Tracks;
        readonly FirmSidingWatch m_Sidings = new FirmSidingWatch();

        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate()
        {
            m_Sidings.Follow(EntityManager);
            KeepUp();
        }

        /// <summary>Follows the tracks now: each tick, and for a command that needs it in a pause (#2123).</summary>
        internal void KeepUp() => Follow(EntityManager, ref m_Roads, ref m_Transport, ref m_Terminals, ref m_Tracks);

        /// <summary>One look at the city; <paramref name="roads"/>, <paramref name="transport"/>, <paramref name="terminals"/> and <paramref name="tracks"/> are the versions and the mark seen last.</summary>
        internal static void Follow(EntityManager em, ref uint roads, ref uint transport, ref int terminals, ref ulong tracks)
        {
            uint now = RoadNetworkEditor.GetVersion(em), facilities = TransportEditor.Version(em);
            if (now == roads && facilities == transport && FreightQueries.Version == terminals) return;
            if (facilities != transport) FreightEditor.FollowFacilities(em);
            if (FreightQueries.Any(em)) FreightEditor.FollowPlatforms(em);
            FreightEditor.FollowYards(em);
            transport = TransportEditor.Version(em);
            roads = now;
            ulong mark = 0;
            if (FreightQueries.Any(em))
            {
                List<(Entity terminal, TerminalModel model)> models = FreightQueries.ModelsOf(em);
                // One that gives up the old way in stops at its own tracks now.
                if (GiveUpOldAccess(em, models)) models = FreightQueries.ModelsOf(em);
                mark = TerminalModel.TracksMark(models.ConvertAll(m => m.model));
            }

            if (mark != tracks) FreightQueries.Changed();
            tracks = mark;
            terminals = FreightQueries.Version;
        }

        static bool GiveUpOldAccess(EntityManager em, List<(Entity terminal, TerminalModel model)> models)
        {
            bool any = false;
            foreach ((Entity e, TerminalModel model) in models)
            {
                if (!model.LegacyAccess || !model.Connected) continue;
                FreightTerminal t = em.GetComponentData<FreightTerminal>(e);
                t.LegacyAccess = 0;
                em.SetComponentData(e, t);
                FreightQueries.Changed();
                any = true;
            }

            return any;
        }
    }
}
