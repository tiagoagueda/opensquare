using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A street's cross-section changed under a drawn stop (#1401, <see cref="StreetStopPlan.Refit"/>): the stop keeps its
    /// lane or track, the parking lane it took and its place across, comes back exactly when the change is undone, and a
    /// change that would take one of them away is refused. Unity-free.
    /// </summary>
    public class StreetStopRefitTests
    {
        const LaneDirection F = LaneDirection.Forward, B = LaneDirection.Backward, Both = LaneDirection.Both;

        static LaneSpec L(LaneType type, LaneDirection way, float width, Surface? surface = null) => new LaneSpec(type, way, width, surface);

        static CrossSection Section(params LaneSpec[] lanes) => new CrossSection("test.refit", "Refit", RoadClass.Collector, 50f / 3.6f, lanes);

        /// <summary>A drawn stop as the plan of a press at <paramref name="across"/> builds it.</summary>
        static StreetStopFit Drawn(CrossSection section, StreetStopServes serves, float across, bool stepFree = false, bool takeParking = false)
        {
            StreetStopPlan plan = StreetStopPlan.Check(new StreetStopSite { Section = section, Length = 200f },
                new StreetStopRequest { Serves = serves, From = 50f, To = 90f, Across = across, StepFree = stepFree, TakeParking = takeParking },
                PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            return new StreetStopFit
            {
                Layout = plan.Layout, Serves = plan.Serves, Side = plan.Side, StepFree = plan.StepFree, HoldSignal = plan.HoldSignal,
                Strip = plan.Strip, ParkingStrip = plan.ParkingStrip, Across = plan.Across, PlatformWidth = plan.PlatformWidth, RaisedRoadWidth = plan.RaisedRoadWidth,
            };
        }

        static string Refit(CrossSection was, CrossSection becomes, ref StreetStopFit stop) =>
            StreetStopPlan.Refit(was, becomes, TrafficSide.Right, TrafficSide.Right, ref stop, PlatformRules.Default());

        /// <summary>The change is allowed, and undoing it gives the stop back as it was; answers the stop between the two.</summary>
        static StreetStopFit ThereAndBack(CrossSection was, CrossSection becomes, StreetStopFit stop)
        {
            StreetStopFit moved = stop;
            Assert.That(Refit(was, becomes, ref moved), Is.Null);
            StreetStopFit back = moved;
            Assert.That(Refit(becomes, was, ref back), Is.Null, "undone");
            Assert.That(back.Strip, Is.EqualTo(stop.Strip));
            Assert.That(back.ParkingStrip, Is.EqualTo(stop.ParkingStrip));
            Assert.That(back.Across, Is.EqualTo(stop.Across).Within(1e-4f));
            Assert.That(back.PlatformWidth, Is.EqualTo(stop.PlatformWidth).Within(1e-4f));
            Assert.That(back.RaisedRoadWidth, Is.EqualTo(stop.RaisedRoadWidth).Within(1e-4f));
            return moved;
        }

        static CrossSection TramAvenue() => RoadPresets.Get(RoadPresets.TramAvenue).Clone();

        [TestCase(StreetStopServes.Trams)]
        [TestCase(StreetStopServes.Trams | StreetStopServes.Buses)]
        public void AnIslandKeepsItsTrackWhenAParkingLaneIsAddedAcrossTheStreet(StreetStopServes serves)
        {
            CrossSection avenue = TramAvenue();
            StreetStopFit stop = Drawn(avenue, serves, 4.5f);
            Assert.That(stop.Layout, Is.EqualTo(StreetStopLayout.Island));
            Assert.That(stop.Strip, Is.EqualTo(5), "the forward track");

            CrossSection parked = avenue.Clone();
            parked.Lanes.Insert(1, L(LaneType.Parking, B, 2.2f));
            StreetStopFit moved = ThereAndBack(avenue, parked, stop);
            Assert.That(moved.Strip, Is.EqualTo(6), "still the forward track, not the backward one now fifth");
            Assert.That(moved.Across, Is.EqualTo(stop.Across + 1.1f).Within(1e-3f), "the centre line moved by half the new lane");
        }

        [Test]
        public void AStopIsNotLeftWithoutItsTrack()
        {
            CrossSection avenue = TramAvenue();
            StreetStopFit stop = Drawn(avenue, StreetStopServes.Trams, 4.5f);
            CrossSection noTrams = avenue.Clone();
            noTrams.Lanes.RemoveAll(l => l.Type == LaneType.LightRail);
            StreetStopFit same = stop;
            Assert.That(Refit(avenue, noTrams, ref same), Is.EqualTo(StreetStopPlan.StopLosesItsPlace));
            Assert.That(same.Strip, Is.EqualTo(stop.Strip), "and the stop is as it was");
            Assert.That(same.Across, Is.EqualTo(stop.Across));
        }

        [Test]
        public void ABusStopKeepsTheKerbLane()
        {
            CrossSection street = Section(L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Driving, F, 3.25f),
                L(LaneType.Sidewalk, Both, 3f));
            StreetStopFit stop = Drawn(street, StreetStopServes.Buses, 8f);
            Assert.That(stop.Strip, Is.EqualTo(3));

            // Wider on the left by more than a lane: the nearest lane to where the stop was is not its own.
            CrossSection wider = street.Clone();
            wider.Lanes.Insert(1, L(LaneType.Driving, B, 3.25f));
            wider.Lanes.Insert(1, L(LaneType.Parking, B, 2.2f));
            Assert.That(ThereAndBack(street, wider, stop).Strip, Is.EqualTo(5));

            // The kerb lane made a bus lane is the same lane to a bus.
            CrossSection busLane = street.Clone();
            busLane.Lanes[3] = L(LaneType.Bus, F, 3.25f);
            Assert.That(ThereAndBack(street, busLane, stop).Strip, Is.EqualTo(3));

            // No pavement left to wait on, or the traffic turned round: refused.
            CrossSection noPavement = street.Clone();
            noPavement.Lanes.RemoveAt(4);
            StreetStopFit copy = stop;
            Assert.That(Refit(street, noPavement, ref copy), Is.EqualTo(StreetStopPlan.StopLosesItsPlace));
            CrossSection turned = street.Clone();
            for (int i = 1; i <= 3; i++) turned.Lanes[i] = L(LaneType.Driving, B, 3.25f);
            Assert.That(Refit(street, turned, ref copy), Is.EqualTo(StreetStopPlan.StopLosesItsPlace));
        }

        [Test]
        public void TheParkingLaneTakenFollowsAndCannotGo()
        {
            CrossSection street = Section(L(LaneType.Sidewalk, Both, 2.5f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f),
                L(LaneType.Parking, F, 2.2f), L(LaneType.Sidewalk, Both, 2.5f));
            StreetStopFit stop = Drawn(street, StreetStopServes.Buses, 7f, stepFree: true, takeParking: true);
            Assert.That(stop.ParkingStrip, Is.EqualTo(3));

            CrossSection both = street.Clone();
            both.Lanes.Insert(1, L(LaneType.Parking, B, 2.2f));
            StreetStopFit moved = ThereAndBack(street, both, stop);
            Assert.That(moved.Strip, Is.EqualTo(3));
            Assert.That(moved.ParkingStrip, Is.EqualTo(4), "the right-hand parking lane still");

            // Wide enough now without it: the pavement stays brought out, so undo finds it so.
            CrossSection wide = street.Clone();
            wide.Lanes[4] = L(LaneType.Sidewalk, Both, 4f);
            Assert.That(ThereAndBack(street, wide, stop).ParkingStrip, Is.EqualTo(3));

            CrossSection cycle = street.Clone();
            cycle.Lanes[3] = L(LaneType.Biking, F, 2.2f);
            Assert.That(Refit(street, cycle, ref stop), Is.EqualTo(StreetStopPlan.StopLosesItsPlace));
        }

        [Test]
        public void AKerbTooNarrowForItsRampsIsRefused()
        {
            CrossSection street = Section(L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f));
            CrossSection narrow = street.Clone();
            narrow.Lanes[3] = L(LaneType.Sidewalk, Both, 2.5f);
            StreetStopFit raised = Drawn(street, StreetStopServes.Buses, 7f, stepFree: true);
            Assert.That(Refit(street, narrow, ref raised), Is.EqualTo(StreetStopPlan.StopLosesItsPlace), "no clear footway beside the ramps");
            ThereAndBack(street, narrow, Drawn(street, StreetStopServes.Buses, 7f));
        }

        [Test]
        public void ATramStopAtTheKerbNeedsItsSignalWhereTrafficComesBetween()
        {
            CrossSection atKerb = Section(L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f),
                L(LaneType.LightRail, F, 3.2f, Surface.Setts), L(LaneType.Sidewalk, Both, 3f));
            StreetStopFit stop = Drawn(atKerb, StreetStopServes.Trams, 8f);
            Assert.That(stop.Layout, Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(stop.HoldSignal, Is.False);
            CrossSection between = atKerb.Clone();
            between.Lanes.Insert(4, L(LaneType.Driving, F, 3.25f));
            Assert.That(Refit(atKerb, between, ref stop), Is.EqualTo(StreetStopPlan.StopLosesItsPlace));

            StreetStopFit held = Drawn(between, StreetStopServes.Trams, 9.5f, stepFree: true);
            Assert.That(held.Layout, Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(held.HoldSignal, Is.True);
            StreetStopFit alone = ThereAndBack(between, atKerb, held);
            Assert.That(alone.RaisedRoadWidth, Is.EqualTo(0f), "no road between the kerb and the track");
        }

        [Test]
        public void MediansCapesAndCentralPlatformsReadBackAsTheyWereDrawn()
        {
            // A change elsewhere in the street: every layout is found again.
            CrossSection busway = RoadPresets.Get(RoadPresets.TrolleybusAvenue).Clone();
            StreetStopFit median = Drawn(busway, StreetStopServes.Buses, 2.5f);
            Assert.That(median.Layout, Is.EqualTo(StreetStopLayout.Median));
            ThereAndBack(busway, Parked(busway), median);

            CrossSection avenue = TramAvenue();
            StreetStopFit central = Drawn(avenue, StreetStopServes.Trams, 0.5f);
            Assert.That(central.Layout, Is.EqualTo(StreetStopLayout.Median));
            ThereAndBack(avenue, Parked(avenue), central);

            CrossSection tramStreet = Section(L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.LightRail, B, 3.2f, Surface.Setts),
                L(LaneType.LightRail, F, 3.2f, Surface.Setts), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f));
            StreetStopFit cape = Drawn(tramStreet, StreetStopServes.Trams, 5f);
            Assert.That(cape.Layout, Is.EqualTo(StreetStopLayout.Cape));
            ThereAndBack(tramStreet, Parked(tramStreet), cape);
        }

        /// <summary>The place of a stop <see cref="Drawn"/> gave, without ramps.</summary>
        static StreetStopPlace Place(StreetStopFit fit) => new StreetStopPlace(fit.Layout, fit.Serves, fit.Strip, fit.Side, fit.Across, fit.PlatformWidth, 50f, 90f, 0f);

        /// <summary>Two stops over the same stretch follow a change, each allowed by itself; answers whether the two are.</summary>
        static string Together(CrossSection was, CrossSection becomes, ref StreetStopFit a, ref StreetStopFit b, PlatformRules rules = null)
        {
            StreetStopPlace oldA = Place(a), oldB = Place(b);
            Assert.That(Refit(was, becomes, ref a), Is.Null);
            Assert.That(Refit(was, becomes, ref b), Is.Null);
            return StreetStopPlan.RefitTogether(was, becomes, new[] { oldA, oldB }, new[] { oldA.Refitted(a), oldB.Refitted(b) }, rules ?? PlatformRules.Default());
        }

        [Test]
        public void TwoStopsMayNotEndUpInOneLane()
        {
            CrossSection avenue = RoadPresets.Get(RoadPresets.TrolleybusAvenue).Clone(), oneLane = avenue.Clone();
            StreetStopFit kerb = Drawn(avenue, StreetStopServes.Buses, 11f), median = Drawn(avenue, StreetStopServes.Buses, 1.5f);
            Assert.That(kerb.Layout, Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(median.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(median.Strip, Is.EqualTo(kerb.Strip - 1));
            Assert.That(oneLane.Lanes[median.Strip].Type, Is.EqualTo(LaneType.Driving));
            oneLane.Lanes.RemoveAt(median.Strip);

            Assert.That(Together(avenue, oneLane, ref kerb, ref median), Is.EqualTo(StreetStopPlan.StopsWouldMeet));
            Assert.That(median.Strip, Is.EqualTo(kerb.Strip), "each finds the one lane left");

            // A city saved with two such stops: its street still changes, and the lane may come back.
            StreetStopFit savedKerb = kerb, savedMedian = median;
            Assert.That(Together(oneLane, Parked(oneLane), ref kerb, ref median), Is.Null, "they met before");
            Assert.That(Together(Parked(oneLane), oneLane, ref kerb, ref median), Is.Null, "undone");
            Assert.That(Together(oneLane, avenue, ref savedKerb, ref savedMedian), Is.Null);
            Assert.That(savedMedian.Strip, Is.EqualTo(savedKerb.Strip - 1), "apart again");
        }

        [Test]
        public void AMedianUsedFromBothSidesStaysWideEnoughForBoth()
        {
            CrossSection Busway(float median)
            {
                CrossSection s = RoadPresets.Get(RoadPresets.BusRapidTransitAvenue).Clone();
                s.Lanes[s.Lanes.FindIndex(l => l.Type == LaneType.Median)] = L(LaneType.Median, Both, median);
                return s;
            }

            PlatformRules rules = PlatformRules.Default();
            rules.StreetStops.MedianMinWidth = 2.4f;
            StreetStopFit forward = Drawn(Busway(2.6f), StreetStopServes.Buses, 1.6f), backward = Drawn(Busway(2.6f), StreetStopServes.Buses, -1.6f);
            StreetStopFit a = forward, b = backward;
            Assert.That(Together(Busway(2.6f), Busway(2.5f), ref a, ref b, rules), Is.Null);
            a = forward;
            b = backward;
            Assert.That(Together(Busway(2.6f), Busway(2.2f), ref a, ref b, rules), Is.EqualTo(StreetStopPlan.StopLosesItsPlace), "enough for one side only");
            Assert.That(Together(Busway(2.2f), Busway(2.1f), ref a, ref b, rules), Is.Null, "too narrow already");
        }

        /// <summary>The street with a parking lane added at its left kerb.</summary>
        static CrossSection Parked(CrossSection street)
        {
            CrossSection parked = street.Clone();
            int kerb = parked.Lanes.FindIndex(l => l.Type != LaneType.Sidewalk && l.Type != LaneType.Planting);
            parked.Lanes.Insert(kerb, L(LaneType.Parking, B, 2.2f));
            return parked;
        }
    }
}
