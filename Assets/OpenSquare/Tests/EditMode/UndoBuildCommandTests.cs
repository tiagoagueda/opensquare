using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Assets;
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
