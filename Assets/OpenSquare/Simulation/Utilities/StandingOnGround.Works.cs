using OpenSquare.Core.Terrain;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// The question as the earthworks ask it (issue #1808), the same for a
    /// tool's preview and for the command: whether they may go ahead, with what
    /// they would move and what stands there, for <see cref="Follow"/>.
    /// </summary>
    public static partial class StandingOnGround
    {
        /// <summary>Works judged: the verdict, and what is needed to take along what stands there.</summary>
        public sealed class Asked
        {
            public GroundVerdict Verdict;
            public GroundStanding Standing;
            public MovedGround Moved;

            /// <summary>Call once the ground has moved.</summary>
            public void Follow(EntityManager em, bool slopes = true) => StandingOnGround.Follow(em, Standing, Moved, slopes);
        }

        public static Asked Brush(EntityManager em, TerrainMap map, in TerraformBrush brush) => Ask(em, map, GroundMoves.Of(map, brush));

        public static Asked Slope(EntityManager em, TerrainMap map, float2 from, float2 to, float halfWidth) => Ask(em, map, GroundMoves.Slope(map, from, to, halfWidth));

        static Asked Ask(EntityManager em, TerrainMap map, MovedGround moved) => Ask(em, map, moved, false, new Asking());

        static Asked Ask(EntityManager em, TerrainMap map, MovedGround moved, bool keepsShape, Asking asking)
        {
            GroundStanding standing = moved.None ? new GroundStanding() : Gathered(Bounds(moved), moved, area => Near(em, area, asking));
            return new Asked { Moved = moved, Standing = standing, Verdict = standing.Judge(moved, HeightOf(map), keepsShape) };
        }

        /// <summary>A wall, levee or quay: its line and foundation, and the ground it levels or raises.</summary>
        /// <param name="before">An undo puts it back among what stood there with it (<see cref="StoodBefore"/>).</param>
        public static Asked Wall(EntityManager em, TerrainMap map, WallPlan plan, StoodBefore before = null)
        {
            // A road goes through a flood wall by a gate, and over a levee where it is not too steep for it.
            bool gates = plan.Kind == WallKind.FloodWall || plan.Kind == WallKind.Levee;
            bool moves = plan.Kind != WallKind.FloodWall; // that one stands on the ground as it is: across a canal too, with a gate
            float half = plan.Kind == WallKind.Levee ? LeveeHalfWidth(plan.MaxHeightM) : 0.5f;
            var asking = new Asking
            {
                Walls = moves, Canals = moves && plan.Kind != WallKind.Quay, Before = before, // a quay is built at a canal's edge
                Xs = plan.Xs, Zs = plan.Zs, ReachM = math.max(half, plan.EarthBandM) + map.Definition.CellSize,
            };
            return Strip(em, map, Waterworks.MovesOf(plan, WaterworksSession.Ground(map)), plan.Xs, plan.Zs, half, plan.FoundationDepthM, gates, GroundStanding.AlongRoad, asking);
        }

        /// <summary>A new canal: its channel, and the banks and bed it digs.</summary>
        public static Asked Canal(EntityManager em, TerrainMap map, CanalPlan plan, StoodBefore before = null)
        {
            float half = HalfWidth(plan.Widths, plan.MinWidthM);
            var asking = new Asking { Before = before, Xs = plan.Xs, Zs = plan.Zs, ReachM = half + 2f * map.Definition.CellSize };
            return Strip(em, map, Waterworks.MovesOf(plan, WaterworksSession.Ground(map)), plan.Xs, plan.Zs, half, 0f, false, GroundStanding.BridgeFirst, asking);
        }

        /// <summary>A dug canal given another shape, or a lock: only the ground that moves for it is asked about.</summary>
        public static Asked CanalReshaped(EntityManager em, TerrainMap map, WaterCanal canal, CanalPlan plan) =>
            Ask(em, map, Waterworks.MovesOf(plan, WaterworksSession.Ground(map), canal.Widths), keepsShape: true, new Asking
            {
                Work = canal.Id, Xs = canal.Xs, Zs = canal.Zs, ReachM = math.max(HalfWidth(plan.Widths, 0f), HalfWidth(canal.Widths, 0f)) + 2f * map.Definition.CellSize,
            });

        /// <summary>A wall taken away: the ground it held goes back, if nothing was built on it.</summary>
        public static Asked WallGone(EntityManager em, TerrainMap map, Waterworks works, WaterWall wall) =>
            Gone(em, map, works, wall.Id, wall.Xs, wall.Zs, math.max(WaterworksDesign.DefaultBerthWidthM, LeveeHalfWidth(wall.Kind == WallKind.Levee ? wall.MaxHeightM : 0f)),
                canals: wall.Kind != WallKind.Quay); // asked as when it was built: the canal it stands at gets its own bed back

        /// <summary>A canal filled in.</summary>
        public static Asked CanalGone(EntityManager em, TerrainMap map, Waterworks works, WaterCanal canal) =>
            Gone(em, map, works, canal.Id, canal.Xs, canal.Zs, HalfWidth(canal.Widths, canal.MinWidthM));

        static Asked Gone(EntityManager em, TerrainMap map, Waterworks works, int id, float[] xs, float[] zs, float reach, bool canals = true) =>
            Ask(em, map, works.MovesOfRemoval(id, WaterworksSession.Ground(map)), keepsShape: false,
                new Asking { Work = id, Canals = canals, Xs = xs, Zs = zs, ReachM = reach + 2f * map.Definition.CellSize });

        static Asked Strip(EntityManager em, TerrainMap map, MovedGround moved, float[] xs, float[] zs, float half, float depthM, bool gates, string roadReason, Asking asking)
        {
            float4 bounds = moved.None ? new float4(xs[0], zs[0], xs[0], zs[0]) : Bounds(moved);
            for (int k = 0; k < xs.Length; k++)
            {
                bounds.xy = math.min(bounds.xy, new float2(xs[k], zs[k]) - half - 1f);
                bounds.zw = math.max(bounds.zw, new float2(xs[k], zs[k]) + half + 1f);
            }

            GroundStanding standing = Gathered(bounds, moved, area => Near(em, area, asking));
            GroundVerdict verdict = standing.JudgeStrip(xs, zs, half, depthM, gates, HeightOf(map), roadReason);
            if (verdict.Allowed) verdict = standing.Judge(moved, HeightOf(map), keepsShape: true);
            return new Asked { Moved = moved, Standing = standing, Verdict = verdict };
        }

        /// <summary>What stands in the works' own area and, where a road of even grade goes along, all along that road: its ground follows it.</summary>
        static GroundStanding Gathered(float4 area, MovedGround moved, System.Func<float4, GroundStanding> near)
        {
            GroundStanding standing = near(area);
            if (!standing.FollowingArea(moved, out float minX, out float minZ, out float maxX, out float maxZ)) return standing;
            var wide = new float4(math.min(area.xy, new float2(minX, minZ)), math.max(area.zw, new float2(maxX, maxZ)));
            return math.all(wide == area) ? standing : near(wide);
        }

        static float4 Bounds(MovedGround moved) => new float4(moved.MinX, moved.MinZ, moved.MaxX, moved.MaxZ);

        static System.Func<float, float, float> HeightOf(TerrainMap map) => (x, z) => map.HeightAt(new float2(x, z));
    }
}
