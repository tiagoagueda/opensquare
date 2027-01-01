using System.Collections.Generic;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// Rivers and lakes that hold water only part of the year, as
    /// OpenStreetMap tags them (issue #1819): <c>intermittent=yes</c>, or
    /// <c>seasonal</c> with anything but "no". Where the climate is dry
    /// (<see cref="Sky.RiverRegime.IsDry"/>) they are dry ground on the map:
    /// a river or stream is a bed that only a storm fills
    /// (<c>WaterLine.WadiKind</c>), a lake a pan of salt or bare earth.
    /// Elsewhere they are drawn wet: there they carry water most of the year.
    /// Unity-free, tested in .NET (<c>SeasonalWaterTests</c>).
    /// </summary>
    public static class SeasonalWater
    {
        static string Tag(IReadOnlyDictionary<string, string> tags, string key) => tags.TryGetValue(key, out string v) ? v : null;

        /// <summary>Whether the tags say the water is not there all year.</summary>
        public static bool IsSeasonal(IReadOnlyDictionary<string, string> tags) =>
            Tag(tags, "intermittent") == "yes" || (Tag(tags, "seasonal") is { } season && season != "no");

        /// <summary>Whether a line is a bed that is dry but for storms: a natural river or stream; canals and ditches are people's, and hold what is let in.</summary>
        public static bool IsDryBed(IReadOnlyDictionary<string, string> tags) =>
            (Tag(tags, "waterway") == "river" || Tag(tags, "waterway") == "stream") && IsSeasonal(tags);

        /// <summary>
        /// Whether a water area is dry ground: seasonal lakes, ponds and river
        /// beds. Reservoirs and basins stay water, as a dam stands at them.
        /// </summary>
        public static bool IsDryArea(IReadOnlyDictionary<string, string> tags)
        {
            string water = Tag(tags, "water"), landuse = Tag(tags, "landuse");
            if (water == "reservoir" || water == "basin" || landuse == "reservoir" || landuse == "basin") return false;
            return (Tag(tags, "natural") == "water" || Tag(tags, "waterway") == "riverbank") && IsSeasonal(tags);
        }

        /// <summary>What covers a dry area: salt where the water was salt (<c>salt=yes</c>), else bare sand and silt. Null for other tags.</summary>
        public static LandCoverKind? CoverOf(IReadOnlyDictionary<string, string> tags) =>
            !IsDryArea(tags) ? (LandCoverKind?)null : Tag(tags, "salt") == "yes" ? LandCoverKind.Salt : LandCoverKind.Sand;
    }
}
