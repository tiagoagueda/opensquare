using OpenSquare.Core.Surfaces;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// What the ground of a goods terminal is laid with, by what stands on it (#2068): concrete under containers, trailers,
    /// lorries and buildings, asphalt under cars and on the lorries' way, gravel under logs and bulk. How it looks only:
    /// nothing is paid for it and no rule asks for it. Keys of <see cref="SurfaceMaterials"/>, so the materials are the roads' own.
    /// </summary>
    public static class TerminalPaving
    {
        /// <summary>The lorries' way, the gate and the ground between a dock and its road.</summary>
        public const string Way = SurfaceMaterials.Asphalt;

        /// <summary>The surface under a loading place; null for one that has ground of its own (a platform's deck, an airport's apron).</summary>
        public static string Under(LoadingPlaceKind kind)
        {
            switch (kind)
            {
                case LoadingPlaceKind.ContainerGantry:
                case LoadingPlaceKind.ContainerPad:
                case LoadingPlaceKind.ContainerPlatform:
                case LoadingPlaceKind.TrailerTransfer:
                case LoadingPlaceKind.RollingRoadRamp:
                case LoadingPlaceKind.GoodsDockRail:
                case LoadingPlaceKind.GoodsDockRoad:
                case LoadingPlaceKind.TankRack:
                case LoadingPlaceKind.GasRack:
                case LoadingPlaceKind.SteelHall:
                case LoadingPlaceKind.LivestockRamp:
                    return SurfaceMaterials.Concrete;
                case LoadingPlaceKind.VehicleRamp:
                    return SurfaceMaterials.Asphalt;
                case LoadingPlaceKind.BulkLoader:
                case LoadingPlaceKind.BulkPit:
                case LoadingPlaceKind.RotaryDumper:
                case LoadingPlaceKind.BulkGrab:
                case LoadingPlaceKind.TimberYard:
                    return SurfaceMaterials.Gravel;
                default:
                    return null;
            }
        }

        /// <summary>The surface under a store; null for none.</summary>
        public static string Under(FreightStorageKind kind)
        {
            switch (kind)
            {
                case FreightStorageKind.ContainerStack:
                case FreightStorageKind.Silo:
                case FreightStorageKind.Tank:
                case FreightStorageKind.GasTank:
                case FreightStorageKind.Shed:
                case FreightStorageKind.Pen:
                case FreightStorageKind.TrailerPark:
                case FreightStorageKind.LorryPark:
                    return SurfaceMaterials.Concrete;
                case FreightStorageKind.CarPark:
                    return SurfaceMaterials.Asphalt;
                case FreightStorageKind.Stockpile:
                case FreightStorageKind.LogDeck:
                    return SurfaceMaterials.Gravel;
                default:
                    return null;
            }
        }

        /// <summary>Whether lorries drive onto it: a way may end on it and go on from it. At the others (buildings, pits, racks) it ends at the edge.</summary>
        public static bool IsOpen(LoadingPlaceKind kind) =>
            kind == LoadingPlaceKind.ContainerGantry || kind == LoadingPlaceKind.ContainerPad || kind == LoadingPlaceKind.TrailerTransfer ||
            kind == LoadingPlaceKind.RollingRoadRamp || kind == LoadingPlaceKind.VehicleRamp || kind == LoadingPlaceKind.BulkGrab || kind == LoadingPlaceKind.TimberYard;

        public static bool IsOpen(FreightStorageKind kind) =>
            kind == FreightStorageKind.ContainerStack || kind == FreightStorageKind.CarPark || kind == FreightStorageKind.TrailerPark || kind == FreightStorageKind.LorryPark;

        /// <summary>The buildings beside a track, whose lorry doors are along the back; racks and pits are come to from their ends too.</summary>
        public static bool HasDoors(LoadingPlaceKind kind) =>
            kind == LoadingPlaceKind.GoodsDockRail || kind == LoadingPlaceKind.ContainerPlatform || kind == LoadingPlaceKind.SteelHall;

        public static bool HasDoors(FreightStorageKind kind) => kind == FreightStorageKind.Shed;

        /// <summary>Whether the lorries' way goes there. The lorry docks have the road in front of them instead.</summary>
        public static bool IsServed(LoadingPlaceKind kind) => Under(kind) != null && kind != LoadingPlaceKind.GoodsDockRoad;

        /// <summary>Of the stores, those lorries stand on; sheds, tanks and piles are filled from the places; to a shed right behind a dock the way goes as to the dock.</summary>
        public static bool IsServed(FreightStorageKind kind) => IsOpen(kind);
    }
}
