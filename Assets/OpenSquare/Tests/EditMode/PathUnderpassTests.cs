using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Foot and cycle paths dipping under roads and railways (#1679).</summary>
    public class PathUnderpassTests
    {
        const float Grade = 0.08f, Piece = 8f;

        static List<(float s, float height)> Bends(float length, float start, float end, params PathUnderpass.Under[] under)
        {
            var bends = new List<(float s, float height)>();
            bool dips = PathUnderpass.Bends(under, length, start, end, Grade, Piece, bends);
            Assert.That(dips, Is.EqualTo(bends.Count > 0));
            return bends;
        }

        static PathUnderpass.Under Road(float s, float level, float reach = 5f) => new PathUnderpass.Under { S = s, Reach = reach, Level = level };

        static void KeepsRules(List<(float s, float height)> bends, float length, float start, float end)
        {
            float s0 = 0f, h0 = start;
            for (int i = 0; i <= bends.Count; i++)
            {
                (float s, float h) = i < bends.Count ? bends[i] : (length, end);
                Assert.That(s - s0, Is.GreaterThanOrEqualTo(Piece - 0.01f), "piece " + i);
                Assert.That(Math.Abs(h - h0) / (s - s0), Is.LessThanOrEqualTo(Grade + 1e-3f), "grade of piece " + i);
                (s0, h0) = (s, h);
            }
        }

        [Test]
        public void APathDipsUnderAStreetAndComesUpAgain()
        {
            List<(float s, float height)> bends = Bends(200f, 10f, 10f, Road(100f, 6f));
            Assert.That(bends.Count, Is.EqualTo(4));
            Assert.That(bends[0].s, Is.EqualTo(45f).Within(0.1f), "4 m down at 8 % takes 50 m");
            Assert.That(TunnelDive.HeightAt(bends, 100f, 10f, 10f, 200f), Is.EqualTo(6f).Within(0.01f));
            KeepsRules(bends, 200f, 10f, 10f);
        }

        [Test]
        public void ASlopingPathKeepsToTheGrade()
        {
            List<(float s, float height)> bends = Bends(300f, 10f, 16f, Road(150f, 9f));
            Assert.That(bends.Count, Is.EqualTo(4));
            KeepsRules(bends, 300f, 10f, 16f);
        }

        [Test]
        public void ARampFromThePathsOwnEndHasNoBendAtItsTop()
        {
            List<(float s, float height)> bends = Bends(110f, 10f, 10f, Road(55f, 6f, 4f));
            Assert.That(bends.Count, Is.EqualTo(2));
            KeepsRules(bends, 110f, 10f, 10f);
        }

        [Test]
        public void TooShortAPathStaysAsDrawn() => Assert.That(Bends(80f, 10f, 10f, Road(40f, 6f)), Is.Empty);

        [Test]
        public void ADeepPathNeedsNoDip() => Assert.That(Bends(200f, 2f, 2f, Road(100f, 6f)), Is.Empty);

        [Test]
        public void TwoStreetsCloseTogetherArePassedInOneDip()
        {
            List<(float s, float height)> bends = Bends(300f, 10f, 10f, Road(130f, 6f), Road(160f, 5.5f));
            Assert.That(bends.Count, Is.EqualTo(4));
            KeepsRules(bends, 300f, 10f, 10f);
            Assert.That(TunnelDive.HeightAt(bends, 130f, 10f, 10f, 300f), Is.EqualTo(5.5f).Within(0.01f));
        }

        // ---- the slope of the ramps (#1763) -------------------------------------

        /// <summary>A path's limits: 5 % when gentle, 8 % at any length, 10 % for 30 m.</summary>
        static readonly GradeLimits Path = new GradeLimits(0.08f, 0.10f, 30f, 0.05f);

        static PathUnderpass.Result Fit(float length, RampSlope slope, GradeLimits limits, params PathUnderpass.Under[] under) =>
            PathUnderpass.Fit(under, length, 10f, 10f, limits, slope, Piece, new List<(float s, float height)>());

        [Test]
        public void TheRampsAreAsGentleAsTheDrawnLengthAllows()
        {
            float longer = Fit(400f, RampSlope.Auto, Path, Road(200f, 6f)).Grade, shorter = Fit(140f, RampSlope.Auto, Path, Road(70f, 6f)).Grade;
            Assert.That(longer, Is.EqualTo(0.05f * TunnelGrades.Share).Within(1e-4f), "no gentler than a gentle ramp: a tunnel longer than need be costs more");
            Assert.That(shorter, Is.GreaterThan(longer).And.LessThanOrEqualTo(0.08f));
            Assert.That(4f / shorter + 5f, Is.LessThanOrEqualTo(70f), "and it fits");
        }

        [Test]
        public void AShortDragGetsSteeperRampsOnlyWhereTheyStayShort()
        {
            // 2.5 m down: 26 m at 9.5 %, so a short ramp; 33 m at 7.6 %.
            PathUnderpass.Result shallow = Fit(66f, RampSlope.Auto, Path, Road(33f, 7.5f));
            Assert.That(shallow.Fits, Is.True);
            Assert.That(shallow.Grade, Is.GreaterThan(0.08f));
            Assert.That(Fit(66f, RampSlope.Normal, Path, Road(33f, 7.5f)).Fits, Is.False, "the player asked for no steeper");
            // 4 m down takes 42 m at 9.5 %: too long for so steep a ramp.
            Assert.That(Fit(98f, RampSlope.Auto, Path, Road(49f, 6f)).Fits, Is.False);
        }

        [Test]
        public void AChosenSlopeIsKeptAndSteepFallsBackWhereTheRampWouldBeLong()
        {
            Assert.That(Fit(400f, RampSlope.Gentle, Path, Road(200f, 6f)).Grade, Is.EqualTo(0.05f * TunnelGrades.Share).Within(1e-4f));
            Assert.That(Fit(400f, RampSlope.Normal, Path, Road(200f, 6f)).Grade, Is.EqualTo(0.08f * TunnelGrades.Share).Within(1e-4f));
            Assert.That(Fit(400f, RampSlope.Steep, Path, Road(200f, 6f)).Grade, Is.EqualTo(0.08f * TunnelGrades.Share).Within(1e-4f), "4 m down is 42 m at 9.5 %");
            Assert.That(Fit(400f, RampSlope.Steep, Path, Road(200f, 7.5f)).Grade, Is.EqualTo(0.10f * TunnelGrades.Share).Within(1e-4f));
        }

        [Test]
        public void WhereItDoesNotFitItSaysHowMuchRoomTheRampsNeed()
        {
            PathUnderpass.Result r = Fit(80f, RampSlope.Auto, Path, Road(40f, 6f));
            Assert.That((r.Needed, r.Fits), Is.EqualTo((true, false)));
            Assert.That(r.Before, Is.EqualTo(5f + 4f / (0.08f * TunnelGrades.Share)).Within(0.1f));
            Assert.That(r.After, Is.EqualTo(r.Before).Within(0.1f));
            Assert.That(Fit(2f * r.Before + 1f, RampSlope.Auto, Path, Road(r.Before + 0.5f, 6f)).Fits, Is.True, "with that much room it fits");
            Assert.That(Fit(200f, RampSlope.Auto, Path, Road(100f, 11f)).Needed, Is.False, "already under it");
            Assert.That(Fit(200f, RampSlope.Auto, Path).Needed, Is.False, "nothing in the way");
        }

        [Test]
        public void ARailwayDipsWithTheLongRampsItNeeds()
        {
            // A main line, 1.25 % and 2.5 % for a short ramp: 7.5 m down.
            GradeLimits line = TunnelGrades.For(TunnelUse.MainLine, 0.0125f, new TunnelRules());
            Assert.That(Fit(3_000f, RampSlope.Auto, line, Road(1_500f, 2.5f, 12f)).Grade, Is.LessThan(0.0125f));
            Assert.That(Fit(800f, RampSlope.Auto, line, Road(400f, 2.5f, 12f)).Grade, Is.InRange(0.0125f, 0.025f));
            Assert.That(Fit(400f, RampSlope.Auto, line, Road(200f, 2.5f, 12f)).Fits, Is.False);
        }

        [Test]
        public void NightClosingRunsOverMidnight()
        {
            Assert.That(NightClosing.TryParse("22:30", out int from) && NightClosing.TryParse("6", out int to) && from == 1350 && to == 360, Is.True);
            Assert.That(NightClosing.IsShut(1350, 360, 1349), Is.False);
            Assert.That(NightClosing.IsShut(1350, 360, 1350), Is.True);
            Assert.That(NightClosing.IsShut(1350, 360, 0), Is.True);
            Assert.That(NightClosing.IsShut(1350, 360, 360), Is.False);
            Assert.That(NightClosing.IsShut(60, 300, 200), Is.True);
            Assert.That(NightClosing.IsShut(60, 60, 60), Is.False);
            Assert.That(NightClosing.TryParse("24:00", out _) || NightClosing.TryParse("-1", out _) || NightClosing.TryParse("5:60", out _), Is.False);
        }

        [Test]
        public void AnUnderpassIsShallowCheapAndLit()
        {
            // 40 m of box 4 m wide a hand under a street, in soil.
            var route = new List<System.Numerics.Vector3>();
            float depth = TunnelDesigner.TunnelFrom(TunnelLineProfiles.PathCover, (shape, ground) => TunnelLineProfiles.Path(2f, 2f, shape, 20f));
            Assert.That(depth, Is.LessThan(5f));
            for (int x = 0; x <= 20; x += 4) route.Add(new System.Numerics.Vector3(x, -depth - 0.1f, 0f));
            TunnelDesign d = TunnelDesigner.Design(route, (shape, ground) => TunnelLineProfiles.Path(2f, 2f, shape, 20f), null, rail: false, twoWayBore: true,
                hardShoulder: false, new StandInGround(), (x, z) => 0f, (x, z) => float.NaN, use: TunnelUse.FootCycle);
            Assert.That(d.Problem, Is.Null);
            Assert.That(d.Method, Is.EqualTo(DigMethod.CutAndCover));
            Assert.That(d.Equipment.LitInside, Is.True);
            Assert.That(d.Equipment.JetFanPairs + d.Equipment.ExitShafts + d.Equipment.LayBys, Is.Zero);
            TestContext.WriteLine($"depth {depth}, cost {d.CostCents / 100} (equipment {d.Equipment.CostCents / 100}), days {d.Days}");
            Assert.That(d.CostCents, Is.LessThan(300_000_000), "under three million euros");
        }

        [Test]
        public void TwoStreetsFarApartGetADipEach()
        {
            List<(float s, float height)> bends = Bends(500f, 10f, 10f, Road(120f, 6f), Road(380f, 6f));
            Assert.That(bends.Count, Is.EqualTo(8));
            KeepsRules(bends, 500f, 10f, 10f);
            Assert.That(TunnelDive.HeightAt(bends, 250f, 10f, 10f, 500f), Is.EqualTo(10f).Within(0.01f));
        }
    }
}
