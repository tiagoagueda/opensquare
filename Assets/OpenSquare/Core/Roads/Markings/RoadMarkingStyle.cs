using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Markings
{
    /// <summary>The paint a line is in.</summary>
    public enum MarkingColour : byte
    {
        White,
        Yellow,
    }

    /// <summary>How a strip beside a traffic lane is lined where the lane meets it.</summary>
    public enum EdgeLineKind : byte
    {
        /// <summary>No line.</summary>
        None,
        Solid,
        Dashed,
    }

    /// <summary>
    /// One region's road markings (issues #1139, #1133, #1118; region rules #962): the colour of the
    /// line between opposing traffic, how lanes are dashed, where edge lines are drawn, and how
    /// stop lines, give-way lines and crossings look. A region's pack adds a style; nothing
    /// else in the code names a colour or a convention. Pure.
    /// </summary>
    public sealed class RoadMarkingStyle
    {
        /// <summary>The style's id: the id of the speed sign style of the same region ("vienna", "us").</summary>
        public string Id { get; }

        public RoadMarkingStyle(string id) => Id = id;

        /// <summary>Paint of the line between opposing traffic, and of the lines at a shared turn lane.</summary>
        public MarkingColour CentreColour = MarkingColour.White;

        /// <summary>Paint of lane lines (same direction), edge lines, stop and give-way lines and crossings.</summary>
        public MarkingColour LaneColour = MarkingColour.White;

        /// <summary>Dash and gap of a lane line below <see cref="FastFrom"/>, metres.</summary>
        public float DashLength = 3f, DashGap = 6f;

        /// <summary>Dash and gap on fast roads, metres.</summary>
        public float FastDashLength = 4.5f, FastDashGap = 13.5f;

        /// <summary>The limit, m/s, from which the long dash is used and a two-lane road's centre line is solid.</summary>
        public float FastFrom = 22.2f;

        /// <summary>
        /// The narrowest carriageway of a two-lane road that gets a centre line, metres; narrower
        /// local streets have none.
        /// </summary>
        public float CentreLineFromWidth = 5.5f;

        /// <summary>How far apart the two strokes of a double or compound line are, metres from middle to middle.</summary>
        public float DoubleLineSpacing = 0.3f;

        /// <summary>Lines between a traffic lane and a parking strip, a shoulder, a buffer, and a bike lane.</summary>
        public EdgeLineKind ParkingEdge = EdgeLineKind.Solid;
        public EdgeLineKind ShoulderEdge = EdgeLineKind.Solid;
        public EdgeLineKind BufferEdge = EdgeLineKind.Solid;
        public EdgeLineKind BikeEdge = EdgeLineKind.Solid;

        /// <summary>How the edge line of a road with no kerb crosses the mouth of a side road: broken, or not drawn there (#1133).</summary>
        public EdgeLineKind MouthEdge = EdgeLineKind.Dashed;

        /// <summary>Whether a road with no kerb (rural, trunk, motorway) has an edge line along its outer traffic lanes.</summary>
        public bool OuterEdgeLines = true;

        /// <summary>Whether each side of a shared turn lane is a solid line outside and a dashed one inside.</summary>
        public bool CompoundTurnLaneLines = true;

        /// <summary>Whether a lane change ban (<c>change:lanes</c>) is drawn as a solid lane line.</summary>
        public bool SolidWhereChangeBanned = true;

        /// <summary>Whether yielding approaches have triangles (sharks' teeth) instead of a dashed line.</summary>
        public bool GiveWayTeeth = false;

        /// <summary>Whether an unmarked crossing has two dashed edge lines (false: nothing is drawn).</summary>
        public bool UnmarkedCrossingEdges = false;

        /// <summary>Zebra bars: how thick along the walking path, the gap between, and how long across it, metres.</summary>
        public float ZebraBar = 0.5f, ZebraGap = 0.5f, ZebraLength = 3.2f;

        /// <summary>Stop line thickness, metres.</summary>
        public float StopLineWidth = 0.5f;

        /// <summary>Dash and gap of a give-way line, metres.</summary>
        public float GiveWayDash = 0.6f, GiveWayGap = 0.4f;

        /// <summary>
        /// Whether a road's approach to a level crossing (railway or tram track of its own) has a stop line
        /// before the barrier or signal (#1141); false leaves the give-way line of a minor road.
        /// </summary>
        public bool LevelCrossingStopLine = true;

        /// <summary>Whether the lane arrows are drawn.</summary>
        public bool LaneArrows = true;

        // ------------------------------------------------ coloured lanes, bays and words (#1406)

        /// <summary>The colour bus lanes, tram lanes in the street and cycle lanes are laid in.</summary>
        public LaneTint BusLaneColour = LaneTint.Red, TramLaneColour = LaneTint.None, BikeLaneColour = LaneTint.Red;

        /// <summary>Whether bus and cycle lanes have their word or picture painted on them, and the word of a bus lane.</summary>
        public bool LaneSymbols = true;
        public string BusLaneText = "BUS";

        /// <summary>Whether the lines between parking bays are drawn, and the words in the bays kept for some.</summary>
        public bool BayLines = true;
        public string TaxiText = "TAXI", PoliceText = "POLICE", LoadingText = "LOADING";

        /// <summary>The paint of box junctions, stretches kept clear and hatched islands.</summary>
        public MarkingColour BoxColour = MarkingColour.Yellow, HatchColour = MarkingColour.White;

        /// <summary>The words the text tool offers here.</summary>
        public string[] Words = { "STOP", "BUS", "SLOW", "TAXI" };

        /// <summary>The colour a kind of lane is laid in.</summary>
        public LaneTint TintOf(Lanes.LaneType type) => type switch
        {
            Lanes.LaneType.Bus => BusLaneColour,
            Lanes.LaneType.LightRail => TramLaneColour,
            Lanes.LaneType.Biking => BikeLaneColour,
            _ => LaneTint.None,
        };

        /// <summary>The dash and gap lane lines have on a road with this speed limit, m/s.</summary>
        public void Dash(float speedLimit, out float dash, out float gap)
        {
            bool fast = speedLimit >= FastFrom;
            dash = fast ? FastDashLength : DashLength;
            gap = fast ? FastDashGap : DashGap;
        }
    }

    /// <summary>
    /// The marking styles there are, and which one a region uses. The Vienna Convention's white
    /// centre lines, and the United States' yellow line between opposing traffic. A region's pack
    /// adds its own (<see cref="Register"/>), ahead of the built-in ones.
    /// </summary>
    public static class RoadMarkingStyles
    {
        public static readonly RoadMarkingStyle Vienna = new RoadMarkingStyle("vienna");

        public static readonly RoadMarkingStyle UnitedStates = new RoadMarkingStyle("us")
        {
            CentreColour = MarkingColour.Yellow,
            // 10 ft dashes and 30 ft gaps on the open road.
            DashLength = 3f, DashGap = 9f,
            FastDashLength = 3f, FastDashGap = 9f,
            FastFrom = 20f,
            ParkingEdge = EdgeLineKind.None,
            BufferEdge = EdgeLineKind.Solid,
            GiveWayTeeth = true,
            MouthEdge = EdgeLineKind.None,
            BikeLaneColour = LaneTint.Green,
            TramLaneColour = LaneTint.Red,
            BoxColour = MarkingColour.White,
            Words = new[] { "STOP", "ONLY", "BUS", "SCHOOL" },
        };

        static readonly List<RoadMarkingStyle> s_Styles = new List<RoadMarkingStyle> { Vienna, UnitedStates };

        public static IReadOnlyList<RoadMarkingStyle> All => s_Styles;

        public static void Register(RoadMarkingStyle style)
        {
            if (style != null) s_Styles.Insert(0, style);
        }

        public static void Unregister(RoadMarkingStyle style) => s_Styles.Remove(style);

        /// <summary>
        /// The style of the city being played (#1406): its region kit's, else the one named after its signs, else the Vienna one.
        /// The map's region decides, not the units the player reads distances in.
        /// </summary>
        public static RoadMarkingStyle Active
        {
            get
            {
                Regions.RegionKit kit = Regions.RegionKitCatalog.InForce;
                if (kit == null) return Vienna;
                // A kit gives its signs or names a convention (#962): either names the markings that go with them.
                return kit.Markings ?? For(SpeedSignStyles.For(kit, kit.Units).Id);
            }
        }

        /// <summary>The style with this id (the speed sign style's id of the region), the Vienna one when none has.</summary>
        public static RoadMarkingStyle For(string id)
        {
            foreach (RoadMarkingStyle style in s_Styles)
            {
                if (style.Id == id) return style;
            }

            return Vienna;
        }
    }
}
