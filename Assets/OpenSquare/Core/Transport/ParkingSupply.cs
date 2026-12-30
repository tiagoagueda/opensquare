using System;
using System.Collections.Generic;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Core.Transport
{
    /// <summary>Where a parking place is.</summary>
    public enum ParkingPlaceKind : byte
    {
        /// <summary>A stretch of a road's parking lane: bays parallel to the kerb.</summary>
        Kerb,
        /// <summary>A car park the player placed.</summary>
        CarPark,
        /// <summary>
        /// A building's own bays, in its yard (on the plot) or its basement
        /// (<see cref="ParkingPlace.Basement"/>): private, for the people who
        /// live, work or call there (<see cref="ParkingPlace.Private"/>).
        /// </summary>
        Building,
    }

    /// <summary>
    /// The ground a building stands on, a rectangle turned to face its street,
    /// in map metres: a destination inside it is that building's, so its bays
    /// are the ones to park in.
    /// </summary>
    public readonly struct BuildingFootprint
    {
        public readonly double X, Z;
        public readonly double ForwardX, ForwardZ;
        public readonly double HalfWidth, HalfDepth;

        /// <param name="forwardX">With <paramref name="forwardZ"/>: a unit vector towards the street.</param>
        public BuildingFootprint(double x, double z, double forwardX, double forwardZ, double halfWidth, double halfDepth)
        {
            X = x;
            Z = z;
            ForwardX = forwardX;
            ForwardZ = forwardZ;
            HalfWidth = halfWidth;
            HalfDepth = halfDepth;
        }

        /// <summary>Whether a point is on the footprint, or within <paramref name="margin"/> metres of it.</summary>
        public bool Contains(double x, double z, double margin = 0)
        {
            double dx = x - X, dz = z - Z;
            double along = dx * ForwardX + dz * ForwardZ;
            double across = dx * ForwardZ - dz * ForwardX;
            return Math.Abs(across) <= HalfWidth + margin && Math.Abs(along) <= HalfDepth + margin;
        }
    }

    /// <summary>
    /// What a building offers drivers (see <c>Building.ParkingSurface</c> and
    /// <c>ParkingUnderground</c>, sized by the ruleset's parking norms by use
    /// and floor area): bays in its yard and in its basement, reached from
    /// <see cref="EntranceX"/>, <see cref="EntranceZ"/> at the front of the plot.
    /// </summary>
    public struct BuildingBays
    {
        /// <summary>The building's persistent id.</summary>
        public ulong Building;
        public BuildingFootprint Footprint;
        public double EntranceX, EntranceZ;
        public int Yard;
        public int Basement;
    }

    /// <summary>
    /// One place cars can park: a car park, or up to <see cref="ParkingSupply.KerbChunkSpaces"/>
    /// bays of a road's parking lane. Counts are whole cars.
    /// </summary>
    public sealed class ParkingPlace
    {
        /// <summary>Position in the supply's list; the tie-breaker when two places are as near.</summary>
        public int Index { get; internal set; }

        /// <summary>
        /// Stable across rebuilds: a car park's persistent id, or a kerb
        /// stretch's road lane key and stretch number (<see cref="ParkingSupply.KerbKey"/>).
        /// </summary>
        public long Key { get; internal set; }

        public ParkingPlaceKind Kind { get; internal set; }

        /// <summary>Map metres.</summary>
        public double X { get; internal set; }
        public double Z { get; internal set; }

        public int Capacity { get; internal set; }
        public int Parked { get; internal set; }

        /// <summary>Cars on their way here that hold a bay.</summary>
        public int Reserved { get; internal set; }

        /// <summary>Bays free for a car: none held by one, by motorcycles, or set aside for them.</summary>
        public int Free => Closed ? 0 : Math.Max(0, Capacity - Parked - Reserved - Math.Max(MotorcycleAside, MotorcycleBays));

        // -------------------------------------------------------- motorcycles (issue #935)

        /// <summary>Motorcycles parked here, and on their way with a place held. Several share a car's bay (<see cref="MotorcyclesPerBay"/>).</summary>
        public int MotorcyclesParked { get; internal set; }
        public int MotorcyclesReserved { get; internal set; }

        /// <summary>Bays a public car park sets aside for motorcycles, by the share of drivers who ride: cars keep out of them.</summary>
        public int MotorcycleAside { get; set; }

        /// <summary>Where motorcycles may park in the place's district, the region's rule filled in (<see cref="ParkingSupply.ApplyZones"/>).</summary>
        public MotorcycleParking MotorcycleRule { get; set; } = MotorcycleParking.CarBays;

        /// <summary>Whether the district lets motorcycles park free.</summary>
        public bool MotorcyclesFree { get; set; }

        /// <summary>Room for motorcycles on a pavement: only where the rule is <see cref="MotorcycleParking.Pavements"/>, and free.</summary>
        public bool Pavement { get; set; }

        /// <summary>Motorcycles that share a bay here: one in a bay of their own, four in a car's bay along the kerb, three in any other.</summary>
        public int MotorcyclesPerBay => Use == BayUse.Motorcycle ? 1 : Kind == ParkingPlaceKind.Kerb && BayAngle == 0f ? 4 : 3;

        /// <summary>Bays taken by motorcycles, parked or on their way: whole bays, a part-filled one included.</summary>
        public int MotorcycleBays => BaysOf(MotorcyclesParked + MotorcyclesReserved);

        internal int BaysOf(int motorcycles) => (motorcycles + MotorcyclesPerBay - 1) / MotorcyclesPerBay;

        /// <summary>Bays with a vehicle in them or held for one on its way.</summary>
        public int Taken => Parked + Reserved + MotorcycleBays;

        /// <summary>Whether a private vehicle may use the bays: cars the general ones, motorcycles also their own.</summary>
        public bool Takes(bool motorcycle) => Use == BayUse.General || motorcycle && Use == BayUse.Motorcycle;

        /// <summary>Places free for a car, or for a motorcycle under the district's rule.</summary>
        public int FreeFor(bool motorcycle)
        {
            if (!motorcycle)
            {
                return Free;
            }

            if (Closed || !Takes(true) || Pavement && MotorcycleRule != MotorcycleParking.Pavements)
            {
                return 0;
            }

            int bays = Capacity - Parked - Reserved;
            if (Use == BayUse.General && !Private && MotorcycleRule == MotorcycleParking.BaysOnly)
            {
                bays = Math.Min(bays, MotorcycleAside); // only the bays set aside for them: none on an ordinary kerb
            }

            return Math.Max(0, bays * MotorcyclesPerBay - MotorcyclesParked - MotorcyclesReserved);
        }

        /// <summary>
        /// What a motorcycle's stay of <paramref name="hours"/> costs, whole cents rounded down: its share of a
        /// car's charge (a quarter along the kerb, a third in other bays), nothing where the district lets
        /// motorcycles park free, on a pavement or in a building's own bays.
        /// </summary>
        long MotorcycleCharge(bool resident, double hours)
        {
            if (hours <= 0 || double.IsNaN(hours) || MotorcyclesFree || Pavement || Private)
            {
                return 0;
            }

            int share = Use == BayUse.Motorcycle ? 4 : MotorcyclesPerBay;
            long hourly = Use == BayUse.Motorcycle ? Math.Max(0L, MotorcycleBayFeeCents) : HourlyFee(resident);
            return (long)Math.Floor(hourly * hours / share + 1e-9);
        }

        /// <summary>Kerb bays for motorcycles: the hourly charge of a car's bay in the district, which they pay a share of.</summary>
        public long MotorcycleBayFeeCents { get; set; }

        /// <summary>What a stay of <paramref name="hours"/> costs a car or a motorcycle here, whole cents rounded down.</summary>
        public long ChargeFor(bool resident, double hours, bool motorcycle) => motorcycle ? MotorcycleCharge(resident, hours) : ChargeFor(resident, hours);

        /// <summary>
        /// Closed to parking (issue #572: an underground car park standing
        /// flooded): no bay is free, no car arrives; the cars in it stay until
        /// it opens again (<see cref="ParkingSupply.Park"/> refuses them).
        /// </summary>
        public bool Closed { get; set; }

        /// <summary>What a car pays an hour, in cents, and to whom: the municipality's car parks and kerbs pay into its budget.</summary>
        public long FeePerHourCents { get; set; }
        public bool Municipal { get; set; }

        /// <summary>Where drivers reach it on the traffic network: a lane id and metres along it, or -1 when no road reaches it.</summary>
        public int DriveLane { get; set; } = -1;
        public float DriveDistance { get; set; }

        /// <summary>Where people on foot leave it: a sidewalk lane and metres along it, or -1.</summary>
        public int WalkLane { get; set; } = -1;
        public float WalkDistance { get; set; }

        public bool Reachable => DriveLane >= 0;

        /// <summary>Kerb stretches: the parking lane and where along it the stretch starts, metres, for drawing the cars.</summary>
        public int KerbLane { get; set; } = -1;
        public float KerbStart { get; set; }

        /// <summary>Kerb length of one bay, metres, and the angle cars stand at to the kerb, degrees (0 parallel).</summary>
        public float BayMetres { get; set; } = ParkingSupply.KerbBayMetres;
        public float BayAngle { get; set; }

        /// <summary>Who may park here; private cars only use <see cref="BayUse.General"/> bays.</summary>
        public BayUse Use { get; set; }

        /// <summary>A building's bays: the building's persistent id (0 for any other place), and whether these are the basement's (or the yard's).</summary>
        public ulong Building { get; internal set; }
        public bool Basement { get; internal set; }

        /// <summary>A building's bays: the footprint whose visitors may use them.</summary>
        public BuildingFootprint Footprint { get; internal set; }

        /// <summary>Only for the people of one building (residents, workers, callers): searches for any free bay skip it.</summary>
        public bool Private => Kind == ParkingPlaceKind.Building;

        /// <summary>Charging bays: the charger, and the parking lane's road lane key its power and load are booked under (<see cref="ChargingGrid"/>).</summary>
        public ChargerKind Charger { get; set; }
        public long LaneKey { get; set; }

        /// <summary>A charging bay with a free bay and power, that a car can drive to.</summary>
        public bool CanCharge => Use == BayUse.EvCharging && Reachable && Free > 0 && ChargingGrid.IsPowered(LaneKey);

        /// <summary>The district the place stands in (0 for none), from the district layer when the supply was built or the districts changed (<see cref="ParkingSupply.ApplyZones"/>).</summary>
        public byte District { get; set; }

        /// <summary>The zone's on-street rules where they apply (<see cref="Zoned"/>), else <see cref="ParkingZoneRules.Default"/>.</summary>
        public ParkingZoneRules Zone { get; set; } = ParkingZoneRules.Default;

        /// <summary>Whether the zones' parking rules (issue #183) apply here: the general bays on a kerb. Car parks keep their tariff, reserved bays their use.</summary>
        public bool Zoned => Kind == ParkingPlaceKind.Kerb && Use == BayUse.General;

        /// <summary>Whether a driver may park here for <paramref name="stayHours"/> (a resident of the place's district or not): see <see cref="ParkingZoneRules.Allows"/>.</summary>
        public bool OpenTo(bool resident, double stayHours) => !Zoned || Zone.Allows(resident, stayHours);

        /// <summary>The district's residents count as residents here (permits cover them), when <paramref name="homeDistrict"/> is the place's own.</summary>
        public bool IsResident(byte homeDistrict) => homeDistrict != 0 && homeDistrict == District;

        /// <summary>What a driver pays an hour here, cents: the zone's charge on a zoned kerb (none with a permit), else the place's own fee.</summary>
        public long HourlyFee(bool resident = false) => Zoned ? Zone.HourlyFee(FeePerHourCents, resident) : Math.Max(0L, FeePerHourCents);

        /// <summary>What a stay of <paramref name="hours"/> costs here, whole cents rounded down.</summary>
        public long ChargeFor(bool resident, double hours) =>
            hours <= 0 || double.IsNaN(hours) ? 0 : (long)Math.Floor(HourlyFee(resident) * hours + 1e-9);

        /// <summary>Whether a household's vehicle may owe a charge here: a car park, a kerb the zones' rules cover, or a motorcycle's bay.</summary>
        public bool Charges(bool motorcycle) =>
            Kind == ParkingPlaceKind.CarPark && Use == BayUse.General || Zoned || motorcycle && Use == BayUse.Motorcycle;

        /// <summary>
        /// What the town gets for a stay of <paramref name="hours"/> of the <paramref name="vehicles"/> real ones a
        /// household's standing car or motorcycle is, cents (#1785): the charge the driver reckoned with when choosing the
        /// place (<see cref="ChargeFor(bool, double, bool)"/>); nothing at another owner's, on a resident's permit or in a
        /// building's bays. The hours are the stay planned, booked as the car parks: the trips are handed out by the
        /// calendar while the car drives on the movement clock, so at a fast pace the trip home is due before it arrives.
        /// </summary>
        public long StayCents(bool resident, double hours, bool motorcycle, int vehicles) =>
            Municipal && Charges(motorcycle) ? ChargeFor(resident, hours, motorcycle) * Math.Max(1, vehicles) : 0;

        /// <summary>
        /// What the town gets a calendar day for a car or motorcycle kept here at home, standing <paramref name="hours"/>
        /// of it: the charge of its car parks. On a kerb residents pay for a permit instead.
        /// </summary>
        public long HomeDayCents(bool resident, double hours, bool motorcycle) =>
            Kind == ParkingPlaceKind.CarPark ? StayCents(resident, hours, motorcycle, 1) : 0;
    }

    /// <summary>
    /// Every parking bay of the city, on the kerb and in car parks, and how
    /// many are taken or promised. Plain data, rebuilt whenever the roads or
    /// car parks change; <see cref="CarryFrom"/> keeps the parked cars
    /// across. Searches go outwards over a 100 m grid and break ties by
    /// <see cref="ParkingPlace.Index"/>, so the same city always gives the
    /// same answer.
    /// </summary>
    public sealed class ParkingSupply
    {
        /// <summary>A parallel bay: a 5 m car and room to pull in and out (Portuguese and most European kerbs mark 5 to 6 m).</summary>
        public const float KerbBayMetres = 5.5f;

        /// <summary>A parking lane is split into stretches of this many bays, so cars park near where they go on long streets.</summary>
        public const int KerbChunkSpaces = 10;

        const double Cell = 100;

        readonly List<ParkingPlace> m_Places = new List<ParkingPlace>();
        readonly Dictionary<long, ParkingPlace> m_ByKey = new Dictionary<long, ParkingPlace>();
        readonly Dictionary<(long, long), List<int>> m_Cells = new Dictionary<(long, long), List<int>>();

        public IReadOnlyList<ParkingPlace> Places => m_Places;

        /// <summary>Bays along a parking lane of this length.</summary>
        public static int KerbSpaces(float laneMetres) => laneMetres <= 0 ? 0 : (int)Math.Floor(laneMetres / KerbBayMetres + 1e-4);

        /// <summary>Kerb stretch numbers from here to 0xEFF are places for motorcycles on a pavement (issue #935); a lane's reserved bays come after.</summary>
        public const int PavementChunk = 0xE00;

        /// <summary>Narrowest pavement motorcycles may stand on, metres: one along the kerb leaves two for people on foot.</summary>
        public const float PavementMinMetres = 3f;

        /// <summary>Pavement for one motorcycle standing along the kerb, metres, with room for doors, lamps and trees between them.</summary>
        public const float PavementBayMetres = 5f;

        /// <summary>Whether the places on pavements were added (<c>ParkingTraffic</c> adds them only where some rule wants them).</summary>
        public bool HasPavements { get; set; }

        /// <summary>Whether a kerb stretch's key may be that of a place on a pavement (<see cref="PavementChunk"/>).</summary>
        public static bool IsPavementKey(long key)
        {
            long chunk = (-1 - key) & 0xFFF;
            return chunk >= PavementChunk && chunk < 0xF00;
        }

        /// <summary>Key of a kerb stretch: the road lane's stable key and the stretch number. Negative, so it never meets a car park's persistent id.</summary>
        public static long KerbKey(long roadLaneKey, int chunk) => -1 - ((roadLaneKey << 12) | (uint)(chunk & 0xFFF));

        public ParkingPlace Add(ParkingPlaceKind kind, long key, double x, double z, int capacity)
        {
            if (m_ByKey.ContainsKey(key))
            {
                throw new ArgumentException($"parking place {key} added twice");
            }

            var place = new ParkingPlace { Index = m_Places.Count, Key = key, Kind = kind, X = x, Z = z, Capacity = Math.Max(0, capacity) };
            m_Places.Add(place);
            m_ByKey[key] = place;
            (long, long) cell = CellOf(x, z);
            if (!m_Cells.TryGetValue(cell, out List<int> list))
            {
                m_Cells[cell] = list = new List<int>();
            }

            list.Add(place.Index);
            return place;
        }

        public ParkingPlace ByKey(long key) => m_ByKey.TryGetValue(key, out ParkingPlace p) ? p : null;

        /// <summary>Set in the key of a building's basement bays; persistent ids never come near it.</summary>
        public const long BasementBit = 1L << 62;

        /// <summary>
        /// Farthest a building's entrance may be from a point on its footprint,
        /// metres: how far <see cref="BuildingAt"/> looks.
        /// </summary>
        public const double BuildingReach = 150;

        /// <summary>
        /// Key of a building's yard or basement bays: its persistent id, with
        /// <see cref="BasementBit"/> for the basement. From the same counter as
        /// car parks' ids, so it never meets a car park's key. Kerb keys
        /// (<see cref="KerbKey"/>) come from hashed road lane keys and may have
        /// either sign; meeting one is as unlikely as two road lanes sharing a key.
        /// </summary>
        public static long BuildingKey(ulong building, bool basement) => (long)building | (basement ? BasementBit : 0L);

        /// <summary>Adds a building's yard and basement bays (none for a part it lacks). Returns them, null for a missing part.</summary>
        public (ParkingPlace yard, ParkingPlace basement) AddBuilding(in BuildingBays b)
        {
            ParkingPlace yard = null, basement = null;
            if (b.Building == 0)
            {
                return (null, null);
            }

            if (b.Yard > 0)
            {
                yard = Add(ParkingPlaceKind.Building, BuildingKey(b.Building, false), b.EntranceX, b.EntranceZ, b.Yard);
                yard.Building = b.Building;
                yard.Footprint = b.Footprint;
            }

            if (b.Basement > 0)
            {
                basement = Add(ParkingPlaceKind.Building, BuildingKey(b.Building, true), b.EntranceX, b.EntranceZ, b.Basement);
                basement.Building = b.Building;
                basement.Basement = true;
                basement.Footprint = b.Footprint;
            }

            return (yard, basement);
        }

        /// <summary>A building's yard or basement bays, or null when it has none there.</summary>
        public ParkingPlace BuildingPlace(ulong building, bool basement) => building == 0 ? null : ByKey(BuildingKey(building, basement));

        /// <summary>
        /// The building with bays whose footprint holds a point (within
        /// <paramref name="margin"/> metres), nearest entrance first, ties by
        /// index; 0 when none: the point is not at a building that has parking.
        /// </summary>
        public ulong BuildingAt(double x, double z, double margin = 2)
        {
            ParkingPlace p = Nearest(x, z, BuildingReach, q => q.Kind == ParkingPlaceKind.Building && q.Footprint.Contains(x, z, margin));
            return p?.Building ?? 0;
        }

        public int Capacity { get { int n = 0; foreach (ParkingPlace p in m_Places) if (!p.Pavement) n += p.Capacity; return n; } }
        public int Parked { get { int n = 0; foreach (ParkingPlace p in m_Places) n += p.Parked; return n; } }
        public int Reserved { get { int n = 0; foreach (ParkingPlace p in m_Places) n += p.Reserved; return n; } }

        /// <summary>General bays of a kind of place (reserved bays are counted by <see cref="BaysFor"/>).</summary>
        public int CapacityOf(ParkingPlaceKind kind) { int n = 0; foreach (ParkingPlace p in m_Places) if (p.Kind == kind && p.Use == BayUse.General) n += p.Capacity; return n; }

        /// <summary>Motorcycles parked in the city.</summary>
        public int MotorcyclesParked { get { int n = 0; foreach (ParkingPlace p in m_Places) n += p.MotorcyclesParked; return n; } }

        /// <summary>Bays reserved for (or open to) one use.</summary>
        public int BaysFor(BayUse use) { int n = 0; foreach (ParkingPlace p in m_Places) if (p.Use == use) n += p.Capacity; return n; }
        public int ParkedIn(ParkingPlaceKind kind) { int n = 0; foreach (ParkingPlace p in m_Places) if (p.Kind == kind) n += p.Parked; return n; }

        /// <summary>The nearest reachable public place with a free bay within <paramref name="maxMetres"/>, or null (buildings' private bays are not offered).</summary>
        public ParkingPlace NearestFree(double x, double z, double maxMetres) => Nearest(x, z, maxMetres, p => p.Reachable && p.Free > 0 && p.Use == BayUse.General && !p.Private);

        /// <summary><see cref="NearestFree(double, double, double)"/> for a car or a motorcycle.</summary>
        public ParkingPlace NearestFree(double x, double z, double maxMetres, bool motorcycle) =>
            Nearest(x, z, maxMetres, p => p.Reachable && !p.Private && p.Takes(motorcycle) && p.FreeFor(motorcycle) > 0);

        /// <summary>The nearest reachable public place with a parked car within <paramref name="maxMetres"/>, or null: where someone's car waits.</summary>
        public ParkingPlace NearestParked(double x, double z, double maxMetres) => Nearest(x, z, maxMetres, p => p.Reachable && p.Parked > 0 && p.Use == BayUse.General && !p.Private);

        /// <summary>
        /// A charger to stop at on the way from one point to another: among the
        /// places <paramref name="accept"/> takes within <paramref name="maxFromMetres"/>
        /// of the start (crow-fly), the one that adds least to the trip, DC
        /// chargers counted a third nearer (the stop is shorter); ties by index. Null when none.
        /// </summary>
        public ParkingPlace ChargingStop(double fromX, double fromZ, double toX, double toZ, double maxFromMetres, Func<ParkingPlace, bool> accept)
        {
            ParkingPlace best = null;
            double bestCost = double.PositiveInfinity;
            foreach (ParkingPlace p in m_Places)
            {
                if (p.Use != BayUse.EvCharging)
                {
                    continue;
                }

                double a = Math.Sqrt((p.X - fromX) * (p.X - fromX) + (p.Z - fromZ) * (p.Z - fromZ));
                if (a > maxFromMetres || !accept(p))
                {
                    continue;
                }

                double b = Math.Sqrt((toX - p.X) * (toX - p.X) + (toZ - p.Z) * (toZ - p.Z));
                bool dc = p.Charger == ChargerKind.DcFast || p.Charger == ChargerKind.DcHigh;
                double cost = (a + b) * (dc ? 2.0 / 3.0 : 1.0);
                if (cost < bestCost)
                {
                    best = p;
                    bestCost = cost;
                }
            }

            return best;
        }

        // ---------------------------------------------------------------- zones' parking rules (issue #183)

        Func<double, double, byte> m_DistrictAt;

        /// <summary>Goes up whenever <see cref="ApplyZones"/> changes a place's district or rules, so caches of prices can tell.</summary>
        public uint ZoneRevision { get; private set; }

        /// <summary>The district at a point (0 for none, or when no districts are known): whose residents a driver's household counts among.</summary>
        public byte DistrictAt(double x, double z) => m_DistrictAt?.Invoke(x, z) ?? 0;

        /// <summary>
        /// Gives every place its district (<paramref name="districtAt"/>, null for
        /// none) and every zoned kerb its district's rules (<paramref name="rulesOf"/>,
        /// null for none). Call after building the supply and whenever the districts
        /// or their rules change; cheap when nothing did.
        /// </summary>
        public void ApplyZones(Func<double, double, byte> districtAt, Func<byte, ParkingZoneRules> rulesOf)
        {
            m_DistrictAt = districtAt;
            bool changed = false;
            MotorcycleParking region = MotorcycleRules.Parking;
            var known = new ParkingZoneRules?[256]; // each district's rules once: a policy lookup each
            foreach (ParkingPlace p in m_Places)
            {
                byte district = districtAt?.Invoke(p.X, p.Z) ?? 0;
                ParkingZoneRules own = ParkingZoneRules.Default;
                if (district != 0 && rulesOf != null)
                {
                    own = known[district] ??= rulesOf(district);
                }

                ParkingZoneRules rules = p.Zoned ? own : ParkingZoneRules.Default;
                MotorcycleParking motorcycles = own.Motorcycles == MotorcycleParking.Region ? region : own.Motorcycles;
                long motorcycleFee = own.HourlyFee(p.FeePerHourCents, resident: false);
                if (motorcycles != p.MotorcycleRule || own.MotorcyclesFree != p.MotorcyclesFree || motorcycleFee != p.MotorcycleBayFeeCents)
                {
                    p.MotorcycleRule = motorcycles;
                    p.MotorcyclesFree = own.MotorcyclesFree;
                    p.MotorcycleBayFeeCents = motorcycleFee;
                    changed = true;
                }

                if (district != p.District || !rules.Equals(p.Zone))
                {
                    p.District = district;
                    p.Zone = rules;
                    changed = true;
                }
            }

            if (changed)
            {
                ZoneRevision++;
            }
        }

        /// <summary>
        /// Up to <paramref name="count"/> places <paramref name="accept"/> takes within
        /// <paramref name="maxMetres"/>, cheapest first to a driver: the walk plus the
        /// charge (<paramref name="chargeOf"/>, cents for the stay) weighed by
        /// <see cref="ParkingChoice.MetresPerCent"/>; ties by distance, then index, so
        /// the same city always gives the same order. With no charges anywhere it is
        /// nearest first.
        /// </summary>
        public List<ParkingPlace> Cheapest(double x, double z, double maxMetres, Func<ParkingPlace, bool> accept, Func<ParkingPlace, long> chargeOf, int count)
        {
            var found = new List<(double cost, double d, ParkingPlace p)>();
            (long cx, long cz) = CellOf(x, z);
            int rings = (int)Math.Ceiling(maxMetres / Cell) + 1;
            for (long i = cx - rings; i <= cx + rings; i++)
            {
                for (long j = cz - rings; j <= cz + rings; j++)
                {
                    if (!m_Cells.TryGetValue((i, j), out List<int> list))
                    {
                        continue;
                    }

                    foreach (int index in list)
                    {
                        ParkingPlace p = m_Places[index];
                        double dx = p.X - x, dz = p.Z - z;
                        double d = Math.Sqrt(dx * dx + dz * dz);
                        if (d > maxMetres || !accept(p))
                        {
                            continue;
                        }

                        found.Add((ParkingChoice.Cost(d, chargeOf?.Invoke(p) ?? 0), d, p));
                    }
                }
            }

            found.Sort((a, b) => a.cost != b.cost ? a.cost.CompareTo(b.cost) : a.d != b.d ? a.d.CompareTo(b.d) : a.p.Index.CompareTo(b.p.Index));
            var best = new List<ParkingPlace>(Math.Min(Math.Max(0, count), found.Count));
            for (int k = 0; k < found.Count && k < count; k++)
            {
                best.Add(found[k].p);
            }

            return best;
        }

        public ParkingPlace Nearest(double x, double z, double maxMetres, Func<ParkingPlace, bool> accept)
        {
            (long cx, long cz) = CellOf(x, z);
            int rings = (int)Math.Ceiling(maxMetres / Cell) + 1;
            ParkingPlace best = null;
            double bestDist = double.PositiveInfinity;
            for (int ring = 0; ring <= rings; ring++)
            {
                // Anything in a further ring is at least (ring - 1) cells away.
                if (best != null && (ring - 1) * Cell > bestDist)
                {
                    break;
                }

                for (long i = cx - ring; i <= cx + ring; i++)
                {
                    for (long j = cz - ring; j <= cz + ring; j++)
                    {
                        if (Math.Max(Math.Abs(i - cx), Math.Abs(j - cz)) != ring || !m_Cells.TryGetValue((i, j), out List<int> list))
                        {
                            continue;
                        }

                        foreach (int index in list)
                        {
                            ParkingPlace p = m_Places[index];
                            double dx = p.X - x, dz = p.Z - z;
                            double d = Math.Sqrt(dx * dx + dz * dz);
                            if (d > maxMetres || !accept(p))
                            {
                                continue;
                            }

                            if (d < bestDist || (d == bestDist && p.Index < best.Index))
                            {
                                best = p;
                                bestDist = d;
                            }
                        }
                    }
                }
            }

            return best;
        }

        /// <summary>The bays a public car park sets aside for motorcycles when <paramref name="sharePermille"/> of drivers ride: enough for as large a share of those who fill it, three to a bay, rounded down.</summary>
        public static int AsideFor(int capacity, int sharePermille)
        {
            long share = Math.Clamp(sharePermille, 0, 1000);
            return (int)(share * Math.Max(0, capacity) / (3000 - 2 * share));
        }

        /// <summary>Holds a bay for a car on its way, or a motorcycle's place. False when none is free.</summary>
        public bool Reserve(ParkingPlace place, bool motorcycle = false)
        {
            if (place == null || place.FreeFor(motorcycle) <= 0)
            {
                return false;
            }

            if (motorcycle) place.MotorcyclesReserved++;
            else place.Reserved++;
            return true;
        }

        /// <summary>Gives a held bay back (the trip ended elsewhere).</summary>
        public void Unreserve(ParkingPlace place, bool motorcycle = false)
        {
            if (motorcycle)
            {
                if (place != null && place.MotorcyclesReserved > 0) place.MotorcyclesReserved--;
                return;
            }

            if (place != null && place.Reserved > 0)
            {
                place.Reserved--;
            }
        }

        /// <summary>The car arrived: its held bay becomes a parked car. False if the place no longer had room (it shrank in a rebuild).</summary>
        public bool Park(ParkingPlace place, bool reserved, bool motorcycle = false)
        {
            if (place == null)
            {
                return false;
            }

            if (reserved)
            {
                Unreserve(place, motorcycle);
            }

            if (motorcycle)
            {
                if (place.Closed || !place.Takes(true) || place.Parked + place.BaysOf(place.MotorcyclesParked + 1) > place.Capacity)
                {
                    return false;
                }

                place.MotorcyclesParked++;
                return true;
            }

            if (place.Closed || place.Parked + place.BaysOf(place.MotorcyclesParked) >= place.Capacity)
            {
                return false;
            }

            place.Parked++;
            return true;
        }

        /// <summary>A parked car leaves.</summary>
        public bool Leave(ParkingPlace place, bool motorcycle = false)
        {
            if (motorcycle)
            {
                if (place == null || place.MotorcyclesParked <= 0) return false;
                place.MotorcyclesParked--;
                return true;
            }

            if (place == null || place.Parked <= 0)
            {
                return false;
            }

            place.Parked--;
            return true;
        }

        /// <summary>
        /// Takes the parked cars of an older supply, place by place through
        /// <see cref="ParkingPlace.Key"/>, up to each place's capacity. Returns
        /// how many cars had nowhere to stay (their place went or shrank).
        /// Reservations are not carried: their owners hold them by key and
        /// take them again.
        /// </summary>
        public int CarryFrom(ParkingSupply old)
        {
            if (old == null)
            {
                return 0;
            }

            int lost = 0;
            foreach (ParkingPlace before in old.m_Places)
            {
                ParkingPlace now = ByKey(before.Key);
                int keep = now == null ? 0 : Math.Max(0, Math.Min(before.Parked, now.Capacity - now.Parked - now.BaysOf(now.MotorcyclesParked)));
                if (now != null)
                {
                    now.Parked += keep;
                }

                lost += before.Parked - keep;
                int riders = now == null || !now.Takes(true) ? 0
                    : Math.Max(0, Math.Min(before.MotorcyclesParked, (now.Capacity - now.Parked) * now.MotorcyclesPerBay - now.MotorcyclesParked));
                if (now != null)
                {
                    now.MotorcyclesParked += riders;
                }

                lost += before.MotorcyclesParked - riders;
            }

            return lost;
        }

        /// <summary>Takes a bay for a car already on its way here (after a rebuild). False when the place is gone or full.</summary>
        public bool Rereserve(long key, bool motorcycle = false)
        {
            ParkingPlace p = ByKey(key);
            if (motorcycle)
            {
                if (p == null || p.Closed || !p.Takes(true) ||
                    p.Parked + p.Reserved + p.BaysOf(p.MotorcyclesParked + p.MotorcyclesReserved + 1) > p.Capacity)
                {
                    return false;
                }

                p.MotorcyclesReserved++;
                return true;
            }

            if (p == null || p.Closed || p.Parked + p.Reserved + p.MotorcycleBays >= p.Capacity)
            {
                return false;
            }

            p.Reserved++;
            return true;
        }

        static (long, long) CellOf(double x, double z) => ((long)Math.Floor(x / Cell), (long)Math.Floor(z / Cell));
    }
}
