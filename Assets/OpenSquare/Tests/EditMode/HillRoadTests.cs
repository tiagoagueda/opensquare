using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A long road over a hill lies on the ground though its curve runs metres off it (#1329): its traffic and its new junctions do too.</summary>
    public class HillRoadTests
    {
        /// <summary>A ridge across x, 14 m high and some 300 m wide, its top at x = 60: a road along x climbs over it.</summary>
        sealed class Ridge : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    float off = (map.Min.x + gi * map.CellSize - 60f) / 90f;
                    heights[(j << HeightTile.Shift) + i] = 10f + 14f * math.exp(-off * off);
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
            m_World = new World("Hill Road Test World");
            Em.SetComponentData(Em.CreateEntity(typeof(SimClock)), SimClock.Create(7, 0L));
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Ridge()), "Ridge");
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-230f, 10f, 0f), new float3(230f, 10f, 0f))), Is.GreaterThan(0));
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
        }

        [Test]
        public void ItsTrafficIsDrawnOnTheGroundAllTheWay()
        {
            NetworkInput input = LaneNetworkSystem.ReadInput(Em, out _, out _);
            Assert.That(input.Segments, Is.Not.Empty);
            TrafficNetwork network = TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
            float furthest = 0f;
            foreach (Lane lane in network.Lanes)
            {
                Assert.That(lane.OnSurface, Is.True, $"lane {lane.Id}");
                for (float d = 0f; d <= lane.Length; d += 5f)
                {
                    float3 p = lane.Path.PointAt(d);
                    float ground = MapSession.GroundHeight(p.x, p.z);
                    furthest = math.max(furthest, math.abs(p.y - ground));
                    Assert.That(TrafficPresenter.OnGround(p, lane.OnSurface).y, Is.EqualTo(ground).Within(1e-3f), $"lane {lane.Id}, {d} m along");
                }
            }

            Assert.That(furthest, Is.GreaterThan(TrafficPresenter.BelowGroundFrom), "the curve runs far enough off the road for this to test it");
        }

        [Test]
        public void ARoadThatCrossesItMeetsItOnTheGround()
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(60f, 24f, -120f), new float3(60f, 24f, 120f))), Is.GreaterThan(0));
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadNode));
            using NativeArray<RoadNode> nodes = q.ToComponentDataArray<RoadNode>(Allocator.Temp);
            bool found = false;
            foreach (RoadNode node in nodes)
            {
                if (math.distance(node.Position.xz, new float2(60f, 0f)) > 1f) continue;
                found = true;
                Assert.That(node.Position.y, Is.EqualTo(MapSession.GroundHeight(60f, 0f)).Within(0.3f));
                Assert.That(node.Position.y, Is.GreaterThan(23f), "nobody cut the top of the hill off to the road's curve");
            }

            Assert.That(found, Is.True, "a junction at the crossing");
        }
    }
}
