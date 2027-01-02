using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Unity.Mathematics;
using OpenSquare.Core.Terrain.Layers;
using UnityEngine;
using GeologyUnit = OpenSquare.Core.Geology.GeologyUnit;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// How a map is kept on disk. A map is a folder:
    ///
    ///   map.json                  definition and where layer 0 comes from
    ///   layer0/L{level}/{x}_{z}.bin   (file maps only) one tile of 256x256 16-bit
    ///                             heights, deflate-compressed, for every level of the pyramid
    ///
    /// Invented maps store only their generator settings, since layer 0 can be
    /// regenerated exactly. Layer 1 belongs to a save game, not to the map, and
    /// is written with <see cref="WriteLayer1"/>.
    /// </summary>
    public static class MapStorage
    {
        public const string MapFileName = "map.json";
        public const string WaterFolder = "water";
        public const string LayersFolder = "layers";

        [Serializable]
        class LayerFile
        {
            public int Version = FormatVersion;
            /// <summary>Signed power of two: negative for cells finer than the terrain's (see LayerGrid).</summary>
            public int CellFactor;
            /// <summary>What a missing tile holds (issue #107; 0 in older maps).</summary>
            public int Background;
            public string Attribution;
        }

        /// <summary>
        /// Writes every tile of every level of a category layer from its source.
        /// With <paramref name="skipEmpty"/>, tiles that are all 0 are left out
        /// (a missing tile file reads as 0). A sparse layer (a fine one, say)
        /// writes only its tiles with content that are not all its background,
        /// and a missing tile reads as that background.
        /// </summary>
        public static void WriteCategoryLayer(string folder, CategoryLayer layer, string attribution = null, bool skipEmpty = false)
        {
            string root = Path.Combine(folder, LayersFolder, layer.Name);
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "layer.json"),
                JsonUtility.ToJson(new LayerFile { CellFactor = layer.CellFactor, Background = layer.Background, Attribution = attribution }, prettyPrint: true));
            for (int level = 0; level < layer.LevelCount; level++)
            {
                string levelFolder = Path.Combine(root, "L" + level);
                Directory.CreateDirectory(levelFolder);
                if (layer.IsSparse)
                {
                    byte background = layer.Background;
                    foreach (int2 tile in layer.TilesWithContent(level))
                    {
                        byte[] cells = layer.GetTile(level, tile.x, tile.y);
                        if (Array.TrueForAll(cells, c => c == background)) continue;
                        WriteCategoryTile(Path.Combine(levelFolder, $"{tile.x}_{tile.y}.bin"), cells);
                    }

                    continue;
                }

                for (int tz = 0; tz < layer.TilesZ(level); tz++)
                {
                    for (int tx = 0; tx < layer.TilesX(level); tx++)
                    {
                        byte[] cells = layer.GetTile(level, tx, tz);
                        if (skipEmpty && Array.TrueForAll(cells, c => c == 0)) continue;
                        WriteCategoryTile(Path.Combine(levelFolder, $"{tx}_{tz}.bin"), cells);
                    }
                }
            }
        }

        static void WriteCategoryTile(string path, byte[] cells)
        {
            using FileStream stream = File.Create(path);
            using var deflate = new DeflateStream(stream, System.IO.Compression.CompressionLevel.Optimal);
            deflate.Write(cells, 0, cells.Length);
        }

        static void LoadCategoryLayers(string folder, TerrainMap map)
        {
            string root = Path.Combine(folder, LayersFolder);
            if (!Directory.Exists(root)) return;
            foreach (string dir in Directory.GetDirectories(root))
            {
                string json = Path.Combine(dir, "layer.json");
                if (!File.Exists(json)) continue;
                LayerFile file = JsonUtility.FromJson<LayerFile>(File.ReadAllText(json));
                string name = Path.GetFileName(dir);
                ICategorySource source = new TileFileCategorySource(dir, (byte)file.Background);
                if (name == GeologyLayer.LayerName)
                {
                    // Imported geology is only hints; the generator fills the rest.
                    source = new FallbackCategorySource(source, new GeneratedGeologySource(map.GeologyGenerator));
                }

                map.AddLayer(new CategoryLayer(name, map.Definition, file.CellFactor, source));
            }
        }

        /// <summary>Writes a layer's scenario or game changes (only the changed tiles) into a save stream.</summary>
        public static void WriteLayerChanges(CategoryLayer layer, BinaryWriter writer)
        {
            var tiles = new List<KeyValuePair<int2, byte[]>>(layer.Overrides);
            tiles.Sort((a, b) => a.Key.y != b.Key.y ? a.Key.y.CompareTo(b.Key.y) : a.Key.x.CompareTo(b.Key.x));
            writer.Write(layer.Name);
            writer.Write(tiles.Count);
            foreach (KeyValuePair<int2, byte[]> tile in tiles)
            {
                writer.Write(tile.Key.x);
                writer.Write(tile.Key.y);
                writer.Write(tile.Value);
            }
        }

        public static void ReadLayerChanges(TerrainMap map, BinaryReader reader)
        {
            CategoryLayer layer = map.Layer(reader.ReadString()) ?? throw new InvalidDataException("The save refers to a layer this map does not have.");
            // Each tile is its key and its cells: a count the bytes cannot hold is refused before any is read (#444).
            int count = Saving.BoundedRead.Count(reader, 8 + CategoryLayer.Size * CategoryLayer.Size, what: "a layer's changed tiles");
            for (int t = 0; t < count; t++)
            {
                var key = new int2(reader.ReadInt32(), reader.ReadInt32());
                layer.SetOverrideTile(key, reader.ReadBytes(CategoryLayer.Size * CategoryLayer.Size));
            }
        }
        const string WaterLinesFile = "lines.bin";
        const uint WaterLinesMagic = 0x4C57534F; // "OSWL"

        /// <summary>Saves rivers, canals and streams as lines, for drawing at their true width.</summary>
        public static void WriteWaterLines(string folder, IReadOnlyList<Import.WaterLine> lines)
        {
            string dir = Path.Combine(folder, WaterFolder);
            Directory.CreateDirectory(dir);
            using var writer = new BinaryWriter(new DeflateStream(File.Create(Path.Combine(dir, WaterLinesFile)), System.IO.Compression.CompressionLevel.Optimal));
            writer.Write(WaterLinesMagic);
            writer.Write(FormatVersion);
            writer.Write(lines.Count);
            foreach (Import.WaterLine line in lines)
            {
                writer.Write(line.Kind ?? "");
                writer.Write(line.Width);
                writer.Write(line.Depth);
                writer.Write(line.Points.Length);
                for (int i = 0; i < line.Points.Length; i++)
                {
                    writer.Write(line.Points[i].x);
                    writer.Write(line.Points[i].y);
                    writer.Write(line.Surface[i]);
                }
            }
        }

        /// <summary>The map's real mean flows of rivers (issue #581), beside the lines: written by the importer from the tags, editable by hand.</summary>
        public const string RiverMeansFile = "river-means.json";

        [Serializable]
        class RiverMeansData
        {
            public int Version = 1;
            public string Attribution;
            public RiverMeanEntry[] Rivers;
        }

        [Serializable]
        class RiverMeanEntry
        {
            public string Name;

            /// <summary>A point on the river's line, map metres east and north.</summary>
            public float X, Z;

            /// <summary>Its mean flow, m³/s.</summary>
            public double MeanM3s;
        }

        /// <summary>
        /// Writes the mean flows and names tagged on the map's rivers (a point
        /// on each: its line's middle) to <c>water/river-means.json</c>; a
        /// named river without a mean gets 0, which names it only (issue
        /// #581). Nothing when no line has either.
        /// </summary>
        public static void WriteRiverMeans(string folder, IReadOnlyList<Import.WaterLine> lines)
        {
            var entries = new List<RiverMeanEntry>();
            foreach (Import.WaterLine line in lines)
            {
                bool hasMean = !double.IsNaN(line.MeanFlowM3s) && line.MeanFlowM3s > 0d;
                if (line.Points == null || line.Points.Length < 2 || (!hasMean && string.IsNullOrEmpty(line.Name))) continue;
                float2 mid = line.Points[line.Points.Length / 2];
                entries.Add(new RiverMeanEntry { Name = line.Name ?? string.Empty, X = mid.x, Z = mid.y, MeanM3s = hasMean ? line.MeanFlowM3s : 0d });
            }

            if (entries.Count == 0) return;
            string dir = Path.Combine(folder, WaterFolder);
            Directory.CreateDirectory(dir);
            var data = new RiverMeansData { Attribution = "Names and mean flows: (c) OpenStreetMap contributors, ODbL 1.0.", Rivers = entries.ToArray() };
            File.WriteAllText(Path.Combine(dir, RiverMeansFile), JsonUtility.ToJson(data, prettyPrint: true));
        }

        /// <summary>The map's real mean flows and names of rivers, in the file's order (a name without a mean as NaN); empty without the file. A damaged file is reported and read as none.</summary>
        public static List<RiverMeanFlow> ReadRiverMeans(string folder)
        {
            var means = new List<RiverMeanFlow>();
            string path = folder == null ? null : Path.Combine(folder, WaterFolder, RiverMeansFile);
            if (path == null || !File.Exists(path)) return means;
            RiverMeansData data;
            try
            {
                data = JsonUtility.FromJson<RiverMeansData>(File.ReadAllText(path));
            }
            catch (ArgumentException e)
            {
                Debug.LogWarning($"{path} could not be read ({e.Message}); the rivers' flows are estimated instead.");
                return means;
            }

            if (data?.Rivers == null) return means;
            foreach (RiverMeanEntry e in data.Rivers)
            {
                if (e == null || float.IsNaN(e.X) || float.IsNaN(e.Z)) continue;
                bool hasMean = e.MeanM3s > 0d && !double.IsInfinity(e.MeanM3s);
                if (!hasMean && string.IsNullOrEmpty(e.Name)) continue;
                means.Add(new RiverMeanFlow(e.X, e.Z, hasMean ? e.MeanM3s : double.NaN, string.IsNullOrEmpty(e.Name) ? null : e.Name));
            }

            return means;
        }

        public static List<Import.WaterLine> ReadWaterLines(string folder)
        {
            var lines = new List<Import.WaterLine>();
            string path = Path.Combine(folder, WaterFolder, WaterLinesFile);
            if (!File.Exists(path))
            {
                return lines;
            }

            using var reader = new BinaryReader(new DeflateStream(File.OpenRead(path), CompressionMode.Decompress));
            if (reader.ReadUInt32() != WaterLinesMagic || reader.ReadInt32() > FormatVersion)
            {
                throw new InvalidDataException($"{path} is not a water lines file this version can read.");
            }

            int count = reader.ReadInt32();
            for (int l = 0; l < count; l++)
            {
                var line = new Import.WaterLine { Kind = reader.ReadString(), Width = reader.ReadSingle(), Depth = reader.ReadSingle() };
                int n = reader.ReadInt32();
                line.Points = new float2[n];
                line.Surface = new float[n];
                float2 min = new float2(float.MaxValue), max = new float2(float.MinValue);
                for (int i = 0; i < n; i++)
                {
                    line.Points[i] = new float2(reader.ReadSingle(), reader.ReadSingle());
                    line.Surface[i] = reader.ReadSingle();
                    min = math.min(min, line.Points[i]);
                    max = math.max(max, line.Points[i]);
                }

                line.Bounds = new float4(min - line.Width, max + line.Width);
                lines.Add(line);
            }

            return lines;
        }
        const int FormatVersion = 1;

        /// <summary>
        /// The <c>map.json</c> version of an invented map with a layout (issue
        /// #892): a game from before layouts refuses it rather than making
        /// other ground from it. Every other map stays at version 1.
        /// </summary>
        const int LayoutMapVersion = 2;

        /// <summary>
        /// The <c>map.json</c> version of an invented map made by a newer generator or with the New game page's
        /// terrain choices (issues #958, #959, #960: <see cref="ProceduralSettings.Shape"/> from 1, a base
        /// elevation, a coast or a river width chosen): a game from before refuses it rather than making other ground
        /// from it.
        /// </summary>
        const int ShapedMapVersion = 3;

        /// <summary>
        /// The <c>map.json</c> version of an invented map whose ground or plan a game of version 3 would make
        /// otherwise (issues #956, #958, #960): <see cref="ProceduralSettings.Shape"/> 3 (a map laid out by side worn by
        /// water, the geology reckoned from the base elevation) or nature reserves.
        /// </summary>
        const int WornMapVersion = 4;

        /// <summary>
        /// The <c>map.json</c> version of an invented map with landforms (issue #961): the block "Landforms" keeps the
        /// shapes of its climate and rock (<see cref="LandformSet"/>), and a game from before would make other ground.
        /// </summary>
        const int LandformMapVersion = 5;

        /// <summary>
        /// The <c>map.json</c> version of an invented map from generator 4 on (<see cref="ProceduralSettings.Shape"/>, issue
        /// #1822), with or without landforms: a game that reads version 5 (0.1.0-rc.1) would make the ground of generator 3
        /// from it. Any map with natural hazards other than the usual (issue #1819) has it too: that game would play the usual
        /// ones without a word. The newest version this game reads.
        /// </summary>
        const int WanderingMapVersion = 6;
        const uint Layer1Magic = 0x314C534F; // "OSL1"

        [Serializable]
        class MapFile
        {
            public int Version = FormatVersion;
            public string Name;
            public MapDefinition Definition;

            /// <summary>"procedural", "flat" or "tiles".</summary>
            public string Source;
            public ProceduralSettings Procedural;

            /// <summary>The landforms an invented map was made with (issue #961); empty or left out for none.</summary>
            public LandformSet Landforms;
            public float FlatHeight;

            /// <summary>Free text: where the elevation data came from, its licence and attribution.</summary>
            public string Attribution;

            /// <summary>IANA time zone of the place ("Europe/Lisbon"); empty in older maps, which use their place's.</summary>
            public string TimeZone;

            /// <summary>The station climate a generated map was made with ("Porto"); empty for the default.</summary>
            public string Climate;

            /// <summary>The natural hazards chosen for an invented map ("earthquakes", issue #1819); empty for the usual ones, as in older maps.</summary>
            public string Hazards;

            /// <summary>
            /// "default" for invented maps, which get TerritorySet.Default;
            /// empty for real maps (their boundaries are in territory.json and
            /// the territory layer) and for maps made before boundaries, governed everywhere.
            /// </summary>
            public string Territory;

            /// <summary>
            /// A real place's layers as built (issue #1222), as
            /// <see cref="Import.RealMapLayers"/> names them ("water,landuse,..."
            /// or "none"); empty in maps built before, and in every other map.
            /// A new game reuses a built map only for the same place and layers.
            /// </summary>
            public string Layers;

            /// <summary>
            /// What a real place was built with, as a hash (<see cref="Import.BuiltData"/>, issue #1819): its climate, water,
            /// coastlines, category layers, municipalities, dams and plots, as far as a running game reads them from the
            /// folder. Not in it: the ground, buildings, streets and transport routes (a game's host brings those in, as
            /// commands). Empty in maps built before, and in every other map. Two players' maps of one place are the same
            /// only when this is: OpenStreetMap changes from one day to the next.
            /// </summary>
            public string Data;
        }

        /// <summary>
        /// Records in a just-built real map's <c>map.json</c> the layers it was
        /// built with (issue #1222), and the hash of the data it was built from (issue #1819). Called on the staging
        /// folder when all else is written, before the build is moved into place.
        /// </summary>
        public static void RecordLayers(string folder, string layers)
        {
            string path = Path.Combine(folder, MapFileName);
            MapFile file = JsonUtility.FromJson<MapFile>(File.ReadAllText(path));
            if (file == null) return;
            file.Layers = layers;
            file.Data = HashData(folder);
            WriteMapFile(folder, file);
        }

        const string WaterOutlinesFile = "outlines.txt";

        /// <summary>
        /// Keeps the hash of the water's surfaces and coastlines as OpenStreetMap draws them, for <see cref="RecordLayers"/>:
        /// the folder has them only as heights and wet samples, which come from sums over the elevation.
        /// </summary>
        public static void WriteWaterOutlines(string folder, Import.WaterFeatures water, in MapDefinition map)
        {
            var data = new Import.BuiltData();
            water.AddOutlines(data, map);
            string dir = Path.Combine(folder, WaterFolder);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, WaterOutlinesFile), data.ToString());
        }

        /// <summary>The hash of what a map folder was built from (<see cref="Import.BuiltData"/>).</summary>
        static string HashData(string folder)
        {
            var data = new Import.BuiltData();
            string climate = Path.Combine(folder, Sky.ClimateFile.FileName);
            data.Add(File.Exists(climate) ? File.ReadAllText(climate) : null);
            foreach (Import.WaterLine line in ReadWaterLines(folder))
            {
                data.Add(line.Kind);
                data.Add(line.Width);
                data.Add(line.Depth);
                data.Add(line.Points.Length);
                foreach (float2 p in line.Points)
                {
                    data.Add(p.x);
                    data.Add(p.y);
                }
            }

            data.Add(WaterPonds.Read(Path.Combine(folder, WaterFolder)));
            data.Add(WaterPonds.Read(Path.Combine(folder, WaterFolder), WaterPonds.LakesFileName));
            string outlines = Path.Combine(folder, WaterFolder, WaterOutlinesFile);
            data.Add(File.Exists(outlines) ? File.ReadAllText(outlines) : null);
            List<RiverMeanFlow> means = ReadRiverMeans(folder);
            data.Add(means.Count);
            foreach (RiverMeanFlow mean in means) data.AddRiverMean(mean.Name, mean.X, mean.Z, mean.M3s);
            data.Add(Import.OsmDams.Load(folder));
            data.Add(Import.RealPlots.Load(folder));

            Territory.TerritorySet territory = ReadTerritory(folder);
            data.Add(territory?.Country);
            if (territory != null)
            {
                foreach (Territory.Municipality m in territory.All) // by number
                {
                    data.Add((int)m.Number);
                    data.Add(m.Name);
                    data.Add(m.OsmId);
                    data.Add(m.AdminLevel);
                    data.Add(Setup.DrivingSidesText.Write(m.Sides));
                }
            }

            string layers = Path.Combine(folder, LayersFolder);
            string[] names = Directory.Exists(layers) ? Directory.GetDirectories(layers) : Array.Empty<string>();
            Array.Sort(names, StringComparer.Ordinal);
            foreach (string dir in names)
            {
                string json = Path.Combine(dir, "layer.json");
                if (!File.Exists(json)) continue;
                LayerFile layer = JsonUtility.FromJson<LayerFile>(File.ReadAllText(json));
                using var source = new TileFileCategorySource(dir, (byte)layer.Background);
                data.AddLayer(Path.GetFileName(dir), layer.CellFactor, source.Background, Tiles(source));
            }

            return data.ToString();

            static IEnumerable<(int, int, byte[])> Tiles(TileFileCategorySource source)
            {
                foreach (int2 tile in source.ContentTiles(null, 0))
                {
                    var cells = new byte[CategoryLayer.Size * CategoryLayer.Size];
                    source.FillTile(null, new TileKey(0, tile.x, tile.y), cells);
                    yield return (tile.x, tile.y, cells);
                }
            }
        }

        public const string TerritoryFileName = "territory.json";
        const string DefaultTerritory = "default";
        const string WholeTerritory = "whole";

        [Serializable]
        class TerritoryFile
        {
            public int Version = FormatVersion;
            public string Country;
            public int AdminLevel;
            public string Attribution;
            public MunicipalityEntry[] Municipalities;

            /// <summary>"default" or "whole" for a map whose municipalities the game works out itself, here only for their sides (#1729); empty for a real map's.</summary>
            public string Kind;
        }

        [Serializable]
        class MunicipalityEntry
        {
            public int Number;
            public string Name;
            public long OsmId;
            public int AdminLevel;

            /// <summary>The sides of the road and track in it (#1729, <see cref="Setup.DrivingSidesText"/>); empty for the map's.</summary>
            public string Sides;
        }

        /// <summary>
        /// Writes a real map's municipalities: the territory layer's tiles,
        /// filled from their outlines, and their names and numbers in territory.json.
        /// </summary>
        public static void WriteTerritory(string folder, in MapDefinition definition, Territory.TerritorySet territory)
        {
            using (var layer = new CategoryLayer(Territory.TerritorySet.LayerName, definition, Territory.TerritorySet.CellFactor, new TerritorySource(territory)))
            {
                WriteCategoryLayer(folder, layer, territory.Attribution);
            }

            WriteTerritoryNames(folder, territory);
        }

        /// <summary>Writes territory.json alone, for a map whose layer is written already or needs no writing.</summary>
        static void WriteTerritoryNames(string folder, Territory.TerritorySet territory)
        {
            var file = new TerritoryFile
            {
                Country = territory.Country, AdminLevel = territory.AdminLevel, Attribution = territory.Attribution,
                Municipalities = new MunicipalityEntry[territory.Count],
                Kind = territory.Kind == Territory.TerritoryKind.Imported ? null : territory.Kind == Territory.TerritoryKind.Default ? DefaultTerritory : WholeTerritory,
            };
            int i = 0;
            foreach (Territory.Municipality m in territory.All)
            {
                file.Municipalities[i++] = new MunicipalityEntry { Number = m.Number, Name = m.Name, OsmId = m.OsmId, AdminLevel = m.AdminLevel, Sides = Setup.DrivingSidesText.Write(m.Sides) };
            }

            File.WriteAllText(Path.Combine(folder, TerritoryFileName), JsonUtility.ToJson(file, prettyPrint: true));
        }

        /// <summary>
        /// A map folder's municipalities from territory.json (names only: where they are is the layer); null when it has none.
        /// Those of an invented map, there for the sides they ask for (#1729), need <paramref name="definition"/>.
        /// </summary>
        public static Territory.TerritorySet ReadTerritory(string folder, MapDefinition? definition = null)
        {
            string path = folder != null ? Path.Combine(folder, TerritoryFileName) : null;
            if (path == null || !File.Exists(path)) return null;
            TerritoryFile file = JsonUtility.FromJson<TerritoryFile>(File.ReadAllText(path));
            if (file == null || file.Version > FormatVersion || file.Municipalities == null) return null;
            if (!string.IsNullOrEmpty(file.Kind))
            {
                Territory.TerritorySet made = file.Kind == WholeTerritory ? Territory.TerritorySet.Whole()
                    : file.Kind == DefaultTerritory && definition is MapDefinition d ? Territory.TerritorySet.Default(d.Width, d.Length) : null;
                foreach (MunicipalityEntry e in file.Municipalities)
                {
                    if (e.Number < 1 || e.Number > Territory.TerritorySet.LastNeighbour || !(made?.Find((byte)e.Number) is Territory.Municipality m)) continue;
                    m.Sides = m.MapSides = Setup.DrivingSidesText.Read(e.Sides);
                }

                return made;
            }

            var set = new Territory.TerritorySet
            {
                Kind = Territory.TerritoryKind.Imported, Country = file.Country ?? string.Empty, AdminLevel = file.AdminLevel, Attribution = file.Attribution,
            };
            foreach (MunicipalityEntry e in file.Municipalities)
            {
                if (e.Number < 1 || e.Number > Territory.TerritorySet.LastNeighbour) continue;
                Setup.DrivingSides sides = Setup.DrivingSidesText.Read(e.Sides);
                set.Add(new Territory.Municipality { Number = (byte)e.Number, Name = e.Name ?? string.Empty, OsmId = e.OsmId, AdminLevel = e.AdminLevel, Sides = sides, MapSides = sides });
            }

            return set.GovernedMunicipality != null ? set : null;
        }

        public static string DefaultMapsFolder => Path.Combine(Application.persistentDataPath, "Maps");

        /// <summary>
        /// Saves an invented map: just its definition and generator settings,
        /// and its chosen climate (map.json names it, a climate type's id or,
        /// in older maps, a station's name; climate.json holds its normals)
        /// when it has one.
        /// </summary>
        public static void WriteProcedural(string folder, string name, MapDefinition definition, ProceduralSettings settings,
            string climateName = null, LandformSet landforms = null)
        {
            using var source = new ProceduralHeightSource(settings, landforms); // which of them it uses
            Directory.CreateDirectory(folder);
            Sky.Climate climate = string.IsNullOrEmpty(climateName) ? null : Sky.ClimateCatalog.Named(climateName);
            WriteMapFile(folder, new MapFile
            {
                Name = name, Definition = definition, Source = "procedural", Procedural = settings, Landforms = source.Landforms,
                TimeZone = PlaceTimeZone(definition), Climate = climate != null ? climate.Name : null,
                Territory = DefaultTerritory,
            });
            if (climate != null)
            {
                WriteClimate(folder, climate, Sky.ClimateCatalog.Type(climate.Name) != null
                    ? "Chosen when the map was made: climate type " + climate.Name
                    : "Chosen when the map was made: weather station " + climate.Name);
            }
        }

        /// <summary>The zone map.json records: the place's for real maps, Lisbon's for invented ones (they sit in Lisbon).</summary>
        static string PlaceTimeZone(in MapDefinition definition) =>
            definition.IsGeographic ? Sky.TimeZones.IdForPlace(definition.CentreLatitude, definition.CentreLongitude) : Sky.TimeZones.DefaultId;

        /// <summary>Writes a map folder's climate.json.</summary>
        public static void WriteClimate(string folder, Sky.Climate climate, string source = null)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, Sky.ClimateFile.FileName), Sky.ClimateFile.Write(climate, source));
        }

        /// <summary>
        /// A map folder's own climate; null when it has no climate.json or one this version cannot use (the stations are used then).
        /// A real map made before the world grid has the generic climate of its latitude: it gets its place's (issue #1819). The
        /// file stays as it is, and one from anywhere else, or edited, is used as it says.
        /// </summary>
        static Sky.Climate ReadClimate(string folder, TerrainMap map)
        {
            MapDefinition definition = map.Definition;
            string path = folder != null ? Path.Combine(folder, Sky.ClimateFile.FileName) : null;
            if (path == null || !File.Exists(path))
            {
                return null;
            }

            Sky.Climate climate = Sky.ClimateFile.Read(File.ReadAllText(path), out string error, out string source);
            if (climate == null)
            {
                Debug.LogWarning($"OpenSquare: {path} is not used ({error}); the climate comes from the stations.");
            }
            else if (definition.IsGeographic && source == Sky.ClimateCatalog.GenericSource && Sky.ClimateCatalog.IsGeneric(climate, definition.CentreLatitude))
            {
                return Sky.ClimateCatalog.ForPlace(definition.CentreLatitude, definition.CentreLongitude, out _, MeanLandHeight(map));
            }

            return climate;
        }

        /// <summary>The mean height of a map's land above the sea, metres, from its coarsest tile; NaN when it is all sea.</summary>
        public static double MeanLandHeight(TerrainMap map)
        {
            int level = map.LevelCount - 1, columns = map.SamplesX(level), rows = map.SamplesZ(level);
            var heights = new float[HeightTile.Size * HeightTile.Size];
            map.Source.FillTile(map.Definition, new TileKey(level, 0, 0), heights);
            double sum = 0;
            int count = 0;
            for (int z = 0; z < rows; z++)
            {
                for (int x = 0; x < columns; x++)
                {
                    float height = heights[z * HeightTile.Size + x] - map.Definition.SeaLevel;
                    if (!(height > 0f)) continue;
                    sum += height;
                    count++;
                }
            }

            return count > 0 ? sum / count : double.NaN;
        }

        /// <summary>
        /// Saves a map whose layer 0 is stored as tiles, writing every tile of every
        /// pyramid level from the given source (an importer, or a generator being baked).
        /// <paramref name="climate"/> is a real place's climate and where it comes from, when the caller
        /// has worked it out already; otherwise it is the place's at the map's height.
        /// </summary>
        public static void WriteTiles(string folder, string name, MapDefinition definition, IHeightSource source,
            string attribution = null, Action<float> progress = null, IWaterSource water = null, (Sky.Climate Normals, string Source) climate = default)
        {
            Directory.CreateDirectory(folder);
            var map = new TerrainMap(definition, source, water) { MaxCachedTiles = 4 };
            int total = 0, done = 0;
            for (int level = 0; level < map.LevelCount; level++)
            {
                total += map.TilesX(level) * map.TilesZ(level);
            }

            var heights = new float[HeightTile.Size * HeightTile.Size];
            var surface = new float[HeightTile.Size * HeightTile.Size];
            for (int level = 0; level < map.LevelCount; level++)
            {
                string levelFolder = Path.Combine(folder, "layer0", "L" + level);
                Directory.CreateDirectory(levelFolder);
                for (int tz = 0; tz < map.TilesZ(level); tz++)
                {
                    for (int tx = 0; tx < map.TilesX(level); tx++)
                    {
                        var key = new TileKey(level, tx, tz);
                        source.FillTile(definition, key, heights);
                        WriteTile(Path.Combine(levelFolder, $"{tx}_{tz}.bin"), definition, heights);

                        if (water != null)
                        {
                            water.FillTile(map, key, surface);
                            if (Array.Exists(surface, v => !float.IsNaN(v)))
                            {
                                string waterFolder = Path.Combine(folder, WaterFolder, "L" + level);
                                Directory.CreateDirectory(waterFolder);
                                WriteTile(Path.Combine(waterFolder, $"{tx}_{tz}.bin"), definition, surface, water: true);
                            }
                        }

                        progress?.Invoke(++done / (float)total);
                    }
                }
            }

            WriteMapFile(folder, new MapFile
            {
                Name = name, Definition = definition, Source = "tiles", Attribution = attribution,
                TimeZone = PlaceTimeZone(definition),
            });

            // A real place keeps its climate with it: a near station's normals, or the world grid's at the map's height.
            if (definition.IsGeographic)
            {
                if (climate.Normals == null)
                {
                    climate.Normals = Sky.ClimateCatalog.ForPlace(definition.CentreLatitude, definition.CentreLongitude, out climate.Source, MeanLandHeight(map));
                }

                WriteClimate(folder, climate.Normals, climate.Source);
            }
        }

        /// <summary>
        /// Writes a map as it stands now (in the scenario editor, or any game)
        /// to a new, empty map folder that new games can start on: layer 1 is
        /// folded into layer 0, so the terraforming is part of the new map's
        /// original ground, and the category layers keep their changes (the
        /// land-use plan, zoning, geology, the territory). An invented map's
        /// woods, nature reserves and land cover come from its generator, which
        /// terraformed ground no longer has, so they are then written whole
        /// (issue #1821). Districts stay with
        /// the city: their names are not part of a map. The other files of the
        /// folder it was opened from (water, buildings, census, climate,
        /// territory names) come along unchanged. The detail layer (finer than
        /// the map's cells) has no place in a map and stays with the city.
        /// Returns the new <c>map.json</c> text.
        /// </summary>
        public static string WriteEdited(string folder, TerrainMap map, string name, string sourceFolder, Action<float> progress = null)
        {
            if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length > 0)
            {
                throw new IOException($"{folder} is not empty.");
            }

            Directory.CreateDirectory(folder);
            MapFile original = null;
            if (sourceFolder != null && File.Exists(Path.Combine(sourceFolder, MapFileName)))
            {
                original = JsonUtility.FromJson<MapFile>(File.ReadAllText(Path.Combine(sourceFolder, MapFileName)));
            }

            bool terraformed = map.DeltaTileCount > 0;
            var file = new MapFile
            {
                Name = name, Definition = map.Definition, Attribution = original?.Attribution,
                TimeZone = map.TimeZoneId, Climate = map.ClimateName, Hazards = map.HazardsId,
                Territory = map.Territory.Kind == Territory.TerritoryKind.Default ? DefaultTerritory : null,
            };

            if (terraformed)
            {
                // Water stays as it was: copied below for maps that keep it in files, the sea level for the others,
                // and an invented map's rivers written with the ground (issue #892).
                IWaterSource rivers = map.WaterSource as InventedWaterSource;
                WriteTiles(folder, name, map.Definition, new EditedHeightSource(map), original?.Attribution, progress, rivers);
                if (rivers != null) WriteWaterLines(folder, map.WaterLines);
                file.Source = "tiles";
            }
            else
            {
                switch (map.Source)
                {
                    case ProceduralHeightSource procedural:
                        file.Source = "procedural";
                        file.Procedural = procedural.Settings;
                        file.Landforms = procedural.Landforms;
                        break;
                    case FlatHeightSource flat:
                        file.Source = "flat";
                        file.FlatHeight = flat.Height;
                        break;
                    case TileFileHeightSource _ when sourceFolder != null:
                        file.Source = "tiles"; // layer 0 is copied below
                        break;
                    default:
                        throw new InvalidDataException($"The map '{name}' cannot be written: its ground has no folder or generator.");
                }
            }

            // Layers with changes are written whole; geology too after terraforming,
            // since an invented map's geology follows layer 0, which has just changed.
            // So are its plan and reserves (#1821): asked for here, as a layer nobody has read yet is not among the map's.
            GeneratedLandUseSource invented = terraformed ? map.GeneratedCover : null;
            CategoryLayer inventedPlan = invented != null ? map.LandUsePlan : null;
            CategoryLayer inventedReserves = invented != null && GeneratedLandUseSource.HasReserves(((ProceduralHeightSource)map.Source).Settings)
                ? map.Layer(ProtectedAreaRules.LayerName) : null;
            var layers = new List<CategoryLayer>();
            foreach (CategoryLayer layer in map.AllLayers)
            {
                if (layer.Name == Districts.DistrictSet.LayerName) continue;
                if (layer.OverrideTileCount > 0 || (terraformed && layer.Name == GeologyLayer.LayerName)
                    || layer == inventedPlan || layer == inventedReserves) layers.Add(layer);
            }

            // Woods planned on open land are the map's own from now on, so its cover must say so, or they would open as grassland (#1824).
            CategoryLayer plan = map.LandUsePlan;
            CategoryLayer planted = invented == null && plan != null && plan.OverrideTileCount > 0 ? map.ImportedCover : null;
            if (planted != null) layers.Remove(planted);

            if (sourceFolder != null && Directory.Exists(sourceFolder))
            {
                var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { MapFileName };
                if (planted != null) skip.Add(LayersFolder + "/" + planted.Name);
                if (terraformed) skip.Add("layer0");
                foreach (CategoryLayer layer in layers) skip.Add(LayersFolder + "/" + layer.Name);
                CopyFolder(sourceFolder, folder, skip);
            }

            if (planted != null) layers.Add(planted);
            foreach (CategoryLayer layer in layers)
            {
                string attribution = null;
                string layerJson = sourceFolder != null ? Path.Combine(sourceFolder, LayersFolder, layer.Name, "layer.json") : null;
                if (layerJson != null && File.Exists(layerJson))
                {
                    attribution = JsonUtility.FromJson<LayerFile>(File.ReadAllText(layerJson))?.Attribution;
                }

                ICategorySource source = new EditedCategorySource(layer);
                if (layer == planted) source = new PlantedCoverSource((EditedCategorySource)source, plan);
                using var edited = new CategoryLayer(layer.Name, map.Definition, layer.CellFactor, source);
                WriteCategoryLayer(folder, edited, attribution, skipEmpty: true);
            }

            if (invented != null)
            {
                // What the woods are drawn from, and where no trees grow, as on a real map (#1821).
                using var cover = new CategoryLayer(LandCover.LayerName, map.Definition, LandUsePlan.CellFactor, new PlantedCoverSource(invented.WholeCover(), plan));
                WriteCategoryLayer(folder, cover);
            }

            // So do the sides of the road its areas ask for now (#1729), over the copy from the source folder.
            if (map.Territory.AnySides || map.Territory.SidesChanged) WriteTerritoryNames(folder, map.Territory);

            // Its protected views go with it (issue #573): the ones drawn now, not the copy from the source folder.
            string viewsFile = Path.Combine(folder, Layers.ProtectedViewFile.FileName);
            string viewsText = Layers.ProtectedViewFile.Write(map.HeightLimits, (x, z) => map.HeightAt(new float2(x, z)));
            if (viewsText != null) File.WriteAllText(viewsFile, viewsText);
            else if (File.Exists(viewsFile)) File.Delete(viewsFile);

            string json = JsonUtility.ToJson(Stamp(file), prettyPrint: true); // an older game refuses ground it would make otherwise
            File.WriteAllText(Path.Combine(folder, MapFileName), json);
            return json;
        }

        /// <summary>Copies a folder's files, leaving out the paths (relative, with '/') in <paramref name="skip"/> and what is under them.</summary>
        static void CopyFolder(string from, string to, HashSet<string> skip)
        {
            string root = Path.GetFullPath(from).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (string path in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetFullPath(path).Substring(root.Length).Replace('\\', '/');
                bool skipped = false;
                foreach (string s in skip)
                {
                    if (relative.Equals(s, StringComparison.OrdinalIgnoreCase) || relative.StartsWith(s + "/", StringComparison.OrdinalIgnoreCase))
                    {
                        skipped = true;
                        break;
                    }
                }

                if (skipped) continue;
                string target = Path.Combine(to, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(path, target, overwrite: true);
            }
        }

        /// <summary>Layer 0 + layer 1 of an open map, as a layer 0 source: what <see cref="WriteEdited"/> bakes.</summary>
        sealed class EditedHeightSource : IHeightSource
        {
            readonly TerrainMap m_Map;

            public EditedHeightSource(TerrainMap map) => m_Map = map;

            public void FillTile(in MapDefinition definition, TileKey key, float[] heights)
            {
                HeightTile tile = m_Map.GetBaseTile(key.Level, key.X, key.Z);
                Array.Copy(tile.Heights, heights, heights.Length);
                int level = key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                {
                    int sj = (key.Z << HeightTile.Shift) + j;
                    for (int i = 0; i < HeightTile.Size; i++)
                    {
                        int si = (key.X << HeightTile.Shift) + i;
                        heights[(j << HeightTile.Shift) + i] += m_Map.Delta(si << level, sj << level);
                    }
                }
            }

            public void Dispose()
            {
            }
        }

        /// <summary>
        /// A category layer's current values (originals with changes), as a
        /// source: what <see cref="WriteEdited"/> writes. Sparse when the layer is.
        /// </summary>
        sealed class EditedCategorySource : ISparseCategorySource
        {
            readonly CategoryLayer m_Layer;

            public EditedCategorySource(CategoryLayer layer) => m_Layer = layer;

            public byte Background => m_Layer.Background;

            public IEnumerable<int2> ContentTiles(CategoryLayer layer, int level) => m_Layer.IsSparse ? m_Layer.TilesWithContent(level) : null;

            public void FillTile(CategoryLayer layer, TileKey key, byte[] cells)
            {
                for (int j = 0; j < CategoryLayer.Size; j++)
                {
                    for (int i = 0; i < CategoryLayer.Size; i++)
                    {
                        cells[(j << HeightTile.Shift) + i] = m_Layer.Get(key.Level, (key.X << HeightTile.Shift) + i, (key.Z << HeightTile.Shift) + j);
                    }
                }
            }

            public void Dispose()
            {
            }
        }

        /// <summary>A map's cover with the woods planned on its open land since (<see cref="LandCover.CoverWithPlanted"/>).</summary>
        sealed class PlantedCoverSource : ISparseCategorySource
        {
            readonly ICategorySource m_Cover;
            readonly CategoryLayer m_Plan;

            public PlantedCoverSource(ICategorySource cover, CategoryLayer plan)
            {
                m_Cover = cover;
                m_Plan = plan;
            }

            public byte Background => m_Cover is ISparseCategorySource sparse ? sparse.Background : (byte)0;

            /// <summary>Every tile where what is left out would be open land, as woods may be planned there.</summary>
            public IEnumerable<int2> ContentTiles(CategoryLayer layer, int level) =>
                m_Cover is ISparseCategorySource sparse && sparse.Background != (byte)LandCoverKind.Open + 1 ? sparse.ContentTiles(layer, level) : null;

            public void FillTile(CategoryLayer layer, TileKey key, byte[] cells)
            {
                m_Cover.FillTile(layer, key, cells);
                for (int j = 0; j < CategoryLayer.Size; j++)
                {
                    for (int i = 0; i < CategoryLayer.Size; i++)
                    {
                        int k = (j << HeightTile.Shift) + i;
                        if (cells[k] != (byte)LandCoverKind.Open + 1) continue;
                        int2 at = m_Plan.Grid.CellAt(layer.CellPosition(key.Level, (key.X << HeightTile.Shift) + i, (key.Z << HeightTile.Shift) + j), 0);
                        cells[k] = LandCover.CoverWithPlanted(cells[k], m_Plan.Get(0, at.x, at.y), m_Plan.Original(0, at.x, at.y));
                    }
                }
            }

            public void Dispose() => m_Cover.Dispose();
        }

        /// <summary>Opens a map folder.</summary>
        public static TerrainMap Load(string folder, out string name) =>
            FromDescription(File.ReadAllText(Path.Combine(folder, MapFileName)), folder, out name);

        /// <summary>
        /// The <c>map.json</c> text of a map that needs no files (invented or
        /// flat), so a save can rebuild it exactly; null for maps whose layer 0
        /// is stored as tiles.
        /// </summary>
        public static string Describe(TerrainMap map, string name)
        {
            // Keeps the zone and chosen climate, so a save rebuilds the same sky; a climate edited into a folder needs the folder.
            var file = new MapFile
            {
                Name = name, Definition = map.Definition, TimeZone = map.TimeZoneId, Climate = map.ClimateName, Hazards = map.HazardsId,
                Territory = map.Territory.Kind == Territory.TerritoryKind.Default ? DefaultTerritory : null,
            };
            switch (map.Source)
            {
                case ProceduralHeightSource procedural:
                    file.Source = "procedural";
                    file.Procedural = procedural.Settings;
                    file.Landforms = procedural.Landforms;
                    break;
                case FlatHeightSource flat:
                    file.Source = "flat";
                    file.FlatHeight = flat.Height;
                    break;
                default:
                    return null;
            }

            return JsonUtility.ToJson(Stamp(file), prettyPrint: true);
        }

        // An invented map with a layout is version 2, one with the newer generator or terrain choices 3; an older game cannot make its ground.
        static MapFile Stamp(MapFile file)
        {
            if (file.Source == "procedural" && file.Procedural.Layout != MapLayout.Any) file.Version = LayoutMapVersion;
            if (file.Source == "procedural" && IsShaped(file.Procedural)) file.Version = ShapedMapVersion;
            if (file.Source == "procedural" && (file.Procedural.Shape >= 3 || file.Procedural.Reserves != ReserveAmount.None)) file.Version = WornMapVersion;
            if (file.Source == "procedural" && file.Landforms != null && !file.Landforms.IsEmpty) file.Version = LandformMapVersion; // #961
            if (file.Source == "procedural" && file.Procedural.Shape >= 4) file.Version = WanderingMapVersion; // #1822
            if (!Disasters.PlaceHazards.IsUsual(file.Hazards)) file.Version = WanderingMapVersion; // #1819, whatever its ground is kept as
            return file;
        }

        // Ground an older game would make otherwise (issues #958 to #960).
        static bool IsShaped(in ProceduralSettings s) =>
            (s.Shape > 0 && s.Layout == MapLayout.Any) || s.BaseElevation != 0f || s.Coast != CoastKind.Beach || s.Rivers != RiverSize.WithWater
            || s.Woods != WoodsAmount.Bare; // woods in the plan (#956)

        /// <summary>True when a map described by this <c>map.json</c> text keeps layer 0 in tile files.</summary>
        public static bool NeedsFolder(string json) => JsonUtility.FromJson<MapFile>(json)?.Source == "tiles";

        /// <summary>
        /// Opens a map from its <c>map.json</c> text. <paramref name="folder"/>
        /// holds its tiles, water and layers; it may be null for invented and
        /// flat maps.
        /// </summary>
        public static TerrainMap FromDescription(string json, string folder, out string name)
        {
            MapFile file = JsonUtility.FromJson<MapFile>(json);
            if (file == null || file.Version > WanderingMapVersion || (file.Source == "procedural" && file.Procedural.Shape > ProceduralSettings.CurrentShape)
                || (!Disasters.PlaceHazards.IsUsual(file.Hazards) && Disasters.PlaceHazards.Type(file.Hazards) == null))
            {
                throw new InvalidDataException($"{folder ?? "This"} is not a map this version can read.");
            }

            if (folder == null && file.Source == "tiles")
            {
                throw new InvalidDataException($"The map '{file.Name}' needs its folder.");
            }

            name = file.Name;
            IHeightSource source = file.Source switch
            {
                "procedural" => new ProceduralHeightSource(file.Procedural, file.Landforms),
                "flat" => new FlatHeightSource(file.FlatHeight),
                "tiles" => new TileFileHeightSource(folder),
                _ => throw new InvalidDataException($"Unknown layer 0 source '{file.Source}'."),
            };
            IWaterSource water = folder != null && Directory.Exists(Path.Combine(folder, WaterFolder))
                ? new TileFileWaterSource(folder)
                : (source as ProceduralHeightSource)?.WaterFor(file.Definition); // an invented map's rivers (issue #892)
            var map = new TerrainMap(file.Definition, source, water)
            {
                TimeZoneId = string.IsNullOrEmpty(file.TimeZone) ? null
                    : file.Definition.IsGeographic ? Sky.TimeZones.Known(file.TimeZone, file.Definition.CentreLatitude, file.Definition.CentreLongitude)
                    : file.TimeZone,
                ClimateName = string.IsNullOrEmpty(file.Climate) ? null : file.Climate,
                HazardsId = string.IsNullOrEmpty(file.Hazards) ? null : file.Hazards,
            };
            if (source is ProceduralHeightSource invented) map.WaterLines = invented.RiverLines(file.Definition);

            // Real maps' municipalities are in territory.json (and the layer, read below); invented ones get the default.
            Territory.TerritorySet territory = ReadTerritory(folder, file.Definition);
            if (territory != null) map.Territory = territory;
            else if (file.Territory == DefaultTerritory) map.Territory = Territory.TerritorySet.Default(file.Definition.Width, file.Definition.Length);

            if (folder != null)
            {
                map.Climate = ReadClimate(folder, map);
                List<Import.WaterLine> lines = ReadWaterLines(folder);
                if (lines.Count > 0 || !(source is ProceduralHeightSource)) map.WaterLines = lines;
                map.WaterPonds = WaterPonds.Read(Path.Combine(folder, WaterFolder));   // issue #1117
                map.WaterLakes = WaterPonds.Read(Path.Combine(folder, WaterFolder), WaterPonds.LakesFileName);   // issue #1814
                map.RiverMeans = ReadRiverMeans(folder);   // real mean flows (#581)
                LoadCategoryLayers(folder, map);
                LoadShoreDetail(map, folder, source is ProceduralHeightSource); // issue #1085

                // The protected views the map ships with (issue #573); a saved game's own replace them when it is read.
                string views = Path.Combine(folder, Layers.ProtectedViewFile.FileName);
                if (File.Exists(views))
                {
                    TerrainMap m = map;
                    Layers.ProtectedViewFile.Apply(map.HeightLimits, Layers.ProtectedViewFile.Read(File.ReadAllText(views)),
                        (x, z) => m.HeightAt(new float2(x, z)));
                }
            }
            else if (source is ProceduralHeightSource)
            {
                BuildShoreDetail(map); // issue #1085: made again, as the ground is
            }

            return map;
        }

        static void WriteMapFile(string folder, MapFile file) =>
            File.WriteAllText(Path.Combine(folder, MapFileName), JsonUtility.ToJson(Stamp(file), prettyPrint: true));

        /// <summary>Writes a tile of 16-bit heights. Water tiles keep raw 0 for dry samples.</summary>
        internal static void WriteTile(string path, in MapDefinition definition, float[] heights, bool water = false)
        {
            var raw = new byte[heights.Length * 2];
            for (int i = 0; i < heights.Length; i++)
            {
                ushort v = water && float.IsNaN(heights[i]) ? (ushort)0 : (ushort)Math.Max(water ? 1 : 0, definition.Encode(heights[i]));
                raw[2 * i] = (byte)v;
                raw[2 * i + 1] = (byte)(v >> 8);
            }

            using FileStream stream = File.Create(path);
            using var deflate = new DeflateStream(stream, System.IO.Compression.CompressionLevel.Optimal);
            deflate.Write(raw, 0, raw.Length);
        }

        internal static bool ReadWaterTile(string path, in MapDefinition definition, float[] surface)
        {
            if (!ReadTile(path, definition, surface, out ushort[] raw))
            {
                return false;
            }

            for (int i = 0; i < surface.Length; i++)
            {
                if (raw[i] == 0)
                {
                    surface[i] = float.NaN;
                }
            }

            return true;
        }

        internal static bool ReadTile(string path, in MapDefinition definition, float[] heights) =>
            ReadTile(path, definition, heights, out _);

        static bool ReadTile(string path, in MapDefinition definition, float[] heights, out ushort[] rawValues)
        {
            rawValues = null;
            if (!File.Exists(path))
            {
                return false;
            }

            var raw = new byte[heights.Length * 2];
            using (FileStream stream = File.OpenRead(path))
            using (var deflate = new DeflateStream(stream, CompressionMode.Decompress))
            {
                int read = 0;
                while (read < raw.Length)
                {
                    int n = deflate.Read(raw, read, raw.Length - read);
                    if (n == 0)
                    {
                        throw new InvalidDataException($"{path} is truncated.");
                    }

                    read += n;
                }
            }

            rawValues = new ushort[heights.Length];
            for (int i = 0; i < heights.Length; i++)
            {
                rawValues[i] = (ushort)(raw[2 * i] | (raw[2 * i + 1] << 8));
                heights[i] = definition.Decode(rawValues[i]);
            }

            return true;
        }

        // ------------------------------------------------------------------ layer 1

        /// <summary>Writes the terraforming delta (only the edited tiles) into a save game stream.</summary>
        public static void WriteLayer1(TerrainMap map, BinaryWriter writer)
        {
            var tiles = new List<KeyValuePair<int2, float[]>>(map.DeltaTiles);
            tiles.Sort((a, b) => a.Key.y != b.Key.y ? a.Key.y.CompareTo(b.Key.y) : a.Key.x.CompareTo(b.Key.x));

            writer.Write(Layer1Magic);
            writer.Write(FormatVersion);
            writer.Write(tiles.Count);
            foreach (KeyValuePair<int2, float[]> tile in tiles)
            {
                writer.Write(tile.Key.x);
                writer.Write(tile.Key.y);
                foreach (float v in tile.Value)
                {
                    writer.Write(v);
                }
            }
        }

        /// <summary>Replaces the map's terraforming delta with the one in a save game stream.</summary>
        public static void ReadLayer1(TerrainMap map, BinaryReader reader)
        {
            if (reader.ReadUInt32() != Layer1Magic)
            {
                throw new InvalidDataException("Not a terraforming layer.");
            }

            int version = reader.ReadInt32();
            if (version > FormatVersion)
            {
                throw new InvalidDataException($"Terraforming layer version {version} is newer than this game.");
            }

            // Each tile is its key and 256 x 256 floats: a count the bytes cannot hold is refused before the deltas are touched (#444).
            int count = Saving.BoundedRead.Count(reader, 8 + 4 * HeightTile.Size * HeightTile.Size, what: "the terraformed tiles");
            map.ClearDeltas();
            for (int t = 0; t < count; t++)
            {
                var key = new int2(reader.ReadInt32(), reader.ReadInt32());
                var values = new float[HeightTile.Size * HeightTile.Size];
                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = reader.ReadSingle();
                }

                map.SetDeltaTile(key, values);
            }

            map.CommitDeltas(new float4(map.Definition.Min, map.Definition.Max));
        }

        // ------------------------------------------------------------------ detail layer

        /// <summary>Writes the detail layer (issue #127; only its tiles, see <see cref="TerrainDetail.Write"/>) into a save game stream.</summary>
        public static void WriteDetail(TerrainMap map, BinaryWriter writer) => map.Detail.Write(writer);

        /// <summary>Replaces the map's detail layer with the one in a save game stream.</summary>
        public static void ReadDetail(TerrainMap map, BinaryReader reader)
        {
            map.Detail.Read(reader);
            map.CommitDeltas(new float4(map.Definition.Min, map.Definition.Max));
        }

        /// <summary>Takes the detail layer away (a save from before it).</summary>
        public static void ClearDetail(TerrainMap map)
        {
            if (map.DetailTileCount == 0) return;
            map.Detail.Clear();
            map.CommitDeltas(new float4(map.Definition.Min, map.Definition.Max));
        }

        /// <summary>
        /// A map folder's finer ground along its natural shores (issue #1085):
        /// the detail layer its builder made (<see cref="TerrainDetail.Write"/>),
        /// which a new game on the map starts with. Absent where the map has no
        /// shore, and in maps built before it.
        /// </summary>
        public const string ShoreDetailFile = "shore-detail.bin";

        /// <summary>
        /// Shapes the map's natural shores into its detail layer (issue #1085,
        /// <see cref="ShoreDetail"/>): 1 m on beaches and urban waterfronts,
        /// 2 m on rocky or wooded banks, from the land cover
        /// (<see cref="ShoreKindAt"/>). For a new map, before anything is built.
        /// </summary>
        public static ShoreDetail.Result BuildShoreDetail(TerrainMap map)
        {
            ShoreDetail.Result result = ShoreDetail.Build(map.Detail, new MapShore(map));
            if (map.DetailTileCount > 0) map.CommitDeltas(new float4(map.Definition.Min, map.Definition.Max));
            return result;
        }

        /// <summary>
        /// For a map builder (issue #1085): opens the map in a folder, shapes
        /// its shores and writes them beside it as <see cref="ShoreDetailFile"/>
        /// (nothing when it has no shore).
        /// </summary>
        public static ShoreDetail.Result WriteShoreDetail(string folder)
        {
            string path = Path.Combine(folder, ShoreDetailFile);
            if (File.Exists(path)) File.Delete(path); // made again from the ground, not read
            using (TerrainMap map = Load(folder, out _))
            {
                ShoreDetail.Result result = BuildShoreDetail(map);
                if (map.DetailTileCount == 0) return result;
                using (var stream = File.Create(path))
                using (var writer = new BinaryWriter(stream))
                {
                    map.Detail.Write(writer);
                }

                return result;
            }
        }

        /// <summary>A map's shores on opening it: read from its folder, or for an invented map without the file made again.</summary>
        static void LoadShoreDetail(TerrainMap map, string folder, bool invented)
        {
            string path = folder != null ? Path.Combine(folder, ShoreDetailFile) : null;
            if (path != null && File.Exists(path))
            {
                using (var stream = File.OpenRead(path))
                using (var reader = new BinaryReader(stream))
                {
                    map.Detail.Read(reader);
                }

                map.CommitDeltas(new float4(map.Definition.Min, map.Definition.Max));
            }
            else if (invented)
            {
                BuildShoreDetail(map);
            }
        }

        /// <summary>
        /// The kind of shore the land cover makes at a point (issue #1085):
        /// sand is a beach; built-up land (homes, shops, industry, transport)
        /// an urban waterfront; hard rock a rocky bank; anything else (woods,
        /// fields, parks, marsh, soft ground) a wooded or natural bank.
        /// </summary>
        public static ShoreKind ShoreKindAt(TerrainMap map, float2 xz)
        {
            var unit = (GeologyUnit)map.Geology.At(xz);
            if (unit == GeologyUnit.DuneSand) return ShoreKind.Beach;
            switch ((LandUse)map.LandUsePlan.At(xz))
            {
                case LandUse.Residential:
                case LandUse.Commercial:
                case LandUse.IndustrialLight:
                case LandUse.IndustrialHeavy:
                case LandUse.Transport:
                    return ShoreKind.Urban;
            }

            switch (unit)
            {
                case GeologyUnit.Granite:
                case GeologyUnit.Schist:
                case GeologyUnit.Volcanic:
                case GeologyUnit.Limestone:
                case GeologyUnit.Sandstone:
                case GeologyUnit.Chalk:
                    return ShoreKind.Rocky;
                default:
                    return ShoreKind.Wooded;
            }
        }

        /// <summary>A map as the shore pass reads it: layers 0 and 1, the map's own water, the land cover.</summary>
        sealed class MapShore : IShoreGround
        {
            readonly TerrainMap m_Map;

            public MapShore(TerrainMap map) => m_Map = map;

            public void Fill(int i0, int j0, int width, int height, float[] ground, float[] water)
            {
                for (int j = 0; j < height; j++)
                {
                    for (int i = 0; i < width; i++)
                    {
                        ground[j * width + i] = m_Map.Sample(0, i0 + i, j0 + j);
                        water[j * width + i] = m_Map.FixedWaterSample(0, i0 + i, j0 + j);
                    }
                }
            }

            public float Coarse(float x, float z) => m_Map.CoarseHeightAt(new float2(x, z));

            public ShoreKind Kind(float x, float z) => ShoreKindAt(m_Map, new float2(x, z));
        }
    }

    /// <summary>Layer 0 read from a map folder's tile files.</summary>
    public sealed class TileFileHeightSource : IHeightSource
    {
        readonly string m_Folder;

        public TileFileHeightSource(string folder) => m_Folder = folder;

        public void FillTile(in MapDefinition map, TileKey key, float[] heights)
        {
            string path = Path.Combine(m_Folder, "layer0", "L" + key.Level, $"{key.X}_{key.Z}.bin");
            if (!MapStorage.ReadTile(path, map, heights))
            {
                // A missing tile reads as sea floor rather than failing the whole map.
                Array.Fill(heights, map.SeaLevel - 10f);
            }
        }

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Category layer cells read from a map folder. Sparse: a missing tile
    /// file holds only the background (0 in maps from before issue #107).
    /// </summary>
    public sealed class TileFileCategorySource : ISparseCategorySource
    {
        readonly string m_Folder;
        readonly byte m_Background;

        public TileFileCategorySource(string folder, byte background = 0)
        {
            m_Folder = folder;
            m_Background = background;
        }

        public byte Background => m_Background;

        /// <summary>The tiles of a level that have a file.</summary>
        public IEnumerable<int2> ContentTiles(CategoryLayer layer, int level)
        {
            var tiles = new List<int2>();
            string dir = Path.Combine(m_Folder, "L" + level);
            if (!Directory.Exists(dir)) return tiles;
            foreach (string path in Directory.GetFiles(dir, "*.bin"))
            {
                string[] parts = Path.GetFileNameWithoutExtension(path).Split('_');
                if (parts.Length == 2 && int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int x) && int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int z))
                {
                    tiles.Add(new int2(x, z));
                }
            }

            return tiles;
        }

        public void FillTile(CategoryLayer layer, TileKey key, byte[] cells)
        {
            string path = Path.Combine(m_Folder, "L" + key.Level, $"{key.X}_{key.Z}.bin");
            if (!File.Exists(path))
            {
                Array.Fill(cells, m_Background);
                return;
            }

            using FileStream stream = File.OpenRead(path);
            using var inflate = new DeflateStream(stream, CompressionMode.Decompress);
            int read = 0;
            while (read < cells.Length)
            {
                int n = inflate.Read(cells, read, cells.Length - read);
                if (n == 0) throw new InvalidDataException($"{path} is truncated.");
                read += n;
            }
        }

        public void Dispose()
        {
        }
    }
}
