namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>What the audit says of a driving lane that no turn leaves, or that no turn enters, at a junction (issue #1214).</summary>
    public enum LaneEndKind
    {
        /// <summary>The junction has other arms to turn to or from, and none does: a fault of the lane builder.</summary>
        Fault,

        /// <summary>The junction lies at the map's edge: the road goes on beyond it, in a piece the map does not hold.</summary>
        MapEdge,

        /// <summary>
        /// No other arm of the junction carries traffic the needed way (two one-way pieces meeting head on, a two-way piece
        /// against a one-way one, a road cut where it changes class): the lane has nowhere to go or to come from, whatever
        /// the builder does. The junction's own findings (junction-all-in, junction-in-no-way-out, junction-out-unreached) say so.
        /// </summary>
        OneWayClash,
    }

    public static class AuditLaneEnds
    {
        /// <summary>
        /// Classifies a lane with no turn out (or in).
        /// <paramref name="otherLanes"/> is how many traffic lanes of the junction's other arms start there, for a lane with no
        /// turn out, or end there, for a lane with no turn in.
        /// </summary>
        public static LaneEndKind Classify(bool atMapEdge, int otherLanes)
        {
            if (atMapEdge) return LaneEndKind.MapEdge;
            return otherLanes <= 0 ? LaneEndKind.OneWayClash : LaneEndKind.Fault;
        }

        /// <summary>Whether a point lies within <paramref name="margin"/> metres of the map's edge (the map spans minX..maxX, minZ..maxZ).</summary>
        public static bool AtMapEdge(float x, float z, float minX, float minZ, float maxX, float maxZ, float margin) =>
            x - minX < margin || maxX - x < margin || z - minZ < margin || maxZ - z < margin;
    }
}
