using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using System.Globalization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Terrain
{
    /// <summary>
    /// Opens a map when the scene starts, until there is a main menu:
    ///
    ///   -osmap folder                  a map folder written by MapStorage or the importer
    ///   -osnewmap width,length[,seed[,sides[,middle[,water[,hills[,mountains[,scale[,base[,coast[,rivers]]]]]]]]]]
    ///                                  a new invented map, sizes in metres; the layout (issue #892) is four letters
    ///                                  for the north, east, south and west sides (l land, s sea, r river, m mountains)
    ///                                  or "any" (the default), the middle (land or lake), the water level 0 to 1, and
    ///                                  the hills' and mountains' heights in metres; a part may be left empty, e.g.
    ///                                  -osnewmap 8000,8000,7,srlm,lake,0.4
    ///   -osrealmap lat,lon,width,length[,name[,cell]]  a real place, downloaded and built on first use (cell: grid spacing, 8 m by default)
    ///   -osrealmaplayers water,streets[,...]  with -osrealmap, only these layers are downloaded and imported
    ///                                  (<see cref="RealMapLayers"/>; every layer without it). A map already built is opened as it is.
    ///   -osoffline                     nothing is downloaded (Overpass, Geofabrik, elevation, map tiles): each refusal logs what was
    ///                                  wanted, and the import goes on with what is cached (issue #1239)
    ///   -osextract file.osm.pbf        every street and rail query is answered from this file: no list of regions, no download, no age check
    ///   -osrealmaphighways motorway,trunk  with -osrealmap, only these highway classes (and their links) become streets; railways are left out unless the list names rail (motorway,trunk,rail)
    ///   -osroadside left|right          a game started from the command line drives on this side (trams, light rail and metro with it)
    ///   -osrailside left|right          and its heavy rail runs on this side (#1238 phase 4.2)
    ///
    /// After -osmap or -osrealmap, <see cref="CommandLineMapOpened"/> is raised: the UI starts
    /// the import of the existing city there when -osimportcity asks (issue #1098).
    ///
    /// With neither, an invented 24 km by 16 km map. Puts the camera over land
    /// near the middle and hides the scene's flat placeholder ground.
    /// </summary>
    public sealed class MapBootstrap : MonoBehaviour
    {
        public const float DefaultWidth = 24_000f;
        public const float DefaultLength = 16_000f;
        public const uint DefaultSeed = 2026;

        /// <summary>Where the camera started: a dry, fairly level spot near the middle of the map.</summary>
        public static float3 StartPoint { get; private set; }

        /// <summary>
        /// A map folder was opened from the command line (-osmap, -osrealmap) as a new game, its
        /// landmarks queued: what <c>GameFlow</c> does before it imports the existing city.
        /// </summary>
        public static event System.Action CommandLineMapOpened;

        static bool s_SwitchesWrong;

        /// <summary>
        /// Puts -osoffline, -osextract and -osrealmaphighways in force before any scene loads (issue #1239), so a build from
        /// the menu obeys them too. A wrong one is logged and the game quits, as for -osrealmaplayers.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyImportSwitches()
        {
            s_SwitchesWrong = false;
            if (!ApplySideSwitches()) return;
            bool offline = DevCommandLine.Has("-osoffline");
            string extract = DevCommandLine.Value("-osextract");
            string highways = DevCommandLine.Value("-osrealmaphighways");
            if (!offline && extract == null && highways == null) return;
            if (!MapServices.UseImportSwitches(offline, extract, highways, out string error))
            {
                Debug.LogError($"OpenSquare: {error}");
                s_SwitchesWrong = true;
                Application.Quit(2);
                return;
            }

            Debug.Log($"OpenSquare: import switches: offline={offline}, extract={extract ?? "none"}, highways={(RealMapHighways.Current != null ? RealMapHighways.Current.Describe() : "all (rails in)")}");
        }

        /// <summary>
        /// Puts -osroadside and -osrailside in force (#1238 phase 4.2): the sides a game started from the command
        /// line drives and runs on, in <see cref="GameSetup.Current"/> before the map and city are made, so the import,
        /// lanes, traffic and furniture follow them (the new-game screen sets its own). A wrong value is logged and the
        /// game quits with exit code 2. The sides used are logged whenever a map or an import switch is on the command line.
        /// </summary>
        static bool ApplySideSwitches()
        {
            string road = DevCommandLine.Value("-osroadside");
            string rail = DevCommandLine.Value("-osrailside");
            TrafficSides sides = GameSetup.Current.TrafficSides;
            if (!TrafficSideSwitches.TryApply(road, rail, ref sides, out string error))
            {
                Debug.LogError($"OpenSquare: {error}");
                s_SwitchesWrong = true;
                Application.Quit(2);
                return false;
            }

            GameSetup.Current.TrafficSides = sides;
            if (road != null || rail != null || DevCommandLine.Value("-osrealmap") != null || DevCommandLine.Value("-osmap") != null ||
                DevCommandLine.Value("-osnewmap") != null || DevCommandLine.Has("-osoffline") || DevCommandLine.Value("-osextract") != null)
            {
                Debug.Log($"OpenSquare: traffic sides: {TrafficSideSwitches.Describe(sides)}" +
                          (road != null || rail != null ? " (-osroadside/-osrailside)" : " (the default)"));
            }

            return true;
        }

        void Awake()
        {
            if (!MapSession.HasMap && OpenFromCommandLine())
            {
                CommandLineMapOpened?.Invoke();
            }

            if (!MapSession.HasMap)
            {
                return; // a switch was wrong and the player is quitting
            }

            GameObject placeholder = GameObject.Find("Ground");
            if (placeholder != null)
            {
                placeholder.SetActive(false);
            }

            StartPoint = FindStartPoint(MapSession.Current);
            FindAnyObjectByType<RtsCameraController>()?.SetView(StartPoint, 20f, 900f);
        }

        /// <summary>Opens the map the command line names; true when it is a map folder (-osmap, -osrealmap).</summary>
        static bool OpenFromCommandLine()
        {
            if (s_SwitchesWrong) return false; // -osextract or -osrealmaphighways was wrong, and the game is quitting
            // -osrealmap lat,lon,width,length[,name[,cell]]: download and build a real place, then open it.
            string real = DevCommandLine.Value("-osrealmap");
            if (real != null)
            {
                string[] p = real.Split(',');
                string name = p.Length > 4 && p[4].Length > 0 ? p[4] : "Real place";
                // Grid spacing in metres, 8 by default; other spacings get their own folder ("Lisbon 4 m"), as from the menu.
                float cell = p.Length > 5 ? float.Parse(p[5], CultureInfo.InvariantCulture) : OpenSquare.Core.Terrain.Import.GridSpacing.Default;
                string output = System.IO.Path.Combine(MapStorage.DefaultMapsFolder, OpenSquare.Core.Terrain.Import.GridSpacing.FolderName(name, cell));
                // map.json is written last (the builder stages the map, issue #530), so its presence means a whole map.
                // -osrealmaplayers water,streets (#1098): only those layers; a stress test of the road network needs no buildings.
                RealMapLayers layers = RealMapLayers.All;
                string layerList = DevCommandLine.Value("-osrealmaplayers");
                if (layerList != null && !RealMapLayers.TryParse(layerList, out layers, out string layerError))
                {
                    Debug.LogError($"OpenSquare: -osrealmaplayers: {layerError}");
                    Application.Quit(2);
                    return false;
                }

                if (!System.IO.File.Exists(System.IO.Path.Combine(output, MapStorage.MapFileName)))
                {
                    if (layerList != null) Debug.Log($"OpenSquare: building '{name}' with the layers {layers}");
                    var builder = new OpenSquare.Core.Terrain.Import.RealMapBuilder(
                        System.IO.Path.Combine(Application.persistentDataPath, "Cache"));
                    builder.Status += message => Debug.Log("OpenSquare: " + message);
                    // Blocks the first frame; a loading screen comes with the main menu.
                    try
                    {
                        builder.Build(name,
                            double.Parse(p[0], CultureInfo.InvariantCulture), double.Parse(p[1], CultureInfo.InvariantCulture),
                            float.Parse(p[2], CultureInfo.InvariantCulture), float.Parse(p[3], CultureInfo.InvariantCulture),
                            output, cell, includeWater: layers.Water, includeLandUse: layers.LandUse, includeBoundary: layers.Boundary,
                            includeBuildings: layers.Buildings, includeStreets: layers.Streets, includePlots: layers.Plots, includeGeology: layers.Geology,
                            includeSeaFloor: layers.SeaFloor);
                    }
                    catch (System.Exception e)
                    {
                        // Not an empty flat world in its place, waiting for nothing (#1098): say so and quit.
                        Debug.LogException(e);
                        Debug.LogError($"OpenSquare: -osrealmap: '{name}' could not be built: {e.GetBaseException().Message}");
                        Application.Quit(2);
                        return false;
                    }
                }
                else if (layerList != null)
                {
                    Debug.LogWarning($"OpenSquare: -osrealmaplayers: '{output}' is built already, so it opens with the layers it has; delete the folder to build it again");
                }

                MapSession.Open(MapStorage.Load(output, out string loadedName), loadedName, output);
                int placed = OpenSquare.Commands.PlaceAssetsCommand.EnqueueRealWorld();
                if (placed > 0) Debug.Log($"OpenSquare: placing {placed} real-world landmark(s) on '{loadedName}'");
                return true;
            }

            string folder = DevCommandLine.Value("-osmap");
            if (folder != null)
            {
                TerrainMap loaded = MapStorage.Load(folder, out string name);
                MapSession.Open(loaded, name, folder);
                Debug.Log($"OpenSquare: opened map '{name}' ({loaded.Definition.Width / 1000f:0.#} x {loaded.Definition.Length / 1000f:0.#} km)");
                // A new game on this map, as from the menu: its real landmarks stand where they stand in reality.
                int landmarks = OpenSquare.Commands.PlaceAssetsCommand.EnqueueRealWorld();
                if (landmarks > 0) Debug.Log($"OpenSquare: placing {landmarks} real-world landmark(s) on '{name}'");
                return true;
            }

            float width = DefaultWidth, length = DefaultLength;
            uint seed = DefaultSeed;
            string spec = DevCommandLine.Value("-osnewmap");
            if (spec != null)
            {
                string[] parts = spec.Split(',');
                width = float.Parse(parts[0], CultureInfo.InvariantCulture);
                length = float.Parse(parts[1], CultureInfo.InvariantCulture);
                if (parts.Length > 2)
                {
                    if (parts[2].Trim().Length > 0) seed = uint.Parse(parts[2], CultureInfo.InvariantCulture);
                }
            }

            ProceduralSettings ground = ProceduralSettings.Fresh(seed); // worn by water, with rivers and lakes (#959)
            ground.Woods = WoodsAmount.Bare; // scripted maps stay bare unless the woods part asks (#956)
            ground.Reserves = ReserveAmount.None; // and without reserves unless the reserves part asks
            string[] layout = spec?.Split(',');
            if (layout != null && layout.Length > 3 && !MapLayoutSpec.TryParse(layout, 3, ref ground, out string layoutError))
            {
                Debug.LogWarning($"OpenSquare: -osnewmap layout ignored: {layoutError}");
                ground = ProceduralSettings.Fresh(seed);
                ground.Woods = WoodsAmount.Bare;
                ground.Reserves = ReserveAmount.None;
            }

            MapDefinition definition = MapDefinition.Create(width, length);
            definition.Tide = Tide.WithRange(2f);
            var map = new TerrainMap(definition, new ProceduralHeightSource(ground))
            {
                Territory = Core.Territory.TerritorySet.Default(definition.Width, definition.Length),
            };
            // Named for the year the city starts; the seed is in the map's settings, not its name.
            int year = Core.Calendar.GameCalendar.YearOf(Core.Setup.GameSetup.Current.StartCalendarMs);
            // TRANSLATORS: A text in the map bootstrap. {0} is the year
            MapSession.Open(map, Translations.T("Established {0}", year));
            // The city itself gets a proper name (#626), when the packages' styles are loaded by now.
            Core.Setup.GameSetup setup = Core.Setup.GameSetup.Current;
            if (string.IsNullOrEmpty(setup.CityName))
            {
                setup.CityName = Core.Naming.CityNameCatalog.Current.Generate(Core.Naming.CityNameCatalog.RulesetCountry, seed);
            }

            return false;
        }

        /// <summary>Spirals out from the centre until it finds dry land that is not steep.</summary>
        static float3 FindStartPoint(TerrainMap map)
        {
            float step = math.max(map.Definition.CellSize * 8f, math.min(map.Definition.Width, map.Definition.Length) / 200f);
            float2 best = float2.zero;
            float bestScore = float.MaxValue;
            for (int ring = 0; ring < 60; ring++)
            {
                int samples = math.max(1, ring * 8);
                for (int k = 0; k < samples; k++)
                {
                    float angle = 2f * math.PI * k / samples;
                    float2 p = map.Definition.Clamp(new float2(math.cos(angle), math.sin(angle)) * ring * step);
                    float height = map.HeightAt(p) - map.Definition.SeaLevel;
                    float slope = 1f - map.NormalAt(p).y;
                    if (height < 12f)
                    {
                        continue;
                    }

                    float score = slope * 1000f + ring;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = p;
                    }
                }

                if (bestScore < ring + 5f)
                {
                    break;
                }
            }

            return new float3(best.x, map.HeightAt(best), best.y);
        }
    }
}
