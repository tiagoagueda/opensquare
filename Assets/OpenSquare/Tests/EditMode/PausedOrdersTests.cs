using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Orders given while a single-player game is paused apply at once, and nothing else moves (issue #1720).</summary>
    public class PausedOrdersTests
    {
        sealed class Flat : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights) => System.Array.Fill(heights, 20f);

            public void Dispose()
            {
            }
        }

        World m_World;
        GameSetup m_Setup;
        PausedOrdersSystem m_Paused;
        FirstTickSystem m_FirstTick;
        System.Func<bool> m_Held;
        int m_Applied;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_Held = PausedOrders.Held;
            PausedOrders.Held = null;
            CommandQueue.Clear();
            GovernanceSession.EndGame();
            PoliticsSession.Reset();
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Flat()), "Flat");
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget.Receive("grants:test", 100_000_000_00);
            m_World = new World("Paused Orders Test World");
            SimClock clock = SimClock.Create(42, GameCalendar.DefaultStartMs);
            clock.Tick = 7;
            m_World.EntityManager.CreateSingleton(clock);
            // The tick group as the game has it, with the systems these tests need.
            SimulationTickGroup ticks = m_World.GetOrCreateSystemManaged<SimulationTickGroup>();
            SimTickBeginGroup begin = m_World.GetOrCreateSystemManaged<SimTickBeginGroup>();
            begin.AddSystemToUpdateList(m_World.GetOrCreateSystemManaged<ApplyCommandsSystem>());
            ticks.AddSystemToUpdateList(begin);
            ticks.AddSystemToUpdateList(m_World.GetOrCreateSystem<SimClockSystem>());
            m_FirstTick = m_World.GetOrCreateSystemManaged<FirstTickSystem>();
            ticks.AddSystemToUpdateList(m_FirstTick);
            ticks.SortSystems();
            m_Paused = m_World.GetOrCreateSystemManaged<PausedOrdersSystem>();
            m_Applied = 0;
            ApplyCommandsSystem.Applied += Count;
            GameSpeed.Reset();
            GameSpeed.Paused = true;
        }

        [TearDown]
        public void TearDown()
        {
            ApplyCommandsSystem.Applied -= Count;
            PausedOrders.Held = m_Held;
            GameSpeed.Reset();
            CommandQueue.Clear();
            EconomySession.Reset();
            MapSession.Close();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        void Count(ISimCommand command, int issuer, bool applied) => m_Applied++;

        static BuildRoadCommand Road(float z = 0f) => new BuildRoadCommand(
            Bezier3.Line(new float3(-200, 20, z), new float3(200, 20, z)), TerraformContext.Game, RoadPresets.Get(RoadPresets.LocalStreet));

        int Segments
        {
            get
            {
                using EntityQuery q = m_World.EntityManager.CreateEntityQuery(typeof(RoadSegment));
                return q.CalculateEntityCount();
            }
        }

        SimClock Clock
        {
            get
            {
                using EntityQuery q = m_World.EntityManager.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>();
            }
        }

        long Balance => EconomySession.Current.Budget.BalanceCents;

        [Test]
        public void ALoadedGameRunsOneTickForItsFirstOrderAndNoMore()
        {
            CommandQueue.Clear(); // what opening a save does: the city has not run since
            long money = Balance;
            CommandQueue.Enqueue(Road());
            m_Paused.Update();

            Assert.That(Segments, Is.GreaterThan(0));
            Assert.That(Balance, Is.LessThan(money), "the road is paid for");
            Assert.That(GameSpeed.Paused, Is.True);
            Assert.That(Clock.Tick, Is.EqualTo(8UL), "one whole tick");
            Assert.That(m_FirstTick.Ran, Is.True);
            Assert.That(SimTickGate.InTick, Is.False);

            long calendar = Clock.CalendarMs;
            CommandQueue.Enqueue(Road(200f));
            int segments = Segments;
            m_Paused.Update();

            Assert.That(Segments, Is.GreaterThan(segments));
            Assert.That(Clock.Tick, Is.EqualTo(8UL), "only orders apply from then on");
            Assert.That(Clock.CalendarMs, Is.EqualTo(calendar));
        }

        [Test]
        public void ASecondRoadInTheSamePlaceIsRefused()
        {
            CommandQueue.Enqueue(Road());
            m_Paused.Update();
            int segments = Segments;
            BuildRoadCommand again = Road();
            CommandQueue.Enqueue(again);
            m_Paused.Update();

            Assert.That(again.SegmentsCreated, Is.Zero);
            Assert.That(Segments, Is.EqualTo(segments));
        }

        [Test]
        public void WithNothingOrderedNoTickRuns()
        {
            m_Paused.Update();

            Assert.That(Clock.Tick, Is.EqualTo(7UL));
            Assert.That(m_Applied, Is.Zero);
            Assert.That(CommandQueue.History, Is.Empty);
        }

        [Test]
        public void WhatTheGameQueuesByItselfDoesNotRunTheFirstTick()
        {
            CommandQueue.EnqueueFromRules(Road());
            CommandQueue.Enqueue(new SetTrafficViewCommand(null)); // the camera moved
            m_Paused.Update();

            Assert.That(Clock.Tick, Is.EqualTo(7UL));
            Assert.That(CommandQueue.PendingCount, Is.EqualTo(2));
        }

        [Test]
        public void OrdersWaitWhileAMenuHoldsThemAndWhileTimeRuns()
        {
            CommandQueue.Enqueue(Road());
            PausedOrders.Held = () => true;
            m_Paused.Update();
            Assert.That(CommandQueue.PendingCount, Is.EqualTo(1), "the pause menu is open");

            PausedOrders.Held = null;
            GameSpeed.Paused = false;
            m_Paused.Update();
            Assert.That(CommandQueue.PendingCount, Is.EqualTo(1), "a running game applies them in its ticks");
            Assert.That(Clock.Tick, Is.EqualTo(7UL));
        }
    }
}
