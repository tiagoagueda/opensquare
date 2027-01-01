using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Car parks, depots, stops and bus lines in motion. Runs after the
    /// traffic step each movement-clock tick: rebuilds the parking supply and
    /// the bus runs when the traffic network or the facilities change, parks
    /// the cars and moves on the buses whose trips ended in the step, and
    /// keeps the municipality's monthly running cost of what it owns in the
    /// budget. Everything it does follows the traffic's own order, so it
    /// replays the same.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(TrafficSystem))]
    public sealed partial class TransportSystem : SystemBase
    {
        TrafficSim m_Sim;
        uint m_Version = uint.MaxValue;

        /// <summary>The road network's version and lane network the island stops' crossings were last checked at (#1559).</summary>
        uint m_RoadVersion = uint.MaxValue;
        object m_IslandLanes;
        uint m_BuildingsVersion = uint.MaxValue;
        TransportRules m_Rules;
        MunicipalBudget m_Budget;
        long m_Upkeep = -1;
        IReadOnlyList<TransitVehicleType> m_Types;

        public ParkingTraffic Parking { get; } = new ParkingTraffic();
        public BusService Buses { get; } = new BusService();

        /// <summary>Every operator's transit vehicles (saved with <see cref="TransportSaveSection"/>); see docs/TRANSIT.md "Fleet".</summary>
        public TransitFleet Fleet { get; } = new TransitFleet();

        /// <summary>The next reconcile gives lines their vehicles free: a game saved before fleets, whose vehicles are handed over.</summary>
        bool m_HandOver;

        /// <summary>The fleet changed so that a line runs a different number of vehicles: rebuild the runs on the next update.</summary>
        bool m_FleetDirty;

        /// <summary>A saved fleet was just read: the reconcile that rebuilds the loaded lines gives out what there is and buys nothing.</summary>
        bool m_JustLoaded;

        readonly List<FleetDemand> m_Demands = new List<FleetDemand>();
        readonly List<(int vehicle, long metres)> m_Odometer = new List<(int, long)>();
        readonly List<FleetEvent> m_FleetEvents = new List<FleetEvent>();

        /// <summary>Budget lines: vehicles bought, sold, and repaired after breakdowns.</summary>
        public const string VehiclePurchaseLine = "transit:vehicles";
        public const string VehicleSalesLine = "transit:vehicle_sales";
        public const string VehicleRepairLine = "transit:repairs";

        /// <summary>Below this share of the transport department's costs paid, vehicles are not maintained and wear three times as fast.</summary>
        public const int MaintainedBp = 9_000;

        /// <summary>Budget line of the running costs.</summary>
        public const string UpkeepId = "transport.facilities";

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            ulong tick = SystemAPI.GetSingleton<SimClock>().Tick;
            TransitVehicleCatalog.Refresh(Core.Assets.AssetCatalog.Current);
            TrafficSim sim = TrafficSystem.Of(World);
            RecheckIslandStops();
            JoinSplits(SystemAPI.GetSingleton<SimClock>()); // #1816
            uint version = TransportEditor.Version(EntityManager);
            TransportRules rules = TransportRules.Current;
            uint buildings = BuildingPlacement.Version(EntityManager);
            bool terminals = TerminalsChanged(); // #1363: TransportSystem.Terminals.cs
            if (sim != m_Sim || version != m_Version || rules != m_Rules || TransitVehicleCatalog.Types != m_Types || m_FleetDirty || terminals)
            {
                m_Types = TransitVehicleCatalog.Types;
                Rebuild(sim, tick, rules);
                m_Sim = sim;
                m_Version = version;
                m_Rules = rules;
                m_Upkeep = -1;
                m_BuildingsVersion = buildings;
            }
            else if (buildings != m_BuildingsVersion)
            {
                // A building went up or came down: only the parking changes (its yard and basement bays).
                RebuildParking(sim, rules, null);
                m_BuildingsVersion = buildings;
            }

            KeepParkingZones();
            NoticeSharedDepots();
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            Parking.Update(tick);
            Buses.TimeScale = TransitSampling.Factor(clock.CalendarMsPerTick, 1);
            Buses.Book.TripsPerRider = Buses.TimeScale; // in a town whose only riders come from beyond the map too (#1782)
            Buses.FreightPace = math.min(Buses.TimeScale, Core.Freight.FreightRunRecord.MaxRealTrains);
            KeepTraction();
            KeepServiceLevel(clock.CalendarMs);
            Buses.Update(tick, clock.CalendarMs);
            KeepFleet(clock);
            NotifyCuts(clock.CalendarMs);
            NotifyWrecks(clock.CalendarMs); // #1816
            NotifyPowerStops(clock.CalendarMs);
            NotifySteepStops(clock.CalendarMs); // #1339
            NotifyDeadWires(clock.CalendarMs); // #1338
            NotifyMovedStops(clock.CalendarMs);
            KeepUpkeep();
            PayTransit();
        }

        Core.Terrain.TerrainMap m_ZoneMap;
        uint m_ZoneNames = uint.MaxValue, m_ZoneCells = uint.MaxValue, m_ZoneRules = uint.MaxValue, m_ZonePolicies = uint.MaxValue;
        Core.Politics.Policies.PolicyCatalog m_ZoneCatalog;

        /// <summary>
        /// The districts' parking rules (issue #183) on the supply's bays: when the
        /// districts, their land, their rules or the policies in force changed, every
        /// bay takes its district and that district's rules again (the parking
        /// policies in force there over the district's own, <see cref="ParkingZoneRules.WithPolicies"/>);
        /// the rules of deleted districts go.
        /// </summary>
        void KeepParkingZones()
        {
            Core.Terrain.TerrainMap map = Core.Terrain.MapSession.HasMap ? Core.Terrain.MapSession.Current : null;
            uint names = map?.Districts.Revision ?? 0, cells = map?.DistrictCells.Revision ?? 0;
            Core.Politics.Policies.PolicyBook book = Core.Politics.Policies.PolicySession.Book;
            Core.Politics.Policies.PolicyCatalog catalog = Core.Politics.Policies.PolicySession.Catalog;
            uint policies = book?.Revision ?? 0;
            if (map == m_ZoneMap && names == m_ZoneNames && cells == m_ZoneCells && Parking.Zones.Revision == m_ZoneRules
                && policies == m_ZonePolicies && catalog == m_ZoneCatalog)
            {
                return;
            }

            if (map != m_ZoneMap || names != m_ZoneNames)
            {
                Parking.Zones.Retain(id => map != null && map.Districts.Contains(id));
            }

            Parking.DistrictAt = map == null ? null : (x, z) => Core.Terrain.Layers.DistrictLayer.At(map, new float2((float)x, (float)z));
            ParkingZoneSet zones = Parking.Zones;
            Parking.RulesOf = book == null || book.Count == 0 || catalog == null ? null : district => zones.Of(district).WithPolicies(
                Core.Politics.Policies.PolicyEffects.ParkingChargeCents(book, catalog, district),
                Core.Politics.Policies.PolicyEffects.ParkingTimeLimitMinutes(book, catalog, district),
                Core.Politics.Policies.PolicyEffects.ResidentsParking(book, catalog, district));
            Parking.RefreshZones();
            m_ZoneMap = map;
            m_ZoneNames = names;
            m_ZoneCells = cells;
            m_ZoneRules = Parking.Zones.Revision;
            m_ZonePolicies = policies;
            m_ZoneCatalog = catalog;
        }

        /// <summary>Builds the parking supply and bus runs now, rather than on the next tick (commands and tests that need them at once).</summary>
        public void Refresh()
        {
            TerminalsChanged(); // what is built now is not built again by the next tick
            using EntityQuery query = EntityManager.CreateEntityQuery(typeof(SimClock));
            ulong tick = query.TryGetSingleton(out SimClock clock) ? clock.Tick : 0;
            TrafficSim sim = TrafficSystem.Of(World);
            m_Rules = TransportRules.Current;
            TransitVehicleCatalog.Refresh(Core.Assets.AssetCatalog.Current);
            m_Types = TransitVehicleCatalog.Types;
            Rebuild(sim, tick, m_Rules);
            m_ZoneMap = null;
            KeepParkingZones();
            m_Sim = sim;
            m_Version = TransportEditor.Version(EntityManager);
            m_BuildingsVersion = BuildingPlacement.Version(EntityManager);
            m_Upkeep = -1;
        }

        /// <summary>
        /// The same for a command in a pause after edits of the roads and tracks (#2123): the lanes and the traffic on them first, in
        /// the tick's order, for on the old ones a terminal's trains may not reach the track it has now.
        /// </summary>
        internal void RefreshWithRoads()
        {
            World.GetExistingSystemManaged<Simulation.Roads.LaneNetworkSystem>()?.KeepUp();
            World.GetExistingSystemManaged<TrafficSystem>()?.KeepUp();
            World.GetExistingSystemManaged<Simulation.Freight.FreightTerminalSystem>()?.KeepUp();
            RecheckIslandStops();
            Refresh();
        }

        /// <summary>
        /// An island or median stop is step-free only by its crossing (#1559): when the roads or the lane network change
        /// (the junction panel's crossings and signals, a node removed or merged) and after a load, each such stop is
        /// checked again, losing step-free boarding with its crossing and getting it back with it.
        /// </summary>
        void RecheckIslandStops()
        {
            uint roads = Simulation.Roads.RoadNetworkEditor.GetVersion(EntityManager);
            object lanes = Simulation.Roads.LaneNetworkSystem.Get(EntityManager)?.Network;
            if (roads == m_RoadVersion && ReferenceEquals(lanes, m_IslandLanes)) return;
            m_RoadVersion = roads;
            m_IslandLanes = lanes;
            TransportEditor.RecheckIslandAccess(EntityManager);
        }

        /// <summary>
        /// The bays of every finished building with parking (<see cref="Building.ParkingSurface"/>
        /// in the yard, <see cref="Building.ParkingUnderground"/> in the basement), in persistent-id
        /// order, entered from the front of the plot.
        /// </summary>
        public static List<BuildingBays> BuildingBaysOf(EntityManager em)
        {
            var bays = new List<BuildingBays>();
            using EntityQuery query = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<PersistentId>() },
                None = new[] { ComponentType.ReadOnly<UnderConstruction>(), ComponentType.ReadOnly<UnderDemolition>() },
            });
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            using NativeArray<PersistentId> ids = query.ToComponentDataArray<PersistentId>(Allocator.Temp);
            for (int i = 0; i < buildings.Length; i++)
            {
                Building b = buildings[i];
                if (b.ParkingSurface <= 0 && b.ParkingUnderground <= 0)
                {
                    continue;
                }

                // The driveway: the middle of the plot's front, a couple of metres in from the pavement.
                Rect2 plot = b.Plot;
                float2 entrance = plot.Centre + plot.Forward * math.max(0f, plot.HalfSize.y - 2f);
                Rect2 f = b.Footprint;
                bays.Add(new BuildingBays
                {
                    Building = ids[i].Value,
                    Footprint = new BuildingFootprint(f.Centre.x, f.Centre.y, f.Forward.x, f.Forward.y, f.HalfSize.x, f.HalfSize.y),
                    EntranceX = entrance.x,
                    EntranceZ = entrance.y,
                    Yard = math.max(0, b.ParkingSurface),
                    Basement = math.max(0, b.ParkingUnderground),
                });
            }

            bays.Sort((a, b) => a.Building.CompareTo(b.Building));
            return bays;
        }

        /// <summary>The parking supply alone, on the same traffic: car parks, kerbs and buildings. Returns the car parks' keys by entity.</summary>
        Dictionary<Entity, long> RebuildParking(TrafficSim sim, TransportRules rules, Dictionary<Entity, long> keys)
        {
            EntityManager em = EntityManager;
            var carParks = new List<(long, TransportFacility)>();
            keys ??= new Dictionary<Entity, long>();
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                long key = (long)PersistentIds.Of(em, e);
                keys[e] = key;
                carParks.Add((key, f));
            }

            Parking.Rebuild(sim, carParks, rules, BuildingBaysOf(em));
            return keys;
        }

        void Rebuild(TrafficSim sim, ulong tick, TransportRules rules)
        {
            EntityManager em = EntityManager;
            Dictionary<Entity, long> keys = RebuildParking(sim, rules, null);
            TrafficFreightCarrier freight = World.GetExistingSystemManaged<TrafficSystem>()?.Freight;
            if (freight != null && freight.Parking == null)
            {
                freight.Parking = () => Parking.Supply;
            }

            // Drawn tram stops (#1401): a tram's front stands at the stop's far end, half the stop past its middle, not half the tram.
            var fronts = new Dictionary<long, float>();
            var onTrack = new HashSet<long>(); // #1558
            var ways = new Dictionary<long, float2>(); // the way buses run past stops on a median (#1579)
            var streetValidators = new Dictionary<long, bool>(); // drawn street stops with validators or without (#1557)
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(em))
            {
                if (!keys.TryGetValue(e, out long key) || !TransportEditor.IsDrawnStreetStop(em, e)) continue;
                StreetStop drawn = em.GetComponentData<StreetStop>(e);
                if ((drawn.Serves & StreetStopServes.Trams) != 0) fronts[key] = drawn.Length * 0.5f;
                // A tram island buses call at (#1558): they stop in the track lane there.
                if (StreetStopBuses.OnTheTrack(drawn.Layout, drawn.Serves)) onTrack.Add(key);
                float2 way = TransportEditor.MedianWay(em, e);
                if (math.lengthsq(way) > 0f) ways[key] = way;
                streetValidators[key] = drawn.HasValidators;
            }

            var lines = new List<BusLineInput>();
            var lineVehicles = new List<(BusLineInput input, List<BoardingVehicle> vehicles)>(); // for assisted boarding at drawn platforms (#1391)
            var vehiclesAt = new Dictionary<Entity, List<BoardingVehicle>>(); // the vehicles calling at each drawn platform, for its access mark (#1391)
            var tramStops = new HashSet<Entity>(); // stops trams call at, where traffic may wait behind them (#1262); below, those buses call at too
            List<(long id, float x, float z)> edgeEnds = null, railEnds = null;
            TransportEditor.StreetStops street = null; // for the stops of each way (#1321)
            Dictionary<Entity, Entity> oldStations = null; // old stations by facility, for the fare checks (#1549)
            foreach ((Entity e, BusLine line) in TransportEditor.Lines(em))
            {
                if (!em.Exists(line.Depot) || !em.HasComponent<TransportFacility>(line.Depot))
                {
                    continue;
                }

                TransportFacility depot = em.GetComponentData<TransportFacility>(line.Depot);
                TransportFacilityType depotType = TransportCatalog.Type(depot.Type.ToString());
                if (depotType == null)
                {
                    continue;
                }

                // A line whose depot or stops its kind cannot use (a tram line from a bus depot, a train line calling at a bus stop) does not run (#829).
                if (UnusableFacilities(em, e, line, depotType) is string unusable)
                {
                    NoticeUnusable(em, line, depot.Position, unusable);
                    continue;
                }

                NoticeDoors(em, e, line, depot.Position); // #1729

                var input = new BusLineInput
                {
                    Powered = DepotPowered(em, line.Depot),
                    Number = line.Number,
                    Shape = (LineShape)line.Shape,
                    Timetable = TransportEditor.TimetableOf(em, e, line),
                    VehicleType = line.VehicleTypeId,
                    Operator = line.OperatorId,
                    Depot = (keys.TryGetValue(line.Depot, out long dk) ? dk : 0, depot.Entrance(depotType)),
                    Buses = line.Buses,
                    Mix = em.HasBuffer<BusLineVehicleMix>(e) ? BusLineVehicleMix.ToShares(em.GetBuffer<BusLineVehicleMix>(e, true)) : null,
                    TopSpeedKmh = line.TopSpeedKmh, // #1002
                    HoldingOff = !line.HoldsHeadways, // #718
                    StopFronts = fronts, // #1401
                    TrackStops = onTrack, // #1558
                    Ways = ways, // #1579
                    StreetValidators = streetValidators, // #1557
                    Fare = LineFares.Get(em, e), // #1549
                };
                // The platform of each call at a drawn station (#1392): kept, or chosen again where it went or no longer takes the line.
                Stations.LinePlatforms.Refresh(em, e);
                var called = new List<Entity>();
                foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true))
                {
                    if (em.Exists(s.Stop) && em.HasComponent<Stations.Station>(s.Stop) && Stations.LinePlatforms.PositionOf(em, s.Stop, out float3 stationAt))
                    {
                        // A drawn station (#1392): its trains stand at the platforms added below.
                        called.Add(s.Stop);
                        long stationKey = (long)PersistentIds.Of(em, s.Stop);
                        keys[s.Stop] = stationKey;
                        input.Stops.Add((stationKey, stationAt.xz));
                        if (input.Fare.IsSet) input.FareStops[stationKey] = LineFares.Equipment(em, s.Stop, e); // its gates and validators (#1549)
                    }
                    else if (em.Exists(s.Stop) && em.HasComponent<TransportFacility>(s.Stop))
                    {
                        called.Add(s.Stop);
                        TransportFacility stop = em.GetComponentData<TransportFacility>(s.Stop);
                        long stopKey = keys.TryGetValue(s.Stop, out long k) ? k : 0;
                        input.Stops.Add((stopKey, stop.Position.xz));
                        if (input.Fare.IsSet && (oldStations ??= LineFares.StationsByFacility(em)).TryGetValue(s.Stop, out Entity oldStation))
                        {
                            input.FareStops[stopKey] = LineFares.Equipment(em, oldStation, e); // an old station: the line's mode set there (#1549)
                        }
                        if (TransportCatalog.Type(stop.Type.ToString())?.Kind == TransportFacilityKind.BusStop)
                        {
                            input.Levels[stopKey] = (stop.Position.y, TransportEditor.StopOffGround(stop.Position)); // issue #824
                            if (TransitSystems.Of(line.Mode).StreetTrack) tramStops.Add(s.Stop);
                        }
                    }
                }

                if (line.LeavesMap)
                {
                    // Out by the road (coaches) or railway (trains, #211) end at the map edge nearest where the
                    // player chose; with that way out gone, the line is suspended until one leaves there again.
                    bool byRail = OutsideLinks.ByRail(line.Mode);
                    List<(long id, float x, float z)> ends = byRail ? (railEnds ??= TransportEditor.MapEdgeEndsFor(em, line.Mode)) : (edgeEnds ??= TransportEditor.MapEdgeRoadEnds(em));
                    float2? edge = TransportEditor.NearestMapEdge(ends, line.OutsideAt);
                    input.Outside = (CoachLinks.EdgeKey(line.Number), edge ?? line.OutsideAt);
                    input.OutsideKm = line.OutsideKm;
                    input.OutsideGone = !edge.HasValue;
                }

                input.OneStopEnds = LineHasBatteries(line.Number, TransitVehicleCatalog.Type(line.VehicleTypeId)); // chargers stand at the stops named
                // Stops across the street are a street stop's (#1321); at a drawn station the line calls at its platform of each way (#1516).
                TransportEditor.AddWayBack(em, e, line, input, called, keys, street ??= new TransportEditor.StreetStops(em, keys), TransitSystems.Of(line.Mode).StreetTrack ? tramStops : null);

                if (em.HasBuffer<LineCall>(e))
                {
                    var calls = new List<LineCall>();
                    var callStops = new List<Entity>();
                    foreach (LineCall c in em.GetBuffer<LineCall>(e, true))
                    {
                        calls.Add(c);
                        callStops.Add(c.Stop);
                    }

                    Stations.LinePlatforms.AddPlatformStops(em, input, callStops, calls, i => keys.TryGetValue(callStops[i], out long ck) ? ck : 0);
                    var vehicles = new List<BoardingVehicle>();
                    foreach (TransitVehicleType t in Stations.LinePlatforms.TypesOf(em, e)) vehicles.Add(BoardingVehicle.Of(t));
                    lineVehicles.Add((input, vehicles));
                    foreach (LineCall c in calls)
                    {
                        AddVehiclesAt(vehiclesAt, c.Platform, vehicles);
                        AddVehiclesAt(vehiclesAt, c.PlatformBack, vehicles);
                    }
                }

                lines.Add(input);
            }

            // Screen doors laid for each platform's lowest-numbered line (P2, #1390, #1392).
            Stations.LinePlatforms.LayScreenDoors(em);
            m_FleetDirty = false;
            m_Demands.Clear();
            foreach (BusLineInput input in lines) m_Demands.Add(new FleetDemand(input.Number, input.VehicleType, input.Operator, input.Buses, input.Mix));
            Dictionary<int, List<int>> service = ReconcileFleet(Today());
            foreach (BusLineInput input in lines)
            {
                if (service.TryGetValue(input.Number, out List<int> ids) && ids != null)
                {
                    input.Buses = ids.Count;
                    input.Vehicles.AddRange(ids);
                    TypesOf(ids, input.VehicleTypes);
                }
            }

            KeepValidatorUpkeep(lines); // the validators on board of the city's vehicles (#1549)

            // Freight trains between the railways leaving the map and a freight yard in town (#207, #208); not the city's fleet.
            AddFreightServices(sim, keys, lines);

            // Each stop's bays (#194), by its key.
            var berths = new Dictionary<long, StopBerths>();
            Buses.StreetBoardings.Clear();
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type != null && type.Kind == TransportFacilityKind.BusStop && keys.TryGetValue(e, out long key))
                {
                    berths[key] = StopBerths.Of(type);
                    // A drawn street stop (#1401, C8): the berths its length holds, for trams too; how it boards riders who need step-free access (#1404).
                    // Where trams and buses both call they share one row of them (#1568).
                    if (TransportEditor.IsDrawnStreetStop(em, e))
                    {
                        StreetStop drawn = em.GetComponentData<StreetStop>(e);
                        if (StreetStopBuses.Both(drawn.Serves)) tramStops.Add(e); // the traffic waits behind the buses at a cape too (#1611), with or without a tram line
                        berths[key] = StreetStopBuses.OneRow(drawn.Layout, drawn.Serves) ? StopBerths.Shared(drawn.Berths, drawn.Length, berths[key].Boarding) : StopBerths.Drawn(drawn.Berths, berths[key].Boarding);
                    }

                    if (TransportEditor.StreetBoardingOf(em, e, type) is StreetBoarding boarding) Buses.StreetBoardings[key] = boarding;
                }
            }

            Underground.TunnelHallEditor.AddStops(em, keys, null, berths, null); // stops in tunnels (#1679)
            Buses.SetBerths(berths);

            // Kerbside stops and capes (#1262): the middle of each lane whose traffic waits while a tram's doors are open there, or a bus stands at a cape.
            var kerbside = new Dictionary<long, float2[]>();
            var capes = new HashSet<long>();
            foreach (Entity stop in tramStops)
            {
                bool cape = false;
                float2[] waiting = keys.TryGetValue(stop, out long key) ? TransportEditor.WaitingLanes(em, stop, out cape) : null;
                if (waiting != null) kerbside[key] = waiting;
                if (waiting != null && cape) capes.Add(key);
            }

            Buses.SetKerbsideStops(kerbside, capes);
            FindChargers(keys);
            // The stair heads of underground stations, for the walk down to their platforms (issue #203).
            Buses.StopAccess.Clear();
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(em))
            {
                if (em.HasComponent<Underground.UndergroundStation>(e) && keys.TryGetValue(e, out long stationKey))
                {
                    Buses.StopAccess[stationKey] = Underground.UndergroundStationEditor.Access(em, e);
                }
            }

            // Underground malls' passages into their stations (issue #572): their stair pavilions are ways in too.
            Underground.UndergroundMallEditor.AddPassageAccess(em, keys, Buses.StopAccess);

            // Drawn stations' walk graphs and the accessibility mark on every station's card (#1391).
            Buses.DrawnStations.Clear();
            global::OpenSquare.Simulation.Stations.StationWalks.AddTo(em, Buses.DrawnStations);
            global::OpenSquare.Simulation.Stations.StationWalks.RefreshMarks(em, vehiclesAt);
            // Assisted boarding holds the trains at each drawn platform (X14), by the line's vehicles there.
            foreach ((BusLineInput input, List<BoardingVehicle> vehicles) in lineVehicles) BusService.SetAssist(input, Buses.DrawnStations, vehicles);
            // Stations closed for want of staff (#1377, D3) take nobody on or off.
            Buses.ClosedStops.Clear();
            foreach (global::OpenSquare.Simulation.Stations.StationStaffEntry staff in global::OpenSquare.Simulation.Stations.StationStaffBook.Entries)
            {
                if (!StationStaffing.IsClosed(staff.State) || !em.Exists(staff.Entity)) continue;
                if (staff.Legacy) { if (keys.TryGetValue(staff.Entity, out long closedKey)) Buses.ClosedStops.Add(closedKey); }
                else if (global::OpenSquare.Simulation.Stations.StationWalks.StopKeyOf(em, staff.Entity) is long closedStation) Buses.ClosedStops.Add(closedStation);
            }

            // A drawn station not open yet (#1362, B3: an underground platform without its ways out) takes nobody either.
            foreach (Entity drawnStation in global::OpenSquare.Simulation.Stations.StationQueries.Stations(em))
            {
                if (!(global::OpenSquare.Simulation.Stations.StationWalks.StopKeyOf(em, drawnStation) is long drawnKey)) continue;
                if (Buses.DrawnStations.ContainsKey(drawnKey) && !global::OpenSquare.Simulation.Stations.StationPartPlacer.IsOpen(em, drawnStation)) Buses.ClosedStops.Add(drawnKey);
            }

            // Stops in tunnels (#1679): reached by their stairs, and closed until their hall is dug.
            Underground.TunnelHallEditor.AddStops(em, keys, Buses.StopAccess, null, Buses.ClosedStops);
            Buses.FreightBook = freight?.Rail;
            ReadWrecked(); // #1816
            m_Splits.Clear();
            Buses.Rebuild(sim, lines, tick);
            DescribeCuts(keys, sim != null);
        }

        static void AddVehiclesAt(Dictionary<Entity, List<BoardingVehicle>> into, Entity platform, List<BoardingVehicle> vehicles)
        {
            if (platform == Entity.Null) return;
            if (!into.TryGetValue(platform, out List<BoardingVehicle> list)) into[platform] = list = new List<BoardingVehicle>();
            list.AddRange(vehicles);
        }

        /// <summary>
        /// The freight services (#207, <see cref="RailFreight"/>): for each railway end
        /// at the map edge (in id order), a service of <see cref="RailFreight.TrainsPerService"/>
        /// freight trains to the freight yard (#208) nearest that end that they can reach
        /// from there and back (main-line and commuter track; none by metro, light rail or
        /// high-speed track alone). With no freight yard in reach, a rail station serves
        /// as the yard, the one nearest the middle of the map, as before yards were built.
        /// Depends only on the network and the facilities, so a loaded game builds the
        /// same services. Also tells the buses which stops are freight yards. Drawn terminals (#1363) count as
        /// yards there, and those no end chose get a service of their own (<see cref="Core.Freight.FreightServicePlan"/>).
        /// Where wagons are sorted (#1364) trips and the yards' own trains come beside them (<see cref="Core.Freight.WagonloadPlan"/>).
        /// </summary>
        void AddFreightServices(TrafficSim sim, Dictionary<Entity, long> keys, List<BusLineInput> lines)
        {
            EntityManager em = EntityManager;
            var yards = new List<(long key, float2 at)>();
            var info = new Dictionary<long, FreightYard>();
            var trains = new Dictionary<long, string>();
            var timber = new Dictionary<long, TransitVehicleType>();
            Dictionary<long, Core.Freight.TerminalModel> terminals = Terminals(em, sim, keys, yards, info, trains, out Dictionary<long, Core.Freight.TerminalTrains> made, out SortingWork sorting);
            List<(long key, float2 at)> stations = FreightYards(em, sim, keys, yards, info, trains, timber, terminals);
            Buses.SetTimberTrains(timber);
            Buses.SetTerminalTrains(made);
            Dictionary<long, RollingRoadTerminal> rolling = RollingRoadTerminals(em, sim, terminals, info);
            sorting.Find(em, sim, info); // #1364: TransportSystem.Sorting.cs
            Buses.SetSortingYards(sorting.Sorted);
            Buses.SetFreightYards(info);
            if (rolling.Count == 0) CarShuttleSystem.Of(World)?.SetRollingRoads(null);
            if (sim == null || (yards.Count == 0 && stations.Count == 0))
            {
                return;
            }

            var at = new Dictionary<long, float2>();
            Core.Freight.FreightPlace Place((long key, float2 at) y)
            {
                at[y.key] = y.at;
                terminals.TryGetValue(y.key, out Core.Freight.TerminalModel work);
                return new Core.Freight.FreightPlace { Key = y.key, At = new MapPoint((int)math.round(y.at.x), (int)math.round(y.at.y)), Work = work };
            }

            var ends = new List<(long id, MapPoint at)>();
            var edges = new Dictionary<long, float2>();
            foreach ((long id, float x, float z) end in TransportEditor.MapEdgeEnds(em, Core.Roads.Lanes.TrackNetwork.Rail))
            {
                ends.Add((end.id, new MapPoint((int)math.round(end.x), (int)math.round(end.z))));
                edges[end.id] = new float2(end.x, end.z);
            }

            var parcelStops = new Dictionary<long, PlatformStop?>();
            BusLineInput Input(int number, long yard, long end, int count, int headway)
            {
                BusLineInput input = FreightInput(number, yard, at[yard], trains.TryGetValue(yard, out string train) ? train : RailFreight.TypeId, edges[end], count, headway);
                // Each train of a terminal on a track of its own (#1760).
                if (terminals.TryGetValue(yard, out Core.Freight.TerminalModel drawn)) input.Stands = Core.Freight.TerminalStands.Tracks(drawn, Core.Freight.FreightTrackRules.Current);
                // A parcel train calls at its platform (#1363).
                if (!parcelStops.TryGetValue(yard, out PlatformStop? calls)) parcelStops[yard] = calls = terminals.TryGetValue(yard, out Core.Freight.TerminalModel work) ? Freight.FreightQueries.ParcelStop(em, work) : null;
                if (calls.HasValue) input.Platforms[yard] = (calls.Value, null);
                return input;
            }

            var used = new HashSet<int>();
            foreach (BusLineInput input in lines) used.Add(input.Number);
            // Whether trains run between the two does not depend on the line's number: any stands in for it.
            List<Core.Freight.FreightLinePlan> plan = Core.Freight.WagonloadPlan.Lines(yards.ConvertAll(Place), stations.ConvertAll(Place), ends, used,
                (yard, end) => at.ContainsKey(yard) ? BusService.Reachable(sim, Input(RailFreight.LineNumberFor(end), yard, end, 1, RailFreight.HeadwaySeconds), out _, out _) : sorting.TrainsTo(sim, yard, end, edges[end]) != null,
                // A rolling road (#1363, TransportSystem.RollingRoad.cs): its own train, from its ramp.
                (yard, end) => rolling.TryGetValue(yard, out RollingRoadTerminal t)
                    && BusService.Reachable(sim, AsRollingRoad(Input(RailFreight.LineNumberFor(end), yard, end, 1, RailFreight.HeadwaySeconds), t, RailFreight.HeadwaySeconds), out _, out _),
                sorting.Sorted.ConvertAll(s => s.yard), (terminal, yard) => sorting.Trips(sim, terminals[terminal], at[terminal], yard), sorting.StaysDirect, sorting.TooLong);
            foreach (Core.Freight.FreightLinePlan p in plan)
            {
                if (p.Leg != Core.Freight.WagonloadLeg.Direct)
                {
                    lines.Add(p.Leg == Core.Freight.WagonloadLeg.Trip ? sorting.Trip(terminals[p.Yard], at[p.Yard], p) : sorting.Through(sim, p, edges[p.End]));
                    continue;
                }

                BusLineInput input = Input(p.Number, p.Yard, p.End, p.Trains, p.HeadwaySeconds);
                input.Service = p.Service;
                if (p.Service == Core.Freight.TerminalServiceKind.RollingRoad) AsRollingRoad(input, rolling[p.Yard], RollingRoadHeadway(p, rolling[p.Yard], edges[p.End]));
                lines.Add(input);
            }

            PublishRollingRoads(plan, rolling, edges);
        }

        /// <summary>
        /// Where freight trains load and unload: the freight yards (#208) into
        /// <paramref name="yards"/> (by key), <paramref name="info"/> (their sidings,
        /// handling and lorry gates) and <paramref name="trains"/> (the type id of
        /// the train each sends out, #919) and <paramref name="timber"/> (the train
        /// each sends instead when most goods waiting are timber, #939); returns the
        /// rail stations that stand in where no yard is in reach, by key, nearest the
        /// middle of the map first.
        /// </summary>
        static List<(long key, float2 at)> FreightYards(EntityManager em, TrafficSim sim, Dictionary<Entity, long> keys, List<(long key, float2 at)> yards, Dictionary<long, FreightYard> info, Dictionary<long, string> trains,
            Dictionary<long, TransitVehicleType> timber, Dictionary<long, Core.Freight.TerminalModel> terminals)
        {
            var stations = new List<(long key, float2 at)>();
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || !keys.TryGetValue(e, out long key))
                {
                    continue;
                }

                if (type.IsFreightYard)
                {
                    if (terminals.ContainsKey(key)) continue; // converted (#1363): its drawn terminal serves
                    float2 gate = f.LorryGate(type);
                    TransitVehicleType train = YardTrain(em, e, sim);
                    yards.Add((key, f.Position.xz));
                    info[key] = FreightYard.Of(type, new MapPoint((int)math.round(gate.x), (int)math.round(gate.y)), train.LengthMetres);
                    trains[key] = train.Id;
                    TransitVehicleType logs = TimberTrain(em, e, sim);
                    if (logs != null && logs.Id != train.Id) timber[key] = logs;
                }
                else if (type.Kind == TransportFacilityKind.RailStation)
                {
                    stations.Add((key, f.Position.xz));
                    // A station on a vacuum tube (#1228) stands in for a yard with the tube's own container train.
                    YardTrack track = TrackAt(sim, f, type);
                    if (track.OwnTrains && FreightTrains.DefaultTrain(Core.Assets.AssetCatalog.Current, track, CalendarMsOf(em)) is TransitVehicleType tube) trains[key] = tube.Id;
                }
            }

            yards.Sort((a, b) => a.key.CompareTo(b.key));
            stations.Sort((a, b) =>
            {
                float da = math.lengthsq(a.at), db = math.lengthsq(b.at);
                return da != db ? da.CompareTo(db) : a.key.CompareTo(b.key);
            });
            return stations;
        }

        /// <summary>
        /// The train a freight yard sends out (#919): the locomotive and wagons the player chose
        /// (<see cref="FreightYardTrain"/>) while both are loaded, else the container train
        /// (<see cref="RailFreight.Train"/>). Whether it can run to the map edge is the service's to find.
        /// </summary>
        public static TransitVehicleType YardTrain(EntityManager em, Entity yard) => YardTrain(em, yard, null);

        /// <summary>
        /// The same, knowing the track (#1228): a yard on a vacuum tube whose player chose
        /// no train sends the tube's own container train (<see cref="FreightTrains.DefaultTrain"/>).
        /// </summary>
        public static TransitVehicleType YardTrain(EntityManager em, Entity yard, TrafficSim sim)
        {
            if (!em.HasComponent<FreightYardTrain>(yard))
            {
                if (sim == null) return RailFreight.Train;
                YardTrack track = TrackOf(em, yard, sim);
                return (track.OwnTrains ? FreightTrains.DefaultTrain(Core.Assets.AssetCatalog.Current, track, CalendarMsOf(em)) : null) ?? RailFreight.Train;
            }

            FreightYardTrain chosen = em.GetComponentData<FreightYardTrain>(yard);
            Core.Assets.AssetCatalog catalog = Core.Assets.AssetCatalog.Current;
            Core.Assets.CatalogAsset loco = catalog?.Find(chosen.Locomotive.ToString());
            Core.Assets.CatalogAsset wagon = catalog?.Find(chosen.Wagons.ToString());
            if (!FreightTrains.IsLocomotive(loco?.Definition) || !FreightTrains.IsWagon(wagon?.Definition)) return RailFreight.Train;
            return FreightTrains.Make(loco, wagon) ?? RailFreight.Train;
        }

        /// <summary>
        /// The train a freight yard sends when most goods waiting there are timber
        /// (#939, <see cref="FreightTrains.TimberTrain"/>): the stanchion wagon for
        /// its track's gauge, behind the player's locomotive when it fits; null when
        /// there is none on that gauge.
        /// </summary>
        public static TransitVehicleType TimberTrain(EntityManager em, Entity yard, TrafficSim sim)
        {
            Core.Assets.AssetCatalog catalog = Core.Assets.AssetCatalog.Current;
            if (catalog == null) return null;
            string loco = null, wagons = null;
            if (em.HasComponent<FreightYardTrain>(yard))
            {
                FreightYardTrain chosen = em.GetComponentData<FreightYardTrain>(yard);
                loco = chosen.Locomotive.ToString();
                wagons = chosen.Wagons.ToString();
            }

            return FreightTrains.TimberTrain(catalog, TrackOf(em, yard, sim), loco, wagons, CalendarMsOf(em));
        }

        /// <summary>The game's date and time now, for what is on sale; null with no clock.</summary>
        static long? CalendarMsOf(EntityManager em)
        {
            using EntityQuery clock = em.CreateEntityQuery(typeof(SimClock));
            return clock.TryGetSingleton(out SimClock c) ? c.CalendarMs : (long?)null;
        }

        /// <summary>
        /// The track a freight yard's trains work on (#919): the gauge and power the
        /// player set on its card (<see cref="FreightYardTrack"/>), else the track
        /// nearest it (<see cref="TrackAt"/>). A yard on a vacuum tube (#1228) is
        /// always the tube's: its gauge and power are the guideway's, not the player's.
        /// </summary>
        public static YardTrack TrackOf(EntityManager em, Entity yard, TrafficSim sim)
        {
            TransportFacility facility = em.GetComponentData<TransportFacility>(yard);
            YardTrack near = TrackAt(sim, facility, TransportCatalog.Type(facility.Type.ToString()));
            if (near.OwnTrains || !em.HasComponent<FreightYardTrack>(yard)) return near;
            return em.GetComponentData<FreightYardTrack>(yard).Track;
        }

        static Core.Traffic.TrafficNetwork s_LocatorNetwork;
        static int s_LocatorLanes = -1;
        static LaneLocator s_Locator;

        /// <summary>
        /// The track at a freight yard (#919): the gauge and power of the main-line or commuter
        /// track nearest its front (which faces the railway), within <see cref="BusService.DepotReach"/>,
        /// or a vacuum tube there (#1228, <see cref="YardTrack.Kind"/>), whose own container
        /// trains work it; unwired track of the rules' main-line gauge when there is none.
        /// </summary>
        public static YardTrack TrackAt(TrafficSim sim, in TransportFacility facility, TransportFacilityType type)
        {
            Core.Rail.RailRules rules = Core.Rail.RailRules.Current;
            Core.Traffic.TrafficNetwork network = sim?.Network;
            return network == null || type == null ? YardTrack.Unwired(rules) : TrackNear(network, facility.Entrance(type));
        }

        /// <summary>The same nearest a point, for a drawn terminal's loading place (#1363).</summary>
        static YardTrack TrackNear(Core.Traffic.TrafficNetwork network, float2 at)
        {
            Core.Rail.RailRules rules = Core.Rail.RailRules.Current;
            if (s_Locator == null || s_LocatorNetwork != network || s_LocatorLanes != network.Lanes.Count)
            {
                s_Locator = new LaneLocator(network);
                s_LocatorNetwork = network;
                s_LocatorLanes = network.Lanes.Count;
            }

            foreach (var (lane, _, _) in s_Locator.Nearby(at, Core.Traffic.TravelMode.Train, BusService.DepotReach))
            {
                Core.Traffic.Lane l = network.Lanes[lane];
                if (l.Kind != Core.Traffic.LaneKind.Rail || l.RailKind == 0) continue;
                var kind = (Core.Rail.RailKind)(l.RailKind - 1);
                if (TrainRoutes.OwnFreightTrack(kind)) return new YardTrack(l.GaugeMm > 0 ? l.GaugeMm : rules.Kind(kind).GaugeMm, false, false, default, kind);
                if (kind != Core.Rail.RailKind.Heavy && kind != Core.Rail.RailKind.Commuter) continue;
                return new YardTrack(l.GaugeMm > 0 ? l.GaugeMm : rules.Kind(Core.Rail.RailKind.Heavy).GaugeMm, l.Wired, l.ThirdRail, l.Power);
            }

            return YardTrack.Unwired(rules);
        }

        readonly HashSet<int> m_Cut = new HashSet<int>();
        readonly List<(int line, string reason)> m_NewlyCut = new List<(int, string)>();
        readonly List<int> m_Restored = new List<int>();

        /// <summary>
        /// Puts a suspended line's cut leg in words (the depot, or a stop by its
        /// place in the line) and notes which lines were cut or opened again by
        /// this rebuild, for the news on the next update.
        /// </summary>
        /// <summary>Set when a saved game was read: the lines it finds stopped by a power system are told in one notice, not one each.</summary>
        bool m_AfterLoad;
        readonly List<int> m_PowerStopped = new List<int>();

        /// <summary>
        /// A saved game was loaded: its rail lines that cannot run for want of a power system (wave 5 gave trains and
        /// track one; an old line may cross a stretch its trains cannot use) are told in one notice that opens the first.
        /// </summary>
        public void ExpectPowerStops()
        {
            m_AfterLoad = true;
            m_PowerStopped.Clear();
            ForgetStanding();
        }

        void DescribeCuts(Dictionary<Entity, long> keys, bool trafficBuilt)
        {
            EntityManager em = EntityManager;
            var cutNow = new HashSet<int>();
            foreach ((Entity e, BusLine line) in TransportEditor.Lines(em))
            {
                BusService.Line running = Buses.LineByNumber(line.Number);
                if (running == null || !running.Suspended)
                {
                    continue;
                }

                var stops = new List<long>();
                foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true)) stops.Add(keys.TryGetValue(s.Stop, out long k) ? k : 0);
                long depotKey = keys.TryGetValue(line.Depot, out long dk) ? dk : 0;
                // TRANSLATORS: "the depot": A text in the transport system. Short text: keep the translation short too | "stop {0}": A text in the transport system. {0} is the index of
                string Name(long key) => key == depotKey ? Translations.T("the depot") : CoachLinks.IsEdgeKey(key) ? Translations.T("the edge of the map") : Translations.T("stop {0}", stops.IndexOf(key) + 1);
                (long from, long to) = running.CutLeg.Value;
                TransitVehicleType type = TransitVehicleCatalog.Type(line.VehicleTypeId);
                // TRANSLATORS: A text in the transport system. Short text: keep the translation short too
                // What the system calls its vehicles (#434: vehicles_name), buses when it says nothing.
                string vehicles = type != null && TransitSystems.Of(type.Mode).VehiclesName is string named ? Translations.T(named) : Translations.T("buses");
                bool power = !running.CutPower.IsNone;
                running.CutReason = power
                    ? PowerStops.Reason(vehicles, running.CutPower)
                    : running.CutCornerRadius > 0f // a corner too tight for its trams (#1258)
                        // TRANSLATORS: Why a tram line is stopped. {0} is what the system calls its vehicles, such as "trams"; {1} and {4} are distances such as "12 m"; {2} and {3} are places, such as "stop 2" or "the depot".
                        ? Translations.T("Suspended: its {0} cannot take a corner of {1} radius between {2} and {3}; they need curves of {4} or more.",
                            vehicles, OpenSquare.Core.Setup.DisplayUnits.Length(running.CutCornerRadius), Name(from), Name(to),
                            OpenSquare.Core.Setup.DisplayUnits.Length(running.CurveNeed))
                        : running.CutSteep != null ? SteepStreets.Suspension(vehicles, running.CutSteep, Name(from), Name(to)) // #1339
                        // TRANSLATORS: A text in the transport system. {0} is the vehicles; {1} is the name; {2} is the name
                        : Translations.T("Suspended: its {0} cannot get from {1} to {2}.", vehicles, Name(from), Name(to));
                cutNow.Add(line.Number);
                if (power && m_AfterLoad) m_PowerStopped.Add(line.Number);
                else if (running.CutSteep != null && m_AfterLoad) m_SteepStopped.Add(line.Number);
                else if (!m_Cut.Contains(line.Number)) m_NewlyCut.Add((line.Number, running.CutReason));
            }

            foreach (int n in m_Cut)
            {
                if (!cutNow.Contains(n) && Buses.LineByNumber(n) != null) m_Restored.Add(n);
            }

            m_Cut.Clear();
            m_Cut.UnionWith(cutNow);
            if (trafficBuilt) m_AfterLoad = false;
        }

        /// <summary>News of lines cut off by a road change, and of lines running again.</summary>
        /// <summary>
        /// The service level the city last told the player about (issue #567), basis points;
        /// saved with the runs (<see cref="TransitRunsSaveSection"/> version 5), so a loaded game
        /// does not tell it again.
        /// </summary>
        internal int NoticedServiceLevelBp = ServiceCuts.FullBp;

        /// <summary>
        /// The transport department's share of its costs paid sets how much service the lines run
        /// (<see cref="ServiceCuts"/>, issue #567): under budget, longer headways in proportion.
        /// The budget's level changes with its monthly step, so every machine reads the same; the
        /// player is told when it changes.
        /// </summary>
        void KeepServiceLevel(long now)
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            int level = ServiceCuts.LevelBp(budget?.ServiceLevelBp(Departments.Transport) ?? ServiceCuts.FullBp);
            Buses.ServiceLevelBp = level;
            if (level == NoticedServiceLevelBp)
            {
                return;
            }

            if (ServiceCuts.Cuts(level))
            {
                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning, Translations.T("Public transport cut back"),
                    // TRANSLATORS: A text in the transport system. {0} is the level
                    Translations.T("The transport department can pay {0} % of its costs: the lines run less often, {0} % of their service.", level / 100));
            }
            else
            {
                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Info, Translations.T("Public transport back to its full service"));
            }

            NoticedServiceLevelBp = level;
        }

        int m_StopsMoved;
        readonly List<string> m_StopsLeft = new List<string>();

        /// <summary>
        /// What loading an older game did with its stops below decks (issue #824,
        /// <see cref="TransportEditor.MoveStopsToTheirDecks"/>); told once, on the
        /// next update. Replaces what an earlier load found.
        /// </summary>
        public void ReportMovedStops(int moved, IReadOnlyList<string> left)
        {
            m_StopsMoved = moved;
            m_StopsLeft.Clear();
            m_StopsLeft.AddRange(left);
        }

        void NotifyMovedStops(long now)
        {
            if (m_StopsMoved > 0)
            {
                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Info, Translations.T("Bus stops moved to their decks"),
                    // TRANSLATORS: A text in the transport system. {0} is the stops moved
                    Translations.T("Bus stops that stood below a bridge or above a tunnel now stand on its road: {0}.", m_StopsMoved));
            }

            if (m_StopsLeft.Count > 0)
            {
                var why = new List<string>();
                foreach (string reason in m_StopsLeft)
                {
                    if (!why.Contains(Translations.T(reason))) why.Add(Translations.T(reason));
                }

                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning, Translations.T("Bus stops left below a deck"),
                    // TRANSLATORS: A text in the transport system. {0} is the count; {1} is a list of names, joined with commas
                    Translations.T("Bus stops below a deck that takes no stop were left where they were: {0}. {1}", m_StopsLeft.Count, string.Join(" ", why)));
            }

            m_StopsMoved = 0;
            m_StopsLeft.Clear();
        }

        /// <summary>One notice for a loaded game's lines stopped by a power system; it opens the first of them.</summary>
        void NotifyPowerStops(long now)
        {
            if (m_PowerStopped.Count == 0) return;
            m_PowerStopped.Sort();
            NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning, Translations.T("Lines stopped by their power system"),
                PowerStops.NoticeBody(m_PowerStopped),
                actions: new[] { NoticeAction.Line(m_PowerStopped[0], Translations.Mark("Open the first line")) });
            m_PowerStopped.Clear();
        }

        void NotifyCuts(long now)
        {
            foreach ((int line, string reason) in m_NewlyCut)
            {
                if (CutByDamage(line))
                {
                    NotifyCutByDamage(now, line, reason); // #1816: suspend it, or split it in two
                    continue;
                }

                // TRANSLATORS: A text in the transport system. {0} is the line
                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning, Translations.T("Line {0} suspended", line), reason);
            }

            foreach (int line in m_Restored)
            {
                // TRANSLATORS: A text in the transport system. {0} is the line
                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Info, Translations.T("Line {0} is running again", line));
            }

            m_NewlyCut.Clear();
            m_Restored.Clear();

            foreach (int line in m_NewlyUnfed)
            {
                // TRANSLATORS: A text in the transport system. {0} is the line
                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning, Translations.T("Line {0} has no power feed", line),
                    ThirdRailStops
                        ? Translations.T("Its depot is not connected to the electricity network, so its trains stand. Connect the depot with a power line.")
                        : Translations.T("Its depot is not connected to the electricity network. The line still runs; connect the depot with a power line."),
                    actions: FeedActions(line));
            }

            m_NewlyUnfed.Clear();
        }

        readonly Dictionary<int, Entity> m_LineDepot = new Dictionary<int, Entity>();
        readonly Dictionary<int, Entity> m_ThirdRailLines = new Dictionary<int, Entity>();
        readonly Dictionary<int, int> m_ThirdRailMisses = new Dictionary<int, int>();
        readonly List<int> m_NewlyUnfed = new List<int>();

        /// <summary>Checks of a third-rail line's depot (every few seconds) without a feed before the line is told so.</summary>
        const int ThirdRailChecksBeforeWarning = 3;

        /// <summary>
        /// Whether third-rail lines stop without a feed (#1373, X19): true in a new game; false after loading a game whose
        /// <c>transport.runs</c> section is older than version 7 (it warns instead), and kept in version 7 saves.
        /// </summary>
        internal bool ThirdRailStops
        {
            get => Buses.ThirdRailStops;
            set => Buses.ThirdRailStops = value;
        }

        /// <summary>
        /// Third-rail lines run whether or not their depot is connected to the city's grid (#1373, X19: old games' metros had no
        /// feed to lose), but their depot draws like a wire's, so a depot that stays unconnected for a few checks is warned of
        /// once, until it is connected.
        /// </summary>
        void CheckThirdRailFeeds(EntityManager em)
        {
            foreach (KeyValuePair<int, Entity> kv in m_ThirdRailLines)
            {
                if (DepotPowered(em, kv.Value))
                {
                    m_ThirdRailMisses.Remove(kv.Key);
                    continue;
                }

                int misses = m_ThirdRailMisses.TryGetValue(kv.Key, out int n) ? n + 1 : 1;
                m_ThirdRailMisses[kv.Key] = System.Math.Min(misses, ThirdRailChecksBeforeWarning + 1);
                if (misses == ThirdRailChecksBeforeWarning) m_NewlyUnfed.Add(kv.Key);
            }

            // A line taken away forgets its count.
            var gone = new List<int>();
            foreach (int line in m_ThirdRailMisses.Keys)
            {
                if (!m_ThirdRailLines.ContainsKey(line)) gone.Add(line);
            }

            foreach (int line in gone) m_ThirdRailMisses.Remove(line);
        }
        readonly Dictionary<Entity, (float3 at, long watts)> m_Traction = new Dictionary<Entity, (float3, long)>();
        ulong m_NextTractionTick;

        /// <summary>
        /// Tells the utility system what each tram and trolleybus depot draws
        /// for its lines' wires (every few seconds), and each battery bus depot
        /// and terminus charger what its plugs draw (#189); and the lines whether
        /// their depot's feed has power.
        /// </summary>
        void KeepTraction()
        {
            EntityManager em = EntityManager;
            ulong tick = SystemAPI.GetSingleton<SimClock>().Tick;
            if (tick >= m_NextTractionTick)
            {
                m_NextTractionTick = tick + (ulong)(5 * SimConstants.TicksPerSecond);
                m_Traction.Clear();
                m_LineDepot.Clear();
                m_ThirdRailLines.Clear();
                foreach ((Entity _, BusLine line) in TransportEditor.Lines(em))
                {
                    TransitVehicleType type = TransitVehicleCatalog.Type(line.VehicleTypeId);
                    if (em.Exists(line.Depot) && em.HasComponent<TransportFacility>(line.Depot) && LineHasBatteries(line.Number, type))
                    {
                        // Battery buses: the depot's plugs (#189).
                        long plugs = DepotChargingWatts(line.Number);
                        float3 depotAt = em.GetComponentData<TransportFacility>(line.Depot).Position;
                        m_Traction[line.Depot] = m_Traction.TryGetValue(line.Depot, out (float3 at, long watts) bd) ? (depotAt, bd.watts + plugs) : (depotAt, plugs);
                    }

                    if (type == null || !type.DrawsFromGrid || !em.Exists(line.Depot) || !em.HasComponent<TransportFacility>(line.Depot))
                    {
                        continue;
                    }

                    // A third-rail line loads the grid like a wire (#1373). In a new game it stands without a feed like a tram; in a game
                    // saved before that its metros had none to lose (ThirdRailStops), so its unconnected depot gets only the warning.
                    if (Traction.StandsWithoutFeed(type, ThirdRailStops)) m_LineDepot[line.Number] = line.Depot;
                    if (type.UsesThirdRail && !OnNationalGrid(em, line.Depot)) m_ThirdRailLines[line.Number] = line.Depot;
                    // A maglev's or vacuum tube's guideway (#420) is fed from the city's grid along it, whoever owns the line.
                    bool guideway = Traction.GuidewayWatts(type, 1) > 0;
                    if (!guideway && OnNationalGrid(em, line.Depot))
                    {
                        continue; // Fed by the railway's own substations, not the city's network.
                    }

                    BusService.Line running = Buses.LineByNumber(line.Number);
                    int out_ = running == null || running.HeadwayNow <= 0 ? 0 : running.Runs.Count;
                    long watts = guideway ? Traction.GuidewayWatts(type, out_) : Traction.LineWatts(type, out_);
                    float3 at = em.GetComponentData<TransportFacility>(line.Depot).Position;
                    m_Traction[line.Depot] = m_Traction.TryGetValue(line.Depot, out (float3 at, long watts) d) ? (at, d.watts + watts) : (at, watts);
                }

                AddChargerLoads(em);
                AddDepotLoads(em);
                var loads = new List<(Entity, float3, long)>();
                foreach (KeyValuePair<Entity, (float3 at, long watts)> kv in m_Traction)
                {
                    loads.Add((kv.Key, kv.Value.at, kv.Value.watts));
                }

                // Ski runs' snow guns while they make snow (#426): worked out again from the weather, not saved here.
                var snow = new Dictionary<Entity, (float3 at, long watts)>();
                SkiRunEditor.AddSnowmakingLoads(em, snow);
                foreach (KeyValuePair<Entity, (float3 at, long watts)> kv in snow)
                {
                    loads.Add((kv.Key, kv.Value.at, kv.Value.watts));
                }

                TractionPower.SetLoads(loads);
                CheckThirdRailFeeds(em);
                CheckWireFeeds(em); // #1338
            }

            foreach (KeyValuePair<int, Entity> kv in m_LineDepot)
            {
                Buses.SetPowered(kv.Key, DepotPowered(em, kv.Value));
            }
        }

        /// <summary>
        /// Whether a depot's trains draw on the national grid: a train depot of
        /// a railway the state or region runs, fed by its own traction
        /// substations rather than the city's network.
        /// </summary>
        static bool OnNationalGrid(EntityManager em, Entity depot)
        {
            if (!em.HasComponent<TransportFacility>(depot)) return false;
            TransportFacilityType type = TransportCatalog.Type(em.GetComponentData<TransportFacility>(depot).Type.ToString());
            // A depot's system's owner (#433): a city's metro or combined metro and tram site is on the city's grid.
            return type?.Kind == TransportFacilityKind.RailDepot &&
                   (type.Yards == null ? TransportRules.Current.RailOwner : TransportRules.Current.OwnerOf(type)) != TransportOwner.Municipal;
        }

        /// <summary>
        /// Depots' own draw (#433): workshops, washing plant, stabling heat and
        /// lighting, their type's <see cref="TransportFacilityType.PowerKw"/>, from
        /// the city's grid, on top of any wires they feed.
        /// </summary>
        void AddDepotLoads(EntityManager em)
        {
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || type.PowerKw <= 0) continue;
                long watts = type.PowerKw * 1000L;
                m_Traction[e] = m_Traction.TryGetValue(e, out (float3 at, long watts) d) ? (d.at, d.watts + watts) : (f.Position, watts);
            }
        }

        /// <summary>Whether a depot's lines have power: the national grid's for the state's railways, else its feed from the city's network.</summary>
        static bool DepotPowered(EntityManager em, Entity depot) => OnNationalGrid(em, depot) || TractionPower.IsPowered(depot);

        readonly List<(string line, long cents)> m_Income = new List<(string, long)>();
        readonly List<(string line, long cents)> m_Costs = new List<(string, long)>();

        /// <summary>Budget line of the city's own transit vehicles' fixed yearly costs (maintenance growing with age, insurance), paid monthly.</summary>
        public const string FleetId = "transit.fleet";

        // Fares in, running costs and concession payments out, as the buses earn and spend them.
        void PayTransit()
        {
            BookStateMoney(); // the state's lines: to its ledger, not the town's budget (#893)
            BookCompanyMoney(); // each operator's company's own books (#1411)
            m_Income.Clear();
            m_Costs.Clear();
            Buses.TakeMoney(m_Income, m_Costs);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null)
            {
                return;
            }

            foreach ((string line, long cents) in m_Income)
            {
                budget.Receive(line, cents);
            }

            foreach ((string line, long cents) in m_Costs)
            {
                budget.Pay(line, cents);
            }
        }

        /// <summary>
        /// The fixed costs a month of every vehicle the municipality's own company
        /// owns, in service, spare or idle: yearly maintenance growing with its age,
        /// and insurance, cents. (Vehicles are bought outright, so no leasing.)
        /// </summary>
        long FleetMonthlyCents()
        {
            long day = Today();
            long total = 0;
            foreach (FleetVehicle v in Fleet.Vehicles)
            {
                if (PaidByCity(v.OperatorId))
                {
                    total += FleetEconomics.YearlyFixedCents(v, day);
                }
            }

            return total / 12;
        }

        /// <summary>Whether the municipality pays for (and is paid for) an operator's vehicles: its own company's.</summary>
        public static bool PaidByCity(string operatorId) => TransitRules.Current.Operator(operatorId)?.Kind == OperatorKind.Municipal;

        long Today()
        {
            using EntityQuery query = EntityManager.CreateEntityQuery(typeof(SimClock));
            return query.TryGetSingleton(out SimClock clock) ? Core.Calendar.GameCalendar.DayNumber(clock.CalendarMs) : 0;
        }

        long TodayMs()
        {
            using EntityQuery query = EntityManager.CreateEntityQuery(typeof(SimClock));
            return query.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
        }

        /// <summary>
        /// Gives the lines (<see cref="m_Demands"/>) their vehicles, buying what
        /// they lack: the municipality pays for its own company's, when the
        /// calendar offers the type and the city can afford it; other operators
        /// buy their own. Free in the scenario editor and when handing over a
        /// game saved before fleets.
        /// </summary>
        Dictionary<int, List<int>> ReconcileFleet(long day)
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            bool free = m_HandOver || GameSession.IsScenarioEditor;
            bool noBuying = m_JustLoaded;
            m_JustLoaded = false;
            long calendarMs = TodayMs();
            int newest = NewestFleetNumber();
            Dictionary<int, List<int>> service = Fleet.Reconcile(m_Demands, day, (type, op) =>
            {
                if (noBuying)
                {
                    // Lines rebuilt on a loaded game: what was short stays short until the next daily step, as it would have without the save.
                    return false;
                }

                if (free)
                {
                    return true;
                }

                if (!TransitVehicleCatalog.Offered(type, calendarMs))
                {
                    return false; // Out of production: the line runs what it has.
                }

                if (!PaidByCity(op))
                {
                    // Its company buys it: out of its own cash, played or not (#1411).
                    return CompanyBuys(op, type.PurchaseCents, townPaid: false);
                }

                if (budget == null)
                {
                    return true;
                }

                if (!budget.CanAfford(type.PurchaseCents))
                {
                    return false;
                }

                budget.Pay(VehiclePurchaseLine, type.PurchaseCents);
                CompanyBuys(op, type.PurchaseCents, townPaid: true);
                return true;
            });
            if (!free && !noBuying) BookStateTrains(newest); // the national operator's trains: to the state's ledger (#893)
            m_HandOver = false;
            m_Upkeep = -1;
            return service;
        }

        /// <summary>
        /// Each tick: credits the vehicles with the distance they ran (a battery
        /// bus spends its charge) and charges battery buses at their depots and
        /// termini (<see cref="KeepBatteries"/>, #189). Once a
        /// calendar day: steps the fleet (wear, breakdowns, repairs), pays the
        /// repairs of the city's own vehicles, and gives the lines spares for
        /// vehicles that broke down (or back the repaired ones); a line that
        /// must run fewer, or can run more again, has its runs rebuilt.
        /// </summary>
        void KeepFleet(SimClock clock)
        {
            m_Odometer.Clear();
            Buses.TakeOdometer(m_Odometer);
            int climate = ClimatePermille();
            foreach ((int vehicle, long metres) in m_Odometer)
            {
                Fleet.AddMetres(vehicle, metres, climate);
            }

            long day = Core.Calendar.GameCalendar.DayNumber(clock.CalendarMs);
            bool batteries = KeepBatteries(clock.CalendarMs);
            if (day == Fleet.LastDay)
            {
                // A battery bus taken off the road to charge, or back: its line takes a spare, or it back.
                if (batteries) Reassign(day);
                return;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            bool maintained = (budget?.ServiceLevelBp(Departments.Transport) ?? EconomyMath.BasisPoints) >= MaintainedBp;
            m_FleetEvents.Clear();
            bool changed = Fleet.Step(day, clock.WorldSeed, maintained, m_FleetEvents);
            foreach (FleetEvent e in m_FleetEvents)
            {
                if (e.Kind == FleetEventKind.BrokeDown && e.Cents > 0 && budget != null && PaidByCity(e.OperatorId))
                {
                    budget.Pay(VehicleRepairLine, e.Cents);
                }
            }

            BookStateFleet(day, clock.CalendarMs, m_FleetEvents); // the national operator's repairs and monthly upkeep (#893)
            KeepCompanies(day, clock.CalendarMs, m_FleetEvents); // companies' repairs, fleets and monthly settlement (#1411)

            bool renewed = RenewWornVehicles(day, clock.CalendarMs, budget);
            renewed |= RenewCompanies(day, clock.CalendarMs); // concessionaires' own rules (#1412)

            // Older vehicles cost more to maintain: the monthly line follows their ages.
            m_Upkeep = -1;
            if (changed || renewed || batteries || Fleet.Short.Count > 0)
            {
                Reassign(day);
            }
        }

        /// <summary>
        /// Auto-replace (issue #719, <see cref="TransitFleet.Renew"/>): the
        /// city's own worn vehicles that have a rule are sold and the chosen
        /// model bought in their place, while it is on sale and affordable.
        /// A line whose mix of types moved takes it at once (so the same
        /// reconcile gives it its vehicles), and its runs are rebuilt.
        /// </summary>
        bool RenewWornVehicles(long day, long calendarMs, MunicipalBudget budget)
        {
            if (Fleet.Renewals.Count == 0)
            {
                return false;
            }

            bool free = GameSession.IsScenarioEditor;
            var moved = new List<int>();
            int sold = Fleet.Renew(day, m_Demands, PaidByCity,
                (line, model) => TransportEditor.RenewalFits(EntityManager, line.Line, line.TypeId, model),
                model =>
                {
                    if (free) return true;
                    if (!TransitVehicleCatalog.Offered(model, calendarMs)) return false;
                    if (budget == null) return true;
                    if (!budget.CanAfford(model.PurchaseCents)) return false;
                    budget.Pay(VehiclePurchaseLine, model.PurchaseCents);
                    CompanyBuys(TransitOperator.MunicipalId, model.PurchaseCents, townPaid: true); // its books mirror the town's (#1411)
                    return true;
                },
                (vehicle, cents) =>
                {
                    if (free) return;
                    budget?.Receive(VehicleSalesLine, cents);
                    CompanySells(vehicle.OperatorId, cents);
                },
                moved);
            foreach (FleetDemand d in m_Demands)
            {
                if (moved.Contains(d.Line)) TransportEditor.SetLineTypes(EntityManager, d.Line, d.TypeId, d.Mix);
            }

            return sold > 0;
        }

        /// <summary>
        /// Sets what replaces the city's worn vehicles of a type (issue #719;
        /// null or empty: they are kept), or another operator's (issue #1412). Returns null, or why not.
        /// </summary>
        public string SetRenewal(string fromType, string toType, string operatorId = null)
        {
            bool own = operatorId == null || PaidByCity(operatorId);
            if (!own && TransitRules.Current.Operator(operatorId)?.Kind != OperatorKind.Concession)
            {
                return Translations.Mark("There is no such operator.");
            }

            TransitVehicleType from = TransitVehicleCatalog.Type(fromType);
            if (from == null)
            {
                return Translations.Mark("There is no such vehicle.");
            }

            if (string.IsNullOrEmpty(toType))
            {
                Rule(null);
                return null;
            }

            TransitVehicleType to = TransitVehicleCatalog.Type(toType);
            if (to == null)
            {
                return Translations.Mark("There is no such vehicle.");
            }

            if (!TransportEditor.MixFits(from, to))
            {
                return Translations.Mark("That vehicle cannot take the other's place: it needs the same kind of vehicle, track and wires.");
            }

            if (!GameSession.IsScenarioEditor && !TransitVehicleCatalog.Offered(to, TodayMs()))
            {
                return Translations.Mark("That vehicle is not on sale now.");
            }

            Rule(to.Id);
            return null;

            void Rule(string model)
            {
                if (own) Fleet.SetRenewal(from.Id, model);
                else Core.Politics.CompanyTerms.Current.SetRenewal(operatorId, from.Id, model);
            }
        }

        /// <summary>Lines take spares (or buy what they lack) without a rebuild while each runs as many vehicles as before.</summary>
        void Reassign(long day)
        {
            Dictionary<int, List<int>> service = ReconcileFleet(day);
            foreach (KeyValuePair<int, List<int>> kv in service)
            {
                BusService.Line line = Buses.LineByNumber(kv.Key);
                if (line == null || kv.Value == null)
                {
                    continue;
                }

                if (kv.Value.Count != line.Runs.Count)
                {
                    m_FleetDirty = true;
                }
                else
                {
                    var types = new List<string>(kv.Value.Count);
                    TypesOf(kv.Value, types);
                    Buses.SetVehicles(kv.Key, kv.Value, types);
                }
            }
        }

        /// <summary>The type of each fleet vehicle, in order (a mixed fleet's runs each take their vehicle's, #190).</summary>
        void TypesOf(List<int> vehicles, List<string> into)
        {
            foreach (int id in vehicles) into.Add(Fleet.Find(id)?.TypeId);
        }

        /// <summary>
        /// Sells fleet vehicles: the municipality is paid what its own are worth
        /// (their price down their depreciation curve). A line that loses one
        /// buys a new one in its place, so selling an old in-service vehicle
        /// replaces it. Returns the vehicles sold and what they fetched.
        /// </summary>
        public (int sold, long cents) SellVehicles(IEnumerable<int> ids)
        {
            long day = Today();
            MunicipalBudget budget = EconomySession.Current?.Budget;
            int sold = 0;
            long total = 0;
            foreach (int id in new SortedSet<int>(ids))
            {
                FleetVehicle v = Fleet.Find(id);
                if (v == null)
                {
                    continue;
                }

                bool city = PaidByCity(v.OperatorId);
                string op = v.OperatorId;
                long value = Fleet.Sell(id, day);
                sold++;
                CompanySells(op, value); // its company's books (#1411)
                if (city)
                {
                    total += value;
                    budget?.Receive(VehicleSalesLine, value);
                }
            }

            if (sold > 0)
            {
                m_FleetDirty = true;
                m_Upkeep = -1;
            }

            return (sold, total);
        }

        /// <summary>
        /// Buys vehicles of a type for an operator's fleet, idle until a line of
        /// that type takes them. Refused (with the reason) when the calendar
        /// does not offer the type or the city cannot afford them.
        /// </summary>
        public string BuyVehicles(string typeId, string operatorId, int count)
        {
            TransitVehicleType type = TransitVehicleCatalog.Type(typeId);
            if (type == null)
            {
                return Translations.Mark("There is no such vehicle.");
            }

            operatorId ??= TransitOperator.MunicipalId;
            if (TransitRules.Current.Operator(operatorId) == null)
            {
                return Translations.Mark("There is no such operator.");
            }

            if (count <= 0 || count > 100)
            {
                return Translations.Mark("Buy from 1 to 100 vehicles at a time.");
            }

            if (!GameSession.IsScenarioEditor && !TransitVehicleCatalog.Offered(type, TodayMs()))
            {
                return Translations.Mark("That vehicle is not on sale now.");
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            bool pays = budget != null && PaidByCity(operatorId) && !GameSession.IsScenarioEditor;
            if (pays && !budget.CanAfford(type.PurchaseCents * count))
            {
                return Translations.Mark("The city cannot afford it.");
            }

            // Another operator's company pays for its own: out of its cash, played or not (#1411).
            Core.Politics.OrganisationDefinition company = PaidByCity(operatorId) ? null : Economy.CompanyBooks.OfOperator(operatorId);
            if ((Economy.CompanyBooks.OutRefusal(company) ?? Economy.CompanyBooks.CannotAfford(company, type.PurchaseCents * count)) is string companyShort)
            {
                return companyShort;
            }

            long day = Today();
            for (int i = 0; i < count; i++)
            {
                Fleet.Buy(type, operatorId, day);
            }

            if (pays)
            {
                budget.Pay(VehiclePurchaseLine, type.PurchaseCents * count);
            }

            CompanyBuys(operatorId, type.PurchaseCents * count, townPaid: pays); // its company's books (#1411)

            m_FleetDirty = true;
            m_Upkeep = -1;
            return null;
        }

        /// <summary>For saves (<see cref="TransportSaveSection"/>): the fleet.</summary>
        internal void WriteFleet(System.IO.BinaryWriter w) => Fleet.Write(w);

        /// <summary>A loaded game's fleet; with none (saved before fleets), its lines' vehicles are handed over free on the next rebuild.</summary>
        internal void ReadFleet(System.IO.BinaryReader r, int format = TransitFleet.Format)
        {
            if (r == null)
            {
                Fleet.Clear();
                m_HandOver = true;
            }
            else
            {
                Fleet.Read(r, format);
                m_HandOver = false;
                m_JustLoaded = true;
            }

            m_FleetDirty = true;
            m_Upkeep = -1;
        }

        // The economy is replaced on every new game, so check the budget each tick (a reference compare).
        void KeepUpkeep()
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null)
            {
                m_Budget = null;
                return;
            }

            if (budget == m_Budget && m_Upkeep >= 0 && m_UpkeepTerminals == Freight.FreightQueries.Version)
            {
                return;
            }

            m_Budget = budget;
            m_UpkeepTerminals = Freight.FreightQueries.Version;
            m_Upkeep = TransportEditor.MonthlyUpkeepCents(EntityManager) - Freight.FreightTerminalStaff.ReplacedMonthlyCents(EntityManager);
            budget.SetRecurring(UpkeepId, Translations.Mark("Car parks, bus depots and stops"), m_Upkeep);
            budget.SetRecurring(FleetId, Translations.Mark("Transit vehicles: maintenance and insurance"), FleetMonthlyCents() + m_ValidatorMonthlyCents);
        }

        /// <summary>
        /// For saves: the lines cut off now (so a loaded game does not announce them again), and
        /// the wires' load as last worked out and when it is next (see <see cref="KeepTraction"/>).
        /// </summary>
        internal void WriteState(SaveWriter w)
        {
            var cut = new List<int>(m_Cut);
            cut.Sort();
            w.Out.Write(cut.Count);
            foreach (int line in cut)
            {
                w.Out.Write(line);
            }

            w.Out.Write(m_NextTractionTick);
            var lines = new List<int>(m_LineDepot.Keys);
            lines.Sort();
            w.Out.Write(lines.Count);
            foreach (int line in lines)
            {
                w.Out.Write(line);
                w.WriteEntity(m_LineDepot[line]);
            }

            // In the order they were worked out, which is the order they are handed to the utilities.
            w.Out.Write(m_Traction.Count);
            foreach (KeyValuePair<Entity, (float3 at, long watts)> kv in m_Traction)
            {
                w.WriteEntity(kv.Key);
                w.Write(kv.Value.at);
                w.Out.Write(kv.Value.watts);
            }
        }

        /// <summary>Why a line cannot use its depot or its stops (<see cref="LineNeeds.Problem"/>), or null when it can. Untranslated.</summary>
        static string UnusableFacilities(EntityManager em, Entity lineEntity, BusLine line, TransportFacilityType depotType)
        {
            var stops = new List<TransportFacilityType>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(lineEntity, true))
            {
                if (em.Exists(s.Stop) && em.HasComponent<TransportFacility>(s.Stop))
                {
                    stops.Add(TransportCatalog.Type(em.GetComponentData<TransportFacility>(s.Stop).Type.ToString()));
                }
            }

            return LineNeeds.Problem(line.Mode, depotType, stops);
        }

        /// <summary>Lines already told about, so a rebuild does not tell again.</summary>
        readonly HashSet<int> m_Unusable = new HashSet<int>();

        void NoticeUnusable(EntityManager em, BusLine line, float3 at, string reason)
        {
            if (!m_Unusable.Add(line.Number)) return;
            using EntityQuery clockQuery = em.CreateEntityQuery(typeof(SimClock));
            long now = clockQuery.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
            NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning,
                // TRANSLATORS: A text in the transport system. {0} is a value; {1} is a value; {2} is a value
                new Core.Politics.LocalText("{0} {1} does not run: {2}", new Core.Politics.LocalText(LineKinds.Name(line.Mode)), line.Number, new Core.Politics.LocalText(reason)),
                location: at, source: "transport");
        }

        /// <summary>Lines told about that call at stops on both sides with doors on one (#1729), until they do not.</summary>
        readonly HashSet<int> m_OneSided = new HashSet<int>();

        /// <summary>Says once that a line's street was turned to the other side and its vehicles have doors on one (#1729): it keeps running.</summary>
        void NoticeDoors(EntityManager em, Entity lineEntity, BusLine line, float3 at)
        {
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(lineEntity, true)) stops.Add(s.Stop);
            if (TransportEditor.DoorsRefusal(em, stops, TransitVehicleCatalog.Type(line.VehicleTypeId)) is not string doors)
            {
                m_OneSided.Remove(line.Number);
                return;
            }

            if (!m_OneSided.Add(line.Number)) return;
            using EntityQuery clockQuery = em.CreateEntityQuery(typeof(SimClock));
            long now = clockQuery.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
            NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning,
                // TRANSLATORS: A text in the transport system. {0} is a kind of line (Bus, Tram); {1} is its number; {2} is the sentence that says why
                new Core.Politics.LocalText("{0} {1}: {2}", new Core.Politics.LocalText(LineKinds.Name(line.Mode)), line.Number, new Core.Politics.LocalText(doors)),
                location: at, source: "transport");
        }

        /// <summary>Whether the lines have been checked against their depots' yards since the game was loaded (#433).</summary>
        bool m_DepotsChecked;

        /// <summary>
        /// Once after a game loads (#433): lines that run from a depot without a
        /// yard of their kind (a metro line from a train depot, made before
        /// metro trains had depots of their own) keep running, and the player is
        /// told once, so new lines go from the right depot.
        /// </summary>
        void NoticeSharedDepots()
        {
            if (m_DepotsChecked)
            {
                return;
            }

            m_DepotsChecked = true;
            EntityManager em = EntityManager;
            foreach ((Entity _, BusLine line) in TransportEditor.Lines(em))
            {
                if (!em.Exists(line.Depot) || !em.HasComponent<TransportFacility>(line.Depot)) continue;
                TransportFacilityType depot = TransportCatalog.Type(em.GetComponentData<TransportFacility>(line.Depot).Type.ToString());
                TransitVehicleType type = TransitVehicleCatalog.Type(line.VehicleType.ToString());
                if (depot != null && type != null && depot.Yards != null && depot.BayLength > 0f && DepotYards.IndexOf(depot, type.Mode) >= 0 &&
                    !DepotYards.Fits(depot, type.Mode, type.LengthMetres, line.Buses))
                {
                    // A line made before the depot counted bays by train length (#1372): it keeps running, and the player is told once.
                    using EntityQuery lengthClock = em.CreateEntityQuery(typeof(SimClock));
                    long at = lengthClock.TryGetSingleton(out SimClock lengthNow) ? lengthNow.CalendarMs : 0;
                    NotificationFeed.Post(at, NotificationArea.Transport, Importance.Info,
                        // TRANSLATORS: A text in the transport system. {0} is a value; {1} is a value
                        new Core.Politics.LocalText("{0} {1} has trains too long for its depot's bays; it keeps running, but no more trains can be added.",
                            new Core.Politics.LocalText(LineKinds.Name(type.Mode)), line.Number),
                        location: em.GetComponentData<TransportFacility>(line.Depot).Position, source: "transport");
                    continue;
                }

                if (depot == null || type == null || !DepotYards.SharesDepot(type.Mode, depot)) continue;
                using EntityQuery clockQuery = em.CreateEntityQuery(typeof(SimClock));
                long now = clockQuery.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Info,
                    // TRANSLATORS: A text in the transport system. {0} is a value; {1} is a value
                    new Core.Politics.LocalText("{0} {1} runs from a depot without a yard for its trains; it keeps running, but new lines of its kind need their own depot.",
                        new Core.Politics.LocalText(LineKinds.Name(type.Mode)), line.Number),
                    location: em.GetComponentData<TransportFacility>(line.Depot).Position, source: "transport");
            }
        }

        internal void ReadState(SaveReader r)
        {
            m_DepotsChecked = false;
            m_Unusable.Clear();
            m_Cut.Clear();
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                m_Cut.Add(r.In.ReadInt32());
            }

            // The lines were built on the loaded traffic before this was read: their cuts are old news.
            m_NewlyCut.RemoveAll(c => m_Cut.Contains(c.line));
            m_Restored.RemoveAll(n => m_Cut.Contains(n));
            m_NextTractionTick = r.In.ReadUInt64();
            m_LineDepot.Clear();
            count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                int line = r.In.ReadInt32();
                m_LineDepot[line] = r.ReadEntity();
            }

            m_Traction.Clear();
            var loads = new List<(Entity, float3, long)>();
            count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity depot = r.ReadEntity();
                float3 at = r.ReadFloat3();
                long watts = r.In.ReadInt64();
                m_Traction[depot] = (at, watts);
                loads.Add((depot, at, watts));
            }

            TractionPower.SetLoads(loads);
        }

        /// <summary>The transport of a world, or null when it has none.</summary>
        public static TransportSystem Of(World world) => world?.GetExistingSystemManaged<TransportSystem>();
    }
}
