using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Tutorials;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The line of the main road a generated map starts with (#637), worked
    /// out again from the map (<see cref="OutsideRoadPlan"/> gives the same map
    /// the same road), since a road built free looks just like it. Done once a
    /// city, on a worker.
    /// </summary>
    public static class MapOwnRoad
    {
        static readonly TutorialPoint[] s_None = Array.Empty<TutorialPoint>();
        static TerrainMap s_Map;
        static Task<IReadOnlyList<TutorialPoint>> s_Line;

        /// <summary>The road's corners, empty for a map without one; null while not known. Asking starts the work.</summary>
        public static IReadOnlyList<TutorialPoint> Line
        {
            get
            {
                if (!MapSession.HasMap) return null;
                TerrainMap map = MapSession.Current;
                if (!(map.Source is ProceduralHeightSource source)) return s_None;
                if (s_Map != map)
                {
                    s_Map = map;
                    MapDefinition d = map.Definition;
                    s_Line = Task.Run(() => Find(source, d));
                }

                if (!s_Line.IsCompleted) return null;
                return s_Line.Status == TaskStatus.RanToCompletion ? s_Line.Result : null;
            }
        }

        static IReadOnlyList<TutorialPoint> Find(ProceduralHeightSource source, MapDefinition d)
        {
            OutsideRoadPlan plan = OutsideRoadPlan.Find(d.Width, d.Length, MapCreation.GroundForRoad(source, d));
            if (plan == null) return s_None;
            var line = new List<TutorialPoint>(plan.Points.Count);
            foreach ((double x, double z) in plan.Points) line.Add(new TutorialPoint((float)x, (float)z));
            return line;
        }

        /// <summary>Lets go of the map (the city closes).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Forget()
        {
            s_Map = null;
            s_Line = null;
        }

        /// <summary>A quarter, half and three quarters of the way along a piece of road.</summary>
        public static TutorialPoint[] PointsOf(in Bezier3 curve)
        {
            var points = new TutorialPoint[3];
            for (int i = 0; i < 3; i++)
            {
                float3 p = curve.Position((i + 1) / 4f);
                points[i] = new TutorialPoint(p.x, p.z);
            }

            return points;
        }
    }

    /// <summary>City statistics tutorials read that need a look at every road (#1998).</summary>
    public static class TutorialCityStats
    {
        /// <summary>
        /// The streets with no line of <paramref name="kind"/> under them
        /// (<see cref="TutorialStreets"/>); null when a free one may be the
        /// map's own road and that is not known yet (<paramref name="mapRoad"/> null).
        /// </summary>
        public static int? StreetsWithout(EntityManager em, UtilityKind kind, IReadOnlyList<TutorialPoint> mapRoad)
        {
            int n = 0;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadCrossSectionInfo>());
            using NativeArray<Entity> segments = query.ToEntityArray(Allocator.Temp);
            foreach (Entity segment in segments)
            {
                if (HasLine(em, segment, kind) || !IsStreet(em, segment)) continue;
                long paid = em.HasComponent<RoadBuilt>(segment) ? em.GetComponentData<RoadBuilt>(segment).PaidCents : 0;
                bool? counts = TutorialStreets.Counts(paid, mapRoad, MapOwnRoad.PointsOf(em.GetComponentData<RoadSegment>(segment).Curve));
                if (counts == null) return null;
                if (counts.Value) n++;
            }

            return n;
        }

        static bool HasLine(EntityManager em, Entity segment, UtilityKind kind)
        {
            if (!em.HasBuffer<SegmentUndergroundModule>(segment)) return false;
            foreach (SegmentUndergroundModule m in em.GetBuffer<SegmentUndergroundModule>(segment, true))
            {
                if (m.Module.Kind == kind) return true;
            }

            return false;
        }

        static bool IsStreet(EntityManager em, Entity segment)
        {
            bool car = false;
            if (em.HasBuffer<SegmentLane>(segment))
            {
                foreach (SegmentLane lane in em.GetBuffer<SegmentLane>(segment, true)) car |= lane.Lane.Type == LaneType.Driving;
            }

            RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(segment);
            return TutorialStreets.IsStreet(info.Class, car, info.HalfWidth * 2f) && !UndergroundTunnels.IsInTunnel(em, segment);
        }
    }
}
