using OpenSquare.Core.Economy;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class CarShuttleJourneys
    {
        /// <summary>Says what the lorry that has just started carries (#1363): one of several that a shipment may need. Only its card asks.</summary>
        public void Carries(long shipment, GoodDef good, long kg)
        {
            if (!m_Journeys.TryGetValue(m_NextTicket - 1, out ShuttleJourney j) || j.Rider != ShuttleRider.Lorry || j.Shipment != shipment) return;
            j.Good = good;
            j.LoadKg = kg;
        }
    }
}
