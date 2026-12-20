using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Lines running with a stop for each way (#1321): the vehicles call at the stop on their own side, riders board there
    /// the right way, and stops built or pulled down across the street, and older saves, keep vehicles and riders. Which stop
    /// and side is chosen is tested without the traffic in <see cref="WayBackStopsTests"/>.
    /// </summary>
    public class WayBackServiceTests
    {
        static readonly long Noon = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        static TrafficNetwork Street()
        {
            var input = new Lanes.NetworkInput();
            foreach (float x in new[] { -600f, 0f, 600f }) input.Nodes.Add(new Lanes.NetworkInput.Node { Position = new float3(x, 0f, 0f) });
            for (int s = 0; s < 2; s++)
            {
                input.Segments.Add(new Lanes.NetworkInput.Segment
                {
                    Key = (ulong)(s + 1), Start = s, End = s + 1, Curve = Bezier3.Line(input.Nodes[s].Position, input.Nodes[s + 1].Position),
                    Section = Lanes.RoadPresets.Get(Lanes.RoadPresets.TramAvenue),
                });
            }

            input.ShapeJunctions();
            return Lanes.TrafficNetworkAdapter.Build(Lanes.LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>Stops 2, 3 and 4 on the south kerb (eastwards); with <paramref name="pairs"/>, 12, 13 and 14 across from them.</summary>
        static BusLineInput Line(string vehicle, bool pairs)
        {
            var line = new BusLineInput
            {
                Number = 1, Shape = LineShape.TwoWay, Timetable = Timetable.Every(180), VehicleType = vehicle, Depot = (1, new float2(-580f, -14.3f)), Buses = 2, ChoosesSides = true,
            };
            float[] at = { -400f, -100f, 400f };
            for (int i = 0; i < at.Length; i++)
            {
                line.Stops.Add((2 + i, new float2(at[i], -14.3f)));
                line.Across.Add(pairs ? (12 + i, new float2(at[i] + 20f, 14.3f)) : ((long, float2)?)null);
            }

            return line;
        }

        static void Run(TrafficSim sim, BusService service, int minutes, System.Action each = null)
        {
            for (int i = 0; i < minutes * 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                service.Update(sim.Tick, Noon);
                each?.Invoke();
            }
        }

        static Rider Goes(ulong trip, int from, int to)
        {
            var rider = new Rider { TripId = trip };
            rider.Legs.Add(new TransitLeg(1, from, to));
            return rider;
        }

        [Test]
        public void VehiclesCallAtTheStopOnTheirOwnSideAndRidersBoardThere([Values("tram.lowfloor", "bus.city")] string vehicle)
        {
            var sim = new TrafficSim(Street());
            var service = new BusService();
            service.Rebuild(sim, new[] { Line(vehicle, true) }, 0);
            BusService.Line line = service.Lines[0];
            Assert.That(line.Suspended, Is.False);
            Assert.That(line.Round.Select(p => p.Key), Is.EqualTo(new long[] { 2, 3, 4, 14, 13, 12 }));
            Assert.That(line.Termini, Is.EqualTo(new[] { 0, 3 }));
            Assert.That(line.OtherStop(1)?.Key, Is.EqualTo(13));
            Assert.That(service.Graph.StopOf(13), Is.Not.Null, "people walk to the stop for their way");

            // Back from the far end to the middle: from the stop across the street.
            service.AddRider(Goes(1, 3, 4), 0);
            var finished = new List<(Rider rider, bool arrived, ulong tick)>();
            var stood = new HashSet<long>();
            Run(sim, service, 40, () =>
            {
                finished.AddRange(service.TakeFinished());
                foreach (BusService.Run run in line.Runs)
                {
                    if (run.Agent >= 0 || run.At < 0 || run.Lane < 0) continue;
                    long stop = line.Round[run.At].Key;
                    stood.Add(stop);
                    Lane lane = sim.Network.Lanes[run.Lane];
                    if (sim.Tick <= run.ArrivedTick + 1) Assert.That(lane.Path.End.x > lane.Path.Start.x, Is.EqualTo(stop < 10), $"at stop {stop} on its own side");
                }
            });
            Assert.That(stood, Is.SupersetOf(new long[] { 2, 3, 4, 12, 13, 14 }));
            Assert.That(service.Stats.NoRoute, Is.EqualTo(0));
            Assert.That(finished.Count, Is.EqualTo(1));
            Assert.That(finished[0].arrived, Is.True);
        }

        [Test]
        public void VehiclesAndRidersStayWhenAStopIsBuiltOrPulledDownAcrossTheStreet()
        {
            var sim = new TrafficSim(Street());
            var service = new BusService();
            service.Rebuild(sim, new[] { Line("tram.lowfloor", false) }, 0);
            Assert.That(service.Lines[0].Round.Select(p => p.Key), Is.EqualTo(new long[] { 2, 3, 4, 3 }));
            Run(sim, service, 6);
            service.AddRider(Goes(1, 3, 0), sim.Tick); // at the middle stop, back to the first
            BusService.Run[] runs = service.Lines[0].Runs.ToArray();

            service.Rebuild(sim, new[] { Line("tram.lowfloor", true) }, sim.Tick);
            BusService.Line line = service.Lines[0];
            Assert.That(line.Runs, Is.EqualTo(runs), "the same trams, where they were");
            Assert.That(service.Queues.Waiting(1, 4), Is.EqualTo(1), "they wait across the street now");
            Assert.That(service.Queues.Queue(1, 4)[0].Leg.AlightAt, Is.EqualTo(0));
            Assert.That(service.Stats.RidersStranded, Is.EqualTo(0));

            service.Rebuild(sim, new[] { Line("tram.lowfloor", false) }, sim.Tick);
            Assert.That(service.Queues.Waiting(1, 3), Is.EqualTo(1), "and back");
            var finished = new List<(Rider rider, bool arrived, ulong tick)>();
            Run(sim, service, 40, () => finished.AddRange(service.TakeFinished()));
            Assert.That(finished.Count, Is.EqualTo(1));
            Assert.That(finished[0].arrived, Is.True);
        }

        [Test]
        public void ALineSavedWithOneStopForBothWaysLoadsWithItsPairsAndItsRiders()
        {
            var sim = new TrafficSim(Street());
            var old = new BusService();
            old.Rebuild(sim, new[] { Line("tram.lowfloor", false) }, 0);
            Run(sim, old, 6);
            old.AddRider(Goes(1, 3, 0), sim.Tick);
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) old.WriteState(w);
            ms.Position = 0;

            var loaded = new BusService();
            using (var r = new BinaryReader(ms)) loaded.ReadState(r);
            loaded.Rebuild(sim, new[] { Line("tram.lowfloor", true) }, sim.Tick);
            Assert.That(loaded.Lines[0].Round.Count, Is.EqualTo(6));
            Assert.That(loaded.Queues.Waiting(1, 4), Is.EqualTo(1));
            Assert.That(loaded.Lines[0].Runs.Count(r => r.At >= 0 || r.Agent >= 0), Is.EqualTo(old.Lines[0].Runs.Count(r => r.At >= 0 || r.Agent >= 0)), "the trams carry on");
        }

        // ---------------------------------------------------------------- built in a town

        static Entity Place(TrafficTestWorld w, string type, float3 at)
        {
            Assert.That(TransportCatalog.Type(type), Is.Not.Null, type);
            float yaw = 0f;
            if (type != "bus.stop") Assert.That(TransportEditor.BesideNearestRoad(w.Em, TransportCatalog.Type(type), at, 80f, out at, out yaw), Is.True);
            var c = new PlaceTransportFacilityCommand(type, at, yaw, 0, editor: true);
            w.Apply(c);
            Assert.That(c.Placed, Is.Not.EqualTo(Entity.Null), c.Reason);
            return c.Placed;
        }

        static float3 At(TrafficTestWorld w, Entity e) => w.Em.GetComponentData<TransportFacility>(e).Position;

        static long Key(TrafficTestWorld w, Entity e) => (long)PersistentIds.Of(w.Em, e);

        /// <summary>A bus line there and back between two stops of one kerb.</summary>
        static (TrafficTestWorld w, Entity west, Entity east, int number) BusTown()
        {
            var w = new TrafficTestWorld("Way back");
            w.Apply(new BuildRoadCommand(Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0)), Lanes.RoadPresets.Get(Lanes.RoadPresets.Avenue)));
            Entity depot = Place(w, "bus.depot", new float3(-300, 0, 60));
            Entity west = Place(w, "bus.stop", new float3(-100, 0, -20)), east = Place(w, "bus.stop", new float3(200, 0, -20));
            w.Step();
            var line = new AddBusLineCommand(At(w, depot), new[] { At(w, west), At(w, east) }, 2);
            w.Apply(line);
            Assert.That(line.Line, Is.Not.EqualTo(Entity.Null), line.Reason);
            Assert.That(TransportEditor.SetLineService(w.Em, line.Number, LineShape.TwoWay, null, null, null, null, null), Is.Null);
            w.Step();
            return (w, west, east, line.Number);
        }

        [Test]
        public void AStopBuiltAcrossTheStreetIsUsedAndDoneWithoutOncePulledDown()
        {
            (TrafficTestWorld w, Entity west, Entity east, int number) = BusTown();
            using (w)
            {
                BusService.Line Running() => w.Transport.Buses.LineByNumber(number);
                Assert.That(Running().Round.Select(p => p.Key), Is.EqualTo(new[] { Key(w, west), Key(w, east) }));

                Entity across = Place(w, "bus.stop", new float3(170, 0, 20));
                w.Step();
                Assert.That(Running().Round.Select(p => p.Key), Is.EquivalentTo(new[] { Key(w, west), Key(w, east), Key(w, across) }));
                Entity line = TransportEditor.FindLine(w.Em, number);
                Assert.That(TransportEditor.CallsAt(w.Em, line, w.Em.GetComponentData<BusLine>(line), across), Is.True);
                Assert.That(w.Em.GetBuffer<BusLineStop>(line).Length, Is.EqualTo(2), "the player's stops are as they were");

                TransportEditor.Remove(w.Em, across);
                w.Step();
                Assert.That(Running().Round.Count, Is.EqualTo(2));
            }
        }

        [Test]
        public void ALinesOwnWayBackIsKeptAndSaved()
        {
            (TrafficTestWorld w, Entity west, Entity east, int number) = BusTown();
            using (w)
            {
                Entity a = Place(w, "bus.stop", new float3(180, 0, 20)), b = Place(w, "bus.stop", new float3(20, 0, 20)), c = Place(w, "bus.stop", new float3(-120, 0, 20));
                Assert.That(TransportEditor.SetLineReturnStops(w.Em, number, new[] { At(w, a), At(w, b), At(w, c) }, 1f), Is.Null);
                w.Step();
                long[] round = { Key(w, west), Key(w, east), Key(w, a), Key(w, b), Key(w, c) };
                Assert.That(w.Transport.Buses.LineByNumber(number).Round.Select(p => p.Key), Is.EqualTo(round));

                using TrafficTestWorld loaded = TrafficTestWorld.Load(w.Save(), "Way back, loaded");
                loaded.Step();
                Assert.That(loaded.Transport.Buses.LineByNumber(number).Round.Select(p => p.Key), Is.EqualTo(round));

                TransportEditor.Remove(w.Em, b);
                w.Step();
                Assert.That(w.Transport.Buses.LineByNumber(number).Round.Count, Is.EqualTo(4), "without the stop that is gone");
                Assert.That(TransportEditor.SetLineStops(w.Em, number, new[] { At(w, west), At(w, east) }, 1f), Is.Null);
                Assert.That(w.Em.HasBuffer<BusLineReturnStop>(TransportEditor.FindLine(w.Em, number)), Is.False, "new stops find their own way back");
            }
        }
    }
}
