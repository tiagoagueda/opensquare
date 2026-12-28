using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Freight
{
    /// <summary>The kinds of storage a freight terminal has (#1363). Saved: append only.</summary>
    public enum FreightStorageKind : byte
    {
        None = 0,
        ContainerStack = 1,
        Stockpile = 2,
        Silo = 3,
        Tank = 4,
        GasTank = 5,
        /// <summary>A shed for general and chilled goods; at a parcel terminal, for parcels in roll cages.</summary>
        Shed = 6,
        CarPark = 7,
        LogDeck = 8,
        /// <summary>Animal pens; off until #1365.</summary>
        Pen = 9,
        /// <summary>Parked semi-trailers.</summary>
        TrailerPark = 10,
        /// <summary>Bays where lorries wait for the rolling road: room to queue, no goods.</summary>
        LorryPark = 11,
    }

    public static class FreightStorageKinds
    {
        public const int Count = (int)FreightStorageKind.LorryPark + 1;

        static readonly string[] s_Keys =
        {
            string.Empty, "container_stack", "stockpile", "silo", "tank", "gas_tank", "shed", "car_park", "log_deck", "pen", "trailer_park", "lorry_park",
        };

        /// <summary>The kind's key in rulesets and content; empty for none.</summary>
        public static string Key(FreightStorageKind kind) => IsValid(kind) ? s_Keys[(int)kind] : string.Empty;

        public static FreightStorageKind Parse(string key) => string.IsNullOrEmpty(key) ? FreightStorageKind.None : (FreightStorageKind)Math.Max(0, Array.IndexOf(s_Keys, key));

        public static bool IsValid(FreightStorageKind kind) => (int)kind < Count;

        /// <summary>Whether it can be drawn in this version: pens wait for #1365.</summary>
        public static bool Enabled(FreightStorageKind kind) => kind switch
        {
            FreightStorageKind.None => false,
            FreightStorageKind.Pen => false,
            _ => IsValid(kind),
        };

        /// <summary>Built in fixed sizes (<see cref="StorageRule.Steps"/>), not drawn to a size.</summary>
        public static bool IsStepped(FreightStorageKind kind) =>
            kind == FreightStorageKind.Silo || kind == FreightStorageKind.Tank || kind == FreightStorageKind.GasTank;

        /// <summary>Whether it keeps a class of goods; <paramref name="parcels"/> at a parcel terminal, where a shed keeps only parcels.</summary>
        public static bool Keeps(FreightStorageKind kind, TankProduct product, StockClass stock, bool parcels = false) => kind switch
        {
            FreightStorageKind.ContainerStack => stock == StockClass.Box,
            FreightStorageKind.Stockpile => stock == StockClass.Bulk,
            FreightStorageKind.Silo => stock == StockClass.Bulk,
            FreightStorageKind.Tank => product != TankProduct.None && product != TankProduct.Gas && StockClasses.ProductOf(stock) == product,
            FreightStorageKind.GasTank => stock == StockClass.Gas,
            FreightStorageKind.Shed => parcels ? stock == StockClass.Parcels : stock == StockClass.General || stock == StockClass.Chilled,
            FreightStorageKind.CarPark => stock == StockClass.Vehicles,
            FreightStorageKind.LogDeck => stock == StockClass.Timber,
            FreightStorageKind.Pen => stock == StockClass.Livestock,
            FreightStorageKind.TrailerPark => stock == StockClass.Trailer,
            _ => false,
        };

        /// <summary>The class whose goods lie in the same stores: general and chilled goods share sheds, so what one takes the other has not (#1695). None for a class with stores of its own.</summary>
        public static StockClass SharesWith(StockClass stock) => stock switch
        {
            StockClass.General => StockClass.Chilled,
            StockClass.Chilled => StockClass.General,
            _ => StockClass.None,
        };

        /// <summary>The flags a kind can have; those of this version: <see cref="FreightPlaceRules.FlagsOf(FreightStorageKind)"/>.</summary>
        public static PlaceFlags FlagsOf(FreightStorageKind kind) => kind switch
        {
            FreightStorageKind.ContainerStack => PlaceFlags.Reefer | PlaceFlags.DangerousGoods,
            FreightStorageKind.TrailerPark => PlaceFlags.Reefer | PlaceFlags.DangerousGoods,
            FreightStorageKind.Shed => PlaceFlags.Reefer | PlaceFlags.DangerousGoods,
            FreightStorageKind.LorryPark => PlaceFlags.DangerousGoods,
            _ => PlaceFlags.None,
        };

        /// <summary>The kind's name, English, translated when shown.</summary>
        public static string Name(FreightStorageKind kind) => kind switch
        {
            FreightStorageKind.ContainerStack => StackName,
            FreightStorageKind.Stockpile => StockpileName,
            FreightStorageKind.Silo => SiloName,
            FreightStorageKind.Tank => TankName,
            FreightStorageKind.GasTank => GasTankName,
            FreightStorageKind.Shed => ShedName,
            FreightStorageKind.CarPark => CarParkName,
            FreightStorageKind.LogDeck => LogDeckName,
            FreightStorageKind.Pen => PenName,
            FreightStorageKind.TrailerPark => TrailerParkName,
            FreightStorageKind.LorryPark => LorryParkName,
            _ => string.Empty,
        };

        // TRANSLATORS: storage in a railway goods terminal: containers stacked on top of each other.
        static readonly string StackName = Translations.Mark("Container stack");
        // TRANSLATORS: storage in a railway goods terminal: a heap of loose goods such as gravel or ore.
        static readonly string StockpileName = Translations.Mark("Stockpile");
        // TRANSLATORS: storage in a railway goods terminal: a tall round store for loose goods such as grain or cement.
        static readonly string SiloName = Translations.Mark("Silo");
        // TRANSLATORS: storage in a railway goods terminal: a large round tank for liquids.
        static readonly string TankName = Translations.Mark("Storage tank");
        // TRANSLATORS: storage in a railway goods terminal: a large tank for very cold liquefied gas.
        static readonly string GasTankName = Translations.Mark("Gas storage tank");
        // TRANSLATORS: storage in a railway goods terminal: a building for goods on pallets.
        static readonly string ShedName = Translations.Mark("Goods store");
        // TRANSLATORS: storage in a railway goods terminal: an open space for new cars waiting to be delivered.
        static readonly string CarParkName = Translations.Mark("New car compound");
        // TRANSLATORS: storage in a railway goods terminal: stacks of logs.
        static readonly string LogDeckName = Translations.Mark("Log stacks");
        // TRANSLATORS: storage in a railway goods terminal: fenced spaces for live animals.
        static readonly string PenName = Translations.Mark("Animal pens");
        // TRANSLATORS: storage in a railway goods terminal: an open space for parked lorry trailers.
        static readonly string TrailerParkName = Translations.Mark("Trailer park");
        // TRANSLATORS: part of a railway terminal: bays where lorries wait to drive onto the train.
        static readonly string LorryParkName = Translations.Mark("Lorry waiting area");
    }
}
