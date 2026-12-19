using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;
using LaneKind = OpenSquare.Core.Traffic.LaneKind;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;
using TravelMode = OpenSquare.Core.Traffic.TravelMode;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Single and gauntlet tram track in the lane network (#1263): a strip trams
    /// run both ways is a lane each way in the traffic, joined to the double
    /// track of a passing loop, and the single-track sections tram signals use.
    /// </summary>
    public class TramFormsLaneTests
    {
        /// <summary>A straight line of pieces 100 m long along x, one per preset, node i at x = 100 i.</summary>
        static NetworkInput Line(params string[] presets)
        {
            var input = new NetworkInput();
            for (int i = 0; i <= presets.Length; i++)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(100f * i, 0f, 0f) });
            }

            for (int i = 0; i < presets.Length; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = i, End = i + 1,
                    Curve = Bezier3.Line(new float3(100f * i, 0f, 0f), new float3(100f * (i + 1), 0f, 0f)), Section = RoadPresets.Get(presets[i]),
                });
            }

            input.ShapeJunctions();
            return input;
        }

        static int TramLane(LaneNetwork n, int segment, LaneDirection? direction = null)
        {
            for (int i = 0; i < n.Lanes.Length; i++)
            {
                if (n.Lanes[i].Segment == segment && n.Lanes[i].Type == LaneType.LightRail && (direction == null || n.Lanes[i].Direction == direction)) return i;
            }

            return -1;
        }

        static bool Joined(LaneNetwork n, int from, int to) => n.Turns.Any(t => t.From == from && t.To == to);

        [Test]
        public void TheShippedFormsAreValidAndRunBothWays()
        {
            foreach (string id in new[] { RoadPresets.TramSingleTrack, RoadPresets.TramGauntletStreet })
            {
                CrossSection section = RoadPresets.Get(id);
                Assert.That(section, Is.Not.Null, id);
                Assert.That(section.Validate(), Is.Empty, id);
                Assert.That(section.Lanes.Count(l => l.Type == LaneType.LightRail && l.Direction == LaneDirection.Both), Is.EqualTo(1), id);
            }

            Assert.That(RoadPresets.Get(RoadPresets.TramSingleTrack).Network, Is.EqualTo(TrackNetwork.Tram), "in the track menu");
            Assert.That(RoadPresets.Get(RoadPresets.TramGauntletStreet).Network, Is.EqualTo(TrackNetwork.Road), "in the road menu");

            // The lane editor's "both ways" on a tram track of any road.
            CrossSection street = RoadPresets.Get(RoadPresets.TramStreet);
            int track = street.Lanes.FindIndex(l => l.Type == LaneType.LightRail);
            Assert.That(street.SetDirection(track, LaneDirection.Both).Validate(), Is.Empty);
        }

        [Test]
        public void ASingleTrackWithAPassingLoopIsOneLaneEachWayJoinedToTheLoopsTracks()
        {
            // 0 =single= 1 =single= 2 -double (the loop)- 3 =single= 4
            LaneNetwork n = LaneNetworkBuilder.Build(Line(RoadPresets.TramSingleTrack, RoadPresets.TramSingleTrack, RoadPresets.TramTrack,
                RoadPresets.TramSingleTrack));
            int s1 = TramLane(n, 0), s2 = TramLane(n, 1), s3 = TramLane(n, 3);
            int loopOut = TramLane(n, 2, LaneDirection.Forward), loopBack = TramLane(n, 2, LaneDirection.Backward);
            Assert.That(new[] { s1, s2, s3, loopOut, loopBack }, Has.None.EqualTo(-1));
            Assert.That(LaneNetworkBuilder.IsTwoWayTrack(n.Lanes[s1]), Is.True);
            Assert.That(LaneNetworkBuilder.IsTwoWayTrack(n.Lanes[loopOut]), Is.False);

            // Both ways through the node between the two single pieces, and each way onto its own track of the loop.
            Assert.That(Joined(n, s1, s2) && Joined(n, s2, s1), Is.True, "single track runs on both ways");
            Assert.That(Joined(n, s2, loopOut) && Joined(n, loopBack, s2), Is.True, "into the loop by the track its way, out by the other");
            Assert.That(Joined(n, s2, loopBack) || Joined(n, loopOut, s2), Is.False, "never against a loop track's way");
            Assert.That(Joined(n, loopOut, s3) && Joined(n, s3, loopBack), Is.True);
            Assert.That(n.Turns.Where(t => t.SwitchSize > 0 && n.Lanes[t.From].Type == LaneType.LightRail && n.Lanes[t.To].Type == LaneType.LightRail).Select(t => t.Junction).Distinct(),
                Is.EquivalentTo(new[] { 2, 3 }), "each way has one track, but the wheels pass a switch at each end of the loop (#1279)");

            // The traffic: two lanes for every single piece, on the same rails, trams on both, wired.
            TrafficNetworkAdapter.Result result = TrafficNetworkAdapter.Build(n);
            TrafficNetwork traffic = result.Network;
            var trams = traffic.Lanes.Where(l => l.Kind == LaneKind.Tram).ToList();
            Assert.That(trams.Count, Is.EqualTo(3 * 2 + 2));
            Assert.That(trams.All(l => TrafficNetwork.Allows(l, TravelMode.Tram) && l.Wired), Is.True);
            Assert.That(result.RoadLane.Length, Is.EqualTo(traffic.Lanes.Count), "a road lane for every traffic lane, both ways of a single track too");
            for (int t = 0; t < traffic.Lanes.Count; t++)
            {
                ulong key = (ulong)traffic.Lanes[t].RoadId & ~TrafficNetworkAdapter.ReverseKeyBit;
                Assert.That(key, Is.EqualTo(n.Lanes[result.RoadLane[t]].Key & ~TrafficNetworkAdapter.ReverseKeyBit), $"traffic lane {t}");
            }

            // The single-track sections: the two pieces up to the loop, and the one beyond it.
            TramSingleTrack.Sections sections = TramSections.Of(n);
            var bothWays = Enumerable.Range(0, traffic.Lanes.Count).Where(t => result.RoadLane[t] == s1).ToList();
            Assert.That(bothWays.Count, Is.EqualTo(2), "a traffic lane each way");
            Assert.That(bothWays.All(t => TramSections.SectionOfTrafficLane(sections, result, t) == sections.SectionOf(s1)), Is.True);
            Assert.That(sections.All.Count, Is.EqualTo(2));
            Assert.That(sections.SectionOf(s1), Is.EqualTo(sections.SectionOf(s2)));
            Assert.That(sections.All[sections.SectionOf(s1)].Ends, Is.EquivalentTo(new[] { 0, 2 }));
            Assert.That(sections.All[sections.SectionOf(s3)].Ends, Is.EquivalentTo(new[] { 3, 4 }));
            Assert.That(sections.IsSingle(loopOut) || sections.IsSingle(loopBack), Is.False, "trams pass on the loop");
        }

        [Test]
        public void AGauntletIsOneTramAtATimeBetweenDoubleTrackWithoutSwitches()
        {
            // Double track in a tram street, a gauntlet through the narrow street, double track again.
            LaneNetwork n = LaneNetworkBuilder.Build(Line(RoadPresets.TramStreet, RoadPresets.TramGauntletStreet, RoadPresets.TramStreet));
            int gauntlet = TramLane(n, 1);
            Assert.That(gauntlet, Is.Not.EqualTo(-1));
            Assert.That(n.Lanes[gauntlet].Gauntlet, Is.True);
            Assert.That(n.Lanes[TramLane(n, 0)].Gauntlet, Is.False);
            Assert.That(n.Turns.Count(t => t.To == gauntlet) + n.Turns.Count(t => t.From == gauntlet), Is.GreaterThanOrEqualTo(4),
                "in and out at both ends, each way");

            Assert.That(n.Turns.Any(t => t.SwitchSize > 0 && n.Lanes[t.From].Type.IsTrack()), Is.False, "its rails only close up (#1279)");

            TramSingleTrack.Sections sections = TramSections.Of(n);
            Assert.That(sections.All.Count, Is.EqualTo(1));
            Assert.That(sections.All[0].Gauntlet, Is.True);
            Assert.That(sections.All[0].Ends, Is.EquivalentTo(new[] { 1, 2 }));

            // The same street laid single (its tram strip both ways, not a gauntlet preset) is single track.
            CrossSection single = RoadPresets.Get(RoadPresets.TramGauntletStreet).Clone();
            single.Id = RoadPresets.NarrowStreet;
            NetworkInput input = Line(RoadPresets.TramStreet, RoadPresets.TramGauntletStreet, RoadPresets.TramStreet);
            input.Segments[1].Section = single;
            LaneNetwork plain = LaneNetworkBuilder.Build(input);
            Assert.That(plain.Lanes[TramLane(plain, 1)].Gauntlet, Is.False);
            Assert.That(TramSections.Of(plain).All.Single().Gauntlet, Is.False);
        }
    }
}
