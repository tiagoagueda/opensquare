using OpenSquare.Core.Roads.Markings;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The lane editor's whole-road choices of lines and rails: the centre line between the two
    /// directions of traffic (issue #1139) and the fourth rail of third-rail track (issue #1150).
    /// Each returns a changed copy, as the other cross-section edits do.
    /// </summary>
    public static class CentreLineEdits
    {
        /// <summary>The road with this centre line; <see cref="CentreLineChoice.Auto"/> gives it back to the region's rules.</summary>
        public static CrossSection WithCentreLine(this CrossSection section, CentreLineChoice choice)
        {
            CrossSection copy = section.Clone();
            copy.CentreLine = choice;
            return copy;
        }

        /// <summary>Third-rail track with a fourth rail between the running rails, or without; anything else unchanged.</summary>
        public static CrossSection WithReturnRail(this CrossSection section, bool on)
        {
            CrossSection copy = section.Clone();
            copy.ReturnRail = on && OffersReturnRail(section);
            return copy;
        }

        /// <summary>
        /// Whether the road has a centre line to choose: two neighbouring strips that cars or buses drive
        /// along in opposite directions (a road with a median or a turn lane between its directions has none).
        /// </summary>
        public static bool HasCentreLine(CrossSection section)
        {
            if (section == null || section.Network != TrackNetwork.Road) return false;
            for (int k = 1; k < section.Lanes.Count; k++)
            {
                LaneSpec a = section.Lanes[k - 1], b = section.Lanes[k];
                if (IsRoadLane(a.Type) && IsRoadLane(b.Type) && RoadLineRules.Opposed(a.Direction, b.Direction)) return true;
            }

            return false;
        }

        /// <summary>Whether a fourth rail can be laid: a railway with a third rail.</summary>
        public static bool OffersReturnRail(CrossSection section) =>
            section != null && section.Network == TrackNetwork.Rail && (section.Overhead & OverheadWires.ThirdRail) != 0;

        static bool IsRoadLane(LaneType type) => type == LaneType.Driving || type == LaneType.Bus;
    }
}
