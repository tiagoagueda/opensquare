using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The way onto island and median stops (#1402, C3, C4, C6): a signalled junction's crossing near the island, else a
    /// new signalled crossing (or a zebra where allowed) at the end vehicles leave by, the ramps at both ends and the
    /// dropped kerbs, step-free boarding after them, and the new crossing's signal times. Unity-free.
    /// </summary>
    public class IslandAccessTests
    {
        static LaneSpec L(LaneType type, LaneDirection way, float width, Surface? surface = null) => new LaneSpec(type, way, width, surface);

        const LaneDirection F = LaneDirection.Forward, B = LaneDirection.Backward, Both = LaneDirection.Both;

        /// <summary>Grass track between two lanes each way: a tram island beside the track (#1286).</summary>
        static CrossSection Grass(RoadClass road = RoadClass.Arterial, float kmh = 50f) => new CrossSection("test.grass", "Grass", road, kmh / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, B, 3.5f), L(LaneType.LightRail, B, 3.2f, Surface.Grass),
            L(LaneType.LightRail, F, 3.2f, Surface.Grass), L(LaneType.Driving, F, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>Two lanes each way about a 3 m median: buses board from it.</summary>
        static CrossSection Avenue() => new CrossSection("test.avenue", "Avenue", RoadClass.Arterial, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, B, 3.25f), L(LaneType.Median, Both, 3f),
            L(LaneType.Driving, F, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        static StreetStopSite Site(CrossSection section, float length = 200f, float clear = 10f, float kmh = 50f) =>
            new StreetStopSite { Section = section, Length = length, StartClear = clear, EndClear = clear, SpeedKmh = kmh };

        static StreetStopPlan Tram(StreetStopSite site, IslandStreetEnds ends = null, float from = 80f, float to = 120f, PlatformRules rules = null) =>
            IslandAccesses.Plan(site, new StreetStopRequest { Serves = StreetStopServes.Trams, From = from, To = to, Across = 4.2f }, ends ?? IslandStreetEnds.None,
                rules ?? PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());

        static bool Has(StreetStopPlan plan, string key) => plan.Costs.Exists(c => c.key == key);

        [Test]
        public void WithoutASignalledJunctionNearAnIslandGetsANewSignalledCrossingWhereTheTramLeaves()
        {
            StreetStopPlan plan = Tram(Site(Grass()));
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Layout, Is.EqualTo(StreetStopLayout.Island));
            IslandAccess island = plan.Island;
            Assert.That(island, Is.Not.Null);
            Assert.That(island.Crossing, Is.EqualTo(IslandCrossingKind.Signals), "C4: lights by default on a 50 km/h street");
            Assert.That(plan.Runs, Is.EqualTo(1), "the island's track runs with the street");
            Assert.That(island.End, Is.EqualTo(1), "C3: the crossing is where the tram leaves, so people cross right after it goes");
            float ramp = IslandAccesses.RampMetres(PlatformKind.Tram, PlatformRules.Default());
            Assert.That(island.RampMetres, Is.EqualTo(ramp));
            Assert.That(ramp, Is.EqualTo(0.3f * 12f).Within(1e-3f), "300 mm at 1:12");
            Assert.That(island.CrossingAt, Is.EqualTo(120f + ramp + IslandAccesses.CrossingGap).Within(1e-3f), "beyond the ramp at the stop's far end");
            Assert.That(island.Ramps, Is.True);
            Assert.That(island.StepFree, Is.True, "ramps and a crossing: step-free");
            Assert.That(island.HeightMm, Is.EqualTo(300));
            Assert.That(island.DroppedKerbs, Is.EqualTo(2), "the crossing goes over the whole street, a pavement each side");
            Assert.That(island.CrossesTrack && island.CrossesLanes, Is.True, "C6: road and tram signals over the strips it crosses");
            Assert.That(island.CrossingMetres, Is.EqualTo(4 * 3.5f + 2 * 3.2f).Within(1e-3f), "kerb to kerb");
            Assert.That(Has(plan, StreetStopKeys.SignalledCrossing), Is.True);
            Assert.That(Has(plan, StreetStopKeys.Ramp), Is.True);
            Assert.That(Has(plan, StreetStopKeys.DroppedKerb), Is.True);
            Assert.That(Has(plan, StreetStopKeys.Zebra), Is.False);
            long ramps = StreetStopCosts.Default().Part(StreetStopKeys.Ramp).PriceCents(PartMeasure.One, new PriceFactors());
            Assert.That(plan.Costs.Find(c => c.key == StreetStopKeys.Ramp).cents, Is.EqualTo(2 * ramps), "a ramp at each end");
        }

        [Test]
        public void ASignalledJunctionWithinThirtyMetresGivesTheIslandItsCrossing()
        {
            float ramp = IslandAccesses.RampMetres(PlatformKind.Tram, PlatformRules.Default());
            var ends = new IslandStreetEnds { StartSignalled = true };
            // The island's start ramp ends 25 m from the junction's edge (10 m clear): within 30 m.
            StreetStopPlan near = Tram(Site(Grass()), ends, from: 10f + 25f + ramp, to: 80f);
            Assert.That(near.Allowed, Is.True, near.Reason);
            Assert.That(near.Island.Crossing, Is.EqualTo(IslandCrossingKind.Junction));
            Assert.That(near.Island.End, Is.EqualTo(-1));
            Assert.That(near.Island.JunctionDistance, Is.EqualTo(25f).Within(1e-3f));
            Assert.That(Has(near, StreetStopKeys.SignalledCrossing), Is.False, "the junction's crossing costs nothing more");
            Assert.That(Has(near, StreetStopKeys.DroppedKerb), Is.False);
            Assert.That(near.Island.StepFree, Is.True);

            // 40 m off: too far, a crossing of its own.
            StreetStopPlan far = Tram(Site(Grass()), ends, from: 10f + 40f + ramp, to: 100f);
            Assert.That(far.Island.Crossing, Is.EqualTo(IslandCrossingKind.Signals));

            // The distance is a ruleset key.
            PlatformRules rules = PlatformRules.Default();
            rules.StreetStops.JunctionCrossingDistance = 50f;
            Assert.That(Tram(Site(Grass()), ends, from: 10f + 40f + ramp, to: 100f, rules: rules).Island.Crossing, Is.EqualTo(IslandCrossingKind.Junction));
        }

        [Test]
        public void AZebraOnlyWhereTheRegionOrASlowStreetAllowsIt()
        {
            Assert.That(Tram(Site(Grass(), kmh: 50f)).Island.Crossing, Is.EqualTo(IslandCrossingKind.Signals));
            StreetStopPlan slow = Tram(Site(Grass(), kmh: 30f));
            Assert.That(slow.Island.Crossing, Is.EqualTo(IslandCrossingKind.Zebra), "C4: a 30 km/h street");
            Assert.That(Has(slow, StreetStopKeys.Zebra), Is.True);
            Assert.That(Has(slow, StreetStopKeys.SignalledCrossing), Is.False);
            Assert.That(slow.Island.StepFree, Is.True);

            PlatformRules rules = PlatformRules.Default();
            rules.StreetStops.Zebras = true;
            Assert.That(Tram(Site(Grass()), rules: rules).Island.Crossing, Is.EqualTo(IslandCrossingKind.Zebra), "C4: a region that allows zebras");
            Assert.That(IslandAccesses.ZebraAllowed(PlatformRules.Default().StreetStops, 0f), Is.False, "an unknown speed takes lights");
        }

        [Test]
        public void AStopDrawnUpToTheJunctionIsShortenedForItsRamps()
        {
            float ramp = IslandAccesses.RampMetres(PlatformKind.Tram, PlatformRules.Default());
            StreetStopPlan plan = Tram(Site(Grass()), from: 0f, to: 60f);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.From, Is.EqualTo(10f + ramp).Within(1e-3f), "the ramp lies beyond the boarding length, inside the junction's clear");
            Assert.That(plan.Island.Ramps, Is.True);

            // Too short a street for both ramps and a stop: a warning, not step-free.
            StreetStopPlan tight = Tram(Site(Grass(), length: 30f, clear: 10f), from: 10f, to: 20f);
            Assert.That(tight.Island, Is.Not.Null);
            Assert.That(tight.Island.Ramps, Is.False);
            Assert.That(tight.Island.StepFree, Is.False);
            Assert.That(tight.Judgements.Exists(j => j.Reason == IslandAccesses.NoRoomForRamps), Is.True);
        }

        [Test]
        public void NoRoomForANewCrossingIsRefused()
        {
            // A 40 m street between junctions 10 m deep: the stop fills it, no crossing fits beyond either ramp.
            StreetStopPlan plan = Tram(Site(Grass(), length: 50f, clear: 10f), from: 0f, to: 50f);
            Assert.That(plan.Allowed, Is.False);
            Assert.That(plan.Reason, Is.EqualTo(IslandAccesses.NoRoomForCrossing));
        }

        [Test]
        public void ANewCrossingKeepsOffOtherStopsAndTakesTheOtherEnd()
        {
            var ends = new IslandStreetEnds();
            ends.Keep.Add((125f, 160f)); // a stop across the street beyond the island's far end
            StreetStopPlan plan = Tram(Site(Grass()), ends);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Island.End, Is.EqualTo(-1), "the far end is taken: the crossing goes at the near end");
            Assert.That(plan.Island.CrossingAt, Is.EqualTo(80f - plan.Island.RampMetres - IslandAccesses.CrossingGap).Within(1e-3f));
        }

        [Test]
        public void NobodyCrossesATrunkRoadToAnIsland()
        {
            StreetStopPlan plan = Tram(Site(Grass(RoadClass.Trunk)));
            Assert.That(plan.Allowed, Is.False);
            Assert.That(plan.Reason, Is.EqualTo(IslandAccesses.NoCrossingHere));
        }

        [Test]
        public void ABusMedianStopGetsItsCrossingAndRampsToo()
        {
            StreetStopPlan plan = IslandAccesses.Plan(Site(Avenue()), new StreetStopRequest { Serves = StreetStopServes.Buses, From = 80f, To = 120f, Across = 1.6f },
                IslandStreetEnds.None, PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(plan.Island.HeightMm, Is.EqualTo(180), "a bus kerb");
            Assert.That(plan.Island.RampMetres, Is.EqualTo(0.18f * 12f).Within(1e-3f));
            Assert.That(plan.Island.Crossing, Is.EqualTo(IslandCrossingKind.Signals));
            Assert.That(plan.Island.CrossesTrack, Is.False);
            Assert.That(plan.Island.StepFree, Is.True);
        }

        [Test]
        public void AKerbsideStopHasNoIslandAccess()
        {
            var street = new CrossSection("test.street", "Street", RoadClass.Local, 50f / 3.6f, new[]
            {
                L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
            });
            StreetStopPlan plan = IslandAccesses.Plan(Site(street), new StreetStopRequest { Serves = StreetStopServes.Buses, From = 80f, To = 120f, Across = 7f },
                IslandStreetEnds.None, PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());
            Assert.That(plan.Layout, Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(plan.Island, Is.Null);
        }

        [Test]
        public void PeopleGetGreenSoonAfterTheVehiclesAndWaitNoLongerThanTheMaximum()
        {
            StreetStopRules rules = PlatformRules.Default().StreetStops;
            (int vehicles, int people) = IslandAccesses.Timing(20.4f, rules);
            // C3: cleared at 1.2 m/s after the shortest walk green of 7 s.
            Assert.That(people, Is.EqualTo((int)System.Math.Ceiling((7f + 20.4f / 1.2f) * 1000f)));
            Assert.That(IslandAccesses.MaxWaitMs(vehicles), Is.LessThanOrEqualTo(60_000), "never longer than the maximum wait");
            Assert.That(IslandAccesses.MaxWaitMs(vehicles), Is.GreaterThan(55_000), "but no shorter than it needs to be");

            // A region walking slower (1.0 m/s): longer clearance.
            rules.ClearanceWalkSpeed = 1.0f;
            (int _, int slower) = IslandAccesses.Timing(20.4f, rules);
            Assert.That(slower, Is.GreaterThan(people));

            // A short maximum wait never takes the traffic's green below the shortest the junction takes.
            rules.PedestrianMaxWait = 10f;
            Assert.That(IslandAccesses.Timing(20.4f, rules).vehicleGreenMs, Is.EqualTo(IslandAccesses.MinStageGreenMs));
        }

        [Test]
        public void ANewSignalledCrossingPlansItsTimes()
        {
            StreetStopPlan plan = Tram(Site(Grass()));
            (int vehicles, int people) = IslandAccesses.Timing(plan.Island.CrossingMetres, PlatformRules.Default().StreetStops);
            Assert.That(plan.Island.VehicleGreenMs, Is.EqualTo(vehicles));
            Assert.That(plan.Island.PedestrianGreenMs, Is.EqualTo(people));
            Assert.That(plan.Island.MaxWaitMs, Is.LessThanOrEqualTo(60_000));
        }

        [Test]
        public void ASignalledCrossingIsLostWithItsSignalsOrItsCrossing()
        {
            foreach (IslandCrossingKind kind in new[] { IslandCrossingKind.Junction, IslandCrossingKind.Signals })
            {
                Assert.That(IslandCrossings.Holds(kind, IntersectionControl.Signal, CrossingRule.Auto, 3), Is.True, kind.ToString());
                Assert.That(IslandCrossings.Holds(kind, IntersectionControl.Signal, CrossingRule.None, 3), Is.False, "the crossing taken away");
                Assert.That(IslandCrossings.Holds(kind, IntersectionControl.Priority, CrossingRule.Marked, 3), Is.False, "the signals taken away");
                Assert.That(IslandCrossings.Holds(kind, IntersectionControl.None, CrossingRule.Auto, 2), Is.False, "the node merged into a bend");
            }
        }

        [Test]
        public void AZebraNeedsAMarkedCrossingOrSignals()
        {
            Assert.That(IslandCrossings.Holds(IslandCrossingKind.Zebra, IntersectionControl.None, CrossingRule.Marked, 2), Is.True);
            Assert.That(IslandCrossings.Holds(IslandCrossingKind.Zebra, IntersectionControl.None, CrossingRule.Unmarked, 2), Is.True);
            Assert.That(IslandCrossings.Holds(IslandCrossingKind.Zebra, IntersectionControl.Signal, CrossingRule.Auto, 2), Is.True);
            Assert.That(IslandCrossings.Holds(IslandCrossingKind.Zebra, IntersectionControl.None, CrossingRule.Auto, 2), Is.False, "left to the game, an in-line node has none");
            Assert.That(IslandCrossings.Holds(IslandCrossingKind.Zebra, IntersectionControl.None, CrossingRule.Auto, 3), Is.True, "a junction of three streets has one");
            Assert.That(IslandCrossings.Holds(IslandCrossingKind.Zebra, IntersectionControl.None, CrossingRule.None, 3), Is.False);
            Assert.That(IslandCrossings.Holds(IslandCrossingKind.None, IntersectionControl.Signal, CrossingRule.Marked, 3), Is.False);
        }

        [Test]
        public void AJunctionsCrossingCountsOnlyWithinItsDistance()
        {
            StreetStopRules rules = PlatformRules.Default().StreetStops;
            Assert.That(IslandCrossings.DistanceTo(1, 200f, 240f, 3.6f, 300f, 12f, 10f), Is.EqualTo(300f - 10f - 243.6f).Within(0.001f), "from the ramp's foot to the junction's edge");
            Assert.That(IslandCrossings.DistanceTo(-1, 40f, 80f, 3.6f, 300f, 12f, 10f), Is.EqualTo(40f - 3.6f - 12f).Within(0.001f));
            Assert.That(IslandCrossings.DistanceTo(-1, 10f, 50f, 3.6f, 300f, 12f, 10f), Is.EqualTo(0f), "over it already");
            Assert.That(IslandCrossings.Near(IslandCrossingKind.Junction, rules.JunctionCrossingDistance, rules), Is.True);
            Assert.That(IslandCrossings.Near(IslandCrossingKind.Junction, rules.JunctionCrossingDistance + 1f, rules), Is.False);
            Assert.That(IslandCrossings.Near(IslandCrossingKind.Signals, rules.JunctionCrossingDistance + 1f, rules), Is.True, "its own crossing, wherever it was built");
        }

        [Test]
        public void TheStopIsStepFreeOnlyWhileItsRampsAndItsCrossingHold()
        {
            Assert.That(IslandCrossings.StepFreeNow(3.6f, IslandCrossingKind.Signals, true), Is.True);
            Assert.That(IslandCrossings.StepFreeNow(3.6f, IslandCrossingKind.Signals, false), Is.False, "the crossing went");
            Assert.That(IslandCrossings.StepFreeNow(0f, IslandCrossingKind.Signals, true), Is.False, "no room for ramps: never step-free");
            Assert.That(IslandCrossings.StepFreeNow(3.6f, IslandCrossingKind.None, true), Is.False, "never built a crossing");
        }
    }
}
