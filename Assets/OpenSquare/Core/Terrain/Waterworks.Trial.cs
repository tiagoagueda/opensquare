using System.Collections.Generic;
using OpenSquare.Core.Geology;

namespace OpenSquare.Core.Terrain
{
    // How far a wall, a canal or taking either away would move the ground (issue #1808): the works' own grading, run on
    // a TrialGround. Nothing here changes the map or the works.
    public sealed partial class Waterworks
    {
        /// <summary>How far building a planned wall, levee or quay would move the ground.</summary>
        public static MovedGround MovesOf(WallPlan plan, IPitGround ground)
        {
            float reach = System.Math.Max(ground.CellSize, plan.EarthBandM);
            if (plan.Kind == WallKind.Levee) reach = WaterworksDesign.LeveeCrestWidthM * .5f + WaterworksDesign.LeveeSlope * plan.MaxHeightM;
            var trial = new TrialGround(ground, TilesNear(ground, plan.Xs, plan.Zs, reach));
            new Waterworks().GradeWall(1, plan, trial);
            return trial.Moved();
        }

        /// <summary>How far digging a planned canal, or giving one that had <paramref name="oldWidths"/> its new shape, would move the ground.</summary>
        public static MovedGround MovesOf(CanalPlan plan, IPitGround ground, float[] oldWidths = null)
        {
            float half = System.Math.Max(Max(plan.Widths), oldWidths == null ? 0f : Max(oldWidths)) * .5f;
            var trial = new TrialGround(ground, TilesNear(ground, plan.Xs, plan.Zs, half + 2f * ground.CellSize));
            new Waterworks().GradeCanal(1, plan, trial, oldWidths);
            return trial.Moved();
        }

        /// <summary>How far the ground would go back when the wall or canal of that id is taken away.</summary>
        public MovedGround MovesOfRemoval(int id, IPitGround ground)
        {
            var tiles = new HashSet<(int x, int z)>();
            foreach (GroundPatch patch in m_Grading)
            {
                if (patch.Owner != id) continue;
                foreach (var pair in patch.Tiles)
                {
                    int x = pair.after.X / TerrainDetail.TileHalves, z = pair.after.Z / TerrainDetail.TileHalves;
                    for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++) tiles.Add((x + i, z + j));
                }
            }

            var trial = new TrialGround(ground, tiles);
            RestoreGrading(id, trial, forecast: true);
            return trial.Moved();
        }

        /// <summary>The detail tiles grading along a line may write, and one more round them.</summary>
        static List<(int x, int z)> TilesNear(IPitGround ground, float[] xs, float[] zs, float reach)
        {
            var tiles = new List<(int x, int z)>();
            if (!((ground as IWaterworksDetailGround)?.Detail is TerrainDetail detail)) return tiles;
            const float size = TerrainDetail.TileSize;
            // Blocks reach a cell of the grading past the works' own, and a tile is known by its middle.
            float far = reach + ground.CellSize * 2f + 16f + size * .75f + size;
            foreach (LineCell c in WorksLine.CellsNear(detail.TilesX, detail.TilesZ, detail.MinX + .5f * size, detail.MinZ + .5f * size, size, xs, zs, far)) tiles.Add((c.I, c.J));
            return tiles;
        }
    }
}
