using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Geology;

namespace OpenSquare.Core.Terrain.Import
{
    // What the land-use import asks OpenStreetMap for and what the answer's tags mean. Unity-free, so it is
    // tested in .NET (SandCoverTests); reading the areas and painting them is in LandUseFeatures.cs.
    public sealed partial class LandUseFeatures
    {
        /// <summary>
        /// The Overpass query for every kind of land use this reads, inside a rectangle (degrees). When it asks for
        /// something new, <see cref="CacheFileName"/> needs a new number.
        /// </summary>
        public static string OverpassQuery(double west, double south, double east, double north)
        {
            string box = string.Format(CultureInfo.InvariantCulture, "({0:0.#####},{1:0.#####},{2:0.#####},{3:0.#####})", south, west, north, east);
            return OverpassBudget.Header(OverpassBudget.AreaSeconds, OverpassBudget.AreaBytes) + "(" +
                   $"way[\"landuse\"]{box};relation[\"landuse\"]{box};" +
                   $"way[\"natural\"~\"^(wood|scrub|heath|grassland|wetland|bare_rock|beach|sand|dune|scree)$\"]{box};" +
                   $"relation[\"natural\"~\"^(wood|scrub|heath|grassland|wetland|beach|sand|dune)$\"]{box};" +
                   $"way[\"leisure\"~\"^(park|garden|pitch|golf_course|sports_centre|nature_reserve)$\"]{box};" +
                   $"relation[\"leisure\"~\"^(park|nature_reserve)$\"]{box};" +
                   $"relation[\"boundary\"~\"^(protected_area|national_park)$\"]{box};way[\"boundary\"=\"protected_area\"]{box};" +
                   $"way[\"heritage\"]{box};relation[\"heritage\"]{box};" +
                   $"way[\"flood_prone\"=\"yes\"]{box};relation[\"flood_prone\"=\"yes\"]{box};way[\"hazard\"~\"flood\"]{box};relation[\"hazard\"~\"flood\"]{box};" +
                   $"way[\"aeroway\"=\"aerodrome\"]{box};" +
                   ");out geom;";
        }

        /// <summary>
        /// The name the answer to <see cref="OverpassQuery(double, double, double, double)"/> is cached under. The number
        /// goes up with what the query asks for: files without one (before issue #1628) lack the beaches, sand and dunes
        /// mapped as relations, and are not read again.
        /// </summary>
        public static string CacheFileName(double west, double south, double east, double north) =>
            string.Format(CultureInfo.InvariantCulture, "landuse2_{0:0.0000}_{1:0.0000}_{2:0.0000}_{3:0.0000}.osm", west, south, east, north);

        /// <summary>Whether a value of OSM's <c>natural</c> is land the first plan leaves to nature.</summary>
        public static bool IsNaturalLand(string natural)
        {
            switch (natural)
            {
                case "wood": case "scrub": case "heath": case "grassland": case "wetland":
                case "bare_rock": case "beach": case "sand": case "dune": case "scree":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// What an OSM area's tags say covers the land (issue #956), or null when they say nothing of it: woods
        /// (landuse=forest, natural=wood), heath and scrub, wetland, bare rock and scree, sand (dunes and sandy
        /// beaches, <see cref="GeologyHints.IsSand"/>, issue #1628; a forest planted on it stays woods), and
        /// grassland and meadows as open land.
        /// </summary>
        public static LandCoverKind? ClassifyCover(IReadOnlyDictionary<string, string> tags)
        {
            string Tag(string k) => tags.TryGetValue(k, out string v) ? v : null;
            switch (Tag("natural"))
            {
                case "wood": return LandCoverKind.Woods;
                case "scrub": case "heath": return LandCoverKind.Heath;
                case "wetland": return LandCoverKind.Wetland;
                case "bare_rock": case "scree": return LandCoverKind.Rock;
                case "grassland": return LandCoverKind.Open;
            }

            if (Tag("landuse") == "forest") return LandCoverKind.Woods;
            if (GeologyHints.IsSand(tags)) return LandCoverKind.Sand;

            switch (Tag("landuse"))
            {
                case "meadow": case "grass": return LandCoverKind.Open;
            }

            return null;
        }

        /// <summary>
        /// Which cover wins where two elements have the same outline (issue #1628), the highest: as in
        /// <see cref="ClassifyCover"/>, a wood planted on dunes stays a wood, and sand wins over grass.
        /// </summary>
        public static int CoverTieRank(LandCoverKind kind) => kind == LandCoverKind.Open ? 0 : kind == LandCoverKind.Sand ? 1 : 2;
    }
}
