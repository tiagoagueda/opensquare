using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Markings
{
    /// <summary>
    /// Where a junction has no pedestrian crossing and no stop bar (#1199). Two rules, both by road class and shape,
    /// not by region: a motorway, a trunk road or one of their links has neither across its lanes, and a node where two
    /// pieces of one road meet in line has neither. A local road meeting a trunk keeps its own crossing; only the trunk's lanes go without. Pure.
    /// </summary>
    public static class CrossingRules
    {
        /// <summary>The least that two arms' directions (unit vectors away from the node) must oppose each other to be one road going straight on: cosine of 20 degrees off a straight line.</summary>
        public const float InLineCosine = -0.94f;

        /// <summary>Whether a road of this class has no crossing and no stop bar across it: motorways and trunk roads, links included.</summary>
        public static bool NoCrossing(RoadClass road) => road == RoadClass.Motorway || road == RoadClass.Trunk;

        /// <summary>
        /// Whether two arms are two pieces of one road going straight on: the same class, the same profile
        /// (<paramref name="sameProfile"/>, lane for lane) and pointing away from the node in opposite directions.
        /// </summary>
        public static bool InLine(RoadClass a, RoadClass b, float ax, float az, float bx, float bz, bool sameProfile)
        {
            if (a != b || !sameProfile) return false;
            float la = (float)System.Math.Sqrt(ax * ax + az * az), lb = (float)System.Math.Sqrt(bx * bx + bz * bz);
            if (la < 1e-4f || lb < 1e-4f) return false;
            return (ax * bx + az * bz) / (la * lb) <= InLineCosine;
        }

        /// <summary>
        /// Whether a crossing over the lanes of a road is allowed at a node: never over a motorway or trunk road; at a node
        /// where two pieces of one road meet in line, only where the player marked one or put up signals; elsewhere yes.
        /// </summary>
        public static bool CrossingAllowed(RoadClass crossed, bool inLine, bool markedOrSignalled) =>
            !NoCrossing(crossed) && (!inLine || markedOrSignalled);

        /// <summary>
        /// Whether the approach of a road may have a stop or give-way bar: never on a motorway or trunk road; at a node
        /// where two pieces of one road meet in line, only under signals; elsewhere yes.
        /// </summary>
        public static bool StopBarAllowed(RoadClass approach, bool inLine, MarkingControl control) =>
            !NoCrossing(approach) && (!inLine || control == MarkingControl.Signal);
    }
}
