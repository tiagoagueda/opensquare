using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Buses calling at tram islands and capes (#1558, C2): the plan (who calls, the lane buses come from, refusals where
    /// they cannot), a bus boarding there by a bus's rules, and the lane network letting buses use the track along an
    /// island (changing in before the boarding and out after it, never by choice, never cars). Unity-free.
    /// </summary>
    public class StreetStopBusesTests
    {
        static LaneSpec L(LaneType type, LaneDirection way, float width, Surface? surface = null) => new LaneSpec(type, way, width, surface);

        const LaneDirection F = LaneDirection.Forward, B = LaneDirection.Backward, Both = LaneDirection.Both;

        /// <summary>Grass track between two lanes each way: a tram island beside the track (strips 3 and 4 the tracks, 5 the lane beside the island).</summary>
        static CrossSection Grass(LaneChangeBan nextToIsland = LaneChangeBan.None)
        {
            LaneSpec beside = L(LaneType.Driving, F, 3.5f);
            beside.Change = nextToIsland;
            return new CrossSection("test.grass", "Grass", RoadClass.Arterial, 50f / 3.6f, new[]
            {
                L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, B, 3.5f), L(LaneType.LightRail, B, 3.2f, Surface.Grass),
                L(LaneType.LightRail, F, 3.2f, Surface.Grass), beside, L(LaneType.Driving, F, 3.5f), L(LaneType.Sidewalk, Both, 3f),
            });
        }

        /// <summary>core.tram-street: pavement 3, lane 3.25, two 3.2 m tracks in paving, lane 3.25, pavement 3 (a cape over the lane).</summary>
        static CrossSection TramStreet() => new CrossSection("test.tram", "Tram street", RoadClass.Collector, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.LightRail, B, 3.2f, Surface.Setts),
            L(LaneType.LightRail, F, 3.2f, Surface.Setts), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>One grass track used both ways, two lanes each way beside it.</summary>
        static CrossSection SingleTrack() => new CrossSection("test.single", "Single track", RoadClass.Arterial, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, B, 3.5f), L(LaneType.LightRail, Both, 3.2f, Surface.Grass),
            L(LaneType.Driving, F, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Sidewalk, Both, 3f),
        });

        static StreetStopSite Site(CrossSection section) => new StreetStopSite { Section = section, Length = 200f, StartClear = 10f, EndClear = 10f, SpeedKmh = 50f };

        const StreetStopServes Shared = StreetStopServes.Trams | StreetStopServes.Buses;

        static StreetStopPlan Plan(CrossSection section, float across, StreetStopServes serves = Shared) =>
            IslandAccesses.Plan(Site(section), new StreetStopRequest { Serves = serves, From = 80f, To = 120f, Across = across, StepFree = true }, IslandStreetEnds.None,
                PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());

        [Test]
        public void BusesCallAtATramIslandFromTheLaneBesideIt()
        {
            StreetStopPlan plan = Plan(Grass(), 4.2f);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Layout, Is.EqualTo(StreetStopLayout.Island));
            Assert.That(plan.Serves, Is.EqualTo(Shared), "trams and buses both call");
            Assert.That(plan.BusesCall, Is.True);
            Assert.That(plan.Strip, Is.EqualTo(4), "they stand in the track");
            Assert.That(plan.BusLane, Is.EqualTo(5), "coming from the lane beyond the island, running the track's way");
            Assert.That(plan.Kind, Is.EqualTo(PlatformKind.Tram), "the platform is a tram's, at its height");
            Assert.That(plan.Island, Is.Not.Null, "its crossing and ramps as for trams alone");
            Assert.That(plan.Island.StepFree, Is.True);
            Assert.That(plan.Markings, Is.Empty, "no bus box painted on the track");
            Assert.That(StreetStopBuses.OnTheTrack(plan.Layout, plan.Serves), Is.True);

            StreetStopPlan trams = Plan(Grass(), 4.2f, StreetStopServes.Trams);
            Assert.That(trams.Serves, Is.EqualTo(StreetStopServes.Trams), "only when asked");
            Assert.That(trams.BusLane, Is.EqualTo(-1));
            Assert.That(trams.CostCents, Is.EqualTo(plan.CostCents), "buses calling cost nothing more");
        }

        [Test]
        public void OnATramAvenueBusesComeOverTheBufferBesideTheTrack()
        {
            CrossSection avenue = RoadPresets.Get(RoadPresets.TramAvenue);
            StreetStopPlan plan = Plan(avenue, 4.5f);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Layout, Is.EqualTo(StreetStopLayout.Island));
            Assert.That(avenue.Lanes[plan.Strip].Type, Is.EqualTo(LaneType.LightRail));
            Assert.That(avenue.Lanes[plan.BusLane].Type, Is.EqualTo(LaneType.Driving), "the lane beyond the 0.6 m buffer");
            Assert.That(plan.BusLane, Is.EqualTo(plan.Strip + 2 * plan.Side));
        }

        [Test]
        public void BusesCallAtACapeInTheLaneItTakes()
        {
            StreetStopPlan plan = Plan(TramStreet(), 5f);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Layout, Is.EqualTo(StreetStopLayout.Cape));
            Assert.That(plan.Serves, Is.EqualTo(Shared));
            Assert.That(plan.BusLane, Is.EqualTo(4), "the lane the cape takes, which runs over the track there (#1286)");
            Assert.That(plan.StepFree, Is.True, "the cape is raised as for trams");
            Assert.That(StreetStopBuses.OnTheTrack(plan.Layout, plan.Serves), Is.False, "they keep to their lane, on the track's path");
        }

        [Test]
        public void BusesCallOnlyWhereTheyCanReachTheTrack()
        {
            StreetStopPlan kerb = Plan(TramStreet(), 8f);
            Assert.That(kerb.Allowed, Is.False, "a tram stop at the kerb: buses have their own stop there");
            Assert.That(kerb.Reason, Is.EqualTo(StreetStopPlan.BusesOnlyAtIslands));

            StreetStopPlan single = Plan(SingleTrack(), 2.8f);
            Assert.That(single.Layout, Is.EqualTo(StreetStopLayout.Island), single.Reason);
            Assert.That(single.Allowed, Is.False);
            Assert.That(single.Reason, Is.EqualTo(StreetStopPlan.TrackBothWays));

            // A solid line on the island's lane, on its drivers' left (towards the track): no change onto it.
            StreetStopPlan solid = Plan(Grass(LaneChangeBan.Left), 4.2f);
            Assert.That(solid.Allowed, Is.False);
            Assert.That(solid.Reason, Is.EqualTo(StreetStopPlan.SolidLineToTrack));
            StreetStopPlan otherSide = Plan(Grass(LaneChangeBan.Right), 4.2f);
            Assert.That(otherSide.Allowed, Is.True, "a solid line on the other side keeps nobody off the track");
        }

        [Test]
        public void ABusBoardsATramPlatformByABussRules()
        {
            var shared = new StreetBoarding(true, true, PlatformKind.Tram, 300, busesToo: true);
            Assert.That(shared.KindFor(bus: true), Is.EqualTo(PlatformKind.Bus));
            Assert.That(shared.KindFor(bus: false), Is.EqualTo(PlatformKind.Tram));
            Assert.That(new StreetBoarding(true, true, PlatformKind.Tram, 300).KindFor(bus: true), Is.EqualTo(PlatformKind.Tram), "a tram stop only trams call at");
            PlatformRules rules = PlatformRules.Default();
            var bus = new BoardingVehicle(250, true);
            Assert.That(StreetStopAccess.At(shared, bus, rules, bus: true), Is.EqualTo(BoardingAccess.Level), "its ramp onto the 300 mm platform");
            var plain = new StreetBoarding(true, false, PlatformKind.Tram, 0, busesToo: true);
            Assert.That(StreetStopAccess.At(plain, bus, rules, bus: true), Is.EqualTo(BoardingAccess.Steps), "not step-free without the raised platform");
            Assert.That(StreetStopAccess.IsBus(TransitMode.Trolleybus), Is.True);
            Assert.That(StreetStopAccess.IsBus(TransitMode.Tram), Is.False);
        }

        /// <summary>The grass street 200 m long between two nodes, with buses on its forward track along 80–120 m.</summary>
        static (TrafficNetwork network, int track, int other, int beside) Network(bool buses)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(0f, 0f, 0f) });
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(200f, 0f, 0f) });
            input.Segments.Add(new NetworkInput.Segment { Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(input.Nodes[0].Position, input.Nodes[1].Position), Section = Grass() });
            input.ShapeJunctions();
            NetworkInput.Segment seg = input.Segments[0];
            float span = 200f - seg.StartTrim - seg.EndTrim;
            if (buses) seg.BusTracks = new List<BusTrack> { new BusTrack(4, (80f - seg.StartTrim) / span, (120f - seg.StartTrim) / span) };
            LaneNetwork lanes = LaneNetworkBuilder.Build(input);
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(lanes);
            int Of(int strip)
            {
                for (int i = 0; i < lanes.Lanes.Length; i++)
                {
                    if (lanes.Lanes[i].Index == strip && !lanes.Lanes[i].Pocket) return built.TrafficLane[i];
                }

                return -1;
            }

            return (built.Network, Of(4), Of(3), Of(5));
        }

        [Test]
        public void BusesUseTheTrackAlongTheIslandButCarsDoNot()
        {
            (TrafficNetwork network, int track, int other, int beside) = Network(buses: true);
            Assert.That(track, Is.GreaterThanOrEqualTo(0));
            Lane t = network.Lanes[track];
            Assert.That(t.Kind, Is.EqualTo(LaneKind.Tram));
            Assert.That(t.TakesBuses, Is.True);
            Assert.That(network.Lanes[other].TakesBuses, Is.False, "the other way's track is the trams' own");
            Assert.That(TrafficNetwork.Allows(t, TravelMode.Bus), Is.True);
            Assert.That(TrafficNetwork.Allows(t, TravelMode.Car), Is.False);
            Assert.That(TrafficNetwork.Allows(t, TravelMode.Tram), Is.True);

            Assert.That(t.LeftLane == beside || t.RightLane == beside, Is.True, "the lane beyond the island is its neighbour");
            Assert.That(network.MayChange(beside, track, TravelMode.Bus), Is.True, "buses change onto it");
            Assert.That(network.MayChange(track, beside, TravelMode.Bus), Is.True, "and off it");
            Assert.That(network.MayChange(beside, track, TravelMode.Car), Is.False, "cars do not");
            Assert.That(network.IsBusTrackChange(beside, track), Is.True, "only a route calling there changes onto it");

            float along = t.BusBoardingFrom, to = t.BusBoardingTo;
            Assert.That(to - along, Is.EqualTo(40f).Within(1f), "the boarding");
            float scale = network.Lanes[beside].Length / t.Length;
            Assert.That(network.ChangeOpenAt(beside, track, (along - 10f) * scale), Is.True, "before the island");
            Assert.That(network.ChangeOpenAt(beside, track, (along + 20f) * scale), Is.False, "not through it");
            Assert.That(network.ChangeOpenAt(track, beside, along + 20f), Is.False);
            Assert.That(network.ChangeOpenAt(track, beside, to + 2f), Is.True, "after it");
        }

        /// <summary>The tram avenue from 0 to a new crossing at <paramref name="crossing"/> and on to 300 m, a shared island beside <paramref name="strip"/> boarding along 80–<paramref name="to"/> m (strips 4 and 5 the tracks, 7 the inner lane beside the island).</summary>
        static (TrafficNetwork network, int track, int inner) Avenue(float crossing, float to = 120f, int strip = 5, float from = 80f)
        {
            var input = new NetworkInput();
            foreach (float x in new[] { 0f, crossing, 300f }) input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, 0f) });
            for (int s = 0; s < 2; s++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(s + 1), Start = s, End = s + 1, Curve = Bezier3.Line(input.Nodes[s].Position, input.Nodes[s + 1].Position), Section = RoadPresets.Get(RoadPresets.TramAvenue),
                });
            }

            input.ShapeJunctions();
            NetworkInput.Segment seg = input.Segments[0];
            Assert.That(seg.EndTrim, Is.EqualTo(0f).Within(0.01f), "a crossing on a straight street cuts nothing back");
            seg.Stops = new List<StopOnStreet> { new StopOnStreet { Id = 9, T = (from + to) * 0.5f / crossing, Across = strip == 5 ? 4.5f : -4.5f, Length = to - from } };
            seg.BusTracks = new List<BusTrack> { new BusTrack(strip, math.saturate(from / crossing), math.saturate(to / crossing)) };
            LaneNetwork lanes = LaneNetworkBuilder.Build(input);
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(lanes);
            return (built.Network, built.TrafficLane[strip], built.TrafficLane[strip == 5 ? 7 : 2]);
        }

        [Test]
        public void PastAnIslandOnTheAvenueTheFrontOfABusHasRoomToLeaveTheTrackButItsTailHasNot()
        {
            // The tool's new crossing: a 3.6 m ramp (300 mm at 1 in 12) and 2.5 m past the boarding, where the road is split.
            float ramp = IslandAccesses.RampMetres(PlatformKind.Tram, PlatformRules.Default());
            float open = ramp + IslandAccesses.CrossingGap;
            Assert.That(open, Is.EqualTo(6.1f).Within(0.05f));
            (TrafficNetwork network, int track, int inner) = Avenue(120f + open);
            Lane t = network.Lanes[track], beside = network.Lanes[inner];
            Assert.That(t.TakesBuses, Is.True);
            Assert.That(t.Length - t.BusBoardingTo, Is.EqualTo(open).Within(0.1f), "the track past the boarding");
            Assert.That(network.ChangeOpenAt(track, inner, t.Length - 0.1f), Is.True, "open to a bus standing at the line");

            // The inner lane is taken by the island and runs over the outer one until about 2 m past the boarding.
            Assert.That(network.SharedStretches.Count, Is.EqualTo(1));
            SharedStretch s = network.SharedStretches[0];
            Assert.That(System.Array.IndexOf(s.Lanes, track), Is.EqualTo(-1), "the track is no part of it");
            int place = System.Array.IndexOf(s.Lanes, inner);
            Assert.That(place, Is.GreaterThanOrEqualTo(0));
            float past = beside.Length - s.To[place];
            Assert.That(past, Is.EqualTo(4.1f).Within(0.3f), "what is left of the inner lane after it");

            // At the line, a bus of either length still has its tail beside the boarding and the shared stretch.
            foreach ((float bus, float besideBoarding) in new[] { (12f, 5.9f), (18f, 11.9f) })
            {
                Assert.That(bus - open, Is.EqualTo(besideBoarding).Within(0.1f), bus + " m bus: its tail beside the boarding");
                Assert.That(past, Is.LessThan(bus), bus + " m bus: never clear of the stretch, so it joins with its tail beside it (TrafficSim.JoinsPast)");
            }
        }

        /// <summary>The avenue to a new crossing at 126.1 m, an island's track before it, and on past it: the track and the inner lane of either piece. <paramref name="side"/>: a street from the side at the crossing; <paramref name="stopBeyond"/>: a tram stop on the far piece; <paramref name="solid"/>: a solid line between the inner lane and the track there.</summary>
        static (TrafficNetwork network, int track, int beyond, int inner) Past(float end = 300f, bool side = false, bool stopBeyond = false, bool solid = false)
        {
            const float crossing = 126.1f;
            var input = new NetworkInput();
            foreach (float3 p in new[] { new float3(0f, 0f, 0f), new float3(crossing, 0f, 0f), new float3(end, 0f, 0f) }) input.Nodes.Add(new NetworkInput.Node { Position = p });
            if (side) input.Nodes.Add(new NetworkInput.Node { Position = new float3(crossing, 0f, -200f) });
            foreach ((int from, int to) in side ? new[] { (0, 1), (1, 2), (3, 1) } : new[] { (0, 1), (1, 2) })
            {
                CrossSection section = RoadPresets.Get(from == 3 ? RoadPresets.Collector : RoadPresets.TramAvenue).Clone();
                if (solid && from == 1)
                {
                    LaneSpec inner = section.Lanes[7];
                    inner.Change = LaneChangeBan.Left;
                    section.Lanes[7] = inner;
                }

                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(input.Segments.Count + 1), Start = from, End = to, Curve = Bezier3.Line(input.Nodes[from].Position, input.Nodes[to].Position), Section = section,
                });
            }

            input.ShapeJunctions();
            // Further back from a junction, which cuts the street back.
            float back = side ? 30f : 0f;
            input.Segments[0].BusTracks = new List<BusTrack> { new BusTrack(5, (80f - back) / crossing, (120f - back) / crossing) };
            if (stopBeyond) input.Segments[1].Stops = new List<StopOnStreet> { new StopOnStreet { Id = 9, T = 0.6f, Across = 4.5f, Length = 40f } };
            LaneNetwork lanes = LaneNetworkBuilder.Build(input);
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(lanes);
            int far = lanes.SegmentLaneStart[1];
            return (built.Network, built.TrafficLane[5], built.TrafficLane[far + 5], built.TrafficLane[far + 7]);
        }

        [Test]
        public void PastTheIslandsCrossingTheTrackTakesBusesOnlyToLeaveIt()
        {
            (TrafficNetwork network, int track, int beyond, int inner) = Past();
            Lane from = network.Lanes[track], on = network.Lanes[beyond];
            Assert.That(from.TakesBuses && !from.BusesLeaveOnly, Is.True, "they call on it");
            Assert.That(from.BusesLeaveBeyond, Is.True, "and drive on over the crossing");
            Assert.That(on.TakesBuses && on.BusesLeaveOnly, Is.True);
            Assert.That(on.LeftLane == inner || on.RightLane == inner, Is.True, "beside the inner lane");
            Assert.That(network.MayChange(beyond, inner, TravelMode.Bus), Is.True, "off the track there");
            Assert.That(network.ChangeOpenAt(beyond, inner, 15f), Is.True, "with no island in the way");
            Assert.That(network.MayChange(inner, beyond, TravelMode.Bus), Is.False, "never onto it");
            Assert.That(network.MayChange(inner, beyond, TravelMode.Car), Is.False);
            bool straightOn = false;
            foreach (int id in from.TurnsAtEnd) straightOn |= network.Turns[id].ToLane == beyond && network.Allows(network.Turns[id], TravelMode.Bus);
            Assert.That(straightOn, Is.True, "a bus may drive from the one to the other");
        }

        [Test]
        public void BusesDoNotRunOnAlongTrackTheyCouldNotLeave()
        {
            void Not((TrafficNetwork network, int track, int beyond, int inner) at, string why)
            {
                Assert.That(at.network.Lanes[at.track].TakesBuses, Is.True, why + ": they still call at the island");
                Assert.That(at.network.Lanes[at.track].BusesLeaveBeyond, Is.False, why);
                Assert.That(at.network.Lanes[at.beyond].TakesBuses, Is.False, why);
                Assert.That(at.network.Lanes[at.beyond].LeftLane < 0 && at.network.Lanes[at.beyond].RightLane < 0, Is.True, why);
            }

            Not(Past(end: 180f), "54 m to the next junction");
            Not(Past(stopBeyond: true), "a tram stop stands there");
            Not(Past(solid: true), "a solid line");
            Not(Past(side: true), "a junction, not a crossing: the bus turns off as its own way goes");
        }

        [Test]
        public void ATrackABusCouldNotLeaveAgainIsNotForBuses()
        {
            // A junction built on the new crossing cuts the street back over the island's end: the boarding reaches the track's end.
            (TrafficNetwork cut, int track, int inner) = Avenue(112.8f);
            Assert.That(cut.Lanes[track].TakesBuses, Is.False, "cut back over the island's end");
            Assert.That(cut.MayChange(inner, track, TravelMode.Bus), Is.False, "buses call from the lane beside it");

            Assert.That(Avenue(121.5f) is var tight && tight.network.Lanes[tight.track].TakesBuses, Is.False, "1.5 m past the boarding");
            Assert.That(Avenue(122.5f) is var plain && plain.network.Lanes[plain.track].TakesBuses, Is.True, "2.5 m: a new crossing without ramps");

            // The other way the track starts at the street's end, so there it is the boarding's start that counts.
            Assert.That(Avenue(200f, 120f, 4, 1f) is var back && back.network.Lanes[back.track].TakesBuses, Is.False);
            Assert.That(Avenue(200f, 200f, 4) is var on && on.network.Lanes[on.track].TakesBuses, Is.True, "they come onto it from the street before");
        }

        [Test]
        public void TheEndOfABusTrackIsAlwaysOpen()
        {
            var builder = new TrafficNetworkBuilder();
            int a = builder.AddIntersection(new float3(0f, 0f, 0f)), b = builder.AddIntersection(new float3(100f, 0f, 0f));
            int track = builder.AddLane(LaneKind.Tram, a, b, new Polyline(new[] { new float3(0f, 0f, 0f), new float3(100f, 0f, 0f) }), 13.9f, 1);
            int beside = builder.AddLane(LaneKind.Driving, a, b, new Polyline(new[] { new float3(0f, 0f, -4f), new float3(100f, 0f, -4f) }), 13.9f, 2);
            builder.SetBusTrack(track, 60f, 100f);
            TrafficNetwork network = builder.Build();
            Assert.That(network.ChangeOpenAt(track, beside, 80f), Is.False, "closed along the boarding");
            Assert.That(network.ChangeOpenAt(track, beside, 99f), Is.True, "but never to the line, whatever the boarding");
        }

        [Test]
        public void WithoutABusStopThereTheTrackIsTheTramsAlone()
        {
            (TrafficNetwork network, int track, int _, int beside) = Network(buses: false);
            Lane t = network.Lanes[track];
            Assert.That(t.TakesBuses, Is.False);
            Assert.That(TrafficNetwork.Allows(t, TravelMode.Bus), Is.False);
            Assert.That(t.LeftLane, Is.EqualTo(-1));
            Assert.That(t.RightLane, Is.EqualTo(-1));
            Assert.That(network.MayChange(beside, track, TravelMode.Bus), Is.False);
        }
    }
}
