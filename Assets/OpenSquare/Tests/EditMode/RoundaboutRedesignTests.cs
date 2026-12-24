using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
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
    /// <summary>A roundabout given another design where it stands (issue #737).</summary>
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
    }
}
