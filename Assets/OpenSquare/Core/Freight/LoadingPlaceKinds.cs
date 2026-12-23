using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Freight
{
    /// <summary>What a loading place stands on or beside (#1363). Saved: append only.</summary>
    public enum LoadingHost : byte
    {
        /// <summary>A stretch of a track segment.</summary>
        Track = 0,
        /// <summary>A rectangle on the ground, by a road.</summary>
        Ground = 1,
        /// <summary>An airport's part (<see cref="Air.ICargoLoadingPlaces"/>): reported, never saved.</summary>
        Airport = 2,
        /// <summary>A port's quay; not used yet.</summary>
        Quay = 3,
        /// <summary>A stretch of a drawn passenger platform (#1346), kept on its track segment.</summary>
        Platform = 4,
    }

    /// <summary>What is done at a place, as seen from the train or lorry.</summary>
    [Flags]
    public enum PlaceDirection : byte
    {
        Load = 1,
        Unload = 2,
        Both = 3,
    }

    /// <summary>The kinds of loading place (#1363). Saved: append only.</summary>
    public enum LoadingPlaceKind : byte
    {
        None = 0,
        /// <summary>Containers under a gantry crane over the tracks.</summary>
        ContainerGantry = 1,
        /// <summary>Containers on a paved strip, worked by reach stackers.</summary>
        ContainerPad = 2,
        /// <summary>Containers off a raised platform, worked by heavy forklifts.</summary>
        ContainerPlatform = 3,
        /// <summary>Semi-trailers swung sideways onto low wagons.</summary>
        TrailerTransfer = 4,
        /// <summary>The ramp whole lorries drive onto their train over.</summary>
        RollingRoadRamp = 5,
        /// <summary>A goods shed or open dock beside the track.</summary>
        GoodsDockRail = 6,
        /// <summary>The lorries' dock doors.</summary>
        GoodsDockRoad = 7,
        /// <summary>The ramp new cars drive off and on over.</summary>
        VehicleRamp = 8,
        /// <summary>A silo or belt that fills wagons.</summary>
        BulkLoader = 9,
        /// <summary>A pit hopper wagons empty into.</summary>
        BulkPit = 10,
        /// <summary>A machine that turns whole wagons over.</summary>
        RotaryDumper = 11,
        /// <summary>A crane with a grab.</summary>
        BulkGrab = 12,
        /// <summary>Hoses for tank wagons.</summary>
        TankRack = 13,
        /// <summary>Hoses for gas tank wagons.</summary>
        GasRack = 14,
        /// <summary>Log stacks and a grapple.</summary>
        TimberYard = 15,
        /// <summary>A hall with overhead cranes for coils and beams.</summary>
        SteelHall = 16,
        /// <summary>A ramp for animals; off until #1365.</summary>
        LivestockRamp = 17,
        /// <summary>A stretch of a passenger platform where roll cages of parcels go aboard.</summary>
        ParcelPlatform = 18,
        /// <summary>A freighter's stand (#1421); reported by the airport.</summary>
        CargoStand = 19,
        /// <summary>An airport cargo shed's hall (#1421); reported by the airport.</summary>
        UldHall = 20,
    }

    /// <summary>What a place or store may also take, and what it is excused from. Saved: append only.</summary>
    [Flags]
    public enum PlaceFlags : byte
    {
        None = 0,
        /// <summary>Has sockets or cold rooms for chilled goods.</summary>
        Reefer = 1,
        /// <summary>May take dangerous goods, and keeps the distances they need.</summary>
        DangerousGoods = 2,
        /// <summary>For food liquids only.</summary>
        FoodGrade = 4,
        /// <summary>Not judged by width, spacing, overlap or zone against the other parts of its converted yard.</summary>
        Exempt = 8,
        /// <summary>A part of a yard that was converted.</summary>
        Legacy = 16,
        /// <summary>A firm's own: it pays the upkeep and hires the staff.</summary>
        FirmOwned = 32,
    }

    /// <summary>The parts of a terminal that are neither places nor stores. Saved: append only.</summary>
    public enum TerminalPartKind : byte
    {
        Gate = 1,
        /// <summary>Not used yet.</summary>
        Office = 2,
    }

    /// <summary>How a terminal's tracks join the running line [S2]. Saved: append only.</summary>
    public enum YardConnection : byte
    {
        None = 0,
        /// <summary>Points the train's crew work by hand: each train holds the running line while they do.</summary>
        GroundFrame = 1,
        /// <summary>Points and signals the signaller works.</summary>
        Signalled = 2,
    }

    /// <summary>Which service of a terminal a line is. Worked out, not saved with the line.</summary>
    public enum TerminalServiceKind : byte
    {
        Goods = 0,
        RollingRoad = 1,
        Parcels = 2,
    }

    public static class LoadingPlaceKinds
    {
        public const int Count = (int)LoadingPlaceKind.UldHall + 1;

        /// <summary>The kinds a player draws, in the order the tool shows them; each has a rule (<see cref="FreightPlaceRules"/>).</summary>
        public static readonly LoadingPlaceKind[] Drawn =
        {
            LoadingPlaceKind.ContainerGantry, LoadingPlaceKind.ContainerPad, LoadingPlaceKind.ContainerPlatform, LoadingPlaceKind.TrailerTransfer,
            LoadingPlaceKind.RollingRoadRamp, LoadingPlaceKind.GoodsDockRail, LoadingPlaceKind.GoodsDockRoad, LoadingPlaceKind.VehicleRamp,
            LoadingPlaceKind.BulkLoader, LoadingPlaceKind.BulkPit, LoadingPlaceKind.RotaryDumper, LoadingPlaceKind.BulkGrab, LoadingPlaceKind.TankRack,
            LoadingPlaceKind.GasRack, LoadingPlaceKind.TimberYard, LoadingPlaceKind.SteelHall, LoadingPlaceKind.LivestockRamp, LoadingPlaceKind.ParcelPlatform,
        };

        static readonly string[] s_Keys =
        {
            string.Empty, "container_gantry", "container_pad", "container_platform", "trailer_transfer", "rolling_road_ramp", "goods_dock_rail", "goods_dock_road",
            "vehicle_ramp", "bulk_loader", "bulk_pit", "rotary_dumper", "bulk_grab", "tank_rack", "gas_rack", "timber_yard", "steel_hall", "livestock_ramp",
            "parcel_platform", "cargo_stand", "uld_hall",
        };

        /// <summary>The kind's key in rulesets and content (<c>container_pad</c>); empty for none.</summary>
        public static string Key(LoadingPlaceKind kind) => IsValid(kind) ? s_Keys[(int)kind] : string.Empty;

        /// <summary>The kind of a key, or None.</summary>
        public static LoadingPlaceKind Parse(string key) => string.IsNullOrEmpty(key) ? LoadingPlaceKind.None : (LoadingPlaceKind)Math.Max(0, Array.IndexOf(s_Keys, key));

        public static bool IsValid(LoadingPlaceKind kind) => (int)kind < Count;

        /// <summary>
        /// Whether it can be drawn in this version of the game. Racks wait for their danger zones (phase 3), the rolling
        /// road and parcels for their services (phase 2), livestock for #1365; airports report their own kinds.
        /// </summary>
        public static bool Enabled(LoadingPlaceKind kind) => kind switch
        {
            LoadingPlaceKind.None => false,
            LoadingPlaceKind.RollingRoadRamp => false,
            LoadingPlaceKind.ParcelPlatform => false,
            LoadingPlaceKind.TankRack => false,
            LoadingPlaceKind.GasRack => false,
            LoadingPlaceKind.LivestockRamp => false,
            LoadingPlaceKind.CargoStand => false,
            LoadingPlaceKind.UldHall => false,
            _ => IsValid(kind),
        };

        /// <summary>
        /// The flags that can be chosen in this version, for places and stores alike: dangerous goods wait for their danger
        /// zones (phase 3), as the racks do. The rules carry it (<see cref="FreightPlaceRules.EnabledFlags"/>).
        /// </summary>
        public const PlaceFlags EnabledFlags = PlaceFlags.Reefer | PlaceFlags.FoodGrade;

        public static LoadingHost Host(LoadingPlaceKind kind) => kind switch
        {
            LoadingPlaceKind.GoodsDockRoad => LoadingHost.Ground,
            LoadingPlaceKind.ParcelPlatform => LoadingHost.Platform,
            LoadingPlaceKind.CargoStand => LoadingHost.Airport,
            LoadingPlaceKind.UldHall => LoadingHost.Airport,
            _ => LoadingHost.Track,
        };

        public static bool IsContainer(LoadingPlaceKind kind) =>
            kind == LoadingPlaceKind.ContainerGantry || kind == LoadingPlaceKind.ContainerPad || kind == LoadingPlaceKind.ContainerPlatform;

        /// <summary>Whether trains are loaded or unloaded there with goods: not the lorries' docks, nor the ramp lorries board by.</summary>
        public static bool WorksTrains(LoadingPlaceKind kind) =>
            kind != LoadingPlaceKind.None && kind != LoadingPlaceKind.GoodsDockRoad && kind != LoadingPlaceKind.RollingRoadRamp && Host(kind) != LoadingHost.Airport;

        /// <summary>Whether it takes both sides of its stretch of track.</summary>
        public static bool BothSides(LoadingPlaceKind kind) => kind == LoadingPlaceKind.TrailerTransfer;

        /// <summary>Whether machines there lift over the wagons, so that overhead wires are in the way (a warning).</summary>
        public static bool LiftsOver(LoadingPlaceKind kind) =>
            IsContainer(kind) || kind == LoadingPlaceKind.BulkGrab || kind == LoadingPlaceKind.BulkLoader || kind == LoadingPlaceKind.TrailerTransfer || kind == LoadingPlaceKind.RollingRoadRamp;

        /// <summary>Whether it may stand on a firm's own siding: not where lorries bring their trailers or board, nor on a platform.</summary>
        public static bool AtFirms(LoadingPlaceKind kind) =>
            Host(kind) == LoadingHost.Track && kind != LoadingPlaceKind.TrailerTransfer && kind != LoadingPlaceKind.RollingRoadRamp;

        /// <summary>The flags a kind can have: chilled goods and dangerous goods where goods are packed; the ramp lorries board by takes dangerous loads; a tank rack is food-grade by its product. Those of this version: <see cref="FreightPlaceRules.FlagsOf(LoadingPlaceKind)"/>.</summary>
        public static PlaceFlags FlagsOf(LoadingPlaceKind kind) => kind switch
        {
            LoadingPlaceKind.ContainerGantry => PlaceFlags.Reefer | PlaceFlags.DangerousGoods,
            LoadingPlaceKind.ContainerPad => PlaceFlags.Reefer | PlaceFlags.DangerousGoods,
            LoadingPlaceKind.ContainerPlatform => PlaceFlags.Reefer | PlaceFlags.DangerousGoods,
            LoadingPlaceKind.TrailerTransfer => PlaceFlags.Reefer | PlaceFlags.DangerousGoods,
            LoadingPlaceKind.GoodsDockRail => PlaceFlags.Reefer | PlaceFlags.DangerousGoods,
            LoadingPlaceKind.GoodsDockRoad => PlaceFlags.Reefer | PlaceFlags.DangerousGoods,
            LoadingPlaceKind.RollingRoadRamp => PlaceFlags.DangerousGoods,
            _ => PlaceFlags.None,
        };

        /// <summary>The kind's name, English, translated when shown.</summary>
        public static string Name(LoadingPlaceKind kind) => kind switch
        {
            LoadingPlaceKind.ContainerGantry => GantryName,
            LoadingPlaceKind.ContainerPad => PadName,
            LoadingPlaceKind.ContainerPlatform => ContainerPlatformName,
            LoadingPlaceKind.TrailerTransfer => TrailerName,
            LoadingPlaceKind.RollingRoadRamp => RollingRoadName,
            LoadingPlaceKind.GoodsDockRail => DockRailName,
            LoadingPlaceKind.GoodsDockRoad => DockRoadName,
            LoadingPlaceKind.VehicleRamp => VehicleRampName,
            LoadingPlaceKind.BulkLoader => LoaderName,
            LoadingPlaceKind.BulkPit => PitName,
            LoadingPlaceKind.RotaryDumper => DumperName,
            LoadingPlaceKind.BulkGrab => GrabName,
            LoadingPlaceKind.TankRack => TankRackName,
            LoadingPlaceKind.GasRack => GasRackName,
            LoadingPlaceKind.TimberYard => TimberYardName,
            LoadingPlaceKind.SteelHall => SteelHallName,
            LoadingPlaceKind.LivestockRamp => LivestockName,
            LoadingPlaceKind.ParcelPlatform => ParcelName,
            LoadingPlaceKind.CargoStand => CargoStandName,
            LoadingPlaceKind.UldHall => UldHallName,
            _ => string.Empty,
        };

        // TRANSLATORS: a place in a railway goods terminal: a large crane on rails over the tracks that lifts containers.
        static readonly string GantryName = Translations.Mark("Container gantry");
        // TRANSLATORS: a place in a railway goods terminal: a paved strip beside the track where container-lifting vehicles work.
        static readonly string PadName = Translations.Mark("Container pad");
        // TRANSLATORS: a place in a railway goods terminal: a raised platform beside the track where forklifts take containers off wagons.
        static readonly string ContainerPlatformName = Translations.Mark("Container platform");
        // TRANSLATORS: a place in a railway goods terminal: lorry trailers are swung sideways onto the wagons of a train.
        static readonly string TrailerName = Translations.Mark("Trailer transfer");
        // TRANSLATORS: a place in a railway goods terminal: the ramp over which whole lorries drive onto a train.
        static readonly string RollingRoadName = Translations.Mark("Lorry ramp");
        // TRANSLATORS: a place in a railway goods terminal: a dock beside the track where goods on pallets are loaded.
        static readonly string DockRailName = Translations.Mark("Goods dock at the track");
        // TRANSLATORS: a place in a railway goods terminal: doors where lorries back up to load and unload.
        static readonly string DockRoadName = Translations.Mark("Lorry docks");
        // TRANSLATORS: a place in a railway goods terminal: a ramp over which new cars drive off a train.
        static readonly string VehicleRampName = Translations.Mark("Car ramp");
        // TRANSLATORS: a place in a railway goods terminal: loose goods such as grain or gravel pour into wagons from above.
        static readonly string LoaderName = Translations.Mark("Bulk loader");
        // TRANSLATORS: a place in a railway goods terminal: a pit under the track into which wagons empty loose goods.
        static readonly string PitName = Translations.Mark("Unloading pit");
        // TRANSLATORS: a place in a railway goods terminal: a machine that turns wagons over to empty them.
        static readonly string DumperName = Translations.Mark("Rotary dumper");
        // TRANSLATORS: a place in a railway goods terminal: a crane with a grab that loads and unloads loose goods.
        static readonly string GrabName = Translations.Mark("Grab crane");
        // TRANSLATORS: a place in a railway goods terminal: pipes and hoses that fill and empty tank wagons.
        static readonly string TankRackName = Translations.Mark("Tank wagon rack");
        // TRANSLATORS: a place in a railway goods terminal: pipes and hoses that fill and empty gas tank wagons.
        static readonly string GasRackName = Translations.Mark("Gas wagon rack");
        // TRANSLATORS: a place in a railway goods terminal: stacks of logs and a machine that lifts them.
        static readonly string TimberYardName = Translations.Mark("Timber yard");
        // TRANSLATORS: a place in a railway goods terminal: a hall with cranes for steel coils and beams.
        static readonly string SteelHallName = Translations.Mark("Steel hall");
        // TRANSLATORS: a place in a railway goods terminal: a ramp for live animals.
        static readonly string LivestockName = Translations.Mark("Livestock ramp");
        // TRANSLATORS: a place at a railway station: a part of a platform where parcels go on and off trains in roll cages.
        static readonly string ParcelName = Translations.Mark("Parcel platform");
        // TRANSLATORS: a place at an airport: where cargo planes park to be loaded.
        static readonly string CargoStandName = Translations.Mark("Cargo stand");
        // TRANSLATORS: a place at an airport: the hall of a cargo shed where loads for planes are packed.
        static readonly string UldHallName = Translations.Mark("Cargo hall");
    }
}
