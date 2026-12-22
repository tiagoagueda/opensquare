using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// Makes a map of a real place in one step: works out which Copernicus
    /// GLO-30 tiles and which OpenStreetMap water, land use and municipal
    /// boundaries the rectangle needs, downloads what is not cached yet, and imports it.
    ///
    /// Downloads are cached (by default under the game's data folder), so a
    /// second map of the same area needs no network. Blocks until done; may
    /// run on a worker thread (the main menu does, behind a loading screen)
    /// as long as the builder is made on the main thread, which reads the
    /// shipped tide table (issue #529). Answers that are errors, not data,
    /// are never cached (issue #527), and the map is written to a staging
    /// folder and moved into place only when complete (issue #530).
    /// </summary>
    public sealed class RealMapBuilder
    {
        /// <summary>The default elevation address; the one in force is <see cref="MapServices.Elevation"/>, which the settings can change.</summary>
        public const string CopernicusUrl = MapServices.DefaultElevation;

        /// <summary>
        /// This build's Overpass downloads (issue #1082): made when a build
        /// starts, from the servers then in force, so it waits for busy
        /// servers and keeps one query at a time per server.
        /// </summary>
        IOsmSource m_Overpass;

        public readonly string CacheFolder;

        /// <summary>Progress messages, for a log or a loading screen.</summary>
        public event Action<string> Status;

        /// <summary>
        /// A wait for busy OpenStreetMap servers (issue #1082): the seconds
        /// left, each second, then 0 when it is over. Cancelling the build's
        /// token stops the wait at once.
        /// </summary>
        public event Action<int> Waiting;

        /// <summary>The tide table the build reads, taken on the thread that made the builder (Resources.Load is main-thread only).</summary>
        public readonly TideTable Tides;

        /// <summary>Make it on the main thread: it reads the shipped tide table (<see cref="TideTable.Shipped"/>).</summary>
        public RealMapBuilder(string cacheFolder) : this(cacheFolder, MapImporter.ShippedTides())
        {
        }

        public RealMapBuilder(string cacheFolder, TideTable tides)
        {
            CacheFolder = cacheFolder;
            Tides = tides;
        }

        /// <summary>The longitude/latitude rectangle a map covers, with a small margin: (west, south, east, north).</summary>
        public static double4 GeographicBounds(in MapDefinition map, double marginDegrees = 0.01)
        {
            double west = double.MaxValue, south = double.MaxValue, east = double.MinValue, north = double.MinValue;
            for (int i = 0; i <= 4; i++)
            {
                for (int j = 0; j <= 4; j++)
                {
                    float2 p = map.Min + (map.Max - map.Min) * new float2(i / 4f, j / 4f);
                    double2 g = GeoElevationSource.ToGeographic(map, p);
                    west = Math.Min(west, g.x);
                    east = Math.Max(east, g.x);
                    south = Math.Min(south, g.y);
                    north = Math.Max(north, g.y);
                }
            }

            return new double4(west - marginDegrees, south - marginDegrees, east + marginDegrees, north + marginDegrees);
        }

        /// <summary>Names of the Copernicus GLO-30 tiles (1 x 1 degree, named by their south-west corner) covering a rectangle.</summary>
        public static List<string> CopernicusTiles(double4 bounds) =>
            // Longitudes wrapped tile by tile (issue #531): 351 degrees is W009, and a map across 180 degrees takes E179 and W180.
            CopernicusTileNames.Covering(bounds.x, bounds.y, bounds.z, bounds.w);

        /// <summary>The Overpass query for every kind of water the importer understands, inside a rectangle.</summary>
        public static string OverpassWaterQuery(double4 b)
        {
            string box = string.Format(CultureInfo.InvariantCulture, "({0:0.#####},{1:0.#####},{2:0.#####},{3:0.#####})", b.y, b.x, b.w, b.z);
            return OverpassBudget.Header(OverpassBudget.AreaSeconds, OverpassBudget.AreaBytes) + "(" +
                   $"way[\"natural\"=\"water\"]{box};relation[\"natural\"=\"water\"]{box};" +
                   $"way[\"waterway\"~\"^(river|riverbank|canal|stream|ditch|drain)$\"]{box};relation[\"waterway\"=\"riverbank\"]{box};" +
                   $"way[\"landuse\"~\"^(reservoir|basin)$\"]{box};way[\"natural\"=\"coastline\"]{box};" +
                   // Dams, weirs and dykes, and the hydro plants beside them (issue #400, OsmDams).
                   $"way[\"waterway\"~\"^(dam|weir)$\"]{box};way[\"man_made\"=\"dyke\"]{box};" +
                   $"nwr[\"power\"=\"plant\"][\"plant:source\"=\"hydro\"]{box};node[\"power\"=\"generator\"][\"generator:source\"=\"hydro\"]{box};" +
                   ");out geom;";
        }

        /// <summary>
        /// Downloads what is missing and imports the map into outputFolder.
        /// Elevation tiles that do not exist (open ocean) are skipped; the sea fills them.
        /// </summary>
        public string Build(string name, double latitude, double longitude, float width, float length,
            string outputFolder, float cellSize = GridSpacing.Default, bool includeWater = true, bool includeLandUse = true, Action<float> progress = null, float? tideRange = null,
            CancellationToken cancel = default, bool includeBoundary = true, bool includeBuildings = true, bool includeStreets = true, bool includePlots = true,
            bool includeGeology = true, bool includeSeaFloor = true)
        {
            // Any positive spacing works downstream (map.json records it; layers scale with it),
            // but the sample count is bounded: see GridSpacing.
            if (!GridSpacing.Fits(width, length, cellSize))
            {
                throw new ArgumentException(string.Format(CultureInfo.InvariantCulture,
                    "A {0:0.#} by {1:0.#} km map is too large for a {2} m grid; choose a coarser grid or a smaller area.",
                    width / 1000f, length / 1000f, cellSize), nameof(cellSize));
            }

            // A longitude from a picker panned round the globe (issue #531).
            longitude = Longitudes.Wrap(longitude);
            MapDefinition definition = MapDefinition.Create(width, length, cellSize);
            definition.CentreLatitude = latitude;
            definition.CentreLongitude = longitude;
            double4 bounds = GeographicBounds(definition);

            // One batch of Overpass queries: each server's status is read before its first (issue #1082).
            m_Overpass = MapServices.OsmSourceFor(CacheFolder, bounds.x, bounds.y, bounds.z, bounds.w);
            m_Overpass.Status += m => Status?.Invoke(m);
            m_Overpass.Waiting += s => Waiting?.Invoke(s);
            m_Overpass.BeginBatch();

            string demFolder = Path.Combine(CacheFolder, "copernicus");
            Directory.CreateDirectory(demFolder);
            var files = new List<string>();
            foreach (string tile in CopernicusTiles(bounds))
            {
                cancel.ThrowIfCancellationRequested();
                string path = Path.Combine(demFolder, tile + ".tif");
                string missing = path + ".missing";
                if (File.Exists(path) && !DownloadChecks.IsTiffFile(path))
                {
                    // An error page cached as a tile by an older build (issue #527).
                    File.Delete(path);
                }

                ExpireMissing(missing);
                if (!File.Exists(path) && !File.Exists(missing))
                {
                    OfflineMode.ThrowIfOffline(string.Format(MapServices.Elevation, tile)); // -osoffline (#1239): the build stops, it has no ground without it
                    Status?.Invoke($"Downloading elevation {tile}");
                    if (!Download(string.Format(MapServices.Elevation, tile), null, path, cancel,
                            isMissing: DownloadChecks.IsS3Missing,
                            check: p => DownloadChecks.IsTiffFile(p) ? null : "not a GeoTIFF"))
                    {
                        // S3 itself says the tile does not exist: open sea. Remember that, for a while.
                        File.WriteAllText(missing, "");
                    }
                }

                if (File.Exists(path))
                {
                    files.Add(path);
                }
            }

            if (files.Count == 0)
            {
                throw new InvalidOperationException("There is no elevation data for this place (open sea?).");
            }

            // The real sea floor (issue #1266); without it, or when none can be had, the sea is a flat 4 m deep.
            SeaFloorRequest seaFloor = includeSeaFloor ? DownloadSeaFloor(bounds, cancel) : null;

            string osm = null;
            if (includeWater)
            {
                string waterFolder = Path.Combine(CacheFolder, "osm");
                Directory.CreateDirectory(waterFolder);
                string key = string.Format(CultureInfo.InvariantCulture, "water3_{0:0.0000}_{1:0.0000}_{2:0.0000}_{3:0.0000}.osm",
                    bounds.x, bounds.y, bounds.z, bounds.w);
                osm = Path.Combine(waterFolder, key);
                if (!HaveOverpass(osm))
                {
                    Status?.Invoke("Downloading water from OpenStreetMap");
                    DownloadOverpass(OverpassWaterQuery(bounds), osm, cancel);
                }
            }

            string landUse = null;
            if (includeLandUse)
            {
                string folder = Path.Combine(CacheFolder, "osm");
                Directory.CreateDirectory(folder);
                landUse = Path.Combine(folder, string.Format(CultureInfo.InvariantCulture,
                    "landuse_{0:0.0000}_{1:0.0000}_{2:0.0000}_{3:0.0000}.osm", bounds.x, bounds.y, bounds.z, bounds.w));
                if (!HaveOverpass(landUse))
                {
                    Status?.Invoke("Downloading land use from OpenStreetMap");
                    DownloadOverpass(LandUseFeatures.OverpassQuery(bounds), landUse, cancel);
                }
            }

            string boundary = null;
            if (includeBoundary)
            {
                string folder = Path.Combine(CacheFolder, "osm");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, string.Format(CultureInfo.InvariantCulture,
                    "boundaries_{0:0.0000}_{1:0.0000}_{2:0.0000}_{3:0.0000}_{4:0.0000}_{5:0.0000}.osm", bounds.x, bounds.y, bounds.z, bounds.w, latitude, longitude));
                if (!HaveOverpass(path))
                {
                    Status?.Invoke("Downloading municipal boundaries from OpenStreetMap");
                    try
                    {
                        DownloadOverpass(Territory.AdminBoundaries.OverpassQuery(bounds.x, bounds.y, bounds.z, bounds.w, latitude, longitude), path, cancel);
                    }
                    catch (IOException e) when (!(e is OverpassUnavailableException))
                    {
                        // Not worth failing the map over: without boundaries the whole map is governed.
                        // When every server refuses, though, the build stops and resumes later (issue #1082).
                        Status?.Invoke($"No municipal boundaries ({e.GetBaseException().Message}); the whole map is governed");
                    }
                }

                if (File.Exists(path)) boundary = path;
            }

            SurveyedGeology geology = includeGeology ? DownloadGeology(bounds, definition, latitude, longitude, cancel) : null;

            cancel.ThrowIfCancellationRequested();
            Status?.Invoke($"Building {name}");
            // Into a staging folder (issue #530): map.json in the map folder means "built",
            // so it appears there only once buildings, streets and plots are written too.
            string staging = MapBuildFolder.Begin(outputFolder);
            try
            {
                MapImporter.Import(files, staging, name, latitude, longitude, width, length, cellSize, progress, osm, landUse, tideRange, boundary, geology,
                    Tides, cancel, seaFloor);
                MapStorage.WriteShoreDetail(staging); // finer ground along its shores, from the water and land cover just imported (issue #1085)
                if (includeBuildings)
                {
                    ImportBuildings(bounds, definition, latitude, longitude, staging, cancel);
                }

                if (includeStreets)
                {
                    ImportStreets(bounds, staging, cancel);
                    ImportTransitRoutes(bounds, staging, cancel);
                }

                if (includePlots)
                {
                    ImportPlots(bounds, definition, latitude, longitude, staging, cancel);
                }

                // What it was built with, so a new game reuses it only for the same place and layers (issue #1222).
                MapStorage.RecordLayers(staging, new RealMapLayers
                {
                    Water = includeWater, LandUse = includeLandUse, Boundary = includeBoundary, Buildings = includeBuildings,
                    Streets = includeStreets, Plots = includePlots, Geology = includeGeology, SeaFloor = includeSeaFloor,
                }.ToString());
                cancel.ThrowIfCancellationRequested();
                MapBuildFolder.Commit(staging, outputFolder);
            }
            catch
            {
                MapBuildFolder.Abandon(staging);
                throw;
            }

            Status?.Invoke($"{name} is ready");
            return outputFolder;
        }

        /// <summary>
        /// Downloads the geological maps covering the place (issue #131,
        /// <see cref="LithologyMap.Sources"/>: EGDI's pan-European 1:1 million
        /// and national maps such as LNEG's 1:500 000 of Portugal) page by page
        /// in squares, each page cached on its own under <c>Cache/geology/</c>
        /// so a second map of the area needs no network, and reads them. A map
        /// that cannot be downloaded is skipped: the game invents the geology
        /// it would have given.
        /// </summary>
        SurveyedGeology DownloadGeology(double4 bounds, in MapDefinition definition, double latitude, double longitude, CancellationToken cancel)
        {
            string folder = Path.Combine(CacheFolder, "geology");
            Directory.CreateDirectory(folder);
            var pages = new List<(LithologySource, string)>();
            foreach (LithologySource source in LithologyMap.SourcesFor(bounds.x, bounds.y, bounds.z, bounds.w))
            {
                var squares = RealPlots.Tiles(bounds.x, bounds.y, bounds.z, bounds.w, source.TileDegrees);
                bool failed = false;
                for (int i = 0; i < squares.Count && !failed; i++)
                {
                    (double west, double south, double east, double north) = squares[i];
                    if (!source.Overlaps(west, south, east, north)) continue;
                    for (int page = 0; page < source.MaxPages; page++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        string path = Path.Combine(folder, LithologyMap.FileName(source, squares[i], page));
                        if (!File.Exists(path))
                        {
                            Status?.Invoke($"Downloading the geological map ({source.Name}, {i + 1} of {squares.Count})");
                            try
                            {
                                if (!Download(source.Url(west, south, east, north, page), null, path, cancel, 180, maxBytes: GeoJsonPageLimit)) break;
                            }
                            catch (IOException e)
                            {
                                // The service is down or has moved: the other maps and invented geology will do.
                                Status?.Invoke($"No geological map from {source.Name} ({e.GetBaseException().Message})");
                                failed = true;
                                break;
                            }
                        }

                        if (!File.Exists(path)) break;
                        if (new FileInfo(path).Length > GeoJsonPageLimit)
                        {
                            // Kept by an older build: never read whole into memory (issue #1073).
                            File.Delete(path);
                            break;
                        }

                        string text = File.ReadAllText(path);
                        int count = LithologyMap.FeatureCount(text);
                        if (count == 0 && !text.Contains("\"features\""))
                        {
                            // An error page, not an empty answer: do not keep it, try again next time.
                            File.Delete(path);
                            break;
                        }

                        pages.Add((source, text));
                        if (count < source.PageSize) break;
                    }
                }
            }

            return LithologyMap.Read(pages, latitude, longitude, definition.Min.x, definition.Min.y, definition.Max.x, definition.Max.y);
        }

        /// <summary>
        /// Downloads the place's building footprints from OpenStreetMap in
        /// squares of <see cref="OsmBuildings.TileDegrees"/> (a whole city in
        /// one query is too much for Overpass), each cached on its own, and
        /// stores those on the map in its folder (<see cref="OsmBuildings.FileName"/>).
        /// A square that cannot be downloaded is skipped: the map is still
        /// worth having with fewer buildings.
        /// </summary>
        void ImportBuildings(double4 bounds, in MapDefinition definition, double latitude, double longitude, string outputFolder, CancellationToken cancel)
        {
            string folder = Path.Combine(CacheFolder, "osm");
            Directory.CreateDirectory(folder);
            var files = new List<string>();
            var tiles = OsmBuildings.Tiles(bounds.x, bounds.y, bounds.z, bounds.w);
            for (int i = 0; i < tiles.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                string path = Path.Combine(folder, OsmBuildings.TileFileName(tiles[i]));
                if (!HaveOverpass(path))
                {
                    Status?.Invoke($"Downloading buildings from OpenStreetMap ({i + 1} of {tiles.Count})");
                    try
                    {
                        (double west, double south, double east, double north) = tiles[i];
                        DownloadOverpass(OsmBuildings.OverpassQuery(west, south, east, north), path, cancel);
                    }
                    catch (IOException e) when (!(e is OverpassUnavailableException))
                    {
                        Status?.Invoke($"Some buildings are missing ({e.GetBaseException().Message})");
                    }
                }

                if (File.Exists(path)) files.Add(path);
            }

            Status?.Invoke("Placing buildings");
            int count = OsmBuildings.Convert(files, outputFolder, latitude, longitude, definition.Min.x, definition.Min.y, definition.Max.x, definition.Max.y);
            Status?.Invoke($"{count} buildings");
        }

        /// <summary>
        /// Downloads the place's streets from OpenStreetMap in squares of
        /// <see cref="Roads.Osm.OsmStreetNetwork.TileDegrees"/>, each cached on
        /// its own, and stores them on the map in its folder
        /// (<see cref="Roads.Osm.OsmStreetNetwork.FileName"/>), which a new game
        /// that imports the existing city builds (<c>ImportStreetsCommand</c>),
        /// with the railways of the same squares (issue #206) in the same file.
        /// Streets and railways of a square come in one query (issue #1082,
        /// <see cref="Roads.Osm.OsmStreetNetwork.StreetsAndRailsFileName"/>);
        /// a square cached before then as two files is used as it is. Its toll
        /// booths and gantries come apart (#1369,
        /// <see cref="Roads.Osm.OsmStreetNetwork.TollsFileName"/>).
        /// A square that cannot be downloaded is skipped.
        /// </summary>
        void ImportStreets(double4 bounds, string outputFolder, CancellationToken cancel)
        {
            string folder = Path.Combine(CacheFolder, "osm");
            Directory.CreateDirectory(folder);
            var files = new List<string>();
            var tiles = Roads.Osm.OsmStreetNetwork.Tiles(bounds.x, bounds.y, bounds.z, bounds.w);
            RealMapHighways highways = RealMapHighways.Current; // -osrealmaphighways (#1239), or null for every class
            for (int i = 0; i < tiles.Count; i++)
            {
                (double west, double south, double east, double north) = tiles[i];
                cancel.ThrowIfCancellationRequested();
                string both = Path.Combine(folder, Roads.Osm.OsmStreetNetwork.StreetsAndRailsFileName(west, south));
                // With a class filter, a square cached with every class serves (Merge filters it); else its own file, so no partial square is cached as a whole one.
                string asked = highways == null ? both : Path.Combine(folder, Roads.Osm.OsmStreetNetwork.StreetsAndRailsFileName(west, south, highways));
                string streets = Path.Combine(folder, Roads.Osm.OsmStreetNetwork.TileFileName(west, south));
                string rails = Path.Combine(folder, Roads.Osm.OsmStreetNetwork.RailTileFileName(west, south));
                if (HaveOverpass(both))
                {
                    files.Add(both);
                    continue;
                }

                if (highways != null && HaveOverpass(asked))
                {
                    files.Add(asked);
                    continue;
                }

                // Streets and railways cached apart by an older build (issues #149, #206): still good.
                if (HaveOverpass(streets) && HaveOverpass(rails))
                {
                    files.Add(streets);
                    files.Add(rails);
                    continue;
                }

                Status?.Invoke($"Downloading streets and railways from OpenStreetMap ({i + 1} of {tiles.Count})");
                try
                {
                    DownloadOverpass(Roads.Osm.OsmStreetNetwork.StreetsAndRailsQuery(west, south, east, north, highways), asked, cancel);
                    files.Add(asked);
                }
                catch (IOException e) when (!(e is OverpassUnavailableException))
                {
                    Status?.Invoke($"Some streets are missing ({e.GetBaseException().Message})");
                    // Half of an older pair is better than nothing.
                    if (File.Exists(streets)) files.Add(streets);
                    if (File.Exists(rails)) files.Add(rails);
                }
            }

            // The toll booths and gantries of each square (#1369), in a small answer of their own: squares cached before keep serving.
            for (int i = 0; i < tiles.Count; i++)
            {
                (double west, double south, double east, double north) = tiles[i];
                cancel.ThrowIfCancellationRequested();
                string tolls = Path.Combine(folder, Roads.Osm.OsmStreetNetwork.TollsFileName(west, south));
                if (!HaveOverpass(tolls))
                {
                    Status?.Invoke($"Downloading tolls from OpenStreetMap ({i + 1} of {tiles.Count})");
                    try
                    {
                        DownloadOverpass(Roads.Osm.OsmStreetNetwork.TollsQuery(west, south, east, north), tolls, cancel);
                    }
                    catch (IOException e) when (!(e is OverpassUnavailableException))
                    {
                        Status?.Invoke($"Some tolls are missing ({e.GetBaseException().Message})");
                    }
                }

                if (File.Exists(tolls)) files.Add(tolls);
            }

            int ways = Roads.Osm.OsmStreetNetwork.Merge(files, Path.Combine(outputFolder, Roads.Osm.OsmStreetNetwork.FileName), highways);
            Status?.Invoke($"{ways} streets");
        }

        /// <summary>
        /// Downloads the public transport routes that run through the place
        /// from OpenStreetMap (issue #186, <see cref="Transit.OsmTransitRoutes.OverpassQuery"/>),
        /// cached under <c>Cache/osm/</c>, and stores them on the map in its
        /// folder (<see cref="Transit.OsmTransitRoutes.FileName"/>), whose lines
        /// a new game that imports the existing city opens. Skipped when they
        /// cannot be downloaded: GTFS feeds in the map's <c>gtfs</c> folder still serve.
        /// </summary>
        void ImportTransitRoutes(double4 bounds, string outputFolder, CancellationToken cancel)
        {
            string folder = Path.Combine(CacheFolder, "osm");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, Transit.OsmTransitRoutes.CacheFileName(bounds.x, bounds.y, bounds.z, bounds.w));
            if (!HaveOverpass(path))
            {
                Status?.Invoke("Downloading public transport routes from OpenStreetMap");
                try
                {
                    DownloadOverpass(Transit.OsmTransitRoutes.OverpassQuery(bounds.x, bounds.y, bounds.z, bounds.w), path, cancel);
                }
                catch (IOException e) when (!(e is OverpassUnavailableException))
                {
                    Status?.Invoke($"No public transport routes ({e.GetBaseException().Message})");
                }

                // The routes as they were cached before #1320, without platforms drawn as lines and areas, are better than none.
                string old = Path.Combine(folder, Transit.OsmTransitRoutes.OldCacheFileName(bounds.x, bounds.y, bounds.z, bounds.w));
                if (!File.Exists(path) && File.Exists(old)) path = old;
            }

            if (File.Exists(path)) File.Copy(path, Path.Combine(outputFolder, Transit.OsmTransitRoutes.FileName), true);
        }

        /// <summary>
        /// Downloads the place's land parcels (issue #261): OpenStreetMap's in
        /// the same squares as buildings (<c>Cache/osm/plots1_*.osm</c>) and,
        /// where a known cadastre covers the place (<see cref="RealPlots.Cadastres"/>),
        /// its parcels page by page in smaller squares (<c>Cache/cadastre/</c>),
        /// each page cached on its own so a second map of the area needs no
        /// network. Stores those on the map in its folder (<see cref="RealPlots.FileName"/>)
        /// with the attributions the sources' licences ask for. What cannot be
        /// downloaded is skipped: generated plots cover the rest.
        /// </summary>
        void ImportPlots(double4 bounds, in MapDefinition definition, double latitude, double longitude, string outputFolder, CancellationToken cancel)
        {
            var files = new List<string>();
            string osmFolder = Path.Combine(CacheFolder, "osm");
            Directory.CreateDirectory(osmFolder);
            var tiles = RealPlots.Tiles(bounds.x, bounds.y, bounds.z, bounds.w, RealPlots.TileDegrees);
            for (int i = 0; i < tiles.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                string path = Path.Combine(osmFolder, RealPlots.TileFileName(tiles[i]));
                if (!HaveOverpass(path))
                {
                    Status?.Invoke($"Downloading plots from OpenStreetMap ({i + 1} of {tiles.Count})");
                    try
                    {
                        (double west, double south, double east, double north) = tiles[i];
                        DownloadOverpass(RealPlots.OverpassQuery(west, south, east, north), path, cancel);
                    }
                    catch (IOException e) when (!(e is OverpassUnavailableException))
                    {
                        Status?.Invoke($"Some plots are missing ({e.GetBaseException().Message})");
                    }
                }

                if (File.Exists(path)) files.Add(path);
            }

            var attributions = new List<string>();
            foreach (CadastreSource source in RealPlots.CadastresFor(latitude, longitude))
            {
                string folder = Path.Combine(CacheFolder, "cadastre");
                Directory.CreateDirectory(folder);
                var squares = RealPlots.Tiles(bounds.x, bounds.y, bounds.z, bounds.w, source.TileDegrees);
                bool any = false, failed = false;
                for (int i = 0; i < squares.Count && !failed; i++)
                {
                    for (int page = 0; page < source.MaxPages; page++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        string path = Path.Combine(folder, RealPlots.CadastreFileName(source, squares[i], page));
                        if (!File.Exists(path))
                        {
                            Status?.Invoke($"Downloading cadastral plots ({source.Name}, {i + 1} of {squares.Count})");
                            try
                            {
                                (double west, double south, double east, double north) = squares[i];
                                // An error page answered with 200 is refused, not cached (issue #527).
                                if (!Download(source.Url(west, south, east, north, page), null, path, cancel, 120,
                                        check: p => DownloadChecks.IsFeatureCollection(File.ReadAllText(p)) ? null : "not a feature collection",
                                        maxBytes: GeoJsonPageLimit)) break;
                            }
                            catch (IOException e)
                            {
                                // The service is down or has moved: OSM plots and generated ones will do.
                                Status?.Invoke($"No cadastral plots ({e.GetBaseException().Message})");
                                failed = true;
                                break;
                            }
                        }

                        if (!File.Exists(path)) break;
                        if (new FileInfo(path).Length > GeoJsonPageLimit)
                        {
                            File.Delete(path);
                            break;
                        }

                        string text = File.ReadAllText(path);
                        int count = RealPlots.FeatureCount(text);
                        if (count == 0 && !DownloadChecks.IsFeatureCollection(text))
                        {
                            // An error page an older build kept: do not keep it, try again next time (as geology does).
                            File.Delete(path);
                            break;
                        }

                        if (count > 0)
                        {
                            files.Add(path);
                            any = true;
                        }

                        if (count < source.PageSize) break;
                    }
                }

                if (any) attributions.Add(source.Attribution);
            }

            Status?.Invoke("Laying plots");
            int plots = RealPlots.Convert(files, outputFolder, latitude, longitude, definition.Min.x, definition.Min.y, definition.Max.x, definition.Max.y, attributions);
            Status?.Invoke($"{plots} plots");
        }

        /// <summary>
        /// Fetches a URL into a file through <see cref="SystemHttp"/> (the
        /// system's curl, else HttpClient; any thread, issue #529). Returns
        /// false for a 403 or 404 that <paramref name="isMissing"/> takes for
        /// "there is no such file" (by default any 403 or 404); any other 403
        /// or 404, another failure, or an answer <paramref name="check"/> finds
        /// fault with (it gets the downloaded file and returns why it is
        /// wrong, or null) throws an IOException and leaves nothing behind
        /// (issue #527). Cancelling stops the transfer at once (issue #526).
        /// </summary>
        static bool Download(string url, string postData, string path, CancellationToken cancel, int timeoutSeconds = 300,
            Func<int, string, bool> isMissing = null, Func<string, string> check = null, long maxBytes = ElevationTileLimit)
        {
            OfflineMode.ThrowIfOffline(url); // -osoffline (#1239): elevation, geology and plots are refused here, by name
            string partial = path + ".part";
            HttpAnswer answer = SystemHttp.Shared.Send(url, postData, partial, timeoutSeconds, maxBytes, cancel);
            return Finish(url, answer.Status, answer.Transferred, answer.Detail, partial, path, isMissing, check);
        }

        /// <summary>
        /// Deletes a "no such file" marker (open sea, a grid that does not
        /// cover the box) once it is old enough to ask again. The only place
        /// the builder reads the clock: a cache's age, never the simulation.
        /// </summary>
        static void ExpireMissing(string missing)
        {
            if (File.Exists(missing) && DownloadChecks.MissingMarkerExpired(File.GetLastWriteTimeUtc(missing), DateTime.UtcNow))
            {
                File.Delete(missing);
            }
        }

        /// <summary>
        /// The sea-floor grids of a map's box (issue #1266), each cached under
        /// <c>Cache/seafloor/</c> once fetched, so a rebuild never asks again.
        /// A service that says it has no data for the box is remembered for a
        /// while, as open-sea elevation tiles are. A service that cannot be
        /// reached (offline, down) is skipped and named in the result, and the
        /// map is built with what there is, the flat floor at worst.
        /// </summary>
        SeaFloorRequest DownloadSeaFloor(double4 bounds, CancellationToken cancel)
        {
            var request = new SeaFloorRequest();
            string folder = Path.Combine(CacheFolder, "seafloor");
            Directory.CreateDirectory(folder);
            foreach (SeaFloorService service in SeaFloorServices.Covering(bounds.x, bounds.y, bounds.z, bounds.w))
            {
                cancel.ThrowIfCancellationRequested();
                string path = Path.Combine(folder, SeaFloorServices.CacheFileName(service, bounds.x, bounds.y, bounds.z, bounds.w));
                string missing = path + ".missing";
                if (File.Exists(path) && !DownloadChecks.IsTiffFile(path)) File.Delete(path);
                ExpireMissing(missing);
                if (!File.Exists(path) && !File.Exists(missing))
                {
                    Status?.Invoke($"Downloading the sea floor ({service.Name})");
                    try
                    {
                        if (!Download(SeaFloorServices.Url(service, bounds.x, bounds.y, bounds.z, bounds.w), null, path, cancel,
                                timeoutSeconds: 120, isMissing: DownloadChecks.IsNoCoverage,
                                check: p => DownloadChecks.IsTiffFile(p) ? null : "not a GeoTIFF", maxBytes: SeaFloorServices.MaxBytes))
                        {
                            File.WriteAllText(missing, "");
                        }
                    }
                    catch (IOException e)
                    {
                        // Not worth failing the map over: the sea floor is flat where nothing finer is had.
                        Status?.Invoke($"No sea floor from {service.Name} ({e.GetBaseException().Message})");
                        request.Problem ??= $"{service.Name} not reached";
                    }
                }

                if (File.Exists(path)) request.Files.Add((service, path));
            }

            return request;
        }

        /// <summary>The most a GeoTIFF elevation tile may be (a 1-degree Copernicus tile is some 50 MB), bytes (issue #1073).</summary>
        public const long ElevationTileLimit = 256L * 1024 * 1024;

        /// <summary>The most one page of geological or cadastral GeoJSON may be, bytes; larger ones are not kept or read (issue #1073).</summary>
        public const long GeoJsonPageLimit = 64L * 1024 * 1024;

        /// <summary>Keeps a finished download, or explains why not: what both ways of downloading share.</summary>
        static bool Finish(string url, int status, bool transferred, string detail, string partial, string path,
            Func<int, string, bool> isMissing, Func<string, string> check)
        {
            if (status == 403 || status == 404)
            {
                string body = File.Exists(partial) ? DownloadChecks.ReadTail(partial, 4096) : string.Empty;
                DeleteQuietly(partial);
                if (isMissing == null || isMissing(status, body))
                {
                    return false;
                }

                // A proxy, a captive portal or a firewall, not the server: nothing is remembered as missing.
                throw new IOException($"{url}: HTTP {status}, not the server's own answer that there is no such file");
            }

            if (!transferred || status < 200 || status >= 300 || !File.Exists(partial))
            {
                DeleteQuietly(partial);
                throw new IOException($"{url}: HTTP {status} {detail}".TrimEnd());
            }

            string problem = check?.Invoke(partial);
            if (problem != null)
            {
                DeleteQuietly(partial);
                throw new IOException($"{url}: {problem}");
            }

            if (File.Exists(path)) File.Delete(path);
            File.Move(partial, path);
            return true;
        }

        static void DeleteQuietly(string path) => SystemHttp.DeleteQuietly(path);

        /// <summary>
        /// Whether a cached Overpass answer is there and whole. One an older
        /// build kept although it was cut short or ended in a runtime error
        /// (issue #527) is deleted, to be downloaded again.
        /// </summary>
        static bool HaveOverpass(string path)
        {
            if (!File.Exists(path)) return false;
            if (DownloadChecks.OverpassFileProblem(path) == null) return true;
            DeleteQuietly(path);
            return false;
        }

        /// <summary>
        /// One Overpass answer into <paramref name="path"/>, through this
        /// build's <see cref="OverpassClient"/> (issue #1082): busy servers
        /// are waited for, not counted as failures; when every server refuses
        /// it throws <see cref="OverpassUnavailableException"/>, which stops
        /// the build with what was downloaded kept in the cache.
        /// </summary>
        void DownloadOverpass(string query, string path, CancellationToken cancel)
        {
            m_Overpass ??= new OverpassClient(MapServices.Overpass, SystemHttp.Shared);
            m_Overpass.Fetch(query, path, cancel);
        }
    }
}
