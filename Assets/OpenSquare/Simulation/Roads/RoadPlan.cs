using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// What building a road would do, worked out without changing anything:
    /// whether it is allowed, its height profile, where it needs earthworks or
    /// a viaduct, which roads it joins or passes over, and the price. The road
    /// tool shows it as the preview; <see cref="RoadNetworkEditor.BuildRoad(Unity.Entities.EntityManager, Bezier3, Core.Roads.Lanes.CrossSection, RoadVerticalMode, TerraformContext, out TerraformResult, out RoadGrading.StructureResult)"/>
    /// refuses a road whose plan is not valid.
    /// </summary>
    public sealed class RoadPlan
    {
        public enum Problem
        {
            None,

            /// <summary>Shorter than <see cref="RoadSpec.MinSegmentLength"/>, or both ends on the same junction.</summary>
            TooShort,

            /// <summary>The cross-section does not validate.</summary>
            BadCrossSection,

            /// <summary>Leaves the map.</summary>
            OutsideMap,

            /// <summary>Runs through water off a viaduct, or ends in water.</summary>
            Water,

            /// <summary>The constant slope is steeper than the road class allows.</summary>
            TooSteep,

            /// <summary>Crosses a road too close above or below it to pass, and not level enough to join it.</summary>
            CrossingHeight,

            /// <summary>A bridge cannot be built as drawn: too low over something, or a span too long (<see cref="BridgeIssue"/>).</summary>
            Bridge,

            /// <summary>Passes under a bridge where one of its piers stands.</summary>
            Pier,

            /// <summary>A tunnel part cannot be dug (see <see cref="Tunnel"/>'s problem).</summary>
            Tunnel,

            /// <summary>Would cross a high-speed line, a metro or a third-rail line on the level: it must pass over or under.</summary>
            LevelCrossing,

            /// <summary>Would cross a railway or tram track on the level, and it is a motorway or an expressway: it must pass over or under.</summary>
            GradeSeparatedLevelCrossing,

            /// <summary>
            /// A railway curve tighter than its kind's least radius, or a road curve tighter than its class's
            /// least radius for its design speed where that is a hard limit (<see cref="Radius"/> against <see cref="LeastRadius"/>).
            /// </summary>
            TooTightCurve,

            /// <summary>
            /// A viaduct, an embankment or a bridge's towers would rise above an airport cone or a
            /// protected view (issue #573; <see cref="HeightLimitShort"/> by how much, <see cref="HeightLimitSource"/> whose).
            /// </summary>
            HeightLimit,

            /// <summary>
            /// A railway would join another system's track at a junction although no train runs
            /// on both (issue #433: metro and main line), and the rules name no interchange between
            /// them (<see cref="Core.Transit.TrainRoutes.TracksJoin"/>; the kinds in <see cref="ApartKinds"/>).
            /// </summary>
            SystemsApart,

            /// <summary>A street on the level would run across the platform of a standing surface station (issue #824): over or under it is allowed.</summary>
            StationPlatform,

            /// <summary>
            /// A railway would join track at an angle too sharp for a switch with no room along the arms
            /// for the curve between them (#1154): <see cref="BendTurn"/>, <see cref="BendNeed"/>, <see cref="BendHave"/>.
            /// </summary>
            TrackBend,

            /// <summary>
            /// Built nothing because every part of it lies on a road already built between the same junctions
            /// (issue #1114: a city import's street OSM draws twice). Only an import's record says it; the road
            /// tool's plan never does.
            /// </summary>
            Duplicate,

            /// <summary>
            /// A railway would branch off track where no switch fits before the next junction (#1147):
            /// <see cref="SwitchNeed"/>, <see cref="SwitchHave"/>.
            /// </summary>
            SwitchRoom,

            /// <summary>
            /// It would put a junction, a switch or a crossing at a drawn platform, or change track under an exempt one
            /// (#1388, A7, A8, X2): <see cref="PlatformReason"/> says which. The player removes the platform first.
            /// Also over a goods terminal (#1363) or the ground an airport uses (#1703).
            /// </summary>
            Platform,
        }

        /// <summary>For <see cref="Problem.Platform"/>: why, an English text marked for translation (<c>Stations.PlatformGuard</c>).</summary>
        public string PlatformReason;

        /// <summary>
        /// Switches a railway lays where it branches off track (#1147): how many (one per track), the
        /// size of the largest (<c>RailSwitches.Sizes</c> index + 1) and their price, cents, part of
        /// <see cref="Construction"/>. For <see cref="Problem.SwitchRoom"/>: the length the shortest
        /// switch needs and the room before the next junction, metres.
        /// </summary>
        public int Switches;
        public byte SwitchSize;
        public long SwitchCents;
        /// <summary>Upkeep a year of those switches, cents (#1395, S5).</summary>
        public long SwitchUpkeepCents;
        public float SwitchNeed, SwitchHave;

        /// <summary>For <see cref="Problem.TrackBend"/>: the turn in degrees, the length the curve needs along each arm and the most the shorter arm gives, metres.</summary>
        public float BendTurn, BendNeed, BendHave;

        /// <summary>For <see cref="Problem.SystemsApart"/>: the kind of the railway drawn and of the one it would join.</summary>
        public (Core.Rail.RailKind drawn, Core.Rail.RailKind other) ApartKinds;

        /// <summary>Junctions with another system's track an import lets through (#433, <see cref="RoadNetworkEditor.AllowingSystemLinks"/>).</summary>
        public int SystemLinks;

        /// <summary>For <see cref="Problem.HeightLimit"/>: metres the road's structure reaches over the limit.</summary>
        public float HeightLimitShort;

        /// <summary>For <see cref="Problem.HeightLimit"/>: whose limit it is.</summary>
        public Core.Terrain.Layers.HeightLimitSource HeightLimitSource;

        /// <summary>The tightest radius drawn, and the least the railway's kind or the road's class allows, metres.</summary>
        public float Radius;
        public float LeastRadius;

        /// <summary>
        /// Roads: the speed traffic keeps to on a curve tighter than the class's least
        /// radius (an urban street), km/h; +∞ when the curves allow the design speed.
        /// </summary>
        public float AdvisedSpeedKmh = float.PositiveInfinity;

        /// <summary>The cross-section is a railway's (its curves follow the kind's limits, not a road class's).</summary>
        public bool Railway;

        /// <summary>The slope mode it is built with: the one asked for, or elevated for a <see cref="Ramp"/>.</summary>
        public RoadVerticalMode Mode;

        /// <summary>
        /// A ramp (#164): an end joins a road in the air, so a road drawn to keep
        /// to the ground is built elevated where high instead, its free end on the ground.
        /// </summary>
        public bool Ramp;

        /// <summary>
        /// An end joins a landmark's deck under the ground (#925), so the road is
        /// built tunnelling where deep instead, its free end on the ground.
        /// </summary>
        public bool TunnelRamp;

        /// <summary>
        /// When <see cref="Problem.TooSteep"/>: how long the road would have to be,
        /// metres along the ground, to climb from end to end within the limit; 0 when its length is not the trouble.
        /// </summary>
        public float LeastLength;

        /// <summary>
        /// A limit a city import's piece is built over (#1245, <see cref="RoadNetworkEditor.WithImportOverLimit{T}"/>):
        /// <see cref="Problem.TooSteep"/> or <see cref="Problem.TooTightCurve"/>, the problem it would have been refused for;
        /// <see cref="Problem.None"/> when it keeps to its limits. Never set for a road the player draws.
        /// </summary>
        public Problem OverLimit;

        /// <summary>
        /// A city import's piece mapped through a real landmark's pier or tower (#1212,
        /// <c>RoadNetworkEditor.ImportLandmarks.cs</c>): built as mapped, where the player's road would be refused
        /// (<see cref="Problem.Pier"/>). Never set for a road the player draws.
        /// </summary>
        public bool ThroughLandmark;

        /// <summary>The bridge type asked for, and how high the road's new ends stand above the ground.</summary>
        public RoadShape Shape;

        /// <summary>What is asked of its bridges: the design and piers of <see cref="Shape"/>, for what the section carries, in the year it is built (#1765).</summary>
        public BridgeWish BridgeWish;
        public Problem Issue;
        public bool Valid => Issue == Problem.None;

        /// <summary>Heights of the road's two ends, in metres.</summary>
        public float StartHeight;
        public float EndHeight;

        /// <summary>Steepest grade along the road, and the most its class allows (fractions).</summary>
        public float Grade;
        public float MaxGrade;

        /// <summary>In tunnel mode, how steep it may be in the tunnel and on a short ramp (#1763); switched off for what goes back as it stood and by the design-rules cheat.</summary>
        public GradeLimits Grades;
        public bool NoGradeLimits;

        /// <summary>
        /// A city import's piece (#1763): its tunnels have no limits of their own, as a map's tunnel may be steeper than
        /// a new one. Steeper than its class allows it is built over its limit, as any other piece (#1245).
        /// </summary>
        public bool AsMapped;

        /// <summary>
        /// Whether the roads and railways it meets are passed under (#1763): what the ramps would need where they have no
        /// room, and it meets them on the level.
        /// </summary>
        public PathUnderpass.Result Dip;

        /// <summary>How deep its tunnel starts where it dips, metres below the ground (0 without a dip), and whether that is with the street right on its roof.</summary>
        public float DipFrom;
        public bool StreetRoof;

        /// <summary>Estimated cut and fill, and its price.</summary>
        public TerraformResult Earthworks;

        /// <summary>Length and price of viaduct.</summary>
        public RoadGrading.StructureResult Structures;

        /// <summary>Tunnels: length, method, price, and what stops them if anything.</summary>
        public UndergroundTunnels.Result Tunnel;

        /// <summary>One tunnel of the road, from portal to portal, as curve parameters (0 at the start, 1 at the end).</summary>
        public struct TunnelStretch
        {
            public float From, To;

            /// <summary>This tunnel alone: its method, speed limit, upkeep and load.</summary>
            public UndergroundTunnels.Result Run;
        }

        /// <summary>
        /// Each tunnel of the road. Built, a tunnel is its own segments, split
        /// from the approaches at <see cref="Breaks"/>, and its limits hold only there.
        /// </summary>
        public readonly List<TunnelStretch> TunnelStretches = new List<TunnelStretch>();

        /// <summary>The hillsides over the mouths, its own and standing ones near it, that its grading leaves alone (#1763); null for none.</summary>
        internal HillOverMouth[] Hills;

        /// <summary>
        /// Where the built road gets a node of its own besides its ends and
        /// junctions (curve parameter, road height): the portals, and the bends
        /// of a road that dives under water to tunnel depth.
        /// </summary>
        public readonly List<(float t, float height)> Breaks = new List<(float t, float height)>();

        /// <summary>
        /// The bends (curve parameter, height) that take a path, road or railway under the streets and railways it meets
        /// (#1679, #1763), or the one where its ramp of the slope chosen ends; or a bridge
        /// over what is in its way (#1765, <see cref="Crest"/>); also in <see cref="Breaks"/>.
        /// </summary>
        public readonly List<(float t, float height)> Underpass = new List<(float t, float height)>();

        /// <summary>It climbs over what its straight line is too low for and comes down again (<see cref="RoadShape.Crest"/>), or to a height at a slope chosen.</summary>
        public bool Crest;

        /// <summary>
        /// With it the crossing is wider than the bridges already built there were made for (#1765): they are too low over the
        /// water now, or a pier of theirs stands in its channel. They stay as they are; the player is told.
        /// </summary>
        public bool RiverRaised;

        /// <summary>The water it crosses as one crossing with the bridges it goes on from, or null (#1765).</summary>
        public WaterCrossing Water;

        /// <summary>The dig method asked for, or null for the recommended one.</summary>
        public DigMethod? Dig;

        /// <summary>The bore layout asked for.</summary>
        public TunnelLayout Layout;

        /// <summary>Existing roads it would join at a new junction, and pass over or under.</summary>
        public int Junctions;
        public int GradeSeparations;

        /// <summary>The centre line with heights, piece by piece between junctions, for the preview.</summary>
        public readonly List<float3> Profile = new List<float3>();

        /// <summary>For each <see cref="Profile"/> point: carried on a viaduct.</summary>
        public readonly List<bool> OnStructure = new List<bool>();

        /// <summary>For each <see cref="Profile"/> point: in a tunnel.</summary>
        public readonly List<bool> InTunnel = new List<bool>();

        /// <summary>Where each piece of <see cref="Profile"/> begins (pieces are not joined to each other).</summary>
        public readonly List<int> PieceStarts = new List<int>();

        /// <summary>The bridges of each piece of <see cref="Profile"/>, in metres along that piece (elevated roads only).</summary>
        public readonly List<BridgeDesign> Bridges = new List<BridgeDesign>();

        /// <summary>Why the bridge cannot be built, when <see cref="Issue"/> is <see cref="Problem.Bridge"/>.</summary>
        public BridgeIssue BridgeIssue;

        /// <summary>
        /// For <see cref="Problem.CrossingHeight"/> under a bridge (issue #35):
        /// metres the road would have to go lower to keep its clearance under
        /// the deck; 0 when the crossing is not under one.
        /// </summary>
        public float ClearanceShort;

        /// <summary>The longest span of all the road's bridges (default when there are none).</summary>
        public BridgeSpan MainSpan
        {
            get
            {
                BridgeSpan main = default;
                foreach (BridgeDesign d in Bridges)
                {
                    BridgeSpan m = d.Main;
                    if (m.Length > main.Length) main = m;
                }

                return main;
            }
        }

        /// <summary>Everything it costs in the context it was planned in.</summary>
        /// <summary>The road itself: paving, trees, pipes and cables, track, wires, chargers (preview only; nothing in the scenario editor).</summary>
        public RoadCostEstimate Construction = new RoadCostEstimate();

        /// <summary>What keeping the road would cost its owner a year, in cents.</summary>
        public long UpkeepPerYearCents;

        /// <summary>Roads of this kind are the state's: the municipality cannot build them, and the state pays.</summary>
        public bool StateRoad;

        /// <summary>
        /// Days the road outside its tunnels takes to build, closed to traffic
        /// meanwhile (#152, <see cref="RoadWorksSystem"/>); 0 when built at once
        /// (the scenario editor). Preview only.
        /// </summary>
        public int BuildDays;

        /// <summary>The wood it would fell (issue #1823), in a game only; null when not worked out.</summary>
        public Core.Forestry.ForestStands.Felling Wood;

        /// <summary>The felling fee for <see cref="Wood"/>, cents; paid with the earthworks.</summary>
        public long WoodCents;

        public double TotalCost => Earthworks.Cost + Structures.Cost + Tunnel.Cost + (Construction.Total + WoodCents) / 100.0;
    }
}
