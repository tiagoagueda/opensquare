using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>What one kind of loading place takes, how fast it works and how it is drawn (#1363).</summary>
    public sealed class PlaceRule
    {
        public LoadingPlaceKind Kind;
        public string Key = string.Empty;
        public LoadingHost Host;
        public PlaceDirection Direction = PlaceDirection.Both;

        /// <summary>Kilograms an hour each position loads and unloads; 0 for a rate in cubic metres (<see cref="CubicMetresPerHour"/>).</summary>
        public int LoadKgPerHour, UnloadKgPerHour;

        /// <summary>A rack's rate, both ways, each position; its product's weight makes it kilograms (<see cref="KgPerHour"/>).</summary>
        public int CubicMetresPerHour;

        /// <summary>Metres of track each position takes; 0: one position however long it is.</summary>
        public float MetresPerPosition;

        /// <summary>The shortest it may be drawn, metres.</summary>
        public float MinLength;

        /// <summary>Across the track, metres (a ground place: its depth from the road); both sides together where it takes both.</summary>
        public Limit Width;

        /// <summary>The widest it may be drawn, metres.</summary>
        public float WidestWidth;

        /// <summary>A limit of its own on the grade, beside that of its track (<see cref="FreightTrackRules.Grade"/>); None for none.</summary>
        public Limit Grade = Limit.None;

        /// <summary>Its track must be straight.</summary>
        public bool Straight;

        /// <summary>Whether it can be drawn in this version (<see cref="LoadingPlaceKinds.Enabled"/>).</summary>
        public bool Enabled;

        /// <summary>Positions on a stretch, at least 1.</summary>
        public int Positions(float length) => MetresPerPosition <= 0f ? 1 : Math.Max(1, (int)Math.Floor(length / MetresPerPosition + 1e-3f));

        /// <summary>Kilograms an hour one position loads (<paramref name="load"/>) or unloads; 0 when it does not.</summary>
        public int KgPerHour(bool load, TankProduct product = TankProduct.None)
        {
            if ((Direction & (load ? PlaceDirection.Load : PlaceDirection.Unload)) == 0) return 0;
            return CubicMetresPerHour > 0 ? CubicMetresPerHour * StockClasses.KgPerCubicMetre(product) : load ? LoadKgPerHour : UnloadKgPerHour;
        }

        /// <summary>
        /// Whether a good is handled there: the right kind of goods, sockets for chilled ones, the dangerous goods flag for
        /// dangerous ones, a tank rack's own product. Parcels are asked of <see cref="TerminalModel.TakesParcels"/>, and a
        /// rolling road takes lorries, not goods: both are false here.
        /// </summary>
        public bool Takes(GoodDef good, PlaceFlags flags, TankProduct product)
        {
            if (good == null || good.IsService) return false;
            switch (Kind)
            {
                case LoadingPlaceKind.TankRack:
                    return good.Cargo == CargoClass.Liquid && product != TankProduct.None && StockClasses.ProductOf(StockClasses.Of(good, false)) == product;
                case LoadingPlaceKind.GasRack:
                    return good.Cargo == CargoClass.Gas;
            }

            if (good.IsDangerous && (flags & PlaceFlags.DangerousGoods) == 0) return false;
            switch (Kind)
            {
                case LoadingPlaceKind.ContainerGantry:
                case LoadingPlaceKind.ContainerPad:
                case LoadingPlaceKind.ContainerPlatform:
                case LoadingPlaceKind.TrailerTransfer:
                    return good.Containerised && (good.Cargo != CargoClass.Refrigerated || (flags & PlaceFlags.Reefer) != 0);
                case LoadingPlaceKind.GoodsDockRail:
                case LoadingPlaceKind.GoodsDockRoad:
                    return good.Cargo == CargoClass.General || (good.Cargo == CargoClass.Refrigerated && (flags & PlaceFlags.Reefer) != 0);
                case LoadingPlaceKind.VehicleRamp:
                    return good.Cargo == CargoClass.Vehicles;
                case LoadingPlaceKind.BulkLoader:
                case LoadingPlaceKind.BulkPit:
                case LoadingPlaceKind.RotaryDumper:
                case LoadingPlaceKind.BulkGrab:
                    return good.Cargo == CargoClass.Bulk;
                case LoadingPlaceKind.TimberYard:
                    return good.Cargo == CargoClass.Timber;
                case LoadingPlaceKind.SteelHall:
                    return good.HeavyLift;
                case LoadingPlaceKind.LivestockRamp:
                    return good.Cargo == CargoClass.Livestock;
                default:
                    return false;
            }
        }

        /// <summary>Whether goods of a class are worked there once booked: what <see cref="Takes"/> says of a good, without its flags.</summary>
        public bool Works(StockClass stock, TankProduct product) => Kind switch
        {
            LoadingPlaceKind.ContainerGantry => stock == StockClass.Box,
            LoadingPlaceKind.ContainerPad => stock == StockClass.Box,
            LoadingPlaceKind.ContainerPlatform => stock == StockClass.Box,
            LoadingPlaceKind.TrailerTransfer => stock == StockClass.Trailer,
            LoadingPlaceKind.GoodsDockRail => stock == StockClass.General || stock == StockClass.Chilled,
            LoadingPlaceKind.VehicleRamp => stock == StockClass.Vehicles,
            LoadingPlaceKind.BulkLoader => stock == StockClass.Bulk,
            LoadingPlaceKind.BulkPit => stock == StockClass.Bulk,
            LoadingPlaceKind.RotaryDumper => stock == StockClass.Bulk,
            LoadingPlaceKind.BulkGrab => stock == StockClass.Bulk,
            LoadingPlaceKind.TankRack => product != TankProduct.None && product != TankProduct.Gas && StockClasses.ProductOf(stock) == product,
            LoadingPlaceKind.GasRack => stock == StockClass.Gas,
            LoadingPlaceKind.TimberYard => stock == StockClass.Timber,
            LoadingPlaceKind.SteelHall => stock == StockClass.General,
            LoadingPlaceKind.LivestockRamp => stock == StockClass.Livestock,
            LoadingPlaceKind.ParcelPlatform => stock == StockClass.Parcels,
            _ => false,
        };

        public PlaceRule Clone() => (PlaceRule)MemberwiseClone();
    }

    /// <summary>How much one kind of store holds (#1363).</summary>
    public sealed class StorageRule
    {
        public FreightStorageKind Kind;
        public string Key = string.Empty;

        /// <summary>Kilograms a square metre of ground holds, lanes included.</summary>
        public float KgPerSquareMetre;

        /// <summary>A container stack worked by a pad's reach stackers, not by a gantry, holds this.</summary>
        public float KgPerSquareMetrePad;

        /// <summary>Square metres each bay of a lorry park takes; it holds lorries and no goods.</summary>
        public float BayMetres2;

        /// <summary>The sizes a silo (tonnes) or a tank (cubic metres) is built in; empty for a drawn store.</summary>
        public int[] Steps = Array.Empty<int>();

        /// <summary>How full a tank is filled.</summary>
        public float Fill = 1f;

        public bool Enabled;

        public StorageRule Clone()
        {
            var c = (StorageRule)MemberwiseClone();
            c.Steps = (int[])Steps.Clone();
            return c;
        }
    }

    /// <summary>The train lorries board with their drivers, and what the two ways cost them (#1363, 2.18).</summary>
    public sealed class RollingRoadRule
    {
        /// <summary>The usual train, metres.</summary>
        public float TrainLength = 500f;

        /// <summary>It stands at least this long at the terminal: wedges, checks and the brake test.</summary>
        public int StandSeconds = 45 * 60;

        /// <summary>The fare of a lorry, and what a kilometre by road costs one (fuel, wear and toll, no wages): weights in its choice, paid to nobody.</summary>
        public long FareCents = 4_000, LorryCentsPerKm = 120;

        /// <summary>
        /// A lorry's own value of time, apart from the passengers' (#2126): an hour at the wheel costs its driver and the
        /// vehicle; one in the queue and on the train the vehicle alone, for the driver neither drives nor works then.
        /// The Netherlands' cost figures for road freight (Panteia for KiM, 2023, table 4.4; docs/TRANSIT.md, "Rolling roads").
        /// </summary>
        public long LorryCentsPerHour = 3_600, LorryWaitingCentsPerHour = 680;

        /// <summary>How far beyond the map edge its trains run, and the road it saves a lorry there.</summary>
        public int BeyondKm = RailFreight.OutsideKm;

        /// <summary>The road's speed over those kilometres.</summary>
        public float BeyondKmh = 80f;

        /// <summary>Queueing lane the gate itself has, metres, beside the lorry park's bays.</summary>
        public int LaneBufferMetres = 200;

        public RollingRoadRule Clone() => (RollingRoadRule)MemberwiseClone();
    }

    /// <summary>
    /// The ruleset's loading places and stores (<c>freight_places</c>, #1363): what each kind works in an hour, how it is
    /// drawn, how much each store holds, the danger zone, and the times and prices around them.
    /// </summary>
    public sealed class FreightPlaceRules
    {
        static FreightPlaceRules s_Current;

        public static FreightPlaceRules Current => s_Current ??= Default();

        /// <summary>Sets the rules (null: the game's own).</summary>
        public static void Set(FreightPlaceRules rules) => s_Current = rules;

        readonly PlaceRule[] m_Places = new PlaceRule[LoadingPlaceKinds.Count];
        readonly StorageRule[] m_Stores = new StorageRule[FreightStorageKinds.Count];

        /// <summary>Clear metres around dangerous goods, one rule for every place and store that takes them [D4].</summary>
        public Limit DangerousZone = Limit.AtLeast(15f, 7.6f);

        /// <summary>Handling a tonne on a firm's own siding, cents [T8].</summary>
        public int SidingHandlingCents = 250;

        /// <summary>A lorry leaves or fetches its trailer in this time.</summary>
        public int TrailerDropSeconds = 600;

        /// <summary>Parcels in roll cages a square metre of a parcel terminal's shed holds.</summary>
        public int ParcelKgPerSquareMetre = 150;

        /// <summary>Stopping, uncoupling and paperwork before a train is worked, and at a parcel platform.</summary>
        public int ShuntSecondsGoods = 300, ShuntSecondsParcels = 120;

        public RollingRoadRule RollingRoad = new RollingRoadRule();

        /// <summary>The flags that can be chosen in this version (<see cref="LoadingPlaceKinds.EnabledFlags"/>).</summary>
        public PlaceFlags EnabledFlags = LoadingPlaceKinds.EnabledFlags;

        /// <summary>The flags a kind of place can have in this version: what is offered, accepted and given to a converted yard.</summary>
        public PlaceFlags FlagsOf(LoadingPlaceKind kind) => LoadingPlaceKinds.FlagsOf(kind) & EnabledFlags;

        /// <summary>The same for a store.</summary>
        public PlaceFlags FlagsOf(FreightStorageKind kind) => FreightStorageKinds.FlagsOf(kind) & EnabledFlags;

        public int ShuntSeconds(LoadingPlaceKind kind) => kind == LoadingPlaceKind.ParcelPlatform ? ShuntSecondsParcels : ShuntSecondsGoods;

        /// <summary>A kind's rule; never null for a kind that is drawn (<see cref="LoadingPlaceKinds.Drawn"/>), null for the others.</summary>
        public PlaceRule Of(LoadingPlaceKind kind) => (int)kind < m_Places.Length ? m_Places[(int)kind] : null;

        /// <summary>A kind's rule; never null for a known kind.</summary>
        public StorageRule Of(FreightStorageKind kind) => (int)kind < m_Stores.Length ? m_Stores[(int)kind] : null;

        /// <summary>
        /// What a store holds, kilograms: a drawn one by its area, a silo or tank by its size (<paramref name="size"/>, its
        /// tonnes or cubic metres, one of <see cref="StorageRule.Steps"/>). A container stack holds more under a gantry
        /// than behind reach stackers (<paramref name="servedBy"/>), and beside a container platform nothing: that keeps
        /// its boxes on itself. A tank's <paramref name="product"/> gives its weight.
        /// </summary>
        public long StorageKg(FreightStorageKind kind, float areaM2, int size, LoadingPlaceKind servedBy, TankProduct product = TankProduct.None)
        {
            StorageRule r = Of(kind);
            if (r == null) return 0;
            double area = Math.Max(0f, areaM2);
            switch (kind)
            {
                case FreightStorageKind.ContainerStack:
                    if (servedBy == LoadingPlaceKind.ContainerPlatform) return 0;
                    return (long)Math.Round(area * (servedBy == LoadingPlaceKind.ContainerGantry ? r.KgPerSquareMetre : r.KgPerSquareMetrePad));
                case FreightStorageKind.Silo:
                    return Math.Max(0, size) * 1_000L;
                case FreightStorageKind.Tank:
                case FreightStorageKind.GasTank:
                    if (kind == FreightStorageKind.GasTank) product = TankProduct.Gas;
                    return (long)Math.Round(Math.Max(0, size) * (double)StockClasses.KgPerCubicMetre(product) * r.Fill);
                case FreightStorageKind.LorryPark:
                    return 0;
                default:
                    return (long)Math.Round(area * r.KgPerSquareMetre);
            }
        }

        /// <summary>What a parcel terminal's shed holds, kilograms.</summary>
        public long ParcelShedKg(float areaM2) => (long)Math.Round(Math.Max(0f, areaM2) * (double)ParcelKgPerSquareMetre);

        /// <summary>Bays of a lorry park.</summary>
        public int LorryBays(float areaM2)
        {
            float bay = Of(FreightStorageKind.LorryPark).BayMetres2;
            return bay <= 0f ? 0 : (int)Math.Floor(Math.Max(0f, areaM2) / bay + 1e-3f);
        }

        /// <summary>What a place itself holds beside its track: a wagon's load each position (#1363), so a terminal without stores still works slowly.</summary>
        public static long BufferKg(LoadingPlaceKind kind) => kind switch
        {
            // A trailer; half a parcel wagon's cages (a wagon's two doors are two positions).
            LoadingPlaceKind.TrailerTransfer => TrailerKg,
            LoadingPlaceKind.ParcelPlatform => ParcelWagonKg / 2,
            _ => LoadingPlaceKinds.WorksTrains(kind) ? RailFreight.KgPerWagon : 0,
        };

        /// <summary>The load of one semi-trailer, and of a parcel wagon's 60 cages.</summary>
        public const long TrailerKg = 25_000, ParcelWagonKg = 13_000;

        /// <summary>The game's own values (#1363, its research and decisions).</summary>
        public static FreightPlaceRules Default()
        {
            var r = new FreightPlaceRules();
            PlaceRule Place(LoadingPlaceKind kind, int loadTph, int unloadTph, float perPosition, float width, float minWidth, float widest, float minLength = 0f, bool straight = false)
            {
                var p = new PlaceRule
                {
                    Kind = kind, Key = LoadingPlaceKinds.Key(kind), Host = LoadingPlaceKinds.Host(kind), Enabled = LoadingPlaceKinds.Enabled(kind),
                    Direction = (loadTph > 0 ? PlaceDirection.Load : 0) | (unloadTph > 0 ? PlaceDirection.Unload : 0),
                    LoadKgPerHour = loadTph * 1_000, UnloadKgPerHour = unloadTph * 1_000, MetresPerPosition = perPosition,
                    MinLength = minLength > 0f ? minLength : perPosition, Width = Limit.AtLeast(width, minWidth), WidestWidth = widest, Straight = straight,
                };
                if (p.Direction == 0) p.Direction = PlaceDirection.Both;
                r.m_Places[(int)kind] = p;
                return p;
            }

            // Containers: 24 t a move (a 40 ft box), 25 moves an hour under a gantry, 20 by reach stacker or forklift.
            Place(LoadingPlaceKind.ContainerGantry, 600, 600, 250, 30, 22, 46);
            Place(LoadingPlaceKind.ContainerPad, 480, 480, 100, 20, 15, 60);
            Place(LoadingPlaceKind.ContainerPlatform, 480, 480, 80, 12, 9, 30);
            Place(LoadingPlaceKind.TrailerTransfer, 50, 50, 17, 16, 14, 30, straight: true);
            Place(LoadingPlaceKind.RollingRoadRamp, 0, 0, 0, 10, 4, 20, 30, straight: true);
            Place(LoadingPlaceKind.GoodsDockRail, 31, 31, 20, 20, 15, 30);
            // The apron in front of the doors, from the road; a yard for lorries slopes a little for the rain.
            Place(LoadingPlaceKind.GoodsDockRoad, 90, 90, 4, 45, 35, 80).Grade = Limit.AtMost(0.02f, 0.05f);
            // New cars at 1.4 t, one each 2 minutes.
            Place(LoadingPlaceKind.VehicleRamp, 42, 42, 0, 10, 4, 20, 10);
            Place(LoadingPlaceKind.BulkLoader, 2_000, 0, 0, 25, 15, 60, 20);
            Place(LoadingPlaceKind.BulkPit, 0, 500, 25, 10, 8, 30);
            Place(LoadingPlaceKind.RotaryDumper, 0, 2_500, 0, 30, 30, 60, 40);
            Place(LoadingPlaceKind.BulkGrab, 250, 250, 50, 15, 12, 40);
            Place(LoadingPlaceKind.TankRack, 0, 0, 18.5f, 10, 8, 20).CubicMetresPerHour = 78;
            Place(LoadingPlaceKind.GasRack, 0, 0, 18.5f, 10, 8, 20).CubicMetresPerHour = 90;
            Place(LoadingPlaceKind.TimberYard, 120, 120, 100, 20, 15, 60);
            Place(LoadingPlaceKind.SteelHall, 150, 150, 40, 30, 22, 40);
            Place(LoadingPlaceKind.LivestockRamp, 80, 80, 0, 6, 6, 20, 10);
            // The width is the platform's own.
            Place(LoadingPlaceKind.ParcelPlatform, 26, 26, 10, 6, 4, 60, 20);

            StorageRule Store(FreightStorageKind kind, float kgPerM2 = 0f)
            {
                var s = new StorageRule { Kind = kind, Key = FreightStorageKinds.Key(kind), KgPerSquareMetre = kgPerM2, Enabled = FreightStorageKinds.Enabled(kind) };
                r.m_Stores[(int)kind] = s;
                return s;
            }

            // 1 000 TEU a hectare under a gantry, 500 behind reach stackers, 12 t a TEU.
            Store(FreightStorageKind.ContainerStack, 1_200).KgPerSquareMetrePad = 600;
            Store(FreightStorageKind.Stockpile, 7_500);
            Store(FreightStorageKind.Silo).Steps = new[] { 500, 1_000, 2_500, 5_000 };
            StorageRule tank = Store(FreightStorageKind.Tank), gas = Store(FreightStorageKind.GasTank);
            tank.Steps = new[] { 1_000, 5_000, 10_000, 20_000 };
            gas.Steps = new[] { 1_000, 5_000, 10_000, 20_000 };
            tank.Fill = gas.Fill = 0.9f;
            Store(FreightStorageKind.Shed, 1_000);
            // 150 new cars of 1.4 t a hectare.
            Store(FreightStorageKind.CarPark, 21);
            Store(FreightStorageKind.LogDeck, 1_500);
            // 1.6 m² a head of 0.6 t.
            Store(FreightStorageKind.Pen, 375);
            // 80 trailers of 25 t a hectare; 80 lorries a hectare.
            Store(FreightStorageKind.TrailerPark, 200);
            Store(FreightStorageKind.LorryPark).BayMetres2 = 125;
            return r;
        }

        public FreightPlaceRules Clone()
        {
            var c = new FreightPlaceRules
            {
                DangerousZone = DangerousZone, SidingHandlingCents = SidingHandlingCents, TrailerDropSeconds = TrailerDropSeconds,
                ParcelKgPerSquareMetre = ParcelKgPerSquareMetre, ShuntSecondsGoods = ShuntSecondsGoods, ShuntSecondsParcels = ShuntSecondsParcels,
                RollingRoad = RollingRoad.Clone(), EnabledFlags = EnabledFlags,
            };
            for (int i = 0; i < m_Places.Length; i++) c.m_Places[i] = m_Places[i]?.Clone();
            for (int i = 0; i < m_Stores.Length; i++) c.m_Stores[i] = m_Stores[i]?.Clone();
            return c;
        }

        /// <summary>The kinds of store with a rule, in the tools' order.</summary>
        public static readonly FreightStorageKind[] Stores =
        {
            FreightStorageKind.ContainerStack, FreightStorageKind.Stockpile, FreightStorageKind.Silo, FreightStorageKind.Tank, FreightStorageKind.GasTank, FreightStorageKind.Shed,
            FreightStorageKind.CarPark, FreightStorageKind.LogDeck, FreightStorageKind.Pen, FreightStorageKind.TrailerPark, FreightStorageKind.LorryPark,
        };

        /// <summary>
        /// The UN classes a place or store can hold [D5], from the goods of the game: a rack's or tank's, those of the
        /// goods it takes; another's, with the dangerous goods flag only, those of every dangerous good it would accept.
        /// </summary>
        public uint ClassesOf(LoadingPlaceKind kind, PlaceFlags flags, TankProduct product, System.Collections.Generic.IReadOnlyList<GoodDef> goods)
        {
            uint classes = 0;
            PlaceRule rule = Of(kind);
            if (rule == null || goods == null) return 0;
            bool rack = kind == LoadingPlaceKind.TankRack || kind == LoadingPlaceKind.GasRack;
            if (!rack && (flags & PlaceFlags.DangerousGoods) == 0) return 0;
            foreach (GoodDef g in goods)
            {
                if (!g.IsDangerous) continue;
                // Lorries with any dangerous load but explosives board a flagged ramp.
                bool taken = kind == LoadingPlaceKind.RollingRoadRamp ? (g.UnClasses & UnClassSet.Class1) == 0 : rule.Takes(g, flags | PlaceFlags.Reefer, product);
                if (taken) classes |= g.UnClasses;
            }

            return classes;
        }

        /// <summary>As <see cref="ClassesOf(LoadingPlaceKind, PlaceFlags, TankProduct, System.Collections.Generic.IReadOnlyList{GoodDef})"/>, for a store.</summary>
        public uint ClassesOf(FreightStorageKind kind, PlaceFlags flags, TankProduct product, System.Collections.Generic.IReadOnlyList<GoodDef> goods)
        {
            uint classes = 0;
            if (goods == null) return 0;
            bool tank = kind == FreightStorageKind.Tank || kind == FreightStorageKind.GasTank;
            if (!tank && (flags & PlaceFlags.DangerousGoods) == 0) return 0;
            foreach (GoodDef g in goods)
            {
                if (!g.IsDangerous) continue;
                bool kept = kind switch
                {
                    FreightStorageKind.LorryPark => (g.UnClasses & UnClassSet.Class1) == 0,
                    FreightStorageKind.ContainerStack => g.Containerised,
                    FreightStorageKind.TrailerPark => g.Containerised,
                    _ => FreightStorageKinds.Keeps(kind, product, StockClasses.Of(g, false)),
                };
                if (kept) classes |= g.UnClasses;
            }

            return classes;
        }

        // ---- reasons ----------------------------------------------------------------

        // TRANSLATORS: warning while drawing a loading place in a railway goods terminal: it is narrow.
        public static readonly string NarrowerThanPreferred = Translations.Mark("Narrower than this kind of place should be");
        // TRANSLATORS: why a loading place in a railway goods terminal cannot be drawn: it is not wide enough.
        public static readonly string TooNarrow = Translations.Mark("Too narrow for this kind of place");
        // TRANSLATORS: why a loading place in a railway goods terminal cannot be drawn: it is too wide.
        public static readonly string TooWide = Translations.Mark("Too wide for this kind of place");
        // TRANSLATORS: why a loading place in a railway goods terminal cannot be drawn: it is not long enough.
        public static readonly string TooShort = Translations.Mark("Too short for this kind of place");
        // TRANSLATORS: why a loading place in a railway goods terminal cannot be drawn there: its track must be straight.
        public static readonly string NeedsStraight = Translations.Mark("This kind of place needs straight track");
        // TRANSLATORS: warning while drawing a place in a railway goods terminal: something there stands close to dangerous goods.
        public static readonly string NearDanger = Translations.Mark("Close to dangerous goods");
        // TRANSLATORS: why something cannot be built there: dangerous goods are loaded or stored too near.
        public static readonly string TooNearDanger = Translations.Mark("Too close to dangerous goods");
        // TRANSLATORS: warning while drawing a place or tank for dangerous goods in a railway goods terminal: a building or a street stands close to it.
        public static readonly string NearOthers = Translations.Mark("Dangerous goods close to a building or a public road");
        // TRANSLATORS: why a place or tank for dangerous goods in a railway goods terminal, or an airport's fuel tanks, cannot be built there: a building or a street is too near.
        public static readonly string TooNearOthers = Translations.Mark("Dangerous goods would be too close to a building or a public road");
        // TRANSLATORS: warning while drawing a place or tank for dangerous goods in a railway goods terminal: a passenger platform is close to it.
        public static readonly string NearPlatform = Translations.Mark("Dangerous goods close to a passenger platform");
        // TRANSLATORS: why a place or tank for dangerous goods cannot be built there: a passenger platform is too near.
        public static readonly string TooNearPlatform = Translations.Mark("Dangerous goods would be too close to a passenger platform");
    }
}
