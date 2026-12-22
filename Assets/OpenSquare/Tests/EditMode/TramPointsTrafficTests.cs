using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Trams held before facing points until these lie their way and have stopped moving (#1295), in the traffic.</summary>
    public class TramPointsTrafficTests
    {
        /// <summary>Double tram track along x that forks at the origin: straight on, and bending off to the north.</summary>
        static TrafficNetwork Fork(CrossSection branch = null)
        {
            float3[] at = { new float3(0f, 0f, 0f), new float3(-400f, 0f, 0f), new float3(400f, 0f, 0f), new float3(300f, 0f, 220f) };
            var input = new NetworkInput();
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            (int from, int to)[] arms = { (1, 0), (0, 2), (0, 3) };
            for (int i = 0; i < arms.Length; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = arms[i].from, End = arms[i].to,
                    Curve = Bezier3.Line(at[arms[i].from], at[arms[i].to]), Section = i == 2 && branch != null ? branch : RoadPresets.Get(RoadPresets.TramTrack),
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>A branch off street track onto light rail of its own (#1324): points, an indicator and a hold there as between streets.</summary>
        [Test]
        public void StreetTrackBranchingOntoRailwayTrackHasPoints()
        {
            CrossSection lightRail = RailSections.FromRail(RailPresets.Compose(RailKind.LightRail, 2, Electrification.Overhead, RailRules.Current, 1435));
            TrafficNetwork network = Fork(lightRail);
            var sim = new TrafficSim(network);
            KeyValuePair<int, (int[] turns, PointsLie[] lies)>[] points = sim.FacingTramPoints.Where(p => network.Lanes[p.Key].Path.Start.x < -300f).ToArray();
            Assert.That(points.Length, Is.EqualTo(1), "where the track from the west parts");
            int onto = points[0].Value.turns.Select(t => network.Turns[t].ToLane).Single(l => network.Lanes[l].Kind == LaneKind.Rail);
            int track = points[0].Key;
            int tram = sim.AddTrip(TravelMode.Tram, track, 160f, onto, network.Lanes[onto].Length - 20f, 0);
            Assert.That(tram, Is.GreaterThanOrEqualTo(0));
            bool over = false;
            for (ulong tick = 1; tick < 600UL * (ulong)SimConstants.TicksPerSecond && !sim.Agents[tram].Finished; tick++)
            {
                sim.Step(tick);
                int turn = TurnOver(sim, sim.Agents[tram], track);
                if (turn < 0) continue;
                over = true;
                Assert.That(sim.TramPointsAt(track).Branch, Is.EqualTo(turn), "set for the railway before the tram is let on");
                Assert.That(sim.TramPointsAt(track).Moving, Is.False);
            }

            Assert.That(over, Is.True);
            Assert.That(sim.Agents[tram].Arrived, Is.True);
        }

        /// <summary>Two trams one behind the other to different branches; the one behind has the lower number.</summary>
        static TrafficSim TwoTrams(out int front, out int behind, out int track)
        {
            TrafficNetwork network = Fork();
            var sim = new TrafficSim(network);
            var facing = sim.FacingTramPoints.First(p => p.Value.turns.Select(t => network.Turns[t].ToLane).Distinct().Count() >= 2 &&
                network.Lanes[p.Key].Path.Start.x < -300f);
            track = facing.Key;
            int[] to = facing.Value.turns.Select(t => network.Turns[t].ToLane).Where(l => network.Lanes[l].Path.End.x > 100f).Distinct().ToArray();
            Assert.That(to.Length, Is.EqualTo(2), "two branches away from the trams");
            behind = sim.AddTrip(TravelMode.Tram, track, 60f, to[0], network.Lanes[to[0]].Length - 20f, 0);
            front = sim.AddTrip(TravelMode.Tram, track, 160f, to[1], network.Lanes[to[1]].Length - 20f, 0);
            Assert.That(behind, Is.GreaterThanOrEqualTo(0));
            Assert.That(front, Is.GreaterThan(behind));
            return sim;
        }

        /// <summary>The turn at the points a tram is over (its front on it), -1 when its front is not on one.</summary>
        static int TurnOver(TrafficSim sim, TrafficAgent tram, int track)
        {
            if (!tram.Spawned || tram.Finished) return -1;
            int trav = tram.CurrentStep.Traversable;
            if (!sim.Network.IsTurnTraversable(trav)) return -1;
            int turn = sim.Network.TurnOf(trav);
            return sim.Network.Turns[turn].FromLane == track ? turn : -1;
        }

        [Test]
        public void TramsToDifferentBranchesEachWaitForThePointsAndBothGetThrough()
        {
            TrafficSim sim = TwoTrams(out int front, out int behind, out int track);
            bool behindHeld = false;
            for (ulong tick = 1; tick < 600UL * (ulong)SimConstants.TicksPerSecond; tick++)
            {
                sim.Step(tick);
                foreach (int id in new[] { front, behind })
                {
                    int turn = TurnOver(sim, sim.Agents[id], track);
                    if (turn < 0) continue;
                    PointsState state = sim.TramPointsAt(track);
                    Assert.That(state.Branch, Is.EqualTo(turn), $"the points lie the way of the tram on them (tick {tick})");
                    Assert.That(state.Moving, Is.False, $"and do not move under it (tick {tick})");
                }

                TrafficAgent b = sim.Agents[behind];
                behindHeld |= !b.Finished && b.RequestedTurn >= 0 && !b.Granted && b.Waiting == WaitReason.Barrier;
                if (sim.Agents[front].Finished && b.Finished) break;
            }

            Assert.That(sim.Agents[front].Arrived, Is.True, "the tram in front got through");
            Assert.That(sim.Agents[behind].Arrived, Is.True, "and the one behind after it");
            Assert.That(behindHeld, Is.True, "held while the points lay the first one's way or moved");
            Assert.That(sim.TramPoints.Throws, Is.EqualTo(1));
        }

        [Test]
        public void ALoadedGameHoldsTheTramsAsTheSavedOneDoes()
        {
            TrafficSim sim = TwoTrams(out int front, out int behind, out int track);
            ulong tick = 1;
            for (; tick < 600UL * (ulong)SimConstants.TicksPerSecond; tick++)
            {
                sim.Step(tick);
                if (sim.TramPointsAt(track).Moving) break;
            }

            Assert.That(sim.TramPointsAt(track).Moving, Is.True, "saved while they move");
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                sim.WriteState(w);
                sim.TramPoints.Write(w);
            }

            stream.Position = 0;
            TrafficSim loaded;
            using (var r = new BinaryReader(stream))
            {
                loaded = TrafficSim.ReadState(r, sim.Network);
                loaded.ReadTramPoints(r, TramPoints.SaveVersion);
            }

            for (tick++; tick < 900UL * (ulong)SimConstants.TicksPerSecond; tick++)
            {
                sim.Step(tick);
                loaded.Step(tick);
                TrafficAgent a = sim.Agents[behind], b = loaded.Agents[behind];
                Assert.That((b.Step, b.Granted, b.Finished), Is.EqualTo((a.Step, a.Granted, a.Finished)), $"tick {tick}");
                if (a.Finished && sim.Agents[front].Finished) break;
            }

            Assert.That(loaded.Agents[behind].Arrived, Is.True);
        }
    }
}
