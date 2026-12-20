using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Route searches after a road edit spread over the ticks after it (issue #1012,
    /// TrafficSim.RouteQueue.cs): past <see cref="TrafficSim.EditSearchesAtOnce"/> the agents on
    /// their way carry on and wait their turn; the queue is saved, and every run gives the same bytes.
    /// </summary>
    public class TrafficRouteQueueTests
    {
        const int Side = 12;

        /// <summary>A grid of local streets 100 m apart; <paramref name="gone"/> is the key of a segment left out (the edit), or 0.</summary>
        static TrafficNetwork Streets(ulong gone)
        {
            var input = new Lanes.NetworkInput();
            for (int x = 0; x < Side; x++)
            {
                for (int z = 0; z < Side; z++)
                {
                    input.Nodes.Add(new Lanes.NetworkInput.Node { Position = new float3(x * 100f, 0f, z * 100f) });
                }
            }

            ulong key = 1;
            void Road(int a, int b)
            {
                ulong k = key++;
                if (k == gone)
                {
                    return;
                }

                input.Segments.Add(new Lanes.NetworkInput.Segment
                {
                    Key = k,
                    Start = a,
                    End = b,
                    Curve = Bezier3.Line(input.Nodes[a].Position, input.Nodes[b].Position),
                    Section = Lanes.RoadPresets.Get(Lanes.RoadPresets.LocalStreet),
                });
            }

            for (int x = 0; x < Side; x++)
            {
                for (int z = 0; z < Side; z++)
                {
                    if (x + 1 < Side) Road(x * Side + z, (x + 1) * Side + z);
                    if (z + 1 < Side) Road(x * Side + z, x * Side + z + 1);
                }
            }

            input.ShapeJunctions();
            return Lanes.TrafficNetworkAdapter.Build(Lanes.LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>2 000 car trips between seeded lanes, run for a minute, then a street in the middle taken away.</summary>
        static TrafficSim BusyThenEdited(out TrafficNetwork edited, out ulong tick)
        {
            var sim = new TrafficSim(Streets(0));
            var lanes = new List<int>();
            foreach (Lane lane in sim.Network.Lanes)
            {
                if (lane.Kind == LaneKind.Driving && lane.Length > 30f)
                {
                    lanes.Add(lane.Id);
                }
            }

            var random = new System.Random(1012);
            for (int i = 0; i < 2000; i++)
            {
                int from = lanes[random.Next(lanes.Count)], to = lanes[random.Next(lanes.Count)];
                sim.AddTrip(TravelMode.Car, from, sim.Network.Lanes[from].Length * 0.5f, to, sim.Network.Lanes[to].Length * 0.5f,
                    (ulong)random.Next(1, 60 * SimConstants.TicksPerSecond));
            }

            tick = 0;
            for (int i = 0; i < 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(++tick);
            }

            edited = Streets((ulong)(2 * (Side * (Side / 2) + Side / 2)));
            return TrafficSim.Rebuild(sim, edited);
        }

        static byte[] Bytes(TrafficSim sim)
        {
            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream))
            {
                sim.WriteState(w);
            }

            return stream.ToArray();
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void SearchesPastTheEditsShareWaitAndAreMadeInTheTicksAfter()
        {
            TrafficSim sim = BusyThenEdited(out _, out ulong tick);
            int waiting = sim.WaitingForRoute.Count;
            Assert.That(waiting, Is.GreaterThan(0), "more searches than an edit makes at once: some wait");
            Assert.That(sim.EditRouteSearches, Is.LessThan(TrafficSim.EditSearchesAtOnce + waiting), "the edit made fewer searches itself");
            var waited = new HashSet<int>(sim.WaitingForRoute);
            for (int i = 1; i < sim.WaitingForRoute.Count; i++)
            {
                Assert.That(sim.WaitingForRoute[i], Is.GreaterThan(sim.WaitingForRoute[i - 1]), "waiting in id order");
            }

            // None of them ends its trip at the end of what was left of its way.
            int wrongEnds = 0;
            sim.TripEnded += agent =>
            {
                List<RouteStep> steps = agent.Route.Steps;
                if (waited.Contains(agent.Id) && agent.Arrived && steps[steps.Count - 1].Traversable != agent.EndLane)
                {
                    wrongEnds++;
                }
            };

            for (int i = 0; i < 2 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(++tick);
            }

            Assert.That(sim.WaitingForRoute.Count, Is.LessThan(waiting / 2), "most are searched within two seconds");
            Assert.That(sim.WaitingSearches, Is.GreaterThan(0));
            for (int i = 0; i < 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(++tick);
            }

            Assert.That(sim.WaitingForRoute.Count, Is.EqualTo(0), "every one searched within a minute");
            Assert.That(wrongEnds, Is.EqualTo(0));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheQueueIsSavedAndEveryRunIsTheSame()
        {
            TrafficSim sim = BusyThenEdited(out TrafficNetwork edited, out ulong tick);
            Assert.That(sim.WaitingForRoute.Count, Is.GreaterThan(0));
            byte[] saved = Bytes(sim);
            TrafficSim loaded;
            using (var r = new BinaryReader(new MemoryStream(saved)))
            {
                loaded = TrafficSim.ReadState(r, edited);
            }

            Assert.That(loaded.WaitingForRoute, Is.EqualTo(sim.WaitingForRoute), "the queue comes back as it was");
            Assert.That(Bytes(loaded), Is.EqualTo(saved));

            TrafficSim again = BusyThenEdited(out _, out _);
            Assert.That(Bytes(again), Is.EqualTo(saved), "the same edit on the same traffic queues the same agents");

            for (int i = 0; i < 10 * SimConstants.TicksPerSecond; i++)
            {
                tick++;
                sim.Step(tick);
                loaded.Step(tick);
                again.Step(tick);
            }

            byte[] after = Bytes(sim);
            Assert.That(Bytes(loaded), Is.EqualTo(after), "a game loaded while agents waited goes on the same");
            Assert.That(Bytes(again), Is.EqualTo(after));
        }
    }
}
