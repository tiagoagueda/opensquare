using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A kind of public transport vehicle as the transit model sees it: how
    /// many people it holds, how fast they get on and off, and what it costs
    /// to buy and run. The model itself (size, top speed, look) comes from its
    /// asset; <see cref="Capacity"/> is the asset's passenger count.
    /// </summary>
    public sealed class TransitVehicleType
    {
        public string Id;

        /// <summary>This train built to another gauge (issue #619): a copy under <paramref name="id"/>.</summary>
        internal TransitVehicleType WithGauge(string id, int gaugeMm)
        {
            var t = (TransitVehicleType)MemberwiseClone();
            t.Id = id;
            t.GaugeMm = gaugeMm;
            return t;
        }

        /// <summary>This type as if it climbed any street: finds the way a steep one closes to it (#1339).</summary>
        public TransitVehicleType OnAnySlope()
        {
            var t = (TransitVehicleType)MemberwiseClone();
            t.MaxGradientPermille = 0;
            return t;
        }

        /// <summary>English, translated when shown.</summary>
        public string Name;

        public TransitMode Mode;

        /// <summary>The model, as &lt;package id&gt;/&lt;asset id&gt;.</summary>
        public string AssetId;

        /// <summary>Seats, not counting the driver.</summary>
        public int Seats;

        /// <summary>Everyone it holds, seated and standing, at crush load (the asset's passengers).</summary>
        public int Capacity;

        /// <summary>
        /// Load at which it is still comfortable: every seat taken and about four
        /// people a square metre standing. Above it a vehicle is crowded; it
        /// keeps boarding up to <see cref="Capacity"/>.
        /// </summary>
        public int ComfortCapacity;

        /// <summary>Door channels people use at once, on the platform side: each doorway's width ÷ 650 mm, at least one (#1368, X15; <see cref="VehicleSpec.BoardingChannels"/>).</summary>
        public int DoorChannels = 2;

        /// <summary>Doorways a side (#1368): the dwell's busiest door takes its share of everyone who gets on and off.</summary>
        public int Doors = 2;

        /// <summary>How much more than an even share the busiest door takes, whose time sets the dwell (#1368): 1.2 on the road, 1.4 on rails (TCQSM, London's busiest quarter).</summary>
        public float PeakDoorShare = 1.2f;

        /// <summary>The floor at the doors, mm, kneeled where it kneels; 0 when the vehicle has no floor of its own (#1393): the steps to a platform come from it.</summary>
        public int FloorMm => Spec != null && Spec.BoardsAtPlatforms ? Math.Max(0, Spec.FloorMm - Spec.KneelMm) : 0;

        /// <summary>Whether it boards level at a stop with no platform height (the file's step_free, #1346 X18): old stops keep this answer.</summary>
        public bool StepFree => Spec != null && Spec.StepFree;

        /// <summary>Whether people may board at every door (smartcards, no fares sold at the front).</summary>
        public bool AllDoorBoarding;

        /// <summary>Seconds per person and door channel to get on, and to get off.</summary>
        public float BoardSeconds = 2.5f;
        public float AlightSeconds = 1.5f;

        /// <summary>Seconds to open and close the doors, kneel and pull out, whoever boards.</summary>
        public float DoorSeconds = 6f;

        /// <summary>Price new, euro cents.</summary>
        public long PurchaseCents;

        /// <summary>Maintenance per kilometre in service, cents (#1373: the part of <see cref="CostPerKmCents"/> that is not energy).</summary>
        public long MaintenanceCentsPerKm;

        /// <summary>Whether it runs on rail, so its diesel is the railway's price (#1373, <see cref="EnergyPrices.CentsPerUnit(EnergySource, bool)"/>).</summary>
        public bool RailEnergy;

        /// <summary>
        /// Energy a kilometre costs now, cents (#1373): its spec's figure per kilometre (per car, added up over a train's cars) at the
        /// ruleset's price, so a ruleset's prices reach vehicles made before it was read.
        /// </summary>
        public long EnergyCentsPerKm => Spec == null ? 0 : (long)Math.Round(Spec.PrimaryPerKm * EnergyPrices.CentsPerUnit(Spec.Primary, RailEnergy));

        /// <summary>Running cost per kilometre in service (energy and maintenance), cents.</summary>
        public long CostPerKmCents => MaintenanceCentsPerKm + EnergyCentsPerKm;

        /// <summary>Running cost per hour in service (crew with their overheads), cents.</summary>
        public long CostPerHourCents;

        /// <summary>Fixed cost per vehicle a year whether it runs or not: the price spread over its working life, yearly maintenance, insurance and inspection. Cents.</summary>
        public long CostPerYearCents;

        /// <summary>Length over the bumpers, metres: the lane space it takes and the stop length it needs.</summary>
        public float LengthMetres = 12f;

        /// <summary>Top speed, km/h, and comfortable acceleration, m/s².</summary>
        public float MaxSpeedKmh = 80f;
        public float AccelerationMs2 = 1f;

        /// <summary>What it runs on, and how far a full charge or tank takes it (0: not limited, as under wires).</summary>
        public EnergySource Energy;
        public float RangeKm;

        /// <summary>Exhaust CO₂ per kilometre, grams (0 for electric vehicles).</summary>
        public float Co2GramsPerKm;

        /// <summary>Whether it runs on electricity, from a battery or wires.</summary>
        public bool IsElectric => Energy == EnergySource.Battery || Energy == EnergySource.OverheadWire || Energy == EnergySource.ThirdRail;

        /// <summary>Whether it carries its energy and must recharge or refuel (a battery bus does; a tram under wires does not).</summary>
        public bool RangeLimited => RangeKm > 0 && !VehicleSpec.IsFromInfrastructure(Energy);

        /// <summary>Rail vehicles: the track gauge it runs on, millimetres, 0 for a guided tram's central rail (#1307); <see cref="TrackGauges.Unset"/> for road vehicles, and for trains the rules' gauge for their kind.</summary>
        public int GaugeMm = TrackGauges.Unset;

        /// <summary>Trains: the other gauge a variable-gauge train runs on, after passing a gauge changer; 0 for one gauge only.</summary>
        public int SecondGaugeMm;

        /// <summary>Trains: what else it runs on (a bi-mode train's diesel engine, a metro's pantograph beside its shoes); None for one source.</summary>
        public EnergySource SecondEnergy;

        /// <summary>
        /// Electric trains: the power systems it takes from wire or third rail
        /// (25 kV 50 Hz AC, 3 kV DC...), its spec's (its pack's <c>power_systems</c>,
        /// #932, #823); several for a dual- or multi-system train. Empty when the
        /// pack does not say: then it takes any (<see cref="TrainRoutes.SystemFits"/>).
        /// </summary>
        public PowerSystem[] PowerSystems => Spec?.PowerSystems ?? Array.Empty<PowerSystem>();

        /// <summary>
        /// Trains: whether it runs on rubber tyres (its spec's <c>running_gear</c>,
        /// issue #1189), so it keeps to track equipped for them (<see cref="TrainRoutes.CanRun"/>).
        /// Read from the spec, as coupled units share it.
        /// </summary>
        public bool RubberTyred => Spec != null && Spec.RunningGear == RunningGear.RubberTyred;

        /// <summary>
        /// Trams: whether it is a guided tram on a central rail (its spec's <c>running_gear =
        /// "central_rail"</c>, issue #1261): its <see cref="GaugeMm"/> is then <see cref="OpenSquare.Core.Rail.CentralRail.GaugeMm"/>,
        /// so it keeps to tram track with a central rail and nothing on steel wheels runs there
        /// (<see cref="Traction.TramTrackFits"/>).
        /// </summary>
        public bool CentralRail => Spec != null && Spec.RunningGear == RunningGear.CentralRail;

        /// <summary>Trains: a maglev for a trough guideway (<see cref="RunningGear.Trough"/>, issue #1178), so it keeps to maglev track laid as a trough (<see cref="TrainRoutes.CanRun"/>).</summary>
        public bool Trough => Spec != null && Spec.RunningGear == RunningGear.Trough;

        /// <summary>Trains: cars coupled together; <see cref="LengthMetres"/> is the whole train's, <see cref="CarMetres"/> one car's.</summary>
        public int Cars = 1;

        /// <summary>Freight trains: kilograms of goods it carries when full (#919, <see cref="FreightTrains.CargoKg"/>); 0 for anything else.</summary>
        public long CargoKg;

        /// <summary>Freight trains: what its wagons carry (<c>cargo_kind</c>) and each one's payload, kilograms (#919: how long a yard takes to work it).</summary>
        public string CargoKind = string.Empty;
        public long WagonKg;

        /// <summary>
        /// Freight trains with wagons of several classes (#1364, <see cref="FreightTrains.MakeMixed"/>): each class's wagons, from
        /// behind the locomotive as the train leaves its yard; null for a train of one class. <see cref="MiddleAssetId"/> and
        /// <see cref="CargoKind"/> are then the first group's, <see cref="WagonKg"/> the mean.
        /// </summary>
        public Freight.WagonGroup[] WagonGroups;

        /// <summary>Trains: the model of the cars between the end cars, when they differ (a high-speed train's coaches); null for all alike.</summary>
        public string MiddleAssetId;

        /// <summary>Trains: how many cars at the ends are of <see cref="AssetId"/>: two for a multiple unit or a trainset with a power car each end, one for a locomotive hauling coaches.</summary>
        public int EndCars = 2;

        /// <summary>
        /// Trains: how many whole trainsets run coupled as one train (issue #209;
        /// two high-speed units for a 400 m train), 1 for one. <see cref="Cars"/>
        /// counts every car of them all, <see cref="EndCars"/> the end cars of
        /// each unit. See <see cref="TransitVehicleCatalog.Coupled"/>.
        /// </summary>
        public int Units = 1;

        /// <summary>
        /// Coupled trains: the id of the unit it is made of (<see cref="TransitVehicleCatalog.Coupled"/>,
        /// #933), without any gauge; null for a train of one unit and anything else.
        /// </summary>
        public string UnitId;

        /// <summary>
        /// A formation of units of different models (#933, <see cref="TransitVehicleCatalog.Formation"/>):
        /// each unit's id, front to back, at no gauge of its own; null for any other train.
        /// </summary>
        public string[] UnitIds;

        /// <summary>Cars of one of the coupled units (all of them for a train of one unit).</summary>
        public int CarsPerUnit => Math.Max(1, Cars / Math.Max(1, Units));

        /// <summary>Length of one car, metres.</summary>
        public float CarMetres => LengthMetres / Math.Max(1, Cars);

        /// <summary>Rail vehicles: whether it has a cab at each end, so it can change ends at a crossover and go back (trains, most trams); a single-ended tram turns on a loop. False for road vehicles.</summary>
        public bool DoubleEnded;

        /// <summary>Steepest slope it climbs, rise per thousand (the spec's percent times ten); 0 when not given.</summary>
        public int MaxGradientPermille;

        /// <summary>
        /// Rail vehicles: the tightest curve it takes, metres (its spec's <c>min_curve_radius_m</c>, #1258);
        /// 0 when not given, and then no corner is too tight for it.
        /// </summary>
        public float MinCurveRadiusMetres => Spec != null && Spec.MinCurveRadiusMetres > 0 ? (float)Spec.MinCurveRadiusMetres : 0f;

        /// <summary>Trains: drawn by a rack-only locomotive (#427), so it keeps to rack track (<see cref="TrainRoutes.CanRun"/>).</summary>
        public bool RackOnly;

        /// <summary>Trains: its locomotive stays at the downhill end, pushing the coaches up (#427, <see cref="RackTrains"/>).</summary>
        public bool PushesUphill;

        /// <summary>Trains: a locomotive working push-pull, with a driving trailer at the far end, so it reverses at a terminus instead of running round (<see cref="RunRound"/>).</summary>
        public bool PushPull;

        /// <summary>Whether it takes power from overhead wire (trams, trolleybuses).</summary>
        public bool UsesWire;

        /// <summary>Whether it takes power from a third rail (metros, third-rail trains, #1373).</summary>
        public bool UsesThirdRail;

        /// <summary>Whether its line draws power from the city's grid through its depot: overhead wire or third rail (#1373).</summary>
        public bool DrawsFromGrid => UsesWire || UsesThirdRail;

        /// <summary>Whether it cannot run without the wire: everything on wires but a trolleybus with a traction battery.</summary>
        public bool NeedsWire;

        /// <summary>How far it runs off the wire on its battery, metres (a dual-mode trolleybus); 0 when it cannot.</summary>
        public int BatteryRangeMetres;

        /// <summary>Energy per kilometre from the wire, watt-hours; 0 when it does not use wires.</summary>
        public long WireWhPerKm;

        /// <summary>
        /// Whether it drives itself (issue #423): a road vehicle whose model has no crew
        /// (<c>crew = 0</c>), as an autonomous shuttle or bus. It costs remote supervision
        /// an hour instead of a driver (<see cref="TransitVehicleCatalog.RemoteSupervisionCentsPerHour"/>),
        /// and is offered only where the rules let self-driving vehicles run (<see cref="AutonomousPolicy"/>).
        /// </summary>
        public bool Autonomous;

        /// <summary>
        /// What an hour in service costs now (issue #423): <see cref="CostPerHourCents"/>,
        /// but a self-driving vehicle pays a safety operator's wage (a driver's) while the
        /// rules require one aboard (<see cref="AutonomousPolicy.CityPermit"/>).
        /// </summary>
        public long HourCostCents => Autonomous && AutonomousPolicy.CityPermit == AutonomousPermit.SafetyOperator
            ? TransitVehicleCatalog.CrewCentsPerHour
            : CostPerHourCents;

        /// <summary>Channels people get on through: all of them with all-door boarding, else the front door's.</summary>
        public int BoardingChannels => AllDoorBoarding ? Math.Max(1, DoorChannels) : Math.Min(2, Math.Max(1, DoorChannels));

        /// <summary>
        /// The spec it was made from (price, life, maintenance; for a whole train
        /// the consist's), for the fleet's ageing (<see cref="FleetEconomics"/>).
        /// A property, not a field: the pack test compares the fields only.
        /// </summary>
        public VehicleSpec Spec { get; set; }
    }

    /// <summary>
    /// What energy costs an operator, cents per unit (litre, kWh or kg): one price for each kind, from the ruleset's
    /// <c>road_costs.energy</c> (#1373, <see cref="Roads.RoadCostRules"/>): electricity for batteries, wires and third rails alike,
    /// diesel for rail and for road; the rest European fleet prices of 2024 without VAT.
    /// </summary>
    public static class EnergyPrices
    {
        /// <summary>Electricity a vehicle, station or depot draws, cents a kWh: the ruleset's one traction price.</summary>
        public static long ElectricityCentsPerKwh => Roads.RoadCostRules.Current.TractionElectricityCentsPerKwh;

        /// <summary>A unit of <paramref name="source"/> for a road vehicle (a ship, aircraft or anything not on rail).</summary>
        public static long CentsPerUnit(EnergySource source) => CentsPerUnit(source, false);

        /// <summary>A unit of <paramref name="source"/>, for a rail vehicle when <paramref name="rail"/> (its diesel is cheaper).</summary>
        public static long CentsPerUnit(EnergySource source, bool rail) => source switch
        {
            EnergySource.Diesel => rail ? Roads.RoadCostRules.Current.RailDieselCentsPerLitre : Roads.RoadCostRules.Current.RoadDieselCentsPerLitre,
            EnergySource.Petrol => 170,
            EnergySource.Lpg => 90,
            EnergySource.Cng => 120,
            EnergySource.Lng => 110,
            EnergySource.Hydrogen => 1_000,
            EnergySource.Battery or EnergySource.OverheadWire or EnergySource.ThirdRail => ElectricityCentsPerKwh,
            EnergySource.Kerosene => 80,
            EnergySource.FuelOil => 70,
            _ => 0,
        };
    }

    /// <summary>
    /// The transit vehicles lines can choose from. The base game's are one
    /// for each model in core.europe-vehicles that carries passengers on a
    /// line, kept here so the model works without packages (tests, tools);
    /// every number comes from the model's asset (see docs/ASSETS.md,
    /// "Vehicles") through <see cref="FromAsset"/>, the same way a modded
    /// vehicle's does, and a test keeps this table equal to the pack. Vehicles
    /// of other packages (mods) with a transit role join through
    /// <see cref="Refresh"/>. On top of the spec: double doors are two channels
    /// (a single door one), people get off in 60 % of the time they take to get
    /// on (TCRP Report 165), comfort is every seat and two thirds of the
    /// standing room, a driver costs €28 an hour with overheads, and insurance
    /// and inspection €3 000 a year.
    /// </summary>
    public static partial class TransitVehicleCatalog
    {
        public const string VehiclesPack = "core.europe-vehicles";

        public const long CrewCentsPerHour = 2_800;
        public const long InsuranceCentsPerYear = 300_000;

        /// <summary>A self-driving vehicle's share of a remote supervisor an hour (one watches about five), cents (issue #423).</summary>
        public const long RemoteSupervisionCentsPerHour = CrewCentsPerHour / 5;

        /// <summary>The longest id a line can store (a 32-byte fixed string).</summary>
        public const int MaxIdBytes = 29;

        /// <summary>The base game's, in the order lines offer them.</summary>
        public static readonly IReadOnlyList<TransitVehicleType> BaseTypes = new List<TransitVehicleType>
        {
            // No lengths in the names (#776): the lines panel shows them in the player's units.
            Base("bus.city", Translations.Mark("City bus"), "bus", "city-bus", 12.05, 80, Grade(Spec(30, 60, 3, 2.0, 1.3, 280_000, 15, 0.35, 3_000, EnergySource.Diesel, 0.42, 500, 1_110), 15)),
            Base("bus.midi", Translations.Mark("Electric midibus"), "bus","electric-midibus", 8.55, 70, Grade(Spec(20, 35, 2, 2.5, 1.3, 380_000, 12, 0.18, 2_500, EnergySource.Battery, 0.65, 250, 0), 16)),
            Base("bus.mini", Translations.Mark("Electric minibus"), "bus", "electric-minibus", 7.02, 90, Grade(Spec(14, 8, 1, 4.0, 1.5, 150_000, 8, 0.1, 1_500, EnergySource.Battery, 0.35, 200, 0), 18)),
            Base("bus.articulated", Translations.Mark("Articulated bus"), "bus", "articulated-bus", 18.05, 80, Grade(Spec(45, 95, 4, 2.0, 1.2, 480_000, 15, 0.45, 4_000, EnergySource.Diesel, 0.55, 550, 1_460), 14)),
            // The articulated trolleybus first: the high-capacity trolleybus new lines get (#429).
            Base("trolleybus.articulated", Translations.Mark("Articulated trolleybus"), "trolleybus", "articulated-trolleybus", 18.05, 70, Battery(Grade(Spec(45, 100, 4, 2.0, 1.4, 1_100_000, 20, 0.4, 4_000, EnergySource.OverheadWire, 2.4, 0, 0), 15), 2.6, 20)),
            // High capacity (#421): a 24 m double-articulated bus for bus rapid transit.
            Base("bus.biarticulated", Translations.Mark("Bi-articulated bus"), "bus", "biarticulated-bus", 24.05, 70, Grade(Spec(50, 140, 5, 2.0, 1.1, 750_000, 15, 0.6, 6_000, EnergySource.Diesel, 0.6, 550, 1_600), 12)),
            // Self-driving (#423): no driver, so remote supervision instead of a wage.
            Base("bus.autonomous", Translations.Mark("Autonomous shuttle"), "bus", "autonomous-shuttle", 6.04, 40, Driverless(Grade(Spec(8, 7, 1, 3.0, 1.0, 350_000, 8, 0.25, 8_000, EnergySource.Battery, 0.25, 120, 0), 12))),
            Base("trolleybus.standard", Translations.Mark("Trolleybus"), "trolleybus", "trolleybus", 12.05, 70, Battery(Grade(Spec(30, 60, 3, 2.0, 1.5, 750_000, 20, 0.3, 3_000, EnergySource.OverheadWire, 1.8, 0, 0), 16), 2.0, 20)),
            Base("coach.standard", Translations.Mark("Coach"), "coach", "coach", 13.01, 100, Grade(Spec(53, 0, 2, 4.0, 1.0, 350_000, 15, 0.2, 4_000, EnergySource.Diesel, 0.3, 1_500, 790), 18)),
            // Coaches are seated only: 80 seats on two decks is their ceiling, below a high-capacity bus (#431).
            Base("coach.doubledeck", Translations.Mark("Double-deck coach"), "coach", "double-deck-coach", 13.81, 100, Grade(Spec(80, 0, 2, 4.0, 0.9, 480_000, 15, 0.26, 5_000, EnergySource.Diesel, 0.34, 1_400, 900), 16)),
            // TRANSLATORS: A name or label in the transit vehicle catalog. Short text: keep the translation short too
            Base("tram.lowfloor", Translations.Mark("Low-floor tram"), "tram", "tram", 30.0, 70, Curve(Rail(Spec(60, 140, 5, 1.5, 1.3, 3_200_000, 30, 1.2, 25_000, EnergySource.OverheadWire, 3.5, 0, 0), 1435, 8), 18)),
            Base("tram.heritage", Translations.Mark("Heritage tram"), "tram", "heritage-tram", 9.3, 40, Curve(Rail(Spec(22, 28, 2, 3.5, 1.0, 900_000, 60, 2.0, 30_000, EnergySource.OverheadWire, 1.5, 0, 0), 1435, 9), 15)),
            Base("tram.hill", Translations.Mark("Hill tram, metre gauge"), "tram", "hill-tram", 8.7, 35, Curve(Rail(Spec(20, 38, 2, 3.5, 1.0, 950_000, 60, 2.2, 32_000, EnergySource.OverheadWire, 1.6, 0, 0), 1000, 13.5), 11)),
            Base("tram.streetcar", Translations.Mark("Heritage streetcar"), "tram", "heritage-streetcar", 14.5, 50, Curve(Rail(Spec(52, 40, 2, 3.0, 1.0, 1_500_000, 60, 2.5, 40_000, EnergySource.OverheadWire, 2.2, 0, 0), 1435, 7), 15)),
            // Trains: a whole consist; gauge Unset runs on the rules' gauge for the kind of line.
            Train("metro.4car", Translations.Mark("Metro train, 4 cars"), "metro", "metro-car", null, 4, 72, 90, Rail(Spec(160, 440, 12, 1.0, 1.1, 8_000_000, 35, 2.4, 80_000, EnergySource.ThirdRail, 11, 0, 0), 1435, 4)),
            Train("commuter.emu4", Translations.Mark("Electric commuter train, 4 cars"), "commuter", "commuter-train-car", null, 4, 100, 160, Rail(Spec(320, 400, 8, 1.5, 1.0, 12_000_000, 35, 3.2, 100_000, EnergySource.OverheadWire, 14, 0, 0), TrackGauges.Unset, 3.5)),
            Train("regional.dmu2", Translations.Mark("Diesel regional train, 2 cars"), "commuter", "commuter-train-car", null, 2, 50, 120, Rail(Spec(160, 200, 4, 2.0, 0.8, 5_500_000, 35, 2.24, 70_000, EnergySource.Diesel, 1.0, 1_000, 2_650), TrackGauges.Unset, 3)),
            Hauled(Train("intercity.loco", Translations.Mark("Intercity train, locomotive and 6 coaches"), "intercity", "electric-locomotive", "high-speed-coach", 7, 175, 200, Rail(Spec(360, 0, 6, 3.0, 0.5, 20_000_000, 40, 2.68, 130_000, EnergySource.OverheadWire, 15, 0, 0), TrackGauges.Unset, 2.5))),
            HighSpeed8(),
            Variable(Train("highspeed.variable", Translations.Mark("Variable-gauge high-speed train, 8 cars"), "high_speed", "high-speed-power-car", "high-speed-coach", 8, 200, 250, Rail(Spec(360, 0, 6, 3.0, 0.5, 36_000_000, 30, 3.48, 150_000, EnergySource.OverheadWire, 26, 0, 0), 1435, 3)), 1668),
            // Two of the 8-car sets coupled (#209): a 400 m train for the busiest high-speed services, calling only at 400 m platforms.
            Coupled(HighSpeed8(),
                2, "highspeed.8car.x2", Translations.Mark("High-speed train, two 8-car units")),
        };

        static List<TransitVehicleType> s_All = new List<TransitVehicleType>(BaseTypes);
        static AssetCatalog s_RefreshedFor;

        /// <summary>Every vehicle a line can choose: the base game's, then those of other packages.</summary>
        public static IReadOnlyList<TransitVehicleType> Types => s_All;

        public static TransitVehicleType Type(string id)
        {
            foreach (TransitVehicleType t in s_All)
            {
                if (t.Id == id) return t;
            }

            // A coach once offered as a train of its own: a line saved with it, alone or several coupled, runs the train it is now part of (#1574).
            if (id != null && s_NowInTrain.TryGetValue(id.IndexOf(UnitsMark) is int coupledAt && coupledAt > 0 ? id.Substring(0, coupledAt) : id, out string train)) return Type(train);
            // The freight train (#207) runs only the freight services, so lines are never offered it.
            if (id != null && id.StartsWith(RailFreight.TypeId, StringComparison.Ordinal)) return RailFreight.Find(id);
            // A freight yard's own train (#919), made when its service was built.
            if (id != null && id.StartsWith(FreightTrains.IdPrefix, StringComparison.Ordinal)) return FreightTrains.Find(id);
            if (id != null && s_Coupled.TryGetValue(id, out TransitVehicleType made)) return made;
            // Units of different models coupled (#933): found again among the formations the catalog's units make.
            if (id != null && id.Length > 1 && id[0] == MixMark && id.IndexOf('@') < 0)
            {
                if (s_MixMisses.Contains(id)) return null;
                TransitVehicleType mixed = FindMixed(id);
                if (mixed == null) s_MixMisses.Add(id);
                return mixed;
            }

            // Units of one model coupled (#933): the unit's id, '*' and how many, before any gauge.
            int star = id?.LastIndexOf(UnitsMark) ?? -1;
            if (star > 0 && int.TryParse(id.Substring(star + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int units))
            {
                TransitVehicleType coupled = WithUnits(Type(id.Substring(0, star)), units);
                return coupled != null && coupled.Id == id ? coupled : null;
            }

            int at = id?.LastIndexOf('@') ?? -1;
            return at > 0 && int.TryParse(id.Substring(at + 1), out int gauge) ? AtGauge(Type(id.Substring(0, at)), gauge) : null;
        }

        /// <summary>Coaches that were offered as trains without a locomotive, by the id older saves have, and the train that carries them now (#1574).</summary>
        static readonly Dictionary<string, string> s_NowInTrain = new Dictionary<string, string> { ["me-sleeper-coach"] = "me-intercity-loco" };

        /// <summary>
        /// Most units of one model a line runs coupled as one train (#933),
        /// whatever more the model allows (<see cref="VehicleSpec.MaxUnits"/>):
        /// real multiple working seldom goes beyond three or four.
        /// </summary>
        public const int MaxCoupledUnits = 4;

        /// <summary>Between a unit's id and how many of it run coupled, in a coupled train's id ("pt-double-deck-emu*2").</summary>
        public const char UnitsMark = '*';

        /// <summary>Coupled trains made so far (<see cref="WithUnits"/>), by id: one object each, so a line's vehicles share it.</summary>
        static readonly Dictionary<string, TransitVehicleType> s_Coupled = new Dictionary<string, TransitVehicleType>();

        /// <summary>Formation ids no formation of the catalog's units has (a pack gone), so each is searched for once.</summary>
        static readonly HashSet<string> s_MixMisses = new HashSet<string>();

        /// <summary>An id without its gauge ("x@1668" is "x").</summary>
        static string WithoutGauge(string id)
        {
            int at = id.LastIndexOf('@');
            return at > 0 ? id.Substring(0, at) : id;
        }

        /// <summary>
        /// The unit a train is made of (#933): for coupled units one of them, at
        /// the train's gauge; the type itself for anything else.
        /// </summary>
        public static TransitVehicleType UnitOf(TransitVehicleType type)
        {
            if (type?.UnitId == null) return type;
            TransitVehicleType unit = Type(type.UnitId);
            if (unit == null) return type;
            return type.Id.IndexOf('@') >= 0 ? AtGauge(unit, type.GaugeMm) ?? unit : unit;
        }

        /// <summary>How many units run coupled in a train of this type (#933): 1 for one, and for anything but a train.</summary>
        public static int UnitsOf(TransitVehicleType type)
        {
            TransitVehicleType unit = UnitOf(type);
            return unit == null || unit == type ? 1 : Math.Max(1, type.Units / Math.Max(1, unit.Units));
        }

        /// <summary>
        /// The most units of the train's model a line may run coupled (#933): its
        /// model's <c>max_units</c>, or a coupled train the base table has of it
        /// (two high-speed sets), at most <see cref="MaxCoupledUnits"/>; 1 for a
        /// train that never couples and anything but a train.
        /// </summary>
        public static int MaxUnits(TransitVehicleType type)
        {
            TransitVehicleType unit = UnitOf(type);
            if (unit == null || TrainRoutes.KindOf(unit.Mode) == null) return 1;
            string bare = WithoutGauge(unit.Id);
            int most = Math.Max(1, unit.Spec?.MaxUnits ?? 1);
            foreach (TransitVehicleType t in s_All)
            {
                if (t.UnitId == bare) most = Math.Max(most, t.Units / Math.Max(1, unit.Units));
            }

            return Math.Min(most, MaxCoupledUnits);
        }

        /// <summary>
        /// The train of <paramref name="units"/> units of <paramref name="type"/>'s
        /// model coupled as one (#933), at its gauge: a coupled train the base
        /// table has (highspeed.8car.x2), else one made by <see cref="Coupled"/>
        /// under the unit's id with <see cref="UnitsMark"/> and the count, its
        /// name the unit's. The unit itself for 1; null for more than
        /// <see cref="MaxUnits"/>, for units whose couplers do not match
        /// (<see cref="Couplers.CanCouple(string, VehicleSpec, string, VehicleSpec)"/>),
        /// and when the id would not fit a line's save.
        /// </summary>
        public static TransitVehicleType WithUnits(TransitVehicleType type, int units)
        {
            TransitVehicleType unit = UnitOf(type);
            if (unit == null || units < 1 || units > MaxUnits(unit)) return null;
            if (units == 1) return unit;
            int gauge = unit.Id.IndexOf('@') >= 0 ? unit.GaugeMm : TrackGauges.Unset;
            TransitVehicleType bare = TrackGauges.IsSet(gauge) ? Type(WithoutGauge(unit.Id)) : unit;
            if (bare == null || !Couplers.CanCouple(bare.AssetId, bare.Spec, bare.AssetId, bare.Spec)) return null;
            TransitVehicleType coupled = null;
            foreach (TransitVehicleType t in s_All)
            {
                if (t.UnitId == bare.Id && t.Units == units * Math.Max(1, bare.Units))
                {
                    coupled = t;
                    break;
                }
            }

            if (coupled == null)
            {
                string id = bare.Id + UnitsMark + units.ToString(CultureInfo.InvariantCulture);
                if (System.Text.Encoding.UTF8.GetByteCount(id) > MaxIdBytes) return null;
                if (!s_Coupled.TryGetValue(id, out coupled) || coupled.AssetId != bare.AssetId)
                {
                    s_Coupled[id] = coupled = Coupled(bare, units, id, bare.Name);
                }
            }

            return TrackGauges.IsSet(gauge) ? AtGauge(coupled, gauge) : coupled;
        }

        /// <summary>Gauge variants made so far, by id: one object each, so a line's vehicles share it.</summary>
        static readonly Dictionary<string, TransitVehicleType> s_Gauged = new Dictionary<string, TransitVehicleType>();

        /// <summary>
        /// A train built to another gauge (issue #619): a train with no gauge
        /// of its own (<see cref="TransitVehicleType.GaugeMm"/> unset, the rules'
        /// gauge for its kind) comes in every gauge its kind of track is laid
        /// to (<see cref="RailRules.GaugesOf"/>), as Iberian-gauge commuter
        /// trains are built like standard-gauge ones. A train with a gauge of
        /// its own is regauged by a change of bogies (#1151) to a broad gauge
        /// with a loading gauge of its own that its body fits (<see cref="RailRules.Regauges"/>:
        /// standard-gauge stock for Russian and Indian lines); a tram is also built to the
        /// tram gauges near its own (#1277, <see cref="TramGaugeRules.BuiltTo"/>). Its id is the train's
        /// with "@" and the gauge. The train itself for its own gauge, and null
        /// for a gauge it is not built to (a road vehicle, a gauge its kind is
        /// never laid to, a train of its own gauge that is not regauged to it).
        /// </summary>
        public static TransitVehicleType AtGauge(TransitVehicleType type, int gaugeMm)
        {
            RailKind? kind = TrackKindOf(type);
            if (kind == null) return null;
            RailRules rules = RailRules.Current;
            if (gaugeMm == TrainRoutes.GaugeOf(type, rules)) return type;
            if (!rules.GaugesOf(kind.Value).Contains(gaugeMm)) return null;
            if (TrackGauges.IsSet(type.GaugeMm) && !Regauged(type, gaugeMm, rules)) return null;
            string id = type.Id + "@" + gaugeMm;
            if (System.Text.Encoding.UTF8.GetByteCount(id) > MaxIdBytes) return null;
            if (!s_Gauged.TryGetValue(id, out TransitVehicleType t) || t.AssetId != type.AssetId)
            {
                s_Gauged[id] = t = type.WithGauge(id, gaugeMm);
            }

            return t;
        }

        /// <summary>The kind of track whose gauges a vehicle is built to: a train's kind of line, light rail for a tram on street track (#1277), null for a road vehicle.</summary>
        static RailKind? TrackKindOf(TransitVehicleType type) =>
            type == null ? null : TrainRoutes.KindOf(type.Mode) ?? (TransitSystems.Of(type.Mode).StreetTrack ? RailKind.LightRail : (RailKind?)null);

        /// <summary>
        /// Whether a train of a gauge of its own is regauged to <paramref name="gaugeMm"/> (#1151): one
        /// gauge only (a variable-gauge train keeps its two), and its cars' bodies fit the loading gauge
        /// there (the widest and tallest of its models; a model not loaded fits).
        /// </summary>
        static bool Regauged(TransitVehicleType type, int gaugeMm, RailRules rules)
        {
            if (type.SecondGaugeMm > 0) return false;
            if (type.CentralRail || OpenSquare.Core.Rail.CentralRail.Is(type.GaugeMm)) return false; // a guided tram has no bogies to change (#1261)
            if (TrackKindOf(type) == RailKind.LightRail && TramGaugeRules.BuiltTo(rules, type.GaugeMm, gaugeMm)) return true; // #1277
            BodySize(type, out double width, out double height);
            return rules.Regauges(type.GaugeMm, gaugeMm, width, height);
        }

        /// <summary>
        /// The widest and tallest of a vehicle's models in metres (0 when none is loaded): its cars' bodies, its middle
        /// cars' and, for a formation of different units (#933), each unit's.
        /// </summary>
        public static void BodySize(TransitVehicleType type, out double width, out double height)
        {
            width = 0;
            height = 0;
            if (type == null) return;
            if (type.UnitIds != null)
            {
                foreach (string unit in type.UnitIds)
                {
                    TransitVehicleType u = Type(unit);
                    if (u == null || u == type) continue;
                    BodySize(u, out double w, out double h);
                    width = Math.Max(width, w);
                    height = Math.Max(height, h);
                }
            }

            foreach (string assetId in new[] { type.AssetId, type.MiddleAssetId })
            {
                AssetDefinition d = string.IsNullOrEmpty(assetId) ? null : AssetCatalog.Current?.Find(assetId)?.Definition;
                if (d == null) continue;
                width = Math.Max(width, d.WidthMetres);
                height = Math.Max(height, d.HeightMetres);
            }
        }

        /// <summary>
        /// Why a train's body does not fit the loading gauge of the track it runs on (#966, #1151), null when it
        /// does: the width or height of its models against the loading gauge of its own gauge's family in the rules
        /// (<see cref="RailRules.FitsLoadingGauge"/>; Britain's is narrower than North America's). Nothing is
        /// refused where the rules give the gauge no loading gauge, for a model not loaded, a guided tram, or a
        /// tram on street track, whose profile is the street's.
        /// </summary>
        public static string LoadingGaugeRefusal(TransitVehicleType type, RailRules rules = null)
        {
            if (type == null || TrainRoutes.KindOf(type.Mode) == null || type.CentralRail) return null;
            rules ??= RailRules.Current;
            int gauge = TrainRoutes.GaugeOf(type, rules);
            if (OpenSquare.Core.Rail.CentralRail.Is(gauge)) return null;
            BodySize(type, out double width, out double height);
            if (rules.FitsLoadingGauge(gauge, width, height, out LoadingGauge limit)) return null;
            // TRANSLATORS: Why a train cannot run on a line (#966). {0} and {1} are the train's width and height; {2} and {3} the widest and tallest the track's loading gauge takes (lengths with their units)
            return Translations.T("Too big for this track's loading gauge: the body is {0} wide and {1} tall, the track takes {2} by {3}.",
                DisplayUnits.Length(width), DisplayUnits.Length(height), DisplayUnits.Length(limit.Width), DisplayUnits.Length(limit.Height));
        }

        /// <summary>A train and its builds to the other gauges of its kind's track (<see cref="AtGauge"/>), its own gauge first.</summary>
        public static IEnumerable<TransitVehicleType> AtEveryGauge(TransitVehicleType type)
        {
            if (type == null) yield break;
            yield return type;
            RailKind? kind = TrackKindOf(type);
            if (kind == null || type.SecondGaugeMm > 0) yield break;
            int own = TrainRoutes.GaugeOf(type, RailRules.Current);
            foreach (int gauge in RailRules.Current.GaugesOf(kind.Value))
            {
                if (gauge != own && AtGauge(type, gauge) is TransitVehicleType built) yield return built;
            }
        }

        /// <summary>
        /// <paramref name="type"/> as it can run where <paramref name="own"/>, a line's vehicle, does (#1315): itself
        /// when one of its gauges works with the line's, else its build to the line's gauge (<see cref="AtGauge"/>).
        /// Null when it is never built to that gauge. Itself for anything that runs on no track.
        /// </summary>
        public static TransitVehicleType ForLine(TransitVehicleType type, TransitVehicleType own)
        {
            if (type == null || own == null || TrackKindOf(type) == null || TrackKindOf(own) == null) return type;
            RailRules rules = RailRules.Current;
            int gauge = TrainRoutes.GaugeOf(own, rules);
            if (rules.GaugesWork(TrainRoutes.GaugeOf(type, rules), gauge) || (type.SecondGaugeMm > 0 && rules.GaugesWork(type.SecondGaugeMm, gauge))) return type;
            return AtGauge(type, gauge);
        }

        /// <summary>
        /// The catalog's vehicles on the same kind of way as a line's own, each as built for the line (#1315,
        /// <see cref="ForLine"/>), in the catalog's order, the line's own after them when it is not among them (units
        /// coupled, #933). A tram never built to the line's gauge is left out; a train that is not stays as it is,
        /// since track of two gauges may take it.
        /// </summary>
        public static List<TransitVehicleType> ChoicesForLine(TransitVehicleType own)
        {
            var choices = new List<TransitVehicleType>();
            if (own == null) return choices;
            Guideway guideway = TransitModes.GuidewayOf(own.Mode);
            foreach (TransitVehicleType t in s_All)
            {
                if (TransitModes.GuidewayOf(t.Mode) != guideway) continue;
                if ((TrainRoutes.KindOf(t.Mode) == null) != (TrainRoutes.KindOf(own.Mode) == null)) continue;   // a tram line never runs trains, nor a train line trams
                TransitVehicleType built = ForLine(t, own) ?? (TransitSystems.Of(t.Mode).StreetTrack ? null : t);
                if (built != null) choices.Add(built);
            }

            if (!choices.Exists(t => t.Id == own.Id)) choices.Add(own);
            return choices;
        }

        /// <summary>
        /// The builds of a vehicle to try on a line that runs <paramref name="own"/>, the likeliest first (#1315): for
        /// the line's gauge, as it is, then every other gauge, as a new line tries them. Only itself when its id names
        /// a gauge.
        /// </summary>
        public static List<TransitVehicleType> BuildsForLine(TransitVehicleType type, TransitVehicleType own)
        {
            var builds = new List<TransitVehicleType>();
            if (type == null) return builds;
            if (type.Id.IndexOf('@') < 0 && type.Id != own?.Id && ForLine(type, own) is TransitVehicleType fits) builds.Add(fits);
            if (!builds.Contains(type)) builds.Add(type);
            if (type.Id.IndexOf('@') >= 0) return builds;
            foreach (TransitVehicleType built in AtEveryGauge(type))
            {
                if (!builds.Contains(built)) builds.Add(built);
            }

            return builds;
        }

        /// <summary>The first vehicle type of a mode, the one a new line gets.</summary>
        public static TransitVehicleType DefaultFor(TransitMode mode) => s_All.FirstOrDefault(t => t.Mode == mode);

        /// <summary>The vehicles a line of <paramref name="mode"/> may run, in catalog order.</summary>
        public static List<TransitVehicleType> ChoicesFor(TransitMode mode) => s_All.Where(t => t.Mode == mode).ToList();

        /// <summary>
        /// Whether the calendar offers a vehicle type for order at a calendar
        /// millisecond: its model's dates (and its middle cars' model's) and the
        /// date rules decide (<see cref="AssetAvailability"/>). A type whose model
        /// is not loaded has no dates and is offered. Vehicles already running stay.
        /// </summary>
        public static bool Offered(TransitVehicleType type, long calendarMs, AssetCatalog catalog = null)
        {
            if (type == null) return false;
            // Self-driving vehicles (#423) only where the rules let them run.
            if (type.Autonomous && AutonomousPolicy.CityPermit == AutonomousPermit.Banned) return false;
            catalog ??= AssetCatalog.Current;
            if (catalog == null) return true;
            if (type.UnitIds != null)
            {
                // A formation of different models (#933): every unit on sale.
                foreach (string unit in type.UnitIds)
                {
                    if (!Offered(Type(unit), calendarMs, catalog)) return false;
                }

                return true;
            }

            return AssetAvailability.IsAvailable(catalog.Find(type.AssetId), calendarMs) &&
                (type.MiddleAssetId == null || AssetAvailability.IsAvailable(catalog.Find(type.MiddleAssetId), calendarMs));
        }

        /// <summary>
        /// The model an achievement locks when that is all that keeps the type
        /// from being ordered (the pickers show it greyed, saying which
        /// achievement unlocks it); null when it is offered, or withheld for
        /// another reason.
        /// </summary>
        public static string LockedAsset(TransitVehicleType type, long calendarMs, AssetCatalog catalog = null)
        {
            if (type == null || Offered(type, calendarMs, catalog)) return null;
            if (type.Autonomous && AutonomousPolicy.CityPermit == AutonomousPermit.Banned) return null;
            catalog ??= AssetCatalog.Current;
            if (catalog == null) return null;
            OpenSquare.Core.Calendar.CalendarDate today = OpenSquare.Core.Calendar.GameCalendar.ToDate(calendarMs);
            string locked = null;
            foreach (string id in new[] { type.AssetId, type.MiddleAssetId })
            {
                CatalogAsset asset = id == null ? null : catalog.Find(id);
                if (asset == null || AssetAvailability.IsAvailable(asset, today)) continue;
                if (!OpenSquare.Core.Achievements.AchievementAssetRule.HidesOnly(asset, today)) return null;
                locked = asset.FullId;
            }

            return locked;
        }

        /// <summary>The first vehicle type of a mode the calendar offers: the one a new line gets then. Null when none is offered.</summary>
        public static TransitVehicleType DefaultFor(TransitMode mode, long calendarMs, AssetCatalog catalog = null) =>
            s_All.FirstOrDefault(t => t.Mode == mode && Offered(t, calendarMs, catalog));

        /// <summary>The transit mode of a vehicle role, or null when the role carries nobody on a line.</summary>
        public static TransitMode? ModeOfRole(string role)
        {
            // The first system that takes vehicles of the role (its role_vehicles, #434): bus, trolleybus, coach, tram, metro.
            if (role == null) return null;
            foreach (TransitSystem s in TransitSystems.Current.All)
            {
                if (s.RoleVehicles && s.VehicleRole == role) return s.Mode;
            }

            return null;
        }

        /// <summary>
        /// Adds the passenger vehicles of the loaded packages that are not in
        /// the base table (a mod's bus, a second tram), by role, in the
        /// catalog's load order so every machine lists them alike. Their id is
        /// the asset id, cut to fit a line's save. Called when the catalog
        /// changes; cheap when it has not.
        /// </summary>
        public static void Refresh(AssetCatalog catalog)
        {
            if (catalog == s_RefreshedFor)
            {
                return;
            }

            s_RefreshedFor = catalog;
            s_Gauged.Clear();
            s_Coupled.Clear();
            s_MixMisses.Clear();
            FreightTrains.Clear(); // made again from the new catalog when the freight services are rebuilt (#919)
            var all = new List<TransitVehicleType>(BaseTypes);
            if (catalog != null)
            {
                var known = new HashSet<string>(BaseTypes.Select(t => t.AssetId));
                var ids = new HashSet<string>(BaseTypes.Select(t => t.Id));
                // A trainset's middle cars run inside its type, not as types of their own.
                var middles = new HashSet<string>();
                foreach (CatalogAsset a in catalog.Vehicles)
                {
                    if (a.Definition.Spec.MiddleCar.Length > 0 && a.Package != null)
                    {
                        middles.Add(AssetDefinition.FullId(a.Package.Id, a.Definition.Spec.MiddleCar));
                    }

                    // And so do the cars its formation names (#932).
                    if (a.Package != null)
                    {
                        foreach (string car in a.Definition.Spec.Formation) middles.Add(AssetDefinition.FullId(a.Package.Id, car));
                    }
                }

                foreach (CatalogAsset a in catalog.Vehicles)
                {
                    TransitMode? mode = ModeOf(a.Definition);
                    CatalogAsset middle = null;
                    if (mode != null && a.Definition.Spec.MiddleCar.Length > 0 && a.Package != null)
                    {
                        middle = catalog.Find(AssetDefinition.FullId(a.Package.Id, a.Definition.Spec.MiddleCar));
                        if (middle == null) continue; // A trainset without its coaches is no train.
                    }

                    List<AssetDefinition> formation = null;
                    if (mode != null && a.Definition.Spec.Formation.Length > 0 && a.Package != null)
                    {
                        formation = FormationOf(catalog, a);
                        if (formation == null) continue; // A unit missing one of its cars is no train.
                    }

                    int capacity = a.Definition.Spec.TrainCars > 1 ? Consist(a.Definition, middle?.Definition, formation).Passengers : a.Definition.Passengers;
                    if (mode == null || capacity <= 0 || known.Contains(a.FullId) || middles.Contains(a.FullId))
                    {
                        continue;
                    }

                    // A left-hand traffic version (city-bus-lh) is the same type drawn for the other side, not a type of its own.
                    if (a.Definition.TrafficSide == "left" && a.FullId.EndsWith("-lh", StringComparison.Ordinal) &&
                        catalog.Find(a.FullId.Substring(0, a.FullId.Length - 3)) != null)
                    {
                        continue;
                    }

                    string id = CutToBytes(a.Definition.Id, MaxIdBytes);
                    for (int n = 2; ids.Contains(id); n++)
                    {
                        string suffix = "~" + n;
                        id = CutToBytes(a.Definition.Id, MaxIdBytes - suffix.Length) + suffix;
                    }

                    ids.Add(id);
                    all.Add(a.Definition.Spec.TrainCars > 1
                        ? FromTrain(id, a.Definition.Name, mode.Value, a.FullId, a.Definition, middle?.FullId, middle?.Definition, formation)
                        : FromAsset(id, a.Definition.Name, mode.Value, a.FullId, a.Definition));
                }
            }

            s_All = all;
        }

        /// <summary>
        /// The kind of line a vehicle asset runs: the transit system its
        /// <c>system</c> names (issue #434; one the line tool offers, whose
        /// vehicles run on what this one does, else none), a rail vehicle's
        /// <c>line_kind</c> when it has one (a country pack's commuter, intercity
        /// or high-speed train), else by its role (<see cref="ModeOfRole"/>).
        /// Null for vehicles that carry nobody on a line.
        /// </summary>
        public static TransitMode? ModeOf(AssetDefinition a)
        {
            if (a == null) return null;
            if (a.Spec.SystemId.Length > 0)
            {
                TransitSystem system = TransitSystems.Find(a.Spec.SystemId);
                return system != null && system.LineTool && RunsOn(a.Mode, system.Guideway) ? system.Mode : (TransitMode?)null;
            }

            if (a.Mode == VehicleMode.Rail && a.Spec.LineKind.Length > 0 && LineKinds.TryParse(a.Spec.LineKind, out TransitMode kind) &&
                (TransitSystems.Of(kind).StreetTrack || TrainRoutes.KindOf(kind) != null))
            {
                return kind;
            }

            return ModeOfRole(AssetCatalog.RoleOf(a));
        }

        /// <summary>Whether a vehicle of this mode runs on this guideway: road vehicles on roads, rail vehicles on rails, beams and cables, boats on water.</summary>
        public static bool RunsOn(VehicleMode vehicle, Guideway guideway) => vehicle switch
        {
            VehicleMode.Road => guideway == Guideway.Road,
            VehicleMode.Rail => guideway == Guideway.Rail || guideway == Guideway.Beam || guideway == Guideway.Cable,
            VehicleMode.Water => guideway == Guideway.Water,
            _ => false,
        };

        /// <summary>
        /// The figures of a whole train of a rail asset with <c>train_cars</c>:
        /// its end cars and (of <paramref name="middle"/>, or of itself) the
        /// cars between, added up: seats, standing, doors, masses, price and
        /// maintenance, and energy and emissions per kilometre (each car's own,
        /// as its price is, #1373); acceleration and power are the powered
        /// car's, which are for its usual train (docs/ASSETS.md). One car's own
        /// spec when it is no train.
        /// </summary>
        public static VehicleSpec Consist(AssetDefinition end, AssetDefinition middle, IReadOnlyList<AssetDefinition> formation = null)
        {
            VehicleSpec e = end.Spec;
            int cars = e.TrainCars;
            if (cars <= 1) return e;
            int endCars = Math.Min(cars, e.EndCars == 1 ? 1 : 2);
            int mids = cars - endCars;
            // A unit whose cars between the ends are of several models (#932): each one's own figures.
            if (formation != null && formation.Count == mids && mids > 0) return Consist(e, endCars, formation);
            VehicleSpec m = middle?.Spec ?? e;
            VehicleSpec s = e.Clone();
            s.Seats = e.Seats * endCars + m.Seats * mids;
            s.Standing = e.Standing * endCars + m.Standing * mids;
            s.WheelchairSpaces = e.WheelchairSpaces * endCars + m.WheelchairSpaces * mids;
            s.Doors = e.Doors * endCars + m.Doors * mids;
            s.ChannelsOfTrain = e.BoardingChannels * endCars + m.BoardingChannels * mids;
            s.BoardingSeconds = Math.Max(e.BoardingSeconds, m.BoardingSeconds);
            s.EmptyMassTonnes = e.EmptyMassTonnes * endCars + m.EmptyMassTonnes * mids;
            s.GrossMassTonnes = e.GrossMassTonnes * endCars + m.GrossMassTonnes * mids;
            s.Axles = e.Axles * endCars + m.Axles * mids;
            s.PriceEuros = e.PriceEuros * endCars + m.PriceEuros * mids;
            s.MaintenanceEurosPerKm = e.MaintenanceEurosPerKm * endCars + m.MaintenanceEurosPerKm * mids;
            s.MaintenanceEurosPerYear = e.MaintenanceEurosPerYear * endCars + m.MaintenanceEurosPerYear * mids;
            s.Crew = Math.Max(1, e.Crew + m.Crew * mids);
            AddEnergy(s, e, endCars, m, mids);
            return s;
        }

        /// <summary>
        /// A train's energy and emissions a kilometre, car by car (#1373): <paramref name="endCars"/> of <paramref name="e"/> and
        /// <paramref name="mids"/> of <paramref name="m"/>, each in the unit of its own source (a car that draws another source adds none).
        /// </summary>
        static void AddEnergy(VehicleSpec s, VehicleSpec e, int endCars, VehicleSpec m, int mids)
        {
            s.PrimaryPerKm = e.PrimaryPerKm * endCars + (m.Primary == e.Primary ? m.PrimaryPerKm * mids : 0);
            s.SecondaryPerKm = e.SecondaryPerKm * endCars + (m.Secondary == e.Secondary ? m.SecondaryPerKm * mids : 0);
            s.Co2GramsPerKm = e.Co2GramsPerKm * endCars + m.Co2GramsPerKm * mids;
            s.NoxGramsPerKm = e.NoxGramsPerKm * endCars + m.NoxGramsPerKm * mids;
            s.ParticulatesMgPerKm = e.ParticulatesMgPerKm * endCars + m.ParticulatesMgPerKm * mids;
        }

        static VehicleSpec Consist(VehicleSpec e, int endCars, IReadOnlyList<AssetDefinition> formation)
        {
            VehicleSpec s = e.Clone();
            s.Seats = e.Seats * endCars + formation.Sum(c => c.Spec.Seats);
            s.Standing = e.Standing * endCars + formation.Sum(c => c.Spec.Standing);
            s.WheelchairSpaces = e.WheelchairSpaces * endCars + formation.Sum(c => c.Spec.WheelchairSpaces);
            s.Doors = e.Doors * endCars + formation.Sum(c => c.Spec.Doors);
            s.ChannelsOfTrain = e.BoardingChannels * endCars + formation.Sum(c => c.Spec.BoardingChannels);
            s.BoardingSeconds = Math.Max(e.BoardingSeconds, formation.Max(c => c.Spec.BoardingSeconds));
            s.EmptyMassTonnes = e.EmptyMassTonnes * endCars + formation.Sum(c => c.Spec.EmptyMassTonnes);
            s.GrossMassTonnes = e.GrossMassTonnes * endCars + formation.Sum(c => c.Spec.GrossMassTonnes);
            s.Axles = e.Axles * endCars + formation.Sum(c => c.Spec.Axles);
            s.PriceEuros = e.PriceEuros * endCars + formation.Sum(c => c.Spec.PriceEuros);
            s.MaintenanceEurosPerKm = e.MaintenanceEurosPerKm * endCars + formation.Sum(c => c.Spec.MaintenanceEurosPerKm);
            s.MaintenanceEurosPerYear = e.MaintenanceEurosPerYear * endCars + formation.Sum(c => c.Spec.MaintenanceEurosPerYear);
            s.Crew = Math.Max(1, e.Crew + formation.Sum(c => c.Spec.Crew));
            s.PrimaryPerKm = e.PrimaryPerKm * endCars + formation.Where(c => c.Spec.Primary == e.Primary).Sum(c => c.Spec.PrimaryPerKm);
            s.SecondaryPerKm = e.SecondaryPerKm * endCars + formation.Where(c => c.Spec.Secondary == e.Secondary).Sum(c => c.Spec.SecondaryPerKm);
            s.Co2GramsPerKm = e.Co2GramsPerKm * endCars + formation.Sum(c => c.Spec.Co2GramsPerKm);
            s.NoxGramsPerKm = e.NoxGramsPerKm * endCars + formation.Sum(c => c.Spec.NoxGramsPerKm);
            s.ParticulatesMgPerKm = e.ParticulatesMgPerKm * endCars + formation.Sum(c => c.Spec.ParticulatesMgPerKm);
            return s;
        }

        /// <summary>
        /// The models of the cars a unit's <c>formation</c> names (#932), in its
        /// package, front to back; null when it names none or one is not loaded.
        /// </summary>
        public static List<AssetDefinition> FormationOf(AssetCatalog catalog, CatalogAsset unit)
        {
            string[] ids = unit?.Definition.Spec.Formation;
            if (catalog == null || unit.Package == null || ids == null || ids.Length == 0) return null;
            var cars = new List<AssetDefinition>(ids.Length);
            foreach (string id in ids)
            {
                CatalogAsset car = catalog.Find(AssetDefinition.FullId(unit.Package.Id, id));
                if (car == null) return null;
                cars.Add(car.Definition);
            }

            return cars;
        }

        /// <summary>A whole train from a rail asset with <c>train_cars</c> (and its middle car's asset, if any).</summary>
        public static TransitVehicleType FromTrain(string id, string name, TransitMode mode, string assetId, AssetDefinition end, string middleAssetId, AssetDefinition middle,
            IReadOnlyList<AssetDefinition> formation = null)
        {
            VehicleSpec s = Consist(end, middle, formation);
            TransitVehicleType t = FromSpec(id, name, mode, assetId, s);
            int cars = Math.Max(1, end.Spec.TrainCars);
            int endCars = Math.Min(cars, end.Spec.EndCars == 1 ? 1 : 2);
            t.Cars = cars;
            t.EndCars = endCars;
            t.MiddleAssetId = middle != null ? middleAssetId : null;
            t.LengthMetres = (float)(end.DepthMetres * endCars + (middle ?? end).DepthMetres * (cars - endCars));
            t.MaxSpeedKmh = (float)Math.Min(end.MaxSpeedKmh, middle?.MaxSpeedKmh ?? end.MaxSpeedKmh);
            if (formation != null && formation.Count == cars - endCars)
            {
                // A unit of cars of several models (#932): each one's own length and speed.
                t.LengthMetres = (float)(end.DepthMetres * endCars + formation.Sum(c => c.DepthMetres));
                t.MaxSpeedKmh = (float)Math.Min(end.MaxSpeedKmh, formation.Min(c => c.MaxSpeedKmh));
            }

            return t;
        }

        static string CutToBytes(string s, int bytes)
        {
            while (System.Text.Encoding.UTF8.GetByteCount(s) > bytes) s = s.Substring(0, s.Length - 1);
            return s;
        }

        /// <summary>A base type of the transit system with this id (#434: the base table names its systems as packs do).</summary>
        static TransitVehicleType Base(string id, string name, string system, string assetId, double length, double kmh, VehicleSpec spec, string boardingAssetId = null)
        {
            GiveBoardingFigures(boardingAssetId ?? assetId, spec);
            TransitVehicleType t = FromSpec(id, name, TransitSystems.BuiltInSet.Find(system).Mode, assetId, spec);
            t.LengthMetres = (float)length;
            t.MaxSpeedKmh = (float)kmh;
            return t;
        }

        /// <summary>A train of <paramref name="cars"/> cars, end cars of one model and those between of another (or alike).</summary>
        static TransitVehicleType Train(string id, string name, string system, string assetId, string middleAssetId, int cars, double length, double kmh, VehicleSpec spec)
        {
            TransitVehicleType t = Base(id, name, system, assetId, length, kmh, spec, middleAssetId ?? assetId);
            t.Cars = cars;
            t.MiddleAssetId = middleAssetId == null ? null : VehiclesPack + "/" + middleAssetId;
            if (!TrackGauges.IsSet(spec.GaugeMm)) t.GaugeMm = TrackGauges.Unset; // The rules' gauge for its kind of line.
            return t;
        }

        /// <summary>The base game's 8-car high-speed train, alone and as two coupled units.</summary>
        static TransitVehicleType HighSpeed8() =>
            Train("highspeed.8car", Translations.Mark("High-speed train, 8 cars"), "high_speed", "high-speed-power-car", "high-speed-coach", 8, 200, 300, Rail(Spec(360, 0, 6, 3.0, 0.5, 30_000_000, 30, 3.48, 150_000, EnergySource.OverheadWire, 28, 0, 0), 1435, 3.5));

        /// <summary>
        /// <paramref name="units"/> trains of <paramref name="unit"/> coupled as one
        /// (multiple working, issue #209): every car, place, door, price, maintenance
        /// and energy figure times the units; the same top speed, acceleration and
        /// gauges; one crew drives it, so the hourly cost stays one train's. The
        /// unit itself when <paramref name="units"/> is below 2.
        /// </summary>
        public static TransitVehicleType Coupled(TransitVehicleType unit, int units, string id, string name)
        {
            if (unit == null || units < 2) return unit;
            VehicleSpec s = (unit.Spec ?? new VehicleSpec()).Clone();
            s.Seats *= units;
            s.Standing *= units;
            s.WheelchairSpaces *= units;
            s.Doors *= units;
            s.ChannelsOfTrain = Math.Max(1, unit.DoorChannels) * units;
            s.EmptyMassTonnes *= units;
            s.GrossMassTonnes *= units;
            s.Axles *= units;
            s.PowerKw *= units;
            s.PriceEuros *= units;
            s.MaintenanceEurosPerKm *= units;
            s.MaintenanceEurosPerYear *= units;
            s.PrimaryPerKm *= units;
            s.SecondaryPerKm *= units;
            s.Co2GramsPerKm *= units;
            s.NoxGramsPerKm *= units;
            s.ParticulatesMgPerKm *= units;
            TransitVehicleType t = FromSpec(id, name, unit.Mode, unit.AssetId, s);
            t.GaugeMm = unit.GaugeMm;
            t.SecondGaugeMm = unit.SecondGaugeMm;
            t.Cars = Math.Max(1, unit.Cars) * units;
            t.EndCars = unit.EndCars;
            t.Units = Math.Max(1, unit.Units) * units;
            t.MiddleAssetId = unit.MiddleAssetId;
            t.LengthMetres = unit.LengthMetres * units;
            t.MaxSpeedKmh = unit.MaxSpeedKmh;
            t.CostPerHourCents = unit.CostPerHourCents;
            t.UnitId = unit.UnitId ?? WithoutGauge(unit.Id);
            return t;
        }

        /// <summary>
        /// Cars of one coupled unit of the line vehicle drawn as <paramref name="assetId"/>
        /// with <paramref name="cars"/> cars in all (the presenter puts the end cars at
        /// each unit's ends); <paramref name="cars"/> when no coupled type matches.
        /// </summary>
        public static int CarsPerUnit(string assetId, int cars)
        {
            if (assetId == null || cars <= 1) return Math.Max(1, cars);
            foreach (TransitVehicleType t in s_All)
            {
                if (t.Units > 1 && t.Cars == cars && t.AssetId == assetId) return t.CarsPerUnit;
            }

            // Units coupled on a line (#933): made when the line's type was looked up.
            foreach (TransitVehicleType t in s_Coupled.Values)
            {
                if (t.UnitIds == null && t.Cars == cars && t.AssetId == assetId) return t.CarsPerUnit; // a formation of different models is drawn unit by unit
            }

            return cars;
        }

        /// <summary>
        /// Whether the car at <paramref name="inUnit"/> (0 at the front) of a unit of
        /// <paramref name="unitCars"/> whose cars between the ends are named by a
        /// <c>formation</c> (#932) is drawn turned round: in a unit with an end car at
        /// each end (<paramref name="endCars"/> 2), the back half, as the back end car
        /// is, so a unit built the same from both ends has its pantograph cars' outer
        /// ends outwards and each of them raised for one way of running.
        /// </summary>
        public static bool FormationCarTurned(int inUnit, int unitCars, int endCars) =>
            endCars >= 2 && unitCars > 1 && inUnit >= (unitCars + 1) / 2;

        /// <summary>A locomotive and its coaches: one end car.</summary>
        static TransitVehicleType Hauled(TransitVehicleType t)
        {
            t.EndCars = 1;
            return t;
        }

        /// <summary>A variable-gauge train: through a gauge changer it runs on <paramref name="secondGaugeMm"/> too.</summary>
        static TransitVehicleType Variable(TransitVehicleType t, int secondGaugeMm)
        {
            t.SecondGaugeMm = secondGaugeMm;
            return t;
        }

        static VehicleSpec Spec(int seats, int standing, int doors, double boarding, double accel, double price, double lifeYears, double maintKm, double maintYear, EnergySource energy, double perKm, double rangeKm, double co2) =>
            new VehicleSpec
            {
                Seats = seats, Standing = standing, Doors = doors, BoardingSeconds = boarding, Crew = 1, AccelerationMs2 = accel,
                PriceEuros = price, LifeYears = lifeYears, MaintenanceEurosPerKm = maintKm, MaintenanceEurosPerYear = maintYear,
                Primary = energy, PrimaryPerKm = perKm, PrimaryRangeKm = rangeKm, Co2GramsPerKm = co2,
            };

        /// <summary>
        /// The boarding figures of the base table's vehicles (#1368, #1393): floor, door width, kneel and step-free of the
        /// asset each stands for, as in its file (a test compares the two). A train takes its coach's.
        /// </summary>
        static void GiveBoardingFigures(string assetId, VehicleSpec spec)
        {
            // floor, door width, kneel, step-free
            (int, int, int, bool) b = assetId switch
            {
                "city-bus" => (320, 1250, 70, true), "electric-midibus" => (340, 1200, 70, true), "electric-minibus" => (270, 1000, 0, true),
                "articulated-bus" => (320, 1250, 70, true), "articulated-trolleybus" => (330, 1200, 70, true), "biarticulated-bus" => (330, 1250, 70, true),
                "autonomous-shuttle" => (350, 1300, 0, true), "trolleybus" => (330, 1200, 70, true), "coach" => (370, 900, 0, false),
                "double-deck-coach" => (370, 900, 0, false), "tram" => (320, 1300, 0, true), "heritage-tram" => (850, 750, 0, false),
                "hill-tram" => (850, 750, 0, false), "heritage-streetcar" => (850, 1000, 0, false), "metro-car" => (1100, 1300, 0, true),
                "commuter-train-car" => (1150, 1400, 0, false), "high-speed-coach" => (1250, 900, 0, false),
                _ => (0, 0, 0, false),
            };
            if (b.Item1 == 0) return;
            spec.FloorMm = b.Item1;
            spec.FloorGiven = true;
            spec.DoorWidthMm = b.Item2;
            spec.KneelMm = b.Item3;
            spec.StepFree = b.Item4;
        }

        /// <summary>A transit vehicle type from a vehicle asset: its spec, length and top speed.</summary>
        public static TransitVehicleType FromAsset(string id, string name, TransitMode mode, string assetId, AssetDefinition asset)
        {
            TransitVehicleType t = FromSpec(id, name, mode, assetId, asset.Spec);
            t.LengthMetres = (float)asset.DepthMetres;
            t.MaxSpeedKmh = (float)asset.MaxSpeedKmh;
            return t;
        }

        /// <summary>A vehicle with nobody at the wheel (#423).</summary>
        static VehicleSpec Driverless(VehicleSpec spec)
        {
            spec.Crew = 0;
            return spec;
        }

        static VehicleSpec Grade(VehicleSpec spec, double gradientPercent)
        {
            spec.MaxGradientPercent = gradientPercent;
            return spec;
        }

        /// <summary>A rail vehicle's tightest curve, metres (#1258).</summary>
        static VehicleSpec Curve(VehicleSpec spec, double minCurveRadiusMetres)
        {
            spec.MinCurveRadiusMetres = minCurveRadiusMetres;
            return spec;
        }

        static VehicleSpec Rail(VehicleSpec spec, int gaugeMm, double gradientPercent)
        {
            spec.GaugeMm = gaugeMm;
            return Grade(spec, gradientPercent);
        }

        /// <summary>A dual-mode trolleybus: wires first, a traction battery for <paramref name="rangeKm"/> off them.</summary>
        static VehicleSpec Battery(VehicleSpec spec, double perKm, double rangeKm)
        {
            spec.Secondary = EnergySource.Battery;
            spec.SecondaryPerKm = perKm;
            spec.SecondaryRangeKm = rangeKm;
            spec.Powertrain = PowertrainKind.DualMode;
            return spec;
        }

        /// <summary>A transit vehicle type from a vehicle's spec (the base game's, or a mod's).</summary>
        public static TransitVehicleType FromSpec(string id, string name, TransitMode mode, string assetId, VehicleSpec spec)
        {
            int doors = Math.Max(1, spec.Doors);
            long depreciation = spec.LifeYears > 0 ? (long)Math.Round(spec.PriceCents / spec.LifeYears) : 0;
            bool rail = TransitModes.GuidewayOf(mode) == Guideway.Rail;
            bool autonomous = TransitModes.GuidewayOf(mode) == Guideway.Road && spec.Crew == 0;
            bool wire = spec.Primary == EnergySource.OverheadWire;
            bool thirdRail = spec.Primary == EnergySource.ThirdRail;
            bool battery = wire && spec.Powertrain == PowertrainKind.DualMode && spec.Secondary == EnergySource.Battery && spec.SecondaryRangeKm > 0;
            return new TransitVehicleType
            {
                Id = id,
                Name = name,
                Mode = mode,
                AssetId = assetId.Contains("/") ? assetId : VehiclesPack + "/" + assetId,
                Seats = spec.Seats,
                Capacity = spec.Passengers,
                ComfortCapacity = spec.Seats + spec.Standing * 2 / 3,
                DoorChannels = Math.Max(doors, spec.BoardingChannels),
                Doors = doors,
                PeakDoorShare = rail ? 1.4f : 1.2f,
                AllDoorBoarding = rail || doors >= 4,
                BoardSeconds = (float)spec.BoardingSeconds,
                AlightSeconds = (float)(spec.BoardingSeconds * 0.6),
                DoorSeconds = doors == 1 ? 10f : rail ? 8f : 6f,
                PurchaseCents = spec.PriceCents,
                MaintenanceCentsPerKm = spec.MaintenanceCentsPerKm,
                RailEnergy = rail,
                CostPerHourCents = autonomous ? RemoteSupervisionCentsPerHour : CrewCentsPerHour * Math.Max(1, spec.Crew),
                Autonomous = autonomous,
                CostPerYearCents = depreciation + spec.MaintenanceCentsPerYear + InsuranceCentsPerYear,
                AccelerationMs2 = spec.AccelerationMs2 > 0 ? (float)spec.AccelerationMs2 : 1f,
                Energy = spec.Primary,
                RangeKm = (float)spec.PrimaryRangeKm,
                Co2GramsPerKm = (float)spec.Co2GramsPerKm,
                // A guided tram on a central rail (#1261) has no gauge: the central rail's stands for it.
                GaugeMm = rail ? (spec.RunningGear == RunningGear.CentralRail ? OpenSquare.Core.Rail.CentralRail.GaugeMm : spec.GaugeMm > 0 ? spec.GaugeMm : Traction.StandardGaugeMm) : TrackGauges.Unset,
                SecondGaugeMm = rail ? spec.SecondGaugeMm : 0,
                SecondEnergy = rail && spec.Powertrain == PowertrainKind.DualMode ? spec.Secondary : EnergySource.None,
                DoubleEnded = rail && spec.Cabs != 1,
                MaxGradientPermille = (int)Math.Round(spec.MaxGradientPercent * 10),
                RackOnly = rail && spec.RackOnly,
                PushesUphill = rail && spec.PushesUphill,
                PushPull = rail && spec.PushPull,
                UsesWire = wire,
                UsesThirdRail = thirdRail,
                NeedsWire = wire && !battery && !(rail && spec.Powertrain == PowertrainKind.DualMode && spec.Secondary != EnergySource.None),
                BatteryRangeMetres = battery ? (int)Math.Round(spec.SecondaryRangeKm * 1000) : 0,
                WireWhPerKm = wire || thirdRail ? spec.PrimaryMilliPerKm : 0,
                Spec = spec,
            };
        }
    }
}
