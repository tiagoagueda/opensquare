using System;
using System.Collections.Generic;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using TravelMode = OpenSquare.Core.Traffic.TravelMode;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// Route tracing (#666): while a road's or a junction's card traces it, every
    /// <see cref="RefreshSeconds"/> of real time the vehicles on it (a junction's
    /// approaches and turns) are added to a <see cref="RouteTrace"/>, once each,
    /// and drawn: the way ahead of them, lane by lane, as wide as the trips that
    /// go on there; the way behind, where it is known, in another colour; a
    /// dashed line back to the trip's start where a vehicle was routed again on
    /// the way; discs where the trips start and end, by kind of place, sized by
    /// count; and at a junction, its turns as wide as the vehicles that took
    /// them. The trace accumulates while the card stays open; closing it clears
    /// it. Reads the simulation only: no command, nothing saved, each player
    /// traces on their own screen. Off, it costs nothing.
    /// </summary>
    public sealed class RouteTraceView : MonoBehaviour
    {
        /// <summary>Real seconds between two looks at the traced road.</summary>
        public const float RefreshSeconds = 2f;

        const float Lift = 1.9f, BehindLift = 1.8f, TurnLift = 2.1f;
        const float ThinnestHalfWidth = 0.5f, WidestHalfWidth = 5f;
        const float SmallestDisc = 5f, LargestDisc = 30f, Dash = 8f;

        static RouteTraceView s_Instance;
        static readonly RouteTrace s_Trace = new RouteTrace();
        static Entity s_Segment = Entity.Null, s_Node = Entity.Null;
        static Func<bool> s_StillWanted;

        /// <summary>The trace being drawn (empty while none): the card reads its counts.</summary>
        public static RouteTrace Trace => s_Trace;

        /// <summary>Whether a road or junction is traced now.</summary>
        public static bool Active => s_Segment != Entity.Null || s_Node != Entity.Null;

        /// <summary>Whether this road segment or junction node is the one traced.</summary>
        public static bool IsTracing(Entity roadOrNode) => roadOrNode != Entity.Null && (roadOrNode == s_Segment || roadOrNode == s_Node);

        /// <summary>
        /// Starts tracing a road segment, from nothing. <paramref name="stillWanted"/> says, each frame,
        /// whether its card is still open on it; once it says no, the trace ends and is cleared.
        /// </summary>
        public static void TraceRoad(Entity segment, Func<bool> stillWanted) => Begin(segment, Entity.Null, stillWanted);

        /// <summary>Starts tracing a junction (its approaches and turns), as <see cref="TraceRoad"/>.</summary>
        public static void TraceJunction(Entity node, Func<bool> stillWanted) => Begin(Entity.Null, node, stillWanted);

        /// <summary>Ends the trace and clears it.</summary>
        public static void Stop()
        {
            s_Segment = s_Node = Entity.Null;
            s_StillWanted = null;
            s_Trace.Clear();
            if (s_Instance != null) s_Instance.Forget();
        }

        static void Begin(Entity segment, Entity node, Func<bool> stillWanted)
        {
            Stop();
            s_Segment = segment;
            s_Node = node;
            s_StillWanted = stillWanted;
            if (s_Instance == null) s_Instance = new GameObject("Route trace").AddComponent<RouteTraceView>();
            s_Instance.m_LookAt = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Instance = null;
            s_Segment = s_Node = Entity.Null;
            s_StillWanted = null;
            s_Trace.Clear();
        }

        Mesh m_Mesh;
        Material[] m_Materials;
        float m_LookAt;
        TrafficNetwork m_Network;
        readonly List<int> m_Watched = new List<int>();
        readonly HashSet<int> m_JunctionTurns = new HashSet<int>();

        /// <summary>Straight lines from a trip's start to where its known way begins (routed again on the way), x, z pairs.</summary>
        readonly List<(float2 from, float2 to)> m_Rerouted = new List<(float2, float2)>();

        readonly List<int> m_Ahead = new List<int>();
        readonly List<int> m_Behind = new List<int>();

        void Awake()
        {
            m_Mesh = new Mesh { name = "Route trace" };
            m_Mesh.MarkDynamic();
        }

        void OnDestroy()
        {
            Destroy(m_Mesh);
            if (s_Instance == this) s_Instance = null;
        }

        void Forget()
        {
            m_Network = null;
            m_Watched.Clear();
            m_JunctionTurns.Clear();
            m_Rerouted.Clear();
            m_Materials = null;
            if (m_Mesh != null) m_Mesh.Clear();
        }

        void LateUpdate()
        {
            if (!Active)
            {
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || s_StillWanted == null || !s_StillWanted())
            {
                Stop();
                return;
            }

            if (Time.unscaledTime >= m_LookAt)
            {
                m_LookAt = Time.unscaledTime + RefreshSeconds;
                Look(world);
            }

            if (m_Materials == null)
            {
                return;
            }

            for (int i = 0; i < m_Materials.Length && i < m_Mesh.subMeshCount; i++)
            {
                if (m_Materials[i] == null || m_Mesh.GetSubMesh(i).indexCount == 0) continue;
                var rp = new RenderParams(m_Materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
            }
        }

        /// <summary>Adds the vehicles on the traced road or junction not yet counted, then draws the trace again.</summary>
        void Look(World world)
        {
            TrafficSystem traffic = world.GetExistingSystemManaged<TrafficSystem>();
            TrafficSim sim = traffic?.Sim;
            if (sim == null || !traffic.FollowsRoads)
            {
                return;
            }

            if (!ReferenceEquals(sim.Network, m_Network))
            {
                // The roads changed (or the first look): find the traced lanes and turns again.
                m_Network = sim.Network;
                Watch(world.EntityManager, traffic);
            }

            HouseholdTraffic households = HouseholdTrafficSystem.Of(world);
            BusService lines = TransportSystem.Of(world)?.Buses;
            TrafficFreightCarrier freight = traffic.Freight;
            foreach (int t in m_Watched)
            {
                if (s_Trace.Full) break;
                if (t < 0 || t >= m_Network.Lanes.Count + m_Network.Turns.Count) continue;
                foreach (int id in sim.QueueOf(t))
                {
                    if (s_Trace.Full) break;
                    if (id < 0 || id >= sim.Agents.Count || s_Trace.Has(id)) continue;
                    TrafficAgent agent = sim.Agents[id];
                    if (agent.Finished || !agent.IsVehicle || agent.Route == null || agent.Route.Steps.Count == 0) continue;
                    AddAgent(sim, agent, households, lines, freight);
                }
            }

            Draw();
        }

        /// <summary>The lanes of the traced road, or a junction's turns and the lanes coming into it.</summary>
        void Watch(EntityManager em, TrafficSystem traffic)
        {
            m_Watched.Clear();
            m_JunctionTurns.Clear();
            if (s_Segment != Entity.Null)
            {
                for (int lane = 0; lane < m_Network.Lanes.Count; lane++)
                {
                    if (traffic.SegmentOfLane(lane) == s_Segment && TrafficFlowView.IsDrawn(m_Network.Lanes[lane].Kind)) m_Watched.Add(lane);
                }

                return;
            }

            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            int j = lanes?.Nodes == null ? -1 : Array.IndexOf(lanes.Nodes, s_Node);
            if (j < 0 || j >= m_Network.Intersections.Count)
            {
                return;
            }

            foreach (int turn in m_Network.Intersections[j].Turns)
            {
                if (m_Network.Turns[turn].IsWalking) continue;
                int t = m_Network.TurnTraversable(turn);
                m_JunctionTurns.Add(t);
                m_Watched.Add(t);
            }

            foreach (int lane in m_Network.IncomingLanes(j))
            {
                if (TrafficFlowView.IsDrawn(m_Network.Lanes[lane].Kind)) m_Watched.Add(m_Network.LaneTraversable(lane));
            }
        }

        void AddAgent(TrafficSim sim, TrafficAgent agent, HouseholdTraffic households, BusService lines, TrafficFreightCarrier freight)
        {
            Route route = agent.Route;
            int step = math.clamp(agent.Step, 0, route.Steps.Count - 1);
            m_Ahead.Clear();
            m_Behind.Clear();
            int turn = -1;
            for (int i = 0; i < route.Steps.Count; i++)
            {
                int t = route.Steps[i].Traversable;
                if (i < step) m_Behind.Add(t);
                else m_Ahead.Add(t);
                if (turn < 0 && m_JunctionTurns.Contains(t)) turn = t;
            }

            float3 start = m_Network.PathOf(route.Steps[0].Traversable).PointAt(math.max(0f, route.StartOffset));
            Polyline lastPath = m_Network.PathOf(route.Steps[route.Steps.Count - 1].Traversable);
            float3 end = lastPath.PointAt(math.clamp(route.EndOffset, 0f, lastPath.Length));
            var routeStart = new TracePlace(TraceEnd.Other, start.x, start.z);
            var routeEnd = new TracePlace(TraceEnd.Other, end.x, end.z);

            int weight = 1;
            TraceKind kind;
            TracePlace? from, to;
            if (households != null && households.TryTrip(agent.Id, out TripRequest trip))
            {
                weight = Math.Max(1, (int)trip.Weight);
                from = Place(trip.From);
                to = Place(trip.To);
                kind = KindOf(trip);
                if (!RouteTrace.BehindReachesOrigin(start.x, start.z, trip.From.Position.x, trip.From.Position.z) && m_Rerouted.Count < RouteTrace.MaxVehicles)
                {
                    m_Rerouted.Add((trip.From.Position.xz, start.xz));
                }
            }
            else if ((lines != null && lines.LineOf(agent.Id) > 0) || agent.Mode == TravelMode.Bus || agent.Mode == TravelMode.Tram || agent.Mode == TravelMode.Train)
            {
                // A line's vehicle runs stop to stop: its way, no ends of its own.
                kind = TraceKind.Transit;
                from = null;
                to = null;
            }
            else if (freight != null && freight.TryOnBoard(agent.Id, out TrafficFreightCarrier.OnBoard load))
            {
                kind = TraceKind.Freight;
                from = new TracePlace(TraceEnd.Firm, start.x, start.z);
                to = new TracePlace(TraceEnd.Firm, load.To.X, load.To.Z);
            }
            else
            {
                kind = TraceKind.Service;
                from = routeStart;
                to = routeEnd;
            }

            s_Trace.Add(agent.Id, weight, kind, m_Ahead, m_Behind, turn, from, to);
        }

        /// <summary>A household trip's kind: its purpose, a way home by where it comes from, and beyond the map at both ends through traffic.</summary>
        static TraceKind KindOf(in TripRequest trip)
        {
            if (trip.From.Kind == PlaceKind.Outside && trip.To.Kind == PlaceKind.Outside) return TraceKind.Through;
            TripPurpose purpose = trip.Purpose;
            if (purpose == TripPurpose.Home)
            {
                switch (trip.From.Kind)
                {
                    case PlaceKind.Work: return TraceKind.Work;
                    case PlaceKind.School: return TraceKind.School;
                    case PlaceKind.Shops: return TraceKind.Shopping;
                    default: return TraceKind.Leisure;
                }
            }

            return purpose switch
            {
                TripPurpose.Work => TraceKind.Work,
                TripPurpose.School => TraceKind.School,
                TripPurpose.Escort => TraceKind.School,
                TripPurpose.Shopping => TraceKind.Shopping,
                _ => TraceKind.Leisure,
            };
        }

        static TracePlace? Place(in PlaceRef place)
        {
            if (!place.IsSet) return null;
            TraceEnd kind = place.Kind switch
            {
                PlaceKind.Home => TraceEnd.Home,
                PlaceKind.Work => TraceEnd.Work,
                PlaceKind.School => TraceEnd.School,
                PlaceKind.Shops => TraceEnd.Shop,
                PlaceKind.Leisure => TraceEnd.Leisure,
                PlaceKind.Outside => TraceEnd.Edge,
                _ => TraceEnd.Other,
            };
            return new TracePlace(kind, place.Position.x, place.Position.z);
        }

        /// <summary>The colour of a kind of trip end, on the map and on the card: the palette's series colours.</summary>
        public static Rgb EndColour(TraceEnd kind) => ColourPalettes.Series((int)kind);

        // Buckets: 0 the way ahead, 1 the way behind and the dashed lines, 2 the junction's turns,
        // 3 the discs' white rims, then one per kind of end.
        const int AheadBucket = 0, BehindBucket = 1, TurnBucket = 2, RimBucket = 3, FirstEndBucket = 4;

        void Draw()
        {
            int ends = Enum.GetValues(typeof(TraceEnd)).Length;
            var builder = new UtilityMeshBuilder(FirstEndBucket + ends);
            m_Materials = new Material[FirstEndBucket + ends];
            m_Materials[AheadBucket] = ViewColours.Unlit(ViewTone.Mark);
            m_Materials[BehindBucket] = ViewColours.Unlit(ViewTone.Special);
            m_Materials[TurnBucket] = ViewColours.Unlit(ViewTone.Good);
            m_Materials[RimBucket] = CityMaterials.Unlit(ViewColours.Of(ColourPalettes.Tone(UiTone.OnDark)));
            for (int k = 0; k < ends; k++) m_Materials[FirstEndBucket + k] = CityMaterials.Unlit(ViewColours.Of(EndColour((TraceEnd)k)));

            long busiest = s_Trace.Busiest;
            foreach (KeyValuePair<int, long> kv in s_Trace.Behind)
            {
                if (s_Trace.Ahead.ContainsKey(kv.Key)) continue; // ahead of some and behind others: drawn as ahead
                Ribbon(builder, BehindBucket, kv.Key, RouteTrace.HalfWidth(kv.Value, busiest, ThinnestHalfWidth, WidestHalfWidth), BehindLift);
            }

            foreach (KeyValuePair<int, long> kv in s_Trace.Ahead)
            {
                Ribbon(builder, AheadBucket, kv.Key, RouteTrace.HalfWidth(kv.Value, busiest, ThinnestHalfWidth, WidestHalfWidth), Lift);
            }

            long turnsBusiest = 1;
            foreach (long n in s_Trace.Turns.Values) turnsBusiest = Math.Max(turnsBusiest, n);
            foreach (KeyValuePair<int, long> kv in s_Trace.Turns)
            {
                float half = RouteTrace.HalfWidth(kv.Value, turnsBusiest, ThinnestHalfWidth, WidestHalfWidth);
                Ribbon(builder, TurnBucket, kv.Key, half, TurnLift);
                if (kv.Key < m_Network.Lanes.Count + m_Network.Turns.Count)
                {
                    // The arrow's head: a disc where the turn comes out.
                    builder.AddDisc(TurnBucket, PaintedTraffic.LineOf(m_Network, kv.Key).End, half * 1.6f, TurnLift + 0.05f);
                }
            }

            foreach ((float2 from, float2 to) in m_Rerouted)
            {
                Dashed(builder, from, to);
            }

            List<TraceDisc> discs = s_Trace.Discs();
            long most = discs.Count > 0 ? discs[0].Count : 1;
            foreach (TraceDisc disc in discs)
            {
                float radius = SmallestDisc + (LargestDisc - SmallestDisc) * (float)Math.Sqrt(disc.Count / (double)most);
                var at = new float3(disc.X, MapSession.GroundHeight(disc.X, disc.Z), disc.Z);
                builder.AddDisc(RimBucket, at, radius, Lift + 0.2f);
                // Where trips start, a full disc; where they end, a ring round a white middle.
                builder.AddDisc(FirstEndBucket + (int)disc.Kind, at, radius * 0.8f, Lift + 0.25f);
                if (!disc.Origin) builder.AddDisc(RimBucket, at, radius * 0.4f, Lift + 0.3f);
            }

            builder.ToMesh(m_Mesh);
        }

        void Ribbon(UtilityMeshBuilder builder, int bucket, int traversable, float half, float lift)
        {
            if (traversable < 0 || traversable >= m_Network.Lanes.Count + m_Network.Turns.Count) return;
            Polyline path = PaintedTraffic.LineOf(m_Network, traversable);
            for (int k = 0; k + 1 < path.PointCount; k++)
            {
                float3 a = path[k], b = path[k + 1];
                if (a.y > MapSession.GroundHeight(a.x, a.z) + 2f && b.y > MapSession.GroundHeight(b.x, b.z) + 2f)
                {
                    // On a bridge or viaduct: along the deck, not the ground under it.
                    builder.AddSpan(bucket, a + new float3(0f, lift, 0f), b + new float3(0f, lift, 0f), half, false);
                }
                else
                {
                    builder.AddRibbon(bucket, a, b, half, lift);
                }
            }
        }

        /// <summary>A dashed straight line on the ground: the part of a trip's way that is not known.</summary>
        static void Dashed(UtilityMeshBuilder builder, float2 from, float2 to)
        {
            float length = math.distance(from, to);
            if (length < 1f) return;
            float2 step = (to - from) / length;
            for (float s = 0f; s < length; s += 2f * Dash)
            {
                float2 a = from + step * s, b = from + step * math.min(length, s + Dash);
                builder.AddRibbon(BehindBucket, new float3(a.x, 0f, a.y), new float3(b.x, 0f, b.y), ThinnestHalfWidth, BehindLift);
            }
        }
    }
}
