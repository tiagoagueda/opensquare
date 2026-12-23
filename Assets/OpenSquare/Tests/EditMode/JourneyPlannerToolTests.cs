using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Routing;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Zoning;
using OpenSquare.UI;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The journey planner's question to the simulation (issue #717) and what the network diagram draws (issue #675), in a small world. Needs the editor.</summary>
    public class JourneyPlannerToolTests
    {
        static readonly float3 West = new float3(-280f, 0f, 5f);
        static readonly float3 East = new float3(280f, 0f, 5f);

        World m_World;
        TransitDemandSystem m_Demand;

        [SetUp]
        public void SetUp()
        {
            CommandQueue.Clear();
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = false;
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new ProceduralHeightSource(ProceduralSettings.Default(3))), "Test hills");
            PlotService.Clear();
            PoliticsSession.Reset();
            GovernanceSession.EndGame();
            TransportRules.Current = null;
            m_World = new World("Journey planner test");
            m_Demand = m_World.CreateSystemManaged<TransitDemandSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            CommandQueue.Clear();
            MapSession.Close();
            m_World.Dispose();
            GameSetup.Current = new GameSetup();
            PlotService.Clear();
            PoliticsSession.Reset();
            GovernanceSession.EndGame();
            TransportRules.Current = null;
        }

        /// <summary>A straight street 600 m long, and a few ticks.</summary>
        void BuildStreet()
        {
            SystemHandle clock = m_World.CreateSystem<SimClockSystem>();
            var apply = m_World.CreateSystemManaged<ApplyCommandsSystem>();
            var lanes = m_World.CreateSystemManaged<LaneNetworkSystem>();
            var traffic = m_World.CreateSystemManaged<TrafficSystem>();
            CommandQueue.Enqueue(BuildRoadCommand.Straight(new float3(-300f, 0f, 0f), new float3(300f, 0f, 0f)));
            for (int i = 0; i < 5; i++)
            {
                apply.Update();
                RoadWorksSystem.FinishAll(m_World.EntityManager);
                lanes.Update();
                traffic.Update();
                clock.Update(m_World.Unmanaged);
            }
        }

        static JourneyRow Row(QuotedTrip q, TripMode mode) => q.Rows.Single(r => r.Mode == mode);

        [Test]
        public void WithoutAClockThereIsNoAnswer()
        {
            Assert.That(m_Demand.QuoteTrip(West, East, Traveller.Commuter(true, true)), Is.Null);
        }

        [Test]
        public void ATripAlongAStreetIsWalkedCycledOrDriven()
        {
            BuildStreet();
            QuotedTrip q = m_Demand.QuoteTrip(West, East, Traveller.Commuter(true, true), ways: true);
            Assert.That(q, Is.Not.Null);
            Assert.That(q.Rows.Sum(r => r.Share), Is.EqualTo(1f).Within(1e-3f));
            foreach (TripMode mode in new[] { TripMode.Walk, TripMode.Bike, TripMode.Car })
            {
                Assert.That(Row(q, mode).Available, Is.True, mode.ToString());
                Assert.That(Row(q, mode).Seconds, Is.GreaterThan(0f), mode.ToString());
                List<DrawnWay> ways = q.Ways[mode];
                Assert.That(ways, Is.Not.Empty, mode.ToString());
                Assert.That(math.distance(ways[0].Points[0].xz, West.xz), Is.LessThan(1f), mode.ToString());
                Assert.That(math.distance(ways[ways.Count - 1].Points.Last().xz, East.xz), Is.LessThan(1f), mode.ToString());
            }

            Assert.That(q.Ways[TripMode.Walk].All(w => w.Kind == WayKind.Walk), Is.True);
            Assert.That(q.Ways[TripMode.Car].All(w => w.Kind == WayKind.Drive), Is.True);
            Assert.That(Row(q, TripMode.PublicTransport).Refusal, Is.EqualTo(JourneyRefusal.NoLine));
            Assert.That(q.Transit, Is.Null);
        }

        [Test]
        public void WithoutACarOrABikeThoseWaysSaySo()
        {
            BuildStreet();
            QuotedTrip q = m_Demand.QuoteTrip(West, East, Traveller.Commuter(false, false));
            Assert.That(Row(q, TripMode.Car).Refusal, Is.EqualTo(JourneyRefusal.NoCar));
            Assert.That(Row(q, TripMode.Bike).Refusal, Is.EqualTo(JourneyRefusal.NoBike));
            Assert.That(Row(q, TripMode.Walk).Available, Is.True);
            Assert.That(q.Ways, Is.Null, "not asked for");
        }

        [Test]
        public void AskingChangesNothingInTheCity()
        {
            BuildStreet();
            ulong before = WorldSaver.StateHash(m_World.EntityManager);
            float walk = Row(m_Demand.QuoteTrip(West, East, Traveller.Commuter(true, true), ways: true), TripMode.Walk).Share;
            Assert.That(WorldSaver.StateHash(m_World.EntityManager), Is.EqualTo(before));
            Assert.That(Row(m_Demand.QuoteTrip(West, East, Traveller.Commuter(true, true)), TripMode.Walk).Share, Is.EqualTo(walk), "asked again, the same answer");
        }

        // ---------------- The network diagram ----------------

        static TransitGraph.Line Line(int id, TransitMode mode, params long[] stops)
        {
            var def = new TransitLine { Id = id, Mode = mode, Shape = LineShape.TwoWay };
            def.Outbound.AddRange(stops);
            int n = def.RoundStops().Count;
            return TransitGraph.Line.Of(def, Enumerable.Repeat(60f, n).ToList(), Enumerable.Repeat(500f, n).ToList(), 300);
        }

        [Test]
        public void TheDiagramTakesEveryLineButTheHiddenKindsAndStreetLifts()
        {
            var graph = new TransitGraph();
            graph.AddStop(1, 0f, 0f);
            graph.AddStop(2, 500f, 0f);
            graph.AddLine(Line(1, TransitMode.Bus, 1, 2));
            graph.AddLine(Line(2, TransitMode.Tram, 1, 2));
            graph.AddLine(Line(PeopleMovers.LineId(PeopleMoverKind.StreetLift, 1), TransitMode.Funicular, 1, 2));

            Assert.That(NetworkDiagramPanel.Input(graph, null).lines.Select(l => l.Id), Is.EqualTo(new[] { 1, 2 }), "buses too");
            Assert.That(NetworkDiagramPanel.Input(graph, new[] { TransitMode.Bus }).lines.Select(l => l.Id), Is.EqualTo(new[] { 2 }));
            Assert.That(NetworkDiagramPanel.Input(graph, null).stops.Count, Is.EqualTo(2));
            Assert.That(NetworkDiagramPanel.Input(null, null).lines, Is.Empty);
        }
    }
}
