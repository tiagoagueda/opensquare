using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A long road drawn over three hills is built in pieces that keep near the ground, for the same price and undone as one (#1345).</summary>
    public class CrestRoadTests
    {
        /// <summary>Hills 12 m high along x, 400 m from top to top, the same all along z.</summary>
        sealed class Hills : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    float x = map.Min.x + gi * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + 6f * (1f + math.cos(x / 400f * 2f * math.PI));
                }
            }

            public void Dispose()
            {
            }
        }

        static readonly Bezier3 s_Line = Bezier3.Line(new float3(-600f, 0f, 0f), new float3(600f, 0f, 0f));

        World m_World;
        double m_Roads, m_State, m_Ground;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Roads = GameSession.RoadSpent;
            m_State = GameSession.StateRoadSpent;
            m_Ground = GameSession.TerraformSpent;
            NewCity();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
            GameSession.RoadSpent = m_Roads;
            GameSession.StateRoadSpent = m_State;
            GameSession.TerraformSpent = m_Ground;
        }

        void NewCity()
        {
            m_World = new World("Crest Road Test World");
            Em.SetComponentData(Em.CreateEntity(typeof(SimClock)), SimClock.Create(7, GameCalendar.DefaultStartMs));
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Hills()), "Hills");
        }

        BuildRoadCommand Build(bool keepWhole)
        {
            var road = new BuildRoadCommand(s_Line, TerraformContext.Game, RoadPresets.Get(RoadPresets.LocalStreet)) { KeepWhole = keepWhole };
            road.Apply(Em, 1);
            Assert.That(road.Reason, Is.Null);
            return road;
        }

        /// <summary>The most a segment's curve leaves the ground.</summary>
        static float Gap(in Bezier3 curve)
        {
            float worst = 0f;
            for (int i = 0; i <= 50; i++)
            {
                float3 p = curve.Position(i / 50f);
                worst = math.max(worst, math.abs(p.y - MapSession.Current.HeightAt(p.xz)));
            }

            return worst;
        }

        NativeArray<Entity> Segments()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            return q.ToEntityArray(Allocator.Temp);
        }

        [Test]
        public void ItsPiecesKeepNearTheGroundAndRunOnAtOneSlope()
        {
            BuildRoadCommand road = Build(keepWhole: false);
            using NativeArray<Entity> segments = Segments();
            Assert.That(road.SegmentsCreated, Is.EqualTo(segments.Length));
            Assert.That(segments.Length, Is.InRange(3, 7));
            foreach (Entity e in segments)
            {
                RoadSegment s = Em.GetComponentData<RoadSegment>(e);
                Assert.That(Gap(s.Curve), Is.LessThan(CrestSplits.Tolerance + 0.3f));
                Assert.That(s.Length, Is.GreaterThan(CrestSplits.ShortestPiece - 1f));
                foreach (Entity node in new[] { s.Start, s.End })
                {
                    DynamicBuffer<NodeSegment> arms = Em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                    if (arms.Length == 1) continue;   // the road's own ends
                    Assert.That(arms.Length, Is.EqualTo(2));
                    float3 at = Em.GetComponentData<RoadNode>(node).Position;
                    Assert.That(at.y, Is.EqualTo(MapSession.GroundHeight(at.x, at.z)).Within(0.05f), "a joint stands on the ground");
                    RoadSegment a = Em.GetComponentData<RoadSegment>(arms[0].Segment), b = Em.GetComponentData<RoadSegment>(arms[1].Segment);
                    if (a.End != node) (a, b) = (b, a);
                    float3 into = a.Curve.Derivative(1f), on = b.Curve.Derivative(0f);
                    Assert.That(on.y / math.length(on.xz), Is.EqualTo(into.y / math.length(into.xz)).Within(0.002f), "one slope over the joint");
                }
            }
        }

        [Test]
        public void CuttingItChangesNeitherItsPriceNorItsGround()
        {
            BuildRoadCommand cut = Build(keepWhole: false);
            var heights = new float[61];
            for (int i = 0; i < heights.Length; i++) heights[i] = MapSession.GroundHeight(-600f + i * 20f, 4f);
            long paid = 0;
            using (NativeArray<Entity> segments = Segments())
            {
                foreach (Entity e in segments) paid += Em.GetComponentData<RoadBuilt>(e).PaidCents;
            }

            Assert.That(paid, Is.EqualTo(cut.CostCents), "the pieces share what was paid");
            MapSession.Close();
            m_World.Dispose();

            NewCity();
            BuildRoadCommand whole = Build(keepWhole: true);
            Assert.That(whole.SegmentsCreated, Is.EqualTo(1));
            using (NativeArray<Entity> segments = Segments())
            {
                Assert.That(Gap(Em.GetComponentData<RoadSegment>(segments[0]).Curve), Is.GreaterThan(4f), "one curve cannot follow the hills");
            }

            Assert.That(cut.CostCents, Is.EqualTo(whole.CostCents));
            Assert.That(cut.Grading.Cost, Is.EqualTo(whole.Grading.Cost));
            for (int i = 0; i < heights.Length; i++) Assert.That(heights[i], Is.EqualTo(MapSession.GroundHeight(-600f + i * 20f, 4f)), $"{i * 20} m along");
        }

        [Test]
        public void UndoTakesAllItsPiecesAndGivesTheWholePriceBack()
        {
            BuildRoadCommand road = Build(keepWhole: false);
            Assert.That(road.UndoSplits, Is.Empty, "its own joints are no splits of an older road");
            UndoBuildCommand undo = BuildUndo.EntryFor(road, GameCalendar.DefaultStartMs, 1, 0.0).Inverse;
            Assert.That(undo.Validate(), Is.Null);
            undo.Apply(Em, 2);
            Assert.That(undo.Undone, Is.EqualTo(road.SegmentsCreated), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(road.CostCents));
            using NativeArray<Entity> left = Segments();
            Assert.That(left.Length, Is.Zero);
        }
    }
}
