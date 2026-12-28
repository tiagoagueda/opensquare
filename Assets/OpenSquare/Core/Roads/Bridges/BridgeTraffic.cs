using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>What a cross-section puts on a bridge, for the designs that may carry it (#1765).</summary>
    public static class BridgeTraffic
    {
        /// <summary>The loads of a road or track; <see cref="BridgeLoads.None"/> (not known) for no section.</summary>
        public static BridgeLoads Of(CrossSection section)
        {
            if (section == null) return BridgeLoads.None;
            if (section.Network == TrackNetwork.Tram) return BridgeLoads.Tram;
            if (section.Network == TrackNetwork.Rail)
            {
                RailCrossSection rail = RailSections.RailOf(section);
                return rail == null ? BridgeLoads.Rail : rail.Kind switch
                {
                    RailKind.LightRail => BridgeLoads.Tram,
                    RailKind.HighSpeed => BridgeLoads.HighSpeed,
                    RailKind.Maglev => BridgeLoads.Maglev,
                    RailKind.VacuumTube => BridgeLoads.Tube,
                    _ => BridgeLoads.Rail,
                };
            }

            var loads = BridgeLoads.None;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneType type = section.Lanes[i].Type;
                if (type == LaneType.LightRail) loads |= BridgeLoads.Tram;
                else if (type == LaneType.Rail) loads |= BridgeLoads.Rail;
                else if (type == LaneType.Biking) loads |= BridgeLoads.Foot;
                else if (type.IsForMovingVehicles() || type == LaneType.Parking || type == LaneType.SharedLeftTurn) loads |= BridgeLoads.Road;
                else if (type.IsWalkable()) loads |= BridgeLoads.Foot;
            }

            return loads == BridgeLoads.None ? BridgeLoads.Foot : loads;
        }
    }
}
