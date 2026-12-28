using System;
using System.Collections.Generic;
using OpenSquare.Core.Utilities;
using Unity.Mathematics;

// Lane model, turn movements and intersection control follow the mechanics of
// A/B Street (https://github.com/a-b-street/abstreet, Apache-2.0). No code was
// ported; see docs/design/TRAFFIC.md.

namespace OpenSquare.Core.Traffic
{
    /// <summary>What a lane is for. Decides which travel modes may use it.</summary>
    public enum LaneKind : byte
    {
        Driving,
        Bus,
        Bike,
        Parking,
        Sidewalk,
        Shoulder,

        /// <summary>Tram track in the street: trams only.</summary>
        Tram,

        /// <summary>Railway track: trains only, of a gauge, kind and power that fit it.</summary>
        Rail,
    }

    /// <summary>How an agent travels. Decides lanes, turns and speed.</summary>
    public enum TravelMode : byte
    {
        Car,
        Bus,
        Bike,
        Walk,

        /// <summary>On tram track.</summary>
        Tram,

        /// <summary>On railway track.</summary>
        Train,
    }

    /// <summary>
    /// Kinds of road vehicle a turn or a lane can be closed to (a turn ban for some
    /// vehicles, issue #161; lanes lorries keep out of, issue #166). Lorries (goods
    /// vehicles over 3.5 t) drive in <see cref="TravelMode.Car"/>'s lanes and turns
    /// with the class <see cref="Lorry"/>, which routing, lane changes and lane and
    /// turn permissions follow (their profile names it, or their length tells);
    /// taxis route as cars.
    /// <para>
    /// A goods vehicle carrying dangerous goods (issue #235) also has the bit of its load's
    /// tunnel restriction code (<see cref="DangerousB"/> to <see cref="DangerousE"/>,
    /// <see cref="DangerousGoodsClasses"/>), on top of <see cref="Lorry"/> or <see cref="Car"/>
    /// (a van): a tunnel's lanes are closed to the codes its category keeps out, so their
    /// routes go round it. Tests on a class use its bits (<c>&amp;</c>), never equality.
    /// </para>
    /// <para>
    /// A ushort since motorcycles (issue #926): the byte had no bit left. Saved as a ushort
    /// in a profile from traffic.agents version 13 (a byte before, which still loads).
    /// </para>
    /// </summary>
    [Flags]
    public enum VehicleClasses : ushort
    {
        None = 0,
        Car = 1 << 0,
        Lorry = 1 << 1,
        Bus = 1 << 2,
        Bike = 1 << 3,

        /// <summary>Carrying dangerous goods of tunnel restriction code B (ADR 8.6.4): kept out of tunnels of category B to E.</summary>
        DangerousB = 1 << 4,

        /// <summary>Code C: kept out of tunnels of category C to E.</summary>
        DangerousC = 1 << 5,

        /// <summary>Code D: kept out of tunnels of category D and E.</summary>
        DangerousD = 1 << 6,

        /// <summary>Code E: kept out of tunnels of category E.</summary>
        DangerousE = 1 << 7,

        /// <summary>Every dangerous-goods bit.</summary>
        Dangerous = DangerousB | DangerousC | DangerousD | DangerousE,

        /// <summary>
        /// A motorcycle or moped (issue #926): drives as a car (<see cref="TravelMode.Car"/>), and a lane's
        /// or turn's closure to cars closes it to motorcycles too, but a lane kept for motorcycles
        /// (a lane's own users) takes it and no car.
        /// </summary>
        Motorcycle = 1 << 8,
    }

    /// <summary>
    /// Dangerous goods as vehicle classes (issue #235, <see cref="Underground.TunnelDangerousGoods"/>):
    /// a load's tunnel restriction code is a class bit, and a tunnel's category the bits its lanes are closed to.
    /// </summary>
    public static class DangerousGoodsClasses
    {
        /// <summary>The class bit of a load's code (none for goods that are not dangerous).</summary>
        public static VehicleClasses Of(Underground.AdrTunnelCode code) =>
            (VehicleClasses)(Underground.TunnelDangerousGoods.CodeBit(code) << 4);

        /// <summary>The dangerous-goods classes a tunnel of <paramref name="category"/> keeps out (none for A).</summary>
        public static VehicleClasses ClosedIn(Underground.TunnelAdr category) =>
            (VehicleClasses)(Underground.TunnelDangerousGoods.ClosedCodes(category) << 4);

        /// <summary>The code a class carries (the most restricted bit set wins; none without one).</summary>
        public static Underground.AdrTunnelCode CodeOf(VehicleClasses classes) =>
            (classes & VehicleClasses.DangerousB) != 0 ? Underground.AdrTunnelCode.B
            : (classes & VehicleClasses.DangerousC) != 0 ? Underground.AdrTunnelCode.C
            : (classes & VehicleClasses.DangerousD) != 0 ? Underground.AdrTunnelCode.D
            : (classes & VehicleClasses.DangerousE) != 0 ? Underground.AdrTunnelCode.E
            : Underground.AdrTunnelCode.None;
    }

    /// <summary>The kind of movement through an intersection.</summary>
    public enum TurnKind : byte
    {
        Straight,
        Left,
        Right,
        UTurn,

        /// <summary>Pedestrians crossing a road; conflicts with the vehicle turns it crosses.</summary>
        Crosswalk,

        /// <summary>Pedestrians walking round a corner from one sidewalk to the next; conflicts with nothing.</summary>
        SidewalkCorner,
    }

    /// <summary>Who may go when at an intersection.</summary>
    public enum IntersectionControl : byte
    {
        /// <summary>No signs: the network's <see cref="PriorityRule"/> decides.</summary>
        Uncontrolled,

        /// <summary>Lanes listed as stop lanes stop first and give way to the others; all-way stop when every lane is one.</summary>
        StopSign,

        /// <summary>Traffic signals running a <see cref="SignalPlan"/>.</summary>
        Signal,

        /// <summary>
        /// A node on a roundabout: lanes listed as give-way lanes (the entries, or the
        /// ring where the rules put entering traffic first) let the others go first,
        /// including traffic about to reach the node, and go without stopping when
        /// there is a gap.
        /// </summary>
        Roundabout,
    }

    /// <summary>
    /// Who gives way at an uncontrolled intersection. Set by the ruleset; the
    /// default (Portugal) is priority to the right.
    /// </summary>
    public enum PriorityRule : byte
    {
        FirstCome,
        YieldToRight,
        YieldToLeft,
    }

    /// <summary>
    /// A stretch of road several lanes going the same way run on together (#1286), one vehicle behind the other
    /// whichever lane it is in: each lane's number, and the metres along it where the stretch begins and ends.
    /// </summary>
    public sealed class SharedStretch
    {
        public int[] Lanes;
        public float[] From, To;
    }

    /// <summary>
    /// One lane of a road: a one-way strip for vehicles, or a sidewalk walked
    /// both ways. Runs from <see cref="From"/> to <see cref="To"/> (intersection ids).
    /// </summary>
    public sealed class Lane
    {
        public int Id { get; internal set; }
        public LaneKind Kind { get; internal set; }
        public int From { get; internal set; }
        public int To { get; internal set; }
        public Polyline Path { get; internal set; }

        /// <summary>Metres per second.</summary>
        public float SpeedLimit { get; internal set; }

        /// <summary>
        /// The lower limit heavy goods vehicles and buses keep to, from the road class's
        /// <c>heavy_speed_limit</c>, in metres per second; 0 when they keep to <see cref="SpeedLimit"/>.
        /// </summary>
        public float HeavySpeedLimit { get; internal set; }

        /// <summary>Tram track: its curves that are run slower than <see cref="SpeedLimit"/> (#1308), metres along the lane, in order; null when none.</summary>
        public IReadOnlyList<Rail.SpeedStretch> Curves { get; internal set; }

        /// <summary>
        /// The class of the lane's road (issue #431), for vehicles that prefer some roads to
        /// others (coaches keep to motorways and main roads, <see cref="Transit.CoachLinks.RoadClassCost"/>);
        /// <see cref="Roads.Lanes.RoadClass.Local"/> for lanes not built from a road.
        /// </summary>
        public Roads.Lanes.RoadClass RoadClass { get; internal set; }

        /// <summary>Optional id of the road segment this lane belongs to, for the road code's own bookkeeping.</summary>
        public long RoadId { get; internal set; }

        /// <summary>Parking lanes: how the bays are laid out and which are reserved.</summary>
        public OpenSquare.Core.Transport.KerbParking Kerb { get; internal set; }

        /// <summary>Parking lanes: the stretches where no car parks because a tram's body sweeps over them on a curve (#1291); null for none.</summary>
        public IReadOnlyList<OpenSquare.Core.Transport.KerbStretch> NoParking { get; internal set; }

        /// <summary>
        /// A turn pocket: the lane it widens out of before the junction, -1 for every
        /// other lane. Both start at the same place and share the way until the taper,
        /// so turns into either merge. Nothing starts or ends a trip on a pocket.
        /// </summary>
        public int PocketOf { get; internal set; } = -1;

        /// <summary>
        /// A turn pocket: metres along from which vehicles may change between it and the lane it
        /// widens out of (the start of its taper, #563); they reach it only so. 0 for other lanes.
        /// </summary>
        public float PocketChangeFrom { get; internal set; }

        /// <summary>
        /// Tram track buses use too (#1558, C2): along an island stop they call at, buses change into it from the lane
        /// beside it before the boarding and back after. False for every other lane.
        /// </summary>
        public bool TakesBuses { get; internal set; }

        /// <summary>A track that <see cref="TakesBuses"/>: the stretch along it, metres from its start, where buses neither change in nor out (the boarding).</summary>
        public float BusBoardingFrom { get; internal set; }
        public float BusBoardingTo { get; internal set; }

        /// <summary>A track that <see cref="TakesBuses"/> only past the crossing at the end of an island's street (#1567): buses run on along it from there to change off it, never onto it, and do not stop on it.</summary>
        public bool BusesLeaveOnly { get; internal set; }

        /// <summary>A track buses call on that runs on into one they may leave by (<see cref="BusesLeaveOnly"/>, #1567): they come off there rather than over the island's end.</summary>
        public bool BusesLeaveBeyond { get; internal set; }

        public float Length => Path.Length;

        /// <summary>
        /// How far before its end the lane's vehicles stop for the junction, metres: at the near edge of the stop or
        /// give-way line painted across it (#1625, <see cref="Roads.Lanes.ApproachLines"/>). 0 where nothing is painted:
        /// they stop where the lane ends.
        /// </summary>
        public float StopBack { get; internal set; }

        /// <summary>
        /// Whether a roundabout's entry leaves room for a car on the ring though no line is painted across it, as those with a
        /// line do: a short link between two roundabouts (#1625, <see cref="Roads.Lanes.ApproachLaneLine.ShortLink"/>).
        /// </summary>
        public bool LeavesRingRoom { get; internal set; }

        /// <summary>Turns attached at this lane's start.</summary>
        public IReadOnlyList<int> TurnsAtStart => StartTurns;

        /// <summary>Turns attached at this lane's end.</summary>
        public IReadOnlyList<int> TurnsAtEnd => EndTurns;

