using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>Wires strung over a road. Part of the save format: append only.</summary>
    [Flags]
    public enum OverheadWires : byte
    {
        None = 0,
        /// <summary>Twin trolley wires over the outer lanes, for trolleybuses (usually 600-750 V DC).</summary>
        Trolleybus = 1 << 0,
        /// <summary>A single contact wire over each tram track (usually 750 V DC).</summary>
        TramCatenary = 1 << 1,
        /// <summary>Railway catenary over each track: a contact wire hung from a messenger (25 kV AC, 15 kV, 3 kV or 1.5 kV DC).</summary>
        RailCatenary = 1 << 2,
        /// <summary>A conductor rail beside each railway track (750 V DC): no wires, but fenced and no level crossings.</summary>
        ThirdRail = 1 << 3,
    }

    /// <summary>
    /// Noise walls along a road or railway (issue #111): which edges carry one,
    /// left and right looking from the segment's Start to its End. Part of the
    /// save format: append only.
    /// </summary>
    [Flags]
    public enum NoiseWallSides : byte
    {
        None = 0,
        Left = 1 << 0,
        Right = 1 << 1,
        Both = Left | Right,
    }

    /// <summary>
    /// Which network a segment belongs to, from its cross-section: a road
    /// (anything with traffic lanes, tram track in the street included), tram
    /// track of its own (only tram track), or a railway (only railway track).
    /// They share junctions where they meet: trams run on from their own
    /// track onto street track, and railways and tram track cross roads at
    /// level crossings.
    /// </summary>
    public enum TrackNetwork : byte
    {
        Road,
        Tram,
        Rail,
    }

    /// <summary>
    /// One strip across a road: a lane, a sidewalk, parking, a median. Widths are
    /// real metres. Part of the save format.
    /// </summary>
    [Serializable]
    public struct LaneSpec : IEquatable<LaneSpec>
    {
        public LaneType Type;
        public LaneDirection Direction;
        public float Width;
        public Surface Surface;

        /// <summary>Movements marked on the lane at the junction it leads into; None for no marking.</summary>
        public TurnMask Turns;

        /// <summary>Lane changes it forbids, sides as its drivers see them (OSM's change:lanes, issue #566); None for none.</summary>
        public LaneChangeBan Change;

        /// <summary>
        /// The lane's own speed limit, m/s (issue #923); 0, the default, keeps its kind's
        /// limit on its road (<see cref="CrossSection.LaneSpeedLimit"/>). Lanes vehicles move on only.
        /// </summary>
        public float SpeedLimit;

        /// <summary>
        /// The road users the lane is signed for (issue #926: motorcycles only, buses only,
        /// no lorries), within those its kind carries (<see cref="LaneRules.KindVehicles"/>);
        /// None, the default, carries all its kind does.
        /// </summary>
        public LaneVehicles Vehicles;

        /// <summary>
        /// Tram track that runs both ways only (#1280): laid as gauntlet or plain single track in the lane
        /// editor; the default is as the road's preset has it (<see cref="CrossSection.TramForm"/>).
        /// </summary>
        public Rail.TramStripForm TramForm;

        /// <summary>
        /// Tram track that came with a city import (#1319): real trams climb it, so the tram grade limit leaves it
        /// alone. Never set on track a player lays. Where the track comes from, not how it is built:
        /// <see cref="Equals(LaneSpec)"/> leaves it out.
        /// </summary>
        public bool Mapped;

        public LaneSpec(LaneType type, LaneDirection direction, float width = 0f, Surface? surface = null, TurnMask turns = TurnMask.None)
        {
            Type = type;
            Direction = direction;
            Width = width > 0f ? width : type.DefaultWidth();
            Surface = surface ?? type.DefaultSurface();
            Turns = turns;
            Change = LaneChangeBan.None;
            SpeedLimit = 0f;
            Vehicles = LaneVehicles.None;
            TramForm = Rail.TramStripForm.AsPreset;
            Mapped = false;
        }

        /// <summary>Whether the lane has a speed limit or road users of its own (issues #923, #926).</summary>
        public bool HasOwnRules => SpeedLimit > 0f || Vehicles != LaneVehicles.None;

        public bool Equals(LaneSpec other) =>
            Type == other.Type && Direction == other.Direction && Width.Equals(other.Width) &&
            Surface == other.Surface && Turns == other.Turns && Change == other.Change &&
            SpeedLimit.Equals(other.SpeedLimit) && Vehicles == other.Vehicles && TramForm == other.TramForm;

        /// <summary>The same strip as built, whatever its signs say: its own limit and road users aside (they cost nothing to change).</summary>
        public bool SameBuilt(LaneSpec other)
        {
            other.SpeedLimit = SpeedLimit;
            other.Vehicles = Vehicles;
            return Equals(other);
        }

        public override bool Equals(object obj) => obj is LaneSpec other && Equals(other);

        public override int GetHashCode() => HashCode.Combine((int)Type, (int)Direction, Width, (int)Surface, (int)Turns, (int)Change, SpeedLimit, HashCode.Combine((int)Vehicles, (int)TramForm));

        public override string ToString() => $"{Type} {Direction} {Width:0.##} m {Surface}";
    }

    /// <summary>
    /// A road's cross-section: every strip from the left edge to the right edge,
    /// looking from the segment's Start towards its End, as in osm2streets'
    /// lane_specs_ltr. The segment's centre line is the middle of the total width.
    /// Presets are cross-sections; editing a road changes its cross-section in
    /// place. Built for right-hand traffic and mirrored for left-hand traffic.
    /// </summary>
    [Serializable]
    public sealed class CrossSection
    {
        /// <summary>Preset id this was made from, such as "core.local-street". Kept after edits so the UI can show its origin.</summary>
        public string Id;

        /// <summary>Name shown in tooltips (translated through Translations.T by the UI).</summary>
        public string Name;

        public RoadClass Class;

        /// <summary>Speed limit in metres per second. Rulesets may override per class.</summary>
        public float SpeedLimit;

        public readonly List<LaneSpec> Lanes = new List<LaneSpec>();

        /// <summary>
        /// Utility lines laid under the road (water mains, power cables, sewers), with
        /// offsets on the same axis as the lanes. Shared with the utility networks,
        /// which read them from each segment's SegmentUndergroundModule buffer.
        /// </summary>
        public readonly List<UndergroundModule> Modules = new List<UndergroundModule>();

        /// <summary>Wires over the road for trolleybuses or trams.</summary>
        public OverheadWires Overhead;

        /// <summary>
        /// How the bays of every parking strip are laid out and reserved; with
        /// <see cref="KerbPerSide"/>, those of the strips right of the middle only
        /// (looking from Start to End). Read a strip's with <see cref="KerbOf"/>.
        /// </summary>
        public KerbParking Kerb;

        /// <summary>
        /// The kerbs differ (#585): <see cref="LeftKerb"/> is the layout of the
        /// parking strips left of the middle, <see cref="Kerb"/> of those right of it.
        /// False, the default, is one layout for the whole road.
        /// </summary>
        public bool KerbPerSide;

        /// <summary>The left kerb's layout when <see cref="KerbPerSide"/>; default otherwise.</summary>
        public KerbParking LeftKerb;

        /// <summary>The layout of the kerb on one side (right or left of the middle, looking from Start to End).</summary>
        public KerbParking KerbOn(bool right) => KerbPerSide && !right ? LeftKerb : Kerb;

        /// <summary>The layout of the kerb a strip is on: left of the middle or right of it.</summary>
        public KerbParking KerbOf(int index) => KerbOn(IsRightOfMiddle(index));

        /// <summary>Whether a strip's middle lies right of the road's centre line (or on it), looking from Start to End.</summary>
        public bool IsRightOfMiddle(int index) => LaneOffset(index) >= 0f;

        /// <summary>
        /// Gives one side's kerb (or both, <see cref="RoadSide.Both"/>) a layout,
        /// and puts the two back to one layout when they end up alike.
        /// </summary>
        public void SetKerb(RoadSide side, Func<KerbParking, KerbParking> change)
        {
            KerbParking right = KerbOn(true), left = KerbOn(false);
            if (side != RoadSide.Left) right = change(right);
            if (side != RoadSide.Right) left = change(left);
            Kerb = right;
            KerbPerSide = !KerbParking.Alike(left, right);
            LeftKerb = KerbPerSide ? left : default;
        }

        // As set, kept when the track is taken out of a road in hand, so putting it back gives the same track.
        int m_TrackGaugeMm = Rail.TrackGauges.Unset;

        /// <summary>
        /// Gauge of its track in millimetres (#1307): 1435 for standard gauge, which track has until it is
        /// given another, 0 for a central guide rail (<see cref="Rail.CentralRail"/>), and
        /// <see cref="Rail.TrackGauges.Unset"/> for a road with no track.
        /// </summary>
        public int TrackGaugeMm
        {
            get
            {
                foreach (LaneSpec lane in Lanes)
                {
                    if (lane.Type.IsTrack()) return Rail.TrackGauges.OrStandard(m_TrackGaugeMm);
                }

                return Rail.TrackGauges.Unset;
            }

            set => m_TrackGaugeMm = Rail.TrackGauges.IsSet(value) ? value : Rail.TrackGauges.Unset;
        }

        /// <summary>A preset's own say on bus stops over its class's rule (<see cref="BusStopRules"/>). Not saved per road: read from the road's preset.</summary>
        public BusStoppingRule BusStops;

        /// <summary>Laid as steps (issue #701; <see cref="StairRules"/>). Not saved per road: read from the road's preset.</summary>
        public bool Steps;

        /// <summary>Whether it is a flight of stairs: laid as steps, and only for walking (a road given a lane for vehicles since is an ordinary one).</summary>
        public bool IsStairs
        {
            get
            {
                if (!Steps || Lanes.Count == 0) return false;
                foreach (LaneSpec lane in Lanes)
                {
                    if (lane.Type != LaneType.Sidewalk) return false;
                }

                return true;
            }
        }

        /// <summary>Noise walls along its edges (issue #111), standing just outside the outermost strips.</summary>
        public NoiseWallSides NoiseWalls;

        /// <summary>Height of its noise walls above the road, metres (<see cref="DefaultNoiseWallHeight"/> when 0).</summary>
        public float NoiseWallHeight;

        /// <summary>
        /// Its street lamps (issues #435, #1146): the whole way, none, or automatic (lit through
        /// towns, near junctions and in tunnels, dark across open country; <see cref="LampCoverage"/>).
        /// A new road from a preset gets its kind's default (<see cref="LampRules"/>); every road of an
        /// older save is <see cref="LampChoice.Lit"/>, as it was. Only roads carry lamps (<see cref="Lit"/>).
        /// </summary>
        public LampChoice Lamps;

        /// <summary>No street lamps along it (issue #435): <see cref="Lamps"/> is <see cref="LampChoice.Dark"/>. Setting it makes the road dark, or lit the whole way.</summary>
        public bool Unlit
        {
            get => Lamps == LampChoice.Dark;
            set => Lamps = value ? LampChoice.Dark : LampChoice.Lit;
        }

        /// <summary>
        /// The centre line between its two directions of traffic, as the player chose it in the lane
        /// editor (issue #1139); <see cref="CentreLineChoice.Auto"/>, the default and every road of an
        /// older save, follows the region's rules.
        /// </summary>
        public CentreLineChoice CentreLine;

        /// <summary>
        /// Its edge lines, as the player chose them in the lane editor (issue #1406); <see cref="EdgeLineChoice.Auto"/>,
        /// the default and every road of an older save, follows the region's rules.
        /// </summary>
        public EdgeLineChoice EdgeLine;

        /// <summary>
        /// Third-rail track only (issue #1150): a fourth rail, the return rail, lies between the running
        /// rails of each track, as on the London Underground. Off by default; a railway kind's rules
        /// (<see cref="Rail.RailKindRules.ReturnRail"/>) or the player in the lane editor turn it on.
        /// </summary>
        public bool ReturnRail;

        /// <summary>
        /// Third-rail track only (issue #1177): which side of its tracks the conductor rail lies, as the player chose
        /// it in the track picker or the lane editor: 0 for the kind's rule (<see cref="Rail.RailKindRules.ThirdRailSide"/>),
        /// the default and every stretch of an older save, else a <see cref="Rail.ThirdRailPlacement"/> + 1
        /// (<see cref="ThirdRailChoices"/>). Saved by the core.junctions section (version 15).
        /// </summary>
        public byte ThirdRailSideChoice;

        /// <summary>
        /// Third-rail track only (issue #1177): how the trains' shoes touch the conductor rail, as the player chose it:
        /// 0 for the kind's rule (<see cref="Rail.RailKindRules.ThirdRailContact"/>), else a <see cref="Rail.ThirdRailContact"/> + 1.
        /// </summary>
        public byte ThirdRailContactChoice;

        /// <summary>
        /// A slip road (issue #1244): an imported OSM <c>*_link</c> way (<c>motorway_link</c>, <c>trunk_link</c>,
        /// <c>primary_link</c>...). It keeps its road's <see cref="Class"/>, but climbs to the ruleset's link grade
        /// (<see cref="RoadEngineering.MaxGrade(RoadClass, bool)"/>), is designed for the link design speed
        /// (<see cref="RoadCurves.LinkDesignSpeedKmh"/>) and lies below its carriageway where they overlap
        /// (<see cref="RoadSurfaceOrder.Rank(RoadClass, int, bool)"/>). Ask this, not the class and lane count, to tell a
        /// link. Saved by the core.junctions section (version 13); older saves and every road the player draws: false.
        /// </summary>
        public bool Link;

        /// <summary>Whether a fourth rail lies between the running rails: a return rail on third-rail track.</summary>
        public bool HasReturnRail => ReturnRail && (Overhead & OverheadWires.ThirdRail) != 0;

        /// <summary>
        /// Whether street lamps may stand along it: a road's, not a railway's or a waterway's, and not
        /// turned off. An automatic road (<see cref="LampsAuto"/>) has them only where <see cref="LampCoverage"/> says.
        /// </summary>
        public bool Lit => !Unlit && Lanes.Count > 0 && Network == TrackNetwork.Road;

        /// <summary>Whether its lamps are automatic: lit only through towns, near junctions and in tunnels (issue #1146).</summary>
        public bool LampsAuto => Lamps == LampChoice.Auto && Lit;

        /// <summary>The usual noise wall height, metres, and the range allowed.</summary>
        public const float DefaultNoiseWallHeight = 3f, MinNoiseWallHeight = 1f, MaxNoiseWallHeight = 8f;

        /// <summary>Height of its noise walls, metres: <see cref="NoiseWallHeight"/>, or the default; 0 without walls.</summary>
        public float NoiseWallHeightOrDefault =>
            NoiseWalls == NoiseWallSides.None ? 0f : NoiseWallHeight > 0f ? NoiseWallHeight : DefaultNoiseWallHeight;

        public CrossSection()
        {
        }

        public CrossSection(string id, string name, RoadClass roadClass, float speedLimit, IEnumerable<LaneSpec> lanes)
        {
            Id = id;
            Name = name;
            Class = roadClass;
            SpeedLimit = speedLimit;
            Lanes.AddRange(lanes);
        }

        public CrossSection Clone()
        {
            var copy = new CrossSection(Id, Name, Class, SpeedLimit, Lanes)
            {
                Overhead = Overhead, Kerb = Kerb, KerbPerSide = KerbPerSide, LeftKerb = LeftKerb, TrackGaugeMm = m_TrackGaugeMm, NoiseWalls = NoiseWalls, NoiseWallHeight = NoiseWallHeight,
                BusStops = BusStops, Steps = Steps, Lamps = Lamps, CentreLine = CentreLine, EdgeLine = EdgeLine, ReturnRail = ReturnRail, Link = Link,
                ThirdRailSideChoice = ThirdRailSideChoice, ThirdRailContactChoice = ThirdRailContactChoice, // #1177
            };
            copy.Modules.AddRange(Modules);
            return copy;
        }

        /// <summary>
        /// The speed limit of strip <paramref name="index"/>, m/s (issue #923): its own when it
        /// has one, otherwise its kind's on this road (<see cref="RoadSpeedRules.LaneLimitFor"/>:
        /// the road's <see cref="SpeedLimit"/> unless the ruleset signs that kind otherwise).
        /// </summary>
        public float LaneSpeedLimit(int index)
        {
            LaneSpec lane = Lanes[index];
            return lane.SpeedLimit > 0f && LaneRules.TakesSpeedLimit(lane.Type) ? lane.SpeedLimit : KindSpeedLimit(lane.Type);
        }

        /// <summary>The limit a lane of <paramref name="type"/> with none of its own keeps on this road, m/s.</summary>
        public float KindSpeedLimit(LaneType type) => RoadSpeedRules.Current?.LaneLimitFor(Class, type, SpeedLimit) ?? SpeedLimit;

        /// <summary>The road users strip <paramref name="index"/> carries: its own within its kind's, or all its kind's (issue #926).</summary>
        public LaneVehicles LaneVehiclesOf(int index) => LaneRules.VehiclesOf(Lanes[index].Type, Lanes[index].Vehicles);

        /// <summary>How the tram track in strip <paramref name="index"/> is laid: a track of a double line, single track or gauntlet (#1263, #1280).</summary>
        public Rail.TramTrackForm TramForm(int index) =>
            Rail.TramForms.FormOf(Lanes[index].Type == LaneType.LightRail && Lanes[index].Direction == LaneDirection.Both, Id, Lanes[index].TramForm);

        /// <summary>Whether any strip has a speed limit or road users of its own.</summary>
        public bool HasLaneRules
        {
            get
            {
                foreach (LaneSpec lane in Lanes)
                {
                    if (lane.HasOwnRules) return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Signs strip <paramref name="index"/> at <paramref name="limit"/> m/s: its own limit, or
        /// none (0) when that is its kind's on this road or the strip takes none.
        /// </summary>
        public void SetLaneSpeedLimit(int index, float limit)
        {
            LaneSpec lane = Lanes[index];
            lane.SpeedLimit = LaneRules.NormalisedLimit(lane.Type, limit, KindSpeedLimit(lane.Type));
            Lanes[index] = lane;
        }

        /// <summary>Signs strip <paramref name="index"/> for <paramref name="vehicles"/>: its own classes, or none when they are all its kind carries.</summary>
        public void SetLaneVehicles(int index, LaneVehicles vehicles)
        {
            LaneSpec lane = Lanes[index];
            lane.Vehicles = LaneRules.Normalised(lane.Type, vehicles);
            Lanes[index] = lane;
        }

        /// <summary>
        /// Takes away every strip's own speed limit that is not below <paramref name="below"/>, m/s
        /// (a limit set for the whole road is a ceiling: lanes signed lower keep theirs); all of
        /// them with the default.
        /// </summary>
        public void ClearLaneSpeedLimits(float below = 0f)
        {
            for (int i = 0; i < Lanes.Count; i++)
            {
                if (Lanes[i].SpeedLimit == 0f || Lanes[i].SpeedLimit < below - 0.01f) continue;
                LaneSpec lane = Lanes[i];
                lane.SpeedLimit = 0f;
                Lanes[i] = lane;
            }
        }

        /// <summary>Kerb to kerb including sidewalks, in metres.</summary>
        public float TotalWidth
        {
            get
            {
                float w = 0f;
                foreach (LaneSpec lane in Lanes)
                {
                    w += lane.Width;
                }

                return w;
            }
        }

        public float HalfWidth => TotalWidth * 0.5f;

        /// <summary>
        /// The network this belongs to: a railway when it has railway track,
        /// tram track of its own when its only moving lanes are tram tracks,
        /// otherwise a road. A street with tram track in it is a road that
        /// trams share with everything else on it, junctions and signals
        /// included.
        /// </summary>
        public TrackNetwork Network
        {
            get
            {
                bool tram = false;
                foreach (LaneSpec lane in Lanes)
                {
                    if (lane.Type == LaneType.Rail) return TrackNetwork.Rail;
                    if (lane.Type == LaneType.LightRail) tram = true;
                    else if (lane.Type.IsForMovingVehicles() || lane.Type.IsWalkable() || lane.Type == LaneType.Parking) return TrackNetwork.Road;
                }

                return tram ? TrackNetwork.Tram : TrackNetwork.Road;
            }
        }

        /// <summary>
        /// Distance of a lane's middle from the segment's centre line, positive to the
        /// right looking from Start to End (the side <see cref="Bezier3.Offset"/> moves to).
        /// </summary>
        public float LaneOffset(int index)
        {
            float left = -HalfWidth;
            for (int i = 0; i < index; i++)
            {
                left += Lanes[i].Width;
            }

            return left + Lanes[index].Width * 0.5f;
        }

        /// <summary>Left and right edges of a lane, as offsets from the centre line.</summary>
        public float2 LaneEdges(int index)
        {
            float middle = LaneOffset(index);
            float half = Lanes[index].Width * 0.5f;
            return new float2(middle - half, middle + half);
        }

        /// <summary>
        /// The carriageway: from the left edge of the first lane vehicles use to the right
        /// edge of the last one, as offsets from the centre line. Parking and bike lanes
        /// inside the kerbs count. Zero width when there are none.
        /// </summary>
        public float2 CarriagewayEdges()
        {
            int first = -1, last = -1;
            for (int i = 0; i < Lanes.Count; i++)
            {
                if (IsCarriageway(Lanes[i].Type))
                {
                    if (first < 0)
                    {
                        first = i;
                    }

                    last = i;
                }
            }

            return first < 0 ? float2.zero : new float2(LaneEdges(first).x, LaneEdges(last).y);
        }

        static bool IsCarriageway(LaneType type) =>
            type == LaneType.Driving || type == LaneType.Bus || type == LaneType.Biking || type == LaneType.Parking ||
            type == LaneType.SharedLeftTurn || type == LaneType.LightRail || type == LaneType.Construction ||
            type == LaneType.Shoulder || type == LaneType.Rail;

        /// <summary>Number of lanes of a type going one way.</summary>
        public int Count(LaneType type, LaneDirection direction)
        {
            int n = 0;
            foreach (LaneSpec lane in Lanes)
            {
                if (lane.Type == type && lane.Direction == direction)
                {
                    n++;
                }
            }

            return n;
        }

        public bool Has(LaneType type)
        {
            foreach (LaneSpec lane in Lanes)
            {
                if (lane.Type == type)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether general traffic can only go one way.</summary>
        public bool IsOneWay => Count(LaneType.Driving, LaneDirection.Forward) == 0 ^ Count(LaneType.Driving, LaneDirection.Backward) == 0;

        /// <summary>
        /// The same road for the other traffic side: the strips in reverse order, so
        /// traffic going forward ends up on the left. Directions stay the same.
        /// </summary>
        public CrossSection Mirrored()
        {
            CrossSection copy = Clone();
            copy.Lanes.Reverse();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneSpec lane = copy.Lanes[i];
                lane.Turns = MirrorTurns(lane.Turns);
                lane.Change = MirrorChange(lane.Change);
                copy.Lanes[i] = lane;
            }

            NegateModuleOffsets(copy);
            copy.NoiseWalls = SwapSides(copy.NoiseWalls);
            SwapKerbs(copy);
            return copy;
        }

        /// <summary>The left kerb's layout becomes the right one's and back (the strips were reversed).</summary>
        static void SwapKerbs(CrossSection section)
        {
            if (!section.KerbPerSide) return;
            (section.Kerb, section.LeftKerb) = (section.LeftKerb, section.Kerb);
        }

        /// <summary>Left walls become right ones and back (the strips were reversed).</summary>
        static NoiseWallSides SwapSides(NoiseWallSides sides) =>
            ((sides & NoiseWallSides.Left) != 0 ? NoiseWallSides.Right : NoiseWallSides.None) |
            ((sides & NoiseWallSides.Right) != 0 ? NoiseWallSides.Left : NoiseWallSides.None);

        static TurnMask MirrorTurns(TurnMask turns)
        {
            TurnMask result = turns & (TurnMask.Straight | TurnMask.UTurn);
            if ((turns & TurnMask.Left) != 0) result |= TurnMask.Right;
            if ((turns & TurnMask.Right) != 0) result |= TurnMask.Left;
            if ((turns & TurnMask.SlightLeft) != 0) result |= TurnMask.SlightRight;
            if ((turns & TurnMask.SlightRight) != 0) result |= TurnMask.SlightLeft;
            return result;
        }

        /// <summary>A lane-change ban for the other traffic side: its neighbours change sides, as its turns do.</summary>
        static LaneChangeBan MirrorChange(LaneChangeBan ban) =>
            ((ban & LaneChangeBan.Left) != 0 ? LaneChangeBan.Right : LaneChangeBan.None) |
            ((ban & LaneChangeBan.Right) != 0 ? LaneChangeBan.Left : LaneChangeBan.None);

        /// <summary>The same road seen from its End: strips reversed and directions swapped.</summary>
        public CrossSection Reversed()
        {
            CrossSection copy = Clone();
            copy.Lanes.Reverse();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneSpec lane = copy.Lanes[i];
                lane.Direction = lane.Direction switch
                {
                    LaneDirection.Forward => LaneDirection.Backward,
                    LaneDirection.Backward => LaneDirection.Forward,
                    _ => lane.Direction,
                };
                copy.Lanes[i] = lane;
            }

            NegateModuleOffsets(copy);
            copy.NoiseWalls = SwapSides(copy.NoiseWalls);
            SwapKerbs(copy);
            copy.CentreLine = CentreLineChoices.Reversed(copy.CentreLine);
            copy.ThirdRailSideChoice = ThirdRailChoices.Reversed(copy.ThirdRailSideChoice); // #1177: left of the way it runs is right the other way
            return copy;
        }

        static void NegateModuleOffsets(CrossSection section)
        {
            for (int i = 0; i < section.Modules.Count; i++)
            {
                UndergroundModule module = section.Modules[i];
                module.Offset = -module.Offset;
                section.Modules[i] = module;
            }
        }

        /// <summary>Problems that make the cross-section unusable; empty when it is fine.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            if (Lanes.Count == 0)
            {
                problems.Add("a road needs at least one lane");
            }

            for (int i = 0; i < Lanes.Count; i++)
            {
                LaneSpec lane = Lanes[i];
                // A guided tram's own track (#1283) is as narrow as its track in a street.
                float least = lane.Type == LaneType.Rail && Rail.CentralRail.Is(TrackGaugeMm) ? LaneType.LightRail.MinWidth() : lane.Type.MinWidth();
                if (lane.Width < least - 1e-4f)
                {
                    problems.Add(FormattableString.Invariant($"lane {i} ({lane.Type}) is {lane.Width:0.##} m wide, under the {least:0.##} m minimum"));
                }

                string own = LaneRules.Problem(lane.Type, lane.SpeedLimit, lane.Vehicles, i); // issues #923, #926
                if (own != null)
                {
                    problems.Add(own);
                }

                bool directed = lane.Type.IsForMovingVehicles() || lane.Type == LaneType.Parking;
                // A railway track may be worked both ways (a single or reversible track), and a tram track (single or gauntlet track, #1263).
                if (directed && lane.Direction == LaneDirection.Both && !lane.Type.MayRunBothWays())
                {
                    problems.Add($"lane {i} ({lane.Type}) needs a direction");
                }
            }

            foreach (UndergroundModule module in Modules)
            {
                if (math.abs(module.Offset) > HalfWidth + 1e-3f)
                {
                    problems.Add(FormattableString.Invariant($"the {module.Kind} line at {module.Offset:0.##} m is outside the road"));
                }

                if (module.Depth <= 0f)
                {
                    problems.Add($"the {module.Kind} line must be underground");
                }
            }

            if (SpeedLimit <= 0f)
            {
                problems.Add("the speed limit must be above zero");
            }

            if ((Overhead & OverheadWires.TramCatenary) != 0 && !Has(LaneType.LightRail))
            {
                problems.Add("tram wires need tram track");
            }

            if ((Overhead & (OverheadWires.RailCatenary | OverheadWires.ThirdRail)) != 0 && !Has(LaneType.Rail))
            {
                problems.Add("railway electrification needs railway track");
            }

            if ((Overhead & OverheadWires.Trolleybus) != 0 && !Has(LaneType.Driving) && !Has(LaneType.Bus))
            {
                problems.Add("trolleybus wires need a lane buses can use");
            }

            if (NoiseWalls != NoiseWallSides.None && NoiseWallHeight != 0f &&
                !(NoiseWallHeight >= MinNoiseWallHeight && NoiseWallHeight <= MaxNoiseWallHeight))
            {
                problems.Add($"noise walls must be {MinNoiseWallHeight:0} to {MaxNoiseWallHeight:0} m high");
            }

            return problems;
        }

        /// <summary>A short text form, such as "S2.5 D3.5< D3.5> S2.5", for logs and tests.</summary>
        public override string ToString()
        {
            var text = new StringBuilder();
            foreach (LaneSpec lane in Lanes)
            {
                if (text.Length > 0)
                {
                    text.Append(' ');
                }

                text.Append(lane.Type switch
                {
                    LaneType.Driving => "D",
                    LaneType.Parking => "P",
                    LaneType.Sidewalk => "S",
                    LaneType.Shoulder => "H",
                    LaneType.Biking => "B",
                    LaneType.Bus => "U",
                    LaneType.SharedLeftTurn => "T",
                    LaneType.Construction => "C",
                    LaneType.Buffer => "|",
                    LaneType.Median => "M",
                    LaneType.LightRail => "R",
                    LaneType.Planting => "G",
                    LaneType.Rail => "Y",
                    _ => "?",
                });
                text.Append(lane.Width.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                text.Append(lane.Direction switch
                {
                    LaneDirection.Forward => ">",
                    LaneDirection.Backward => "<",
                    _ => "",
                });
                if (lane.SpeedLimit > 0f)
                {
                    text.Append('@').Append((lane.SpeedLimit * 3.6f).ToString("0", System.Globalization.CultureInfo.InvariantCulture));
                }

                if (lane.Vehicles != LaneVehicles.None)
                {
                    text.Append('[').Append(lane.Vehicles).Append(']');
                }
            }

            if (Overhead != OverheadWires.None)
            {
                text.Append(" ^").Append(Overhead);
            }

            int gauge = TrackGaugeMm;
            if (Rail.CentralRail.Is(gauge))
            {
                text.Append(" central rail");
            }
            else if (Rail.TrackGauges.IsSet(gauge) && (gauge != Rail.RailRules.StandardGaugeMm || Network == TrackNetwork.Rail))
            {
                text.Append(" gauge ").Append(gauge).Append(" mm");
            }

            if (KerbPerSide && Has(LaneType.Parking))
            {
                text.Append(" P left:").Append(LeftKerb).Append(" right:").Append(Kerb);
            }
            else if (!Kerb.Equals(default(KerbParking)) && Has(LaneType.Parking))
            {
                text.Append(" P:").Append(Kerb);
            }

            if (NoiseWalls != NoiseWallSides.None)
            {
                text.Append(" walls ").Append(NoiseWalls).Append(' ')
                    .Append(NoiseWallHeightOrDefault.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append(" m");
            }

            if (Unlit)
            {
                text.Append(" unlit");
            }

            if (CentreLine != CentreLineChoice.Auto)
            {
                text.Append(" centre ").Append(CentreLine);
            }

            if (EdgeLine != EdgeLineChoice.Auto)
            {
                text.Append(" edge ").Append(EdgeLine); // #1406
            }

            if (HasReturnRail)
            {
                text.Append(" return rail");
            }

            if (ThirdRailSideChoice != 0 && (Overhead & OverheadWires.ThirdRail) != 0)
            {
                text.Append(" third rail ").Append(Rail.ThirdRailLayout.SideWord(ThirdRailChoices.SideOf(ThirdRailSideChoice)));
            }

            if (ThirdRailContactChoice != 0 && (Overhead & OverheadWires.ThirdRail) != 0)
            {
                text.Append(' ').Append(Rail.ThirdRailLayout.ContactWord(ThirdRailChoices.ContactOf(ThirdRailContactChoice))).Append(" contact");
            }

            if (Link)
            {
                text.Append(" link");
            }

            return text.ToString();
        }
    }
}
