using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Retaining walls where two imported roads lie side by side at different heights with no room for a slope (#1205, #1207,
    /// <see cref="SideWalls"/>): built once, after the import's last road stands and its ground is graded
    /// (<see cref="GradeDrawnBeds"/>). Each is kept under the upper road's segment, as the walls of a road the player builds with
    /// them (#571), so it is saved, and goes with the road. The player's own roads get none here.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>A road further than this off the ground is on a structure or in a tunnel there, metres.</summary>
        const float OffTheGround = 0.5f;

        /// <summary>Builds the walls between the roads that stand now, in place of those built here before. Returns how many.</summary>
        public static int BuildSideWalls(EntityManager em)
        {
            Waterworks works = WaterworksSession.Current;
            if (!MapSession.HasMap || works == null) return 0;
            TerrainMap map = MapSession.Current;
            if (!map.Detail.Allows(TerrainDetail.HalfMetre)) return 0;
            var all = new List<Entity>();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++) all.Add(entities[i]);
            }

            all.Sort((a, b) => CompareOrder(em, a, b));
            MotorwayRibbonLayout layout = LayRibbons(em, all);
            var roads = new List<SideWalls.Road>();
            var segments = new List<Entity>();
            for (int i = 0; i < all.Count; i++)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(all[i]);
                CrossSection section = SegmentCrossSection.Read(em, all[i]);
                if (section == null || section.Network != TrackNetwork.Road || section.Class == RoadClass.Footway || IsLandmarkDeck(em, all[i]) || data.Length < 1f) continue;
                MotorwayRibbons.Ribbon ribbon = null;
                if (layout != null && layout.TryRoad(i, out MotorwayRibbons ribbons, out int piece))
                {
                    if (ribbons.Within(piece)) continue;
                    ribbon = ribbons.Ribbons[piece];
                }

                // A road built with walls (#571) has its own.
                if (!IsWalled(em, all[i])) works.RemoveRoadWalls(RoadId(em, all[i]), forget: false);
                roads.Add(SideWallRoad(map, data, section.HalfWidth, ribbon));
                segments.Add(all[i]);
            }

            int built = 0;
            foreach (SideWalls.Wall wall in SideWalls.Find(roads))
            {
                WallPlan plan = Waterworks.PlanSideWall(wall, GroundModel.Current);
                if (plan == null) continue;
                GradeSideWall(map, wall);
                works.BuildWall(plan, null, 0, false).RoadId = RoadId(em, segments[wall.Road]);
                built++;
            }

            return built;
        }

        /// <summary>The imported motorways and trunk roads laid as they are drawn, each by its place in <paramref name="all"/>; null for none.</summary>
        static MotorwayRibbonLayout LayRibbons(EntityManager em, List<Entity> all)
        {
            var numbers = new Dictionary<Entity, long>();
            long Number(Entity node)
            {
                if (!numbers.TryGetValue(node, out long number)) numbers[node] = number = numbers.Count;
                return number;
            }

            var layout = new MotorwayRibbonLayout { Side = GameSetup.Current?.TrafficSides.Road ?? TrafficSide.Right };
            var others = new List<long>();
            bool any = false;
            layout.Begin();
            for (int i = 0; i < all.Count; i++)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(all[i]);
                CrossSection section = RibbonSection(em, all[i]);
                if (section == null)
                {
                    others.Add(Number(data.Start));
                    others.Add(Number(data.End));
                    continue;
                }

                layout.Add(i, data.Revision, out MotorwayRibbonLayout.Road road);
                road.Start = Number(data.Start);
                road.End = Number(data.End);
                FillRibbonRoad(em, road, data, section);
                any = true;
            }

            if (!any || !layout.Read()) return null;
            layout.Lay(others);
            return layout;
        }

        /// <summary>A road's edges as drawn and its level, for <see cref="SideWalls.Find"/>: the ground's on its own line, where its bed is.</summary>
        public static SideWalls.Road SideWallRoad(TerrainMap map, in RoadSegment data, float halfWidth, MotorwayRibbons.Ribbon ribbon)
        {
            int n = math.max(2, (int)math.ceil(data.Length / SideWalls.Station) + 1);
            var road = new SideWalls.Road { Left = new float2[n], Right = new float2[n], Level = new float[n] };
            for (int k = 0; k < n; k++)
            {
                float t = k / (float)(n - 1);
                float3 p = data.Curve.Position(t);
                float2 along = math.normalizesafe(data.Curve.Position(math.min(1f, t + 0.01f)).xz - data.Curve.Position(math.max(0f, t - 0.01f)).xz);
                float2 across = new float2(along.y, -along.x) * halfWidth;
                road.Left[k] = p.xz - across;
                road.Right[k] = p.xz + across;
                if (ribbon != null)
                {
                    road.Left[k] = ribbon.Lay(road.Left[k]);
                    road.Right[k] = ribbon.Lay(road.Right[k]);
                }

                float ground = map.HeightAt(p.xz);
                bool off = (data.Vertical.Elevates() || data.Vertical.Tunnels()) && math.abs(ground - p.y) > OffTheGround;
                road.Level[k] = off ? float.NaN : ground;
            }

            return road;
        }

        /// <summary>Sets the ground on both sides of such a wall, at the detail layer's 0.5 m. Water stays water.</summary>
        public static void GradeSideWall(TerrainMap map, SideWalls.Wall wall)
        {
            // Only the cells along it: the box of a long wall lying aslant is mostly none of its ground.
            const float cell = TerrainDetail.CellHalves * 0.5f;
            void Rows(int row, List<(int first, int last)> spans)
            {
                float low = map.Detail.MinZ + row * cell;
                int first = int.MaxValue, last = int.MinValue;
                for (int k = 1; k < wall.Count; k++)
                {
                    float4 box = wall.Box(k - 1, k);
                    if (box.y > low + cell || box.w < low) continue;
                    first = math.min(first, (int)math.floor((box.x - map.Detail.MinX) / cell));
                    last = math.max(last, (int)math.floor((box.z - map.Detail.MinX) / cell));
                }

                if (first <= last) spans.Add((first, last));
            }

            Terraformer.GradeDetail(map, wall.Box(0, wall.Count - 1), TerrainDetail.HalfMetre, (p, ground) =>
            {
                float height = wall.Height(p.x, p.y, ground);
                return height > ground && map.IsWater(p) ? ground : height;
            }, TerraformContext.ScenarioEditor, rows: Rows);
        }

        /// <summary>Every road's retaining walls, by its segment's persistent id; null for none on the map.</summary>
        public static Dictionary<ulong, List<WaterWall>> WallsByRoad()
        {
            Dictionary<ulong, List<WaterWall>> walls = null;
            foreach (WaterWall wall in WaterworksSession.Current?.Walls ?? (IReadOnlyList<WaterWall>)System.Array.Empty<WaterWall>())
            {
                if (wall.RoadId == 0 || wall.Kind != WallKind.Retaining) continue;
                walls ??= new Dictionary<ulong, List<WaterWall>>();
                if (!walls.TryGetValue(wall.RoadId, out List<WaterWall> of)) walls[wall.RoadId] = of = new List<WaterWall>();
                of.Add(wall);
            }

            return walls;
        }

        /// <summary>Adds to <paramref name="shelf"/> the walls that hold a road up, not those that hold the ground above it.</summary>
        public static void AddShelf(EntityManager em, Entity segment, in Bezier3 curve, Dictionary<ulong, List<WaterWall>> walls, RoadShelf shelf)
        {
            if (walls == null || !walls.TryGetValue(RoadId(em, segment), out List<WaterWall> of)) return;
            foreach (WaterWall wall in of)
            {
                int k = wall.Xs.Length / 2;
                if (k == 0) continue;
                var at = new float3(wall.Xs[k], 0f, wall.Zs[k]);
                float2 on = curve.Position(curve.ClosestT(at)).xz - at.xz, along = new float2(wall.Xs[k] - wall.Xs[k - 1], wall.Zs[k] - wall.Zs[k - 1]);
                bool left = along.x * on.y - along.y * on.x > 0f;
                if (left == wall.HighSideLeft) shelf.Add(wall.Xs, wall.Zs, left);
            }
        }
    }
}
