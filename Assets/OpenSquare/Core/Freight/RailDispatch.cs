using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>How a shipment by rail becomes goods for a freight train (#1363): the service it goes by, what it travels as and where it gets on and off.</summary>
    public static class RailDispatch
    {
        public static FreightDirection DirectionOf(in Shipment shipment) => shipment.FromFirm < 0 ? FreightDirection.Import : FreightDirection.Export;

        /// <summary>
        /// The freight service of a rail shipment: at the terminal it is booked at while that still has one, else at one that
        /// takes the good.
        /// </summary>
        public static bool TryRoute(RailFreightBook book, in Shipment shipment, GoodDef good, out FreightRoute route)
        {
            FreightDirection direction = DirectionOf(shipment);
            bool import = direction == FreightDirection.Import;
            MapPoint link = import ? shipment.From : shipment.To;
            if (shipment.Terminal != 0 && book.TryRoute(link, shipment.Terminal, out route)) return true;
            if (shipment.Stock == StockClass.Parcels && book.TryParcelRoute(link, good, import ? shipment.To : shipment.From, out route)) return true;
            return book.TryRoute(link, good, import ? shipment.To : shipment.From, direction, out route);
        }

        /// <summary>What a rail shipment travels as: parcels at a parcel terminal and nowhere else (#1363); otherwise what it was booked as, else what the terminal would take it as, else its own wagons'.</summary>
        public static StockClass StockOf(in Shipment shipment, GoodDef good, in FreightRoute route)
        {
            if (route.Service == TerminalServiceKind.Parcels) return StockClass.Parcels;
            if (shipment.Stock != StockClass.None && shipment.Stock != StockClass.Parcels) return shipment.Stock;
            StockClass there = route.Work?.StockOf(good, DirectionOf(shipment), null) ?? StockClass.None;
            return there != StockClass.None ? there : StockClasses.Of(good, false);
        }

        /// <summary>The goods as the freight book takes them: an import gets on at the railway's end and off at the yard, an export the other way round.</summary>
        public static Consignment Goods(in Shipment shipment, GoodDef good, CargoClass cargo, in FreightRoute route, ulong now)
        {
            bool import = DirectionOf(shipment) == FreightDirection.Import;
            return new Consignment
            {
                Good = good?.Id ?? string.Empty,
                Stock = StockOf(shipment, good, route),
                Shipment = shipment.Id,
                MassKg = shipment.MassKg > 1 ? shipment.MassKg : 1,
                Cargo = cargo,
                ToFirm = import ? shipment.ToFirm : -1,
                LinkId = shipment.LinkId,
                To = shipment.To,
                Yard = route.Yard,
                Line = route.Line,
                BoardKey = import ? route.EdgeKey : route.YardKey,
                AlightKey = import ? route.YardKey : route.EdgeKey,
                ReadyTick = now,
            };
        }
    }
}
