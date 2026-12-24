using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Buses coming off the tram track of an island they called at (#1558) on the tram avenue, where the island's new crossing
    /// ends the street 6.1 m past the boarding: the inner lane shares the outer one's path there, so a bus joins it with its
    /// tail still beside that stretch. The distances are worked out in .NET (<c>StreetStopBusesTests</c>).
    /// </summary>
    public class BusesLeavingTramTracksTests
    {
        static readonly long Noon = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        /// <summary>The boarding, metres along the avenue's middle piece (from x = 0 to the new crossing).</summary>
        const float From = 80f, To = 120f, Crossing = 126.1f;

        /// <summary>The avenue from x = -300 to 500 with joints at 0 and at the new crossing, a shared island right of the forward track between them; <paramref name="cut"/>: buses' boarding reaches the track's end, as where a junction cuts the street back; <paramref name="crossing"/>: where the middle piece ends; <paramref name="beyond"/>: no solid line keeps buses from leaving the track past the crossing (#1567).</summary>
        static TrafficNetwork Avenue(bool cut = false, float crossing = Crossing, bool beyond = false)
        {
            var input = new NetworkInput();
            foreach (float x in new[] { -300f, 0f, crossing, 500f }) input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, 0f) });
            for (int s = 0; s < 3; s++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(s + 1), Start = s, End = s + 1, Curve = Bezier3.Line(input.Nodes[s].Position, input.Nodes[s + 1].Position), Section = RoadPresets.Get(RoadPresets.TramAvenue),
                });
            }

            if (!beyond)
            {
                CrossSection solid = input.Segments[2].Section.Clone();
                LaneSpec beside = solid.Lanes[7]; // the inner lane beside the track
                beside.Change = LaneChangeBan.Left;
                solid.Lanes[7] = beside;
                input.Segments[2].Section = solid;
            }

            input.ShapeJunctions();
            input.Segments[1].Stops = new List<StopOnStreet> { new StopOnStreet { Id = 9, T = (From + To) * 0.5f / crossing, Across = 4.5f, Length = To - From } };
            input.Segments[1].BusTracks = new List<BusTrack> { new BusTrack(5, From / crossing, cut ? 1f : To / crossing) };
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        static Lane BusTrackOf(TrafficNetwork network)
        {
            foreach (Lane lane in network.Lanes)
            {
                if (lane.TakesBuses) return lane;
            }

            return null;
        }

        /// <summary>The lane straight on from the end of <paramref name="lane"/>.</summary>
        static int Beyond(TrafficNetwork network, int lane)
        {
            foreach (int id in network.Lanes[lane].TurnsAtEnd)
            {
                Turn turn = network.Turns[id];
                if (turn.FromLane == lane && turn.Kind == TurnKind.Straight) return turn.ToLane;
            }

            Assert.Fail("no way on from lane " + lane);
            return -1;
        }

        static AgentProfile Bus(float length)
        {
            AgentProfile p = AgentProfile.Bus.Clone();
            p.Length = length;
            return p;
        }

        /// <summary>A bus setting off from the island's edge for the street beyond the crossing.</summary>
        static int SetOff(TrafficSim sim, float length, ulong tick)
        {
            Lane track = BusTrackOf(sim.Network);
            Assert.That(track, Is.Not.Null, "buses use the track");
            int inner = track.LeftLane >= 0 ? track.LeftLane : track.RightLane;
            Assert.That(inner, Is.GreaterThanOrEqualTo(0));
            int bus = sim.AddTrip(TravelMode.Bus, track.Id, track.BusBoardingTo - 1f, Beyond(sim.Network, inner), 150f, tick, Bus(length));
            Assert.That(bus, Is.GreaterThanOrEqualTo(0), "it has a way on");
            return bus;
        }

        [Test]
        public void ABusLeavesTheTrackBeforeTheNewCrossing([Values(12f, 18f)] float length, [Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail)
        {
            var sim = new TrafficSim(Avenue());
            sim.SetDetail(detail, default);
            int bus = SetOff(sim, length, 1);
            for (int i = 0; i < 90 * SimConstants.TicksPerSecond && !sim.Agents[bus].Finished; i++) sim.Step(sim.Tick + 1);
            Assert.That(sim.Agents[bus].Arrived, Is.True);
            Assert.That(sim.Stats.LaneChanges, Is.GreaterThanOrEqualTo(1), "off the track");
        }

        [Test]
        public void WhereTheTrackPastTheCrossingLetsItOffItDrivesOnAndChangesThere([Values(12f, 18f)] float length, [Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail)
        {
            var sim = new TrafficSim(Avenue(beyond: true));
            sim.SetDetail(detail, default);
            Lane track = BusTrackOf(sim.Network);
            int beyond = Beyond(sim.Network, track.Id);
            Assert.That(sim.Network.Lanes[beyond].BusesLeaveOnly, Is.True);
            int bus = SetOff(sim, length, 1);
            bool overCrossing = false;
            int changedFrom = -1;
            float changedAt = 0f;
            for (int i = 0; i < 90 * SimConstants.TicksPerSecond && !sim.Agents[bus].Finished; i++)
            {
                sim.Step(sim.Tick + 1);
                TrafficAgent a = sim.Agents[bus];
                overCrossing |= a.Spawned && !a.Finished && a.CurrentStep.Traversable == beyond;
                if (a.LaneChangedFrom < 0 || changedFrom >= 0) continue;
                changedFrom = a.LaneChangedFrom;
                changedAt = a.Distance;
            }

            Assert.That(sim.Agents[bus].Arrived, Is.True);
            Assert.That(overCrossing, Is.True, "on along the track");
            if (detail == DetailMode.Everything) // away from the views a trip ends beside its lane without the change
            {
                Assert.That(changedFrom, Is.EqualTo(beyond), "off it past the crossing, not over the island's end");
                Assert.That(changedAt, Is.GreaterThanOrEqualTo(length - 0.5f).And.LessThanOrEqualTo(length + 40f), "once its tail is clear of the crossing, not at the far end");
            }
            Assert.That(sim.Stats.StuckRemovals, Is.EqualTo(0));
        }

        [Test]
        public void InHeavyTrafficItIsLetInAndNobodyElseChangesOnTheStretch([Values(12f, 18f)] float length, [Values(DetailMode.Everything, DetailMode.Nothing)] DetailMode detail)
        {
            var sim = new TrafficSim(Avenue());
            sim.SetDetail(detail, default);
            SharedStretch s = sim.Network.SharedStretches[0];
            foreach (int lane in s.Lanes)
            {
                // More than the one path past the island can take, for over seven minutes.
                for (int i = 0; i < 150; i++) sim.AddTrip(TravelMode.Car, lane, 10f, Beyond(sim.Network, lane), 300f, (ulong)(i * 3 * SimConstants.TicksPerSecond));
            }

            int bus = SetOff(sim, length, 60ul * (ulong)SimConstants.TicksPerSecond);
            for (int i = 0; i < 240 * SimConstants.TicksPerSecond && !sim.Agents[bus].Finished; i++)
            {
                sim.Step(sim.Tick + 1);
                if (detail != DetailMode.Everything) continue;
                Assert.That(sim.OverlapOnStretches(), Is.LessThanOrEqualTo(0f), "nobody in anybody, tick " + sim.Tick);
                for (int k = 0; k < s.Lanes.Length; k++)
                {
                    foreach (int id in sim.QueueOf(s.Lanes[k]))
                    {
                        TrafficAgent car = sim.Agents[id];
                        if (id == bus || car.LaneChangedFrom < 0 || car.LaneChangeTick != sim.Tick) continue;
                        Assert.That(car.Distance < s.From[k] || car.Distance >= s.To[k], Is.True, $"car {id} changed lanes on the shared stretch, tick {sim.Tick}");
                    }
                }
            }

            Assert.That(sim.Agents[bus].Arrived, Is.True, "let in while the cars still come");
            Assert.That(sim.Stats.StuckRemovals, Is.EqualTo(0));
        }

        [Test]
        public void ABusWaitingFarPastTheIslandHoldsNobodyAtTheStretch()
        {
            // The street runs on 180 m past the island: the bus changes there or at the line, clear of the shared stretch.
            var sim = new TrafficSim(Avenue(crossing: 300f));
            sim.SetDetail(DetailMode.Everything, default);
            Lane track = BusTrackOf(sim.Network);
            Assert.That(track, Is.Not.Null, "buses use the track");
            int inner = track.LeftLane >= 0 ? track.LeftLane : track.RightLane;
            SharedStretch s = sim.Network.SharedStretches[0];
            int place = System.Array.IndexOf(s.Lanes, inner);
            Assert.That(place, Is.GreaterThanOrEqualTo(0));
            Assert.That(s.Lanes.Length, Is.EqualTo(2));
            int outer = s.Lanes[1 - place];
            float length = sim.Network.Lanes[inner].Length;
            Assert.That(length - s.To[place], Is.GreaterThan(100f));

            // The inner lane is full at the line, as at a red light, so the bus beside those cars finds no gap.
            sim.SetStopHold(inner, length - 3f);
            AgentProfile slow = AgentProfile.Car.Clone();
            slow.MaxSpeed = 4f; // they set off at half of it, so they stop where they are held
            for (int i = 0; i < 5; i++) sim.AddTrip(TravelMode.Car, inner, length - 11f - i * 7f, Beyond(sim.Network, inner), 150f, 1, slow);
            for (int i = 0; i < 15 * SimConstants.TicksPerSecond; i++) sim.Step(sim.Tick + 1);
            Assert.That(sim.QueueOf(inner).Count, Is.EqualTo(5), "they stand at the line");
            AgentProfile twelve = Bus(12f);
            twelve.MaxSpeed = 8f;
            int bus = sim.AddTrip(TravelMode.Bus, track.Id, track.Length - 20f, Beyond(sim.Network, inner), 150f, sim.Tick + 1, twelve);
            Assert.That(bus, Is.GreaterThanOrEqualTo(0), "it has a way on");
            for (int i = 0; i < 30 * SimConstants.TicksPerSecond && sim.Agents[bus].StoppedSince == ulong.MaxValue; i++) sim.Step(sim.Tick + 1);
            Assert.That(sim.Agents[bus].StoppedSince, Is.Not.EqualTo(ulong.MaxValue), "it waits at the line");

            int car = sim.AddTrip(TravelMode.Car, outer, 10f, Beyond(sim.Network, outer), 150f, sim.Tick + 1);
            bool Past() => sim.Agents[car].Step > 0 || sim.Agents[car].Distance > s.To[1 - place];
            for (int i = 0; i < 60 * SimConstants.TicksPerSecond && !Past(); i++) sim.Step(sim.Tick + 1);
            Assert.That(sim.Agents[bus].CurrentStep.Traversable, Is.EqualTo(track.Id), "the bus still waits on the track");
            Assert.That(Past(), Is.True, "the car went on past the island all the same");
        }

        static BusLineInput Line()
        {
            var line = new BusLineInput
            {
                Number = 1, Shape = LineShape.Loop, Timetable = Timetable.Every(120), Depot = (1, new float2(-290f, -14.3f)), Buses = 1,
                TrackStops = new HashSet<long> { 3 }, StopFronts = new Dictionary<long, float> { [3] = (To - From) * 0.5f },
            };
            line.Stops.AddRange(new List<(long, float2)> { (2, new float2(-200f, -14.3f)), (3, new float2((From + To) * 0.5f, -4.5f)), (4, new float2(300f, -14.3f)), (5, new float2(-200f, 14.3f)) });
            return line;
        }

        [Test]
        public void ABusStandingOnATrackBusesUseNoMoreSetsOffFromTheLaneBesideIt()
        {
            var sim = new TrafficSim(Avenue());
            var buses = new BusService();
            buses.Rebuild(sim, new[] { Line() }, 0);
            BusService.Run Run() => buses.Lines[0].Runs[0];
            bool OnTrack() => Run().Agent < 0 && Run().At == 1 && Run().Lane >= 0 && sim.Network.Lanes[Run().Lane].TakesBuses;
            void Step()
            {
                sim.Step(sim.Tick + 1);
                buses.Update(sim.Tick, Noon);
            }

            for (int i = 0; i < 15 * 60 * SimConstants.TicksPerSecond && !OnTrack(); i++) Step();
            Assert.That(OnTrack(), Is.True, "it calls at the island in the track");

            // A junction cuts the street back over the island's end while it stands there.
            sim = TrafficSim.Rebuild(sim, Avenue(cut: true));
            Assert.That(BusTrackOf(sim.Network), Is.Null);
            buses.Rebuild(sim, new[] { Line() }, sim.Tick);
            int noRoute = buses.Stats.NoRoute, calls = buses.Stats.StopCalls;
            for (int i = 0; i < 15 * 60 * SimConstants.TicksPerSecond; i++) Step();
            Assert.That(buses.Stats.NoRoute, Is.EqualTo(noRoute), "it finds its way on");
            Assert.That(buses.Stats.StopCalls, Is.GreaterThanOrEqualTo(calls + 4), "and keeps going round, calling beside the island");
            Assert.That(sim.Stats.StuckRemovals, Is.EqualTo(0));
        }
    }
}
