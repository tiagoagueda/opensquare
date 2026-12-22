using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Tram signals on single track in the traffic (#1259 with #1263; docs/TRANSIT.md "Tram signals"): two
    /// trams meeting on a single track between double track, one held at the end signal until the other
    /// has left; and the hold kept through a save.
    /// </summary>
    public class TramSingleTrackTrafficTests
    {
        const float Piece = 300f;

        /// <summary>Double track 0-1, single track 1-2, double track 2-3, each piece 300 m along x.</summary>
        static TrafficNetworkAdapter.Result Line(out LaneNetwork lanes)
        {
            string[] presets = { RoadPresets.TramTrack, RoadPresets.TramSingleTrack, RoadPresets.TramTrack };
            var input = new NetworkInput();
            for (int i = 0; i <= presets.Length; i++)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(Piece * i, 0f, 0f) });
            }

            for (int i = 0; i < presets.Length; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = i, End = i + 1,
                    Curve = Bezier3.Line(new float3(Piece * i, 0f, 0f), new float3(Piece * (i + 1), 0f, 0f)), Section = RoadPresets.Get(presets[i]),
                });
            }

            input.ShapeJunctions();
            lanes = LaneNetworkBuilder.Build(input);
            return TrafficNetworkAdapter.Build(lanes);
        }

        /// <summary>The traffic lane of segment <paramref name="segment"/>'s tram track the given way (any way for single track).</summary>
        static int Track(LaneNetwork lanes, TrafficNetworkAdapter.Result built, int segment, LaneDirection? direction)
        {
            for (int i = 0; i < lanes.Lanes.Length; i++)
            {
                NetLane lane = lanes.Lanes[i];
                if (lane.Segment == segment && lane.Type == LaneType.LightRail && (direction == null || lane.Direction == direction)) return built.TrafficLane[i];
            }

            return -1;
        }

        /// <summary>The single-track section a tram's head is on, -1 for none.</summary>
        static int SectionOf(TrafficSim sim, TrafficAgent tram)
        {
            if (!tram.Spawned || tram.Finished) return -1;
            int trav = tram.CurrentStep.Traversable;
            TrafficNetwork network = sim.Network;
            int lane = network.IsTurnTraversable(trav) ? network.Turns[network.TurnOf(trav)].ToLane : trav;
            return sim.SingleTrackSections.SectionOfLane(lane);
        }

        static TrafficSim TwoTrams(out int east, out int west, out int single)
        {
            TrafficNetworkAdapter.Result built = Line(out LaneNetwork lanes);
            TrafficNetwork network = built.Network;
            Assert.That(network.TramBlocks.Count, Is.EqualTo(1), "one single-track section");
            int inEast = Track(lanes, built, 0, LaneDirection.Forward), outEast = Track(lanes, built, 2, LaneDirection.Forward);
            int inWest = Track(lanes, built, 2, LaneDirection.Backward), outWest = Track(lanes, built, 0, LaneDirection.Backward);
            Assert.That(new[] { inEast, outEast, inWest, outWest }, Has.None.EqualTo(-1));
            single = network.TramBlocks.SectionOfLane(Track(lanes, built, 1, null));
            Assert.That(single, Is.EqualTo(0));
            Assert.That(network.TramBlocks.SectionOfLane(inEast), Is.EqualTo(-1), "trams pass on double track");

            var sim = new TrafficSim(network);
            // The eastbound tram is nearer the single track: it asks first, and the westbound one waits for it.
            east = sim.AddTrip(TravelMode.Tram, inEast, 150f, outEast, network.Lanes[outEast].Length - 20f, 0);
            west = sim.AddTrip(TravelMode.Tram, inWest, 60f, outWest, network.Lanes[outWest].Length - 20f, 0);
            Assert.That(east, Is.GreaterThanOrEqualTo(0), "the eastbound tram has a way");
            Assert.That(west, Is.GreaterThanOrEqualTo(0), "the westbound tram has a way");
            return sim;
        }

        [Test]
        public void TwoTramsMeetingOnSingleTrackOneHoldsAtTheEndSignalUntilTheOtherHasLeft()
        {
            TrafficSim sim = TwoTrams(out int east, out int west, out int single);
            bool westHeld = false, eastHeld = false, calledWhileHeld = false, proceedShown = false;
            for (ulong tick = 1; tick < 600UL * (ulong)SimConstants.TicksPerSecond; tick++)
            {
                sim.Step(tick);
                TrafficAgent e = sim.Agents[east], w = sim.Agents[west];
                bool eOn = SectionOf(sim, e) == single, wOn = SectionOf(sim, w) == single;
                Assert.That(eOn && wOn, Is.False, $"never both on the single track (tick {tick})");
                if (eOn) Assert.That(sim.TramBlocks.Holds(single, east), Is.True, "on the single track it holds it");
                if (wOn) Assert.That(sim.TramBlocks.Holds(single, west), Is.True, "on the single track it holds it");

                if (!w.Finished && w.RequestedTurn >= 0 && !w.Granted && w.Waiting == WaitReason.Barrier)
                {
                    westHeld = true;
                    int end = sim.TramBlocks.EndAt(single, sim.Network.Turns[w.RequestedTurn].Intersection);
                    Assert.That(end, Is.GreaterThanOrEqualTo(0), "it waits at one of the section's ends");
                    calledWhileHeld |= sim.TramBlocks.IsCalled(single, end);
                    Assert.That(sim.TramBlocks.ShowsProceed(single, end), Is.False, "its signal shows stop");
                }

                eastHeld |= !e.Finished && e.Waiting == WaitReason.Barrier;
                if (!e.Finished && e.Granted && e.RequestedTurn >= 0)
                {
                    int end = sim.TramBlocks.EndAt(single, sim.Network.Turns[e.RequestedTurn].Intersection);
                    proceedShown |= end >= 0 && sim.TramBlocks.ShowsProceed(single, end);
                }

                if (e.Finished && w.Finished) break;
            }

            Assert.That(sim.Agents[east].Finished && sim.Agents[east].Arrived, Is.True, "the eastbound tram got through");
            Assert.That(sim.Agents[west].Finished && sim.Agents[west].Arrived, Is.True, "the westbound tram got through after it");
            Assert.That(westHeld, Is.True, "the westbound tram was held at the end signal");
            Assert.That(calledWhileHeld, Is.True, "its call lamp lit while it waited");
            Assert.That(eastHeld, Is.False, "the first to ask was not held");
            Assert.That(proceedShown, Is.True, "the eastbound tram's signal showed proceed as it went in");
            Assert.That(sim.TramBlocks.Occupants(single), Is.EqualTo(0), "both left the single track");
            Assert.That(sim.TramBlocks.Admitted, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void ATramHeldAtTheSignalIsStillHeldAfterASave()
        {
            TrafficSim sim = TwoTrams(out int east, out int west, out int single);
            ulong tick = 1;
            for (; tick < 600UL * (ulong)SimConstants.TicksPerSecond; tick++)
            {
                sim.Step(tick);
                TrafficAgent w = sim.Agents[west];
                if (w.Waiting == WaitReason.Barrier && sim.TramBlocks.Holds(single, east)) break;
            }

            Assert.That(sim.TramBlocks.Holds(single, east), Is.True, "the eastbound tram holds the single track");

            // The traffic and its blocks through a save, as TrafficSaveSection and TramBlocksSaveSection write them.
            using var stream = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                sim.WriteState(w);
                sim.TramBlocks.Write(w);
            }

            stream.Position = 0;
            TrafficSim loaded;
            using (var r = new System.IO.BinaryReader(stream))
            {
                loaded = TrafficSim.ReadState(r, sim.Network);
                loaded.TramBlocks.Read(r, SingleTrackBlocks.SaveVersion);
                loaded.CheckTramBlocks();
            }

            Assert.That(loaded.TramBlocks.Holds(single, east), Is.True, "the hold came through the save");
            Assert.That(loaded.TramBlocks.Holds(single, west), Is.False);
            for (tick++; tick < 900UL * (ulong)SimConstants.TicksPerSecond; tick++)
            {
                loaded.Step(tick);
                TrafficAgent e = loaded.Agents[east], wb = loaded.Agents[west];
                Assert.That(SectionOf(loaded, e) == single && SectionOf(loaded, wb) == single, Is.False, $"never both on the single track (tick {tick})");
                if (e.Finished && wb.Finished) break;
            }

            Assert.That(loaded.Agents[east].Arrived && loaded.Agents[west].Arrived, Is.True, "both got through after the load");
        }
    }
}
