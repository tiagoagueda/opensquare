using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;

namespace OpenSquare.Simulation.Traffic
{
    public sealed partial class TrafficFreightCarrier
    {
        /// <summary>
        /// The profile of a lorry with a good to or from a rolling road (#1363): the same as one that drives all the way, so
        /// a tank lorry is one there too and keeps out of the tunnels its load may not use. The plain lorry when it is not known.
        /// </summary>
        public static AgentProfile ProfileOf(GoodDef good, DeliveryVehicle v) => good == null ? ProfileOf(v) : ProfileWith(good, v, good.Adr, good.Cargo);

        /// <summary>The good of a shipment on its way to a firm of the city, or null when there is none of that number.</summary>
        public static GoodDef GoodUnderWay(long shipment) => EconomySession.Current != null && EconomySession.Current.TryGetShipment(shipment, out Shipment s) ? GoodOf(s.Good) : null;
    }
}
