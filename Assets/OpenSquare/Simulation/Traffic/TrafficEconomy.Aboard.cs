using System;
using OpenSquare.Core.Economy;

namespace OpenSquare.Simulation.Traffic
{
    public sealed partial class TrafficFreightCarrier
    {
        /// <summary>
        /// The good a delivery vehicle carries, for its card (#1363): known for what is sold beyond the map too, which the
        /// economy no longer counts as on its way. Null when the agent is no delivery, or its good is not known.
        /// </summary>
        public GoodDef GoodAboard(int agent) => m_InTransit.TryGetValue(agent, out Vehicle v) ? GoodOf(v.Good) : null;

        /// <summary>
        /// Told of each lorry that went by car shuttle or rolling road instead of the road, right after it was taken: its
        /// shipment, the good's id (null when it is not known) and its own kilograms. For its card alone.
        /// </summary>
        public Action<long, string, long> Boards { get; set; }
    }
}
