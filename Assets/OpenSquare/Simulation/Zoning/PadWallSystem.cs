using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Zoning
{
    /// <summary>
    /// Once a day, the retaining walls developers built with their pads (issue
    /// #571) are kept to the buildings that still stand (issue #1810). A
    /// demolished building takes its walls with it at once
    /// (<c>GrowableBuildings</c>); this finds those whose building went any
    /// other way, and in an older save those left behind long ago: a wall with
    /// no building noted goes to the one whose plot's edge it runs along.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(ConstructionSystem))]
    public partial class PadWallSystem : SystemBase
    {
        /// <summary>How far off a plot's edge an older wall may be and still be that plot's, metres.</summary>
        const float EdgeToleranceM = 1f;

        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate()
        {
            if (!SystemAPI.GetSingleton<SimClock>().StartedNewDay) return;
            CompleteDependency();
            Keep(EntityManager);
        }

        /// <summary>Takes away the developers' walls whose building is gone. Returns how many went.</summary>
        public static int Keep(EntityManager em)
        {
            Waterworks works = WaterworksSession.Current;
            if (works == null) return 0;
            bool any = false;
            foreach (WaterWall w in works.Walls)
            {
                if (w.Private) { any = true; break; }
            }

            if (!any) return 0;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            using NativeArray<PersistentId> ids = query.ToComponentDataArray<PersistentId>(Allocator.Temp);
            var standing = new HashSet<ulong>();
            for (int i = 0; i < ids.Length; i++) standing.Add(ids[i].Value);
            Building[] plots = buildings.ToArray();
            PersistentId[] owners = ids.ToArray();

            ulong OwnerAt((float x, float z) a, (float x, float z) b)
            {
                // The lowest id wins, so the order of the query never matters.
                ulong found = 0;
                for (int i = 0; i < plots.Length; i++)
                {
                    if ((found == 0 || owners[i].Value < found) && AlongEdge(plots[i].Plot, new float2(a.x, a.z), new float2(b.x, b.z))) found = owners[i].Value;
                }

                return found;
            }

            return works.KeepBuildingWalls(standing.Contains, OwnerAt);
        }

        /// <summary>
        /// Whether both points lie on one of the plot's walled edges, its back
        /// or a side (never the street's), with the plot to the right on the way
        /// from <paramref name="a"/> to <paramref name="b"/>: two plots share an
        /// edge, and a wall there holds the ground back for one of them.
        /// </summary>
        public static bool AlongEdge(in Rect2 plot, float2 a, float2 b)
        {
            float2 on = b - a, to = plot.Centre - a;
            if (on.y * to.x - on.x * to.y <= 0f) return false;
            if (!plot.Contains(a, EdgeToleranceM) || !plot.Contains(b, EdgeToleranceM)) return false;
            float2 p = Local(plot, a), q = Local(plot, b), half = plot.HalfSize;
            bool Near(float u, float v, float edge) => math.abs(u - edge) <= EdgeToleranceM && math.abs(v - edge) <= EdgeToleranceM;
            return Near(p.y, q.y, -half.y) || Near(p.x, q.x, half.x) || Near(p.x, q.x, -half.x);
        }

        static float2 Local(in Rect2 plot, float2 p) => new float2(math.dot(p - plot.Centre, plot.Right), math.dot(p - plot.Centre, plot.Forward));

        /// <summary>
        /// Whether a developer's wall still holds the pad of a building that stands. The first wall that needs them fills
        /// <paramref name="standing"/> (null before) with the ids of all buildings, and the next ones look there.
        /// </summary>
        public static bool Held(EntityManager em, WaterWall wall, ref HashSet<ulong> standing)
        {
            if (wall.BuildingId == 0) return true; // not looked up yet: the day's round does
            if (standing == null)
            {
                standing = new HashSet<ulong>();
                using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<PersistentId>());
                using NativeArray<PersistentId> ids = query.ToComponentDataArray<PersistentId>(Allocator.Temp);
                foreach (PersistentId id in ids) standing.Add(id.Value);
            }

            return standing.Contains(wall.BuildingId);
        }
    }
}
