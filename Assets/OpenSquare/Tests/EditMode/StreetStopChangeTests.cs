using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A drawn street stop after it is drawn (#1401, #1402): removed with the crossing it built, drawn over an old stop and
    /// undone with its sender's proof only, not drawn for buses where trams call, and kept in its lane when its street changes.
    /// </summary>
    public class StreetStopChangeTests
    {
        const int Me = 0, Other = 1;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            PlatformRules.Current = null;
            m_World = new World("street stop changes");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
        }

        [TearDown]
        public void TearDown()
        {
            PlatformRules.Current = null;
            m_World.Dispose();
        }

        void Street(string preset, float length = 300f) =>
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(length, 0f, 0f)), Lanes.RoadPresets.Get(preset),
                TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0), "the street was built");

        DrawStreetStopCommand Draw(float from, float to, float across, StreetStopServes serves, bool shelter = true, bool stepFree = false)
        {
            var command = new DrawStreetStopCommand(new float3((from + to) * 0.5f, 0f, -across), from, to, across, serves, shelter, true, stepFree, false);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 0);
            return command;
        }

        /// <summary>A kerbside stop on a local street given an island's way on, as <see cref="IslandStopTests"/> does: signals at x = 150.</summary>
        Entity StopWithSignals(out Entity node)
        {
            Street(Lanes.RoadPresets.LocalStreet);
            Entity segment = TransportEditor.StreetStopRoadAt(Em, new float3(100f, 0f, 0f), false, out float _, out float _);
            var request = new StreetStopRequest { Serves = StreetStopServes.Buses, From = 90f, To = 114f, Across = 4.75f, Shelter = true };
            StreetStopPlan plan = TransportEditor.PlanStreetStop(Em, segment, request, out Entity redraws);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Entity stop = TransportEditor.BuildStreetStop(Em, segment, plan, true, redraws, 0);
            plan.Island = new IslandAccess
            {
                Crossing = IslandCrossingKind.Signals, End = 1, CrossingAt = 150f, Ramps = true, RampMetres = 2.16f, HeightMm = 180,
                VehicleGreenMs = 25_000, PedestrianGreenMs = 24_000,
            };
            TransportEditor.BuildIslandAccess(Em, stop, plan, segment, 0);
            node = Em.GetComponentData<StreetStopIsland>(stop).Node;
            Assert.That(Signals(node), Is.True);
            return stop;
        }

        bool Signals(Entity node) => JunctionEditor.Get(Em, node).Override;

        [Test]
        public void ARemovedStopTakesItsCrossingWithIt()
        {
            Entity stop = StopWithSignals(out Entity node);
            Assert.That(TransportEditor.Remove(Em, stop), Is.Not.Null);
            Assert.That(Em.Exists(stop), Is.False);
            Assert.That(Signals(node), Is.False);
            Assert.That(JunctionEditor.HasStages(Em, node), Is.False);
        }

        [Test]
        public void AStopWhoseRoadGoesTakesItsCrossingWithIt()
        {
            Entity stop = StopWithSignals(out Entity node);
            Assert.That(RoadNetworkEditor.Bulldoze(Em, Em.GetComponentData<StreetStop>(stop).Segment), Is.True);
            Assert.That(Em.HasComponent<StreetStop>(stop), Is.False);
            Assert.That(Em.HasComponent<StreetStopIsland>(stop), Is.False);
            Assert.That(Em.Exists(node), Is.True, "the other piece still ends there");
            Assert.That(Signals(node), Is.False);
        }

        [Test]
        public void AJunctionBuiltAtTheCrossingKeepsItsSignals()
        {
            Entity stop = StopWithSignals(out Entity node);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(Em.GetComponentData<RoadNode>(node).Position, new float3(150f, 0f, 150f))), Is.GreaterThan(0));
            Assert.That(Em.GetBuffer<NodeSegment>(node, true).Length, Is.EqualTo(3), "a side street joined there");
            TransportEditor.Remove(Em, stop);
            Assert.That(Signals(node), Is.True, "the player's junction");
        }

        [Test]
        public void ACrossingTwoStopsShareGoesWithTheLast()
        {
            Entity stop = StopWithSignals(out Entity node);
            DrawStreetStopCommand second = Draw(30f, 54f, 4.75f, StreetStopServes.Buses);
            Assert.That(second.Reason, Is.Null);
            Em.AddComponentData(second.Stop, new StreetStopIsland { Crossing = IslandCrossingKind.Junction, End = 1, Node = node, RampMetres = 2.16f });
            TransportEditor.Remove(Em, stop);
            Assert.That(Signals(node), Is.True, "the second stop is reached by it");
            Assert.That(TransportEditor.IslandCrossingHolds(Em, second.Stop), Is.True);
            TransportEditor.Remove(Em, second.Stop);
            Assert.That(Signals(node), Is.False);
        }

        string TypeOf(Entity stop) => Em.GetComponentData<TransportFacility>(stop).Type.ToString();

        Entity OldStop(string type, float3 at)
        {
            Entity stop = TransportEditor.Place(Em, TransportCatalog.Type(type), at, 0f, 0, true, out string reason, out _);
            Assert.That(stop, Is.Not.EqualTo(Entity.Null), reason);
            return stop;
        }

        UndoBuildCommand UndoOf(DrawStreetStopCommand draw, float3[] points = null, int issuer = Me) =>
            UndoOf(points ?? draw.UndoPoints, issuer);

        static UndoBuildCommand UndoOf(float3[] points, int issuer)
        {
            UndoBuildCommand undo = UndoBuildCommand.ForPlaces(UndoKind.StreetStop, 0L, 0UL, points);
            undo.Issuer = issuer;
            return undo;
        }

        [TestCase("bus.stop", true, "bus.shelter")]
        [TestCase("bus.shelter", false, "bus.stop")]
        public void ARedrawnStopBecomesWhatWasPaidForAndUndoPutsItBack(string old, bool shelter, string becomes)
        {
            Street(Lanes.RoadPresets.LocalStreet);
            Entity stop = OldStop(old, new float3(200f, 0f, -8f));
            float3 stood = Em.GetComponentData<TransportFacility>(stop).Position;
            DrawStreetStopCommand draw = Draw(190f, 215f, 4.75f, StreetStopServes.Buses, shelter);
            Assert.That(draw.Reason, Is.Null);
            Assert.That(draw.Stop, Is.EqualTo(stop));
            Assert.That(TypeOf(stop), Is.EqualTo(becomes));
            UndoLedger.Note(Em, draw, Me);

            UndoBuildCommand theirs = UndoOf(draw, issuer: Other);
            theirs.Apply(Em, 1);
            Assert.That(theirs.Reason, Is.EqualTo(UndoLedger.NotYours), "another player's redraw");
            var moved = (float3[])draw.UndoPoints.Clone();
            moved[1] += new float3(50f, 0f, 0f);
            UndoBuildCommand elsewhere = UndoOf(draw, moved);
            elsewhere.Apply(Em, 1);
            Assert.That(elsewhere.Reason, Is.EqualTo(UndoLedger.NotYours), "not where it stood");
            Assert.That(Em.HasComponent<StreetStop>(stop), Is.True);

            UndoBuildCommand undo = UndoOf(draw);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(TypeOf(stop), Is.EqualTo(old));
            Assert.That(math.distance(Em.GetComponentData<TransportFacility>(stop).Position, stood), Is.LessThan(1e-3f));
            Assert.That(Em.HasComponent<StreetStop>(stop), Is.False, "an old street stop again");
        }

        [Test]
        public void ANewStopCannotBeUndoneAsARedraw()
        {
            Street(Lanes.RoadPresets.LocalStreet);
            DrawStreetStopCommand draw = Draw(90f, 114f, 4.75f, StreetStopServes.Buses);
            UndoLedger.Note(Em, draw, Me);
            float3 at = draw.UndoPoints[0];
            UndoBuildCommand forged = UndoOf(draw, new[] { at, at + new float3(100f, 0f, 0f), float3.zero });
            forged.Apply(Em, 1);
            Assert.That(forged.Reason, Is.EqualTo(UndoLedger.NotYours));
            Assert.That(Em.HasComponent<StreetStop>(draw.Stop), Is.True);
            UndoBuildCommand honest = UndoOf(draw);
            honest.Apply(Em, 1);
            Assert.That(honest.Undone, Is.EqualTo(1), honest.Reason);
            Assert.That(Em.Exists(draw.Stop), Is.False);
        }

        Entity Line(string vehicle, Entity stop)
        {
            Entity line = Em.CreateEntity(typeof(BusLine), typeof(BusLineStop));
            Em.SetComponentData(line, new BusLine { Number = 1, VehicleType = new FixedString32Bytes(vehicle) });
            Em.GetBuffer<BusLineStop>(line).Add(new BusLineStop { Stop = stop });
            return line;
        }

        [Test]
        public void AStopTramsCallAtIsNotDrawnAgainForBusesAlone()
        {
            Street(Lanes.RoadPresets.TramAvenue, 1000f);
            Entity stop = OldStop("bus.stop", new float3(500f, 0f, -14.5f));
            Entity line = Line("tram.lowfloor", stop);
            Assert.That(Draw(480f, 510f, 11.8f, StreetStopServes.Buses).Reason, Is.EqualTo(TransportEditor.TramsCallHere));
            Assert.That(Em.HasComponent<StreetStop>(stop), Is.False);

            // A bus line does not keep it from being drawn for trams (#1565).
            Em.DestroyEntity(line);
            Line("bus.city", stop);
            DrawStreetStopCommand trams = Draw(480f, 520f, 11.8f, StreetStopServes.Trams);
            Assert.That(trams.Reason, Is.Null);
            Assert.That(trams.Stop, Is.EqualTo(stop));
            Assert.That(TransportEditor.TramsMayCall(Em, stop), Is.True);

            DrawStreetStopCommand buses = Draw(700f, 724f, 11.8f, StreetStopServes.Buses);
            Assert.That(buses.Reason, Is.Null);
            Assert.That(TransportEditor.TramsMayCall(Em, buses.Stop), Is.False, "no tram line is given it");
        }

        void Shape(Entity line, LineShape shape)
        {
            BusLine data = Em.GetComponentData<BusLine>(line);
            data.Shape = (byte)shape;
            Em.SetComponentData(line, data);
        }

        [Test]
        public void AStopTramsFindOnTheirWayBackIsNotDrawnAgainForBusesAlone()
        {
            Street(Lanes.RoadPresets.TramAvenue, 1000f);
            Entity right = OldStop("bus.stop", new float3(500f, 0f, -14.5f)), left = OldStop("bus.stop", new float3(500f, 0f, 14.5f));
            Entity line = Line("tram.lowfloor", right);
            Shape(line, LineShape.TwoWay);
            Assert.That(TransportEditor.LinesCallingAt(Em, left).Count, Is.EqualTo(1), "found across the street");
            Assert.That(Draw(480f, 510f, -11.8f, StreetStopServes.Buses).Reason, Is.EqualTo(TransportEditor.TramsCallHere));
            Assert.That(Em.HasComponent<StreetStop>(left), Is.False);

            // Its own stops for the way back come before those found.
            Em.AddBuffer<BusLineReturnStop>(line).Add(new BusLineReturnStop { Stop = right });
            Assert.That(TransportEditor.LinesCallingAt(Em, left), Is.Empty);
            Em.RemoveComponent<BusLineReturnStop>(line);

            // Round and round, it calls at the stop it lists alone.
            Shape(line, LineShape.Loop);
            Assert.That(TransportEditor.LinesCallingAt(Em, left), Is.Empty);
            DrawStreetStopCommand buses = Draw(480f, 510f, -11.8f, StreetStopServes.Buses);
            Assert.That(buses.Reason, Is.Null);
            Assert.That(buses.Stop, Is.EqualTo(left));
        }

        [Test]
        public void ThePreviewKeepsTheLinesOfAStopUntilALineOrRoadChanges()
        {
            Street(Lanes.RoadPresets.TramAvenue, 1000f);
            Entity right = OldStop("bus.stop", new float3(500f, 0f, -14.5f)), left = OldStop("bus.stop", new float3(500f, 0f, 14.5f));
            Entity line = Line("tram.lowfloor", right);
            Shape(line, LineShape.TwoWay);
            TransportEditor.Touch(Em);
            var callers = new TransportEditor.StopCallers();
            var kept = callers.At(Em, left);
            Assert.That(kept.Count, Is.EqualTo(1), "found across the street");
            Assert.That(callers.At(Em, right).Count, Is.EqualTo(1));
            Assert.That(callers.At(Em, left), Is.SameAs(kept), "not worked out again");
            Assert.That(callers.At(Em, Entity.Null), Is.Empty);

            Entity segment = TransportEditor.StreetStopRoadAt(Em, new float3(500f, 0f, 11.8f), true, out float _, out float _);
            var request = new StreetStopRequest { Serves = StreetStopServes.Buses, From = 480f, To = 510f, Across = -11.8f, Shelter = true };
            Assert.That(TransportEditor.AskStreetStop(Em, segment, request, true, false, callers).Plan.Reason, Is.EqualTo(TransportEditor.TramsCallHere));

            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 400f), new float3(200f, 0f, 400f))), Is.GreaterThan(0));
            Assert.That(callers.At(Em, left), Is.Not.SameAs(kept), "a road changed");
            Assert.That(callers.At(Em, left).Count, Is.EqualTo(1));

            Shape(line, LineShape.Loop);
            TransportEditor.Touch(Em);
            Assert.That(callers.At(Em, left), Is.Empty, "the line changed");
            Assert.That(TransportEditor.AskStreetStop(Em, segment, request, true, false, callers).Plan.Allowed, Is.True);
        }

        [Test]
        public void TheBusesOfAWayBackCountForAStopDrawnAgainForTrams()
        {
            Street(Lanes.RoadPresets.TramAvenue, 1000f);
            Entity right = OldStop("bus.stop", new float3(500f, 0f, -14.5f)), left = OldStop("bus.stop", new float3(500f, 0f, 14.5f));
            Shape(Line("bus.city", right), LineShape.TwoWay);
            Entity segment = TransportEditor.StreetStopRoadAt(Em, new float3(500f, 0f, 11.8f), true, out float _, out float _);
            var request = new StreetStopRequest { Serves = StreetStopServes.Trams, From = 480f, To = 520f, Across = -11.8f, Shelter = true };
            StreetStopPlan plan = TransportEditor.PlanStreetStop(Em, segment, request, out Entity redraws);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(redraws, Is.EqualTo(left));
            Assert.That(plan.Judgements.Exists(j => j.Reason == TransportEditor.BusesCallHereToo), Is.True);
            Assert.That(plan.VehicleMetres, Is.EqualTo(TransitVehicleCatalog.Type("bus.city").LengthMetres), "the longest that calls");
        }

        [Test]
        public void ALaneTwoStopsWouldThenShareIsNotRemoved()
        {
            Street(Lanes.RoadPresets.TrolleybusAvenue, 1000f);
            DrawStreetStopCommand kerb = Draw(400f, 440f, 11f, StreetStopServes.Buses);
            Assert.That(kerb.Reason, Is.Null);
            DrawStreetStopCommand median = Draw(400f, 440f, 1.5f, StreetStopServes.Buses, stepFree: true);
            Assert.That(median.Reason, Is.Null);
            StreetStop atKerb = Em.GetComponentData<StreetStop>(kerb.Stop), onMedian = Em.GetComponentData<StreetStop>(median.Stop);
            Assert.That(onMedian.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(onMedian.Segment, Is.EqualTo(atKerb.Segment));
            Assert.That(onMedian.Strip, Is.EqualTo((short)(atKerb.Strip - 1)));

            Lanes.CrossSection oneLane = SegmentCrossSection.Read(Em, atKerb.Segment).Clone();
            oneLane.Lanes.RemoveAt(onMedian.Strip);
            float3 at = Em.GetComponentData<RoadSegment>(atKerb.Segment).Curve.Position(0.5f);
            var change = new SetCrossSectionCommand(at, oneLane, TerraformContext.ScenarioEditor);
            change.Apply(Em, 0);
            Assert.That(change.Applied, Is.False);
            Assert.That(change.Reason, Is.EqualTo(StreetStopPlan.StopsWouldMeet));
            Assert.That(Em.GetComponentData<StreetStop>(kerb.Stop).Strip, Is.EqualTo(atKerb.Strip));
            Assert.That(Em.GetComponentData<StreetStop>(median.Stop).Strip, Is.EqualTo(onMedian.Strip));

            TransportEditor.Remove(Em, median.Stop);
            var again = new SetCrossSectionCommand(at, oneLane, TerraformContext.ScenarioEditor);
            again.Apply(Em, 0);
            Assert.That(again.Applied, Is.True, again.Reason);
        }

        [Test]
        public void AnIslandFollowsItsTrackWhenTheStreetIsRebuiltAndBack()
        {
            Street(Lanes.RoadPresets.TramAvenue, 1000f);
            DrawStreetStopCommand draw = Draw(480f, 520f, 4.5f, StreetStopServes.Trams, stepFree: true);
            Assert.That(draw.Reason, Is.Null);
            StreetStop before = Em.GetComponentData<StreetStop>(draw.Stop);
            Assert.That(before.Layout, Is.EqualTo(StreetStopLayout.Island));
            float3 stood = Em.GetComponentData<TransportFacility>(draw.Stop).Position;

            Lanes.CrossSection was = SegmentCrossSection.Read(Em, before.Segment), wider = was.Clone();
            wider.Lanes.Insert(1, new Lanes.LaneSpec(Lanes.LaneType.Parking, Lanes.LaneDirection.Backward, 2.2f));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, before.Segment, wider, TerraformContext.ScenarioEditor, out _), Is.True);
            StreetStop after = Em.GetComponentData<StreetStop>(draw.Stop);
            Assert.That(after.Strip, Is.EqualTo((short)(before.Strip + 1)));
            Assert.That(Em.GetComponentData<TransportFacility>(draw.Stop).Position.z, Is.EqualTo(stood.z - 1.1f).Within(0.01f), "beside its track still");
            Assert.That(TransportEditor.StopForm(Em, draw.Stop), Is.EqualTo(TramStopForm.SideIsland));

            Assert.That(RoadNetworkEditor.SetCrossSection(Em, before.Segment, was, TerraformContext.ScenarioEditor, out _), Is.True);
            StreetStop back = Em.GetComponentData<StreetStop>(draw.Stop);
            Assert.That(back.Strip, Is.EqualTo(before.Strip));
            Assert.That(back.Across, Is.EqualTo(before.Across).Within(1e-4f));
            Assert.That(math.distance(Em.GetComponentData<TransportFacility>(draw.Stop).Position, stood), Is.LessThan(0.01f));

            // Without its track: refused, with the reason in the command.
            var change = new SetCrossSectionCommand(Em.GetComponentData<RoadSegment>(before.Segment).Curve.Position(0.5f),
                Lanes.RoadPresets.Get(Lanes.RoadPresets.Avenue), TerraformContext.ScenarioEditor);
            change.Apply(Em, 0);
            Assert.That(change.Applied, Is.False);
            Assert.That(change.Reason, Is.EqualTo(StreetStopPlan.StopLosesItsPlace));
        }
    }
}
