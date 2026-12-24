using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// The room at the city's freight terminals (#1363, <see cref="TerminalRooms"/>): over the freight trains' book, the
    /// economy's rail links and the carrier's lorries still loading at a terminal. Nothing of it is saved: the trains, the
    /// lorries and the book are, and it is counted from them each time the economy turns.
    /// </summary>
    public sealed class FreightTerminalRooms : TerminalRooms
    {
        readonly TrafficFreightCarrier m_Carrier;
        readonly Dictionary<long, long> m_Buildings = new Dictionary<long, long>();
        bool m_BuildingsKnown;

        /// <summary>Fills in the building of every site that has a siding of its own (<see cref="FirmSidingCosts"/>). Null: a site is its building.</summary>
        public Action<Dictionary<long, long>> Sites { get; set; }

        internal FreightTerminalRooms(TrafficFreightCarrier carrier)
            : base(carrier.Rail, LinkOf, () => EconomySession.Current?.Tuning.HandlingCentsPerTonne ?? 0) => m_Carrier = carrier;

        static bool LinkOf(int linkId, out MapPoint at)
        {
            at = default;
            EconomyWorld economy = EconomySession.Current;
            if (economy == null) return false;
            foreach (ExternalLink l in economy.Links)
            {
                if (l.Id != linkId) continue;
                at = l.View.Position;
                return l.View.Mode == TransportMode.Rail;
            }

            return false;
        }

        public override void Refresh(ulong now)
        {
            m_BuildingsKnown = false;
            base.Refresh(now);
        }

        public override long BuildingOf(long site)
        {
            if (Sites == null) return site;
            if (!m_BuildingsKnown)
            {
                m_Buildings.Clear();
                Sites(m_Buildings);
                m_BuildingsKnown = true;
            }

            return m_Buildings.TryGetValue(site, out long building) ? building : 0;
        }

        protected override void Count(TerminalStock into, ulong now)
        {
            base.Count(into, now);
            m_Carrier.AddToFetch(into, now);
        }
    }
}
