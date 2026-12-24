using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Monorail stations as platforms (#1400, plan I4): the platforms' radius limit decides how far the beam may turn at
    /// a station (A16, in place of the old 15°), a turning station stands on its own arc, the beam is no steeper along a
    /// station than its platforms may be, and a station's platforms beside its stretch of beam pass the monorail kind's
    /// checks. Plain .NET.
    /// </summary>
    public class MonorailPlatformTests
    {
        static MonorailType Straddle => MonorailCatalog.Type(MonorailCatalog.Straddle);
        static MonorailType Suspended => MonorailCatalog.Type(MonorailCatalog.Suspended);

        static float Flat(float x, float z) => 0f;

        static MonorailWaypoint S(float x, float z) => new MonorailWaypoint(x, z, true);

        static readonly PlatformRules Rules = PlatformRules.Default();

        /// <summary>Three stations, the middle one at (0, 1000), the line turning there by <paramref name="degrees"/>.</summary>
        static MonorailLayout TurningAt(float degrees)
        {
            double a = degrees * Math.PI / 180.0;
            return MonorailLayout.Plan(Straddle, new[] { S(0f, 0f), S(0f, 1000f), S((float)(1000.0 * Math.Sin(a)), (float)(1000.0 + 1000.0 * Math.Cos(a))) }, Flat);
        }

        [Test]
        public void AStationsRadiusIsTheArcTangentToTheBeamAtItsEnds()
        {
            Assert.That(float.IsPositiveInfinity(MonorailPlatforms.StationRadius(70f, 0f)), Is.True);
            // 15° over 70 m: about 266 m (the decision's "about 267 m").
            Assert.That(MonorailPlatforms.StationRadius(70f, (float)(Math.PI / 12.0)), Is.EqualTo(265.8f).Within(0.5f));
            Assert.That(MonorailPlatforms.StationRadius(70f, (float)(10.0 * Math.PI / 180.0)), Is.EqualTo(400.1f).Within(0.5f));
        }

        [Test]
        public void ThePlatformsRadiusLimitDecidesTheTurnAtAStation()
        {
            // 15° was allowed by the old rule; on 70 m it is tighter than the monorail platforms' 300 m (A16).
            MonorailLayout fifteen = TurningAt(15f);
            Assert.That(fifteen.Ok, Is.False);
            Assert.That(fifteen.Problem, Is.EqualTo(MonorailPlatforms.StationTooTight));

            // 12°: about 333 m, within the limit but under the preferred 400 m: built, with a warning.
            MonorailLayout twelve = TurningAt(12f);
            Assert.That(twelve.Ok, Is.True, twelve.Problem);
            Assert.That(twelve.Warnings, Has.Member(PlatformPlan.TighterThanPreferred));

            // 5°: about 800 m, nothing to say.
            MonorailLayout five = TurningAt(5f);
            Assert.That(five.Ok, Is.True, five.Problem);
            Assert.That(five.Warnings, Is.Empty);

            // Straight through: as before.
            MonorailLayout straight = TurningAt(0f);
            Assert.That(straight.Ok, Is.True, straight.Problem);
            Assert.That(straight.Warnings, Is.Empty);
        }

        [Test]
        public void ATurningStationStandsOnItsOwnArc()
        {
            MonorailLayout layout = TurningAt(8f);
            Assert.That(layout.Ok, Is.True, layout.Problem);
            Assert.That(layout.Stations, Is.EqualTo(3));
            List<int> stations = MonorailPlatforms.StationIndices(layout.Supports);
            int mid = stations[1];
            float turn = (float)(8.0 * Math.PI / 180.0);
            float r = MonorailPlatforms.StationRadius(Straddle.StationLength, turn);

            // The arc's centre is r from where it leaves the first leg (0, 1000 − 35), to the right (+x).
            float half = Straddle.StationLength * 0.5f;
            var centre = new float2(r, 1000f - half);
            int onArc = 0;
            foreach (MonorailSupport s in layout.Supports)
            {
                var p = new float2(s.X, s.Z);
                if (math.distance(p, new float2(0f, 1000f)) > half - 0.5f) continue;
                Assert.That(math.distance(p, centre), Is.EqualTo(r).Within(0.2f), "on the station's arc");
                onArc++;
            }

            Assert.That(onArc, Is.GreaterThanOrEqualTo(2));
            // The station is the arc's middle: as far from both ends of its stretch.
            MonorailSupport st = layout.Supports[mid];
            Assert.That(math.distance(new float2(st.X, st.Z), centre), Is.EqualTo(r).Within(0.2f));

            // Its stretch of beam is that arc: a platform beside it is judged at about that radius and allowed.
            MonorailStretch stretch = MonorailPlatforms.Stretch(Straddle, layout.Supports, mid);
            Assert.That(stretch.Turn, Is.EqualTo(turn).Within(0.01f));
            foreach (MonorailPlatformPlan p in MonorailPlatforms.Platforms(Straddle, stretch, Rules))
            {
                PlatformPlan plan = PlatformPlan.Check(MonorailPlatforms.Track(Straddle, stretch), p.From, p.To, p.Side, p.Width, default, Rules);
                Assert.That(plan.Allowed, Is.True, plan.Reason);
                Assert.That(plan.Kind, Is.EqualTo(PlatformKind.Monorail));
                Assert.That(plan.MinRadius, Is.EqualTo(r).Within(r * 0.03f));
            }
        }

        [Test]
        public void TheBeamIsNoSteeperAlongAStationThanItsPlatformsMayBe()
        {
            // Ground rising 3 % all the way: the beam may climb 6 %, a monorail platform 1 %.
            float Slope(float x, float z) => 0.03f * z;
            MonorailLayout layout = MonorailLayout.Plan(Straddle, new[] { S(0f, 0f), S(0f, 1000f), S(0f, 2000f) }, Slope);
            Assert.That(layout.Ok, Is.True, layout.Problem);
            float grade = MonorailPlatforms.StationGrade(Straddle, Rules);
            Assert.That(grade, Is.EqualTo(0.01f).Within(1e-6f));
            foreach (int i in MonorailPlatforms.StationIndices(layout.Supports))
            {
                MonorailStretch stretch = MonorailPlatforms.Stretch(Straddle, layout.Supports, i);
                Assert.That(Math.Abs(stretch.Curve.D.y - stretch.Curve.A.y) / stretch.Length, Is.LessThanOrEqualTo(grade + 1e-3f), "station at support " + i);
                PlatformPlan plan = PlatformPlan.Check(MonorailPlatforms.Track(Straddle, stretch), 0f, stretch.Length, 1, 3f, default, Rules);
                Assert.That(plan.Allowed, Is.True, plan.Reason);
            }

            // Away from the stations it still climbs as steeply as before.
            float steepest = 0f;
            for (int i = 1; i < layout.Supports.Count; i++)
            {
                MonorailSupport a = layout.Supports[i - 1], b = layout.Supports[i];
                float run = (float)Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
                if (run > 1f) steepest = Math.Max(steepest, Math.Abs(b.Y - a.Y) / run);
            }

            Assert.That(steepest, Is.GreaterThan(0.02f));
        }

        [Test]
        public void AStationIsBuiltWithASidePlatformBesideEachBeam()
        {
            foreach (MonorailType type in new[] { Straddle, Suspended })
            {
                MonorailStretch stretch = MonorailPlatforms.Stretch(new float3(0f, 10f, 0f), new float2(0f, 1f), new float2(0f, 1f), type.StationLength, 10f, 10f);
                Assert.That(stretch.Length, Is.EqualTo(type.StationLength).Within(0.05f));
                List<MonorailPlatformPlan> platforms = MonorailPlatforms.Platforms(type, stretch, Rules);
                Assert.That(platforms.Count, Is.EqualTo(2));
                Assert.That(platforms[0].Side, Is.EqualTo(-platforms[1].Side));
                PlatformTrack track = MonorailPlatforms.Track(type, stretch);
                Assert.That(track.Kind, Is.EqualTo(PlatformKind.Monorail));
                foreach (MonorailPlatformPlan p in platforms)
                {
                    // Within the station's footprint, and at least the kind's narrowest side platform.
                    float least = Rules.Kind(PlatformKind.Monorail).SideMinWidth;
                    Assert.That(p.Width, Is.GreaterThanOrEqualTo(least), type.Id);
                    if (p.Width > least) Assert.That(MonorailPlatforms.EdgeOffset(type) + p.Width, Is.EqualTo(type.StationWidth * 0.5f).Within(0.01f), type.Id);
                    PlatformPlan plan = PlatformPlan.Check(track, p.From, p.To, p.Side, p.Width, default, Rules);
                    Assert.That(plan.Allowed, Is.True, type.Id + ": " + plan.Reason);
                    Assert.That(plan.EdgeOffset, Is.EqualTo(type.BeamGaugeM * 0.5f + MonorailPlatforms.BeamToEdge).Within(1e-4f));

                    // The line's trains fit its platforms (#1392's check).
                    var call = new CallPlatform { Kind = plan.Kind, Length = plan.Length, OnRoute = true, Grade = plan.Grade };
                    Assert.That(LineCalls.Refusal(call, MonorailPlatforms.Needs(type, terminus: true), Rules), Is.Null, type.Id);
                }
            }
        }

        [Test]
        public void APlatformOnATooSharpStretchIsRefused()
        {
            // A 30° turn over 70 m: about 130 m, under the 300 m limit.
            MonorailStretch stretch = MonorailPlatforms.Stretch(new float3(0f, 10f, 0f), new float2(0f, 1f),
                new float2((float)Math.Sin(Math.PI / 6.0), (float)Math.Cos(Math.PI / 6.0)), Straddle.StationLength, 10f, 10f);
            PlatformPlan plan = PlatformPlan.Check(MonorailPlatforms.Track(Straddle, stretch), 0f, stretch.Length, 1, 3f, default, Rules);
            Assert.That(plan.Allowed, Is.False);
            Assert.That(plan.Refusal.Value.Check, Is.EqualTo(PlatformCheck.Radius));
            // An old station's (exempt, #1396) is kept with a warning.
            PlatformPlan old = PlatformPlan.Check(MonorailPlatforms.Track(Straddle, stretch), 0f, stretch.Length, 1, 3f, new PlatformOptions { Exempt = true, Legacy = true }, Rules);
            Assert.That(old.Allowed, Is.True);
        }

        [Test]
        public void ALineSharesTheStationsOfTheLinesItStartsAndEndsOn()
        {
            Assert.That(MonorailPlatforms.OwnStations(3, false, false), Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(MonorailPlatforms.OwnStations(3, true, false), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(MonorailPlatforms.OwnStations(3, true, true), Is.EqualTo(new[] { 1 }));
            Assert.That(MonorailPlatforms.OwnStations(2, false, true), Is.EqualTo(new[] { 0 }));
        }
    }
}