        public bool IsWalkway => Kind == LaneKind.Sidewalk || Kind == LaneKind.Shoulder;

        /// <summary>
        /// Whether a live wire runs over it: trolleybus wires over a road's
        /// vehicle lanes (the poles reach across the carriageway), the contact
        /// wire over tram track. Set by the road code.
        /// </summary>
        public bool Wired { get; internal set; }

        /// <summary>Track: its gauge in millimetres, 0 for a central guide rail (#1307); <see cref="Rail.TrackGauges.Unset"/> for none given, which trams take for standard gauge.</summary>
        public int GaugeMm { get; internal set; } = Rail.TrackGauges.Unset;

        /// <summary>
        /// Tram track that came with a city import (#1272, #1319): the real trams climb it, whatever slope its ground has here.
        /// A mapped city's heights are a surface 30 m coarse with its roofs in it, so a street between houses comes out
        /// two or three times as steep as it is.
        /// </summary>
        public bool MappedTrack { get; internal set; }

        /// <summary>A tram's turning loop beyond the map's edge (#1323, <see cref="Roads.Lanes.TramEdgeLinks"/>): run through, never stopped on.</summary>
        public bool EdgeLoop { get; internal set; }

        /// <summary>Railway track: the kind of line it is (<see cref="Rail.RailKind"/> + 1), 0 for anything else.</summary>
        public byte RailKind { get; internal set; }

        /// <summary>Railway track with a conductor rail beside it (third-rail trains draw from it).</summary>
        public bool ThirdRail { get; internal set; }

        /// <summary>A gauge changer: only variable-gauge trains pass, changing from one of their gauges to the other.</summary>
        public bool GaugeChanger { get; internal set; }

        /// <summary>Railway track equipped for rubber-tyred trains (#1189): rolling tracks and guide bars beside its rails.</summary>
        public bool RubberTyred { get; internal set; }

        /// <summary>Maglev track laid as a trough (#1178): only trough maglevs run on it.</summary>
        public bool Trough { get; internal set; }

        /// <summary>
        /// Railway track drawn as a tube (#1179, a vacuum tube), and whether its vehicles are hidden
        /// in it: a closed tube's (<see cref="Rail.TubeView.HidesPods"/>; none is glazed in a tunnel).
        /// For the drawing only: the simulation runs the same either way.
        /// </summary>
        public bool InTube { get; internal set; }
        public bool ClosedTube { get; internal set; }

        /// <summary>
        /// Railway track: the power system of its wire or conductor rail (#932: 25 kV 50 Hz,
        /// 1.5 kV DC...), from its rail preset; none when it has neither, or for a lane
        /// built without one (then any train for its wire or rail fits, as before).
        /// </summary>
        public Rail.PowerSystem Power { get; internal set; }

        /// <summary>
        /// The lane just to its left (seen the way it runs) on the same carriageway, going
        /// the same way between the same junctions, that a vehicle could change into; -1
        /// for none. Driving and bus lanes only. Worked out by <see cref="TrafficNetworkBuilder.Build"/>.
        /// </summary>
        public int LeftLane { get; internal set; } = -1;

        /// <summary>The lane just to its right, as <see cref="LeftLane"/>; -1 for none.</summary>
        public int RightLane { get; internal set; } = -1;

        /// <summary>
        /// Vehicles may not change into or out of this lane (a solid line: tunnels).
        /// Routes then keep to the lane they entered it by.
        /// </summary>
        public bool NoLaneChange { get; internal set; }

        /// <summary>
        /// Metres along the lane before which vehicles may not change out of it (#1679): a tunnel's solid line, broken
        /// on the last stretch before a junction below ground, where drivers must reach the lane of their turn. 0: from its start.
        /// </summary>
        public float ChangesFrom { get; internal set; }

        /// <summary>
        /// Sides vehicles may not change to out of this lane, as its drivers see them (a
        /// solid line on that side: OSM's change:lanes, issue #566). Changing into it is
        /// still allowed from a neighbour without its own ban.
        /// </summary>
        public Roads.Lanes.LaneChangeBan ChangeBan { get; internal set; }

        /// <summary>
        /// Bicycles may not ride here although the lane's kind lets them (a motorway's
        /// carriageway, <see cref="BikeRules.BikesBarred"/>). Set by the road code.
        /// </summary>
        public bool NoBikes { get; internal set; }

        /// <summary>
        /// Road vehicles kept off this lane although its kind lets their mode on (issue #166):
        /// lorries out of a motorway's overtaking lane (<see cref="LorryRules"/>). Bicycles
        /// keep to <see cref="NoBikes"/>. Routes never lead a vehicle of these classes onto
        /// the lane, by a turn or a lane change, and it does not change into it; one that
        /// starts on it may drive off it. Set by the road code.
        /// </summary>
        public VehicleClasses ClosedTo { get; internal set; }

        /// <summary>Sidewalks: how wide it is, metres (0 when unknown), so motorcycles know which pavements have room for them (issue #935).</summary>
        public float PavementMetres { get; internal set; }

        /// <summary>
        /// Road vehicles let onto this lane although its kind keeps their mode off (issue #935): motorcycles
        /// on a bus lane signed for them. Set by the road code; they must be of a class told by the profile
        /// (<see cref="TrafficNetwork.Allows(Lane, TravelMode, VehicleClasses)"/>).
        /// </summary>
        public VehicleClasses OpenTo { get; internal set; }

        /// <summary>
        /// Road vehicles that may use this lane only to reach or leave a place on it (issue #167):
        /// lorries on a road or in a district banned to through lorries (<see cref="LorryBans"/>,
        /// <see cref="LorryBan.ExceptAccess"/>). Routes of these classes pay
        /// <see cref="LorryBans.AccessPenaltySeconds"/> to enter it from a lane that is not, so
        /// only those bound for (or starting) there drive in. Set by the road code.
        /// </summary>
        public VehicleClasses AccessOnlyFor { get; internal set; }

        /// <summary>
        /// The tallest vehicle that fits on this lane, metres; 0 for no limit (#1679, a tunnel with two decks). Lorries and
        /// buses are closed out of it by class; fire engines and other tall service vehicles, which drive as cars, by this.
        /// </summary>
        public float MaxHeight { get; internal set; }

        /// <summary>Whether a fire engine or a refuse lorry fits: some 3.3 m high, with a little room over it.</summary>
        public bool FitsTall => MaxHeight <= 0f || MaxHeight >= 3.5f;

        /// <summary>
        /// Time gap road vehicles keep on this lane against the open road (1; longer in
        /// tunnels, from <c>TunnelRules.HeadwayBp</c>). Multiplies the weather's factor.
        /// </summary>
        public float HeadwayFactor { get; internal set; } = 1f;

        /// <summary>A sign at the signals at this lane's end about turning on red (#563), over its junction's; none for that.</summary>
        public TurnOnRedSign TurnOnRedSign { get; internal set; }

        /// <summary>
        /// Steepest slope along the lane, rise per thousand, measured over
        /// <see cref="GradeWindowMetres"/> so short bumps do not count.
        /// </summary>
        public int GradePermille
        {
            get
            {
                if (m_Grade < 0)
                {
                    m_Grade = SteepestGrade(Path);
                }

                return m_Grade;
            }
        }

        /// <summary>
        /// The lane's road lies on the ground (#1329), which <see cref="Path"/>'s heights only come near on a long road
        /// over a hill: traffic is drawn on the ground. Where it is off the ground (a deck, a tunnel) the path's heights hold.
        /// </summary>
        public bool OnSurface { get; internal set; }

        /// <summary>
        /// How far over its road's line the surface it runs on lies, metres (#1746, <see cref="Roads.RoadSurfaceLevels"/>):
        /// a carriageway's asphalt, a pavement a kerb higher, the paving a street's tram track lies in. For the drawing
        /// only, so wheels and feet stand on the road and not in it; trams and trains are drawn at the line all the same
        /// (<see cref="Roads.RoadSurfaceLevels.RunsAtTheLine"/>). 0 for a lane that is no drawn road's (a plaza's
        /// walkway, a lift, a landmark's deck): what is on it is drawn at its path or on the ground. Set by the road code.
        /// </summary>
        public float SurfaceOverLine { get; internal set; }

        /// <summary>Traffic on it keeps to the other side than the map's (#1729, <see cref="TrafficNetwork.NearSideOf"/>).</summary>
        public bool OtherSide { get; internal set; }

        /// <summary>How much mud the lane's unpaved surface makes after rain (#1138, <see cref="OpenSquare.Core.Sky.RoadMud"/>).</summary>
        public OpenSquare.Core.Sky.MudClass Mud { get; internal set; }

        /// <summary>Length over which <see cref="GradePermille"/> is measured, metres.</summary>
        public const float GradeWindowMetres = 20f;

        int m_Grade = -1;

        static int SteepestGrade(Polyline path)
        {
            float steepest = 0f;
            int n = path.PointCount;
            int j = 0;
            for (int i = 0; i < n - 1; i++)
            {
                j = math.max(j, i + 1);
                while (j < n - 1 && math.distance(path[i].xz, path[j].xz) < GradeWindowMetres)
                {
                    j++;
                }

                float run = math.distance(path[i].xz, path[j].xz);
                if (run >= 1f)
                {
                    steepest = math.max(steepest, math.abs(path[j].y - path[i].y) / run);
                }

                if (j == n - 1)
                {
                    break;
                }
            }

            return (int)math.round(steepest * 1000f);
        }

        internal readonly List<int> StartTurns = new();
        internal readonly List<int> EndTurns = new();
    }

    /// <summary>
    /// A movement through an intersection, from the end of one lane to the start
    /// of another (vehicles), or between two sidewalk ends (pedestrians, who may
    /// walk it either way).
    /// </summary>
    public sealed class Turn
    {
        public int Id { get; internal set; }
        public int Intersection { get; internal set; }
        public TurnKind Kind { get; internal set; }
        public int FromLane { get; internal set; }

        /// <summary>Whether the turn starts at the end of <see cref="FromLane"/> (always for vehicles).</summary>
        public bool FromLaneEnd { get; internal set; }

        public int ToLane { get; internal set; }

        /// <summary>Whether the turn ends at the start of <see cref="ToLane"/> (always for vehicles).</summary>
        public bool ToLaneStart { get; internal set; }

        public Polyline Path { get; internal set; }
        public float SpeedLimit { get; internal set; }
        public float Length => Path.Length;
        public bool IsWalking => Kind == TurnKind.Crosswalk || Kind == TurnKind.SidewalkCorner;

        /// <summary>
        /// For a <see cref="TurnKind.Crosswalk"/>: a zebra. False for a crossing without
        /// markings, where people may cross but have no priority.
        /// </summary>
        public bool Marked { get; internal set; }

        /// <summary>
        /// Vehicles the turn is closed to (a turn ban for some vehicles only, issue #161);
        /// none for a turn open to every vehicle its lanes take. A turn banned for every
        /// vehicle is not in the network at all.
        /// </summary>
        public VehicleClasses ClosedTo { get; internal set; }

        /// <summary>
        /// A track turn's curve radius, metres (#1258): a tram or train whose tightest curve is wider
        /// (its asset's <c>min_curve_radius_m</c>) cannot take it. Infinite for straight track and
        /// anything but track.
        /// </summary>
        public float TrackRadius { get; internal set; } = float.PositiveInfinity;

