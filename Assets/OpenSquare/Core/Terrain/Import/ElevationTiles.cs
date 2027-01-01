using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// The elevation tile of one square degree, from the cache or the web (issue #1820). 25 squares of Armenia,
    /// Azerbaijan and Georgia are public only at 90 m (Copernicus GLO-90): where the 30 m tile does not exist the
    /// 90 m one is asked for, and only a square with neither is open sea. What the server says does not exist is
    /// remembered for <see cref="DownloadChecks.MissingMarkerDays"/>, each size on its own, so a square marked as
    /// missing before the 90 m tiles were known is asked for again at once. Where the 90 m server cannot be reached,
    /// only those 25 squares fail (<see cref="OnlyCoarse"/>); any other is taken for the sea, and asked for again the
    /// next time. Unity-free; tested in .NET.
    /// </summary>
    public static class ElevationTiles
    {
        /// <summary>Copernicus GLO-90 tiles, for squares with no public 30 m tile; <c>{0}</c> is the tile's name.</summary>
        public const string CoarseUrl = "https://copernicus-dem-90m.s3.amazonaws.com/{0}/{0}.tif";

        /// <summary>The credit GLO-90 heights need, after the one for GLO-30.</summary>
        public const string CoarseAttribution =
            "Heights in part of this map are 90 m apart: Copernicus DEM GLO-90. Produced using Copernicus WorldDEM-90 " +
            "(c) DLR e.V. 2010-2014 and (c) Airbus Defence and Space GmbH 2014-2018 provided under " +
            "COPERNICUS by the European Union and ESA; all rights reserved.";

        const string FineMark = "_COG_10_", CoarseMark = "_COG_30_";

        /// <summary>The 90 m tile of the same square as a 30 m one.</summary>
        public static string CoarseName(string tile) => tile.Replace(FineMark, CoarseMark);

        /// <summary>Whether a file is a 90 m tile, by its name.</summary>
        public static bool IsCoarseFile(string path) => Path.GetFileName(path).Contains(CoarseMark);

        /// <summary>
        /// Whether a square is one of the 25 known to have a 90 m tile and no 30 m one: land, never the sea. From the
        /// <c>tileList.txt</c> of the two buckets, 28 December 2026. <paramref name="tile"/> is its 30 m tile's name.
        /// </summary>
        public static bool OnlyCoarse(string tile)
        {
            int at = tile.IndexOf(FineMark, StringComparison.Ordinal);
            if (at < 0 || tile.Length < at + FineMark.Length + 14) return false;
            string square = tile.Substring(at + FineMark.Length, 14); // N40_00_E044_00
            if (square.Substring(3, 5) != "_00_E" || !int.TryParse(square.Substring(8, 3), NumberStyles.None, CultureInfo.InvariantCulture, out int east)) return false;
            switch (square.Substring(0, 3))
            {
                case "N38": return east == 45 || east == 46 || east == 48 || east == 49;
                case "N39": return east >= 44 && east <= 49;
                case "N40": return east >= 43 && east <= 50;
                case "N41": return east >= 43 && east <= 49;
                default: return false;
            }
        }

        /// <summary>
        /// The file with a square's heights, or null where there are none (open sea). <paramref name="download"/> fetches
        /// an address into a file and says whether it exists; it throws when that cannot be told.
        /// </summary>
        public static string Get(string folder, string tile, string fineUrl, DateTime nowUtc, Func<string, string, bool> download, Action<string> status = null)
        {
            string fine = Path.Combine(folder, tile + ".tif");
            if (Have(fine, string.Format(fineUrl, tile), $"Downloading elevation {tile}")) return fine;

            string coarseTile = CoarseName(tile), coarse = Path.Combine(folder, coarseTile + ".tif");
            if (coarseTile == tile) return null;
            if (OfflineMode.Enabled && !File.Exists(coarse) && !File.Exists(Missing(coarse)))
            {
                // The 30 m tile is known not to exist; whether the square is the sea cannot be asked now.
                status?.Invoke($"No 30 m elevation for {tile}, and offline: taken for the sea");
                return null;
            }

            try
            {
                return Have(coarse, string.Format(CoarseUrl, coarseTile), $"No 30 m elevation for {tile}; downloading the 90 m one") ? coarse : null;
            }
            catch (IOException e) when (!OnlyCoarse(tile))
            {
                // The elevation server said the square does not exist; not worth failing the map over the second one. Nothing is remembered.
                status?.Invoke($"No 30 m elevation for {tile}, and the 90 m server was not reached ({e.GetBaseException().Message}): taken for the sea");
                return null;
            }

            bool Have(string path, string url, string says)
            {
                // An error page cached as a tile by an older build (issue #527).
                if (File.Exists(path) && !DownloadChecks.IsTiffFile(path)) File.Delete(path);
                string missing = Missing(path);
                if (File.Exists(missing) && DownloadChecks.MissingMarkerExpired(File.GetLastWriteTimeUtc(missing), nowUtc)) File.Delete(missing);
                if (File.Exists(path)) return true;
                if (File.Exists(missing)) return false;
                status?.Invoke(says);
                if (download(url, path)) return File.Exists(path);
                // The server itself says there is no such tile. Remember that, for a while.
                File.WriteAllText(missing, "");
                return false;
            }
        }

        static string Missing(string path) => path + ".missing";
    }

    /// <summary>
    /// Heights from a mosaic with 90 m tiles beside 30 m ones (issue #1820). Two tiles measure the same ground
    /// differently, by some metres on a slope, so a 90 m tile is bent to its neighbour's heights over the last few of
    /// its samples and the seam is no step. Unity-free; tested in .NET.
    /// </summary>
    public static class ElevationSeams
    {
        /// <summary>A tile whose samples lie further apart than this, degrees of latitude (about 55 m), is coarse.</summary>
        public const double CoarseFrom = 1.0 / 1800.0;

        /// <summary>Over how many of its own samples a coarse tile is bent to a finer neighbour.</summary>
        public const double BlendSamples = 4.0;

        public static bool IsCoarse(GeoTiff tile) => tile.PixelLat > CoarseFrom;

        /// <summary>The height a tile gives at a point, bent to its neighbours when it is coarse.</summary>
        public static float Sample(GeoTiff tile, IReadOnlyList<GeoTiff> tiles, double lon, double lat)
        {
            float own = Own(tile, lon, lat);
            if (tiles.Count < 2 || float.IsNaN(own) || !IsCoarse(tile)) return own;

            // The correction at each near edge, the nearest edge counting most (Shepard), so on an edge it is that edge's alone.
            double sum = 0, weights = 0, strongest = 0;
            foreach (GeoTiff other in tiles)
            {
                if (ReferenceEquals(other, tile)) continue;
                double reach = BlendSamples;
                if (IsCoarse(other))
                {
                    // Two coarse tiles: a tile's last samples are one step short of its east and south edges, where the next one starts.
                    if (!(other.OriginLon > tile.OriginLon + tile.PixelLon) && !(other.OriginLat < tile.OriginLat - tile.PixelLat)) continue;
                    reach = 1.0;
                }

                double x = Math.Max(other.MinLon, Math.Min(other.MaxLon, lon)), y = Math.Max(other.MinLat, Math.Min(other.MaxLat, lat));
                double dx = (x - lon) / tile.PixelLon, dy = (y - lat) / tile.PixelLat;
                double away = Math.Sqrt(dx * dx + dy * dy) / reach;
                if (away >= 1.0) continue;
                float theirs = Own(other, x, y), ours = Own(tile, x, y);
                if (float.IsNaN(theirs) || float.IsNaN(ours)) continue;
                double near = 1.0 - away * away * (3.0 - 2.0 * away), weight = 1.0 / Math.Max(away, 1e-6);
                sum += (theirs - ours) * weight;
                weights += weight;
                strongest = Math.Max(strongest, near);
            }

            return weights > 0 ? own + (float)(sum / weights * strongest) : own;
        }

        // A coarse tile's samples are points at its grid lines, not cells between them: read half a sample off, the ground
        // would lie 45 m from its rivers and streets.
        static float Own(GeoTiff tile, double lon, double lat) => IsCoarse(tile) && tile.PixelIsPoint
            ? tile.Sample(lon + tile.PixelLon * 0.5, lat - tile.PixelLat * 0.5)
            : tile.Sample(lon, lat);
    }
}
