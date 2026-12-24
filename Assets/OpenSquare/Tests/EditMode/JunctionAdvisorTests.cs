using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;
using RoadControl = OpenSquare.Core.Roads.Lanes.IntersectionControl;

namespace OpenSquare.Tests
{
    /// <summary>What the junction card's advice reads of a junction, and the commands that carry it out (issue #728).</summary>
    public sealed class JunctionAdvisorTests
    {
        World m_World;
        GameSetup m_Setup;
        TrafficSystem m_Traffic;
        System.Action m_Restore;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            EconomyServices services = EconomySession.Services;
            var freight = services.Freight;
            var travel = services.Travel;
            var connections = services.Connections;
            m_Restore = () =>
            {
                services.Freight = freight;
                services.Travel = travel;
                services.Connections = connections;
            };
            m_World = new World("Junction Advisor Test World");
            m_Traffic = null; // the last test's went with its world
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            Em.SetComponentData(Em.CreateEntity(typeof(SimClock)), SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6)));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150, 0, 0), new float3(150, 0, 0)));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -150), new float3(0, 0, 150)));
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            GameSetup.Current = m_Setup;
            MapSession.Close();
            m_Restore();
        }

        Entity Middle => RoadNetworkEditor.FindNode(Em, float3.zero, 1f);

        void Traffic()
        {
            LaneNetworkSystem.Rebuild(Em);
            m_Traffic ??= m_World.CreateSystemManaged<TrafficSystem>();
            m_Traffic.Update();
        }

        /// <summary>As if the traffic had driven straight through for days: <paramref name="eastWest"/> and <paramref name="northSouth"/> vehicles in each hour, in both directions.</summary>
        void Drive(int eastWest, int northSouth, float waitSeconds)
        {
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(Em);
            int j = System.Array.IndexOf(lanes.Nodes, Middle);
            WaitHistory<Entity> history = m_World.GetOrCreateSystemManaged<WaitHistorySystem>().History;
            const int hours = 60;
            TrafficNetwork network = m_Traffic.Sim.Network;
            // Hour by hour: a vehicle noted for an hour gone by counts in the newest.
            for (int h = 0; h < hours; h++)
            {
                foreach (int t in network.Intersections[j].Turns)
                {
                    Turn turn = network.Turns[t];
                    if (turn.IsWalking) continue;
                    Entity from = m_Traffic.SegmentOfLane(turn.FromLane), to = m_Traffic.SegmentOfLane(turn.ToLane);
                    float2 into = -Away(from), outOf = Away(to);
                    if (from == to || math.dot(into, outOf) < 0.9f) continue;
                    int each = math.abs(into.x) > 0.5f ? eastWest : northSouth;
                    long ticks = (long)(waitSeconds * SimConstants.TicksPerSecond);
                    history.Add(Middle, from, 1000 + h, ticks * each, each);
                    for (int v = 0; v < each; v++)
                    {
                        m_Traffic.Sim.Approaches.Record(turn.FromLane, ticks);
                        m_Traffic.Sim.TurnsTaken.Record(t);
                    }
                }
            }
        }

        float2 Away(Entity road)
        {
            RoadSegment data = Em.GetComponentData<RoadSegment>(road);
            return math.normalize(data.Curve.Position(0.5f).xz);
        }

        void SetControl(RoadControl control)
        {
            var command = new SetJunctionCommand(float3.zero, JunctionSettings.Of(control));
            command.Apply(Em, 0);
            Assert.That(command.Applied, Is.True, command.Refusal);
        }

        [Test]
        public void ItReadsTheRoadsAndTheirTraffic()
        {
            SetControl(RoadControl.AllWayStop);
            Traffic();
            Drive(1, 0, 12f);
            var roads = new List<Entity>();
            JunctionAdviceInput input = JunctionAdvisor.Read(Em, Middle, roads);
            Assert.That(input, Is.Not.Null);
            Assert.That(roads.Count, Is.EqualTo(4));
            Assert.That(input.Control, Is.EqualTo(RoadControl.AllWayStop));
            Assert.That(input.Vehicles, Is.EqualTo(120));
            Assert.That(input.MeasuredWait, Is.EqualTo(12).Within(0.1));
            for (int i = 0; i < 4; i++)
            {
                JunctionAdviceInput.Approach a = input.Approaches[i];
                Assert.That(a.LanesIn, Is.EqualTo(1));
                Assert.That(a.CanWiden, Is.True, "two lanes, room for a turning lane between them");
                Assert.That(a.CanPaint, Is.False, "one lane in");
                Assert.That(a.AcrossLane, Is.False);
                bool eastWest = math.abs(Away(roads[i]).x) > 0.5f;
                double all = 0;
                for (int k = 0; k < 4; k++) all += input.Flow[i, k];
                double expected = 3600.0 / (GameCalendar.MsPerHour / (double)SimClockPace() / SimConstants.TicksPerSecond);
                Assert.That(all, Is.EqualTo(eastWest ? expected : 0).Within(1e-6 * expected));
            }
        }

        int SimClockPace()
        {
            using EntityQuery query = Em.CreateEntityQuery(typeof(SimClock));
            return query.GetSingleton<SimClock>().CalendarMsPerTick;
        }

        [Test]
        public void NothingIsSaidOfAPlaceWithoutTraffic()
        {
            Traffic();
            m_World.GetOrCreateSystemManaged<WaitHistorySystem>();
            JunctionAdvisor.Suggestion quiet = JunctionAdvisor.For(Em, Middle);
            Assert.That(quiet?.Advice.State ?? JunctionAdviceState.Watching, Is.EqualTo(JunctionAdviceState.Watching));
            Assert.That(JunctionAdvisor.For(Em, RoadNetworkEditor.FindNode(Em, new float3(150, 0, 0), 1f)), Is.Null, "a road's end");
        }

        [Test]
        public void ItsCommandsMakeTheBusyRoadTheMainRoad()
        {
            SetControl(RoadControl.AllWayStop);
            Traffic();
            Drive(60, 0, 25f); // 1,440 vehicles an hour of movement from each side
            JunctionAdvisor.Suggestion suggestion = JunctionAdvisor.For(Em, Middle);
            Assert.That(suggestion.Advice.State, Is.EqualTo(JunctionAdviceState.Suggested));
            Assert.That(suggestion.Advice.Change, Is.EqualTo(JunctionChange.PriorityRoad));
            Assert.That(suggestion.Advice.WaitAfter, Is.LessThan(suggestion.Advice.WaitNow));
            Assert.That(JunctionAdvisor.Cents(Em, Middle, suggestion, TerraformContext.Game, asState: false), Is.EqualTo(0), "signs only");
            foreach (ISimCommand command in JunctionAdvisor.Commands(Em, Middle, suggestion, asState: false)) command.Apply(Em, 0);
            LaneNetworkSystem.Rebuild(Em);
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(Em);
            NetJunction junction = lanes.Network.Junctions[System.Array.IndexOf(lanes.Nodes, Middle)];
            Assert.That(junction.Control, Is.EqualTo(RoadControl.Priority));
            for (int a = 0; a < 4; a++)
            {
                NetArm arm = lanes.Network.Arms[junction.ArmStart + a];
                Assert.That(arm.Rule, Is.EqualTo(math.abs(arm.Direction.x) > 0.5f ? ApproachRule.Major : ApproachRule.Yield));
            }
        }

        [Test]
        public void ARoundaboutIsLeftAlone()
        {
            Assert.That(RoadNetworkEditor.BuildRoundabout(Em, float3.zero, RoundaboutSize.SingleLane, TerraformContext.ScenarioEditor, out _, out _), Is.True);
            Traffic();
            float rc = RoundaboutDesign.Spec(RoundaboutSize.SingleLane).CentreRadius;
            Entity node = RoadNetworkEditor.FindNode(Em, new float3(rc, 0, 0), 1f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            Assert.That(JunctionAdvisor.For(Em, node), Is.Null);
        }

        [Test]
        public void AStreetRebuiltWithATurningLaneGetsItsPocket()
        {
            Entity east = RoadNetworkEditor.FindSegment(Em, new float3(75, 0, 0), RoadSpec.SnapRadius, out _);
            CrossSection wider = SegmentCrossSection.Read(Em, east).WithTurningLane();
            var command = new SetCrossSectionCommand(new float3(75, 0, 0), wider, TerraformContext.ScenarioEditor);
            command.Apply(Em, 0);
            Assert.That(command.Applied, Is.True, command.Reason);
            Traffic();
            var roads = new List<Entity>();
            JunctionAdviceInput input = JunctionAdvisor.Read(Em, Middle, roads);
            Assert.That(input.Approaches.Count(a => a.AcrossLane), Is.EqualTo(1));
            Assert.That(Away(roads[input.Approaches.FindIndex(a => a.AcrossLane)]).x, Is.GreaterThan(0.9f));
        }
    }
}
