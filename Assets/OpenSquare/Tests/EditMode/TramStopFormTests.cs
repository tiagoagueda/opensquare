using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Tram stops of every form placed with the stop tool on the tram avenue (#1262), read
    /// back from where they stand, and who calls at them: buses only at those on the
    /// pavement, never at a tram's island, cape or central platform (#1271).
    /// </summary>
    public class TramStopFormTests
    {
        [SetUp]
        [TearDown]
        public void Reset() => TransportRules.Current = null;

        static Entity Place(TrafficTestWorld w, string type, float3 at, float yaw = 0f)
        {
            var c = new PlaceTransportFacilityCommand(type, at, yaw, 0, editor: true);
            w.Apply(c);
            Assert.That(c.Placed, Is.Not.EqualTo(Entity.Null), type + " at " + at + ": " + c.Reason);
            return c.Placed;
        }

        static float3 At(TrafficTestWorld w, Entity e) => w.Em.GetComponentData<TransportFacility>(e).Position;

        [Test]
        public void TheCursorAcrossTheAvenuePicksTheFormAndBusesCallOnlyAtThePavement()
        {
            using var w = new TrafficTestWorld("Tram stop forms");
            // Along +X: the street's right is -Z, so a cursor at z = -d is d metres right of the centre line.
            w.Apply(new BuildRoadCommand(Bezier3.Line(new float3(-500, 0, 0), new float3(500, 0, 0)),
                Lanes.RoadPresets.Get(Lanes.RoadPresets.TramAvenue)));

            Entity kerbside = Place(w, "bus.stop", new float3(-360, 0, -14.5f));
            Entity cape = Place(w, "bus.stop", new float3(-180, 0, 8f));
            Entity island = Place(w, "bus.stop", new float3(0, 0, -4.5f));
            Entity central = Place(w, "bus.stop", new float3(180, 0, -0.5f));
            Entity farKerb = Place(w, "bus.stop", new float3(360, 0, 14.5f));

            Assert.That(TransportEditor.StopForm(w.Em, kerbside), Is.EqualTo(TramStopForm.Kerbside));
            Assert.That(TransportEditor.StopForm(w.Em, farKerb), Is.EqualTo(TramStopForm.Kerbside));
            Assert.That(TransportEditor.StopForm(w.Em, cape), Is.EqualTo(TramStopForm.Cape));
            Assert.That(TransportEditor.StopForm(w.Em, island), Is.EqualTo(TramStopForm.SideIsland));
            Assert.That(TransportEditor.StopForm(w.Em, central), Is.EqualTo(TramStopForm.CentralPlatform));
            Assert.That(math.abs(At(w, central).z), Is.LessThan(0.05f), "the central platform stands on the centre line");
            Assert.That(math.abs(At(w, cape).z), Is.EqualTo((3.2f + 10.3f) * 0.5f).Within(0.05f), "the middle of the cape");

            foreach (Entity e in new[] { kerbside, cape, island, central, farKerb })
            {
                Assert.That(TransportEditor.BesideTramTrack(w.Em, e), Is.True, "trams call at every form");
            }

            Assert.That(TransportEditor.BusesCallAt(w.Em, kerbside), Is.True);
            Assert.That(TransportEditor.BusesCallAt(w.Em, farKerb), Is.True);
            Assert.That(TransportEditor.BusesCallAt(w.Em, cape), Is.False);
            Assert.That(TransportEditor.BusesCallAt(w.Em, island), Is.False);
            Assert.That(TransportEditor.BusesCallAt(w.Em, central), Is.False);

            // A bus line through a cape is refused with the cape's reason; along the kerbside stops it runs.
            TransportFacilityType depotType = TransportCatalog.Type("bus.depot");
            Assert.That(TransportEditor.BesideNearestRoad(w.Em, depotType, new float3(0, 0, 60), 80f, out float3 depotAt, out float depotYaw), Is.True);
            Entity depot = Place(w, "bus.depot", depotAt, depotYaw);
            float3 gate = At(w, depot);
            Entity refused = TransportEditor.AddLine(w.Em, gate, new[] { At(w, kerbside), At(w, cape) }, 1, 3f, true, out string reason, TransitMode.Bus);
            Assert.That(refused, Is.EqualTo(Entity.Null));
            Assert.That(reason, Is.EqualTo("Only trams call at a boarding cape: it stands where buses would drive."));
            refused = TransportEditor.AddLine(w.Em, gate, new[] { At(w, kerbside), At(w, island) }, 1, 3f, true, out reason, TransitMode.Bus);
            Assert.That(reason, Is.EqualTo("Only trams call at a stop on an island in the street."));
            Entity line = TransportEditor.AddLine(w.Em, gate, new[] { At(w, kerbside), At(w, farKerb) }, 1, 3f, true, out reason, TransitMode.Bus);
            Assert.That(line, Is.Not.EqualTo(Entity.Null), reason);
        }

        [Test]
        public void TheLanesAreBuiltRoundAStopWhenItIsPlacedAndBackWhenItGoes()
        {
            using var w = new TrafficTestWorld("Tram stop lanes");
            w.Apply(new BuildRoadCommand(Bezier3.Line(new float3(-200, 0, 0), new float3(200, 0, 0)),
                Lanes.RoadPresets.Get(Lanes.RoadPresets.TramAvenue)));
            Assert.That(Shapes(w), Is.EqualTo(0));
            Assert.That(LaneNetworkSystem.Get(w.Em).StreetStopStamp, Is.EqualTo(0UL));

            // At the kerb nothing moves; the lanes are not built again for it.
            Place(w, "bus.stop", new float3(-100, 0, -14.5f));
            Lanes.LaneNetwork before = LaneNetworkSystem.Get(w.Em).Network;
            Assert.That(Shapes(w), Is.EqualTo(0));
            Assert.That(LaneNetworkSystem.Get(w.Em).Network, Is.SameAs(before));

            Entity cape = Place(w, "bus.stop", new float3(0, 0, -8f));
            Assert.That(Shapes(w), Is.EqualTo(1), "the cape");
            Assert.That(Lanes.TrafficNetworkAdapter.Build(LaneNetworkSystem.Get(w.Em).Network).Network.SharedStretches.Count, Is.EqualTo(1));
            Lanes.LaneNetwork round = LaneNetworkSystem.Get(w.Em).Network;
            Assert.That(round.Lanes.Length, Is.EqualTo(before.Lanes.Length), "the same lanes");

            TransportEditor.Remove(w.Em, cape);
            Assert.That(Shapes(w), Is.EqualTo(0), "gone with the stop");
        }

        /// <summary>The streets the lanes are built round a stop on, after a tick.</summary>
        static int Shapes(TrafficTestWorld w)
        {
            w.Step();
            int count = 0;
            foreach (TramStopShape shape in LaneNetworkSystem.Get(w.Em).Network.StopShapes ?? new TramStopShape[0])
            {
                if (shape != null) count++;
            }

            return count;
        }
    }
}
