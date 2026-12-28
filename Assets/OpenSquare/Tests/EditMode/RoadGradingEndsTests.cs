using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Two pieces of road meeting at a node (issue #1207): grading the second never cuts a round step into the first's
    /// bed past its own end. Each piece used to flatten a half-disc at its end's level, so where the other piece climbs
    /// away from the node the road graded last left a lens of ground standing in the other's asphalt.
    /// </summary>
    public class RoadGradingEndsTests
    {
        /// <summary>Level ground at 100 m.</summary>
        sealed class Level : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                for (int k = 0; k < heights.Length; k++) heights[k] = 100f;
            }

            public void Dispose()
            {
            }
        }

        const float HalfWidth = 6f;

        static float3[] Line(float2 from, float fromY, float2 to, float toY)
        {
            var path = new float3[16];
            for (int k = 0; k < path.Length; k++)
            {
                float t = k / (float)(path.Length - 1);
                float2 p = math.lerp(from, to, t);
                path[k] = new float3(p.x, math.lerp(fromY, toY, t), p.y);
            }

            return path;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ABankStopsAtTheBridgeThatStartsAtItsEnd(bool atStart)
        {
            using var map = new TerrainMap(MapDefinition.Create(512f, 512f, 8f), new Level());
            float2 node = map.Definition.Min + new float2(256f, 256f);
            float3[] ramp = atStart ? Line(node, 105f, node + new float2(60f, 0f), 100f) : Line(node + new float2(60f, 0f), 100f, node, 105f);
            bool[] structure = new bool[ramp.Length], tunnel = null;
            var depths = new float[ramp.Length];
            RoadGrading.StopAtBridges(ref ramp, ref structure, ref tunnel, ref depths, atStart, !atStart);
            Assert.That((ramp.Length, structure.Length, depths.Length), Is.EqualTo((17, 17, 17)));
            Terraformer.GradeRoadBed(map, ramp, structure, 1.5f, HalfWidth, TerraformContext.ScenarioEditor, depths: depths);
            Assert.That(map.HeightAt(node + new float2(4f, 0f)), Is.EqualTo(105f - 5f * 4f / 60f).Within(0.05f), "its own bed");
            for (float x = -2.5f; x >= -20f; x -= 0.5f)
            {
                for (float z = -12f; z <= 12f; z += 2f) Assert.That(map.HeightAt(node + new float2(x, z)), Is.EqualTo(100f).Within(0.02f), $"{-x} m under the bridge, {z} m aside");
            }
        }

        [TestCase(0.08f)]
        [TestCase(-0.08f)]
        public void ThePieceGradedLastLeavesTheOthersBedAlone(float grade)
        {
            var definition = MapDefinition.Create(512f, 512f, 8f);
            using var map = new TerrainMap(definition, new Level());
            float2 node = definition.Min + new float2(256f, 256f);

            // The piece east of the node climbs (or falls) away from it; the piece west of it is level.
            float3[] east = Line(node, 100f, node + new float2(60f, 0f), 100f + grade * 60f);
            float3[] west = Line(node - new float2(60f, 0f), 100f, node, 100f);
            Assert.That(Terraformer.GradeRoadBed(map, east, null, 0f, HalfWidth, TerraformContext.ScenarioEditor).Applied, Is.True);
            Terraformer.GradeRoadBed(map, west, null, 0f, HalfWidth, TerraformContext.ScenarioEditor);

            for (float x = 0.5f; x <= 30f; x += 0.5f)
            {
                for (float z = -HalfWidth; z <= HalfWidth; z += 1.5f)
                {
                    float bed = 100f + grade * x;
                    Assert.That(map.HeightAt(node + new float2(x, z)), Is.EqualTo(bed).Within(0.02f),
                        $"{x} m east of the node, {z} m aside: the east piece's bed was moved by the west piece's grading");
                }
            }

            for (float x = -30f; x <= 0f; x += 0.5f)
            {
                Assert.That(map.HeightAt(node + new float2(x, 0f)), Is.EqualTo(100f).Within(0.02f), $"{x} m: the west piece's own bed");
            }
        }
    }
}
