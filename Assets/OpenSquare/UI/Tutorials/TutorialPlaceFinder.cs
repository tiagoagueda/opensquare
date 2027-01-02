using System;
using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Tutorials;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The places a tutorial step can point at, read from this city
    /// (<see cref="ITutorialPlaceFacts"/>, docs/TUTORIALS.md "Places"). Made
    /// when a step that names a place begins and asked once, so a big city
    /// pays one pass over its outside connections, or over its buildings for
    /// <c>unpowered</c> and <c>dry</c>, per such step. Reads only.
    /// </summary>
    public sealed class TutorialPlaceFinder : ITutorialPlaceFacts
    {
        readonly World m_World;
        readonly TutorialPoint m_Near;
        readonly (TutorialPoint middle, float dirX, float dirZ)? m_LastRoad;
        List<TutorialPoint[]> m_Rivers;

        /// <param name="world">The city's world (may be null: only the map is read then).</param>
        /// <param name="near">Where the camera looks: <c>unpowered</c> and <c>dry</c> pick the building nearest it.</param>
        /// <param name="lastRoad">The middle and heading of the last road the player built in this tutorial, if any.</param>
        public TutorialPlaceFinder(World world, TutorialPoint near, (TutorialPoint middle, float dirX, float dirZ)? lastRoad)
        {
            m_World = world != null && world.IsCreated ? world : null;
            m_Near = near;
            m_LastRoad = lastRoad;
        }

        public IReadOnlyList<TutorialPoint[]> Rivers
        {
            get
            {
                if (m_Rivers != null) return m_Rivers;
                m_Rivers = new List<TutorialPoint[]>();
                if (!MapSession.HasMap) return m_Rivers;
                foreach (WaterLine line in MapSession.Current.WaterLines)
                {
                    if (line?.Points == null || line.Points.Length == 0 || line.IsDry) continue;
                    var points = new TutorialPoint[line.Points.Length];
                    for (int i = 0; i < points.Length; i++) points[i] = new TutorialPoint(line.Points[i].x, line.Points[i].y);
                    m_Rivers.Add(points);
                }

                return m_Rivers;
            }
        }

        public TutorialPoint? Find(string name)
        {
            switch (name)
            {
                case TutorialPlaces.Start:
                    // The road to the outside ends in town where its grid and water connections stand (docs/MAPS.md).
                    return OutsideConnection(null);
                case TutorialPlaces.PowerIn:
                    return OutsideConnection(UtilityKind.Power);
                case TutorialPlaces.WaterIn:
                    return OutsideConnection(UtilityKind.Water);
                case TutorialPlaces.LastRoad:
                    return m_LastRoad?.middle;
                case TutorialPlaces.ZoneHere:
                    return BesideLastRoad(group => group == "residential");
                case TutorialPlaces.ZoneHereJobs:
                    return BesideLastRoad(group => group == "commercial" || group == "industrial");
                case TutorialPlaces.Unpowered:
                    return NearestWith(BuildingProblem.NoPower);
                case TutorialPlaces.Dry:
                    return NearestWith(BuildingProblem.NoWater);
                default:
                    return null;
            }
        }

        /// <summary>Beside the last road, on a side where a zone of these groups may be painted (the land-use plan and protected areas).</summary>
        TutorialPoint? BesideLastRoad(Func<string, bool> groups)
        {
            if (m_LastRoad == null || !MapSession.HasMap) return null;
            (TutorialPoint middle, float dirX, float dirZ) road = m_LastRoad.Value;
            TerrainMap map = MapSession.Current;
            return TutorialPlaces.Beside(road.middle, road.dirX, road.dirZ,
                (x, z) => ZoningMap.ZoneAt(map, new float2(x, z)) != null,
                allowed: (x, z) =>
                {
                    foreach (ZoneRules zone in ZoneCatalog.Zones)
                    {
                        if (groups(zone.Group) && ZoningMap.Allowed(map, zone, new float2(x, z))) return true;
                    }

                    return false;
                });
        }

        /// <summary>The outside connection of that kind (any kind for null) nearest the map's centre.</summary>
        TutorialPoint? OutsideConnection(UtilityKind? kind)
        {
            if (m_World == null) return null;
            TutorialPoint? best = null;
            float bestD = float.MaxValue;
            using (EntityQuery query = m_World.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>()))
            using (NativeArray<UtilityFacility> facilities = query.ToComponentDataArray<UtilityFacility>(Allocator.Temp))
            {
                foreach (UtilityFacility f in facilities)
                {
                    FacilityType type = UtilityCatalog.Facility(f.Type.ToString());
                    if (type == null || type.Role != FacilityRole.OutsideConnection) continue;
                    if (kind.HasValue && type.Kind != kind.Value) continue;
                    var at = new TutorialPoint(f.Position.x, f.Position.z);
                    float d = at.DistanceSquaredTo(TutorialPlaces.Centre);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = at;
                    }
                }
            }

            return best;
        }

        /// <summary>The finished building nearest the camera with this problem (as the problem icons find it), or null.</summary>
        TutorialPoint? NearestWith(BuildingProblem problem)
        {
            if (m_World == null) return null;
            EntityManager em = m_World.EntityManager;
            var reader = new ProblemReader();
            reader.FollowRoads(m_World);
            TutorialPoint? best = null;
            float bestD = float.MaxValue;
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Entity> buildings = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in buildings)
                {
                    if (em.HasComponent<UnderConstruction>(e) || em.HasComponent<UnderDemolition>(e)) continue;
                    Building b = em.GetComponentData<Building>(e);
                    var at = new TutorialPoint(b.Footprint.Centre.x, b.Footprint.Centre.y);
                    float d = at.DistanceSquaredTo(m_Near);
                    if (d >= bestD) continue;
                    if ((ProblemFacts.Detect(reader.Read(em, e, b)) & problem) == 0) continue;
                    bestD = d;
                    best = at;
                }
            }

            return best;
        }
    }
}
