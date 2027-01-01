using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What a part of an airport built from parts is (issue #1415; docs/AVIATION.md
    /// "Parts"). Part of the save format (by value): new kinds go at the end. The
    /// later issues add their kinds here: navaids and tower tiers (#1418),
    /// terminal processors, piers and landside (#1416), ground vehicle depots and
    /// apron roads (#1417), cargo sheds (#1421), heliport pads (#1423), water
    /// runways (#1424); a second runway is another <see cref="Runway"/> (#1419).
    /// </summary>
    public enum AirportPartKind : byte
    {
        /// <summary>Two points: its ends (A, then B); width; letter; each end's approach.</summary>
        Runway = 0,

        /// <summary>A polyline of its centre line; its design letter; a rapid exit when flagged.</summary>
        Taxiway = 1,

        /// <summary>A polygon of paved apron, the stands and their taxilanes on it.</summary>
        Apron = 2,

        /// <summary>One point (its middle) and the nose's heading; its kind, letter and bridges.</summary>
        Stand = 3,

        /// <summary>
        /// The terminal: one point and a facing, a footprint (width, depth) and its
        /// busy-hour passengers. One simple part for now; #1416 splits it into a
        /// processor hall, piers and landside parts that take its place.
        /// </summary>
        Terminal = 4,

        /// <summary>The control tower: one point; its eye height (<see cref="AirportPart.Value"/>, metres).</summary>
        Tower = 5,

        /// <summary>The rescue and fire-fighting station: one point; its category (<see cref="AirportPart.Value"/>, 1 to 10).</summary>
        FireStation = 6,

        /// <summary>A remote de-icing pad: one point, the letter it takes.</summary>
        DeIcingPad = 7,

        /// <summary>The fuel farm: one point and a footprint; its storage (<see cref="AirportPart.Value"/>, m³) in its tanks (<see cref="AirportPart.Count"/>).</summary>
        FuelFarm = 8,

        /// <summary>A hydrant line: a polyline drawn like a pipe from the farm; each stand on it has a pit.</summary>
        HydrantLine = 9,

        /// <summary>A bowser bay: one point where the refuellers (<see cref="AirportPart.Count"/>) park and fill.</summary>
        BowserBay = 10,

        /// <summary>A maintenance hangar: one point and a footprint; the letter it takes.</summary>
        Hangar = 11,

        /// <summary>A windsock: one point; <see cref="AirportPart.Value"/> 1 for a lit one on a mast (needed at night, #1418).</summary>
        Windsock = 12,

        // ---- Terminals from parts (issue #1416; docs/AVIATION.md "Terminals"; AirportTerminals.cs).
        // Their own block of values, 40 to 59, so the other airport issues' kinds never clash with them.

        /// <summary>The processor hall: one point and a facing (its airside front), a footprint snapped to 18 × 36 m bays (decision AC15); its levels (<see cref="AirportPart.Value"/>, 1 to 3); <see cref="AirportPart.International"/>.</summary>
        ProcessorHall = 40,

        /// <summary>Check-in desks (<see cref="AirportPart.Count"/>), a module of the hall whose footprint holds its point (decision AT1).</summary>
        CheckIn = 41,

        /// <summary>Bag drops (<see cref="AirportPart.Count"/>), a module of the hall.</summary>
        BagDrop = 42,

        /// <summary>Security lanes (<see cref="AirportPart.Count"/>), a module of the hall.</summary>
        Security = 43,

        /// <summary>Passport and customs desks (<see cref="AirportPart.Count"/>), a module of the hall (decision AT2).</summary>
        Passport = 44,

        /// <summary>Baggage reclaim belts (<see cref="AirportPart.Count"/>); letter D and up: wide-body belts.</summary>
        Reclaim = 45,

        /// <summary>Shops and food (<see cref="AirportPart.Count"/>: m² of floor), a module of a hall or satellite (decision AT3).</summary>
        Retail = 46,

        /// <summary>A pier: its centre line from the hall (or a satellite) out, its width (<see cref="AirportPart.WidthM"/>), the letter of its gates.</summary>
        Pier = 47,

        /// <summary>A satellite: one point and a facing, a footprint; levels (<see cref="AirportPart.Value"/>). Joined to the hall by a connector or a pier.</summary>
        Satellite = 48,

        /// <summary>A connector between terminal buildings: its centre line; <see cref="AirportPart.PeopleMover"/>, <see cref="AirportPart.Tunnel"/>.</summary>
        Connector = 49,

        /// <summary>A gate lounge: one point (on a hall's, pier's or satellite's face) and its facing; the letter of the aircraft it boards. Contact stands attach to the nearest within the bridges' reach.</summary>
        GateLounge = 50,

        /// <summary>A bus gate: a lounge at apron level whose passengers ride to remote stands.</summary>
        BusGate = 51,

        /// <summary>The kerb at the terminal's forecourt: its line (decision AT4).</summary>
        Kerb = 52,

        /// <summary>A car park: one point and a facing, a footprint; its spaces (<see cref="AirportPart.Count"/>) and levels (<see cref="AirportPart.Value"/>; 1 a surface car park). Parking fees (decision AT4).</summary>
        CarPark = 53,

        /// <summary>The rail or metro hub: one point and a footprint under or beside the hall; a station in it is a terminal entrance (the modular-hub seam, #1367).</summary>
        RailHub = 54,

        /// <summary>Support buildings (decision AT6): one point and a facing, a footprint; jobs, upkeep and grid load. A hotel's rooms are its <see cref="AirportPart.Count"/>.</summary>
        Catering = 55,
        MaintenanceBase = 56,
        Hotel = 57,
        Utilities = 58,
        GaTerminal = 59,

        // Each lane takes its own block of values (the numbers are saved): fuel (issue #1420) from 60.

        /// <summary>
        /// A fuel pipeline (issue #1420): a polyline drawn like a pipe from a fuel farm out of the airport to the
        /// supplier; its flow (<see cref="AirportPart.Value"/>, m³ an hour; 0: the rules'). Priced by its length.
        /// </summary>
        FuelPipeline = 60,

        /// <summary>
        /// An unloading rack for road tankers (issue #1420) at a fuel farm's edge: one point; its racks
        /// (<see cref="AirportPart.Count"/>) and the tankers of its fleet (<see cref="AirportPart.Value"/>).
        /// </summary>
        FuelRack = 61,

        // ---- Seaplane bases (#1424): 100 to 109, kept apart from the other lanes' kinds. See SeaplaneBase.

        /// <summary>A waterlane (water runway): two points, its ends; width (<see cref="AirportPart.WidthM"/>, 0: the rules' preferred).</summary>
        Waterlane = 100,

        /// <summary>A taxi channel: a polyline of its centre line; width.</summary>
        TaxiChannel = 101,

        /// <summary>A turning basin: one point, its middle; its diameter in <see cref="AirportPart.Value"/>, metres.</summary>
        TurningBasin = 102,

        /// <summary>A floating berth: one point and the heading of the aircraft's nose; the longest aircraft it takes, its wingspan in <see cref="AirportPart.Value"/> (m).</summary>
        FloatingBerth = 103,

        /// <summary>A ramp for amphibians: two points, the shore end then the toe in the water; width.</summary>
        Ramp = 104,

        /// <summary>A fuel dock: one point and a heading; takes <see cref="AirportPart.Count"/> aircraft at once.</summary>
        FuelDock = 105,

        // ---- Heliports and vertiports (#1423): the kinds are numbered from 200 so lanes adding kinds beside them keep their own numbers (see HeliportDesign for what each holds).

        /// <summary>A heliport or vertiport pad: its take-off area, touchdown area and safety area round one point; the design helicopter's D in <see cref="AirportPart.SizeX"/>, its height above the ground in <see cref="AirportPart.SizeZ"/>, <see cref="HeliportDesign"/>'s flags in <see cref="AirportPart.Value"/>, the player's cap on movements an hour in <see cref="AirportPart.Count"/>.</summary>
        HeliPad = 200,

        /// <summary>An approach and take-off path of a pad: the pad's part id in <see cref="AirportPart.Value"/>, the heading the helicopters fly in on (<see cref="AirportPart.HeadingDeg"/>).</summary>
        HeliApproach = 201,

        /// <summary>A helicopter stand: one point (a 1.2 D circle), the pad it serves in <see cref="AirportPart.Value"/> (0: any).</summary>
        HeliStand = 202,

        /// <summary>The fire cover of a pad: one point; its category H0 to H3 in <see cref="AirportPart.Value"/>.</summary>
        HeliFireCover = 203,

        /// <summary>A vertiport charger: one point; its power in kW in <see cref="AirportPart.Value"/>, the stand it serves in <see cref="AirportPart.Count"/> (0: any).</summary>
        HeliCharger = 204,
        // ---- Air traffic control and navigation aids (issue #1418; Core/Air/AtcParts.cs says what each is,
        // docs/AVIATION.md "Air traffic control"). Numbered 120 to 139, the block kept for this lane.
        // A part that serves a runway end keeps the runway's part id in Count (0: the first runway) and
        // AtcParts.EndB in Flags for end B.

        /// <summary>An AFIS unit (aerodrome flight information service): one point; its eye height (<see cref="AirportPart.Value"/>, m, 0: 8).</summary>
        AfisUnit = 120,

        /// <summary>A remote tower's camera mast, the tower being worked from a centre off the airport: one point; its height (Value, m, 0: 22).</summary>
        RemoteTowerMast = 121,

        /// <summary>An ILS (localiser beyond the far end, glide path beside the touchdown zone, DME) for one runway end: the localiser's point, then the glide path's.</summary>
        Ils = 122,

        /// <summary>A GBAS ground station: one point; it serves every runway end of the airport.</summary>
        Gbas = 123,

        /// <summary>An RNAV (GNSS) approach procedure for one runway end: no building, a design and survey (one point at the threshold).</summary>
        RnavProcedure = 124,

        /// <summary>Approach lights for one runway end: their grade (Value: 1 simple 420 m, 2 CAT I 900 m, 3 CAT II/III); one point at the threshold.</summary>
        ApproachLights = 125,

        /// <summary>PAPI lights beside one runway end's touchdown zone: one point.</summary>
        Papi = 126,

        /// <summary>A meteorological station (automatic observations, ceilometer): one point.</summary>
        MetStation = 127,

        /// <summary>RVR sensors along one runway: their number (Value, 1 to 3) and one point by the touchdown zone.</summary>
        RvrSensors = 128,

        /// <summary>An approach surveillance radar (primary and secondary): one point; <see cref="AtcParts.Mitigated"/> when wind-turbine mitigation is bought.</summary>
        SurveillanceRadar = 129,

        /// <summary>ADS-B ground stations and multilateration receivers round the field: one point (the main mast).</summary>
        AdsbMlat = 130,

        /// <summary>A surface movement (ground) radar: one point.</summary>
        GroundRadar = 131,

        /// <summary>A VOR/DME beacon: one point.</summary>
        Vor = 132,

        // ---- Ground handling (#1417 follow-up; AirportPlan.Handling.cs): 140 to 159, apart from the other lanes' kinds.

        /// <summary>
        /// An apron service road (decision AG3): a polyline of its centre line, of
        /// the road kind <c>core.apron-service-road</c> (<see cref="AirportPartCatalog.ServiceRoadPreset"/>);
        /// two-way unless <see cref="AirportPart.Count"/> is 1 (one lane). The ground
        /// vehicles drive on these alone; a stand none reaches does not open.
        /// </summary>
        ServiceRoad = 140,

        /// <summary>
        /// A ground vehicle yard, a depot (decision AG4): one point, its gate's
        /// heading and a footprint; the stands it serves (<see cref="AirportPart.Value"/>,
        /// "road serves N", 0: the rules' 10) and its charging bays (<see cref="AirportPart.Count"/>).
        /// Its handler, electric share and fleet size are the plan's <see cref="AirportPlan.YardOf"/>.
        /// </summary>
        GseYard = 141,

        // ---- Air cargo (#1421; Core/Air/AirportCargo.cs says what each is, docs/AVIATION.md "Air cargo"): 160 to 179.

        /// <summary>A cargo shed: one point and a facing (its front on the apron, its back to the roads), a footprint in bays of 18 m; its <see cref="CargoGrade"/> (<see cref="AirportPart.Value"/>).</summary>
        CargoShed = 160,

        // The rooms for special cargo: one point inside a shed; their floor, m² (Count).
        ColdRoom = 161,
        DangerousGoodsRoom = 162,
        AnimalCentre = 163,
        Vault = 164,

        /// <summary>Floor of a shed under customs' seal, for goods over a border: one point inside it, m² (Count).</summary>
        BondedZone = 165,

        /// <summary>An express firm's sort hub: one point and a facing, a footprint in bays; its size (Value, 0 to 2).</summary>
        SortHub = 166,

        /// <summary>An air mail centre: one point and a facing, a footprint in bays.</summary>
        MailCentre = 167,

        /// <summary>A row of truck docks against a cargo building's back: one point, facing away from it; their number (Count).</summary>
        TruckDocks = 168,

        /// <summary>A yard for the lorries, by the city's roads: one point and a facing, a footprint; its bays (Count).</summary>
        LorryYard = 169,

        /// <summary>A high-bay store inside a shed: one point and a facing, a footprint in bays; its shed's grade (Value).</summary>
        HighBay = 170,
    }

    /// <summary>Which values of <see cref="AirportPartKind"/> are parts (the commands refuse the rest).</summary>
    public static class AirportPartKinds
    {
        /// <summary>Whether <paramref name="kind"/> is a defined part kind: every lane's block (#1415 0 to 12, terminals #1416 40 to 59, fuel #1420 60 on, seaplanes #1424 100 on, air cargo #1421 160 on, heliports #1423 200 on).</summary>
        public static bool IsKnown(int kind) => kind >= 0 && kind <= byte.MaxValue && Enum.IsDefined(typeof(AirportPartKind), (byte)kind);
    }

    /// <summary>The kinds of stand (decision AR6). Part of the save format (by value).</summary>
    public enum StandKind : byte
    {
        /// <summary>Nose-in at the terminal with 1 to 3 passenger bridges; pushed back by a tug.</summary>
        Contact = 0,

        /// <summary>Power-in, power-out; passengers walk across the apron.</summary>
        WalkOut = 1,

        /// <summary>A remote stand: passengers by apron bus.</summary>
        Remote = 2,

        /// <summary>A multiple aircraft ramp: one wide-body, or two narrow-bodies side by side on the same frontage.</summary>
        Mars = 3,
    }

    /// <summary>Who employs a part's posts (decision AC4). Only the city's own employers' wages fall on the budget.</summary>
    public enum AirportEmployer : byte
    {
        /// <summary>The airport operator: the city, or a concessionaire.</summary>
        Operator = 0,

        /// <summary>The ground handler (the airport company by default, decision AC7).</summary>
        Handler = 1,

        /// <summary>Air traffic control: the state's air navigation service provider (decision AC6; a contract tower is #1418).</summary>
        Atc = 2,

        /// <summary>Shops and food in the terminal.</summary>
        Shops = 3,

        /// <summary>Cargo handling (#1421).</summary>
        Cargo = 4,

        /// <summary>The fuel supplier.</summary>
        Fuel = 5,

        /// <summary>A firm on airport land (issue #1416): the flight caterer, the maintenance firm, the hotel, a general-aviation operator. Never the city's wages.</summary>
        Tenant = 6,

        /// <summary>The state's border and customs officers at the passport desks (issue #1416, decision AT2). Never the city's wages.</summary>
        Border = 7,
    }

    /// <summary>Who runs the airport (decision AC6). Part of the save format (by value).</summary>
    public enum AirportOwnership : byte
    {
        /// <summary>The city owns and runs it: it pays the upkeep and its operator's wages and keeps the charges.</summary>
        City = 0,

        /// <summary>Conceded to an operator: the operator pays upkeep and wages and keeps the charges, and pays the city a fee.</summary>
        Concession = 1,
    }

    /// <summary>
    /// One part of an airport (issue #1415): its kind, its geometry on the map
    /// (map metres, X east, Z north) and what it is. Parts carry their own price,
    /// build time and opening day (decision AN2: each opens when done, and works
    /// never close a part in use). Part of the save format through
    /// <see cref="AirportPlan"/>.
    /// </summary>
    public sealed partial class AirportPart
    {
        /// <summary>Flags (<see cref="Flags"/>).</summary>
        public const byte RapidExit = 1, Hydrant = 2, LegacySize = 4, PrecisionA = 8, PrecisionB = 16, InstrumentA = 32, InstrumentB = 64;

        /// <summary>A stand for freighters only (issue #1421): the same bit as a runway's <see cref="PrecisionA"/>, so ask <see cref="AirportCargo.IsFreighterStand"/>.</summary>
        public const byte Freighter = 8;

        /// <summary>Flags of the terminal parts (issue #1416), each its own kind's: a hall that takes international flights (decision AT2); a connector that is a people mover, or runs in a tunnel.</summary>
        public const byte International = 1, PeopleMover = 1, Tunnel = 2;
        /// <summary>A fuel farm's bund, sized at the rules' share of its largest tank (issue #1420): a farm without it is refused.</summary>
        public const byte Bunded = 128;

        /// <summary>From 1, unique in its airport, never reused there.</summary>
        public int Id;

        public AirportPartKind Kind;

        /// <summary>Its geometry: a runway's two ends, a taxiway's or hydrant line's centre line, an apron's outline, a building's or a stand's middle.</summary>
        public List<(float x, float z)> Points = new List<(float x, float z)>();

        /// <summary>A runway's or taxiway's paved width, metres (0: from its letter).</summary>
        public float WidthM;

        /// <summary>A building's or stand's heading (its front, or the parked nose), degrees clockwise from north.</summary>
        public float HeadingDeg;

        /// <summary>The letter it is designed for (runway, taxiway, stand, pad, hangar).</summary>
        public CodeLetter Letter = CodeLetter.C;

        /// <summary>A stand's kind and its passenger bridges (contact: 1 to 3).</summary>
        public StandKind Stand;

        public byte Bridges;

        /// <summary><see cref="RapidExit"/> (taxiway), <see cref="Hydrant"/> (stand with a pit), <see cref="LegacySize"/> (a stand of an old airport, 45 m apart), the runway ends' approaches.</summary>
        public byte Flags;

        /// <summary>A building's footprint across its front and deep, metres (0: its model's).</summary>
        public float SizeX, SizeZ;

        /// <summary>Kind's own number: a tower's eye height (m), a fire station's category, a fuel farm's storage (m³), a terminal's busy-hour passengers.</summary>
        public int Value;

        /// <summary>Kind's own count: a fuel farm's tanks (0: by its storage), a bowser bay's refuellers, a fire station's tenders, a fuel rack's racks.</summary>
        public int Count;

        /// <summary>What it cost, cents (0: the scenario editor's, or converted from an old airport).</summary>
        public long CostCents;

        /// <summary>The calendar day it opens (<see cref="long.MinValue"/>: open from the start).</summary>
        public long OpensDay = long.MinValue;

        /// <summary>The model it is drawn with, as &lt;package id&gt;/&lt;asset id&gt; (empty: the kind's).</summary>
        public string AssetId = string.Empty;

        public bool Has(byte flag) => (Flags & flag) != 0;

        public void Set(byte flag, bool on) => Flags = on ? (byte)(Flags | flag) : (byte)(Flags & ~flag);

        /// <summary>Whether it is open on day <paramref name="day"/>.</summary>
        public bool IsOpenOn(long day) => OpensDay == long.MinValue || (day != long.MinValue && day >= OpensDay);

        /// <summary>A runway end's approach (0: end A, 1: end B).</summary>
        public ApproachKind Approach(int end)
        {
            byte precision = end == 0 ? PrecisionA : PrecisionB, instrument = end == 0 ? InstrumentA : InstrumentB;
            return Has(precision) ? ApproachKind.Precision : Has(instrument) ? ApproachKind.NonPrecision : ApproachKind.Visual;
        }

        public void SetApproach(int end, ApproachKind kind)
        {
            Set(end == 0 ? PrecisionA : PrecisionB, kind == ApproachKind.Precision);
            Set(end == 0 ? InstrumentA : InstrumentB, kind == ApproachKind.NonPrecision);
        }

        /// <summary>The best approach of either end.</summary>
        public ApproachKind BestApproach => (ApproachKind)Math.Max((int)Approach(0), (int)Approach(1));

        /// <summary>Its first point (a building's or stand's middle).</summary>
        public (float x, float z) At => Points.Count > 0 ? Points[0] : (0f, 0f);

        /// <summary>The length along its points, metres.</summary>
        public float Length
        {
            get
            {
                float l = 0f;
                for (int i = 1; i < Points.Count; i++)
                {
                    float dx = Points[i].x - Points[i - 1].x, dz = Points[i].z - Points[i - 1].z;
                    l += (float)Math.Sqrt(dx * dx + dz * dz);
                }

                return l;
            }
        }

        public AirportPart Clone()
        {
            var p = (AirportPart)MemberwiseClone();
            p.Points = new List<(float x, float z)>(Points);   // MemberwiseClone shares the list
            return p;
        }

        public override string ToString() => $"{Kind} #{Id}";
    }

    /// <summary>
    /// The parts an airport is built from (issue #1415; docs/AVIATION.md
    /// "Parts"): every part, the next part's id, who runs it and its region's
    /// rule choices. Version 1 has one runway; the list holds more for #1419.
    /// An old airport has none (it is legacy, <see cref="Airport.IsLegacy"/>)
    /// until it is converted (<see cref="FromLegacy"/>). Saved by
    /// <see cref="Write"/> and <see cref="Read"/> inside the airport book.
    /// </summary>
    public sealed partial class AirportPlan
    {
        /// <summary>
        /// Layout written by <see cref="Write"/>; <see cref="Read"/> reads it and every older one.
        /// 2: the fuel stock and its supply (<see cref="Fuel"/>, issue #1420). An older plan's fuel farms count as
        /// bunded (their bund was never asked for) and its stock starts when it is next stepped.
        /// 3: the ground handling block after the fuel (#1417 follow-up, <see cref="WriteHandling"/>).
        /// 4: the cargo block after that (<see cref="Cargo"/>, issue #1421).
        /// </summary>
        public const int FormatVersion = 4;

        public readonly List<AirportPart> Parts = new List<AirportPart>();

        public int NextPartId { get; private set; } = 1;

        public AirportOwnership Ownership;

        /// <summary>
        /// Whether the city pays a contract tower's staff instead of the state's
        /// air navigation service, which charges the operator a fee for each
        /// landing (decision AC6, issue #1418; <see cref="AtcRules.AnspFeeCentsPerLanding"/>).
        /// </summary>
        public bool ContractTower;

        /// <summary>The fuel stock, the demand it has met and the supply that is down (issue #1420; <see cref="AirportFuel"/>).</summary>
        public AirportFuelState Fuel = new AirportFuelState();

        /// <summary>Adds a part, giving it the next id. Returns it. A ground vehicle yard moves a plan on counted vehicles to yards (#1417 follow-up).</summary>
        public AirportPart Add(AirportPart part)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            part.Id = NextPartId++;
            Parts.Add(part);
            if (part.Kind == AirportPartKind.GseYard) Ground = AirportGround.Yards;
            return part;
        }

        /// <summary>Removes a part by id (and a yard's handling record); whether it was there.</summary>
        public bool Remove(int id)
        {
            m_Yards.Remove(id);
            return Parts.RemoveAll(p => p.Id == id) > 0;
        }

        public AirportPart Find(int id)
        {
            foreach (AirportPart p in Parts)
            {
                if (p.Id == id) return p;
            }

            return null;
        }

        /// <summary>The parts of a kind, in id order.</summary>
        public IEnumerable<AirportPart> Of(AirportPartKind kind)
        {
            foreach (AirportPart p in Parts)
            {
                if (p.Kind == kind) yield return p;
            }
        }

        /// <summary>The first part of a kind, or null.</summary>
        public AirportPart First(AirportPartKind kind)
        {
            foreach (AirportPart p in Parts)
            {
                if (p.Kind == kind) return p;
            }

            return null;
        }

        public int Count(AirportPartKind kind)
        {
            int n = 0;
            foreach (AirportPart p in Parts)
            {
                if (p.Kind == kind) n++;
            }

            return n;
        }

        /// <summary>The stands, in id order (which is the order the flights number them: they keep their places).</summary>
        public List<AirportPart> Stands()
        {
            var list = new List<AirportPart>();
            foreach (AirportPart p in Parts)
            {
                if (p.Kind == AirportPartKind.Stand) list.Add(p);
            }

            return list;
        }

        /// <summary>The price of every part together, cents.</summary>
        public long CostCents
        {
            get
            {
                long sum = 0;
                foreach (AirportPart p in Parts) sum += p.CostCents;
                return sum;
            }
        }

        /// <summary>Opens every part still being built on day <paramref name="today"/>; whether there was one.</summary>
        public bool OpenAll(long today)
        {
            bool any = false;
            foreach (AirportPart p in Parts)
            {
                if (p.IsOpenOn(today)) continue;
                p.OpensDay = long.MinValue;
                any = true;
            }

            return any;
        }

        /// <summary>The day the last part opens (<see cref="long.MinValue"/> when all are open from the start).</summary>
        public long LastOpensDay
        {
            get
            {
                long last = long.MinValue;
                foreach (AirportPart p in Parts) last = Math.Max(last, p.OpensDay);
                return last;
            }
        }

        public AirportPlan Clone()
        {
            var copy = new AirportPlan { NextPartId = NextPartId, Ownership = Ownership, ContractTower = ContractTower, Fuel = Fuel.Clone() };
            foreach (AirportPart p in Parts) copy.Parts.Add(p.Clone());
            CopyHandlingTo(copy);
            copy.Cargo = Cargo.Clone();
            return copy;
        }

        // ---------------------------------------------------------------- save

        /// <summary>
        /// Writes the plan: its format, the next part id, the ownership and the
        /// contract-tower flag, then each part in order: id, kind, flags, letter,
        /// stand kind, bridges, width, heading, footprint, value, count, price,
        /// opening day, model, then its points; (format 2) the fuel state,
        /// (format 3) the ground handling and (format 4) the cargo at the end.
        /// </summary>
        public void Write(BinaryWriter w)
        {
            w.Write(FormatVersion);
            w.Write(NextPartId);
            w.Write((byte)Ownership);
            w.Write(ContractTower);
            w.Write(Parts.Count);
            foreach (AirportPart p in Parts)
            {
                w.Write(p.Id);
                w.Write((byte)p.Kind);
                w.Write(p.Flags);
                w.Write((byte)p.Letter);
                w.Write((byte)p.Stand);
                w.Write(p.Bridges);
                w.Write(p.WidthM);
                w.Write(p.HeadingDeg);
                w.Write(p.SizeX);
                w.Write(p.SizeZ);
                w.Write(p.Value);
                w.Write(p.Count);
                w.Write(p.CostCents);
                w.Write(p.OpensDay);
                w.Write(p.AssetId ?? "");
                w.Write(p.Points.Count);
                foreach ((float x, float z) in p.Points)
                {
                    w.Write(x);
                    w.Write(z);
                }
            }

            Fuel.Write(w);
            WriteHandling(w);
            Cargo.Write(w);
        }

        /// <summary>Reads what <see cref="Write"/> wrote.</summary>
        public static AirportPlan Read(BinaryReader r)
        {
            int format = r.ReadInt32();
            if (format < 1 || format > FormatVersion) throw new InvalidDataException($"airport parts format {format} is newer than this game's {FormatVersion}");
            var plan = new AirportPlan { NextPartId = Math.Max(1, r.ReadInt32()), Ownership = (AirportOwnership)r.ReadByte(), ContractTower = r.ReadBoolean() };
            int count = r.ReadInt32();
            if (count < 0 || count > 100_000) throw new InvalidDataException("airport parts: bad count");
            for (int i = 0; i < count; i++)
            {
                var p = new AirportPart
                {
                    Id = r.ReadInt32(),
                    Kind = (AirportPartKind)r.ReadByte(),
                    Flags = r.ReadByte(),
                    Letter = (CodeLetter)Math.Min((byte)5, r.ReadByte()),
                    Stand = (StandKind)r.ReadByte(),
                    Bridges = r.ReadByte(),
                    WidthM = r.ReadSingle(),
                    HeadingDeg = r.ReadSingle(),
                    SizeX = r.ReadSingle(),
                    SizeZ = r.ReadSingle(),
                    Value = r.ReadInt32(),
                    Count = r.ReadInt32(),
                    CostCents = r.ReadInt64(),
                    OpensDay = r.ReadInt64(),
                    AssetId = r.ReadString(),
                };
                int points = r.ReadInt32();
                if (points < 0 || points > 100_000) throw new InvalidDataException("airport parts: bad point count");
                for (int k = 0; k < points; k++) p.Points.Add((r.ReadSingle(), r.ReadSingle()));
                plan.Parts.Add(p);
                plan.NextPartId = Math.Max(plan.NextPartId, p.Id + 1);
                if (format < 2 && p.Kind == AirportPartKind.FuelFarm) p.Set(AirportPart.Bunded, true);   // before #1420 no farm was asked for a bund
            }

            if (format >= 2) plan.Fuel = AirportFuelState.Read(r);
            // Before format 3 there was no ground handling: such a plan keeps version 1's counted vehicles (AirportGround.Counted).
            if (format >= 3) plan.ReadHandling(r);
            else plan.Ground = AirportGround.Counted;
            if (format >= 4) plan.Cargo = AirportCargoState.Read(r);   // before #1421 there was no cargo part
            return plan;
        }
    }
}
