using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Roundabouts, slip roads and railway crossovers built in tunnels (#1679): on flat ground 100 m up, rock from the
    /// surface down unless a test says otherwise, tunnels 50 m deep.
    /// </summary>
    public class UndergroundRoundaboutTests
    {
        sealed class Ground : IGroundModel
        {
            public DigClass Class = DigClass.HardRock;
            public DigClass DigClassAt(float x, float z, float depth) => Class;
            public float WaterTableDepth(float x, float z) => 100f;
        }

        const float Surface = 100f, Depth = 50f;

        World m_World;
        GameSetup m_Setup;
        Ground m_Ground;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Underground Roundabout Test World");
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 8f), new FlatHeightSource(Surface)), "Flat");
            GroundModel.Current = m_Ground = new Ground();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            GroundModel.Current = null;
            GameSetup.Current = m_Setup;
            RoadEngineering.Reset();
            m_World.Dispose();
        }

        void Tunnel(float3 a, float3 b, CrossSection section = null, float depth = Depth)
        {
            var shape = new RoadShape(Core.Roads.Bridges.BridgeStyle.Auto, -depth, -depth);
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(a, b), section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor,
                out _, out _, shape: shape);
            Assert.That(built, Is.GreaterThan(0), $"{RoadNetworkEditor.LastRefusal} {RoadNetworkEditor.LastRefusalDetail}");
        }

        void Crossing()
        {
            Tunnel(new float3(-400f, 0f, 0f), new float3(400f, 0f, 0f));
            Tunnel(new float3(0f, 0f, -400f), new float3(0f, 0f, 400f));
        }

        BuildRoundaboutCommand Ring(float3 p, RoundaboutSize size, float depth = 0f, TerraformContext context = TerraformContext.ScenarioEditor)
        {
            var command = new BuildRoundaboutCommand(p, size, context, depth);
            command.Apply(Em, 0);
            return command;
        }

        List<Entity> Rings()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return all.ToArray().Where(e => RoundaboutDesign.IsRing(SegmentCrossSection.Read(Em, e))).ToList();
        }

        int Segments()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            return q.CalculateEntityCount();
        }

        static bool IsRingChamber(UndergroundVolume v) =>
            v.Kind == UndergroundKind.Tunnel && TunnelJunctions.IsChamber(v.Owner.Detail, out _) && TunnelJunctions.IsRing(v.Owner.Detail);

        [Test]
        public void ATunnelJoinedInItsMiddleStaysAtItsDepth()
        {
            Crossing();
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<RoadSegment> all = q.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            Assert.That(all.Length, Is.EqualTo(4));
            foreach (RoadSegment s in all)
            {
                for (int k = 0; k <= 10; k++) Assert.That(s.Curve.Position(k / 10f).y, Is.EqualTo(Surface - Depth).Within(0.01f));
            }
        }

        [Test]
        public void WhereTunnelsCrossTheRingLiesAtTheirLevelInACavern()
        {
            Crossing();
            BuildRoundaboutCommand built = Ring(float3.zero, RoundaboutSize.SingleLane);
            Assert.That(built.Built, Is.True, built.Reason);
            Assert.That(built.Plan.Below, Is.True);
            Assert.That(built.Plan.Cavern.Chamber.Kind, Is.EqualTo(ChamberKind.Cavern));
            List<Entity> ring = Rings();
            Assert.That(ring.Count, Is.EqualTo(4));
            foreach (Entity e in ring)
            {
                RoadSegment s = Em.GetComponentData<RoadSegment>(e);
                Assert.That(s.Curve.A.y, Is.EqualTo(Surface - Depth).Within(0.5f), "level, at the tunnels' depth");
                Assert.That(UndergroundTunnels.IsRingBelow(Em, e), Is.True);
                Assert.That(SegmentCrossSection.Read(Em, e).Class, Is.Not.EqualTo(RoadClass.Motorway));
            }

            // The ground above is as it was.
            Assert.That(MapSession.Current.HeightAt(float2.zero), Is.EqualTo(Surface).Within(0.01f));
        }

        [Test]
        public void ItsPowerUpkeepAndEquipmentAreSharedOverTheRing()
        {
            Crossing();
            BuildRoundaboutCommand built = Ring(float3.zero, RoundaboutSize.SingleLane);
            Assert.That(built.Built, Is.True, built.Reason);
            long upkeep = 0, equipment = 0;
            float load = 0f;
            foreach (Entity e in Rings())
            {
                RoadTunnel t = Em.GetComponentData<RoadTunnel>(e);
                upkeep += t.UpkeepPerYearCents;
                equipment += t.EquipmentCents;
                load += t.LoadKw;
                Assert.That(t.Method, Is.EqualTo(DigMethod.DrillAndBlast));
            }

            RingCavern cavern = built.Plan.Cavern;
            Assert.That(upkeep, Is.EqualTo(cavern.UpkeepPerYearCents).Within(8));
            Assert.That(equipment, Is.EqualTo(cavern.Price.EquipmentCents).Within(8));
            Assert.That(load, Is.EqualTo(cavern.LoadKw).Within(0.1f));
            Assert.That(built.Plan.TunnelCents, Is.GreaterThan(0));
            Assert.That(built.Plan.TunnelDays, Is.GreaterThan(0));
        }

        [Test]
        public void TheIndexHoldsOneCavernWithItsPillarAndNoTubesRoundTheRing()
        {
            Crossing();
            Assert.That(Ring(float3.zero, RoundaboutSize.TwoLane).Built, Is.True);
            List<UndergroundVolume> volumes = UndergroundIndex.Collect(Em);
            Assert.That(volumes.Count(IsRingChamber), Is.EqualTo(RoundaboutCaverns.Shape(UndergroundTunnels.RingBriefOf(RoundaboutSize.TwoLane, SegmentCrossSection.Read(Em, Rings()[0]), new float3(0f, Surface - Depth, 0f)), ChamberKind.Cavern).Slices.Length), "once, not once a node");
            var ring = new HashSet<long>(Rings().Select(e => UndergroundIndex.OwnerId(Em, e)));
            Assert.That(volumes.Any(v => v.Kind == UndergroundKind.Tunnel && v.Owner.Detail < TunnelWorks.Detail && ring.Contains(v.Owner.Id)), Is.False);

            Entity node = Em.GetComponentData<RoadSegment>(Rings()[0]).Start;
            Assert.That(UndergroundTunnels.RingChamberAt(Em, node, out JunctionChamber chamber, out _), Is.True);
            Assert.That(chamber.Covers(System.Numerics.Vector2.Zero), Is.False, "the rock pillar");
        }

        [Test]
        public void ItIsDrawnAnewAtADepthAndATunnelJoinsItLater()
        {
            BuildRoundaboutCommand built = Ring(float3.zero, RoundaboutSize.SingleLane, Depth);
            Assert.That(built.Built, Is.True, built.Reason);
            Assert.That(Rings().Count, Is.GreaterThanOrEqualTo(4));
            Assert.That(Em.GetComponentData<RoadSegment>(Rings()[0]).Curve.A.y, Is.EqualTo(Surface - Depth).Within(0.01f));
            float rc = RoundaboutDesign.Spec(RoundaboutSize.SingleLane).CentreRadius;
            Tunnel(new float3(rc, 0f, 0f), new float3(400f, 0f, 0f));
            Entity node = RoadNetworkEditor.FindNode(Em, new float3(rc, 0f, 0f), 1f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.GetBuffer<NodeSegment>(node).Length, Is.EqualTo(3), "the ring's two pieces and the tunnel");
        }

        [Test]
        public void SoftGroundTooDeepIsRefusedWithAReasonAndNothingChanges()
        {
            m_Ground.Class = DigClass.Soil;
            Crossing();
            int before = Segments();
            BuildRoundaboutCommand refused = Ring(float3.zero, RoundaboutSize.SingleLane);
            Assert.That(refused.Built, Is.False);
            Assert.That(refused.Plan.Issue, Is.EqualTo(RoundaboutPlan.Problem.Cavern));
            Assert.That(refused.Reason, Does.StartWith("The ground is too soft"));
            Assert.That(Segments(), Is.EqualTo(before));
        }

        [Test]
        public void NearTheSurfaceInSoilItIsABox()
        {
            m_Ground.Class = DigClass.Soil;
            BuildRoundaboutCommand built = Ring(float3.zero, RoundaboutSize.SingleLane, 14f);
            Assert.That(built.Built, Is.True, built.Reason);
            Assert.That(built.Plan.Cavern.Chamber.Kind, Is.EqualTo(ChamberKind.Box));
            Assert.That(Em.GetComponentData<RoadTunnel>(Rings()[0]).Method, Is.EqualTo(DigMethod.CutAndCover));
        }

        [Test]
        public void AnotherTunnelJustAboveIsInItsWay()
        {
            Tunnel(new float3(-400f, 0f, 9f), new float3(400f, 0f, 9f), depth: Depth - 10f);
            BuildRoundaboutCommand refused = Ring(float3.zero, RoundaboutSize.SingleLane, Depth);
            Assert.That(refused.Built, Is.False);
            Assert.That(refused.Reason, Is.Not.Null.And.Not.Empty);
        }

        [Test]
        public void ATunnelWithoutPavementsGetsARingWithoutOne()
        {
            CrossSection bare = RoadPresets.Get(RoadPresets.LocalStreet).Clone();
            bare.Lanes.RemoveAll(l => l.Type.IsWalkable());
            Tunnel(new float3(-400f, 0f, 0f), new float3(400f, 0f, 0f), bare);
            BuildRoundaboutCommand built = Ring(new float3(0f, 0f, 0f), RoundaboutSize.SingleLane);
            Assert.That(built.Built, Is.True, built.Reason);
            foreach (Entity e in Rings())
            {
                CrossSection section = SegmentCrossSection.Read(Em, e);
                Assert.That(section.Lanes.Any(l => l.Type == LaneType.Sidewalk), Is.False);
                Assert.That(section.TotalWidth, Is.EqualTo(RoundaboutDesign.RingSection(RoundaboutSize.SingleLane, TrafficSide.Right, section.Class).TotalWidth).Within(0.01f));
            }
        }

        [Test]
        public void ItsUndoPutsTheTunnelsBackAndOnlyWithItsProof()
        {
            Crossing();
            int before = Segments();
            BuildRoundaboutCommand built = Ring(float3.zero, RoundaboutSize.SingleLane);
            Assert.That(built.Built, Is.True, built.Reason);
            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(built, 0, 0, 0.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(UndoLedger.NeedsProof(entry.Inverse), Is.True);
            var undo = (UndoRoundaboutBelowCommand)entry.Inverse;
            Assert.That(undo.Validate(), Is.Null);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.False);
            Assert.That(undo.Reason, Is.EqualTo(UndoLedger.NotYours));

            UndoLedger.Keep(Em, undo.Issuer, 0, undo);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.True, undo.Reason);
            Assert.That(Rings(), Is.Empty);
            Assert.That(Segments(), Is.EqualTo(before));
            Entity node = RoadNetworkEditor.FindNode(Em, float3.zero, 1f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null), "the tunnels cross again");
            Assert.That(Em.GetComponentData<RoadNode>(node).Position.y, Is.EqualTo(Surface - Depth).Within(0.5f));
            Assert.That(UndergroundIndex.Collect(Em).Any(IsRingChamber), Is.False);
        }

        /// <summary>The segments that are no ring, by where their outer end is, and what each says of its running there and at its inner end.</summary>
        Dictionary<int2, (TunnelRunning running, bool outerAtEnd)> Arms()
        {
            var arms = new Dictionary<int2, (TunnelRunning, bool)>();
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (RoundaboutDesign.IsRing(SegmentCrossSection.Read(Em, e))) continue;
                RoadSegment s = Em.GetComponentData<RoadSegment>(e);
                bool atEnd = math.length(s.Curve.D.xz) > math.length(s.Curve.A.xz);
                arms.Add((int2)math.round((atEnd ? s.Curve.D : s.Curve.A).xz), (TunnelRunning.Of(Em, e), atEnd));
            }

            return arms;
        }

        [Test]
        public void TheTunnelsItCutsKeepTheirMouthsAndTheWorksOnThemAndSoDoesItsUndo()
        {
            Crossing();
            using (EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment)))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    RoadSegment s = Em.GetComponentData<RoadSegment>(e);
                    var running = new TunnelRunning { ExtraKw = 10f, Fittings = TunnelFittings.Cooling, FittingsUntilMs = 500 };
                    if (math.length(s.Curve.D.xz) > 1f) (running.ApproachEnd, running.ApproachEndUntilMs, running.ApproachEndPaidCents) = (MouthApproach.Straight, 1000, 77);
                    else (running.ApproachStart, running.ApproachStartUntilMs, running.ApproachStartPaidCents) = (MouthApproach.Straight, 1000, 77);
                    TunnelRunning.Put(Em, e, running);
                }
            }

            BuildRoundaboutCommand built = Ring(float3.zero, RoundaboutSize.SingleLane);
            Assert.That(built.Built, Is.True, built.Reason);
            Kept("cut at the ring");

            var undo = (UndoRoundaboutBelowCommand)BuildUndo.EntryOf(built, 0, 0, 0.0).Inverse;
            // As another player's machine gets it.
            undo = (UndoRoundaboutBelowCommand)Commands.Net.CommandCodec.Decode(Commands.Net.CommandCodec.Encode(undo));
            UndoLedger.Keep(Em, undo.Issuer, 0, undo);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.True, undo.Reason);
            Kept("laid again");

            void Kept(string when)
            {
                Dictionary<int2, (TunnelRunning running, bool outerAtEnd)> arms = Arms();
                Assert.That(arms.Count, Is.EqualTo(4));
                foreach ((TunnelRunning now, bool atEnd) in arms.Values)
                {
                    Assert.That((atEnd ? now.ApproachEnd : now.ApproachStart, atEnd ? now.ApproachEndUntilMs : now.ApproachStartUntilMs, atEnd ? now.ApproachEndPaidCents : now.ApproachStartPaidCents),
                        Is.EqualTo((MouthApproach.Straight, 1000L, 77L)), when);
                    Assert.That((atEnd ? now.ApproachStart : now.ApproachEnd, atEnd ? now.ApproachStartPaidCents : now.ApproachEndPaidCents), Is.EqualTo((MouthApproach.Auto, 0L)), when);
                    Assert.That((now.Fittings, now.FittingsUntilMs), Is.EqualTo((TunnelFittings.Cooling, 500L)), when);
                    Assert.That(now.ExtraKw, Is.EqualTo(10f).Within(0.01f), when);
                }
            }
        }

        [Test]
        public void ItsUndoDoesNotThrowAwayWorksBegunOnAMouthSince()
        {
            Crossing();
            BuildRoundaboutCommand built = Ring(float3.zero, RoundaboutSize.SingleLane);
            Assert.That(built.Built, Is.True, built.Reason);
            using (EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment)))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
            {
                Entity arm = all.First(e => !RoundaboutDesign.IsRing(SegmentCrossSection.Read(Em, e)));
                RoadSegment s = Em.GetComponentData<RoadSegment>(arm);
                TunnelRunning running = default;
                if (math.length(s.Curve.D.xz) > math.length(s.Curve.A.xz)) (running.ApproachEndUntilMs, running.ApproachEndPaidCents) = (1000, 77);
                else (running.ApproachStartUntilMs, running.ApproachStartPaidCents) = (1000, 77);
                TunnelRunning.Put(Em, arm, running);
            }

            var undo = (UndoRoundaboutBelowCommand)BuildUndo.EntryOf(built, 0, 0, 0.0).Inverse;
            UndoLedger.Keep(Em, undo.Issuer, 0, undo);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.False);
            Assert.That(undo.Reason, Is.EqualTo("The roundabout has changed since it was built."));
        }

        [Test]
        public void ASlipRoadLeavingAtASharpAngleHasACavernThatWidensAlongIt()
        {
            Tunnel(new float3(-600f, 0f, 0f), new float3(600f, 0f, 0f));
            Tunnel(float3.zero, new float3(500f, 0f, 90f)); // about ten degrees
            Entity node = RoadNetworkEditor.FindNode(Em, float3.zero, 1f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            JunctionChamber chamber = UndergroundTunnels.ChamberAt(Em, node, MapSession.Current);
            Assert.That(chamber.Exists, Is.True);
            Assert.That(chamber.Slices, Is.Not.Null, "a flare, not one long box");
            Assert.That(UndergroundIndex.Collect(Em).Count(v => v.Kind == UndergroundKind.Tunnel && TunnelJunctions.IsChamber(v.Owner.Detail, out _)),
                Is.EqualTo(chamber.Slices.Length));
        }

        static CrossSection TwoTracks => RoadPresets.Get(RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current));

        [Test]
        public void ACrossoverInARailwayTunnelIsBuiltFoundAndUndone()
        {
            Assume.That(TwoTracks, Is.Not.Null);
            Tunnel(new float3(-1500f, 0f, 0f), new float3(1500f, 0f, 0f), TwoTracks);
            TunnelCrossoverPlan plan = RoadNetworkEditor.PlanTunnelCrossover(Em, new float3(200f, 0f, 3f));
            Assert.That(plan.Problem, Is.Null);
            Assert.That(plan.SwitchCents, Is.GreaterThan(0));

            var build = new BuildTunnelCrossoverCommand(new float3(200f, 0f, 3f), TerraformContext.ScenarioEditor);
            build.Apply(Em, 0);
            Assert.That(build.Built, Is.True, build.Reason);
            Assert.That(TunnelLine.CrossoverAt(Em, build.Plan.Node, out bool right, out bool left), Is.True);
            Assert.That(right && left, Is.True, "a scissors crossover: both ways");
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.Tunnels(Em).First(t => t.Segments.Contains(build.Plan.Segment));
            TunnelLine line = TunnelLine.Of(Em, tunnel.Segments);
            Assert.That(line.TwoTracks, Is.True);
            Assert.That(line.Crossovers.Count, Is.EqualTo(1));
            Assert.That(line.KeepsOneOpen(line.Crossovers[0].At + 100f, out _, out _), Is.False, "one crossover is not enough");

            var again = new BuildTunnelCrossoverCommand(new float3(200f, 0f, 0f), TerraformContext.ScenarioEditor);
            again.Apply(Em, 0);
            Assert.That(again.Reason, Is.EqualTo("There is a crossover here already."));

            var undo = (UndoTunnelCrossoverCommand)BuildUndo.EntryOf(build, 0, 0, 0.0).Inverse;
            UndoLedger.Keep(Em, undo.Issuer, 0, undo);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.True, undo.Reason);
            Assert.That(TunnelLine.CrossoverAt(Em, build.Plan.Node, out _, out _), Is.False);
        }

        [Test]
        public void TakingACrossoverAwayLeavesTheWorksALineBeingLaidWaitsFor()
        {
            Assume.That(TwoTracks, Is.Not.Null);
            Tunnel(new float3(-1500f, 0f, 0f), new float3(1500f, 0f, 0f), TwoTracks);
            var build = new BuildTunnelCrossoverCommand(new float3(200f, 0f, 3f), TerraformContext.ScenarioEditor);
            build.Apply(Em, 0);
            Assert.That(build.Built, Is.True, build.Reason);
            var arms = new List<Entity>();
            foreach (NodeSegment s in Em.GetBuffer<NodeSegment>(build.Plan.Node, isReadOnly: true)) arms.Add(s.Segment);
            Assert.That(arms.Count, Is.EqualTo(2));

            // Works as the crossover's own on both arms. On the first a water main is being laid beside the track as well.
            foreach (Entity arm in arms) Em.AddComponentData(arm, new RoadWorks { Kind = RoadWorksKind.Rebuild, StartMs = 0, Days = 30 });
            RoadTunnel how = Em.GetComponentData<RoadTunnel>(arms[0]);
            how.LinesPending = BoreLineSet.Water;
            Em.SetComponentData(arms[0], how);
            Assert.That(TunnelOperationsSystem.WorksOnLines(Em, arms[0]), Is.True);
            Assert.That(TunnelOperationsSystem.WorksOnLines(Em, arms[1]), Is.False);

            float3 at = Em.GetComponentData<RoadNode>(build.Plan.Node).Position;
            Assert.That(RoadNetworkEditor.RemoveTunnelCrossover(Em, at, 0), Is.Not.EqualTo(Entity.Null));
            Assert.That(TunnelLine.CrossoverAt(Em, build.Plan.Node, out _, out _), Is.False);
            Assert.That(Em.HasComponent<RoadWorks>(arms[0]), Is.True, "the line's works go on");
            Assert.That(Em.HasComponent<RoadWorks>(arms[1]), Is.False, "the crossover's own works stop");
        }

        [Test]
        public void TwoCrossoversKeepOneTrackOpenBetweenThem()
        {
            Assume.That(TwoTracks, Is.Not.Null);
            Tunnel(new float3(-1500f, 0f, 0f), new float3(1500f, 0f, 0f), TwoTracks);
            foreach (float x in new[] { -700f, 700f })
            {
                var build = new BuildTunnelCrossoverCommand(new float3(x, 0f, 0f), TerraformContext.ScenarioEditor);
                build.Apply(Em, 0);
                Assert.That(build.Built, Is.True, build.Reason);
            }

            Entity middle = RoadNetworkEditor.FindSegment(Em, float3.zero, 8f, out float t);
            TunnelLine line = TunnelLine.Of(Em, TunnelOperationsSystem.Tunnels(Em).First(x => x.Segments.Contains(middle)).Segments);
            Assert.That(line.Crossovers.Count, Is.EqualTo(2));
            Assert.That(line.KeepsOneOpen(line.At(Em, middle, t), out float from, out float to), Is.True);
            Assert.That(to - from, Is.EqualTo(1400f).Within(20f));
        }

        [Test]
        public void ARoadTunnelTakesNoRailwayCrossover()
        {
            Tunnel(new float3(-400f, 0f, 0f), new float3(400f, 0f, 0f));
            var build = new BuildTunnelCrossoverCommand(float3.zero, TerraformContext.ScenarioEditor);
            build.Apply(Em, 0);
            Assert.That(build.Built, Is.False);
            Assert.That(build.Reason, Is.EqualTo("There is no railway tunnel with two tracks here."));
        }
    }
}
