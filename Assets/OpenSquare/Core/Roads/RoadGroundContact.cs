namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Where a road is drawn against the ground (issue #1205). A road on the ground (following it, or graded to one
    /// even slope) is laid on the ground as it is now, whatever heights its curve and its nodes were given when it was
    /// built: another road's grading may move the ground under it later. Only a road that can stand on structures
    /// (a viaduct, a tunnel) is drawn at its own heights.
    ///
    /// So a junction where every road follows the ground lies on the ground too, even when its node's own height is
    /// now a few metres off it; drawn as a deck at that height it stood in the air as a grey slab with walls round it.
    /// And the network audit's check of roads above or below the ground reads what is drawn: a road on the ground is
    /// never off it. Free of Unity: tested in .NET (<c>RoadGroundContactTests</c>).
    /// </summary>
    public static class RoadGroundContact
    {
        /// <summary>How far above the ground a junction of roads drawn at their own heights stands before it is drawn as a deck, metres.</summary>
        public const float InTheAirFrom = 2f;

        /// <summary>
        /// Whether a junction is drawn as a deck at its node's height (<paramref name="nodeY"/>) rather than on the
        /// ground (<paramref name="ground"/>): only when one of its roads is drawn at its own heights
        /// (<paramref name="anyArmOnOwnHeights"/>) and the node stands <see cref="InTheAirFrom"/> or more above the ground.
        /// </summary>
        public static bool JunctionInTheAir(bool anyArmOnOwnHeights, float nodeY, float ground) =>
            anyArmOnOwnHeights && nodeY - ground >= InTheAirFrom;

        /// <summary>
        /// How far a road's drawn surface stands above the ground (below, negative) at a point where its curve is at
        /// <paramref name="curveY"/>: 0 for a road drawn on the ground, whatever its curve's height.
        /// </summary>
        public static float DrawnOffset(bool onOwnHeights, float curveY, float ground) => onOwnHeights ? curveY - ground : 0f;
    }
}
