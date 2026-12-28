using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transport;

namespace OpenSquare.Simulation.Traffic
{
    public sealed partial class TrafficFreightCarrier
    {
        /// <summary>
        /// The good a delivery vehicle carries, for its card (#1363): known for what is sold beyond the map too, which the
        /// economy no longer counts as on its way. Null when the agent is no delivery, or its good is not known.
        /// </summary>
        public GoodDef GoodAboard(int agent) => m_InTransit.TryGetValue(agent, out Vehicle v) ? GoodOf(v.Good) : null;

        /// <summary>What the load of a delivery vehicle travels as, for the model it is drawn as (<see cref="LorryCargo"/>); null when the agent is no delivery. Known in a loaded game too.</summary>
        public StockClass? StockOf(int agent) => m_InTransit.TryGetValue(agent, out Vehicle v) ? LorryCargo.Of(GoodOf(v.Good), v.Cargo) : (StockClass?)null;

        /// <summary>
        /// Told of each lorry that went by car shuttle or rolling road instead of the road, right after it was taken: its
        /// shipment, its good (null when it is not known) and its own kilograms. For its card alone.
        /// </summary>
        public Action<long, GoodDef, long> Boards { get; set; }
    }
}
