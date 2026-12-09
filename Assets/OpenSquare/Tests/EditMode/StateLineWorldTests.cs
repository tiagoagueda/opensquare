using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The lines the state runs at the town's request (issue #893) on a real ECS world: the national operator opens
    /// one on the state's commuter railway at the frequency granted, changes it as a new request is granted, and the
    /// town may not change it itself.
    /// </summary>
    public class StateLineWorldTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("State line test world");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, GameCalendar.ToMilliseconds(2027, 4, 14, 12)));
            TransportRules.Current = null;
            RailRules.Current = null;
            TransportRules.GodMode = false;
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            TransportRules.Current = null;
            RailRules.Current = null;
        }

        void Apply(ISimCommand command)
        {
            command.Apply(Em, 0);
            RoadWorksSystem.FinishAll(Em);
        }

        /// <summary>The state owns commuter rail, its depots and its stations, as the default rules have it.</summary>
        static void StateOwnsCommuterRail(bool state = true)
        {
            RailRules rail = RailRules.Default();
            rail.SetOwner(RailKind.Commuter, state ? TransportOwner.State : TransportOwner.Municipal);
            RailRules.Current = rail;
            TransportRules transport = TransportRules.Default();
            transport.RailOwner = state ? TransportOwner.State : TransportOwner.Municipal;
            TransportRules.Current = transport;
        }

        [Test]
        public void TheTownMayNotChangeALineTheStateRuns()
        {
            Entity e = Em.CreateEntity(typeof(BusLine));
            Em.SetComponentData(e, new BusLine { Number = 4, Buses = 2, Operator = new FixedString32Bytes(TransitOperator.NationalId) });

            var fewer = new SetBusLineBusesCommand(4, 1);
            Apply(fewer);
            Assert.That(fewer.Reason, Does.Contain("ask the state"));
            Assert.That(Em.GetComponentData<BusLine>(e).Buses, Is.EqualTo(2));

            var stops = new SetBusLineStopsCommand(4, new[] { new float3(0, 0, 0), new float3(100, 0, 0) });
            Apply(stops);
            Assert.That(stops.Reason, Does.Contain("ask the state"));

            var timetable = new SetBusLineTimetableCommand(4, Timetable.Every(600));
            Apply(timetable);
            Assert.That(timetable.Reason, Does.Contain("ask the state"));

            var close = new RemoveBusLineCommand(4);
            Apply(close);
            Assert.That(close.Removed, Is.False);
            Assert.That(Em.Exists(e), Is.True, "the state closes its own lines");

            var service = new SetBusLineServiceCommand(4, peakMinutes: 5);
            Apply(service);
            Assert.That(service.Reason, Does.Contain("ask the state"));

            // A town line may not be handed to the national operator.
            Entity town = Em.CreateEntity(typeof(BusLine));
            Em.SetComponentData(town, new BusLine { Number = 5, Buses = 1, Operator = new FixedString32Bytes(TransitOperator.MunicipalId) });
            var hand = new SetBusLineServiceCommand(5, operatorId: TransitOperator.NationalId);
            Apply(hand);
            Assert.That(hand.Reason, Does.Contain("national operator"));
            Assert.That(Em.GetComponentData<BusLine>(town).OperatorId, Is.EqualTo(TransitOperator.MunicipalId));

            // In god mode the player is the state.
            try
            {
                TransportRules.GodMode = true;
                Assert.That(TransportEditor.StateLineReason(Em, 4), Is.Null);
            }
            finally
            {
                TransportRules.GodMode = false;
            }
        }

        [Test]
        public void TheNationalOperatorRunsAGrantedLineAtTheFrequencyAskedAndChangesItOnANewGrant()
        {
            StateOwnsCommuterRail();
            var lanes = m_World.CreateSystemManaged<LaneNetworkSystem>();
            var traffic = m_World.CreateSystemManaged<TrafficSystem>();
            string commuter = RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current);
            Apply(new BuildRoadCommand(Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0)), Lanes.RoadPresets.Get(commuter)));
            lanes.Update();
            traffic.Update();

            float3 Beside(string type, float3 near)
            {
                Assert.That(TransportEditor.BesideNearestRoad(Em, TransportCatalog.Type(type), near, 80f, out float3 at, out float yaw), Is.True);
                var c = new PlaceTransportFacilityCommand(type, at, yaw, 0, editor: true);   // the state's hand
                Apply(c);
                Assert.That(c.Placed, Is.Not.EqualTo(Entity.Null), c.Reason);
                return Em.GetComponentData<TransportFacility>(c.Placed).Position;
            }

            float3 depot = Beside("rail.depot", new float3(-250, 0, -40));
            float3 west = Beside("rail.station", new float3(-60, 0, 30));
            float3 east = Beside("rail.station", new float3(250, 0, 30));
            Assert.That(TransportEditor.StateLineKinds(), Has.Member(TransitMode.CommuterRail));
            Assert.That(TransportEditor.StateLineKinds(), Has.No.Member(TransitMode.Metro), "the metro is the town's");

            // What a request is checked for.
            Assert.That(TransportEditor.StateLineCheck(Em, depot, new[] { west, east }, TransitMode.CommuterRail, 30, 0, out _, out _, out TransitVehicleType train), Is.Null);
            Assert.That(train, Is.Not.Null);
            Assert.That(TransportEditor.StateLineCheck(Em, depot, new[] { west }, TransitMode.CommuterRail, 30, 0, out _, out _, out _), Does.Contain("two"));
            Assert.That(TransportEditor.StateLineCheck(Em, depot, new[] { west, new float3(0, 0, 900) }, TransitMode.CommuterRail, 30, 0, out _, out _, out _),
                Does.Contain("stands"));
            Assert.That(TransportEditor.StateLineCheck(Em, depot, new[] { west, east }, TransitMode.Metro, 30, 0, out _, out _, out _), Does.Contain("kind"));

            // Granted: the national operator opens it.
            int number = TransportEditor.OpenStateLine(Em, depot, new[] { west, east }, TransitMode.CommuterRail, 30, 0, out string reason, out long cost);
            Assert.That(number, Is.GreaterThan(0), reason);
            Assert.That(cost, Is.GreaterThan(0));
            Entity line = TransportEditor.FindLine(Em, number);
            BusLine opened = Em.GetComponentData<BusLine>(line);
            Assert.That(opened.OperatorId, Is.EqualTo(TransitOperator.NationalId));
            Assert.That(opened.Mode, Is.EqualTo(TransitMode.CommuterRail));
            Assert.That(opened.Buses, Is.GreaterThanOrEqualTo(1));
            Assert.That(TransportSystem.PaidByCity(opened.OperatorId), Is.False, "the state buys the trains and pays to run them");
            Assert.That(BusLinePeriod.ToTimetable(Em.GetBuffer<BusLinePeriod>(line)).PeakHeadwaySeconds, Is.EqualTo(30 * 60));
            Assert.That(TransportEditor.StateLineReason(Em, number), Is.Not.Null);

            // A change granted: the same line, more often.
            Assert.That(TransportEditor.OpenStateLine(Em, depot, new[] { west, east }, TransitMode.CommuterRail, 15, number, out reason, out _), Is.EqualTo(number), reason);
            Assert.That(BusLinePeriod.ToTimetable(Em.GetBuffer<BusLinePeriod>(TransportEditor.FindLine(Em, number))).PeakHeadwaySeconds, Is.EqualTo(15 * 60));

            // And another: more trains at the weekday rush hours.
            Assert.That(TransportEditor.OpenStateLine(Em, depot, new[] { west, east }, TransitMode.CommuterRail, 30, number, out reason, out _, 10), Is.EqualTo(number), reason);
            Timetable rush = BusLinePeriod.ToTimetable(Em.GetBuffer<BusLinePeriod>(TransportEditor.FindLine(Em, number)));
            Assert.That(StateLinePlan.HeadwayOf(rush), Is.EqualTo(30));
            Assert.That(StateLinePlan.PeakOf(rush), Is.EqualTo(10));
            Assert.That(TransportEditor.StateLineCheck(Em, depot, new[] { west, east }, TransitMode.CommuterRail, 30, number, out _, out _, out _, 60), Does.Contain("rush hours"));
            Assert.That(TransportEditor.StateLineCheck(Em, depot, new[] { west, east }, TransitMode.CommuterRail, 30, number + 1, out _, out _, out _), Does.Contain("no such line"));

            // Stations of the town's are not the state's to call at.
            StateOwnsCommuterRail(false);
            Assert.That(TransportEditor.StateLineCheck(Em, depot, new[] { west, east }, TransitMode.CommuterRail, 30, 0, out _, out _, out _), Does.Contain("depot"));
        }

        [Test]
        public void AWaitingRequestKeepsItsRushHoursInSavesAndReadsOlderOnes()
        {
            var asked = new StateLineCommand(new float3(1, 2, 3), new[] { new float3(4, 5, 6), new float3(7, 8, 9) }, TransitMode.CommuterRail, 30, 4, 10);
            var bytes = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) asked.WritePayload(w);
            var reader = Core.Politics.ProposalPayloads.Reader("state.line");
            Assert.That(reader, Is.Not.Null);
            var back = (StateLineCommand)reader(new System.IO.BinaryReader(new System.IO.MemoryStream(bytes.ToArray())));
            Assert.That(back.Stations.Length, Is.EqualTo(2));
            Assert.That(back.HeadwayMinutes, Is.EqualTo(30));
            Assert.That(back.Replaces, Is.EqualTo(4));
            Assert.That(back.PeakMinutes, Is.EqualTo(10));

            // A payload saved before the rush hours ends after the line it replaces.
            byte[] older = bytes.ToArray();
            System.Array.Resize(ref older, older.Length - 4);
            var old = (StateLineCommand)reader(new System.IO.BinaryReader(new System.IO.MemoryStream(older)));
            Assert.That(old.Replaces, Is.EqualTo(4));
            Assert.That(old.PeakMinutes, Is.EqualTo(0));
        }
    }
}
