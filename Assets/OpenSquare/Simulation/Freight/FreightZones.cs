using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Zoning;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// What freight terminals keep free (#1363), asked for every building and road about to be built: their own ground, and
    /// the distance places with dangerous goods keep from others (<see cref="Core.Freight.HazardZones"/>; none handles any yet).
    /// </summary>
    public static class FreightZones
    {
        /// <summary>Why a building may not stand on a footprint: a part of a terminal does. Not for the parts themselves: <see cref="FreightQueries.SiteRefusal"/> looks at each other's.</summary>
        public static string BuildingRefusal(EntityManager em, in Rect2 footprint) => FreightQueries.PartOn(em, footprint) ? PartThere : null;

        // TRANSLATORS: why a building cannot be built: a part of a railway goods terminal (a loading place, a store, a lorry gate) stands there.
        internal static readonly string PartThere = Translations.Mark("A part of a goods terminal stands there");

        /// <summary>Why a road or track may not run there; over or under a zone on a bridge or in a tunnel it may.</summary>
        public static string RoadRefusal(EntityManager em, in Bezier3 curve, float startY, float endY, bool mayPassOverOrUnder, float halfWidth) => null;
    }
}