        /// <summary>Turns at the same intersection that may not be used at the same time as this one.</summary>
        public IReadOnlyCollection<int> Conflicts => ConflictSet;

        public bool ConflictsWith(int turn) => ConflictSet.Contains(turn);

        internal readonly HashSet<int> ConflictSet = new();
    }

    /// <summary>A junction (or a road end) where lanes meet.</summary>
    public sealed class Intersection
    {
        public int Id { get; internal set; }
        public float3 Position { get; internal set; }
        public IntersectionControl Control { get; internal set; }

        /// <summary>For <see cref="IntersectionControl.Signal"/>.</summary>
        public SignalPlan Signals { get; internal set; }

        /// <summary>For <see cref="IntersectionControl.StopSign"/>: incoming lanes that must stop.</summary>
        public IReadOnlyCollection<int> StopLanes => StopLaneSet;

        public IReadOnlyList<int> Turns => TurnList;

        public bool MustStop(int lane) => StopLaneSet.Contains(lane);

        /// <summary>
        /// For <see cref="IntersectionControl.StopSign"/> and <see cref="IntersectionControl.Roundabout"/>:
        /// incoming lanes that give way without stopping first (a yield sign, a roundabout's
        /// entries). The lanes in neither set have priority.
        /// </summary>
        public IReadOnlyCollection<int> YieldLanes => YieldLaneSet;

        public bool MustYield(int lane) => YieldLaneSet.Contains(lane);

        /// <summary>
        /// For <see cref="IntersectionControl.Roundabout"/>: true where entering traffic
        /// goes first, so the ring's lanes are the <see cref="YieldLanes"/>.
        /// </summary>
        public bool RingGivesWay { get; internal set; }

        /// <summary>How long a vehicle stands at a stop line here, in ticks; 0 for the usual full stop. Toll booths stop longer.</summary>
        public int StopTicks { get; internal set; }

        /// <summary>Toll each vehicle passing through pays, in cents; 0 where there is none.</summary>
        public int TollCents { get; internal set; }

        /// <summary>The classes of the roads that meet at a toll: they say whose it is. Null or empty elsewhere.</summary>
        public IReadOnlyList<Roads.Lanes.RoadClass> TollRoads { get; internal set; }

        /// <summary>
        /// Whether the toll here is the municipality's (issue #1788): of the
        /// roads that meet, none is the state's or another owner's, now. It
        /// follows the rule for who may set a toll (docs/ROADS.md).
        /// </summary>
        public bool TollIsTheCitys
        {
            get
            {
                if (TollRoads == null) return true;
                for (int k = 0; k < TollRoads.Count; k++)
                {
                    if (Roads.RoadCostRules.Current.OwnerOf(TollRoads[k]) != Transport.TransportOwner.Municipal) return false;
                }

                return true;
            }
        }

        /// <summary>For <see cref="IntersectionControl.Signal"/>: a sign allowing or forbidding turning on red here, over the ruleset's rule.</summary>
        public TurnOnRedSign TurnOnRedSign { get; internal set; }

        /// <summary>The player's transit priority here (#430): as the ruleset says unless set. Not a route cost.</summary>
        public TransitPrioritySetting TransitPriority { get; internal set; }

        internal readonly HashSet<int> StopLaneSet = new();
        internal readonly HashSet<int> YieldLaneSet = new();
        internal readonly List<int> TurnList = new();
    }

    /// <summary>
    /// The network traffic moves on: lanes, turns and intersections, numbered
    /// from 0. Built once by <see cref="TrafficNetworkBuilder"/> and then read
    /// only; the road code rebuilds it when the roads change. This is the
    /// interface between the road and lane model and the movement code.
    /// </summary>
    public sealed class TrafficNetwork
    {
        internal readonly List<Lane> LaneList = new();
        internal readonly List<Turn> TurnList = new();
        internal readonly List<Intersection> IntersectionList = new();

        public IReadOnlyList<Lane> Lanes => LaneList;
        public IReadOnlyList<Turn> Turns => TurnList;
        public IReadOnlyList<Intersection> Intersections => IntersectionList;

        /// <summary>Rule for uncontrolled intersections, from the ruleset.</summary>
        public PriorityRule Priority { get; internal set; } = PriorityRule.YieldToRight;

        /// <summary>Whether vehicles give way to pedestrians waiting at uncontrolled crossings, from the ruleset.</summary>
        public bool PedestriansFirstAtCrossings { get; internal set; } = true;

        /// <summary>Whether vehicles may turn to the near side on red, from the ruleset.</summary>
        public TurnOnRedRule TurnOnRed { get; internal set; } = TurnOnRedRule.Never;

        /// <summary>The turn that keeps to the kerb, which turning on red allows: right where traffic keeps right, left where it keeps left. The map's; <see cref="NearSideOf"/> tells a lane's.</summary>
        public TurnKind NearSideTurn { get; internal set; } = TurnKind.Right;

        /// <summary>The turn that keeps to the kerb for drivers on a lane, by the side its road keeps to (#1729).</summary>
        public TurnKind NearSideOf(int lane) =>
            !LaneList[lane].OtherSide ? NearSideTurn : NearSideTurn == TurnKind.Left ? TurnKind.Right : TurnKind.Left;

        /// <summary>
        /// The single-track sections of its tram track by lane (#1263), the blocks tram signals hold trams
        /// apart with (#1259); set by the lane network's adapter, <see cref="TramBlockMap.None"/> otherwise.
        /// </summary>
        public TramBlockMap TramBlocks { get; set; } = TramBlockMap.None;

        /// <summary>
        /// Where lanes run on the same path past a tram stop (#1286): the lanes a boarding cape takes over the
        /// track beside it, or a lane an island takes over the next. Set by the lane network's adapter.
        /// </summary>
        public IReadOnlyList<SharedStretch> SharedStretches { get; private set; } = Array.Empty<SharedStretch>();

        /// <summary>Gives lanes the paths they take past the tram stops in their street, and where they share them (#1286). Their neighbours, turns and numbers stay as built.</summary>
        public void BendLanes(IReadOnlyList<(int lane, Polyline path)> paths, IReadOnlyList<SharedStretch> shared)
        {
            foreach ((int lane, Polyline path) in paths) LaneList[lane].Path = path;
            SharedStretches = shared ?? Array.Empty<SharedStretch>();
        }

        /// <summary>Whether a vehicle facing red at a signalled <paramref name="intersection"/> may make <paramref name="turn"/> after stopping.</summary>
        public bool MayTurnOnRed(Intersection intersection, Turn turn)
        {
            if (turn.IsWalking || turn.Kind != NearSideOf(turn.FromLane))
            {
                return false;
            }

            // The approach's own sign (#563), else the junction's, else the ruleset's rule.
            TurnOnRedSign sign = LaneList[turn.FromLane].TurnOnRedSign;
            return (sign != TurnOnRedSign.None ? sign : intersection.TurnOnRedSign) switch
            {
                TurnOnRedSign.Allowed => true,
                TurnOnRedSign.Forbidden => false,
                // Into a road of the other side (#1729) the turn crosses the traffic coming out of it: only where a sign allows it.
                _ => TurnOnRed == TurnOnRedRule.NearSideAfterStop && LaneList[turn.FromLane].OtherSide == LaneList[turn.ToLane].OtherSide,
            };
        }

        /// <summary>Highest speed limit anywhere, for the pathfinder's estimate.</summary>
        public float MaxSpeed { get; internal set; }

        /// <summary>Number of things an agent can be on: every lane, then every turn.</summary>
        public int TraversableCount => LaneList.Count + TurnList.Count;

        public int LaneTraversable(int lane) => lane;
        public int TurnTraversable(int turn) => LaneList.Count + turn;
        public bool IsTurnTraversable(int traversable) => traversable >= LaneList.Count;
        public int TurnOf(int traversable) => traversable - LaneList.Count;

        public Polyline PathOf(int traversable) =>
            traversable < LaneList.Count ? LaneList[traversable].Path : TurnList[traversable - LaneList.Count].Path;

        /// <summary>Whether a lane lies on the ground (<see cref="Lane.OnSurface"/>), or a turn between two that do (#1329).</summary>
        public bool OnSurface(int traversable)
        {
            if (traversable < 0 || traversable >= LaneList.Count + TurnList.Count) return false;
            if (traversable < LaneList.Count) return LaneList[traversable].OnSurface;
            Turn turn = TurnList[traversable - LaneList.Count];
            return LaneList[turn.FromLane].OnSurface && LaneList[turn.ToLane].OnSurface;
        }

        /// <summary>
        /// How far over its road's line the surface under <paramref name="at"/> lies, metres (#1746): a lane's own
        /// (<see cref="Lane.SurfaceOverLine"/>); on a crossing the pavement as far as each kerb and the carriageway
        /// between, down the dropped kerbs' ramps (<see cref="Roads.RoadSurfaceLevels.OnCrossing"/>); through any other
        /// turn from its first lane's level to its second's. <paramref name="at"/> is a point of the lane or turn's
        /// path, as drawn; only its place on the map counts.
        /// </summary>
        public float SurfaceOverLine(int traversable, float3 at)
        {
            if (traversable < 0 || traversable >= LaneList.Count + TurnList.Count) return 0f;
            if (traversable < LaneList.Count) return LaneList[traversable].SurfaceOverLine;
            Turn turn = TurnList[traversable - LaneList.Count];
            Lane from = LaneList[turn.FromLane], to = LaneList[turn.ToLane];
            if (turn.Kind != TurnKind.Crosswalk && from.SurfaceOverLine == to.SurfaceOverLine) return from.SurfaceOverLine;
            // How far along the turn the point is, by how far it is from each end: a crossing is nearly straight.
            Polyline path = turn.Path;
            float before = math.distance(at.xz, path[0].xz), after = math.distance(at.xz, path[path.PointCount - 1].xz);
            float share = before + after > 1e-4f ? before / (before + after) : 0f;
            // A crossing between two walkways that are no road's (both 0) lies as they do.
            if (turn.Kind != TurnKind.Crosswalk || (from.SurfaceOverLine <= 0f && to.SurfaceOverLine <= 0f))
            {
                return Roads.RoadSurfaceLevels.Between(from.SurfaceOverLine, to.SurfaceOverLine, share);
            }

            return Roads.RoadSurfaceLevels.OnCrossing(share * path.Length, path.Length,
                from.SurfaceOverLine, from.PavementMetres, to.SurfaceOverLine, to.PavementMetres);
        }

        public float LengthOf(int traversable) => PathOf(traversable).Length;

        public float SpeedLimitOf(int traversable) =>
            traversable < LaneList.Count ? LaneList[traversable].SpeedLimit : TurnList[traversable - LaneList.Count].SpeedLimit;

        /// <summary>The time-gap factor on a lane (<see cref="Lane.HeadwayFactor"/>); 1 through junctions.</summary>
        public float HeadwayFactorOf(int traversable) =>
            traversable >= 0 && traversable < LaneList.Count ? LaneList[traversable].HeadwayFactor : 1f;

        // ------------------------------------------------------------ waits at lane signals (issue #926)

        float[] m_EntryWait;

