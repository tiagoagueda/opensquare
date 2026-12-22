using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// The public map services a real map is made from, and how the game is
    /// polite to them (issue #1010, docs/MAPS.md "Map services"): the elevation
    /// and Overpass addresses, which the player's settings can change
    /// (<c>ElevationServer</c>, <c>OverpassServers</c> in settings.json) so an
    /// operator who asks the game to stop does not break "new game on a real
    /// place" until the next release; a few random seconds between Overpass
    /// requests; and how place-search answers are cached. Every request
    /// carries <see cref="BuildInfo.UserAgent"/>. Unity-free, tested in .NET.
    /// </summary>
    public static class MapServices
    {
        /// <summary>Copernicus GLO-30 elevation tiles; <c>{0}</c> is the tile's name.</summary>
        public const string DefaultElevation = "https://copernicus-dem-30m.s3.amazonaws.com/{0}/{0}.tif";

        /// <summary>Public Overpass servers, tried in turn.</summary>
        public static readonly string[] DefaultOverpass =
        {
            "https://overpass-api.de/api/interpreter",
            "https://overpass.kumi.systems/api/interpreter",
            "https://overpass.private.coffee/api/interpreter",
        };

        /// <summary>
        /// Geofabrik's list of regions (issue #1099): where a real map's
        /// OpenStreetMap data comes from, one extract per region, downloaded
        /// once and cut locally (<see cref="GeofabrikSource"/>).
        /// </summary>
        public const string DefaultExtractIndex = "https://download.geofabrik.de/index-v1.json";

        /// <summary>The most Overpass servers kept from the settings.</summary>
        public const int MaxOverpassServers = 8;

        /// <summary>How long a place search's answer is kept on disk.</summary>
        public static readonly TimeSpan SearchCacheLifetime = TimeSpan.FromDays(3);

        /// <summary>The shortest and longest pause before an Overpass request that follows another, seconds.</summary>
        public const double MinPauseSeconds = 1.0;
        public const double MaxPauseSeconds = 4.0;

        static volatile string s_Elevation = DefaultElevation;
        static volatile string[] s_Overpass = (string[])DefaultOverpass.Clone();
        static volatile string s_ExtractIndex = DefaultExtractIndex;
        static volatile bool s_UseOverpass;
        static volatile string s_OwnOverpass = string.Empty;
        static volatile int s_OwnMaxKm2 = MapSourceChoice.DefaultMaxAreaKm2;
        static volatile string s_ExtractFile;

        /// <summary>The elevation address in force.</summary>
        public static string Elevation => s_Elevation;

        /// <summary>The Overpass servers in force (a copy).</summary>
        public static string[] Overpass => (string[])s_Overpass.Clone();

        /// <summary>
        /// Puts the player's addresses in force; one that is not a web address
        /// (or an elevation address without <c>{0}</c>) falls back to the
        /// default, so a typing mistake cannot stop map building.
        /// </summary>
        public static void Use(string elevation, IEnumerable<string> overpass)
        {
            s_Elevation = CleanElevation(elevation);
            s_Overpass = CleanOverpass(overpass);
        }

        /// <summary>Geofabrik's list of regions in force.</summary>
        public static string ExtractIndex => s_ExtractIndex;

        /// <summary>
        /// Whether real maps ask Overpass, as before issue #1099, instead of
        /// using Geofabrik's extracts. Off by default (<c>OverpassForRealMaps</c>
        /// in settings.json): the public servers ban a computer that builds
        /// many maps. Kept for a self-hosted Overpass (#1158).
        /// </summary>
        public static bool UseOverpass => s_UseOverpass;

        /// <summary>Puts the player's choice of OpenStreetMap source in force; a list address that is not a web address falls back to the default.</summary>
        public static void UseExtracts(string index, bool overpass)
        {
            s_ExtractIndex = IsWebAddress(index) ? index.Trim() : DefaultExtractIndex;
            s_UseOverpass = overpass;
        }

        /// <summary>
        /// The project's own Overpass server (issue #1158), empty by default:
        /// no address is built into the game. Set in settings.json
        /// (<c>OwnOverpassServer</c>); a public Overpass server is never kept (issue #1099).
        /// </summary>
        public static string OwnOverpass => s_OwnOverpass;

        /// <summary>The largest map, square kilometres, that the own server is asked for; bigger maps use the extracts.</summary>
        public static int OwnOverpassMaxKm2 => s_OwnMaxKm2;

        /// <summary>Puts the own server and its size limit in force; an address that is not usable is dropped.</summary>
        public static void UseOwnOverpass(string address, int maxKm2)
        {
            s_OwnOverpass = MapSourceChoice.CleanOwn(address);
            s_OwnMaxKm2 = MapSourceChoice.ClampMaxArea(maxKm2);
        }

        /// <summary>
        /// The OpenStreetMap source of one map's build (issue #1099, #1158):
        /// the Overpass servers when <see cref="UseOverpass"/> is on; else, for
        /// a map no bigger than <see cref="OwnOverpassMaxKm2"/> when
        /// <see cref="OwnOverpass"/> is set, that server with the extract
        /// behind it for when it is busy; else Geofabrik's extracts covering
        /// the box (degrees). Files go under <paramref name="cacheFolder"/>.
        /// </summary>
        public static IOsmSource OsmSourceFor(string cacheFolder, double west, double south, double east, double north)
        {
            // -osextract (#1239): every query is answered from the one file, whatever the settings say.
            if (!string.IsNullOrEmpty(ExtractFile)) return new GeofabrikSource(cacheFolder, west, south, east, north, ExtractIndex, null, null, ExtractFile);
            if (UseOverpass) return new OverpassClient(Overpass, SystemHttp.Shared);
            string index = ExtractIndex;
            Func<IOsmSource> extract = () => new GeofabrikSource(cacheFolder, west, south, east, north, index);
            string own = OwnOverpass;
            double area = MapSourceChoice.AreaKm2(west, south, east, north);
            if (MapSourceChoice.Choose(own, area, OwnOverpassMaxKm2) == OsmSourceKind.OwnOverpass)
            {
                return new FallbackOsmSource(new OverpassClient(new[] { own }, SystemHttp.Shared), extract);
            }

            return extract();
        }

        /// <summary>
        /// The <c>.osm.pbf</c> file every street and rail query is answered from (<c>-osextract</c>, issue #1239),
        /// or null: the regions' files are used, as the settings say. Not a setting: only the command line sets it.
        /// </summary>
        public static string ExtractFile => s_ExtractFile;

        /// <summary>
        /// Puts the developer switches of a map import in force (issue #1239): <c>-osoffline</c>
        /// (<see cref="OfflineMode"/>), <c>-osextract</c> (<see cref="ExtractFile"/>) and
        /// <c>-osrealmaphighways</c> (<see cref="RealMapHighways.Current"/>). A switch left null is off. False,
        /// with what is wrong, when the extract is not a file or a class is not known; then nothing is changed.
        /// </summary>
        public static bool UseImportSwitches(bool offline, string extractFile, string highways, out string error)
        {
            error = null;
            string file = string.IsNullOrWhiteSpace(extractFile) ? null : extractFile.Trim();
            if (file != null && !File.Exists(file))
            {
                error = "-osextract: there is no file " + file;
                return false;
            }

            RealMapHighways kept = null;
            if (highways != null && !RealMapHighways.TryParse(highways, out kept, out string highwayError))
            {
                error = "-osrealmaphighways: " + highwayError;
                return false;
            }

            OfflineMode.Use(offline);
            s_ExtractFile = file;
            RealMapHighways.Current = kept;
            return true;
        }

        /// <summary>Back to the defaults.</summary>
        public static void UseDefaults()
        {
            Use(null, null);
            UseExtracts(null, false);
            UseOwnOverpass(null, MapSourceChoice.DefaultMaxAreaKm2);
            UseImportSwitches(false, null, null, out _);
            SeaFloorServices.Use(null, null);
        }

        /// <summary>Whether <paramref name="address"/> is an absolute http or https address.</summary>
        public static bool IsWebAddress(string address)
        {
            if (string.IsNullOrWhiteSpace(address)) return false;
            if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out Uri uri)) return false;
            return (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) && !string.IsNullOrEmpty(uri.Host);
        }

        /// <summary>The elevation address, if it is a web address with <c>{0}</c> and no other placeholder; else the default.</summary>
        public static string CleanElevation(string address)
        {
            if (string.IsNullOrWhiteSpace(address)) return DefaultElevation;
            string a = address.Trim();
            if (!a.Contains("{0}")) return DefaultElevation;
            string rest = a.Replace("{0}", string.Empty);
            if (rest.IndexOf('{') >= 0 || rest.IndexOf('}') >= 0) return DefaultElevation;
            return IsWebAddress(a.Replace("{0}", "N00_00_E000_00")) ? a : DefaultElevation;
        }

        /// <summary>The web addresses among <paramref name="addresses"/>, once each, at most <see cref="MaxOverpassServers"/>; the defaults when none is.</summary>
        public static string[] CleanOverpass(IEnumerable<string> addresses)
        {
            var kept = new List<string>();
            if (addresses != null)
            {
                foreach (string a in addresses)
                {
                    if (!IsWebAddress(a)) continue;
                    string t = a.Trim();
                    if (kept.Contains(t)) continue;
                    kept.Add(t);
                    if (kept.Count == MaxOverpassServers) break;
                }
            }

            return kept.Count > 0 ? kept.ToArray() : (string[])DefaultOverpass.Clone();
        }

        /// <summary>Overpass servers written in one line, separated by spaces, commas or semicolons.</summary>
        public static string[] SplitServers(string text) =>
            (text ?? string.Empty).Split(new[] { ' ', ',', ';', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>
        /// The pause before an Overpass request that follows another (issue
        /// #1010): a few random seconds, so many players building maps of
        /// neighbouring tiles do not ask in step. <paramref name="unit"/> is a
        /// random number from 0 to 1.
        /// </summary>
        public static TimeSpan PauseBetweenRequests(double unit)
        {
            double u = double.IsNaN(unit) ? 0 : Math.Max(0, Math.Min(1, unit));
            return TimeSpan.FromSeconds(MinPauseSeconds + (MaxPauseSeconds - MinPauseSeconds) * u);
        }

        /// <summary>A place search's words as cached: trimmed, spaces collapsed, lower case (invariant).</summary>
        public static string SearchKey(string query)
        {
            var sb = new StringBuilder();
            bool space = false;
            foreach (char c in (query ?? string.Empty).Trim())
            {
                if (char.IsWhiteSpace(c))
                {
                    space = true;
                    continue;
                }

                if (space && sb.Length > 0) sb.Append(' ');
                space = false;
                sb.Append(char.ToLowerInvariant(c));
            }

            return sb.ToString();
        }

        /// <summary>The cache file of a search on a server: a hash, so neither the words nor the server make a path.</summary>
        public static string SearchCacheFileName(string server, string query)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes((server ?? string.Empty).Trim() + "\n" + SearchKey(query)));
                var sb = new StringBuilder(hash.Length * 2 + 5);
                for (int i = 0; i < 16; i++) sb.Append(hash[i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return sb.Append(".json").ToString();
            }
        }

        /// <summary>Whether a cached search written at <paramref name="writtenUtc"/> may still be used.</summary>
        public static bool SearchIsFresh(DateTime writtenUtc, DateTime nowUtc) =>
            writtenUtc <= nowUtc.AddMinutes(5) && nowUtc - writtenUtc < SearchCacheLifetime;
    }
}
