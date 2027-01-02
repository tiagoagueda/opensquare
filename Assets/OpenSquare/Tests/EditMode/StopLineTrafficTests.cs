using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>Vehicles wait at the painted line, not where their lane ends, and never on a stretch kept clear before it (issue #1625).</summary>
    public class StopLineTrafficTests
    {
        const float Back = 8f;

        /// <summary>A crossroads of two one-way streets: eastwards <c>In</c> (its line <see cref="Back"/> metres before its end) to <c>Out</c>, and northwards.</summary>
        sealed class Crossing
        {
            public TrafficSim Sim;
            public int Junction, In, Out, NorthIn, NorthOut, Turn, NorthTurn;
            public float Length => Sim.Network.Lanes[In].Length;
        }

        public enum Rule { Fixed, Actuated, OnRed, StopSign, GiveWay }

        static Crossing Make(Rule rule, DetailMode detail, float length = 100f, float back = Back, int greenTicks = 200)
        {
            var b = new TrafficNetworkBuilder { TurnOnRed = rule == Rule.OnRed ? TurnOnRedRule.NearSideAfterStop : TurnOnRedRule.Never, NearSideTurn = TurnKind.Straight };
            int west = b.AddIntersection(new float3(-10 - length, 0, 0)), centre = b.AddIntersection(default), east = b.AddIntersection(new float3(210, 0, 0));
            int south = b.AddIntersection(new float3(0, 0, -110)), north = b.AddIntersection(new float3(0, 0, 210));
            var c = new Crossing { Junction = centre };
            c.In = b.AddLane(LaneKind.Driving, west, centre, new Polyline(new float3(-8 - length, 0, 0), new float3(-8, 0, 0)), 13.9f);
            c.Out = b.AddLane(LaneKind.Driving, centre, east, new Polyline(new float3(8, 0, 0), new float3(208, 0, 0)), 13.9f);
            c.NorthIn = b.AddLane(LaneKind.Driving, south, centre, new Polyline(new float3(0, 0, -108), new float3(0, 0, -8)), 13.9f);
            c.NorthOut = b.AddLane(LaneKind.Driving, centre, north, new Polyline(new float3(0, 0, 8), new float3(0, 0, 208)), 13.9f);
            c.Turn = b.AddTurn(c.In, c.Out);
            c.NorthTurn = b.AddTurn(c.NorthIn, c.NorthOut);
            b.SetStopBack(c.In, back);
            TrafficNetwork network = b.Build();
            if (rule == Rule.StopSign)
            {
                network.SetStopSigns(centre, new[] { c.In });
            }
            else if (rule == Rule.GiveWay)
            {
                network.SetPriority(centre, new int[0], new[] { c.In });
            }
            else
            {
                var plan = new SignalPlan { Mode = rule == Rule.Actuated ? SignalMode.Actuated : SignalMode.FixedTime };
                foreach (int turn in new[] { c.NorthTurn, c.Turn })
                {
                    var stage = new SignalStage { GreenTicks = greenTicks };
                    stage.Protected.Add(turn);
                    plan.Stages.Add(stage);
                }

                network.SetSignals(centre, plan);
            }

            c.Sim = new TrafficSim(network);
            c.Sim.SetDetail(detail, default);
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

        static byte[] Bytes(TrafficSim sim)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) sim.WriteState(w);
            return stream.ToArray();
        }

        static float At(Crossing c, int id) => c.Sim.CurrentDistance(c.Sim.Agents[id]);

        [Test]
        public void TheFirstVehicleStopsAtTheLine([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail,
            [Values(TravelMode.Car, TravelMode.Bus, TravelMode.Bike)] TravelMode mode, [Values(0f, 0.85f, 8f)] float back)
        {
            Crossing c = Make(Rule.Fixed, detail, back: back, greenTicks: 1800);
            int id = c.Sim.AddTrip(mode, c.In, 10f, c.Out, 150f, 0);
            Run(c.Sim, 0, 40); // the first stage, 60 s, is the other street's
            TrafficAgent a = c.Sim.Agents[id];
            Assert.That(a.CurrentStep.Traversable, Is.EqualTo(c.In));
            Assert.That(At(c, id), Is.InRange(100f - back - 1f, 100f - back + 0.01f), "at the line");
            Assert.That(a.Waiting, Is.EqualTo(WaitReason.Signal));
            Run(c.Sim, 40 * SimConstants.TicksPerSecond, 100);
            Assert.That(a.Arrived, Is.True, "and it goes on at green");
        }

        [Test]
        public void OnALaneTooShortForItAVehicleStandsPastTheLineWithItsTailOffTheJunctionBehind([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail)
        {
            // 14 m with the line at 6 m: a car (under 6 m) stops at it, a bus (over 6 m, under 14 m) where its own length ends.
            foreach (TravelMode mode in new[] { TravelMode.Car, TravelMode.Bus })
            {
                Crossing c = Make(Rule.Fixed, detail, length: 14f, greenTicks: 1800);
                int id = c.Sim.AddTrip(mode, c.In, 1f, c.Out, 150f, 0);
                float length = c.Sim.Agents[id].Profile.Length, place = math.clamp(length, 6f, 14f);
                Run(c.Sim, 0, 30);
                Assert.That(At(c, id), Is.InRange(place - 1f, place + 0.01f), $"{mode}, {length} m long");
                Run(c.Sim, 30 * SimConstants.TicksPerSecond, 100);
                Assert.That(c.Sim.Agents[id].Arrived, Is.True);
            }
        }

        [Test]
        public void AStretchKeptClearUpToTheLineIsEmptyWhileVehiclesWaitAndAllGetThrough([Values] Rule rule,
            [Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail, [Values(10f, 60f)] float stretch)
        {
            Crossing c = Make(rule, detail, greenTicks: rule == Rule.OnRed ? 900 : 200);
            float to = c.Length - Back, from = to - stretch;
            c.Sim.SetClearStretches(new[] { (c.In, from, to) });
            for (int i = 0; i < 6; i++) c.Sim.AddTrip(i == 2 ? TravelMode.Bus : TravelMode.Car, c.In, 1f, c.Out, 190f, (ulong)(i * 3 * SimConstants.TicksPerSecond));
            for (int i = 0; i < 6; i++) c.Sim.AddTrip(TravelMode.Car, c.NorthIn, 40f, c.NorthOut, 190f, (ulong)(i * 4 * SimConstants.TicksPerSecond));
            Run(c.Sim, 0, 6 * 60, () =>
            {
                foreach (TrafficAgent a in c.Sim.Agents.Where(a => a.Spawned && !a.Finished && !a.Granted && a.CurrentStep.Traversable == c.In && a.CurrentSpeed < 0.05f))
                {
                    Assert.That(c.Sim.CurrentDistance(a), Is.LessThanOrEqualTo(from + 0.51f), $"tick {c.Sim.Tick}: agent {a.Id} stands on the stretch");
                }
            });
            Assert.That(c.Sim.Agents.All(a => a.Arrived), Is.True, "nobody waits for ever");
            Assert.That(c.Sim.Stats.StuckRemovals, Is.Zero);
        }

        [Test]
        public void AVehiclePastTheLineStaysThereAndGoesOnWhenItMay([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail)
        {
            // As an older save has it: waiting where the lane ends.
            Crossing old = Make(Rule.Fixed, detail, back: 0f, greenTicks: 1800);
            int id = old.Sim.AddTrip(TravelMode.Car, old.In, 10f, old.Out, 150f, 0);
            ulong tick = Run(old.Sim, 0, 40);
            float stood = At(old, id);
            Assert.That(stood, Is.GreaterThan(98f));

            Crossing now = Make(Rule.Fixed, detail, greenTicks: 1800);
            using var read = new BinaryReader(new MemoryStream(Bytes(old.Sim)));
            now.Sim = TrafficSim.ReadState(read, now.Sim.Network);
            Assert.That(now.Sim.LoadedExactly, Is.True, "the lines are no part of the roads a save is checked against");
            tick = Run(now.Sim, tick, 10);
            Assert.That(At(now, id), Is.EqualTo(stood).Within(0.05f));
            Run(now.Sim, tick, 90);
            Assert.That(now.Sim.Agents[id].Arrived, Is.True);
        }

        [Test]
        public void NobodyBrakesToADeadStopAtTheLineBehindOneThatWentOn([Values(Rule.Fixed, Rule.StopSign, Rule.GiveWay)] Rule rule, [Values(4f, 11f)] float back)
        {
            // The one behind it sees the line while the one ahead drives on over it, not only once that one has left the lane.
            Crossing c = Make(rule, DetailMode.Everything, back: back, greenTicks: 250);
            for (int i = 0; i < 30; i++) c.Sim.AddTrip(i % 7 == 0 ? TravelMode.Bus : i % 3 == 0 ? TravelMode.Car : TravelMode.Bike, c.In, 1f, c.Out, 190f, (ulong)(i * 2 * SimConstants.TicksPerSecond));
            for (int i = 0; i < 12; i++) c.Sim.AddTrip(TravelMode.Car, c.NorthIn, 40f, c.NorthOut, 190f, (ulong)(i * 7 * SimConstants.TicksPerSecond));
            var speeds = new Dictionary<int, float>();
            Run(c.Sim, 0, 12 * 60, () =>
            {
                foreach (TrafficAgent a in c.Sim.Agents.Where(a => a.Spawned && !a.Finished && a.CurrentStep.Traversable == c.In && c.Sim.CurrentDistance(a) > 40f)) // past where they set off, some right behind another
                {
                    // The formula brakes at 9 m/s² at the most: more is the hard stop at the line.
                    if (speeds.TryGetValue(a.Id, out float was)) Assert.That(was - a.CurrentSpeed, Is.LessThan(9.5f * SimConstants.TickSeconds), $"tick {c.Sim.Tick}: agent {a.Id} at {c.Sim.CurrentDistance(a)} m");
                    speeds[a.Id] = a.CurrentSpeed;
                }
            });
            Assert.That(c.Sim.Agents.All(a => a.Arrived), Is.True);
        }

        [Test]
        public void NobodyLetGoFromBeforeAStretchComesToTheLineOnRed([Values(Rule.Fixed, Rule.Actuated)] Rule rule)
        {
            Crossing c = Make(rule, DetailMode.Everything, greenTicks: 450);
            c.Sim.SetClearStretches(new[] { (c.In, 32f, 92f) });
            for (int i = 0; i < 15; i++) c.Sim.AddTrip(TravelMode.Car, c.In, 1f, c.Out, 190f, (ulong)(i * 3 * SimConstants.TicksPerSecond));
            for (int i = 0; i < 40; i++) c.Sim.AddTrip(TravelMode.Car, c.NorthIn, 40f, c.NorthOut, 190f, (ulong)(i * 4 * SimConstants.TicksPerSecond));
            var along = new Dictionary<int, float>();
            Run(c.Sim, 0, 12 * 60, () =>
            {
                (int stage, SignalPhase phase, _) = c.Sim.SignalState(c.Junction);
                foreach (TrafficAgent a in c.Sim.Agents.Where(a => a.Spawned && !a.Finished && a.CurrentStep.Traversable == c.In))
                {
                    float at = c.Sim.CurrentDistance(a);
                    if (along.TryGetValue(a.Id, out float was) && was <= 92f && at > 92f)
                    {
                        Assert.That(stage == 1 && phase != SignalPhase.AllRed, Is.True, $"tick {c.Sim.Tick}: agent {a.Id} over the line at {phase} of stage {stage}");
                    }

                    along[a.Id] = at;
                }
            });
            Assert.That(c.Sim.Agents.All(a => a.Arrived), Is.True);
        }

        [Test]
        public void OneThatHasItsTurnDoesNotStopForAVehicleThatCannotJoinAheadOfIt()
        {
            // Two lanes, the way on only from the first. One car waits there before a long stretch; another stands at the line of the lane beside, needing the first.
            var b = new TrafficNetworkBuilder();
            int west = b.AddIntersection(new float3(-110, 0, 0)), centre = b.AddIntersection(default), east = b.AddIntersection(new float3(210, 0, 0));
            int lane = b.AddLane(LaneKind.Driving, west, centre, new Polyline(new float3(-108, 0, 0), new float3(-8, 0, 0)), 13.9f);
            int beside = b.AddLane(LaneKind.Driving, west, centre, new Polyline(new float3(-108, 0, 3.5f), new float3(-8, 0, 3.5f)), 13.9f);
            int on = b.AddLane(LaneKind.Driving, centre, east, new Polyline(new float3(8, 0, 0), new float3(208, 0, 0)), 13.9f);
            int turn = b.AddTurn(lane, on);
            b.SetStopBack(lane, Back);
            b.SetStopBack(beside, Back);
            TrafficNetwork network = b.Build();
            var plan = new SignalPlan();
            plan.Stages.Add(new SignalStage { GreenTicks = 30 * SimConstants.TicksPerSecond });
            var stage = new SignalStage { GreenTicks = 30 * SimConstants.TicksPerSecond };
            stage.Protected.Add(turn);
            plan.Stages.Add(stage);
            network.SetSignals(centre, plan);
            var sim = new TrafficSim(network);
            sim.SetDetail(DetailMode.Everything, default);
            sim.SetClearStretches(new[] { (lane, 32f, 92f) });
            int waits = sim.AddTrip(TravelMode.Car, lane, 10f, on, 190f, 0);
            int joins = sim.AddTrip(TravelMode.Car, beside, 85f, on, 190f, 15 * SimConstants.TicksPerSecond);
            Run(sim, 0, 25);
            Assert.That(sim.Agents[joins].CurrentStep.Traversable, Is.EqualTo(beside), "it may not join ahead of one that asked for its turn");
            Run(sim, 25 * SimConstants.TicksPerSecond, 150);
            Assert.That(sim.Agents[waits].Arrived && sim.Agents[joins].Arrived, Is.True);
        }

        [Test]
        public void WithoutALineOneThatHasItsTurnDoesNotSlowForAnotherEither()
        {
            // At 5 m/s, 20 m before the end, the braking for one 15 m ahead beside it would be a comfortable one, but that one may not join ahead of it.
            var b = new TrafficNetworkBuilder();
            int west = b.AddIntersection(new float3(-110, 0, 0)), centre = b.AddIntersection(default), east = b.AddIntersection(new float3(210, 0, 0));
            int lane = b.AddLane(LaneKind.Driving, west, centre, new Polyline(new float3(-108, 0, 0), new float3(-8, 0, 0)), 5f);
            int beside = b.AddLane(LaneKind.Driving, west, centre, new Polyline(new float3(-108, 0, 3.5f), new float3(-8, 0, 3.5f)), 5f);
            int on = b.AddLane(LaneKind.Driving, centre, east, new Polyline(new float3(8, 0, 0), new float3(208, 0, 0)), 13.9f);
            b.AddTurn(lane, on);
            var sim = new TrafficSim(b.Build());
            sim.SetDetail(DetailMode.Everything, default);
            int goes = sim.AddTrip(TravelMode.Car, lane, 10f, on, 190f, 0);
            ulong tick = 0;
            while (!sim.Agents[goes].Granted && tick < 60 * SimConstants.TicksPerSecond) sim.Step(++tick);
            Assert.That(sim.Agents[goes].Granted, Is.True);
            Assert.That(sim.Agents[goes].Speed, Is.GreaterThan(4f));
            int joins = sim.AddTrip(TravelMode.Car, beside, 99f, on, 190f, tick);
            tick = Run(sim, tick, 3);
            Assert.That(sim.Agents[goes].CurrentStep.Traversable, Is.EqualTo(lane));
            Assert.That(sim.Agents[goes].Speed, Is.GreaterThan(4f));
            Run(sim, tick, 120);
            Assert.That(sim.Agents[goes].Arrived && sim.Agents[joins].Arrived, Is.True, "and the other goes behind it");
        }

        [Test]
        public void WhereALaneEndsOnAMotorwayAllStillGetIn([Values(1, 2)] int seed)
        {
            // Three lanes of 400 m, the way on only from two of them, no line painted: every vehicle on the third has to change.
            var b = new TrafficNetworkBuilder();
            int west = b.AddIntersection(new float3(-410, 0, 0)), end = b.AddIntersection(default), east = b.AddIntersection(new float3(420, 0, 0));
            var into = new int[3];
            var on = new int[2];
            for (int i = 0; i < 3; i++) into[i] = b.AddLane(LaneKind.Driving, west, end, new Polyline(new float3(-404, 0, i * 3.75f), new float3(-4, 0, i * 3.75f)), 30f);
            for (int i = 0; i < 2; i++)
            {
                on[i] = b.AddLane(LaneKind.Driving, end, east, new Polyline(new float3(4, 0, i * 3.75f), new float3(404, 0, i * 3.75f)), 30f);
                b.AddTurn(into[i], on[i]);
            }

            TrafficNetwork network = b.Build();
            Assert.That(network.HasLaneChanges, Is.True);
            var sim = new TrafficSim(network);
            sim.SetDetail(DetailMode.Everything, default);
            var random = new Benchmark.Seeded((ulong)seed);
            for (int i = 0; i < 400; i++)
            {
                sim.AddTrip(i % 10 == 0 ? TravelMode.Bus : TravelMode.Car, into[i % 3], 20f, on[random.Range(2)], 380f, (ulong)random.Range(1, 900 * SimConstants.TicksPerSecond));
            }

            Run(sim, 0, 25 * 60);
            Assert.That(sim.Agents.All(a => a.Arrived), Is.True);
            Assert.That(sim.Stats.StuckRemovals, Is.Zero);
        }

        [Test]
        public void ABusStillToChangeOntoATramTrackGoesPastTheLineToWhereItMay([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail)
        {
            // The boarding runs to 2 m before the track's end: only there can a bus change onto it, past the line of its own lane.
            var b = new TrafficNetworkBuilder();
            int west = b.AddIntersection(new float3(-110, 0, 0)), centre = b.AddIntersection(default), east = b.AddIntersection(new float3(210, 0, 0));
            int street = b.AddLane(LaneKind.Driving, west, centre, new Polyline(new float3(-108, 0, 0), new float3(-8, 0, 0)), 13.9f);
            int track = b.AddLane(LaneKind.Tram, west, centre, new Polyline(new float3(-108, 0, 4), new float3(-8, 0, 4)), 13.9f);
            int on = b.AddLane(LaneKind.Tram, centre, east, new Polyline(new float3(8, 0, 4), new float3(208, 0, 4)), 13.9f);
            b.SetBusTrack(track, 0f, 100f);
            b.SetBusTrack(on, 190f, 195f);
            b.AddTurn(track, on);
            b.SetStopBack(street, Back);
            var sim = new TrafficSim(b.Build());
            sim.SetDetail(detail, default);
            int id = sim.AddTrip(TravelMode.Bus, street, 10f, on, 100f, 0);
            Assert.That(id, Is.GreaterThanOrEqualTo(0), "there is a way");
            Run(sim, 0, 120);
            Assert.That(sim.Agents[id].Arrived, Is.True);
        }

        [Test]
        public void ASaveMadeWhileTheyWaitGoesOnAlike([Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail, [Values] bool stretch)
        {
            Crossing c = Make(Rule.Fixed, detail);
            void Paint(TrafficSim sim) { if (stretch) sim.SetClearStretches(new[] { (c.In, 70f, 92f) }); }
            Paint(c.Sim);
            for (int i = 0; i < 8; i++) c.Sim.AddTrip(TravelMode.Car, c.In, 5f, c.Out, 190f, (ulong)(i * 2 * SimConstants.TicksPerSecond));
            for (ulong tick = 0; tick < 40 * SimConstants.TicksPerSecond;)
            {
                // At every whole second, so some save falls between a vehicle's turn and the end of its lane.
                tick = Run(c.Sim, tick, 1);
                using var read = new BinaryReader(new MemoryStream(Bytes(c.Sim)));
                TrafficSim back = TrafficSim.ReadState(read, c.Sim.Network), on;
                using var again = new BinaryReader(new MemoryStream(Bytes(c.Sim)));
                on = TrafficSim.ReadState(again, c.Sim.Network);
                Paint(back);
                Paint(on);
                Run(back, tick, 5);
                Run(on, tick, 3);
                using var third = new BinaryReader(new MemoryStream(Bytes(on)));
                on = TrafficSim.ReadState(third, c.Sim.Network);
                Paint(on);
                Run(on, tick + 3 * (ulong)SimConstants.TicksPerSecond, 2);
                Assert.That(Bytes(on), Is.EqualTo(Bytes(back)), $"saved at tick {tick}");
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheCarTableJobGivesTheManagedStepsPlaces([Values] bool halfCoarse, [Values] bool inBurst,
            [Values(IntersectionControl.Signal, IntersectionControl.StopSign, IntersectionControl.Roundabout)] IntersectionControl control)
        {
            TrafficSim managed = Grid(false, halfCoarse, control), job = Grid(true, halfCoarse, control);
            job.RunCarJobAsManaged = !inBurst; // else the job as it is scheduled: compiled by Burst in Unity
            job.CompareBurstWithManaged = true;
            ulong tick = 0;
            for (int i = 0; i < 90; i++)
            {
                Run(managed, tick, 1);
                tick = Run(job, tick, 1);
                Assert.That(job.BurstMismatch, Is.Null);
                Assert.That(Bytes(job), Is.EqualTo(Bytes(managed)), $"tick {tick}");
            }

            Assert.That(job.CarsFromJob, Is.GreaterThan(10_000));
        }

        /// <summary>
        /// A grid with two lanes each way whose lanes have lines at many distances, some further back than a short lane or a
        /// long vehicle leaves room for, and a few a stretch kept clear before it.
        /// </summary>
        static TrafficSim Grid(bool burst, bool halfCoarse, IntersectionControl control)
        {
            TrafficNetwork network = GridNetwork.Build(new GridNetwork.Options { Columns = 5, Rows = 5, BlockSize = 60f, TwoLanesEachWay = true, FourWayControl = control });
            foreach (Lane lane in network.Lanes)
            {
                if (lane.Kind == LaneKind.Driving) lane.StopBack = lane.Id % 5 * 2.3f;
            }

            var sim = new TrafficSim(network) { BurstMovement = burst };
            if (halfCoarse) sim.SetDetail(DetailMode.Area, new float4(-1000f, -1000f, 120f, 120f));
            sim.SetClearStretches(network.Lanes.Where(l => l.Kind == LaneKind.Driving && l.Id % 11 == 0).Select(l => (l.Id, l.Length - l.StopBack - 12f, l.Length - l.StopBack)));
            List<int> lanes = network.Lanes.Where(l => l.Kind == LaneKind.Driving).Select(l => l.Id).ToList();
            var random = new Benchmark.Seeded(1625);
            for (int i = 0; i < 500; i++)
            {
                int from = lanes[random.Range(lanes.Count)], to = lanes[random.Range(lanes.Count)];
                sim.AddTrip(i % 6 == 0 ? TravelMode.Bus : TravelMode.Car, from, network.Lanes[from].Length * 0.4f, to, network.Lanes[to].Length * 0.6f, (ulong)random.Range(1, 1800));
            }

            return sim;
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void SmallRoundaboutsCloseTogetherDoNotLock([Values(Lanes.RoundaboutSize.SingleLane, Lanes.RoundaboutSize.Compact)] Lanes.RoundaboutSize size)
        {
            // Nine rings with 13 m between them: with lines there each link holds one car, not two, and the queues lock the rings behind.
            // On compact rings, one car to a quarter, the entries without a line must leave room on the ring as well.
            Assert.That(Lanes.ApproachLines.CarSpace, Is.EqualTo(AgentProfile.Car.Footprint), "the rule counts cars as the traffic does");
            TrafficNetwork network = Lanes.TrafficNetworkAdapter.Build(
                Lanes.LaneNetworkBuilder.Build(RingGrid.Build(3, 3, 25f, size: size)), PriorityRule.FirstCome, roundaboutEntriesGiveWay: true).Network;
            List<Lane> outer = network.Lanes.Where(l => l.Kind == LaneKind.Driving && l.Length > 60f).ToList();
            foreach (ulong seed in new ulong[] { 1, 2 })
            {
                var sim = new TrafficSim(network);
                sim.SetDetail(DetailMode.Everything, default);
                var random = new Benchmark.Seeded(seed);
                for (int i = 0; i < 630; i++)
                {
                    Lane from = outer[random.Range(outer.Count)], to = outer[random.Range(outer.Count)];
                    sim.AddTrip(i % 20 == 0 ? TravelMode.Bus : TravelMode.Car, from.Id, 10f, to.Id, to.Length - 10f, (ulong)random.Range(1, 1800 * SimConstants.TicksPerSecond));
                }

                Run(sim, 0, 45 * 60);
                Assert.That(sim.Stats.StuckRemovals, Is.Zero, $"seed {seed}");
                Assert.That(sim.Agents.All(a => a.Arrived), Is.True, $"seed {seed}");
            }
        }

        [Test]
        public void ALaneHoldsOnlyWhatStandsBeforeItsLine()
        {
            // 30 m with the line at 22 m: the third car, 7 m each with its gap, waits before the junction rather than stand in it.
            var b = new TrafficNetworkBuilder();
            int west = b.AddIntersection(new float3(-120, 0, 0)), centre = b.AddIntersection(default), east = b.AddIntersection(new float3(50, 0, 0)), far = b.AddIntersection(new float3(160, 0, 0));
            int first = b.AddLane(LaneKind.Driving, west, centre, new Polyline(new float3(-108, 0, 0), new float3(-8, 0, 0)), 13.9f);
            int middle = b.AddLane(LaneKind.Driving, centre, east, new Polyline(new float3(8, 0, 0), new float3(38, 0, 0)), 13.9f);
            int last = b.AddLane(LaneKind.Driving, east, far, new Polyline(new float3(54, 0, 0), new float3(154, 0, 0)), 13.9f);
            b.AddTurn(first, middle);
            b.AddTurn(middle, last);
            b.SetStopBack(middle, Back);
            var sim = new TrafficSim(b.Build());
            sim.SetLaneBarred(last, true);
            for (int i = 0; i < 6; i++) sim.AddTrip(TravelMode.Car, first, 90f - 12f * i, last, 90f, 0);
            ulong tick = Run(sim, 0, 60);
            float footprint = sim.Agents[0].Profile.Footprint;
            int holds = (int)(22f / footprint);
            Assert.That(sim.Agents.Count(a => a.CurrentStep.Traversable == middle), Is.EqualTo(holds));
            sim.SetLaneBarred(last, false);
            Run(sim, tick, 120);
            Assert.That(sim.Agents.All(a => a.Arrived), Is.True);
        }
    }
}
