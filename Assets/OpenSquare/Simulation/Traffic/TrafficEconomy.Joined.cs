using System;
using System.Collections.Generic;

namespace OpenSquare.Simulation.Traffic
{
    // Goods terminals that become one, and come apart again (#2123).
    public sealed partial class TrafficFreightCarrier
    {
        /// <summary>Adds the shipments the terminal with this key has in hand: in the trains' book, and on lorries that fetch them there.</summary>
        internal void ShipmentsAt(long terminal, ICollection<long> into)
        {
            Rail.ShipmentsAt(terminal, into);
            foreach (Vehicle v in m_InTransit.Values)
            {
                if (v.Terminal == terminal && v.Shipment != 0) into.Add(v.Shipment);
            }
        }

        /// <summary>Hands a terminal's goods to another, those the trains have (<see cref="Core.Transit.RailFreightBook.Hand"/>) and those on lorries. A lorry on its way drives on to the gate it set out for.</summary>
        internal void Hand(long from, long to, Predicate<long> which, bool yard)
        {
            Rail.Hand(from, to, which, yard);
            foreach (Vehicle v in m_InTransit.Values)
            {
                if (v.Terminal == from && (which == null || which(v.Shipment))) v.Terminal = to;
            }
        }
    }
}
