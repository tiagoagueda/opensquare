using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>Where a new depot for an imported line could stand (#1272).</summary>
    public static partial class TransportEditor
    {
        /// <summary>How far apart along a street or track a depot is tried, metres.</summary>
        public const float DepotPlaceStep = 16f;

        /// <summary>
        /// The places a depot of <paramref name="type"/> could stand beside what its vehicles run on (tram track, railway,
        /// streets buses use), its gate at the edge and facing it: both sides, every <see cref="DepotPlaceStep"/>, those
        /// nearest any of the points <paramref name="near"/> first, at most <paramref name="most"/>. Not checked: what is in
        /// the way is <see cref="Place"/>'s to say. Not beside a deck or a tunnel.
        /// </summary>
        public static List<(float3 position, float yaw)> DepotPlaces(EntityManager em, TransportFacilityType type, IReadOnlyList<float3> near, int most)
        {
            var places = new List<(float metres, float3 position, float yaw)>();
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < segments.Length; i++)
            {
                CrossSection section = SegmentCrossSection.Read(em, entities[i]);
                bool runs = type.IsRail ? section.Network == TrackNetwork.Rail
                    : type.Kind == TransportFacilityKind.TramDepot ? HasTramTrack(em, entities[i])
                    : section.Class != RoadClass.Motorway && BusStopRules.CarriesBuses(section);
                if (!runs) continue;
                Bezier3 curve = segments[i].Curve;
                float back = DepotSetBack(em, entities[i], type) + type.Depth * 0.5f;
                int n = math.max(1, (int)(segments[i].Length / DepotPlaceStep));
                for (int k = 0; k < n; k++)
                {
                    float t = (k + 0.5f) / n;
                    float3 on = SurfaceOf(em, entities[i], segments[i].Vertical, curve.Position(t));
                    if (OffGroundAt(on)) continue;
                    float2 along = math.normalizesafe(curve.Direction(t).xz, new float2(1f, 0f));
                    float2 right = new float2(along.y, -along.x);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float2 xz = on.xz + right * (side * back);
                        float metres = float.MaxValue;
                        foreach (float3 p in near) metres = math.min(metres, math.distance(p.xz, xz));
                        float2 facing = -right * side;
                        places.Add((metres, new float3(xz.x, GroundAt(new float3(xz.x, 0f, xz.y)), xz.y), math.atan2(facing.x, facing.y)));
                    }
                }
            }

            // By distance, then by place: the same order on every machine.
            places.Sort((a, b) =>
            {
                int c = a.metres.CompareTo(b.metres);
                if (c == 0) c = a.position.x.CompareTo(b.position.x);
                return c != 0 ? c : a.position.z.CompareTo(b.position.z);
            });
            var list = new List<(float3 position, float yaw)>(math.min(most, places.Count));
            for (int i = 0; i < places.Count && i < most; i++) list.Add((places[i].position, places[i].yaw));
            return list;
        }

        /// <summary>From the middle of a road or track to the front of a facility beside it, metres: a station stands behind its platform, which runs along the track 1.7 m beyond the outer rails.</summary>
        static float DepotSetBack(EntityManager em, Entity segment, TransportFacilityType type) => type.PlatformMetres > 0f
            ? RailSections.PlatformEdge(SegmentCrossSection.Read(em, segment)) + type.PlatformSetBack
            : SegmentCrossSection.HalfWidth(em, segment) + 1f;
    }
}