        /// <summary>Whether any lane has signals routes expect to wait at to enter it (<see cref="SetEntryWait"/>).</summary>
        public bool HasEntryWaits => m_EntryWait != null;

        /// <summary>The seconds a route expects to wait at the signals to enter a lane (a road taken in turns); 0 for most lanes.</summary>
        public float EntryWaitOf(int lane) => m_EntryWait != null && lane >= 0 && lane < m_EntryWait.Length ? m_EntryWait[lane] : 0f;

        /// <summary>
        /// Sets the expected wait to enter a lane (issue #926: the signals at either end of a road taken
        /// in turns), set by the road code as the network is built, before any route is found on it.
        /// </summary>
        public void SetEntryWait(int lane, float seconds)
        {
            if (lane < 0 || lane >= LaneList.Count) return;
            m_EntryWait ??= new float[LaneList.Count];
            m_EntryWait[lane] = math.max(0f, seconds);
        }

        // ------------------------------------------------------------ water on the streets

        int[] m_WaterMm;

        /// <summary>Lanes with water on them now.</summary>
        public int WetLanes { get; private set; }

        /// <summary>Changes whenever the water on any lane changes, so traffic knows to look again.</summary>
        public uint WaterRevision { get; private set; }

        /// <summary>Millimetres of water standing on a lane (0 when dry).</summary>
        public int WaterOn(int lane) => m_WaterMm == null ? 0 : m_WaterMm[lane];

        /// <summary>
        /// Sets the water standing on a lane (from the storm drains, see
        /// <see cref="StreetFlooding"/>). Unlike the lanes themselves this
        /// changes on a built network, with the weather. Turns take the water
        /// of their intersection (<see cref="SetJunctionWater"/>).
        /// </summary>
        public void SetWater(int lane, int depthMm)
        {
            depthMm = Math.Max(0, depthMm);
            if (m_WaterMm == null)
            {
                if (depthMm == 0)
                {
                    return;
                }

                m_WaterMm = new int[LaneList.Count];
            }

            int before = m_WaterMm[lane];
            if (before == depthMm)
            {
                return;
            }

            WetLanes += (depthMm > 0 ? 1 : 0) - (before > 0 ? 1 : 0);
            m_WaterMm[lane] = depthMm;
            WaterRevision++;
        }

        int[] m_JunctionWaterMm;

        /// <summary>Intersections with water standing in them now.</summary>
        public int WetJunctions { get; private set; }

        /// <summary>Whether any lane or junction has water on it (else the flood checks can be skipped).</summary>
        public bool IsWet => WetLanes > 0 || WetJunctions > 0;

        /// <summary>Millimetres of water standing in an intersection (0 when dry).</summary>
        public int JunctionWaterOn(int intersection) => m_JunctionWaterMm == null ? 0 : m_JunctionWaterMm[intersection];

        /// <summary>
        /// Sets the water standing in an intersection (from the streets meeting
        /// there, see <see cref="StreetFlooding.JunctionDepthsUm"/>). Every turn
        /// through it, crossings included, wades through it.
        /// </summary>
        public void SetJunctionWater(int intersection, int depthMm)
        {
            depthMm = Math.Max(0, depthMm);
            if (m_JunctionWaterMm == null)
            {
                if (depthMm == 0)
                {
                    return;
                }

                m_JunctionWaterMm = new int[IntersectionList.Count];
            }

            int before = m_JunctionWaterMm[intersection];
            if (before == depthMm)
            {
                return;
            }

            WetJunctions += (depthMm > 0 ? 1 : 0) - (before > 0 ? 1 : 0);
            m_JunctionWaterMm[intersection] = depthMm;
            WaterRevision++;
        }

        /// <summary>Millimetres of water on a lane, or in the intersection of a turn.</summary>
        public int WaterOnTraversable(int traversable)
        {
            if (traversable < LaneList.Count)
            {
                return m_WaterMm == null || traversable < 0 ? 0 : m_WaterMm[traversable];
            }

            return m_JunctionWaterMm == null ? 0 : m_JunctionWaterMm[TurnList[traversable - LaneList.Count].Intersection];
        }

        // ------------------------------------------------------------ snow on the streets

        short[] m_SnowLossPermille;

        /// <summary>Changes whenever the snow on any lane changes.</summary>
        public uint SnowRevision { get; private set; }

        /// <summary>
        /// Changes whenever an intersection's control, stop or give-way lanes or toll change
        /// (the costs the pathfinder gives turns), so cached route costs know to look again.
        /// </summary>
        public uint ControlRevision { get; private set; }

        /// <summary>Speed the snow and ice on a lane take from road users, thousandths (0 when clear).</summary>
        public int SnowLossOn(int lane) => m_SnowLossPermille == null ? 0 : m_SnowLossPermille[lane];

        /// <summary>
        /// Sets the speed the snow or ice on a lane takes from road users, in
        /// thousandths (from <c>RoadSnow.SpeedLossPermille</c>). Changes on a
        /// built network with the weather and the winter service; turns stay clear.
        /// </summary>
        public void SetSnowLoss(int lane, int lossPermille)
        {
            lossPermille = Math.Max(0, Math.Min(900, lossPermille));
            if (m_SnowLossPermille == null)
            {
                if (lossPermille == 0)
                {
                    return;
                }

                m_SnowLossPermille = new short[LaneList.Count];
            }

            if (m_SnowLossPermille[lane] == lossPermille)
            {
                return;
            }

            m_SnowLossPermille[lane] = (short)lossPermille;
            SnowRevision++;
        }

        /// <summary>
        /// The share of its free speed the snow on a lane leaves a road user: all
        /// of the loss for cars, buses and bikes, half for people on foot, none
        /// for trams and trains (as for the weather). 1 on turns and clear lanes.
        /// </summary>
        public float SnowSpeedOf(int traversable, TravelMode mode) => SnowOnlySpeedOf(traversable, mode) * MudSpeedOf(traversable, mode);

        // ------------------------------------------------------------ mud on unpaved lanes (#1138)

        /// <summary>The mud on the ground now, 0 to 1 (<see cref="OpenSquare.Core.Sky.RoadMud.Level"/>); the same on every unpaved lane, by its class.</summary>
        public float MudLevel { get; private set; }

        /// <summary>Sets the mud level; free speeds are worked out again when it changes.</summary>
        public void SetMudLevel(float level)
        {
            level = Math.Max(0f, Math.Min(1f, level));
            if (level == MudLevel)
            {
                return;
            }

            MudLevel = level;
            SnowRevision++;
        }

        /// <summary>
        /// The share of its speed a lane's mud leaves a road user: cars, buses, bikes and
        /// people on foot all keep half on dirt in full mud (a quarter of that loss on gravel),
        /// and people on foot are a little slower on dry dirt and gravel too. 1 for trams
        /// and trains, for paved lanes and for turns.
        /// </summary>
        public float MudSpeedOf(int traversable, TravelMode mode)
        {
            if (traversable >= LaneList.Count || LaneList[traversable].Mud == OpenSquare.Core.Sky.MudClass.None)
            {
                return 1f;
            }

            OpenSquare.Core.Sky.MudClass surface = LaneList[traversable].Mud;
            bool slows = mode == TravelMode.Car || mode == TravelMode.Bus || mode == TravelMode.Bike || mode == TravelMode.Walk;
            float f = OpenSquare.Core.Sky.RoadMud.SpeedFactor(MudLevel, surface, slows);
            return mode == TravelMode.Walk ? f * OpenSquare.Core.Sky.RoadMud.DryWalkFactor(surface) : f;
        }

        float SnowOnlySpeedOf(int traversable, TravelMode mode)
        {
            if (m_SnowLossPermille == null || traversable >= LaneList.Count || m_SnowLossPermille[traversable] == 0)
            {
                return 1f;
            }

            float loss = m_SnowLossPermille[traversable] * 0.001f;
            return mode switch
            {
                TravelMode.Car or TravelMode.Bus or TravelMode.Bike => 1f - loss,
                TravelMode.Walk => 1f - 0.5f * loss,
                _ => 1f,
            };
        }

        // ------------------------------------------------------------ worn roads

        short[] m_WearLossPermille;

        /// <summary>Speed a road's wear takes from road users on a lane, thousandths (0 on a road in fair condition).</summary>
        public int WearLossOn(int lane) => m_WearLossPermille == null ? 0 : m_WearLossPermille[lane];

        /// <summary>Changes whenever the wear on any lane changes (free speeds kept by the traffic are worked out again, #565).</summary>
        public uint WearRevision { get; private set; }

        /// <summary>
        /// Sets the speed the wear of its road (potholes, ruts) takes from road
        /// users on a lane, in thousandths (from <c>RoadWear.SpeedLossPermille</c>).
        /// Turns stay smooth.
        /// </summary>
        public void SetWearLoss(int lane, int lossPermille)
        {
            lossPermille = Math.Max(0, Math.Min(900, lossPermille));
            if (m_WearLossPermille == null)
            {
                if (lossPermille == 0)
                {
                    return;
                }

                m_WearLossPermille = new short[LaneList.Count];
            }

            if (m_WearLossPermille[lane] == lossPermille)
            {
                return;
            }

            m_WearLossPermille[lane] = (short)lossPermille;
            WearRevision++;
        }

        /// <summary>
        /// The share of its free speed a worn road leaves a road user: all of the
        /// loss for cars and buses, as much again for bikes (capped), none for
        /// people on foot, trams and trains. 1 on turns and roads in fair condition.
        /// </summary>
        public float WearSpeedOf(int traversable, TravelMode mode)
        {
            if (m_WearLossPermille == null || traversable >= LaneList.Count || m_WearLossPermille[traversable] == 0)
            {
                return 1f;
            }

            float loss = m_WearLossPermille[traversable] * 0.001f;
            return mode switch
            {
                TravelMode.Car or TravelMode.Bus => 1f - loss,
                TravelMode.Bike => Math.Max(0.3f, 1f - 1.5f * loss),
                _ => 1f,
            };
        }

        /// <summary>Who wades, for a travel mode (lorries count as cars for now).</summary>
        public static Wader WaderOf(TravelMode mode) => mode switch
        {
            TravelMode.Walk => Wader.Walk,
            TravelMode.Bike => Wader.Bike,
            TravelMode.Bus or TravelMode.Train or TravelMode.Tram => Wader.Bus,
            _ => Wader.Car,
        };

        /// <summary>Whether water closes a lane, or a turn (the water in its intersection), to <paramref name="mode"/>.</summary>
        public bool IsFloodedFor(int traversable, TravelMode mode)
        {
            int water = WaterOnTraversable(traversable);
            return water > 0 && !StreetFlooding.Passable(WaderOf(mode), water);
        }

        /// <summary>The speed limit of a lane or turn for <paramref name="mode"/>, lowered by any water on it (in its intersection, for a turn).</summary>
        public float SpeedLimitOf(int traversable, TravelMode mode)
        {
            float limit = SpeedLimitOf(traversable);
            int water = WaterOnTraversable(traversable);
            if (water == 0)
            {
                return limit;
            }

            return Math.Min(limit, StreetFlooding.SpeedCap(WaderOf(mode), water));
        }

