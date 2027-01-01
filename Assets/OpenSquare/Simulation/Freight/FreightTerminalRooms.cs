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

        protected override bool RoadLeavesMap
        {
            get
            {
                EconomyWorld economy = EconomySession.Current;
                if (economy == null) return true;
                foreach (ExternalLink l in economy.Links)
                {
                    if (l.View.Mode == TransportMode.Road) return true;
                }

                return false;
            }
        }

        protected override void Count(TerminalStock into, ulong now)
        {
            base.Count(into, now);
            m_Carrier.AddToFetch(into, now);
        }
    }
}
