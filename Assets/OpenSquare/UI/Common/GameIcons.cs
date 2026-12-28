namespace OpenSquare.UI
{
    /// <summary>
    /// The names of the game's own pictograms for bridges, road heights, lane
    /// directions and turn markings, used by name (<see cref="Icon(string)"/>).
    /// Their glyphs are drawn in Tools/assets/glyph_shapes.py and shipped in
    /// core.pictures like every other (<see cref="GlyphPictures"/>).
    /// </summary>
    public static class GameIcons
    {
        public const string BridgeAuto = "os-bridge-auto";
        public const string BridgeViaduct = "os-bridge-viaduct";
        public const string BridgeGirder = "os-bridge-girder";
        public const string BridgeArch = "os-bridge-arch";
        public const string BridgeCableStayed = "os-bridge-cable-stayed";
        public const string BridgeSuspension = "os-bridge-suspension";
        public const string RoadHeight = "os-road-height";

        // Lane editor (issue #159): directions along the strip and turn markings. Names used by Core's LaneStripChoices.
        public const string LaneForward = "os-lane-forward";
        public const string LaneBackward = "os-lane-backward";
        public const string LaneBoth = "os-lane-both";
        public const string TrackGauntlet = "os-track-gauntlet"; // #1280
        public const string TurnStraight = "os-turn-straight";
        public const string TurnLeft = "os-turn-left";
        public const string TurnRight = "os-turn-right";
        public const string TurnSlightLeft = "os-turn-slight-left";
        public const string TurnSlightRight = "os-turn-slight-right";
        public const string TurnU = "os-turn-u";

        // Ramps down to a tunnel, by slope, and a motorway's slip roads (#1763).
        public const string RampGentle = "os-ramp-gentle";
        public const string RampNormal = "os-ramp-normal";
        public const string RampSteep = "os-ramp-steep";
        public const string SlipRoad = "os-slip-road";
        public const string SlipRoadTwoLanes = "os-slip-road-two-lanes";

        // The side of the road traffic keeps to (issue #1729): the brush, and its choices; the reverse is arrow-left-right.
        public const string DrivingSides = "os-driving-sides";
        public const string SideLeft = "os-side-left";
        public const string SideRight = "os-side-right";
        public const string SideDefault = "os-side-default";
    }
}