        /// <summary>
        /// The speed limit of a lane or turn for <paramref name="mode"/>, lowered by any
        /// water on it and, for a <paramref name="heavy"/> vehicle (a lorry, a bus, a
        /// coach), by the lane's <see cref="Lane.HeavySpeedLimit"/>.
        /// </summary>
        public float SpeedLimitOf(int traversable, TravelMode mode, bool heavy)
        {
            float limit = SpeedLimitOf(traversable, mode);
            if (heavy && traversable < LaneList.Count)
            {
                float h = LaneList[traversable].HeavySpeedLimit;
                if (h > 0f)
                {
                    limit = Math.Min(limit, h);
                }
            }

            return limit;
        }

        /// <summary>
        /// Puts signals at an intersection. Intersection control is a setting the
        /// player edits, so it can change on a built network; agents already in
        /// the junction finish their movement.
        /// </summary>
        public void SetSignals(int intersection, SignalPlan plan)
        {
            plan.Validate(this, intersection);
            Intersection i = IntersectionList[intersection];
            ControlRevision++;
            i.Control = IntersectionControl.Signal;
            i.Signals = plan;
            i.StopLaneSet.Clear();
            i.YieldLaneSet.Clear();
            i.StopTicks = 0;
        }

        /// <summary>Stop signs on the given incoming lanes; the other lanes have priority.</summary>
        public void SetStopSigns(int intersection, IEnumerable<int> stopLanes) =>
            SetPriority(intersection, stopLanes, System.Array.Empty<int>());

        /// <summary>
        /// A priority junction: vehicles on <paramref name="stopLanes"/> stop and then give
        /// way, those on <paramref name="yieldLanes"/> give way without stopping, and the
        /// rest (the major road) go first.
        /// </summary>
        public void SetPriority(int intersection, IEnumerable<int> stopLanes, IEnumerable<int> yieldLanes)
        {
            Intersection i = IntersectionList[intersection];
            ControlRevision++;
            i.Control = IntersectionControl.StopSign;
            i.Signals = null;
            i.StopLaneSet.Clear();
            i.YieldLaneSet.Clear();
            i.StopTicks = 0;
            foreach (int lane in stopLanes)
            {
                CheckIncoming(intersection, lane);
                i.StopLaneSet.Add(lane);
            }

            foreach (int lane in yieldLanes)
            {
                CheckIncoming(intersection, lane);
                if (!i.StopLaneSet.Contains(lane))
                {
                    i.YieldLaneSet.Add(lane);
                }
            }
        }

        /// <summary>
        /// A toll: every vehicle passing pays <paramref name="cents"/>. At a barrier
        /// (<paramref name="stopTicks"/> above zero) every incoming vehicle lane stops
        /// that long at a booth; at an electronic gantry nobody stops.
        /// </summary>
        public void SetToll(int intersection, int cents, int stopTicks, IReadOnlyList<Roads.Lanes.RoadClass> roads = null)
        {
            Intersection i = IntersectionList[intersection];
            ControlRevision++;
            if (stopTicks > 0)
            {
                var lanes = new List<int>();
                foreach (int lane in IncomingLanes(intersection))
                {
                    if (LaneList[lane].Kind != LaneKind.Sidewalk && LaneList[lane].Kind != LaneKind.Shoulder)
                    {
                        lanes.Add(lane);
                    }
                }

                SetPriority(intersection, lanes, System.Array.Empty<int>());
                i.StopTicks = stopTicks;
            }

            i.TollCents = System.Math.Max(0, cents);
            i.TollRoads = roads;
        }

        /// <summary>A sign allowing or forbidding turning on red at an intersection (or none, for the ruleset's rule).</summary>
        public void SetTurnOnRedSign(int intersection, TurnOnRedSign sign) => IntersectionList[intersection].TurnOnRedSign = sign;

        /// <summary>Puts a turn-on-red sign at the signals at one lane's end (#563): allowed, forbidden, or none (the junction's).</summary>
        public void SetLaneTurnOnRedSign(int lane, TurnOnRedSign sign) =>
            LaneList[lane].TurnOnRedSign = sign <= TurnOnRedSign.Forbidden ? sign : TurnOnRedSign.None;

        /// <summary>Sets a junction's transit priority (#430). Read by the traffic as it goes; no route changes.</summary>
        public void SetTransitPriority(int intersection, TransitPrioritySetting setting)
        {
            setting = setting <= TransitPrioritySetting.TramsAndBuses ? setting : TransitPrioritySetting.Auto;
            Intersection node = IntersectionList[intersection];
            if (node.TransitPriority != setting)
            {
                node.TransitPriority = setting;
                ControlRevision++; // the traffic counts its queue jumps again
            }
        }

        void CheckIncoming(int intersection, int lane)
        {
            if (LaneList[lane].To != intersection)
            {
                throw new ArgumentException($"Lane {lane} doesn't lead into intersection {intersection}.");
            }
        }

        /// <summary>
        /// A roundabout node: the given incoming lanes give way to the others. They are
        /// the entries, or the ring's lanes when <paramref name="ringGivesWay"/>.
        /// </summary>
        public void SetRoundabout(int intersection, IEnumerable<int> giveWayLanes, bool ringGivesWay = false)
        {
            Intersection i = IntersectionList[intersection];
            ControlRevision++;
            i.Control = IntersectionControl.Roundabout;
            i.RingGivesWay = ringGivesWay;
            i.Signals = null;
            i.StopLaneSet.Clear();
            i.YieldLaneSet.Clear();
            i.StopTicks = 0;
            foreach (int lane in giveWayLanes)
            {
                CheckIncoming(intersection, lane);
                i.YieldLaneSet.Add(lane);
            }
        }

        /// <summary>Removes signals and signs: the <see cref="Priority"/> rule decides.</summary>
        public void SetUncontrolled(int intersection)
        {
            Intersection i = IntersectionList[intersection];
            ControlRevision++;
            i.Control = IntersectionControl.Uncontrolled;
            i.Signals = null;
            i.StopLaneSet.Clear();
            i.YieldLaneSet.Clear();
            i.StopTicks = 0;
        }

        /// <summary>Vehicle lanes leading into an intersection.</summary>
        public List<int> IncomingLanes(int intersection)
        {
            var lanes = new List<int>();
            foreach (Lane lane in LaneList)
            {
                if (lane.To == intersection && !lane.IsWalkway)
                {
                    lanes.Add(lane.Id);
                }
            }

            return lanes;
        }

        /// <summary>Whether <paramref name="mode"/> may travel along <paramref name="lane"/>.</summary>
        public static bool Allows(LaneKind lane, TravelMode mode) => mode switch
        {
            TravelMode.Car => lane == LaneKind.Driving,
            TravelMode.Bus => lane == LaneKind.Driving || lane == LaneKind.Bus,
            TravelMode.Bike => lane == LaneKind.Bike || lane == LaneKind.Driving,
            TravelMode.Walk => lane == LaneKind.Sidewalk || lane == LaneKind.Shoulder,
            TravelMode.Tram => lane == LaneKind.Tram,
            TravelMode.Train => lane == LaneKind.Rail,
            _ => false,
        };

        /// <summary>Whether <paramref name="mode"/> may travel along this very lane: its kind allows it and no rule of the road keeps the mode off (<see cref="Lane.NoBikes"/>).</summary>
        public static bool Allows(Lane lane, TravelMode mode) =>
            (Allows(lane.Kind, mode) || TramOnLightRail(lane, mode) || BusOnTrack(lane, mode)) && !(mode == TravelMode.Bike && lane.NoBikes);

        /// <summary>Buses use tram track along an island stop they call at (#1558, <see cref="Lane.TakesBuses"/>).</summary>
        static bool BusOnTrack(Lane lane, TravelMode mode) => mode == TravelMode.Bus && lane.Kind == LaneKind.Tram && lane.TakesBuses;

        /// <summary>
        /// Trams run on from their street track onto light-rail track (#1111), and tram-trains onto
        /// commuter and main-line track (#1263): railway lanes of those kinds take them too. Which
        /// tram may run where is its line's lane filter's (<see cref="Transit.TramTrains.MayRun"/>).
        /// </summary>
        static bool TramOnLightRail(Lane lane, TravelMode mode) =>
            mode == TravelMode.Tram && lane.Kind == LaneKind.Rail && lane.RailKind > 0 && Transit.TramTrains.TakesTrams((Rail.RailKind)(lane.RailKind - 1));

        /// <summary>
        /// Whether a vehicle of <paramref name="mode"/> and <paramref name="vehicle"/> class may
        /// travel along this lane: <see cref="Allows(Lane, TravelMode)"/>, and the lane is not
        /// closed to the class (<see cref="Lane.ClosedTo"/>; none: the mode's usual class).
        /// </summary>
        public static bool Allows(Lane lane, TravelMode mode, VehicleClasses vehicle) =>
            Takes(lane, mode, vehicle) && (lane.ClosedTo & ClassOf(mode, vehicle)) == 0;

        /// <summary>
        /// Whether a vehicle may be on this lane whatever is closed to it (one may drive off a lane closed to its
        /// class): <see cref="Allows(Lane, TravelMode)"/>, or the lane is open to its class beyond its kind's modes
        /// (<see cref="Lane.OpenTo"/>, issue #935).
        /// </summary>
        public static bool Takes(Lane lane, TravelMode mode, VehicleClasses vehicle) =>
            Allows(lane, mode) || mode == TravelMode.Car && lane.OpenTo != VehicleClasses.None && (lane.OpenTo & vehicle) != 0;

        /// <summary>Whether any lane has a neighbour to change into (else traffic skips lane changing).</summary>
        public bool HasLaneChanges { get; internal set; }

        /// <summary>Modes that change lanes: cars, vans and lorries, and buses (trams, trains, bikes and people keep to theirs).</summary>
        public static bool ChangesLanes(TravelMode mode) => mode == TravelMode.Car || mode == TravelMode.Bus;

        /// <summary>
        /// Whether a vehicle of <paramref name="mode"/> may change from lane <paramref name="from"/>
        /// straight into <paramref name="to"/>: they are neighbours, neither forbids changing,
        /// and the mode may use the lane it goes to (and the <paramref name="vehicle"/> class,
        /// <see cref="Lane.ClosedTo"/>; none: the mode's usual class).
        /// </summary>
        public bool MayChange(int from, int to, TravelMode mode, VehicleClasses vehicle = VehicleClasses.None)
        {
            if (from < 0 || to < 0 || !ChangesLanes(mode))
            {
                return false;
            }

            Lane a = LaneList[from];
            Lane b = LaneList[to];
            // A ban on one side (change:lanes, issue #566) closes only that side of the lane it is on;
            // a turn pocket the game adds is still entered from the lane it widens out of.
            bool open = a.LeftLane == to ? (a.ChangeBan & Roads.Lanes.LaneChangeBan.Left) == 0 || b.PocketOf == from
                : a.RightLane == to && ((a.ChangeBan & Roads.Lanes.LaneChangeBan.Right) == 0 || b.PocketOf == from);
            return open && !a.NoLaneChange && !b.NoLaneChange && !b.BusesLeaveOnly && Allows(b, mode, vehicle);
        }

