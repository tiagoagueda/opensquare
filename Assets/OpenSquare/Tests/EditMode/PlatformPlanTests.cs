using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Drawn platforms' geometry and checks along track (#1387, plan P1): metres along a curve and its t, the edge beside
    /// the outer track, radius and grade judged stretch by stretch, refusal over junctions (A7), the width rule (A9) at
    /// the track's speed (A8), clear width beside obstacles (A10), the taper, and the stretch kept through a split or a
    /// join (#1388). Plain .NET.
    /// </summary>
    public class PlatformPlanTests
    {
        static readonly PlatformRules Rules = PlatformRules.Default();

        static CrossSection Railway(RailKind kind, int tracks = 2, float speedKmh = 100f)
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(kind, tracks, Electrification.None, RailRules.Current, 1435));
            section.SpeedLimit = speedKmh / 3.6f;
            return section;
        }

        static Bezier3 Straight(float length = 300f, float rise = 0f) => Bezier3.Line(float3.zero, new float3(length, rise, 0f));

        /// <summary>A quarter circle of <paramref name="radius"/> from the origin, heading +z, bending right (towards +x).</summary>
        static Bezier3 Quarter(float radius)
        {
            const float K = 0.5522847f;
            var c = new float3(radius, 0f, 0f);
            return new Bezier3(c + new float3(-radius, 0f, 0f), c + new float3(-radius, 0f, radius * K), c + new float3(-radius * K, 0f, radius), c + new float3(0f, 0f, radius));
        }

        static PlatformPlan Plan(Bezier3 curve, CrossSection section, float from, float to, int side, float width, PlatformOptions options = default) =>
            PlatformPlan.Check(PlatformTrack.Of(curve, section), from, to, side, width, options, Rules);

        static bool Has(PlatformPlan plan, PlatformCheck check, LimitVerdict verdict) =>
            plan.Judgements.Any(j => j.Check == check && j.Judgement.Verdict == verdict);

        // ---- arc length ---------------------------------------------------------------------------------------

        [Test]
        public void MetresAlongACurveAndItsTGoBothWays()
        {
            var straight = new ArcLength(Straight(100f));
            Assert.That(straight.Length, Is.EqualTo(100f).Within(0.01f));
            Assert.That(straight.DistanceAt(0.5f), Is.EqualTo(50f).Within(0.01f));
            Assert.That(straight.TAt(25f), Is.EqualTo(0.25f).Within(1e-3f));
            Assert.That(straight.TAt(-5f), Is.Zero);
            Assert.That(straight.TAt(500f), Is.EqualTo(1f));

            Bezier3 arc = Quarter(100f);
            var table = new ArcLength(arc);
            Assert.That(table.Length, Is.EqualTo(math.PI * 50f).Within(0.2f), "a quarter circle of 100 m");
            for (int i = 0; i <= 10; i++)
            {
                float t = i / 10f;
                Assert.That(table.TAt(table.DistanceAt(t)), Is.EqualTo(t).Within(1e-3f));
            }

            // Evenly spaced metres land evenly on the arc, whatever the curve's own spacing of t.
            float3 a = arc.Position(table.TAt(20f)), b = arc.Position(table.TAt(40f)), c = arc.Position(table.TAt(60f));
            Assert.That(math.distance(a, b), Is.EqualTo(math.distance(b, c)).Within(0.05f));
        }

        // ---- the edge --------------------------------------------------------------------------------------------

        [Test]
        public void TheEdgeStandsBesideTheOuterTrackOnItsSide()
        {
            CrossSection two = Railway(RailKind.Heavy, 2), one = Railway(RailKind.Heavy, 1);
            float right = PlatformGeometry.EdgeOffset(two, +1), left = PlatformGeometry.EdgeOffset(two, -1);
            Assert.That(right, Is.EqualTo(RailSections.PlatformEdge(two)).Within(1e-3f), "as the old stations' edge");
            Assert.That(left, Is.EqualTo(right).Within(1e-3f), "a symmetrical railway");
            Assert.That(PlatformGeometry.EdgeOffset(one, +1), Is.EqualTo(PlatformGeometry.TrackToEdge).Within(0.01f), "single track: 1.7 m from its centre");
            Assert.That(float.IsNaN(PlatformGeometry.EdgeOffset(RoadPresets.Get(RoadPresets.LocalStreet), 1)), Is.True, "no track, no edge");
        }

        [Test]
        public void AStraightPlatformLiesAlongItsEdgeAtItsHeight()
        {
            CrossSection section = Railway(RailKind.Heavy);
            PlatformPlan plan = Plan(Straight(), section, 50f, 250f, +1, 4f, new PlatformOptions { HeightMm = 760 });
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Judgements, Is.Empty, string.Join("; ", plan.Judgements));
            Assert.That(plan.Length, Is.EqualTo(200f).Within(1e-3f));
            Assert.That(plan.T0, Is.EqualTo(50f / 300f).Within(1e-3f));
            float edge = PlatformGeometry.EdgeOffset(section, +1);
            // Heading +x, the right is −z.
            foreach (float3 p in plan.EdgePoints)
            {
                Assert.That(p.z, Is.EqualTo(-edge).Within(0.01f));
                Assert.That(p.y, Is.EqualTo(0.76f).Within(1e-3f));
            }

            Assert.That(plan.BackPoints.All(p => math.abs(p.z + edge + 4f) < 0.01f), Is.True);
            Assert.That(plan.EdgePoints[0].x, Is.EqualTo(50f).Within(0.01f));
            Assert.That(plan.EdgePoints[plan.EdgePoints.Count - 1].x, Is.EqualTo(250f).Within(0.01f));
            Assert.That(plan.Outline.Count, Is.EqualTo(plan.EdgePoints.Count * 2));
            Assert.That(plan.Edge, Is.Not.Null);
            Assert.That(plan.Back, Is.Not.Null);
            Assert.That(PlatformGeometry.SideOf(Straight(), new float3(10f, 0f, -3f)), Is.EqualTo(1));
            Assert.That(PlatformGeometry.SideOf(Straight(), new float3(10f, 0f, 3f)), Is.EqualTo(-1));
        }

        // ---- widths (A8, A9) ---------------------------------------------------------------------------------------

        [Test]
        public void AMainLinePlatformTakesTheEuFormulaAndAMetroTheTable()
        {
            CrossSection heavy = Railway(RailKind.Heavy), metro = Railway(RailKind.Metro, speedKmh: 80f);
            Assert.That(Has(Plan(Straight(), heavy, 0f, 200f, 1, 2.1f), PlatformCheck.Width, LimitVerdict.Refuse), Is.True, "below 0.6 + 1.6 m");
            Assert.That(Has(Plan(Straight(), heavy, 0f, 200f, 1, 2.5f), PlatformCheck.Width, LimitVerdict.Warn), Is.True, "below the preferred 3 m");
            Assert.That(Plan(Straight(), heavy, 0f, 200f, 1, 3f).Judgements.Any(j => j.Check == PlatformCheck.Width), Is.False);
            Assert.That(Has(Plan(Straight(), metro, 0f, 120f, 1, 2.1f), PlatformCheck.Width, LimitVerdict.Warn), Is.True, "a metro's table: 2 m, 3 m preferred");
            Assert.That(Has(Plan(Straight(), metro, 0f, 120f, 1, 1.9f), PlatformCheck.Width, LimitVerdict.Refuse), Is.True);
        }

        [Test]
        public void FasterTrainsNeedAWiderMainLinePlatform()
        {
            PlatformRules rules = Rules.Clone();
            rules.DangerZone = new[] { (160f, 0.9f), (float.PositiveInfinity, 1.2f) };
            Assert.That(PlatformPlan.WidthAtSpeed(PlatformKind.Heavy, 2.6f, 120f, rules: rules).Verdict, Is.EqualTo(LimitVerdict.Warn));
            Assert.That(PlatformPlan.WidthAtSpeed(PlatformKind.Heavy, 2.6f, 200f, rules: rules).Verdict, Is.EqualTo(LimitVerdict.Refuse), "1.2 + 1.6 m above 160 km/h");

            CrossSection slow = Railway(RailKind.Heavy, speedKmh: 120f), fast = Railway(RailKind.Heavy, speedKmh: 200f);
            Assert.That(PlatformPlan.Check(PlatformTrack.Of(Straight(), slow), 0f, 200f, 1, 2.6f, default, rules).Allowed, Is.True);
            PlatformPlan refused = PlatformPlan.Check(PlatformTrack.Of(Straight(), fast), 0f, 200f, 1, 2.6f, default, rules);
            Assert.That(refused.Allowed, Is.False, "judged at the track's own limit");
            Assert.That(refused.Reason, Is.EqualTo(PlatformPlan.TooNarrow));
        }

        [Test]
        public void TheEndsTaperToTheirOwnLeast()
        {
            Assert.That(PlatformGeometry.WidthAt(100f, 0f, 200f, 4f, 2f), Is.EqualTo(4f));
            Assert.That(PlatformGeometry.WidthAt(0f, 0f, 200f, 4f, 2f), Is.EqualTo(2f));
            Assert.That(PlatformGeometry.WidthAt(5f, 0f, 200f, 4f, 2f), Is.EqualTo(3f).Within(1e-4f), "half way down a 10 m taper");
            Assert.That(PlatformGeometry.WidthAt(0f, 0f, 200f, 4f, 0f), Is.EqualTo(4f), "no taper");

            CrossSection heavy = Railway(RailKind.Heavy);
            PlatformPlan narrow = Plan(Straight(), heavy, 0f, 200f, 1, 3f, new PlatformOptions { EndWidth = 1.2f });
            Assert.That(Has(narrow, PlatformCheck.EndWidth, LimitVerdict.Refuse), Is.True, "below 0.6 + 0.9 m at the ends");
            PlatformPlan tapered = Plan(Straight(), heavy, 0f, 200f, 1, 3f, new PlatformOptions { EndWidth = 1.6f });
            Assert.That(tapered.Allowed, Is.True, tapered.Reason);
            float edge = PlatformGeometry.EdgeOffset(heavy, 1);
            Assert.That(tapered.BackPoints[0].z, Is.EqualTo(-(edge + 1.6f)).Within(0.01f), "the back comes in at the ends");
        }

        // ---- radius, grade, fold -----------------------------------------------------------------------------

        [Test]
        public void CurvesWarnAndRefuseByTheKindsRadii()
        {
            CrossSection heavy = Railway(RailKind.Heavy);
            PlatformPlan tight = Plan(Quarter(150f), heavy, 20f, 180f, -1, 3f);
            Assert.That(Has(tight, PlatformCheck.Radius, LimitVerdict.Refuse), Is.True, "below 160 m");
            Assert.That(tight.MinRadius, Is.EqualTo(150f).Within(5f));
            PlatformPlan gentle = Plan(Quarter(300f), heavy, 20f, 300f, -1, 3f);
            Assert.That(Has(gentle, PlatformCheck.Radius, LimitVerdict.Warn), Is.True, "below the preferred 500 m");
            Assert.That(gentle.Allowed, Is.True);
            PlatformJudgement stretch = gentle.Judgements.Single(j => j.Check == PlatformCheck.Radius);
            Assert.That(stretch.From, Is.EqualTo(20f).Within(1e-3f), "one stretch, run on along the whole curve");
            Assert.That(stretch.To, Is.EqualTo(300f).Within(1e-3f));
        }

        [Test]
        public void TheCursorFindsTheStretchItIsOver()
        {
            CrossSection heavy = Railway(RailKind.Heavy);
            PlatformPlan plan = Plan(Quarter(300f), heavy, 0f, 200f, -1, 3f);
            Assert.That(plan.At(100f).Any(j => j.Check == PlatformCheck.Radius), Is.True);
            Assert.That(Plan(Straight(), heavy, 0f, 200f, -1, 3f).At(100f), Is.Empty);
        }

        [Test]
        public void SlopesWarnAndRefuseByTheKindsGrades()
        {
            CrossSection heavy = Railway(RailKind.Heavy);
            PlatformPlan level = Plan(Straight(300f, 0f), heavy, 0f, 200f, 1, 3f);
            Assert.That(level.Grade, Is.EqualTo(0f).Within(1e-5f));
            PlatformPlan rising = Plan(Straight(300f, 6f), heavy, 0f, 200f, 1, 3f);
            Assert.That(rising.Grade, Is.EqualTo(0.02f).Within(1e-3f));
            Assert.That(Has(rising, PlatformCheck.Grade, LimitVerdict.Warn), Is.True, "past 10 ‰");
            Assert.That(rising.Allowed, Is.True);
            PlatformPlan steep = Plan(Straight(300f, 15f), heavy, 0f, 200f, 1, 3f);
            Assert.That(Has(steep, PlatformCheck.Grade, LimitVerdict.Refuse), Is.True, "past 40 ‰");

            var buffer = new PlatformTrack { Curve = Straight(300f, 1.5f), Section = heavy, EndDeadEnd = true };
            PlatformPlan terminus = PlatformPlan.Check(buffer, 0f, 200f, 1, 3f, default, Rules);
            Assert.That(Has(terminus, PlatformCheck.ParkingGrade, LimitVerdict.Warn), Is.True, "a terminus past 2.5 ‰ warns while drawing (A7)");
            Assert.That(terminus.Allowed, Is.True);
        }

        [Test]
        public void APlatformTooWideForItsBendFolds()
        {
            CrossSection metro = Railway(RailKind.Metro, 1, 60f);
            // On the inside of a 40 m bend (the right), a back 40 m out folds.
            PlatformPlan plan = Plan(Quarter(40f), metro, 5f, 55f, +1, 40f);
            Assert.That(Has(plan, PlatformCheck.Fold, LimitVerdict.Refuse), Is.True);
            Assert.That(plan.Back, Is.Null);
            Assert.That(Plan(Quarter(40f), metro, 5f, 55f, -1, 40f).Judgements.Any(j => j.Check == PlatformCheck.Fold), Is.False, "outside the bend it does not");
        }

        // ---- where a platform may stand -------------------------------------------------------------------------

        [Test]
        public void PlatformsKeepOffJunctions()
        {
            var track = new PlatformTrack { Curve = Straight(), Section = Railway(RailKind.Heavy), StartJunction = true, StartClear = 43f, EndJunction = true, EndClear = 43f };
            PlatformPlan over = PlatformPlan.Check(track, 20f, 200f, 1, 3f, default, Rules);
            Assert.That(over.Allowed, Is.False);
            PlatformJudgement j = over.Judgements.Single(x => x.Check == PlatformCheck.Junction);
            Assert.That(j.From, Is.EqualTo(20f).Within(1e-3f));
            Assert.That(j.To, Is.EqualTo(43f).Within(1e-3f), "the stretch over the switch");
            Assert.That(PlatformPlan.Check(track, 50f, 250f, 1, 3f, default, Rules).Allowed, Is.True);
            Assert.That(PlatformPlan.Check(track, 50f, 280f, 1, 3f, default, Rules).Refusal?.Check, Is.EqualTo(PlatformCheck.Junction));
            Assert.That(PlatformTrack.SwitchClear(Railway(RailKind.Heavy, speedKmh: 100f)), Is.GreaterThan(0f), "the line's own switch");
        }

        [Test]
        public void APlatformNeedsTrackOfItsOwnAndRoomAlongIt()
        {
            CrossSection heavy = Railway(RailKind.Heavy);
            Assert.That(Plan(Straight(), heavy, 250f, 350f, 1, 3f).Refusal?.Check, Is.EqualTo(PlatformCheck.Span), "off the end");
            Assert.That(Plan(Straight(), heavy, 100f, 105f, 1, 3f).Refusal?.Check, Is.EqualTo(PlatformCheck.Span), "too short");
            Assert.That(Plan(Straight(), heavy, 200f, 50f, 1, 3f).From, Is.EqualTo(50f), "either way round");

            PlatformPlan street = Plan(Straight(), RoadPresets.Get(RoadPresets.TramStreet), 50f, 100f, 1, 3f);
            Assert.That(street.Refusal?.Judgement.Reason, Is.EqualTo(PlatformPlan.TrackInStreet), "the street stop tool's (C5)");
            Assert.That(Plan(Straight(), RoadPresets.Get(RoadPresets.LocalStreet), 50f, 100f, 1, 3f).Refusal?.Judgement.Reason, Is.EqualTo(PlatformPlan.NoTrack));
        }

        [Test]
        public void AnExemptPlatformBreaksLimitsButNeverStandsOffItsTrack()
        {
            CrossSection heavy = Railway(RailKind.Heavy);
            var exempt = new PlatformOptions { Exempt = true };
            PlatformPlan narrow = Plan(Quarter(150f), heavy, 20f, 180f, -1, 1.5f, exempt);
            Assert.That(narrow.Worst.IsRefused, Is.True, "its limits are still judged");
            Assert.That(narrow.Allowed, Is.True, "but they do not stop it");
            Assert.That(Plan(Straight(), RoadPresets.Get(RoadPresets.LocalStreet), 50f, 100f, 1, 3f, exempt).Allowed, Is.False);
        }

        [Test]
        public void HeightsAreTheRegionsAndLegacyOnesOnlyForOldPlatforms()
        {
            PlatformRules rules = Rules.Clone();
            rules.Kind(PlatformKind.Heavy).LegacyHeightsMm = new[] { 840 };
            CrossSection heavy = Railway(RailKind.Heavy);
            PlatformTrack track = PlatformTrack.Of(Straight(), heavy);
            Assert.That(PlatformPlan.Check(track, 0f, 200f, 1, 3f, new PlatformOptions { HeightMm = 550 }, rules).Allowed, Is.True);
            Assert.That(PlatformPlan.Check(track, 0f, 200f, 1, 3f, new PlatformOptions { HeightMm = 840 }, rules).Refusal?.Check, Is.EqualTo(PlatformCheck.Height));
            Assert.That(PlatformPlan.Check(track, 0f, 200f, 1, 3f, new PlatformOptions { HeightMm = 840, Legacy = true }, rules).Allowed, Is.True);
        }

        // ---- clear width (A10) ------------------------------------------------------------------------------------

        [Test]
        public void ObstaclesKeepTheirClearWidthFromTheEdge()
        {
            Assert.That(PlatformChecks.ClearBeside(PlatformKind.Heavy, ObstacleClass.Large, 1.5f, 100f, rules: Rules).IsRefused, Is.True, "2 m beside stairs");
            Assert.That(PlatformChecks.ClearBeside(PlatformKind.Heavy, ObstacleClass.Large, 2.1f, 100f, rules: Rules).IsOk, Is.True);
            Assert.That(PlatformChecks.ClearBeside(PlatformKind.Heavy, ObstacleClass.Small, 1.0f, 100f, rules: Rules).IsOk, Is.True, "1 m beside a bench");
            Assert.That(PlatformChecks.ClearBeside(PlatformKind.Heavy, ObstacleClass.None, 0f, 100f, rules: Rules).IsOk, Is.True);

            PlatformRules eu = Rules.Clone();
            PlatformKindRules k = eu.Kind(PlatformKind.Heavy);
            k.ClearLarge = 1.2f;
            k.ClearSmall = 0.8f;
            k.ClearFromDangerZone = true;
            Assert.That(PlatformChecks.ClearBeside(PlatformKind.Heavy, ObstacleClass.Large, 1.7f, 100f, rules: eu).IsRefused, Is.True, "1.2 m from a 0.6 m danger zone");
            Assert.That(PlatformChecks.ClearBeside(PlatformKind.Heavy, ObstacleClass.Large, 1.85f, 100f, rules: eu).IsOk, Is.True);

            Assert.That(PlatformChecks.Fits(PlatformKind.Heavy, ObstacleClass.Large, 4f, 2.1f, 1.9f, 100f, rules: Rules).IsRefused, Is.False);
            Assert.That(PlatformChecks.Fits(PlatformKind.Heavy, ObstacleClass.Large, 3.5f, 2.1f, 1.9f, 100f, rules: Rules).Reason, Is.EqualTo(PlatformChecks.OffPlatform));
        }

        // ---- spans through splits and joins (#1388) ---------------------------------------------------------------

        [Test]
        public void ASplitPutsTheStretchOnItsPiece()
        {
            SplitSpan left = PlatformSpans.Split(20f, 80f, 100f, 300f, 100f, 200f);
            Assert.That(left.OnLeft && !left.Clipped, Is.True);
            Assert.That(left.From, Is.EqualTo(20f));
            Assert.That(left.To, Is.EqualTo(80f));

            SplitSpan right = PlatformSpans.Split(150f, 250f, 100f, 300f, 100f, 200f);
            Assert.That(right.OnLeft, Is.False);
            Assert.That(right.From, Is.EqualTo(50f).Within(1e-4f));
            Assert.That(right.To, Is.EqualTo(150f).Within(1e-4f));

            SplitSpan scaled = PlatformSpans.Split(150f, 250f, 100f, 300f, 100f, 202f);
            Assert.That(scaled.To, Is.EqualTo(151.5f).Within(1e-3f), "a piece that grew holds it end to end");

            SplitSpan clipped = PlatformSpans.Split(60f, 200f, 100f, 300f, 100f, 200f);
            Assert.That(clipped.Clipped && !clipped.OnLeft, Is.True, "the longer part is kept");
            Assert.That(clipped.From, Is.EqualTo(0f));
            Assert.That(clipped.To, Is.EqualTo(100f).Within(1e-4f));
        }

        [Test]
        public void AJoinRunsTheStretchOnAndFlipsItsSideWhenReversed()
        {
            int side = 1;
            float2 onFirst = PlatformSpans.Join(10f, 40f, onFirst: true, firstReversed: false, secondReversed: false, 100f, 50f, 150f, ref side);
            Assert.That(onFirst, Is.EqualTo(new float2(10f, 40f)));
            Assert.That(side, Is.EqualTo(1));

            float2 onSecond = PlatformSpans.Join(5f, 15f, onFirst: false, firstReversed: false, secondReversed: true, 100f, 50f, 150f, ref side);
            Assert.That(onSecond, Is.EqualTo(new float2(135f, 145f)), "measured from the second's far end, after the first");
            Assert.That(side, Is.EqualTo(-1));
        }

        [Test]
        public void AStretchIsSeenOnTheTrackLaidInItsPlace()
        {
            // #1553: the middle piece of three, laid from its far end, joined into one segment 600 m long.
            Bezier3 whole = Bezier3.Line(float3.zero, new float3(600f, 0f, 0f));
            Bezier3 back = Bezier3.Line(new float3(400f, 0f, 0f), new float3(200f, 0f, 0f));
            float2 span = PlatformSpans.Onto(back, 40f, 160f, whole, out bool reversed);
            Assert.That(span.x, Is.EqualTo(240f).Within(0.05f));
            Assert.That(span.y, Is.EqualTo(360f).Within(0.05f));
            Assert.That(reversed, Is.True);

            float2 aside = PlatformSpans.Onto(Bezier3.Line(new float3(200f, 0f, 3f), new float3(400f, 0f, 3f)), 10f, 60f, whole, out reversed);
            Assert.That(aside.x, Is.EqualTo(210f).Within(0.05f), "square across from a line 3 m aside");
            Assert.That(aside.y, Is.EqualTo(260f).Within(0.05f));
            Assert.That(reversed, Is.False);
        }

        // ---- stations: merge distance, parts, kinds ------------------------------------------------------------

        [Test]
        public void TheGapBetweenTwoPlatformsIsMeasuredBetweenTheirOutlines()
        {
            CrossSection heavy = Railway(RailKind.Heavy, 1);
            PlatformPlan a = Plan(Straight(), heavy, 0f, 200f, -1, 3f);
            PlatformPlan b = Plan(Bezier3.Line(new float3(0f, 0f, 40f), new float3(300f, 0f, 40f)), heavy, 0f, 200f, 1, 3f);
            // a's back at z = 1.7 + 3, b's at z = 40 − 1.7 − 3.
            Assert.That(PlatformGeometry.Distance(a.Outline, b.Outline), Is.EqualTo(40f - 2f * 4.7f).Within(0.02f));
            Assert.That(PlatformGeometry.Distance(a.Outline, a.Outline), Is.Zero);
            Assert.That(PlatformGeometry.Gap(PlatformGeometry.Bounds(a.Outline), PlatformGeometry.Bounds(b.Outline)), Is.EqualTo(40f - 2f * 4.7f).Within(0.02f));
            Assert.That(Rules.MergeDistance, Is.EqualTo(50f), "decided 22 Dec 2026");
        }

        [Test]
        public void EveryPlacedPartIsPricedAndUnitsAreAFamilyApart()
        {
            var keys = new HashSet<string>();
            foreach (StationPartKind kind in StationPartKinds.All)
            {
                string key = StationPartKinds.Key(kind);
                Assert.That(key, Is.Not.Empty, kind.ToString());
                Assert.That(keys.Add(key), Is.True, "one key each: " + key);
                Assert.That(StationPartKinds.TryParse(key, out StationPartKind back) && back == kind, Is.True);
                if (StationPartKinds.IsUnit(kind))
                {
                    Assert.That(StationPartKinds.CostKey(kind), Is.Null, "a unit is priced by its asset");
                }
                else
                {
                    Assert.That(StationPartCosts.Current.Has(StationPartKinds.CostKey(kind)), Is.True, "priced: " + key);
                }
            }

            Assert.That(StationPartKinds.Obstacle(StationPartKind.Stairs), Is.EqualTo(ObstacleClass.Large));
            Assert.That(StationPartKinds.Obstacle(StationPartKind.Bench), Is.EqualTo(ObstacleClass.Small));
            Assert.That(StationPartKinds.IsKnown((StationPartKind)99), Is.False);
            Assert.That(StationPartKinds.Joins(StationPartKind.Footbridge) && !StationPartKinds.Joins(StationPartKind.Bench), Is.True);
        }

        [Test]
        public void AStationsKindsAreAnyMix()
        {
            StationKindSet set = StationKindSet.Of(PlatformKind.Metro).With(PlatformKind.Bus).With(PlatformKind.Tram);
            Assert.That(set.Has(PlatformKind.Metro) && set.Has(PlatformKind.Bus) && set.Has(PlatformKind.Tram), Is.True);
            Assert.That(set.Has(PlatformKind.Heavy), Is.False);
            Assert.That(set.Kinds, Is.EqualTo(new[] { PlatformKind.Bus, PlatformKind.Tram, PlatformKind.Metro }));
            Assert.That(PlatformKinds.All.Length, Is.LessThan(StationKindSet.FirstModuleBit), "room for modules without platforms");
        }

        [Test]
        public void ATracksKindGivesThePlatformsKind()
        {
            Assert.That(PlatformTrack.KindOf(Railway(RailKind.Metro)), Is.EqualTo(PlatformKind.Metro));
            Assert.That(PlatformTrack.KindOf(Railway(RailKind.HighSpeed)), Is.EqualTo(PlatformKind.HighSpeed));
            Assert.That(PlatformTrack.Of(Straight(), Railway(RailKind.Heavy, speedKmh: 90f)).SpeedKmh, Is.EqualTo(90f).Within(1e-3f));
        }

        /// <summary>A road or track laid across a platform's outline (#1388): where it first enters, or −1.</summary>
        [Test]
        public void ACurveCrossingAnOutlineIsFoundWhereItEnters()
        {
            var outline = new List<float2> { new float2(100f, 4f), new float2(250f, 4f), new float2(250f, 9f), new float2(100f, 9f) };
            var across = Bezier3.Line(new float3(150f, 0f, 30f), new float3(150f, 0f, -30f));
            float t = PlatformGeometry.FirstCrossing(across, outline);
            Assert.That(t, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(across.Position(t).z, Is.EqualTo(9f).Within(1.1f), "where it enters, within a step");

            var away = Bezier3.Line(new float3(0f, 0f, 30f), new float3(300f, 0f, 30f));
            Assert.That(PlatformGeometry.FirstCrossing(away, outline), Is.EqualTo(-1f));

            // A corner clipped between two steps of a coarse walk is still found.
            var corner = Bezier3.Line(new float3(245f, 0f, 12f), new float3(254f, 0f, 3f));
            Assert.That(PlatformGeometry.FirstCrossing(corner, outline, 50f), Is.GreaterThanOrEqualTo(0f));

            var starts = Bezier3.Line(new float3(150f, 0f, 6f), new float3(150f, 0f, 60f));
            Assert.That(PlatformGeometry.FirstCrossing(starts, outline), Is.EqualTo(0f), "starting on it");
        }
    }
}
