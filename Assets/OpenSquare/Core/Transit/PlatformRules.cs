using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The kinds a platform's limits are set for (#1384). Not the rail kind: trams and light rail share track, and buses,
    /// coaches and monorails have none. Append only: a drawn platform saves its kind.
    /// </summary>
    public enum PlatformKind : byte
    {
        Bus,
        ArticulatedBus,
        Coach,
        Brt,
        Tram,
        GuidedTram,
        LightRail,
        Metro,
        Commuter,
        Heavy,
        HighSpeed,
        NarrowGauge,
        Rack,
        Funicular,
        Monorail,
        Maglev,
        VacuumTube,
    }

    /// <summary>Whether a platform must be straight: <c>no</c> (the radius limits decide), <c>preferred</c> (any curve warns) or <c>required</c> (any curve is refused).</summary>
    public enum StraightRule : byte
    {
        No,
        Preferred,
        Required,
    }

    /// <summary>How people board at a kind's platforms (#1346 heights decision): level, by the vehicle's ramp from a kerb, or by its lift.</summary>
    public enum BoardingKind : byte
    {
        Level,
        Ramp,
        Lift,
    }

    /// <summary>The bands of space a waiting person has on a platform (#1346 A14, Network Rail): what crowding does to boarding.</summary>
    public enum CrowdingBand : byte
    {
        /// <summary>0.93 m² a person or more: no effect.</summary>
        Comfortable,
        /// <summary>0.93 to 0.45 m²: boarding slows a little.</summary>
        Slower,
        /// <summary>0.45 to 0.28 m²: slower, and a warning.</summary>
        Crowded,
        /// <summary>Below 0.28 m²: nobody more onto the platform.</summary>
        Full,
    }

    /// <summary>The kinds' ruleset keys (<c>platforms.metro</c>, <c>platforms.high_speed</c>).</summary>
    public static class PlatformKinds
    {
        static readonly string[] s_Keys =
        {
            "bus", "articulated_bus", "coach", "brt", "tram", "guided_tram", "light_rail", "metro", "commuter", "heavy",
            "high_speed", "narrow_gauge", "rack", "funicular", "monorail", "maglev", "vacuum_tube",
        };

        public static readonly PlatformKind[] All = (PlatformKind[])Enum.GetValues(typeof(PlatformKind));

        public static string Key(PlatformKind kind) => s_Keys[(int)kind];

        public static IReadOnlyList<string> Keys => s_Keys;

        public static bool TryParse(string key, out PlatformKind kind)
        {
            int i = Array.IndexOf(s_Keys, key);
            kind = i < 0 ? default : (PlatformKind)i;
            return i >= 0;
        }

        /// <summary>The platform kind of a rail kind's track (trams on light-rail track are <see cref="PlatformKind.Tram"/>: the caller knows the mode).</summary>
        public static PlatformKind OfRail(Rail.RailKind kind) => kind switch
        {
            Rail.RailKind.LightRail => PlatformKind.LightRail,
            Rail.RailKind.Metro => PlatformKind.Metro,
            Rail.RailKind.Commuter => PlatformKind.Commuter,
            Rail.RailKind.Heavy => PlatformKind.Heavy,
            Rail.RailKind.HighSpeed => PlatformKind.HighSpeed,
            Rail.RailKind.Rack => PlatformKind.Rack,
            Rail.RailKind.Maglev => PlatformKind.Maglev,
            Rail.RailKind.VacuumTube => PlatformKind.VacuumTube,
            _ => PlatformKind.Heavy,
        };
    }

    /// <summary>
    /// The limits of one kind's platforms (#1384, from the #1346 research and decisions): curve, grade, cant, widths,
    /// screen doors, heights and foot crossings. Lengths in metres, grades as fractions (0.01 = 10 ‰), cant and heights
    /// in millimetres. A field at 0 that "is not checked" says so.
    /// </summary>
    public sealed class PlatformKindRules
    {
        // ---- curve and grade (#1346 table) --------------------------------

        /// <summary>Whether the platform should or must be straight; <see cref="StraightRule.Preferred"/> warns on any curve.</summary>
        public StraightRule Straight;
        /// <summary>Warn below this radius (ignored when <see cref="Straight"/> is preferred or required).</summary>
        public float PreferredMinRadius;
        /// <summary>Refuse a tighter curve anywhere along the platform.</summary>
        public float MinRadius;
        /// <summary>Optional (Japan): when every car is shorter than this, <see cref="ShortCarMinRadius"/> is the limit instead; 0 for none.</summary>
        public float ShortCarLength;
        public float ShortCarMinRadius;
        /// <summary>The line's own radius applies (funicular): no platform radius check.</summary>
        public bool FollowLineRadius;
        /// <summary>The line's own grade applies (rack, funicular): no platform grade check.</summary>
        public bool FollowLineGrade;
        /// <summary>On a street, the street's own grade applies instead of <see cref="MaxGrade"/> (US buses and light rail in streets).</summary>
        public bool FollowStreet;
        /// <summary>Warn above this grade.</summary>
        public float PreferredMaxGrade;
        /// <summary>Refuse a steeper stretch anywhere along the platform; 0 for level.</summary>
        public float MaxGrade;
        /// <summary>Steepest grade where a line ends, lies over or couples: a warning while drawing, a refusal for a line ending there (A7).</summary>
        public float ParkingMaxGrade;
        /// <summary>Most cant along the platform, mm; 0 is not checked (buses, monorail).</summary>
        public int MaxCantMm;

        // ---- widths (width research, A9, A10) -----------------------------

        /// <summary>Narrowest side platform, edge to back wall or fence (a kind without the EU formula).</summary>
        public float SideMinWidth;
        public float SidePreferredWidth;
        /// <summary>Narrowest island, edge to edge (a kind without the EU formula).</summary>
        public float IslandMinWidth;
        public float IslandPreferredWidth;
        /// <summary>Narrowest at the tapered ends (a kind without the EU formula).</summary>
        public float SideEndWidth;
        public float IslandEndWidth;
        /// <summary>The width is the EU formula, danger zone (by passing speed) + walkway, an island counting two danger zones (A9: main line, commuter, high speed).</summary>
        public bool EuFormula;
        /// <summary>From the edge to a large obstacle (stairs, escalator, lift, kiosk): 2 m unless a region says otherwise (A10).</summary>
        public float ClearLarge = 2f;
        /// <summary>From the edge to a small obstacle (column, bench, sign): 1 m unless a region says otherwise (A10).</summary>
        public float ClearSmall = 1f;
        /// <summary>The clear widths are measured from the danger zone's inner side, not the edge (EU, TSI PRM 4.2.1.12).</summary>
        public bool ClearFromDangerZone;

        // ---- screen doors (second audit P1: estimates) ---------------------

        /// <summary>Tightest curve for a platform with screen doors (China: 1,000 m for metros); 0 for no extra limit.</summary>
        public float PsdMinRadius;
        /// <summary>Clear width beside obstacles measured from the screen doors (Japan: 1.2 m).</summary>
        public float PsdClearWidth;
        /// <summary>Seconds screen doors add to a stop, opening and closing with the train's doors (#1393; research 4-15 s, estimate 6; China 10).</summary>
        public float PsdDwellSeconds = 6f;

        // ---- heights (heights decision) ----------------------------------

        /// <summary>The heights a new platform may have, mm, the first the region's default; empty with <see cref="HeightsFromVehicle"/>.</summary>
        public int[] HeightsMm = Array.Empty<int>();
        /// <summary>No standard height (monorail, maglev, funicular, vacuum tube): the platform takes the floor of its vehicles.</summary>
        public bool HeightsFromVehicle;
        /// <summary>Heights an existing or imported platform may keep, never offered for new ones (Netherlands 840, Austria 380).</summary>
        public int[] LegacyHeightsMm = Array.Empty<int>();
        public BoardingKind Boarding;
        /// <summary>For ramp boarding: the lowest kerb a ramp works from, mm (UK 100); below it the stop is not step-free.</summary>
        public int RampMinKerbMm;

        // ---- foot crossings ----------------------------------------------

        /// <summary>Whether people may cross this kind's track on the level at a station (never on metro, high speed, monorail, maglev or tube).</summary>
        public bool FootCrossings = true;

        // ---- underground (#1390, Tiago 22 Dec 2026: box size from the ruleset) ----

        /// <summary>
        /// A platform drawn on tunnel track brings a cut-and-cover box (#1390): this tall from the base slab's underside
        /// to the roof's top, m (the platform level, a concourse over it and the slabs; the cover over the roof is not dug).
        /// </summary>
        public float BoxDepth = 12f;
        /// <summary>What the box adds across beside the platform's own width, m: the track it stands beside, the gap and the two walls.</summary>
        public float BoxExtraWidth = 7f;

        public PlatformKindRules Clone()
        {
            var c = (PlatformKindRules)MemberwiseClone();
            c.HeightsMm = (int[])HeightsMm.Clone();
            c.LegacyHeightsMm = (int[])LegacyHeightsMm.Clone();
            return c;
        }

        /// <summary>
        /// The radius a platform may curve to: preferred warns, limit refuses. <paramref name="longestCarMetres"/> (0 when
        /// unknown) brings in the short-car limit; <paramref name="screenDoors"/> the screen-door limit.
        /// </summary>
        public Limit RadiusLimit(float longestCarMetres = 0f, bool screenDoors = false)
        {
            if (FollowLineRadius) return Limit.None;
            if (Straight == StraightRule.Required) return Limit.AtLeast(float.PositiveInfinity, float.PositiveInfinity);
            float hard = MinRadius;
            if (ShortCarLength > 0f && longestCarMetres > 0f && longestCarMetres < ShortCarLength && ShortCarMinRadius > 0f) hard = ShortCarMinRadius;
            if (screenDoors && PsdMinRadius > hard) hard = PsdMinRadius;
            float preferred = Straight == StraightRule.Preferred ? float.PositiveInfinity : PreferredMinRadius;
            return Limit.AtLeast(preferred, hard);
        }

        /// <summary>The grade along a platform; none where the line's own grade applies, or on a street where the street's does.</summary>
        public Limit GradeLimit(bool onStreet = false)
        {
            if (FollowLineGrade || (onStreet && FollowStreet)) return Limit.None;
            return Limit.AtMost(PreferredMaxGrade, MaxGrade);
        }

        /// <summary>The grade where a line ends or couples (A7): while drawing only a warning; for a line ending there a refusal.</summary>
        public Limit ParkingGradeLimit(bool drawing)
        {
            if (FollowLineGrade) return Limit.None;
            return drawing ? Limit.AtMost(ParkingMaxGrade, float.PositiveInfinity) : Limit.AtMost(ParkingMaxGrade, ParkingMaxGrade);
        }

        /// <summary>The cant along a platform, mm; none where <see cref="MaxCantMm"/> is 0.</summary>
        public Limit CantLimit() => MaxCantMm <= 0 ? Limit.None : Limit.AtMost(MaxCantMm, MaxCantMm);

        /// <summary>True when <paramref name="mm"/> is offered for a new platform, or may stay on a legacy one.</summary>
        public bool AllowsHeight(int mm, bool legacy = false) =>
            HeightsFromVehicle || Array.IndexOf(HeightsMm, mm) >= 0 || (legacy && Array.IndexOf(LegacyHeightsMm, mm) >= 0);

        /// <summary>
        /// The height a new platform starts at (heights decision): the allowed height nearest the floors of the vehicles
        /// already using its track (their median), else the first listed. With heights from the vehicle, the median
        /// floor itself (0 when no vehicle is known).
        /// </summary>
        public int DefaultHeight(IReadOnlyList<int> vehicleFloorsMm = null)
        {
            int floor = 0;
            if (vehicleFloorsMm != null && vehicleFloorsMm.Count > 0)
            {
                List<int> sorted = vehicleFloorsMm.OrderBy(f => f).ToList();
                floor = sorted[(sorted.Count - 1) / 2];
            }

            if (HeightsFromVehicle) return floor;
            if (HeightsMm.Length == 0) return floor;
            if (floor <= 0) return HeightsMm[0];
            int best = HeightsMm[0];
            foreach (int h in HeightsMm)
            {
                if (Math.Abs(h - floor) < Math.Abs(best - floor)) best = h;
            }

            return best;
        }
    }

    /// <summary>Level boarding (heights decision, second audit X9, X14, V5): the step and gap that still count as step-free, and assisted boarding.</summary>
    public sealed class StepFreeRules
    {
        /// <summary>Most step between platform and floor, up or down, mm (EU 50, USA 16, Japan 30).</summary>
        public int VerticalMm = 50;
        /// <summary>Most gap across, mm (EU 75, USA 76, Japan 70); met on straight platforms built at the kind's edge offset.</summary>
        public int HorizontalMm = 75;
        /// <summary>Added to <see cref="VerticalMm"/> for legacy and imported platforms (USA: 38, V5).</summary>
        public int LegacyExtraMm;
        /// <summary>A platform curved tighter than this fails the gap check, m.</summary>
        public float LevelMinRadius = 1000f;
        /// <summary>The train's crew put out a ramp for assisted boarding at unstaffed stations (X9); everywhere by default (Tiago, 22 Dec 2026).</summary>
        public bool OnboardAssist = true;
        /// <summary>Seconds each assisted boarding adds at its door (X14).</summary>
        public float AssistSeconds = 60f;
        /// <summary>
        /// Share of travellers who need step-free access and use only step-free routes (#1391, B2: a fixed share by
        /// region; numbers research §3: about 5 % of trips are by disabled people in London, about 1 % of people use a
        /// wheelchair).
        /// </summary>
        public float Share = 0.05f;
        /// <summary>Share of the other travellers with luggage or a pram (#1520), who take stairs slower and stand on escalators (estimate).</summary>
        public float LuggageShare = 0.08f;
        /// <summary>How many times as long they take to climb stairs (estimate).</summary>
        public float LuggageStairs = 2f;

        public StepFreeRules Clone() => (StepFreeRules)MemberwiseClone();

        /// <summary>The step |platform − floor| that still counts as level, mm.</summary>
        public Limit StepLimit(bool legacy = false)
        {
            float mm = VerticalMm + (legacy ? LegacyExtraMm : 0);
            return Limit.AtMost(mm, mm);
        }
    }

    /// <summary>People's level crossings at stations (width research, numbers research §5): where they are allowed and how long they warn.</summary>
    public sealed class FootCrossingRules
    {
        /// <summary>Refused on track used faster than this, km/h (EBO §13: 160).</summary>
        public float MaxSpeedKmh = 160f;
        /// <summary>Shortest warning with lights and sound, s (Australia and Japan: 20).</summary>
        public float WarningMin = 20f;
        /// <summary>Warn below this warning time, s (Japan prefers 30); never less than the limit.</summary>
        public float PreferredWarning = 20f;
        /// <summary>Shortest warning with gates, s (Australia: 25).</summary>
        public float WarningMinGates = 25f;
        /// <summary>Walking speed the warning time is worked out at, m/s, and at a step-free station.</summary>
        public float WalkSpeed = 1.0f;
        public float WalkSpeedStepFree = 0.8f;
        /// <summary>Added to the walking time, s.</summary>
        public float Margin = 2f;

        public FootCrossingRules Clone() => (FootCrossingRules)MemberwiseClone();

        /// <summary>The warning a crossing of <paramref name="lengthMetres"/> needs: at least the minimum, and never less than the time to walk across plus the margin.</summary>
        public Limit WarningLimit(float lengthMetres, bool stepFree = false, bool gates = false)
        {
            float speed = Math.Max(0.1f, stepFree ? WalkSpeedStepFree : WalkSpeed);
            float hard = Math.Max(gates ? WarningMinGates : WarningMin, lengthMetres / speed + Margin);
            return Limit.AtLeast(Math.Max(PreferredWarning, hard), hard);
        }
    }

    /// <summary>Ramps on the access routes and at platform ends (width research §7.1, numbers research §4.2).</summary>
    public sealed class RampRules
    {
        /// <summary>Steepest access ramp (1:12) and the gradient that warns above (1:20).</summary>
        public float MaxGrade = 1f / 12f;
        public float PreferredMaxGrade = 0.05f;
        /// <summary>Steepest ramp at a platform end (UK: 1:8).</summary>
        public float EndMaxGrade = 0.125f;
        /// <summary>A landing at least every so many metres of ramp, and its length.</summary>
        public float LandingEvery = 10f;
        public float LandingLength = 1.5f;

        public RampRules Clone() => (RampRules)MemberwiseClone();

        public Limit GradeLimit() => Limit.AtMost(PreferredMaxGrade, MaxGrade);

        public Limit EndGradeLimit() => Limit.AtMost(EndMaxGrade, EndMaxGrade);

        /// <summary>Horizontal length of a ramp climbing <paramref name="rise"/> m at its steepest allowed grade, landings included.</summary>
        public float Length(float rise)
        {
            if (rise <= 0f) return 0f;
            float run = rise / Math.Max(0.001f, MaxGrade);
            int landings = LandingEvery > 0f ? (int)Math.Ceiling(run / LandingEvery) - 1 : 0;
            return run + Math.Max(0, landings) * LandingLength;
        }
    }

    /// <summary>
    /// Stairs, escalators, footbridges and underpasses (decided on #1346): the stair length from the rise, plus 2.5 m
    /// free at each end; the rise to a footbridge from the track's clearance, the drop to an underpass from its headroom.
    /// </summary>
    public sealed class StairRules
    {
        public float StepRise = 0.15f;
        public float StepGoing = 0.30f;
        public int StepsPerFlight = 16;
        public float LandingLength = 1.6f;
        /// <summary>Free at each end of a stair, escalator or lift, along the platform.</summary>
        public float EndClear = 2.5f;
        /// <summary>A footbridge deck's depth under its walking surface.</summary>
        public float DeckDepth = 0.9f;
        /// <summary>An underpass's headroom and the slab and track bed over it.</summary>
        public float UnderpassHeadroom = 2.5f;
        public float UnderpassSlab = 1.3f;
        /// <summary>Escalator length between supports = fixed + per metre of rise × rise (KONE TransitMaster, 30°).</summary>
        public float EscalatorFixed = 7.11f;
        public float EscalatorPerRise = 1.7321f;

        public StairRules Clone() => (StairRules)MemberwiseClone();

        public int Steps(float rise) => rise <= 0f ? 0 : (int)Math.Ceiling(rise / Math.Max(0.05f, StepRise) - 1e-4);

        /// <summary>Horizontal run of a stair climbing <paramref name="rise"/> m: the goings and the landings between flights.</summary>
        public float Run(float rise)
        {
            int steps = Steps(rise);
            if (steps == 0) return 0f;
            int flights = (int)Math.Ceiling(steps / (double)Math.Max(1, StepsPerFlight));
            return (steps - 1) * StepGoing + (flights - 1) * LandingLength;
        }

        /// <summary>Length a stair takes along the platform: its run plus the free length at each end.</summary>
        public float Length(float rise) => rise <= 0f ? 0f : Run(rise) + 2f * EndClear;

        /// <summary>Length an escalator takes along the platform, ends included.</summary>
        public float EscalatorLength(float rise) => rise <= 0f ? 0f : EscalatorFixed + EscalatorPerRise * rise + 2f * EndClear;

        /// <summary>Rise from a platform to a footbridge over track that needs <paramref name="clearance"/> m above the rails.</summary>
        public float FootbridgeRise(float clearance, float platformHeight) => Math.Max(0f, clearance + DeckDepth - platformHeight);

        /// <summary>Drop from a platform to an underpass under its track.</summary>
        public float UnderpassDrop(float platformHeight) => UnderpassHeadroom + UnderpassSlab + platformHeight;
    }

    /// <summary>
    /// What carries a platform drawn beside track on a structure or in the ground (#1398, A12): on tunnel track a
    /// cut-and-cover box while the rails lie no deeper than <see cref="CavernBelow"/> below the ground, a mined cavern
    /// deeper; beside track in a cutting the slope is cut back for it, up to <see cref="MaxCut"/> of ground above the
    /// rails. The <c>platforms.structures</c> table; prices in <c>station_part_costs</c>.
    /// </summary>
    public sealed class StructureRules
    {
        /// <summary>Rails deeper than this below the ground, m, get a mined cavern instead of a cut-and-cover box (estimate: boxes are dug to about 30 m).</summary>
        public float CavernBelow = 30f;
        /// <summary>The most ground above the rails a platform's back may cut into, m; deeper is refused (estimate).</summary>
        public float MaxCut = 20f;

        public StructureRules Clone() => (StructureRules)MemberwiseClone();
    }

    /// <summary>Waiting space on a platform (A14, Network Rail and London Underground bands).</summary>
    public sealed class CrowdingRules
    {
        /// <summary>m² a person at and above which crowding has no effect.</summary>
        public float Comfortable = 0.93f;
        /// <summary>m² a person below which boarding is slower and a warning shows.</summary>
        public float Slow = 0.45f;
        /// <summary>m² a person below which nobody more goes onto the platform.</summary>
        public float Full = 0.28f;
        /// <summary>Share of the waiting people on the busiest part of the platform, and that part's share of its length (near the stairs).</summary>
        public float BusyShare = 0.35f;
        public float BusyLength = 0.25f;
        /// <summary>Seconds added to each boarding in the slower and in the crowded band (numbers research §1.3, estimates).</summary>
        public float SlowerExtraSeconds = 0.25f;
        public float CrowdedExtraSeconds = 0.5f;

        public CrowdingRules Clone() => (CrowdingRules)MemberwiseClone();

        public CrowdingBand Band(float squareMetresPerPerson)
        {
            if (squareMetresPerPerson >= Comfortable) return CrowdingBand.Comfortable;
            if (squareMetresPerPerson >= Slow) return CrowdingBand.Slower;
            return squareMetresPerPerson >= Full ? CrowdingBand.Crowded : CrowdingBand.Full;
        }

        public float ExtraBoardingSeconds(CrowdingBand band) => band switch
        {
            CrowdingBand.Slower => SlowerExtraSeconds,
            CrowdingBand.Crowded or CrowdingBand.Full => CrowdedExtraSeconds,
            _ => 0f,
        };

        /// <summary>
        /// m² a person on the busiest part of a platform of <paramref name="area"/> m² with <paramref name="people"/>
        /// waiting: <see cref="BusyShare"/> of them on <see cref="BusyLength"/> of it.
        /// </summary>
        public float BusiestSpace(float area, float people)
        {
            if (people <= 0f) return float.PositiveInfinity;
            return area * BusyLength / Math.Max(1e-6f, people * BusyShare);
        }
    }

    /// <summary>Street stops (gap review C3, C4, C8, C9, C10): crossings to islands, ramps, berths, medians.</summary>
    public sealed class StreetStopRules
    {
        /// <summary>A signalled junction this close to an island stop gives its crossing; else the tool adds one between junctions (C3), m.</summary>
        public float JunctionCrossingDistance = 30f;
        /// <summary>Longest a pedestrian waits for green at an island crossing, s (C3).</summary>
        public float PedestrianMaxWait = 60f;
        /// <summary>Walking speed for the crossing's clearance time, m/s (C3: 1.0 to 1.2 by region).</summary>
        public float ClearanceWalkSpeed = 1.2f;
        /// <summary>Shortest pedestrian green at an island's new signalled crossing before its clearance, s (#1402; the research: 5–7 s, Munich 10 s).</summary>
        public float PedestrianMinGreen = 7f;
        /// <summary>Plain zebras without lights to island stops: only where the region allows, or on roads this slow, km/h (C4).</summary>
        public bool Zebras;
        public float ZebraMaxSpeedKmh = 30f;
        /// <summary>Footway left clear beside a kerbside ramp, m (C9).</summary>
        public float ClearFootway = 1.5f;
        /// <summary>A median used from both sides is at least this wide, m (C10, Japan).</summary>
        public float MedianMinWidth = 2.0f;
        /// <summary>Gap between vehicles in the berths of a stop, m (C8: stop length ÷ (longest vehicle + gap)).</summary>
        public float BerthGap = 3f;
        /// <summary>A drawn street stop keeps this far from a junction's stop line, every layout, m (C7, #1403: Tiago, 23 Dec 2026, 15 m; regions override).</summary>
        public float StopLineDistance = 15f;
        /// <summary>The width of a kerbside stop's ramp up to its raised kerb, beside which <see cref="ClearFootway"/> stays clear, m (C9, #1403).</summary>
        public float RampWidth = 1.5f;
        /// <summary>How fast cars and buses drive over the road raised to a kerbside tram stop's platform, as over a speed table, km/h (C1, #1562; an estimate).</summary>
        public float RaisedRoadSpeedKmh = 30f;

        public StreetStopRules Clone() => (StreetStopRules)MemberwiseClone();

        /// <summary>How many vehicles of <paramref name="vehicleLength"/> m a stop of <paramref name="stopLength"/> m berths at once (at least one).</summary>
        public int Berths(float stopLength, float vehicleLength) =>
            Math.Max(1, (int)Math.Floor((stopLength + BerthGap) / Math.Max(0.1f, vehicleLength + BerthGap)));
    }

    /// <summary>
    /// The limits of drawn platforms and their parts (#1384), from the ruleset's <c>platforms</c> table (docs/RULESETS.md
    /// "Platforms"); <see cref="Default"/> holds the general values for every kind. A ruleset's <c>regions</c> override
    /// single fields for their countries, a region may inherit another (<c>spain</c> inherits <c>eu</c>), and the game
    /// takes the region of <see cref="GameSetup.RailCountry"/>. Regional rules are new-build rules: callers do not
    /// apply them to existing, imported or legacy platforms.
    /// </summary>
    public sealed class PlatformRules
    {
        static PlatformRules s_Current;
        static PlatformRules s_RegionalFrom;
        static PlatformRules s_Regional;
        static string s_RegionalCountry;

        /// <summary>The rules of the game in progress, as the region of the game's country builds; never null.</summary>
        public static PlatformRules Current
        {
            get
            {
                PlatformRules rules = s_Current ??= Default();
                string country = GameSetup.Current?.RailCountry ?? string.Empty;
                if (country.Length == 0 || rules.m_Regions.Count == 0) return rules;
                if (!ReferenceEquals(s_RegionalFrom, rules) || !string.Equals(s_RegionalCountry, country, StringComparison.Ordinal))
                {
                    s_Regional = rules.ForCountry(country);
                    s_RegionalFrom = rules;
                    s_RegionalCountry = country;
                }

                return s_Regional;
            }
            set => s_Current = value;
        }

        readonly PlatformKindRules[] m_Kinds = new PlatformKindRules[PlatformKinds.All.Length];
        List<PlatformRegion> m_Regions = new List<PlatformRegion>();

        /// <summary>The region these rules were built for (<see cref="ForCountry"/>), or empty.</summary>
        public string Region { get; private set; } = string.Empty;

        /// <summary>Danger zone by passing speed, passenger-only lines and lines with freight: (up to km/h, metres), ascending; above the last, the last.</summary>
        public (float upToKmh, float metres)[] DangerZone = { (float.PositiveInfinity, 0.6f) };
        public (float upToKmh, float metres)[] DangerZoneMixed = { (float.PositiveInfinity, 0.6f) };
        /// <summary>The EU formula's walkway (two 0.8 m freeways) and the narrowest walkway at the ends.</summary>
        public float Walkway = 1.6f;
        public float EndWalkway = 0.9f;
        /// <summary>A platform drawn this close to another joins its station (A2), m.</summary>
        public float MergeDistance = 50f;

        public StepFreeRules StepFree = new StepFreeRules();
        public FootCrossingRules FootCrossing = new FootCrossingRules();
        public RampRules Ramp = new RampRules();
        public StairRules Stairs = new StairRules();
        public CrowdingRules Crowding = new CrowdingRules();
        public StreetStopRules StreetStops = new StreetStopRules();
        /// <summary>What carries a platform on a viaduct, in a tunnel or in a cutting (#1398).</summary>
        public StructureRules Structures = new StructureRules();
        /// <summary>Each mode's default fare check and the evasion under each (#1549, <c>platforms.fares</c>).</summary>
        public FareCheckRules Fares = new FareCheckRules();

        public IReadOnlyList<PlatformRegion> Regions => m_Regions;

        public PlatformKindRules Kind(PlatformKind kind) => m_Kinds[(int)kind];

        /// <summary>The danger zone beside track used at <paramref name="speedKmh"/>, m.</summary>
        public float DangerZoneAt(float speedKmh, bool mixedTraffic = false)
        {
            (float upToKmh, float metres)[] table = mixedTraffic ? DangerZoneMixed : DangerZone;
            if (table.Length == 0) return 0f;
            foreach ((float upTo, float metres) in table)
            {
                if (speedKmh <= upTo) return metres;
            }

            return table[table.Length - 1].metres;
        }

        /// <summary>
        /// How wide a platform of a kind must be, beside track used at <paramref name="speedKmh"/>: for an EU-formula kind
        /// danger zone + walkway (two danger zones on an island) as the limit, else the kind's table; the preferred width warns.
        /// </summary>
        public Limit WidthLimit(PlatformKind kind, bool island, float speedKmh = 0f, bool mixedTraffic = false)
        {
            PlatformKindRules k = Kind(kind);
            float preferred = island ? k.IslandPreferredWidth : k.SidePreferredWidth;
            float hard = island ? k.IslandMinWidth : k.SideMinWidth;
            if (k.EuFormula) hard = (island ? 2f : 1f) * DangerZoneAt(speedKmh, mixedTraffic) + Walkway;
            return Limit.AtLeast(preferred, hard);
        }

        /// <summary>The narrowest a platform's tapered end may be.</summary>
        public float EndWidth(PlatformKind kind, bool island, float speedKmh = 0f, bool mixedTraffic = false)
        {
            PlatformKindRules k = Kind(kind);
            if (k.EuFormula) return (island ? 2f : 1f) * DangerZoneAt(speedKmh, mixedTraffic) + EndWalkway;
            return island ? k.IslandEndWidth : k.SideEndWidth;
        }

        /// <summary>From the edge to an obstacle of a class, m (A10): beside a screen door the kind's screen-door clear width.</summary>
        public float ClearWidth(PlatformKind kind, ObstacleClass obstacle, float speedKmh = 0f, bool mixedTraffic = false, bool screenDoors = false)
        {
            if (obstacle == ObstacleClass.None) return 0f;
            PlatformKindRules k = Kind(kind);
            float clear = obstacle == ObstacleClass.Large ? k.ClearLarge : k.ClearSmall;
            if (screenDoors) return Math.Min(clear, k.PsdClearWidth > 0f ? k.PsdClearWidth : clear);
            return k.ClearFromDangerZone ? clear + DangerZoneAt(speedKmh, mixedTraffic) : clear;
        }

        /// <summary>
        /// Whether people may cross a kind's track on the level where it is used at <paramref name="speedKmh"/>: refused on
        /// the kinds that forbid it and above the region's speed (#1346: forbidden above 160 km/h).
        /// </summary>
        public Judgement JudgeFootCrossing(PlatformKind kind, float speedKmh)
        {
            if (!Kind(kind).FootCrossings) return new Judgement(LimitVerdict.Refuse, NoFootCrossings, speedKmh, 0f);
            return Limit.AtMost(FootCrossing.MaxSpeedKmh, FootCrossing.MaxSpeedKmh).Judge(speedKmh, Limit.PastPreferred, TooFastForFootCrossing);
        }

        public static readonly string NoFootCrossings = Localization.Translations.Mark("People may not cross this kind of track on the level");
        public static readonly string TooFastForFootCrossing = Localization.Translations.Mark("Trains pass too fast for people to cross on the level");

        // ---- defaults ---------------------------------------------------------

        /// <summary>
        /// The general limits for every kind, from the #1346 research: the table in the issue body for curve and grade,
        /// the width table with the decided clear widths (2 m and 1 m), the heights proposal for allowed heights, and
        /// the EU formula with a 0.6 m danger zone for main line, commuter and high speed, as outside the EU.
        /// </summary>
        public static PlatformRules Default()
        {
            var r = new PlatformRules();
            int[] busHeights = { 180, 160, 220, 125 };
            r.Set(PlatformKind.Bus, new PlatformKindRules
            {
                Straight = StraightRule.Preferred, MinRadius = 60f, PreferredMaxGrade = 0.03f, MaxGrade = 0.08f, ParkingMaxGrade = 0.08f,
                SideMinWidth = 2f, SidePreferredWidth = 3f, IslandMinWidth = 2f, IslandPreferredWidth = 3f, SideEndWidth = 1.5f, IslandEndWidth = 1.5f,
                PsdClearWidth = 1f, HeightsMm = busHeights, Boarding = BoardingKind.Ramp, RampMinKerbMm = 100,
            });
            r.Set(PlatformKind.ArticulatedBus, With(r.Kind(PlatformKind.Bus), k => k.MinRadius = 80f));
            r.Set(PlatformKind.Coach, With(r.Kind(PlatformKind.Bus), k =>
            {
                k.HeightsMm = new[] { 150 };
                k.Boarding = BoardingKind.Lift;
                k.RampMinKerbMm = 0;
            }));
            r.Set(PlatformKind.Brt, new PlatformKindRules
            {
                PreferredMinRadius = 120f, MinRadius = 80f, PreferredMaxGrade = 0.02f, MaxGrade = 0.06f, ParkingMaxGrade = 0.005f,
                SideMinWidth = 2f, SidePreferredWidth = 3f, IslandMinWidth = 3f, IslandPreferredWidth = 5f, SideEndWidth = 1.5f, IslandEndWidth = 2f,
                PsdMinRadius = 120f, PsdClearWidth = 1.2f, HeightsMm = new[] { 350, 900 },
            });
            r.Set(PlatformKind.Tram, new PlatformKindRules
            {
                Straight = StraightRule.Preferred, MinRadius = 80f, PreferredMaxGrade = 0.03f, MaxGrade = 0.08f, ParkingMaxGrade = 0.003f, MaxCantMm = 50,
                SideMinWidth = 2f, SidePreferredWidth = 3f, IslandMinWidth = 3f, IslandPreferredWidth = 4.8f, SideEndWidth = 1.5f, IslandEndWidth = 2f,
                PsdMinRadius = 300f, PsdClearWidth = 1.2f, HeightsMm = new[] { 300, 250, 350, 200 }, BoxDepth = 11f, BoxExtraWidth = 6f,
            });
            r.Set(PlatformKind.GuidedTram, r.Kind(PlatformKind.Tram).Clone());
            r.Set(PlatformKind.LightRail, new PlatformKindRules
            {
                PreferredMinRadius = 600f, MinRadius = 100f, PreferredMaxGrade = 0.02f, MaxGrade = 0.06f, ParkingMaxGrade = 0.003f, MaxCantMm = 50,
                SideMinWidth = 3f, SidePreferredWidth = 4.3f, IslandMinWidth = 5f, IslandPreferredWidth = 5.5f, SideEndWidth = 1.5f, IslandEndWidth = 2f,
                PsdMinRadius = 600f, PsdClearWidth = 1.2f, HeightsMm = new[] { 300, 350, 900 }, BoxDepth = 11f, BoxExtraWidth = 6f,
            });
            r.Set(PlatformKind.Metro, new PlatformKindRules
            {
                PreferredMinRadius = 600f, MinRadius = 130f, PreferredMaxGrade = 0.002f, MaxGrade = 0.04f, ParkingMaxGrade = 0.003f, MaxCantMm = 110,
                SideMinWidth = 2f, SidePreferredWidth = 3f, IslandMinWidth = 3f, IslandPreferredWidth = 6f, SideEndWidth = 1.5f, IslandEndWidth = 2f,
                PsdMinRadius = 1000f, PsdClearWidth = 1.2f, HeightsMm = new[] { 1100, 1050, 1080, 960, 1135 }, FootCrossings = false,
                BoxDepth = 12f, BoxExtraWidth = 6f,
            });
            r.Set(PlatformKind.Commuter, new PlatformKindRules
            {
                PreferredMinRadius = 500f, MinRadius = 160f, PreferredMaxGrade = 0.01f, MaxGrade = 0.04f, ParkingMaxGrade = 0.0025f, MaxCantMm = 110,
                SideMinWidth = 2f, SidePreferredWidth = 3f, IslandMinWidth = 3f, IslandPreferredWidth = 6f, SideEndWidth = 1.5f, IslandEndWidth = 2f, EuFormula = true,
                PsdMinRadius = 1000f, PsdClearWidth = 1.2f, HeightsMm = new[] { 760, 550, 1100, 920, 960 }, BoxDepth = 14f, BoxExtraWidth = 7.5f,
            });
            r.Set(PlatformKind.Heavy, With(r.Kind(PlatformKind.Commuter), k => k.HeightsMm = new[] { 760, 550, 915, 1100, 1250 }));
            r.Set(PlatformKind.HighSpeed, new PlatformKindRules
            {
                PreferredMinRadius = 1000f, MinRadius = 300f, PreferredMaxGrade = 0.003f, MaxGrade = 0.01f, ParkingMaxGrade = 0.0025f, MaxCantMm = 110,
                SideMinWidth = 3f, SidePreferredWidth = 5f, IslandMinWidth = 6f, IslandPreferredWidth = 9f, SideEndWidth = 2f, IslandEndWidth = 3f, EuFormula = true,
                PsdMinRadius = 1000f, PsdClearWidth = 1.5f, HeightsMm = new[] { 760, 550, 1250 }, FootCrossings = false,
                BoxDepth = 15f, BoxExtraWidth = 8f,
            });
            r.Set(PlatformKind.NarrowGauge, new PlatformKindRules
            {
                PreferredMinRadius = 300f, MinRadius = 100f, PreferredMaxGrade = 0.01f, MaxGrade = 0.04f, ParkingMaxGrade = 0.0025f, MaxCantMm = 100,
                SideMinWidth = 2f, SidePreferredWidth = 2.5f, IslandMinWidth = 3f, IslandPreferredWidth = 4f, SideEndWidth = 1.5f, IslandEndWidth = 2f,
                PsdMinRadius = 600f, PsdClearWidth = 1.2f, HeightsMm = new[] { 350, 550, 200 },
            });
            r.Set(PlatformKind.Rack, new PlatformKindRules
            {
                PreferredMinRadius = 300f, MinRadius = 80f, FollowLineGrade = true, MaxCantMm = 100,
                SideMinWidth = 1.5f, SidePreferredWidth = 2.5f, IslandMinWidth = 3f, IslandPreferredWidth = 4f, SideEndWidth = 0.9f, IslandEndWidth = 1.5f,
                PsdClearWidth = 1.2f, HeightsMm = new[] { 350, 550 },
            });
            r.Set(PlatformKind.Funicular, new PlatformKindRules
            {
                FollowLineRadius = true, FollowLineGrade = true,
                SideMinWidth = 1.5f, SidePreferredWidth = 2.5f, IslandMinWidth = 3f, IslandPreferredWidth = 4f, SideEndWidth = 0.9f, IslandEndWidth = 1.5f,
                PsdClearWidth = 1.2f, HeightsFromVehicle = true,
            });
            r.Set(PlatformKind.Monorail, new PlatformKindRules
            {
                PreferredMinRadius = 400f, MinRadius = 300f, PreferredMaxGrade = 0.005f, MaxGrade = 0.01f, ParkingMaxGrade = 0.005f,
                SideMinWidth = 2f, SidePreferredWidth = 3f, IslandMinWidth = 3f, IslandPreferredWidth = 6f, SideEndWidth = 1.5f, IslandEndWidth = 2f,
                PsdMinRadius = 400f, PsdClearWidth = 1.2f, HeightsFromVehicle = true, FootCrossings = false,
            });
            // One set for every maglev, the stricter values (decided): 400 m and level; 3.4° of cant is about 89 mm on a 1.5 m base.
            r.Set(PlatformKind.Maglev, new PlatformKindRules
            {
                PreferredMinRadius = 1000f, MinRadius = 400f, MaxCantMm = 89,
                SideMinWidth = 3f, SidePreferredWidth = 5f, IslandMinWidth = 6f, IslandPreferredWidth = 9f, SideEndWidth = 2f, IslandEndWidth = 3f,
                PsdMinRadius = 1000f, PsdClearWidth = 1.5f, HeightsFromVehicle = true, FootCrossings = false,
                BoxDepth = 14f, BoxExtraWidth = 8f,
            });
            // No rule anywhere: copied from high-speed maglev (estimates).
            r.Set(PlatformKind.VacuumTube, new PlatformKindRules
            {
                PreferredMinRadius = 1000f, MinRadius = 400f, PreferredMaxGrade = 0.003f, MaxGrade = 0.005f, ParkingMaxGrade = 0.003f, MaxCantMm = 89,
                SideMinWidth = 3f, SidePreferredWidth = 5f, IslandMinWidth = 6f, IslandPreferredWidth = 9f, SideEndWidth = 2f, IslandEndWidth = 3f, ClearSmall = 1.5f,
                PsdMinRadius = 1000f, PsdClearWidth = 1.5f, HeightsFromVehicle = true, FootCrossings = false,
                BoxDepth = 14f, BoxExtraWidth = 8f,
            });
            return r;
        }

        static PlatformKindRules With(PlatformKindRules from, Action<PlatformKindRules> change)
        {
            PlatformKindRules k = from.Clone();
            change(k);
            return k;
        }

        void Set(PlatformKind kind, PlatformKindRules rules) => m_Kinds[(int)kind] = rules;

        public PlatformRules Clone()
        {
            var c = new PlatformRules
            {
                Region = Region,
                DangerZone = ((float, float)[])DangerZone.Clone(),
                DangerZoneMixed = ((float, float)[])DangerZoneMixed.Clone(),
                Walkway = Walkway,
                EndWalkway = EndWalkway,
                MergeDistance = MergeDistance,
                StepFree = StepFree.Clone(),
                FootCrossing = FootCrossing.Clone(),
                Ramp = Ramp.Clone(),
                Stairs = Stairs.Clone(),
                Crowding = Crowding.Clone(),
                StreetStops = StreetStops.Clone(),
                Structures = Structures.Clone(),
                Fares = Fares.Clone(),
                m_Regions = new List<PlatformRegion>(m_Regions),
            };
            for (int i = 0; i < m_Kinds.Length; i++) c.m_Kinds[i] = m_Kinds[i].Clone();
            return c;
        }

        // ---- regions ----------------------------------------------------------

        /// <summary>
        /// Sets the regions. Each region's <c>inherits</c> must name another region, without a loop, and each country may
        /// be in one region only; throws <see cref="ArgumentException"/> otherwise.
        /// </summary>
        public void SetRegions(IEnumerable<PlatformRegion> regions)
        {
            var list = regions.ToList();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var countries = new HashSet<string>(StringComparer.Ordinal);
            foreach (PlatformRegion r in list)
            {
                if (!keys.Add(r.Key)) throw new ArgumentException($"region '{r.Key}' is named twice");
                foreach (string c in r.Countries)
                {
                    if (!countries.Add(c)) throw new ArgumentException($"country '{c}' is in two platform regions");
                }
            }

            foreach (PlatformRegion r in list)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal) { r.Key };
                for (string parent = r.Inherits; !string.IsNullOrEmpty(parent);)
                {
                    PlatformRegion p = list.Find(x => x.Key == parent) ?? throw new ArgumentException($"region '{r.Key}' inherits '{parent}', which is not a region");
                    if (!seen.Add(p.Key)) throw new ArgumentException($"region '{r.Key}' inherits itself through '{parent}'");
                    parent = p.Inherits;
                }
            }

            m_Regions = list;
        }

        /// <summary>The region a country is in, or null.</summary>
        public PlatformRegion RegionOf(string country)
        {
            string c = Rail.RailRules.CleanCountry(country);
            if (c.Length == 0) return null;
            foreach (PlatformRegion r in m_Regions)
            {
                if (Array.IndexOf(r.Countries, c) >= 0) return r;
            }

            return null;
        }

        /// <summary>The rules as a country's region builds: its ancestors' fields first, then its own; these rules when the country has no region.</summary>
        public PlatformRules ForCountry(string country) => ForRegion(RegionOf(country)?.Key);

        /// <summary>The rules as a named region builds (null or unknown: these rules).</summary>
        public PlatformRules ForRegion(string key)
        {
            PlatformRegion region = string.IsNullOrEmpty(key) ? null : m_Regions.Find(x => x.Key == key);
            if (region == null) return this;
            var chain = new List<PlatformRegion>();
            for (PlatformRegion r = region; r != null; r = string.IsNullOrEmpty(r.Inherits) ? null : m_Regions.Find(x => x.Key == r.Inherits))
            {
                chain.Insert(0, r);
            }

            PlatformRules result = Clone();
            foreach (PlatformRegion r in chain)
            {
                foreach (RuleEdit edit in r.Edits) edit.Apply(result);
            }

            result.Region = region.Key;
            return result;
        }

        // ---- fields, for the ruleset reader and region edits ----------------------

        /// <summary>Every field of a kind's entry (<c>platforms.metro.min_radius</c>).</summary>
        public static IReadOnlyList<RuleField> KindFields => s_KindFields;

        /// <summary>
        /// Every field outside the kinds, by section: "" for the table's own (<c>platforms.merge_distance</c>), and
        /// <c>step_free</c>, <c>foot_crossing</c>, <c>ramp</c>, <c>stairs</c>, <c>crowding</c>, <c>street_stops</c>, <c>structures</c>.
        /// </summary>
        public static IReadOnlyDictionary<string, IReadOnlyList<RuleField>> SectionFields => s_SectionFields;

        public static RuleField KindField(string key) => s_KindFields.FirstOrDefault(f => f.Key == key);

        public static RuleField SectionField(string section, string key) =>
            s_SectionFields.TryGetValue(section ?? string.Empty, out IReadOnlyList<RuleField> fields) ? fields.FirstOrDefault(f => f.Key == key) : null;

        static readonly string[] s_StraightWords = { "no", "preferred", "required" };
        static readonly string[] s_BoardingWords = { "level", "ramp", "lift" };

        static readonly RuleField[] s_KindFields =
        {
            RuleField.Word("straight", s_StraightWords, (k, v) => k.Straight = (StraightRule)Array.IndexOf(s_StraightWords, v.Word)),
            RuleField.Number("preferred_min_radius", 0, 100_000, (k, v) => k.PreferredMinRadius = (float)v.Number),
            RuleField.Number("min_radius", 0, 100_000, (k, v) => k.MinRadius = (float)v.Number),
            RuleField.Number("short_car_length", 0, 100, (k, v) => k.ShortCarLength = (float)v.Number),
            RuleField.Number("short_car_min_radius", 0, 100_000, (k, v) => k.ShortCarMinRadius = (float)v.Number),
            RuleField.Flag("follow_line_radius", (k, v) => k.FollowLineRadius = v.Flag),
            RuleField.Flag("follow_line_grade", (k, v) => k.FollowLineGrade = v.Flag),
            RuleField.Flag("follow_street", (k, v) => k.FollowStreet = v.Flag),
            RuleField.Number("preferred_max_grade", 0, 0.5, (k, v) => k.PreferredMaxGrade = (float)v.Number),
            RuleField.Number("max_grade", 0, 0.5, (k, v) => k.MaxGrade = (float)v.Number),
            RuleField.Number("parking_max_grade", 0, 0.5, (k, v) => k.ParkingMaxGrade = (float)v.Number),
            RuleField.Number("max_cant", 0, 300, (k, v) => k.MaxCantMm = (int)Math.Round(v.Number), whole: true),
            RuleField.Number("min_width_side", 0, 30, (k, v) => k.SideMinWidth = (float)v.Number),
            RuleField.Number("preferred_width_side", 0, 30, (k, v) => k.SidePreferredWidth = (float)v.Number),
            RuleField.Number("min_width_island", 0, 50, (k, v) => k.IslandMinWidth = (float)v.Number),
            RuleField.Number("preferred_width_island", 0, 50, (k, v) => k.IslandPreferredWidth = (float)v.Number),
            RuleField.Number("end_width_side", 0, 30, (k, v) => k.SideEndWidth = (float)v.Number),
            RuleField.Number("end_width_island", 0, 50, (k, v) => k.IslandEndWidth = (float)v.Number),
            RuleField.Flag("eu_formula", (k, v) => k.EuFormula = v.Flag),
            RuleField.Number("clear_large", 0, 10, (k, v) => k.ClearLarge = (float)v.Number),
            RuleField.Number("clear_small", 0, 10, (k, v) => k.ClearSmall = (float)v.Number),
            RuleField.Flag("clear_from_danger_zone", (k, v) => k.ClearFromDangerZone = v.Flag),
            RuleField.Number("psd_radius", 0, 100_000, (k, v) => k.PsdMinRadius = (float)v.Number),
            RuleField.Number("psd_clear_width", 0, 10, (k, v) => k.PsdClearWidth = (float)v.Number),
            RuleField.Number("psd_dwell", 0, 60, (k, v) => k.PsdDwellSeconds = (float)v.Number),
            RuleField.Heights("heights", (k, v) =>
            {
                k.HeightsFromVehicle = v.Word == "vehicle";
                k.HeightsMm = k.HeightsFromVehicle ? Array.Empty<int>() : (int[])v.Ints.Clone();
            }),
            RuleField.Millimetres("legacy_heights", (k, v) => k.LegacyHeightsMm = (int[])v.Ints.Clone()),
            RuleField.Word("boarding", s_BoardingWords, (k, v) => k.Boarding = (BoardingKind)Array.IndexOf(s_BoardingWords, v.Word)),
            RuleField.Number("ramp_min_kerb", 0, 2000, (k, v) => k.RampMinKerbMm = (int)Math.Round(v.Number), whole: true),
            RuleField.Flag("foot_crossings", (k, v) => k.FootCrossings = v.Flag),
            RuleField.Number("box_depth", 3, 60, (k, v) => k.BoxDepth = (float)v.Number),
            RuleField.Number("box_extra_width", 0, 60, (k, v) => k.BoxExtraWidth = (float)v.Number),
        };

        /// <summary>The <c>fares</c> section (#1549): a word per mode for its default check, and the evasion shares (0 to 1).</summary>
        static RuleField[] FareFields()
        {
            var fields = new List<RuleField>();
            foreach ((string key, TransitMode[] modes) in FareCheckRules.ModeKeys)
            {
                TransitMode[] set = modes;
                fields.Add(RuleField.SettingWord(key, FareCheckRules.Words, (r, v) =>
                {
                    foreach (TransitMode m in set) r.Fares.Set(m, FareCheckRules.CheckOfWord(v.Word));
                }));
            }

            int Bp(RuleValue v) => (int)Math.Round(v.Number * 10_000);
            fields.Add(RuleField.Setting("evasion_gates", 0, 1, (r, v) => r.Fares.EvasionGatesBp = Bp(v)));
            fields.Add(RuleField.Setting("evasion_validators", 0, 1, (r, v) => r.Fares.EvasionValidatorsBp = Bp(v)));
            fields.Add(RuleField.Setting("evasion_on_board_front", 0, 1, (r, v) => r.Fares.EvasionFrontDoorBp = Bp(v)));
            fields.Add(RuleField.Setting("evasion_on_board_all", 0, 1, (r, v) => r.Fares.EvasionAllDoorsBp = Bp(v)));
            fields.Add(RuleField.Setting("gate_seconds", 0, 60, (r, v) => r.Fares.GateSeconds = (float)v.Number));
            fields.Add(RuleField.Setting("evasion_unchecked", 0, 1, (r, v) => r.Fares.EvasionUncheckedBp = Bp(v)));
            return fields.ToArray();
        }

        static readonly IReadOnlyDictionary<string, IReadOnlyList<RuleField>> s_SectionFields = new Dictionary<string, IReadOnlyList<RuleField>>(StringComparer.Ordinal)
        {
            [string.Empty] = new[]
            {
                RuleField.SettingTable("danger_zone", 0, 10, (r, v) => r.DangerZone = v.Table),
                RuleField.SettingTable("danger_zone_mixed", 0, 10, (r, v) => r.DangerZoneMixed = v.Table),
                RuleField.Setting("walkway", 0, 10, (r, v) => r.Walkway = (float)v.Number),
                RuleField.Setting("end_walkway", 0, 10, (r, v) => r.EndWalkway = (float)v.Number),
                RuleField.Setting("merge_distance", 0, 2000, (r, v) => r.MergeDistance = (float)v.Number),
            },
            ["step_free"] = new[]
            {
                RuleField.Setting("vertical", 0, 500, (r, v) => r.StepFree.VerticalMm = (int)Math.Round(v.Number), whole: true),
                RuleField.Setting("horizontal", 0, 500, (r, v) => r.StepFree.HorizontalMm = (int)Math.Round(v.Number), whole: true),
                RuleField.Setting("legacy_extra", 0, 500, (r, v) => r.StepFree.LegacyExtraMm = (int)Math.Round(v.Number), whole: true),
                RuleField.Setting("level_min_radius", 0, 100_000, (r, v) => r.StepFree.LevelMinRadius = (float)v.Number),
                RuleField.SettingFlag("onboard_assist", (r, v) => r.StepFree.OnboardAssist = v.Flag),
                RuleField.Setting("assist_seconds", 0, 3600, (r, v) => r.StepFree.AssistSeconds = (float)v.Number),
                RuleField.Setting("share", 0, 1, (r, v) => r.StepFree.Share = (float)v.Number),
                RuleField.Setting("luggage_share", 0, 1, (r, v) => r.StepFree.LuggageShare = (float)v.Number),
                RuleField.Setting("luggage_stairs", 1, 10, (r, v) => r.StepFree.LuggageStairs = (float)v.Number),
            },
            ["foot_crossing"] = new[]
            {
                RuleField.Setting("max_speed", 0, 1000, (r, v) => r.FootCrossing.MaxSpeedKmh = (float)v.Number),
                RuleField.Setting("warning_min", 0, 600, (r, v) => r.FootCrossing.WarningMin = (float)v.Number),
                RuleField.Setting("preferred_warning", 0, 600, (r, v) => r.FootCrossing.PreferredWarning = (float)v.Number),
                RuleField.Setting("warning_min_gates", 0, 600, (r, v) => r.FootCrossing.WarningMinGates = (float)v.Number),
                RuleField.Setting("walk_speed", 0.1, 5, (r, v) => r.FootCrossing.WalkSpeed = (float)v.Number),
                RuleField.Setting("walk_speed_step_free", 0.1, 5, (r, v) => r.FootCrossing.WalkSpeedStepFree = (float)v.Number),
                RuleField.Setting("margin", 0, 600, (r, v) => r.FootCrossing.Margin = (float)v.Number),
            },
            ["ramp"] = new[]
            {
                RuleField.Setting("max_grade", 0.001, 1, (r, v) => r.Ramp.MaxGrade = (float)v.Number),
                RuleField.Setting("preferred_max_grade", 0.001, 1, (r, v) => r.Ramp.PreferredMaxGrade = (float)v.Number),
                RuleField.Setting("end_max_grade", 0.001, 1, (r, v) => r.Ramp.EndMaxGrade = (float)v.Number),
                RuleField.Setting("landing_every", 0, 1000, (r, v) => r.Ramp.LandingEvery = (float)v.Number),
                RuleField.Setting("landing_length", 0, 100, (r, v) => r.Ramp.LandingLength = (float)v.Number),
            },
            ["stairs"] = new[]
            {
                RuleField.Setting("step_rise", 0.05, 0.3, (r, v) => r.Stairs.StepRise = (float)v.Number),
                RuleField.Setting("step_going", 0.1, 1, (r, v) => r.Stairs.StepGoing = (float)v.Number),
                RuleField.Setting("steps_per_flight", 1, 100, (r, v) => r.Stairs.StepsPerFlight = (int)Math.Round(v.Number), whole: true),
                RuleField.Setting("landing_length", 0, 20, (r, v) => r.Stairs.LandingLength = (float)v.Number),
                RuleField.Setting("end_clear", 0, 20, (r, v) => r.Stairs.EndClear = (float)v.Number),
                RuleField.Setting("deck_depth", 0, 10, (r, v) => r.Stairs.DeckDepth = (float)v.Number),
                RuleField.Setting("underpass_headroom", 1, 10, (r, v) => r.Stairs.UnderpassHeadroom = (float)v.Number),
                RuleField.Setting("underpass_slab", 0, 10, (r, v) => r.Stairs.UnderpassSlab = (float)v.Number),
                RuleField.Setting("escalator_fixed", 0, 50, (r, v) => r.Stairs.EscalatorFixed = (float)v.Number),
                RuleField.Setting("escalator_per_rise", 0, 10, (r, v) => r.Stairs.EscalatorPerRise = (float)v.Number),
            },
            ["crowding"] = new[]
            {
                RuleField.Setting("comfortable", 0, 10, (r, v) => r.Crowding.Comfortable = (float)v.Number),
                RuleField.Setting("slow", 0, 10, (r, v) => r.Crowding.Slow = (float)v.Number),
                RuleField.Setting("full", 0, 10, (r, v) => r.Crowding.Full = (float)v.Number),
                RuleField.Setting("busy_share", 0, 1, (r, v) => r.Crowding.BusyShare = (float)v.Number),
                RuleField.Setting("busy_length", 0.01, 1, (r, v) => r.Crowding.BusyLength = (float)v.Number),
                RuleField.Setting("slower_extra_seconds", 0, 60, (r, v) => r.Crowding.SlowerExtraSeconds = (float)v.Number),
                RuleField.Setting("crowded_extra_seconds", 0, 60, (r, v) => r.Crowding.CrowdedExtraSeconds = (float)v.Number),
            },
            ["structures"] = new[]
            {
                RuleField.Setting("cavern_below", 0, 500, (r, v) => r.Structures.CavernBelow = (float)v.Number),
                RuleField.Setting("max_cut", 0, 200, (r, v) => r.Structures.MaxCut = (float)v.Number),
            },
            ["fares"] = FareFields(),
            ["street_stops"] = new[]
            {
                RuleField.Setting("junction_crossing_distance", 0, 1000, (r, v) => r.StreetStops.JunctionCrossingDistance = (float)v.Number),
                RuleField.Setting("pedestrian_max_wait", 0, 600, (r, v) => r.StreetStops.PedestrianMaxWait = (float)v.Number),
                RuleField.Setting("clearance_walk_speed", 0.1, 5, (r, v) => r.StreetStops.ClearanceWalkSpeed = (float)v.Number),
                RuleField.Setting("pedestrian_min_green", 0, 60, (r, v) => r.StreetStops.PedestrianMinGreen = (float)v.Number), // #1402
                RuleField.SettingFlag("zebras", (r, v) => r.StreetStops.Zebras = v.Flag),
                RuleField.Setting("zebra_max_speed", 0, 200, (r, v) => r.StreetStops.ZebraMaxSpeedKmh = (float)v.Number),
                RuleField.Setting("clear_footway", 0, 10, (r, v) => r.StreetStops.ClearFootway = (float)v.Number),
                RuleField.Setting("median_min_width", 0, 20, (r, v) => r.StreetStops.MedianMinWidth = (float)v.Number),
                RuleField.Setting("berth_gap", 0, 50, (r, v) => r.StreetStops.BerthGap = (float)v.Number),
                RuleField.Setting("stop_line_distance", 0, 200, (r, v) => r.StreetStops.StopLineDistance = (float)v.Number), // #1403
                RuleField.Setting("ramp_width", 0, 10, (r, v) => r.StreetStops.RampWidth = (float)v.Number), // #1403
                RuleField.Setting("raised_road_speed", 5, 200, (r, v) => r.StreetStops.RaisedRoadSpeedKmh = (float)v.Number), // #1562
            },
        };
    }

    /// <summary>One region of the <c>platforms</c> table: its countries, the region it inherits (or none) and the fields it changes.</summary>
    public sealed class PlatformRegion
    {
        public string Key = string.Empty;
        public string[] Countries = Array.Empty<string>();
        public string Inherits = string.Empty;
        public List<RuleEdit> Edits = new List<RuleEdit>();
    }

    /// <summary>What a ruleset field holds, for the reader.</summary>
    public enum RuleFieldType : byte
    {
        Number,
        Flag,
        Word,
        /// <summary>A list of whole millimetres.</summary>
        Millimetres,
        /// <summary>A list of whole millimetres, or the word "vehicle".</summary>
        Heights,
        /// <summary>A table of [km/h] = metres, or one number for every speed.</summary>
        SpeedTable,
    }

    /// <summary>A value read for a field: one of a number, a flag, a word, millimetres or a speed table.</summary>
    public readonly struct RuleValue
    {
        public readonly double Number;
        public readonly bool Flag;
        public readonly string Word;
        public readonly int[] Ints;
        public readonly (float upToKmh, float metres)[] Table;

        RuleValue(double number, bool flag, string word, int[] ints, (float, float)[] table)
        {
            Number = number;
            Flag = flag;
            Word = word;
            Ints = ints;
            Table = table;
        }

        public static RuleValue Of(double number) => new RuleValue(number, false, null, null, null);
        public static RuleValue Of(bool flag) => new RuleValue(0, flag, null, null, null);
        public static RuleValue Of(string word) => new RuleValue(0, false, word, null, null);
        public static RuleValue Of(int[] ints) => new RuleValue(0, false, null, ints, null);

        /// <summary>A speed table, sorted by speed.</summary>
        public static RuleValue Of((float upToKmh, float metres)[] table) =>
            new RuleValue(0, false, null, null, table.OrderBy(e => e.upToKmh).ToArray());
    }

    /// <summary>
    /// A field of the <c>platforms</c> table: its key, type and range, and what setting it changes. Kind fields set a
    /// <see cref="PlatformKindRules"/>, the others a <see cref="PlatformRules"/>. <see cref="Check"/> refuses a value
    /// out of range with the reason, which the reader shows.
    /// </summary>
    public sealed class RuleField
    {
        public readonly string Key;
        public readonly RuleFieldType Type;
        public readonly double Min;
        public readonly double Max;
        public readonly bool Whole;
        public readonly IReadOnlyList<string> Words;
        readonly Action<PlatformKindRules, RuleValue> m_SetKind;
        readonly Action<PlatformRules, RuleValue> m_SetRules;

        RuleField(string key, RuleFieldType type, double min, double max, bool whole, string[] words, Action<PlatformKindRules, RuleValue> setKind, Action<PlatformRules, RuleValue> setRules)
        {
            Key = key;
            Type = type;
            Min = min;
            Max = max;
            Whole = whole;
            Words = words ?? Array.Empty<string>();
            m_SetKind = setKind;
            m_SetRules = setRules;
        }

        public bool IsKindField => m_SetKind != null;

        internal static RuleField Number(string key, double min, double max, Action<PlatformKindRules, RuleValue> set, bool whole = false) => new RuleField(key, RuleFieldType.Number, min, max, whole, null, set, null);
        internal static RuleField Setting(string key, double min, double max, Action<PlatformRules, RuleValue> set, bool whole = false) => new RuleField(key, RuleFieldType.Number, min, max, whole, null, null, set);
        internal static RuleField Flag(string key, Action<PlatformKindRules, RuleValue> set) => new RuleField(key, RuleFieldType.Flag, 0, 0, false, null, set, null);
        internal static RuleField SettingFlag(string key, Action<PlatformRules, RuleValue> set) => new RuleField(key, RuleFieldType.Flag, 0, 0, false, null, null, set);
        internal static RuleField SettingWord(string key, string[] words, Action<PlatformRules, RuleValue> set) => new RuleField(key, RuleFieldType.Word, 0, 0, false, words, null, set);
        internal static RuleField Word(string key, string[] words, Action<PlatformKindRules, RuleValue> set) => new RuleField(key, RuleFieldType.Word, 0, 0, false, words, set, null);
        internal static RuleField Millimetres(string key, Action<PlatformKindRules, RuleValue> set) => new RuleField(key, RuleFieldType.Millimetres, 0, 5000, true, null, set, null);
        internal static RuleField Heights(string key, Action<PlatformKindRules, RuleValue> set) => new RuleField(key, RuleFieldType.Heights, 0, 5000, true, new[] { "vehicle" }, set, null);
        internal static RuleField SettingTable(string key, double min, double max, Action<PlatformRules, RuleValue> set) => new RuleField(key, RuleFieldType.SpeedTable, min, max, false, null, null, set);

        /// <summary>Null when the value fits the field, else why not (in English, for the ruleset author).</summary>
        public string Check(RuleValue v)
        {
            switch (Type)
            {
                case RuleFieldType.Number:
                    if (double.IsNaN(v.Number) || v.Number < Min || v.Number > Max) return FormattableString.Invariant($"'{Key}' must be from {Min} to {Max}");
                    if (Whole && v.Number != Math.Floor(v.Number)) return $"'{Key}' must be a whole number";
                    return null;
                case RuleFieldType.Word:
                    return v.Word != null && Words.Contains(v.Word) ? null : $"'{Key}' must be one of {string.Join(", ", Words)}";
                case RuleFieldType.Heights when v.Word != null:
                    return v.Word == "vehicle" ? null : $"'{Key}' must be a list of millimetres or \"vehicle\"";
                case RuleFieldType.Heights:
                case RuleFieldType.Millimetres:
                    if (v.Ints == null || (Type == RuleFieldType.Heights && v.Ints.Length == 0)) return $"'{Key}' must be a list of millimetres";
                    foreach (int mm in v.Ints)
                    {
                        if (mm < Min || mm > Max) return FormattableString.Invariant($"'{Key}' heights must be from {Min} to {Max} mm");
                    }

                    return v.Ints.Distinct().Count() == v.Ints.Length ? null : $"'{Key}' names a height twice";
                case RuleFieldType.SpeedTable:
                    if (v.Table == null || v.Table.Length == 0) return $"'{Key}' must be metres, or a table of [km/h] = metres";
                    foreach ((float upTo, float metres) in v.Table)
                    {
                        if (upTo <= 0f || metres < Min || metres > Max) return FormattableString.Invariant($"'{Key}' entries must be [km/h above 0] = metres from {Min} to {Max}");
                    }

                    return null;
                default:
                    return null;
            }
        }

        /// <summary>Applies a value to a kind's rules (kind fields).</summary>
        public void Apply(PlatformKindRules kind, RuleValue v) => (m_SetKind ?? throw new InvalidOperationException($"'{Key}' is not a kind field"))(kind, v);

        /// <summary>Applies a value to the rules (fields outside the kinds).</summary>
        public void Apply(PlatformRules rules, RuleValue v) => (m_SetRules ?? throw new InvalidOperationException($"'{Key}' is a kind field"))(rules, v);
    }

    /// <summary>One field set by a region: of a kind (<see cref="Kind"/>) or of the rules outside the kinds.</summary>
    public sealed class RuleEdit
    {
        public readonly PlatformKind? Kind;
        public readonly RuleField Field;
        public readonly RuleValue Value;

        public RuleEdit(PlatformKind? kind, RuleField field, RuleValue value)
        {
            Kind = kind;
            Field = field ?? throw new ArgumentNullException(nameof(field));
            Value = value;
            if (kind.HasValue != field.IsKindField) throw new ArgumentException($"'{field.Key}' {(field.IsKindField ? "needs a kind" : "is not a kind field")}");
            string why = field.Check(value);
            if (why != null) throw new ArgumentException(why);
        }

        public void Apply(PlatformRules rules)
        {
            if (Kind.HasValue) Field.Apply(rules.Kind(Kind.Value), Value);
            else Field.Apply(rules, Value);
        }
    }
}