        /// <summary>
        /// Whether a vehicle <paramref name="distance"/> metres along <paramref name="from"/> may change
        /// to its neighbour <paramref name="to"/> there: anywhere, except between a turn pocket and its
        /// lane, only from the start of the pocket's taper (#563).
        /// </summary>
        public bool ChangeOpenAt(int from, int to, float distance)
        {
            if ((uint)from >= (uint)LaneList.Count || (uint)to >= (uint)LaneList.Count)
            {
                return false;
            }

            Lane a = LaneList[from], b = LaneList[to];
            if (distance < a.ChangesFrom) return false; // a tunnel's solid line, before the stretch by its junction (#1679)
            float start = b.PocketOf == from ? b.PocketChangeFrom : a.PocketOf == to ? a.PocketChangeFrom : 0f;
            if (distance < start) return false;
            // Onto a tram track buses use, or off it, not along the island's boarding (#1558): the island stands between.
            Lane track = a.TakesBuses ? a : b.TakesBuses ? b : null;
            if (track == null) return true;
            float d = track == a ? distance : distance * b.Length / math.max(a.Length, 0.01f);
            return d < track.BusBoardingFrom || d > track.BusBoardingTo;
        }

        /// <summary>Whether a lane change between these lanes is onto or off a tram track buses use (#1558): only a route needs one, never a vehicle's own choice.</summary>
        public bool IsBusTrackChange(int a, int b) =>
            (uint)a < (uint)LaneList.Count && (uint)b < (uint)LaneList.Count && (LaneList[a].TakesBuses || LaneList[b].TakesBuses);

        /// <summary>Whether two lanes are a turn pocket and the lane it widens out of.</summary>
        public bool IsPocketPair(int a, int b) =>
            (uint)a < (uint)LaneList.Count && (uint)b < (uint)LaneList.Count && (LaneList[a].PocketOf == b || LaneList[b].PocketOf == a);

        /// <summary>
        /// The neighbour of <paramref name="from"/> to change into on the way to <paramref name="to"/>,
        /// a lane of the same carriageway, or -1 when <paramref name="to"/> cannot be reached by
        /// changing lanes (another carriageway, a lane in between the mode, or the
        /// <paramref name="vehicle"/> class, may not use, a solid line).
        /// </summary>
        public int ChangeToward(int from, int to, TravelMode mode, VehicleClasses vehicle = VehicleClasses.None)
        {
            if (from == to)
            {
                return -1;
            }

            for (int side = 0; side < 2; side++)
            {
                int at = from;
                int first = -1;
                for (int hops = 0; hops < 16; hops++)
                {
                    int next = side == 0 ? LaneList[at].LeftLane : LaneList[at].RightLane;
                    if (!MayChange(at, next, mode, vehicle))
                    {
                        break;
                    }

                    if (first < 0)
                    {
                        first = next;
                    }

                    if (next == to)
                    {
                        return first;
                    }

                    at = next;
                }
            }

            return -1;
        }

        /// <summary>Whether <paramref name="mode"/> may use <paramref name="turn"/>.</summary>
        public bool Allows(Turn turn, TravelMode mode)
        {
            if (turn.IsWalking != (mode == TravelMode.Walk))
            {
                return false;
            }

            return Allows(LaneList[turn.FromLane], mode) && Allows(LaneList[turn.ToLane], mode);
        }

        /// <summary>
        /// Whether a vehicle of <paramref name="mode"/> and <paramref name="vehicle"/> class may
        /// use <paramref name="turn"/>: <see cref="Allows(Turn, TravelMode)"/>, and the turn is not
        /// closed to the class (<see cref="Turn.ClosedTo"/>; none: the mode's usual class), nor is
        /// the lane it leads onto (<see cref="Lane.ClosedTo"/>).
        /// </summary>
        public bool Allows(Turn turn, TravelMode mode, VehicleClasses vehicle)
        {
            VehicleClasses c = ClassOf(mode, vehicle);
            return turn.IsWalking == (mode == TravelMode.Walk) && Takes(LaneList[turn.FromLane], mode, vehicle) && Takes(LaneList[turn.ToLane], mode, vehicle)
                && (turn.ClosedTo & c) == 0 && (LaneList[turn.ToLane].ClosedTo & c) == 0;
        }

        /// <summary>The class a vehicle counts as: <paramref name="vehicle"/> when given, else the mode's usual one.</summary>
        public static VehicleClasses ClassOf(TravelMode mode, VehicleClasses vehicle = VehicleClasses.None) =>
            vehicle != VehicleClasses.None ? vehicle : mode switch
            {
                TravelMode.Car => VehicleClasses.Car,
                TravelMode.Bus => VehicleClasses.Bus,
                TravelMode.Bike => VehicleClasses.Bike,
                _ => VehicleClasses.None,
            };

        /// <summary>
        /// Every class some turn or lane is closed to (<see cref="Turn.ClosedTo"/>, <see cref="Lane.ClosedTo"/>),
        /// or some lane takes for access only (<see cref="Lane.AccessOnlyFor"/>); none on most networks. Routes for these classes skip the route hierarchy, which is built for everyone.
        /// </summary>
        public VehicleClasses ClosedClasses { get; internal set; }

        /// <summary>Every class some lane is open to beyond its kind's modes (<see cref="Lane.OpenTo"/>, issue #935): the route hierarchy keeps cells of their own for them.</summary>
        public VehicleClasses OpenedClasses { get; internal set; }
    }

    /// <summary>
    /// Builds a <see cref="TrafficNetwork"/>. The road code (or a test) adds
    /// intersections, lanes and turns, then calls <see cref="Build"/>, which
    /// works out which turns conflict.
    /// </summary>
    public sealed class TrafficNetworkBuilder
    {
        /// <summary>Speed limit inside junctions, in metres per second, unless a turn sets its own.</summary>
        public const float DefaultTurnSpeed = 8f;

        /// <summary>Walking speed limit on sidewalks and crossings; pedestrians walk at their own pace below it.</summary>
        public const float WalkSpeedLimit = 2f;

        TrafficNetwork m_Network = new();

        public PriorityRule Priority
        {
            get => m_Network.Priority;
            set => m_Network.Priority = value;
        }

        public bool PedestriansFirstAtCrossings
        {
            get => m_Network.PedestriansFirstAtCrossings;
            set => m_Network.PedestriansFirstAtCrossings = value;
        }

        public TurnOnRedRule TurnOnRed
        {
            get => m_Network.TurnOnRed;
            set => m_Network.TurnOnRed = value;
        }

        /// <summary><see cref="TurnKind.Right"/> where traffic keeps right, <see cref="TurnKind.Left"/> where it keeps left.</summary>
        public TurnKind NearSideTurn
        {
            get => m_Network.NearSideTurn;
            set => m_Network.NearSideTurn = value;
        }

        public int AddIntersection(float3 position, IntersectionControl control = IntersectionControl.Uncontrolled)
        {
            var intersection = new Intersection
            {
                Id = m_Network.IntersectionList.Count,
                Position = position,
                Control = control,
            };
            m_Network.IntersectionList.Add(intersection);
            return intersection.Id;
        }

        public int AddLane(LaneKind kind, int from, int to, Polyline path, float speedLimit, long roadId = -1)
        {
            CheckIntersection(from);
            CheckIntersection(to);
            var lane = new Lane
            {
                Id = m_Network.LaneList.Count,
                Kind = kind,
                From = from,
                To = to,
                Path = path ?? throw new ArgumentNullException(nameof(path)),
                SpeedLimit = kind == LaneKind.Sidewalk || kind == LaneKind.Shoulder ? WalkSpeedLimit : speedLimit,
                RoadId = roadId,
            };
            m_Network.LaneList.Add(lane);
            return lane.Id;
        }

        /// <summary>Sets how a parking lane's bays are laid out and reserved.</summary>
        public void SetKerbParking(int lane, OpenSquare.Core.Transport.KerbParking kerb) => m_Network.LaneList[lane].Kerb = kerb;

        /// <summary>The stretches of a parking lane where no car parks (<see cref="Lane.NoParking"/>, #1291).</summary>
        public void SetNoParking(int lane, IReadOnlyList<OpenSquare.Core.Transport.KerbStretch> stretches) => m_Network.LaneList[lane].NoParking = stretches;

        /// <summary>Marks a lane as the turn pocket that widens out of <paramref name="parentLane"/> (see <see cref="Lane.PocketOf"/>).</summary>
        public void SetPocket(int lane, int parentLane, float changeFrom = 0f)
        {
            m_Network.LaneList[lane].PocketOf = parentLane;
            m_Network.LaneList[lane].PocketChangeFrom = math.max(0f, changeFrom);
        }

        /// <summary>Marks a tram track as one buses use too, changing in and out off the island's boarding <paramref name="from"/>–<paramref name="to"/> metres along it (<see cref="Lane.TakesBuses"/>, #1558). The track's last metres stay open whatever the boarding, so no bus waits at its end for ever.</summary>
        public void SetBusTrack(int lane, float from, float to)
        {
            Lane l = m_Network.LaneList[lane];
            float last = math.max(0f, l.Length - Transit.StreetStopBuses.LeaveMetres);
            l.TakesBuses = true;
            l.BusBoardingFrom = math.clamp(math.min(from, to), 0f, last);
            l.BusBoardingTo = math.clamp(math.max(from, to), l.BusBoardingFrom, last);
        }

        /// <summary>Marks a tram track past an island's crossing as one buses run on along only to leave it (<see cref="Lane.BusesLeaveOnly"/>, #1567).</summary>
        public void SetBusesLeaveOnly(int lane)
        {
            SetBusTrack(lane, 0f, 0f);
            m_Network.LaneList[lane].BusesLeaveOnly = true;
        }

        /// <summary>Marks a lane as a tram's turning loop beyond the map's edge (<see cref="Lane.EdgeLoop"/>, #1323).</summary>
        public void SetEdgeLoop(int lane) => m_Network.LaneList[lane].EdgeLoop = true;

        /// <summary>Sets the lower limit heavy goods vehicles and buses keep to on a lane, m/s (0: the lane's own).</summary>
        public void SetHeavySpeedLimit(int lane, float speedLimit) => m_Network.LaneList[lane].HeavySpeedLimit = math.max(0f, speedLimit);

        /// <summary>The curves a tram slows for on its track (<see cref="Lane.Curves"/>, #1308); null for none.</summary>
        public void SetCurves(int lane, IReadOnlyList<Rail.SpeedStretch> curves) => m_Network.LaneList[lane].Curves = curves;

        /// <summary>The class of a lane's road (issue #431).</summary>
        public void SetRoadClass(int lane, Roads.Lanes.RoadClass roadClass) => m_Network.LaneList[lane].RoadClass = roadClass;

        /// <summary>Forbids changing lanes into or out of a lane (a solid line, as in tunnels).</summary>
        public void SetNoLaneChange(int lane, bool noChange = true) => m_Network.LaneList[lane].NoLaneChange = noChange;

        /// <summary>Vehicles may change out of the lane only on its last <paramref name="metres"/> (<see cref="Lane.ChangesFrom"/>, #1679).</summary>
        public void SetChangesAtEnd(int lane, float metres)
        {
            Lane l = m_Network.LaneList[lane];
            l.ChangesFrom = math.max(0f, l.Length - metres);
        }

