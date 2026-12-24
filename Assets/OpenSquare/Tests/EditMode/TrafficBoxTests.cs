using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Queues over junctions, painted boxes and stretches kept clear (issue #1406).</summary>
    public class TrafficBoxTests
    {
        /// <summary>
        /// A crossroads of two one-way streets at (0, 0). Eastwards: 100 m, then 40 m to a junction no one leaves;
        /// northwards: 100 m each side.
        /// </summary>
        sealed class Crossroads
        {
            public TrafficSim Sim;
            public int Junction, EastIn, EastOut, Beyond, NorthIn, NorthOut;
            public int EastTurn, NorthTurn, LastTurn;
        }

        static Crossroads Make(DetailMode detail, float stopBack = 0f)
        {
            var b = new TrafficNetworkBuilder();
            int west = b.AddIntersection(new float3(-110, 0, 0)), centre = b.AddIntersection(default), east = b.AddIntersection(new float3(60, 0, 0));
            int far = b.AddIntersection(new float3(170, 0, 0)), south = b.AddIntersection(new float3(0, 0, -110)), north = b.AddIntersection(new float3(0, 0, 110));
            var c = new Crossroads { Junction = centre };
            c.EastIn = b.AddLane(LaneKind.Driving, west, centre, new Polyline(new float3(-108, 0, 0), new float3(-8, 0, 0)), 13.9f);
            c.EastOut = b.AddLane(LaneKind.Driving, centre, east, new Polyline(new float3(8, 0, 0), new float3(48, 0, 0)), 13.9f);
            c.Beyond = b.AddLane(LaneKind.Driving, east, far, new Polyline(new float3(64, 0, 0), new float3(164, 0, 0)), 13.9f);
            c.NorthIn = b.AddLane(LaneKind.Driving, south, centre, new Polyline(new float3(0, 0, -108), new float3(0, 0, -8)), 13.9f);
            c.NorthOut = b.AddLane(LaneKind.Driving, centre, north, new Polyline(new float3(0, 0, 8), new float3(0, 0, 108)), 13.9f);
            c.EastTurn = b.AddTurn(c.EastIn, c.EastOut);
            c.NorthTurn = b.AddTurn(c.NorthIn, c.NorthOut);
            c.LastTurn = b.AddTurn(c.EastOut, c.Beyond);
            b.SetStopBack(c.EastOut, stopBack);
            TrafficNetwork network = b.Build();
            Assert.That(network.Turns[c.EastTurn].ConflictsWith(c.NorthTurn), Is.True);
            c.Sim = new TrafficSim(network);
            c.Sim.SetDetail(detail, default);
            c.Sim.SetLaneBarred(c.Beyond, true);
            return c;
        }

        static ulong Run(TrafficSim sim, ulong tick, int seconds, System.Action each = null)
        {
            for (int i = 0; i < seconds * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(++tick);
                each?.Invoke();
            }

            return tick;
        }

        /// <summary>Whether a car is on the turn, or stands on the lane after it with its tail still there.</summary>
        static bool StandsInTheWay(Crossroads c) => c.Sim.UsersOf(c.EastTurn) == 1 || c.Sim.TailOnTurn(c.EastTurn);

        /// <summary>Eight cars eastwards, more than the 40 m hold; a car northwards that sets off later.</summary>
        static int Queue(Crossroads c)
        {
            for (int i = 0; i < 8; i++) c.Sim.AddTrip(TravelMode.Car, c.EastIn, 90f - 10f * i, c.Beyond, 90f, 0);
            return c.Sim.AddTrip(TravelMode.Car, c.NorthIn, 10f, c.NorthOut, 90f, (ulong)(40 * SimConstants.TicksPerSecond));
        }

        [TestCase(DetailMode.Everything)]
        [TestCase(DetailMode.Nothing)]
        public void AQueueStandsInAJunctionWithoutABox(DetailMode detail)
        {
            Crossroads c = Make(detail);
            int across = Queue(c);
            // Never more than one beyond what the lane after it holds.
            float footprint = c.Sim.Agents.Max(a => a.Profile.Footprint);
            ulong tick = Run(c.Sim, 0, 80, () => Assert.That(c.Sim.ReservedOn(c.EastOut), Is.LessThanOrEqualTo(40f + footprint + 0.01f)));
            Assert.That(StandsInTheWay(c), Is.True, "one stands in the junction");
            Assert.That(c.Sim.Agents[across].Arrived, Is.False, "in the way of who crosses");

            c.Sim.SetLaneBarred(c.Beyond, false);
            Run(c.Sim, tick, 120);
            Assert.That(c.Sim.Agents.All(a => a.Arrived), Is.True, "and all go on when the queue does");
            Assert.That(c.Sim.UsersOf(c.EastTurn), Is.Zero);
        }

        [TestCase(DetailMode.Everything)]
        [TestCase(DetailMode.Nothing)]
        public void NobodyStandsInAJunctionForThePlaceALineTook(DetailMode detail)
        {
            // The 40 m hold six cars of 6.5 m clear of the junction. With the line 4 m back five stand before it, and the
            // sixth would have its last metre in the junction (#1625): it waits before the junction.
            Crossroads c = Make(detail, 4f);
            int across = Queue(c);
            ulong tick = Run(c.Sim, 0, 80);
            Assert.That(c.Sim.ReservedOn(c.EastOut), Is.EqualTo(5f * AgentProfile.Car.Footprint).Within(0.01f));
            Assert.That(StandsInTheWay(c), Is.False);
            Assert.That(c.Sim.Agents[across].Arrived, Is.True, "who crosses goes on");
            c.Sim.SetLaneBarred(c.Beyond, false);
            Run(c.Sim, tick, 120);
            Assert.That(c.Sim.Agents.All(a => a.Arrived), Is.True);
        }

        [TestCase(DetailMode.Everything)]
        [TestCase(DetailMode.Nothing)]
        public void APaintedBoxIsKeptClear(DetailMode detail)
        {
            Crossroads c = Make(detail);
            c.Sim.SetBoxes(new[] { c.Junction });
            Assert.That(c.Sim.HasBox(c.Junction), Is.True);
            int across = Queue(c);
            Run(c.Sim, 0, 80);
            Assert.That(StandsInTheWay(c), Is.False, "they wait before the box");
            Assert.That(c.Sim.Agents[across].Arrived, Is.True, "and who crosses goes on");
        }

        [Test]
        public void VehiclesStandingInAJunctionAreSavedAndGoOnAlike()
        {
            foreach (DetailMode detail in new[] { DetailMode.Everything, DetailMode.Nothing })
            {
                Crossroads c = Make(detail);
                Queue(c);
                ulong tick = Run(c.Sim, 0, 60);
                Assert.That(StandsInTheWay(c), Is.True);
                byte[] saved = Bytes(c.Sim);
                using var read = new System.IO.BinaryReader(new System.IO.MemoryStream(saved));
                TrafficSim back = TrafficSim.ReadState(read, c.Sim.Network);
                Assert.That(back.LoadedExactly, Is.True);
                Assert.That(Bytes(back), Is.EqualTo(saved));
                c.Sim.SetLaneBarred(c.Beyond, false);
                back.SetLaneBarred(c.Beyond, false);
                Run(back, tick, 60);
                Run(c.Sim, tick, 60);
                Assert.That(Bytes(back), Is.EqualTo(Bytes(c.Sim)), detail.ToString());
            }
        }

        [Test]
        public void OneCatchingUpOnATurnGoesOnAlikeWhenSaved()
        {
            // A bike and a car behind it on one long turn: when the bike is off it, the car takes a while to catch up,
            // and does not stand there for want of room.
            var b = new TrafficNetworkBuilder();
            int west = b.AddIntersection(new float3(-110, 0, 0)), centre = b.AddIntersection(default), east = b.AddIntersection(new float3(300, 0, 0));
            int first = b.AddLane(LaneKind.Driving, west, centre, new Polyline(new float3(-108, 0, 0), new float3(-60, 0, 0)), 13.9f);
            int last = b.AddLane(LaneKind.Driving, centre, east, new Polyline(new float3(60, 0, 0), new float3(290, 0, 0)), 13.9f);
            int turn = b.AddTurn(first, last);
            var sim = new TrafficSim(b.Build());
            sim.SetDetail(DetailMode.Nothing, default);
            int bike = sim.AddTrip(TravelMode.Bike, first, 45f, last, 200f, 0);
            int car = sim.AddTrip(TravelMode.Car, first, 10f, last, 200f, 0);

            var copies = new List<(ulong Tick, TrafficSim Sim)>();
            int caughtUp = 0;
            ulong tick = 0;
            for (int i = 0; i < 90 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(++tick);
                foreach ((ulong Tick, TrafficSim Sim) copy in copies) copy.Sim.Step(tick);
                TrafficAgent behind = sim.Agents[car];
                bool alone = behind.Spawned && !behind.Finished && behind.Queued && sim.Network.TurnTraversable(turn) == behind.CurrentStep.Traversable && sim.UsersOf(turn) == 1;
                if (!alone) continue;
                caughtUp++;
                using var read = new System.IO.BinaryReader(new System.IO.MemoryStream(Bytes(sim)));
                copies.Add((tick, TrafficSim.ReadState(read, sim.Network)));
            }

            Assert.That(caughtUp, Is.GreaterThan(1), "the car was behind the bike on the turn");
            Assert.That(sim.Agents[bike].Arrived && sim.Agents[car].Arrived, Is.True);
            byte[] end = Bytes(sim);
            foreach ((ulong Tick, TrafficSim Sim) copy in copies) Assert.That(Bytes(copy.Sim), Is.EqualTo(end), $"saved at tick {copy.Tick}");
        }

        static byte[] Bytes(TrafficSim sim)
        {
            using var stream = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) sim.WriteState(w);
            return stream.ToArray();
        }

        [Test]
        public void NobodyStandsOnAStretchKeptClear()
        {
            Crossroads c = Make(DetailMode.Everything);
            c.Sim.SetClearStretches(new[] { (c.EastIn, 60f, 72f), (c.EastIn, 70f, 75f) });
            c.Sim.SetBoxes(new[] { c.Junction });
            for (int i = 0; i < 14; i++) c.Sim.AddTrip(TravelMode.Car, c.EastIn, 10f, c.Beyond, 90f, (ulong)(4 * i * SimConstants.TicksPerSecond));
            Run(c.Sim, 0, 130);
            List<TrafficAgent> there = c.Sim.Agents.Where(a => a.Spawned && !a.Finished && a.CurrentStep.Traversable == c.EastIn).ToList();
            Assert.That(there.Any(a => a.Distance > 76f), Is.True, "a queue beyond it");
            Assert.That(there.Any(a => a.Distance < 61f), Is.True, "and one before it");
            foreach (TrafficAgent a in there)
            {
                Assert.That(a.Distance <= 60.5f || a.Distance - a.Profile.Length >= 74f, Is.True, $"at {a.Distance} m, {a.Profile.Length} m long");
            }
        }

        [Test]
        public void ARoundOfBlockedJunctionsIsFoundAndBroken()
        {
            // Four one-way streets round a block, each running on past its corner, all full: every front car stands in the
            // way of the next. Without the search through cars standing in junctions nobody would ever move.
            foreach (DetailMode detail in new[] { DetailMode.Everything, DetailMode.Nothing })
            {
                TrafficSim sim = RoundTheBlock(detail);
                ulong tick = 0;
                Run(sim, tick, 20 * 60);
                Assert.That(sim.ActiveCount + sim.PendingCount, Is.Zero, "every trip ends");
                Assert.That(sim.Stats.StuckRemovals, Is.Zero, "none by standing ten minutes");
                Assert.That(sim.Stats.Arrived, Is.GreaterThan(sim.Stats.TripsAdded / 2));
            }
        }

        static TrafficSim RoundTheBlock(DetailMode detail)
        {
            var b = new TrafficNetworkBuilder();
            var corners = new[] { new float3(0, 0, 0), new float3(50, 0, 0), new float3(50, 0, 50), new float3(0, 0, 50) };
            var nodes = corners.Select(p => b.AddIntersection(p)).ToArray();
            var side = new int[4];
            var from = new int[4];
            var on = new int[4];
            for (int i = 0; i < 4; i++)
            {
                float3 a = corners[i], z = corners[(i + 1) % 4], h = math.normalize(z - a);
                side[i] = b.AddLane(LaneKind.Driving, nodes[i], nodes[(i + 1) % 4], new Polyline(a + h * 8f, z - h * 8f), 13.9f);
                // The street comes from before its first corner and runs on after its second.
                from[i] = b.AddLane(LaneKind.Driving, b.AddIntersection(a - h * 110f), nodes[i], new Polyline(a - h * 108f, a - h * 8f), 13.9f);
                on[i] = b.AddLane(LaneKind.Driving, nodes[(i + 1) % 4], b.AddIntersection(z + h * 110f), new Polyline(z + h * 8f, z + h * 108f), 13.9f);
            }

            for (int i = 0; i < 4; i++)
            {
                b.AddTurn(from[i], side[i]);
                b.AddTurn(side[i], on[i]);
                b.AddTurn(side[i], side[(i + 1) % 4]);
            }

            var sim = new TrafficSim(b.Build());
            sim.SetDetail(detail, default);
            for (int i = 0; i < 4; i++)
            {
                for (int k = 0; k < 9; k++) sim.AddTrip(TravelMode.Car, from[i], 95f - 10f * k, on[(i + 2) % 4], 90f, 0);
            }

            return sim;
        }
    }
}
