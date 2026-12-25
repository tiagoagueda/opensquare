using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Station parts' rules (#1390, #1362): footprints from the rise, the clear width beside obstacles (refused, never
    /// widened), parts that overlap, platform ends, people's level crossings, airlocks, screen doors, fares, the box a
    /// platform on tunnel track brings and its price from the ruleset, and the ways to the street that open a station and
    /// guard removals. Plain .NET.
    /// </summary>
    public class StationPartChecksTests
    {
        static readonly PlatformRules Rules = PlatformRules.Default();
        static readonly StationPartCosts Costs = StationPartCosts.Default();

        static PartPlatform Platform(PlatformKind kind = PlatformKind.Heavy, float width = 6f, StationLevel level = StationLevel.Surface, float speed = 100f) =>
            new PartPlatform { Kind = kind, From = 10f, To = 170f, Width = width, HeightMm = 760, SpeedKmh = speed, Level = level };

        static PartSpot Spot(StationPartKind kind, float from, float to, float fromEdge, float width) =>
            new PartSpot { Kind = kind, From = from, To = to, FromEdge = fromEdge, Width = width };

        [Test]
        public void StairsAndEscalatorsAreAsLongAsTheirRiseWithRoomAtEachEnd()
        {
            (float stairs, float stairWidth) = StationPartChecks.Footprint(StationPartKind.Stairs, 6f, Rules, Costs);
            Assert.That(stairs, Is.EqualTo(Rules.Stairs.Run(6f) + 5f).Within(1e-4), "the run and 2.5 m free at each end");
            Assert.That(stairWidth, Is.EqualTo(1.9f).Within(1e-4));
            (float esc, _) = StationPartChecks.Footprint(StationPartKind.Escalator, 6f, Rules, Costs);
            Assert.That(esc, Is.EqualTo(7.11f + 1.7321f * 6f + 5f).Within(1e-3));
            (float taller, _) = StationPartChecks.Footprint(StationPartKind.Stairs, 9f, Rules, Costs);
            Assert.That(taller, Is.GreaterThan(stairs));
            (float lift, float liftWidth) = StationPartChecks.Footprint(StationPartKind.Lift, 6f, Rules, Costs);
            Assert.That(lift, Is.EqualTo(2.8f + 5f).Within(1e-4));
            Assert.That(liftWidth, Is.EqualTo(1.8f).Within(1e-4));
        }

        [Test]
        public void AFootbridgesRiseComesFromTheTallestClearanceAndAnUnderpassFromItsHeadroom()
        {
            float wired = StationPartChecks.FootbridgeRise(6.4f, 760, Rules);
            Assert.That(wired, Is.EqualTo(6.4f + 0.9f - 0.76f).Within(1e-4));
            Assert.That(StationPartChecks.FootbridgeRise(4.8f, 760, Rules), Is.LessThan(wired), "no wire: a lower bridge, shorter stairs");
            Assert.That(StationPartChecks.UnderpassDrop(760, Rules), Is.EqualTo(2.5f + 1.3f + 0.76f).Within(1e-4));
        }

        [Test]
        public void AStairTooCloseToTheEdgeIsRefusedNotWidened()
        {
            PartPlatform p = Platform(width: 4f);
            (float length, float width) = StationPartChecks.Footprint(StationPartKind.Stairs, 6f, Rules, Costs);
            PartPlan near = StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Stairs, 50f, 50f + length, 1.5f, width), rules: Rules, costs: Costs);
            Assert.That(near.Allowed, Is.False);
            Assert.That(near.Refusal.Value.Check, Is.EqualTo(PartCheck.ClearWidth));
            Assert.That(near.Spot.FromEdge, Is.EqualTo(1.5f), "the part stays where the player put it");

            PartPlan off = StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Stairs, 50f, 50f + length, 2.3f, width), rules: Rules, costs: Costs);
            Assert.That(off.Allowed, Is.False, "2.3 + 1.9 is more than 4 m");
            Assert.That(off.Refusal.Value.Check, Is.EqualTo(PartCheck.Platform));

            PartPlan wide = StationPartChecks.CheckOnPlatform(Platform(width: 6f), Spot(StationPartKind.Stairs, 50f, 50f + length, 2.1f, width), rules: Rules, costs: Costs);
            Assert.That(wide.Allowed, Is.True, "a wider platform holds it");
        }

        [Test]
        public void TheEuClearWidthIsMeasuredFromTheDangerZone()
        {
            PlatformRules eu = Rules.Clone();
            PlatformKindRules k = eu.Kind(PlatformKind.Heavy);
            k.ClearLarge = 1.2f;
            k.ClearSmall = 0.8f;
            k.ClearFromDangerZone = true;
            PartPlatform p = Platform(width: 5f);
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Lift, 50f, 57.8f, 1.7f, 1.8f), rules: eu, costs: Costs).Allowed, Is.False, "1.2 m from a 0.6 m danger zone");
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Lift, 50f, 57.8f, 1.85f, 1.8f), rules: eu, costs: Costs).Allowed, Is.True);
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Bench, 50f, 52f, 1.35f, 0.6f), rules: eu, costs: Costs).Allowed, Is.False, "0.8 m beside a bench");
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Bench, 50f, 52f, 1.45f, 0.6f), rules: eu, costs: Costs).Allowed, Is.True);
        }

        [Test]
        public void ALandmarksPlatformOnlyWarnsAboutTheClearWidth()
        {
            PartPlatform p = Platform(width: 4f);
            p.Exempt = true;
            PartPlan plan = StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Bench, 50f, 52f, 0.5f, 0.6f), rules: Rules, costs: Costs);
            Assert.That(plan.Allowed, Is.True);
            Assert.That(plan.Worst.IsRefused, Is.True, "still shown red");
            PartPlan off = StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Bench, 175f, 177f, 2f, 0.6f), rules: Rules, costs: Costs);
            Assert.That(off.Allowed, Is.False, "never off the platform");
        }

        [Test]
        public void PartsDoNotStandOnEachOtherButCanopiesStandOverThem()
        {
            PartPlatform p = Platform();
            var others = new List<PartSpot> { Spot(StationPartKind.Lift, 50f, 57.8f, 2.5f, 1.8f), Spot(StationPartKind.Canopy, 20f, 150f, 5f, 0.3f) };
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Bench, 52f, 54f, 3f, 0.6f), others, rules: Rules, costs: Costs).Refusal.Value.Check,
                Is.EqualTo(PartCheck.Overlap));
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Bench, 60f, 62f, 3f, 0.6f), others, rules: Rules, costs: Costs).Allowed, Is.True,
                "beside the lift, under the canopy");
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Canopy, 10f, 170f, 4.5f, 0.3f), others, rules: Rules, costs: Costs).Allowed, Is.True,
                "a canopy over the lift");
        }

        [Test]
        public void PartsOnTheTwoFacesOfAnIslandDoNotStandOnEachOther()
        {
            // #1546: an island 8 m wide, a lift 2.8 m in from the far face's edge; the far face's track runs the other way.
            PartPlatform p = Platform(width: 8f);
            p.Island = true;
            PartSpot far = StationPartChecks.FromOtherFace(Spot(StationPartKind.Lift, 20f, 27.8f, 2.8f, 1.8f), 57.8f, 50f, 8f);
            Assert.That(far.From, Is.EqualTo(50f));
            Assert.That(far.To, Is.EqualTo(57.8f));
            Assert.That(far.FromEdge, Is.EqualTo(3.4f).Within(1e-4f), "8 m less its 2.8 m and its own width");
            var others = new List<PartSpot> { far };
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Bench, 52f, 54f, 3.6f, 0.6f), others, rules: Rules, costs: Costs).Refusal?.Check,
                Is.EqualTo(PartCheck.Overlap));
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Bench, 60f, 62f, 3.6f, 0.6f), others, rules: Rules, costs: Costs).Allowed, Is.True,
                "along from it");
        }

        [Test]
        public void ACanopysColumnsKeepTheClearWidthOfASmallObstacle()
        {
            PartPlatform p = Platform(width: 3f);
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Canopy, 20f, 120f, 0.8f, 0.3f), rules: Rules, costs: Costs).Allowed, Is.False);
            Assert.That(StationPartChecks.CheckOnPlatform(p, Spot(StationPartKind.Canopy, 20f, 120f, 2f, 0.3f), rules: Rules, costs: Costs).Allowed, Is.True);
        }

        [Test]
        public void APlatformEndGetsARampOnlyWhereItIsReachedAtTrackLevel()
        {
            Assert.That(StationPartChecks.EndKind(StationLevel.Surface, true), Is.EqualTo(StationPartKind.EndRamp));
            Assert.That(StationPartChecks.EndKind(StationLevel.Surface, false), Is.EqualTo(StationPartKind.EndBarrier));
            Assert.That(StationPartChecks.EndKind(StationLevel.Elevated, true), Is.EqualTo(StationPartKind.EndBarrier));
            Assert.That(StationPartChecks.EndKind(StationLevel.Underground, true), Is.EqualTo(StationPartKind.EndBarrier));

            PartSpot ramp = Spot(StationPartKind.EndRamp, 170f, 170f, 0f, 6f);
            Assert.That(StationPartChecks.CheckOnPlatform(Platform(), ramp, trackLevelAccess: true, rules: Rules, costs: Costs).Allowed, Is.True);
            Assert.That(StationPartChecks.CheckOnPlatform(Platform(), ramp, trackLevelAccess: false, rules: Rules, costs: Costs).Refusal.Value.Check, Is.EqualTo(PartCheck.Level));
            Assert.That(StationPartChecks.CheckOnPlatform(Platform(level: StationLevel.Elevated), ramp, trackLevelAccess: true, rules: Rules, costs: Costs).Allowed, Is.False);
            Assert.That(StationPartChecks.CheckOnPlatform(Platform(level: StationLevel.Elevated), Spot(StationPartKind.EndBarrier, 170f, 170f, 0f, 6f), rules: Rules, costs: Costs).Allowed,
                Is.True);
            Assert.That(StationPartChecks.EndRampLength(760, Rules), Is.EqualTo(0.76f / 0.125f).Within(1e-4), "1:8 at the end");
        }

        [Test]
        public void PeoplesLevelCrossingsNeedLowSpeedNoThirdRailAndTheWarningTime()
        {
            Assert.That(StationPartChecks.JudgeFootCrossing(PlatformKind.Heavy, 120f, false, Rules).IsOk, Is.True);
            Assert.That(StationPartChecks.JudgeFootCrossing(PlatformKind.Heavy, 161f, false, Rules).IsRefused, Is.True, "above 160 km/h");
            Assert.That(StationPartChecks.JudgeFootCrossing(PlatformKind.Heavy, 80f, true, Rules).IsRefused, Is.True, "third rail");
            Assert.That(StationPartChecks.JudgeFootCrossing(PlatformKind.Metro, 60f, false, Rules).IsRefused, Is.True, "metro track");
            Assert.That(StationPartChecks.JudgeFootCrossing(PlatformKind.LightRail, 60f, false, Rules).IsOk, Is.True, "light rail on its own track, with lights and sound");

            Assert.That(StationPartChecks.WarningSeconds(10f, rules: Rules), Is.EqualTo(20f), "at least 20 s");
            Assert.That(StationPartChecks.WarningSeconds(30f, rules: Rules), Is.EqualTo(32f), "the walk across at 1 m/s + 2 s");
            Assert.That(StationPartChecks.WarningSeconds(30f, stepFree: true, rules: Rules), Is.EqualTo(30f / 0.8f + 2f).Within(1e-4));
            Assert.That(StationPartChecks.JudgeWarning(25f, 30f, rules: Rules).IsRefused, Is.True);
            Assert.That(StationPartChecks.JudgeWarning(32f, 30f, rules: Rules).IsOk, Is.True);
        }

        [Test]
        public void AirlocksAreForTubePlatformsAndTubeLinesNeedThem()
        {
            PartPlan heavy = StationPartChecks.CheckOnPlatform(Platform(), Spot(StationPartKind.Airlock, 50f, 56f, 0f, 3f), rules: Rules, costs: Costs);
            Assert.That(heavy.Refusal.Value.Check, Is.EqualTo(PartCheck.Kind));
            PartPlan tube = StationPartChecks.CheckOnPlatform(Platform(PlatformKind.VacuumTube, 7f), Spot(StationPartKind.Airlock, 50f, 56f, 0f, 3f), rules: Rules, costs: Costs);
            Assert.That(tube.Allowed, Is.True, tube.Reason);
            PartPlan narrow = StationPartChecks.CheckOnPlatform(Platform(PlatformKind.VacuumTube, 4f), Spot(StationPartKind.Airlock, 50f, 56f, 0f, 3f), rules: Rules, costs: Costs);
            Assert.That(narrow.Allowed, Is.False, "people pass behind it");

            Assert.That(StationPartChecks.JudgeAirlocks(PlatformKind.VacuumTube, 0).IsRefused, Is.True);
            Assert.That(StationPartChecks.JudgeAirlocks(PlatformKind.VacuumTube, 2).IsOk, Is.True);
            Assert.That(StationPartChecks.JudgeAirlocks(PlatformKind.Metro, 0).IsOk, Is.True);
        }

        [Test]
        public void ScreenDoorsTakeTheFirstLinesLayoutAndRefuseOthers()
        {
            var first = new DoorLayout(19.5f, 3, 1300);
            Assert.That(StationPartChecks.JudgeScreenDoors(DoorLayout.None, first).IsOk, Is.True, "not set yet");
            Assert.That(StationPartChecks.JudgeScreenDoors(first, new DoorLayout(19.7f, 3, 1400)).IsOk, Is.True);
            Assert.That(StationPartChecks.JudgeScreenDoors(first, new DoorLayout(19.5f, 4, 1300)).IsRefused, Is.True, "four doors a car");
            Assert.That(StationPartChecks.JudgeScreenDoors(first, new DoorLayout(24f, 3, 1300)).IsRefused, Is.True, "longer cars");
            Assert.That(StationPartChecks.JudgeScreenDoors(first, new DoorLayout(19.5f, 3, 1700)).IsRefused, Is.True, "wider doors");
            Assert.That(StationPartChecks.CheckOnPlatform(Platform(PlatformKind.Bus, 3f), Spot(StationPartKind.ScreenDoorsFull, 20f, 40f, 0f, 0.3f), rules: Rules, costs: Costs).Allowed,
                Is.False);
        }

        [Test]
        public void ALinesFaresNeedTheirEquipment()
        {
            Assert.That(StationPartChecks.JudgeFares(StationFare.Gates, false, true).IsRefused, Is.True);
            Assert.That(StationPartChecks.JudgeFares(StationFare.Gates, true, false).IsOk, Is.True);
            Assert.That(StationPartChecks.JudgeFares(StationFare.Validators, true, false).IsRefused, Is.True);
            Assert.That(StationPartChecks.JudgeFares(StationFare.Unset, false, false).IsOk, Is.True);
        }

        [Test]
        public void ABoxIsSizedFromThePlatformAndTheRuleset()
        {
            StationBox box = StationBox.For(PlatformKind.Metro, 120f, 4f, Rules);
            Assert.That(box.Length, Is.EqualTo(120f + 2f * UndergroundStations.EndRoom));
            Assert.That(box.Width, Is.EqualTo(4f + 6f));
            Assert.That(box.Depth, Is.EqualTo(12f));
            Assert.That(box.Top(-15f) - StationBox.Bottom(-15f), Is.EqualTo(12f).Within(1e-4));
            Assert.That(StationBox.Bottom(-15f), Is.EqualTo(-15f - UndergroundStations.TrackBed - UndergroundStations.BaseSlab).Within(1e-4));
            Assert.That(box.DepthProblem(5f), Is.EqualTo(StationBox.TooShallow));
            Assert.That(box.DepthProblem(15f), Is.Null);
            Assert.That(box.DepthProblem(80f), Is.EqualTo(StationBox.TooDeep));

            PlatformRules deeper = Rules.Clone();
            deeper.Kind(PlatformKind.Metro).BoxDepth = 18f;
            deeper.Kind(PlatformKind.Metro).BoxExtraWidth = 9f;
            StationBox big = StationBox.For(PlatformKind.Metro, 120f, 4f, deeper);
            Assert.That(big.Depth, Is.EqualTo(18f));
            Assert.That(big.Width, Is.EqualTo(13f));

            var eu = new PriceFactors();
            long surface = StationPricing.PlatformCents(PlatformKind.Metro, 120f, 4f, 1100, StationLevel.Surface, eu, Costs, Rules);
            long under = StationPricing.PlatformCents(PlatformKind.Metro, 120f, 4f, 1100, StationLevel.Underground, eu, Costs, Rules);
            long volume = (long)System.Math.Round(150.0 * 10.0 * 12.0 * 60_000);
            Assert.That(under - surface, Is.EqualTo(volume + 120L * 4_500_000), "the box per m³ and the systems per metre");
            long underDeeper = StationPricing.PlatformCents(PlatformKind.Metro, 120f, 4f, 1100, StationLevel.Underground, eu, Costs, deeper);
            Assert.That(underDeeper, Is.GreaterThan(under), "the ruleset's box size sets the price");
            Assert.That(StationPricing.StructureCents(StationLevel.Underground, 120f, 4f, 0f, eu, Costs),
                Is.EqualTo(StationPricing.StructureCents(StationLevel.Underground, 120f, 4f, PlatformRules.Current.Kind(PlatformKind.Heavy).BoxDepth, eu, Costs)),
                "no depth given: the main line's rule");
        }

        // ---- ways to the street ----

        [Test]
        public void AnUndergroundStationOpensOnlyWithTwoSeparateWaysOut()
        {
            var routes = new StationRoutes();
            int platform = routes.AddPlatform(StationLevel.Underground);
            Assert.That(routes.Opening().IsRefused, Is.True, "nothing built yet");
            Assert.That(StationRoutes.CheckOf(routes.Opening()), Is.EqualTo(PartCheck.Route));

            int stairs = routes.AddPart(StationPartKind.Stairs);
            int hall = routes.AddPart(StationPartKind.Concourse);
            int entrance = routes.AddPart(StationPartKind.StreetEntranceStairs);
            routes.Link(platform, stairs);
            routes.Link(stairs, hall);
            routes.Link(hall, entrance);
            Assert.That(routes.HasWayOut(platform), Is.True);
            Assert.That(StationRoutes.CheckOf(routes.Opening()), Is.EqualTo(PartCheck.Escape), "one way out");

            int lift = routes.AddPart(StationPartKind.Lift);
            int second = routes.AddPart(StationPartKind.StreetEntrance);
            routes.Link(platform, lift);
            routes.Link(lift, hall);
            routes.Link(hall, second);
            Assert.That(routes.WaysOut(platform), Is.EqualTo(2));
            Assert.That(routes.WaysOut(platform, escape: true), Is.EqualTo(1), "a lift is no way out in a fire");
            Assert.That(routes.HasWayOut(platform, stepFree: true), Is.True, "the lift and the level entrance");
            Assert.That(routes.Opening().IsRefused, Is.True);

            int escalator = routes.AddPart(StationPartKind.Escalator);
            routes.Link(platform, escalator);
            routes.Link(escalator, hall);
            Assert.That(routes.WaysOut(platform, escape: true), Is.EqualTo(2), "stairs and escalator, sharing the concourse, out by two entrances");
            Assert.That(routes.Opening().IsOk, Is.True);
        }

        [Test]
        public void TwoWaysThroughOneEntranceAreOneWayOut()
        {
            var routes = new StationRoutes();
            int platform = routes.AddPlatform(StationLevel.Underground);
            int a = routes.AddPart(StationPartKind.Stairs), b = routes.AddPart(StationPartKind.Escalator);
            int hall = routes.AddPart(StationPartKind.Concourse), entrance = routes.AddPart(StationPartKind.StreetEntranceStairs);
            routes.Link(platform, a);
            routes.Link(platform, b);
            routes.Link(a, hall);
            routes.Link(b, hall);
            routes.Link(hall, entrance);
            Assert.That(routes.WaysOut(platform, escape: true), Is.EqualTo(1));
            Assert.That(routes.Opening().IsRefused, Is.True);
        }

        [Test]
        public void SurfacePlatformsDoNotHoldTheStationShut()
        {
            var routes = new StationRoutes();
            routes.AddPlatform(StationLevel.Surface);
            routes.AddPlatform(StationLevel.Elevated);
            Assert.That(routes.Opening().IsOk, Is.True);
        }

        [Test]
        public void RemovingTheLastWayToARaisedPlatformIsRefused()
        {
            var routes = new StationRoutes();
            int platform = routes.AddPlatform(StationLevel.Elevated);
            int stairs = routes.AddPart(StationPartKind.Stairs);
            int building = routes.AddPart(StationPartKind.Building);
            routes.Link(platform, stairs);
            routes.Link(stairs, building);
            Assert.That(routes.Removal(stairs).IsRefused, Is.True);
            Assert.That(routes.Removal(building).IsRefused, Is.True);
            Assert.That(routes.Removal(stairs, new[] { platform }).IsOk, Is.True, "the platform goes with it");

            int lift = routes.AddPart(StationPartKind.Lift);
            routes.Link(platform, lift);
            routes.Link(lift, building);
            Assert.That(routes.Removal(stairs).IsOk, Is.True, "the lift is still a way");
            Assert.That(routes.HasWayOut(platform), Is.True, "nothing was taken away by asking");

            var ground = new StationRoutes();
            int g = ground.AddPlatform(StationLevel.Surface);
            int bench = ground.AddPart(StationPartKind.Stairs);
            ground.Link(g, bench);
            Assert.That(ground.Removal(bench).IsOk, Is.True, "a platform on the ground is reached from the ground");
        }

        [Test]
        public void EveryPlaceablePartHasAModelSlotANameAndAPicture()
        {
            var ids = new HashSet<string>();
            foreach (StationPartKind kind in StationPartChecks.Placeable)
            {
                Assert.That(StationPartChecks.IsPlaceable(kind), Is.True, kind.ToString());
                string id = StationPartCatalog.ModelId(kind);
                Assert.That(id, Does.StartWith("core.stations/station-part-"), kind.ToString());
                Assert.That(id, Does.Not.Contain("_"), "catalog ids use dashes");
                Assert.That(ids.Add(id), Is.True, "one model slot per kind: " + id);
                Assert.That(StationPartCatalog.Name(kind), Is.Not.Empty.And.Not.EqualTo("Station part"), kind.ToString());
                Assert.That(StationPartCatalog.Icon(kind), Is.Not.Empty, kind.ToString());
                Assert.That(StationPartCatalog.TwoClicks(kind), Is.EqualTo(StationPartChecks.IsCrossing(kind) || kind == StationPartKind.ConcourseOverTracks));
            }

            Assert.That(StationPartCatalog.ModelId(StationPartKind.StreetEntranceStairs), Is.EqualTo("core.stations/station-part-street-entrance-stairs"));
            Assert.That(StationPartChecks.IsPlaceable(StationPartKind.StationBox), Is.False, "the box comes with its platform");
        }
    }
}
