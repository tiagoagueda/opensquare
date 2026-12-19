using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// What a junction's surface is laid in (#1200, #1209). The plate takes the
    /// best-made carriageway of the roads that meet: asphalt and concrete alike
    /// first, then block pavers, setts, calçada, gravel and earth, so a gravel
    /// lane joining an asphalt road meets an asphalt junction. Between asphalt
    /// and concrete, the one with the most carriageway width meeting there wins,
    /// as the bigger road is paved through the junction: a concrete motorway
    /// keeps its concrete where an asphalt slip road joins it, and is not
    /// patched with a dark plate. A tie goes to asphalt.
    ///
    /// Beyond the fan, where an arm is cut back far (<see cref="JunctionPlate"/>),
    /// the strip along it is that arm's own carriageway, in its own surface.
    /// Free of Unity: tested in .NET (<c>JunctionSurfacesTests</c>).
    /// </summary>
    public static class JunctionSurfaces
    {
        /// <summary>How well made a carriageway's surface is, best first: asphalt and concrete alike.</summary>
        public static int PavedRank(Surface surface) => surface switch
        {
            Surface.Asphalt or Surface.Concrete => 0,
            Surface.Pavers => 1,
            Surface.Setts => 2,
            Surface.Calcada => 3,
            Surface.Gravel => 4,
            Surface.Dirt => 5,
            _ => 6,
        };

        /// <summary>
        /// The plate's surface for the roads meeting at a junction: each one's
        /// carriageway surface and width, metres (track and footways left out
        /// by the caller). Asphalt when none.
        /// </summary>
        public static Surface Plate(IReadOnlyList<(Surface surface, float width)> roads)
        {
            int bestRank = int.MaxValue;
            for (int i = 0; i < roads.Count; i++)
            {
                int rank = PavedRank(roads[i].surface);
                if (rank < bestRank) bestRank = rank;
            }

            if (bestRank == int.MaxValue) return Surface.Asphalt;

            // Of the best-made ones, the surface with the most carriageway width; in the enum's order on a tie (asphalt first).
            Surface best = Surface.Asphalt;
            float bestWidth = -1f;
            for (int s = 0; s <= (int)Surface.Ballast; s++)
            {
                var surface = (Surface)s;
                if (PavedRank(surface) != bestRank) continue;
                float width = 0f;
                bool any = false;
                for (int i = 0; i < roads.Count; i++)
                {
                    if (roads[i].surface != surface) continue;
                    width += System.Math.Max(0f, roads[i].width);
                    any = true;
                }

                if (any && width > bestWidth + 1e-3f)
                {
                    best = surface;
                    bestWidth = width;
                }
            }

            return best;
        }
    }
}
