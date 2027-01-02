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
            m_World.EntityManager.CreateSingleton(new SimClock { CalendarMs = GameCalendar.DefaultStartMs, Tick = 7 });
            m_World.GetOrCreateSystemManaged<ApplyCommandsSystem>();
            m_Paused = m_World.GetOrCreateSystemManaged<PausedOrdersSystem>();
            m_FirstTick = m_World.GetOrCreateSystemManaged<FirstTickSystem>();
            m_FirstTick.Update(); // the city has run its first tick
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

        static BuildRoadCommand Road() => new BuildRoadCommand(
            Bezier3.Line(new float3(-200, 20, 0), new float3(200, 20, 0)), TerraformContext.Game, RoadPresets.Get(RoadPresets.LocalStreet));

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

        [Test]
        public void ARoadOrderedWhilePausedIsThereBeforeTheGameRuns()
        {
            CommandQueue.Enqueue(Road());
            m_Paused.Update();

            Assert.That(Segments, Is.GreaterThan(0));
            Assert.That(CommandQueue.PendingCount, Is.Zero);
            Assert.That(Clock.Tick, Is.EqualTo(7UL));
            Assert.That(Clock.CalendarMs, Is.EqualTo(GameCalendar.DefaultStartMs));
            Assert.That(SimTickGate.InTick, Is.False);
            Assert.That(GameSpeed.Paused, Is.True);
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
        public void APausedGameWithNothingOrderedRunsNoTick()
        {
            m_Paused.Update();
            Assert.That(m_Applied, Is.Zero);
            Assert.That(CommandQueue.History, Is.Empty);
        }

        [Test]
        public void ANewGameKeepsItsOrdersForItsFirstTick()
        {
            // Paused before it ever ran: no economy yet, and the scenario's locks still queued.
            CommandQueue.Clear();
            EconomySession.Reset();
            CommandQueue.Enqueue(Road());
            m_Paused.Update();

            Assert.That(CommandQueue.PendingCount, Is.EqualTo(1));
            Assert.That(Segments, Is.Zero);
        }

        [Test]
        public void ALoadedGameKeepsItsOrdersUntilItHasRunATick()
        {
            CommandQueue.Clear(); // what opening a save does; its economy is read from the file
            CommandQueue.Enqueue(Road());
            m_Paused.Update();
            Assert.That(CommandQueue.PendingCount, Is.EqualTo(1));
            Assert.That(Segments, Is.Zero);

            m_FirstTick.Update();
            m_Paused.Update();
            Assert.That(Segments, Is.GreaterThan(0));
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
        }
    }
}
