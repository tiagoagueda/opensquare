using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// An island stop's new signalled crossing in the game (#1402): the road split at the crossing, its node under
    /// actuated signals with the island's two stages and one crossing on the island's side, the stop on its piece and
    /// step-free, the block in the save, and undone. The plan of the crossing is tested in .NET (<c>IslandAccessTests</c>);
    /// here a kerbside stop on a local street is given an island's way on, so the test needs no road with a median.
    /// </summary>
    public class IslandStopTests
    {
        static readonly SaveSection[] Sections =
        {
            new RoadSaveSection(), new JunctionSaveSection(), new TransportSaveSection(), new StreetStopSaveSection(),
        };

        /// <summary>On the right pavement of a street drawn towards +x.</summary>
        const float RightPavement = 4.75f;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("island stops");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        [Test]
        public void ANewSignalledCrossingSplitsTheRoadAndTheStopIsStepFree()
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(300f, 0f, 0f))), Is.GreaterThan(0));
            Entity segment = TransportEditor.StreetStopRoadAt(Em, new float3(100f, 0f, 0f), false, out float _, out float _);
            Assert.That(segment, Is.Not.EqualTo(Entity.Null));
            var request = new StreetStopRequest { Serves = StreetStopServes.Buses, From = 90f, To = 114f, Across = RightPavement, Shelter = true };
            StreetStopPlan plan = TransportEditor.PlanStreetStop(Em, segment, request, out Entity redraws);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Island, Is.Null, "a kerbside stop needs no crossing");
            Entity stop = TransportEditor.BuildStreetStop(Em, segment, plan, true, redraws, 0);

            plan.Island = new IslandAccess
            {
                Crossing = IslandCrossingKind.Signals, End = 1, CrossingAt = 150f, Ramps = true, RampMetres = 2.16f, HeightMm = 180,
                VehicleGreenMs = 25_000, PedestrianGreenMs = 24_000,
            };
            Assert.That(TransportEditor.BuildIslandAccess(Em, stop, plan, segment, 0), Is.EqualTo(0));

            Assert.That(Em.Exists(segment), Is.False, "the road was split at the crossing");
            StreetStopIsland island = Em.GetComponentData<StreetStopIsland>(stop);
            Assert.That(island.Crossing, Is.EqualTo(IslandCrossingKind.Signals));
            Entity node = island.Node;
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.GetComponentData<RoadNode>(node).Position.x, Is.EqualTo(150f).Within(0.5f));
            JunctionSettings settings = JunctionEditor.Get(Em, node);
            Assert.That(settings.Override && settings.Control == IntersectionControl.Signal, Is.True, "signals at the new crossing");
            Assert.That(settings.Mode, Is.EqualTo(OpenSquare.Core.Traffic.SignalMode.Actuated), "people get green once the vehicles are gone");
            var stages = new List<JunctionSignalStage>();
            var movements = new List<JunctionStageMovement>();
            JunctionEditor.GetStages(Em, node, stages, movements);
            Assert.That(stages.Count, Is.EqualTo(2), "traffic and trams, then people");
            Assert.That(stages[1].GreenMs, Is.EqualTo(24_000));
            Assert.That(movements.Exists(m => m.Crossing && m.Stage == 1), Is.True);

            StreetStop s = Em.GetComponentData<StreetStop>(stop);
            Assert.That(TransportEditor.IsDrawnStreetStop(Em, stop), Is.True, "the stop is on its piece of the road");
            Assert.That(s.From, Is.EqualTo(90f).Within(0.5f));
            Assert.That(s.StepFree, Is.True, "ramps and a crossing: step-free");
            Assert.That(s.HeightMm, Is.EqualTo(180));
            Assert.That(JunctionEditor.GetArm(Em, node, s.Segment).Crossing, Is.EqualTo(CrossingRule.Auto), "the crossing on the island's side");
            Entity other = Entity.Null;
            foreach (NodeSegment n in Em.GetBuffer<NodeSegment>(node, true)) if (n.Segment != s.Segment) other = n.Segment;
            Assert.That(JunctionEditor.GetArm(Em, node, other).Crossing, Is.EqualTo(CrossingRule.None), "and only one");

            ulong id = PersistentIds.Of(Em, stop);
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
            Entity back = Entity.Null;
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(Em))
            {
                if (PersistentIds.Of(Em, e) == id) back = e;
            }

            Assert.That(Em.HasComponent<StreetStopIsland>(back), Is.True, "the block came back");
            StreetStopIsland loaded = Em.GetComponentData<StreetStopIsland>(back);
            Assert.That(loaded.Crossing, Is.EqualTo(IslandCrossingKind.Signals));
            Assert.That(loaded.End, Is.EqualTo(1));
            Assert.That(loaded.RampMetres, Is.EqualTo(2.16f));
            Assert.That(loaded.Node, Is.Not.EqualTo(Entity.Null));
            Assert.That(JunctionEditor.Get(Em, loaded.Node).Control, Is.EqualTo(IntersectionControl.Signal));

            TransportEditor.UndoIslandAccess(Em, back);
            Assert.That(JunctionEditor.Get(Em, loaded.Node).Override, Is.False, "undone: the node is the game's again, with no crossing");
            Assert.That(Em.HasComponent<StreetStopIsland>(back), Is.False);
        }

        [Test]
        public void TheStopLosesStepFreeWhenItsJunctionIsTooFar()
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(300f, 0f, 0f))), Is.GreaterThan(0));
            Entity segment = TransportEditor.StreetStopRoadAt(Em, new float3(260f, 0f, 0f), false, out float _, out float _);
            var request = new StreetStopRequest { Serves = StreetStopServes.Buses, From = 250f, To = 274f, Across = RightPavement, Shelter = true };
            StreetStopPlan plan = TransportEditor.PlanStreetStop(Em, segment, request, out Entity redraws);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Entity stop = TransportEditor.BuildStreetStop(Em, segment, plan, true, redraws, 0);
            JunctionEditor.Set(Em, Em.GetComponentData<RoadSegment>(segment).End, JunctionSettings.Of(IntersectionControl.Signal));
            plan.Island = new IslandAccess { Crossing = IslandCrossingKind.Junction, End = 1, Ramps = true, RampMetres = 2.16f, HeightMm = 180 };
            TransportEditor.BuildIslandAccess(Em, stop, plan, segment, 0);
            Assert.That(Em.GetComponentData<StreetStop>(stop).StepFree, Is.True);
            Assert.That(TransportEditor.RecheckIslandAccess(Em), Is.EqualTo(0), "24 m from the junction");

            // The junction moves 50 m further from the stop.
            StreetStop s = Em.GetComponentData<StreetStop>(stop);
            s.From -= 50f;
            s.To -= 50f;
            Em.SetComponentData(stop, s);
            Assert.That(TransportEditor.RecheckIslandAccess(Em), Is.EqualTo(1));
            Assert.That(Em.GetComponentData<StreetStop>(stop).StepFree, Is.False);
            Assert.That(TransportEditor.IslandStepFreeNote(Em, stop), Is.EqualTo(IslandCrossings.CrossingTooFar), "with the reason on its card");

            // And back.
            s = Em.GetComponentData<StreetStop>(stop);
            s.From += 50f;
            s.To += 50f;
            Em.SetComponentData(stop, s);
            Assert.That(TransportEditor.RecheckIslandAccess(Em), Is.EqualTo(1));
            Assert.That(Em.GetComponentData<StreetStop>(stop).StepFree, Is.True);
            Assert.That(TransportEditor.IslandStepFreeNote(Em, stop), Is.Null);
        }

        [Test]
        public void TheStopLosesStepFreeWithItsCrossingAndGetsItBack()
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(300f, 0f, 0f))), Is.GreaterThan(0));
            Entity segment = TransportEditor.StreetStopRoadAt(Em, new float3(100f, 0f, 0f), false, out float _, out float _);
            var request = new StreetStopRequest { Serves = StreetStopServes.Buses, From = 90f, To = 114f, Across = RightPavement, Shelter = true };
            StreetStopPlan plan = TransportEditor.PlanStreetStop(Em, segment, request, out Entity redraws);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Entity stop = TransportEditor.BuildStreetStop(Em, segment, plan, true, redraws, 0);
            plan.Island = new IslandAccess
            {
                Crossing = IslandCrossingKind.Signals, End = 1, CrossingAt = 150f, Ramps = true, RampMetres = 2.16f, HeightMm = 180,
                VehicleGreenMs = 25_000, PedestrianGreenMs = 24_000,
            };
            TransportEditor.BuildIslandAccess(Em, stop, plan, segment, 0);
            Entity node = Em.GetComponentData<StreetStopIsland>(stop).Node;
            Entity road = Em.GetComponentData<StreetStop>(stop).Segment;
            Assert.That(Em.GetComponentData<StreetStop>(stop).StepFree, Is.True);
            Assert.That(TransportEditor.RecheckIslandAccess(Em), Is.EqualTo(0), "nothing changed: nothing to do");

            // The player takes the crossing away in the junction panel.
            JunctionEditor.SetArm(Em, node, road, new ArmSettings { Crossing = CrossingRule.None });
            Assert.That(TransportEditor.RecheckIslandAccess(Em), Is.EqualTo(1));
            Assert.That(Em.GetComponentData<StreetStop>(stop).StepFree, Is.False, "no crossing: not step-free");
            Assert.That(TransportEditor.IslandStepFreeNote(Em, stop), Is.EqualTo(IslandCrossings.CrossingGone));

            // The crossing comes back.
            JunctionEditor.SetArm(Em, node, road, new ArmSettings { Crossing = CrossingRule.Auto });
            Assert.That(TransportEditor.RecheckIslandAccess(Em), Is.EqualTo(1));
            Assert.That(Em.GetComponentData<StreetStop>(stop).StepFree, Is.True);
            Assert.That(TransportEditor.IslandStepFreeNote(Em, stop), Is.Null);

            // The signals go: a crossing left to the game is none at an in-line node.
            JunctionEditor.Set(Em, node, JunctionSettings.Of(IntersectionControl.Priority));
            Assert.That(TransportEditor.RecheckIslandAccess(Em), Is.EqualTo(1));
            Assert.That(Em.GetComponentData<StreetStop>(stop).StepFree, Is.False, "no signals: not step-free");

            // A save made like that loads without step-free, and the recheck keeps it so.
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            TransportEditor.RecheckIslandAccess(Em);
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(Em))
            {
                if (Em.HasComponent<StreetStop>(e)) Assert.That(Em.GetComponentData<StreetStop>(e).StepFree, Is.False, "loaded: still without its crossing");
            }
        }
    }
}
