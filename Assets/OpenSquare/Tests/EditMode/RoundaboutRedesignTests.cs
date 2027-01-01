using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A roundabout given another design where it stands (issue #737), and what the player set at its junctions then (#1653).</summary>
    public sealed class RoundaboutRedesignTests
    {
        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Roundabout Redesign Test World");
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            GameSetup.Current = m_Setup;
            MapSession.Close();
        }

        void Crossroads()
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150, 0, 0), new float3(150, 0, 0))), Is.GreaterThan(0));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -150), new float3(0, 0, 150))), Is.GreaterThan(0));
        }

        bool Build(float3 p, RoundaboutSize size, out RoundaboutPlan plan) =>
            RoadNetworkEditor.BuildRoundabout(Em, p, size, TerraformContext.ScenarioEditor, out plan, out _);

        List<(Entity entity, RoadSegment data, CrossSection section)> Segments()
        {
            using var query = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            return entities.ToArray().Select(e => (e, Em.GetComponentData<RoadSegment>(e), SegmentCrossSection.Read(Em, e))).ToList();
        }

        List<(Entity entity, RoadSegment data, CrossSection section)> Ring() => Segments().Where(s => RoundaboutDesign.IsRing(s.section)).ToList();

        int Nodes()
        {
            using var query = Em.CreateEntityQuery(typeof(RoadNode));
            return query.CalculateEntityCount();
        }

        /// <summary>One ring of this design round the middle, its four roads straight to it.</summary>
        void AssertRing(RoundaboutSize size)
        {
            float rc = RoundaboutDesign.Spec(size).CentreRadius;
            var ring = Ring();
            Assert.That(ring.Count, Is.EqualTo(4), "one ring, the old one gone");
            foreach (var (_, data, section) in ring)
            {
                Assert.That(RoundaboutDesign.TryDesignOf(section, out RoundaboutSize design), Is.True);
                Assert.That(design, Is.EqualTo(size));
                Assert.That(math.length(data.Curve.Position(0.5f).xz), Is.EqualTo(rc).Within(0.1f));
                Assert.That(Em.GetBuffer<NodeSegment>(data.Start).Length, Is.EqualTo(3), "each ring node joins one road");
            }

            var roads = Segments().Where(s => !RoundaboutDesign.IsRing(s.section)).ToList();
            Assert.That(roads.Count, Is.EqualTo(4));
            foreach (var (_, data, _) in roads)
            {
                float3 inner = math.lengthsq(data.Curve.A.xz) < math.lengthsq(data.Curve.D.xz) ? data.Curve.A : data.Curve.D;
                Assert.That(math.length(inner.xz), Is.EqualTo(rc).Within(0.1f));
                Assert.That(data.Length, Is.EqualTo(150f - rc).Within(0.5f), "as straight as it was");
            }

            Assert.That(Nodes(), Is.EqualTo(8), "no node of the old ring is left");
        }

        [Test]
        public void EveryDesignBecomesEveryOther([Values(RoundaboutSize.Compact, RoundaboutSize.SingleLane, RoundaboutSize.TwoLane, RoundaboutSize.Turbo, RoundaboutSize.Signalised)] RoundaboutSize from,
            [Values(RoundaboutSize.Compact, RoundaboutSize.SingleLane, RoundaboutSize.TwoLane, RoundaboutSize.Turbo, RoundaboutSize.Signalised)] RoundaboutSize to)
        {
            if (from == to) return;
            Crossroads();
            Assert.That(Build(float3.zero, from, out _), Is.True);
            Assert.That(Build(new float3(4, 0, -3), to, out RoundaboutPlan plan), Is.True, plan.Issue.ToString());
            Assert.That(plan.Replaces, Is.Not.Null);
            Assert.That(math.length(plan.Centre.xz), Is.LessThan(0.05f), "about its own centre, not the point clicked");
            AssertRing(to);
        }

        [Test]
        public void ARingTurnedRoundStaysWhereItIsAndKeepsItsSideWhenRedesigned()
        {
            // #1729: the other side is set on one of its segments.
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out _), Is.True);
            var before = Ring();
            Assert.That(before.Any(s => RoundaboutDesign.RunsBack(s.section)), Is.False);
            TrafficSides left = SegmentSides.OfMap;
            left.Road = TrafficSide.Left;
            Assert.That(RoadNetworkEditor.TurnRingsRound(Em, new[] { (before[2].entity, left) }), Is.EqualTo(4), "all of the ring");
            AssertRing(RoundaboutSize.SingleLane);
            var after = Ring();
            Assert.That(after.Select(s => s.entity), Is.EquivalentTo(before.Select(s => s.entity)));
            foreach (var (entity, data, section) in after)
            {
                Assert.That(RoundaboutDesign.RunsBack(section), Is.True);
                Assert.That(SegmentSides.Of(Em, entity).Road, Is.EqualTo(TrafficSide.Left));
                Assert.That(data.Curve.A, Is.EqualTo(before.Single(b => b.entity == entity).data.Curve.A));
            }

            Assert.That(RoadNetworkEditor.TurnRingsRound(Em, new[] { (before[0].entity, left) }), Is.Zero, "it keeps left already");
            Assert.That(RoadNetworkEditor.SetSides(Em, new[] { before[1].entity }, SegmentSides.OfMap), Is.EqualTo(4), "the brush turns it back");
            Assert.That(Ring().Any(s => RoundaboutDesign.RunsBack(s.section) || Em.HasComponent<SegmentSides>(s.entity)), Is.False);
            Assert.That(RoadNetworkEditor.SetSides(Em, new[] { before[1].entity }, left), Is.EqualTo(4));
            Assert.That(Build(float3.zero, RoundaboutSize.TwoLane, out _), Is.True);
            AssertRing(RoundaboutSize.TwoLane);
            foreach (var (entity, data, section) in Ring())
            {
                Assert.That(SegmentSides.Of(Em, entity).Road, Is.EqualTo(TrafficSide.Left));
                bool anticlockwise = data.Curve.A.x * data.Curve.D.z - data.Curve.A.z * data.Curve.D.x > 0f;
                Assert.That(anticlockwise, Is.EqualTo(RoundaboutDesign.RunsBack(section)), "clockwise, as traffic that keeps left goes round");
            }
        }

        [Test]
        public void ThereAndBackAgainLeavesTheRoadsAsTheyWere()
        {
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out _), Is.True);
            foreach (RoundaboutSize size in new[] { RoundaboutSize.Signalised, RoundaboutSize.Compact, RoundaboutSize.TwoLane, RoundaboutSize.SingleLane })
            {
                Assert.That(Build(float3.zero, size, out RoundaboutPlan plan), Is.True, plan.Issue.ToString());
            }

            AssertRing(RoundaboutSize.SingleLane);
        }

        [Test]
        public void DrivingOnTheLeftItStillGoesRoundClockwise()
        {
            var setup = new GameSetup();
            setup.TrafficSides.Road = TrafficSide.Left;
            GameSetup.Current = setup;
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.TwoLane, out _), Is.True);
            Assert.That(Build(float3.zero, RoundaboutSize.Compact, out _), Is.True);
            AssertRing(RoundaboutSize.Compact);
            foreach (var (_, data, _) in Ring())
            {
                float sweep = RoundaboutDesign.Sweep(RoundaboutDesign.AngleOf(float3.zero, data.Curve.A), RoundaboutDesign.AngleOf(float3.zero, data.Curve.D), false);
                Assert.That(sweep, Is.InRange(-math.PI * 0.51f, 0f));
            }
        }

        [Test]
        public void ItsStreetNameStays()
        {
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out _), Is.True);
            foreach (var (entity, _, _) in Ring()) StreetNameEditor.Set(Em, entity, "Marquis Circus");
            Assert.That(Build(float3.zero, RoundaboutSize.Turbo, out _), Is.True);
            foreach (var (entity, _, _) in Ring()) Assert.That(StreetNameEditor.Get(Em, entity), Is.EqualTo("Marquis Circus"));
        }

        [Test]
        public void TheSameDesignChangesNothing()
        {
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out _), Is.True);
            uint version = RoadNetworkEditor.GetVersion(Em);
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out RoundaboutPlan plan), Is.False);
            Assert.That(plan.Issue, Is.EqualTo(RoundaboutPlan.Problem.SameDesign));
            Assert.That(RoadNetworkEditor.GetVersion(Em), Is.EqualTo(version));
        }

        [Test]
        public void ABiggerRingThatDoesNotFitChangesNothing()
        {
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.Compact, out _), Is.True);
            float z = RoundaboutDesign.Spec(RoundaboutSize.TwoLane).OuterRadius + 2f;
            // Stands clear of the compact ring and of the roads, across the way of the bigger one.
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(18, 0, z - 6f), new float3(80, 0, z + 40f))), Is.GreaterThan(0));
            uint version = RoadNetworkEditor.GetVersion(Em);
            int segments = Segments().Count;
            Assert.That(Build(float3.zero, RoundaboutSize.TwoLane, out RoundaboutPlan plan), Is.False);
            Assert.That(plan.Issue, Is.Not.EqualTo(RoundaboutPlan.Problem.None));
            Assert.That(RoadNetworkEditor.GetVersion(Em), Is.EqualTo(version));
            Assert.That(Segments().Count, Is.EqualTo(segments));
        }

        /// <summary>A two-lane ring with one road that meets it at 60 degrees: carried on as it runs it would pass a compact ring by.</summary>
        float3 SlantingRoad()
        {
            Assert.That(Build(float3.zero, RoundaboutSize.TwoLane, out _), Is.True);
            float rc = RoundaboutDesign.Spec(RoundaboutSize.TwoLane).CentreRadius;
            var far = new float3(rc + 35f, 0, 60f);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(far, new float3(rc, 0, 0))), Is.GreaterThan(0));
            return far;
        }

        [Test]
        public void ARoadThatWouldPassTheSmallerRingByIsBentToIt()
        {
            float3 far = SlantingRoad();
            Assert.That(Build(float3.zero, RoundaboutSize.Compact, out RoundaboutPlan plan), Is.True, plan.Issue.ToString());
            float rc = RoundaboutDesign.Spec(RoundaboutSize.Compact).CentreRadius;
            var roads = Segments().Where(s => !RoundaboutDesign.IsRing(s.section)).ToList();
            Assert.That(roads.Count, Is.EqualTo(1));
            Bezier3 curve = roads[0].data.Curve;
            float3 outer = math.lengthsq(curve.A.xz) > math.lengthsq(curve.D.xz) ? curve.A : curve.D;
            float3 inner = math.lengthsq(curve.A.xz) > math.lengthsq(curve.D.xz) ? curve.D : curve.A;
            Assert.That(math.distance(outer.xz, far.xz), Is.LessThan(0.1f), "its far end stays");
            Assert.That(math.length(inner.xz), Is.EqualTo(rc).Within(0.1f));
        }

        [Test]
        public void ARingWithAPieceMissingIsBuiltWholeAgain()
        {
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out _), Is.True);
            Assert.That(RoadNetworkEditor.Bulldoze(Em, Ring()[0].data.Curve.Position(0.5f), 2f), Is.True);
            Assert.That(Ring().Count, Is.EqualTo(3));
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out RoundaboutPlan plan), Is.True, plan.Issue.ToString());
            AssertRing(RoundaboutSize.SingleLane);
        }

        [Test]
        public void ThePageRedesignsItFromANodeOfTheRing()
        {
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out _), Is.True);
            float rc = RoundaboutDesign.Spec(RoundaboutSize.SingleLane).CentreRadius;
            var command = new SetJunctionRoundaboutCommand(new float3(rc, 0, 0), RoundaboutSize.Signalised, TerraformContext.ScenarioEditor);
            Assert.That(CommandPermissions.For(command, Em), Is.EqualTo(Permissions.RoadsTraffic));
            command.Apply(Em, 0);
            Assert.That(command.Built, Is.True, command.Reason);
            AssertRing(RoundaboutSize.Signalised);
        }

        [Test]
        public void TheNewRingIsPaidAndTheOldOneSettled()
        {
            Crossroads();
            double before = GameSession.RoadSpent, ground = GameSession.TerraformSpent;
            try
            {
                new BuildRoundaboutCommand(float3.zero, RoundaboutSize.Compact, TerraformContext.Game).Apply(Em, 0);
                double first = GameSession.RoadSpent;
                RoundaboutPlan plan = RoadNetworkEditor.PlanRoundabout(Em, float3.zero, RoundaboutSize.TwoLane);
                var command = new BuildRoundaboutCommand(float3.zero, RoundaboutSize.TwoLane, TerraformContext.Game);
                command.Apply(Em, 0);
                Assert.That(command.Built, Is.True, command.Reason);
                Assert.That(command.OldRingCents, Is.EqualTo(plan.OldRingCents));
                Assert.That(command.OldRingCents, Is.Not.EqualTo(0));
                Assert.That(command.CostCents, Is.GreaterThan(0));
                Assert.That(GameSession.RoadSpent - first, Is.EqualTo((command.CostCents - command.OldRingCents) / 100.0).Within(0.02));
            }
            finally
            {
                GameSession.RoadSpent = before;
                GameSession.TerraformSpent = ground;
            }
        }

        [Test]
        public void ARingTheGameDidNotBuildIsNoRing()
        {
            Crossroads();
            Assert.That(RoadNetworkEditor.RingAt(Em, float3.zero), Is.Null);
            Assert.That(Build(float3.zero, RoundaboutSize.TwoLane, out _), Is.True);
            RoadNetworkEditor.StandingRing ring = RoadNetworkEditor.RingAt(Em, new float3(5, 0, 5));
            Assert.That(ring, Is.Not.Null);
            Assert.That(ring.Whole, Is.True);
            Assert.That(ring.Size, Is.EqualTo(RoundaboutSize.TwoLane));
            Assert.That(ring.Segments.Count, Is.EqualTo(4));
            Assert.That(RoadNetworkEditor.RingAt(Em, new float3(60, 0, 60)), Is.Null, "outside it");
        }

        // ---- what the player set at its junctions (#1653) ---------------------------------------------------------

        /// <summary>The ring's junction where a road from <paramref name="way"/> joins it, with that road and the ring's into it and out of it.</summary>
        (Entity node, Entity road, Entity into, Entity outOf) Entry(float3 way, RoundaboutSize size)
        {
            Entity node = RoadNetworkEditor.FindNode(Em, way * RoundaboutDesign.Spec(size).CentreRadius, 0.5f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            Entity road = Entity.Null, into = Entity.Null, outOf = Entity.Null;
            foreach (NodeSegment s in Em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (!RoundaboutDesign.IsRing(SegmentCrossSection.Read(Em, s.Segment))) road = s.Segment;
                else if (Em.GetComponentData<RoadSegment>(s.Segment).End == node) into = s.Segment;
                else outOf = s.Segment;
            }

            Assert.That(new[] { road, into, outOf }, Has.None.EqualTo(Entity.Null));
            return (node, road, into, outOf);
        }

        /// <summary>The ring's lanes for vehicles, by index in its cross-section, the outermost first (traffic on the right).</summary>
        List<int> RingLanes(Entity segment)
        {
            CrossSection section = SegmentCrossSection.Read(Em, segment);
            return Enumerable.Range(0, section.Lanes.Count).Where(i => section.Lanes[i].Type == LaneType.Driving).Reverse().ToList();
        }

        /// <summary>No setting anywhere names a road that does not meet its junction.</summary>
        void AssertNothingStale()
        {
            using var query = Em.CreateEntityQuery(typeof(RoadNode));
            using NativeArray<Entity> nodes = query.ToEntityArray(Allocator.Temp);
            foreach (Entity node in nodes)
            {
                var named = new List<Entity>();
                if (Em.HasBuffer<JunctionArmSetting>(node))
                {
                    foreach (JunctionArmSetting a in Em.GetBuffer<JunctionArmSetting>(node, isReadOnly: true)) named.Add(a.Segment);
                }

                if (Em.HasBuffer<JunctionLaneRule>(node))
                {
                    foreach (JunctionLaneRule r in Em.GetBuffer<JunctionLaneRule>(node, isReadOnly: true)) named.AddRange(new[] { r.FromSegment, r.ToSegment });
                }

                if (Em.HasBuffer<JunctionStageMovement>(node))
                {
                    foreach (JunctionStageMovement m in Em.GetBuffer<JunctionStageMovement>(node, isReadOnly: true)) named.AddRange(new[] { m.From, m.To });
                }

                var there = new List<Entity>();
                foreach (NodeSegment s in Em.GetBuffer<NodeSegment>(node, isReadOnly: true)) there.Add(s.Segment);
                foreach (Entity e in named) Assert.That(there, Does.Contain(e));
            }
        }

        /// <summary>Settings of every kind at an entry; <paramref name="lane"/> is the road's lane coming in at the ring.</summary>
        void SetEntry(float3 way, RoundaboutSize size, byte lane)
        {
            (Entity node, Entity road, Entity into, Entity outOf) = Entry(way, size);
            JunctionSettings lights = JunctionSettings.Of(IntersectionControl.Signal);
            lights.GreenMs = 30_000;
            Assert.That(JunctionEditor.Set(Em, node, lights), Is.True);
            Assert.That(JunctionEditor.SetArm(Em, node, road, new ArmSettings { OverrideRule = true, Rule = ApproachRule.Stop, Crossing = CrossingRule.Marked, StopBack = 5 }), Is.True);
            Assert.That(JunctionEditor.SetArm(Em, node, into, new ArmSettings { Crossing = CrossingRule.None }), Is.True);
            Assert.That(LaneConnectionEditor.SetRules(Em, node, new[]
            {
                new JunctionLaneRule { FromSegment = road, FromLane = lane, ToSegment = outOf, ToLane = (byte)RingLanes(outOf)[0], Kind = LaneRuleKind.Connect },
                new JunctionLaneRule
                {
                    FromSegment = into, FromLane = JunctionLaneRule.AnyLane, ToSegment = road, ToLane = JunctionLaneRule.AnyLane, Kind = LaneRuleKind.Disconnect, Vehicles = VehicleMask.Lorry,
                },
            }), Is.True);
            Assert.That(JunctionEditor.SetStages(Em, node, new[] { new JunctionSignalStage { GreenMs = 20_000 }, new JunctionSignalStage { GreenMs = 10_000 } }, new[]
            {
                new JunctionStageMovement { Stage = 0, From = into, To = outOf },
                new JunctionStageMovement { Stage = 1, From = road, To = outOf },
                new JunctionStageMovement { Stage = 1, From = into, To = into, Crossing = true },
            }), Is.True);
        }

        void AssertEntry(float3 way, RoundaboutSize size, byte lane)
        {
            (Entity node, Entity road, Entity into, Entity outOf) = Entry(way, size);
            Assert.That(JunctionEditor.Get(Em, node).Control, Is.EqualTo(IntersectionControl.Signal));
            Assert.That(JunctionEditor.Get(Em, node).GreenMs, Is.EqualTo(30_000));
            Assert.That(JunctionEditor.GetArm(Em, node, road), Is.EqualTo(new ArmSettings { OverrideRule = true, Rule = ApproachRule.Stop, Crossing = CrossingRule.Marked, StopBack = 5 }));
            Assert.That(JunctionEditor.GetArm(Em, node, into).Crossing, Is.EqualTo(CrossingRule.None));
            var rules = new List<JunctionLaneRule>();
            LaneConnectionEditor.GetRules(Em, node, rules);
            Assert.That(rules.Count, Is.EqualTo(2));
            Assert.That((rules[0].FromSegment, rules[0].FromLane, rules[0].ToSegment, (int)rules[0].ToLane), Is.EqualTo((road, lane, outOf, RingLanes(outOf)[0])));
            Assert.That((rules[1].FromSegment, rules[1].ToSegment, rules[1].Vehicles), Is.EqualTo((into, road, VehicleMask.Lorry)));
            var stages = new List<JunctionSignalStage>();
            var movements = new List<JunctionStageMovement>();
            JunctionEditor.GetStages(Em, node, stages, movements);
            Assert.That(stages.ConvertAll(s => s.GreenMs), Is.EqualTo(new[] { 20_000, 10_000 }));
            Assert.That(movements.ConvertAll(m => ((int)m.Stage, m.From, m.To, m.Crossing)), Is.EqualTo(new[] { (0, into, outOf, false), (1, road, outOf, false), (1, into, into, true) }));
        }

        [Test]
        public void WhatWasSetAtItsEntriesStaysThroughEveryDesign()
        {
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out _), Is.True);
            // The west road runs towards the ring and the east one away from it: lane 2 comes in from the west, lane 1 from the east.
            float3 west = new float3(-1, 0, 0), east = new float3(1, 0, 0);
            SetEntry(west, RoundaboutSize.SingleLane, 2);
            SetEntry(east, RoundaboutSize.SingleLane, 1);
            foreach (RoundaboutSize size in new[] { RoundaboutSize.Signalised, RoundaboutSize.Compact, RoundaboutSize.TwoLane, RoundaboutSize.Turbo, RoundaboutSize.SingleLane })
            {
                Assert.That(Build(float3.zero, size, out RoundaboutPlan plan), Is.True, plan.Issue.ToString());
                Assert.That(plan.SettingsDropped, Is.False, size.ToString());
                AssertEntry(west, size, 2);
                AssertEntry(east, size, 1);
                AssertNothingStale();
                Entity north = Entry(new float3(0, 0, 1), size).node;
                Assert.That(JunctionEditor.Get(Em, north).IsAuto && !Em.HasBuffer<JunctionArmSetting>(north) && !LaneConnectionEditor.HasRules(Em, north), Is.True, "nothing was set there");
            }
        }

        [Test]
        public void ALaneTheNewRingHasNotIsDroppedAndThePlayerIsTold()
        {
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.TwoLane, out _), Is.True);
            float3 east = new float3(1, 0, 0);
            (Entity node, Entity road, _, Entity outOf) = Entry(east, RoundaboutSize.TwoLane);
            Assert.That(LaneConnectionEditor.SetRules(Em, node, new[]
            {
                new JunctionLaneRule { FromSegment = road, FromLane = 1, ToSegment = outOf, ToLane = (byte)RingLanes(outOf)[1], Kind = LaneRuleKind.Connect },
            }), Is.True);
            Assert.That(JunctionEditor.SetArm(Em, node, road, new ArmSettings { Crossing = CrossingRule.Marked }), Is.True);

            List<Notification> told = Redesign(RoundaboutSize.Compact, out BuildRoundaboutCommand command);
            Assert.That(command.Plan.SettingsDropped, Is.True);
            Assert.That(told.Count, Is.EqualTo(1));
            Assert.That(math.distance(told[0].Location.xz, float2.zero), Is.LessThan(0.1f));
            (node, road, _, _) = Entry(east, RoundaboutSize.Compact);
            Assert.That(LaneConnectionEditor.HasRules(Em, node), Is.False, "it has one lane, and this was for the inner one");
            Assert.That(JunctionEditor.GetArm(Em, node, road).Crossing, Is.EqualTo(CrossingRule.Marked), "the rest stays");
            AssertNothingStale();
        }

        [Test]
        public void WhatWasSetWhereNoRoadJoinsIsDroppedAndThePlayerIsTold()
        {
            // No road from the south: the ring only bends there.
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150, 0, 0), new float3(150, 0, 0))), Is.GreaterThan(0));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(float3.zero, new float3(0, 0, 150))), Is.GreaterThan(0));
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out _), Is.True);
            Entity bend = RoadNetworkEditor.FindNode(Em, new float3(0, 0, -RoundaboutDesign.Spec(RoundaboutSize.SingleLane).CentreRadius), 0.5f);
            Assert.That(Em.GetBuffer<NodeSegment>(bend).Length, Is.EqualTo(2));
            Assert.That(JunctionEditor.SetArm(Em, bend, Em.GetBuffer<NodeSegment>(bend)[0].Segment, new ArmSettings { Crossing = CrossingRule.Marked }), Is.True);

            Assert.That(Redesign(RoundaboutSize.TwoLane, out BuildRoundaboutCommand command).Count, Is.EqualTo(1));
            Assert.That(command.Plan.SettingsDropped, Is.True);
            AssertNothingStale();
        }

        [Test]
        public void NobodyIsToldWhenNothingIsDropped()
        {
            Crossroads();
            Assert.That(Build(float3.zero, RoundaboutSize.SingleLane, out _), Is.True);
            Assert.That(Redesign(RoundaboutSize.TwoLane, out _), Is.Empty, "nothing was set");
            SetEntry(new float3(1, 0, 0), RoundaboutSize.TwoLane, 1);
            Assert.That(Redesign(RoundaboutSize.Compact, out _), Is.Empty, "all of it stays");
            AssertEntry(new float3(1, 0, 0), RoundaboutSize.Compact, 1);
        }

        /// <summary>Redesigns the ring with the command, and what the player was told.</summary>
        List<Notification> Redesign(RoundaboutSize size, out BuildRoundaboutCommand command)
        {
            var told = new List<Notification>();
            void Hear(Notification n) => told.Add(n);
            NotificationFeed.Posted += Hear;
            try
            {
                command = new BuildRoundaboutCommand(float3.zero, size, TerraformContext.ScenarioEditor);
                command.Apply(Em, 0);
            }
            finally
            {
                NotificationFeed.Posted -= Hear;
            }

            Assert.That(command.Built, Is.True, command.Reason);
            return told;
        }
    }
}
