using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// What a station part is (#1388, plan section 2; #1362): the placed parts, which the player draws and reshapes, and
    /// from <see cref="PremodelledUnit"/> on the pre-modelled units of presets (a facade, a train shed, a clock tower),
    /// moved or removed whole, never reshaped. Append only, numbers fixed: a save keeps the number. The cost key of each
    /// placed part is its <c>station_part_costs</c> entry (<see cref="StationPartKeys"/>).
    /// </summary>
    public enum StationPartKind : byte
    {
        None = 0,
        Stairs = 1,
        Escalator = 2,
        Lift = 3,
        Ramp = 4,
        Footbridge = 5,
        Underpass = 6,
        /// <summary>People's level crossing over the tracks, with lights and sound (B8).</summary>
        FootCrossing = 7,
        Concourse = 8,
        /// <summary>A concourse on a deck over the tracks.</summary>
        ConcourseOverTracks = 9,
        /// <summary>The main building.</summary>
        Building = 10,
        StreetEntrance = 11,
        /// <summary>A stair head from the street down to an underground concourse or platform.</summary>
        StreetEntranceStairs = 12,
        /// <summary>A canopy along a platform, from a start to an end.</summary>
        Canopy = 13,
        Bench = 14,
        EndBarrier = 15,
        /// <summary>A ramp at a platform's end, down to the ground.</summary>
        EndRamp = 16,
        /// <summary>A mini-high section: a short stretch at the height of the vehicles' floor for step-free boarding.</summary>
        MiniHigh = 17,
        /// <summary>A vacuum tube's airlock (A17).</summary>
        Airlock = 18,
        TicketGate = 19,
        Validator = 20,
        TicketMachine = 21,
        StaffPoint = 22,
        ControlRoom = 23,
        /// <summary>Half-height screen doors along a platform edge (B5).</summary>
        ScreenDoorsHalf = 24,
        /// <summary>Full-height screen doors along a platform edge (B5).</summary>
        ScreenDoorsFull = 25,
        VacuumPlant = 26,
        /// <summary>The cut-and-cover box of an underground station (A12).</summary>
        StationBox = 27,
        /// <summary>A mined cavern of a deep station (A12).</summary>
        Cavern = 28,

        /// <summary>First of the pre-modelled units (asset <c>type = "station_unit"</c>): every kind from here on is one.</summary>
        PremodelledUnit = 128,
        UnitFacade = 129,
        UnitTrainShed = 130,
        UnitClockTower = 131,
        UnitConcourseHall = 132,
        UnitCanopy = 133,
        UnitEntrance = 134,
    }

    /// <summary>What each part kind is: its key, cost key, the obstacle it is, where it stands and whether it joins platforms.</summary>
    public static class StationPartKinds
    {
        static readonly Dictionary<StationPartKind, string> s_Keys = new Dictionary<StationPartKind, string>
        {
            { StationPartKind.Stairs, StationPartKeys.Stairs },
            { StationPartKind.Escalator, StationPartKeys.Escalator },
            { StationPartKind.Lift, StationPartKeys.Lift },
            { StationPartKind.Ramp, StationPartKeys.Ramp },
            { StationPartKind.Footbridge, StationPartKeys.Footbridge },
            { StationPartKind.Underpass, StationPartKeys.Underpass },
            { StationPartKind.FootCrossing, StationPartKeys.FootCrossing },
            { StationPartKind.Concourse, StationPartKeys.Concourse },
            { StationPartKind.ConcourseOverTracks, StationPartKeys.ConcourseOverTracks },
            { StationPartKind.Building, StationPartKeys.Building },
            { StationPartKind.StreetEntrance, StationPartKeys.StreetEntrance },
            { StationPartKind.StreetEntranceStairs, StationPartKeys.StreetEntranceStairs },
            { StationPartKind.Canopy, StationPartKeys.Canopy },
            { StationPartKind.Bench, StationPartKeys.Bench },
            { StationPartKind.EndBarrier, StationPartKeys.EndBarrier },
            { StationPartKind.EndRamp, StationPartKeys.EndRamp },
            { StationPartKind.MiniHigh, StationPartKeys.MiniHigh },
            { StationPartKind.Airlock, StationPartKeys.Airlock },
            { StationPartKind.TicketGate, StationPartKeys.TicketGate },
            { StationPartKind.Validator, StationPartKeys.Validator },
            { StationPartKind.TicketMachine, StationPartKeys.TicketMachine },
            { StationPartKind.StaffPoint, StationPartKeys.StaffPoint },
            { StationPartKind.ControlRoom, StationPartKeys.ControlRoom },
            { StationPartKind.ScreenDoorsHalf, StationPartKeys.ScreenDoorsHalf },
            { StationPartKind.ScreenDoorsFull, StationPartKeys.ScreenDoorsFull },
            { StationPartKind.VacuumPlant, StationPartKeys.VacuumPlant },
            { StationPartKind.StationBox, StationPartKeys.StationBox },
            { StationPartKind.Cavern, StationPartKeys.Cavern },
            { StationPartKind.UnitFacade, "unit_facade" },
            { StationPartKind.UnitTrainShed, "unit_train_shed" },
            { StationPartKind.UnitClockTower, "unit_clock_tower" },
            { StationPartKind.UnitConcourseHall, "unit_concourse_hall" },
            { StationPartKind.UnitCanopy, "unit_canopy" },
            { StationPartKind.UnitEntrance, "unit_entrance" },
        };

        /// <summary>Every kind but <see cref="StationPartKind.None"/> and the family marker, in number order.</summary>
        public static readonly StationPartKind[] All = BuildAll();

        static StationPartKind[] BuildAll()
        {
            var all = new List<StationPartKind>();
            foreach (StationPartKind k in (StationPartKind[])Enum.GetValues(typeof(StationPartKind)))
            {
                if (k != StationPartKind.None && k != StationPartKind.PremodelledUnit) all.Add(k);
            }

            return all.ToArray();
        }

        /// <summary>Whether a value read from a save (or a peer) is a kind this game knows.</summary>
        public static bool IsKnown(StationPartKind kind) => s_Keys.ContainsKey(kind);

        /// <summary>The box or the cavern round an underground platform (#1390, #1398): it comes and goes with its platform, drawn as a volume.</summary>
        public static bool IsEnvelope(StationPartKind kind) => kind == StationPartKind.StationBox || kind == StationPartKind.Cavern;

        /// <summary>A pre-modelled unit of a preset: moved or removed whole, never reshaped.</summary>
        public static bool IsUnit(StationPartKind kind) => kind >= StationPartKind.PremodelledUnit;

        /// <summary>Its key (the placed parts' is their <c>station_part_costs</c> key); empty for an unknown kind.</summary>
        public static string Key(StationPartKind kind) => s_Keys.TryGetValue(kind, out string key) ? key : string.Empty;

        public static bool TryParse(string key, out StationPartKind kind)
        {
            foreach (KeyValuePair<StationPartKind, string> pair in s_Keys)
            {
                if (pair.Value == key)
                {
                    kind = pair.Key;
                    return true;
                }
            }

            kind = StationPartKind.None;
            return false;
        }

        /// <summary>The key it is priced under in <c>station_part_costs</c>, or null (a unit is priced by its asset).</summary>
        public static string CostKey(StationPartKind kind) => IsUnit(kind) || !s_Keys.TryGetValue(kind, out string key) ? null : key;

        /// <summary>The obstacle it is on a platform (A10), from the cost table (its <c>obstacle</c>); none for units and unpriced kinds.</summary>
        public static ObstacleClass Obstacle(StationPartKind kind, StationPartCosts costs = null)
        {
            string key = CostKey(kind);
            costs ??= StationPartCosts.Current;
            return key != null && costs.Has(key) ? costs.Part(key).Obstacle : ObstacleClass.None;
        }

        /// <summary>A part laid along a platform from a start to an end (metres along the platform's segment), not placed at a point.</summary>
        public static bool IsAlongPlatform(StationPartKind kind) =>
            kind == StationPartKind.Canopy || kind == StationPartKind.MiniHigh || kind == StationPartKind.ScreenDoorsHalf || kind == StationPartKind.ScreenDoorsFull;

        /// <summary>A part that joins what it links into one station (A2): a way between platforms, or a hall they open onto.</summary>
        public static bool Joins(StationPartKind kind) =>
            kind == StationPartKind.Footbridge || kind == StationPartKind.Underpass || kind == StationPartKind.FootCrossing ||
            kind == StationPartKind.Concourse || kind == StationPartKind.ConcourseOverTracks || kind == StationPartKind.Building ||
            kind == StationPartKind.Stairs || kind == StationPartKind.Escalator || kind == StationPartKind.Lift || kind == StationPartKind.Ramp ||
            kind == StationPartKind.UnitConcourseHall || kind == StationPartKind.UnitTrainShed;
    }

    /// <summary>
    /// The kinds of service a station has (#1367, the hub goal: any mix): one bit per <see cref="PlatformKind"/> (bit =
    /// the kind's number), so a bus bay, a tram stop and a metro platform can be modules of one station. Bits from
    /// <see cref="FirstModuleBit"/> are kept for modules without platforms (ferry piers, taxi ranks, bike parking)
    /// when they come; append only.
    /// </summary>
    public readonly struct StationKindSet : IEquatable<StationKindSet>
    {
        /// <summary>The first bit kept for a module that is not a platform kind.</summary>
        public const int FirstModuleBit = 24;

        public readonly uint Mask;

        public StationKindSet(uint mask) => Mask = mask;

        public static readonly StationKindSet None = new StationKindSet(0);

        public static StationKindSet Of(PlatformKind kind) => new StationKindSet(1u << (int)kind);

        public bool Has(PlatformKind kind) => (Mask & (1u << (int)kind)) != 0;

        public bool IsEmpty => Mask == 0;

        public StationKindSet With(PlatformKind kind) => new StationKindSet(Mask | (1u << (int)kind));

        public StationKindSet With(StationKindSet other) => new StationKindSet(Mask | other.Mask);

        /// <summary>The platform kinds in the set, in number order.</summary>
        public IEnumerable<PlatformKind> Kinds
        {
            get
            {
                foreach (PlatformKind k in PlatformKinds.All)
                {
                    if (Has(k)) yield return k;
                }
            }
        }

        public bool Equals(StationKindSet other) => Mask == other.Mask;
        public override bool Equals(object obj) => obj is StationKindSet o && Equals(o);
        public override int GetHashCode() => (int)Mask;
        public override string ToString() => string.Join("+", Kinds);
    }

    /// <summary>
    /// How a line's riders pay at a station (B4): through ticket gates (a closed system) or at validators (an open one);
    /// #1549: or on board (the vehicles carry the validators). Also a line's own fare check (<see cref="LineFareCheck"/>). Append only.
    /// </summary>
    public enum StationFare : byte
    {
        /// <summary>Not chosen: at a station, the line's own check decides (#1549); for a line, an old save's (as before).</summary>
        Unset,
        Gates,
        Validators,
        /// <summary>Checked on board (#1549): no station parts; the vehicles carry the validators.</summary>
        OnBoard,
    }

    /// <summary>The accessibility mark on a station's card (P5): worked out by the walk graph. Append only.</summary>
    public enum StationAccess : byte
    {
        /// <summary>Not worked out yet.</summary>
        Unknown,
        /// <summary>Every platform has a step-free route to the street.</summary>
        StepFree,
        /// <summary>Some platforms do.</summary>
        Partial,
        /// <summary>None does.</summary>
        Steps,
        /// <summary>Step-free with staff help (assisted boarding, X9).</summary>
        Assisted,
    }
}
