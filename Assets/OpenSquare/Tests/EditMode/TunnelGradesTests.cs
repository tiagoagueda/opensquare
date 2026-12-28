using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>How steep tunnels and their ramps may be, by what runs in them (#1763).</summary>
    public class TunnelGradesTests
    {
        static readonly TunnelRules Rules = new TunnelRules();

        static GradeLimits For(TunnelUse use, float line, bool rubber = false) => TunnelGrades.For(use, line, Rules, rubber);

        static void Check(GradeLimits l, float normal, float shortRamp, float length)
        {
            Assert.That((l.Normal, l.Short, l.ShortLength), Is.EqualTo((normal, shortRamp, length)));
            Assert.That(l.Gentle, Is.GreaterThan(0f).And.LessThan(l.Normal));
        }

        [Test]
        public void EachUseHasItsOwnLimits()
        {
            Check(For(TunnelUse.Road, 0.12f), 0.05f, 0.07f, 300f);
            Check(For(TunnelUse.BusRoad, 0.12f), 0.05f, 0.08f, 150f);
            Check(For(TunnelUse.Tram, 0.12f), 0.08f, 0.10f, 300f);
            Check(For(TunnelUse.FootCycle, 0.10f), 0.08f, 0.10f, 30f);
            Check(For(TunnelUse.LightRail, 0.06f), 0.06f, 0.085f, 500f);
            Check(For(TunnelUse.Metro, 0.04f), 0.04f, 0.057f, 500f);
            Check(For(TunnelUse.MainLine, 0.025f), 0.025f, 0.04f, 1_000f);
            Check(For(TunnelUse.HighSpeed, 0.035f), 0.035f, 0.04f, 6_000f);
            Check(For(TunnelUse.Rack, 0.48f), 0.48f, 0.48f, 0f);
            Check(For(TunnelUse.Maglev, 0.10f), 0.10f, 0.10f, 0f);
            Check(For(TunnelUse.VacuumTube, 0.06f), 0.06f, 0.06f, 0f);
        }

        [Test]
        public void ARoadIsNeverSteeperThanItsClassAndARailwaysRampIsAtMostTwiceItsLine()
        {
            Check(For(TunnelUse.Road, 0.04f), 0.04f, 0.04f, 0f);          // a motorway
            Check(For(TunnelUse.Road, 0.06f), 0.05f, 0.06f, 300f);        // a slip road held to 6 %
            Check(For(TunnelUse.MainLine, 0.0125f), 0.0125f, 0.025f, 1_000f);   // freight
            Check(For(TunnelUse.LightRail, 0.13f), 0.13f, 0.13f, 0f);     // a central rail climbs more than any ramp
            Check(For(TunnelUse.Metro, 0.04f, rubber: true), 0.04f, 0.12f, 500f);
        }

        [Test]
        public void WithoutALimitNothingIsRefused()
        {
            Assert.That(default(GradeLimits).Known, Is.False);
            Assert.That(For(TunnelUse.Metro, 0f).Known, Is.False, "left to the line");
            Assert.That(TunnelGrades.Allows(GradeLimits.None, 2f, 5_000f), Is.True);
        }

        [Test]
        public void OnlyAShortRampMayBeSteep()
        {
            GradeLimits road = For(TunnelUse.Road, 0.12f);
            Assert.That(TunnelGrades.Allows(road, 0.05f, 0f), Is.True);
            Assert.That(TunnelGrades.Allows(road, 0.07f, 300f), Is.True);
            Assert.That(TunnelGrades.Allows(road, 0.07f, 320f), Is.False, "too long");
            Assert.That(TunnelGrades.Allows(road, 0.072f, 50f), Is.False, "too steep");
        }

        [Test]
        public void ASteepStretchEndsWhereItEasesOrTurnsUp()
        {
            Vector3 At(float s, float y) => new Vector3(s, y, 0f);
            var route = new List<Vector3> { At(0, 0), At(100, -7), At(200, -14), At(300, -14), At(400, -21), At(500, -14) };
            Assert.That(TunnelGrades.LongestSteeper(route, 0.05f), Is.EqualTo(200f).Within(0.01f));
            Assert.That(TunnelGrades.LongestSteeper(route, 0.07f), Is.Zero);
        }

        [Test]
        public void TheSlopesToTryGoFromGentleToSteepAndNoFurther()
        {
            foreach (TunnelUse use in (TunnelUse[])Enum.GetValues(typeof(TunnelUse)))
            {
                GradeLimits l = For(use, 0.12f);
                List<float> auto = TunnelGrades.Slopes(l, RampSlope.Auto);
                Assert.That(auto, Is.Ordered, use.ToString());
                Assert.That(auto[0], Is.EqualTo(l.Gentle * TunnelGrades.Share).Within(1e-5f), use.ToString());
                Assert.That(auto[auto.Count - 1], Is.EqualTo(l.Short * TunnelGrades.Share).Within(1e-5f), use.ToString());
                Assert.That(TunnelGrades.Slopes(l, RampSlope.Gentle), Has.Count.EqualTo(1));
                Assert.That(TunnelGrades.Slopes(l, RampSlope.Steep)[0], Is.EqualTo(l.Short * TunnelGrades.Share).Within(1e-5f));
            }
        }

        [Test]
        public void ARampOfTheSlopeChosenRunsDownFromTheGroundAndThenLevel()
        {
            GradeLimits road = For(TunnelUse.Road, 0.12f);
            Assert.That(TunnelGrades.RampBend(road, RampSlope.Normal, 800f, 20f, 8f, 8f, out (float s, float height) down), Is.True);
            Assert.That(down.height, Is.EqualTo(8f));
            Assert.That(12f / down.s, Is.EqualTo(0.05f * TunnelGrades.Share).Within(1e-4f));
            Assert.That(TunnelGrades.RampBend(road, RampSlope.Steep, 800f, 8f, 20f, 8f, out (float s, float height) up), Is.True, "and up from a depth");
            Assert.That(up.height, Is.EqualTo(8f));
            Assert.That(12f / (800f - up.s), Is.EqualTo(0.07f * TunnelGrades.Share).Within(1e-4f));
            Assert.That(TunnelGrades.RampBend(road, RampSlope.Auto, 800f, 20f, 8f, 8f, out _), Is.False, "left to the game, as drawn");
            Assert.That(TunnelGrades.RampBend(road, RampSlope.Gentle, 200f, 20f, 8f, 8f, out _), Is.False, "drawn steeper than that");
        }

        static string Problem(TunnelUse use, float grade, float steeper, GradeLimits limits = default) => TunnelSafety.Equip(new TunnelBrief
        {
            Length = 300f, Use = use, Grade = grade, SteeperLength = steeper, Limits = limits,
            Section = TunnelLineProfiles.Path(2f, 2f, TunnelShape.Box, 300f),
        }, Rules).Problem;

        [Test]
        public void ATunnelTooSteepIsRefusedWithTheReason()
        {
            Assert.That(Problem(TunnelUse.Road, 0.05f, 0f), Is.Null);
            Assert.That(Problem(TunnelUse.Road, 0.07f, 200f), Is.Null, "a short ramp");
            Assert.That(Problem(TunnelUse.Road, 0.07f, 400f), Is.EqualTo(TunnelSafety.TooLongRamp));
            Assert.That(Problem(TunnelUse.Road, 0.075f, 100f), Is.EqualTo(TunnelSafety.TooSteepRoad));
            Assert.That(Problem(TunnelUse.BusRoad, 0.08f, 140f), Is.Null);
            Assert.That(Problem(TunnelUse.BusRoad, 0.08f, 200f), Is.EqualTo(TunnelSafety.TooLongRamp));
            Assert.That(Problem(TunnelUse.Tram, 0.10f, 250f), Is.Null);
            Assert.That(Problem(TunnelUse.FootCycle, 0.12f, 20f), Is.EqualTo(TunnelSafety.TooSteep));
            Assert.That(Problem(TunnelUse.FootCycle, 0.55f, 0f, new GradeLimits(StairRules.MaxGrade)), Is.Null, "stairs are as steep inside as outside");
            Assert.That(Problem(TunnelUse.Road, 0.10f, 300f, GradeLimits.None), Is.Null, "what stands goes back as it was");
            foreach (string s in new[] { TunnelSafety.TooLongRamp, TunnelSafety.TooSteepRoad, TunnelSafety.TooSteep }) Assert.That(TunnelSafety.IsGrade(s), Is.True);
            Assert.That(TunnelSafety.IsGrade(null) || TunnelSafety.IsGrade("Too long"), Is.False);
        }

        [Test]
        public void TheReasonNamesTheLimits()
        {
            string text = BuildProblemText.Sentence(new BuildProblemFacts
            {
                Problem = BuildProblem.Tunnel, TunnelProblem = TunnelSafety.TooLongRamp, TunnelDeeper = float.NaN,
                InsideGrade = 0.05f, ShortGrade = 0.07f, ShortLength = 300f,
            });
            Assert.That(text, Does.StartWith(TunnelSafety.TooLongRamp).And.Contain("5").And.Contain("7").And.Contain("300"));
            string crossing = BuildProblemText.Sentence(new BuildProblemFacts { Problem = BuildProblem.LevelCrossing, DipBefore = 140.2f, DipAfter = 150f });
            Assert.That(crossing, Does.Contain("on the level").And.Contain("141").And.Contain("150"), "no level crossing there, and why it does not pass under");
            Assert.That(BuildProblemText.Sentence(new BuildProblemFacts { Problem = BuildProblem.LevelCrossing }), Does.EndWith("the other."));
        }

        [Test]
        public void TheChoiceOfSlopeIsKeptWithARoadAskedOfTheState()
        {
            var wish = new TunnelWish { Overhead = TunnelOverhead.Catenary, Ramps = RampSlope.Steep };
            using var stream = new MemoryStream();
            using (var o = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) wish.Write(o);
            byte[] bytes = stream.ToArray();
            Assert.That(bytes[0], Is.EqualTo(4));
            Assert.That(TunnelWish.Read(new BinaryReader(new MemoryStream(bytes))).Same(wish), Is.True);
            Assert.That(wish.Same(new TunnelWish { Overhead = TunnelOverhead.Catenary }), Is.False);

            // Asked for before the choice (layout 3): the game picks.
            var old = new byte[bytes.Length - 3];   // without what layout 4 adds: the ways to the two mouths and the ramps
            Array.Copy(bytes, old, old.Length);
            old[0] = 3;
            TunnelWish read = TunnelWish.Read(new BinaryReader(new MemoryStream(old)));
            Assert.That((read.Ramps, read.Overhead), Is.EqualTo((RampSlope.Auto, TunnelOverhead.Catenary)));
        }

        [Test]
        public void ALowCoverIsRoomEnoughForABoxDugFromAbove()
        {
            // 40 m of a 7 m box right under a street, 0.6 m of ground over it.
            TunnelSection Box(TunnelShape shape, DigClass ground) => TunnelLineProfiles.Path(3.5f, 3.5f, shape, 40f);
            float roof = TunnelDesigner.TunnelFrom(Rules.UnderpassCover, Box), full = TunnelDesigner.TunnelFrom(RoadEngineering.TunnelMinCover, Box);
            Assert.That(full - roof, Is.EqualTo(1.4f).Within(1e-3f), "1.4 m less to go down than with 2 m of ground");
            var route = new List<Vector3>();
            for (int x = 0; x <= 40; x += 4) route.Add(new Vector3(x, -roof - 0.1f, 0f));
            TunnelDesign d = TunnelDesigner.Design(route, Box, null, rail: false, twoWayBore: true, hardShoulder: false, new StandInGround(), (x, z) => 0f,
                (x, z) => float.NaN, rules: Rules, use: TunnelUse.Road, speedKmh: 50f);
            Assert.That(d.Problem, Is.Null);
            Assert.That(d.Method, Is.EqualTo(DigMethod.CutAndCover));
            Assert.That(d.CostCents, Is.GreaterThan(0));
        }
    }
}
