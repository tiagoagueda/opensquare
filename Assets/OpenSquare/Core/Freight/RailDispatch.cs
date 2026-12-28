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
            if (shipment.Terminal != 0 && book.TryRoute(link, shipment.Terminal, out route) && (route.Leg == WagonloadLeg.Direct || good == null || WagonloadChoice.MaySort(good.UnClasses))) return true;
            if (shipment.Stock == StockClass.Parcels && book.TryParcelRoute(link, good, import ? shipment.To : shipment.From, out route)) return true;
            return book.TryRoute(link, good, import ? shipment.To : shipment.From, direction, out route);
        }

        /// <summary>What a rail shipment travels as: parcels at a parcel terminal and nowhere else (#1363); otherwise what it was booked as, else what the terminal would take it as, else its own wagons'.</summary>
        public static StockClass StockOf(in Shipment shipment, GoodDef good, in FreightRoute route)
        {
            if (route.Service == TerminalServiceKind.Parcels) return StockClass.Parcels;
            if (shipment.Stock != StockClass.None && shipment.Stock != StockClass.Parcels) return shipment.Stock;
            StockClass there = route.Work?.StockOf(good, DirectionOf(shipment), null, route.TooLong) ?? StockClass.None;
            return there != StockClass.None ? there : StockClasses.Of(good, false);
        }

        /// <summary>
        /// The goods as the freight book takes them: an import gets on at the railway's end and off at the yard, an export the
        /// other way round. At the firm's own siding they need no lorry (<see cref="Consignment.AtSiding"/>).
        /// </summary>
        public static Consignment Goods(in Shipment shipment, GoodDef good, CargoClass cargo, in FreightRoute route, ulong now)
        {
            bool import = DirectionOf(shipment) == FreightDirection.Import, siding = route.IsSiding;
            return new Consignment
            {
                Good = good?.Id ?? string.Empty,
                Stock = StockOf(shipment, good, route),
                Shipment = shipment.Id,
                MassKg = shipment.MassKg > 1 ? shipment.MassKg : 1,
                Cargo = cargo,
                ToFirm = import ? shipment.ToFirm : siding ? Consignment.FromSiding(shipment.FromFirm) : -1,
                LinkId = shipment.LinkId,
                To = import && siding ? route.Yard : shipment.To,
                Yard = route.Yard,
                Line = route.Line,
                BoardKey = import ? route.EdgeKey : route.YardKey,
                AlightKey = import ? route.YardKey : route.EdgeKey,
                ReadyTick = now,
            };
        }

        /// <summary>Whether a shipment goes from one firm in town to another, by no link.</summary>
        public static bool InTown(in Shipment shipment) => shipment.FromFirm >= 0 && shipment.ToFirm >= 0;

        /// <summary>
        /// The goods of a shipment from one firm's own siding to another's (#1364), by the sorting yard both have trains to. False
        /// for any other shipment, and when those trains no longer run.
        /// </summary>
        public static bool TryBetween(RailFreightBook book, in Shipment shipment, GoodDef good, CargoClass cargo, ulong now, out Consignment goods)
        {
            goods = default;
            if (!InTown(shipment) || shipment.Terminal == 0 || !book.TryBetween(shipment.Terminal, shipment.ToTerminal, out FreightRoute first, out FreightRoute second)) return false;
            goods = new Consignment
            {
                Good = good?.Id ?? string.Empty,
                Stock = shipment.Stock,
                Shipment = shipment.Id,
                MassKg = shipment.MassKg > 1 ? shipment.MassKg : 1,
                Cargo = cargo,
                ToFirm = shipment.ToFirm,
                LinkId = -1,
                ReadyTick = now,
            };
            RailFreightBook.PutBetween(ref goods, first, second);
            return true;
        }

        /// <summary>
        /// The two ends of goods whose firm's siding no longer takes them: the firm's premises as they are now, and the
        /// railway's end they leave or come in by. False when either is not known any more.
        /// </summary>
        public static bool TryEnds(EconomyWorld economy, in Consignment goods, out MapPoint firm, out MapPoint link)
        {
            firm = link = default;
            if (economy == null || goods.Firm < 0 || goods.Firm >= economy.Firms.Count) return false;
            firm = economy.Firms[goods.Firm].Position;
            link = goods.To;
            if (!goods.IsImport) return true;
            // An import's shipment is on the economy's list until it is delivered, and says where it came from.
            if (!economy.TryGetShipment(goods.Shipment, out Shipment s)) return false;
            link = s.From;
            return true;
        }

        /// <summary>
        /// Goods released because a firm's siding closed or went, sent on by another terminal at the same railway end: an import
        /// waits there for its train and then goes by lorry to <paramref name="firm"/>; an export must first be brought to
        /// <see cref="Consignment.Yard"/> by lorry. False when no other that takes the good is served there.
        /// </summary>
        public static bool TryOnward(RailFreightBook book, in Consignment released, GoodDef good, MapPoint firm, MapPoint link, ulong now, out Consignment goods)
        {
            goods = released;
            FreightDirection direction = released.IsImport ? FreightDirection.Import : FreightDirection.Export;
            if (!book.TryRoute(link, good, firm, direction, out FreightRoute route)) return false;
            if (route.Work != null)
            {
                StockClass there = route.Work.StockOf(good, direction, null, route.TooLong);
                if (there == StockClass.None) return false;
                goods.Stock = there;
            }

            goods.Line = route.Line;
            goods.Yard = route.Yard;
            goods.BoardKey = released.IsImport ? route.EdgeKey : route.YardKey;
            goods.AlightKey = released.IsImport ? route.YardKey : route.EdgeKey;
            goods.ReadyTick = now;
            if (released.IsImport) goods.To = firm;
            else goods.ToFirm = -1;
            return true;
        }

        /// <summary>
        /// Whether goods off a train at a firm's siding are at the buyer's door: not when it has moved away since and the
        /// siding is another's. <paramref name="site"/>: the premises the buyer is in now (<see cref="Firm.SiteId"/>).
        /// </summary>
        public static bool AtItsDoor(RailFreightBook book, in Consignment goods, long site)
        {
            foreach (FreightRoute r in book.Routes)
            {
                if (r.YardKey == goods.AlightKey) return r.IsSiding && r.Work.IsOwnOf(site);
            }

            return true;
        }
    }
}
