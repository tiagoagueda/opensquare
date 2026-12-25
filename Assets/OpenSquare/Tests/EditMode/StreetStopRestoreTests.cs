using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A drawn street stop put back by the undo of an area bulldoze (#1552): with its stretch, layout, boarding, price and
    /// crossing, not as an old street stop; as an ordinary one where its street has changed since; and the same for a player
    /// who joined in between (the drawing is kept with the undo proofs, <see cref="UndoLedger"/>).
    /// </summary>
    public class StreetStopRestoreTests
    {
        const float RightPavement = 4.75f;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("street stops put back");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(300f, 0f, 0f))), Is.GreaterThan(0), "the street was built");
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        ulong Tick
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>().Tick;
            }
        }

        Entity Stop(bool crossing)
        {
            Entity segment = TransportEditor.StreetStopRoadAt(Em, new float3(100f, 0f, 0f), false, out float _, out float _);
            var request = new StreetStopRequest { Serves = StreetStopServes.Buses, From = 90f, To = 114f, Across = RightPavement, Shelter = true };
            StreetStopPlan plan = TransportEditor.PlanStreetStop(Em, segment, request, out Entity redraws);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Entity stop = TransportEditor.BuildStreetStop(Em, segment, plan, true, redraws, 12_345_00);
            if (!crossing) return stop;
            plan.Island = new IslandAccess
            {
                Crossing = IslandCrossingKind.Signals, End = 1, CrossingAt = 150f, Ramps = true, RampMetres = 2.16f, HeightMm = 180,
                VehicleGreenMs = 25_000, PedestrianGreenMs = 24_000,
            };
            TransportEditor.BuildIslandAccess(Em, stop, plan, segment, 12_345_00);
            return stop;
        }

        /// <summary>What the area bulldozer's confirmation does with the stops in a rectangle, and its undo.</summary>
        RestoreAreaStopsCommand Bulldoze()
        {
            List<AreaBulldoze.Item> chosen = AreaBulldoze.Find(Em, AreaSelection.Drag(60f, -40f, 200f, 40f)).Select(DemolitionFilter.Transport, out _);
            Assert.That(chosen.Count, Is.EqualTo(1));
            var undo = (RestoreAreaStopsCommand)AreaClearUndo.EntriesFor(chosen, Tick, 0.0)[0].Inverse;
            chosen[0].Command.Apply(Em, Tick);
            UndoLedger.Note(Em, chosen[0].Command, GovernanceActors.LocalPlayer);
            Assert.That(TransportEditor.Facilities(Em), Is.Empty);
            undo.Issuer = GovernanceActors.LocalPlayer;
            return undo;
        }

        Entity Only()
        {
            Entity found = Entity.Null;
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(Em))
            {
                Assert.That(found, Is.EqualTo(Entity.Null), "one stop");
                found = e;
            }

            Assert.That(found, Is.Not.EqualTo(Entity.Null));
            return found;
        }

        [Test]
        public void ADrawnStopComesBackAsDrawn()
        {
            Entity stop = Stop(crossing: false);
            StreetStop was = Em.GetComponentData<StreetStop>(stop);
            TransportFacility f = Em.GetComponentData<TransportFacility>(stop);
            bool kerbside = Em.HasComponent<KerbsideStop>(stop);

            RestoreAreaStopsCommand undo = Bulldoze();
            undo.Apply(Em, Tick);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Entity back = Only();
            Assert.That(TransportEditor.IsDrawnStreetStop(Em, back), Is.True, "drawn, not an old stop");
            StreetStop now = Em.GetComponentData<StreetStop>(back);
            Assert.That(now.Segment, Is.EqualTo(was.Segment));
            Assert.That(now.From, Is.EqualTo(was.From).Within(0.05f));
            Assert.That(now.To, Is.EqualTo(was.To).Within(0.05f));
            Assert.That((now.Layout, now.Berths, now.Flags, now.Side, now.PaidCents, now.DrawnMs, now.HeightMm),
                Is.EqualTo((was.Layout, was.Berths, was.Flags, was.Side, was.PaidCents, was.DrawnMs, was.HeightMm)));
            Assert.That(Em.HasComponent<KerbsideStop>(back), Is.EqualTo(kerbside));
            TransportFacility g = Em.GetComponentData<TransportFacility>(back);
            Assert.That((g.Type, g.CostCents, g.Position, g.Yaw), Is.EqualTo((f.Type, f.CostCents, f.Position, f.Yaw)));

            // The proof, and what was kept with it, is used up.
            TransportEditor.Remove(Em, back);
            undo.Apply(Em, Tick);
            Assert.That(undo.Reason, Is.EqualTo(UndoLedger.NotYours));
        }

        [Test]
        public void AStopWithItsOwnCrossingGetsTheCrossingBack()
        {
            Entity node = Em.GetComponentData<StreetStopIsland>(Stop(crossing: true)).Node;
            Entity arm = Em.GetBuffer<NodeSegment>(node, true)[0].Segment;
            JunctionEditor.SetArm(Em, node, arm, JunctionEditor.GetArm(Em, node, arm).WithStopBack(6));
            RestoreAreaStopsCommand undo = Bulldoze();
            Assert.That(JunctionEditor.Get(Em, node).Override, Is.False, "the signals went with the stop");
            Assert.That(JunctionEditor.GetArm(Em, node, arm).StopBack, Is.EqualTo(0), "and the stop line moved back there");

            undo.Apply(Em, Tick);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Entity back = Only();
            StreetStopIsland island = Em.GetComponentData<StreetStopIsland>(back);
            Assert.That(island.Crossing, Is.EqualTo(IslandCrossingKind.Signals));
            Assert.That(island.Node, Is.EqualTo(node));
            Assert.That(JunctionEditor.Get(Em, node).Control, Is.EqualTo(IntersectionControl.Signal));
            var stages = new List<JunctionSignalStage>();
            JunctionEditor.GetStages(Em, node, stages, new List<JunctionStageMovement>());
            Assert.That(stages.Count, Is.EqualTo(2));
            Assert.That(JunctionEditor.GetArm(Em, node, arm).StopBack, Is.EqualTo(6), "its stop line where the player set it (#1406)");
            TransportEditor.RecheckIslandAccess(Em);
            Assert.That(Em.GetComponentData<StreetStop>(back).StepFree, Is.True, "step-free again");
        }

        [Test]
        public void WhereItsStreetIsAnotherNowItIsAnOrdinaryStop()
        {
            Stop(crossing: false);
            RestoreAreaStopsCommand undo = Bulldoze();
            Entity road = RoadNetworkEditor.FindSegment(Em, new float3(100f, 0f, 0f), 1f, out _);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, road, RoadPresets.Get(RoadPresets.LocalStreetParking), TerraformContext.ScenarioEditor, out _), Is.True);
            undo.Apply(Em, Tick);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(Em.HasComponent<StreetStop>(Only()), Is.False);
        }

        [Test]
        public void APlayerWhoJoinedInBetweenHoldsTheDrawingToo()
        {
            Stop(crossing: false);
            RestoreAreaStopsCommand undo = Bulldoze();
            UndoLedger.Keep(Em, 3, Tick, new RemoveTransportFacilityCommand(new float3(1f, 0f, 1f)));   // another's, with nothing kept

            var section = new UndoLedgerSaveSection();
            byte[] saved = PieceSave.Write(Em, section, new Entity[0]);
            UndoLedger.Clear(Em);
            PieceSave.Read(Em, section, saved, new Dictionary<ulong, Entity>());
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(2));
            undo.Apply(Em, Tick);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(TransportEditor.IsDrawnStreetStop(Em, Only()), Is.True);
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1), "only its own proof was used");

            // A save of before the drawings were kept (version 1).
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(1);
            w.Write(5);
            w.Write(Tick);
            w.Write(11UL);
            w.Write(22UL);
            w.Flush();
            stream.Position = 0;
            section.Read(new SaveReader(Em, stream, 1, new Dictionary<ulong, Entity>(), new List<string>()));
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1));
            Assert.That(UndoLedger.All(Em)[0].Kept, Is.EqualTo(0));
        }
    }
}
