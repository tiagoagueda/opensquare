using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>Where a new yard track starts or ends by the railway there is (#1363): at the free end of a track, or beside one.</summary>
    public struct RailSnap
    {
        public bool Any, FreeEnd;
        public float2 At;

        /// <summary>At a free end, the way its track points on; beside a track, along it.</summary>
        public float2 Way;

        /// <summary>Beside a track, the way from it: where the yard's other tracks go. Zero at a free end.</summary>
        public float2 Away;
    }

    /// <summary>A road that something on the ground faces: the point on its middle nearest the pointer, and the way to it.</summary>
    public struct RoadFront
    {
        public Entity Road;
        public float2 Origin, Forward;

        /// <summary>How far the front keeps from the road's middle, metres.</summary>
        public float Gap;

        public readonly float2 Right => new float2(Forward.y, -Forward.x);
    }

    /// <summary>Where the freight tools put what is under the pointer: against the railway, the roads and the parts there are. Nothing here judges or prices.</summary>
    public static partial class FreightQueries
    {
        /// <summary>How near the pointer must be to the free end of a track to run on from it, metres.</summary>
        const float FreeEndReach = 5f;

        /// <summary>
        /// The railway a yard's first track runs on from or lies beside, near a point: a free end first, else the line
        /// <paramref name="spacing"/> metres off the outer track of the nearest one, on the pointer's side.
        /// </summary>
        public static RailSnap SnapRail(EntityManager em, float3 p, float spacing)
        {
            Entity node = RoadNetworkEditor.FindNode(em, p, FreeEndReach);
            if (node != Entity.Null && FreeWay(em, node, out float2 way)) return new RailSnap { Any = true, FreeEnd = true, At = em.GetComponentData<RoadNode>(node).Position.xz, Way = way };

            Entity segment = RoadNetworkEditor.FindSegment(em, p, 30f, out float t, TrackNetwork.Rail);
            if (segment == Entity.Null) return default;
            Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
            float2 middle = curve.Position(t).xz, along = math.normalizesafe(curve.Direction(t).xz), off = p.xz - middle;
            // Past the track's end there is nothing to lie beside.
            if (math.abs(math.dot(off, along)) > 1f) return default;
            var right = new float2(along.y, -along.x);
            int side = math.dot(off, right) < 0f ? -1 : 1;
            float edge = PlatformGeometry.EdgeOffset(SegmentCrossSection.Read(em, segment), side);
            float apart = spacing + (float.IsNaN(edge) ? 0f : math.max(0f, edge - PlatformGeometry.TrackToEdge));
            return math.length(off) > apart + FreightDrawing.SnapReach ? default : new RailSnap { Any = true, At = middle + right * (side * apart), Way = along, Away = right * side };
        }

        // Whether one railway ends at a node, and the way it points on.
        static bool FreeWay(EntityManager em, Entity node, out float2 way)
        {
            way = default;
            if (StationQueries.Arms(em, node) != 1) return false;
            Entity segment = em.GetBuffer<NodeSegment>(node, true)[0].Segment;
            if (SegmentCrossSection.Read(em, segment).Network != TrackNetwork.Rail) return false;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            way = math.normalizesafe(s.End == node ? s.Curve.Direction(1f).xz : -s.Curve.Direction(0f).xz);
            return math.lengthsq(way) > 0.5f;
        }

        /// <summary>Where a new place on one side of a track may lie against something: the ends of the places and platforms there.</summary>
        public static void MarksOn(EntityManager em, Entity segment, int side, Entity except, List<float> into)
        {
            into.Clear();
            var places = new List<Entity>();
            PlacesOn(em, segment, places);
            foreach (Entity e in places)
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (e == except || (side != 0 && p.Side != 0 && p.Side != side)) continue;
                into.Add(p.From);
                into.Add(p.To);
            }

            foreach (Entity e in StationQueries.PlatformsOn(em, segment))
            {
                Platform p = em.GetComponentData<Platform>(e);
                if (side != 0 && p.Side != side) continue;
                into.Add(p.From);
                into.Add(p.To);
            }
        }

        /// <summary>The ground of the parts within some metres of a point.</summary>
        public static void GroundNear(EntityManager em, float2 p, float reach, Entity except, List<Rect2> into)
        {
            into.Clear();
            if (!Any(em)) return;
            var box = new float4(p, p);
            var ground = new List<Rect2>();
            void Add(List<Entity> parts)
            {
                foreach (Entity e in parts)
                {
                    if (e == except || !MayReach(em, e, box, reach)) continue;
                    ground.Clear();
                    Footprint(em, e, ground);
                    foreach (Rect2 r in ground)
                    {
                        if (HazardZones.Distance(r, p) <= reach) into.Add(r);
                    }
                }
            }

            Add(All<LoadingPlace>(em));
            Add(All<FreightStorage>(em));
            Add(All<TerminalPart>(em));
        }

        /// <summary>The way a store near a point looks: as the part beside it, else as the nearest track or road, else north.</summary>
        /// <param name="near">The ground of the parts there (<see cref="GroundNear"/>).</param>
        public static float2 WayAt(EntityManager em, float2 p, List<Rect2> near)
        {
            float best = 20f;
            var way = new float2(0f, 1f);
            foreach (Rect2 r in near)
            {
                float d = HazardZones.Distance(r, p);
                if (d >= best) continue;
                best = d;
                way = r.Forward;
            }

            if (best < 20f) return way;
            var point = new float3(p.x, 0f, p.y);
            Entity segment = RoadNetworkEditor.FindSegment(em, point, 60f, out float t);
            if (segment == Entity.Null) return way;
            Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
            float2 to = curve.Position(t).xz - p, along = math.normalizesafe(curve.Direction(t).xz, way);
            var across = new float2(along.y, -along.x);
            return math.dot(across, to) < 0f ? -across : across;
        }

        /// <summary>The road that docks or a gate at a point face; false when there is none near.</summary>
        public static bool FrontAt(EntityManager em, float2 p, out RoadFront front)
        {
            front = default;
            Entity road = RoadNetworkEditor.FindSegment(em, new float3(p.x, 0f, p.y), 80f, out float t, TrackNetwork.Road);
            if (road == Entity.Null) return false;
            Bezier3 curve = em.GetComponentData<RoadSegment>(road).Curve;
            float2 middle = curve.Position(t).xz, along = math.normalizesafe(curve.Direction(t).xz, new float2(1f, 0f)), to = middle - p;
            var across = new float2(along.y, -along.x);
            front = new RoadFront
            {
                Road = road, Origin = middle, Forward = math.dot(across, to) < 0f ? -across : across, Gap = SegmentCrossSection.HalfWidth(em, road) + 0.5f,
            };
            return true;
        }

        /// <summary>How far behind the front's origin something from x to x metres along it must stand to be off the road, which may bend.</summary>
        public static float BehindRoad(EntityManager em, in RoadFront front, float fromX, float toX)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(front.Road);
            float nearest = 0f;
            int samples = math.clamp((int)math.ceil(s.Length / 2f), 2, 500);
            for (int i = 0; i <= samples; i++)
            {
                float2 d = s.Curve.Position(i / (float)samples).xz - front.Origin;
                float x = math.dot(d, front.Right), y = math.dot(d, front.Forward);
                // A road that comes round behind is not the one it faces.
                if (x >= fromX - front.Gap && x <= toX + front.Gap && y > -30f) nearest = math.min(nearest, y);
            }

            return front.Gap - nearest;
        }

        /// <summary>
        /// Where a ready-made terminal lies for the pointer: its tracks running on from a free end of track near, else its
        /// front to the nearest railway, else to the north; its yaw in degrees.
        /// </summary>
        /// <param name="turn">Degrees the player turned it; then it runs on from nothing.</param>
        public static (float2 at, float yaw) PresetAt(EntityManager em, string facilityType, float2 p, float turn)
        {
            var forward = new float2(0f, 1f);
            Entity rail = RoadNetworkEditor.FindSegment(em, new float3(p.x, 0f, p.y), 150f, out float t, TrackNetwork.Rail);
            if (rail != Entity.Null)
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(rail).Curve;
                float2 along = math.normalizesafe(curve.Direction(t).xz, new float2(1f, 0f)), across = new float2(along.y, -along.x);
                forward = math.dot(across, curve.Position(t).xz - p) < 0f ? -across : across;
            }

            if (math.abs(turn) > 0.01f) return (p, Within(FreightDrawing.YawOf(forward) + turn));
            List<DeclaredPart> tracks = DeclaredGround.TracksOf(TerminalLayouts.Preset(TransportCatalog.Type(facilityType)));
            float reach = 0f, best = 20f;
            foreach (DeclaredPart track in tracks) reach = math.max(reach, math.length(new float2(math.abs(track.X) + track.Length / 2f, track.Z)) + best);
            (float2 at, float2 forward) found = (p, forward);
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>());
            using NativeArray<Entity> nodes = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadNode> all = query.ToComponentDataArray<RoadNode>(Allocator.Temp);
            for (int i = 0; tracks.Count > 0 && i < nodes.Length; i++)
            {
                float2 end = all[i].Position.xz;
                if (math.distance(end, p) > reach || !FreeWay(em, nodes[i], out float2 way)) continue;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    // Its right is along its tracks: from their left ends on, or from their right ends back.
                    float2 right = way * sign, looks = new float2(-right.y, right.x);
                    foreach (DeclaredPart track in tracks)
                    {
                        float2 at = end - right * (track.X - sign * track.Length / 2f) - looks * track.Z;
                        float d = math.distance(at, p);
                        if (d >= best) continue;
                        best = d;
                        found = (at, looks);
                    }
                }
            }

            return (found.at, Within(FreightDrawing.YawOf(found.forward)));
        }

        static float Within(float yaw) => FreightSpans.Round(yaw - 360f * math.floor((yaw + 180f) / 360f));

        /// <summary>What a store would hold, kilograms: a container stack more under a gantry crane than behind lifting vehicles.</summary>
        public static long HoldsKg(EntityManager em, FreightStorageKind kind, in Rect2 ground, int step, TankProduct product)
        {
            LoadingPlaceKind served = LoadingPlaceKind.None;
            if (kind == FreightStorageKind.ContainerStack)
            {
                float2 centre = ground.Centre;
                float nearest = float.PositiveInfinity;
                Entity terminal = Joins(em, new List<Rect2> { ground }, FreightPartChecks.JoinReach, parcelsToo: false);
                if (terminal != Entity.Null)
                {
                    foreach (Entity e in Of<LoadingPlace>(em, terminal))
                    {
                        LoadingPlaceKind place = em.GetComponentData<LoadingPlace>(e).Kind;
                        if (!LoadingPlaceKinds.IsContainer(place)) continue;
                        float d = math.distance(Middle(em, e).xz, centre);
                        if (d >= nearest) continue;
                        nearest = d;
                        served = place;
                    }
                }
            }

            return FreightPlaceRules.Current.StorageKg(kind, ground.Area, step, served, product);
        }

        /// <summary>The points to the line that a place beside a track brings with it, and its price has in it; None when its terminal has them.</summary>
        public static YardConnection BringsConnection(EntityManager em, Entity segment, in LoadingPlaceRequest request)
        {
            var ground = new List<Rect2>();
            Strip(StationQueries.Track(em, segment), request.From, request.To, request.Side, request.Width, ground);
            if (LotUnder(em, ground, out _) is var lot && lot != Entity.Null) return SidingConnection(FreightEditor.FirmsTerminal(em, (long)PersistentIds.Of(em, lot)));
            return ground.Count == 0 ? YardConnection.None : ConnectionToBuy(em, Joins(em, ground, FreightPartChecks.JoinReach, parcelsToo: false), segment);
        }
    }
}
