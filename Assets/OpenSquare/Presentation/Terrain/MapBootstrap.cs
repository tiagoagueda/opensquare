using OpenSquare.Core.Localization;
using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using Unity.Collections;
using Unity.Entities;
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

        /// <summary>
        /// An invented map was opened from the command line as a whole new game (issue #1822): with -osnewmap for a
        /// hosted game (-osserver, -oshost), or with -osoutsideroad. The UI lays its road to the outside, as <c>GameFlow</c> does.
        /// </summary>
        public static event System.Action CommandLineMapInvented;

        static bool s_WholeMap;

        static bool s_SwitchesWrong;

        /// <summary>
        /// Puts -osoffline, -osextract and -osrealmaphighways in force before any scene loads (issue #1239), so a build from
        /// the menu obeys them too. A wrong one is logged and the game quits, as for -osrealmaplayers.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyImportSwitches()
        {
            s_SwitchesWrong = false;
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

        void Awake()
        {
            if (!MapSession.HasMap && OpenFromCommandLine())
            {
                CommandLineMapOpened?.Invoke();
            }

            if (s_WholeMap)
            {
                s_WholeMap = false;
                CommandLineMapInvented?.Invoke();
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
            FindAnyObjectByType<RtsCameraController>()?.SetView(OpeningView(MapSession.Current), 20f, 900f);
        }

        /// <summary>
        /// Where the camera looks first: the middle of the town that is already there (a scenario's starting city, a
        /// saved game; #1793), or <see cref="StartPoint"/> on an empty map.
        /// </summary>
        static float3 OpeningView(TerrainMap map)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return StartPoint;
            using EntityQuery query = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            var at = new List<float2>(buildings.Length);
            foreach (Building b in buildings) at.Add(b.Footprint.Centre);
            if (!TryMiddle(at, out float2 middle)) return StartPoint;
            return new float3(middle.x, map.HeightAt(middle), middle.y);
        }

        /// <summary>The place nearest the median of these, so that a few far away do not pull it off the town; false with none.</summary>
        public static bool TryMiddle(List<float2> places, out float2 middle)
        {
            middle = default;
            if (places.Count == 0) return false;
            var x = new List<float>(places.Count);
            var z = new List<float>(places.Count);
            foreach (float2 p in places)
            {
                x.Add(p.x);
                z.Add(p.y);
            }

            x.Sort();
            z.Sort();
            var median = new float2(x[x.Count / 2], z[z.Count / 2]);
            float best = float.MaxValue;
            foreach (float2 p in places)
            {
                float d = math.distancesq(p, median);
                if (d >= best) continue;
                best = d;
                middle = p;
            }

            return true;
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
            ground.Landforms = LandformsChoice.Off; // and without landforms unless the landforms part asks (#961)
            string climate = null, hazards = null;
            float grid = 8f;
            string[] layout = spec?.Split(',');
            if (layout != null && layout.Length > 3 && !(MapLayoutSpec.TryParseShape(layout, 3, ref ground.Shape, out string layoutError) && MapLayoutSpec.TryParse(layout, 3, ref ground, out layoutError) && MapLayoutSpec.TryParseClimate(layout, 3, out climate, out layoutError)
                && MapLayoutSpec.TryParseCell(layout, 3, ref grid, out layoutError) && MapLayoutSpec.TryParseHazards(layout, 3, out hazards, out layoutError)))
            {
                Debug.LogWarning($"OpenSquare: -osnewmap layout ignored: {layoutError}");
                ground = ProceduralSettings.Fresh(seed);
                ground.Woods = WoodsAmount.Bare;
                ground.Reserves = ReserveAmount.None;
                ground.Landforms = LandformsChoice.Off;
            }

            MapDefinition definition = MapDefinition.Create(width, length, grid);
            definition.Tide = Tide.WithRange(2f);
            // With landforms (#961) the map is made as the menu makes it, with its water and shores; the scripted maps
            // made before stay as they were. So is a hosted game's (#1822): players are sent the map's description, and open it
            // with its water and shores.
            s_WholeMap = spec != null && Core.Setup.ScriptedLaunch.MakesWholeMap(System.Environment.GetCommandLineArgs());
            TerrainMap map = s_WholeMap || ground.Landforms == LandformsChoice.On
                ? ProceduralHeightSource.NewMap(definition, ground, LandformSet.ForNewMap(ground, climate), climate)
                : new TerrainMap(definition, new ProceduralHeightSource(ground));
            map.ClimateName = climate;
            map.HazardsId = Core.Disasters.PlaceHazards.IsUsual(hazards) ? null : hazards;
            map.Territory = Core.Territory.TerritorySet.Default(definition.Width, definition.Length);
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
