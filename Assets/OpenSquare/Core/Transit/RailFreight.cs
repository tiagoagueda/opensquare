using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Freight trains (issue #207; docs/TRANSIT.md, "Freight trains"). The
    /// economy's rail shipments go by train on the track, between the railway
    /// where it leaves the map (a rail link, #211) and a freight yard in town,
    /// sharing the track, its blocks and single-track sections with the
    /// passenger trains. Each railway leaving the map that freight trains can
    /// run on gets a freight service of <see cref="TrainsPerService"/> trains,
    /// <see cref="TypeId"/>: an electric locomotive and <see cref="Wagons"/>
    /// container wagons (core.europe-vehicles), slower than passenger trains.
    /// Freight yards (#208, <see cref="FreightYard"/>) are where they load and
    /// unload; with none in reach, a main-line or commuter rail station serves. Goods wait at the yard or the
    /// map edge for the next train (<see cref="RailFreightBook"/>), are loaded
    /// and unloaded there in a time set by their weight
    /// (<see cref="HandlingSeconds"/>), and go between the yard and the firm by
    /// lorry. Whole-number bookkeeping in fixed orders, so runs replay the same.
    /// </summary>
    public static class RailFreight
    {
        /// <summary>The freight train's type id (not offered to passenger lines).</summary>
        public const string TypeId = "freight.container";

        /// <summary>Container wagons behind the locomotive, and what each carries (the container wagon's cargo_t).</summary>
        public const int Wagons = 16;
        public const long KgPerWagon = 60_000;

        /// <summary>Net load of a full train: 960 t.</summary>
        public const long TrainKg = Wagons * KgPerWagon;

        /// <summary>The models' lengths, metres (electric-locomotive, container-wagon).</summary>
        public const float LocoMetres = 19.04f;
        public const float WagonMetres = 19.71f;

        /// <summary>A loaded freight train's top speed, km/h: below the passenger trains it shares the track with.</summary>
        public const float MaxSpeedKmh = 100f;

        /// <summary>Freight trains on each railway's service.</summary>
        public const int TrainsPerService = 2;

        /// <summary>A train leaves each end at most this often, seconds, day and night.</summary>
        public const int HeadwaySeconds = 30 * 60;

        /// <summary>The far yard beyond the map, km: freight trains run out to it and back.</summary>
        public const int OutsideKm = 40;

        /// <summary>Freight services' line numbers start here; the player's lines are numbered far below.</summary>
        public const int LineNumberBase = 1 << 24;

        /// <summary>Whether a line number is a freight service's: ships' begin at twice the base (<see cref="SeaFreight.LineNumberBase"/>).</summary>
        public static bool IsFreightLine(int number) => number >= LineNumberBase && number < 1 << 25;

        /// <summary>A freight service's line number for the railway end with this id: stable over saves and edits elsewhere.</summary>
        public static int LineNumberFor(long edgeId) => LineNumberBase + (int)((ulong)edgeId % (1UL << 23));

        /// <summary>Minutes to stop, uncouple the locomotive and do the paperwork, before any wagon is handled.</summary>
        public const int ShuntMinutes = 5;

        /// <summary>
        /// Seconds a wagon adds to the handling where the yard does not say
        /// (a rail station standing in for one): a container lifted off or on by
        /// one of several reach stackers working along the train at once. A
        /// freight yard sets its own (<see cref="FreightYard.SecondsPerWagon"/>, #208).
        /// </summary>
        public const int SecondsPerWagon = 30;

        /// <summary>Wagons a load of goods fills.</summary>
        public static int WagonsFor(long kg) => kg <= 0 ? 0 : (int)Math.Min(int.MaxValue, (kg + KgPerWagon - 1) / KgPerWagon);

        /// <summary>Seconds a train stands to load or unload <paramref name="kg"/>; nothing to handle takes none.</summary>
        public static int HandlingSeconds(long kg) => HandlingSeconds(kg, SecondsPerWagon);

        /// <summary>The same at a yard worked at <paramref name="secondsPerWagon"/> (<see cref="FreightYard.SecondsPerWagon"/>).</summary>
        public static int HandlingSeconds(long kg, int secondsPerWagon) =>
            kg <= 0 ? 0 : ShuntMinutes * 60 + Math.Max(0, secondsPerWagon) * WagonsFor(kg);

        /// <summary>Wagons a load of goods fills, each holding <paramref name="wagonKg"/>.</summary>
        public static int WagonsFor(long kg, long wagonKg) =>
            kg <= 0 ? 0 : wagonKg <= 0 ? WagonsFor(kg) : (int)Math.Min(int.MaxValue, (kg + wagonKg - 1) / wagonKg);

        /// <summary>
        /// Seconds a yard working at <paramref name="yardSecondsPerWagon"/> (its
        /// container wagon's time, <see cref="FreightYard.SecondsPerWagon"/>) takes
        /// for one wagon of <paramref name="wagonKg"/> worked as <paramref name="handling"/>
        /// says (#919): the wagon's own time and its tonnes' time, scaled by how much
        /// slower than the base rate (<see cref="SecondsPerWagon"/>) the yard is.
        /// Whole numbers, so every machine gets the same.
        /// </summary>
        public static int SecondsPerWagonOf(FreightHandling handling, long wagonKg, int yardSecondsPerWagon)
        {
            if (handling == null) return Math.Max(0, yardSecondsPerWagon);
            long ms = handling.WagonSeconds * 1000L + handling.MillisecondsPerTonne * Math.Max(0, wagonKg) / 1000L;
            long scaled = ms * Math.Max(0, yardSecondsPerWagon) / (SecondsPerWagon * 1000L);
            return (int)Math.Min(int.MaxValue, scaled);
        }

        /// <summary>
        /// Seconds a train stands to load or unload <paramref name="kg"/> in wagons of
        /// <paramref name="wagonKg"/>, each taking <paramref name="secondsPerWagon"/>
        /// (<see cref="SecondsPerWagonOf"/>); a part-filled wagon takes a whole one's.
        /// </summary>
        public static int HandlingSeconds(long kg, int secondsPerWagon, long wagonKg) => HandlingSeconds(kg, secondsPerWagon, wagonKg, 1);

        /// <summary>
        /// The same at a yard with <paramref name="positions"/> handling positions
        /// for the cargo (#919, <see cref="FreightYard.Positions"/>): the wagons are
        /// spread over them, each working one at a time, so it takes as many
        /// wagons' time as the most any position works.
        /// </summary>
        public static int HandlingSeconds(long kg, int secondsPerWagon, long wagonKg, int positions)
        {
            if (kg <= 0) return 0;
            long wagons = WagonsFor(kg, wagonKg), at = Math.Max(1, positions);
            return (int)Math.Min(int.MaxValue, ShuntMinutes * 60L + Math.Max(0, secondsPerWagon) * ((wagons + at - 1) / at));
        }

        /// <summary>
        /// Seconds a train of <paramref name="wagons"/> stands to be unloaded and loaded with goods of one class (#1363). At a
        /// drawn terminal (<see cref="FreightYard.Work"/>): the shunting, each cut of the train over its loading tracks, and
        /// the tonnes at what its places work together. At an old yard: today's times, one way after the other
        /// (<see cref="HandlingSeconds(long, int, long, int)"/>).
        /// </summary>
        public static ulong CallSeconds(in FreightYard yard, StockClass stock, long offKg, long onKg, int wagons)
        {
            offKg = Math.Max(0, offKg);
            onKg = Math.Max(0, onKg);
            if (offKg == 0 && onKg == 0) return 0;
            if (yard.Work == null)
            {
                string kind = StockClasses.WagonKind(stock);
                int positions = yard.Positions(kind);
                int perWagon = SecondsPerWagonOf(RailRules.Current.HandlingOf(kind), KgPerWagon, yard.SecondsPerWagon > 0 ? yard.SecondsPerWagon : SecondsPerWagon);
                return (ulong)HandlingSeconds(offKg, perWagon, KgPerWagon, positions) + (ulong)HandlingSeconds(onKg, perWagon, KgPerWagon, positions);
            }

            return (ulong)(TerminalCalls.OffSeconds(yard.Work, stock, offKg, wagons, yard.Cuts)
                + TerminalCalls.OnSeconds(yard.Work, stock, onKg, wagons, yard.Cuts, offKg > 0, yard.Cuts));
        }

        // Goods a place there no longer works (it was removed, or loads only) come off by hand, as slowly as one goods dock position.
        internal static long SecondsAt(long kg, long kgPerHour)
        {
            if (kg <= 0) return 0;
            long rate = kgPerHour > 0 ? kgPerHour : HandKgPerHour;
            return (kg * 3_600 + rate - 1) / rate;
        }

        /// <summary>What is worked where no place does it, kilograms an hour.</summary>
        public const long HandKgPerHour = 31_000;

        /// <summary>
        /// The kind of handling position that works a cargo kind (#919): cranes
        /// containers, and timber with a grapple (#939); hoppers bulk, pumps liquids,
        /// ramps vehicles; forklifts general goods and every other kind (as the
        /// rules work them as general).
        /// </summary>
        public static HandlingPosition PositionOf(string cargoKind) => cargoKind switch
        {
            "container" => HandlingPosition.Crane,
            "timber" => HandlingPosition.Crane,
            "bulk" => HandlingPosition.Hopper,
            "liquid" => HandlingPosition.Pump,
            "vehicles" => HandlingPosition.Ramp,
            _ => HandlingPosition.Forklift,
        };

        /// <summary>
        /// The order a freight service tries yards in (#208): nearest the railway
        /// end at <paramref name="end"/> first, by whole metres, then by key, so the
        /// same yards give the same services. Returns indices into <paramref name="yards"/>.
        /// </summary>
        public static List<int> NearestFirst(IReadOnlyList<(long key, MapPoint at)> yards, MapPoint end)
        {
            var order = new List<int>(yards.Count);
            for (int i = 0; i < yards.Count; i++) order.Add(i);
            long D(int i)
            {
                long dx = (long)yards[i].at.X - end.X, dz = (long)yards[i].at.Z - end.Z;
                return dx * dx + dz * dz;
            }

            order.Sort((a, b) =>
            {
                long da = D(a), db = D(b);
                return da != db ? da.CompareTo(db) : yards[a].key != yards[b].key ? yards[a].key.CompareTo(yards[b].key) : a.CompareTo(b);
            });
            return order;
        }

        /// <summary>The service's timetable: a train every <see cref="HeadwaySeconds"/>, all day, every day.</summary>
        public static Timetable Timetable() => Timetable(HeadwaySeconds);

        /// <summary>The same with a train every <paramref name="headwaySeconds"/> (#1363: a drawn terminal's service, by its trains).</summary>
        public static Timetable Timetable(int headwaySeconds)
        {
            var t = new Timetable();
            t.SetAllDays(new[] { new ServicePeriod(0, 24 * 60, headwaySeconds) });
            return t;
        }

        static TransitVehicleType s_Train;

        /// <summary>
        /// The freight train: an electric locomotive (with a diesel engine for
        /// track without wires, as bi-mode freight locomotives have) hauling
        /// <see cref="Wagons"/> container wagons; it runs on main-line and
        /// commuter track of the rules' gauge. Costs are the consist's, though
        /// the freight operator pays them, not the city.
        /// </summary>
        public static TransitVehicleType Train => s_Train ??= MakeTrain(TypeId, Wagons);

        static readonly Dictionary<int, TransitVehicleType> s_Trains = new Dictionary<int, TransitVehicleType>();

        /// <summary>The most wagons a train may have.</summary>
        public const int MaxWagons = 400;

        /// <summary>The same train with another number of wagons (#1363), as a terminal's tracks have room for: <see cref="Train"/> itself for <see cref="Wagons"/>.</summary>
        public static TransitVehicleType TrainOf(int wagons)
        {
            wagons = Math.Max(1, Math.Min(MaxWagons, wagons));
            if (wagons == Wagons) return Train;
            if (!s_Trains.TryGetValue(wagons, out TransitVehicleType t))
            {
                s_Trains[wagons] = t = MakeTrain(TypeId + "." + wagons.ToString(System.Globalization.CultureInfo.InvariantCulture), wagons);
            }

            return t;
        }

        /// <summary>The train of a type id of <see cref="TrainOf"/>, or null: made afresh for a loaded game.</summary>
        public static TransitVehicleType Find(string id)
        {
            if (id == TypeId) return Train;
            if (id == null || !id.StartsWith(TypeId + ".", StringComparison.Ordinal)) return null;
            string count = id.Substring(TypeId.Length + 1);
            return int.TryParse(count, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) && n >= 1 && n <= MaxWagons && TrainOf(n).Id == id
                ? TrainOf(n) : null;
        }

        static TransitVehicleType MakeTrain(string id, int wagons)
        {
            var spec = new VehicleSpec
            {
                Seats = 0, Standing = 0, Doors = 0, Crew = 1, AccelerationMs2 = 0.3,
                PriceEuros = 4_500_000 + wagons * 130_000.0, LifeYears = 35,
                MaintenanceEurosPerKm = 1.5 + wagons * 0.06, MaintenanceEurosPerYear = 60_000 + wagons * 3_000.0,
                Primary = EnergySource.OverheadWire, PrimaryPerKm = 15,
                Secondary = EnergySource.Diesel, Powertrain = PowertrainKind.DualMode,
                MaxGradientPercent = 2.5,
            };
            TransitVehicleType t = TransitVehicleCatalog.FromSpec(id, Translations.Mark("Container freight train"), TransitMode.Freight, "electric-locomotive", spec);
            t.Cars = wagons + 1;
            t.EndCars = 1;
            t.MiddleAssetId = TransitVehicleCatalog.VehiclesPack + "/container-wagon";
            t.LengthMetres = LocoMetres + wagons * WagonMetres;
            t.MaxSpeedKmh = MaxSpeedKmh;
            t.GaugeMm = TrackGauges.Unset; // The rules' gauge for main lines.
            t.CargoKg = wagons * KgPerWagon;
            t.CargoKind = "container";
            t.WagonKg = KgPerWagon;
            return t;
        }
    }

    /// <summary>
    /// A freight yard as the freight trains know it (issue #208; docs/TRANSIT.md,
    /// "Freight yards"): built from a placed yard's type
    /// (<see cref="Transport.TransportFacilityType.IsFreightYard"/>). Its sidings
    /// hold <see cref="TrainsHeld"/> whole trains off the running line; a train
    /// that finds them full, or a yard too short for it, stands on the line
    /// while it is worked, as at a station. Wagons are handled at its own rate,
    /// lorries at its gates on the road side.
    /// </summary>
    public struct FreightYard
    {
        /// <summary>Whole freight trains its sidings hold at once.</summary>
        public int TrainsHeld;

        /// <summary>Seconds each wagon adds to loading or unloading a train there.</summary>
        public int SecondsPerWagon;

        /// <summary>Lorries loaded or unloaded at once at its gates.</summary>
        public int LorryGates;

        /// <summary>Its handling positions for each kind (#919), as its type has them (<see cref="Transport.TransportFacilityType.Cranes"/>).</summary>
        public int Cranes, Hoppers, Pumps, Forklifts, Ramps;

        /// <summary>A drawn terminal (#1363): how fast its places work (<see cref="RailFreight.CallSeconds"/>); null at an old yard.</summary>
        public TerminalModel Work;

        /// <summary>How often its trains are cut over its loading tracks (<see cref="TerminalFigures.Cuts"/>).</summary>
        public int Cuts;

        /// <summary>
        /// Wagons of <paramref name="cargoKind"/> it works at once (#919): its
        /// positions of the kind that works that cargo (<see cref="RailFreight.PositionOf"/>), at least one.
        /// </summary>
        public int Positions(string cargoKind) => Math.Max(1, RailFreight.PositionOf(cargoKind) switch
        {
            HandlingPosition.Crane => Cranes,
            HandlingPosition.Hopper => Hoppers,
            HandlingPosition.Pump => Pumps,
            HandlingPosition.Ramp => Ramps,
            _ => Forklifts,
        });

        /// <summary>Where lorries go in and out: the middle of its road side, rounded to the metre.</summary>
        public MapPoint Gate;

        /// <summary>
        /// Trains of <paramref name="trainMetres"/> that <paramref name="sidings"/>
        /// roads of <paramref name="sidingMetres"/> hold: the train is split
        /// over the roads, so their total length counts, less 10 m a road for
        /// the buffer stop and clearance at the points.
        /// </summary>
        public static int Hold(int sidings, float sidingMetres, float trainMetres)
        {
            if (sidings <= 0 || trainMetres <= 0f) return 0;
            double usable = sidings * Math.Max(0.0, sidingMetres - ClearanceMetres);
            return (int)Math.Floor(usable / trainMetres);
        }

        /// <summary>Metres of each siding a train cannot use: the buffer stop and the clearance at the points.</summary>
        public const float ClearanceMetres = 10f;

        /// <summary>The freight yard a placed yard of <paramref name="type"/> is, its gate at <paramref name="gate"/>, for the freight train (<see cref="RailFreight.Train"/>).</summary>
        public static FreightYard Of(Transport.TransportFacilityType type, MapPoint gate) => Of(type, gate, RailFreight.Train.LengthMetres);

        /// <summary>The same for the yard's own train (#919), <paramref name="trainMetres"/> long.</summary>
        public static FreightYard Of(Transport.TransportFacilityType type, MapPoint gate, float trainMetres) => new FreightYard
        {
            TrainsHeld = Hold(type.Sidings, type.SidingMetres, trainMetres),
            SecondsPerWagon = type.SecondsPerWagon > 0 ? type.SecondsPerWagon : RailFreight.SecondsPerWagon,
            LorryGates = Math.Max(1, type.LorryGates),
            Cranes = Math.Max(0, type.Cranes),
            Hoppers = Math.Max(0, type.Hoppers),
            Pumps = Math.Max(0, type.Pumps),
            Forklifts = Math.Max(0, type.Forklifts),
            Ramps = Math.Max(0, type.Ramps),
            Gate = gate,
        };
    }

    /// <summary>The kinds of handling position a freight yard has (#919), in the order its card shows them.</summary>
    public enum HandlingPosition : byte
    {
        Crane,
        Hopper,
        Pump,
        Forklift,
        Ramp,
    }

    /// <summary>Goods going by freight train: all or part of one shipment.</summary>
    public struct Consignment
    {
        public long Shipment;
        public long MassKg;
        public CargoClass Cargo;

        /// <summary>The good's id (#1363); empty from an older save, whose goods nobody checks. An id the game does not know is kept.</summary>
        public string Good;

        /// <summary>What it travels as: what may share its train.</summary>
        public StockClass Stock;

        /// <summary>
        /// The buying firm in town (an import), or -1 (an export, for a buyer beyond the map). An export that is loaded at the
        /// seller's own siding (#1363) says whose it is instead: <see cref="FromSiding"/>.
        /// </summary>
        public int ToFirm;

        /// <summary>The economy's rail link the goods come in or leave by; -1 for goods from one firm in town to another (#1364).</summary>
        public int LinkId;

        /// <summary>
        /// Imports: the buyer, where a lorry takes them from the yard; the yard's own place where that is the buyer's siding and
        /// no lorry does (#1363). The yard itself.
        /// </summary>
        public MapPoint To;
        public MapPoint Yard;

        /// <summary>The freight service and the stops (round keys) the goods get on and off at.</summary>
        public int Line;
        public long BoardKey;
        public long AlightKey;

        /// <summary>
        /// Goods by a sorting yard (#1364): the terminal in town and the railway's end between which they go, by their keys, while
        /// the two above say only the train they take next, to the yard or from it. 0 both for goods one train takes all the way.
        /// </summary>
        public long TerminalKey;
        public long EndKey;

        /// <summary>Whether they change trains at a sorting yard.</summary>
        public bool ByYard => TerminalKey != 0;

        /// <summary>Where they leave the railway for good.</summary>
        public long LastKey => !ByYard ? AlightKey : IsImport ? TerminalKey : EndKey;

        /// <summary>Movement-clock tick from which they may be loaded (a lorry still unloading them at the yard).</summary>
        public ulong ReadyTick;

        /// <summary>Order they were handed in, first loaded first.</summary>
        public long Sequence;

        public bool IsImport => ToFirm >= 0;

        /// <summary>What <see cref="ToFirm"/> is for an export from a firm's own siding: below -1.</summary>
        public static int FromSiding(int firm) => -2 - firm;

        /// <summary>Whether they get on or off at the siding of the firm they are of, with no lorry (#1363).</summary>
        public bool AtSiding => IsImport ? To.Equals(Yard) : ToFirm < -1;

        /// <summary>Whether they go from one firm's own siding to another's (#1364): <see cref="EndKey"/> is then the seller's siding, and they use no rail link.</summary>
        public bool Between => IsImport && LinkId < 0;

        /// <summary>The firm in town that buys them, or sells them from its own siding; -1 when they do not say.</summary>
        public int Firm => IsImport ? ToFirm : AtSiding ? -2 - ToFirm : -1;
    }

    /// <summary>A freight service as the book knows it: its yard and its railway end at the map edge.</summary>
    public struct FreightRoute
    {
        public int Line;
        public long YardKey;
        public MapPoint Yard;
        public long EdgeKey;
        public MapPoint Edge;

        /// <summary>The drawn terminal its yard is (#1363); null for an old yard or a station, which take every good.</summary>
        public TerminalModel Work;

        /// <summary>What it runs for (#1363): a parcel terminal's trains take parcels alone.</summary>
        public TerminalServiceKind Service;

        /// <summary>
        /// Which part of the way it runs (#1364). Of a yard's train <see cref="YardKey"/> is the sorting yard; of a trip
        /// <see cref="EdgeKey"/> is, or the railway's end where it stands for a terminal's whole way there by the yard
        /// (<see cref="RailFreightBook.TryRoute(MapPoint, long, out FreightRoute)"/>).
        /// </summary>
        public WagonloadLeg Leg;

        /// <summary>Of a whole way by a yard: the seconds goods need for it between the terminal and the railway's end (<see cref="DeliveryTimes.ByYardSeconds"/>).</summary>
        public int WaySeconds;

        /// <summary>The classes whose wagons are too long for its trains, as bits (<see cref="WagonloadTrains.TooLong"/>, #1364); of a whole way by a yard, for either of its two.</summary>
        public uint TooLong;

        /// <summary>Whether a wagon of a class fits in its trains.</summary>
        public readonly bool Fits(StockClass stock) => (TooLong & (1u << (int)stock)) == 0;

        /// <summary>Whether it goes to a firm's own siding, which takes nobody else's goods.</summary>
        public readonly bool IsSiding => Work != null && Work.Firm != 0;

        /// <summary>Its trains (run indices are below this).</summary>
        public int Trains;

        /// <summary>Lorries loaded or unloaded at once at the yard (its gates, #208); 0 at a rail station standing in for a yard (the rail link's docks).</summary>
        public int LorryGates;
    }

    /// <summary>Goods off a train: at <see cref="Tick"/> they are unloaded; <see cref="Released"/> when their service went (they are handed on at once).</summary>
    public struct FreightUnloaded
    {
        public Consignment Goods;
        public ulong Tick;
        public bool Released;
    }

    /// <summary>What freight trains have done since the game started (saved).</summary>
    public sealed class RailFreightStats
    {
        /// <summary>Shipments sent by freight train, and goods handed to the trains.</summary>
        public int Shipments;
        public int Consigned;

        /// <summary>Calls at which a train loaded goods; kilograms unloaded off trains.</summary>
        public int Loadings;
        public long KgCarried;

        /// <summary>Goods split between two trains (one was full), and goods handed on when their service went.</summary>
        public int Splits;
        public int Released;
    }

    /// <summary>
    /// The goods waiting for freight trains and those aboard each train, by
    /// service (line number) and train (run index): handed in at a stop,
    /// loaded first come first served up to the train's
    /// <see cref="RailFreight.TrainKg"/> (the rest of a load waits for the
    /// next train), unloaded at the stop they are for. What comes off waits
    /// in <see cref="TakeUnloaded"/> for the carrier. Goods of a service that
    /// went (a road edit cut the railway, the yard closed) are released, never
    /// lost. Pure and deterministic; saved with the transit runs.
    /// </summary>
    public sealed partial class RailFreightBook
    {
        /// <summary>How near a freight service's railway end must be to a rail link, metres.</summary>
        public const int EdgeSnapMetres = 2;

        readonly List<FreightRoute> m_Routes = new List<FreightRoute>();
        readonly List<Consignment> m_Waiting = new List<Consignment>();
        readonly SortedDictionary<(int line, int run), List<Consignment>> m_Aboard = new SortedDictionary<(int, int), List<Consignment>>();
        readonly List<FreightUnloaded> m_Unloaded = new List<FreightUnloaded>();
        readonly List<long> m_Splits = new List<long>();
        readonly SortedDictionary<int, Consignment> m_Lorries = new SortedDictionary<int, Consignment>();
        long m_Sequence;

        public RailFreightStats Stats { get; } = new RailFreightStats();

        /// <summary>How busy each sorting yard is (#1364), by its key.</summary>
        public SortingQueue Sorting { get; } = new SortingQueue();

        /// <summary>The freight services, by line number.</summary>
        public IReadOnlyList<FreightRoute> Routes => m_Routes;

        /// <summary>Goods waiting for a train, in the order they were handed in.</summary>
        public IReadOnlyList<Consignment> Waiting => m_Waiting;

        /// <summary>
        /// The freight services now (after the lines were built). Goods of a
        /// service no longer there, waiting at a stop it no longer has, or aboard
        /// a train beyond its trains, are released; those of a drawn terminal that
        /// still has a service go by that one instead (#1363).
        /// </summary>
        public void SetRoutes(IEnumerable<FreightRoute> routes)
        {
            var before = new List<FreightRoute>(m_Routes);
            m_Routes.Clear();
            if (routes != null) m_Routes.AddRange(routes);
            m_Routes.Sort((a, b) => a.Line.CompareTo(b.Line));
            NoteTooLong();
            Reconcile(before);
            m_Handed.Clear();
        }

        readonly List<MapPoint> m_LorryEnds = new List<MapPoint>();

        /// <summary>The railway ends the rolling roads' trains leave the map by (#2126), set with the services; not saved, as they are not.</summary>
        public void SetLorryEnds(IEnumerable<MapPoint> ends)
        {
            m_LorryEnds.Clear();
            if (ends != null) m_LorryEnds.AddRange(ends);
        }

        /// <summary>Whether a rail link's railway end has a rolling road. Where it has no other service either, no goods go by rail there: its trains carry lorries.</summary>
        public bool HasLorryTrains(MapPoint link)
        {
            foreach (MapPoint end in m_LorryEnds)
            {
                long dx = (long)end.X - link.X, dz = (long)end.Z - link.Z;
                if (dx * dx + dz * dz <= (long)EdgeSnapMetres * EdgeSnapMetres) return true;
            }

            return false;
        }

        /// <summary>The service whose railway end is at a rail link's position (nearest, then the lower line), or false.</summary>
        public bool TryRoute(MapPoint link, out FreightRoute route) => TryRoute(link, 0, out route);

        /// <summary>The same for the terminal the goods are booked at (#1363; its key), whichever line serves it there; 0: any but a firm's siding.</summary>
        public bool TryRoute(MapPoint link, long terminal, out FreightRoute route) => TryRoute(link, terminal, false, out route);

        bool TryRoute(MapPoint link, long terminal, bool whole, out FreightRoute route)
        {
            route = default;
            bool found = false;
            long best = 0;
            foreach (FreightRoute r in m_Routes)
            {
                if (r.Leg != WagonloadLeg.Direct) continue;
                long dx = (long)r.Edge.X - link.X, dz = (long)r.Edge.Z - link.Z;
                long d = dx * dx + dz * dz;
                if (d > (long)EdgeSnapMetres * EdgeSnapMetres) continue;
                if (terminal != 0 ? r.YardKey != terminal : r.IsSiding) continue;
                if (whole && r.Service == TerminalServiceKind.Parcels) continue;
                if (!found || d < best)
                {
                    found = true;
                    best = d;
                    route = r;
                }
            }

            return found || (terminal != 0 && TryByYard(terminal, link, out route));
        }

        /// <summary>
        /// The service for goods booked at no terminal in particular: of those at the link's railway end the one whose terminal
        /// takes the good (<see cref="FreightRouting.Choose"/>), without asking for room; where none does, any
        /// but a parcel terminal's, whose trains would leave them behind, since the goods are on their way already.
        /// </summary>
        public bool TryRoute(MapPoint link, GoodDef good, MapPoint firm, FreightDirection direction, out FreightRoute route)
        {
            List<RouteCandidate> at = CandidatesAt(link);
            int best = at.Exists(c => c.Work != null) ? FreightRouting.Choose(at, good, firm, -1, direction, null) : -1;
            return best < 0 ? TryRoute(link, 0, true, out route) : at[best].ByYard ? TryByYard(at[best].Key, link, out route) : TryLine(at[best].Line, out route);
        }

        /// <summary>The service for parcels (#1363) whose own terminal has none now: the nearest other parcel terminal's, or false.</summary>
        public bool TryParcelRoute(MapPoint link, GoodDef good, MapPoint firm, out FreightRoute route)
        {
            route = default;
            List<RouteCandidate> at = CandidatesAt(link);
            int best = FreightRouting.ChooseParcels(at, good, firm, null);
            return best >= 0 && TryLine(at[best].Line, out route);
        }

        /// <summary>
        /// The services at a rail link's railway end, as <see cref="FreightRouting.Choose"/> asks for them, by line number; then
        /// the terminals that have none there but reach it by a sorting yard (#1364).
        /// </summary>
        public List<RouteCandidate> CandidatesAt(MapPoint link)
        {
            var at = new List<RouteCandidate>();
            foreach (FreightRoute r in m_Routes)
            {
                if (r.Leg != WagonloadLeg.Direct) continue;
                long dx = (long)r.Edge.X - link.X, dz = (long)r.Edge.Z - link.Z;
                if (dx * dx + dz * dz <= (long)EdgeSnapMetres * EdgeSnapMetres) at.Add(new RouteCandidate { Line = r.Line, Key = r.YardKey, Gate = r.Yard, Work = r.Work });
            }

            AddByYard(at, link);
            return at;
        }

        /// <summary>
        /// Adds the goods of the book to what lies at each terminal (#1363) and what is on its way there or away: unloaded off a
        /// train and not fetched yet, or brought by lorry and ready to load; else aboard a train or a lorry, or not in yet.
        /// </summary>
        public void AddTo(TerminalStock stock, ulong now)
        {
            foreach (Consignment c in m_Waiting)
            {
                Add(stock, c, !c.IsImport && c.ReadyTick <= now);
                AddAtSeller(stock, c, c.ReadyTick <= now);
            }

            foreach (KeyValuePair<(int line, int run), List<Consignment>> kv in m_Aboard)
            {
                foreach (Consignment c in kv.Value)
                {
                    Add(stock, c, false);
                    AddAtSeller(stock, c, false);
                }
            }

            foreach (FreightUnloaded u in m_Unloaded)
            {
                if (u.Goods.IsImport && !u.Released) Add(stock, u.Goods, true);
            }

            foreach (KeyValuePair<int, Consignment> kv in m_Lorries) Add(stock, kv.Value, false);
        }

        static void Add(TerminalStock stock, in Consignment c, bool there)
        {
            if (LeftByYard(c)) return;
            long terminal = c.ByYard ? c.TerminalKey : c.IsImport ? c.AlightKey : c.BoardKey;
            if (there) stock.AddStock(terminal, c.Stock, c.Good, c.MassKg);
            else stock.AddOnTheWay(terminal, c.Stock, c.Good, c.MassKg);
        }

        // Goods between two sidings (#1364) are at the seller's too until they are at the sorting yard.
        static void AddAtSeller(TerminalStock stock, in Consignment c, bool there)
        {
            if (!c.Between || !c.ByYard || c.BoardKey != c.EndKey) return;
            if (there) stock.AddStock(c.EndKey, c.Stock, c.Good, c.MassKg);
            else stock.AddOnTheWay(c.EndKey, c.Stock, c.Good, c.MassKg);
        }

        bool TryLine(int line, out FreightRoute route) => TryLine(m_Routes, line, out route);

        static bool TryLine(List<FreightRoute> routes, int line, out FreightRoute route)
        {
            foreach (FreightRoute r in routes)
            {
                if (r.Line == line)
                {
                    route = r;
                    return true;
                }
            }

            route = default;
            return false;
        }

        static bool Serves(FreightRoute r, long key) => key == r.YardKey || key == r.EdgeKey;

        // A terminal's number, and so its line's, stays when its last parcel platform goes and goods docks come instead (#1363).
        bool Carries(in Consignment c) => TryLine(c.Line, out FreightRoute r) && (r.Leg != WagonloadLeg.Direct) == c.ByYard && Serves(r, c.BoardKey) && Serves(r, c.AlightKey) && (r.Service == TerminalServiceKind.Parcels) == (c.Stock == StockClass.Parcels && r.Work != null)
            && (!c.ByYard || GoesOn(c));

        /// <summary>
        /// Puts goods whose service no longer carries them on the one that now runs between the same yard and railway end, else
        /// (a drawn terminal) on another of the same yard (#1363): an old yard made into a terminal, or a terminal that one of
        /// two railways no longer goes to, changes line and keeps its goods. Only a service of the same kind takes them.
        /// Between old yards nothing moves: goods are released, as ever.
        /// </summary>
        /// <param name="before">The services as they were; null when not known (a loaded game, a lorry that arrives late).</param>
        /// <param name="sameEnd">Whether the new service goes to the same railway end.</param>
        bool TryMove(List<FreightRoute> before, ref Consignment c, out FreightRoute to, out bool sameEnd)
        {
            to = default;
            sameEnd = false;
            if (c.ByYard) return false; // TryAnew
            FreightRoute was = default;
            long yard = c.IsImport ? c.AlightKey : c.BoardKey;
            bool known = before != null && TryLine(before, c.Line, out was) && WasOf(was, yard);
            // Booked by a sorting yard (#1364): what counts is the railway's end behind it.
            if (known && was.Leg == WagonloadLeg.Trip && EndAt(before, c.IsImport ? c.BoardKey : c.AlightKey) is MapPoint end) was.Edge = end;
            // A terminal has a line for each service (#1363): goods never move to one whose trains leave them behind.
            TerminalServiceKind service = known ? was.Service : c.Stock == StockClass.Parcels ? TerminalServiceKind.Parcels : TerminalServiceKind.Goods;
            bool found = false;
            foreach (FreightRoute r in m_Routes)
            {
                if (r.YardKey != yard || r.Service != service || r.Leg != WagonloadLeg.Direct) continue;
                bool same = known && r.Edge.X == was.Edge.X && r.Edge.Z == was.Edge.Z;
                if ((r.Work == null && (!same || was.Work == null)) || (found && !same)) continue;
                found = true;
                to = r;
                sameEnd = same;
                if (same) break;
            }

            if (!found) return false;
            bool atSiding = c.IsImport && c.AtSiding;
            c.Line = to.Line;
            c.Yard = to.Yard;
            if (atSiding) c.To = c.Yard;
            c.BoardKey = c.IsImport ? to.EdgeKey : to.YardKey;
            c.AlightKey = c.IsImport ? to.YardKey : to.EdgeKey;
            return true;
        }

        // Goods off a train that no longer runs wait again where they got on, at the place they were handed in.
        void WaitAgain(in Consignment c)
        {
            int at = m_Waiting.Count;
            while (at > 0 && m_Waiting[at - 1].Sequence > c.Sequence) at--;
            m_Waiting.Insert(at, c);
        }

        /// <summary>The lorry gates of the freight yard whose gate is at <paramref name="yard"/> (the most any service there has), or 0 when no yard is there.</summary>
        public int LorryGatesAt(MapPoint yard)
        {
            int gates = 0;
            foreach (FreightRoute r in m_Routes)
            {
                if (r.Yard.X == yard.X && r.Yard.Z == yard.Z) gates = Math.Max(gates, r.LorryGates);
            }

            return gates;
        }

        /// <summary>
        /// Hands goods in at their <see cref="Consignment.BoardKey"/>, behind everything already waiting. A lorry may bring them
        /// after their service went: they take the terminal's present one, or are released where it has none. Here it is settled
        /// whether they go by a sorting yard (#1364, RailFreight.Sorting.cs).
        /// </summary>
        public void Consign(Consignment goods)
        {
            goods = Classed(goods);
            goods.Sequence = m_Sequence++;
            Stats.Consigned++;
            if (!TakeIn(ref goods))
            {
                Release(goods);
                return;
            }

            m_Waiting.Add(goods);
            if (goods.ByYard && m_Bound.TryGetValue(goods.AlightKey, out long bound)) m_Bound[goods.AlightKey] = bound + WagonsOf(goods.AlightKey, goods);
        }

        /// <summary>A lorry (traffic agent) taking goods to the yard for a train: they are handed in when it has unloaded (<see cref="TakeLorry"/>).</summary>
        public void AddLorry(int agent, Consignment goods) => m_Lorries[agent] = Classed(goods);

        /// <summary>Goods booked without a class (#1363) with their cargo's: a train made up for one class would leave them behind for good.</summary>
        public static Consignment Classed(Consignment goods)
        {
            if (goods.Stock == StockClass.None) goods.Stock = StockClasses.Of(goods.Cargo);
            return goods;
        }

        /// <summary>The goods a lorry carries to the yard, forgotten; false when it carries none for a train.</summary>
        public bool TakeLorry(int agent, out Consignment goods)
        {
            if (m_Lorries.TryGetValue(agent, out goods))
            {
                m_Lorries.Remove(agent);
                return true;
            }

            return false;
        }

        /// <summary>The goods a lorry carries to the yard, still aboard; false when it carries none for a train.</summary>
        public bool TryLorry(int agent, out Consignment goods) => m_Lorries.TryGetValue(agent, out goods);

        /// <summary>Lorries on their way to a yard, by agent (read only).</summary>
        public IEnumerable<int> LorryAgents => m_Lorries.Keys;

        /// <summary>Forgets lorries the traffic no longer has (a loaded game whose vehicles were not put back): their goods were delivered as the carrier lost them.</summary>
        public void KeepLorries(Func<int, bool> alive)
        {
            var gone = new List<int>();
            foreach (int agent in m_Lorries.Keys)
            {
                if (!alive(agent)) gone.Add(agent);
            }

            foreach (int agent in gone) m_Lorries.Remove(agent);
        }

        /// <summary>Kilograms aboard a train.</summary>
        public long AboardKg(int line, int run)
        {
            if (!m_Aboard.TryGetValue((line, run), out List<Consignment> list)) return 0;
            long kg = 0;
            foreach (Consignment c in list) kg += c.MassKg;
            return kg;
        }

        /// <summary>Kilograms of a class aboard a train (#1364: a mixed one has each in its own wagons).</summary>
        public long AboardKg(int line, int run, StockClass stock)
        {
            if (!m_Aboard.TryGetValue((line, run), out List<Consignment> list)) return 0;
            long kg = 0;
            foreach (Consignment c in list)
            {
                if (c.Stock == stock) kg += c.MassKg;
            }

            return kg;
        }

        /// <summary>Kilograms aboard a train by class (#1694), by <see cref="StockClass"/>.</summary>
        public long[] AboardByClass(int line, int run) => ByClass(line, run, null);

        /// <summary>The same of those that get off at a stop.</summary>
        public long[] ToUnloadByClass(int line, int run, long stopKey) => ByClass(line, run, stopKey);

        long[] ByClass(int line, int run, long? stopKey)
        {
            var kg = new long[StockClasses.Count];
            if (!m_Aboard.TryGetValue((line, run), out List<Consignment> list)) return kg;
            foreach (Consignment c in list)
            {
                if (stopKey == null || c.AlightKey == stopKey) kg[(int)c.Stock] += c.MassKg;
            }

            return kg;
        }

        /// <summary>Kilograms aboard a train that get off at a stop.</summary>
        public long KgToUnload(int line, int run, long stopKey)
        {
            if (!m_Aboard.TryGetValue((line, run), out List<Consignment> list)) return 0;
            long kg = 0;
            foreach (Consignment c in list)
            {
                if (c.AlightKey == stopKey) kg += c.MassKg;
            }

            return kg;
        }

        /// <summary>Kilograms waiting for a service (at either end).</summary>
        public long WaitingKg(int line)
        {
            long kg = 0;
            foreach (Consignment c in m_Waiting)
            {
                if (c.Line == line) kg += c.MassKg;
            }

            return kg;
        }

        /// <summary>Kilograms of a class waiting for a service at one of its stops (#1363).</summary>
        public long WaitingKg(int line, long stopKey, StockClass stock)
        {
            long kg = 0;
            foreach (Consignment c in m_Waiting)
            {
                if (c.Line == line && c.BoardKey == stopKey && c.Stock == stock) kg += c.MassKg;
            }

            return kg;
        }

        /// <summary>The game's goods by id, for the dangerous classes that must stay apart on a train (<see cref="TrainFormation"/>); null: none are known.</summary>
        public Func<string, GoodDef> Goods;

        uint ClassesOf(in Consignment c) => Goods == null || string.IsNullOrEmpty(c.Good) ? 0 : Goods(c.Good)?.UnClasses ?? 0;

        /// <summary>Takes off a train the goods for a stop; they are unloaded at <paramref name="doneTick"/>. Returns their kilograms.</summary>
        /// <param name="real">How many real trains it stands for (#1694), for what a sorting yard need not sort.</param>
        public long Unload(int line, int run, long stopKey, ulong doneTick, int real = 1)
        {
            if (!m_Aboard.TryGetValue((line, run), out List<Consignment> list)) return 0;
            long kg = 0;
            m_Bound.Clear();
            List<Consignment> toSort = null;
            for (int i = 0; i < list.Count; i++)
            {
                Consignment c = list[i];
                if (c.AlightKey != stopKey) continue;
                kg += c.MassKg;
                list.RemoveAt(i--);
                if (c.AlightKey != c.LastKey)
                {
                    (toSort ??= new List<Consignment>()).Add(c);
                    continue;
                }

                Stats.KgCarried += c.MassKg;
                AsWhole(ref c);
                m_Unloaded.Add(new FreightUnloaded { Goods = c, Tick = doneTick });
            }

            if (list.Count == 0) m_Aboard.Remove((line, run));
            if (toSort != null) Sort(toSort, stopKey, doneTick, real);
            return kg;
        }

        /// <summary>
        /// Loads a train at a stop with the goods waiting there for its service
        /// and ready by <paramref name="now"/>, first handed in first, up to
        /// <paramref name="capacityKg"/> aboard. Goods that do not all fit are
        /// split: what fits goes, the rest keeps its place for the next train.
        /// With <paramref name="only"/>, only goods of that cargo (a timber
        /// train, #939); the others keep their places. Returns the kilograms loaded.
        /// </summary>
        public long Load(int line, int run, long stopKey, ulong now, long capacityKg, CargoClass? only = null) =>
            Load(line, run, stopKey, now, capacityKg, only, StockClass.None, 0, RailFreight.KgPerWagon, 4, RailFreight.WagonMetres);

        /// <summary>
        /// The same for a train made up for one class of goods (#1363), <paramref name="only"/>; None: any. Its wagons say how
        /// far explosives can be kept from what burns; goods that cannot join it wait for the next train.
        /// </summary>
        public long Load(int line, int run, long stopKey, ulong now, long capacityKg, StockClass only, int wagons, long wagonKg, int wagonAxles, float wagonMetres) =>
            Load(line, run, stopKey, now, capacityKg, null, only, wagons, wagonKg, wagonAxles, wagonMetres);

        long Load(int line, int run, long stopKey, ulong now, long capacityKg, CargoClass? only, StockClass stock, int wagons, long wagonKg, int wagonAxles, float wagonMetres)
        {
            m_Bound.Clear();
            if (wagonKg <= 0) wagonKg = RailFreight.KgPerWagon;
            if (wagons <= 0) wagons = (int)Math.Min(RailFreight.MaxWagons, Math.Max(1, capacityKg / wagonKg));
            List<(uint classes, long kg)> dangerous = null;
            long room = capacityKg - AboardKg(line, run);
            long kg = 0;
            List<Consignment> aboard = null;
            for (int i = 0; i < m_Waiting.Count && room > 0; i++)
            {
                Consignment c = m_Waiting[i];
                if (c.Line != line || c.BoardKey != stopKey || c.ReadyTick > now) continue;
                if (only.HasValue && c.Cargo != only.Value) continue;
                if (stock != StockClass.None && c.Stock != stock) continue;
                // Only a train with explosives aboard or waiting is formed with care; any other fills by weight alone.
                long fits = room;
                if (Goods != null)
                {
                    dangerous ??= LoadsOf(line, run, stock);
                    uint classes = ClassesOf(c);
                    if ((classes & UnClassSet.Explosives) != 0 || HasExplosives(dangerous))
                        fits = Math.Min(room, TrainFormation.RoomKg(dangerous, classes, Math.Min(c.MassKg, room), wagons, wagonKg, wagonAxles, wagonMetres));
                    if (fits <= 0) continue;
                    dangerous.Add((classes, Math.Min(c.MassKg, fits)));
                }

                if (aboard == null && !m_Aboard.TryGetValue((line, run), out aboard))
                {
                    aboard = new List<Consignment>();
                    m_Aboard[(line, run)] = aboard;
                }

                if (c.MassKg <= fits)
                {
                    aboard.Add(c);
                    room -= c.MassKg;
                    kg += c.MassKg;
                    m_Waiting.RemoveAt(i--);
                    continue;
                }

                // Part of it fills the train (or the wagons it may be in); the rest waits, first in line for the next one.
                Consignment part = c;
                part.MassKg = fits;
                c.MassKg -= fits;
                m_Waiting[i] = c;
                aboard.Add(part);
                kg += fits;
                room -= fits;
                m_Splits.Add(c.Shipment);
                Stats.Splits++;
            }

            if (kg > 0) Stats.Loadings++;
            return kg;
        }

        // Goods of a class are in trains of their own (#1694): those of another than the one being loaded do not count.
        List<(uint classes, long kg)> LoadsOf(int line, int run, StockClass stock)
        {
            var loads = new List<(uint, long)>();
            if (m_Aboard.TryGetValue((line, run), out List<Consignment> list))
            {
                foreach (Consignment c in list)
                {
                    if (stock == StockClass.None || c.Stock == StockClass.None || c.Stock == stock) loads.Add((ClassesOf(c), c.MassKg));
                }
            }

            return loads;
        }

        static bool HasExplosives(List<(uint classes, long kg)> loads)
        {
            foreach ((uint classes, long kg) in loads)
            {
                if (kg > 0 && (classes & UnClassSet.Explosives) != 0) return true;
            }

            return false;
        }

        /// <summary>
        /// Adds what came off trains (and was released) since the last call, in
        /// that order, and the shipments split since (one entry a split: one
        /// more part of that shipment to arrive). Forgets them.
        /// </summary>
        public void TakeUnloaded(List<FreightUnloaded> into, List<long> splits)
        {
            into.AddRange(m_Unloaded);
            m_Unloaded.Clear();
            splits?.AddRange(m_Splits);
            m_Splits.Clear();
        }

        /// <summary>Moves goods the services no longer carry to the one that does now, and releases the rest (see <see cref="SetRoutes"/>).</summary>
        void Reconcile(List<FreightRoute> before)
        {
            m_Bound.Clear();
            for (int i = 0; i < m_Waiting.Count; i++)
            {
                Consignment c = m_Waiting[i];
                if (Carries(c)) continue;
                if (TryMove(before, ref c, out _, out _) || TryAnew(before, ref c))
                {
                    m_Waiting[i] = c;
                    continue;
                }

                Release(c);
                m_Waiting.RemoveAt(i--);
            }

            // What a lorry carries for a service that went, with none in its place, is settled as it gets there (Consign).
            foreach (int agent in new List<int>(m_Lorries.Keys))
            {
                Consignment c = m_Lorries[agent];
                if (!Carries(c) && !BookedByYard(c) && TryMove(before, ref c, out _, out _)) m_Lorries[agent] = c;
            }

            var gone = new List<(int line, int run)>();
            var stayed = new List<(int line, int run, Consignment goods)>();
            foreach (KeyValuePair<(int line, int run), List<Consignment>> kv in m_Aboard)
            {
                bool keep = TryLine(kv.Key.line, out FreightRoute r) && kv.Key.run < r.Trains;
                List<Consignment> list = kv.Value;
                for (int i = 0; i < list.Count; i++)
                {
                    if (keep && Serves(r, list[i].AlightKey)) continue;
                    Consignment c = list[i];
                    if (!TryMove(before, ref c, out FreightRoute to, out bool sameEnd))
                    {
                        if (TryAnew(before, ref c)) WaitAgain(c);
                        else Release(c);
                    }

                    // The same train under a new number (BusService.Renumbered) keeps its goods; those of any other wait again.
                    else if (sameEnd && kv.Key.run < to.Trains && !TryLine(before, to.Line, out _)) stayed.Add((to.Line, kv.Key.run, c));
                    else WaitAgain(c);
                    list.RemoveAt(i--);
                }

                if (list.Count == 0) gone.Add(kv.Key);
            }

            foreach ((int line, int run) k in gone) m_Aboard.Remove(k);
            foreach ((int line, int run, Consignment goods) in stayed)
            {
                if (!m_Aboard.TryGetValue((line, run), out List<Consignment> aboard)) m_Aboard[(line, run)] = aboard = new List<Consignment>();
                aboard.Add(goods);
            }
        }

        void Release(Consignment c)
        {
            AsWhole(ref c);
            m_Unloaded.Add(new FreightUnloaded { Goods = c, Tick = 0, Released = true });
            Stats.Released++;
        }

        /// <summary>Everything gone (a new game).</summary>
        public void Clear()
        {
            m_Routes.Clear();
            ClearState();
        }

        void ClearState()
        {
            m_Handed.Clear();
            m_Bound.Clear();
            m_Waiting.Clear();
            m_Aboard.Clear();
            m_Unloaded.Clear();
            m_Splits.Clear();
            m_Lorries.Clear();
            Sorting.Clear();
            m_Sequence = 0;
            Stats.Shipments = Stats.Consigned = Stats.Loadings = Stats.Splits = Stats.Released = 0;
            Stats.KgCarried = 0;
        }

        // ------------------------------------------------------------ saved games

        /// <summary>
        /// The layout of the newest books: 1 as they were first saved, 2 with each good's id and class (#1363), 3 with the way of
        /// goods by a sorting yard and the yards' queues (#1364). Three save sections hold a book, so it has a number of its own,
        /// which each knows from its own version; ships and planes, whose goods no yard sorts, keep to layout 2.
        /// </summary>
        public const byte BookLayout = 3;

        internal const int GoodIdBytes = 256;

        /// <summary>Writes the goods waiting, aboard, unloaded and on lorries to the yards, and the totals, in a fixed order, in layout 1. The services are not saved: they come from the lines.</summary>
        public void Write(BinaryWriter w) => Write(w, 1);

        /// <summary>The same in a layout, up to <see cref="BookLayout"/>.</summary>
        public void Write(BinaryWriter w, byte layout)
        {
            CheckLayout(layout);
            w.Write(m_Sequence);
            w.Write(Stats.Shipments);
            w.Write(Stats.Consigned);
            w.Write(Stats.Loadings);
            w.Write(Stats.KgCarried);
            w.Write(Stats.Splits);
            w.Write(Stats.Released);

            w.Write(m_Waiting.Count);
            foreach (Consignment c in m_Waiting) WriteGoods(w, c, layout);

            w.Write(m_Aboard.Count);
            foreach (KeyValuePair<(int line, int run), List<Consignment>> kv in m_Aboard)
            {
                w.Write(kv.Key.line);
                w.Write(kv.Key.run);
                w.Write(kv.Value.Count);
                foreach (Consignment c in kv.Value) WriteGoods(w, c, layout);
            }

            w.Write(m_Unloaded.Count);
            foreach (FreightUnloaded u in m_Unloaded)
            {
                WriteGoods(w, u.Goods, layout);
                w.Write(u.Tick);
                w.Write(u.Released);
            }

            w.Write(m_Splits.Count);
            foreach (long s in m_Splits) w.Write(s);

            w.Write(m_Lorries.Count);
            foreach (KeyValuePair<int, Consignment> kv in m_Lorries)
            {
                w.Write(kv.Key);
                WriteGoods(w, kv.Value, layout);
            }

            if (layout >= 3) Sorting.Write(w);
        }

        static void CheckLayout(byte layout)
        {
            if (layout < 1 || layout > BookLayout) throw new InvalidDataException($"The freight goods were saved by a newer version of the game (layout {layout}).");
        }

        /// <summary>Reads what <see cref="Write(BinaryWriter)"/> wrote, layout 1, in place of what there was; goods the services built so far no longer carry are released.</summary>
        public void Read(BinaryReader r) => Read(r, 1);

        /// <summary>The same in a layout. Goods of layout 1 have no id, and their class comes from their cargo; before layout 3 none went by a sorting yard.</summary>
        public void Read(BinaryReader r, byte layout)
        {
            CheckLayout(layout);
            ClearState();
            m_Sequence = r.ReadInt64();
            Stats.Shipments = r.ReadInt32();
            Stats.Consigned = r.ReadInt32();
            Stats.Loadings = r.ReadInt32();
            Stats.KgCarried = r.ReadInt64();
            Stats.Splits = r.ReadInt32();
            Stats.Released = r.ReadInt32();

            int waiting = r.ReadInt32();
            for (int i = 0; i < waiting; i++) m_Waiting.Add(ReadGoods(r, layout));

            int trains = r.ReadInt32();
            for (int i = 0; i < trains; i++)
            {
                int line = r.ReadInt32();
                int run = r.ReadInt32();
                int count = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 1, what: "a train's goods");
                var list = new List<Consignment>(count);
                for (int k = 0; k < count; k++) list.Add(ReadGoods(r, layout));
                if (count > 0) m_Aboard[(line, run)] = list;
            }

            int unloaded = r.ReadInt32();
            for (int i = 0; i < unloaded; i++)
            {
                Consignment c = ReadGoods(r, layout);
                ulong tick = r.ReadUInt64();
                m_Unloaded.Add(new FreightUnloaded { Goods = c, Tick = tick, Released = r.ReadBoolean() });
            }

            int splits = r.ReadInt32();
            for (int i = 0; i < splits; i++) m_Splits.Add(r.ReadInt64());

            int lorries = r.ReadInt32();
            for (int i = 0; i < lorries; i++)
            {
                int agent = r.ReadInt32();
                m_Lorries[agent] = ReadGoods(r, layout);
            }

            if (layout >= 3) Sorting.Read(r);
            Reconcile(null);
        }

        /// <summary>Writes goods that are in no book now, as those of a lorry on its way to a yard that is not drawn (#1694), with the layout they are in.</summary>
        public static void WriteLoose(BinaryWriter w, in Consignment goods)
        {
            w.Write(BookLayout);
            WriteGoods(w, goods, BookLayout);
        }

        /// <summary>Reads what <see cref="WriteLoose"/> wrote.</summary>
        public static Consignment ReadLoose(BinaryReader r)
        {
            byte layout = r.ReadByte();
            if (layout < 1 || layout > BookLayout) throw new InvalidDataException($"The freight goods were saved by a newer version of the game (layout {layout}).");
            return ReadGoods(r, layout);
        }

        static void WriteGoods(BinaryWriter w, in Consignment c, byte layout)
        {
            w.Write(c.Shipment);
            w.Write(c.MassKg);
            w.Write((byte)c.Cargo);
            w.Write(c.ToFirm);
            w.Write(c.LinkId);
            w.Write(c.To.X);
            w.Write(c.To.Z);
            w.Write(c.Yard.X);
            w.Write(c.Yard.Z);
            w.Write(c.Line);
            w.Write(c.BoardKey);
            w.Write(c.AlightKey);
            w.Write(c.ReadyTick);
            w.Write(c.Sequence);
            if (layout < 2) return;
            w.Write(c.Good ?? string.Empty);
            w.Write((byte)c.Stock);
            if (layout < 3) return;
            w.Write(c.TerminalKey);
            w.Write(c.EndKey);
        }

        static Consignment ReadGoods(BinaryReader r, byte layout)
        {
            var c = new Consignment
            {
                Shipment = r.ReadInt64(),
                MassKg = r.ReadInt64(),
                Cargo = (CargoClass)r.ReadByte(),
                ToFirm = r.ReadInt32(),
                LinkId = r.ReadInt32(),
            };
            int tx = r.ReadInt32();
            c.To = new MapPoint(tx, r.ReadInt32());
            int yx = r.ReadInt32();
            c.Yard = new MapPoint(yx, r.ReadInt32());
            c.Line = r.ReadInt32();
            c.BoardKey = r.ReadInt64();
            c.AlightKey = r.ReadInt64();
            c.ReadyTick = r.ReadUInt64();
            c.Sequence = r.ReadInt64();
            c.Good = layout < 2 ? string.Empty : global::OpenSquare.Core.Saving.BoundedRead.String(r, GoodIdBytes);
            if (layout >= 2) c.Stock = (StockClass)r.ReadByte();
            if (!StockClasses.IsValid(c.Stock)) throw new InvalidDataException("The save is damaged (a load's class).");
            if (layout >= 3)
            {
                c.TerminalKey = r.ReadInt64();
                c.EndKey = r.ReadInt64();
                if ((c.TerminalKey == 0) != (c.EndKey == 0)) throw new InvalidDataException("The save is damaged (a load's way by a sorting yard).");
            }

            return Classed(c);
        }
    }
}
