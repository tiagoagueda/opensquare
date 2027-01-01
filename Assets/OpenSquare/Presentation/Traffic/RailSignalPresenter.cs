using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// Railway signals and track ends. A main signal stands at the entrance
    /// of every block a train can run into (each railway lane that a railway
    /// turn leads into, a little way in from where it starts), beside the
    /// track on the right of the trains that come up to it, facing them. It
    /// shows red while a train holds its block, amber while the block is free
    /// but the next one is held, and green otherwise (<see cref="BusService.BlockOf"/>).
    /// The model is core.europe-railways' rail-signal; the lit lamp glows in
    /// front of its lens. Where three or more tracks run side by side, pairs
    /// of tracks going the same way share a signal gantry over them instead
    /// of posts (#436).
    ///
    /// <para>Open track ends (#417, <see cref="TrackEnds"/>): the lane leaving
    /// one gets no signal, since nothing comes up to it; the track ends in a
    /// buffer stop (the kind of railway's end piece, <see cref="TrackEnds.EndPieceFor"/>),
    /// one per track end, facing the trains; and a short dead-end track (a
    /// siding) gets a ground shunting signal where it runs out to the points
    /// (#436). All of it follows the network: placed again whenever the
    /// track is built, extended or bulldozed. Reads the simulation only.</para>
    /// </summary>
    public sealed class RailSignalPresenter : MonoBehaviour
    {
        public const string SignalModel = "core.europe-railways/rail-signal";
        public const string GantryModel = "core.europe-railways/signal-gantry";
        public const string ShuntingSignalModel = "core.europe-railways/shunting-signal";

        /// <summary>How far into its block a signal stands, and how far beside the track's centre, metres; a shunting signal stands lower and nearer.</summary>
        const float Inset = 6f, Aside = 2.6f, ShuntingAside = 1.8f;

        /// <summary>
        /// The lamps' heights on the post (green, amber, red) and how far in
        /// front of the post they are. The game negates glTF X (AssetModels),
        /// so the lenses the generator draws on the model's -X face the
        /// game's +X: the post is turned to put that side towards the trains.
        /// </summary>
        static readonly float[] LampHeights = { 4.95f, 4.61f, 4.27f };
        const float LampForward = 0.3f;

        /// <summary>The gantry's lamps (green, amber, red) over each track, how far in front of the girder, and the track spacing it is drawn for (Tools/assets/europe_railways.py).</summary>
        static readonly float[] GantryLampHeights = { 7.25f, 6.91f, 6.57f };
        const float GantryLampForward = 0.82f, GantrySpacing = 4.5f;

        /// <summary>How much a gantry may be stretched across to reach two tracks further apart or nearer than it is drawn for.</summary>
        const float GantryStretchMin = 0.8f, GantryStretchMax = 1.4f;

        /// <summary>Tracks side by side, both ways together, from which their signals hang from gantries.</summary>
        const int GantryFromTracks = 3;

        /// <summary>
        /// The buffer stop's buffers stand this far, metres, before its model's origin towards the trains;
        /// its frame reaches as far behind it, short of the end of the track (Tools/assets/europe_railways.py, #1176).
        /// </summary>
        const float BufferFaceBeforeOrigin = 1.93f;

        /// <summary>A track's end this near the end of a lorry ramp, metres, is the ramp's.</summary>
        const float AtRamp = 5f;

        static readonly Color Green = new(0.25f, 1f, 0.45f), Amber = new(1f, 0.72f, 0.15f), Red = new(1f, 0.15f, 0.12f);

        struct Signal
        {
            public int Lane;
            public float3 Position;
            public float3 Facing;
            public bool OnGantry;

            /// <summary>A home signal before a junction's points (#1148), at the end of the lane: it shows the route set.</summary>
            public bool Home;

            /// <summary>A distant signal (#1148) for the home signal at the end of this lane, -1 for none: it shows green or amber by that home signal.</summary>
            public int DistantOf;
        }

        /// <summary>The routes leaving a home signal's lane: each railway turn at its end, whether it parts from the straight road, its speed (m/s) and the side it turns to (+1 the trains' right).</summary>
        struct HomeRoutes
        {
            public int[] Turns;
            public bool[] Diverging;
            public float[] Speed;
            public float[] Side;
        }

        readonly Dictionary<int, HomeRoutes> m_Homes = new();
        static readonly Color White = new(1f, 0.97f, 0.85f);
        readonly List<Matrix4x4> m_Feather = new();
        const float FeatherHeight = 5.3f, FeatherStep = 0.2f;

        readonly List<Signal> m_Signals = new();
        readonly ModelSet m_Models = new();
        TrafficNetwork m_For;
        int m_ForCatalog = -1;

        /// <summary>The terminals its buffer stops were placed for: a lorry ramp on the end of a track has none (#1695).</summary>
        int m_ForTerminals = int.MinValue;
        readonly List<float2> m_RampEnds = new();
        readonly GroundWatch m_Ground = new GroundWatch();
        Mesh m_Cube;
        readonly List<Matrix4x4>[] m_Lit = { new(), new(), new() };
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[1023];

        /// <summary>The buffer stops placed, for the debug overlay and tests.</summary>
        public int BufferStopCount { get; private set; }

        void Awake() => m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.RailSignals);
            World world = World.DefaultGameObjectInjectionWorld;
            TrafficSim sim = TrafficSystem.Of(world);
            BusService trains = TransportSystem.Of(world)?.Buses;
            if (sim == null || trains == null)
            {
                return;
            }

            // Signals and signal boxes stand on the ground: placed again when disasters or terraforming move it (#838),
            // where they read it (issue #1028).
            TerrainMap map = MapSession.Current;
            if (sim.Network != m_For || AssetCatalog.Generation != m_ForCatalog || m_Ground.Moved(map) || Simulation.Freight.FreightQueries.Version != m_ForTerminals)
            {
                m_ForTerminals = Simulation.Freight.FreightQueries.Version;
                m_RampEnds.Clear();
                Simulation.Freight.FreightQueries.RampEnds(world.EntityManager, m_RampEnds);
                using (m_Ground.Watching(map)) Place(sim.Network);
            }

            m_Models.Draw();
            foreach (List<Matrix4x4> list in m_Lit) list.Clear();
            m_Feather.Clear();
            foreach (Signal s in m_Signals)
            {
                int aspect = s.DistantOf >= 0 ? DistantAspectOf(sim.Network, trains, s.DistantOf)
                    : s.Home ? HomeAspect(sim.Network, trains, s, m_Feather) : AspectOf(sim.Network, trains, s.Lane);
                float3 lamp = s.Position + s.Facing * (s.OnGantry ? GantryLampForward : LampForward)
                              + new float3(0f, (s.OnGantry ? GantryLampHeights : LampHeights)[aspect], 0f);
                m_Lit[aspect].Add(Matrix4x4.TRS(lamp, Quaternion.identity, Vector3.one * 0.2f));
            }

            Draw(m_Lit[0], Green);
            Draw(m_Lit[1], Amber);
            Draw(m_Lit[2], Red);
            Draw(m_Feather, White);
        }

        /// <summary>
        /// The aspect of a home signal at the end of its lane (#1148), the state trains act on: green
        /// while a train has its route from here set and locked (with a feather of lamps, one per
        /// 20 km/h of its speed, leaning to the side it turns to, when that route diverges); red when
        /// every route from here is held (another train's crossing or merging route, or the lane it
        /// leads to); amber when some are; green when none is.
        /// </summary>
        int HomeAspect(TrafficNetwork network, BusService trains, Signal signal, List<Matrix4x4> feather)
        {
            if (!m_Homes.TryGetValue(signal.Lane, out HomeRoutes routes)) return 0;
            int set = trains.RouteSetFrom(signal.Lane);
            if (set >= 0)
            {
                int k = Array.IndexOf(routes.Turns, set);
                int lamps = k >= 0 ? HomeSignals.SpeedLamps(routes.Diverging[k], routes.Speed[k]) : 0;
                float3 across = new float3(-signal.Facing.z, 0f, signal.Facing.x); // the trains' right: they run along -Facing
                for (int i = 0; i < lamps; i++)
                {
                    float3 at = signal.Position + signal.Facing * LampForward + across * (routes.Side[k] * FeatherStep * i)
                                + new float3(0f, FeatherHeight + FeatherStep * i, 0f);
                    feather.Add(Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * 0.14f));
                }

                return 0;
            }

            int blocked = 0;
            foreach (int turn in routes.Turns)
            {
                if (trains.RouteBlocked(turn)) blocked++;
            }

            return HomeSignals.Aspect(false, blocked, routes.Turns.Length);
        }

        /// <summary>The aspect of the distant signal for the home signal at the end of <paramref name="homeLane"/>: green or amber (<see cref="HomeSignals.DistantAspect"/>).</summary>
        int DistantAspectOf(TrafficNetwork network, BusService trains, int homeLane)
        {
            if (!m_Homes.ContainsKey(homeLane)) return 0;
            return HomeSignals.DistantAspect(HomeIsRed(network, trains, homeLane) ? 2 : HomeAspectPlain(trains, homeLane));
        }

        /// <summary>The home signal's aspect without its feather.</summary>
        int HomeAspectPlain(BusService trains, int lane)
        {
            if (trains.RouteSetFrom(lane) >= 0) return 0;
            int blocked = 0;
            HomeRoutes routes = m_Homes[lane];
            foreach (int turn in routes.Turns)
            {
                if (trains.RouteBlocked(turn)) blocked++;
            }

            return HomeSignals.Aspect(false, blocked, routes.Turns.Length);
        }

        /// <summary>
        /// A distant signal before a home signal that needs one (#1148): a braking distance back along the single way
        /// into its lane (<see cref="DistantSignals"/>), unless the main signal before it already warns in time.
        /// </summary>
        void AddDistant(uint signalKey, TrafficNetwork network, Lane home, HashSet<int> blockSignals)
        {
            var approach = new List<DistantSignals.Step>();
            var lanes = new List<int>();
            Lane at = home;
            float total = 0f;
            for (int guard = 0; at != null && guard < 1000 && total <= HomeSignals.MaxDistant + HomeSignals.MinDistant; guard++)
            {
                approach.Add(new DistantSignals.Step { Length = at.Length, HasMainSignal = at.Id != home.Id && blockSignals.Contains(at.Id) && at.Length >= Inset * 2f });
                lanes.Add(at.Id);
                total += at.Length;
                int prev = -1;
                foreach (int t in at.TurnsAtStart)
                {
                    int from = network.Turns[t].FromLane;
                    if (network.Lanes[from].Kind != LaneKind.Rail) continue;
                    if (prev >= 0 && prev != from) { prev = -1; break; } // a junction behind: the way back ends
                    prev = from;
                }

                at = prev >= 0 && !lanes.Contains(prev) ? network.Lanes[prev] : null;
            }

            float homeAlong = HomeSignals.PositionOn(home.Length);
            float speed = home.SpeedLimit;
            bool movingBlock = home.RailKind != 0 && !MovingBlock.PlainRunSignals((RailKind)(home.RailKind - 1));
            if (!HomeSignals.NeedsDistant(movingBlock, speed, DistantSignals.MetresToMainSignal(approach, homeAlong))) return;
            DistantSignals.Place place = DistantSignals.Locate(approach, homeAlong, HomeSignals.DistantBack(speed));
            Lane on = network.Lanes[lanes[place.Step]];
            if (on.Length < Inset * 2f) return;
            float s = math.min(place.Along, on.Length);
            AddPost(signalKey, on, on.Path.PointAt(s), Flat(on.Path.DirectionAt(s)), distantOf: home.Id);
        }

        /// <summary>Fills <see cref="m_Homes"/> and returns the lanes that get a home signal: those whose end is the toe of points, or where routes cross or merge (<see cref="HomeSignals.NeedsHome"/>).</summary>
        HashSet<int> HomeLanes(TrafficNetwork network)
        {
            m_Homes.Clear();
            var homes = new HashSet<int>();
            var turns = new List<int>();
            foreach (Lane lane in network.Lanes)
            {
                if (lane.Kind != LaneKind.Rail || lane.Length < HomeSignals.MinApproach) continue;
                turns.Clear();
                bool conflicts = false;
                foreach (int t in lane.TurnsAtEnd)
                {
                    if (network.Lanes[network.Turns[t].ToLane].Kind != LaneKind.Rail) continue;
                    turns.Add(t);
                    foreach (int other in network.Turns[t].Conflicts)
                    {
                        Turn o = network.Turns[other];
                        if (network.Lanes[o.FromLane].Kind == LaneKind.Rail && o.FromLane != lane.Id) conflicts = true;
                    }
                }

                if (!HomeSignals.NeedsHome(turns.Count, conflicts, lane.Length)) continue;
                homes.Add(lane.Id);
                float3 into = Flat(lane.Path.DirectionAt(lane.Length));
                var r = new HomeRoutes { Turns = turns.ToArray(), Diverging = new bool[turns.Count], Speed = new float[turns.Count], Side = new float[turns.Count] };
                var angle = new float[turns.Count];
                float straightest = float.MaxValue;
                for (int i = 0; i < turns.Count; i++)
                {
                    Turn turn = network.Turns[turns[i]];
                    float3 out2 = Flat(turn.Path.DirectionAt(turn.Path.Length));
                    angle[i] = math.degrees(math.acos(math.clamp(math.dot(into, out2), -1f, 1f)));
                    straightest = math.min(straightest, angle[i]);
                    r.Speed[i] = turn.SpeedLimit;
                    r.Side[i] = into.x * out2.z - into.z * out2.x > 0f ? -1f : 1f; // y-up cross: positive turns left
                }

                for (int i = 0; i < turns.Count; i++) r.Diverging[i] = turns.Count > 1 && angle[i] > straightest + RailBends.AngleTolerance;
                m_Homes[lane.Id] = r;
            }

            return homes;
        }

        /// <summary>
        /// What each main signal covers (#992): the simulation's blocks (one per stretch of track between
        /// nodes) from its lane up to the next signal, and the last lane before it.
        /// </summary>
        readonly Dictionary<int, (long[] blocks, int last)> m_Covers = new();

        /// <summary>Whether a train holds any block a signal at <paramref name="lane"/>'s entrance covers (only that lane's when it covers nothing more).</summary>
        bool Held(TrafficNetwork network, BusService trains, int lane)
        {
            if (!m_Covers.TryGetValue(lane, out var cover)) return trains.BlockHeld(BusService.BlockOf(network.Lanes[lane]));
            foreach (long block in cover.blocks)
            {
                if (trains.BlockHeld(block)) return true;
            }

            return false;
        }

        /// <summary>0 green, 1 amber, 2 red for the signal at the entrance of <paramref name="lane"/>: red while a train is anywhere up to the next signal, amber while the stretch past that one is held.</summary>
        int AspectOf(TrafficNetwork network, BusService trains, int lane)
        {
            if (Held(network, trains, lane))
            {
                return 2;
            }

            int last = m_Covers.TryGetValue(lane, out var cover) ? cover.last : lane;
            // The warning aspect of the home signal ahead (#1148): the distant signal's job, done by the main signal before it.
            if (m_Homes.ContainsKey(last) && HomeIsRed(network, trains, last)) return 1;
            foreach (int turn in network.Lanes[last].TurnsAtEnd)
            {
                Lane next = network.Lanes[network.Turns[turn].ToLane];
                if (next.Kind == LaneKind.Rail && Held(network, trains, next.Id))
                {
                    return 1;
                }
            }

            return 0;
        }

        /// <summary>Whether the home signal at the end of a lane is at danger now.</summary>
        bool HomeIsRed(TrafficNetwork network, BusService trains, int lane)
        {
            if (trains.RouteSetFrom(lane) >= 0) return false;
            HomeRoutes routes = m_Homes[lane];
            foreach (int turn in routes.Turns)
            {
                if (!trains.RouteBlocked(turn)) return false;
            }

            return routes.Turns.Length > 0;
        }

        /// <summary>Fills <see cref="m_Covers"/>: from each signal's lane on along the single way ahead, until the next signal or a junction.</summary>
        void Cover(TrafficNetwork network, HashSet<int> signals)
        {
            m_Covers.Clear();
            var blocks = new List<long>();
            foreach (int first in signals)
            {
                blocks.Clear();
                int at = first, last = first;
                for (int guard = 0; at >= 0 && guard < 100000; guard++)
                {
                    Lane lane = network.Lanes[at];
                    long block = BusService.BlockOf(lane);
                    if (!blocks.Contains(block)) blocks.Add(block);
                    last = at;
                    int next = -1;
                    foreach (int t in lane.TurnsAtEnd)
                    {
                        int to = network.Turns[t].ToLane;
                        if (network.Lanes[to].Kind != LaneKind.Rail) continue;
                        if (next >= 0) { next = -1; break; } // points: the next signal's business
                        next = to;
                    }

                    if (next < 0 || signals.Contains(next) || next == first || SingleRailIn(network, network.Lanes[next]) < 0) break;
                    at = next;
                }

                m_Covers[first] = (blocks.ToArray(), last);
            }
        }

        /// <summary>Whether a railway turn joins this lane at its start (into it) or at its end (out of it).</summary>
        static bool RailTurn(TrafficNetwork network, Lane lane, bool atStart)
        {
            foreach (int t in atStart ? lane.TurnsAtStart : lane.TurnsAtEnd)
            {
                Turn turn = network.Turns[t];
                if (network.Lanes[atStart ? turn.FromLane : turn.ToLane].Kind == LaneKind.Rail) return true;
            }

            return false;
        }

        /// <summary>The yaw that turns a model drawn facing glTF -X (lenses, buffers) to face trains running along <paramref name="d"/>: its game +X along -d.</summary>
        static float FacingTrains(float3 d) => AssetModels.YawOf(new float2(d.z, -d.x));

        static float3 Flat(float3 v) => math.normalizesafe(new float3(v.x, 0f, v.z), new float3(0f, 0f, 1f));

        void Place(TrafficNetwork network)
        {
            m_For = network;
            m_ForCatalog = AssetCatalog.Generation;
            m_Signals.Clear();
            m_Models.Clear();
            AssetCatalog catalog = AssetCatalog.Current;
            uint signalKey = catalog?.Find(SignalModel)?.Key ?? 0;
            uint gantryKey = catalog?.Find(GantryModel)?.Key ?? 0;
            uint shuntingKey = catalog?.Find(ShuntingSignalModel)?.Key ?? 0;

            // Tracks side by side on each road (both ways), for the gantries.
            var railLanesOnRoad = new Dictionary<long, int>();
            foreach (Lane lane in network.Lanes)
            {
                if (lane.Kind != LaneKind.Rail || lane.RoadId == 0) continue;
                railLanesOnRoad.TryGetValue(lane.RoadId, out int n);
                railLanesOnRoad[lane.RoadId] = n + 1;
            }

            m_RailPaths.Clear();
            m_OtherPaths.Clear();
            foreach (Lane lane in network.Lanes)
            {
                if (lane.Kind == LaneKind.Parking) continue;
                float2 min = new float2(float.MaxValue), max = new float2(float.MinValue);
                for (int i = 0; i < lane.Path.PointCount; i++)
                {
                    min = math.min(min, lane.Path[i].xz);
                    max = math.max(max, lane.Path[i].xz);
                }

                (lane.Kind == LaneKind.Rail ? m_RailPaths : m_OtherPaths).Add((lane.Path, min, max));
            }

            HashSet<int> homeLanes = HomeLanes(network);
            HashSet<int> blockSignals = BlockSignals(network, homeLanes);
            Cover(network, blockSignals);

            var ends = new List<TrackEnds.LaneEnd>();
            var gantryGroups = new Dictionary<(long road, int from), List<(int lane, float3 at, float3 d)>>();
            foreach (Lane lane in network.Lanes)
            {
                if (lane.Kind != LaneKind.Rail) continue;
                bool joinedIn = RailTurn(network, lane, atStart: true), joinedOut = RailTurn(network, lane, atStart: false);
                float3 start = lane.Path.PointAt(0f), end = lane.Path.PointAt(lane.Length);
                float3 dStart = Flat(lane.Path.DirectionAt(0f)), dEnd = Flat(lane.Path.DirectionAt(lane.Length));
                ends.Add(new TrackEnds.LaneEnd { Lane = lane.Id, AtStart = true, X = start.x, Y = start.y, Z = start.z, OutX = -dStart.x, OutZ = -dStart.z, Joined = joinedIn, RailKind = lane.RailKind });
                ends.Add(new TrackEnds.LaneEnd { Lane = lane.Id, AtStart = false, X = end.x, Y = end.y, Z = end.z, OutX = dEnd.x, OutZ = dEnd.z, Joined = joinedOut, RailKind = lane.RailKind });

                if (lane.Length < Inset * 2f) continue;

                // A siding's way out: a ground shunting signal before the points.
                if (shuntingKey != 0 && TrackEnds.ShuntingSignalAtExit(joinedIn, joinedOut, lane.Length))
                {
                    float3 at = lane.Path.PointAt(lane.Length - Inset);
                    float3 d = Flat(lane.Path.DirectionAt(lane.Length - Inset));
                    float3 side = OuterSide(lane, at, d, ShuntingAside);
                    float3 p = at + side * (float)TrackEnds.SignalAside(ShuntingAside, ShuntingAside, NearestOther(at, side, ShuntingAside + 1f));
                    p.y = StandHeight(at.y, p);
                    m_Models.Add(shuntingKey, p, FacingTrains(d));
                }

                // A home signal before the points of a junction, clear of its toe (#1148).
                if (homeLanes.Contains(lane.Id))
                {
                    float s = HomeSignals.PositionOn(lane.Length);
                    AddPost(signalKey, lane, lane.Path.PointAt(s), Flat(lane.Path.DirectionAt(s)), home: true);
                    AddDistant(signalKey, network, lane, blockSignals);
                }

                // A main signal a block apart on a plain run (#992), and after a junction where the blocks need one; none where nothing comes up to it (#417).
                if (!blockSignals.Contains(lane.Id)) continue;
                float3 entrance = lane.Path.PointAt(Inset);
                float3 dir = Flat(lane.Path.DirectionAt(Inset));
                if (gantryKey != 0 && lane.RoadId != 0 && railLanesOnRoad.TryGetValue(lane.RoadId, out int tracks) && tracks >= GantryFromTracks)
                {
                    var k = (lane.RoadId, lane.From);
                    if (!gantryGroups.TryGetValue(k, out var group)) gantryGroups[k] = group = new List<(int, float3, float3)>();
                    group.Add((lane.Id, entrance, dir));
                    continue;
                }

                AddPost(signalKey, lane, entrance, dir);
            }

            // Gantries over pairs of tracks going the same way, left to right; a track left over keeps its post.
            foreach (var group in gantryGroups.Values)
            {
                float3 right = new float3(group[0].d.z, 0f, -group[0].d.x);
                group.Sort((a, b) => math.dot(a.at - group[0].at, right).CompareTo(math.dot(b.at - group[0].at, right)));
                int i = 0;
                for (; i + 1 < group.Count; i++)
                {
                    var a = group[i];
                    var b = group[i + 1];
                    float spacing = math.length((b.at - a.at).xz);
                    float stretch = spacing / GantrySpacing;
                    if (stretch < GantryStretchMin || stretch > GantryStretchMax)
                    {
                        AddPost(signalKey, network.Lanes[a.lane], a.at, a.d);
                        continue;
                    }

                    float3 mid = (a.at + b.at) * 0.5f;
                    mid.y = StandHeight(mid.y, mid);
                    m_Models.Add(gantryKey, Matrix4x4.TRS(mid, Quaternion.Euler(0f, FacingTrains(a.d), 0f), new Vector3(1f, 1f, stretch)));
                    foreach (var t in new[] { a, b })
                    {
                        float3 over = t.at;
                        over.y = mid.y;
                        m_Signals.Add(new Signal { Lane = t.lane, Position = over, Facing = -t.d, OnGantry = true, DistantOf = -1 });
                    }

                    i++;
                }

                for (; i < group.Count; i++) AddPost(signalKey, network.Lanes[group[i].lane], group[i].at, group[i].d);
            }

            // Buffer stops at the open ends, standing on the last metres of the track, on its sleepers (#1176).
            TerrainMap map = MapSession.Current;
            double halfW = map != null ? map.Definition.Width * 0.5 : 0, halfL = map != null ? map.Definition.Length * 0.5 : 0;
            List<TrackEnds.Stop> stops = TrackEnds.Find(ends, halfW, halfL);
            BufferStopCount = 0;
            foreach (TrackEnds.Stop stop in stops)
            {
                if (m_RampEnds.Exists(r => math.distancesq(r, new float2((float)stop.X, (float)stop.Z)) < AtRamp * AtRamp)) continue; // lorries drive on there
                string piece = TrackEnds.EndPieceFor(stop.RailKind);
                // The region kit's buffer stop where it names one (#962, [models] buffer_stop).
                if (piece == TrackEnds.BufferStop) piece = Core.Regions.RegionKitCatalog.Model("buffer_stop", piece, catalog);
                uint key = piece != null ? catalog?.Find(piece)?.Key ?? 0 : 0;
                if (key == 0) continue;
                var d = new float3((float)stop.OutX, 0f, (float)stop.OutZ);
                var at = new float3((float)stop.X, (float)stop.Y, (float)stop.Z) - d * (float)(TrackEnds.Clearance - BufferFaceBeforeOrigin);
                // Drawn for standard gauge: stretched across the track to stand on its own rails (#1176).
                float across = (float)TrackEnds.EndPieceAcross(stop.Lane >= 0 && stop.Lane < network.Lanes.Count ? network.Lanes[stop.Lane].GaugeMm : OpenSquare.Core.Rail.TrackGauges.Unset);
                m_Models.Add(key, Matrix4x4.TRS(at, Quaternion.Euler(0f, FacingTrains(d), 0f), new Vector3(1f, 1f, across)));
                BufferStopCount++;
            }

            PlaceSignalBoxes(network, catalog?.Find(Core.Regions.RegionKitCatalog.Model("signal_box", TrackEnds.SignalBox, catalog))?.Key ?? 0);
        }

        /// <summary>The signal box's footprint (its model, 9 m along the track by 6.6 m) and how far from any lane its middle must stay, metres.</summary>
        const float BoxAside = 9f, BoxClear = 7f;

        /// <summary>Where along the track before a junction's points a signal box may stand, metres back from them.</summary>
        static readonly float[] BoxBack = { 40f, 70f, 110f };

        /// <summary>The signal boxes placed, for the debug overlay and tests.</summary>
        public int SignalBoxCount { get; private set; }

        /// <summary>
        /// One signal box per junction area (#436, <see cref="TrackEnds.JunctionAreas"/>):
        /// beside the track that runs into the area's first junction's points, a
        /// little way back from them, its glazed front to the line, on the first
        /// side and distance where it keeps clear of every lane (track, roads,
        /// pavements). An area with no clear spot has none. Drawn only.
        /// </summary>
        void PlaceSignalBoxes(TrafficNetwork network, uint key)
        {
            SignalBoxCount = 0;
            if (key == 0) return;
            // Points: a railway lane with two or more railway turns at its end splits the track there.
            var points = new Dictionary<int, int>();
            foreach (Lane lane in network.Lanes)
            {
                if (lane.Kind != LaneKind.Rail) continue;
                int splits = 0;
                foreach (int t in lane.TurnsAtEnd)
                {
                    if (network.Lanes[network.Turns[t].ToLane].Kind == LaneKind.Rail) splits++;
                }

                if (splits >= 2 && (!points.TryGetValue(lane.To, out int first) || lane.Id < first)) points[lane.To] = lane.Id;
            }

            var junctions = new List<(int id, double x, double z)>();
            foreach (int j in points.Keys)
            {
                float3 p = network.Intersections[j].Position;
                junctions.Add((j, p.x, p.z));
            }

            foreach (int j in TrackEnds.JunctionAreas(junctions))
            {
                Lane lane = network.Lanes[points[j]];
                bool placed = false;
                foreach (float back in BoxBack)
                {
                    if (placed || back >= lane.Length) break;
                    float s = lane.Length - back;
                    float3 at = lane.Path.PointAt(s);
                    // Not beside track on a structure or in a tunnel: it would stand in the water or the air (#986).
                    if (TrackEnds.OffGround(at.y, MapSession.GroundHeight(at.x, at.z))) continue;
                    float3 d = Flat(lane.Path.DirectionAt(s));
                    float3 right = new float3(d.z, 0f, -d.x);
                    foreach (float side in new[] { 1f, -1f })
                    {
                        float3 c = at + right * (side * BoxAside);
                        if (!ClearOfLanes(network, c.xz, BoxClear)) continue;
                        c.y = MapSession.GroundHeight(c.x, c.z);
                        // Its glazed front (+Z) to the track.
                        m_Models.Add(key, (Vector3)c, AssetModels.YawOf((-right * side).xz));
                        SignalBoxCount++;
                        placed = true;
                        break;
                    }
                }
            }
        }

        /// <summary>Whether no lane of the network passes within <paramref name="clear"/> metres of a point, seen from above.</summary>
        static bool ClearOfLanes(TrafficNetwork network, float2 p, float clear)
        {
            float clear2 = clear * clear;
            foreach (Lane lane in network.Lanes)
            {
                Polyline path = lane.Path;
                for (int i = 0; i + 1 < path.PointCount; i++)
                {
                    float2 a = path[i].xz, b = path[i + 1].xz, ab = b - a;
                    float len2 = math.lengthsq(ab);
                    float t = len2 > 1e-6f ? math.saturate(math.dot(p - a, ab) / len2) : 0f;
                    if (math.distancesq(p, a + ab * t) < clear2) return false;
                }
            }

            return true;
        }

        /// <summary>Where a signal beside track at <paramref name="trackY"/> stands at <paramref name="p"/>: the ground, or the deck or tunnel floor (#986).</summary>
        static float StandHeight(float trackY, float3 p) => (float)TrackEnds.StandHeight(trackY, MapSession.GroundHeight(p.x, p.z));

        /// <summary>A main signal on its post beside the track, on its outer border (#990), facing the trains.</summary>
        void AddPost(uint signalKey, Lane lane, float3 at, float3 d, bool home = false, int distantOf = -1)
        {
            float3 side = OuterSide(lane, at, d, Aside);
            float3 p = at + side * (float)TrackEnds.SignalAside(Aside, ShuntingAside, NearestOther(at, side, Aside + 1f));
            p.y = StandHeight(at.y, p);
            if (signalKey != 0) m_Models.Add(signalKey, (Vector3)p, FacingTrains(d));
            m_Signals.Add(new Signal { Lane = lane.Id, Position = p, Facing = -d, Home = home, DistantOf = distantOf });
        }

        /// <summary>The railway lanes' paths and their extents seen from above, for <see cref="OuterSide"/>; filled by <see cref="Place"/>.</summary>
        readonly List<(Polyline path, float2 min, float2 max)> m_RailPaths = new();

        /// <summary>Every other lane's (roads, shoulders, pavements; not parking), for <see cref="NearestOther"/> (#992).</summary>
        readonly List<(Polyline path, float2 min, float2 max)> m_OtherPaths = new();

        /// <summary>
        /// How far from a point on a track the nearest other lane's centre is on one side (<paramref name="side"/>,
        /// a unit vector across), seen from above, up to <paramref name="within"/> metres (farther counts as that far):
        /// a road beside the track pulls its signals in (#992).
        /// </summary>
        float NearestOther(float3 at, float3 side, float within)
        {
            float best = within;
            float2 p = at.xz, across = side.xz;
            foreach ((Polyline path, float2 min, float2 max) in m_OtherPaths)
            {
                if (p.x < min.x - within || p.y < min.y - within || p.x > max.x + within || p.y > max.y + within) continue;
                for (int i = 0; i + 1 < path.PointCount; i++)
                {
                    float2 a = path[i].xz, ab = path[i + 1].xz - a;
                    float len2 = math.lengthsq(ab);
                    float t = len2 > 1e-6f ? math.saturate(math.dot(p - a, ab) / len2) : 0f;
                    float2 q = a + ab * t;
                    if (math.dot(q - p, across) <= 0.1f) continue; // on the other side, or the track's own line
                    best = math.min(best, math.distance(p, q));
                }
            }

            return best;
        }

        /// <summary>
        /// The railway lanes with a main signal at their entrance (#992): after a junction always, otherwise
        /// where the track since the last signal reaches a block (<see cref="TrackEnds.BlockLength"/>), walking
        /// each plain run from its start; a lane too short for a signal passes the count on to the next. A
        /// closed loop with no junction gets one where the walk comes round.
        /// </summary>
        static HashSet<int> BlockSignals(TrafficNetwork network, HashSet<int> homeLanes)
        {
            var signals = new HashSet<int>();
            var sinceAtEnd = new Dictionary<int, double>();
            var chain = new List<int>();
            var onChain = new HashSet<int>();
            foreach (Lane first in network.Lanes)
            {
                if (first.Kind != LaneKind.Rail || sinceAtEnd.ContainsKey(first.Id)) continue;
                // Walk back along the single railway lane in, to the run's start or a lane already counted.
                chain.Clear();
                onChain.Clear();
                int at = first.Id;
                bool loop = false;
                while (true)
                {
                    chain.Add(at);
                    onChain.Add(at);
                    int before = SingleRailIn(network, network.Lanes[at]);
                    if (before < 0 || sinceAtEnd.ContainsKey(before)) break;
                    if (onChain.Contains(before)) { loop = true; break; }
                    at = before;
                }

                for (int k = chain.Count - 1; k >= 0; k--)
                {
                    Lane lane = network.Lanes[chain[k]];
                    int before = SingleRailIn(network, lane);
                    double since = before >= 0 && sinceAtEnd.TryGetValue(before, out double s) ? s : 0.0;
                    if (loop && k == chain.Count - 1) since = double.MaxValue;
                    bool joinedIn = RailTurn(network, lane, atStart: true);
                    // The home signal before a junction does the work of the exit signal after it (#1148): a block signal stands only a block after it.
                    bool placed = lane.Length >= Inset * 2f && TrackEnds.SignalDue(joinedIn, false, since, TrackEnds.PlainRunBlock(lane.RailKind));
                    if (placed) signals.Add(lane.Id);
                    sinceAtEnd[lane.Id] = homeLanes.Contains(lane.Id) ? HomeSignals.ClearBack
                        : placed ? lane.Length - Inset : Math.Min(since, double.MaxValue / 2) + lane.Length;
                }
            }

            return signals;
        }

        /// <summary>The one railway lane that runs into this one's start, or -1 when none or several do (a junction).</summary>
        static int SingleRailIn(TrafficNetwork network, Lane lane)
        {
            int found = -1;
            foreach (int t in lane.TurnsAtStart)
            {
                int from = network.Turns[t].FromLane;
                if (network.Lanes[from].Kind != LaneKind.Rail) continue;
                if (found >= 0 && found != from) return -1;
                found = from;
            }

            return found;
        }

        /// <summary>How many railway lanes a lane's end leads on to (more than one: points).</summary>
        static int RailTurnsAtEnd(TrafficNetwork network, Lane lane)
        {
            int n = 0;
            foreach (int t in lane.TurnsAtEnd)
            {
                if (network.Lanes[network.Turns[t].ToLane].Kind == LaneKind.Rail) n++;
            }

            return n;
        }

        /// <summary>
        /// The unit vector across the track, towards the side a signal <paramref name="aside"/> metres
        /// from it stands on (#990, <see cref="TrackEnds.SignalSide"/>): the outer border of the
        /// trackbed, not the space between tracks; the running side of the line's kind where both or
        /// neither are clear.
        /// </summary>
        float3 OuterSide(Lane lane, float3 at, float3 d, float aside)
        {
            float3 right = new float3(d.z, 0f, -d.x);
            RailKind kind = lane.RailKind > 0 ? (RailKind)(lane.RailKind - 1) : RailKind.Heavy;
            bool runOnLeft = RailRules.SideOf(kind, TrafficPresenter.SidesOfLane(lane.Id)) == Core.Setup.TrafficSide.Left;
            float nearRight = NearestTrack((at + right * aside).xz, aside), nearLeft = NearestTrack((at - right * aside).xz, aside);
            return right * TrackEnds.SignalSide(runOnLeft, nearRight, nearLeft, aside);
        }

        /// <summary>How far the nearest railway track's centre is from a point seen from above, up to <paramref name="within"/> metres (farther counts as that far).</summary>
        float NearestTrack(float2 p, float within)
        {
            float best = within * within;
            foreach ((Polyline path, float2 min, float2 max) in m_RailPaths)
            {
                if (p.x < min.x - within || p.y < min.y - within || p.x > max.x + within || p.y > max.y + within) continue;
                for (int i = 0; i + 1 < path.PointCount; i++)
                {
                    float2 a = path[i].xz, ab = path[i + 1].xz - a;
                    float len2 = math.lengthsq(ab);
                    float t = len2 > 1e-6f ? math.saturate(math.dot(p - a, ab) / len2) : 0f;
                    best = math.min(best, math.distancesq(p, a + ab * t));
                }
            }

            return math.sqrt(best);
        }

        void Draw(List<Matrix4x4> matrices, Color color)
        {
            if (matrices.Count == 0) return;
            var parameters = new RenderParams(CityMaterials.UnlitInFog(color)) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            for (int start = 0; start < matrices.Count; start += m_Buffer.Length)
            {
                int count = Mathf.Min(m_Buffer.Length, matrices.Count - start);
                matrices.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = InstanceBounds.Of(m_Cube, m_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, m_Cube, 0, m_Buffer, count);
            }
        }
    }
}
