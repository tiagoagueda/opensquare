using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// Elevation that knows where the sea is (issue #528), for ground below
    /// sea level that is not the sea: a polder, an inland depression. Without
    /// it, everything below sea level is taken for the sea.
    /// </summary>
    public interface ISeaMask
    {
        bool IsSea(in MapDefinition map, float2 xz);

        /// <summary>Whether there is elevation data at a point; where there is none on the map, the map has sea.</summary>
        bool HasData(in MapDefinition map, float2 xz);
    }

    /// <summary>
    /// The ground as water is laid on it (issue #1820): its height with the sea at sea level rather than at its floor,
    /// nothing where the elevation says nothing off the map, and where the sea reaches, at mean sea level or at high
    /// water. Elevation that does not know the sea (an invented map's) is reached by it everywhere, so no water there
    /// stands below the sea.
    /// </summary>
    public sealed class WaterGround
    {
        readonly IElevation m_Elevation;
        readonly ISeaMask m_Sea;
        readonly MapDefinition m_Map;

        public WaterGround(IElevation elevation, in MapDefinition map)
        {
            m_Elevation = elevation;
            m_Sea = elevation as ISeaMask;
            m_Map = map;
            Tidal = m_Sea != null && map.Tide.SpringRange > 0f ? TidalMask.Build(elevation, map) : null;
        }

        /// <summary>Whether it is known where the sea is.</summary>
        public bool KnowsSea => m_Sea != null;

        /// <summary>The land the sea reaches at high water; null without a tide or where the sea is not known.</summary>
        public TidalMask Tidal { get; }

        /// <summary>The ground at a point, metres: sea level on the sea, NaN off the map where there is no data.</summary>
        public float At(float x, float z)
        {
            var p = new float2(x, z);
            if (m_Sea == null) return m_Elevation.HeightAt(m_Map, p);
            if (!m_Sea.HasData(m_Map, p)) return m_Map.Contains(p) ? m_Map.SeaLevel : float.NaN;
            return m_Sea.IsSea(m_Map, p) ? m_Map.SeaLevel : m_Elevation.HeightAt(m_Map, p);
        }

        /// <summary>Whether the sea reaches a point: it is the sea, or low land the sea floods at high water.</summary>
        public bool Reached(float x, float z)
        {
            var p = new float2(x, z);
            if (m_Sea == null) return true;
            if (!m_Sea.HasData(m_Map, p)) return m_Map.Contains(p);
            return m_Sea.IsSea(m_Map, p) ||
                   (Tidal != null && Tidal.Reaches(p) && m_Elevation.HeightAt(m_Map, p) < m_Map.SeaLevel + m_Map.Tide.MaxRise);
        }
    }

    /// <summary>
    /// Layer 0 from real elevation data: a mosaic of GeoTIFF tiles in longitude
    /// and latitude, read through a local projection centred on the map.
    ///
    /// The projection is equirectangular around the map centre, with longitude
    /// scaled by the cosine of each sample's own latitude: X is metres east, Z is
    /// metres north. Over 200 km that keeps distances within a fraction of a
    /// percent, which is plenty for a game.
    /// </summary>
    public sealed class GeoElevationSource : IHeightSource, IElevation, ISeaMask
    {
        /// <summary>Metres per degree of latitude (WGS 84 mean).</summary>
        public const double MetresPerDegree = 111_320.0;

        readonly List<GeoTiff> m_Tiles = new List<GeoTiff>();
        GeoTiff m_LastHit;

        /// <summary>
        /// Elevation data marks the sea as 0 m. Ground at or below this that
        /// is the sea (<see cref="IsSea"/>: joined to the open sea, not an
        /// inland hollow) is lowered to <see cref="SeaFloor"/> so it sits under the sea surface.
        /// </summary>
        public float WaterAtOrBelow = 0.3f;
        public float SeaFloor = -4f;

        /// <summary>
        /// The real sea floor (issue #1266): depths from sea-floor grids where
        /// the ground is the sea, blended up to the shore. Null: the flat
        /// <see cref="SeaFloor"/>, as before.
        /// </summary>
        public SeaFloorModel SeaBed;

        public GeoElevationSource(IEnumerable<string> files)
        {
            try
            {
                foreach (string file in files)
                {
                    m_Tiles.Add(new GeoTiff(file));
                }

                if (m_Tiles.Count == 0)
                {
                    throw new ArgumentException("No elevation files given.");
                }
            }
            catch
            {
                // A bad file must not leave the ones opened before it locked.
                Dispose();
                throw;
            }
        }

        /// <summary>Every .tif in a folder.</summary>
        public static GeoElevationSource FromFolder(string folder) =>
            new GeoElevationSource(Directory.GetFiles(folder, "*.tif"));

        public IReadOnlyList<GeoTiff> Tiles => m_Tiles;

        public static double2 ToGeographic(in MapDefinition map, float2 xz)
        {
            double lat = map.CentreLatitude + xz.y / MetresPerDegree;
            double lon = map.CentreLongitude + xz.x / (MetresPerDegree * Math.Cos(lat * Math.PI / 180.0));
            return new double2(lon, lat);
        }

        /// <summary>Whether the files cover the whole map (checked at its corners and edges).</summary>
        public bool Covers(in MapDefinition map)
        {
            for (int i = 0; i <= 8; i++)
            {
                for (int j = 0; j <= 8; j++)
                {
                    float2 p = map.Min + (map.Max - map.Min) * new float2(i / 8f, j / 8f);
                    double2 geo = ToGeographic(map, p);
                    double lon = geo.x;
                    if (FindWrapped(ref lon, geo.y) == null)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public float HeightAt(in MapDefinition map, float2 xz)
        {
            float raw = Raw(map, xz);
            if (!SeaAt(map, xz, raw)) return map.SeaLevel + raw;
            return map.SeaLevel + (SeaBed == null ? SeaFloor : SeaBedAt(map, xz));
        }

        /// <summary>The real sea floor at a point of the sea, from mean sea level.</summary>
        float SeaBedAt(in MapDefinition map, float2 xz)
        {
            PrepareSea(map);
            double2 geo = ToGeographic(map, xz);
            return SeaBed.Floor(geo.x, geo.y, ShoreMetres(xz));
        }

        /// <summary>How far a point is from land, metres, on the sea's grid (0 on land).</summary>
        public float ShoreMetres(float2 xz)
        {
            if (m_Shore == null) return SeaFloorModel.NoShore;
            float2 g = (xz - m_SeaMin) / SeaSpacing;
            return SeaFloorModel.Bilinear(m_Shore, m_SeaWidth, m_SeaHeight, g.x, g.y);
        }

        /// <summary>
        /// Whether this point is the sea (issue #528): no data, or ground at
        /// or below <see cref="WaterAtOrBelow"/> beside flat 0 m ground that
        /// joins the open sea or the map's edge (<see cref="SeaRule"/>). Land
        /// lower than that elsewhere (a polder, the Dead Sea shore, Death
        /// Valley) is land below sea level, not sea.
        /// </summary>
        public bool IsSea(in MapDefinition map, float2 xz) => SeaAt(map, xz, Raw(map, xz));

        public bool HasData(in MapDefinition map, float2 xz) => !float.IsNaN(Raw(map, xz));

        /// <summary>The sample in metres, NaN where no file has data (longitudes wrapped, so a map across 180 degrees finds its tiles).</summary>
        float Raw(in MapDefinition map, float2 xz)
        {
            double2 geo = ToGeographic(map, xz);
            double lon = geo.x;
            GeoTiff tile = FindWrapped(ref lon, geo.y);
            return tile == null ? float.NaN : ElevationSeams.Sample(tile, m_Tiles, lon, geo.y);
        }

        bool SeaAt(in MapDefinition map, float2 xz, float raw)
        {
            if (float.IsNaN(raw)) return true;
            if (raw > WaterAtOrBelow) return false;
            PrepareSea(map);
            float2 g = (xz - m_SeaMin) / SeaSpacing;
            return SeaRule.Reaches(m_Sea, m_SeaWidth, m_SeaHeight, g.x, g.y);
        }

        /// <summary>Grid spacing of the sea's flood fill, in metres (as <see cref="TidalMask"/>'s).</summary>
        const float SeaSpacing = 32f;
        bool[] m_Sea;
        float[] m_Shore;
        int m_SeaWidth, m_SeaHeight;
        float2 m_SeaMin;
        double4 m_SeaFor;

        /// <summary>
        /// Works out once per map which flat 0 m ground is the open sea (on
        /// a 32 m grid); <see cref="HeightAt"/> does it on first need.
        /// </summary>
        public void PrepareSea(in MapDefinition map)
        {
            var key = new double4(map.CentreLatitude, map.CentreLongitude, map.Width, map.Length);
            if (m_Sea != null && m_SeaFor.Equals(key) && (SeaBed == null || m_Shore != null)) return;
            int w = (int)math.ceil(map.Width / SeaSpacing) + 1, h = (int)math.ceil(map.Length / SeaSpacing) + 1;
            var ground = new float[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    ground[j * w + i] = Raw(map, map.Clamp(map.Min + new float2(i, j) * SeaSpacing));

            m_Sea = SeaRule.Flood(ground, w, h, WaterAtOrBelow);
            // How far each cell of the sea is from land, for the real sea floor's blend at the shore (issue #1266).
            m_Shore = SeaBed != null ? SeaFloorModel.ShoreDistance(m_Sea, w, h, SeaSpacing) : null;
            m_SeaWidth = w;
            m_SeaHeight = h;
            m_SeaMin = map.Min;
            m_SeaFor = key;
        }

        /// <summary>The tile with data at a point, trying the longitude a turn east and west too; the longitude becomes the tile's.</summary>
        GeoTiff FindWrapped(ref double lon, double lat)
        {
            GeoTiff tile = Find(lon, lat);
            if (tile != null) return tile;
            for (int turn = -1; turn <= 1; turn += 2)
            {
                tile = Find(lon + 360.0 * turn, lat);
                if (tile != null)
                {
                    lon += 360.0 * turn;
                    return tile;
                }
            }

            return null;
        }

        public void FillTile(in MapDefinition map, TileKey key, float[] heights)
        {
            int step = 1 << key.Level;
            for (int j = 0; j < HeightTile.Size; j++)
            {
                int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    float2 xz = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = HeightAt(map, xz);
                }
            }
        }

        GeoTiff Find(double lon, double lat)
        {
            if (m_LastHit != null && m_LastHit.Covers(lon, lat))
            {
                return m_LastHit;
            }

            foreach (GeoTiff tile in m_Tiles)
            {
                if (tile.Covers(lon, lat))
                {
                    m_LastHit = tile;
                    return tile;
                }
            }

            return null;
        }

        public void Dispose()
        {
            foreach (GeoTiff tile in m_Tiles)
            {
                tile.Dispose();
            }

            m_Tiles.Clear();
            foreach (SeaFloorLayer layer in SeaBed?.Layers ?? (IReadOnlyList<SeaFloorLayer>)Array.Empty<SeaFloorLayer>())
            {
                (layer.Grid as IDisposable)?.Dispose();
            }
        }
    }

    /// <summary>
    /// Layer 0 and water for an imported map: real elevation with OpenStreetMap
    /// water carved into it. Both are computed together per tile and the water
    /// is kept for the matching water request.
    /// </summary>
    public sealed class ImportedTerrain : IHeightSource, IWaterSource
    {
        readonly IElevation m_Elevation;
        readonly WaterFeatures m_Water;
        TileKey m_LastKey = new TileKey(-1, 0, 0);
        readonly float[] m_LastWater = new float[HeightTile.Size * HeightTile.Size];

        TidalMask m_Tidal;
        readonly ISeaMask m_Sea;

        public ImportedTerrain(IElevation elevation, WaterFeatures water)
        {
            m_Elevation = elevation;
            m_Water = water;
            m_Sea = elevation as ISeaMask;
        }

        /// <summary>
        /// Works out, once for the whole map, which low land the sea reaches at
        /// high water. Call before writing tiles on a map with a tide.
        /// <paramref name="land"/> has it worked out already, where the water's levels came from it.
        /// </summary>
        public void PrepareTide(in MapDefinition map, WaterGround land = null)
        {
            m_Tidal = land?.Tidal ?? (map.Tide.SpringRange > 0f ? TidalMask.Build(m_Elevation, map) : null);
            if (m_Water != null)
            {
                m_Water.SeaLevel = map.SeaLevel;
                m_Water.TideRise = map.Tide.MaxRise;
            }
        }

        public void FillTile(in MapDefinition map, TileKey key, float[] heights)
        {
            int step = 1 << key.Level;
            float spacing = map.CellSize * step;
            float2 origin = map.Min + new float2(key.X, key.Z) * HeightTile.Size * spacing;
            MapDefinition m = map;

            float2 Position(int i, int j)
            {
                int gi = math.min(((key.X << HeightTile.Shift) + i) * step, m.SamplesX - 1);
                int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, m.SamplesZ - 1);
                return m.Min + new float2(gi, gj) * m.CellSize;
            }

            for (int j = 0; j < HeightTile.Size; j++)
            {
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    heights[(j << HeightTile.Shift) + i] = m_Elevation.HeightAt(map, Position(i, j));
                }
            }

            if (m_Water != null)
            {
                m_Water.FillTile(origin, spacing, HeightTile.Size, heights, m_LastWater, Position, map.CellSize);
            }
            else
            {
                Array.Fill(m_LastWater, float.NaN);
            }

            float high = map.SeaLevel + map.Tide.MaxRise;
            for (int j = 0; j < HeightTile.Size; j++)
            {
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int k = (j << HeightTile.Shift) + i;
                    if (!float.IsNaN(m_LastWater[k]) && m_LastWater[k] > high)
                    {
                        continue; // a river or lake above the reach of the sea
                    }

                    // Below mean sea level and the sea (not a polder or an inland
                    // depression, issue #528), or low land the sea floods at high
                    // water: this is the sea, at a level that follows the tide.
                    if ((heights[k] < map.SeaLevel && (m_Sea == null || m_Sea.IsSea(map, Position(i, j)))) ||
                        (m_Tidal != null && heights[k] < high && m_Tidal.Reaches(Position(i, j))))
                    {
                        m_LastWater[k] = map.SeaLevel;
                    }
                }
            }

            m_LastKey = key;
        }

        public void FillTile(TerrainMap map, TileKey key, float[] surface)
        {
            if (!m_LastKey.Equals(key))
            {
                FillTile(map.Definition, key, new float[surface.Length]);
            }

            Array.Copy(m_LastWater, surface, surface.Length);
        }

        public void Dispose()
        {
            (m_Elevation as IDisposable)?.Dispose();
        }
    }

    /// <summary>Turns real elevation data (and optionally OpenStreetMap water) into a map folder.</summary>
    public static class MapImporter
    {
        public const string CopernicusAttribution =
            "Elevation: Copernicus DEM GLO-30. Produced using Copernicus WorldDEM-30 " +
            "(c) DLR e.V. 2010-2014 and (c) Airbus Defence and Space GmbH 2014-2018 provided under " +
            "COPERNICUS by the European Union and ESA; all rights reserved.";

        /// <summary>
        /// Cuts a width x length metre rectangle centred on (latitude, longitude)
        /// out of the elevation files, carves in the water from an OSM file if
        /// one is given, and writes it as a map with every pyramid level.
        /// </summary>
        public static string Import(string elevationFolder, string outputFolder, string name,
            double latitude, double longitude, float width, float length, float cellSize = 8f,
            Action<float> progress = null, string osmWaterFile = null, string osmLandUseFile = null, float? tideRange = null,
            string osmBoundaryFile = null) =>
            Import(Directory.GetFiles(elevationFolder, "*.tif"), outputFolder, name, latitude, longitude, width, length,
                cellSize, progress, osmWaterFile, osmLandUseFile, tideRange, osmBoundaryFile);

        /// <summary>A coast this close to the map centre gives the map its tide; further inland there is none.</summary>
        public const double TideSearchKilometres = 150.0;

        /// <summary>
        /// The shipped tide table, or null. Call it on the main thread
        /// (Resources.Load); on a worker it logs and gives null rather than
        /// throwing (issue #529).
        /// </summary>
        public static TideTable ShippedTides()
        {
            try
            {
                return TideTable.Shipped;
            }
            catch (UnityEngine.UnityException e)
            {
                UnityEngine.Debug.LogWarning($"OpenSquare: the tide table can only be loaded on the main thread ({e.Message}); no tide");
                return null;
            }
        }

        /// <summary>
        /// The same, from a list of elevation files. <paramref name="tides"/>
        /// is the tide table to read (null: the shipped one, which only the
        /// main thread can load; a worker is given it, see <see cref="RealMapBuilder.Tides"/>).
        /// Cancelling stops it between tiles (issue #526).
        /// </summary>
        public static string Import(IEnumerable<string> elevationFiles, string outputFolder, string name,
            double latitude, double longitude, float width, float length, float cellSize = 8f,
            Action<float> progress = null, string osmWaterFile = null, string osmLandUseFile = null, float? tideRange = null,
            string osmBoundaryFile = null, SurveyedGeology lithology = null, TideTable tides = null, CancellationToken cancel = default,
            SeaFloorRequest seaFloor = null)
        {
            cancel.ThrowIfCancellationRequested();
            if (progress != null || cancel.CanBeCanceled)
            {
                Action<float> report = progress;
                progress = p =>
                {
                    cancel.ThrowIfCancellationRequested();
                    report?.Invoke(p);
                };
            }

            MapDefinition definition = MapDefinition.Create(width, length, cellSize);
            definition.CentreLatitude = latitude;
            definition.CentreLongitude = longitude;
            string tideCredit = null;
            TideTable table = tideRange.HasValue ? null : tides ?? ShippedTides();
            if (tideRange.HasValue)
            {
                definition.Tide = Tide.WithRange(tideRange.Value);
            }
            else if (table != null &&
                     table.TryGet(latitude, longitude, TideSearchKilometres, out Tide tide, out double km))
            {
                definition.Tide = tide;
                tideCredit = TideTable.Attribution;
                UnityEngine.Debug.Log($"OpenSquare: tide from the coast {km:0} km away, spring range about {tide.TypicalSpringRange:0.0} m");
            }

            var elevation = new GeoElevationSource(elevationFiles);
            if (!elevation.Covers(definition))
            {
                UnityEngine.Debug.LogWarning($"OpenSquare: the elevation files do not cover all of '{name}'; the gaps become sea.");
            }

            WaterFeatures water = null;
            WaterGround land = null;
            bool coarse = false;
            foreach (GeoTiff tile in elevation.Tiles) coarse |= ElevationTiles.IsCoarseFile(tile.Path);
            string attribution = CopernicusAttribution + (coarse ? " " + ElevationTiles.CoarseAttribution : "") + (tideCredit != null ? " " + tideCredit : "");
            if (seaFloor != null)
            {
                attribution += " " + AttachSeaFloor(elevation, definition, seaFloor);
            }

            // The map's climate, at the height of its land before the water is cut in. In a dry one the rivers and lakes that
            // come and go with the rain are dry (issue #1819), so it is worked out once, for them and for climate.json.
            Sky.Climate climate = Sky.ClimateCatalog.ForPlace(latitude, longitude, out string climateSource,
                MapStorage.MeanLandHeight(new TerrainMap(definition, elevation) { MaxCachedTiles = 1 }));
            bool dryLand = osmWaterFile != null && Sky.RiverRegime.IsDry(climate);
            if (osmWaterFile != null)
            {
                water = WaterFeatures.LoadOsm(osmWaterFile, definition, dryLand);
                MapStorage.WriteWaterOutlines(outputFolder, water, definition); // as mapped, before the levels change them
                land = new WaterGround(elevation, definition);
                water.ComputeLevels(land, definition);
                attribution += " " + WaterFeatures.Attribution;
                UnityEngine.Debug.Log($"OpenSquare: {water.Lines.Count} rivers and streams, {water.Areas.Count} lakes and other water areas");
            }

            using var terrain = new ImportedTerrain(elevation, water);
            terrain.PrepareTide(definition, land);
            MapStorage.WriteTiles(outputFolder, name, definition, terrain, attribution, progress, terrain, (climate, climateSource));
            cancel.ThrowIfCancellationRequested();
            if (water != null)
            {
                MapStorage.WriteWaterLines(outputFolder, water.Lines);
                WaterPonds.Write(Path.Combine(outputFolder, MapStorage.WaterFolder), water.Ponds());   // drawn to their outline (#1117)
                WaterPonds.Write(Path.Combine(outputFolder, MapStorage.WaterFolder), water.Lakes(), WaterPonds.LakesFileName);   // still water over the rivers' lines (#1814)
                MapStorage.WriteRiverMeans(outputFolder, water.Lines);   // the tagged mean flows (#581)
                WriteDams(osmWaterFile, outputFolder, definition, land);
            }

            cancel.ThrowIfCancellationRequested();
            LandUseFeatures hints = null;
            if (osmLandUseFile != null)
            {
                // The first land-use plan, from what the land is used for today.
                var landUse = LandUseFeatures.LoadOsm(osmLandUseFile, definition);
                UnityEngine.Debug.Log($"OpenSquare: {landUse.AreaCount} land-use areas");
                using var plan = new Layers.CategoryLayer(Layers.LandUsePlan.LayerName, definition, Layers.LandUsePlan.CellFactor, landUse);
                MapStorage.WriteCategoryLayer(outputFolder, plan, LandUseFeatures.Attribution);

                // Protected areas from the same file (issue #118): nature, heritage, flood zones; only tiles with any are written.
                var protectedAreas = LandUseFeatures.LoadProtectedAreas(osmLandUseFile, definition);
                UnityEngine.Debug.Log($"OpenSquare: {protectedAreas.AreaCount} protected areas");
                if (protectedAreas.AreaCount > 0)
                {
                    using var protection = new Layers.CategoryLayer(Layers.ProtectedAreaRules.LayerName, definition, Layers.ProtectedAreaRules.CellFactor, protectedAreas);
                    MapStorage.WriteCategoryLayer(outputFolder, protection, LandUseFeatures.ProtectedAttribution, skipEmpty: true);
                }

                // What covers the land, from the same file (issue #956): woods, heath, marsh, rock, drawn by WoodsPresenter.
                var cover = LandUseFeatures.LoadCover(osmLandUseFile, definition);
                if (dryLand) cover.AddDryBeds(water, definition);
                if (cover.AreaCount > 0)
                {
                    using var coverLayer = new Layers.CategoryLayer(LandCover.LayerName, definition, Layers.LandUsePlan.CellFactor, cover);
                    MapStorage.WriteCategoryLayer(outputFolder, coverLayer, LandUseFeatures.Attribution, skipEmpty: true);
                }

                // Geology hints from the same file: wetlands, dunes, quarries.
                hints = LandUseFeatures.LoadGeologyHints(osmLandUseFile, definition);
                UnityEngine.Debug.Log($"OpenSquare: {hints.AreaCount} geology hints");
            }

            bool surveyed = lithology != null && lithology.Areas.Count > 0;
            if (hints != null || surveyed)
            {
                // A geological survey's map underneath (issue #131), OpenStreetMap's hints over it. The rest is invented in the game.
                if (surveyed) UnityEngine.Debug.Log($"OpenSquare: {lithology.Areas.Count} geological map units");
                var geologySource = LandUseFeatures.GeologyLayer(surveyed ? lithology.Areas : null, hints, definition);
                var credits = new List<string>();
                if (surveyed) credits.AddRange(lithology.Attributions);
                if (hints != null) credits.Add(LandUseFeatures.GeologyAttribution);
                using var geology = new Layers.CategoryLayer(Layers.GeologyLayer.LayerName, definition, Layers.GeologyLayer.CellFactor, geologySource);
                MapStorage.WriteCategoryLayer(outputFolder, geology, string.Join(" ", credits));
            }

            if (osmBoundaryFile != null)
            {
                // The municipality the players govern, and its neighbours, from OpenStreetMap's administrative boundaries.
                Territory.TerritorySet territory = ReadBoundaries(osmBoundaryFile, definition);
                if (territory != null)
                {
                    UnityEngine.Debug.Log($"OpenSquare: municipality {territory.GovernedMunicipality.Name} (admin_level {territory.AdminLevel}), {territory.Count - 1} neighbours");
                    MapStorage.WriteTerritory(outputFolder, definition, territory);
                }
                else
                {
                    UnityEngine.Debug.LogWarning("OpenSquare: no municipal boundaries found; the whole map is governed.");
                }
            }

            return outputFolder;
        }

        /// <summary>
        /// Gives the elevation the real sea floor from the grids found
        /// (issue #1266), or leaves it flat when there are none, saying so in
        /// the log. Returns the attribution for the map: each source used, or
        /// the note that the floor is flat and why.
        /// </summary>
        public static string AttachSeaFloor(GeoElevationSource elevation, in MapDefinition definition, SeaFloorRequest seaFloor)
        {
            var layers = new List<SeaFloorLayer>();
            var credits = new List<string>();
            string problem = seaFloor.Problem;
            foreach ((SeaFloorService service, string path) in seaFloor.Files)
            {
                try
                {
                    layers.Add(new SeaFloorLayer(new TiffDepthGrid(path), service.CellMetres, service.ChartDatum, service.Name));
                    credits.Add(service.Attribution);
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    UnityEngine.Debug.LogWarning($"OpenSquare: cannot read the sea floor from {service.Name} ({e.Message})");
                    problem ??= $"{service.Name} unreadable";
                }
            }

            if (layers.Count == 0)
            {
                UnityEngine.Debug.LogWarning($"OpenSquare: no sea-floor data ({problem ?? "none found"}); the sea floor is flat, {-elevation.SeaFloor:0} m deep");
                return SeaFloorServices.FlatAttribution(problem);
            }

            elevation.SeaBed = new SeaFloorModel(layers, definition.Tide.MaxRise, elevation.SeaFloor);
            var names = new List<string>();
            foreach (SeaFloorLayer layer in layers) names.Add(layer.Name);
            UnityEngine.Debug.Log($"OpenSquare: sea floor from {string.Join(", then ", names)}" +
                                  (problem != null ? $" ({problem})" : ""));
            return string.Join(" ", credits);
        }

        /// <summary>
        /// The real dams in the water's Overpass answer joined to the water
        /// they hold back, at its level as the water was carved (issue #400),
        /// kept with the map (<see cref="OsmDams.FileName"/>); the game makes
        /// working dams of them. Dams with no water behind them are logged and
        /// left as they are.
        /// </summary>
        static void WriteDams(string osmWaterFile, string outputFolder, MapDefinition definition, WaterGround land)
        {
            OsmDams dams;
            using (FileStream stream = File.OpenRead(osmWaterFile))
            {
                dams = OsmDams.Read(stream, definition.CentreLatitude, definition.CentreLongitude);
            }

            dams.ComputeLevels(land.At, definition.CellSize, definition.SeaLevel, land.Reached, definition.HalfWidth, definition.HalfLength);
            var log = new List<string>();
            List<MapDamSite> sites = dams.Join(log);
            foreach (string line in log) UnityEngine.Debug.Log("OpenSquare: " + line);
            UnityEngine.Debug.Log($"OpenSquare: {sites.Count} of {dams.Dams.Count} dams, weirs and dykes hold back water");
            OsmDams.Write(outputFolder, sites);
        }

        /// <summary>The municipalities in an Overpass answer (<see cref="Territory.AdminBoundaries.OverpassQuery"/>) for a map, or null when it has none.</summary>
        public static Territory.TerritorySet ReadBoundaries(string osmBoundaryFile, MapDefinition definition)
        {
            using FileStream stream = File.OpenRead(osmBoundaryFile);
            return Territory.AdminBoundaries.FromOsm(stream, (lon, lat) =>
            {
                double z = (lat - definition.CentreLatitude) * GeoElevationSource.MetresPerDegree;
                double x = (lon - definition.CentreLongitude) * GeoElevationSource.MetresPerDegree * Math.Cos(lat * Math.PI / 180.0);
                return new Territory.BoundaryPoint(x, z);
            }, definition.HalfWidth, definition.HalfLength);
        }
    }

    /// <summary>
    /// Which low land is connected to the sea, on a coarse grid over the whole
    /// map: a flood fill from every point below sea level through ground lower
    /// than high water. Hollows behind dykes and inland depressions stay dry
    /// (with an <see cref="ISeaMask"/>, only the sea starts the flood, not
    /// all ground below sea level).
    /// </summary>
    public sealed class TidalMask
    {
        const float Spacing = 32f;
        readonly MapDefinition m_Map;
        readonly int m_Width, m_Height;
        readonly bool[] m_Reached;

        TidalMask(MapDefinition map, int width, int height, bool[] reached)
        {
            m_Map = map;
            m_Width = width;
            m_Height = height;
            m_Reached = reached;
        }

        public static TidalMask Build(IElevation elevation, in MapDefinition map)
        {
            int w = (int)math.ceil(map.Width / Spacing) + 1, h = (int)math.ceil(map.Length / Spacing) + 1;
            var ground = new float[w * h];
            var seed = new bool[w * h];
            var sea = elevation as ISeaMask;
            for (int j = 0; j < h; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    float2 p = map.Clamp(map.Min + new float2(i, j) * Spacing);
                    float g = elevation.HeightAt(map, p);
                    ground[j * w + i] = g;
                    // Only the sea starts the flood: a polder or an inland depression below sea level does not (issue #528).
                    seed[j * w + i] = g < map.SeaLevel && (sea == null || sea.IsSea(map, p));
                }
            }

            float high = map.SeaLevel + map.Tide.MaxRise;
            var reached = new bool[w * h];
            var queue = new Queue<int>();
            for (int k = 0; k < ground.Length; k++)
            {
                if (seed[k]) { reached[k] = true; queue.Enqueue(k); }
            }

            while (queue.Count > 0)
            {
                int k = queue.Dequeue();
                int i = k % w, j = k / w;
                for (int d = 0; d < 4; d++)
                {
                    int ni = i + (d == 0 ? 1 : d == 1 ? -1 : 0), nj = j + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (ni < 0 || nj < 0 || ni >= w || nj >= h) continue;
                    int n = nj * w + ni;
                    if (reached[n] || ground[n] >= high) continue;
                    reached[n] = true;
                    queue.Enqueue(n);
                }
            }

            return new TidalMask(map, w, h, reached);
        }

        /// <summary>Whether the sea reaches this point at high water (nearest coarse cell, or any of its neighbours).</summary>
        public bool Reaches(float2 xz)
        {
            float2 g = (xz - m_Map.Min) / Spacing;
            int i0 = (int)math.floor(g.x), j0 = (int)math.floor(g.y);
            for (int j = j0; j <= j0 + 1; j++)
                for (int i = i0; i <= i0 + 1; i++)
                    if (i >= 0 && j >= 0 && i < m_Width && j < m_Height && m_Reached[j * m_Width + i]) return true;
            return false;
        }
    }
}
