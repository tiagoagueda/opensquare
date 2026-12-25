using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// A runway as the flights see it (issue #220): its two ends on the centre
    /// line, map metres, its height above sea level and its width. Planes use
    /// it either way, into the wind: "from A" means rolling from end A
    /// (<see cref="X0"/>, <see cref="Z0"/>) towards end B.
    /// </summary>
    public struct Runway
    {
        public double X0, Z0, X1, Z1;

        /// <summary>Height of its surface, metres above sea level.</summary>
        public double Elevation;

        /// <summary>Width of the paved runway, metres (45 for an airliner runway).</summary>
        public double Width;

        /// <summary>What it is used for (issue #1419): arrivals and departures, or one of them.</summary>
        public RunwayUse Use;

        /// <summary>Its id for life (issue #1419): an airport of parts' runway part id; 0 for one whose id is its place plus one (<see cref="Airfield.RunwayId"/>).</summary>
        public int Id;

        public Runway(double x0, double z0, double x1, double z1, double elevation, double width = 45)
        {
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            Elevation = elevation;
            Width = width;
            Use = RunwayUse.Mixed;
            Id = 0;
        }

        /// <summary>Whether it takes arrivals, and departures.</summary>
        public bool TakesArrivals => Use != RunwayUse.Departures;
        public bool TakesDepartures => Use != RunwayUse.Arrivals;

        public double Length => Math.Sqrt((X1 - X0) * (X1 - X0) + (Z1 - Z0) * (Z1 - Z0));

        /// <summary>The end planes start their roll from (and land at) when using it from A or from B.</summary>
        public FlightPoint Start(bool fromA) => fromA ? new FlightPoint(X0, Elevation, Z0) : new FlightPoint(X1, Elevation, Z1);

        /// <summary>Unit ground direction planes roll in when using it from A or from B.</summary>
        public void Direction(bool fromA, out double ux, out double uz)
        {
            double l = Length;
            ux = l > 1e-9 ? (X1 - X0) / l : 0;
            uz = l > 1e-9 ? (Z1 - Z0) / l : 1;
            if (!fromA)
            {
                ux = -ux;
                uz = -uz;
            }
        }

        public FlightPoint Middle => new FlightPoint((X0 + X1) * 0.5, Elevation, (Z0 + Z1) * 0.5);
    }

    /// <summary>
    /// Where a plane parks at an airport (issue #220): where its nose stops
    /// (the stop bar), map metres, the way the nose points (radians clockwise from north) and,
    /// when the stand is small, the widest wingspan it takes (0: any), and
    /// its id (0: its place in the list plus one, <see cref="Airfield.StandId"/>).
    /// </summary>
    public struct Stand
    {
        public double X, Y, Z, Yaw;
        public double MaxWingspan;

        /// <summary>Its id for life (issue #1415): an airport of parts' stand part id, never reused; 0 for an old airport's stand, whose id is its place plus one.</summary>
        public int Id;

        /// <summary>Which planes it is for (issue #1421): any, as a stand that says nothing.</summary>
        public StandUse Use;

        public Stand(double x, double y, double z, double yaw, double maxWingspan = 0)
        {
            X = x;
            Y = y;
            Z = z;
            Yaw = yaw;
            MaxWingspan = maxWingspan;
            Id = 0;
            Use = StandUse.Any;
        }

        public FlightPoint Point => new FlightPoint(X, Y, Z);

        /// <summary>Where a plane of this type stands parked: its middle (the model's origin), half its length behind the nose.</summary>
        public FlightPoint ParkedAt(AircraftType type) =>
            Point.Moved(Math.Sin(Yaw), Math.Cos(Yaw), -(type != null ? type.Length * 0.5 : 0));

        public bool Takes(AircraftType type) => (!(MaxWingspan > 0) || type.Wingspan <= MaxWingspan + 1e-6) && StandUses.Takes(Use, type);
    }

    /// <summary>
    /// An airport as its flights see it (issue #220): its runways and stands,
    /// optionally the taxiway planes keep to between them (a line through the
    /// apron and along the runway, map metres) and the air routes it is linked
    /// to the outside by (bearings in degrees clockwise from north, issue #223;
    /// none: straight out along the runway). The airports (#219) report these
    /// through an <see cref="IAirfieldSource"/>; <see cref="FixedAirfields"/>
    /// stands in for tests and until they do. Its <see cref="Id"/> must be
    /// stable across saves (the airport's persistent id).
    /// </summary>
    public sealed partial class Airfield
    {
        public long Id;
        public readonly List<Runway> Runways = new List<Runway>();
        public readonly List<Stand> Stands = new List<Stand>();
        public readonly List<FlightPoint> Taxiway = new List<FlightPoint>();

        /// <summary>The id of the stand at <paramref name="index"/> in <see cref="Stands"/> (0 for none): planes keep their stand by it, so removing a stand moves no plane (issue #1415).</summary>
        public int StandId(int index) => index < 0 || index >= Stands.Count ? 0 : Stands[index].Id > 0 ? Stands[index].Id : index + 1;

        /// <summary>Where the stand of id <paramref name="id"/> is in <see cref="Stands"/>, or -1 when it has none.</summary>
        public int StandIndex(int id)
        {
            if (id <= 0) return -1;
            if (id - 1 < Stands.Count && StandId(id - 1) == id) return id - 1;
            for (int i = 0; i < Stands.Count; i++)
            {
                if (StandId(i) == id) return i;
            }

            return -1;
        }
        public readonly List<double> RouteBearings = new List<double>();

        /// <summary>
        /// Take-offs and landings an hour of the movement clock, both together;
        /// 0 for what its runways handle in a day by the economy's reckoning
        /// (<see cref="AirLinkCapacity.MovementsPerRunwayPerDay"/>) spread over
        /// <see cref="FlightPlans.FlyingHoursPerDay"/> hours.
        /// </summary>
        public double MovementsPerHour;

        /// <summary>
        /// The planes it takes, as &lt;package id&gt;/&lt;asset id&gt; (the city's
        /// airports: those its type and runway are built for, #219); empty for
        /// any plane whose runs fit its runway (<see cref="AircraftType.Suits"/>).
        /// </summary>
        public readonly List<string> Aircraft = new List<string>();

        /// <summary>
        /// For an airport built from parts (issue #1415): whether its parts take
        /// a type (its stands' letters, its fire category, its runway's corrected
        /// length); null takes any. A pure function of the airport, so every
        /// machine agrees. Not saved: rebuilt with the airfield.
        /// </summary>
        public Func<AircraftType, bool> Admits;

        /// <summary>
        /// For an airport built from parts (issue #1417): how long a type's
        /// turnaround keeps a stand, seconds, given the stand's id and how many other
        /// planes are turning round there; null for the type's own
        /// <see cref="AircraftType.TurnaroundSeconds"/>. Pure, not saved.
        /// </summary>
        public Func<AircraftType, int, int, double> TurnaroundSeconds;

        /// <summary>
        /// For an airport built from parts (issue #1415): the crosswind each
        /// runway takes for a type, knots, below which it may use it; null for no
        /// crosswind check (today's airports).
        /// </summary>
        public Func<AircraftType, double> CrosswindLimitKt;

        public Airfield(long id) => Id = id;

        /// <summary>How each runway end's approach is flown (issue #1449), from its approach category: runway by runway, end A then B; none given (the old layout): instrument approaches.</summary>
        public readonly List<ApproachProcedure> Procedures = new List<ApproachProcedure>();

        /// <summary>How the approach to one end of runway <paramref name="runway"/> (by its place) is flown.</summary>
        public ApproachProcedure ProcedureOf(int runway, bool fromA)
        {
            int i = 2 * runway + (fromA ? 0 : 1);
            return runway >= 0 && i < Procedures.Count ? Procedures[i] : ApproachProcedure.Instrument;
        }

        // ------------------------------------------------------------ several runways (issue #1419)

        /// <summary>
        /// For an airport of parts with several runways (issue #1419): the taxi
        /// line planes keep to for each runway, by its place in <see cref="Runways"/>;
        /// a missing or empty one is <see cref="Taxiway"/>. Not saved.
        /// </summary>
        public readonly List<List<FlightPoint>> RunwayTaxiways = new List<List<FlightPoint>>();

        /// <summary>The taxi line planes keep to for runway <paramref name="runway"/> (its own, else <see cref="Taxiway"/>).</summary>
        public IReadOnlyList<FlightPoint> TaxiwayFor(int runway) =>
            runway >= 0 && runway < RunwayTaxiways.Count && RunwayTaxiways[runway] != null && RunwayTaxiways[runway].Count >= 2 ? RunwayTaxiways[runway] : Taxiway;

        /// <summary>
        /// For an airport of parts (issue #1419): whether a runway, by its place,
        /// takes a type (its letter and its corrected length, as <see cref="Admits"/>
        /// for the airport); null for any whose runs fit it. Pure, not saved.
        /// </summary>
        public Func<AircraftType, int, bool> AdmitsOn;

        /// <summary>
        /// For an airport of parts (issue #1427): its taxiways as a network, and
        /// how far from each runway's centre line planes hold (Annex 14 Table 3-2),
        /// by the runway's place; null for an airport of the old fixed layout,
        /// whose planes keep to <see cref="Taxiway"/>. Not saved.
        /// </summary>
        public TaxiNetwork Network;

        public readonly List<double> HoldingM = new List<double>();

        TaxiRouter m_Router;
        bool m_RouterMade;

        /// <summary>Each plane's own way over <see cref="Network"/> (issue #1427), made when first asked for; null without a network, a taxiway or a stand.</summary>
        public TaxiRouter Router
        {
            get
            {
                if (!m_RouterMade)
                {
                    m_RouterMade = true;
                    m_Router = TaxiRouter.For(this);
                }

                return m_Router;
            }
        }

        /// <summary>
        /// Takes over the ways worked out for the airport as it was read before,
        /// when its taxiways, runways and stands are the same: reading the airports
        /// again after another was edited then costs nothing here.
        /// </summary>
        public void KeepWaysOf(Airfield was)
        {
            if (was == null || ReferenceEquals(was, this) || m_RouterMade || !was.m_RouterMade || Network == null || !ReferenceEquals(Network, was.Network)) return;
            if (Runways.Count != was.Runways.Count || Stands.Count != was.Stands.Count || HoldingM.Count != was.HoldingM.Count) return;
            for (int i = 0; i < Runways.Count; i++)
            {
                Runway a = Runways[i], b = was.Runways[i];
                if (a.X0 != b.X0 || a.Z0 != b.Z0 || a.X1 != b.X1 || a.Z1 != b.Z1 || a.Elevation != b.Elevation || a.Width != b.Width || a.Id != b.Id) return;
            }

            for (int i = 0; i < Stands.Count; i++)
            {
                Stand a = Stands[i], b = was.Stands[i];
                if (a.X != b.X || a.Y != b.Y || a.Z != b.Z || a.Yaw != b.Yaw || a.Id != b.Id) return;
            }

            for (int i = 0; i < HoldingM.Count; i++)
            {
                if (HoldingM[i] != was.HoldingM[i]) return;
            }

            m_Router = was.m_Router;
            m_RouterMade = true;
        }

        /// <summary>The id of the runway at <paramref name="index"/> (0 for none): its part id, else its place plus one.</summary>
        public int RunwayId(int index) => index < 0 || index >= Runways.Count ? 0 : Runways[index].Id > 0 ? Runways[index].Id : index + 1;

        /// <summary>Where the runway of id <paramref name="id"/> is in <see cref="Runways"/>, or -1.</summary>
        public int RunwayIndex(int id)
        {
            if (id <= 0) return -1;
            for (int i = 0; i < Runways.Count; i++)
            {
                if (RunwayId(i) == id) return i;
            }

            return -1;
        }

        RunwayLink[] m_Links;
        int m_LinksFor = -1;

        /// <summary>
        /// How runway <paramref name="j"/> works with runway <paramref name="i"/>
        /// while <paramref name="i"/> is used from its end A or B (<see cref="RunwayLayout.Pair"/>),
        /// worked out once; <see cref="RunwayLink.Independent"/> for a runway with itself.
        /// </summary>
        public RunwayLink LinkOf(int i, int j, bool iFromA)
        {
            int n = Runways.Count;
            if (i == j || i < 0 || j < 0 || i >= n || j >= n) return RunwayLink.Independent;
            if (m_Links == null || m_LinksFor != n)
            {
                m_Links = new RunwayLink[n * n * 2];
                for (int a = 0; a < n; a++)
                {
                    for (int b = 0; b < n; b++)
                    {
                        if (a == b) continue;
                        m_Links[(a * n + b) * 2] = RunwayLayout.Pair(Runways[a], Runways[b], true).Link;
                        m_Links[(a * n + b) * 2 + 1] = RunwayLayout.Pair(Runways[a], Runways[b], false).Link;
                    }
                }

                m_LinksFor = n;
            }

            return m_Links[(i * n + j) * 2 + (iFromA ? 0 : 1)];
        }

        /// <summary>Whether it takes planes of that type (<see cref="Aircraft"/>, <see cref="Admits"/>).</summary>
        public bool Takes(AircraftType type)
        {
            if (!NarrowFreighters && type.Design.Freighter && type.Design.Letter < CodeLetter.D) return false;
            if (Admits != null && !Admits(type)) return false;
            if (Aircraft.Count == 0) return true;
            foreach (string id in Aircraft)
            {
                if (string.Equals(id, type.FullId, StringComparison.Ordinal)) return true;
            }

            return false;
        }

        /// <summary>The longest runway's index, -1 without runways (the first of equal ones).</summary>
        public int LongestRunway
        {
            get
            {
                int best = -1;
                for (int i = 0; i < Runways.Count; i++)
                {
                    if (best < 0 || Runways[i].Length > Runways[best].Length + 1e-6) best = i;
                }

                return best;
            }
        }

        /// <summary><see cref="MovementsPerHour"/>, or its default when that is 0.</summary>
        public double MovementsPerHourOrDefault => PassengerMovementsPerHour + Math.Max(0, FreighterMovementsPerHour);

        /// <summary>Those of <see cref="MovementsPerHourOrDefault"/> that are not freighters on stands of their own (issue #1421): none at an airport with freighter stands only.</summary>
        public double PassengerMovementsPerHour
        {
            get
            {
                if (MovementsPerHour > 0) return MovementsPerHour;
                if (FreighterMovementsPerHour > 0 || NightWavePerHour > 0 || HasFreighterStands) return 0;
                int longest = LongestRunway;
                if (longest < 0) return 0;
                double perDay = Runways.Count * (double)AirLinkCapacity.MovementsPerRunwayPerDay((int)Runways[longest].Length);
                return perDay / FlightPlans.FlyingHoursPerDay;
            }
        }

        /// <summary>The middle of the stands (the apron), or of the longest runway when it has none.</summary>
        public FlightPoint Apron
        {
            get
            {
                if (Stands.Count == 0) return LongestRunway >= 0 ? Runways[LongestRunway].Middle : new FlightPoint(0, 0, 0);
                double x = 0, y = 0, z = 0;
                foreach (Stand s in Stands)
                {
                    x += s.X;
                    y += s.Y;
                    z += s.Z;
                }

                return new FlightPoint(x / Stands.Count, y / Stands.Count, z / Stands.Count);
            }
        }
    }

    /// <summary>Where the airports come from: the airports (#219) implement it; <see cref="FixedAirfields"/> for tests.</summary>
    public interface IAirfieldSource
    {
        /// <summary>Changes whenever an airport is built, changed or removed.</summary>
        int Version { get; }

        /// <summary>Adds every airport, in a fixed order (by id).</summary>
        void GetAirfields(List<Airfield> into);
    }

    /// <summary>A fixed list of airports, for tests and the console until the airports report theirs.</summary>
    public sealed class FixedAirfields : IAirfieldSource
    {
        readonly List<Airfield> m_Airfields = new List<Airfield>();

        public int Version { get; private set; }

        public void Set(IEnumerable<Airfield> airfields)
        {
            m_Airfields.Clear();
            if (airfields != null) m_Airfields.AddRange(airfields);
            m_Airfields.Sort((a, b) => a.Id.CompareTo(b.Id));
            Version++;
        }

        public void Add(Airfield airfield)
        {
            m_Airfields.RemoveAll(a => a.Id == airfield.Id);
            m_Airfields.Add(airfield);
            m_Airfields.Sort((a, b) => a.Id.CompareTo(b.Id));
            Version++;
        }

        public void GetAirfields(List<Airfield> into) => into.AddRange(m_Airfields);
    }

    /// <summary>The map's rectangle, map metres: flights join and leave their air routes <see cref="FlightPlans.EdgeMarginM"/> beyond it.</summary>
    public struct FlightBounds
    {
        public double MinX, MinZ, MaxX, MaxZ;

        public FlightBounds(double minX, double minZ, double maxX, double maxZ)
        {
            MinX = minX;
            MinZ = minZ;
            MaxX = maxX;
            MaxZ = maxZ;
        }
    }

    /// <summary>What a plane is doing (issue #220), in the order of a visit: it lands, parks, leaves.</summary>
    public enum FlightPhase : byte
    {
        /// <summary>Flying in from its air route at the map edge, down the glide slope to the runway.</summary>
        Approach,

        /// <summary>On the runway from touchdown, braking to taxiing speed.</summary>
        Landing,

        /// <summary>From the runway to its stand.</summary>
        TaxiIn,

        /// <summary>Parked, turned round: unloaded, cleaned, fuelled, boarded.</summary>
        AtStand,

        /// <summary>Pushed back off the stand by a tug, tail first.</summary>
        Pushback,

        /// <summary>To the holding point beside the runway's end.</summary>
        TaxiOut,

        /// <summary>Waiting at the holding point for the runway to be clear.</summary>
        Holding,

        /// <summary>Onto the runway and lined up on the centre line.</summary>
        LineUp,

        /// <summary>The take-off run, to lift-off.</summary>
        TakeOffRoll,

        /// <summary>Climbing out to its air route; gone at the map edge.</summary>
        Climb,

        /// <summary>Waiting in a holding stack off the map's edge for its turn to land (issue #955, <see cref="Holding"/>).</summary>
        Stack,

        /// <summary>Climbing away on the missed-approach path, the runway not clear in time, to join the sequence again (issue #955, <see cref="GoAround"/>).</summary>
        GoAround,

        /// <summary>On its way from its stack to another airport's, or off the map, the weather below the minima too long (issue #1449).</summary>
        Diverting,
    }

    /// <summary>
    /// A kind of plane as the flights need it (issue #220), from a vehicle
    /// asset with mode "air" and role "aircraft" fast enough to need a runway
    /// (<see cref="FixedWingKmh"/>; helicopters and balloons are slower):
    /// size, speeds, take-off and landing runs, noise and turnaround.
    /// Speeds are worked out from the asset's top speed: rotation at about a
    /// third of it (an airliner's 145 knots), the approach a little slower,
    /// the climb at most 250 knots (the limit below 10 000 ft).
    /// </summary>
    public sealed class AircraftType
    {
        /// <summary>Slowest top speed of a plane that takes off from a runway, km/h.</summary>
        public const double FixedWingKmh = 300;

        /// <summary>250 knots, the speed limit below 10 000 ft, m/s.</summary>
        public const double ClimbLimit = 128.6;

        /// <summary>From a sound level at 7.5 m (the assets' noise_db) to sound power over the half sphere above the ground: 10 log10(2 pi 7.5²).</summary>
        public const double PowerFromLevelAt7m5 = 25.5;

        /// <summary>The asset's key (<see cref="AssetCatalog.KeyOf"/>), what saves keep; 0 for a made-up type.</summary>
        public uint Key;

        public string FullId = string.Empty;

        /// <summary>Wingspan (the model's width) and length, metres.</summary>
        public double Wingspan = 34, Length = 38;

        /// <summary>Top speed, m/s.</summary>
        public double TopSpeed = 233;

        /// <summary>On the take-off run, m/s².</summary>
        public double Acceleration = 2;

        /// <summary>On the landing run, m/s².</summary>
        public double Braking = 2;

        /// <summary>Sound level at 7.5 m at take-off power, dB(A).</summary>
        public double NoiseDb = 125;

        /// <summary>Time parked between landing and pushback, seconds of the movement clock.</summary>
        public double TurnaroundSeconds = 1800;

        /// <summary>Seats and passenger doors (the asset's), cargo tonnes, and its <c>[vehicle_aircraft]</c> data (issue #1415; null: none given).</summary>
        public int Seats, Doors;
        public double CargoTonnes;
        public AircraftSpec Spec;

        /// <summary>Its take-off field length at its maximum weight, sea level, metres: the asset's, else the nearest airliner class's, else from its length [E].</summary>
        public double FieldLengthM
        {
            get
            {
                if (Spec != null && Spec.FieldLengthM > 0) return Spec.FieldLengthM;
                AircraftCategory c = Airports.AircraftOfLength(Length);
                if (c != null && Math.Abs(c.LengthM - Length) <= 0.15 * Length) return c.TakeOffRunM;
                return Math.Max(RunwayNeeded, 25 * Length + 1_000);
            }
        }

        AircraftDesign m_Design;

        /// <summary>What an airport built from parts checks it against (issue #1415, <see cref="AircraftDesign"/>), worked out once.</summary>
        public AircraftDesign Design => m_Design ??= AircraftDesign.Of(this);

        /// <summary>Speed it lifts off at, m/s.</summary>
        public double RotationSpeed => Math.Max(40, Math.Min(85, 0.32 * TopSpeed));

        /// <summary>Speed on the final approach, m/s.</summary>
        public double ApproachSpeed => 0.95 * RotationSpeed;

        /// <summary>Speed in the climb and while joining or leaving the air route, m/s.</summary>
        public double ClimbSpeed => Math.Max(RotationSpeed, Math.Min(ClimbLimit, 0.62 * TopSpeed));

        /// <summary>Length of the take-off run from standing to lift-off, metres.</summary>
        public double TakeOffRun => RotationSpeed * RotationSpeed / (2 * Math.Max(0.5, Acceleration));

        /// <summary>Length of the landing run from touchdown to taxiing speed, metres.</summary>
        public double LandingRun
        {
            get
            {
                double v = ApproachSpeed, t = FlightPlans.TaxiSpeed;
                return Math.Max(0, v * v - t * t) / (2 * Math.Max(1, Braking));
            }
        }

        /// <summary>Shortest runway it uses: the longer of the take-off and the landing, with their lead-ins and a margin, metres.</summary>
        public double RunwayNeeded =>
            Math.Max(FlightPlans.LineUpM + FlightPlans.LineUpRunM + TakeOffRun, FlightPlans.AimPointM + LandingRun) + FlightPlans.RunwayMarginM;

        /// <summary>Sound power at take-off power, dB(A) re 1 pW.</summary>
        public double SoundPowerDb => NoiseDb + PowerFromLevelAt7m5;

        public bool Suits(in Runway runway) => runway.Length + 1e-6 >= RunwayNeeded;

        /// <summary>A typical narrow-body airliner, for the noise of the flight paths and for tests.</summary>
        public static AircraftType Typical => new AircraftType { FullId = "typical-airliner" };

        /// <summary>The type of a vehicle asset, or null when it is not a plane that needs a runway.</summary>
        public static AircraftType From(CatalogAsset asset)
        {
            AssetDefinition d = asset?.Definition;
            if (d == null || d.Type != BuildingType.Vehicle || d.Mode != VehicleMode.Air) return null;
            if (AssetCatalog.RoleOf(d) != "aircraft" || d.MaxSpeedKmh < FixedWingKmh) return null;
            VehicleSpec s = d.Spec ?? new VehicleSpec();
            return new AircraftType
            {
                Key = asset.Key,
                FullId = asset.FullId ?? string.Empty,
                Wingspan = d.WidthMetres > 0 ? d.WidthMetres : 34,
                Length = d.DepthMetres > 0 ? d.DepthMetres : 38,
                TopSpeed = d.MaxSpeedKmh / 3.6,
                Acceleration = s.AccelerationMs2 > 0 ? s.AccelerationMs2 : 2,
                Braking = s.BrakingMs2 > 0 ? s.BrakingMs2 : 2,
                NoiseDb = s.NoiseDb > 0 ? s.NoiseDb : 120,
                TurnaroundSeconds = s.LoadingMinutes > 0 ? s.LoadingMinutes * 60 : 1800,
                Seats = s.Seats > 0 ? s.Seats : d.Passengers,
                Doors = s.Doors,
                CargoTonnes = d.CargoTonnes,
                Spec = d.Aircraft,
            };
        }

        /// <summary>The planes of a catalog offered at a calendar time, by key (so every machine picks alike).</summary>
        public static List<AircraftType> FromCatalog(AssetCatalog catalog, long calendarMs)
        {
            var types = new List<AircraftType>();
            if (catalog == null) return types;
            foreach (CatalogAsset a in catalog.Vehicles)
            {
                AircraftType t = From(a);
                if (t != null && AssetAvailability.IsAvailable(a, calendarMs)) types.Add(t);
            }

            types.Sort((a, b) => a.Key.CompareTo(b.Key));
            return types;
        }

        public override string ToString() => FullId;
    }

    /// <summary>
    /// One plane (issue #220): an agent that lands at an airport, taxis to a
    /// stand, turns round, taxis out, takes off and leaves by an air route.
    /// What is saved: its type, airport, runway and the way it uses it, stand,
    /// air route, phase, place and speed on the phase's path, and time left
    /// waiting. The path itself is derived (<see cref="FlightPlans.PathFor"/>).
    /// </summary>
    public sealed class Aircraft
    {
        public int Id;
        public uint TypeKey;
        public long AirfieldId;
        public int Runway;
        public bool FromA = true;

        /// <summary>Its stand's id (<see cref="Airfield.StandId"/>; 0: none).</summary>
        public int Stand;

        /// <summary>The air route it came in by or leaves by, degrees clockwise from north.</summary>
        public double RouteBearing;

        public FlightPhase Phase;
        public FlyingAgent Agent;

        /// <summary>Seconds left parked (<see cref="FlightPhase.AtStand"/>).</summary>
        public double Wait;

        /// <summary>In a holding stack (<see cref="FlightPhase.Stack"/>): its level, 0 the lowest, and its height now, metres above sea level (it moves between levels).</summary>
        public int HoldLevel;

        public double HoldHeight;

        /// <summary>Going around (<see cref="FlightPhase.GoAround"/>): how far along its approach it was when it went around, metres.</summary>
        public double Missed;

        /// <summary>How it flies its approach (issue #1449), set when it is given its runway.</summary>
        public ApproachProcedure Procedure;

        /// <summary>It has diverted from another airport (issue #1449): it does so once, the next time it leaves the map.</summary>
        public bool Diverted;

        /// <summary>Diverting (<see cref="FlightPhase.Diverting"/>): where it left its stack and its heading there, radians.</summary>
        public FlightPoint DivertedAt;

        public double DivertedYaw;

        /// <summary>Its class and its goods (issue #1421, <see cref="FlightCargo"/>).</summary>
        public readonly FlightCargo Cargo = new FlightCargo();

        /// <summary>Its type (not saved: looked up by <see cref="TypeKey"/>).</summary>
        public AircraftType Type { get; set; }

        /// <summary>The path of the current phase (not saved: rebuilt), null while parked or holding.</summary>
        public FlightPath Path { get; set; }

        /// <summary>Its way on the ground as blocks (issue #955, <see cref="TaxiBlocks"/>; not saved: rebuilt), null off the ground.</summary>
        public TaxiRoute Taxi { get; set; }

        /// <summary>On the runway: lining up, rolling for take-off or landing.</summary>
        public bool OnRunway => Phase == FlightPhase.LineUp || Phase == FlightPhase.TakeOffRoll || Phase == FlightPhase.Landing;

        public bool Airborne => Phase == FlightPhase.Approach || Phase == FlightPhase.Climb || Phase == FlightPhase.Stack || Phase == FlightPhase.GoAround || Phase == FlightPhase.Diverting;

        /// <summary>Keeps its stand: from the start of the approach (or holding, going around, or diverting to it) until pushed back.</summary>
        public bool HoldsStand => Phase <= FlightPhase.Pushback || Phase == FlightPhase.Stack || Phase == FlightPhase.GoAround || (Phase == FlightPhase.Diverting && Stand > 0);

        /// <summary>Where it is and which way its nose points: tail first while pushed back; parked at its stand.</summary>
        public FlightPose PoseOn(Airfield airfield)
        {
            if (Path == null || Path.Count == 0)
            {
                int k = airfield?.StandIndex(Stand) ?? -1;
                if (k >= 0)
                {
                    Stand s = airfield.Stands[k];
                    FlightPoint at = s.ParkedAt(Type);
                    if (Phase == FlightPhase.AtStand) return new FlightPose(at.X, at.Y, at.Z, s.Yaw, 0);
                }

                return new FlightPose(0, 0, 0, 0, 0);
            }

            FlightPose p = Agent.Pose(Path);
            // In a stack the racetrack is flown at the plane's own level.
            if (Phase == FlightPhase.Stack) return new FlightPose(p.X, HoldHeight, p.Z, p.Yaw, 0);
            if (Phase == FlightPhase.Pushback) return new FlightPose(p.X, p.Y, p.Z, p.Yaw + Math.PI, -p.Pitch);
            // On the ground the nose stays level; the wheels follow the taxiway's slope only.
            return Airborne ? p : new FlightPose(p.X, p.Y, p.Z, p.Yaw, 0);
        }

        public override string ToString() => $"#{Id} {Type?.FullId ?? TypeKey.ToString()} {Phase} {Agent}";
    }

    /// <summary>
    /// The geometry of flights (issue #220): taxi routes, take-offs and climbs
    /// out to an air route, approaches down the glide slope and landing runs.
    /// Everything a plane flies follows from its airport, runway, direction,
    /// stand, air route and type, so nothing of it is saved. Plain C#.
    /// </summary>
    public static class FlightPlans
    {
        /// <summary>The standard instrument glide slope, degrees.</summary>
        public const double GlideSlopeDegrees = 3;

        /// <summary>How far before the runway the final approach starts (the final approach fix), metres.</summary>
        public const double FinalApproachM = 6000;

        /// <summary>Where on the runway the glide slope meets it, from the end, metres (the aiming point markings).</summary>
        public const double AimPointM = 300;

        /// <summary>Climb gradient after lift-off, rise per metre (8 %, about 4.6°).</summary>
        public const double ClimbGradient = 0.08;

        /// <summary>Straight ahead after lift-off before turning to the air route, metres.</summary>
        public const double ClimbOutM = 2500;

        /// <summary>Descent gradient while joining the approach, rise per metre.</summary>
        public const double DescentGradient = 0.05;

        /// <summary>Height above the runway at which planes join and leave their air routes, metres.</summary>
        public const double RouteHeightM = 1500;

        /// <summary>How far beyond the map's edge planes appear and disappear, metres.</summary>
        public const double EdgeMarginM = 1500;

        /// <summary>Radius of turns in the air, metres (about 25° of bank at 200 knots, a little tight).</summary>
        public const double AirTurnRadiusM = 1200;

        /// <summary>How wide the turn onto the approach swings out, metres beside the centre line.</summary>
        public const double BaseOffsetM = 3000;

        /// <summary>Taxiing speed, m/s (about 20 knots), and the radius of taxiway turns, metres.</summary>
        public const double TaxiSpeed = 10, TaxiTurnRadiusM = 30;

        /// <summary>How far into the runway planes turn onto it, and how far they then roll lining up, metres.</summary>
        public const double LineUpM = 30, LineUpRunM = 30;

        /// <summary>How far from the runway's edge planes hold and turn off, metres.</summary>
        public const double HoldingOffsetM = 60;

        /// <summary>Runway left over at the end of the take-off or landing run, metres.</summary>
        public const double RunwayMarginM = 100;

        /// <summary>How far before the stand planes taxiing in are lined up with it, metres.</summary>
        public const double StandLeadM = 40;

        /// <summary>Speed of a pushback, m/s.</summary>
        public const double PushbackSpeed = 1.5;

        /// <summary>Speeding up and slowing down in the air, m/s², and on the ground while taxiing.</summary>
        public const double AirAccel = 1.0, AirDecel = 0.8, TaxiAccel = 0.5, TaxiDecel = 1.0;

        /// <summary>The hours of a day an airport's daily movements are spread over (fewer at night).</summary>
        public const double FlyingHoursPerDay = 16;

        /// <summary>Most tail wind a runway is used with before planes turn it round, m/s (about 5 knots).</summary>
        public const double TailwindLimit = 2.5;

        /// <summary>Planes join the approach no more often than this on one runway, and take off no more often, seconds.</summary>
        public const double ArrivalSpacingS = 120, DepartureSpacingS = 60;

        /// <summary>A departure does not line up when an arrival is closer than this to touching down, seconds.</summary>
        public const double ArrivalGapS = 75;

        static double Tan(double degrees) => Math.Tan(degrees * Math.PI / 180);

        /// <summary>The side of the runway the apron is on: +1 to the left of the direction from A, -1 to the right.</summary>
        public static int ApronSide(Airfield airfield, in Runway runway)
        {
            runway.Direction(true, out double ux, out double uz);
            FlightPoint apron = airfield.Apron, mid = runway.Middle;
            double left = (apron.X - mid.X) * -uz + (apron.Z - mid.Z) * ux;
            return left < 0 ? -1 : 1;
        }

        /// <summary>The left normal of a direction (ux, uz): (-uz, ux).</summary>
        static void Left(double ux, double uz, out double nx, out double nz)
        {
            nx = -uz;
            nz = ux;
        }

        /// <summary>
        /// Where an air route at <paramref name="bearingDegrees"/> from
        /// <paramref name="from"/> crosses the map's edge, <see cref="EdgeMarginM"/>
        /// beyond it, on the ground (height from <paramref name="from"/>).
        /// </summary>
        public static FlightPoint EdgePoint(FlightPoint from, double bearingDegrees, FlightBounds bounds)
        {
            double a = bearingDegrees * Math.PI / 180, dx = Math.Sin(a), dz = Math.Cos(a);
            double minX = bounds.MinX - EdgeMarginM, maxX = bounds.MaxX + EdgeMarginM, minZ = bounds.MinZ - EdgeMarginM, maxZ = bounds.MaxZ + EdgeMarginM;
            double t = double.PositiveInfinity;
            if (dx > 1e-9) t = Math.Min(t, (maxX - from.X) / dx);
            else if (dx < -1e-9) t = Math.Min(t, (minX - from.X) / dx);
            if (dz > 1e-9) t = Math.Min(t, (maxZ - from.Z) / dz);
            else if (dz < -1e-9) t = Math.Min(t, (minZ - from.Z) / dz);
            if (double.IsInfinity(t) || t < EdgeMarginM) t = EdgeMarginM;
            return new FlightPoint(from.X + dx * t, from.Y, from.Z + dz * t);
        }

        /// <summary>Bearing of a ground direction, degrees clockwise from north, 0 to 360.</summary>
        public static double BearingOf(double dx, double dz)
        {
            double b = Math.Atan2(dx, dz) * 180 / Math.PI;
            return b < 0 ? b + 360 : b;
        }

        /// <summary>
        /// The path of a plane's current phase; null while parked or holding
        /// (it stands still). <paramref name="bayM"/>: the length of its
        /// runway's holding bay, where the taxi-out path ends (issue #955, <see cref="TaxiBlocks.BayLength"/>).
        /// </summary>
        public static FlightPath PathFor(Aircraft a, Airfield f, FlightBounds bounds, double bayM = 0)
        {
            if (a == null || f == null || a.Type == null || a.Runway < 0 || a.Runway >= f.Runways.Count) return null;
            Runway r = f.Runways[a.Runway];
            int stand = f.StandIndex(a.Stand);
            // An airport of parts: its own way over the taxiway network (issue #1427).
            FlightPath routed = f.Router?.PathFor(a.Phase, a.Runway, a.FromA, a.Type, stand);
            if (routed != null) return routed;
            switch (a.Phase)
            {
                case FlightPhase.Approach: return ApproachPaths.Path(f, r, a.FromA, a.RouteBearing, bounds, a.Procedure);
                case FlightPhase.Landing: return Landing(r, a.FromA, a.Type);
                case FlightPhase.TaxiIn: return TaxiIn(f, r, a.FromA, a.Type, stand, a.Runway);
                case FlightPhase.Pushback: return Pushback(f, r, a.FromA, a.Type, stand);
                case FlightPhase.TaxiOut:
                case FlightPhase.Holding: return TaxiOut(f, r, a.FromA, a.Type, stand, bayM, a.Runway);
                case FlightPhase.LineUp: return LineUp(f, r, a.FromA);
                case FlightPhase.TakeOffRoll: return TakeOffRoll(r, a.FromA, a.Type);
                case FlightPhase.Climb: return Climb(r, a.FromA, a.Type, a.RouteBearing, bounds);
                case FlightPhase.Stack: return Holding.Racetrack(Holding.StackRunway(f), a.RouteBearing, bounds);
                case FlightPhase.GoAround: return GoAround.MissedApproach(f, r, a.FromA, a.RouteBearing, bounds, a.Missed, a.Procedure);
                case FlightPhase.Diverting: return AirTraffic.DiversionPath(a, f, bounds);
                default: return null;
            }
        }

        /// <summary>The holding point beside the runway's end, on the apron's side.</summary>
        public static FlightPoint HoldingPoint(Airfield f, in Runway r, bool fromA)
        {
            r.Direction(fromA, out double ux, out double uz);
            Left(ux, uz, out double nx, out double nz);
            double side = ApronSide(f, r) * (fromA ? 1 : -1);
            FlightPoint s = r.Start(fromA);
            double off = r.Width * 0.5 + HoldingOffsetM;
            return new FlightPoint(s.X + ux * LineUpM + nx * side * off, r.Elevation, s.Z + uz * LineUpM + nz * side * off);
        }

        /// <summary>Where the take-off run starts, lined up on the centre line.</summary>
        public static FlightPoint RollStart(in Runway r, bool fromA)
        {
            r.Direction(fromA, out double ux, out double uz);
            return r.Start(fromA).Moved(ux, uz, LineUpM + LineUpRunM);
        }

        /// <summary>Speed lining up, m/s: walking pace, but taxiing speed when it first has to taxi back along the runway (issue #1427).</summary>
        public static double LineUpSpeed(FlightPath path) => path != null && path.Length > 300 ? TaxiSpeed : TaxiSpeed * 0.5;

        /// <summary>From the holding point onto the runway, turning onto the centre line.</summary>
        public static FlightPath LineUp(Airfield f, in Runway r, bool fromA)
        {
            r.Direction(fromA, out double ux, out double uz);
            FlightPoint corner = r.Start(fromA).Moved(ux, uz, LineUpM);
            return FlightPath.Rounded(new[] { HoldingPoint(f, r, fromA), corner, RollStart(r, fromA) }, TaxiTurnRadiusM, 5);
        }

        /// <summary>The take-off run, from lined up to lift-off.</summary>
        public static FlightPath TakeOffRoll(in Runway r, bool fromA, AircraftType type)
        {
            r.Direction(fromA, out double ux, out double uz);
            FlightPoint start = RollStart(r, fromA);
            return new FlightPath(new[] { start, start.Moved(ux, uz, type.TakeOffRun) });
        }

        /// <summary>
        /// From lift-off straight ahead for <see cref="ClimbOutM"/>, then a turn
        /// onto the air route (through a point to the side when it lies behind),
        /// climbing at <see cref="ClimbGradient"/> up to <see cref="RouteHeightM"/>,
        /// to where it leaves the map.
        /// </summary>
        public static FlightPath Climb(in Runway r, bool fromA, AircraftType type, double bearing, FlightBounds bounds)
        {
            r.Direction(fromA, out double ux, out double uz);
            FlightPoint lift = RollStart(r, fromA).Moved(ux, uz, type.TakeOffRun);
            double top = r.Elevation + RouteHeightM;
            var corners = new List<FlightPoint> { lift };
            FlightPoint c1 = lift.Moved(ux, uz, ClimbOutM, ClimbOutM * ClimbGradient);
            corners.Add(c1);
            // The route leaves from the airport (as arrivals come in to it), not from where the climb turns.
            FlightPoint exit = EdgePoint(r.Middle, bearing, bounds);
            double ex = exit.X - c1.X, ez = exit.Z - c1.Z;
            if (ex * ux + ez * uz < 0)
            {
                // The route lies behind: turn out to the side it is on first.
                Left(ux, uz, out double nx, out double nz);
                double side = ex * nx + ez * nz >= 0 ? 1 : -1;
                corners.Add(c1.Moved(nx * side + ux * 0.5, nz * side + uz * 0.5, BaseOffsetM));
            }

            corners.Add(exit);
            Climbing(corners, top);
            return FlightPath.Rounded(corners, AirTurnRadiusM, 150);
        }

        /// <summary>Sets the heights of the points after the second to a steady climb, capped at <paramref name="top"/>.</summary>
        static void Climbing(List<FlightPoint> corners, double top)
        {
            for (int i = 2; i < corners.Count; i++)
            {
                double y = Math.Min(top, Math.Max(corners[i - 1].Y, corners[i - 1].Y + corners[i - 1].GroundDistanceTo(corners[i]) * ClimbGradient));
                corners[i] = corners[i].WithY(Math.Max(y, corners[i - 1].Y));
            }
        }

        /// <summary>
        /// From the holding fix just beyond the map's edge (<see cref="Holding.Fix(FlightPoint, double)"/>,
        /// where a stack's planes leave from) along the air route to touchdown: descending onto
        /// the final approach fix <see cref="FinalApproachM"/> before the runway
        /// (swinging out to the side first when the route comes from ahead or
        /// abeam), then straight down the <see cref="GlideSlopeDegrees"/> glide
        /// slope to the aiming point.
        /// </summary>
        public static FlightPath Approach(Airfield f, in Runway r, bool fromA, double bearing, FlightBounds bounds)
        {
            r.Direction(fromA, out double ux, out double uz);
            Left(ux, uz, out double nx, out double nz);
            FlightPoint start = r.Start(fromA);
            FlightPoint aim = start.Moved(ux, uz, AimPointM);
            FlightPoint fix = start.Moved(ux, uz, -FinalApproachM, (FinalApproachM + AimPointM) * Tan(GlideSlopeDegrees));
            // From the airport's stack for the route (issue #1419: the same for each of its runways).
            FlightPoint entry = EdgePoint(f != null && f.Runways.Count > 0 ? Holding.StackRunway(f).Middle : r.Middle, bearing, bounds);
            double top = r.Elevation + RouteHeightM;

            // From the fix back towards the entry: each point higher by the descent, at most the route's height.
            var back = new List<FlightPoint> { fix };
            double along = (entry.X - start.X) * ux + (entry.Z - start.Z) * uz;
            double side = (entry.X - start.X) * nx + (entry.Z - start.Z) * nz >= 0 ? 1 : -1;
            if (along > -FinalApproachM * 0.5)
            {
                back.Add(fix.Moved(nx * side, nz * side, BaseOffsetM));
                if (along > 0) back.Add(start.Moved(nx * side, nz * side, BaseOffsetM).Moved(ux, uz, 1000));
            }

            back.Add(entry);
            for (int i = 1; i < back.Count; i++)
            {
                double y = Math.Min(top, back[i - 1].Y + back[i - 1].GroundDistanceTo(back[i]) * DescentGradient);
                back[i] = back[i].WithY(Math.Max(y, back[i - 1].Y));
            }

            back.Add(Holding.Fix(entry, bearing).WithY(top));

            back.Reverse();
            back.Add(aim);
            return FlightPath.Rounded(back, AirTurnRadiusM, 150);
        }

        /// <summary>Where the landing run ends: at taxiing speed, kept short of the far end.</summary>
        public static FlightPoint RollOut(in Runway r, bool fromA, AircraftType type)
        {
            r.Direction(fromA, out double ux, out double uz);
            double run = Math.Min(AimPointM + type.LandingRun, Math.Max(AimPointM + 1, r.Length - RunwayMarginM));
            return r.Start(fromA).Moved(ux, uz, run);
        }

        /// <summary>From touchdown on the aiming point to the end of the landing run.</summary>
        public static FlightPath Landing(in Runway r, bool fromA, AircraftType type)
        {
            r.Direction(fromA, out double ux, out double uz);
            return new FlightPath(new[] { r.Start(fromA).Moved(ux, uz, AimPointM), RollOut(r, fromA, type) });
        }

        /// <summary>Off the runway to the apron's side and along the taxiway to the stand, lined up with it.</summary>
        public static FlightPath TaxiIn(Airfield f, in Runway r, bool fromA, AircraftType type, int stand, int runway = 0)
        {
            r.Direction(fromA, out double ux, out double uz);
            Left(ux, uz, out double nx, out double nz);
            double side = ApronSide(f, r) * (fromA ? 1 : -1);
            FlightPoint stop = RollOut(r, fromA, type);
            FlightPoint off = stop.Moved(ux, uz, 40).Moved(nx * side, nz * side, r.Width * 0.5 + HoldingOffsetM);
            var corners = new List<FlightPoint> { stop };
            if (stand < 0 || stand >= f.Stands.Count)
            {
                corners.Add(off);
                return FlightPath.Rounded(corners, TaxiTurnRadiusM, 5);
            }

            Stand s = f.Stands[stand];
            FlightPoint at = s.ParkedAt(type);
            FlightPoint lead = at.Moved(Math.Sin(s.Yaw), Math.Cos(s.Yaw), -StandLeadM);
            Route(corners, off, lead, f.TaxiwayFor(runway));
            corners.Add(at);
            return FlightPath.Rounded(corners, TaxiTurnRadiusM, 5);
        }

        /// <summary>Tail first off the stand, swinging the tail away from the way it will taxi.</summary>
        public static FlightPath Pushback(Airfield f, in Runway r, bool fromA, AircraftType type, int stand)
        {
            if (stand < 0 || stand >= f.Stands.Count) return null;
            Stand s = f.Stands[stand];
            double fx = Math.Sin(s.Yaw), fz = Math.Cos(s.Yaw);
            FlightPoint at = s.ParkedAt(type);
            FlightPoint back = at.Moved(fx, fz, -(type.Length * 0.8 + 10));
            FlightPoint hold = HoldingPoint(f, r, fromA);
            Left(fx, fz, out double nx, out double nz);
            double towards = (hold.X - back.X) * nx + (hold.Z - back.Z) * nz >= 0 ? 1 : -1;
            // The tail swings to the side away from the holding point, so the nose ends up pointing towards it.
            FlightPoint swung = back.Moved(-nx * towards, -nz * towards, type.Length * 0.6);
            return FlightPath.Rounded(new[] { at, back, swung }, type.Length * 0.6, 3);
        }

        /// <summary>
        /// From the end of the pushback along the taxiway to the holding point;
        /// with a holding bay <paramref name="bayM"/> metres long, into the bay
        /// at its far end and along it, beside the runway, to the holding point.
        /// </summary>
        public static FlightPath TaxiOut(Airfield f, in Runway r, bool fromA, AircraftType type, int stand, double bayM = 0, int runway = 0)
        {
            FlightPath push = Pushback(f, r, fromA, type, stand);
            FlightPoint from = push != null ? push.End : f.Apron;
            var corners = new List<FlightPoint> { from };
            FlightPoint hold = HoldingPoint(f, r, fromA);
            if (bayM > 0)
            {
                // Into the holding bay at its far end, then along it to the holding point (issue #955).
                r.Direction(fromA, out double ux, out double uz);
                Route(corners, from, hold.Moved(ux, uz, bayM), f.TaxiwayFor(runway));
                corners.Add(hold);
            }
            else Route(corners, from, hold, f.TaxiwayFor(runway));
            return FlightPath.Rounded(corners, TaxiTurnRadiusM, 5);
        }

        /// <summary>
        /// Adds the way from <paramref name="from"/> to <paramref name="to"/>
        /// along the taxiway (onto it at its nearest point, off at the point
        /// nearest <paramref name="to"/>), ending at <paramref name="to"/>;
        /// straight across without a taxiway. <paramref name="from"/> itself is
        /// not added.
        /// </summary>
        public static void Route(List<FlightPoint> into, FlightPoint from, FlightPoint to, IReadOnlyList<FlightPoint> taxiway)
        {
            if (taxiway != null && taxiway.Count >= 2)
            {
                FlightPoint on = Nearest(taxiway, from, out int i, out double ti);
                FlightPoint off = Nearest(taxiway, to, out int j, out double tj);
                into.Add(on);
                if (i < j || (i == j && tj > ti))
                {
                    for (int k = i + 1; k <= j; k++) into.Add(taxiway[k]);
                }
                else if (i > j || (i == j && tj < ti))
                {
                    for (int k = i; k > j; k--) into.Add(taxiway[k]);
                }

                into.Add(off);
            }

            into.Add(to);
        }

        /// <summary>The point of a line through <paramref name="points"/> nearest <paramref name="p"/> on the ground, its piece and how far along it.</summary>
        public static FlightPoint Nearest(IReadOnlyList<FlightPoint> points, FlightPoint p, out int piece, out double t)
        {
            piece = 0;
            t = 0;
            double best = double.PositiveInfinity;
            FlightPoint nearest = points[0];
            for (int k = 0; k + 1 < points.Count; k++)
            {
                FlightPoint a = points[k], b = points[k + 1];
                double dx = b.X - a.X, dz = b.Z - a.Z, l2 = dx * dx + dz * dz;
                double u = l2 > 1e-12 ? Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Z - a.Z) * dz) / l2)) : 0;
                FlightPoint c = FlightPoint.Lerp(a, b, u);
                double d = c.GroundDistanceTo(p);
                if (d < best - 1e-9)
                {
                    best = d;
                    nearest = c;
                    piece = k;
                    t = u;
                }
            }

            return nearest;
        }
    }

    /// <summary>
    /// The planes over the city (issue #220): agents that fly in along an
    /// air route from the map's edge, land, taxi to a stand, turn round, push
    /// back, taxi out, wait their turn, take off and climb out to an air route.
    /// Each airport's arrivals come at its <see cref="Airfield.MovementsPerHourOrDefault"/>
    /// (half of the movements land), one plane per free stand; the runway
    /// takes one plane at a time, departures wait for arrivals about to touch
    /// down, and runways are used into the wind (turned round when idle and
    /// the tail wind passes <see cref="FlightPlans.TailwindLimit"/>). Planes
    /// move on the movement clock, true to speed. Every take-off and landing
    /// is heard: <see cref="NoiseLines"/> gives the flight paths' noise for
    /// the noise layer (issue #110). Deterministic: airports by id, planes by
    /// id, chance from a hash of the seed, the airport and a counter. Plain C#.
    /// </summary>
    public sealed partial class AirTraffic
    {
        /// <summary>How long the noise remembers a take-off or landing (an exponential mean), seconds.</summary>
        public const double NoiseMemoryS = 3600;

        /// <summary>A landing is this much quieter than a take-off, dB (engines near idle on the approach).</summary>
        public const double ApproachQuieterDb = 8;

        /// <summary>Noise lines are drawn up to this height above the runway, metres, in pieces of <see cref="NoisePieceM"/>.</summary>
        public const double NoiseCeilingM = 600, NoisePieceM = 100;

        /// <summary>A height <c>h</c> above the ground takes 10 log10(1 + h / this) dB from a noise line (the listener is farther).</summary>
        public const double NoiseHeightScaleM = 50;

        /// <summary>One runway's state: the way it is used, the last take-off and arrival, and its noise.</summary>
        public sealed class RunwayState
        {
            public bool FromA = true;

            /// <summary>Its runway's id (<see cref="Airfield.RunwayId"/>, issue #1419; 0: not yet known, taken from its place).</summary>
            public int Id;

            /// <summary>The types (keys) of the last take-off and the last arrival given the runway, for the wake gap behind them (issue #1419; 0: none).</summary>
            public uint LastTakeOffKey, LastArrivalKey;

            public double LastTakeOff = double.NegativeInfinity;
            /// <summary>When the last arrival given the runway is due to touch down, seconds of <see cref="Clock"/>.</summary>
            public double LastArrival = double.NegativeInfinity;

            /// <summary>Sound energy a second (sum of 10^(Lw/10)) of take-offs and landings, from A and from B: [from A take-off, from A landing, from B take-off, from B landing].</summary>
            public readonly double[] Energy = new double[4];

            /// <summary><see cref="Energy"/> as of the last noise build (<see cref="FoldNoise"/>): what the noise layer hears.</summary>
            public readonly double[] Heard = new double[4];

            /// <summary>Its movements by hour and type since the logs were last handed over, and what the noise contours read of the periods before (issue #1436).</summary>
            public readonly MovementLog Log = new MovementLog(), Logged = new MovementLog();

            /// <summary>The same for the integrators' night waves (issue #1421), which a curfew may let through.</summary>
            public readonly MovementLog WaveLog = new MovementLog(), WaveLogged = new MovementLog();
        }

        /// <summary>One airport's state.</summary>
        public sealed class AirfieldState
        {
            public long Id;
            public double NextArrival;
            public ulong Draws;
            public bool Seeded;

            /// <summary>Seconds until the next freighter, and the next of the night wave, is looked for, and the draws made for them (issue #1421, <see cref="StepFreighters"/>).</summary>
            public double FreightDue, WaveDue;

            public ulong FreightDraws;

            /// <summary>The share of its freighters' movements that carried goods (<see cref="AirportCargo.ShareFlown"/>) when the movement logs were last handed to the contours.</summary>
            public double FreightFlown;

            public readonly List<RunwayState> Runways = new List<RunwayState>();
        }

        readonly List<Aircraft> m_Aircraft = new List<Aircraft>();
        readonly SortedDictionary<long, AirfieldState> m_States = new SortedDictionary<long, AirfieldState>();
        readonly Dictionary<long, Airfield> m_Airfields = new Dictionary<long, Airfield>();
        readonly Dictionary<uint, AircraftType> m_Types = new Dictionary<uint, AircraftType>();
        readonly List<AircraftType> m_Candidates = new List<AircraftType>();
        readonly List<long> m_Gone = new List<long>();
        readonly Dictionary<long, TaxiBlocks> m_Taxi = new Dictionary<long, TaxiBlocks>();
        IReadOnlyList<AircraftType> m_TypeList;
        FlightBounds m_Bounds;

        /// <summary>Seconds of the movement clock flown so far.</summary>
        public double Clock;

        public int NextId = 1;

        /// <summary>Mixed into every chance (the world seed).</summary>
        public uint Seed;

        /// <summary>
        /// Whether an airport (by id) is shut now, or null for none: no
        /// arrivals come in, parked planes stay at their stands and planes
        /// waiting to take off hold; planes already on the approach still
        /// land. Volcanic ash shuts airports (issue #354). Not saved: whoever
        /// sets it works it out from saved state.
        /// </summary>
        public Func<long, bool> Shut;

        /// <summary>
        /// The city's curfew and movement cap (issue #1422), or null for none: an airport is closed to new
        /// arrivals and holds its departures while the gate says so, as when it is <see cref="Shut"/>; planes
        /// already on the approach still land. Told of each take-off and landing. Not saved: whoever sets it
        /// works it out from the calendar and the policies in force.
        /// </summary>
        public IMovementGate Gate;

        bool IsShut(long airfieldId, MovementClass kind = MovementClass.Scheduled) => (Shut != null && Shut(airfieldId)) || (Gate != null && Gate.Closed(airfieldId, kind));

        /// <summary>
        /// Air traffic control (issue #1418), or null: whether each runway end is
        /// open in the weather and the light now, and the gap between arrivals
        /// there. Below the landing minima arrivals hold in their stacks (none
        /// leaves for the approach) and divert after <see cref="DivertAfterS"/>;
        /// below the take-off minima, or at night where the airport does not work
        /// at night, departures wait at their stands; at night no arrivals come.
        /// Not saved: whoever sets it works it out from saved state.
        /// </summary>
        public IRunwayGate RunwayGate;

        /// <summary>Seconds a plane holds in its stack below the minima before it diverts (issue #1418).</summary>
        public double DivertAfterS = 1800;

        RunwayWeather WeatherAt(long airfieldId, int runway, bool fromA) => RunwayGate?.Weather(airfieldId, runway, fromA) ?? RunwayWeather.Open;

        double ArrivalGap(long airfieldId, int runway, bool fromA) => RunwayGate?.ArrivalGapS(airfieldId, runway, fromA) ?? FlightPlans.ArrivalSpacingS;

        /// <summary>Whether departures from a runway wait now (issue #1418): below its take-off minima, or night where the airport does not work at night.</summary>
        bool DeparturesHeld(long airfieldId, int runway)
        {
            if (RunwayGate == null || !m_States.TryGetValue(airfieldId, out AirfieldState s) || runway < 0 || runway >= s.Runways.Count) return false;
            RunwayWeather w = RunwayGate.Weather(airfieldId, runway, s.Runways[runway].FromA);
            return w == RunwayWeather.BelowTakeOff || w == RunwayWeather.Night;
        }

        /// <summary>Take-offs and landings so far.</summary>
        public long TakeOffs, Landings;

        /// <summary>Go-arounds so far (issue #955).</summary>
        public long GoArounds;

        /// <summary>
        /// What else keeps a runway (issue #955), or null: planes crossing it
        /// on the ground. A landing plane goes around when the runway is not
        /// clear by its touchdown, by this or by the planes on it. Not saved:
        /// whoever sets it works it out from saved state.
        /// </summary>
        public IRunwayOccupancy RunwayOccupancy;

        /// <summary>
        /// Called as each plane touches down, or null: the airport's charges
        /// are booked then (issue #570, <see cref="AirportCharges"/>). Not saved:
        /// whoever sets it does so before each step.
        /// </summary>
        public Action<Aircraft> Landed;

        /// <summary>Every plane, by id.</summary>
        public IReadOnlyList<Aircraft> Aircraft => m_Aircraft;

        /// <summary>No planes and no airport's state (nothing to fly, nothing heard).</summary>
        public bool IsEmpty => m_Aircraft.Count == 0 && m_States.Count == 0;

        /// <summary>Each airport's state, by id.</summary>
        public IEnumerable<AirfieldState> States => m_States.Values;

        public AirfieldState StateOf(long airfieldId) => m_States.TryGetValue(airfieldId, out AirfieldState s) ? s : null;

        /// <summary>The airport of the last step with that id, or null.</summary>
        public Airfield AirfieldOf(long id) => m_Airfields.TryGetValue(id, out Airfield f) ? f : null;

        /// <summary>An airport's taxiways, stands and runways as blocks (issue #955), or null before its first step.</summary>
        public TaxiBlocks TaxiBlocksOf(long airfieldId) => m_Taxi.TryGetValue(airfieldId, out TaxiBlocks b) ? b : null;

        /// <summary>The length of the holding bay a plane's taxi-out path ends in (issue #955), 0 for none.</summary>
        double BayM(Aircraft a) => m_Taxi.TryGetValue(a.AirfieldId, out TaxiBlocks b) ? b.BayLength(a.Runway) : 0;

        /// <summary>A runway as shared ground (issue #955): who is on it and when it is clear; null before the airport's first step.</summary>
        public RunwayBlock RunwayBlockOf(long airfieldId, int runway) => TaxiBlocksOf(airfieldId)?.Runway(runway);

        /// <summary>No planes, nothing heard (a new game).</summary>
        public void Clear()
        {
            m_Aircraft.Clear();
            m_States.Clear();
            m_Airfields.Clear();
            m_Taxi.Clear();
            Clock = 0;
            NextId = 1;
            TakeOffs = Landings = GoArounds = Diversions = DivertedAway = 0;
            LogSeconds = 0;
        }

        /// <summary>
        /// Flies <paramref name="seconds"/> of the movement clock: brings in
        /// arrivals, moves every plane along its path, hands the runway on. The
        /// wind is the hour's mean, as a unit vector towards where it comes
        /// from and a speed (m/s), for the runways' direction.
        /// </summary>
        public void Step(double seconds, IReadOnlyList<Airfield> airfields, IReadOnlyList<AircraftType> types, FlightBounds bounds,
            double upwindX = 0, double upwindZ = 0, double windSpeed = 0)
        {
            if (!(seconds > 0)) return;
            m_UpwindX = upwindX;
            m_UpwindZ = upwindZ;
            m_WindSpeed = windSpeed;
            Sync(airfields, types, bounds);
            BookAirspace(airfields);
            Clock += seconds;
            WatchMovements(seconds);
            PrepareTaxi();
            double fade = Math.Exp(-seconds / NoiseMemoryS);
            foreach (AirfieldState state in m_States.Values)
            {
                Airfield f = m_Airfields[state.Id];
                foreach (RunwayState rs in state.Runways)
                {
                    for (int k = 0; k < 4; k++) rs.Energy[k] *= fade;
                }

                if (!state.Seeded) SeedStands(state, f);
                TurnRunways(state, f, upwindX, upwindZ, windSpeed);
                if (Clock >= state.NextArrival)
                {
                    if (IsShut(state.Id)) state.NextArrival = Clock + 60; // look again in a minute
                    else if (ArrivalComes(state)) TryArrival(state, f);
                    else state.NextArrival = Clock + (double.IsInfinity(Interval(f)) ? NoPassengersLookS : Interval(f)) * (0.6 + 0.8 * Draw(state)); // a quieter hour (issue #1436)
                }

                StepFreighters(state, f, seconds);   // on their own stands, and the night wave (issue #1421)
            }

            BeginTaxi();
            for (int i = 0; i < m_Aircraft.Count; i++)
            {
                if (!Advance(m_Aircraft[i], seconds))
                {
                    EndCargo(m_Aircraft[i], m_Aircraft[i].Phase == FlightPhase.Climb);
                    m_Aircraft.RemoveAt(i);
                    i--;
                }
            }

            PublishMovements();
        }

        /// <summary>Takes in the airports and types of this step; drops planes whose airport, runway, stand or type has gone.</summary>
        void Sync(IReadOnlyList<Airfield> airfields, IReadOnlyList<AircraftType> types, FlightBounds bounds)
        {
            m_Bounds = bounds;
            if (!ReferenceEquals(types, m_TypeList) || types == null || m_Types.Count != types.Count)
            {
                m_TypeList = types;
                m_Types.Clear();
                if (types != null)
                {
                    foreach (AircraftType t in types) m_Types[t.Key] = t;
                }
            }

            if (airfields != null)
            {
                // Read again after an edit: those that are the same keep their taxi routes.
                foreach (Airfield f in airfields)
                {
                    if (f != null && m_Airfields.TryGetValue(f.Id, out Airfield was)) f.KeepWaysOf(was);
                }
            }

            m_Airfields.Clear();
            if (airfields != null)
            {
                foreach (Airfield f in airfields)
                {
                    if (f != null && f.Runways.Count > 0) m_Airfields[f.Id] = f;
                }
            }

            m_Gone.Clear();
            foreach (long id in m_States.Keys)
            {
                if (!m_Airfields.ContainsKey(id)) m_Gone.Add(id);
            }

            foreach (long id in m_Gone)
            {
                m_States.Remove(id);
                m_Taxi.Remove(id);
            }

            foreach (Airfield f in m_Airfields.Values)
            {
                if (!m_States.TryGetValue(f.Id, out AirfieldState s))
                {
                    m_States[f.Id] = s = new AirfieldState { Id = f.Id, NextArrival = Clock };
                }

                SyncRunways(s, f);
            }

            for (int i = 0; i < m_Aircraft.Count; i++)
            {
                Aircraft a = m_Aircraft[i];
                bool keep = m_Airfields.TryGetValue(a.AirfieldId, out Airfield f) && a.Runway >= 0 && a.Runway < f.Runways.Count &&
                            (f.StandIndex(a.Stand) >= 0 || (a.Phase == FlightPhase.Diverting && a.Stand == 0)) && m_Types.ContainsKey(a.TypeKey);
                if (keep)
                {
                    m_Types.TryGetValue(a.TypeKey, out AircraftType t);
                    if (!ReferenceEquals(a.Type, t))
                    {
                        a.Type = t;
                        a.Path = null;
                        a.Taxi = null;
                    }
                }
                else
                {
                    EndCargo(a, false);
                    m_Aircraft.RemoveAt(i);
                    i--;
                }
            }
        }

        /// <summary>
        /// Lines an airport's runway states up with its runways by id (issue
        /// #1419): a runway built keeps the others' states, a new one takes the
        /// way its parallels are used, and the planes of a runway taken away go
        /// to the longest (their paths built again).
        /// </summary>
        void SyncRunways(AirfieldState s, Airfield f)
        {
            bool same = s.Runways.Count == f.Runways.Count;
            for (int i = 0; same && i < s.Runways.Count; i++)
            {
                // A state not yet known (an older save) is its place's.
                if (s.Runways[i].Id == 0) s.Runways[i].Id = f.RunwayId(i);
                same = s.Runways[i].Id == f.RunwayId(i);
            }

            if (same) return;
            var old = new List<RunwayState>(s.Runways);
            for (int i = 0; i < old.Count; i++)
            {
                if (old[i].Id == 0) old[i].Id = i < f.Runways.Count ? f.RunwayId(i) : -(i + 1);
            }

            s.Runways.Clear();
            int longest = f.LongestRunway;
            for (int i = 0; i < f.Runways.Count; i++)
            {
                int id = f.RunwayId(i);
                RunwayState rs = old.Find(o => o.Id == id) ?? new RunwayState { Id = id };
                s.Runways.Add(rs);
            }

            // New runways are used the way the longest is (its parallels side by side, never head on).
            RunwayState main = s.Runways[longest];
            for (int i = 0; i < f.Runways.Count; i++)
            {
                if (i == longest || old.Exists(o => o.Id == s.Runways[i].Id)) continue;
                f.Runways[i].Direction(true, out double ux, out double uz);
                f.Runways[longest].Direction(main.FromA, out double mx, out double mz);
                s.Runways[i].FromA = ux * mx + uz * mz >= 0;
            }

            foreach (Aircraft a in m_Aircraft)
            {
                if (a.AirfieldId != f.Id) continue;
                int was = a.Runway >= 0 && a.Runway < old.Count ? old[a.Runway].Id : 0;
                int now = f.RunwayIndex(was);
                if (now < 0) now = longest;
                if (now == a.Runway && was > 0) continue;
                a.Runway = now;
                a.Path = null;
                a.Taxi = null;
            }
        }

        /// <summary>A number from 0 (inclusive) to 1 (exclusive) for this airport's next draw.</summary>
        double Draw(AirfieldState s)
        {
            s.Draws++;
            ulong z = (ulong)s.Id * 0x9E3779B97F4A7C15UL ^ s.Draws * 0xBF58476D1CE4E5B9UL ^ Seed * 0x94D049BB133111EBUL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (z >> 11) * (1.0 / (1UL << 53));
        }

        double Interval(Airfield f)
        {
            double arrivalsPerHour = f.PassengerMovementsPerHour * 0.5;
            return arrivalsPerHour > 0 ? 3600 / arrivalsPerHour : double.PositiveInfinity;
        }

        double PickRoute(AirfieldState s, Airfield f, int runway, bool fromA, bool freight = false)
        {
            if (f.RouteBearings.Count > 0) return f.RouteBearings[(int)((freight ? DrawFreight(s) : Draw(s)) * f.RouteBearings.Count) % f.RouteBearings.Count];
            f.Runways[runway].Direction(fromA, out double ux, out double uz);
            return FlightPlans.BearingOf(ux, uz);
        }

        /// <summary>The hour's wind the last step was given: towards where it comes from, and its speed, m/s.</summary>
        double m_UpwindX, m_UpwindZ, m_WindSpeed;

        /// <summary>The crosswind on a runway in the last step's wind, knots.</summary>
        public double CrosswindKt(in Runway runway)
        {
            if (!(m_WindSpeed > 0)) return 0;
            runway.Direction(true, out double ux, out double uz);
            return Math.Abs(ux * m_UpwindZ - uz * m_UpwindX) * m_WindSpeed * 3600 / 1852;
        }

        /// <summary>The planes the airport takes that use runway <paramref name="runway"/> (by its place) and fit the stand, by key; empty when none.</summary>
        List<AircraftType> Candidates(Airfield f, int runway, in Stand stand)
        {
            m_Candidates.Clear();
            if (m_TypeList == null) return m_Candidates;
            // An airport built from parts closes its runway to a type while the crosswind is above what it takes (issue #1415, AR2).
            double cross = f.CrosswindLimitKt != null ? CrosswindKt(f.Runways[runway]) : 0;
            foreach (AircraftType t in m_TypeList)
            {
                if (UsesRunway(f, runway, t, cross) && stand.Takes(t) && f.Takes(t)) m_Candidates.Add(t);
            }

            return m_Candidates;
        }

        /// <summary>Whether a type may use runway <paramref name="runway"/> (by its place) now: it is long enough, the airport lets it on that runway (issue #1419) and the crosswind is within its limit.</summary>
        bool UsesRunway(Airfield f, int runway, AircraftType t, double cross = double.NaN)
        {
            if (t == null || runway < 0 || runway >= f.Runways.Count) return false;
            if (double.IsNaN(cross)) cross = f.CrosswindLimitKt != null ? CrosswindKt(f.Runways[runway]) : 0;
            if (cross > 0 && f.CrosswindLimitKt != null && cross > f.CrosswindLimitKt(t)) return false;
            if (!t.Suits(f.Runways[runway])) return false;
            return f.AdmitsOn == null || f.AdmitsOn(t, runway);
        }

        // ------------------------------------------------------------ several runways (issue #1419)

        AircraftType TypeOf(uint key) => key != 0 && m_Types.TryGetValue(key, out AircraftType t) ? t : null;

        /// <summary>
        /// The earliest touchdown on runway <paramref name="r"/> for a plane of
        /// type <paramref name="type"/>, movement clock seconds: the runway's
        /// gap behind its last arrival (the wake's, RECAT or ICAO, when longer)
        /// and the gap behind the last arrivals of the runways that work with
        /// it (<see cref="RunwayLayout.ArrivalGapAcrossS"/>: dependent parallels
        /// and crossing runways).
        /// </summary>
        double ArrivalSlot(AirfieldState s, Airfield f, int r, AircraftType type)
        {
            RunwayState rs = s.Runways[r];
            // The control's gap (issue #1418: surveillance, weather), or the old 120 s, the wake's when longer.
            double spacing = ArrivalGap(f.Id, r, rs.FromA);
            double at = rs.LastArrival + WakeSeparation.ArrivalGapS(TypeOf(rs.LastArrivalKey), type, spacing);
            for (int j = 0; j < f.Runways.Count; j++)
            {
                if (j == r) continue;
                double gap = RunwayLayout.ArrivalGapAcrossS(f.LinkOf(r, j, rs.FromA));
                if (gap < 0) continue;
                RunwayState other = s.Runways[j];
                if (gap == 0) gap = WakeSeparation.ArrivalGapS(TypeOf(other.LastArrivalKey), type, FlightPlans.ArrivalSpacingS);
                at = Math.Max(at, other.LastArrival + gap);
            }

            return at;
        }

        readonly List<int> m_Order = new List<int>();

        /// <summary>
        /// The runways arrivals may be given, best first: those that take
        /// arrivals (all of them when none does), by their earliest slot, then
        /// the longest, then their place.
        /// </summary>
        List<int> ArrivalRunways(AirfieldState s, Airfield f, AircraftType type)
        {
            m_Order.Clear();
            for (int r = 0; r < f.Runways.Count; r++)
            {
                if (f.Runways[r].TakesArrivals) m_Order.Add(r);
            }

            if (m_Order.Count == 0)
            {
                for (int r = 0; r < f.Runways.Count; r++) m_Order.Add(r);
            }

            if (m_Order.Count > 1)
            {
                var slot = new double[f.Runways.Count];
                foreach (int r in m_Order) slot[r] = ArrivalSlot(s, f, r, type);
                m_Order.Sort((x, y) =>
                {
                    int c = slot[x].CompareTo(slot[y]);
                    if (c != 0) return c;
                    c = f.Runways[y].Length.CompareTo(f.Runways[x].Length);
                    return c != 0 ? c : x.CompareTo(y);
                });
            }

            return m_Order;
        }

        /// <summary>
        /// The runway a plane leaving its stand takes off from (issue #1419):
        /// of those it may use that take departures (all it may use when none
        /// does), the one with the fewest planes on their way to it; on a tie
        /// the one it has, then the first. Its own when it may use none.
        /// </summary>
        int DepartureRunway(Airfield f, Aircraft a)
        {
            if (f.Runways.Count < 2) return a.Runway;
            int best = -1, bestQueue = int.MaxValue;
            for (int pass = 0; pass < 2 && best < 0; pass++)
            {
                for (int r = 0; r < f.Runways.Count; r++)
                {
                    if (pass == 0 && !f.Runways[r].TakesDepartures) continue;
                    if (!UsesRunway(f, r, a.Type)) continue;
                    int queue = 0;
                    foreach (Aircraft b in m_Aircraft)
                    {
                        if (b == a || b.AirfieldId != a.AirfieldId || b.Runway != r) continue;
                        if (b.Phase == FlightPhase.Pushback || b.Phase == FlightPhase.TaxiOut || b.Phase == FlightPhase.Holding || b.Phase == FlightPhase.LineUp) queue++;
                    }

                    if (queue < bestQueue || (queue == bestQueue && r == a.Runway))
                    {
                        best = r;
                        bestQueue = queue;
                    }
                }
            }

            return best >= 0 ? best : a.Runway;
        }

        /// <summary>Planes of an airport parked at their stands, other than <paramref name="except"/>.</summary>
        int TurningRound(long airfield, Aircraft except)
        {
            int n = 0;
            foreach (Aircraft a in m_Aircraft)
            {
                if (a.AirfieldId == airfield && a.Phase == FlightPhase.AtStand && !ReferenceEquals(a, except)) n++;
            }

            return n;
        }

        /// <summary>Whether no plane holds the stand of id <paramref name="stand"/>.</summary>
        bool StandFree(long airfield, int stand)
        {
            foreach (Aircraft a in m_Aircraft)
            {
                if (a.AirfieldId == airfield && a.Stand == stand && a.HoldsStand) return false;
            }

            return true;
        }

        /// <summary>A new airport starts with planes on every other stand, part way through their turnaround.</summary>
        void SeedStands(AirfieldState s, Airfield f)
        {
            s.Seeded = true;
            int runway = f.LongestRunway;
            for (int stand = 0; stand < f.Stands.Count; stand += 2)
            {
                if (f.Stands[stand].Use == StandUse.Freighters) continue;   // freighters come for goods (issue #1421)
                List<AircraftType> types = Candidates(f, runway, f.Stands[stand]);
                if (types.Count == 0 || !StandFree(f.Id, f.StandId(stand))) continue;
                AircraftType type = types[(int)(Draw(s) * types.Count) % types.Count];
                bool fromA = s.Runways[runway].FromA;
                Add(new Aircraft
                {
                    TypeKey = type.Key, Type = type, AirfieldId = f.Id, Runway = runway, FromA = fromA, Stand = f.StandId(stand),
                    RouteBearing = PickRoute(s, f, runway, fromA), Phase = FlightPhase.AtStand,
                    Wait = type.TurnaroundSeconds * (0.1 + 0.9 * Draw(s)),
                });
            }

            double interval = Interval(f);
            s.NextArrival = double.IsInfinity(interval) ? Clock + NoPassengersLookS : Clock + interval * Draw(s);
        }

        void Add(Aircraft a)
        {
            a.Id = NextId++;
            a.Cargo.StandsFor = Math.Max(1, StandsFor);
            m_Aircraft.Add(a);
        }

        /// <summary>Turns idle runways round when the wind is behind the planes.</summary>
        void TurnRunways(AirfieldState s, Airfield f, double upwindX, double upwindZ, double windSpeed)
        {
            if (!(windSpeed > 0))
            {
                AlignParallels(s, f);
                return;
            }

            for (int r = 0; r < f.Runways.Count; r++)
            {
                RunwayState rs = s.Runways[r];
                f.Runways[r].Direction(rs.FromA, out double ux, out double uz);
                double tail = -(ux * upwindX + uz * upwindZ) * windSpeed;
                if (tail > FlightPlans.TailwindLimit && RunwayIdle(f.Id, r)) rs.FromA = !rs.FromA;
            }

            AlignParallels(s, f);
        }

        /// <summary>Idle runways parallel to the longest are turned to be used its way (issue #1419): never head on.</summary>
        void AlignParallels(AirfieldState s, Airfield f)
        {
            int longest = f.LongestRunway;
            if (f.Runways.Count < 2 || longest < 0) return;
            f.Runways[longest].Direction(s.Runways[longest].FromA, out double mx, out double mz);
            for (int r = 0; r < f.Runways.Count; r++)
            {
                if (r == longest || !RunwayLayout.AreParallel(f.Runways[r], f.Runways[longest])) continue;
                f.Runways[r].Direction(s.Runways[r].FromA, out double ux, out double uz);
                if (ux * mx + uz * mz < 0 && RunwayIdle(f.Id, r)) s.Runways[r].FromA = !s.Runways[r].FromA;
            }
        }

        /// <summary>
        /// Whether a runway would be turned round now if nothing used it: the wind is behind the planes, or it is used
        /// against the longest one beside it. The light aircraft start no flight then and those up land (issue #1430).
        /// </summary>
        public bool TurnWanted(long airfieldId, int runway)
        {
            if (!m_States.TryGetValue(airfieldId, out AirfieldState s) || !m_Airfields.TryGetValue(airfieldId, out Airfield f)) return false;
            if (runway < 0 || runway >= f.Runways.Count || runway >= s.Runways.Count) return false;
            f.Runways[runway].Direction(s.Runways[runway].FromA, out double ux, out double uz);
            int longest = f.LongestRunway;
            if (longest >= 0 && runway != longest && RunwayLayout.AreParallel(f.Runways[runway], f.Runways[longest]))
            {
                f.Runways[longest].Direction(s.Runways[longest].FromA, out double mx, out double mz);
                return ux * mx + uz * mz < 0;
            }

            return -(ux * m_UpwindX + uz * m_UpwindZ) * m_WindSpeed > FlightPlans.TailwindLimit;
        }

        /// <summary>No plane is on its way to, on or just off the runway (parked and taxiing-in planes do not count), and no light aircraft uses it (<see cref="RunwayOccupancy"/>).</summary>
        bool RunwayIdle(long airfield, int runway)
        {
            if (RunwayOccupancy != null && RunwayOccupancy.InUse(airfield, runway)) return false;
            foreach (Aircraft a in m_Aircraft)
            {
                if (a.AirfieldId != airfield || a.Runway != runway) continue;
                // Planes in a stack, or on their way to one from another airport, take the runway's direction when they leave it.
                if (a.Phase != FlightPhase.AtStand && a.Phase != FlightPhase.TaxiIn && a.Phase != FlightPhase.Stack && a.Phase != FlightPhase.Diverting) return false;
            }

            return true;
        }

        void TryArrival(AirfieldState s, Airfield f)
        {
            double interval = Interval(f);
            if (double.IsInfinity(interval))
            {
                s.NextArrival = Clock + NoPassengersLookS;   // freighters only (issue #1421), until it has a stand for passengers
                return;
            }

            // Air traffic control (issue #1418): none come at night where the airport does not work then.
            if (WeatherAt(f.Id, f.LongestRunway, s.Runways[f.LongestRunway].FromA) == RunwayWeather.Night)
            {
                s.NextArrival = Clock + 60;
                return;
            }

            for (int stand = 0; stand < f.Stands.Count; stand++)
            {
                // Stands are tried from a different one each time, so all get used.
                int k = (stand + (int)(s.Draws % (ulong)f.Stands.Count)) % f.Stands.Count;
                if (f.Stands[k].Use == StandUse.Freighters || !StandFree(f.Id, f.StandId(k))) continue;   // freighters come for goods (issue #1421)
                // The runway with the earliest slot that has planes for the stand (issue #1419).
                int runway = -1;
                List<AircraftType> types = null;
                foreach (int r in ArrivalRunways(s, f, null))
                {
                    types = Candidates(f, r, f.Stands[k]);
                    if (types.Count == 0) continue;
                    runway = r;
                    break;
                }

                if (runway < 0) continue;
                AircraftType type = types[(int)(Draw(s) * types.Count) % types.Count];
                double again = BringIn(s, f, k, runway, type, MovementClass.Scheduled, false);
                if (double.IsNaN(again)) continue;
                s.NextArrival = again > 0 ? Clock + again : Clock + interval * (0.6 + 0.8 * Draw(s));
                return;
            }

            // Every stand taken (or none takes a plane that uses the runway): look again in a minute.
            s.NextArrival = Clock + 60;
        }

        /// <summary>
        /// Brings a plane of <paramref name="type"/> in for the stand at <paramref name="k"/>, on the approach or into its stack.
        /// 0 when it comes; the seconds to wait when its stack is full; <see cref="double.NaN"/> when it has no way there.
        /// <paramref name="freight"/>: its route is drawn from the freighters' draws (issue #1421).
        /// </summary>
        double BringIn(AirfieldState s, Airfield f, int k, int runway, AircraftType type, MovementClass kind, bool freight)
        {
            RunwayState rs = s.Runways[runway];
            var a = new Aircraft
            {
                TypeKey = type.Key, Type = type, AirfieldId = f.Id, Runway = runway, FromA = rs.FromA, Stand = f.StandId(k),
                RouteBearing = PickRoute(s, f, runway, rs.FromA, freight), Phase = FlightPhase.Approach, Procedure = f.ProcedureOf(runway, rs.FromA),
                Agent = new FlyingAgent(0, type.ClimbSpeed),
            };
            a.Cargo.Class = kind;
            a.Path = PathOf(a, f);
            if (a.Path == null) return double.NaN;
            // Sequenced by touchdown: routes differ in length, so planes are spaced where they land, not where they appear.
            double touchdown = Clock + ApproachSeconds(a.Path.Length, type);
            double slot = ArrivalSlot(s, f, runway, type);
            // Below the runway end's minima (issue #1418) it holds in its stack too.
            if (touchdown < slot || touchdown < RunwayLeftAt(f.Id, runway, a) || Holding.AnyWaiting(m_Aircraft, f.Id) || WeatherAt(f.Id, runway, rs.FromA) != RunwayWeather.Open || ExitTaken(f.Id, runway) || m_Taxi[f.Id].ExitIsAnEntryInUse(a) || !ArrivalAirspaceClear(a))
            {
                // No slot on the runway, others already wait, or another airport's plane holds a slot where its
                // approach crosses theirs: it holds off the edge along its route (issue #955), if its stack has room.
                int level = Holding.NextLevel(m_Aircraft, a);
                if (level >= Holding.MaxLevels) return Math.Max(60, slot - touchdown + 1);
                a.Path = Holding.Join(a, Holding.StackRunway(f), level, m_Bounds, double.NaN);
                Add(a);
                BoardInbound(a);
                return 0;
            }

            Add(a);
            BoardInbound(a);
            BookSlots(a);
            rs.LastArrival = touchdown;
            rs.LastArrivalKey = type.Key;
            return 0;
        }

        /// <summary>
        /// Seconds an approach of <paramref name="metres"/> takes: at the climb
        /// speed, then slowing at <see cref="FlightPlans.AirDecel"/> to the
        /// approach speed by touchdown (as <see cref="FlyingAgent.Step"/> flies it).
        /// </summary>
        public static double ApproachSeconds(double metres, AircraftType type)
        {
            double v1 = type.ClimbSpeed, v2 = type.ApproachSpeed, a = FlightPlans.AirDecel;
            double slowing = Math.Max(0, v1 * v1 - v2 * v2) / (2 * a);
            if (metres >= slowing) return (metres - slowing) / v1 + (v1 - v2) / a;
            return metres / Math.Max(1, (v1 + v2) * 0.5);
        }

        /// <summary>
        /// Each airport's blocks (rebuilt when the airport changes) and every
        /// plane's path in place, before anything is asked of them: a game just
        /// loaded has neither, and has to answer as the running one does.
        /// </summary>
        void PrepareTaxi()
        {
            foreach (AirfieldState s in m_States.Values)
            {
                Airfield f = m_Airfields[s.Id];
                if (!m_Taxi.TryGetValue(s.Id, out TaxiBlocks blocks) ||
                    ((!ReferenceEquals(blocks.Airfield, f) || !ReferenceEquals(blocks.Types, m_TypeList)) && !blocks.Adopt(f, m_TypeList)))
                {
                    m_Taxi[s.Id] = blocks = new TaxiBlocks(f, m_TypeList);
                    // The holding bays may have changed: the taxi-out paths that end in them are built again.
                    foreach (Aircraft a in m_Aircraft)
                    {
                        if (a.AirfieldId != s.Id) continue;
                        if (blocks.IsNetwork) Reroute(a, f);
                        else if (a.Phase == FlightPhase.TaxiOut || a.Phase == FlightPhase.Holding) a.Path = null;
                    }
                }

                // The runway's clear time reads the paths.
                foreach (Aircraft a in m_Aircraft)
                {
                    if (a.AirfieldId == s.Id && a.Path == null && a.Phase != FlightPhase.AtStand && a.Phase != FlightPhase.Stack) a.Path = PathOf(a, f);
                }

                blocks.See(m_Aircraft);
                blocks.Others = RunwayOccupancy;
                blocks.Clock = Clock;
            }
        }

        /// <summary>Who holds which taxi block and who waits for which, worked out again from the planes before any moves (issue #955).</summary>
        void BeginTaxi()
        {
            foreach (AirfieldState s in m_States.Values)
            {
                bool held = DeparturesHeld(s.Id, m_Airfields[s.Id].LongestRunway);
                m_Taxi[s.Id].Begin(m_Aircraft, held || IsShut(s.Id), held || IsShut(s.Id, MovementClass.NightWave));
            }
        }

        /// <summary>
        /// A plane on the ground after its airport changed (issue #1427): its way
        /// over the taxiways as they are now, on it at the point nearest where it
        /// was; where its way is the same it stays exactly where it is.
        /// </summary>
        void Reroute(Aircraft a, Airfield f)
        {
            if (a.Airborne || a.Phase == FlightPhase.AtStand || a.Path == null) return;
            FlightPath was = a.Path, now = PathOf(a, f);
            a.Path = now;
            if (now == null || Same(was, now)) return;
            if (a.Phase == FlightPhase.Holding)
            {
                a.Agent.Distance = now.Length;
                return;
            }

            FlightPoint at = was.PointAt(a.Agent.Distance);
            double best = double.PositiveInfinity;
            for (double d = 0; d <= now.Length; d += 1)
            {
                double off = now.PointAt(d).GroundDistanceTo(at);
                if (off >= best - 1e-6) continue;
                best = off;
                a.Agent.Distance = d;
            }
        }

        static bool Same(FlightPath a, FlightPath b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a[i].Equals(b[i])) return false;
            }

            return true;
        }

        /// <summary>Whether a runway's landed planes are held up at an exit over the taxiway network (issue #1427): the next arrivals wait in the stack rather than go around.</summary>
        bool ExitTaken(long airfieldId, int runway) => TaxiBlocksOf(airfieldId)?.ExitHeldUp(runway) ?? false;

        /// <summary>
        /// When the planes landing on a runway before <paramref name="next"/>, or on their way down to it, will all
        /// have left it, movement clock seconds (issue #1427): where they have to
        /// taxi back along it that is longer than the arrival gap, and the next
        /// would only go around. Minus infinity at an airport of the old layout.
        /// </summary>
        double RunwayLeftAt(long airfieldId, int runway, Aircraft next)
        {
            double at = double.NegativeInfinity;
            TaxiBlocks taxi = TaxiBlocksOf(airfieldId);
            if (taxi == null || !taxi.IsNetwork) return at;
            foreach (Aircraft b in m_Aircraft)
            {
                if (b == next || b.AirfieldId != airfieldId || b.Runway != runway || b.Type == null) continue;
                if (b.Phase == FlightPhase.Approach && b.Path != null)
                    at = Math.Max(at, Clock + ApproachSeconds(Math.Max(0, b.Path.Length - b.Agent.Distance), b.Type) + taxi.SecondsToLand(b) + RunwayLeftMarginS);
                else if (b.Phase == FlightPhase.Landing || b.Phase == FlightPhase.TaxiIn)
                    at = Math.Max(at, Clock + taxi.SecondsOnRunway(b) + RunwayLeftMarginS);
            }

            return at;
        }

        /// <summary>Kept between one plane leaving the runway and the next touching down on it, seconds.</summary>
        const double RunwayLeftMarginS = 10;

        /// <summary>How near an arrival may be when a plane lines up, seconds: more than <see cref="FlightPlans.ArrivalGapS"/> where it first has to taxi back along the runway (issue #1427).</summary>
        double LineUpGapS(Aircraft plane)
        {
            FlightPath way = LineUpOf(plane);
            if (way == null) return FlightPlans.ArrivalGapS;
            return Math.Max(FlightPlans.ArrivalGapS, way.Length / FlightPlans.LineUpSpeed(way) + 10 + plane.Type.RotationSpeed / Math.Max(0.5, plane.Type.Acceleration) + GoAround.DecisionS);
        }

        /// <summary>Whether a plane at the holding point may line up now.</summary>
        bool MayLineUp(Aircraft plane)
        {
            AirfieldState s = m_States[plane.AirfieldId];
            Airfield f = m_Airfields[plane.AirfieldId];
            RunwayState rs = s.Runways[plane.Runway];
            // The wake gap behind the last take-off (issue #1419), never less than the runway's own.
            if (Clock < rs.LastTakeOff + WakeSeparation.DepartureGapS(TypeOf(rs.LastTakeOffKey), plane.Type, FlightPlans.DepartureSpacingS)) return false;
            // Clear of planes turning off it and crossing it (issue #955).
            RunwayBlock ground = RunwayBlockOf(plane.AirfieldId, plane.Runway);
            if (ground != null && !ground.IsFreeFor(plane)) return false;
            // Clear of the light aircraft (issue #1430).
            if (RunwayOccupancy != null && RunwayOccupancy.ClearAt(plane.AirfieldId, plane.Runway, Clock) > Clock) return false;
            for (int j = 0; j < f.Runways.Count; j++)
            {
                if (j == plane.Runway) continue;
                // Close parallels and runways whose take-offs cross keep the wake's gap across them (issues #1419 and #1446).
                RunwayState other = s.Runways[j];
                if (WakeSeparation.DeparturesMeet(f.LinkOf(plane.Runway, j, plane.FromA), f.Runways[plane.Runway], plane.FromA, f.Runways[j], other.FromA) &&
                    Clock < other.LastTakeOff + WakeSeparation.DepartureGapS(TypeOf(other.LastTakeOffKey), plane.Type, FlightPlans.DepartureSpacingS)) return false;
            }

            double arrivalGap = LineUpGapS(plane);
            foreach (Aircraft a in m_Aircraft)
            {
                if (a == plane || a.AirfieldId != plane.AirfieldId) continue;
                // One lining up there takes off before this one, which then keeps the gap behind it (issue #1446).
                if (a.Phase == FlightPhase.LineUp && a.Runway != plane.Runway &&
                    WakeSeparation.DeparturesMeet(f.LinkOf(plane.Runway, a.Runway, plane.FromA), f.Runways[plane.Runway], plane.FromA, f.Runways[a.Runway], a.FromA)) return false;
                RunwayLink link = a.Runway == plane.Runway ? RunwayLink.TooClose : f.LinkOf(plane.Runway, a.Runway, plane.FromA);
                // On its runway, or on one it crosses (issue #1419).
                if (a.OnRunway && RunwayLayout.SharesGround(link)) return false;
                if (a.Phase == FlightPhase.Approach && a.Path != null && RunwayLayout.DepartureWaitsForArrival(link))
                {
                    double left = (a.Path.Length - a.Agent.Distance) / Math.Max(1, a.Agent.Speed);
                    if (left < arrivalGap) return false;
                }
            }

            // Its climb crosses another airport's paths where only time keeps them apart: it waits for a free slot (#955).
            return DepartureAirspaceClear(plane);
        }

        /// <summary>Moves one plane; false when it has left the map.</summary>
        bool Advance(Aircraft a, double seconds)
        {
            Airfield f = m_Airfields[a.AirfieldId];
            AircraftType t = a.Type;
            switch (a.Phase)
            {
                case FlightPhase.AtStand:
                    a.Wait -= seconds;
                    if (a.Cargo.Stage != CargoStage.Outbound) WorkCargo(a);   // already there: a new airport's plane, an older save's
                    if (a.Wait <= 0 && !IsShut(a.AirfieldId, a.Cargo.Class) && !DeparturesHeld(a.AirfieldId, a.Runway))
                    {
                        // The runway with the shortest queue (issue #1419), and its direction now decides which end it taxis to.
                        int runway = DepartureRunway(f, a);
                        if (runway != a.Runway)
                        {
                            a.Runway = runway;
                            a.Taxi = null;
                        }

                        a.FromA = m_States[a.AirfieldId].Runways[a.Runway].FromA;
                        // It waits while its way to the holding point is taken (issue #955).
                        if (m_Taxi[a.AirfieldId].TryPushback(a)) Enter(a, FlightPhase.Pushback, false);
                    }

                    return true;
                case FlightPhase.Holding:
                    if (!IsShut(a.AirfieldId, a.Cargo.Class) && !DeparturesHeld(a.AirfieldId, a.Runway) && MayLineUp(a)) Enter(a, FlightPhase.LineUp, false);
                    else if (a.Path == null) a.Path = PathOf(a, f); // after a load: back at the end of its taxi path
                    return true;
                case FlightPhase.Stack:
                    // Held below the minima (issue #1418): after a while it diverts to another airport (issue #1449).
                    if (RunwayGate != null && !MayLandNow(a, f))
                    {
                        a.Wait += seconds;
                        if (a.Wait >= DivertAfterS)
                        {
                            Divert(a, f);
                            return true;
                        }
                    }

                    if (a.Path == null) a.Path = FlightPlans.PathFor(a, f, m_Bounds);
                    if (a.Path != null && Holding.Fly(a, Holding.StackRunway(f), seconds)) TryLeaveStack(a, f);
                    return true;
            }

            if (a.Path == null) a.Path = PathOf(a, f);
            if (a.Path == null) return a.Phase != FlightPhase.Climb;
            switch (a.Phase)
            {
                case FlightPhase.Approach:
                    // Asked only near touchdown, when it counts.
                    if (GoAround.SecondsToTouchdown(a) <= GoAround.DecisionS && GoAround.Decide(a, Clock, RunwayClearAt(a)))
                    {
                        a.Missed = a.Agent.Distance;
                        GoArounds++;
                        Enter(a, FlightPhase.GoAround, true);
                        return true;
                    }

                    if (a.Agent.Step(a.Path, seconds, t.ClimbSpeed, t.ApproachSpeed, FlightPlans.AirAccel, FlightPlans.AirDecel))
                    {
                        Heard(a, false);
                        Landings++;
                        Landed?.Invoke(a);
                        Enter(a, FlightPhase.Landing, true);
                    }

                    return true;
                case FlightPhase.Landing:
                    // Over a network it rolls on to the exit that suits it and turns off at that exit's speed (issue #1427).
                    TaxiRoute exit = m_Taxi[a.AirfieldId].IsNetwork ? m_Taxi[a.AirfieldId].RouteOf(a) : null;
                    if (exit != null)
                    {
                        if (a.Agent.Step(a.Path, seconds, Math.Min(TaxiRouter.RollOutSpeed, t.ApproachSpeed), exit.ExitSpeed, 0, t.Braking)) Enter(a, FlightPhase.TaxiIn, true);
                        return true;
                    }

                    if (a.Agent.Step(a.Path, seconds, t.ApproachSpeed, FlightPlans.TaxiSpeed, 0, t.Braking)) Enter(a, FlightPhase.TaxiIn, true);
                    return true;
                case FlightPhase.TaxiIn:
                    // Off the runway when its exit is free, on to the stand when the way is (issue #955).
                    double limit = m_Taxi[a.AirfieldId].TaxiInLimit(a);
                    // How long it has stood at its exit gives it its turn (it is set anew at the stand).
                    if (m_Taxi[a.AirfieldId].IsNetwork && a.Taxi != null && a.Agent.Distance <= a.Taxi.ExitStop + 1)
                    {
                        if (a.Agent.Speed <= 0) a.Wait = Math.Min(0, a.Wait) - seconds;
                    }
                    else if (m_Taxi[a.AirfieldId].IsNetwork) a.Wait = 0;
                    // Off a rapid exit it is still faster than it taxies, and slows down more (issue #1427).
                    double slowing = m_Taxi[a.AirfieldId].IsNetwork && a.Taxi != null && (a.Agent.Speed > FlightPlans.TaxiSpeed || a.Agent.Distance < a.Taxi.ExitStop)
                        ? TaxiRouter.ExitDecel : FlightPlans.TaxiDecel;
                    if (TaxiBlocks.Step(ref a.Agent, a.Path, limit, seconds, FlightPlans.TaxiSpeed, FlightPlans.TaxiAccel, slowing))
                    {
                        // An airport built from parts works it out from the turn's tasks (issue #1417).
                        // Its goods come off and new ones go on first: a freighter's time is by their tonnes (issue #1421).
                        WorkCargo(a);
                        a.Wait = f.FreighterTurnSeconds != null && t.Design.Freighter
                            ? f.FreighterTurnSeconds(t, a.Stand, TurningRound(a.AirfieldId, a), FreightersTurning(a.AirfieldId, a), a.Cargo)
                            : f.TurnaroundSeconds != null ? f.TurnaroundSeconds(t, a.Stand, TurningRound(a.AirfieldId, a)) : t.TurnaroundSeconds;
                        Enter(a, FlightPhase.AtStand, false);
                    }

                    return true;
                case FlightPhase.Pushback:
                    if (a.Agent.Step(a.Path, seconds, FlightPlans.PushbackSpeed, 0, 0.3, 0.5)) Enter(a, FlightPhase.TaxiOut, false);
                    return true;
                case FlightPhase.TaxiOut:
                    // Up the holding bay as its places come free (issue #955).
                    double outLimit = m_Taxi[a.AirfieldId].TaxiOutLimit(a);
                    if (TaxiBlocks.Step(ref a.Agent, a.Path, outLimit, seconds, FlightPlans.TaxiSpeed, FlightPlans.TaxiAccel, FlightPlans.TaxiDecel))
                    {
                        // It waits at the end of the taxi path, which it keeps to be drawn there.
                        a.Phase = FlightPhase.Holding;
                        a.Agent.Speed = 0;
                    }

                    return true;
                case FlightPhase.LineUp:
                    if (a.Agent.Step(a.Path, seconds, FlightPlans.LineUpSpeed(a.Path), 0, FlightPlans.TaxiAccel, FlightPlans.TaxiDecel))
                    {
                        RunwayState took = m_States[a.AirfieldId].Runways[a.Runway];
                        took.LastTakeOff = Clock;
                        took.LastTakeOffKey = a.TypeKey;
                        Heard(a, true);
                        TakeOffs++;
                        Enter(a, FlightPhase.TakeOffRoll, false);
                    }

                    return true;
                case FlightPhase.TakeOffRoll:
                    if (a.Agent.Step(a.Path, seconds, t.RotationSpeed, t.RotationSpeed, t.Acceleration, t.Braking)) Enter(a, FlightPhase.Climb, true);
                    return true;
                case FlightPhase.Climb:
                    return !a.Agent.Step(a.Path, seconds, t.ClimbSpeed, t.ClimbSpeed, FlightPlans.AirAccel, FlightPlans.AirDecel);
                case FlightPhase.GoAround:
                    // At the end of the missed approach it joins its stack on top, whatever its size, and waits its turn.
                    if (a.Agent.Step(a.Path, seconds, t.ClimbSpeed, t.ClimbSpeed, FlightPlans.AirAccel, FlightPlans.AirDecel))
                    {
                        a.Path = Holding.Join(a, Holding.StackRunway(f), Holding.NextLevel(m_Aircraft, a), m_Bounds, a.Path.End.Y);
                    }

                    return true;
                case FlightPhase.Diverting:
                    // Into the other airport's stack on top, or gone off the map (issue #1449).
                    if (!a.Agent.Step(a.Path, seconds, t.ClimbSpeed, t.ClimbSpeed, FlightPlans.AirAccel, FlightPlans.AirDecel)) return true;
                    if (a.Stand == 0) return false;
                    a.Path = Holding.Join(a, Holding.StackRunway(f), Holding.NextLevel(m_Aircraft, a), m_Bounds, a.Path.End.Y);
                    return true;
            }

            return true;
        }

        /// <summary>
        /// A plane in a stack at its fix: it leaves for the approach when it is
        /// the lowest waiting (<see cref="Holding.MayLeave"/>), down at the
        /// bottom level, and its touchdown keeps the arrival gap (<see cref="RunwayGate"/>, else <see cref="FlightPlans.ArrivalSpacingS"/>)
        /// after the last; the planes above it then step down a level.
        /// </summary>
        void TryLeaveStack(Aircraft a, Airfield f)
        {
            if (!Holding.MayLeave(m_Aircraft, a, Holding.StackRunway(f))) return;
            AirfieldState s = m_States[a.AirfieldId];
            // The approach as the airspace book has it (its height levels, #955), for the runway's direction now,
            // to the first runway in order with a slot for it (issue #1419) and open in the weather (issue #1418).
            bool wasFromA = a.FromA;
            int wasRunway = a.Runway;
            ApproachProcedure wasProcedure = a.Procedure;
            FlightPath racetrack = a.Path;
            foreach (int r in ArrivalRunways(s, f, a.Type))
            {
                if (!UsesRunway(f, r, a.Type)) continue;
                RunwayState rs = s.Runways[r];
                if (WeatherAt(a.AirfieldId, r, rs.FromA) != RunwayWeather.Open || ExitTaken(a.AirfieldId, r)) continue;
                a.Runway = r;
                a.FromA = rs.FromA;
                a.Procedure = f.ProcedureOf(r, rs.FromA);
                a.Phase = FlightPhase.Approach;
                FlightPath approach = PathOf(a, f);
                bool go = false;
                double touchdown = 0;
                if (approach != null)
                {
                    touchdown = Clock + ApproachSeconds(approach.Length, a.Type);
                    a.Path = approach;
                    go = touchdown >= ArrivalSlot(s, f, r, a.Type) && touchdown >= RunwayLeftAt(a.AirfieldId, r, a) && !m_Taxi[a.AirfieldId].ExitIsAnEntryInUse(a)
                        && ArrivalAirspaceClear(a); // and no other airport's plane holds a slot at a crossing ahead
                }

                a.Phase = FlightPhase.Stack;
                if (!go) continue;
                rs.LastArrival = touchdown;
                rs.LastArrivalKey = a.TypeKey;
                a.Wait = 0;   // its time held below the minima (issue #1418)
                Holding.StepDown(m_Aircraft, a);
                // The approach starts at the fix the racetrack starts at: it flies on from where it is.
                a.Phase = FlightPhase.Approach;
                a.HoldLevel = 0;
                a.Agent = new FlyingAgent(Math.Min(a.Agent.Distance, approach.Length), a.Agent.Speed);
                a.Taxi = null;
                BookSlots(a);
                return;
            }

            a.Runway = wasRunway;
            a.FromA = wasFromA;
            a.Procedure = wasProcedure;
            a.Path = racetrack;
        }

        /// <summary>When the runway of a landing plane is clear, movement clock seconds: after the planes on it, the ground's <see cref="RunwayBlock"/> and what <see cref="RunwayOccupancy"/> reports.</summary>
        double RunwayClearAt(Aircraft landing)
        {
            double at = Clock;
            TaxiBlocks taxi = TaxiBlocksOf(landing.AirfieldId);
            // Its exit is another plane's (issue #1427): it would have to wait on the runway.
            if (taxi != null && !taxi.ExitReady(landing)) return double.PositiveInfinity;
            foreach (Aircraft b in m_Aircraft)
            {
                if (b == landing || b.AirfieldId != landing.AirfieldId || !b.OnRunway) continue;
                // Its own runway, and one that crosses it (issue #1419).
                if (b.Runway != landing.Runway && !RunwayLayout.SharesGround(m_Airfields[landing.AirfieldId].LinkOf(landing.Runway, b.Runway, landing.FromA))) continue;
                at = Math.Max(at, Clock + (taxi != null && taxi.IsNetwork ? taxi.SecondsOnRunway(b) : GoAround.SecondsToClear(b)));
            }

            if (RunwayOccupancy != null) at = Math.Max(at, RunwayOccupancy.ClearAt(landing.AirfieldId, landing.Runway, Clock));
            // The ground's own blocks (planes crossing it or turning off, issue #955): +infinity while a landed plane waits for its exit.
            RunwayBlock ground = RunwayBlockOf(landing.AirfieldId, landing.Runway);
            if (ground != null) at = Math.Max(at, ground.FreeAtFor(Clock, landing));
            return at;
        }

        /// <summary>Starts a phase at the start of its path (built now, so the plane is drawn on it at once).</summary>
        void Enter(Aircraft a, FlightPhase phase, bool keepSpeed)
        {
            a.Phase = phase;
            a.Agent = new FlyingAgent(0, keepSpeed ? a.Agent.Speed : 0);
            a.Path = m_Airfields.TryGetValue(a.AirfieldId, out Airfield f) ? PathOf(a, f) : null;
        }

        /// <summary>Counts a take-off or landing into its runway's noise.</summary>
        void Heard(Aircraft a, bool takeOff)
        {
            Gate?.Moved(a.AirfieldId, a.Cargo.Class);
            RunwayState rs = m_States[a.AirfieldId].Runways[a.Runway];
            if (HourOfDay >= 0 && HourOfDay < 24) (a.Cargo.Class == MovementClass.NightWave ? rs.WaveLog : rs.Log).Add(a.TypeKey, HourOfDay, takeOff);
            double db = a.Type.SoundPowerDb - (takeOff ? 0 : ApproachQuieterDb);
            rs.Energy[(a.FromA ? 0 : 2) + (takeOff ? 0 : 1)] += Math.Pow(10, db / 10) / NoiseMemoryS;
        }

        /// <summary>What the noise layer hears from now on: the noise as of now (called when the noise layers are built).</summary>
        public void FoldNoise()
        {
            foreach (AirfieldState s in m_States.Values)
            {
                foreach (RunwayState rs in s.Runways) Array.Copy(rs.Energy, rs.Heard, 4);
            }
        }

        /// <summary>
        /// The noise of the flight paths as heard at the last <see cref="FoldNoise"/>,
        /// as noise lines for <see cref="TrafficNoise.Build"/>: for each runway,
        /// each way it is used and take-offs and landings apart, the path of a
        /// typical airliner (<see cref="AircraftType.Typical"/>) from where the
        /// take-off run starts (and the final approach down to the end of the
        /// landing run) up to <see cref="NoiseCeilingM"/>, in pieces, each with
        /// the sound power a metre of the planes' stream: the energy a second
        /// over the speed there, less 10 log10(1 + height / <see cref="NoiseHeightScaleM"/>)
        /// for its height. Airports by id, runways in order.
        /// </summary>
        public void NoiseLines(List<NoiseLine> into)
        {
            AircraftType typical = AircraftType.Typical;
            foreach (AirfieldState s in m_States.Values)
            {
                if (!m_Airfields.TryGetValue(s.Id, out Airfield f)) continue;
                for (int r = 0; r < s.Runways.Count && r < f.Runways.Count; r++)
                {
                    Runway runway = f.Runways[r];
                    for (int k = 0; k < 4; k++)
                    {
                        double energy = s.Runways[r].Heard[k];
                        if (!(energy > 0)) continue;
                        bool fromA = k < 2, takeOff = (k & 1) == 0;
                        if (takeOff) AddDepartureNoise(into, runway, fromA, typical, energy);
                        else AddArrivalNoise(into, f, runway, fromA, typical, energy);
                    }
                }
            }
        }

        void AddDepartureNoise(List<NoiseLine> into, in Runway runway, bool fromA, AircraftType type, double energy)
        {
            runway.Direction(fromA, out double ux, out double uz);
            FlightPath roll = FlightPlans.TakeOffRoll(runway, fromA, type);
            FlightPath climb = FlightPlans.Climb(runway, fromA, type, FlightPlans.BearingOf(ux, uz), m_Bounds);
            AddPieces(into, roll, runway.Elevation, energy, s => Math.Max(FlightPlans.TaxiSpeed, Math.Sqrt(2 * type.Acceleration * s)));
            AddPieces(into, climb, runway.Elevation, energy, s => type.RotationSpeed);
        }

        void AddArrivalNoise(List<NoiseLine> into, Airfield f, in Runway runway, bool fromA, AircraftType type, double energy)
        {
            runway.Direction(fromA, out double ux, out double uz);
            FlightPoint start = runway.Start(fromA);
            FlightPoint aim = start.Moved(ux, uz, FlightPlans.AimPointM);
            FlightPoint fix = start.Moved(ux, uz, -FlightPlans.FinalApproachM, (FlightPlans.FinalApproachM + FlightPlans.AimPointM) * Math.Tan(FlightPlans.GlideSlopeDegrees * Math.PI / 180));
            var final = new FlightPath(new[] { aim, fix });
            AddPieces(into, final, runway.Elevation, energy, s => type.ApproachSpeed);
            FlightPath landing = FlightPlans.Landing(runway, fromA, type);
            double v0 = type.ApproachSpeed;
            AddPieces(into, landing, runway.Elevation, energy, s => Math.Max(FlightPlans.TaxiSpeed, Math.Sqrt(Math.Max(0, v0 * v0 - 2 * type.Braking * s))));
        }

        static void AddPieces(List<NoiseLine> into, FlightPath path, double ground, double energy, Func<double, double> speedAt)
        {
            int pieces = Math.Max(1, (int)Math.Ceiling(path.Length / NoisePieceM));
            FlightPoint from = path.PointAt(0);
            for (int p = 1; p <= pieces; p++)
            {
                double s1 = path.Length * p / pieces, mid = path.Length * (p - 0.5) / pieces;
                FlightPoint to = path.PointAt(s1);
                double height = Math.Max(0, path.PointAt(mid).Y - ground);
                if (height > NoiseCeilingM) break;
                double v = Math.Max(1, speedAt(mid));
                double power = 10 * Math.Log10(energy / v) - 10 * Math.Log10(1 + height / NoiseHeightScaleM);
                into.Add(new NoiseLine((float)from.X, (float)from.Y, (float)from.Z, (float)to.X, (float)to.Y, (float)to.Z, (float)power));
                from = to;
            }
        }

        // ---------------------------------------------------------------- saving

        /// <summary>The layout <see cref="Write"/> writes (the save section's version).</summary>
        /// <remarks>2 (issue #955): go-arounds so far, then each plane's holding level and height and where it went around, appended.
        /// 3 (issue #1415): a plane's stand is its stand's id (<see cref="Airfield.StandId"/>), not its place in the list; older saves' places become ids on reading.
        /// 4 (issue #1419): each runway's id and the types of its last take-off and arrival (the wake gap behind them), appended; older saves' runways take their place's id.
        /// 5 (issues #1449 and #1436): the diversions, how each plane flies its approach and whether it has diverted (and, diverting, from where), and each runway's movement logs, appended; older saves' planes fly the instrument approach they were on, and nothing is logged yet.
        /// 6 (issue #1421): each airport's freighters due, the night waves' movement logs, and each plane's class and goods, appended; older saves' planes are scheduled ones with nothing aboard.</remarks>
        public const int FormatVersion = 6;

        /// <summary>Writes the whole state: clock, counters, each airport's runways and every plane.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(Clock);
            w.Write(NextId);
            w.Write(Seed);
            w.Write(TakeOffs);
            w.Write(Landings);
            w.Write(m_States.Count);
            foreach (AirfieldState s in m_States.Values)
            {
                w.Write(s.Id);
                w.Write(s.NextArrival);
                w.Write(s.Draws);
                w.Write(s.Seeded);
                w.Write(s.Runways.Count);
                foreach (RunwayState rs in s.Runways)
                {
                    w.Write(rs.FromA);
                    w.Write(rs.LastTakeOff);
                    w.Write(rs.LastArrival);
                    for (int k = 0; k < 4; k++) w.Write(rs.Energy[k]);
                    for (int k = 0; k < 4; k++) w.Write(rs.Heard[k]);
                }
            }

            w.Write(m_Aircraft.Count);
            foreach (Aircraft a in m_Aircraft)
            {
                w.Write(a.Id);
                w.Write(a.TypeKey);
                w.Write(a.AirfieldId);
                w.Write(a.Runway);
                w.Write(a.FromA);
                w.Write(a.Stand);
                w.Write(a.RouteBearing);
                w.Write((byte)a.Phase);
                w.Write(a.Agent.Distance);
                w.Write(a.Agent.Speed);
                w.Write(a.Wait);
            }

            // Version 2 (issue #955): holding stacks and go-arounds.
            w.Write(GoArounds);
            foreach (Aircraft a in m_Aircraft)
            {
                w.Write(a.HoldLevel);
                w.Write(a.HoldHeight);
                w.Write(a.Missed);
            }

            // Version 4 (issue #1419): several runways.
            foreach (AirfieldState s in m_States.Values)
            {
                foreach (RunwayState rs in s.Runways)
                {
                    w.Write(rs.Id);
                    w.Write(rs.LastTakeOffKey);
                    w.Write(rs.LastArrivalKey);
                }
            }

            // Version 5 (issues #1449 and #1436): approach procedures, diversions and the movement logs.
            w.Write(Diversions);
            w.Write(DivertedAway);
            foreach (Aircraft a in m_Aircraft)
            {
                w.Write((byte)a.Procedure);
                w.Write(a.Diverted);
                if (a.Phase != FlightPhase.Diverting) continue;
                w.Write(a.DivertedAt.X);
                w.Write(a.DivertedAt.Y);
                w.Write(a.DivertedAt.Z);
                w.Write(a.DivertedYaw);
            }

            WriteMovements(w);
            WriteFreight(w);   // version 6 (issue #1421)
        }

        /// <summary>Puts back a state written by <see cref="Write"/> (layout <paramref name="version"/>). Types and paths come back on the next step.</summary>
        public void Read(BinaryReader r, int version)
        {
            Clear();
            Clock = r.ReadDouble();
            NextId = r.ReadInt32();
            Seed = r.ReadUInt32();
            TakeOffs = r.ReadInt64();
            Landings = r.ReadInt64();
            int airfields = r.ReadInt32();
            for (int i = 0; i < airfields; i++)
            {
                var s = new AirfieldState { Id = r.ReadInt64(), NextArrival = r.ReadDouble(), Draws = r.ReadUInt64(), Seeded = r.ReadBoolean() };
                int runways = r.ReadInt32();
                for (int k = 0; k < runways; k++)
                {
                    var rs = new RunwayState { FromA = r.ReadBoolean(), LastTakeOff = r.ReadDouble(), LastArrival = r.ReadDouble() };
                    for (int e = 0; e < 4; e++) rs.Energy[e] = r.ReadDouble();
                    for (int e = 0; e < 4; e++) rs.Heard[e] = r.ReadDouble();
                    s.Runways.Add(rs);
                }

                m_States[s.Id] = s;
            }

            int planes = r.ReadInt32();
            for (int i = 0; i < planes; i++)
            {
                var a = new Aircraft
                {
                    Id = r.ReadInt32(), TypeKey = r.ReadUInt32(), AirfieldId = r.ReadInt64(), Runway = r.ReadInt32(), FromA = r.ReadBoolean(),
                    Stand = r.ReadInt32(), RouteBearing = r.ReadDouble(), Phase = (FlightPhase)r.ReadByte(),
                };
                a.Agent = new FlyingAgent(r.ReadDouble(), r.ReadDouble());
                a.Wait = r.ReadDouble();
                // Before version 3 the stand was its place in the list; an old airport's stand id is its place plus one.
                if (version < 3) a.Stand = a.Stand >= 0 ? a.Stand + 1 : 0;
                m_Aircraft.Add(a);
            }

            if (version >= 2)
            {
                // In the order written, before sorting.
                GoArounds = r.ReadInt64();
                foreach (Aircraft a in m_Aircraft)
                {
                    a.HoldLevel = r.ReadInt32();
                    a.HoldHeight = r.ReadDouble();
                    a.Missed = r.ReadDouble();
                }
            }

            if (version >= 4)
            {
                foreach (AirfieldState s in m_States.Values)
                {
                    foreach (RunwayState rs in s.Runways)
                    {
                        rs.Id = r.ReadInt32();
                        rs.LastTakeOffKey = r.ReadUInt32();
                        rs.LastArrivalKey = r.ReadUInt32();
                    }
                }
            }

            if (version >= 5)
            {
                Diversions = r.ReadInt64();
                DivertedAway = r.ReadInt64();
                foreach (Aircraft a in m_Aircraft)
                {
                    a.Procedure = (ApproachProcedure)r.ReadByte();
                    a.Diverted = r.ReadBoolean();
                    if (a.Phase != FlightPhase.Diverting) continue;
                    a.DivertedAt = new FlightPoint(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
                    a.DivertedYaw = r.ReadDouble();
                }

                ReadMovements(r);
            }

            if (version >= 6) ReadFreight(r);
            else OldCargo();
            m_Aircraft.Sort((x, y) => x.Id.CompareTo(y.Id));
        }
    }
}
