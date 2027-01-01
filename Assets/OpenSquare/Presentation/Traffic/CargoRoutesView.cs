using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// The goods lens's bands (#1358): the goods on their way drawn along the roads their lorries take, the
    /// track their trains take, the lanes their ships sail and the pipes they flow through. One band for each
    /// road and carrier, as wide as all its tonnes (<see cref="CargoBands"/>), in the carrier's colour; a lorry
    /// to or from a yard or port is a lorry. What has no known route, and what goes by plane, is left to the
    /// lens's straight lines (<see cref="Unknown"/>, <see cref="ByAir"/>).
    ///
    /// The lens gives it a map each frame it is up (<see cref="Show"/>). A new map's routes are read a few
    /// lorries a frame, and the mesh is made again, a few bands a frame, only when what it shows changed.
    /// Reads the simulation only. With the lens down it draws nothing and costs nothing.
    /// </summary>
    public sealed class CargoRoutesView : MonoBehaviour
    {
        /// <summary>Lorries, freight services and bands looked at in a frame.</summary>
        const int LorriesAFrame = 100, ServicesAFrame = 2, BandsAFrame = 150;

        /// <summary>Milliseconds a frame for finding the ways of lorries that are not drawn (at least one is found), and the ways kept before those no longer used are dropped.</summary>
        const double WaysMs = 1.5;
        const int WaysKept = 2_000;

        /// <summary>Frames after the lens last asked for it that the view still draws.</summary>
        const int StaleFrames = 5;

        /// <summary>Metres above the ground, and what each carrier is above the one before, so bands that cross do not flicker.</summary>
        const float Lift = 1.9f, CarrierLift = 0.06f;

        const int Carriers = 5;

        /// <summary>A band as drawn: its goods, and its points on the ground in <see cref="m_Points"/>.</summary>
        struct Band
        {
            public CargoStretch Stretch;
            public float Half;
            public int First, Count;
            public float2 Min, Max;
        }

        enum Stage
        {
            Idle,
            Lorries,
            Trains,
            Build,
        }

        static CargoRoutesView s_Instance;
        static CargoLensMap s_Wanted;
        static Func<TransportMode, Color> s_Colour;
        static int s_WantedFrame = int.MinValue;
        static List<CargoLine> s_Unknown = new List<CargoLine>(), s_ByAir = new List<CargoLine>();

        /// <summary>The heaviest flows by plane, for straight lines.</summary>
        public static IReadOnlyList<CargoLine> ByAir => s_ByAir;

        /// <summary>The heaviest flows whose way is not known: waiting for a vehicle, on a car shuttle, or with no road, track, lane or pipe that joins the two.</summary>
        public static IReadOnlyList<CargoLine> Unknown => s_Unknown;

        /// <summary>
        /// Asks for a map's bands this frame. The lens calls it each frame while it is up, with <paramref name="colour"/> its
        /// carriers' colours; without a map (it is being made again) what is drawn stays.
        /// </summary>
        public static void Show(CargoLensMap map, Func<TransportMode, Color> colour)
        {
            s_WantedFrame = Time.frameCount;
            if (map == null) return;
            s_Wanted = map;
            s_Colour = colour;
            if (s_Instance == null) s_Instance = new GameObject("Cargo routes").AddComponent<CargoRoutesView>();
            s_Instance.enabled = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Instance = null;
            s_Wanted = null;
            s_Colour = null;
            s_WantedFrame = int.MinValue;
            s_Unknown = new List<CargoLine>();
            s_ByAir = new List<CargoLine>();
        }

        // ---- What is read: a map's goods, along their ways.
        Stage m_Stage;
        CargoLensMap m_Map;
        TrafficNetwork m_Network;
        int m_Next;

        /// <summary>Whose lanes <see cref="RoadOf"/> and <see cref="Along(int, int, float)"/> are asked about.</summary>
        TrafficSystem m_Traffic;
        Func<int, int> m_RoadOf;
        Func<int, int, float, float> m_Along;
        readonly CargoBands m_Bands = new CargoBands();
        readonly CargoPieces m_Pieces = new CargoPieces();

        /// <summary>The roads and railways as ways of the bands (0 and up): kept while the network is the same, so ways keep their numbers.</summary>
        readonly List<Entity> m_Roads = new List<Entity>();
        readonly Dictionary<Entity, int> m_RoadWays = new Dictionary<Entity, int>();

        /// <summary>Shipments with a band, or being unloaded: no straight line for them.</summary>
        readonly HashSet<long> m_Known = new HashSet<long>();
        readonly List<CargoByTrain> m_ByTrain = new List<CargoByTrain>();
        readonly SortedDictionary<int, long> m_ServiceKg = new SortedDictionary<int, long>();
        readonly List<int> m_ServiceLines = new List<int>();

        /// <summary>The services with a band on this map: the goods of any other get a straight line (#2130).</summary>
        readonly HashSet<int> m_ServicesDrawn = new HashSet<int>();

        /// <summary>Each freight service's routes on this network; null for one whose track does not reach.</summary>
        readonly Dictionary<int, List<Route>> m_ServiceWays = new Dictionary<int, List<Route>>();

        /// <summary>A way of lorries that are not drawn (#2131): null where no road joins its ends. <see cref="Map"/>: the last map it was on.</summary>
        sealed class LorryWay
        {
            public Route Route;
            public int Map;
        }

        /// <summary>Those ways on this network, by their ends and what drives there: each is looked for once.</summary>
        readonly Dictionary<(MapPoint from, MapPoint to, AgentProfile profile), LorryWay> m_LorryWays = new Dictionary<(MapPoint, MapPoint, AgentProfile), LorryWay>();
        readonly List<(MapPoint, MapPoint, AgentProfile)> m_Unused = new List<(MapPoint, MapPoint, AgentProfile)>();
        LaneLocator m_Locator;
        int m_MapNumber;

        // ---- What is being built, and what is drawn.
        List<CargoStretch> m_Building;
        long m_BuildingHeaviest;
        int m_BuildingZoom;
        uint m_BuildingGround;
        List<Band> m_BandsNext = new List<Band>(), m_Drawn = new List<Band>();
        List<float2> m_PointsNext = new List<float2>(), m_Points = new List<float2>();
        readonly List<Vector3> m_Vertices = new List<Vector3>();
        readonly List<int>[] m_Triangles = new List<int>[Carriers];
        readonly List<float3> m_Line = new List<float3>();
        Mesh m_Mesh;
        int m_DrawnZoom = -1;
        uint m_DrawnGround;
        TrafficNetwork m_DrawnNetwork;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Cargo routes" };
            m_Mesh.MarkDynamic();
            for (int i = 0; i < Carriers; i++) m_Triangles[i] = new List<int>();
        }

        void OnDestroy()
        {
            Destroy(m_Mesh);
            if (s_Instance == this) s_Instance = null;
        }

        /// <summary>The lens is down, or there is no traffic: nothing read, nothing drawn.</summary>
        void Forget()
        {
            m_Stage = Stage.Idle;
            m_Map = null;
            m_Network = m_DrawnNetwork = null;
            m_Traffic = null;
            m_Locator = null;
            m_LorryWays.Clear();
            m_Bands.Clear();
            m_Pieces.Clear();
            m_Roads.Clear();
            m_RoadWays.Clear();
            m_Known.Clear();
            m_ByTrain.Clear();
            m_ServiceKg.Clear();
            m_ServicesDrawn.Clear();
            m_ServiceWays.Clear();
            m_Building = null;
            m_Drawn.Clear();
            m_Points.Clear();
            m_Mesh.Clear();
            m_DrawnZoom = -1;
            s_Unknown.Clear();
            s_ByAir.Clear();
        }

        void LateUpdate()
        {
            if (Time.frameCount - s_WantedFrame > StaleFrames)
            {
                Forget();
                s_Wanted = null;
                enabled = false;
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            TrafficSystem traffic = world == null || !world.IsCreated ? null : world.GetExistingSystemManaged<TrafficSystem>();
            Camera camera = Camera.main;
            if (traffic?.Sim == null || !traffic.FollowsRoads || camera == null)
            {
                if (m_Map != null) Forget();
                return;
            }

            if (!ReferenceEquals(traffic.Sim.Network, m_Network))
            {
                // The roads changed: every way is read again.
                m_Network = traffic.Sim.Network;
                m_Roads.Clear();
                m_RoadWays.Clear();
                m_ServiceWays.Clear();
                m_LorryWays.Clear();
                m_Locator = null;
                m_Stage = Stage.Idle;
                m_Map = null;
            }

            Vector3 eye = camera.transform.position;
            int zoom = CargoBands.ZoomStep(eye.y - MapSession.GroundHeight(eye.x, eye.z), math.max(0, m_DrawnZoom));
            uint ground = MapSession.Current?.DeltaRevision ?? 0;
            switch (m_Stage)
            {
                case Stage.Idle:
                    if (!ReferenceEquals(s_Wanted, m_Map)) Begin(traffic);
                    else if (m_Building != null && (zoom != m_DrawnZoom || ground != m_DrawnGround)) BeginBuild(zoom, ground);
                    break;
                case Stage.Lorries:
                    ReadLorries(traffic);
                    break;
                case Stage.Trains:
                    if (ReadTrains(world, traffic)) Settle(world.EntityManager, traffic, zoom, ground);
                    break;
                case Stage.Build:
                    Build(world.EntityManager);
                    break;
            }

            Render();
        }

        // ---------------------------------------------------------------- reading a map's ways

        void Begin(TrafficSystem traffic)
        {
            m_Map = s_Wanted;
            m_Next = 0;
            m_Bands.Clear();
            m_Pieces.Clear();
            m_Known.Clear();
            m_ByTrain.Clear();
            m_ServiceKg.Clear();
            m_ServicesDrawn.Clear();
            m_ServiceLines.Clear();
            traffic.Freight?.AddArriving(m_Known);
            traffic.Freight?.AddByTrain(m_ByTrain);
            foreach (CargoByTrain goods in m_ByTrain)
            {
                m_ServiceKg.TryGetValue(goods.Line, out long kg);
                m_ServiceKg[goods.Line] = kg + (m_Map.Shows(goods.Shipment, goods.Good, TransportMode.Rail) ? math.max(0, goods.MassKg) : 0);
            }

            m_ServiceLines.AddRange(m_ServiceKg.Keys);
            foreach (int line in m_ServiceLines)
            {
                // A service whose track did not reach is asked for again: its yard may have opened since.
                if (m_ServiceWays.TryGetValue(line, out List<Route> way) && way == null) m_ServiceWays.Remove(line);
            }

            if (m_LorryWays.Count > WaysKept)
            {
                m_Unused.Clear();
                foreach (KeyValuePair<(MapPoint, MapPoint, AgentProfile), LorryWay> way in m_LorryWays)
                {
                    if (way.Value.Map != m_MapNumber) m_Unused.Add(way.Key);
                }

                foreach ((MapPoint, MapPoint, AgentProfile) key in m_Unused) m_LorryWays.Remove(key);
            }

            m_MapNumber++;
            m_Stage = Stage.Lorries;
            ReadLorries(traffic);
        }

        /// <summary>The next lorries' roads, from where each set off to where it stops. Those not drawn go on until the next map, if they have come by then.</summary>
        void ReadLorries(TrafficSystem traffic)
        {
            IReadOnlyList<CargoLorry> lorries = m_Map.Lorries;
            IReadOnlyList<TrafficAgent> agents = traffic.Sim.Agents;
            int stop = math.min(lorries.Count, m_Next + LorriesAFrame);
            long searchUntil = 0;
            for (; m_Next < stop; m_Next++)
            {
                CargoLorry lorry = lorries[m_Next];
                if (!lorry.Drawn)
                {
                    if (!TryLorryWay(traffic, lorry, ref searchUntil, out Route way)) return; // from this one on in the next frame
                    if (way != null && Follow(traffic, way, TransportMode.Road, lorry.MassKg)) m_Known.Add(lorry.Shipment);
                    continue;
                }

                if (traffic.Freight == null || !traffic.Freight.Carries(lorry.Agent, lorry.Shipment))
                {
                    m_Known.Add(lorry.Shipment); // it has arrived since the map was made
                    continue;
                }

                Route route = (uint)lorry.Agent < (uint)agents.Count ? agents[lorry.Agent].Route : null;
                if (route == null || route.Steps.Count == 0) continue;
                if (Follow(traffic, route, TransportMode.Road, lorry.MassKg)) m_Known.Add(lorry.Shipment);
            }

            if (m_Next < lorries.Count) return;
            m_Next = 0;
            m_Stage = Stage.Trains;
        }

        /// <summary>The way of a lorry that is not drawn, null when it has none. False when it is still to be found and this frame's time for that is up.</summary>
        bool TryLorryWay(TrafficSystem traffic, in CargoLorry lorry, ref long searchUntil, out Route route)
        {
            route = null;
            if (!lorry.From.HasValue || traffic.Freight == null) return true;
            (MapPoint from, MapPoint to, AgentProfile profile) key = (lorry.From.Value, lorry.To, TrafficFreightCarrier.ProfileOf(lorry));
            if (!m_LorryWays.TryGetValue(key, out LorryWay way))
            {
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                if (searchUntil == 0) searchUntil = now + (long)(WaysMs / 1_000 * System.Diagnostics.Stopwatch.Frequency);
                else if (now > searchUntil) return false;
                m_Locator ??= traffic.Freight.LocatorOn(m_Network) ?? new LaneLocator(m_Network);
                way = new LorryWay { Route = CargoWays.Of(traffic.Sim, m_Locator, key.from, key.to, key.profile, TrafficFreightCarrier.MaxAccessMetres) };
                m_LorryWays.Add(key, way);
            }

            way.Map = m_MapNumber;
            route = way.Route;
            return true;
        }

        /// <summary>The next freight services' track. True when all are read.</summary>
        bool ReadTrains(World world, TrafficSystem traffic)
        {
            BusService services = TransportSystem.Of(world)?.Buses;
            int searches = 0;
            for (; m_Next < m_ServiceLines.Count; m_Next++)
            {
                int line = m_ServiceLines[m_Next];
                if (m_ServiceKg[line] <= 0) continue; // none of it is shown
                if (!m_ServiceWays.TryGetValue(line, out List<Route> way))
                {
                    if (searches++ >= ServicesAFrame) return false;
                    way = new List<Route>();
                    if (services == null || !services.TryFreightWay(line, way)) way = null;
                    m_ServiceWays[line] = way;
                }

                if (way == null) continue;
                bool drawn = false;
                foreach (Route route in way) drawn |= Follow(traffic, route, TransportMode.Rail, m_ServiceKg[line]);
                if (drawn) m_ServicesDrawn.Add(line);
            }

            foreach (CargoByTrain goods in m_ByTrain)
            {
                if (m_ServicesDrawn.Contains(goods.Line)) m_Known.Add(goods.Shipment);
            }

            return true;
        }

        /// <summary>Adds goods along a route (<see cref="CargoWays.Add"/>). False when none of it is on a road there is: no band.</summary>
        bool Follow(TrafficSystem traffic, Route route, TransportMode carrier, long massKg)
        {
            m_Traffic = traffic;
            return CargoWays.Add(m_Bands, m_Network, route, carrier, massKg, m_RoadOf ??= RoadOf, m_Along ??= Along);
        }

        /// <summary>The way of a lane's road, new or known; below 0 for a lane on none.</summary>
        int RoadOf(int lane)
        {
            Entity road = m_Traffic.SegmentOfLane(lane);
            if (road == Entity.Null) return -1;
            if (!m_RoadWays.TryGetValue(road, out int way))
            {
                EntityManager em = m_Traffic.EntityManager;
                if (!em.Exists(road) || !em.HasComponent<RoadSegment>(road)) return -1;
                m_RoadWays[road] = way = m_Roads.Count;
                m_Roads.Add(road);
            }

            return way;
        }

        /// <summary>Where a place <paramref name="metres"/> along a lane is on its road, 0 to 1 from the road's start: its very ends at the ends of the lane's path.</summary>
        float Along(int lane, int way, float metres)
        {
            EntityManager em = m_Traffic.EntityManager;
            if (!em.Exists(m_Roads[way])) return 0f; // gone this frame: the next one reads every way again
            RoadSegment segment = em.GetComponentData<RoadSegment>(m_Roads[way]);
            Polyline path = m_Network.PathOf(lane);
            bool along = math.distancesq(path.Start.xz, segment.Curve.A.xz) <= math.distancesq(path.Start.xz, segment.Curve.D.xz);
            if (metres <= 0f) return along ? 0f : 1f;
            if (metres >= path.Length) return along ? 1f : 0f;
            float share = metres / path.Length;
            return math.lerp(segment.StartT, segment.EndT, along ? share : 1f - share);
        }

        /// <summary>The ships' lanes and the pipes, then what is left for straight lines; and whether the bands have to be drawn again.</summary>
        void Settle(EntityManager em, TrafficSystem traffic, int zoom, uint ground)
        {
            OilPipelines pipes = EconomySession.Current?.Services.Pipelines as OilPipelines;
            foreach (Shipment s in m_Map.Shown)
            {
                if (s.Mode == TransportMode.Sea) Sail(traffic, s);
                else if (s.Mode == TransportMode.Pipeline && pipes != null) Flow(pipes, s);
            }

            s_ByAir = m_Map.LinesOf(s => s.Mode == TransportMode.Air);
            s_Unknown = m_Map.LinesOf(s => s.Mode != TransportMode.Air && !m_Known.Contains(s.Id));

            List<CargoStretch> stretches = m_Bands.Stretches();
            long heaviest = CargoBands.Heaviest(stretches);
            m_Building = stretches;
            m_BuildingHeaviest = heaviest;
            if (zoom == m_DrawnZoom && ground == m_DrawnGround && ReferenceEquals(m_DrawnNetwork, m_Network) && LooksTheSame(stretches, heaviest))
            {
                // Only the tonnes for the mouse-over moved, by less than shows.
                for (int i = 0; i < m_Drawn.Count; i++)
                {
                    Band band = m_Drawn[i];
                    band.Stretch = stretches[i];
                    m_Drawn[i] = band;
                }

                m_Stage = Stage.Idle;
                return;
            }

            BeginBuild(zoom, ground);
        }

        bool LooksTheSame(List<CargoStretch> stretches, long heaviest)
        {
            if (stretches.Count != m_Drawn.Count) return false;
            for (int i = 0; i < stretches.Count; i++)
            {
                CargoStretch now = stretches[i], drawn = m_Drawn[i].Stretch;
                if (now.Way != drawn.Way || now.Carrier != drawn.Carrier || now.From != drawn.From || now.To != drawn.To) return false;
                if (CargoBands.HalfWidth(now.MassKg, heaviest, m_DrawnZoom) != m_Drawn[i].Half) return false;
            }

            // Pieces are numbered anew for each map: the same numbers have to be the same lanes and pipes.
            for (int i = 0; i < stretches.Count && stretches[i].Way < 0; i++)
            {
                (float ax, float az, float bx, float bz) = m_Pieces[stretches[i].Way];
                Band band = m_Drawn[i];
                if (math.distancesq(m_Points[band.First], new float2(ax, az)) > 1f) return false;
                if (math.distancesq(m_Points[band.First + band.Count - 1], new float2(bx, bz)) > 1f) return false;
            }

            return true;
        }

        /// <summary>A sea shipment's lane between the map edge and its port.</summary>
        void Sail(TrafficSystem traffic, in Shipment shipment)
        {
            foreach (SeaLinkInfo link in traffic.ExternalConnections.SeaLinks)
            {
                if (link.Id != shipment.LinkId) continue;
                MapPoint quay = link.Position;
                if (traffic.Freight != null)
                {
                    foreach (SeaService service in traffic.Freight.Sea.Services)
                    {
                        if (service.LinkId != link.Id) continue;
                        quay = service.Port.Quay;
                        break;
                    }
                }

                m_Known.Add(shipment.Id);
                WaterwayRoute route = ShippingSession.CargoLane(new Vector2(link.Exit.X, link.Exit.Z), new Vector2(quay.X, quay.Z));
                if (route == null || route.Points.Count < 2)
                {
                    m_Bands.Add(m_Pieces.WayOf(link.Exit.X, link.Exit.Z, quay.X, quay.Z), TransportMode.Sea, shipment.MassKg);
                    return;
                }

                for (int i = 1; i < route.Points.Count; i++)
                {
                    Vector2 a = route.Points[i - 1], b = route.Points[i];
                    m_Bands.Add(m_Pieces.WayOf(a.X, a.Y, b.X, b.Y), TransportMode.Sea, shipment.MassKg);
                }

                return;
            }
        }

        /// <summary>A pipeline shipment's pipes between the two firms, or a firm and the map edge.</summary>
        void Flow(OilPipelines pipes, in Shipment shipment)
        {
            IReadOnlyList<GoodDef> goods = EconomySession.Catalog?.Goods;
            GoodDef good = goods != null && shipment.Good >= 0 && shipment.Good < goods.Count ? goods[shipment.Good] : null;
            int id = pipes.NetworkFor(shipment.FromFirm >= 0 ? shipment.From : shipment.To, good);
            foreach (PipelineNetwork network in pipes.Networks)
            {
                if (network.Id != id) continue;
                List<PipelineSegment> way = PipelineWays.Between(pipes.Segments, network, shipment.From, shipment.To);
                if (way.Count > 0) m_Known.Add(shipment.Id);
                foreach (PipelineSegment pipe in way)
                {
                    m_Bands.Add(m_Pieces.WayOf(pipe.A.X, pipe.A.Z, pipe.B.X, pipe.B.Z), TransportMode.Pipeline, shipment.MassKg);
                }

                return;
            }
        }

        // ---------------------------------------------------------------- the mesh

        void BeginBuild(int zoom, uint ground)
        {
            m_BuildingZoom = zoom;
            m_BuildingGround = ground;
            m_Next = 0;
            m_BandsNext.Clear();
            m_PointsNext.Clear();
            m_Vertices.Clear();
            foreach (List<int> t in m_Triangles) t.Clear();
            m_Stage = Stage.Build;
        }

        void Build(EntityManager em)
        {
            TerrainMap map = MapSession.Current;
            int stop = math.min(m_Building.Count, m_Next + BandsAFrame);
            for (; m_Next < stop; m_Next++) AddBand(em, map, m_Building[m_Next]);
            if (m_Next < m_Building.Count) return;

            m_Mesh.Clear();
            m_Mesh.indexFormat = m_Vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m_Mesh.SetVertices(m_Vertices);
            m_Mesh.subMeshCount = Carriers;
            for (int i = 0; i < Carriers; i++) m_Mesh.SetTriangles(m_Triangles[i], i, calculateBounds: false);
            m_Mesh.RecalculateBounds();
            (m_Drawn, m_BandsNext) = (m_BandsNext, m_Drawn);
            (m_Points, m_PointsNext) = (m_PointsNext, m_Points);
            m_DrawnZoom = m_BuildingZoom;
            m_DrawnGround = m_BuildingGround;
            m_DrawnNetwork = m_Network;
            m_Stage = Stage.Idle;
        }

        /// <summary>One stretch's band: a strip along the road, with its ends rounded so it joins the next one's at any angle.</summary>
        void AddBand(EntityManager em, TerrainMap map, in CargoStretch stretch)
        {
            float half = CargoBands.HalfWidth(stretch.MassKg, m_BuildingHeaviest, m_BuildingZoom);
            m_Line.Clear();
            float step = 8f * (1 << math.min(m_BuildingZoom, 3));
            if (stretch.Way < 0) PieceLine(map, m_Pieces[stretch.Way], step * 4f);
            else RoadLine(em, m_Roads[stretch.Way], stretch.From, stretch.To, step);

            // Every stretch has its band, drawn or not, so the two lists go together (LooksTheSame).
            var band = new Band { Stretch = stretch, Half = half, First = m_PointsNext.Count, Count = m_Line.Count, Min = float.MaxValue, Max = float.MinValue };
            foreach (float3 p in m_Line)
            {
                m_PointsNext.Add(p.xz);
                band.Min = math.min(band.Min, p.xz);
                band.Max = math.max(band.Max, p.xz);
            }

            m_BandsNext.Add(band);
            if (m_Line.Count < 2) return;

            int carrier = math.clamp((int)stretch.Carrier, 0, Carriers - 1);
            // Wider bands stand higher: they reach further over uneven ground, and are looked at from further off.
            float lift = Lift * (1 << math.min(m_BuildingZoom, 3)) + CarrierLift * carrier;
            List<int> triangles = m_Triangles[carrier];
            int before = m_Vertices.Count;
            for (int i = 0; i < m_Line.Count; i++)
            {
                float2 ahead = m_Line[math.min(i + 1, m_Line.Count - 1)].xz - m_Line[math.max(i - 1, 0)].xz;
                float2 dir = math.normalizesafe(ahead, new float2(0f, 1f));
                float2 side = new float2(dir.y, -dir.x) * half;
                m_Vertices.Add(Edge(m_Line[i], -side, lift));
                m_Vertices.Add(Edge(m_Line[i], side, lift));
                if (i == 0) continue;
                int v = before + 2 * i;
                // Clockwise seen from above.
                triangles.Add(v - 2);
                triangles.Add(v);
                triangles.Add(v + 1);
                triangles.Add(v - 2);
                triangles.Add(v + 1);
                triangles.Add(v - 1);
            }

            Cap(triangles, m_Line[0], half, lift);
            Cap(triangles, m_Line[m_Line.Count - 1], half, lift);
        }

        /// <summary>The side of a band: level with its middle, or higher where the ground beside it is.</summary>
        static Vector3 Edge(float3 middle, float2 side, float lift)
        {
            float2 at = middle.xz + side;
            return new Vector3(at.x, math.max(middle.y, MapSession.GroundHeight(at.x, at.y)) + lift, at.y);
        }

        void Cap(List<int> triangles, float3 centre, float radius, float lift)
        {
            const int sides = 8;
            int first = m_Vertices.Count;
            m_Vertices.Add(new Vector3(centre.x, centre.y + lift, centre.z));
            for (int i = 0; i < sides; i++)
            {
                math.sincos(2f * math.PI * i / sides, out float s, out float c);
                m_Vertices.Add(new Vector3(centre.x + s * radius, centre.y + lift, centre.z + c * radius));
            }

            for (int i = 0; i < sides; i++)
            {
                triangles.Add(first);
                triangles.Add(first + 1 + i);
                triangles.Add(first + 1 + (i + 1) % sides);
            }
        }

        /// <summary>A road's centre line over a part of it: on the ground, on the deck of a bridge, and on the ground over a tunnel.</summary>
        void RoadLine(EntityManager em, Entity road, float from, float to, float stepMetres)
        {
            if (!em.Exists(road) || !em.HasComponent<RoadSegment>(road)) return;
            RoadSegment segment = em.GetComponentData<RoadSegment>(road);
            int steps = math.clamp((int)math.ceil((to - from) * segment.Length / stepMetres), 1, 256);
            for (int i = 0; i <= steps; i++)
            {
                float t = math.lerp(from, to, i / (float)steps);
                float3 p = segment.Curve.Position(t);
                float ground = MapSession.GroundHeight(p.x, p.z);
                m_Line.Add(new float3(p.x, segment.OnStructureAt(t, ground) ? p.y : ground, p.z));
            }
        }

        /// <summary>A straight piece of a sea lane or pipe: on the water where there is any, else on the ground.</summary>
        void PieceLine(TerrainMap map, (float ax, float az, float bx, float bz) piece, float stepMetres)
        {
            float2 a = new float2(piece.ax, piece.az), b = new float2(piece.bx, piece.bz);
            int steps = math.clamp((int)math.ceil(math.distance(a, b) / stepMetres), 1, 256);
            for (int i = 0; i <= steps; i++)
            {
                float2 p = math.lerp(a, b, i / (float)steps);
                float y = MapSession.GroundHeight(p.x, p.y);
                float water = map == null ? float.NaN : map.WaterSurfaceAt(p);
                m_Line.Add(new float3(p.x, float.IsNaN(water) ? y : math.max(y, water), p.y));
            }
        }

        void Render()
        {
            if (m_Drawn.Count == 0 || s_Colour == null) return;
            for (int i = 0; i < Carriers && i < m_Mesh.subMeshCount; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount == 0) continue;
                var rp = new RenderParams(CityMaterials.Unlit(s_Colour((TransportMode)i))) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
            }
        }

        // ---------------------------------------------------------------- mouse-over

        /// <summary>The band at a place on the screen (origin bottom left), or at most <paramref name="reachPixels"/> beside it: its carrier and all its goods.</summary>
        public static bool Pick(Camera camera, UnityEngine.Vector2 screen, float reachPixels, out TransportMode carrier, out long massKg)
        {
            carrier = default;
            massKg = 0;
            if (s_Instance == null || !s_Instance.enabled || s_Instance.m_Drawn.Count == 0 || camera == null || !MapSession.HasMap) return false;
            Ray ray = camera.ScreenPointToRay(screen);
            TerrainMap map = MapSession.Current;
            if (!map.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return false;
            float water = map.WaterSurfaceAt(hit.xz);
            if (!float.IsNaN(water) && water > hit.y && new Plane(Vector3.up, new Vector3(0f, water, 0f)).Raycast(ray, out float surface))
            {
                hit = ray.GetPoint(surface); // the lane is on the water, not on the bed under it
            }

            float metresAPixel = 2f * math.distance(hit, (float3)ray.origin) * math.tan(math.radians(camera.fieldOfView) * 0.5f) / math.max(1, camera.pixelHeight);
            return s_Instance.PickBand(hit.xz, reachPixels * metresAPixel, out carrier, out massKg);
        }

        bool PickBand(float2 at, float reach, out TransportMode carrier, out long massKg)
        {
            carrier = default;
            massKg = 0;
            float best = float.MaxValue;
            foreach (Band band in m_Drawn)
            {
                float margin = band.Half + reach;
                if (band.Count < 2 || math.any(at < band.Min - margin) || math.any(at > band.Max + margin)) continue;
                for (int i = band.First + 1; i < band.First + band.Count; i++)
                {
                    float2 a = m_Points[i - 1], d = m_Points[i] - a;
                    float t = math.saturate(math.dot(at - a, d) / math.max(1e-4f, math.lengthsq(d)));
                    float off = math.distance(at, a + d * t) - band.Half;
                    if (off > reach || off >= best) continue;
                    best = off;
                    carrier = band.Stretch.Carrier;
                    massKg = band.Stretch.MassKg;
                }
            }

            return best < float.MaxValue;
        }
    }
}
