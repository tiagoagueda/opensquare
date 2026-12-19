using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// What the city import's road editor compares before it skips a piece as a duplicate or ties a crossing into a
    /// node a few metres off (issue #1248). Free of Unity.
    /// </summary>
    public static class ImportJoinRules
    {
        /// <summary>
        /// Which way a road's traffic runs from its start to its end: 1 when every traffic lane runs with it, -1 when
        /// every one runs against it, 0 for a road with traffic both ways (or none).
        /// </summary>
        public static int TravelAlong(int forwardLanes, int backwardLanes)
        {
            if (forwardLanes > 0 && backwardLanes == 0) return 1;
            return backwardLanes > 0 && forwardLanes == 0 ? -1 : 0;
        }

        /// <summary>Whether a lane of this kind carries cars (the lanes whose directions make a road one-way).</summary>
        public static bool CarriesTraffic(LaneType type) => type == LaneType.Driving || type == LaneType.Bus;

        /// <summary>
        /// Whether a new piece lies over an existing segment between the same nodes, as far as their directions go
        /// (issue #1248). A two-way piece is over whatever lies there. A one-way piece is over a segment running the
        /// same way only: the other carriageway of a motorway, or a link running beside it, is not a duplicate.
        /// Each way is along the piece's own start to end (the segment's turned round when it is drawn the other way).
        /// </summary>
        public static bool SameDirection(int pieceAlong, int existingAlong) => pieceAlong == 0 || pieceAlong == existingAlong;

        /// <summary>
        /// Whether two heights are one level: a crossing is tied into a node a few metres away only then (issue #1248),
        /// not across a flyover, a tunnel or a ramp. <paramref name="tolerance"/> is the editor's join tolerance, metres.
        /// </summary>
        public static bool SameLevel(float a, float b, float tolerance) => System.Math.Abs(a - b) <= tolerance;
    }
}
