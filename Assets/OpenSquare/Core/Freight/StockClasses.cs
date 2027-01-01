using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// What may share a train, a stack or a tank (#1363). Finer than <see cref="CargoClass"/>: milk, fuel and chemicals
    /// are all liquids and never share. Saved on consignments: append only. Lorries on a rolling road have none: they are
    /// never consignments.
    /// </summary>
    public enum StockClass : byte
    {
        None = 0,
        /// <summary>In containers.</summary>
        Box = 1,
        General = 2,
        Chilled = 3,
        Bulk = 4,
        /// <summary>Crude oil and its products.</summary>
        Oil = 5,
        Chemicals = 6,
        /// <summary>Milk and other food-grade liquids.</summary>
        FoodLiquid = 7,
        Gas = 8,
        Vehicles = 9,
        Timber = 10,
        /// <summary>Live animals (#1365).</summary>
        Livestock = 11,
        /// <summary>In semi-trailers on low wagons.</summary>
        Trailer = 12,
        /// <summary>In roll cages.</summary>
        Parcels = 13,
    }

    /// <summary>What a tank or a tank rack is built for: fixed when it is drawn. Saved: append only.</summary>
    public enum TankProduct : byte
    {
        None = 0,
        Oil = 1,
        Chemicals = 2,
        Food = 3,
        Gas = 4,
    }

    public static class StockClasses
    {
        public const int Count = (int)StockClass.Parcels + 1;

        public static bool IsValid(StockClass s) => (int)s < Count;

        /// <summary>
        /// What a good travels as: boxed, a <see cref="StockClass.Box"/>; else by its cargo, a liquid by whether it is
        /// food-grade or an oil (it has a pipeline product). Never trailers or parcels: the terminal decides those.
        /// </summary>
        public static StockClass Of(GoodDef good, bool boxed)
        {
            if (good == null) return StockClass.None;
            if (boxed) return StockClass.Box;
            if (good.Cargo != CargoClass.Liquid) return Of(good.Cargo);
            return good.FoodGrade ? StockClass.FoodLiquid : !string.IsNullOrEmpty(good.Pipeline) ? StockClass.Oil : StockClass.Chemicals;
        }

        /// <summary>For goods whose id is not known (a consignment of an older save): a liquid counts as oil, and nobody checks it.</summary>
        public static StockClass Of(CargoClass cargo) => cargo switch
        {
            CargoClass.Bulk => StockClass.Bulk,
            CargoClass.Liquid => StockClass.Oil,
            CargoClass.Gas => StockClass.Gas,
            CargoClass.General => StockClass.General,
            CargoClass.Refrigerated => StockClass.Chilled,
            CargoClass.Vehicles => StockClass.Vehicles,
            CargoClass.Timber => StockClass.Timber,
            CargoClass.Livestock => StockClass.Livestock,
            _ => StockClass.None,
        };

        /// <summary>The cargo kind of the wagons that carry it (<see cref="VehicleSpec.CargoKinds"/>); empty for none.</summary>
        public static string WagonKind(StockClass s) => s switch
        {
            StockClass.Box => "container",
            StockClass.General => "general",
            StockClass.Chilled => "chilled",
            StockClass.Bulk => "bulk",
            StockClass.Oil => "liquid",
            StockClass.Chemicals => "liquid",
            StockClass.FoodLiquid => "liquid",
            StockClass.Gas => "gas",
            StockClass.Vehicles => "vehicles",
            StockClass.Timber => "timber",
            StockClass.Livestock => "livestock",
            StockClass.Trailer => "trailer",
            StockClass.Parcels => "parcels",
            _ => string.Empty,
        };

        /// <summary>
        /// Whether a wagon carries it: the kind of wagon, and for liquids a food-grade tank for food liquids and only for
        /// them. A wagon that carries lorries with their drivers (<c>carries_vehicles</c>) carries no freight of its own.
        /// </summary>
        public static bool Fits(StockClass s, VehicleSpec wagon)
        {
            if (wagon == null || s == StockClass.None || wagon.CarriesVehicles.Length > 0 || wagon.CargoKind != WagonKind(s)) return false;
            return wagon.CargoKind != "liquid" || wagon.FoodGrade == (s == StockClass.FoodLiquid);
        }

        /// <summary>The tank a liquid or gas needs; None for what goes in none.</summary>
        public static TankProduct ProductOf(StockClass s) => s switch
        {
            StockClass.Oil => TankProduct.Oil,
            StockClass.Chemicals => TankProduct.Chemicals,
            StockClass.FoodLiquid => TankProduct.Food,
            StockClass.Gas => TankProduct.Gas,
            _ => TankProduct.None,
        };

        /// <summary>What a tank of a product holds.</summary>
        public static StockClass OfProduct(TankProduct p) => p switch
        {
            TankProduct.Oil => StockClass.Oil,
            TankProduct.Chemicals => StockClass.Chemicals,
            TankProduct.Food => StockClass.FoodLiquid,
            TankProduct.Gas => StockClass.Gas,
            _ => StockClass.None,
        };

        /// <summary>
        /// Kilograms a cubic metre of a product weighs, physical values: oil and chemicals 850, milk 1 030, liquefied
        /// natural gas 450.
        /// </summary>
        public static int KgPerCubicMetre(TankProduct p) => p switch
        {
            TankProduct.Food => 1_030,
            TankProduct.Gas => 450,
            _ => 850,
        };

        /// <summary>The class's name, English, translated when shown.</summary>
        public static string Name(StockClass s) => s switch
        {
            StockClass.Box => BoxName,
            StockClass.General => GeneralName,
            StockClass.Chilled => ChilledName,
            StockClass.Bulk => BulkName,
            StockClass.Oil => OilName,
            StockClass.Chemicals => ChemicalsName,
            StockClass.FoodLiquid => FoodName,
            StockClass.Gas => GasName,
            StockClass.Vehicles => VehiclesName,
            StockClass.Timber => TimberName,
            StockClass.Livestock => LivestockName,
            StockClass.Trailer => TrailerName,
            StockClass.Parcels => ParcelsName,
            _ => string.Empty,
        };

        // TRANSLATORS: a kind of freight at a railway goods terminal: goods packed in shipping containers.
        static readonly string BoxName = Translations.Mark("Containers");
        // TRANSLATORS: a kind of freight at a railway goods terminal: goods on pallets, in crates and sacks.
        static readonly string GeneralName = Translations.Mark("General goods");
        // TRANSLATORS: a kind of freight at a railway goods terminal: goods kept cold on the way.
        static readonly string ChilledName = Translations.Mark("Chilled goods");
        // TRANSLATORS: a kind of freight at a railway goods terminal: loose goods such as grain, gravel and ore.
        static readonly string BulkName = Translations.Mark("Bulk goods");
        // TRANSLATORS: a kind of freight at a railway goods terminal: crude oil and fuels, in tanks.
        static readonly string OilName = Translations.Mark("Oil and fuel");
        // TRANSLATORS: a kind of freight at a railway goods terminal: liquid chemicals, in tanks.
        static readonly string ChemicalsName = Translations.Mark("Liquid chemicals");
        // TRANSLATORS: a kind of freight at a railway goods terminal: liquids to eat or drink, such as milk, in tanks of their own.
        static readonly string FoodName = Translations.Mark("Food liquids");
        // TRANSLATORS: a kind of freight at a railway goods terminal: gas, in pressure tanks.
        static readonly string GasName = Translations.Mark("Gas in tanks");
        // TRANSLATORS: a kind of freight at a railway goods terminal: new cars and vans carried as goods.
        static readonly string VehiclesName = Translations.Mark("New vehicles");
        // TRANSLATORS: a kind of freight at a railway goods terminal: logs and sawn timber.
        static readonly string TimberName = Translations.Mark("Logs and timber");
        // TRANSLATORS: a kind of freight at a railway goods terminal: live animals.
        static readonly string LivestockName = Translations.Mark("Live animals");
        // TRANSLATORS: a kind of freight at a railway goods terminal: goods in lorry trailers that ride on the train without their lorry.
        static readonly string TrailerName = Translations.Mark("Lorry trailers");
        // TRANSLATORS: a kind of freight at a railway goods terminal: parcels and mail in roll cages.
        static readonly string ParcelsName = Translations.Mark("Parcels and mail");
    }
}
