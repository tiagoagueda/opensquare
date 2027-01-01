using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Transport
{
    /// <summary>Which goods a port's sea lane carries (#1363): the container berths' and the food-grade tanks' rules.</summary>
    public static class SeaCargo
    {
        /// <summary>A port that works containers and neither general nor bulk goods: by its berths only what goes in containers.</summary>
        public static bool ContainersOnly(PortCargo handles) =>
            (handles & PortCargo.Containers) != 0 && (handles & (PortCargo.General | PortCargo.Bulk)) == 0;

        /// <summary>A port of tanker jetties alone: no other cargo ship calls there (#2124).</summary>
        public static bool TankersOnly(PortCargo handles) =>
            (handles & (PortCargo.Liquid | PortCargo.Gas)) != 0 && (handles & (PortCargo.Containers | PortCargo.General | PortCargo.Bulk)) == 0;

        /// <summary>
        /// Whether goods go by sea there. Food liquids only where a tank farm and a tanker are both food-grade
        /// (<paramref name="foodGrade"/>). At a port of container berths alone only containerised goods, and liquids and gas by a
        /// jetty of its own; at a jetty alone only those. Everything else as ever; what a port handles may not be known (none).
        /// </summary>
        public static bool Carries(PortCargo handles, bool foodGrade, GoodDef good)
        {
            if (good.Cargo == CargoClass.None) return false;
            if (good.FoodGrade) return foodGrade;
            if (!TankersOnly(handles) && (!ContainersOnly(handles) || good.Containerised)) return true;
            return good.Cargo == CargoClass.Liquid ? (handles & PortCargo.Liquid) != 0 : good.Cargo == CargoClass.Gas && (handles & PortCargo.Gas) != 0;
        }
    }
}
