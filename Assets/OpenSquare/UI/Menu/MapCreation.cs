using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>A map folder on disk, as listed by the "existing map" tab.</summary>
    public sealed class MapListing
    {
        public string Folder;
        public string Name;
        public MapDefinition Definition;
        public string Source;
        public string Attribution;
        public DateTime Modified;

        /// <summary>The package the map comes from (issue #574), or null for one in the maps folder.</summary>
        public string Package;
    }

    /// <summary>
    /// The three ways a new game gets its ground: a real place built from
    /// downloaded data (in the background, with progress), an invented map
    /// from a seed, or a map folder already on disk.
    /// </summary>
    public static class MapCreation
    {
        public static readonly float[] CellSizes = { 4f, 8f, 16f, 32f };

        [Serializable]
        class MapFileHeader
        {
            public int Version;
            public string Name;
            public MapDefinition Definition;
            public string Source;
            public string Attribution;

            /// <summary>A real place's layers as built (issue #1222); empty in older maps.</summary>
            public string Layers;
        }

        /// <summary>
        /// What the finished map in <paramref name="folder"/> says about its
        /// place (issue #1222): null with no finished map there; not a real
        /// place when it is invented or its <c>map.json</c> cannot be read.
        /// </summary>
        public static RecordedPlace ReadPlace(string folder)
        {
            string file = Path.Combine(folder, MapStorage.MapFileName);
            if (!File.Exists(file)) return null;
            try
            {
                MapFileHeader header = JsonUtility.FromJson<MapFileHeader>(File.ReadAllText(file));
                if (header == null || header.Source != "tiles" || !header.Definition.IsGeographic) return RecordedPlace.NotARealPlace;
                return new RecordedPlace
                {
                    IsRealPlace = true,
                    Latitude = header.Definition.CentreLatitude,
                    Longitude = header.Definition.CentreLongitude,
                    Width = header.Definition.Width,
                    Length = header.Definition.Length,
                    CellSize = header.Definition.CellSize,
                    Layers = string.IsNullOrEmpty(header.Layers) ? null : header.Layers,
                };
            }
            catch (Exception e)
            {
                Debug.LogWarning($"OpenSquare: cannot read {file} ({e.Message})");
                return RecordedPlace.NotARealPlace;
            }
        }

        /// <summary>
        /// Whether a real place under <paramref name="name"/> opens the map
        /// already built there, is built, or would meet a map of another place
        /// (issue #1222), with the numbered name to offer then.
        /// </summary>
        public static MapReuseCheck CheckRealPlace(string name, in RealPlaceRequest request, string mapsFolder = null)
        {
            mapsFolder ??= MapStorage.DefaultMapsFolder;
            return MapReuse.Check(SafeName(name), request, folderName => ReadPlace(Path.Combine(mapsFolder, folderName)));
        }

        /// <summary>The folder a real place of this name and grid is built in, there or not.</summary>
        public static string RealPlaceFolder(string name, in RealPlaceRequest request) =>
            Path.Combine(MapStorage.DefaultMapsFolder, GridSpacing.FolderName(SafeName(name), request.CellSize));

        /// <summary>
        /// The name to suggest for a real place: <paramref name="placeName"/>,
        /// or it with a number when that name holds a map of another place.
        /// </summary>
        public static string SuggestRealPlaceName(string placeName, in RealPlaceRequest request) =>
            CheckRealPlace(placeName, request).FreeName;

        /// <summary>Map folders under the game's maps folder, newest first.</summary>
        public static List<MapListing> ListExisting(string mapsFolder = null)
        {
            mapsFolder ??= MapStorage.DefaultMapsFolder;
            var result = new List<MapListing>();
            if (!Directory.Exists(mapsFolder))
            {
                return result;
            }

            foreach (string folder in Directory.GetDirectories(mapsFolder))
            {
                MapListing listing = ReadListing(folder, out string problem);
                if (listing != null) result.Add(listing);
                else if (problem != null) Debug.LogWarning($"OpenSquare: skipping map {folder} ({problem})");
            }

            result.Sort((a, b) => b.Modified.CompareTo(a.Modified));
            return result;
        }

        /// <summary>
        /// The map in <paramref name="folder"/>, read from its <c>map.json</c>;
        /// null with no map there (<paramref name="problem"/> null) or one that
        /// cannot be read (<paramref name="problem"/> says why).
        /// </summary>
        public static MapListing ReadListing(string folder, out string problem)
        {
            problem = null;
            string file = Path.Combine(folder, MapStorage.MapFileName);
            if (!File.Exists(file))
            {
                return null;
            }

            try
            {
                MapFileHeader header = JsonUtility.FromJson<MapFileHeader>(File.ReadAllText(file));
                if (header == null || header.Definition.Width <= 0 || header.Definition.Length <= 0)
                {
                    problem = "map.json has no map definition";
                    return null;
                }

                return new MapListing
                {
                    Folder = folder,
                    Name = string.IsNullOrEmpty(header.Name) ? Path.GetFileName(folder) : header.Name,
                    Definition = header.Definition,
                    Source = header.Source,
                    Attribution = header.Attribution,
                    Modified = File.GetLastWriteTime(file),
                };
            }
            catch (Exception e)
            {
                problem = e.Message;
                return null;
            }
        }

        /// <summary>
        /// The maps of the installed packages (issue #574: a map package
        /// exported from the scenario editor, or downloaded), each from the
        /// package's folder, or unpacked once from a <c>.osmod</c>
        /// (<see cref="Scripting.ScenarioContent.MapFolder"/>). The game's own
        /// packages are left out. Newest version of a package only.
        /// </summary>
        public static List<MapListing> ListPackaged()
        {
            var result = new List<MapListing>();
            var errors = new List<string>();
            List<Core.Modding.ModPackage> installed;
            try
            {
                installed = Scripting.GameContent.FindInstalled(errors);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"OpenSquare: could not list the packages' maps ({e.Message})");
                return result;
            }

            try
            {
                var newest = new Dictionary<string, Core.Modding.ModPackage>();
                foreach (Core.Modding.ModPackage p in installed)
                {
                    if (p.Manifest.IsCore) continue;
                    if (!newest.TryGetValue(p.Id, out Core.Modding.ModPackage seen) || p.Version.CompareTo(seen.Version) > 0) newest[p.Id] = p;
                }

                foreach (Core.Modding.ModPackage p in newest.Values)
                {
                    foreach (string mapPath in Core.Modding.ScenarioPackage.MapFoldersIn(p.ListFiles()))
                    {
                        if (mapPath.Length == 0) continue; // a package whose root is a map: not one the game writes
                        try
                        {
                            string folder = Scripting.ScenarioContent.MapFolder(p, mapPath);
                            MapListing listing = ReadListing(folder, out string problem);
                            if (listing != null)
                            {
                                listing.Package = p.Manifest.Name;
                                result.Add(listing);
                            }
                            else if (problem != null)
                            {
                                Debug.LogWarning($"OpenSquare: skipping map {p.Id}:{mapPath} ({problem})");
                            }
                        }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is Core.Modding.ModException)
                        {
                            Debug.LogWarning($"OpenSquare: skipping map {p.Id}:{mapPath} ({e.Message})");
                        }
                    }
                }
            }
            finally
            {
                foreach (Core.Modding.ModPackage p in installed) p.Dispose();
            }

            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
            return result;
        }

        /// <summary>
        /// An invented map, laid out by the seed and worn by water, with its rivers and lakes (issue #959);
        /// <paramref name="climateName"/> is the climate type it takes (issue #595), or an older map's station (null: Lisbon's).
        /// </summary>
        public static TerrainMap Generate(float width, float length, float cellSize, uint seed, string climateName = null, LandformCatalog landforms = null) =>
            Generate(width, length, cellSize, ProceduralSettings.Fresh(seed), climateName, landforms);

        /// <summary>
        /// An invented map made with chosen settings: water level, layout, hills and mountains (issue #892), and the
        /// shapes of its climate and rock out of <paramref name="landforms"/>, those of the packages the game will load
        /// (issue #961; null: the ones loaded now).
        /// </summary>
        public static TerrainMap Generate(float width, float length, float cellSize, ProceduralSettings settings, string climateName = null, LandformCatalog landforms = null)
        {
            MapDefinition definition = MapDefinition.Create(width, length, cellSize);
            TerrainMap map = ProceduralHeightSource.NewMap(definition, settings, LandformSet.ForNewMap(settings, climateName, landforms)); // with its rivers, if it has any (issue #892)
            // Invented maps sit in Lisbon, so they keep its clocks; the climate is the one chosen.
            map.TimeZoneId = Core.Sky.TimeZones.DefaultId;
            map.ClimateName = string.IsNullOrEmpty(climateName) ? null : climateName;
            // A municipality in the middle, neighbours around it (saves keep it through the map's description).
            map.Territory = Core.Territory.TerritorySet.Default(definition.Width, definition.Length);
            return map;
        }

        /// <summary>
        /// For a new game on a generated map (issue #637): queues the main road
        /// from near the middle to the edge, where it links the town to the
        /// outside world, with a national grid connection and a bulk water
        /// connection beside it near the middle, all free and already built.
        /// Issued as the rules, so a tutorial does not count them as the
        /// player's. The same map gets the same road (<see cref="OutsideRoadPlan"/>);
        /// the saved city holds what was built. The map must be open. Returns
        /// what was planned, or null when the map is not a generated one or no
        /// dry route leads out.
        /// </summary>
        public static OutsideRoadPlan QueueOutsideRoad(TerrainMap map)
        {
            if (!(map?.Source is ProceduralHeightSource source)) return null;
            MapDefinition d = map.Definition;
            OutsideRoadPlan plan = OutsideRoadPlan.Find(d.Width, d.Length, GroundForRoad(source, d));
            if (plan == null) return null;

            foreach (ISimCommand command in OutsideRoadCommands(plan, GameSetup.Current.TrafficSides.Road))
            {
                CommandQueue.EnqueueFromRules(command);
            }

            return plan;
        }

        /// <summary>
        /// The quick start's planned starter area (issue #636): queues the
        /// land-use plan by the road's town end
        /// (<see cref="OutsideRoadPlan.StarterArea"/>), issued as the rules.
        /// Returns what was queued, in order; empty when there is no road or no
        /// dry land beside it. The map must be open.
        /// </summary>
        public static List<ChangeLandUsePlanCommand> QueueStarterArea(TerrainMap map, OutsideRoadPlan road)
        {
            var commands = new List<ChangeLandUsePlanCommand>();
            if (road == null || !(map?.Source is ProceduralHeightSource source)) return commands;
            MapDefinition d = map.Definition;
            foreach (OutsideRoadPlan.StarterPatch patch in road.StarterArea(d.Width, d.Length, GroundForRoad(source, d)))
            {
                var centres = new List<float2>(patch.Centres.Count);
                foreach ((double x, double z) in patch.Centres) centres.Add(new float2((float)x, (float)z));
                var command = new ChangeLandUsePlanCommand(centres, (float)patch.Radius, StarterLandUse(patch.Use),
                    Core.Zoning.PlanAuthority.Politics, false);
                commands.Add(command);
                CommandQueue.EnqueueFromRules(command);
            }

            return commands;
        }

        /// <summary>
        /// How much lower the road's search takes the ground than the
        /// generator's managed code gives it, metres: the drawn tiles come from
        /// Burst, which rounds differently and can be up to 12 cm lower on steep
        /// ground (docs/TESTING.md), so ground the search calls dry is dry on
        /// the tiles too.
        /// </summary>
        public const double TileHeightMargin = 0.15;

        /// <summary>
        /// The ground over the sea for the road's search: a river counts as
        /// water (below the sea), so the road bridges it rather than running
        /// along its bed (issue #892), and the ground is taken
        /// <see cref="TileHeightMargin"/> lower than the managed height.
        /// </summary>
        public static Func<double, double, double> GroundForRoad(ProceduralHeightSource source, MapDefinition d) => (x, z) =>
        {
            float ground = source.GroundAt(d, new float2((float)x, (float)z), out float surface);
            if (!float.IsNaN(surface) && surface > d.SeaLevel) return -1.0;
            return ground - d.SeaLevel - TileHeightMargin;
        };

        static Core.Terrain.Layers.LandUse StarterLandUse(OutsideRoadPlan.StarterUse use) => use switch
        {
            OutsideRoadPlan.StarterUse.Homes => Core.Terrain.Layers.LandUse.Residential,
            OutsideRoadPlan.StarterUse.Shops => Core.Terrain.Layers.LandUse.Commercial,
            _ => Core.Terrain.Layers.LandUse.IndustrialLight,
        };

        /// <summary>
        /// What builds a planned road to the outside, in the order to apply:
        /// the road, then the grid connection, the transformer that feeds the
        /// streets' 400 V cables with its 15 kV line, and the water connection.
        /// The transformer and the water connection stand at a junction of the
        /// road, so cables and mains under any road joined there are fed. The
        /// facilities come after the road: they join the junction as they are placed.
        /// </summary>
        public static List<ISimCommand> OutsideRoadCommands(OutsideRoadPlan plan, TrafficSide side)
        {
            var commands = new List<ISimCommand>();
            CrossSection section = RoadPresets.Get(RoadPresets.RuralRoad, side);
            static float3 At((double X, double Z) p) => new float3((float)p.X, 0f, (float)p.Z);
            for (int i = 1; i < plan.Points.Count; i++)
            {
                // A piece over water is a bridge: one even grade between its dry ends, on a viaduct where it runs high.
                commands.Add(new BuildRoadCommand(Bezier3.Line(At(plan.Points[i - 1]), At(plan.Points[i])),
                    TerraformContext.ScenarioEditor, section,
                    plan.IsBridged(i) ? RoadVerticalMode.ConstantSlopeElevated : RoadVerticalMode.FollowTerrain));
            }

            if (plan.PowerAt.HasValue)
            {
                float3 grid = At(plan.PowerAt.Value), kiosk = At(plan.TransformerAt.Value);
                commands.Add(new PlaceUtilityFacilityCommand(StarterPowerConnection, grid, 0f, editor: true));
                commands.Add(new PlaceUtilityFacilityCommand(StarterTransformer, kiosk, 0f, editor: true));
                commands.Add(new BuildUtilityLineCommand(StarterPowerLine, grid, kiosk, editor: true));
            }

            if (plan.WaterAt.HasValue)
            {
                commands.Add(new PlaceUtilityFacilityCommand(StarterWaterConnection, At(plan.WaterAt.Value), 0f, editor: true));
            }

            return commands;
        }

        /// <summary>The connections a new generated map starts with: facility and line types of the utility catalogue.</summary>
        public const string StarterPowerConnection = "power.grid_mv", StarterTransformer = "power.transformer",
            StarterPowerLine = "power.mv_overhead", StarterWaterConnection = "water.bulk_connection";

        /// <summary>
        /// A small shaded-relief picture of an invented map, for the new-game
        /// screen. Samples the generator directly, no tiles, but is still too
        /// slow for the menu's frame: the screen runs <see cref="PreviewPixels"/>
        /// on a worker (issue #815). This does both steps at once.
        /// </summary>
        public static Texture2D Preview(float width, float length, uint seed, int maxSide = 256) =>
            PreviewTexture(PreviewPixels(width, length, ProceduralSettings.Fresh(seed), maxSide, CancellationToken.None));

        /// <summary>The preview's pixels, row by row from the south edge.</summary>
        public sealed class PreviewImage
        {
            public int Width;
            public int Height;
            public Color32[] Pixels;
        }

        /// <summary>The preview's pixels. Safe on a worker thread: it makes and touches no Unity object.</summary>
        public static PreviewImage PreviewPixels(float width, float length, uint seed, int maxSide, CancellationToken cancel) =>
            PreviewPixels(width, length, ProceduralSettings.Fresh(seed), maxSide, cancel);

        /// <summary>The preview's pixels for chosen settings, with the <paramref name="landforms"/> of its climate (issue #961; null for none). Safe on a worker thread.</summary>
        public static PreviewImage PreviewPixels(float width, float length, ProceduralSettings settings, int maxSide, CancellationToken cancel, LandformSet landforms = null)
        {
            MapDefinition definition = MapDefinition.Create(width, length);
            using var source = new ProceduralHeightSource(settings, landforms);
            LandformField field = source.LandformsFor(definition);
            float aspect = definition.Width / definition.Length;
            int w = aspect >= 1f ? maxSide : Mathf.Max(8, Mathf.RoundToInt(maxSide * aspect));
            int h = aspect >= 1f ? Mathf.Max(8, Mathf.RoundToInt(maxSide / aspect)) : maxSide;
            var heights = new float[w * h];
            for (int j = 0; j < h; j++)
            {
                cancel.ThrowIfCancellationRequested();
                for (int i = 0; i < w; i++)
                {
                    float2 xz = definition.Min + new float2((i + 0.5f) / w * definition.Width, (j + 0.5f) / h * definition.Length);
                    heights[j * w + i] = source.GroundAt(definition, xz, out float surface);
                    // A river or the lake shows as water: the sea's colour, as a little under the sea.
                    if (!float.IsNaN(surface) && surface > definition.SeaLevel) heights[j * w + i] = definition.SeaLevel - 2f;
                }
            }

            var pixels = new Color32[w * h];
            float metresPerPixel = definition.Width / w;
            for (int j = 0; j < h; j++)
            {
                cancel.ThrowIfCancellationRequested();
                for (int i = 0; i < w; i++)
                {
                    float height = heights[j * w + i];
                    float dx = heights[j * w + Mathf.Min(i + 1, w - 1)] - heights[j * w + Mathf.Max(i - 1, 0)];
                    float dz = heights[Mathf.Min(j + 1, h - 1) * w + i] - heights[Mathf.Max(j - 1, 0) * w + i];
                    float shade = Mathf.Clamp01(0.75f + (-dx + dz) / (4f * metresPerPixel));
                    pixels[j * w + i] = ReliefColour(height - definition.SeaLevel, shade);
                    if (field == null || height <= definition.SeaLevel) continue;
                    // Dunes, salt and young lava in their own colours (#961).
                    float2 at = definition.Min + new float2((i + 0.5f) / w * definition.Width, (j + 0.5f) / h * definition.Length);
                    GroundLook.Tone tone = field.IsPan(at.x, at.y, height) ? GroundLook.Salt
                        : field.DunesAt(at.x, at.y) > 0.35f ? GroundLook.Sand
                        : field.LavaAt(at.x, at.y) > 0.5f ? GroundLook.Lava : default;
                    if (tone.A == 0) continue;
                    float light = 0.45f + 0.55f * shade;
                    pixels[j * w + i] = new Color32((byte)(tone.R * light), (byte)(tone.G * light), (byte)(tone.B * light), 255);
                }
            }

            return new PreviewImage { Width = w, Height = h, Pixels = pixels };
        }

        /// <summary>
        /// A small picture of a map laid out by side (issue #892): its land,
        /// water, rivers and mountains on a square map, from the shapes alone
        /// (no hills), so it is quick to make. The seed is the settings' own.
        /// </summary>
        public static PreviewImage LayoutPicture(ProceduralSettings settings, int side = 48)
        {
            const float Map = 8000f;
            List<RiverPath> rivers = MapLayouts.RiverPaths(settings, Map, Map);
            float riverHalf = Mathf.Max(0.5f * MapLayouts.RiverWidth(settings), Map / side * 0.6f);
            float pixel = Map / side;
            var pixels = new Color32[side * side];
            for (int j = 0; j < side; j++)
            {
                for (int i = 0; i < side; i++)
                {
                    float x = ((i + 0.5f) / side - 0.5f) * Map, z = ((j + 0.5f) / side - 0.5f) * Map;
                    float shore = settings.Layout == MapLayout.Sides ? MapLayouts.Shore(settings, Map, Map, x, z) : AnyPicture(x, z);
                    // The coast chosen (#960): inlets cut long bays into the shore; cliffs and rocky shores a band of rock along it.
                    if (settings.Coast == CoastKind.Inlets && shore >= 0f) shore -= 1400f * InletPicture(x, z) * Mathf.Clamp01(1f - shore / 1600f);
                    if (shore >= 0f && rivers.Count > 0 && MapLayouts.RiverDistance(rivers, x, z) < riverHalf) shore = -1f;
                    float ridge = MapLayouts.Ridge(settings, Map, Map, x, z);
                    float height = shore < 0f ? Mathf.Max(-60f, shore * 0.05f) - 2f : 30f + Mathf.Min(60f, shore * 0.02f) + ridge * 900f;
                    float shade = 1f;
                    if (shore >= 0f && shore < pixel * 1.6f && (settings.Coast == CoastKind.Cliffs || settings.Coast == CoastKind.Rocky))
                    {
                        height = settings.Coast == CoastKind.Cliffs ? 700f : 520f;
                        shade = settings.Coast == CoastKind.Cliffs ? 0.7f : 0.9f;
                    }

                    pixels[j * side + i] = ReliefColour(height, shade);
                }
            }

            return new PreviewImage { Width = side, Height = side, Pixels = pixels };
        }

        // The bays of the inlets coast in the pictures: narrow lines across the shore, 0 to 1.
        static float InletPicture(float x, float z)
        {
            float line = Mathf.Abs(Mathf.Sin((x - z) * 0.0011f + 0.7f * Mathf.Sin((x + z) * 0.0007f)));
            return Mathf.Pow(Mathf.Clamp01(1f - line * 4f), 2f);
        }

                // "Wherever the seed puts it": a coast that bends across a corner.
        static float AnyPicture(float x, float z) => (x + z) * 0.7f + 1400f * Mathf.Sin(x * 0.0009f) + 900f;

        /// <summary>The picture of <paramref name="image"/>; main thread only. The caller destroys it.</summary>
        public static Texture2D PreviewTexture(PreviewImage image)
        {
            var texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Map preview" };
            texture.SetPixels32(image.Pixels);
            texture.Apply(false, true);
            return texture;
        }

        static Color32 ReliefColour(float height, float shade)
        {
            Color c;
            if (height < 0f)
            {
                c = Color.Lerp(new Color(0.16f, 0.36f, 0.5f), new Color(0.32f, 0.58f, 0.7f), Mathf.Clamp01(1f + height / 60f));
                shade = 1f;
            }
            else if (height < 120f) c = Color.Lerp(new Color(0.55f, 0.7f, 0.45f), new Color(0.48f, 0.62f, 0.38f), height / 120f);
            else if (height < 450f) c = Color.Lerp(new Color(0.48f, 0.62f, 0.38f), new Color(0.62f, 0.58f, 0.44f), (height - 120f) / 330f);
            else c = Color.Lerp(new Color(0.62f, 0.58f, 0.44f), new Color(0.92f, 0.92f, 0.9f), Mathf.Clamp01((height - 450f) / 900f));
            return c * shade;
        }

        /// <summary>
        /// Builds a real place in the background: downloads elevation (and
        /// water and land use from OpenStreetMap) the first time, then imports.
        /// Poll <see cref="Done"/> from the main thread and call <see cref="Open"/>.
        /// </summary>
        public sealed class RealPlaceJob
        {
            readonly CancellationTokenSource m_Cancel = new CancellationTokenSource();
            readonly ConcurrentQueue<string> m_Messages = new ConcurrentQueue<string>();
            Task m_Task;
            volatile float m_Progress;
            volatile int m_WaitSeconds;

            public string Name { get; }

            /// <summary>Seconds left of a wait for busy OpenStreetMap servers (issue #1082); 0 when not waiting.</summary>
            public int WaitSeconds => m_WaitSeconds;
            public string OutputFolder { get; }
            public float Progress => m_Progress;
            public bool Done => m_Task == null || m_Task.IsCompleted;
            public bool Cancelled => m_Cancel.IsCancellationRequested;
            public Exception Error => m_Task?.Exception?.GetBaseException();
            public string LastMessage { get; private set; } = string.Empty;

            public RealPlaceJob(string name, double latitude, double longitude, float width, float length, float cellSize,
                bool water, bool landUse)
            {
                Name = SafeName(name);
                // Unity paths must be read on the main thread, before the worker starts.
                // A non-default grid gets its own folder ("Lisboa 4 m"), so it neither reuses nor replaces the 8 m map.
                OutputFolder = Path.Combine(MapStorage.DefaultMapsFolder, GridSpacing.FolderName(Name, cellSize));
                string cache = Path.Combine(Application.persistentDataPath, "Cache");
                string output = OutputFolder;
                CancellationToken token = m_Cancel.Token;
                // map.json appears only when a build has finished (RealMapBuilder stages it, issue #530).
                // It is opened only when it is this place (issue #1222); a map of another place is neither opened nor replaced.
                RecordedPlace built = ReadPlace(output);
                if (built != null)
                {
                    PlaceDifference difference = MapReuse.Compare(built, RealPlaceRequest.FromMenu(latitude, longitude, width, length, cellSize, water, landUse));
                    if (difference != PlaceDifference.None)
                    {
                        m_Task = Task.FromException(new InvalidOperationException(
                            $"The map '{Name}' is of another place ({difference}); choose another name."));
                        return;
                    }

                    m_Progress = 1f;
                    return;
                }

                // Made here, on the main thread: it loads the shipped tide table, which Resources.Load
                // cannot do on the worker (issue #529). Its downloads use curl or HttpClient, never UnityWebRequest.
                var builder = new RealMapBuilder(cache);
                builder.Status += m => m_Messages.Enqueue(m);
                builder.Waiting += s => m_WaitSeconds = s;
                m_Task = Task.Run(() =>
                {
                    builder.Build(Name, latitude, longitude, width, length, output, cellSize,
                        includeWater: water, includeLandUse: landUse, progress: p => m_Progress = p, cancel: token);
                }, token);
            }

            /// <summary>Drains status messages; call every frame from the main thread.</summary>
            public void Pump(Action<string> onMessage)
            {
                while (m_Messages.TryDequeue(out string message))
                {
                    LastMessage = message;
                    onMessage?.Invoke(message);
                }
            }

            public void Cancel() => m_Cancel.Cancel();

            public TerrainMap Open(out string name) => MapStorage.Load(OutputFolder, out name);
        }

        /// <summary>
        /// A folder-safe version of a place name (<see cref="GridSpacing.SafeFolderName"/>:
        /// no "." or "..", no device names, no trailing dots), checked to stay a
        /// direct child of the maps folder.
        /// </summary>
        public static string SafeName(string name)
        {
            string safe = GridSpacing.SafeFolderName(name);
            return GridSpacing.StaysInside(MapStorage.DefaultMapsFolder, safe) ? safe : GridSpacing.FallbackPlaceName;
        }
    }
}
