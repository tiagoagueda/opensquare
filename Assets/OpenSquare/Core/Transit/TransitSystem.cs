using System;
using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// One transit system (issue #434): bus, tram, metro, a modded one. What
    /// the game used to hard-code per <see cref="TransitMode"/> is here, read
    /// from package data (<c>catalog = "systems"</c>, the base game's in
    /// <c>core.transport/transport/systems.toml</c>; <see cref="TransportContent"/>
    /// reads it, <see cref="TransitSystems"/> holds the systems in play). The
    /// keys of a file are these fields in snake_case; keys left out keep the
    /// defaults below. A system's <see cref="Mode"/> is its number in the
    /// game: the built-in systems keep their <see cref="TransitMode"/> value,
    /// a package's new system gets the next free number from
    /// <see cref="TransitSystems.FirstPackageCode"/>. See docs/TRANSIT.md
    /// "Transit systems" and docs/MODDING.md "Transit systems".
    /// </summary>
    public sealed class TransitSystem
    {
        /// <summary>The system's id, its table's name: "bus", "metro", "light_rail". Lower case, words joined by '_'.</summary>
        public string Id;

        /// <summary>The name of a line of the system in the line tool ("Metro line"), English, translated when shown.</summary>
        public string Name;

        /// <summary>What its vehicles run on.</summary>
        public Guideway Guideway = Guideway.Road;

        /// <summary>The kind of railway track its trains run on (a <see cref="RailKind"/> key: "metro", "heavy", "rack"), or null for anything not on railway track.</summary>
        public string TrackKind;

        /// <summary>How its vehicles may be powered (<see cref="Assets.EnergySource"/> in kebab-case: "diesel", "overhead-wire", "third-rail", "battery"). For reading; the vehicles say what each one uses.</summary>
        public string[] Power;

        /// <summary>The kinds of depot a line of the system runs from (<see cref="TransportFacilityKind"/> in kebab-case: "bus-depot", "tram-depot", "rail-depot", "coach-terminal"); none for a system with its own way (ferries, cable cars).</summary>
        public string[] Depots;

        /// <summary>The kinds of depot whose lines are of this system when nothing else is chosen ("rail-depot" for commuter rail).</summary>
        public string[] DefaultAt;

        /// <summary>Whether a rail depot may have a yard of its own for the system (<see cref="TransportFacilityType.Yards"/>, issue #433).</summary>
        public bool Yard;

        /// <summary>Whether the line tool offers it as a kind of line (and the console and scripts name it); in the systems' order.</summary>
        public bool LineTool;

        /// <summary>Where an automatic line from a depot tries it, 1 first; 0 when it is never tried.</summary>
        public int AutomaticRank;

        /// <summary>Other words the console, scripts and vehicle packs may name it by ("subway", "lrt"), lower case.</summary>
        public string[] Aliases;

        /// <summary>The HUD's group for its tools (issue #419): the build dock's category, "transport".</summary>
        public string HudGroup;

        /// <summary>The HUD sub-group in <see cref="HudGroup"/>: a transport tab of the build dock ("rail", "buses"; <c>DockDefaults.TransportTabs</c>).</summary>
        public string HudSubgroup;

        /// <summary>Its pictogram: a glyph of the HUD, the name of an <c>IconKind</c> in lower case with '-' ("train", "tram", "coach", "electric"); an unknown one draws the transport glyph.</summary>
        public string Icon;

        /// <summary>A short mark beside the pictogram telling systems with the same one apart ("M", "IC"), English, translated when shown; null for none.</summary>
        public string LineLetter;

        /// <summary>How far people walk to a stop, metres in a straight line: about 400-500 m to a bus stop, 800 m and more to a railway station.</summary>
        public float WalkReachMetres = 500f;

        /// <summary>How far apart the line wizard puts its stops, metres (issue #715); 0 for four fifths of the walk to one.</summary>
        public float StopSpacingMetres;

        /// <summary>The least time a vehicle rests at the end of the line before it sets off again, seconds.</summary>
        public int MinLayoverSeconds = 180;

        /// <summary>Layover as a share of the running time, basis points (road vehicles lose time in traffic, so get more).</summary>
        public int LayoverShareBp = 800;

        /// <summary>The timetable a new line starts with (<see cref="TransitSystems.Timetables"/>: "urban", "frequent", "suburban", "intercity", "high-speed").</summary>
        public string Timetable = "urban";

        /// <summary>Its row in the junction priority table (Core/Traffic/TransitPriority.cs, issue #430: "tram", "bus"), or null for none.</summary>
        public string Priority;

        /// <summary>The scenario feature that locks it (Core/Rules Features: "transport.metro"), or null for none.</summary>
        public string Feature;

        /// <summary>The first year it can be built (issue #81); 0 for always.</summary>
        public int FirstYear;

        /// <summary>The ruleset's <c>networks</c> network its rules are in ("transit" or "rail").</summary>
        public string RulesetNetwork = "transit";

        /// <summary>The part of <see cref="RulesetNetwork"/> with its types and prices ("bus", "metro").</summary>
        public string RulesetPart = "bus";

        /// <summary>Whether its trains run on moving blocks (metros, issue #205, <see cref="Rail.MovingBlock"/>).</summary>
        public bool MovingBlock;

        /// <summary>Whether its lines may run to towns beyond the map (coaches and main-line trains, <see cref="OutsideLinks"/>).</summary>
        public bool LeavesMap;

        /// <summary>Bike rack spaces at a stop or station (bike-and-ride): many at railway stations, none at bus stops.</summary>
        public int BikeRackSpaces;

        /// <summary>The role of its vehicles' assets, as packs give it ("bus", "trolleybus", "coach", "tram", "metro", "train", "ship"); null for buses.</summary>
        public string VehicleRole;

        /// <summary>The family the city's line statistics count it in (<see cref="TransitSystems.LineGroups"/>: "bus", "tram", "metro", "rail", "ferry"); null for none of them.</summary>
        public string LineGroup;

        /// <summary>Whether a vehicle asset of its <see cref="VehicleRole"/> that names no system and no line kind joins it (the first such system of the role).</summary>
        public bool RoleVehicles;

        /// <summary>The role its vehicles have in the traffic simulation, which draws them by it ("bus", "trolleybus", "tram"); road and street-track vehicles only.</summary>
        public string TrafficRole = "bus";

        /// <summary>What its vehicles are called in a sentence, plural, English, translated when shown ("trams", "trains"); null for "buses".</summary>
        public string VehiclesName;

        /// <summary>Whether it runs on rail track laid in streets (trams): its stops stand beside tram track, it may use a tram yard of a train depot, and its vehicles stand still when the wires have no power.</summary>
        public bool StreetTrack;

        /// <summary>Whether a new line of it runs there and back rather than in a loop (coaches).</summary>
        public bool TwoWay;

        /// <summary>Whether its lines call only at coach terminals, interchanges and station hubs (#431), and its vehicles keep to main roads at their own top speed.</summary>
        public bool CoachStops;

        /// <summary>Whether it carries goods, not passengers (freight trains, #207): the fleet panel does not sell its vehicles.</summary>
        public bool Freight;

        /// <summary>Whether its lines take skiers up the slopes, as a ski lift does (rack railways, #426).</summary>
        public bool CarriesSkiers;

        /// <summary>Why one of its lines cannot run from a depot of a kind it does not run from, English ("A tram line runs from a tram depot."); null for "No depot runs this kind of line yet."</summary>
        public string DepotRefusal;

        /// <summary>Why one of its lines cannot run from a depot without a yard for it, English; null for "This depot has no yard for this kind of train."</summary>
        public string YardRefusal;

        /// <summary>The station type an imported line of it gets where it has none (a transport facility id), or null for the shortest platform its first train fits.</summary>
        public string ImportStation;

        /// <summary>The GTFS <c>route_type</c>s whose real lines are of it: a number ("2") or a range ("100-199"); a number wins over a range, a narrower range over a wider.</summary>
        public string[] GtfsRouteTypes;

        /// <summary>The OpenStreetMap <c>route</c> values whose lines are of it ("subway"), each maybe with one tag the relation must have ("train service=high_speed"); one with a tag wins over one without.</summary>
        public string[] OsmRoutes;

        /// <summary>Minutes between departures of an imported line when its source does not say.</summary>
        public int ImportHeadwayMinutes = 60;

        /// <summary>Average speed of an imported line over a whole run with its stops, metres per second, to size its fleet.</summary>
        public float ImportSpeedMs = 15f;

        // Beyond the map (OutsideLinks, for a system with LeavesMap or a freight service): the defaults are a coach's.

        /// <summary>Whether its lines leave the map by a railway (else by a road).</summary>
        public bool OutsideByRail;

        /// <summary>Average speed beyond the map, stops included, km/h.</summary>
        public int OutsideKmh = CoachLinks.OutsideKmh;

        /// <summary>The rest at the far town between arriving and leaving again, seconds.</summary>
        public int OutsideLayoverSeconds = CoachLinks.FarLayoverSeconds;

        /// <summary>The far town's distance a new line gets, km.</summary>
        public int OutsideDistanceKm = CoachLinks.DefaultDistanceKm;

        /// <summary>The furthest the far town may be, km.</summary>
        public int OutsideMaxDistanceKm = CoachLinks.MaxDistanceKm;

        /// <summary>A ticket to or from the far town: a base fare, cents ...</summary>
        public int OutsideFareBaseCents = 200;

        /// <summary>... and a rate a kilometre, cents.</summary>
        public int OutsideFareCentsPerKm = 6;

        /// <summary>How full a vehicle runs towards the peak (into town in the morning, out in the evening), thousandths of its places.</summary>
        public int OutsidePeakPermille = 700;

        /// <summary>How full it runs against the peak, thousandths of its places.</summary>
        public int OutsideCounterPeakPermille = 350;

        // ------------------------------------------------------------ set in code

        /// <summary>The system's number in the game (not a key of the file): its <see cref="TransitMode"/>.</summary>
        public TransitMode Mode { get; internal set; }

        RailKind? m_Track;
        string m_TrackFor;
        TransportFacilityKind[] m_Depots;
        string[] m_DepotsFor;
        TransportFacilityKind[] m_DefaultAt;
        string[] m_DefaultAtFor;

        /// <summary>The kind of railway track its trains run on, read from <see cref="TrackKind"/>; null when it runs on none.</summary>
        public RailKind? Track
        {
            get
            {
                string t = TrackKind;
                if (!ReferenceEquals(t, m_TrackFor))
                {
                    m_Track = t != null && RailKindExtensions.TryParse(t, out RailKind k) ? k : (RailKind?)null;
                    m_TrackFor = t;
                }

                return m_Track;
            }
        }

        /// <summary>Whether a line of the system runs from a depot of this kind (<see cref="Depots"/>).</summary>
        public bool RunsFrom(TransportFacilityKind depot) => Array.IndexOf(DepotKinds(), depot) >= 0;

        /// <summary>Whether a line from a depot of this kind is of this system when nothing else is chosen (<see cref="DefaultAt"/>).</summary>
        public bool IsDefaultAt(TransportFacilityKind depot) => Array.IndexOf(DefaultKinds(), depot) >= 0;

        TransportFacilityKind[] DepotKinds()
        {
            string[] d = Depots;
            if (m_Depots == null || !ReferenceEquals(d, m_DepotsFor))
            {
                m_Depots = Kinds(d);
                m_DepotsFor = d;
            }

            return m_Depots;
        }

        TransportFacilityKind[] DefaultKinds()
        {
            string[] d = DefaultAt;
            if (m_DefaultAt == null || !ReferenceEquals(d, m_DefaultAtFor))
            {
                m_DefaultAt = Kinds(d);
                m_DefaultAtFor = d;
            }

            return m_DefaultAt;
        }

        static TransportFacilityKind[] Kinds(string[] words)
        {
            if (words == null || words.Length == 0) return Array.Empty<TransportFacilityKind>();
            var kinds = new List<TransportFacilityKind>(words.Length);
            foreach (string w in words)
            {
                if (TryDepotKind(w, out TransportFacilityKind k)) kinds.Add(k);
            }

            return kinds.ToArray();
        }

        /// <summary>A depot kind from its kebab-case word ("bus-depot"); false for any other word or a kind that is no depot.</summary>
        public static bool TryDepotKind(string word, out TransportFacilityKind kind)
        {
            foreach (TransportFacilityKind k in s_DepotKinds)
            {
                if (TransportContent.KebabCase(k.ToString()) == word)
                {
                    kind = k;
                    return true;
                }
            }

            kind = default;
            return false;
        }

        /// <summary>The kinds of facility a line runs from.</summary>
        internal static readonly TransportFacilityKind[] s_DepotKinds =
        {
            TransportFacilityKind.BusDepot, TransportFacilityKind.TramDepot, TransportFacilityKind.RailDepot, TransportFacilityKind.CoachTerminal,
        };

        /// <summary>A copy with the same keys (not <see cref="Mode"/>).</summary>
        public TransitSystem Clone() => (TransitSystem)MemberwiseClone();

        public override string ToString() => Id;
    }
}
