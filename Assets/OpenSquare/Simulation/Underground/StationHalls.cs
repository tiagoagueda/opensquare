using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The halls of everything people get on and off at below ground (#1679), for the tunnels' inside view
    /// (<see cref="StationRooms"/>): the boxes and caverns of drawn platforms (<see cref="StationBoxes"/>) and the old
    /// stations' boxes with their two platforms (<see cref="UndergroundStationEditor"/>), and the stops and rescue platforms
    /// tunnels were widened for (<see cref="TunnelHallEditor"/>). Read only.
    /// </summary>
    public static class StationHalls
    {
        /// <summary>Changes whenever <see cref="Read"/> could give something else, besides the roads' own version. Cheap: asked every frame.</summary>
        public static int Signature(EntityManager em)
        {
            using EntityQuery parts = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            using EntityQuery stations = em.CreateEntityQuery(ComponentType.ReadOnly<UndergroundStation>());
            using EntityQuery halls = em.CreateEntityQuery(ComponentType.ReadOnly<TunnelHall>());
            return HashCode.Combine(StationPartPlacer.Version, parts.CalculateEntityCount(), stations.CalculateEntityCount(), halls.CalculateEntityCount());
        }

        public static List<StationHall> Read(EntityManager em)
        {
            var halls = new List<StationHall>();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>()))
            using (NativeArray<Entity> parts = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in parts)
                {
                    StationPart part = em.GetComponentData<StationPart>(e);
                    if (StationPartKinds.IsEnvelope(part.Kind) && Drawn(em, part) is StationHall hall) halls.Add(hall);
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UndergroundStation>(), ComponentType.ReadOnly<TransportFacility>()))
            using (NativeArray<Entity> stations = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in stations)
                {
                    if (Old(em, e) is StationHall hall) halls.Add(hall);
                }
            }

            TunnelHallEditor.AddRooms(em, halls);
            return halls;
        }

        /// <summary>The hall round a drawn platform: it follows its track, with the platform's back wall on one side.</summary>
        static StationHall Drawn(EntityManager em, in StationPart box)
        {
            if (box.Platform == Entity.Null || !em.Exists(box.Platform) || !em.HasComponent<Platform>(box.Platform)) return null;
            Platform p = em.GetComponentData<Platform>(box.Platform);
            if (p.Segment == Entity.Null || !em.Exists(p.Segment) || !em.HasComponent<RoadSegment>(p.Segment)) return null;
            float edge = PlatformGeometry.EdgeOffset(SegmentCrossSection.Read(em, p.Segment), p.Side);
            if (float.IsNaN(edge)) edge = PlatformGeometry.TrackToEdge;
            float back = edge + p.Width + StationBoxes.BackWall, front = back - box.Width + UndergroundStations.Wall;
            return new StationHall
            {
                Path = Along(em.GetComponentData<RoadSegment>(p.Segment).Curve, p.From, p.To, math.max(0f, (box.Length - p.Length) * 0.5f)),
                Left = p.Side < 0 ? -back : front, Right = p.Side < 0 ? -front : back,
                Roof = Roof(box.Rise), Lit = TunnelPower.IsPowered(p.Segment),
                Rise = box.Kind == StationPartKind.Cavern ? new StationBox(box.Length, box.Width, box.Rise).CrownRise : 0f,
            };
        }

        /// <summary>The highest point inside a box of a depth, above the rails: under its roof slab, over its track bed and base.</summary>
        static float Roof(float depth) => math.max(3f, depth - UndergroundStations.TrackBed - UndergroundStations.BaseSlab - UndergroundStations.RoofSlab);

        /// <summary>An old station's platform level, its platforms' length: beyond them stand the stairs and plant rooms, and over it the concourse.</summary>
        static StationHall Old(EntityManager em, Entity e)
        {
            if (!UndergroundStationEditor.TryGetPlan(em, e, out UndergroundStationEditor.Plan plan)) return null;
            float half = plan.BoxLength * 0.5f - UndergroundStations.EndRoom, wall = plan.BoxWidth * 0.5f - UndergroundStations.Wall;
            if (half < 5f || wall < 3f) return null;
            float3 centre = new float3(plan.Position.x, plan.RailLevel, plan.Position.z), way = new float3(plan.Along.x, 0f, plan.Along.y);
            return new StationHall
            {
                Path = new[] { V(centre - way * half), V(centre + way * half) }, Left = -wall, Right = wall, Roof = UndergroundStations.PlatformHall,
                PlatformLeft = UndergroundStations.PlatformWidth, PlatformRight = UndergroundStations.PlatformWidth, PlatformHeight = UndergroundStations.PlatformHeight,
            };
        }

        /// <summary>A stretch of a curve with <paramref name="more"/> metres at each end, straight on beyond the curve's own ends.</summary>
        public static Vector3[] Along(in Bezier3 curve, float from, float to, float more)
        {
            var arc = new ArcLength(curve);
            float a = from - more, b = to + more, lo = math.clamp(a, 0f, arc.Length), hi = math.clamp(b, 0f, arc.Length);
            int pieces = math.max(1, (int)math.ceil((hi - lo) / 5f));
            var path = new Vector3[pieces + 1];
            for (int i = 0; i <= pieces; i++) path[i] = V(curve.Position(arc.TAt(math.lerp(lo, hi, i / (float)pieces))));
            return StationRooms.Longer(path, lo - a, b - hi);
        }

        internal static Vector3 V(float3 p) => new Vector3(p.x, p.y, p.z);
    }
}
