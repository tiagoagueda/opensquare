using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>A line proposed by the wizard, built with its stops, and taken back (issue #715), on a real ECS world.</summary>
    public class LineWizardBuildTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("line wizard");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, GameCalendar.ToMilliseconds(2027, 4, 14, 12)));
            TransportRules.Current = null;
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            TransportRules.Current = null;
        }

        SimClock Clock
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>();
            }
        }

        /// <summary>A street 1,200 m long from west to east, a bus depot beside it, and the traffic on it.</summary>
        Entity City(bool traffic = true)
        {
            var lanes = m_World.CreateSystemManaged<LaneNetworkSystem>();
            var sim = m_World.CreateSystemManaged<TrafficSystem>();
            new BuildRoadCommand(Bezier3.Line(new float3(-600, 0, 0), new float3(600, 0, 0)), Lanes.RoadPresets.Get(Lanes.RoadPresets.LocalStreetParking)).Apply(Em, 0);
            RoadWorksSystem.FinishAll(Em);
            var depot = new PlaceTransportFacilityCommand("bus.depot", new float3(0, 0, 60), math.PI, 0, editor: false);
            depot.Apply(Em, 0);
            Assert.That(depot.Placed, Is.Not.EqualTo(Entity.Null), depot.Reason);
            if (traffic)
            {
                lanes.Update();
                sim.Update();
            }

            return depot.Placed;
        }

        static WizardRequest Request(Entity depot) => new WizardRequest { Depot = depot, Kind = TransitMode.Bus, Start = new float3(-500, 0, 0), End = new float3(500, 0, 0) };

        int Stops => TransportEditor.Facilities(Em).Count(f => TransportCatalog.Type(f.facility.Type.ToString()).Kind == TransportFacilityKind.BusStop);

        [Test]
        public void AStreetGetsALineThereAndBackWithStopsOnBothSides()
        {
            Entity depot = City();
            WizardPlan plan = TransportEditor.PlanLine(Em, Request(depot));
            Assert.That(plan.Reason, Is.Null);
            Assert.That(plan.Stops.Out.Count, Is.GreaterThanOrEqualTo(3), "a kilometre at 400 m");
            Assert.That(plan.Stops.Back.Count, Is.GreaterThanOrEqualTo(3));
            Assert.That(plan.Stops.Out.All(s => s.At.z < 0f), Is.True, "east on the south side: " + string.Join(" ", plan.Stops.Out.Select(s => s.At)));
            Assert.That(plan.Stops.Back.All(s => s.At.z > 0f), Is.True, "west on the north side: " + string.Join(" ", plan.Stops.Back.Select(s => s.At)));
            Assert.That(plan.Figures.RoundKm, Is.GreaterThan(1.9).And.LessThan(3.0));
            Assert.That(plan.Figures.Vehicles, Is.GreaterThan(0));

            AddBusLineCommand line = AddBusLineCommand.FromPlan(plan, editor: false);
            Assert.That(line.Validate(), Is.Null);
            line.Apply(Em, 0);
            Assert.That(line.Line, Is.Not.EqualTo(Entity.Null), line.Reason);
            Assert.That(Stops, Is.EqualTo(plan.Stops.NewStops));
            Assert.That(line.CostCents, Is.EqualTo(plan.Figures.StopsCents), "the price shown is the price paid");
            BusLine built = Em.GetComponentData<BusLine>(line.Line);
            Assert.That((LineShape)built.Shape, Is.EqualTo(LineShape.TwoWay));
            Assert.That(Em.GetBuffer<BusLineStop>(line.Line).Length, Is.EqualTo(plan.Stops.Out.Count));
            Assert.That(Em.GetBuffer<BusLineReturnStop>(line.Line).Length, Is.EqualTo(plan.Stops.Back.Count));

            // A second line along the same street needs no new stop.
            WizardPlan again = TransportEditor.PlanLine(Em, Request(depot));
            Assert.That(again.Stops.NewStops, Is.Zero, again.Reason);
        }

        [Test]
        public void TheNearestConnectedDepotIsChosenWhenNoneIs()
        {
            Entity depot = City();
            WizardPlan plan = TransportEditor.PlanLine(Em, Request(Entity.Null));
            Assert.That(plan.Reason, Is.Null);
            Assert.That(plan.Depot, Is.EqualTo(depot));
        }

        [Test]
        public void ADepotWithNoWayToTheLineIsRefused()
        {
            City();
            new BuildRoadCommand(Bezier3.Line(new float3(-300, 0, 900), new float3(300, 0, 900)), Lanes.RoadPresets.Get(Lanes.RoadPresets.LocalStreetParking)).Apply(Em, 0);
            RoadWorksSystem.FinishAll(Em);
            var away = new PlaceTransportFacilityCommand("bus.depot", new float3(0, 0, 960), math.PI, 0, editor: false);
            away.Apply(Em, 0);
            Assert.That(away.Placed, Is.Not.EqualTo(Entity.Null), away.Reason);
            m_World.GetExistingSystemManaged<LaneNetworkSystem>().Update();
            m_World.GetExistingSystemManaged<TrafficSystem>().Update();
            WizardPlan plan = TransportEditor.PlanLine(Em, Request(away.Placed));
            Assert.That(plan.Ready, Is.False);
            Assert.That(plan.DepotFails, Is.True);
            Assert.That(AddBusLineCommand.FromPlan(plan, false), Is.Null);
        }

        [Test]
        public void ALineThatCannotOpenLeavesNoStopBehind()
        {
            Entity depot = City(traffic: false);
            float3 at = Em.GetComponentData<TransportFacility>(depot).Position;
            // More buses than the depot holds: refused after the stops were placed.
            var line = new AddBusLineCommand(at, new[] { new float3(-200, 0, -8), new float3(200, 0, -8) }, new[] { new float3(200, 0, 8), new float3(-200, 0, 8) }, "bus.stop",
                new[] { new float3(-200, 0, -8), new float3(200, 0, -8), new float3(200, 0, 8), new float3(-200, 0, 8) }, new[] { 0, 1, 2, 3 }, 1000, 4f, false, kind: TransitMode.Bus);
            line.Apply(Em, 0);
            Assert.That(line.Line, Is.EqualTo(Entity.Null));
            Assert.That(line.Reason, Is.Not.Null);
            Assert.That(Stops, Is.Zero);
            Assert.That(line.CostCents, Is.Zero);

            // A stop with no street beside it: nothing either.
            var far = new AddBusLineCommand(at, new[] { new float3(-200, 0, -8), new float3(200, 0, 500) }, null, "bus.stop",
                new[] { new float3(-200, 0, -8), new float3(200, 0, 500) }, new[] { 0, 1 }, 1, 4f, false, kind: TransitMode.Bus);
            far.Apply(Em, 0);
            Assert.That(far.Line, Is.EqualTo(Entity.Null));
            Assert.That(Stops, Is.Zero);
        }

        [Test]
        public void UndoTakesTheLineAndItsStopsBackOnceForItsBuilderOnly()
        {
            Entity depot = City();
            AddBusLineCommand line = AddBusLineCommand.FromPlan(TransportEditor.PlanLine(Em, Request(depot)), false);
            line.Apply(Em, Clock.Tick);
            Assert.That(line.Line, Is.Not.EqualTo(Entity.Null), line.Reason);
            UndoLedger.Note(Em, line, 0);

            UndoEntry<UndoBuildCommand> entry = BuildUndo.EntryFor(line, Clock.CalendarMs, Clock.Tick, 0.0);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.TransitLine));
            Assert.That(entry.CostCents, Is.EqualTo(line.CostCents));
            UndoBuildCommand forged = UndoBuildCommand.ForTransitLine(Clock.CalendarMs, Clock.Tick, line.Number, new float3[0]);
            forged.Apply(Em, Clock.Tick);
            Assert.That(forged.Undone, Is.Zero, "a line is named by its number: only with a proof");

            entry.Inverse.Apply(Em, Clock.Tick);
            Assert.That(entry.Inverse.Undone, Is.EqualTo(1), entry.Inverse.Reason);
            Assert.That(entry.Inverse.RefundCents, Is.EqualTo(line.CostCents));
            Assert.That(TransportEditor.Lines(Em), Is.Empty);
            Assert.That(Stops, Is.Zero);
        }

        [Test]
        public void UndoLeavesAStopAnotherLineUsesNow()
        {
            Entity depot = City();
            AddBusLineCommand first = AddBusLineCommand.FromPlan(TransportEditor.PlanLine(Em, Request(depot)), false);
            first.Apply(Em, Clock.Tick);
            UndoLedger.Note(Em, first, 0);
            AddBusLineCommand second = AddBusLineCommand.FromPlan(TransportEditor.PlanLine(Em, Request(depot)), false);
            second.Apply(Em, Clock.Tick);
            Assert.That(second.Line, Is.Not.EqualTo(Entity.Null), second.Reason);
            int stops = Stops;
            UndoBuildCommand undo = BuildUndo.EntryFor(first, Clock.CalendarMs, Clock.Tick, 0.0).Inverse;
            undo.Apply(Em, Clock.Tick);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(TransportEditor.Lines(Em).Count, Is.EqualTo(1));
            Assert.That(Stops, Is.EqualTo(stops), "the other line calls at them all, both ways");
            Assert.That(undo.RefundCents, Is.Zero);
        }

        [Test]
        public void TheRidersThatPayForItAreAtTheFareInForce()
        {
            Entity depot = City();
            long before = TransportEditor.PlanLine(Em, Request(depot)).Figures.BreakEvenRiders;
            Assert.That(before, Is.GreaterThan(0));
            long single = TransitRules.Current.Fares.SingleFor(0f);
            new SetTransitFaresCommand(new FarePolicy { Custom = true, SingleCents = single * 4 }, editor: false, approved: true).Apply(Em, 0);
            Assert.That(FareState.Effective(Em, TransitRules.Current.Fares).SingleFor(0f), Is.EqualTo(single * 4));
            Assert.That(TransportEditor.PlanLine(Em, Request(depot)).Figures.BreakEvenRiders, Is.LessThan(before), "the player's fare, not the rules'");
        }

        [Test]
        public void ItNeedsThePermissionForStopsOnlyWhenItBringsSome()
        {
            var ends = new[] { new float3(10, 0, 0), new float3(20, 0, 0) };
            Assert.That(CommandPermissions.AllFor(new AddBusLineCommand(float3.zero, ends, 2, 15f, false), Em), Is.EqualTo(new[] { Permissions.TransportLines }));
            var brings = new AddBusLineCommand(float3.zero, ends, null, "bus.stop", ends, new[] { 0, 1 }, 2, 4f, false);
            Assert.That(CommandPermissions.AllFor(brings, Em), Is.EqualTo(new[] { Permissions.TransportLines, Permissions.TransportFacilities }));
        }

        [Test]
        public void OnTheRegionsNetworkAPlayedRegionOpensAndUndoesIt()
        {
            // Issue #1408: the region's depots and stops are its president's, not the town's, with a line of the wizard's too.
            Entity depot = City();
            IReadOnlyDictionary<string, object> Map(params (string key, object value)[] e) => e.ToDictionary(x => x.key, x => x.value);
            IReadOnlyList<object> List(params object[] items) => items;
            GovernanceDefinition region = GovernanceReader.Read(new DataTable(Map(
                ("id", "region"),
                ("levels", List(Map(("id", "region"), ("kind", "region")), Map(("id", "town"), ("kind", "municipality"), ("parent", "region")))),
                ("bodies", List(Map(("id", "council"), ("level", "town")))),
                ("offices", List(
                    Map(("id", "president"), ("level", "region"), ("filled_by", "election"), ("head", true), ("playable", true), ("permissions", List("region.networks"))),
                    Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"), ("permissions", List("transport.*"))))),
                ("opposition_office", "mayor")), "test"), "test");
            try
            {
                GovernanceSession.Start(region, VacancyPolicy.Ai);
                Assert.That(GovernanceSession.Region.Take(1, "president"), Is.True); // the region has a government of its own (#1409)
                Assert.That(RegionalNetworks.Played, Is.True);

                var ends = new[] { new float3(-200, 0, -8), new float3(200, 0, -8) };
                var line = new AddBusLineCommand(Em.GetComponentData<TransportFacility>(depot).Position, ends, null, "bus.stop", ends, new[] { 0, 1 }, 2, 4f, false);
                UndoBuildCommand undo = UndoBuildCommand.ForTransitLine(0, 0, 1, ends);
                Assert.That(CommandPermissions.AllFor(line, Em), Has.No.Member(Permissions.RegionNetworks), "the town's buses stay the town's");

                TransportRules.Current = new TransportRules { BusOwner = TransportOwner.Regional };
                Assert.That(CommandPermissions.AllFor(line, Em), Is.All.EqualTo(Permissions.RegionNetworks));
                Assert.That(CommandPermissions.AllFor(undo, Em), Has.Member(Permissions.RegionNetworks));
                Assert.That(CommandPermissions.AllFor(undo, Em), Has.No.Member(Permissions.TransportRemove));
            }
            finally
            {
                GovernanceSession.EndGame();
            }
        }

        [Test]
        public void NewStopsThatAreNoStopOfTheLineAreRefused()
        {
            var ends = new[] { new float3(10, 0, 0), new float3(20, 0, 0) };
            string Problem(params int[] at) => new AddBusLineCommand(float3.zero, ends, ends, "bus.stop", new float3[at.Length], at, 2, 4f, false).Validate();
            Assert.That(Problem(0, 3), Is.Null);
            Assert.That(Problem(0, 4), Is.Not.Null, "past the last stop");
            Assert.That(Problem(-1), Is.Not.Null);
            Assert.That(Problem(1, 1), Is.Not.Null, "one place twice");
        }

        [Test]
        public void AProposalKeepsTheWayBackAndTheNewStops()
        {
            var line = new AddBusLineCommand(new float3(1, 2, 3), new[] { new float3(10, 0, 0), new float3(20, 0, 0) }, new[] { new float3(20, 0, 9), new float3(10, 0, 9) }, "bus.stop",
                new[] { new float3(20, 0, 1), new float3(10, 0, 8) }, new[] { 1, 3 }, 4, 4f, false, kind: TransitMode.Trolleybus);
            AddBusLineCommand back = RoundTrip(line);
            Assert.That(back.ThereAndBack, Is.True);
            Assert.That(back.Return, Is.EqualTo(line.Return));
            Assert.That(back.NewStopType, Is.EqualTo("bus.stop"));
            Assert.That(back.NewStops, Is.EqualTo(line.NewStops));
            Assert.That(back.NewStopAt, Is.EqualTo(line.NewStopAt));
            Assert.That(back.Kind, Is.EqualTo(TransitMode.Trolleybus));
            Assert.That(back.AsApproved().NewStops, Is.EqualTo(line.NewStops));

            // A line of named stops is written as before (layout 3), so what an older game saved reads the same.
            AddBusLineCommand plain = RoundTrip(new AddBusLineCommand(float3.zero, line.Stops, 2, 15f, false));
            Assert.That(plain.ThereAndBack, Is.False);
            Assert.That(plain.NewStops, Is.Empty);
        }

        static AddBusLineCommand RoundTrip(AddBusLineCommand command)
        {
            var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) command.WritePayload(o);
            bytes.Position = 0;
            var read = (AddBusLineCommand)ProposalPayloads.Reader("transport.line")(new BinaryReader(bytes));
            Assert.That(bytes.Position, Is.EqualTo(bytes.Length));
            return read;
        }
    }
}
