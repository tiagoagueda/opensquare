using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Accessibility;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Routing;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Walking inside stations and step-free routes (#1391, plan P5): the walk graph from platforms and parts, which ways
    /// are step-free, the level / assisted / steps rule at a platform (A5, X9, X18), the card's mark, the share of
    /// travellers who need step-free access (B2), the journey planner through entrances and the platforms of the
    /// calls, and the dwell assisted boarding adds (X14). Plain .NET.
    /// </summary>
    public class StationWalkTests
    {
        static readonly PlatformRules Rules = PlatformRules.Default();

        static WalkPlatform Platform(float x, float z, PlatformKind kind = PlatformKind.Metro, int heightMm = 1100, float radius = float.PositiveInfinity) =>
            new WalkPlatform { X = x, Z = z, Kind = kind, HeightMm = heightMm, MinRadius = radius };

        static WalkPart Part(StationPartKind kind, float x, float z, int[] platforms = null, int[] parts = null, float rise = 0f, float length = 0f, int level = 0) =>
            new WalkPart { Kind = kind, X = x, Z = z, Platforms = platforms, Parts = parts, Rise = rise, Length = length, Level = level };

        [Test]
        public void StairsReachAPlatformButNotStepFree()
        {
            StationWalk w = StationWalk.Build(new[] { Platform(0, 30) }, new[] { Part(StationPartKind.Stairs, 0, 10, new[] { 0 }, rise: 6f) }, Rules);
            Assert.That(w.Entrances.Count, Is.EqualTo(1), "a stair linking one platform leads to the street at its own place");
            Assert.That(w.Reachable(0), Is.True);
            Assert.That(w.StepFreeRoute(0), Is.False);
            Assert.That(w.FromStreet(0, false), Is.EqualTo(6f / WalkTimes.ClimbSpeed + 2f * Rules.Stairs.EndClear / WalkTimes.WalkSpeed + 20f / WalkTimes.WalkSpeed).Within(1e-3f));
            Assert.That(StepFreeBoarding.Mark(w), Is.EqualTo(StationAccess.Steps));
        }

        [Test]
        public void ALiftIsStepFreeAndSlowerThanTheStairs()
        {
            var parts = new[]
            {
                Part(StationPartKind.Stairs, 0, 10, new[] { 0 }, rise: 6f),
                Part(StationPartKind.Lift, 5, 10, new[] { 0 }, rise: 6f),
            };
            StationWalk w = StationWalk.Build(new[] { Platform(0, 30) }, parts, Rules);
            Assert.That(w.StepFreeRoute(0), Is.True);
            Assert.That(w.FromStreet(0, true), Is.GreaterThan(w.FromStreet(0, false)), "the lift waits; the stairs are quicker for those who can take them");
            Assert.That(StepFreeBoarding.Mark(w), Is.EqualTo(StationAccess.StepFree));
        }

        [Test]
        public void EscalatorsAreNotStepFree()
        {
            StationWalk w = StationWalk.Build(new[] { Platform(0, 30) }, new[] { Part(StationPartKind.Escalator, 0, 10, new[] { 0 }, rise: 8f) }, Rules);
            Assert.That(w.Reachable(0), Is.True);
            Assert.That(w.StepFreeRoute(0), Is.False);
        }

        [Test]
        public void ARampIsStepFreeOnlyWhenGentleEnough()
        {
            StationWalk steep = StationWalk.Build(new[] { Platform(0, 30) }, new[] { Part(StationPartKind.Ramp, 0, 10, new[] { 0 }, rise: 1f, length: 8f) }, Rules);
            StationWalk gentle = StationWalk.Build(new[] { Platform(0, 30) }, new[] { Part(StationPartKind.Ramp, 0, 10, new[] { 0 }, rise: 1f, length: 15f) }, Rules);
            Assert.That(steep.StepFreeRoute(0), Is.False, "1:8 is steeper than the 1:12 access ramp");
            Assert.That(gentle.StepFreeRoute(0), Is.True);
        }

        [Test]
        public void AnEndRampTakesThePlatformsHeightAndTheEndGrade()
        {
            // A 550 mm platform's end ramp at the 1:8 end grade is not step-free; one drawn 1:12 or gentler is.
            StationWalk drawnSteep = StationWalk.Build(new[] { Platform(0, 30, PlatformKind.Commuter, 550) }, new[] { Part(StationPartKind.EndRamp, 60, 30, new[] { 0 }) }, Rules);
            StationWalk drawnGentle = StationWalk.Build(new[] { Platform(0, 30, PlatformKind.Commuter, 550) }, new[] { Part(StationPartKind.EndRamp, 60, 30, new[] { 0 }, length: 8f) }, Rules);
            Assert.That(drawnSteep.Reachable(0), Is.True);
            Assert.That(drawnSteep.StepFreeRoute(0), Is.False);
            Assert.That(drawnGentle.StepFreeRoute(0), Is.True);
        }

        [Test]
        public void APlatformWithoutAccessIsNotReached()
        {
            StationWalk w = StationWalk.Build(new[] { Platform(0, 30) }, new WalkPart[0], Rules);
            Assert.That(w.Reachable(0), Is.False, "A3: every platform needs drawn access");
            Assert.That(w.StreetEntrances(), Is.Empty);
            Assert.That(StepFreeBoarding.Mark(w), Is.EqualTo(StationAccess.Steps));
        }

        [Test]
        public void AnOldPlatformIsReachedAsToday()
        {
            WalkPlatform old = Platform(0, 30, PlatformKind.Heavy, 1000);
            old.Legacy = true;
            StationWalk w = StationWalk.Build(new[] { old }, new WalkPart[0], Rules);
            Assert.That(w.StepFreeRoute(0), Is.True, "X18: an old station keeps today's step-free answer");
            Assert.That(w.FromStreet(0, false), Is.EqualTo(0f));
        }

        /// <summary>Two platforms either side of the tracks, a footbridge between: stairs on both sides, a lift only on the first.</summary>
        static StationWalk Footbridge(bool secondLift)
        {
            var platforms = new[] { Platform(0, -10, PlatformKind.Commuter, 760), Platform(0, 10, PlatformKind.Commuter, 760) };
            var parts = new List<WalkPart>
            {
                Part(StationPartKind.Footbridge, 0, 0, level: 1),
                Part(StationPartKind.Building, -40, -20),
                Part(StationPartKind.Stairs, 5, -10, new[] { 0 }, new[] { 0 }, rise: 6f),
                Part(StationPartKind.Stairs, 5, 10, new[] { 1 }, new[] { 0 }, rise: 6f),
                Part(StationPartKind.Lift, -5, -10, new[] { 0 }, new[] { 0 }, rise: 6f),
                Part(StationPartKind.Concourse, -30, -15, new[] { 0 }, new[] { 1 }),
            };
            if (secondLift) parts.Add(Part(StationPartKind.Lift, -5, 10, new[] { 1 }, new[] { 0 }, rise: 6f));
            return StationWalk.Build(platforms, parts, Rules);
        }

        [Test]
        public void AFootbridgeLinkedToItsPlatformsReachesThemByStairs()
        {
            // The station tool links a footbridge to the platforms at its ends: that is its own stairs, not a level walk.
            var platforms = new[] { Platform(0, -10, PlatformKind.Commuter, 760), Platform(0, 10, PlatformKind.Commuter, 760) };
            var parts = new List<WalkPart>
            {
                Part(StationPartKind.Footbridge, 0, 0, new[] { 0, 1 }, level: 1, rise: 6f),
                Part(StationPartKind.Lift, -5, -10, new[] { 0 }, rise: 6f),
            };
            StationWalk walk = StationWalk.Build(platforms, parts, Rules);
            Assert.That(walk.StepFreeRoute(0), Is.True, "the lift");
            Assert.That(walk.Reachable(1), Is.True, "over the footbridge");
            Assert.That(walk.StepFreeRoute(1), Is.False, "the footbridge's stairs");
            Assert.That(StepFreeBoarding.Mark(walk), Is.EqualTo(StationAccess.Partial));
        }

        [Test]
        public void AFootbridgeJoinsThePlatformsAndTheMarkFollowsTheLifts()
        {
            StationWalk partly = Footbridge(false);
            Assert.That(partly.Reachable(1), Is.True, "over the footbridge from the building");
            Assert.That(partly.StepFreeRoute(0), Is.True);
            Assert.That(partly.StepFreeRoute(1), Is.False);
            Assert.That(float.IsPositiveInfinity(partly.Between(0, 1, true)), Is.True);
            Assert.That(partly.Between(0, 1, false), Is.LessThan(120f));
            Assert.That(StepFreeBoarding.Mark(partly), Is.EqualTo(StationAccess.Partial));

            StationWalk full = Footbridge(true);
            Assert.That(full.StepFreeRoute(1), Is.True);
            Assert.That(full.Between(0, 1, true), Is.GreaterThan(full.Between(0, 1, false)), "two lifts take longer than two stairs");
            Assert.That(StepFreeBoarding.Mark(full), Is.EqualTo(StationAccess.StepFree));
            Assert.That(StepFreeBoarding.Mark(full, new BoardingAccess?[] { BoardingAccess.Level, BoardingAccess.Assisted }), Is.EqualTo(StationAccess.Assisted));
            Assert.That(StepFreeBoarding.Mark(full, new BoardingAccess?[] { BoardingAccess.Level, BoardingAccess.Steps }), Is.EqualTo(StationAccess.Partial));
        }

        [Test]
        public void AFootCrossingIsStepFreeAndWaitsForItsLights()
        {
            var platforms = new[] { Platform(0, -10, PlatformKind.Commuter, 550), Platform(0, 10, PlatformKind.Commuter, 550) };
            var parts = new[]
            {
                Part(StationPartKind.StreetEntrance, -20, -12, new[] { 0 }),
                Part(StationPartKind.FootCrossing, 50, 0, new[] { 0, 1 }, length: 12f),
            };
            StationWalk w = StationWalk.Build(platforms, parts, Rules);
            Assert.That(w.StepFreeRoute(1), Is.True);
            Assert.That(w.Between(0, 1, true), Is.EqualTo(20f / WalkTimes.WalkSpeed + WalkTimes.CrossingWaitSeconds).Within(1e-3f));
        }

        static BoardingVehicle Train(int floorMm, bool stepFree = true, BoardingAids aids = BoardingAids.None) => new BoardingVehicle(floorMm, stepFree, aids);

        [Test]
        public void LevelWhereTheHeightMatchesTheFloor()
        {
            Assert.That(StepFreeBoarding.At(Platform(0, 0, PlatformKind.Metro, 1100), Train(1100), false, Rules), Is.EqualTo(BoardingAccess.Level));
            Assert.That(StepFreeBoarding.At(Platform(0, 0, PlatformKind.Metro, 1100), Train(1140), false, Rules), Is.EqualTo(BoardingAccess.Level), "within the 50 mm step");
            Assert.That(StepFreeBoarding.At(Platform(0, 0, PlatformKind.Heavy, 760), Train(1150), false, Rules), Is.EqualTo(BoardingAccess.Assisted), "the crew's ramp (onboard_assist, X9)");
        }

        [Test]
        public void AssistedOnlyWithStaffOrCrew()
        {
            PlatformRules noCrew = PlatformRules.Default();
            noCrew.StepFree.OnboardAssist = false;
            Assert.That(StepFreeBoarding.At(Platform(0, 0, PlatformKind.Heavy, 760), Train(1150), false, noCrew), Is.EqualTo(BoardingAccess.Steps));
            Assert.That(StepFreeBoarding.At(Platform(0, 0, PlatformKind.Heavy, 760), Train(1150), true, noCrew), Is.EqualTo(BoardingAccess.Assisted), "staff put out the ramp");
        }

        [Test]
        public void ADriverlessTrainHasNoCrewToPutOutTheRamp()
        {
            // X9 as the staff lane reads it (StationStaffing.AssistAvailable): the crew help only where there is a crew.
            var driverless = new BoardingVehicle(1150, true, BoardingAids.None, crewed: false);
            Assert.That(driverless.Crewed, Is.False);
            Assert.That(Train(1150).Crewed, Is.True, "a vehicle is crewed unless it says otherwise");
            Assert.That(default(BoardingVehicle).Crewed, Is.True);
            Assert.That(StepFreeBoarding.At(Platform(0, 0, PlatformKind.Heavy, 760), driverless, false, Rules), Is.EqualTo(BoardingAccess.Steps));
            Assert.That(StepFreeBoarding.At(Platform(0, 0, PlatformKind.Heavy, 760), driverless, true, Rules), Is.EqualTo(BoardingAccess.Assisted), "station staff");
            Assert.That(driverless.Equals(Train(1150)), Is.False);

            var spec = new VehicleSpec { Crew = 0, FloorMm = 1150 };
            Assert.That(BoardingVehicle.Of(new TransitVehicleType { Spec = spec }).Crewed, Is.False);
            Assert.That(BoardingVehicle.Of(new TransitVehicleType { Spec = new VehicleSpec { FloorMm = 1150 } }).Crewed, Is.True);
        }

        [Test]
        public void ATightCurveLeavesAGapUnlessTheVehicleClosesIt()
        {
            WalkPlatform curved = Platform(0, 0, PlatformKind.Metro, 1100, 400f);
            PlatformRules noCrew = PlatformRules.Default();
            noCrew.StepFree.OnboardAssist = false;
            Assert.That(StepFreeBoarding.At(curved, Train(1100), false, noCrew), Is.EqualTo(BoardingAccess.Steps));
            Assert.That(StepFreeBoarding.At(curved, Train(1100, true, BoardingAids.GapFiller), false, noCrew), Is.EqualTo(BoardingAccess.Level));
            WalkPlatform miniHigh = Platform(0, 0, PlatformKind.Heavy, 380);
            miniHigh.MiniHigh = true;
            Assert.That(StepFreeBoarding.At(miniHigh, Train(1150), false, noCrew), Is.EqualTo(BoardingAccess.Level), "a mini-high section boards one door level");
        }

        [Test]
        public void LegacyPlatformsKeepTodaysAnswer()
        {
            WalkPlatform old = Platform(0, 0, PlatformKind.Heavy, 1000);
            old.Legacy = true;
            Assert.That(StepFreeBoarding.At(old, Train(1150, true), false, Rules), Is.EqualTo(BoardingAccess.Level), "X18: the vehicle's step-free flag");
            Assert.That(StepFreeBoarding.At(old, Train(1150, false), true, Rules), Is.EqualTo(BoardingAccess.Steps));
        }

        [Test]
        public void TheShareOfTravellersWhoNeedStepFreeAccess()
        {
            Assert.That(Rules.StepFree.Share, Is.EqualTo(0.05f));
            int needs = 0;
            for (uint h = 0; h < 2000; h++)
            {
                for (ulong p = 0; p < 50; p++)
                {
                    if (StepFreeBoarding.Needs(h, p, 0.05f)) needs++;
                }
            }

            Assert.That(needs / 100_000f, Is.EqualTo(0.05f).Within(0.004f));
            Assert.That(StepFreeBoarding.Needs(7, 3, 0.05f), Is.EqualTo(StepFreeBoarding.Needs(7, 3, 0.05f)), "the same person every time");
            Assert.That(StepFreeBoarding.Needs(7, 3, 0f), Is.False);
            Assert.That(StepFreeBoarding.Needs(7, 3, 1f), Is.True);
        }

        /// <summary>#1520: ticket gates take their time on the way in.</summary>
        [Test]
        public void GatesTakeTimeOnTheWayIn()
        {
            var walk = StationWalk.Build(new[] { new WalkPlatform { Kind = PlatformKind.Metro, MinRadius = float.PositiveInfinity } },
                new[] { new WalkPart { Kind = StationPartKind.StreetEntranceStairs, X = 0f, Z = 10f, Rise = 6f, Platforms = new[] { 0 } } }, Rules);
            float open = walk.FromStreet(0, false);
            ulong before = walk.Fingerprint();
            walk.GateSeconds = Rules.Fares.GateSeconds;
            Assert.That(Rules.Fares.GateSeconds, Is.GreaterThan(0f));
            Assert.That(walk.FromStreet(0, false), Is.EqualTo(open + Rules.Fares.GateSeconds).Within(1e-3f));
            Assert.That(walk.StepFreeRoute(0), Is.False, "the gates do not open a way");
            Assert.That(walk.Fingerprint(), Is.Not.EqualTo(before), "the route graph is built again");
        }

        /// <summary>#1520: with luggage or a pram stairs and escalators take longer; lifts, ramps and level walks do not.</summary>
        [Test]
        public void LuggageSlowsStairsAndEscalators()
        {
            float stairs = WalkTimes.LuggageExtra(StationPartKind.Stairs, 6f, Rules);
            Assert.That(stairs, Is.EqualTo((Rules.StepFree.LuggageStairs - 1f) * 6f / WalkTimes.ClimbSpeed).Within(1e-3f));
            Assert.That(WalkTimes.LuggageExtra(StationPartKind.Escalator, 6f, Rules), Is.GreaterThan(0f).And.LessThan(stairs));
            Assert.That(WalkTimes.LuggageExtra(StationPartKind.Lift, 6f, Rules), Is.Zero);
            Assert.That(WalkTimes.LuggageExtra(StationPartKind.Ramp, 6f, Rules), Is.Zero);
            var walk = StationWalk.Build(new[] { new WalkPlatform { Kind = PlatformKind.Metro, MinRadius = float.PositiveInfinity } },
                new[] { new WalkPart { Kind = StationPartKind.StreetEntranceStairs, X = 0f, Z = 10f, Rise = 6f, Platforms = new[] { 0 } } }, Rules);
            foreach (WalkEdge e in walk.Edges) Assert.That(e.LuggageSeconds, Is.EqualTo(stairs).Within(1e-3f));
        }

        [Test]
        public void SomeTravellersHaveLuggageAndOthersNeedStepFreeWays()
        {
            int luggage = 0, both = 0;
            const int n = 20_000;
            for (uint i = 0; i < n; i++)
            {
                bool has = StepFreeBoarding.HasLuggage(i / 3, i, 0.08f);
                Assert.That(StepFreeBoarding.HasLuggage(i / 3, i, 0.08f), Is.EqualTo(has), "the same person every time");
                if (!has) continue;
                luggage++;
                if (StepFreeBoarding.Needs(i / 3, i, 0.05f)) both++;
            }

            Assert.That(luggage / (float)n, Is.EqualTo(0.08f).Within(0.01f));
            Assert.That(both, Is.LessThan(luggage / 5), "drawn apart from who needs step-free ways");
        }

        [Test]
        public void AssistedBoardingLengthensTheDwell()
        {
            var spec = new VehicleSpec { Seats = 60, Standing = 120, Doors = 3, DoorWidthMm = 1300, FloorMm = 1150, BoardingSeconds = 2.0, StepFree = true };
            TransitVehicleType train = TransitVehicleCatalog.FromSpec("t", "t", TransitMode.HeavyRail, "city-bus", spec);
            float plain = DwellModel.Seconds(train, 10, 20, 0, new StopBoarding(false, false, 760));
            float perBoarding = StepFreeBoarding.AssistDwellPerBoarding(BoardingAccess.Assisted, Rules);
            Assert.That(perBoarding, Is.EqualTo(0.05f * 60f).Within(1e-4f));
            Assert.That(StepFreeBoarding.AssistDwellPerBoarding(BoardingAccess.Level, Rules), Is.EqualTo(0f));
            float assisted = DwellModel.Seconds(train, 10, 20, 0, new StopBoarding(false, false, 760, 0f, perBoarding));
            Assert.That(assisted - plain, Is.EqualTo(20 * train.PeakDoorShare / 3 * perBoarding).Within(1e-3f), "the busiest of three doors' part of the 20 boarding, a step-free share of them a minute each (X14, #1520)");

            // One door, or everyone past the driver: all of them there.
            spec.Doors = 1;
            TransitVehicleType single = TransitVehicleCatalog.FromSpec("s", "s", TransitMode.HeavyRail, "city-bus", spec);
            Assert.That(DwellModel.Seconds(single, 10, 20, 0, new StopBoarding(false, false, 760, 0f, perBoarding)) - DwellModel.Seconds(single, 10, 20, 0, new StopBoarding(false, false, 760)),
                Is.EqualTo(20 * perBoarding).Within(1e-3f));
        }

        // ---- the journey planner through stations ----------------------------------------------------------------

        const float StationGap = 3000f;

        /// <summary>A street along z = 0 from −200 m to past the second station, a node every 100 m.</summary>
        static TravelGraph Street()
        {
            var g = new TravelGraph();
            int previous = -1;
            for (float x = -200f; x <= StationGap + 200.5f; x += 100f)
            {
                int n = g.AddNode(x, 0f);
                if (previous >= 0) g.AddBothWays(previous, n, 100f / TravelSearch.WalkSpeed);
                previous = n;
            }

            return g;
        }

        /// <summary>A station with one platform 30 m off the street, reached by stairs and (when <paramref name="lift"/>) a lift.</summary>
        static StationWalk OnePlatform(float x, bool stairs, bool lift, int heightMm = 1100, PlatformKind kind = PlatformKind.Metro)
        {
            var parts = new List<WalkPart>();
            if (stairs) parts.Add(Part(StationPartKind.Stairs, x, 10, new[] { 0 }, rise: 6f));
            if (lift) parts.Add(Part(StationPartKind.Lift, x + 3f, 10, new[] { 0 }, rise: 6f));
            return StationWalk.Build(new[] { Platform(x, 30, kind, heightMm) }, parts, Rules);
        }

        static TransitGraph.Line Line(int id, BoardingVehicle? boarding, params long[] stops)
        {
            var def = new TransitLine { Id = id, Mode = TransitMode.Metro, Shape = LineShape.TwoWay };
            def.Outbound.AddRange(stops);
            int n = def.RoundStops().Count;
            TransitGraph.Line line = TransitGraph.Line.Of(def, Enumerable.Repeat(240f, n).ToList(), Enumerable.Repeat(StationGap, n).ToList(), 300);
            line.Boarding = boarding;
            return line;
        }

        static TransitGraph Lines(StationWalk a, StationWalk b, BoardingVehicle? boarding)
        {
            var g = new TransitGraph();
            g.AddStop(1, 0f, 30f);
            g.AddStop(2, StationGap, 30f);
            g.AddLine(Line(1, boarding, 1, 2));
            g.SetStationWalk(1, a);
            g.SetStationWalk(2, b);
            return g;
        }

        static RouteResult Trip(TransitGraph lines, bool stepFree)
        {
            RouteGraph g = RouteGraphBuilder.Build(Street(), null, null, lines, new RouteGraphOptions { Platforms = Rules });
            var q = new RouteQuery(-100f, 0f, StationGap + 100f, 0f, RouteModes.Walk | RouteModes.Transit) { StepFree = stepFree };
            return new RouteSearch(g).Find(q, new RouteCosts());
        }

        [Test]
        public void RidersReachThePlatformThroughTheEntrances()
        {
            RouteResult r = Trip(Lines(OnePlatform(0f, true, false), OnePlatform(StationGap, true, false), Train(1100)), false);
            Assert.That(r, Is.Not.Null);
            Assert.That(r.UsesTransit, Is.True);
            float inside = 6f / WalkTimes.ClimbSpeed + 2f * Rules.Stairs.EndClear / WalkTimes.WalkSpeed + 20f / WalkTimes.WalkSpeed;
            Assert.That(r.SecondsOf(RouteEdgeKind.Walk), Is.GreaterThan(2f * inside), "the way down to the platform at both ends");
            Journey j = r.ToJourney();
            Assert.That(j.BoardStops, Is.EqualTo(new long[] { 1 }));
            Assert.That(j.AlightStops, Is.EqualTo(new long[] { 2 }));
        }

        /// <summary>#1520: the planner counts the gates at the station a rider goes in by, and the stairs taken slower with luggage at both ends.</summary>
        [Test]
        public void GatesAndLuggageLengthenATrip()
        {
            StationWalk a = OnePlatform(0f, true, false), b = OnePlatform(StationGap, true, false);
            RouteResult Go(bool luggage)
            {
                RouteGraph g = RouteGraphBuilder.Build(Street(), null, null, Lines(a, b, Train(1100)), new RouteGraphOptions { Platforms = Rules });
                var q = new RouteQuery(-100f, 0f, StationGap + 100f, 0f, RouteModes.Walk | RouteModes.Transit) { Luggage = luggage };
                return new RouteSearch(g).Find(q, new RouteCosts());
            }

            RouteResult plain = Go(false), loaded = Go(true);
            Assert.That(loaded.UsesTransit, Is.True, "stairs are not refused");
            Assert.That(loaded.Seconds - plain.Seconds, Is.EqualTo(2f * WalkTimes.LuggageExtra(StationPartKind.Stairs, 6f, Rules)).Within(0.05f));
            a.GateSeconds = b.GateSeconds = 4f;
            Assert.That(Go(false).Seconds - plain.Seconds, Is.EqualTo(4f).Within(0.05f), "in at the first station, out at the second without waiting");
        }

        [Test]
        public void StepFreeRidersAvoidAStationWithStairsOnly()
        {
            TransitGraph stairsOnly = Lines(OnePlatform(0f, true, false), OnePlatform(StationGap, true, true), Train(1100));
            Assert.That(Trip(stairsOnly, false).UsesTransit, Is.True);
            RouteResult stepFree = Trip(stairsOnly, true);
            Assert.That(stepFree == null || !stepFree.UsesTransit, Is.True, "no step-free way onto the first platform: they walk or go another way");

            TransitGraph lifts = Lines(OnePlatform(0f, true, true), OnePlatform(StationGap, true, true), Train(1100));
            RouteResult byLift = Trip(lifts, true);
            Assert.That(byLift.UsesTransit, Is.True);
            Assert.That(byLift.Seconds, Is.GreaterThan(Trip(lifts, false).Seconds), "the lifts wait");
        }

        [Test]
        public void AssistedBoardingWaitsForTheRamp()
        {
            // 760 mm platforms, 1,150 mm floors: not level, the crew's ramp (X9); lifts only, so both riders take the same way.
            TransitGraph lines = Lines(OnePlatform(0f, false, true, 760, PlatformKind.Heavy), OnePlatform(StationGap, false, true, 760, PlatformKind.Heavy), Train(1150));
            RouteResult plain = Trip(lines, false);
            RouteResult assisted = Trip(lines, true);
            Assert.That(assisted.UsesTransit, Is.True);
            Assert.That(assisted.Seconds - plain.Seconds, Is.EqualTo(Rules.StepFree.AssistSeconds).Within(0.5f));
        }

        [Test]
        public void StepsAtTheDoorTurnStepFreeRidersAway()
        {
            PlatformRules noCrew = PlatformRules.Default();
            noCrew.StepFree.OnboardAssist = false;
            TransitGraph lines = Lines(OnePlatform(0f, false, true, 760, PlatformKind.Heavy), OnePlatform(StationGap, false, true, 760, PlatformKind.Heavy), Train(1150));
            RouteGraph g = RouteGraphBuilder.Build(Street(), null, null, lines, new RouteGraphOptions { Platforms = noCrew });
            var q = new RouteQuery(-100f, 0f, StationGap + 100f, 0f, RouteModes.Walk | RouteModes.Transit) { StepFree = true };
            RouteResult r = new RouteSearch(g).Find(q, new RouteCosts());
            Assert.That(r == null || !r.UsesTransit, Is.True);
        }

        [Test]
        public void OldStopsKeepTheVehiclesStepFreeFlag()
        {
            var g = new TransitGraph();
            g.AddStop(1, 0f, 0f);
            g.AddStop(2, StationGap, 0f);
            g.AddLine(Line(1, Train(0, false), 1, 2));
            RouteGraph routes = RouteGraphBuilder.Build(Street(), null, null, g);
            var q = new RouteQuery(-100f, 0f, StationGap + 100f, 0f, RouteModes.Walk | RouteModes.Transit);
            Assert.That(new RouteSearch(routes).Find(q, new RouteCosts()).UsesTransit, Is.True);
            q.StepFree = true;
            RouteResult r = new RouteSearch(routes).Find(q, new RouteCosts());
            Assert.That(r == null || !r.UsesTransit, Is.True, "a vehicle that is not step-free, at an old stop (X18)");

            var unknown = new TransitGraph();
            unknown.AddStop(1, 0f, 0f);
            unknown.AddStop(2, StationGap, 0f);
            unknown.AddLine(Line(1, null, 1, 2));
            Assert.That(new RouteSearch(RouteGraphBuilder.Build(Street(), null, null, unknown)).Find(q, new RouteCosts()).UsesTransit, Is.True, "lines whose vehicles are not known turn nobody away");
        }

        [Test]
        public void ChangesBetweenPlatformsRunThroughTheStation()
        {
            // Station 1 has two platforms joined by a footbridge with stairs; line 1 calls at platform 0, line 2 at platform 1.
            var platforms = new[] { Platform(0, 30), Platform(0, 50) };
            var parts = new[]
            {
                Part(StationPartKind.Stairs, 0, 10, new[] { 0 }, rise: 6f),
                Part(StationPartKind.Footbridge, 0, 40, level: 1),
                Part(StationPartKind.Stairs, 5, 30, new[] { 0 }, new[] { 1 }, rise: 6f),
                Part(StationPartKind.Stairs, 5, 50, new[] { 1 }, new[] { 1 }, rise: 6f),
            };
            StationWalk hub = StationWalk.Build(platforms, parts, Rules);
            var g = new TransitGraph();
            g.AddStop(1, 0f, 40f);
            g.AddStop(2, StationGap, 30f);
            g.AddStop(3, -StationGap, 50f);
            g.AddLine(Line(1, Train(1100), 2, 1));
            g.AddLine(Line(2, Train(1100), 1, 3));
            g.SetStationWalk(1, hub);
            g.SetStationWalk(2, OnePlatform(StationGap, true, true));
            g.SetCallPlatform(1, 1, 1, 0);
            g.SetCallPlatform(1, 1, 2, 0);
            g.SetCallPlatform(1, 2, 0, 1);
            g.SetCallPlatform(1, 2, 3, 1);
            RouteGraph routes = RouteGraphBuilder.Build(Street(), null, null, g, new RouteGraphOptions { Platforms = Rules });
            var q = new RouteQuery(StationGap + 100f, 0f, -StationGap, 60f, RouteModes.Walk | RouteModes.Transit) { AccessMetres = 400f };
            RouteResult r = new RouteSearch(routes).Find(q, new RouteCosts());
            Assert.That(r, Is.Not.Null);
            Assert.That(r.Rides, Is.EqualTo(2));
            Assert.That(r.ToJourney().TransferWalkSeconds + r.SecondsOf(RouteEdgeKind.Walk), Is.GreaterThanOrEqualTo(hub.Between(0, 1, false) - 0.5f), "over the footbridge, two flights of stairs");
            q.StepFree = true;
            RouteResult stepFree = new RouteSearch(routes).Find(q, new RouteCosts());
            Assert.That(stepFree == null || stepFree.Rides < 2, Is.True, "no step-free way between the two platforms");
        }

        // ---- the changes a stop's card shows (#1613) ---------------------------------------------------------------

        const float ChangeMetres = 200f;

        /// <summary>A station at (<paramref name="x"/>, 0) with its way in at the same place, down a flight of stairs, and gates that take <paramref name="gateSeconds"/>.</summary>
        static StationWalk Gated(float x, float gateSeconds)
        {
            StationWalk w = StationWalk.Build(new[] { Platform(x, 0f) }, new[] { Part(StationPartKind.StreetEntranceStairs, x, 0f, new[] { 0 }, rise: 6f) }, Rules);
            w.GateSeconds = gateSeconds;
            return w;
        }

        /// <summary>
        /// The walk of a change from line 1 at stop 1 to line 2 at stop 2, 200 m along a street, as a stop's card shows it and as
        /// a rider's route counts it. A null walk graph: a stop on the street.
        /// </summary>
        static (float shown, float route) Change(StationWalk from, StationWalk to, bool hub = false)
        {
            var g = new TransitGraph();
            g.AddStop(1, 0f, 0f);
            g.AddStop(2, ChangeMetres, 0f);
            g.AddStop(3, -StationGap, 0f);
            g.AddStop(4, ChangeMetres, StationGap);
            g.AddLine(Line(1, null, 3, 1));
            g.AddLine(Line(2, null, 2, 4));
            if (from != null) g.SetStationWalk(1, from);
            if (to != null) g.SetStationWalk(2, to);
            if (hub)
            {
                var hubs = new TransitHubs();
                hubs.Create("", new[] { new HubMember(HubMemberKind.Stop, 1, HubPart.Rail, 0f, 0f), new HubMember(HubMemberKind.Stop, 2, HubPart.Rail, ChangeMetres, 0f) }, out _);
                Assert.That(hubs.ApplyTo(g), Is.True);
            }

            var street = new TravelGraph();
            street.AddBothWays(street.AddNode(0f, 0f), street.AddNode(ChangeMetres, 0f), JourneyPlanner.WalkSeconds(ChangeMetres));
            RouteGraph routes = RouteGraphBuilder.Build(street, null, null, g, new RouteGraphOptions { Platforms = Rules });
            RouteResult r = new RouteSearch(routes).Find(new RouteQuery(-StationGap, 0f, ChangeMetres, StationGap, RouteModes.Walk | RouteModes.Transit), new RouteCosts());
            Assert.That(r?.Rides, Is.EqualTo(2), "one change");

            var near = new NearbyStop { X = ChangeMetres, InsideSeconds = g.StopOf(2).InsideSeconds, Walk = to, SameHub = hub, Lines = new List<StopLine> { new StopLine { Line = 2, HeadwaySeconds = 300 } } };
            TransferOption shown = StopTransfers.Options(0f, 0f, null, new List<NearbyStop> { near }, g.StopOf(1).InsideSeconds).Single();
            return (shown.WalkSeconds, r.ToJourney().TransferWalkSeconds);
        }

        [Test]
        public void AShownChangeCountsTheGatesOfTheStationChangedTo()
        {
            float gate = Rules.Fares.GateSeconds;
            (float shown, float route) open = Change(Gated(0f, 0f), Gated(ChangeMetres, 0f)), shut = Change(Gated(0f, gate), Gated(ChangeMetres, gate));
            Assert.That(open.shown, Is.EqualTo(open.route).Within(0.01f), "no gates, or open ones");
            Assert.That(shut.shown, Is.EqualTo(shut.route).Within(0.01f));
            Assert.That(shut.shown - open.shown, Is.EqualTo(gate).Within(0.01f), "in at the second station; out of the first without waiting");

            (float shown, float route) fromStreet = Change(null, Gated(ChangeMetres, gate));
            Assert.That(fromStreet.shown, Is.EqualTo(fromStreet.route).Within(0.01f), "from a stop on the street");
        }

        [Test]
        public void AShownChangeThatPassesNoGateIsAsBefore()
        {
            (float shown, float route) stops = Change(null, null);
            Assert.That(stops.shown, Is.EqualTo(JourneyPlanner.WalkSeconds(ChangeMetres)).Within(0.01f));
            Assert.That(stops.shown, Is.EqualTo(stops.route).Within(0.01f));

            (float shown, float route) wayOut = Change(Gated(0f, Rules.Fares.GateSeconds), null);
            Assert.That(wayOut.shown, Is.EqualTo(Change(Gated(0f, 0f), null).shown), "out through the gates to a stop on the street");
            Assert.That(wayOut.shown, Is.EqualTo(wayOut.route).Within(0.01f));
        }

        [Test]
        public void AShownChangeWithinAHubPassesNoGate()
        {
            float gate = Rules.Fares.GateSeconds;
            (float shown, float route) open = Change(Gated(0f, 0f), Gated(ChangeMetres, 0f), hub: true), shut = Change(Gated(0f, gate), Gated(ChangeMetres, gate), hub: true);
            Assert.That(shut.route, Is.EqualTo(open.route), "the route stays inside");
            Assert.That(shut.shown, Is.EqualTo(open.shown));
        }

        [Test]
        public void TheGatesCountInTheOrderOfTheChanges()
        {
            StationWalk station = Gated(ChangeMetres, 4f);
            NearbyStop Near(float x, int line, int headway, StationWalk walk) =>
                new NearbyStop { X = x, Walk = walk, Lines = new List<StopLine> { new StopLine { Line = line, HeadwaySeconds = headway } } };
            List<TransferOption> o = StopTransfers.Options(0f, 0f, null, new List<NearbyStop> { Near(ChangeMetres, 1, 240, station), Near(-ChangeMetres, 2, 244, null) });
            Assert.That(o.Select(x => x.Line), Is.EqualTo(new[] { 2, 1 }), "2 s less to wait, 4 s at the gates");
            Assert.That(o[1].StairSeconds, Is.EqualTo(4f).Within(0.01f), "shown with the stairs");
        }

        /// <summary>#1534: where people come onto a platform: its stairs, not the footbridge's middle, and nothing of another platform's.</summary>
        [Test]
        public void ThePlacesPeopleComeOntoAPlatformAreItsClimbs()
        {
            var parts = new[]
            {
                Part(StationPartKind.Footbridge, 50, 15, new[] { 0, 1 }),
                Part(StationPartKind.Stairs, 20, 0, new[] { 0 }, new[] { 0 }, rise: 6f),
                Part(StationPartKind.Lift, 80, 0, new[] { 0 }, new[] { 0 }, rise: 6f),
                Part(StationPartKind.FootCrossing, 100, 0, new[] { 0 }),
                Part(StationPartKind.Canopy, 40, 0, new[] { 0 }),
            };
            Assert.That(StationWalk.AccessPoints(parts, 0), Is.EqualTo(new[] { (20f, 0f), (80f, 0f), (100f, 0f) }), "a canopy is no way in");
            Assert.That(StationWalk.AccessPoints(parts, 1), Is.EqualTo(new[] { (50f, 15f) }), "no stairs of its own: where the bridge meets it");
        }
    }
}
