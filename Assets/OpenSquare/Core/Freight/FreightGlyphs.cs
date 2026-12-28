namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// The glyphs of freight terminals (#1363), in core.pictures (<c>Tools/assets/glyph_shapes.py</c>): what is drawn beside
    /// a track, what goods wait in, what a yard's track is for, and what a place may also take. Every name is written in
    /// full; empty for what has none (what airports report, #1421). Unity-free.
    /// </summary>
    public static class FreightGlyphs
    {
        /// <summary>A terminal's gate.</summary>
        public const string Gate = "os-freight-gate";

        public static string Of(LoadingPlaceKind kind) => kind switch
        {
            LoadingPlaceKind.ContainerGantry => "os-freight-container-gantry",
            LoadingPlaceKind.ContainerPad => "os-freight-container-pad",
            LoadingPlaceKind.ContainerPlatform => "os-freight-container-platform",
            LoadingPlaceKind.TrailerTransfer => "os-freight-trailer-transfer",
            LoadingPlaceKind.RollingRoadRamp => "os-freight-rolling-road-ramp",
            LoadingPlaceKind.GoodsDockRail => "os-freight-goods-dock-rail",
            LoadingPlaceKind.GoodsDockRoad => "os-freight-goods-dock-road",
            LoadingPlaceKind.VehicleRamp => "os-freight-vehicle-ramp",
            LoadingPlaceKind.BulkLoader => "os-freight-bulk-loader",
            LoadingPlaceKind.BulkPit => "os-freight-bulk-pit",
            LoadingPlaceKind.RotaryDumper => "os-freight-rotary-dumper",
            LoadingPlaceKind.BulkGrab => "os-freight-bulk-grab",
            LoadingPlaceKind.TankRack => "os-freight-tank-rack",
            LoadingPlaceKind.GasRack => "os-freight-gas-rack",
            LoadingPlaceKind.TimberYard => "os-freight-timber-yard",
            LoadingPlaceKind.SteelHall => "os-freight-steel-hall",
            LoadingPlaceKind.LivestockRamp => "os-freight-livestock-ramp",
            LoadingPlaceKind.ParcelPlatform => "os-freight-parcel-platform",
            _ => string.Empty,
        };

        public static string Of(FreightStorageKind kind) => kind switch
        {
            FreightStorageKind.ContainerStack => "os-freight-store-container-stack",
            FreightStorageKind.Stockpile => "os-freight-store-stockpile",
            FreightStorageKind.Silo => "os-freight-store-silo",
            FreightStorageKind.Tank => "os-freight-store-tank",
            FreightStorageKind.GasTank => "os-freight-store-gas-tank",
            FreightStorageKind.Shed => "os-freight-store-shed",
            FreightStorageKind.CarPark => "os-freight-store-car-park",
            FreightStorageKind.LogDeck => "os-freight-store-log-deck",
            FreightStorageKind.Pen => "os-freight-store-pen",
            FreightStorageKind.TrailerPark => "os-freight-store-trailer-park",
            FreightStorageKind.LorryPark => "os-freight-store-lorry-park",
            _ => string.Empty,
        };

        /// <summary>A role's glyph; ordinary track has one too, for the tool that takes a role away.</summary>
        public static string Of(FreightTrackRole role) => role switch
        {
            FreightTrackRole.None => "os-freight-role-none",
            FreightTrackRole.Arrival => "os-freight-role-arrival",
            FreightTrackRole.Departure => "os-freight-role-departure",
            FreightTrackRole.Loading => "os-freight-role-loading",
            FreightTrackRole.Holding => "os-freight-role-holding",
            FreightTrackRole.Siding => "os-freight-role-siding",
            FreightTrackRole.Loop => "os-freight-role-loop",
            FreightTrackRole.Bowl => "os-freight-role-bowl",
            FreightTrackRole.Hump => "os-freight-role-hump",
            FreightTrackRole.Depot => "os-freight-role-depot",
            _ => string.Empty,
        };

        /// <summary>A UN class's placard, drawn as our own simple picture with the class's number; empty for none.</summary>
        public static string Of(UnClass c) => c switch
        {
            UnClass.C11 => "os-hazard-1-1",
            UnClass.C12 => "os-hazard-1-2",
            UnClass.C13 => "os-hazard-1-3",
            UnClass.C14 => "os-hazard-1-4",
            UnClass.C15 => "os-hazard-1-5",
            UnClass.C16 => "os-hazard-1-6",
            UnClass.C21 => "os-hazard-2-1",
            UnClass.C22 => "os-hazard-2-2",
            UnClass.C23 => "os-hazard-2-3",
            UnClass.C3 => "os-hazard-3",
            UnClass.C41 => "os-hazard-4-1",
            UnClass.C42 => "os-hazard-4-2",
            UnClass.C43 => "os-hazard-4-3",
            UnClass.C51 => "os-hazard-5-1",
            UnClass.C52 => "os-hazard-5-2",
            UnClass.C61 => "os-hazard-6-1",
            UnClass.C62 => "os-hazard-6-2",
            UnClass.C7 => "os-hazard-7",
            UnClass.C8 => "os-hazard-8",
            UnClass.C9 => "os-hazard-9",
            _ => string.Empty,
        };

        /// <summary>The glyph of one flag a player chooses; empty for the others and for several at once.</summary>
        public static string Of(PlaceFlags flag) => flag switch
        {
            PlaceFlags.Reefer => "os-freight-reefer",
            PlaceFlags.DangerousGoods => "os-freight-dangerous",
            PlaceFlags.FoodGrade => "os-freight-food",
            _ => string.Empty,
        };
    }
}
