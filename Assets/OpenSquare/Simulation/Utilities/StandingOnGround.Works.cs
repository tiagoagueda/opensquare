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
        public sealed partial class Asked
        {
            public GroundVerdict Verdict;
            public GroundStanding Standing;
            public MovedGround Moved;

            /// <summary>The ground the brush works around, for <see cref="Terraformer"/>; null for other works, which are refused there.</summary>
            public SparedGround Spared;

            /// <summary>Whether the brush touches ground it leaves as it is.</summary>
            public bool Around;

            /// <summary>Call once the ground has moved.</summary>
            public void Follow(EntityManager em, bool slopes = true) => StandingOnGround.Follow(em, Standing, Moved, slopes, Spared);
        }

        /// <summary>Most times the brush's move is worked out again for the roads that turn out to stay with the houses.</summary>
        const int MostRounds = 12;

        /// <summary>
        /// The brush works around plots (decided 28 Dec 2026): <see cref="Asked.Spared"/> says which ground stays, and
        /// <see cref="Asked.Moved"/> is what really moves. Refused when nothing would, or for what it does not work around.
        /// </summary>
        public static Asked Brush(EntityManager em, TerrainMap map, in TerraformBrush brush)
        {
            MovedGround whole = GroundMoves.Of(map, brush);
            if (whole.None) return new Asked { Moved = whole, Standing = new GroundStanding(), Verdict = new GroundVerdict() };
            float4 area = Bounds(whole);
            float far = SparedGround.FarM(HeightsAround(map, area, brush), map.Definition.CellSize);
            var asking = new Asking();
            GroundStanding standing = Gathered(area + new float4(-far, -far, far, far), whole, a => Near(em, a, asking));
            System.Func<float, float, float> ground = HeightOf(map);
            SparedGround spared = standing.Spare(ground, far);
            if (spared.None) return new Asked { Moved = whole, Standing = standing, Verdict = standing.Judge(whole, ground), Spared = spared };

            MovedGround moved = GroundMoves.Of(map, brush, spared);
            for (int round = 0; round < MostRounds && standing.SpareRoads(spared, whole, moved, ground); round++) moved = GroundMoves.Of(map, brush, spared);
            GroundVerdict all = standing.AllSpared(whole);
            return new Asked
            {
                Moved = moved, Standing = standing, Spared = spared, Around = all.Reason != GroundStanding.NoSteeper,
                Verdict = moved.None ? all : standing.Judge(moved, ground),
            };
        }

        /// <summary>
        /// The difference between the highest and the lowest ground a brush and what is beside it may have, on a lattice of
        /// 25 by 25 points: a peak between two of them only means that its slope is not held to a plot far away.
        /// </summary>
        static float HeightsAround(TerrainMap map, float4 area, in TerraformBrush brush)
        {
            const int n = 24;
            area += new float4(-SparedGround.MostM, -SparedGround.MostM, SparedGround.MostM, SparedGround.MostM);
            float low = float.MaxValue, high = float.MinValue;
            for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float y = map.HeightAt(math.lerp(area.xy, area.zw, new float2(i, j) / n));
                low = math.min(low, y);
                high = math.max(high, y);
            }

            return high - low + math.min(math.abs(brush.Strength), Terraformer.MostPerStep) + 1f;
        }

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
