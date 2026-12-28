using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>What stands along the edge of a bridge's deck.</summary>
    public enum BridgeEdge : byte
    {
        /// <summary>Nothing: a guideway's beams and a tube have no deck to walk on.</summary>
        None,

        /// <summary>A railing for people on foot and cycles.</summary>
        Railing,

        /// <summary>A parapet that holds vehicles back.</summary>
        Parapet,

        /// <summary>A low upstand and a rail beside a railway's or a tramway's walkway.</summary>
        Walkway,
    }

    /// <summary>
    /// The edges of a bridge's deck by what runs next to them (#1765): the outermost strip that somebody uses, past
    /// verges, buffers and medians.
    /// </summary>
    public static class BridgeEdges
    {
        /// <summary>What stands on one edge of a section's deck: its right one (<paramref name="right"/>) or its left.</summary>
        public static BridgeEdge Of(CrossSection section, bool right)
        {
            if (section == null) return BridgeEdge.None;
            RailCrossSection rail = RailSections.RailOf(section);
            if (rail != null && (rail.Kind == RailKind.Maglev || rail.Kind == RailKind.VacuumTube)) return BridgeEdge.None;
            int count = section.Lanes.Count;
            for (int i = 0; i < count; i++)
            {
                switch (section.Lanes[right ? count - 1 - i : i].Type)
                {
                    case LaneType.Sidewalk:
                    case LaneType.Biking:
                        return BridgeEdge.Railing;
                    case LaneType.LightRail:
                    case LaneType.Rail:
                        return BridgeEdge.Walkway;
                    case LaneType.Driving:
                    case LaneType.Bus:
                    case LaneType.Parking:
                    case LaneType.Shoulder:
                    case LaneType.SharedLeftTurn:
                    case LaneType.Construction:
                        return BridgeEdge.Parapet;
                }
            }

            return BridgeEdge.Railing;
        }
    }
}