        /// <summary>Says traffic on a lane keeps to the other side than the map's (<see cref="Lane.OtherSide"/>, #1729).</summary>
        public void SetOtherSide(int lane) => m_Network.LaneList[lane].OtherSide = true;

        /// <summary>Says a lane's road lies on the ground (<see cref="Lane.OnSurface"/>, #1329).</summary>
        public void SetOnSurface(int lane) => m_Network.LaneList[lane].OnSurface = true;

        /// <summary>Says how far over its road's line a lane's surface lies, metres (<see cref="Lane.SurfaceOverLine"/>, #1746).</summary>
        public void SetSurfaceOverLine(int lane, float metres) => m_Network.LaneList[lane].SurfaceOverLine = metres;

        /// <summary>Marks a lane's unpaved surface, which turns to mud in the rain (#1138).</summary>
        public void SetMud(int lane, OpenSquare.Core.Sky.MudClass mud) => m_Network.LaneList[lane].Mud = mud;

        /// <summary>Forbids changing out of a lane to one side or both, as its drivers see them (change:lanes, issue #566).</summary>
        public void SetChangeBan(int lane, Roads.Lanes.LaneChangeBan ban) => m_Network.LaneList[lane].ChangeBan = ban;

        /// <summary>
        /// Slows walking on a walkway below <see cref="WalkSpeedLimit"/>, m/s: a street lift's way,
        /// whose pace stands for the wait and the ride (<see cref="Roads.Lanes.StreetLiftLinks"/>).
        /// </summary>
        public void SetWalkSpeedLimit(int lane, float speedLimit) =>
            m_Network.LaneList[lane].SpeedLimit = math.clamp(speedLimit, 0.01f, WalkSpeedLimit);

        /// <summary>Closes a vehicle turn to some vehicles (<see cref="Turn.ClosedTo"/>, a turn ban for them).</summary>
        public void SetTurnClosedTo(int turn, VehicleClasses closedTo)
        {
            m_Network.TurnList[turn].ClosedTo = closedTo;
            m_Network.ClosedClasses |= closedTo;
        }

        /// <summary>Sets a track turn's curve radius (<see cref="Turn.TrackRadius"/>, #1258), metres.</summary>
        public void SetTurnTrackRadius(int turn, float radius) => m_Network.TurnList[turn].TrackRadius = radius > 0f ? radius : float.PositiveInfinity;

        /// <summary>Keeps some road vehicles off a lane (<see cref="Lane.ClosedTo"/>, issue #166).</summary>
        public void SetLaneClosedTo(int lane, VehicleClasses closedTo)
        {
            m_Network.LaneList[lane].ClosedTo = closedTo;
            m_Network.ClosedClasses |= closedTo;
        }

        /// <summary>How wide a sidewalk is, metres (<see cref="Lane.PavementMetres"/>, issue #935).</summary>
        public void SetPavement(int lane, float metres) => m_Network.LaneList[lane].PavementMetres = metres;

        /// <summary>Lets some road vehicles onto a lane whose kind keeps their mode off (<see cref="Lane.OpenTo"/>, issue #935).</summary>
        public void SetLaneOpenTo(int lane, VehicleClasses openTo)
        {
            m_Network.LaneList[lane].OpenTo = openTo;
            m_Network.OpenedClasses |= openTo;
        }

        /// <summary>
        /// Lets some road vehicles use a lane for access only (<see cref="Lane.AccessOnlyFor"/>, issue #167).
        /// Their routes keep to the plain search (<see cref="TrafficNetwork.ClosedClasses"/>).
        /// </summary>
        public void SetLaneAccessOnlyFor(int lane, VehicleClasses accessOnly)
        {
            m_Network.LaneList[lane].AccessOnlyFor = accessOnly;
            m_Network.ClosedClasses |= accessOnly;
        }

        /// <summary>Limits the height of the vehicles on a lane, metres (<see cref="Lane.MaxHeight"/>).</summary>
        public void SetLaneMaxHeight(int lane, float metres) => m_Network.LaneList[lane].MaxHeight = metres;

        /// <summary>Keeps bicycles off a lane (<see cref="Lane.NoBikes"/>).</summary>
        public void SetNoBikes(int lane, bool noBikes = true) => m_Network.LaneList[lane].NoBikes = noBikes;

        /// <summary>Sets how far before its end a lane's vehicles wait (<see cref="Lane.StopBack"/>), for a network not built from painted roads.</summary>
        public void SetStopBack(int lane, float metres) => m_Network.LaneList[lane].StopBack = math.max(0f, metres);

        /// <summary>Sets the time-gap factor road vehicles keep on a lane (<see cref="Lane.HeadwayFactor"/>), clamped to 1-3.</summary>
        public void SetHeadwayFactor(int lane, float factor) => m_Network.LaneList[lane].HeadwayFactor = math.clamp(factor, 1f, 3f);

        /// <summary>Marks a lane as under a live wire, its track gauge (none given: standard) and whether it is tram track that came with a city import (<see cref="Lane.MappedTrack"/>).</summary>
        public void SetTraction(int lane, bool wired, int gaugeMm = Rail.TrackGauges.Unset, bool mapped = false)
        {
            Lane l = m_Network.LaneList[lane];
            l.Wired = wired;
            l.GaugeMm = gaugeMm;
            l.MappedTrack = mapped;
        }

        /// <summary>A railway lane: its kind of line (RailKind + 1), conductor rail, whether it is a gauge changer, its power system, whether it is equipped for rubber-tyred trains (#1189) and whether it is a maglev's trough (#1178).</summary>
        public void SetRailway(int lane, byte railKind, bool thirdRail, bool gaugeChanger, Rail.PowerSystem power = default, bool rubberTyred = false, bool trough = false)
        {
            Lane l = m_Network.LaneList[lane];
            l.RailKind = railKind;
            l.ThirdRail = thirdRail;
            l.GaugeChanger = gaugeChanger;
            l.Power = power;
            l.RubberTyred = rubberTyred;
            l.Trough = trough;
        }

        /// <summary>A railway lane drawn as a tube (#1179), and whether the tube hides its vehicles.</summary>
        public void SetTube(int lane, bool closed)
        {
            Lane l = m_Network.LaneList[lane];
            l.InTube = true;
            l.ClosedTube = closed;
        }

        /// <summary>
        /// A vehicle turn from the end of <paramref name="fromLane"/> to the start of
        /// <paramref name="toLane"/>. Without a path, a curve is drawn between the two
        /// lane ends; without a kind, it is worked out from the angle.
        /// </summary>
        public int AddTurn(int fromLane, int toLane, Polyline path = null, TurnKind? kind = null, float speedLimit = 0f)
        {
            Lane from = m_Network.LaneList[fromLane];
            Lane to = m_Network.LaneList[toLane];
            if (from.To != to.From)
            {
                throw new ArgumentException($"Lane {fromLane} does not end where lane {toLane} starts.");
            }

            path ??= Curve(from.Path.End, from.Path.EndHeading, to.Path.Start, to.Path.StartHeading);
            TurnKind turnKind = kind ?? Classify(from.Path.EndHeading, to.Path.StartHeading);
            float limit = speedLimit > 0f ? speedLimit : math.min(DefaultTurnSpeed, math.min(from.SpeedLimit, to.SpeedLimit));
            return AddTurnRaw(from.To, turnKind, fromLane, true, toLane, true, path, limit);
        }

        /// <summary>
        /// A walking turn between the ends of two sidewalks at <paramref name="intersection"/>:
        /// a corner, or a crosswalk over a road. Walkable both ways.
        /// </summary>
        public int AddWalkingTurn(int intersection, int fromLane, int toLane, TurnKind kind, Polyline path = null, bool marked = true)
        {
            if (kind != TurnKind.Crosswalk && kind != TurnKind.SidewalkCorner)
            {
                throw new ArgumentException("A walking turn is a crosswalk or a sidewalk corner.", nameof(kind));
            }

            Lane from = m_Network.LaneList[fromLane];
            Lane to = m_Network.LaneList[toLane];
            bool fromEnd = EndAt(from, intersection);
            bool toStart = !EndAt(to, intersection);
            float3 a = fromEnd ? from.Path.End : from.Path.Start;
            float3 b = toStart ? to.Path.Start : to.Path.End;
            path ??= new Polyline(a, b);
            int turn = AddTurnRaw(intersection, kind, fromLane, fromEnd, toLane, toStart, path, WalkSpeedLimit);
            m_Network.TurnList[turn].Marked = kind == TurnKind.Crosswalk && marked;
            return turn;
        }

        /// <summary>Finishes the network: works out conflicting turns. The builder can't be used afterwards.</summary>
        public TrafficNetwork Build()
        {
            TrafficNetwork network = m_Network ?? throw new InvalidOperationException("Build was already called.");
            m_Network = null;

            float maxSpeed = 0f;
            foreach (Lane lane in network.LaneList)
            {
                maxSpeed = math.max(maxSpeed, lane.SpeedLimit);
            }

            network.MaxSpeed = math.max(maxSpeed, 1f);

            foreach (Intersection intersection in network.IntersectionList)
            {
                List<int> turns = intersection.TurnList;
                for (int a = 0; a < turns.Count; a++)
                {
                    for (int b = a + 1; b < turns.Count; b++)
                    {
                        Turn ta = network.TurnList[turns[a]];
                        Turn tb = network.TurnList[turns[b]];
                        if (Conflict(network, ta, tb))
                        {
                            ta.ConflictSet.Add(tb.Id);
                            tb.ConflictSet.Add(ta.Id);
                        }
                    }
                }
            }

            FindLaneNeighbours(network);
            return network;
        }

        /// <summary>Widest gap between the middles of two lanes side by side, in metres (a lane is about 3 to 3.75 m wide).</summary>
        const float MaxNeighbourSpacing = 5.5f;

        /// <summary>
        /// Whether <paramref name="o"/> runs beside <paramref name="lane"/> (#1249): across is how far to
        /// its left (positive) or right, in metres. Lanes whose middles are level (within 3 m along) are
        /// measured middle to middle, as ever. Where a fork trims the lanes of a piece at a skew the
        /// middles drift apart along the road, so then the other lane is measured at the point nearest
        /// this lane's middle, provided the two overlap along the road: lane order decides, not distance along.
        /// </summary>
        internal static bool SideBySide(Lane lane, float3 dir, float3 mid, Lane o, out float across)
        {
            float3 rel = o.Path.PointAt(o.Length * 0.5f) - mid;
            float along = math.abs(math.dot(rel.xz, dir.xz));
            across = dir.x * rel.z - dir.z * rel.x;
            if (along > 3f)
            {
                // Skewed: measure at the other lane's point nearest this lane's middle.
                float3 near = NearestPoint(o.Path, mid);
                float3 d = near - mid;
                float shift = math.dot(d.xz, dir.xz);
                if (math.abs(shift) > (lane.Length + o.Length) * 0.5f - 1f)
                {
                    return false; // they do not run alongside each other
                }

                across = dir.x * d.z - dir.z * d.x;
            }

            float side = math.abs(across);
            return side >= 0.5f && side <= MaxNeighbourSpacing;
        }

