using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Platforms in the street with the traffic and the lines running (#1322): cars slow in the tapers beside them, and
    /// they are as long as the longest tram that calls. The lanes, the bays and the wires are tested without the traffic in
    /// <see cref="TramStopShapeTests"/> and <see cref="ContactWireLineTests"/>.
    /// </summary>
    public class TramPlatformTests
    {
        [Test]
        public void ACarSlowsForTheTapersBesideACapeAndSpeedsUpBetweenThem([Values(false, true)] bool burst)
        {
            var input = new NetworkInput();
            foreach (float x in new[] { -300f, 0f, 400f }) input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, 0f) });
            for (int s = 0; s < 2; s++)
            {
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(s + 1), Start = s, End = s + 1, Curve = Bezier3.Line(input.Nodes[s].Position, input.Nodes[s + 1].Position), Section = RoadPresets.Get(RoadPresets.TramStreet) });
            }

            input.ShapeJunctions();
            input.Segments[1].Stops = new List<StopOnStreet> { new StopOnStreet { Id = 9, T = 0.5f, Across = 4f, Length = 60f } };
            var sim = new TrafficSim(TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network) { BurstMovement = burst };
            Lane lane = sim.Network.Lanes.Single(l => l.Kind == LaneKind.Driving && l.Curves != null && l.Curves.Count > 0);
            SpeedStretch first = lane.Curves[0], last = lane.Curves[1];
            int car = sim.AddTrip(TravelMode.Car, lane.Id, 22f, lane.Id, lane.Length - 8f, 0);
            Assert.That(car, Is.GreaterThanOrEqualTo(0));
            float before = 0f, between = 0f;
            for (int i = 0; i < 120 * SimConstants.TicksPerSecond && sim.ActiveCount + sim.PendingCount > 0; i++)
            {
                sim.Step(sim.Tick + 1);
                if (sim.ActiveCount == 0) continue;
                TrafficAgent agent = sim.Agents[car];
                float at = agent.Distance, speed = agent.Speed;
                if (at < first.From) before = math.max(before, speed);
                if (at > first.To && at < last.From) between = math.max(between, speed);
                if (at > first.From + 1f && at < first.To) Assert.That(speed, Is.LessThanOrEqualTo(first.Speed + 0.5f), "at " + at);
                if (at > last.From + 1f && at < last.To) Assert.That(speed, Is.LessThanOrEqualTo(last.Speed + 0.5f), "at " + at);
            }

            Assert.That(sim.Stats.Arrived, Is.EqualTo(1));
            Assert.That(before, Is.GreaterThan(first.Speed + 1.5f));
            Assert.That(between, Is.GreaterThan(first.Speed + 0.5f));
        }

        [Test]
        public void APlatformGrowsWithTheLongestTramOfItsLines()
        {
            TransitVehicleType tram = null;
            float usual = 0f;
            using var w = new TrafficTestWorld("Platforms");
            try
            {
                w.Apply(new BuildRoadCommand(Bezier3.Line(new float3(-500, 0, 0), new float3(500, 0, 0)), RoadPresets.Get(RoadPresets.TramAvenue)));
                Assert.That(TransportEditor.BesideNearestRoad(w.Em, TransportCatalog.Type("tram.depot"), new float3(-350, 0, 60), 80f, out float3 depotAt, out float yaw), Is.True);
                Place(w, "tram.depot", depotAt, yaw);
                Entity central = Place(w, "bus.stop", new float3(-150, 0, 0.5f), 0f), far = Place(w, "bus.stop", new float3(200, 0, 0.5f), 0f);
                Entity unserved = Place(w, "bus.stop", new float3(20, 0, 0.5f), 0f);
                Assert.That(TransportEditor.StopForm(w.Em, central), Is.EqualTo(TramStopForm.CentralPlatform));
                w.Step();
                Assert.That(LengthOf(w, central), Is.EqualTo(30f), "no line yet");

                var line = new AddBusLineCommand(depotAt, new[] { At(w, central), At(w, far) }, 1, kind: TransitMode.Tram);
                w.Apply(line);
                Assert.That(line.Line, Is.Not.EqualTo(Entity.Null), line.Reason);
                tram = TransitVehicleCatalog.Type(w.Em.GetComponentData<BusLine>(line.Line).VehicleTypeId);
                usual = tram.LengthMetres;
                tram.LengthMetres = 24f;
                TransportEditor.Touch(w.Em);
                w.Step();
                Assert.That(LengthOf(w, central), Is.EqualTo(30f), "never shorter than its model");
                ulong stamp = LaneNetworkSystem.Get(w.Em).StreetStopStamp;

                tram.LengthMetres = 43f;
                TransportEditor.Touch(w.Em);
                w.Step();
                Assert.That(LengthOf(w, central), Is.EqualTo(45f));
                Assert.That(LengthOf(w, far), Is.EqualTo(45f));
                Assert.That(LengthOf(w, unserved), Is.EqualTo(30f), "no tram calls here");
                Assert.That(LaneNetworkSystem.Get(w.Em).StreetStopStamp, Is.Not.EqualTo(stamp), "the lanes are built round the longer platform");
                BusService.Line run = w.Transport.Buses.LineByNumber(line.Number);
                Lane track = w.Traffic.Sim.Network.Lanes[run.Round[0].Lane];
                Assert.That(math.abs(track.Path.PointAt(run.Round[0].Distance).x - At(w, central).x), Is.EqualTo(run.Profile.Length * 0.5f).Within(0.5f), "it stands along the platform, its middle at the stop's");
            }
            finally
            {
                if (tram != null) tram.LengthMetres = usual;
            }
        }

        static float LengthOf(TrafficTestWorld w, Entity stop)
        {
            ulong id = OpenSquare.Core.Saving.PersistentIds.Of(w.Em, stop);
            return TransportEditor.StopsInStreets(w.Em).Values.SelectMany(s => s).Single(s => s.Id == id).Platform;
        }

        static float3 At(TrafficTestWorld w, Entity e) => w.Em.GetComponentData<TransportFacility>(e).Position;

        static Entity Place(TrafficTestWorld w, string type, float3 at, float yaw)
        {
            var c = new PlaceTransportFacilityCommand(type, at, yaw, 0, editor: true);
            w.Apply(c);
            Assert.That(c.Placed, Is.Not.EqualTo(Entity.Null), c.Reason);
            return c.Placed;
        }
    }
}
