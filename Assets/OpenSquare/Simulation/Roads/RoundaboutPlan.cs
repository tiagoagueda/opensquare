using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// What placing a roundabout would do, worked out without changing anything:
    /// where its centre lands (on a junction, on a road or on open ground), the
    /// roads it takes in, and why it would be refused. The road tool shows it as
    /// the preview; <see cref="RoadNetworkEditor.BuildRoundabout"/> refuses a
    /// roundabout whose plan is not valid.
    /// </summary>
    public sealed class RoundaboutPlan
    {
        public enum Problem
        {
            None,

            /// <summary>Part of the ring would be off the map.</summary>
            OutsideMap,

            /// <summary>Part of the ring would be in water.</summary>
            Water,

            /// <summary>A road on a bridge or in a tunnel passes through the place.</summary>
            OnStructure,

            /// <summary>A road passes so close to the ring that they would overlap without meeting.</summary>
            RoadTooClose,

            /// <summary>Two roads would join the ring too close together.</summary>
            ArmsTooClose,

            /// <summary>A junction just outside the ring would leave a stub of road too short to keep.</summary>
            JunctionTooClose,

            /// <summary>A road with tram track reaches the ring, which has none to carry it on.</summary>
            TramTrack,

            /// <summary>Track the ring would cut or take in has a drawn platform beside it (#1388): <see cref="PlatformRefusal"/> says why.</summary>
            Platform,

            /// <summary>The roundabout there has this design already (issue #737).</summary>
            SameDesign,

            /// <summary>What is left of the roundabout there lies on no circle, so it has no centre to be redesigned about (issue #737).</summary>
            BrokenRing,

            /// <summary>A road that met the old ring would have to be moved too far, or over another road, to reach the smaller one (issue #737).</summary>
            RoadMoves,

            /// <summary>Below ground its cavern or box cannot be dug here (#1679): <see cref="CavernRefusal"/> says why.</summary>
            Cavern,

            /// <summary>A tunnel would get too steep to reach the level ring below ground (#1679).</summary>
            TooSteep,
        }

        public Problem Issue;
        public bool Valid => Issue == Problem.None;

        public RoundaboutSize Size;
        public RoundaboutSpec Spec;
        public float3 Centre;

        /// <summary>The junction the roundabout replaces, or Entity.Null.</summary>
        public Entity Junction;

        /// <summary>The road it was placed on (when not on a junction), or Entity.Null.</summary>
        public Entity Road;

        /// <summary>The roundabout it takes the place of (issue #737), redesigned about its own centre; null for a new one.</summary>
        public RoadNetworkEditor.StandingRing Replaces;

        /// <summary>What taking that one away gives its owner back (positive) or costs (negative), in cents: a demolition's price.</summary>
        public long OldRingCents;

        /// <summary>New stretches of the roads carried on to a smaller ring (issue #737), and half their width: graded, and in the bill.</summary>
        public readonly List<(Bezier3 curve, float halfWidth)> Extensions = new List<(Bezier3 curve, float halfWidth)>();

        /// <summary>Angles (from +X towards +Z, radians) where roads join the ring.</summary>
        public readonly List<float> ArmAngles = new List<float>();

        /// <summary>Segments the roundabout cuts or removes.</summary>
        public int RoadsTaken;

        /// <summary>The ring's cross-section; null when the plan is not valid.</summary>
        public CrossSection Ring;

        /// <summary>The sides traffic keeps to on the ring (#1729): its place's, or those of the ring it takes the place of.</summary>
        public Core.Setup.TrafficSides Sides = Core.Roads.SegmentSides.OfMap;

        /// <summary>What the ring itself costs, earthworks apart (the scenario editor charges nothing).</summary>
        public RoadCostEstimate Construction = new RoadCostEstimate();

        /// <summary>
        /// The ring's earthworks, once estimated (<see cref="RoadNetworkEditor.EstimateRoundaboutEarthworks"/>,
        /// issue #886); nothing before.
        /// </summary>
        public TerraformResult Earthworks;

        /// <summary>The hillsides over tunnel mouths near it, which its grading leaves alone (#1763).</summary>
        internal HillOverMouth[] Hills;

        /// <summary>The whole bill: the ring, its cavern and, once estimated, its earthworks, in currency units.</summary>
        /// <remarks>The felling fee of the wood it takes (issue #1823) is part of the earthworks' price.</remarks>
        public double TotalCost => Earthworks.Cost + (Construction.Total + TunnelCents) / 100.0;

        /// <summary>The ring lies in a tunnel (#1679), level at the height of <see cref="Centre"/>, in <see cref="Cavern"/>.</summary>
        public bool Below;
        public RingCavern Cavern;

        /// <summary>For <see cref="Problem.Cavern"/>: why, an English text marked for translation.</summary>
        public string CavernRefusal;

        /// <summary>What lies below ground in the cavern's way, and where they meet (#2006); null when nothing does.</summary>
        public List<InTheWay> CavernBlocking;

        /// <summary>Digging and equipping the cavern, and moving lines out of its way, cents; and the days it takes.</summary>
        public long TunnelCents;
        public int TunnelDays;

        /// <summary>What keeping the ring would cost its owner a year, in cents.</summary>
        public long UpkeepPerYearCents;

        /// <summary>A state road is taken in, or the ring would be one: only the state may build it.</summary>
        public bool StateRoad;

        /// <summary>
        /// Why the municipality may not build it (translatable): it would destroy
        /// another level's line under a road it takes in, one the ring does not
        /// carry on (issue #818). Null when none would go.
        /// </summary>
        public string StateLineRefusal;

        /// <summary>For <see cref="Problem.Platform"/>: why, an English text marked for translation (<c>Stations.PlatformGuard</c>, #1388).</summary>
        public string PlatformRefusal;

        /// <summary>For a ring built below ground: the tunnels it cut, as they were, so the build can be undone (#1679).</summary>
        public readonly List<RoundaboutCutRoad> CutRoads = new List<RoundaboutCutRoad>();
        public readonly List<CrossSection> CutSections = new List<CrossSection>();

        /// <summary>The ring's segments once built (<see cref="RoadNetworkEditor.BuildRoundabout"/>), so the build can note what was paid for each (issue #543).</summary>
        public readonly List<Entity> RingSegments = new List<Entity>();

        /// <summary>
        /// Built in the place of another ring, some of what the player had set at that one's junctions did not fit and was
        /// dropped (#1653): the player is told. Set by <see cref="RoadNetworkEditor.BuildRoundabout"/>.
        /// </summary>
        public bool SettingsDropped;
    }
}
