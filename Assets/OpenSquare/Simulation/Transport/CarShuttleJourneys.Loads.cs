using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transport;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class CarShuttleJourneys
    {
        /// <summary>Says what the lorry that has just started carries (#1363): one of several that a shipment may need.</summary>
        public void Carries(long shipment, GoodDef good, long kg)
        {
            if (!m_Journeys.TryGetValue(m_NextTicket - 1, out ShuttleJourney j) || j.Rider != ShuttleRider.Lorry) return;
            int at = j.Loads.FindIndex(g => g.Shipment == shipment);
            if (at < 0) return;
            j.Good = good;
            j.Loads[at] = new ShuttleGoods { Shipment = shipment, Kg = Math.Max(0L, kg) };
        }

        // The good of the first shipment aboard that is still known: all are of one good.
        GoodDef GoodUnder(ShuttleJourney j)
        {
            foreach (ShuttleGoods g in j.Loads)
            {
                if (GoodOf?.Invoke(g.Shipment) is GoodDef good) return good;
            }

            return null;
        }

        /// <summary>
        /// The load of a lorry saved before its load was (#1695): one shipment, on one real lorry as full as it may be. The
        /// economy, read before this, has the shipment's good unless it is bound beyond the map.
        /// </summary>
        void LoadOfOld(ShuttleJourney j, long shipment)
        {
            j.Good = GoodOf?.Invoke(shipment);
            long kg = Deliveries.PayloadKg(j.Vehicle);
            if (EconomySession.Current != null && EconomySession.Current.TryGetShipment(shipment, out Shipment s)) kg = Math.Min(kg, Math.Max(0L, s.MassKg));
            j.Loads.Add(new ShuttleGoods { Shipment = shipment, Kg = kg });
        }
    }
}
