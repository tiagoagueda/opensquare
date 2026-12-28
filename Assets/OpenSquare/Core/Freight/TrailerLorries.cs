using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// Lorries at a yard's gate with goods that ride the train in their trailer (#1363, trailer transfer): the trailer is left or
    /// fetched whole, so the lorry stands <see cref="FreightPlaceRules.TrailerDropSeconds"/>, whatever it carries. Vans have none.
    /// A lorry that stands for several (#1694) takes the time of them all, by the calendar's <c>pace</c>.
    /// </summary>
    public static class TrailerLorries
    {
        public static float HandlingSeconds(DeliveryLoad load, CargoClass cargo, BayKind bay, bool yardGate, StockClass stock, int pace = 1) =>
            yardGate && stock == StockClass.Trailer && load.Vehicle != DeliveryVehicle.Van
                ? FreightPlaceRules.Current.TrailerDropSeconds * (float)load.StandsFor / Math.Max(pace, load.StandsFor)
                : Deliveries.HandlingSeconds(load, cargo, bay, pace);
    }
}
