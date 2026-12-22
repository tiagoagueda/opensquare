using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// The OpenStreetMap data for a place could not be had from Geofabrik
    /// (issue #1099): the list of regions or the region's file could not be
    /// downloaded, or the file is damaged. The build stops; what was
    /// downloaded is kept, and the next try carries on from it.
    /// </summary>
    public sealed class GeofabrikUnavailableException : OverpassUnavailableException
    {
        public GeofabrikUnavailableException(string detail, Exception inner = null)
            : base("The OpenStreetMap data for this place could not be downloaded (" + detail + "). " +
                   "Check the internet connection and try again: what was already downloaded is kept.", inner)
        {
            Detail = detail;
        }

        public string Detail { get; }
    }

    /// <summary>One region of Geofabrik's list (<c>index-v1.json</c>): its id, parent, name, file and outline.</summary>
    public sealed class GeofabrikRegion
    {
        public string Id;
        public string Parent;
        public string Name;
        public string PbfUrl;

        /// <summary>Its polygons: each a list of rings (the first the outline, the rest holes) of (longitude, latitude) pairs.</summary>
        public readonly List<List<List<double[]>>> Polygons = new List<List<List<double[]>>>();

        /// <summary>Its area in square degrees (outlines less holes): the smaller of two regions holding a point is the one chosen.</summary>
        public double Area;

        public bool Contains(double longitude, double latitude)
        {
            foreach (List<List<double[]>> polygon in Polygons)
            {
                if (polygon.Count == 0 || !InRing(polygon[0], longitude, latitude)) continue;
                bool inHole = false;
                for (int i = 1; i < polygon.Count && !inHole; i++) inHole = InRing(polygon[i], longitude, latitude);
                if (!inHole) return true;
            }

            return false;
        }

        static bool InRing(List<double[]> ring, double x, double y)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                double xi = ring[i][0], yi = ring[i][1], xj = ring[j][0], yj = ring[j][1];
                if ((yi > y) != (yj > y) && x < xi + (xj - xi) * (y - yi) / (yj - yi)) inside = !inside;
            }

            return inside;
        }

        internal static double RingArea(List<double[]> ring)
        {
            double sum = 0;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++) sum += ring[j][0] * ring[i][1] - ring[i][0] * ring[j][1];
            return Math.Abs(sum) / 2;
        }
    }

    /// <summary>
    /// Geofabrik's list of regions (issue #1099,
    /// <c>https://download.geofabrik.de/index-v1.json</c>): a GeoJSON
    /// FeatureCollection whose features carry <c>id</c>, <c>parent</c>,
    /// <c>name</c> and <c>urls.pbf</c>, and the region's outline as a
    /// Polygon or MultiPolygon. Unity-free.
    /// </summary>
    public static class GeofabrikIndex
    {
        /// <summary>Reads the list; regions without an outline or a web address for their file are left out. <see cref="FormatException"/> when it is not such a list.</summary>
        public static List<GeofabrikRegion> Parse(string json)
        {
            object root;
            try
            {
                root = JsonLite.Parse(json);
            }
            catch (JsonLite.ParseException e)
            {
                throw new FormatException("Not Geofabrik's list of regions: " + e.Message, e);
            }

            List<object> features = JsonLite.Arr(root, "features");
            if (features == null) throw new FormatException("Not Geofabrik's list of regions: no features.");
            var regions = new List<GeofabrikRegion>();
            foreach (object feature in features)
            {
                Dictionary<string, object> properties = JsonLite.Obj(feature, "properties");
                string id = JsonLite.Str(properties, "id");
                string pbf = JsonLite.Str(JsonLite.Obj(properties, "urls"), "pbf");
                if (string.IsNullOrEmpty(id) || !MapServices.IsWebAddress(pbf)) continue;
                var region = new GeofabrikRegion
                {
                    Id = id,
                    Parent = JsonLite.Str(properties, "parent"),
                    Name = JsonLite.Str(properties, "name") ?? id,
                    PbfUrl = pbf.Trim(),
                };
                Dictionary<string, object> geometry = JsonLite.Obj(feature, "geometry");
                string type = JsonLite.Str(geometry, "type");
                List<object> coordinates = JsonLite.Arr(geometry, "coordinates");
                if (coordinates == null) continue;
                if (type == "Polygon") AddPolygon(region, coordinates);
                else if (type == "MultiPolygon")
                {
                    foreach (object polygon in coordinates)
                    {
                        if (polygon is List<object> rings) AddPolygon(region, rings);
                    }
                }

                if (region.Polygons.Count == 0) continue;
                regions.Add(region);
            }

            return regions;
        }

        static void AddPolygon(GeofabrikRegion region, List<object> rings)
        {
            var polygon = new List<List<double[]>>();
            foreach (object r in rings)
            {
                if (!(r is List<object> points)) continue;
                var ring = new List<double[]>(points.Count);
                foreach (object pt in points)
                {
                    if (pt is List<object> xy && xy.Count >= 2 && xy[0] is double x && xy[1] is double y) ring.Add(new[] { x, y });
                }

                if (ring.Count >= 3) polygon.Add(ring);
            }

            if (polygon.Count == 0) return;
            region.Polygons.Add(polygon);
            double area = GeofabrikRegion.RingArea(polygon[0]);
            for (int i = 1; i < polygon.Count; i++) area -= GeofabrikRegion.RingArea(polygon[i]);
            region.Area += Math.Max(0, area);
        }

        /// <summary>How many points across and along the map are tried when choosing regions.</summary>
        public const int Samples = 5;

        /// <summary>
        /// The regions whose files cover a map (degrees): for each of a grid of
        /// points over it, the smallest region holding that point, once each,
        /// in id order. A map inside one country takes that country's file
        /// (or a smaller region's); a map across a border takes one file from
        /// each side, not the continent's. Empty when no region holds any point.
        /// </summary>
        public static List<GeofabrikRegion> Choose(IReadOnlyList<GeofabrikRegion> regions, double west, double south, double east, double north)
        {
            var chosen = new List<GeofabrikRegion>();
            for (int j = 0; j < Samples; j++)
            {
                for (int i = 0; i < Samples; i++)
                {
                    double lon = west + (east - west) * i / (Samples - 1);
                    double lat = south + (north - south) * j / (Samples - 1);
                    GeofabrikRegion best = null;
                    foreach (GeofabrikRegion r in regions)
                    {
                        if (!r.Contains(lon, lat)) continue;
                        if (best == null || r.Area < best.Area || (r.Area == best.Area && string.CompareOrdinal(r.Id, best.Id) < 0)) best = r;
                    }

                    if (best != null && !chosen.Contains(best)) chosen.Add(best);
                }
            }

            chosen.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return chosen;
        }

        /// <summary>A region's id as a file name: letters, digits, '-' and '_' only.</summary>
        public static string FileName(string id)
        {
            var sb = new StringBuilder();
            foreach (char c in id ?? string.Empty)
            {
                sb.Append(c < 128 && (char.IsLetterOrDigit(c) || c == '-' || c == '_') ? char.ToLowerInvariant(c) : '_');
            }

            return (sb.Length == 0 ? "region" : sb.ToString()) + ".osm.pbf";
        }

        /// <summary>The MD5 a Geofabrik <c>.md5</c> file gives (32 hex digits first), or null.</summary>
        public static string Md5Of(string text)
        {
            string t = (text ?? string.Empty).Trim();
            if (t.Length < 32) return null;
            for (int i = 0; i < 32; i++)
            {
                if (Uri.IsHexDigit(t[i]) == false) return null;
            }

            if (t.Length > 32 && !char.IsWhiteSpace(t[32])) return null;
            return t.Substring(0, 32).ToLowerInvariant();
        }
    }

    /// <summary>What one download got (<see cref="IFileDownload"/>).</summary>
    public struct DownloadResult
    {
        /// <summary>The HTTP status; 200 for the whole file, 206 for the rest of it.</summary>
        public int Status;

        /// <summary>The file's length on disk afterwards.</summary>
        public long Length;

        /// <summary>True when the file would pass the size limit; nothing more was written.</summary>
        public bool TooLarge;
    }

    /// <summary>
    /// How large files are downloaded (issue #1099): with progress, and
    /// carried on from where a download stopped. <see cref="ResumableDownload"/>
    /// in the game, a scripted one in tests, so nothing is ever downloaded in a test.
    /// </summary>
    public interface IFileDownload
    {
        /// <summary>
        /// Downloads <paramref name="url"/> into <paramref name="path"/>. With
        /// <paramref name="resume"/>, a file already there is carried on from
        /// its end when the server still has the same file (kept beside it as
        /// <c>path.validator</c>); else it is started again. A non-2xx status
        /// returns without touching the file; a transfer cut short throws an
        /// IOException and keeps what arrived. <paramref name="progress"/> gets
        /// the bytes on disk and the whole size (-1 when unknown).
        /// </summary>
        DownloadResult Fetch(string url, string path, bool resume, long maxBytes, Action<long, long> progress, CancellationToken cancel);
    }

    /// <summary>
    /// The game's <see cref="IFileDownload"/>: HttpClient with a <c>Range</c>
    /// and <c>If-Range</c> request to carry on, redirects only to https
    /// (<see cref="SystemHttp.RedirectAllowed"/>), the game's User-Agent, and
    /// a stop when no data comes for <see cref="StallSeconds"/>. Unity-free.
    /// </summary>
    public sealed class ResumableDownload : IFileDownload
    {
        public static readonly ResumableDownload Shared = new ResumableDownload();

        /// <summary>How long a download may go without receiving anything.</summary>
        public const int StallSeconds = 60;

        static readonly System.Net.Http.HttpClient s_Http = new System.Net.Http.HttpClient(
            new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };

        public DownloadResult Fetch(string url, string path, bool resume, long maxBytes, Action<long, long> progress, CancellationToken cancel)
        {
            OfflineMode.ThrowIfOffline(url); // -osoffline (#1239): no connection is opened
            string validatorPath = path + ".validator";
            string validator = resume && File.Exists(validatorPath) ? File.ReadAllText(validatorPath).Trim() : null;
            long have = validator != null && File.Exists(path) ? new FileInfo(path).Length : 0;
            if (have == 0) validator = null;
            string current = url;
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            try
            {
                for (int hop = 0; ; hop++)
                {
                    using var request = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, current);
                    request.Headers.TryAddWithoutValidation("User-Agent", BuildInfo.UserAgent);
                    if (validator != null)
                    {
                        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
                        request.Headers.TryAddWithoutValidation("If-Range", validator);
                    }

                    stall.CancelAfter(TimeSpan.FromSeconds(StallSeconds));
                    using System.Net.Http.HttpResponseMessage response = s_Http
                        .SendAsync(request, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, stall.Token).GetAwaiter().GetResult();
                    int status = (int)response.StatusCode;
                    if ((status == 301 || status == 302 || status == 303 || status == 307 || status == 308) && response.Headers.Location != null)
                    {
                        Uri from = request.RequestUri;
                        Uri to = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(from, response.Headers.Location);
                        if (hop >= SystemHttp.MaxRedirects) throw new IOException($"{url}: more than {SystemHttp.MaxRedirects} redirects");
                        if (!SystemHttp.RedirectAllowed(from, to)) throw new IOException($"{url}: redirected to {to.Scheme}://{to.Host}, which is not https");
                        current = to.AbsoluteUri;
                        continue;
                    }

                    if (status != 200 && status != 206) return new DownloadResult { Status = status, Length = File.Exists(path) ? new FileInfo(path).Length : 0 };
                    var range = response.Content.Headers.ContentRange;
                    bool append = status == 206;
                    if (append && (validator == null || range == null || range.From != have)) throw new IOException($"{url}: the server sent another part of the file than asked");
                    long total = append ? (range.Length ?? -1) : (response.Content.Headers.ContentLength ?? -1);
                    if (total > maxBytes) return new DownloadResult { Status = status, TooLarge = true, Length = append ? have : 0 };

                    // The file's identity, so a later try carries on only if it has not changed (Geofabrik's change daily).
                    string tag = response.Headers.ETag != null && !response.Headers.ETag.IsWeak ? response.Headers.ETag.ToString() : null;
                    if (tag == null && response.Content.Headers.LastModified.HasValue)
                    {
                        tag = response.Content.Headers.LastModified.Value.UtcDateTime.ToString("r", CultureInfo.InvariantCulture);
                    }

                    if (!append && resume)
                    {
                        if (tag != null) File.WriteAllText(validatorPath, tag);
                        else SystemHttp.DeleteQuietly(validatorPath);
                    }

                    long done = append ? have : 0;
                    using (Stream body = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using (stall.Token.Register(() => response.Dispose()))
                    using (var file = new FileStream(path, append ? FileMode.Append : FileMode.Create, FileAccess.Write))
                    {
                        var buffer = new byte[128 * 1024];
                        while (true)
                        {
                            stall.CancelAfter(TimeSpan.FromSeconds(StallSeconds));
                            int n = body.ReadAsync(buffer, 0, buffer.Length, stall.Token).GetAwaiter().GetResult();
                            if (n <= 0) break;
                            if (done + n > maxBytes) return new DownloadResult { Status = status, TooLarge = true, Length = done };
                            file.Write(buffer, 0, n);
                            done += n;
                            progress?.Invoke(done, total);
                        }
                    }

                    if (total >= 0 && done != total) throw new IOException($"{url}: the download stopped at {done} of {total} bytes");
                    return new DownloadResult { Status = status, Length = done };
                }
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                throw new IOException($"{url}: nothing arrived for {StallSeconds} s");
            }
            catch (ObjectDisposedException) when (!cancel.IsCancellationRequested)
            {
                throw new IOException($"{url}: nothing arrived for {StallSeconds} s");
            }
            catch (System.Net.Http.HttpRequestException e)
            {
                throw new IOException($"{url}: {e.GetBaseException().Message}", e);
            }
        }
    }

    /// <summary>
    /// A real map's OpenStreetMap data from Geofabrik's extracts (issue
    /// #1099), not from Overpass: the regions covering the map are chosen
    /// from Geofabrik's list (<see cref="GeofabrikIndex"/>), each region's
    /// <c>.osm.pbf</c> is downloaded once (with progress, carried on after an
    /// interruption, checked against its MD5) into <c>Cache/osm-extracts/</c>
    /// and used again for <see cref="ExtractLifetime"/>, the map's
    /// surroundings are cut out of it (<see cref="OsmExtract"/>; the cut is
    /// kept in <c>Cache/osm-extracts/cuts/</c>, so a second build of the place
    /// reads it instead of the region's file), and each of
    /// the game's Overpass queries is answered from that
    /// (<see cref="OsmExtractQuery"/>), so the same cache files are written
    /// and the rest of the import is unchanged. No query goes to Overpass.
    /// Unity-free; the web is given to it, so tests never download.
    /// </summary>
    public sealed class GeofabrikSource : IOsmSource
    {
        /// <summary>The largest region file the game downloads: a whole continent is more than a map needs.</summary>
        public const long MaxExtractBytes = 8L * 1024 * 1024 * 1024;

        /// <summary>The largest list of regions read.</summary>
        public const long MaxIndexBytes = 64L * 1024 * 1024;

        /// <summary>How far round the map the data is cut out, degrees: the download squares reach past the map's edge.</summary>
        public const double MarginDegrees = 0.1;

        /// <summary>How long the list of regions and a region's file are used before they are downloaded again.</summary>
        public static readonly TimeSpan IndexLifetime = TimeSpan.FromDays(30);
        public static readonly TimeSpan ExtractLifetime = TimeSpan.FromDays(30);

        /// <summary>How long a place's cut is kept unused (#1099 follow-up): a second build of the place within it reads the cut, not the region's file.</summary>
        public static readonly TimeSpan CutLifetime = TimeSpan.FromDays(30);

        public const string FolderName = "osm-extracts";

        /// <summary>The folder under <see cref="FolderName"/> each place's cut is kept in.</summary>
        public const string CutsFolderName = "cuts";
        public const string IndexFileName = "index-v1.json";

        readonly string m_Folder;
        readonly string m_IndexUrl;
        readonly IFileDownload m_Web;
        readonly Func<DateTime> m_Now;
        readonly string m_LocalExtract;
        double m_West, m_South, m_East, m_North;
        OsmExtract m_Data;

        public event Action<string> Status;

        /// <summary>Never raised: Geofabrik is not waited for.</summary>
        public event Action<int> Waiting
        {
            add { }
            remove { }
        }

        /// <param name="cacheFolder">The game's cache folder; files go under <see cref="FolderName"/> in it.</param>
        /// <param name="west">The map's box, degrees.</param>
        /// <param name="indexUrl">Geofabrik's list of regions; <see cref="MapServices.DefaultExtractIndex"/> when null.</param>
        /// <param name="web">The web; <see cref="ResumableDownload.Shared"/> when null.</param>
        /// <param name="nowUtc">The clock, for the age of cached files.</param>
        /// <param name="localExtract">
        /// A <c>.osm.pbf</c> file that answers every query (<c>-osextract</c>, issue #1239): no list of regions
        /// is read, nothing is downloaded and no age is checked. Cuts of it are kept as for a downloaded region.
        /// </param>
        public GeofabrikSource(string cacheFolder, double west, double south, double east, double north,
            string indexUrl = null, IFileDownload web = null, Func<DateTime> nowUtc = null, string localExtract = null)
        {
            m_LocalExtract = string.IsNullOrWhiteSpace(localExtract) ? null : localExtract.Trim();
            m_Folder = Path.Combine(cacheFolder ?? throw new ArgumentNullException(nameof(cacheFolder)), FolderName);
            m_IndexUrl = string.IsNullOrWhiteSpace(indexUrl) ? MapServices.DefaultExtractIndex : indexUrl.Trim();
            m_Web = web ?? ResumableDownload.Shared;
            m_Now = nowUtc ?? (() => DateTime.UtcNow);
            m_West = west;
            m_South = south;
            m_East = east;
            m_North = north;
        }

        /// <summary>The data cut out so far, or null (tests).</summary>
        public OsmExtract Data => m_Data;

        public void BeginBatch()
        {
        }

        public void Fetch(string query, string path, CancellationToken cancel)
        {
            OsmExtractQuery.Parsed parsed = OsmExtractQuery.Parse(query);
            if (parsed.TryBounds(out double w, out double s, out double e, out double n))
            {
                if (m_Data != null && !m_Data.Covers(w, s, e, n))
                {
                    // A query beyond what was cut out: cut again, round both.
                    m_West = Math.Min(m_West, w);
                    m_South = Math.Min(m_South, s);
                    m_East = Math.Max(m_East, e);
                    m_North = Math.Max(m_North, n);
                    m_Data = null;
                }
            }

            if (m_Data == null) m_Data = Load(cancel);
            cancel.ThrowIfCancellationRequested();
            string partial = path + ".part";
            try
            {
                OsmExtractQuery.Run(parsed, m_Data, partial);
                if (File.Exists(path)) File.Delete(path);
                File.Move(partial, path);
            }
            catch
            {
                SystemHttp.DeleteQuietly(partial);
                throw;
            }
        }

        OsmExtract Load(CancellationToken cancel)
        {
            Directory.CreateDirectory(m_Folder);
            var files = new List<string>();
            if (m_LocalExtract != null)
            {
                // -osextract (#1239): the one file given, as it is; the list of regions is not read.
                if (!File.Exists(m_LocalExtract)) throw new GeofabrikUnavailableException("the file given with -osextract is not there: " + m_LocalExtract);
                files.Add(m_LocalExtract);
            }
            else
            {
                List<GeofabrikRegion> regions = GeofabrikIndex.Choose(Regions(cancel), m_West, m_South, m_East, m_North);
                if (regions.Count == 0) throw new GeofabrikUnavailableException("no OpenStreetMap extract covers this place");
                foreach (GeofabrikRegion region in regions) files.Add(Extract(region, cancel));
            }

            double west = m_West - MarginDegrees, south = m_South - MarginDegrees, east = m_East + MarginDegrees, north = m_North + MarginDegrees;
            string cutPath = CutPath(west, south, east, north);
            string cutKey = CutKey(files, west, south, east, north);
            OsmExtract kept = OsmExtract.Load(cutPath, cutKey);
            if (kept != null)
            {
                Status?.Invoke("Reading the OpenStreetMap data kept for this place");
                Touch(cutPath);
                return kept;
            }

            int shown = -1;
            Status?.Invoke("Reading OpenStreetMap data");
            try
            {
                OsmExtract data = OsmExtract.Clip(files, west, south, east, north, f =>
                {
                    int percent = (int)(f * 100);
                    if (percent / 5 == shown / 5) return;
                    shown = percent;
                    Status?.Invoke(string.Format(CultureInfo.InvariantCulture, "Reading OpenStreetMap data ({0}%)", percent));
                }, cancel);
                Keep(data, cutPath, cutKey);
                return data;
            }
            catch (OsmPbfException e)
            {
                // Damaged on disk: not kept, so the next try downloads it again.
                if (e.FilePath != null) SystemHttp.DeleteQuietly(e.FilePath);
                throw new GeofabrikUnavailableException("the downloaded file is damaged: " + e.Message + "; it will be downloaded again", e);
            }
        }

        /// <summary>Where the cut of a box is kept: one file per box, named after it.</summary>
        string CutPath(double west, double south, double east, double north)
        {
            string box = BoxText(west, south, east, north);
            using MD5 md5 = MD5.Create();
            byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(box));
            var sb = new StringBuilder("cut-", 4 + 16 + 4);
            for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
            return Path.Combine(m_Folder, CutsFolderName, sb.Append(".bin").ToString());
        }

        static string BoxText(double west, double south, double east, double north) =>
            string.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R}", west, south, east, north);

        /// <summary>What a cut was made from: the box, and each extract's name, size and date, so a region's file downloaded again is cut again.</summary>
        static string CutKey(IReadOnlyList<string> files, double west, double south, double east, double north)
        {
            var sb = new StringBuilder(BoxText(west, south, east, north));
            foreach (string file in files)
            {
                var info = new FileInfo(file);
                sb.Append('|').Append(info.Name).Append(':').Append(info.Length.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        /// <summary>Keeps a cut on disk for the next build of the place, and drops cuts not used for <see cref="CutLifetime"/>. A cut that cannot be written is only not kept.</summary>
        void Keep(OsmExtract data, string path, string key)
        {
            try
            {
                string folder = Path.GetDirectoryName(path);
                Directory.CreateDirectory(folder);
                // A fixed extract or an offline run keeps what it has: the cuts are its only copy of the work (#1239).
                bool keepAll = m_LocalExtract != null || OfflineMode.Enabled;
                foreach (string old in Directory.GetFiles(folder, "cut-*"))
                {
                    if (!keepAll && !Fresh(File.GetLastWriteTimeUtc(old), CutLifetime)) SystemHttp.DeleteQuietly(old);
                }

                data.Save(path, key);
                Touch(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Status?.Invoke("The OpenStreetMap data for this place could not be kept: " + e.Message);
            }
        }

        void Touch(string path)
        {
            try
            {
                File.SetLastWriteTimeUtc(path, m_Now());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                // Only its age is wrong: it is dropped sooner.
            }
        }

        /// <summary>The list of regions: cached, downloaded again after <see cref="IndexLifetime"/>; an old one serves when the new cannot be had.</summary>
        List<GeofabrikRegion> Regions(CancellationToken cancel)
        {
            string path = Path.Combine(m_Folder, IndexFileName);
            // Offline (#1239), the list kept serves whatever its age; without one, the download is refused.
            bool fresh = File.Exists(path) && (OfflineMode.Enabled || Fresh(File.GetLastWriteTimeUtc(path), IndexLifetime));
            if (!fresh)
            {
                OfflineMode.ThrowIfOffline("Geofabrik's list of OpenStreetMap regions (" + m_IndexUrl + ")");
                string partial = path + ".part";
                try
                {
                    Status?.Invoke("Downloading the list of OpenStreetMap regions");
                    DownloadResult got = m_Web.Fetch(m_IndexUrl, partial, false, MaxIndexBytes, null, cancel);
                    if (got.TooLarge) throw new IOException("the list of regions is too large");
                    if (got.Status != 200) throw new IOException($"HTTP {got.Status}");
                    GeofabrikIndex.Parse(File.ReadAllText(partial)); // only a list that reads is kept
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(partial, path);
                }
                catch (Exception e) when (e is IOException || e is FormatException)
                {
                    SystemHttp.DeleteQuietly(partial);
                    if (!File.Exists(path)) throw new GeofabrikUnavailableException("the list of regions: " + e.Message, e);
                    Status?.Invoke("Using the list of OpenStreetMap regions downloaded before");
                }
            }

            try
            {
                return GeofabrikIndex.Parse(File.ReadAllText(path));
            }
            catch (FormatException e)
            {
                SystemHttp.DeleteQuietly(path);
                throw new GeofabrikUnavailableException("the list of regions is damaged; it will be downloaded again", e);
            }
        }

        bool Fresh(DateTime writtenUtc, TimeSpan lifetime)
        {
            DateTime now = m_Now();
            return writtenUtc <= now.AddDays(1) && now - writtenUtc < lifetime;
        }

        /// <summary>A region's file on disk: downloaded when missing or older than <see cref="ExtractLifetime"/>; an old one serves when the new cannot be had.</summary>
        string Extract(GeofabrikRegion region, CancellationToken cancel)
        {
            string path = Path.Combine(m_Folder, GeofabrikIndex.FileName(region.Id));
            if (File.Exists(path) && (OfflineMode.Enabled || Fresh(File.GetLastWriteTimeUtc(path), ExtractLifetime))) return path;
            OfflineMode.ThrowIfOffline("the OpenStreetMap file of " + region.Name + " (" + region.PbfUrl + ")"); // #1239
            string partial = path + ".part";
            try
            {
                Download(region, partial, cancel);
                if (File.Exists(path)) File.Delete(path);
                File.Move(partial, path);
                SystemHttp.DeleteQuietly(partial + ".validator");
                return path;
            }
            catch (IOException e)
            {
                if (File.Exists(path))
                {
                    Status?.Invoke($"Using the OpenStreetMap data of {region.Name} downloaded before");
                    return path;
                }

                throw e as GeofabrikUnavailableException ?? new GeofabrikUnavailableException(region.Name + ": " + e.Message, e);
            }
        }

        void Download(GeofabrikRegion region, string partial, CancellationToken cancel)
        {
            Status?.Invoke($"Downloading OpenStreetMap data for {region.Name}");
            int shown = -1;
            DownloadResult got = default;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                got = m_Web.Fetch(region.PbfUrl, partial, true, MaxExtractBytes, (done, total) =>
                {
                    if (total <= 0) return;
                    int percent = (int)(done * 100 / total);
                    if (percent == shown) return;
                    shown = percent;
                    Status?.Invoke(string.Format(CultureInfo.InvariantCulture, "Downloading OpenStreetMap data for {0} ({1}%, {2:0} MB)",
                        region.Name, percent, total / (1024.0 * 1024.0)));
                }, cancel);
                if (got.Status != 416) break;
                // The part kept is no longer a beginning of the file: start again.
                SystemHttp.DeleteQuietly(partial);
                SystemHttp.DeleteQuietly(partial + ".validator");
            }

            if (got.TooLarge)
            {
                SystemHttp.DeleteQuietly(partial);
                SystemHttp.DeleteQuietly(partial + ".validator");
                throw new GeofabrikUnavailableException($"{region.Name}'s file is larger than {MaxExtractBytes / (1024 * 1024 * 1024)} GB");
            }

            if (got.Status != 200 && got.Status != 206) throw new IOException($"HTTP {got.Status}");

            string expected = ExpectedMd5(region, cancel);
            if (expected != null && Md5(partial) != expected)
            {
                SystemHttp.DeleteQuietly(partial);
                SystemHttp.DeleteQuietly(partial + ".validator");
                throw new IOException("the download was damaged (its checksum differs); it will be downloaded again");
            }

            try
            {
                OsmPbfReader.CheckHeader(partial);
            }
            catch (OsmPbfException e)
            {
                SystemHttp.DeleteQuietly(partial);
                SystemHttp.DeleteQuietly(partial + ".validator");
                throw new IOException("the download is not an OpenStreetMap file: " + e.Message, e);
            }
        }

        /// <summary>The MD5 Geofabrik publishes beside a file (<c>….osm.pbf.md5</c>), or null when it cannot be had.</summary>
        string ExpectedMd5(GeofabrikRegion region, CancellationToken cancel)
        {
            string path = Path.Combine(m_Folder, "check-" + Guid.NewGuid().ToString("N") + ".md5");
            try
            {
                DownloadResult got = m_Web.Fetch(region.PbfUrl + ".md5", path, false, 4096, null, cancel);
                return got.Status == 200 && File.Exists(path) ? GeofabrikIndex.Md5Of(File.ReadAllText(path)) : null;
            }
            catch (IOException)
            {
                return null;
            }
            finally
            {
                SystemHttp.DeleteQuietly(path);
            }
        }

        static string Md5(string path)
        {
            using MD5 md5 = MD5.Create();
            using FileStream stream = File.OpenRead(path);
            byte[] hash = md5.ComputeHash(stream);
            var sb = new StringBuilder(32);
            foreach (byte b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }
}
