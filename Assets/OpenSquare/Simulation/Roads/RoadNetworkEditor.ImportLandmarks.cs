namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// A city import's road or track mapped through a real landmark's pier or tower (#1212, #1246). A landmark's
    /// <c>[clearance]</c> solids stand where its model puts them, and a long one's piers are often placed by estimate (the
    /// Águas Livres Aqueduct's 36 are spaced evenly along its OSM outline). Where OSM maps a road under the landmark, the
    /// road really passes between its piers, so an import that refused it for a modelled pier cut the network (Campo
    /// Grande, Lisbon: the Eixo Norte-Sul and its slip road under the aqueduct, 279 routes). Inside an import's piece
    /// (<see cref="WithImportCurve{T}"/>, <see cref="WithImportRailCurve{T}"/>) a landmark's solid neither refuses the
    /// piece (<see cref="CheckUnderLandmarks"/>) nor asks its bridge to clear the solid's top (<see cref="Obstacles"/>):
    /// the piece is built as mapped, its own piers still kept off the solid, and the import warns
    /// (<see cref="TakeThroughLandmark"/>). A road bridge's pier, and the player's tools, still refuse.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>Whether the road editor is building a city import's piece, mapped where it is (#1123, #1116).</summary>
        static bool ImportsAsMapped => s_ImportCurve.HasValue || (s_ImportRail.HasValue && s_ImportRail.Value.mapped);

        /// <summary>Whether a piece built since the last <see cref="TakeThroughLandmark"/> passes through a landmark's solid.</summary>
        static bool s_ThroughLandmark;

        /// <summary>Notes a built plan that passes through a landmark's solid (#1212), for <see cref="TakeThroughLandmark"/>.</summary>
        static void NoteThroughLandmark(RoadPlan plan)
        {
            if (plan.ThroughLandmark) s_ThroughLandmark = true;
        }

        /// <summary>
        /// Whether a road built since the last call passes through a landmark's pier or tower as mapped (#1212), and
        /// forgets it: the import asks once before a piece (to clear it) and once after (to warn).
        /// </summary>
        public static bool TakeThroughLandmark()
        {
            bool was = s_ThroughLandmark;
            s_ThroughLandmark = false;
            return was;
        }
    }
}
