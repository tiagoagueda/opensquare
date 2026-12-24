using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Whether two drawn street stops are in each other's way (#1401, C10): by the platform each takes, ramps included, and
    /// the strip its vehicles stand in, not by the side they board on; and the one height a stop's platform and ramps are
    /// worked out from (#1402, #1403). Unity-free.
    /// </summary>
    public class StreetStopOverlapTests
    {
        static LaneSpec L(LaneType type, LaneDirection way, float width, Surface? surface = null) => new LaneSpec(type, way, width, surface);

        const LaneDirection F = LaneDirection.Forward, B = LaneDirection.Backward, Both = LaneDirection.Both;

        /// <summary>core.brt-avenue: a busway about a median of <paramref name="median"/> m.</summary>
        static CrossSection Busway(float median = 2f) => new CrossSection("test.brt", "Busway", RoadClass.Arterial, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, B, 3.25f), L(LaneType.Buffer, Both, 0.6f),
            L(LaneType.Bus, B, 3.5f), L(LaneType.Median, Both, median), L(LaneType.Bus, F, 3.5f),
            L(LaneType.Buffer, Both, 0.6f), L(LaneType.Driving, F, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>core.trolleybus-avenue: a bus lane at each kerb, a driving lane inside it, a 2 m median.</summary>
        static CrossSection Trolleybuses() => new CrossSection("test.trolley", "Trolleybuses", RoadClass.Arterial, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3.5f), L(LaneType.Planting, Both, 1.5f), L(LaneType.Bus, B, 3.5f), L(LaneType.Driving, B, 3.25f),
            L(LaneType.Median, Both, 2f),
            L(LaneType.Driving, F, 3.25f), L(LaneType.Bus, F, 3.5f), L(LaneType.Planting, Both, 1.5f), L(LaneType.Sidewalk, Both, 3.5f),
        });

        /// <summary>core.tram-street, with 3 m pavements.</summary>
        static CrossSection TramStreet() => new CrossSection("test.tram", "Tram street", RoadClass.Collector, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.LightRail, B, 3.2f, Surface.Setts),
            L(LaneType.LightRail, F, 3.2f, Surface.Setts), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>One track used both ways between two lanes.</summary>
        static CrossSection SingleTrack() => new CrossSection("test.single", "Single track", RoadClass.Collector, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.LightRail, Both, 3.2f, Surface.Setts),
            L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>Tram track either side of a 3 m median, a lane outside each track.</summary>
        static CrossSection TramMedian() => new CrossSection("test.trammedian", "Tram median", RoadClass.Collector, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.LightRail, B, 3.2f, Surface.Setts), L(LaneType.Median, Both, 3f),
            L(LaneType.LightRail, F, 3.2f, Surface.Setts), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        static StreetStopPlan Plan(CrossSection section, StreetStopServes serves, float across, float from = 80f, float to = 120f, bool otherSide = false,
            List<int> floors = null, PlatformRules rules = null)
        {
            var site = new StreetStopSite { Section = section, Length = 300f, StartClear = 10f, EndClear = 10f, SpeedKmh = 50f };
            var request = new StreetStopRequest { Serves = serves, From = from, To = to, Across = across, StepFree = true, OtherSideUsed = otherSide, VehicleFloorsMm = floors };
            StreetStopPlan plan = IslandAccesses.Plan(site, request, IslandStreetEnds.None, rules ?? PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());
            return plan;
        }

        static StreetStopPlan Built(CrossSection section, StreetStopServes serves, float across, float from = 80f, float to = 120f)
        {
            StreetStopPlan plan = Plan(section, serves, across, from, to);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            return plan;
        }

        static StreetStopMeeting Meeting(CrossSection section, StreetStopPlan a, StreetStopPlan b)
        {
            StreetStopMeeting meeting = StreetStopOverlaps.Of(section, StreetStopPlace.Of(a), StreetStopPlace.Of(b));
            Assert.That(StreetStopOverlaps.Of(section, StreetStopPlace.Of(b), StreetStopPlace.Of(a)), Is.EqualTo(meeting), "the same whichever was there first");
            return meeting;
        }

        const StreetStopServes Buses = StreetStopServes.Buses, Trams = StreetStopServes.Trams;

        [Test]
        public void AMedianTakesABusStopOnEachSideWhereItIsWideEnough()
        {
            StreetStopPlan forward = Built(Busway(), Buses, 1.5f), backward = Built(Busway(), Buses, -1.5f);
            Assert.That(forward.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(backward.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(forward.Side, Is.EqualTo(-backward.Side));
            Assert.That(Meeting(Busway(), forward, backward), Is.EqualTo(StreetStopMeeting.OtherSide));
            Assert.That(Plan(Busway(), Buses, -1.5f, otherSide: true).Allowed, Is.True, "2.0 m is enough for both sides (C10)");
            Assert.That(Plan(Busway(1.9f), Buses, -1.5f, otherSide: true).Allowed, Is.False, "less is not");

            // The same side again is taken, and past its end it is free.
            Assert.That(Meeting(Busway(), forward, Built(Busway(), Buses, 1.5f, 100f, 140f)), Is.EqualTo(StreetStopMeeting.Clash));
            Assert.That(Meeting(Busway(), forward, Built(Busway(), Buses, -1.5f, 200f, 240f)), Is.EqualTo(StreetStopMeeting.Clear));
        }

        [Test]
        public void AKerbStopIsNotInTheWayOfOneOnTheOtherHalfOfTheStreet()
        {
            CrossSection street = Trolleybuses();
            StreetStopPlan leftKerb = Built(street, Buses, -11f), median = Built(street, Buses, 1.5f);
            Assert.That(leftKerb.Layout, Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(median.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(leftKerb.Side, Is.EqualTo(median.Side), "both board on their lane's left: that says nothing about the street");
            Assert.That(Meeting(street, leftKerb, median), Is.EqualTo(StreetStopMeeting.Clear));
            Assert.That(Meeting(street, leftKerb, Built(street, Buses, 11f)), Is.EqualTo(StreetStopMeeting.Clear), "nor of the other kerb's");
            Assert.That(Meeting(street, leftKerb, Built(street, Buses, -11f, 100f, 140f)), Is.EqualTo(StreetStopMeeting.Clash), "but of its own");
        }

        [Test]
        public void RampsAreInTheWayToo()
        {
            CrossSection street = TramStreet();
            StreetStopPlan first = Built(street, Trams, 8f, 100f, 130f);
            Assert.That(first.Layout, Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(first.RampMetres, Is.EqualTo(3.6f).Within(1e-3f));
            Assert.That(Meeting(street, first, Built(street, Trams, 8f, 131f, 161f)), Is.EqualTo(StreetStopMeeting.Clash), "each ramp would lie in the other's boarding");
            Assert.That(Meeting(street, first, Built(street, Trams, 8f, 138f, 168f)), Is.EqualTo(StreetStopMeeting.Clear));

            // An island's ramps lie beyond its boarding as well.
            StreetStopPlace island = StreetStopPlace.Of(Built(Busway(), Buses, 1.5f));
            Assert.That(island.Ramp, Is.EqualTo(2.16f).Within(1e-3f));
            Assert.That(island.RaisedTo, Is.EqualTo(122.16f).Within(1e-3f));
        }

        [Test]
        public void ATramPlatformBetweenTheTracksSharesNothing()
        {
            CrossSection street = TramMedian();
            StreetStopPlan central = Built(street, Trams, 0.5f);
            Assert.That(central.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(Meeting(street, central, Built(street, Trams, -0.5f)), Is.EqualTo(StreetStopMeeting.Clash), "it serves both tracks already");
            // Either track's kerbside stop stops the trams it serves in the same place.
            Assert.That(Meeting(street, central, Built(street, Trams, 9f)), Is.EqualTo(StreetStopMeeting.Clash));
            Assert.That(Meeting(street, central, Built(street, Trams, -9f)), Is.EqualTo(StreetStopMeeting.Clash));
            // Buses at the kerb stand in their own lane.
            Assert.That(Meeting(street, central, Built(street, Buses, 9f)), Is.EqualTo(StreetStopMeeting.Clear));
        }

        [Test]
        public void SingleTrackHasAKerbStopForEachWay()
        {
            CrossSection street = SingleTrack();
            StreetStopPlan right = Built(street, Trams, 6f), left = Built(street, Trams, -6f);
            Assert.That(right.Strip, Is.EqualTo(left.Strip));
            Assert.That(Meeting(street, right, left), Is.EqualTo(StreetStopMeeting.Clear));
        }

        [Test]
        public void ANewCrossingIsFreeJustBeyondAStopThatEndsWithIt()
        {
            // Two stops alike on one median: the crossing goes just beyond both, whatever a road split did to the last digits.
            var ends = new IslandStreetEnds();
            ends.Keep.Add((77.8399f, 122.1601f));
            var site = new StreetStopSite { Section = Busway(), Length = 300f, StartClear = 10f, EndClear = 10f, SpeedKmh = 50f };
            StreetStopPlan plan = IslandAccesses.Plan(site, new StreetStopRequest { Serves = Buses, From = 80f, To = 120f, Across = 1.5f, OtherSideUsed = true }, ends,
                PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Island.End, Is.EqualTo(1));
        }

        [Test]
        public void AnIslandIsAsHighAsTheVehiclesThatCallNeed()
        {
            PlatformRules japan = PlatformRules.Default();
            japan.StepFree.VerticalMm = 30;
            var tram = new BoardingVehicle(350, true);
            StreetStopPlan plan = Plan(TramMedian(), Trams, 0.5f, floors: new List<int> { 350 }, rules: japan);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Island.HeightMm, Is.EqualTo(350), "as a cape for the same trams");
            Assert.That(plan.Island.RampMetres, Is.EqualTo(japan.Ramp.Length(0.35f)).Within(1e-4f), "its ramps climb that height");
            plan.JudgeCaller(tram, false, japan);
            Assert.That(plan.Callers, Is.EqualTo(BoardingAccess.Level));

            // No height of the region suits them: the card may not say step-free.
            japan.Kind(PlatformKind.Tram).HeightsMm = new[] { 300 };
            StreetStopPlan low = Plan(TramMedian(), Trams, 0.5f, floors: new List<int> { 350 }, rules: japan);
            Assert.That(low.Island.HeightMm, Is.EqualTo(300));
            low.JudgeCaller(tram, false, japan);
            Assert.That(low.Callers, Is.EqualTo(BoardingAccess.Assisted), "the crew's ramp");
            low.JudgeCaller(new BoardingVehicle(350, true, BoardingAids.None, crewed: false), false, japan);
            Assert.That(low.Callers, Is.EqualTo(BoardingAccess.Steps), "nobody aboard to put one out");
        }

        [Test]
        public void AStopWithoutAHeightIsNotStepFree()
        {
            var island = new IslandAccess { Crossing = IslandCrossingKind.Signals, Ramps = true, RampMetres = 0f, HeightMm = 0 };
            Assert.That(island.StepFree, Is.False);
            island.HeightMm = 180;
            Assert.That(island.StepFree, Is.True);
        }

        [Test]
        public void APlatformShorterThanItsModelIsDrawnShorter()
        {
            Assert.That(TramStops.ModelShare(12f), Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(TramStops.ModelShare(30f), Is.EqualTo(1f));
            Assert.That(TramStops.ModelShare(60f), Is.EqualTo(1f), "raised paving lengthens it instead");
        }
    }
}
