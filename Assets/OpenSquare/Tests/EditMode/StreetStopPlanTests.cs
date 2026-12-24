using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Drawn street stops (#1401, #1404, C2, C7, C8, C10, C11, A15): where a bus or tram stop stands across its street, the
    /// lane its vehicles stand in, its berths, markings, price and judgements, and step-free boarding at street stops.
    /// Unity-free.
    /// </summary>
    public class StreetStopPlanTests
    {
        static LaneSpec L(LaneType type, LaneDirection way, float width, Surface? surface = null) => new LaneSpec(type, way, width, surface);

        const LaneDirection F = LaneDirection.Forward, B = LaneDirection.Backward, Both = LaneDirection.Both;

        /// <summary>A two-way street, one lane each way, pavements 3 m (right-hand traffic: the right lane runs forward).</summary>
        static CrossSection Street() => new CrossSection("test.street", "Street", RoadClass.Local, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>Two lanes each way about a median of <paramref name="median"/> m.</summary>
        static CrossSection Avenue(float median) => new CrossSection("test.avenue", "Avenue", RoadClass.Arterial, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, B, 3.25f), L(LaneType.Median, Both, median),
            L(LaneType.Driving, F, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>Two lanes each way, no median.</summary>
        static CrossSection FourLanes() => new CrossSection("test.four", "Four lanes", RoadClass.Arterial, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, B, 3.25f),
            L(LaneType.Driving, F, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>Tram track either side of a 3 m median, a lane outside each track.</summary>
        static CrossSection TramMedian() => new CrossSection("test.trammedian", "Tram median", RoadClass.Collector, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.LightRail, B, 3.2f, Surface.Setts), L(LaneType.Median, Both, 3f),
            L(LaneType.LightRail, F, 3.2f, Surface.Setts), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>A one-way street, two lanes forward.</summary>
        static CrossSection OneWay() => new CrossSection("test.oneway", "One way", RoadClass.Local, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, F, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>A bus lane at the kerb, a parking strip between it and the pavement.</summary>
        static CrossSection BusLane() => new CrossSection("test.buslane", "Bus lane", RoadClass.Collector, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Bus, F, 3.25f),
            L(LaneType.Parking, F, 2.2f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>core.tram-street: pavement 3, lane 3.25, two 3.2 m tracks in paving, lane 3.25, pavement 3.</summary>
        static CrossSection TramStreet() => new CrossSection("test.tram", "Tram street", RoadClass.Collector, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.LightRail, B, 3.2f, Surface.Setts),
            L(LaneType.LightRail, F, 3.2f, Surface.Setts), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        static StreetStopSite Site(CrossSection section, float length = 200f, float clear = 15f) =>
            new StreetStopSite { Section = section, Length = length, StartClear = clear, EndClear = clear, SpeedKmh = 50f };

        static StreetStopPlan Bus(CrossSection section, float across, float from = 50f, float to = 90f, bool otherSide = false) =>
            StreetStopPlan.Check(Site(section), new StreetStopRequest { Serves = StreetStopServes.Buses, From = from, To = to, Across = across, OtherSideUsed = otherSide },
                PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());

        static StreetStopPlan Tram(CrossSection section, float across, float from = 50f, float to = 90f) =>
            StreetStopPlan.Check(Site(section), new StreetStopRequest { Serves = StreetStopServes.Trams, From = from, To = to, Across = across },
                PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());

        [Test]
        public void OnThePavementABusStopsInTheKerbLaneWithBerthsFromItsLength()
        {
            StreetStopPlan plan = Bus(Street(), 7f);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Layout, Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(plan.Strip, Is.EqualTo(2), "the right lane, the kerb lane on that side");
            Assert.That(plan.Side, Is.EqualTo(1));
            Assert.That(plan.Across, Is.EqualTo(3.25f).Within(1e-4f), "at the kerb");
            Assert.That(plan.PlatformWidth, Is.EqualTo(3f));
            // C8: 40 m ÷ (12 m + 3 m gap), the gap after the last not needed: two buses at once.
            Assert.That(plan.Berths, Is.EqualTo(PlatformRules.Default().StreetStops.Berths(40f, StreetStopPlan.DefaultBusMetres)));
            Assert.That(plan.Berths, Is.EqualTo(2));
            Assert.That(plan.Runs, Is.EqualTo(1));
            Assert.That(plan.Front, Is.EqualTo(90f), "the first bus stands at the far end the way it runs");

            StreetStopPlan left = Bus(Street(), -7f);
            Assert.That(left.Strip, Is.EqualTo(1));
            Assert.That(left.Side, Is.EqualTo(-1));
            Assert.That(left.Front, Is.EqualTo(50f), "the left lane runs back along the street");
        }

        [Test]
        public void ABusStopsOnlyAtTheKerbLaneOrBesideABoardingPlatform()
        {
            // C7: the inner lane of a road without a median: refused.
            StreetStopPlan inner = Bus(FourLanes(), 1.5f);
            Assert.That(inner.Strip, Is.EqualTo(3));
            Assert.That(inner.Allowed, Is.False);
            Assert.That(inner.Reason, Is.EqualTo(StreetStopPlan.NotAtKerb));

            // An inner lane beside a 3 m median: the median is its platform.
            StreetStopPlan median = Bus(Avenue(3f), 1.6f);
            Assert.That(median.Allowed, Is.True, median.Reason);
            Assert.That(median.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(median.Strip, Is.EqualTo(4));
            Assert.That(median.Side, Is.EqualTo(-1), "the median is to the lane's left");
            Assert.That(median.Across, Is.EqualTo(0f).Within(1e-4f));

            // Too narrow a median to wait on (A15: the bus side minimum).
            StreetStopPlan narrow = Bus(Avenue(1.5f), 0.75f + 1f);
            Assert.That(narrow.Allowed, Is.False);
            Assert.That(narrow.Reason, Is.EqualTo(StreetStopPlan.TooNarrow));
        }

        [Test]
        public void AMedianUsedFromBothSidesIsAtLeastTheStreetMinimum()
        {
            // C10: 2.0 m is enough for a median used from both sides (street medians only), narrower is refused.
            Assert.That(Bus(Avenue(2.2f), 1.1f + 1f, otherSide: true).Allowed, Is.True);
            StreetStopPlan narrow = Bus(Avenue(2.2f), 1.1f + 1f, otherSide: true);
            Assert.That(narrow.Worst.IsWarning, Is.True, "below the preferred width");
            Limit both = StreetStopPlan.WidthLimit(StreetStopLayout.Median, PlatformKind.Bus, true, PlatformRules.Default());
            Assert.That(both.Hard, Is.EqualTo(2f));
            Assert.That(both.VerdictOf(1.9f), Is.EqualTo(LimitVerdict.Refuse));
        }

        [Test]
        public void TheLeftKerbOfAOneWayStreetTakesABusStop()
        {
            StreetStopPlan plan = Bus(OneWay(), -7f);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Strip, Is.EqualTo(1));
            Assert.That(plan.Side, Is.EqualTo(-1));
            Assert.That(plan.Runs, Is.EqualTo(1));
            Assert.That(plan.Front, Is.EqualTo(90f));
        }

        [Test]
        public void ABusLaneWithParkingBesideItIsTheKerbLane()
        {
            CrossSection section = BusLane();
            StreetStopPlan plan = Bus(section, 20f);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Strip, Is.EqualTo(3), "the bus lane, past the parking strip");
            Assert.That(StreetStopPlan.KerbSideOf(section, 2), Is.EqualTo(0), "the general lane beside it is not at the kerb");
        }

        [Test]
        public void NoBusStopInALaneBusesDoNotUse()
        {
            CrossSection section = Street();
            section.SetLaneVehicles(2, LaneVehicles.Car | LaneVehicles.Bike);
            StreetStopPlan plan = Bus(section, 7f);
            Assert.That(plan.Allowed, Is.False);
            Assert.That(plan.Reason, Is.EqualTo(StreetStopPlan.NotABusLane));
        }

        [Test]
        public void ABusStopHasMarkingsAndCostsItsParts()
        {
            StreetStopPlan plan = Bus(Street(), 7f);
            Assert.That(plan.Markings.Count, Is.EqualTo(3), "a bar at each end and a dashed line along the traffic side");
            Assert.That(plan.Markings[2].Dashed, Is.True);
            Assert.That(plan.MarkingMetres, Is.EqualTo(40f + 2 * 3.25f).Within(1e-3f));
            Assert.That(plan.Costs.Exists(c => c.key == StreetStopKeys.Pole), Is.True);
            Assert.That(plan.Costs.Exists(c => c.key == StreetStopKeys.Markings), Is.True);
            Assert.That(plan.Costs.Exists(c => c.key == StreetStopKeys.TramPlatform), Is.False, "no platform at the kerb");
            long pole = StreetStopCosts.Default().Part(StreetStopKeys.Pole).PriceCents(PartMeasure.One, new PriceFactors());
            Assert.That(plan.CostCents, Is.GreaterThan(pole));

            StreetStopPlan shelter = StreetStopPlan.Check(Site(Street()), new StreetStopRequest { Serves = StreetStopServes.Buses, From = 50f, To = 90f, Across = 7f, Shelter = true },
                PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());
            Assert.That(shelter.Costs.Exists(c => c.key == StreetStopKeys.Shelter), Is.True);
            Assert.That(shelter.CostCents, Is.GreaterThan(plan.CostCents));
        }

        /// <summary>#1557: ticket validators, one a berth, are in the stop's price.</summary>
        [Test]
        public void ValidatorsCostOneABerth()
        {
            var request = new StreetStopRequest { Serves = StreetStopServes.Buses, From = 50f, To = 90f, Across = 7f };
            StreetStopPlan bare = StreetStopPlan.Check(Site(Street()), request, PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());
            request.Validators = true;
            StreetStopPlan fitted = StreetStopPlan.Check(Site(Street()), request, PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());
            Assert.That(bare.Validators, Is.False);
            Assert.That(fitted.Validators, Is.True);
            Assert.That(fitted.Berths, Is.GreaterThan(1), "40 m takes more than one bus");
            long one = StationPartCosts.Default().Part(StationPartKeys.Validator).PriceCents(PartMeasure.One, new PriceFactors());
            Assert.That(fitted.CostCents - bare.CostCents, Is.EqualTo(one * fitted.Berths), "a station validator's price each");
        }

        [Test]
        public void TramStopsTakeTheFormUnderThePointer()
        {
            CrossSection section = TramStreet();
            StreetStopPlan kerb = Tram(section, 8f);
            Assert.That(kerb.Allowed, Is.True, kerb.Reason);
            Assert.That(kerb.Serves, Is.EqualTo(StreetStopServes.Trams));
            Assert.That(kerb.Layout, Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(kerb.Tram.Form, Is.EqualTo(TramStopForm.Kerbside), "traffic lanes between the kerb and the track");
            Assert.That(kerb.Strip, Is.EqualTo(3));
            Assert.That(kerb.Markings, Is.Empty);

            StreetStopPlan central = Tram(TramMedian(), 0.2f);
            Assert.That(central.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(central.Allowed, Is.True, central.Reason);
            Assert.That(central.PlatformWidth, Is.EqualTo(TramStops.CentralPlatformMetres).Within(1e-4f));
            Assert.That(central.Costs.Exists(c => c.key == StreetStopKeys.TramPlatform), Is.True);

            StreetStopPlan cape = Tram(section, 5f);
            Assert.That(cape.Layout, Is.EqualTo(StreetStopLayout.Cape), "over the traffic lane: the pavement brought out to the track");
            Assert.That(cape.Strip, Is.EqualTo(3));
            Assert.That(cape.Runs, Is.EqualTo(1));
        }

        [Test]
        public void AnIslandStopCostsItsPlatformAndTheIsland()
        {
            // Grass track does not carry traffic past a cape: an island beside it where the lane can narrow (#1286).
            var section = new CrossSection("test.grass", "Grass", RoadClass.Arterial, 50f / 3.6f, new[]
            {
                L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, B, 3.5f), L(LaneType.LightRail, B, 3.2f, Surface.Grass),
                L(LaneType.LightRail, F, 3.2f, Surface.Grass), L(LaneType.Driving, F, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Sidewalk, Both, 3f),
            });
            StreetStopPlan island = Tram(section, 4.2f);
            Assert.That(island.Layout, Is.EqualTo(StreetStopLayout.Island));
            Assert.That(island.Costs.Exists(c => c.key == StreetStopKeys.IslandExtra), Is.True);
            Assert.That(island.Worst.IsWarning, Is.True, "a 2.5 m island is narrower than the preferred 3 m");
        }

        [Test]
        public void ATramStopNeedsTramTrack()
        {
            StreetStopPlan plan = Tram(Street(), 7f);
            Assert.That(plan.Allowed, Is.False);
            Assert.That(plan.Reason, Is.EqualTo(StreetStopPlan.NoTramTrack));
        }

        [Test]
        public void AStopKeepsOffTheJunctionsAndIsLongEnough()
        {
            StreetStopPlan clipped = Bus(Street(), 7f, 0f, 40f);
            Assert.That(clipped.From, Is.EqualTo(15f), "kept off the junction at the start");
            Assert.That(clipped.Allowed, Is.True);

            StreetStopPlan shortStop = Bus(Street(), 7f, 50f, 53f);
            Assert.That(shortStop.Allowed, Is.False);
            Assert.That(shortStop.Reason, Is.EqualTo(StreetStopPlan.TooShort));

            StreetStopPlan small = Bus(Street(), 7f, 50f, 60f);
            Assert.That(small.Allowed, Is.True);
            Assert.That(small.Worst.IsWarning, Is.True, "shorter than a bus: its back doors stay shut");
            Assert.That(small.Berths, Is.EqualTo(1));

            StreetStopPlan noRoom = StreetStopPlan.Check(Site(Street(), 25f, 12f), new StreetStopRequest { Serves = StreetStopServes.Buses, From = 0f, To = 25f, Across = 7f },
                PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());
            Assert.That(noRoom.Reason, Is.EqualTo(StreetStopPlan.NoRoom));
        }

        [Test]
        public void TheBerthsCountTheLongestVehicle()
        {
            StreetStopPlan plan = StreetStopPlan.Check(Site(TramStreet()), new StreetStopRequest { Serves = StreetStopServes.Trams, From = 40f, To = 140f, Across = 8f, LongestVehicle = 45f },
                PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());
            Assert.That(plan.VehicleMetres, Is.EqualTo(45f));
            Assert.That(plan.Berths, Is.EqualTo(2), "100 m takes two 45 m trams with the gap");
        }

        [Test]
        public void StreetStopsAreNotStepFreeUntilGivenStepFreeBoarding()
        {
            PlatformRules rules = PlatformRules.Default();
            var lowFloorBus = new BoardingVehicle(320, true);
            var tram = new BoardingVehicle(300, true);
            // C11: an old street stop is not step-free, whatever the bus.
            Assert.That(StreetStopAccess.At(StreetBoarding.Old, lowFloorBus, rules), Is.EqualTo(BoardingAccess.Steps));
            // A drawn stop without step-free boarding (T2, T3 give it): not either.
            Assert.That(StreetStopAccess.At(new StreetBoarding(true, false, PlatformKind.Bus, 160), lowFloorBus, rules), Is.EqualTo(BoardingAccess.Steps));
            // With it: a low-floor bus's ramp onto a 160 mm kerb, a tram level with its platform.
            Assert.That(StreetStopAccess.At(new StreetBoarding(true, true, PlatformKind.Bus, 160), lowFloorBus, rules), Is.EqualTo(BoardingAccess.Level));
            Assert.That(StreetStopAccess.At(new StreetBoarding(true, true, PlatformKind.Tram, 300), tram, rules), Is.EqualTo(BoardingAccess.Level));
            Assert.That(float.IsPositiveInfinity(StreetStopAccess.ExtraSeconds(StreetBoarding.Old, lowFloorBus, rules)), Is.True);
        }

        [Test]
        public void DrawnStopsBerthTramsToo()
        {
            StopBerths drawn = StopBerths.Drawn(3);
            Assert.That(drawn.Bays, Is.EqualTo(3));
            Assert.That(drawn.ForTrams, Is.True);
            Assert.That(drawn.OffStreet, Is.False);
            Assert.That(StopBerths.Drawn(0).Bays, Is.EqualTo(1), "at least one");
            Assert.That(new StopBerths(1, false).ForTrams, Is.False, "an old stop's bay is for buses");
        }

        [Test]
        public void TheLayoutsReadFromTramStopForms()
        {
            Assert.That(StreetStopLayouts.Of(TramStopForm.Pavement), Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(StreetStopLayouts.Of(TramStopForm.Kerbside), Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(StreetStopLayouts.Of(TramStopForm.Cape), Is.EqualTo(StreetStopLayout.Cape));
            Assert.That(StreetStopLayouts.Of(TramStopForm.SideIsland), Is.EqualTo(StreetStopLayout.Island));
            Assert.That(StreetStopLayouts.Of(TramStopForm.CentralPlatform), Is.EqualTo(StreetStopLayout.Median));
            Assert.That(StreetStopLayouts.IsKnown(4), Is.False);
        }
    }
}
