using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using OpenSquare.Presentation.Roads;
using OpenSquare.Presentation.Sky;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Presentation.Transport;
using OpenSquare.Presentation.Utilities;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenSquare.Presentation
{
    /// <summary>
    /// Adds the city views and tools to any scene that has the RTS camera, so the
    /// sandbox scene does not need editing for each new view. A scene that places
    /// these components itself keeps its own copies.
    /// </summary>
    public sealed class CityBootstrap : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            // Also on later scene loads: the game can start from the menu scene
            // and come back to the city scene more than once.
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<CityBootstrap>() != null)
            {
                return;
            }

            var city = new GameObject("City");
            city.AddComponent<CityBootstrap>();
            AddIfMissing<MapBootstrap>(city);
            AddIfMissing<TerrainRenderer>(city);
            AddIfMissing<WaterLineRenderer>(city);
            AddIfMissing<RoadMeshPresenter>(city);
            AddIfMissing<OverheadWirePresenter>(city);
            AddIfMissing<ThirdRailPresenter>(city);   // conductor rail, cover board and insulators, with gaps and ramps at junctions (#1150)
            AddIfMissing<RailSwitchPresenter>(city);   // switch blades, frogs, check rails and point machines (#1147)
            AddIfMissing<NoiseWallPresenter>(city);
            AddIfMissing<LevelCrossingPresenter>(city);
            AddIfMissing<JunctionFurniturePresenter>(city);   // turn-on-red signs and modal filters (#563, #564)
            AddIfMissing<RoadWorksPresenter>(city);           // cones, barriers and signs at road works (#730)
            AddIfMissing<PrioritySignPresenter>(city);        // give-way and stop signs (#1133)
            AddIfMissing<LaneControlPresenter>(city);         // reversible lanes and roads taken in turns (#926)
            AddIfMissing<MovableBridgePresenter>(city);   // movable bridges' barriers, lights and moving spans (#39)
            AddIfMissing<TrafficPresenter>(city);
            AddIfMissing<ServiceFlightPresenter>(city);   // service helicopters in the air (#221)
            AddIfMissing<Disasters.MonsterPresenter>(city);   // god mode's giant monster (#356)
            AddIfMissing<Disasters.TornadoPresenter>(city);   // tornadoes' funnels (#349)
            AddIfMissing<Disasters.DisasterMarksPresenter>(city);   // molten lava, wildfire flames, trees across blocked roads (#580)
            AddIfMissing<Surfaces.SurfaceLayerPresenter>(city);   // plazas, painted ground, strips and stamps (#701, #702)
            AddIfMissing<TrafficFlowView>(city);
            AddIfMissing<LorryMapView>(city);     // lorry routes and bans (#736)
            AddIfMissing<LowTrafficView>(city);   // low-traffic neighbourhoods (#735)
            AddIfMissing<ExternalLinkMarkers>(city);
            AddIfMissing<RailSignalPresenter>(city);
            AddIfMissing<RoadTool>(city);
            AddIfMissing<TerraformTool>(city);
            AddIfMissing<LandUseTool>(city);
            AddIfMissing<GeologyTool>(city);
            AddIfMissing<DistrictTool>(city);
            AddIfMissing<DisasterTool>(city);   // god mode's disaster trigger (#343)
            AddIfMissing<MallTool>(city);   // underground malls (#572)
            AddIfMissing<ProtectedViewTool>(city); // drawing protected views (#573)
            AddIfMissing<AnnexTool>(city); // annexing a neighbour's land from the map (#576)
            AddIfMissing<ScriptedTool>(city);   // Lua plugins' tools (#366)
            AddIfMissing<UtilityView>(city);
            AddIfMissing<SolarPlantView>(city);
            AddIfMissing<RooftopSolarView>(city);
            AddIfMissing<Buildings.HomeImprovementsView>(city); // gardens, flowers and terraces of homes that improved (#660)
            AddIfMissing<Districts.DistrictBannersView>(city);  // a focus district's banners (#751)
            AddIfMissing<Underground.UndergroundView>(city);
            AddIfMissing<WaterView>(city);   // the water surface hidden, to see the beds (#1267)
            AddIfMissing<Underground.TunnelPresenter>(city);
            AddIfMissing<Underground.MallPresenter>(city);   // malls' stair pavilions (#572)
            AddIfMissing<UtilityTool>(city);
            AddIfMissing<DamView>(city);   // dams and the dam tool's preview (#394)
            AddIfMissing<DamTool>(city);
            AddIfMissing<TransportView>(city);
            AddIfMissing<StationPartsView>(city);   // station parts (#1390)
            AddIfMissing<FunicularView>(city);
            AddIfMissing<BoatView>(city);   // boats on the water network (#214)
            AddIfMissing<CargoShipView>(city);   // the sea services' cargo ships on it (#216)
            AddIfMissing<TankerShipView>(city);   // tankers coming in to the jetties and lying alongside (#428)
            AddIfMissing<AirportView>(city);
            AddIfMissing<AircraftView>(city);   // planes landing, taxiing, parked and taking off (#220)
            AddIfMissing<LightAircraftView>(city);   // light aircraft at the airfields and in their circuits (#1430)
            AddIfMissing<GroundVehicleView>(city);   // the airports' ground vehicles round the parked planes and in their yards (#1417)
            AddIfMissing<FuelTankerView>(city);   // road tankers unloading at the airports' racks (#1442)
            AddIfMissing<TerminalView>(city);   // the inside of the terminals, and their passengers on foot (#1450, #1451)
            AddIfMissing<HeliportView>(city);   // heliports and vertiports from parts (#1444)
            AddIfMissing<HeliShuttleView>(city);   // passenger helicopters flying their shuttle lines (#425)
            AddIfMissing<SeaplaneView>(city);   // seaplane bases on the water, their craft moored and flying (#1437)
            AddIfMissing<FishingFleetView>(city);   // trawlers going out and back (#218)
            AddIfMissing<StreetLiftView>(city);
            AddIfMissing<TransportTool>(city);
            AddIfMissing<PlatformView>(city);   // platforms drawn with the station tool (#1389)
            AddIfMissing<StationTool>(city);   // the one station tool (#1362, #1389)
            AddIfMissing<StreetStopTool>(city);   // bus and tram stops drawn along a lane (#1401)
            AddIfMissing<StreetStopValidatorsView>(city); // their ticket validators (#1557)
            AddIfMissing<FreightTool>(city);   // freight terminals: tracks, loading places, stores (#1363)
            AddIfMissing<FreightPlaceView>(city);
            AddIfMissing<TerminalGroundView>(city);   // the paved ground of the goods terminals (#2068)
            AddIfMissing<SortingYardView>(city);   // the wagons on the tracks of the sorting yards (#1364)
            AddIfMissing<FreightRoleOverlay>(city);
            AddIfMissing<FreightZoneOverlay>(city);   // lines round dangerous goods while something is built (#1363)
            AddIfMissing<RopewayView>(city);
            AddIfMissing<RopewayTool>(city);
            AddIfMissing<SkiRunTool>(city); // ski runs (#426)
            AddIfMissing<FerryView>(city);   // ferry lines and their vessels (#215)
            AddIfMissing<FerryTool>(city);
            AddIfMissing<AirTourView>(city);   // balloon fields, airship masts and their flights (#222)
            AddIfMissing<AirTourTool>(city);
            AddIfMissing<Tools.PathTool>(city);   // click tools for what only the console built (#569)
            AddIfMissing<NetworkLinesView>(city);   // oil pipelines, walls, canals and irrigation canals on the map (#569)
            AddIfMissing<CanalLockView>(city);   // canal locks and weirs, and the canal tool's preview of them (#842)
            AddIfMissing<MonorailView>(city);   // monorails (#199)
            AddIfMissing<LineBridgeView>(city);   // the bridges under monorails and funiculars (#1765)
            AddIfMissing<CanalTunnelView>(city);   // the water in canal tunnels (#1679)
            AddIfMissing<CanalBridgeView>(city);   // canal bridges and their water (#1765)
            AddIfMissing<ZoningTool>(city);
            AddIfMissing<AreaBulldozeTool>(city); // rectangle demolition with filters (#689)
            AddIfMissing<FreePathTool>(city); // a path drawn freehand (#701)
            AddIfMissing<AreaReplaceTool>(city); // one thing for another over a rectangle (#692)
            AddIfMissing<FillAreaTool>(city); // the fill cheat over a dragged rectangle (#879)
            AddIfMissing<DrivingSideTool>(city); // painting the side of the road traffic keeps to (#1729)
            AddIfMissing<EvacuationTool>(city);   // drawing and ordering evacuation zones (#615)
            AddIfMissing<Buildings.BuildingPresenter>(city);
            AddIfMissing<Buildings.FieldPresenter>(city);   // farm fields and their crops (#310)
            AddIfMissing<Assets.PlacedAssetPresenter>(city);
            AddIfMissing<WoodsPresenter>(city);   // wild trees, shrubs, reeds and rocks of the land cover, and its tint from afar (#956)
            AddIfMissing<GroundLookPresenter>(city);   // desert sand and stone, salt, lava, red earth and the snow line by climate and rock (#961)
            AddIfMissing<Assets.ServiceBuildingPresenter>(city);
            AddIfMissing<PropTool>(city);
            AddIfMissing<ServiceTool>(city);
            AddIfMissing<ParallelTool>(city);
            AddIfMissing<PickTool>(city);   // the pick key: the tool for what is under the cursor (#694)
            AddIfMissing<MeasureTool>(city);   // distances, heights and areas (#705)
            AddIfMissing<MapPinTool>(city);   // notes on the map (#806)
            AddIfMissing<JourneyPlannerTool>(city);   // how a resident would go from A to B (#717)
            AddIfMissing<ReferenceImageTool>(city);   // plans and old maps under the city to trace (#700)
            AddIfMissing<DevCommandLine>(city);
            AddIfMissing<GameSpeedControls>(city);
            AddIfMissing<SkyPresenter>(city);
            AddIfMissing<StreetLampPresenter>(city);
            AddIfMissing<FestiveLightPresenter>(city);   // festive lights on the lamp columns and over the streets (#785)
            AddIfMissing<CursorSpotlight>(city);   // the option to light the ground under the pointer at night (#596)
            AddIfMissing<WeatherParticles>(city);
            AddIfMissing<SkyLayersPresenter>(city);
            AddIfMissing<CameraBookmarks>(city);
            AddIfMissing<CinematicCamera>(city);
            AddIfMissing<ScreenshotKey>(city);
        }

        static void AddIfMissing<T>(GameObject host) where T : Component
        {
            if (FindAnyObjectByType<T>() == null)
            {
                host.AddComponent<T>();
            }
        }
    }
}
