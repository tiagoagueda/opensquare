using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A slip road that goes down into a cutting beside a carriageway, aslant to the ground's grid, as at Almada (#1205): the ground as the
    /// road editor grades it, and the two roads' edges laid on it, before and after the wall between them (<see cref="SideWalls"/>).
    /// </summary>
    public class SideWallGroundTests
    {
        const float Upper = 4.85f, Lower = 3.1f, Level = 20f;

        World m_World;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Side Wall Test World");
            MapSession.Close();
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(Level)), "Walls");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
        }

        /// <summary>The carriageway, and beside it, <paramref name="gap"/> between their edges, the slip road that goes 6 m down; 10 degrees off the grid.</summary>
        static (RoadSegment carriageway, RoadSegment slip) Roads(float gap)
        {
            float2 way = math.normalize(new float2(1f, 0.18f)), right = new float2(way.y, -way.x) * (Upper + gap + Lower);
            RoadSegment Along(float2 off, float down)
            {
                float2 a = off - way * 60f, b = off + way * 60f;
                Bezier3 curve = Bezier3.Line(new float3(a.x, Level, a.y), new float3(b.x, Level - down, b.y));
                return new RoadSegment { Curve = curve, Length = curve.Length(), Vertical = RoadVerticalMode.FollowTerrain };
            }

            return (Along(default, 0f), Along(right, 6f));
        }

        static KeptBeds.Strip Strip(float3[] line, float half, bool link) => new KeptBeds.Strip
        {
            X = line.Select(p => p.x).ToArray(), Y = line.Select(p => p.y).ToArray(), Z = line.Select(p => p.z).ToArray(), HalfWidth = half, Link = link,
        };

        /// <summary>The furthest either road's surface, from edge to edge, lies off its level.</summary>
        static float Worst(RoadSegment road, float half, RoadShelf shelf)
        {
            float worst = 0f;
            for (int k = 8; k <= 232; k++)   // the last 4 m are where the cutting ends in the hill
            {
                float t = k / 240f;
                float3 p = road.Curve.Position(t);
                float2 right = road.Curve.Right(t).xz;
                for (int s = -4; s <= 4; s++)
                {
                    float2 at = p.xz + right * half * s / 4f;
                    worst = math.max(worst, math.abs(MapSession.Current.HeightAt(shelf?.Under(at) ?? at) - p.y));
                }
            }

            return worst;
        }

        [TestCase(0.6f)]
        [TestCase(0.4f)]
        [TestCase(-0.35f)]
        public void BothRoadsLieLevelOutToTheirEdges(float gap)
        {
            TerrainMap map = MapSession.Current;
            (RoadSegment carriageway, RoadSegment slip) = Roads(gap);
            float3[] high = RoadGrading.CurveProfile(carriageway.Curve), low = RoadGrading.CurveProfile(slip.Curve);
            KeptBeds.Strip highBed = Strip(high, Upper, false), lowBed = Strip(low, Lower, true);
            KeptBeds besideLow = new KeptBeds(lowBed), besideHigh = new KeptBeds(highBed);
            besideLow.Add(highBed);
            besideHigh.Add(lowBed);
            RoadGrading.GradeProfile(map, high, null, Upper, TerraformContext.ScenarioEditor, apply: true, keep: besideHigh);
            RoadGrading.GradeProfile(map, low, null, Lower, TerraformContext.ScenarioEditor, apply: true, keep: besideLow);
            Assert.That(math.max(Worst(carriageway, Upper, null), Worst(slip, Lower, null)), Is.GreaterThan(1f), "the step between the beds lies under an edge");

            List<SideWalls.Wall> walls = SideWalls.Find(new[]
            {
                RoadNetworkEditor.SideWallRoad(map, carriageway, Upper, null), RoadNetworkEditor.SideWallRoad(map, slip, Lower, null),
            });
            Assert.That(walls.Select(w => w.Road), Is.EqualTo(new[] { 0 }));
            RoadNetworkEditor.GradeSideWall(map, walls[0]);
            var shelf = new RoadShelf();
            shelf.Add(walls[0].Xs, walls[0].Zs, walls[0].RoadLeft);
            Assert.That(Worst(carriageway, Upper, shelf), Is.LessThan(0.4f), "the carriageway");   // 0.3 m or so: where the wall begins
            Assert.That(Worst(slip, Lower, null), Is.LessThan(0.4f), "the slip road");
        }

        [Test]
        public void TheWallIsTheUpperRoadsAndGoesWithIt()
        {
            EntityManager em = m_World.EntityManager;
            void Build(float z, RoadVerticalMode mode, float down) => Assert.That(RoadNetworkEditor.BuildRoad(em,
                Bezier3.Line(new float3(-60f, 0f, z), new float3(60f, 0f, z)), null, mode, TerraformContext.ScenarioEditor, out _, out _,
                shape: new RoadShape(BridgeStyle.Auto, down, down)), Is.GreaterThan(0));
            Build(0f, RoadVerticalMode.FollowTerrain, 0f);
            float width;
            using (EntityQuery query = em.CreateEntityQuery(typeof(RoadCrossSectionInfo))) width = query.GetSingleton<RoadCrossSectionInfo>().HalfWidth * 2f;
            Build(width + 1f, RoadVerticalMode.ConstantSlopeTunnel, -4f);
            Assert.That(RoadNetworkEditor.BuildSideWalls(em), Is.EqualTo(1));
            Assert.That(RoadNetworkEditor.BuildSideWalls(em), Is.EqualTo(1), "built anew, not twice");
            WaterWall wall = WaterworksSession.Current.Walls.Single();
            Assert.That(wall.RoadId, Is.Not.Zero);
            Assert.That(wall.MaxHeightM, Is.EqualTo(4f).Within(0.2f));
            Assert.That(wall.UpkeepCentsPerMonth, Is.Zero);
        }
    }
}
