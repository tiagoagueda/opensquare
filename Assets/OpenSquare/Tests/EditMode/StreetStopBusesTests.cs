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
