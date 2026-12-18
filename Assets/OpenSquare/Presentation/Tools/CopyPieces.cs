using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The roads and tracks, utility lines and service buildings the props tool's copy takes
    /// with the props (issue #706), and the commands that put them down again. A road or line
    /// is taken when both its ends lie within the reach; a landmark's own decks are not (they
    /// come with their landmark), nor a service building with no model. Heights are kept as
    /// heights above the ground, so a copy follows the ground where it is put down.
    /// </summary>
    public static class CopyPieces
    {
        /// <summary>The road and track segments within <paramref name="radius"/> of a point, as PlacedGroup.Of takes them.</summary>
        public static List<(float[] points, int vertical, object section)> Roads(EntityManager em, float2 centre, float radius)
        {
            var list = new List<(float[] points, int vertical, object section)>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = q.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            float r2 = radius * radius;
            for (int i = 0; i < segments.Length && list.Count < PlacedGroup.MaxPieces; i++)
            {
                RoadSegment s = segments[i];
                if (math.distancesq(s.Curve.A.xz, centre) > r2 || math.distancesq(s.Curve.D.xz, centre) > r2) continue;
                if (em.HasComponent<LandmarkDeck>(entities[i])) continue;
                list.Add((Points(s.Curve), (int)s.Vertical, SegmentCrossSection.Read(em, entities[i])));
            }

            return list;
        }

        /// <summary>The utility lines within <paramref name="radius"/> of a point.</summary>
        public static List<(string type, float ax, float ay, float az, float bx, float by, float bz)> Wires(EntityManager em, float2 centre, float radius)
        {
            var list = new List<(string type, float ax, float ay, float az, float bx, float by, float bz)>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>());
            using NativeArray<UtilityLine> lines = q.ToComponentDataArray<UtilityLine>(Allocator.Temp);
            float r2 = radius * radius;
            for (int i = 0; i < lines.Length && list.Count < PlacedGroup.MaxPieces; i++)
            {
                UtilityLine line = lines[i];
                if (!em.HasComponent<UtilityPoint>(line.A) || !em.HasComponent<UtilityPoint>(line.B)) continue;
                float3 a = em.GetComponentData<UtilityPoint>(line.A).Position, b = em.GetComponentData<UtilityPoint>(line.B).Position;
                if (math.distancesq(a.xz, centre) > r2 || math.distancesq(b.xz, centre) > r2) continue;
                list.Add((line.Type.ToString(), a.x, a.y - Ground(a.x, a.z), a.z, b.x, b.y - Ground(b.x, b.z), b.z));
            }

            return list;
        }

        /// <summary>The service buildings within <paramref name="radius"/> of a point, by the asset each shows.</summary>
        public static List<(string id, float x, float z, float yaw)> Services(EntityManager em, float2 centre, float radius)
        {
            var list = new List<(string id, float x, float z, float yaw)>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<ServiceBuilding>());
            using NativeArray<ServiceBuilding> buildings = q.ToComponentDataArray<ServiceBuilding>(Allocator.Temp);
            var sorted = new List<ServiceBuilding>(buildings.ToArray());
            sorted.Sort((x, y) => x.Id.CompareTo(y.Id));
            foreach (ServiceBuilding b in sorted)
            {
                if (list.Count >= PlacedGroup.MaxPieces) break;
                if (math.distancesq(b.Position, centre) > radius * radius) continue;
                CatalogAsset asset = AssetCatalog.Current?.Find(b.AssetKey);
                if (asset == null) continue;
                list.Add((asset.FullId, b.Position.x, b.Position.y, b.Yaw));
            }

            return list;
        }

        /// <summary>
        /// Puts the roads, lines and service buildings of a copy down with its middle at a point:
        /// roads first, so lines and buildings find them, one command each.
        /// </summary>
        public static void Enqueue(PlacedGroup group, float2 centre)
        {
            foreach (PlacedGroup.Road road in group.Roads)
            {
                float[] p = PlacedGroup.RoadAt(road, centre.x, centre.y);
                var curve = new Bezier3(At(p, 0), At(p, 1), At(p, 2), At(p, 3));
                CommandQueue.Enqueue(new BuildRoadCommand(curve, GameSession.TerraformContext, road.Section as CrossSection, (RoadVerticalMode)road.Vertical));
            }

            foreach (PlacedGroup.Wire w in group.Wires)
            {
                float ax = centre.x + w.Ax, az = centre.y + w.Az, bx = centre.x + w.Bx, bz = centre.y + w.Bz;
                CommandQueue.Enqueue(new BuildUtilityLineCommand(w.Type, new float3(ax, Ground(ax, az) + w.Ay, az), new float3(bx, Ground(bx, bz) + w.By, bz)));
            }

            foreach (PlacedGroup.Service s in group.Services)
            {
                CommandQueue.Enqueue(new PlaceServiceBuildingCommand(s.Id, new float2(centre.x + s.Dx, centre.y + s.Dz), s.Yaw));
            }
        }

        /// <summary>A curve as twelve numbers, each height above the ground under it.</summary>
        static float[] Points(in Bezier3 c)
        {
            var p = new float[12];
            float3[] all = { c.A, c.B, c.C, c.D };
            for (int k = 0; k < 4; k++)
            {
                p[k * 3] = all[k].x;
                p[k * 3 + 1] = all[k].y - Ground(all[k].x, all[k].z);
                p[k * 3 + 2] = all[k].z;
            }

            return p;
        }

        /// <summary>Control point <paramref name="k"/> of twelve numbers on the map, on the ground under it plus its height.</summary>
        static float3 At(float[] p, int k)
        {
            float x = p[k * 3], z = p[k * 3 + 2];
            return new float3(x, Ground(x, z) + p[k * 3 + 1], z);
        }

        static float Ground(float x, float z) => MapSession.HasMap ? MapSession.GroundHeight(x, z) : 0f;
    }
}
