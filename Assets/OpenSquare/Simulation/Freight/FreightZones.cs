using OpenSquare.Core.Roads;
using OpenSquare.Core.Zoning;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// The distance that places with dangerous goods keep from others (#1363, <see cref="Core.Freight.HazardZones"/>), asked for
    /// every building and road about to be built. Null (allowed) while no place handles any.
    /// </summary>
    public static class FreightZones
    {
        /// <summary>Why a building may not stand on a footprint.</summary>
        public static string BuildingRefusal(EntityManager em, in Rect2 footprint) => null;

        /// <summary>Why a road or track may not run there; over or under a zone on a bridge or in a tunnel it may.</summary>
        public static string RoadRefusal(EntityManager em, in Bezier3 curve, float startY, float endY, bool mayPassOverOrUnder, float halfWidth) => null;
    }
}
