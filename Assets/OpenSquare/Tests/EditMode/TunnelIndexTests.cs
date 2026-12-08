using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Issue #566, #592: a tunnelled road checked under the road editor's spatial index looks only
    /// at the roads near it for what is below ground, and gives the answer the whole scan gives.
    /// </summary>
    public class TunnelIndexTests
    {
        /// <summary>Flat ground at 20 m with a 40 m hill centred on the origin.</summary>
        sealed class Hill : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + 40f * math.exp(-math.lengthsq(p) / (120f * 120f));
                }
            }

            public void Dispose()
            {
            }
        }

        World m_World;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Tunnel Index Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Hill()), "Hill");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            RoadEngineering.Reset();
            m_World.Dispose();
        }

        static RoadPlan PlanTunnel(EntityManager em, Bezier3 curve) =>
            RoadNetworkEditor.Plan(em, curve, null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game);

        [Test]
        public void ATunnelCheckThroughTheIndexGivesWhatTheScanGives()
        {
            // A tunnel under the hill, and a road far away on the flat to be left out of the search.
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0)), null,
                RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-700, 0, 800), new float3(700, 0, 800)));

            foreach (Bezier3 curve in new[]
            {
                Bezier3.Line(new float3(-400, 0, 12), new float3(400, 0, 12)),    // alongside the tunnel: it is in the way
                Bezier3.Line(new float3(-400, 0, 90), new float3(400, 0, 90)),    // a little way off
                Bezier3.Line(new float3(0, 0, -400), new float3(0, 0, 400)),      // across it, over the top
                Bezier3.Line(new float3(-400, 0, -600), new float3(400, 0, -600)), // far from it
            })
            {
                RoadPlan scan = PlanTunnel(Em, curve);
                RoadPlan indexed = RoadNetworkEditor.WithSpatialIndex(Em, () => PlanTunnel(Em, curve));
                Assert.That(indexed.Issue, Is.EqualTo(scan.Issue), $"{curve.A} to {curve.D}");
                Assert.That(indexed.Tunnel.Problem, Is.EqualTo(scan.Tunnel.Problem), $"{curve.A} to {curve.D}");
                Assert.That(indexed.Tunnel.BlockedBy, Is.EqualTo(scan.Tunnel.BlockedBy), $"{curve.A} to {curve.D}");
                Assert.That(indexed.Tunnel.Length, Is.EqualTo(scan.Tunnel.Length).Within(1e-6), $"{curve.A} to {curve.D}");
                Assert.That(indexed.Tunnel.Cost, Is.EqualTo(scan.Tunnel.Cost).Within(1e-6), $"{curve.A} to {curve.D}");
            }
        }
    }
}