        static float3 NearestPoint(Polyline path, float3 p)
        {
            float3 best = path.Start;
            float bestSq = float.PositiveInfinity;
            for (int i = 0; i + 1 < path.PointCount; i++)
            {
                float3 a = path[i];
                float3 ab = path[i + 1] - a;
                float t = math.clamp(math.dot(p.xz - a.xz, ab.xz) / math.max(1e-6f, math.lengthsq(ab.xz)), 0f, 1f);
                float3 q = a + ab * t;
                float sq = math.lengthsq((q - p).xz);
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = q;
                }
            }

            return best;
        }

        /// <summary>
        /// Sets each driving and bus lane's <see cref="Lane.LeftLane"/> and <see cref="Lane.RightLane"/>:
        /// among the lanes running the same way between the same two junctions, the nearest to
        /// either side, measured across at the middle of the lane.
        /// </summary>
        static void FindLaneNeighbours(TrafficNetwork network)
        {
            var groups = new Dictionary<(int, int), List<int>>();
            foreach (Lane lane in network.LaneList)
            {
                if (lane.Kind != LaneKind.Driving && lane.Kind != LaneKind.Bus || lane.Length < 1f)
                {
                    continue;
                }

                if (lane.PocketOf >= 0)
                {
                    continue; // a turn pocket neighbours its own lane only (LinkPockets, #563)
                }

                if (!groups.TryGetValue((lane.From, lane.To), out List<int> list))
                {
                    groups[(lane.From, lane.To)] = list = new List<int>();
                }

                list.Add(lane.Id);
            }

            foreach (List<int> group in groups.Values)
            {
                if (group.Count < 2)
                {
                    continue;
                }

                foreach (int id in group)
                {
                    Lane lane = network.LaneList[id];
                    float3 mid = lane.Path.PointAt(lane.Length * 0.5f);
                    float3 dir = lane.Path.DirectionAt(lane.Length * 0.5f);
                    float bestLeft = float.PositiveInfinity, bestRight = float.PositiveInfinity;
                    foreach (int other in group)
                    {
                        if (other == id)
                        {
                            continue;
                        }

                        Lane o = network.LaneList[other];
                        if (math.dot(o.Path.DirectionAt(o.Length * 0.5f).xz, dir.xz) < 0.9f)
                        {
                            continue;
                        }

                        if (!SideBySide(lane, dir, mid, o, out float across))
                        {
                            continue;
                        }

                        float side = math.abs(across);
                        if (across > 0f && side < bestLeft)
                        {
                            bestLeft = side;
                            lane.LeftLane = other;
                        }
                        else if (across < 0f && side < bestRight)
                        {
                            bestRight = side;
                            lane.RightLane = other;
                        }
                    }

                    network.HasLaneChanges |= lane.LeftLane >= 0 || lane.RightLane >= 0;
                }
            }

            LinkPockets(network);
            LinkBusTracks(network);
        }

        /// <summary>
        /// Each tram track buses use (#1558, <see cref="Lane.TakesBuses"/>) becomes the neighbour of the nearest lane buses
        /// drive in going the same way between the same junctions, measured where the track runs clear of the boarding (an
        /// island lies between them along it), within <see cref="BusTrackSpacing"/>. A side that already has a neighbour
        /// is left as it is. In lane order.
        /// </summary>
        static void LinkBusTracks(TrafficNetwork network)
        {
            foreach (Lane track in network.LaneList)
            {
                if (!track.TakesBuses || track.Length < 1f) continue;
                // Before the boarding, or after it where that is longer.
                float at = track.BusBoardingFrom >= track.Length - track.BusBoardingTo ? track.BusBoardingFrom * 0.5f : (track.BusBoardingTo + track.Length) * 0.5f;
                float3 p = track.Path.PointAt(at), dir = track.Path.DirectionAt(at);
                Lane best = null;
                float bestSide = float.PositiveInfinity, bestAcross = 0f;
                foreach (Lane o in network.LaneList)
                {
                    if (o.Kind != LaneKind.Driving && o.Kind != LaneKind.Bus || o.PocketOf >= 0 || o.From != track.From || o.To != track.To || o.Length < 1f) continue;
                    float3 near = NearestPoint(o.Path, p);
                    if (math.dot(o.Path.DirectionAt(math.clamp(at * o.Length / track.Length, 0f, o.Length)).xz, dir.xz) < 0.9f) continue;
                    float3 d = near - p;
                    float across = dir.x * d.z - dir.z * d.x;
                    float side = math.abs(across);
                    if (side < 0.5f || side > BusTrackSpacing || side >= bestSide) continue;
                    best = o;
                    bestSide = side;
                    bestAcross = across;
                }

                if (best == null) continue;
                // Off a track past the island's crossing not over a solid line (#1567).
                if (track.BusesLeaveOnly && (best.NoLaneChange || (best.ChangeBan & (bestAcross > 0f ? Roads.Lanes.LaneChangeBan.Right : Roads.Lanes.LaneChangeBan.Left)) != 0)) continue;
                if (bestAcross > 0f && track.LeftLane < 0 && best.RightLane < 0)
                {
                    track.LeftLane = best.Id;
                    best.RightLane = track.Id;
                }
                else if (bestAcross < 0f && track.RightLane < 0 && best.LeftLane < 0)
                {
                    track.RightLane = best.Id;
                    best.LeftLane = track.Id;
                }
                else
                {
                    continue;
                }

                network.HasLaneChanges = true;
            }

            // Buses run on past an island's crossing only where they get off the track there (#1567).
            foreach (Lane beyond in network.LaneList)
            {
                if (!beyond.BusesLeaveOnly) continue;
                if (beyond.LeftLane < 0 && beyond.RightLane < 0)
                {
                    beyond.BusesLeaveOnly = beyond.TakesBuses = false;
                    continue;
                }

                foreach (int id in beyond.StartTurns)
                {
                    Lane from = network.LaneList[network.TurnList[id].FromLane];
                    if (network.TurnList[id].ToLane == beyond.Id && from.TakesBuses && !from.BusesLeaveOnly) from.BusesLeaveBeyond = true;
                }
            }
        }

        /// <summary>How far across the lane buses change from into a tram track they use may be, metres: the track, an island and a lane.</summary>
        const float BusTrackSpacing = 9f;

        /// <summary>
        /// Each turn pocket becomes its lane's neighbour on the side it widens to (#563), so vehicles
        /// change into it over its taper (<see cref="Lane.PocketChangeFrom"/>). In lane order; a
        /// side that already has a neighbour is left as it is (the pocket is then reached by no way).
        /// </summary>
        static void LinkPockets(TrafficNetwork network)
        {
            foreach (Lane pocket in network.LaneList)
            {
                if (pocket.PocketOf < 0)
                {
                    continue;
                }

                Lane parent = network.LaneList[pocket.PocketOf];
                float2 heading = parent.Path.EndHeading;
                float2 rel = pocket.Path.End.xz - parent.Path.End.xz;
                bool left = heading.x * rel.y - heading.y * rel.x > 0f;
                if (left && parent.LeftLane < 0 && pocket.RightLane < 0)
                {
                    parent.LeftLane = pocket.Id;
                    pocket.RightLane = parent.Id;
                }
                else if (!left && parent.RightLane < 0 && pocket.LeftLane < 0)
                {
                    parent.RightLane = pocket.Id;
                    pocket.LeftLane = parent.Id;
                }
                else
                {
                    continue;
                }

                network.HasLaneChanges = true;
            }
        }

        /// <summary>
        /// Two movements conflict when they can't safely happen at once: vehicles
        /// merging into the same lane, or paths that cross. Movements from the same
        /// lane never conflict (vehicles on it go one after the other), and
        /// pedestrians never block each other.
        /// </summary>
        static bool Conflict(TrafficNetwork network, Turn a, Turn b)
        {
            if (a.IsWalking && b.IsWalking)
            {
                return false;
            }

            if (a.Kind == TurnKind.SidewalkCorner || b.Kind == TurnKind.SidewalkCorner)
            {
                return false;
            }

            if (!a.IsWalking && !b.IsWalking)
            {
                if (a.FromLane == b.FromLane)
                {
                    return false;
                }

                // Into the same lane, or into a lane and its turn pocket, which start as one.
                if (EntryOf(network, a.ToLane) == EntryOf(network, b.ToLane))
                {
                    return true;
                }
            }

            return Polyline.Crosses(a.Path, b.Path);
        }

        static int EntryOf(TrafficNetwork network, int lane) =>
            network.LaneList[lane].PocketOf >= 0 ? network.LaneList[lane].PocketOf : lane;

        /// <summary>Kind of turn from the heading in to the heading out, on the ground plane.</summary>
        public static TurnKind Classify(float2 headingIn, float2 headingOut)
        {
            float dot = math.dot(headingIn, headingOut);
            float cross = headingIn.x * headingOut.y - headingIn.y * headingOut.x;
            if (dot > 0.7f)
            {
                return TurnKind.Straight;
            }

            if (dot < -0.7f)
            {
                return TurnKind.UTurn;
            }

            // X is east and Z is north, seen from above: a positive cross product turns anticlockwise, to the left.
            return cross > 0f ? TurnKind.Left : TurnKind.Right;
        }

        /// <summary>A smooth curve between two lane ends, sampled for the turn's path.</summary>
        public static Polyline Curve(float3 start, float2 startHeading, float3 end, float2 endHeading)
        {
            float distance = math.distance(start.xz, end.xz);
            if (math.dot(startHeading, endHeading) > 0.98f || distance < 0.5f)
            {
                return new Polyline(start, end);
            }

            float reach = distance * 0.5f;
            float3 c1 = start + new float3(startHeading.x, 0f, startHeading.y) * reach;
            float3 c2 = end - new float3(endHeading.x, 0f, endHeading.y) * reach;
            const int samples = 8;
            var points = new float3[samples + 1];
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                float u = 1f - t;
                points[i] = u * u * u * start + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * end;
            }

            return new Polyline(points);
        }

        int AddTurnRaw(int intersection, TurnKind kind, int fromLane, bool fromEnd, int toLane, bool toStart, Polyline path, float limit)
        {
            var turn = new Turn
            {
                Id = m_Network.TurnList.Count,
                Intersection = intersection,
                Kind = kind,
                FromLane = fromLane,
                FromLaneEnd = fromEnd,
                ToLane = toLane,
                ToLaneStart = toStart,
                Path = path,
                SpeedLimit = limit,
            };
            m_Network.TurnList.Add(turn);
            m_Network.IntersectionList[intersection].TurnList.Add(turn.Id);
            Lane from = m_Network.LaneList[fromLane];
            Lane to = m_Network.LaneList[toLane];
            (fromEnd ? from.EndTurns : from.StartTurns).Add(turn.Id);
            (toStart ? to.StartTurns : to.EndTurns).Add(turn.Id);
            return turn.Id;
        }

        static bool EndAt(Lane lane, int intersection)
        {
            if (lane.To == intersection)
            {
                return true;
            }

            if (lane.From == intersection)
            {
                return false;
            }

            throw new ArgumentException($"Lane {lane.Id} doesn't touch intersection {intersection}.");
        }

        void CheckIntersection(int id)
        {
            if (id < 0 || id >= m_Network.IntersectionList.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(id), $"No intersection {id}.");
            }
        }
    }
}
