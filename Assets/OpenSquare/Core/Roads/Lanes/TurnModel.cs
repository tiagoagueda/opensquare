// Turn, movement and intersection-control types follow A/B Street's map model
// (https://github.com/a-b-street/abstreet, map_model/src/objects/turn.rs,
// movement.rs and traffic_signals), Copyright the A/B Street contributors,
// licensed under the Apache License, Version 2.0 (see
// Assets/ThirdParty/ABStreet/LICENSE.txt). Changed: translated from Rust to C#
// as plain blittable structs indexed into flat arrays, with vehicle masks,
// approach priorities and millisecond stage timings added.

using System;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>What a turn does. Part of the save format: append only.</summary>
    public enum TurnType : byte
    {
        Straight,
        Left,
        Right,
        UTurn,
        /// <summary>A marked pedestrian crossing over one road.</summary>
        Crosswalk,
        /// <summary>Walking round the corner from one road's sidewalk to the next; crosses no traffic.</summary>
        SidewalkCorner,
        /// <summary>A crossing with no markings, where people walking do not have priority.</summary>
        UnmarkedCrossing,
    }

    public static class TurnTypes
    {
        public static bool IsPedestrian(this TurnType type) =>
            type == TurnType.Crosswalk || type == TurnType.SidewalkCorner || type == TurnType.UnmarkedCrossing;

        public static bool IsCrossing(this TurnType type) => type == TurnType.Crosswalk || type == TurnType.UnmarkedCrossing;

        public static TurnMask AsMask(this TurnType type) => type switch
        {
            TurnType.Straight => TurnMask.Straight | TurnMask.SlightLeft | TurnMask.SlightRight,
            TurnType.Left => TurnMask.Left | TurnMask.SlightLeft,
            TurnType.Right => TurnMask.Right | TurnMask.SlightRight,
            TurnType.UTurn => TurnMask.UTurn,
            _ => TurnMask.None,
        };
    }

    /// <summary>How a junction decides who goes. Part of the save format: append only.</summary>
    public enum IntersectionControl : byte
    {
        /// <summary>A bend or a dead end: nobody crosses anybody.</summary>
        None,
        /// <summary>No signs: the ruleset's default rule applies (priority to the right in Portugal).</summary>
        Uncontrolled,
        /// <summary>A major road with priority; the other approaches yield or stop.</summary>
        Priority,
        /// <summary>Every approach stops; first to arrive goes first.</summary>
        AllWayStop,
        /// <summary>Traffic lights with stages.</summary>
        Signal,
        /// <summary>Traffic on the ring has priority; entries yield.</summary>
        Roundabout,
        /// <summary>A toll plaza on a road: every vehicle stops at a booth and pays.</summary>
        TollBarrier,
        /// <summary>An electronic toll gantry over a road: vehicles are charged without stopping.</summary>
        TollGantry,
    }

    /// <summary>What an approach must do before entering a junction under <see cref="IntersectionControl.Priority"/>.</summary>
    public enum ApproachRule : byte
    {
        /// <summary>On the major road: goes without stopping, still yields as the rules say for turns across traffic.</summary>
        Major,
        Yield,
        Stop,
    }

    /// <summary>
    /// A lane of the lane network. Vehicle lanes run in their travel direction;
    /// sidewalks run from the segment's Start to its End but are walked both ways.
    /// </summary>
    [Serializable]
    public struct NetLane
    {
        /// <summary>Index of the road segment in the network's segment list.</summary>
        public int Segment;

        /// <summary>Index of the lane in the segment's cross-section (left to right, Start to End).</summary>
        public int Index;

        /// <summary>Identity that survives rebuilding, while the segment exists and its cross-section keeps this lane.</summary>
        public ulong Key;

        public LaneType Type;
        public LaneDirection Direction;
        public Surface Surface;
        public VehicleMask Allowed;

        /// <summary>
        /// Of <see cref="Allowed"/>, the vehicles that may use the lane only to reach or leave a
        /// place on it (lorries under a ban "except for access", issue #167,
        /// <see cref="Core.Traffic.LorryBans"/>); none for most lanes.
        /// </summary>
        public VehicleMask AccessOnly;

        /// <summary>The tallest vehicle that fits, metres (#1679: a two-deck tunnel); 0 for no limit.</summary>
        public float MaxHeight;

        /// <summary>
        /// The road users the lane is signed for (<see cref="LaneSpec.Vehicles"/>, issue #926), none for its
        /// kind's: a lane kept for motorcycles counts as a car lane in <see cref="Allowed"/> (motorcycles drive
        /// as cars), and the traffic closes it to cars (<see cref="TrafficNetworkAdapter"/>).
        /// </summary>
        public LaneVehicles Vehicles;

        public TurnMask Turns;

        /// <summary>Lane changes it forbids, sides as its drivers see them (issue #566, OSM's change:lanes).</summary>
        public LaneChangeBan Change;

        /// <summary>Parking lanes: the road's bay layout and reservations.</summary>
        public OpenSquare.Core.Transport.KerbParking Kerb;

        /// <summary>Wires over the lane's road (trolleybus wires over its vehicle lanes, a contact wire over its tram track).</summary>
        public OverheadWires Overhead;

        // Packed (TrackGauges.Pack), so a lane that starts as zeros has no gauge, not a central guide rail.
        ushort m_Gauge;

        /// <summary>Track: its gauge in millimetres, 0 for a central guide rail (#1307); <see cref="Rail.TrackGauges.Unset"/> for any other lane.</summary>
        public int GaugeMm
        {
            readonly get => Rail.TrackGauges.Unpack(m_Gauge);
            set => m_Gauge = Rail.TrackGauges.Pack(value);
        }

        /// <summary>Tram track that came with a city import (#1272, #1319, <see cref="OpenSquare.Core.Traffic.Lane.MappedTrack"/>).</summary>
        public bool MappedTrack;

        /// <summary>Railway track: its kind of line (RailKind + 1), 0 for anything else; and whether it is a gauge changer.</summary>
        public byte RailKind;
        public bool GaugeChanger;

        /// <summary>A gauge changer between two gauges (#1151): the second one, its first being <see cref="GaugeMm"/>; 0 for any other lane, and for the plain changer, which joins any gauges.</summary>
        public int ChangerSecondMm;

        /// <summary>Railway track: the power system of its wire or conductor rail, from its rail preset (#932); none for anything else.</summary>
        public Rail.PowerSystem Power;

        /// <summary>Railway track equipped for rubber-tyred trains (#1189), from its rail preset; false for anything else.</summary>
        public bool RubberTyred;

        /// <summary>Railway track in a glass-topped vacuum tube (#1179), from its rail preset; false for anything else.</summary>
        public bool Glazed;

        /// <summary>Maglev track laid as a trough (#1178), from its rail preset; false for anything else.</summary>
        public bool Trough;

        /// <summary>
        /// Railway track run one way that trains may also run the other way, under signals
        /// (wrong-line running, #1116): from a crossover between tracks that run opposite ways,
        /// along the track it joins as far as the line runs on (<see cref="LaneNetworkBuilder.WrongLineTracks"/>).
        /// Its traffic gets a lane each way, as a two-way track's.
        /// </summary>
        public bool WrongLine;

        /// <summary>
        /// Tram track worked both ways that is gauntlet (interlaced) track (#1263): its road's
        /// preset is a gauntlet's (<see cref="Rail.TramForms.IsGauntlet"/>), or that the lane editor made one (#1280). Like single track,
        /// one tram at a time (<see cref="TramSections"/>); drawn with four rails, no switches.
        /// </summary>
        public bool Gauntlet;

        /// <summary>Centre of the lane in travel direction, between the junctions (trimmed).</summary>
        public Bezier3 Curve;

        /// <summary>
        /// A lane on a deck of a two-deck tunnel (#1679, <see cref="Underground.DeckLayout"/>): its centre in travel
        /// direction, piece by piece; <see cref="Curve"/> then only meets it at both ends. Null for every other lane.
        /// Read a place along a lane with <see cref="PieceAt"/>.
        /// </summary>
        public Bezier3[] Path;

        public float Length;
        public float Width;

        /// <summary>The curve the lane follows at <paramref name="t"/> (0 to 1 along it), and the parameter there.</summary>
        public readonly Bezier3 PieceAt(float t, out float u)
        {
            u = t;
            if (Path == null) return Curve;
            float left = math.saturate(t) * Length;
            for (int i = 0; i < Path.Length; i++)
            {
                float length = Path[i].Length();
                if (left > length && i < Path.Length - 1)
                {
                    left -= length;
                    continue;
                }

                u = math.saturate(left / math.max(1e-3f, length));
                return Path[i];
            }

            return Curve;
        }

        /// <summary>The square of the distance on the map from a point to the lane, and where along it (0 to 1).</summary>
        public readonly float DistanceSqXZ(float3 p, out float t)
        {
            if (Path == null)
            {
                t = Curve.ClosestT(p, 16);
                return Bezier3.DistanceSqXZ(Curve.Position(t), p);
            }

            float best = float.MaxValue, before = 0f;
            t = 0f;
            foreach (Bezier3 piece in Path)
            {
                float u = piece.ClosestT(p, 16), length = piece.Length();
                float3 at = piece.Position(u);
                // One deck lies over the other: of two as near on the map, the one nearer in height, so the upper from above.
                float d = Bezier3.DistanceSqXZ(at, p) + DeckBias * (at.y - p.y) * (at.y - p.y);
                if (d < best)
                {
                    best = d;
                    t = math.saturate((before + u * length) / math.max(1e-3f, Length));
                }

                before += length;
            }

            return best;
        }

        const float DeckBias = 1e-4f;

        /// <summary>Speed limit of the lane in m/s: its own, or its kind's on its road (issue #923); movement code also applies the surface's speed factor.</summary>
        public float SpeedLimit;

        /// <summary>
        /// Road lanes: the lower limit heavy goods vehicles and buses keep to, from the
        /// ruleset's road class (<see cref="RoadSpeedRules"/>), m/s; 0 when they keep to <see cref="SpeedLimit"/>.
        /// </summary>
        public float HeavySpeedLimit;

        /// <summary>
        /// Road lanes: the advised speed on the road's tightest curve when it is tighter than
        /// the class's least radius (<see cref="RoadCurves"/>), m/s; 0 or +∞ when none applies.
        /// </summary>
        public float CurveSpeed;

        /// <summary>The lane's road runs in a tunnel (<see cref="NetworkInput.Segment.Tunnel"/>).</summary>
        public bool Tunnel;

        /// <summary>The lane's road lies on the ground (<see cref="NetworkInput.Segment.OnSurface"/>, #1329).</summary>
        public bool OnSurface;

        /// <summary>A flight of stairs (#701): the pace on it, m/s, from its climb (<see cref="StairRules.PaceOn"/>); 0 for any other lane.</summary>
        public float StairPace;

        /// <summary>The class of the lane's road (a turn pocket's is its road's), for route preferences by class (#431).</summary>
        public RoadClass Class;

        /// <summary>The dangerous-goods category of the lane's tunnel (<see cref="NetworkInput.Segment.DangerousGoods"/>, issue #235).</summary>
        public Underground.TunnelAdr DangerousGoods;

        /// <summary>
        /// A turn pocket: the extra lane a road widens into before a junction, over
        /// the median or shared turning lane, for the turns across the oncoming
        /// traffic. <see cref="Curve"/> is its full-width stretch, <see cref="Index"/>
        /// the strip it takes the room from, and it has no <see cref="FromJunction"/>:
        /// vehicles reach it from <see cref="PocketParent"/>, the lane beside it,
        /// over <see cref="PocketTaper"/> metres before it.
        /// </summary>
        public bool Pocket;

        /// <summary>Turn pockets: the lane the pocket widens out of; -1 for every other lane.</summary>
        public int PocketParent;

        /// <summary>Turn pockets: length of the taper where the road widens, before <see cref="Curve"/>, in metres.</summary>
        public float PocketTaper;

        /// <summary>Junction at the start and at the end of the lane in travel direction; -1 if none.</summary>
        public int FromJunction;
        public int ToJunction;

        /// <summary>Turns leaving the end of this lane: NetworkTurns.LaneTurns[TurnStart .. TurnStart + TurnCount).</summary>
        public int TurnStart;
        public int TurnCount;
    }

    /// <summary>A way through a junction from the end of one lane to the start of another.</summary>
    [Serializable]
    public struct NetTurn
    {
        public int Junction;
        public int From;
        public int To;
        public TurnType Type;

        /// <summary>Who may make the turn: both lanes must allow them.</summary>
        public VehicleMask Allowed;

        /// <summary>Pedestrian turns can be walked in either direction.</summary>
        public bool Bidirectional;

        public Bezier3 Curve;
        public float Length;

        /// <summary>Index of the movement it belongs to.</summary>
        public int Movement;

        /// <summary>Turns at the same junction whose paths cross or merge: Conflicts[ConflictStart .. +ConflictCount).</summary>
        public int ConflictStart;
        public int ConflictCount;

        /// <summary>Identity that survives rebuilding while both lanes keep theirs.</summary>
        public ulong Key;

        /// <summary>
        /// Its own speed limit, m/s, or 0 for the junction's (#1147): a railway turn runs at its
        /// line's speed straight on and at its curve's or switch's speed when it turns.
        /// </summary>
        public float SpeedLimit;

        /// <summary>
        /// Track only (#1147): the switch the turn passes through, as <c>RailSwitches.Sizes</c> index + 1,
        /// or 0 for none (a plain joint or a bend). Every turn out of a track lane that has two or more
        /// (a facing switch), or into one that has (a trailing switch), passes one; its toe is at the
        /// turn's start for a facing switch, its end for a trailing one.
        /// </summary>
        public byte SwitchSize;

        /// <summary>Track only (#1147): the turn takes the switch's diverging road, not its straight one.</summary>
        public bool Diverging;

        /// <summary>Track only (#1729): the track crosses the one run the other way, as the two segments keep to different sides.</summary>
        public bool ChangesOver;
    }

    /// <summary>
    /// Turns grouped by the road they come from and the road they go to (or one
    /// crossing): the unit traffic signals give green to, after A/B Street's Movement.
    /// </summary>
    [Serializable]
    public struct NetMovement
    {
        public int Junction;

        /// <summary>Arm indices inside the junction; for a crossing both are the crossed arm.</summary>
        public int FromArm;
        public int ToArm;

        public TurnType Type;

        /// <summary>Bit i set when this movement conflicts with the junction's movement i (at most 64 per junction).</summary>
        public ulong ConflictMask;

        /// <summary>
        /// A tram's movement, out of tram track (#1259): kept apart from the cars' going the same way, so a
        /// tram can have a stage, and a signal head, of its own.
        /// </summary>
        public bool Tram;
    }

    /// <summary>One road end at a junction, counter-clockwise order inside the junction.</summary>
    [Serializable]
    public struct NetArm
    {
        public int Segment;

        /// <summary>True when the junction is the segment's Start.</summary>
        public bool AtStart;

        /// <summary>Unit direction away from the junction, on XZ.</summary>
        public float2 Direction;

        public RoadClass Class;
        public ApproachRule Rule;

        /// <summary>The player's turn-on-red sign at this approach (#563; <see cref="ArmSettings.TurnOnRed"/>).</summary>
        public OpenSquare.Core.Traffic.TurnOnRedSign TurnOnRed;

        /// <summary>How much further back its stop or give-way line lies than the rules put it, metres (#1406, <see cref="ArmSettings.StopBack"/>).</summary>
        public float StopBack;
    }

    /// <summary>One stage of a signal cycle: the movements that have green, and for how long.</summary>
    [Serializable]
    public struct SignalStage
    {
        /// <summary>Bit i set when the junction's movement i is protected (green, no conflicts) in this stage.</summary>
        public ulong ProtectedMask;

        /// <summary>Movements allowed but yielding to the protected ones (a green with no arrow).</summary>
        public ulong YieldMask;

        /// <summary>Green time, then amber and all-red clearance, in milliseconds of movement time.</summary>
        public int GreenMs;
        public int AmberMs;
        public int AllRedMs;

        /// <summary>Shortest and longest green under actuated or adaptive control, in milliseconds (issue #162).</summary>
        public int MinGreenMs;
        public int MaxGreenMs;

        /// <summary>A tram stage that runs only when a tram calls it (#1259; <see cref="OpenSquare.Core.Traffic.TramSignals.PlanStages"/>).</summary>
        public bool OnCall;

        public readonly int TotalMs => GreenMs + AmberMs + AllRedMs;
    }

    [Serializable]
    public struct NetJunction
    {
        /// <summary>Index of the road node in the network's node list.</summary>
        public int Node;

        public float3 Position;
        public IntersectionControl Control;

        public int ArmStart, ArmCount;
        public int TurnStart, TurnCount;
        public int MovementStart, MovementCount;
        public int OutlineStart, OutlineCount;
        public int StageStart, StageCount;

        /// <summary>Signal cycle offset, so neighbouring signals do not all switch together.</summary>
        public int SignalOffsetMs;

        /// <summary>Fixed-time, actuated or adaptive signals (issue #162).</summary>
        public OpenSquare.Core.Traffic.SignalMode SignalMode;

        /// <summary>The player's transit priority here (#430; <see cref="JunctionSettings.TransitPriority"/>).</summary>
        public OpenSquare.Core.Traffic.TransitPrioritySetting TransitPriority;

        /// <summary>True when the stages are the player's (<see cref="JunctionInput.Stages"/>), not the game's.</summary>
        public bool PlayerStages;

        /// <summary>Toll each vehicle pays here, in cents (toll barriers and gantries).</summary>
        public int TollCents;

        /// <summary>How long each vehicle stops at a toll barrier, in milliseconds; 0 elsewhere.</summary>
        public int TollStopMs;

        /// <summary>True when the player chose the control rather than the game.</summary>
        public bool PlayerControl;

        /// <summary>True when the player's lane rules (<see cref="JunctionInput.LaneRules"/>, issue #160) shaped its vehicle turns.</summary>
        public bool PlayerLanes;

        /// <summary>The worst problem of the player's lane rules here; the rules are not used when it is fatal (<see cref="LaneConnections.IsFatal"/>).</summary>
        public LaneConnectionProblem LaneProblem;

        /// <summary>True when two pieces of one road meet here in line: same class and lanes, going straight on (#1199). No crossing or stop bar is painted.</summary>
        public bool InLine;
    }
}
