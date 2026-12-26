using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Undo as a command (issue #484): what it takes back, what it leaves and what it gives back.</summary>
    public class UndoBuildCommandTests
    {
        World m_World;
        EntityManager m_Em;
        double m_Roads, m_State, m_Ground;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("undo");
            m_Em = m_World.EntityManager;
            Entity clock = m_Em.CreateEntity(typeof(Core.SimClock));
            m_Em.SetComponentData(clock, Core.SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            m_Roads = Core.GameSession.RoadSpent;
            m_State = Core.GameSession.StateRoadSpent;
            m_Ground = Core.GameSession.TerraformSpent;
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.RoadSpent = m_Roads;
            Core.GameSession.StateRoadSpent = m_State;
            Core.GameSession.TerraformSpent = m_Ground;
            m_World.Dispose();
        }

        long Now
        {
            get
            {
                using EntityQuery q = m_Em.CreateEntityQuery(typeof(Core.SimClock));
                return q.GetSingleton<Core.SimClock>().CalendarMs;
            }
        }

        void Advance(long ms)
        {
            using EntityQuery q = m_Em.CreateEntityQuery(typeof(Core.SimClock));
            Entity e = q.GetSingletonEntity();
            Core.SimClock c = m_Em.GetComponentData<Core.SimClock>(e);
            c.CalendarMs += ms;
            m_Em.SetComponentData(e, c);
        }

        BuildRoadCommand Road(float3 from, float3 to)
        {
            var build = new BuildRoadCommand(Bezier3.Line(from, to), Core.Terrain.TerraformContext.Game, RoadPresets.Get(RoadPresets.LocalStreet));
            build.Apply(m_Em, 0);
            Assert.That(build.SegmentsCreated, Is.GreaterThan(0), build.Reason);
            return build;
        }

        int Segments()
        {
            using EntityQuery q = m_Em.CreateEntityQuery(typeof(RoadSegment));
            return q.CalculateEntityCount();
        }

        [Test]
        public void UndoingARoadTakesItAwayAndGivesItsPriceBack()
        {
            BuildRoadCommand build = Road(new float3(0, 0, 0), new float3(200, 0, 0));
            Assert.That(build.UndoPoints, Is.Not.Empty);
            UndoEntry<UndoBuildCommand> entry = BuildUndo.EntryFor(build, Now, 100, 0.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.Road));
            Assert.That(entry.CostCents, Is.EqualTo(build.CostCents));

            UndoBuildCommand undo = entry.Inverse;
            Assert.That(undo.Validate(), Is.Null);
            undo.Apply(m_Em, 101);
            Assert.That(undo.Undone, Is.EqualTo(build.SegmentsCreated), undo.Reason);
            Assert.That(Segments(), Is.EqualTo(0));
            Assert.That(undo.RefundCents, Is.EqualTo(build.CostCents), "the full price");
        }

        [Test]
        public void UndoGivesThePriceBackWhateverTheDemolitionRulesSay()
        {
            // At 16x a minute of real time can be days of game time: undo reads no clock and no refund days.
            BuildRoadCommand build = Road(new float3(0, 0, 0), new float3(200, 0, 0));
            UndoBuildCommand undo = UndoBuildCommand.ForRoads(UndoKind.Road, Now, 100, build.UndoPoints);
            Advance(5 * Core.Calendar.GameCalendar.MsPerDay);
            undo.Apply(m_Em, 100 + 1000);
            Assert.That(undo.Undone, Is.EqualTo(build.SegmentsCreated), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(build.CostCents));
        }

        [Test]
        public void AnotherRoadBuiltLaterStays()
        {
            BuildRoadCommand first = Road(new float3(0, 0, 0), new float3(200, 0, 0));
            long builtAt = Now;
            Advance(60_000);
            Road(new float3(0, 0, 100), new float3(200, 0, 100));
            int before = Segments();

            UndoBuildCommand undo = UndoBuildCommand.ForRoads(UndoKind.Road, builtAt, 100, first.UndoPoints);
            undo.Apply(m_Em, 200);
            Assert.That(undo.Undone, Is.EqualTo(first.SegmentsCreated));
            Assert.That(Segments(), Is.EqualTo(before - first.SegmentsCreated), "only the first road went");
        }

        [Test]
        public void AStaleUndoIsRefusedOnEveryMachine()
        {
            BuildRoadCommand build = Road(new float3(0, 0, 0), new float3(200, 0, 0));
            UndoBuildCommand undo = UndoBuildCommand.ForRoads(UndoKind.Road, Now, 100, build.UndoPoints);
            undo.Apply(m_Em, 100 + UndoBuildCommand.MaxTicks + 1);
            Assert.That(undo.Undone, Is.EqualTo(0));
            Assert.That(undo.Reason, Is.Not.Null);
            Assert.That(Segments(), Is.EqualTo(build.SegmentsCreated));

            UndoBuildCommand early = UndoBuildCommand.ForRoads(UndoKind.Road, Now, 100, build.UndoPoints);
            early.Apply(m_Em, 99);
            Assert.That(early.Undone, Is.EqualTo(0), "a build from the future is a forged one");
        }

        [Test]
        public void UndoingTwiceFindsNothingTheSecondTime()
        {
            BuildRoadCommand build = Road(new float3(0, 0, 0), new float3(200, 0, 0));
            UndoBuildCommand undo = UndoBuildCommand.ForRoads(UndoKind.Road, Now, 100, build.UndoPoints);
            undo.Apply(m_Em, 101);
            UndoBuildCommand again = UndoBuildCommand.ForRoads(UndoKind.Road, Now, 100, build.UndoPoints);
            again.Apply(m_Em, 102);
            Assert.That(again.Undone, Is.EqualTo(0));
            Assert.That(again.RefundCents, Is.EqualTo(0));
            Assert.That(again.Reason, Is.Not.Null);
        }

        [Test]
        public void ARoadCutIntoShortPiecesGoesWhole() // #1604
        {
            BuildRoadCommand first = Road(new float3(0, 0, 0), new float3(200, 0, 0));
            long builtAt = Now;
            Advance(60_000);
            // The 25 m between the two crossings hold neither the quarter, the half nor the three quarters of the road.
            Road(new float3(105, 0, -60), new float3(105, 0, 60));
            Road(new float3(130, 0, -60), new float3(130, 0, 60));
            Assert.That(Segments(), Is.EqualTo(7));

            UndoBuildCommand undo = UndoBuildCommand.ForRoads(UndoKind.Road, builtAt, 100, first.UndoPoints);
            undo.Apply(m_Em, 200);
            Assert.That(undo.Undone, Is.EqualTo(3), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(first.CostCents).Within(3), "each piece its share");
            Assert.That(Segments(), Is.EqualTo(4), "the two roads across it stay");
        }

        [Test]
        public void ARoadAcrossItBuiltInTheSamePauseStays() // #1604
        {
            BuildRoadCommand first = Road(new float3(0, 0, 0), new float3(200, 0, 0));
            BuildRoadCommand across = Road(new float3(100, 0, -60), new float3(100, 0, 60));   // over its middle, with the same stamp
            Assert.That(across.SegmentsCreated, Is.EqualTo(2));

            UndoBuildCommand undo = UndoBuildCommand.ForRoads(UndoKind.Road, Now, 100, first.UndoPoints);
            undo.Apply(m_Em, 101);
            Assert.That(undo.Undone, Is.EqualTo(2), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(first.CostCents).Within(2));
            Assert.That(Segments(), Is.EqualTo(2));
            using EntityQuery q = m_Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<RoadSegment> left = q.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            foreach (RoadSegment s in left) Assert.That(s.Curve.Position(0.5f).x, Is.EqualTo(100f).Within(0.01f));
        }

        Entity OnlySegment()
        {
            using EntityQuery q = m_Em.CreateEntityQuery(typeof(RoadSegment));
            return q.GetSingletonEntity();
        }

        /// <summary>Undoes a build as the player does: with all its entry says.</summary>
        void Undo(BuildRoadCommand build)
        {
            UndoBuildCommand undo = BuildUndo.EntryFor(build, Now, 100, 0.0).Inverse;
            Assert.That(undo.Validate(), Is.Null);
            undo.Apply(m_Em, 101);
            Assert.That(undo.Undone, Is.GreaterThan(0), undo.Reason);
        }

        [Test]
        public void TheRoadItSplitIsOneAgain() // #1604
        {
            var bend = new BuildRoadCommand(new Bezier3(new float3(0, 0, 0), new float3(70, 0, 40), new float3(140, 0, 40), new float3(200, 0, 0)),
                Core.Terrain.TerraformContext.Game, RoadPresets.Get(RoadPresets.LocalStreet));
            bend.Apply(m_Em, 0);
            Assert.That(bend.SegmentsCreated, Is.EqualTo(1), bend.Reason);
            long bentAt = Now;
            RoadSegment before = m_Em.GetComponentData<RoadSegment>(OnlySegment());
            RoadBuilt built = m_Em.GetComponentData<RoadBuilt>(OnlySegment());

            Advance(60_000);
            BuildRoadCommand across = Road(new float3(100, 0, -60), new float3(100, 0, 100));
            Assert.That(Segments(), Is.EqualTo(4));
            Assert.That(across.UndoSplits, Has.Length.EqualTo(1));
            Undo(across);

            Assert.That(Segments(), Is.EqualTo(1));
            using (EntityQuery nodes = m_Em.CreateEntityQuery(typeof(RoadNode))) Assert.That(nodes.CalculateEntityCount(), Is.EqualTo(2));
            RoadSegment after = m_Em.GetComponentData<RoadSegment>(OnlySegment());
            Assert.That(after.Start, Is.EqualTo(before.Start));
            Assert.That(after.End, Is.EqualTo(before.End));
            for (int i = 0; i <= 8; i++) Assert.That(math.distance(after.Curve.Position(i / 8f), before.Curve.Position(i / 8f)), Is.LessThan(0.02f), $"at {i}/8");
            Assert.That(m_Em.GetComponentData<RoadBuilt>(OnlySegment()), Is.EqualTo(built), "as old as it was, and paid for as it was");

            // It can still be undone itself, for all it cost.
            UndoBuildCommand undo = UndoBuildCommand.ForRoads(UndoKind.Road, bentAt, 100, bend.UndoPoints, bend.UndoSplits);
            undo.Apply(m_Em, 200);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(bend.CostCents).Within(1));
            Assert.That(Segments(), Is.EqualTo(0));
        }

        [Test]
        public void TwoRoadsAcrossItUndoneInTurnLeaveItWhole() // #1604
        {
            Road(new float3(0, 0, 0), new float3(200, 0, 0));
            Advance(60_000);
            BuildRoadCommand one = Road(new float3(60, 0, -60), new float3(60, 0, 60));
            BuildRoadCommand two = Road(new float3(140, 0, -60), new float3(140, 0, 60));
            Undo(two);
            Assert.That(Segments(), Is.EqualTo(4), "cut by the first one still");
            Undo(one);
            Assert.That(Segments(), Is.EqualTo(1));
            Assert.That(m_Em.GetComponentData<RoadSegment>(OnlySegment()).Length, Is.EqualTo(200f).Within(0.05f));
        }

        [Test]
        public void TheRoadItEndedInIsOneAgainToo() // #1604
        {
            Road(new float3(0, 0, 0), new float3(200, 0, 0));
            Advance(60_000);
            BuildRoadCommand side = Road(new float3(100, 0, 0), new float3(100, 0, 80));
            Assert.That(Segments(), Is.EqualTo(3));
            Undo(side);
            Assert.That(Segments(), Is.EqualTo(1));
        }

        [TestCase("road")]
        [TestCase("setting")]
        [TestCase("utility point")]
        [TestCase("speed limit")]
        public void TheRoadItSplitStaysSplitWhereSomethingNeedsTheJunction(string what) // #1604
        {
            Road(new float3(0, 0, 0), new float3(200, 0, 0));
            Advance(60_000);
            BuildRoadCommand across = Road(new float3(100, 0, -60), new float3(100, 0, 60));
            long builtAt = Now;
            Entity node = RoadNetworkEditor.FindNode(m_Em, new float3(100, 0, 0), 1f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            int kept = 2;
            Advance(60_000);
            switch (what)
            {
                case "road":
                    kept += Road(new float3(100, 0, 0), new float3(170, 0, 70)).SegmentsCreated;
                    break;
                case "setting":
                    Assert.That(JunctionEditor.Set(m_Em, node, JunctionSettings.Of(IntersectionControl.Signal)), Is.True);
                    break;
                case "utility point":
                    m_Em.AddComponentData(m_Em.CreateEntity(), new UtilityPoint { RoadNode = node });
                    break;
                case "speed limit":
                {
                    Entity piece = RoadNetworkEditor.FindSegment(m_Em, new float3(150, 0, 0), 1f, out _);
                    CrossSection slower = SegmentCrossSection.Read(m_Em, piece);
                    slower.SpeedLimit *= 0.5f;
                    SegmentCrossSection.Write(m_Em, piece, slower);
                    break;
                }
            }

            UndoBuildCommand undo = UndoBuildCommand.ForRoads(UndoKind.Road, builtAt, 100, across.UndoPoints, across.UndoSplits);
            undo.Apply(m_Em, 101);
            Assert.That(undo.Undone, Is.EqualTo(2), undo.Reason);
            Assert.That(m_Em.Exists(node), Is.True);
            Assert.That(Segments(), Is.EqualTo(kept));
        }

        [Test]
        public void AnUndoTakesItsLinesAndSplitsOverTheWire() // #1604
        {
            Road(new float3(0, 0, 0), new float3(200, 0, 0));
            Advance(60_000);
            BuildRoadCommand across = Road(new float3(100, 0, -60), new float3(100, 0, 60));
            UndoBuildCommand undo = BuildUndo.EntryFor(across, Now, 100, 0.0).Inverse;
            var back = (UndoBuildCommand)Commands.Net.CommandCodec.Decode(Commands.Net.CommandCodec.Encode(undo));
            Assert.That(back.Points, Is.EqualTo(across.UndoPoints));
            Assert.That(back.Splits, Is.EqualTo(across.UndoSplits));
            back.Apply(m_Em, 101);
            Assert.That(Segments(), Is.EqualTo(1));
        }

        [Test]
        public void UndoingPropsRemovesThoseOnly()
        {
            int a = PlacedAssets.Place(m_Em, 1u, new float2(10, 10), 0f);
            int b = PlacedAssets.Place(m_Em, 1u, new float2(10, 10), 0f);   // on the same spot
            UndoBuildCommand undo = UndoBuildCommand.ForProps(Now, 100, new[] { b });
            undo.Apply(m_Em, 101);
            Assert.That(undo.Undone, Is.EqualTo(1));
            Assert.That(PlacedAssets.All(m_Em).ConvertAll(p => p.Id), Is.EqualTo(new[] { a }));
        }

        [Test]
        public void APeersOutOfBoundsUndoIsRefused()
        {
            UndoBuildCommand undo = UndoBuildCommand.ForZoning(Now, 100, new[] { new int2(1, 1) }, new byte[0], 3);
            Assert.That(undo.Validate(), Is.Not.Null, "cells and their values differ in length");
        }
    }
}
