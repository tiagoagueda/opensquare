using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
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
        public void OnlyARampToATunnelMayBeSteeperThanTheLineAndItsLengthCountsOnce()
        {
            // A commuter line: 2.5 % at any length, 4 % for up to 1,000 m of ramp.
            GradeLimits line = For(TunnelUse.MainLine, 0.025f);
            Vector3 At(float s, float y) => new Vector3(s, y, 0f);
            bool Ok(Vector3[] route, bool[] tunnel, int first = 0, int last = 100) => TunnelGrades.OnlyShortRampsSteeper(line, route, tunnel, first, last);
            var down = new[] { At(0, 0), At(200, 0), At(500, -12), At(700, -12) };
            Assert.That(Ok(down, new[] { false, false, true, true }), Is.True, "down into a tunnel");
            Assert.That(Ok(down, new bool[4]), Is.False, "the same in the open");
            Assert.That(Ok(new[] { At(0, 0), At(300, 7.5f) }, new bool[2]), Is.True, "within the line's own limit nothing is asked");
            Assert.That(Ok(new[] { At(0, 0), At(300, -15) }, new[] { false, true }), Is.False, "5 %");
            Assert.That(Ok(new[] { At(0, 0), At(1100, -44) }, new[] { false, true }), Is.False, "too long");

            // Over a hill in the open, then down into a tunnel: two ramps, and the first leads to none.
            Assert.That(Ok(new[] { At(0, 0), At(300, 12), At(900, -12) }, new[] { false, false, true }), Is.False);

            // Drawn on from a ramp that stands: 600 m and 600 m are 1,200 m of it.
            var on = new[] { At(0, 0), At(600, -24), At(1200, -48) };
            Assert.That(Ok(on, new[] { false, true, true }, 1, 2), Is.False);
            Assert.That(Ok(new[] { At(0, 0), At(600, -24), At(900, -36) }, new[] { false, true, true }, 1, 2), Is.True);
            Assert.That(Ok(new[] { At(0, 0), At(1100, -44), At(1300, -44) }, new[] { false, true, true }, 1, 2), Is.True, "what stands is not judged");
            Assert.That(Ok(new[] { At(0, 0), At(300, -12), At(400, -16) }, new[] { false, false, true }, 0, 1), Is.True, "drawn down to a tunnel that stands");
        }

        [Test]
        public void ATunnelIsNotBuiltOnAlongARampSteeperThanItMayHave()
        {
            // 5 %, and 7 % for 300 m: a level tunnel of 200 m, then the road before its mouth.
            var road = new GradeLimits(0.05f, 0.07f, 300f);
            Vector3 At(float x, float y) => new Vector3(x, y, 0f);
            string Problem(in GradeLimits limits, bool street, params Vector3[] ramp)
            {
                var line = new List<Vector3> { At(0, 0), At(200, 0) };
                line.AddRange(ramp);
                return TunnelSafety.BuiltOnProblem(limits, line, 1, street);
            }

            Assert.That(Problem(road, true, At(220, 1)), Is.Null, "5 %");
            Assert.That(Problem(road, true, At(220, 1.4f)), Is.Null, "7 %, and short");
            Assert.That(Problem(road, true, At(220, 1.8f)), Is.EqualTo(TunnelSafety.TooSteepRoad), "9 %");
            Assert.That(Problem(road, false, At(220, 1.8f)), Is.EqualTo(TunnelSafety.TooSteep));
            Assert.That(Problem(GradeLimits.None, true, At(220, 10)), Is.Null);
            Assert.That(Problem(default, true, At(220, 10)), Is.Null, "a line whose rules give its tunnels no limit");

            // 290 m of ramp stand in the tunnel: 20 m more make it too long; what stands steeper on its own does not count.
            Assert.That(TunnelSafety.BuiltOnProblem(road, new[] { At(0, 0), At(290, 17.4f), At(310, 18.6f) }, 1, true), Is.EqualTo(TunnelSafety.TooLongRamp));
            Assert.That(TunnelSafety.BuiltOnProblem(road, new[] { At(0, 0), At(290, 40), At(310, 40) }, 1, true), Is.Null);
        }

        [Test]
        public void WithoutAShortLimitOfItsOwnAMetroOnTyresHasNoneEither()
        {
            var strict = new TunnelRules();
            strict.For(TunnelUse.Metro).MaxGrade = 0.03f;
            strict.For(TunnelUse.Metro).ShortMaxGrade = 0f;
            Check(TunnelGrades.For(TunnelUse.Metro, 0.04f, strict, true), 0.03f, 0.03f, 0f);
        }

        [Test]
        public void ADiveUnderWaterIsAsGentleAsThereIsRoomFor()
        {
            GradeLimits road = For(TunnelUse.Road, 0.12f);
            // A river 400 m wide in the middle, its bed 10 m under the banks: the road goes 18.5 m down.
            float Ramp(float length, RampSlope slope, bool asMapped = false)
            {
                var samples = new List<TunnelDive.Sample>();
                for (float s = 0f; s <= length + 0.01f; s += 4f)
                {
                    bool wet = Math.Abs(s - length * 0.5f) <= 200f;
                    samples.Add(new TunnelDive.Sample { S = s, Road = 10f, Ground = wet ? 0f : 10f, Wet = wet, Surface = 9f });
                }

                var bends = new List<(float s, float height)>();
                return TunnelDive.Fit(samples, 10f, 10f, 7.5f, 6f, road, slope, 1f, 8f, bends, asMapped: asMapped) ? (10f - bends[0].height) / bends[0].s : 0f;
            }

            const float share = TunnelDive.GradeShare;
            Assert.That(Ramp(2400f, RampSlope.Auto), Is.EqualTo(road.Gentle * share).Within(1e-4f), "with room, gentle");
            Assert.That(Ramp(1300f, RampSlope.Auto), Is.GreaterThan(road.Gentle * share + 1e-3f).And.LessThanOrEqualTo(road.Normal * share + 1e-4f), "with less, no steeper than it needs");
            Assert.That(Ramp(1050f, RampSlope.Auto), Is.GreaterThan(road.Normal * share).And.LessThanOrEqualTo(road.Short * share + 1e-4f), "a short steep ramp only where nothing else fits");
            Assert.That(Ramp(700f, RampSlope.Auto), Is.Zero, "no room at all");
            Assert.That(Ramp(2400f, RampSlope.Normal), Is.EqualTo(road.Normal * share).Within(1e-4f));
            Assert.That(Ramp(2400f, RampSlope.Steep), Is.EqualTo(road.Short * share).Within(1e-4f));
            Assert.That(Ramp(2400f, RampSlope.Auto, asMapped: true), Is.EqualTo(road.Normal * share).Within(1e-4f), "a map's road as before");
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

        [Test]
        public void ARampToABridgeClimbsAtTheSlopeChosenAndThenRunsLevel()
        {
            GradeLimits tunnel = For(TunnelUse.Road, 0.12f), road = TunnelGrades.OnBridge(tunnel, 0.06f);
            Assert.That(road.HasShort, Is.False, "no short ramp of a bridge is steeper");
            Assert.That(road.Gentle, Is.EqualTo(tunnel.Gentle).Within(1e-5f));
            var none = new float[0];
            Assert.That(TunnelGrades.RiseBend(road, RampSlope.Normal, 800f, 8f, 20f, 9f, none, out (float s, float height) up), Is.True);
            Assert.That(up.height, Is.EqualTo(20f), "level at the top");
            Assert.That(12f / up.s, Is.EqualTo(0.06f * TunnelGrades.Share).Within(1e-4f));
            Assert.That(TunnelGrades.RiseBend(road, RampSlope.Steep, 800f, 8f, 20f, 9f, none, out (float s, float height) steep), Is.True);
            Assert.That(steep.s, Is.EqualTo(up.s).Within(1e-3f), "steep is as normal");
            Assert.That(TunnelGrades.RiseBend(road, RampSlope.Gentle, 800f, 20f, 8f, 9f, none, out (float s, float height) down), Is.True, "and down from a height");
            Assert.That(down.height, Is.EqualTo(20f));
            Assert.That(12f / (800f - down.s), Is.EqualTo(road.Gentle * TunnelGrades.Share).Within(1e-4f));
            Assert.That(TunnelGrades.RiseBend(road, RampSlope.Normal, 800f, 8f, 20f, 9f, new[] { up.s + 4f }, out (float s, float height) past), Is.True);
            Assert.That(past.s, Is.EqualTo(up.s + 13f).Within(1e-3f), "clear of a junction on the way, and gentler for it");
            Assert.That(TunnelGrades.RiseBend(road, RampSlope.Auto, 800f, 8f, 20f, 9f, none, out _), Is.False, "left to the game, as drawn");
            Assert.That(TunnelGrades.RiseBend(road, RampSlope.Gentle, 200f, 8f, 20f, 9f, none, out _), Is.False, "drawn steeper than that");
        }

        [Test]
        public void ABridgeTooLowWithGentleRampsSaysThatSteeperOnesClimbHigher()
        {
            var facts = new BuildProblemFacts { Problem = BuildProblem.Bridge, Bridge = new BridgeIssue { Kind = BridgeIssueKind.LowClearance, Over = ObstacleKind.Road, Short = 2f } };
            string plain = BuildProblemText.Sentence(facts);
            facts.RiseGentle = true;
            Assert.That(BuildProblemText.Sentence(facts), Does.StartWith(plain).And.EndWith("Steeper ramps would climb higher."));
            facts.Bridge = new BridgeIssue { Kind = BridgeIssueKind.LowClearance, Over = ObstacleKind.Support, Short = 2f };
            Assert.That(BuildProblemText.Sentence(facts), Does.Not.Contain("Steeper"), "raising it is no answer under a pier's top");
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
