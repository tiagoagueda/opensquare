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

        static Asked Ask(EntityManager em, TerrainMap map, MovedGround moved)
        {
            GroundStanding standing = moved.None ? new GroundStanding() : Gathered(Bounds(moved), moved, area => Near(em, area));
            return new Asked { Moved = moved, Standing = standing, Verdict = standing.Judge(moved, HeightOf(map)) };
        }

        /// <summary>A wall, levee or quay: its line and foundation, and the ground it levels.</summary>
        /// <param name="rebuilt">An undo puts it back among roads that stood there with it.</param>
        public static Asked Wall(EntityManager em, TerrainMap map, WallPlan plan, bool rebuilt = false)
        {
            // A road goes through a flood wall or a levee by a gate.
            bool gates = plan.Kind == WallKind.FloodWall || plan.Kind == WallKind.Levee;
            float half = plan.Kind == WallKind.Levee ? LeveeHalfWidth(plan.MaxHeightM) : 0.5f;
            return Strip(em, map, MovedGround.Of(WaterworksSession.Ground(map), plan.Changes), plan.Xs, plan.Zs, half, plan.FoundationDepthM, gates, GroundStanding.AlongRoad, rebuilt);
        }

        /// <summary>A canal, new or reshaped: its channel, and the banks and bed it digs.</summary>
        public static Asked Canal(EntityManager em, TerrainMap map, CanalPlan plan, bool rebuilt = false) =>
            Strip(em, map, MovedGround.Of(WaterworksSession.Ground(map), plan.Changes), plan.Xs, plan.Zs, HalfWidth(plan.Widths, plan.MinWidthM), 0f, false, GroundStanding.BridgeFirst, rebuilt);

        static Asked Strip(EntityManager em, TerrainMap map, MovedGround moved, float[] xs, float[] zs, float half, float depthM, bool gates, string roadReason, bool rebuilt)
        {
            float4 bounds = moved.None ? new float4(xs[0], zs[0], xs[0], zs[0]) : Bounds(moved);
            for (int k = 0; k < xs.Length; k++)
            {
                bounds.xy = math.min(bounds.xy, new float2(xs[k], zs[k]) - half - 1f);
                bounds.zw = math.max(bounds.zw, new float2(xs[k], zs[k]) + half + 1f);
            }

            GroundStanding standing = Gathered(bounds, moved, area => Near(em, area, works: false, roads: !rebuilt));
            GroundVerdict verdict = standing.JudgeStrip(xs, zs, half, depthM, gates, HeightOf(map), roadReason);
            if (verdict.Allowed) verdict = standing.Judge(moved, HeightOf(map));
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
