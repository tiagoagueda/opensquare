using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The junctions at a road's far ends keep what the player set there when the road is split in between (#1626).</summary>
    public sealed class JunctionSplitSettingsTests
    {
        World m_World;
        GameSetup m_Setup;
        double m_Roads, m_State, m_Ground;
        EntityManager Em => m_World.EntityManager;

        static readonly float3 West = new float3(-100, 0, 0), East = new float3(100, 0, 0);

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Junction Split Settings Test World");
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_Roads = GameSession.RoadSpent;
            m_State = GameSession.StateRoadSpent;
            m_Ground = GameSession.TerraformSpent;
        }

        [TearDown]
        public void TearDown()
        {
            GameSession.RoadSpent = m_Roads;
            GameSession.StateRoadSpent = m_State;
            GameSession.TerraformSpent = m_Ground;
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        void Road(Bezier3 curve) => Assert.That(RoadNetworkEditor.BuildRoad(Em, curve), Is.GreaterThan(0));

        void Road(float3 a, float3 b) => Road(Bezier3.Line(a, b));

        Entity NodeAt(float3 p)
        {
            Entity node = RoadNetworkEditor.FindNode(Em, p, 2f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            return node;
        }

        /// <summary>A street 400 m long with a side street at each of two junctions, 200 m apart: the street between them is the one split.</summary>
        void Street()
        {
            Road(new float3(-200, 0, 0), new float3(200, 0, 0));
            Road(West, new float3(-100, 0, 100));
            Road(East, new float3(100, 0, 100));
            Assert.That(Em.GetBuffer<NodeSegment>(NodeAt(West)).Length, Is.EqualTo(3));
            Assert.That(Em.GetBuffer<NodeSegment>(NodeAt(East)).Length, Is.EqualTo(3));
        }

        /// <summary>Every kind of setting for the road between the junctions, at the junction at <paramref name="at"/>.</summary>
        void SetEverything(float3 at)
        {
            Entity node = NodeAt(at);
            Entity road = JunctionEditor.ArmTowards(Em, node, float3.zero);
            Entity outer = JunctionEditor.ArmTowards(Em, node, at * 2f);
            Entity side = JunctionEditor.ArmTowards(Em, node, at + new float3(0, 0, 100));
            Assert.That(new[] { road, outer, side }.Distinct().Count(), Is.EqualTo(3));

            Assert.That(JunctionEditor.Set(Em, node, JunctionSettings.Of(OpenSquare.Core.Roads.Lanes.IntersectionControl.Signal)), Is.True);
            Assert.That(JunctionEditor.SetArm(Em, node, road, new ArmSettings
            {
                OverrideRule = true, Rule = ApproachRule.Stop, Crossing = CrossingRule.Marked, TurnOnRed = TurnOnRedSign.Allowed, StopBack = 6,
            }), Is.True);
            Assert.That(JunctionEditor.SetArm(Em, node, side, new ArmSettings { Crossing = CrossingRule.None }), Is.True);

            // A local street's lanes: 1 runs back and 2 forward, so 2 comes in at the east junction and 1 at the west one.
            byte into = (byte)(at.x > 0f ? 2 : 1), away = (byte)(3 - into);
            Assert.That(LaneConnectionEditor.SetRules(Em, node, new[]
            {
                new JunctionLaneRule { FromSegment = road, FromLane = into, ToSegment = outer, ToLane = into, Kind = LaneRuleKind.Connect },
                new JunctionLaneRule { FromSegment = outer, FromLane = away, ToSegment = road, ToLane = away, Kind = LaneRuleKind.Connect },
                new JunctionLaneRule { FromSegment = road, FromLane = JunctionLaneRule.AnyLane, ToSegment = side, ToLane = JunctionLaneRule.AnyLane, Kind = LaneRuleKind.Disconnect },
                new JunctionLaneRule
                {
                    FromSegment = side, FromLane = JunctionLaneRule.AnyLane, ToSegment = road, ToLane = JunctionLaneRule.AnyLane, Kind = LaneRuleKind.Disconnect,
                    Vehicles = VehicleMask.Lorry,
                },
            }), Is.True);
            Assert.That(JunctionEditor.SetStages(Em, node, new[] { new JunctionSignalStage { GreenMs = 20_000 }, new JunctionSignalStage { GreenMs = 15_000 } }, new[]
            {
                new JunctionStageMovement { Stage = 0, From = road, To = outer },
                new JunctionStageMovement { Stage = 0, From = outer, To = road, Yield = true },
                new JunctionStageMovement { Stage = 1, From = side, To = road, Traffic = StageTraffic.Others },
                new JunctionStageMovement { Stage = 1, From = road, To = road, Crossing = true },
            }), Is.True);
        }

        /// <summary>Everything set at a junction, its roads named by the way they leave it; "gone" for a road that no longer meets it.</summary>
        List<string> Settings(float3 at)
        {
            Entity node = NodeAt(at);
            var names = new Dictionary<Entity, string>();
            foreach (NodeSegment s in Em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                RoadSegment data = Em.GetComponentData<RoadSegment>(s.Segment);
                float3 way = data.Start == node ? data.Curve.Position(0.05f) - data.Curve.A : data.Curve.Position(0.95f) - data.Curve.D;
                names[s.Segment] = way.z > math.abs(way.x) ? "north" : way.x > 0f ? "east" : "west";
            }

            Assert.That(names.Values.Distinct().Count(), Is.EqualTo(3));
            string Name(Entity e) => names.TryGetValue(e, out string name) ? name : "gone";
            var said = new List<string>();
            foreach (JunctionArmSetting a in Em.GetBuffer<JunctionArmSetting>(node, isReadOnly: true)) said.Add($"{Name(a.Segment)}: {a.Arm}");
            foreach (JunctionLaneRule r in Em.GetBuffer<JunctionLaneRule>(node, isReadOnly: true))
            {
                said.Add($"{r.Kind} {Name(r.FromSegment)} {r.FromLane} to {Name(r.ToSegment)} {r.ToLane}, {r.Vehicles}");
            }

            foreach (JunctionStageMovement m in Em.GetBuffer<JunctionStageMovement>(node, isReadOnly: true))
            {
                said.Add($"stage {m.Stage}: {Name(m.From)} to {Name(m.To)}, {m.Crossing} {m.Yield} {m.Traffic}");
            }

            Assert.That(said.Count, Is.EqualTo(2 + 4 + 4));
            return said;
        }

        /// <summary>Sets both junctions up, splits the road between them, and checks that both still say the same.</summary>
        void KeepsAll(Action split, int pieces)
        {
            Street();
            SetEverything(West);
            SetEverything(East);
            List<string> west = Settings(West), east = Settings(East);
            Assert.That(west.Concat(east).Any(s => s.Contains("gone")), Is.False);
            Entity road = JunctionEditor.ArmTowards(Em, NodeAt(West), float3.zero);

            split();

            Assert.That(Em.Exists(road), Is.False, "the road was split");
            Assert.That(PiecesBetween(), Is.EqualTo(pieces));
            Assert.That(Settings(West), Is.EqualTo(west));
            Assert.That(Settings(East), Is.EqualTo(east));
        }

        /// <summary>Pieces of the street between the two junctions: along z = 0, within 100 m of the middle.</summary>
        int PiecesBetween()
        {
            using EntityQuery query = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<RoadSegment> all = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            int count = 0;
            foreach (RoadSegment s in all)
            {
                if (math.abs(s.Curve.A.z) < 0.1f && math.abs(s.Curve.D.z) < 0.1f && math.abs(s.Curve.Position(0.5f).z) < 0.1f && math.abs(s.Curve.Position(0.5f).x) < 100f) count++;
            }

            return count;
        }

        [Test]
        public void ARoadJoiningKeepsBothEnds() => KeepsAll(() => Road(float3.zero, new float3(0, 0, -100)), 2);

        [Test]
        public void ARoadCrossingKeepsBothEnds() => KeepsAll(() => Road(new float3(0, 0, -100), new float3(0, 0, 100)), 2);

        [Test]
        public void ARoadCrossingTwiceKeepsBothEnds() => KeepsAll(() => Road(Bezier3.FromQuadratic(
            new float3(-60, 0, -50), new float3(0, 0, 150), new float3(60, 0, -50))), 3);

        [Test]
        public void ARoadDrawnFromTheStreetBackToItKeepsBothEnds() => KeepsAll(() => Road(new Bezier3(
            new float3(-50, 0, 0), new float3(-50, 0, -60), new float3(50, 0, -60), new float3(50, 0, 0))), 3);

        [Test]
        public void ANodeForACrossingKeepsBothEnds() => KeepsAll(() => RoadNetworkEditor.NodeAt(Em, new float3(20, 0, 0), 5f), 2);

        [Test]
        public void ARoundaboutKeepsBothEnds() => KeepsAll(() => Assert.That(
            RoadNetworkEditor.BuildRoundabout(Em, float3.zero, RoundaboutSize.SingleLane, TerraformContext.ScenarioEditor, out RoundaboutPlan plan, out _), Is.True,
            plan?.Issue.ToString()), 2);

        [Test]
        public void ARingRedesignedKeepsBothFarEnds() => KeepsAll(() =>
        {
            // The first ring cuts the street; the bigger one cuts its pieces back, the smaller one carries them on (#737).
            foreach (RoundaboutSize size in new[] { RoundaboutSize.SingleLane, RoundaboutSize.TwoLane, RoundaboutSize.Compact })
            {
                Assert.That(RoadNetworkEditor.BuildRoundabout(Em, float3.zero, size, TerraformContext.ScenarioEditor, out RoundaboutPlan plan, out _), Is.True,
                    plan?.Issue.ToString());
            }
        }, 2);

        [Test]
        public void TheLaneNetworkStillHasTheBan()
        {
            Street();
            Entity node = NodeAt(West);
            Entity road = JunctionEditor.ArmTowards(Em, node, float3.zero), side = JunctionEditor.ArmTowards(Em, node, new float3(-100, 0, 100));
            Assert.That(LaneConnectionEditor.SetTurnBan(Em, node, road, side, VehicleMask.None, true, out LaneConnectionProblem problem), Is.True, problem.ToString());
            Road(float3.zero, new float3(0, 0, -100));
            Entity piece = JunctionEditor.ArmTowards(Em, node, float3.zero);
            Assert.That(piece, Is.Not.EqualTo(road));
            Assert.That(LaneConnectionEditor.TurnMovements(Em, node).Any(m => m.From == piece && m.To == side && m.BannedFor == TurnBans.Everyone), Is.True);

            LaneNetworkSingleton lanes = LaneNetworkSystem.Rebuild(Em);
            int n = Array.IndexOf(lanes.Nodes, node), from = Array.IndexOf(lanes.Segments, piece), to = Array.IndexOf(lanes.Segments, side);
            NetJunction junction = lanes.Network.Junctions[n];
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
            {
                NetTurn turn = lanes.Network.Turns[t];
                if (turn.Type.IsPedestrian()) continue;
                Assert.That(lanes.Network.Lanes[turn.From].Segment == from && lanes.Network.Lanes[turn.To].Segment == to, Is.False, "the banned turn is not there");
            }
        }

        [Test]
        public void UndoingTheRoadThatSplitItKeepsBothEnds()
        {
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            KeepsAll(() =>
            {
                // Built a minute after the street, so the undo takes this road only.
                SimClock now = Em.GetComponentData<SimClock>(clock);
                now.CalendarMs += 60_000;
                Em.SetComponentData(clock, now);
                var build = new BuildRoadCommand(Bezier3.Line(new float3(0, 0, -100), new float3(0, 0, 100)), TerraformContext.Game, RoadPresets.Get(RoadPresets.LocalStreet));
                build.Apply(Em, 0);
                Assert.That(build.SegmentsCreated, Is.EqualTo(2), build.Reason);
                UndoBuildCommand undo = UndoBuildCommand.ForRoads(UndoKind.Road, now.CalendarMs, 100, build.UndoPoints);
                undo.Apply(Em, 101);
                Assert.That(undo.Undone, Is.EqualTo(2), undo.Reason);
            }, 2);

            // Drawn again, it meets the node the first one left.
            List<string> west = Settings(West), east = Settings(East);
            Road(new float3(0, 0, -100), new float3(0, 0, 100));
            Assert.That(Settings(West), Is.EqualTo(west));
            Assert.That(Settings(East), Is.EqualTo(east));
        }

        [Test]
        public void ALoopsSettingsGoToTheEndTheyAreAbout()
        {
            // A street into the junction, and a loop that leaves it eastwards and comes back from the north. The road tool draws
            // no such loop in one piece, so an ordinary road is bent round to its own start.
            Road(new float3(-100, 0, 0), float3.zero);
            Road(new float3(0, 0, 0), new float3(100, 0, 0));
            Entity node = NodeAt(float3.zero), far = NodeAt(new float3(100, 0, 0));
            Entity loop = JunctionEditor.ArmTowards(Em, node, new float3(100, 0, 0)), street = JunctionEditor.ArmTowards(Em, node, new float3(-100, 0, 0));
            RoadSegment data = Em.GetComponentData<RoadSegment>(loop);
            Assert.That(data.Start, Is.EqualTo(node));
            data.End = node;
            data.Curve = new Bezier3(float3.zero, new float3(200, 0, 0), new float3(0, 0, 200), float3.zero);
            data.Length = data.Curve.Length();
            Em.SetComponentData(loop, data);
            Em.GetBuffer<NodeSegment>(node).Add(new NodeSegment { Segment = loop });
            Em.DestroyEntity(far);

            // Straight into the node's buffers: the editor would shape a junction out of the bent road first.
            Em.AddBuffer<JunctionArmSetting>(node).Add(new JunctionArmSetting { Segment = loop, Arm = new ArmSettings { StopBack = 4 } });
            DynamicBuffer<JunctionLaneRule> set = Em.AddBuffer<JunctionLaneRule>(node);
            set.Add(new JunctionLaneRule { FromSegment = loop, FromLane = 2, ToSegment = street, ToLane = 1, Kind = LaneRuleKind.Connect });
            set.Add(new JunctionLaneRule { FromSegment = loop, FromLane = 1, ToSegment = street, ToLane = 1, Kind = LaneRuleKind.Connect });

            Entity middle = RoadNetworkEditor.NodeAt(Em, data.Curve.Position(0.5f), 2f);
            Assert.That(middle, Is.Not.EqualTo(Entity.Null));
            Assert.That(middle, Is.Not.EqualTo(node));
            Assert.That(Em.Exists(loop), Is.False);
            Entity starts = Entity.Null, ends = Entity.Null;
            foreach (NodeSegment s in Em.GetBuffer<NodeSegment>(middle, isReadOnly: true))
            {
                if (Em.GetComponentData<RoadSegment>(s.Segment).Start == node) starts = s.Segment;
                else ends = s.Segment;
            }

            Assert.That(starts, Is.Not.EqualTo(Entity.Null));
            Assert.That(ends, Is.Not.EqualTo(Entity.Null));
            Assert.That(JunctionEditor.GetArm(Em, node, starts).StopBack, Is.EqualTo(4));
            Assert.That(JunctionEditor.GetArm(Em, node, ends).StopBack, Is.EqualTo(4));
            var rules = new List<JunctionLaneRule>();
            LaneConnectionEditor.GetRules(Em, node, rules);
            Assert.That(rules.Count, Is.EqualTo(2));
            Assert.That(rules[0].FromSegment, Is.EqualTo(ends), "the lane running with the road comes in at its end");
            Assert.That(rules[1].FromSegment, Is.EqualTo(starts), "the lane running back comes in at its start");
        }
    }
}
