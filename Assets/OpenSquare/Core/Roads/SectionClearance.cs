using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The clear height a road, street, path or railway needs above its surface where a bridge passes over it
    /// (#1765). One rule for a new bridge over it, for it drawn under a bridge, under a landmark's deck and on a
    /// deck with another over it: a railway its kind's (with its overhead line's room where it has one), a street
    /// its road class's or its trolleybus or tram wires', and a path for walking and cycling its own.
    /// </summary>
    public static class SectionClearance
    {
        /// <summary>Clear height over <paramref name="section"/>, metres; a local street's for none.</summary>
        public static float Over(CrossSection section)
        {
            if (section == null) return RoadEngineering.MinClearance(RoadClass.Local);
            RailCrossSection rail = RailSections.RailOf(section);
            if (rail != null)
            {
                RailKindRules kind = RailRules.Current.Kind(rail.Kind);
                return rail.Clearance > 0f ? rail.Clearance
                    : rail.Electrification == Electrification.Overhead ? kind.OverheadClearance : kind.Clearance;
            }

            // Track that is not a preset (a gauge changer): a main line's.
            if (section.Network == TrackNetwork.Rail) return RailRules.Current.Kind(RailKind.Heavy).OverheadClearance;
            return TunnelProfiles.WiredClearance(OfClass(section.Class),
                (section.Overhead & OverheadWires.Trolleybus) != 0, (section.Overhead & OverheadWires.TramCatenary) != 0);
        }

        /// <summary>
        /// A road class's clear height under a bridge, metres. Paths take <see cref="BridgeRules.PathClearance"/>
        /// unless the ruleset names the footway class itself: they need about half a street's.
        /// </summary>
        public static float OfClass(RoadClass roadClass) =>
            roadClass == RoadClass.Footway && !RoadEngineering.Names(RoadClass.Footway)
                ? BridgeRules.Current.PathClearance
                : RoadEngineering.MinClearance(roadClass);
    }
}
