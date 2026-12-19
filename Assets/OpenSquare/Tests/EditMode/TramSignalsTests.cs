using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Tram signals (#1259): the heads of each regional style, the ruleset's choice of style, the tram
    /// stage on call and its detection, single-track blocks and the points at tram switches. Unity-free.
    /// </summary>
    public class TramSignalsTests
    {
        const int Second = SimConstants.TicksPerSecond;
        const int Amber = 3 * Second;
        const int AllRed = 2 * Second;

        [TearDown]
        public void Reset() => TramSignalRules.Reset();

        // ---------------------------------------------------------------- heads by region

        [Test]
        public void EuropeanBarsStopGoTurnAndWarn()
        {
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Bars, SignalPhase.AllRed, TramDirections.None), Is.EqualTo(TramLamps.BarHorizontal));
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Bars, SignalPhase.Green, TramDirections.None), Is.EqualTo(TramLamps.BarHorizontal),
                "a green for others is a stop for the tram");
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Bars, SignalPhase.Green, TramDirections.Straight), Is.EqualTo(TramLamps.BarVertical));
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Bars, SignalPhase.Green, TramDirections.Left), Is.EqualTo(TramLamps.BarLeft));
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Bars, SignalPhase.Green, TramDirections.Straight | TramDirections.Right),
                Is.EqualTo(TramLamps.BarVertical | TramLamps.BarRight));
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Bars, SignalPhase.Amber, TramDirections.Straight), Is.EqualTo(TramLamps.Dot), "a stop to come");
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Bars, SignalPhase.AllRed, TramDirections.None, called: true),
                Is.EqualTo(TramLamps.BarHorizontal | TramLamps.Call), "the call lamp: the tram's call was heard");
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Bars, SignalPhase.Green, TramDirections.Straight, called: true), Is.EqualTo(TramLamps.BarVertical));
        }

        [Test]
        public void NorthAmericaFlashesTheUprightBarBeforeAStop()
        {
            Assert.That(TramSignals.LampsOf(TramSignalStyle.BarsNorthAmerica, SignalPhase.Amber, TramDirections.Straight),
                Is.EqualTo(TramLamps.BarVertical | TramLamps.Flashing));
            Assert.That(TramSignals.LampsOf(TramSignalStyle.BarsNorthAmerica, SignalPhase.AllRed, TramDirections.None, called: true),
                Is.EqualTo(TramLamps.BarHorizontal), "no call lamp");
        }

        [Test]
        public void JapanLightsYellowArrowsOnlyForGo()
        {
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Arrows, SignalPhase.AllRed, TramDirections.None), Is.EqualTo(TramLamps.None),
                "dark: the car signal's red stands");
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Arrows, SignalPhase.Green, TramDirections.Left | TramDirections.Straight),
                Is.EqualTo(TramLamps.ArrowLeft | TramLamps.ArrowStraight));
            Assert.That(TramSignals.ColourOf(TramLamps.ArrowStraight), Is.EqualTo(TramLampColour.Yellow));
            Assert.That(TramSignals.ColourOf(TramLamps.BarVertical), Is.EqualTo(TramLampColour.White));
            Assert.That(TramSignals.ReplacesCarHead(TramSignalStyle.Arrows), Is.False, "the arrows hang beside the car head");
        }

        [Test]
        public void FourLightsGoWithTheBottomLightAndATopOne()
        {
            Assert.That(TramSignals.LampsOf(TramSignalStyle.FourLights, SignalPhase.AllRed, TramDirections.None),
                Is.EqualTo(TramLamps.TopLeft | TramLamps.TopMiddle | TramLamps.TopRight));
            Assert.That(TramSignals.LampsOf(TramSignalStyle.FourLights, SignalPhase.Green, TramDirections.Right), Is.EqualTo(TramLamps.Bottom | TramLamps.TopRight));
            Assert.That(TramSignals.LampsOf(TramSignalStyle.FourLights, SignalPhase.Amber, TramDirections.Right),
                Is.EqualTo(TramLamps.TopLeft | TramLamps.TopMiddle | TramLamps.TopRight), "no warning aspect: stop");
        }

        [Test]
        public void ATIsRedYellowOrWhiteForEveryWay()
        {
            Assert.That(TramSignals.LampsOf(TramSignalStyle.TLights, SignalPhase.AllRed, TramDirections.None, called: true), Is.EqualTo(TramLamps.TeeRed), "no call lamp");
            Assert.That(TramSignals.LampsOf(TramSignalStyle.TLights, SignalPhase.Green, TramDirections.None), Is.EqualTo(TramLamps.TeeRed), "a green for others");
            Assert.That(TramSignals.LampsOf(TramSignalStyle.TLights, SignalPhase.Amber, TramDirections.Left), Is.EqualTo(TramLamps.TeeYellow));
            Assert.That(TramSignals.LampsOf(TramSignalStyle.TLights, SignalPhase.Green, TramDirections.Left), Is.EqualTo(TramLamps.TeeWhite));
            Assert.That(TramSignals.LampsOf(TramSignalStyle.TLights, SignalPhase.Green, TramDirections.Straight | TramDirections.Right), Is.EqualTo(TramLamps.TeeWhite));
            Assert.That(TramSignals.ColourOf(TramLamps.TeeRed), Is.EqualTo(TramLampColour.Red));
            Assert.That(TramSignals.ColourOf(TramLamps.TeeYellow), Is.EqualTo(TramLampColour.Yellow));
            Assert.That(TramSignals.ColourOf(TramLamps.TeeWhite), Is.EqualTo(TramLampColour.White));

            foreach (TramLamps lamp in new[] { TramLamps.TeeRed, TramLamps.TeeYellow, TramLamps.TeeWhite })
            {
                TramLampShape upright = TramSignals.ShapeOf(TramSignalStyle.TLights, lamp);
                Assert.That(TramSignals.CrossbarOf(TramSignalStyle.TLights, lamp, out TramLampShape bar), Is.True, lamp.ToString());
                (float x, float y, float diameter) = TramSignals.LensOf(TramSignalStyle.TLights, lamp);
                float top = bar.Y + bar.Width / 2f - y, side = System.Math.Abs(bar.X - x) + bar.Length / 2f;
                Assert.That(top, Is.EqualTo(upright.Length / 2f).Within(1e-5f), $"{lamp}: the bar is the top of the T");
                Assert.That(System.Math.Sqrt(top * top + side * side), Is.LessThan(diameter / 2f), $"{lamp} within its lens");
            }

            Assert.That(TramSignals.CrossbarOf(TramSignalStyle.Bars, TramLamps.BarVertical, out _), Is.False);
        }

        [Test]
        public void CarHeadsMeanNoTramHeads()
        {
            Assert.That(TramSignals.HasTramHeads(TramSignalStyle.CarHeads), Is.False);
            Assert.That(TramSignals.LampsOf(TramSignalStyle.CarHeads, SignalPhase.Green, TramDirections.Straight), Is.EqualTo(TramLamps.None));
        }

        [Test]
        public void EveryLampOfAHeadLiesOnItsPlate()
        {
            foreach (TramSignalStyle style in new[] { TramSignalStyle.Bars, TramSignalStyle.BarsNorthAmerica, TramSignalStyle.Arrows, TramSignalStyle.FourLights, TramSignalStyle.TLights })
            {
                (float width, float height) = TramSignals.PlateOf(style);
                TramLamps all = TramSignals.LampsOfHead(style);
                Assert.That(all, Is.Not.EqualTo(TramLamps.None), style.ToString());
                for (int bit = 0; bit < TramSignals.LampBits; bit++)
                {
                    var lamp = (TramLamps)(1 << bit);
                    if ((all & lamp) == 0) continue;
                    TramLampShape shape = TramSignals.ShapeOf(style, lamp);
                    Assert.That(shape.Length, Is.GreaterThan(0f), $"{style} {lamp}");
                    Assert.That(System.Math.Abs(shape.X) + shape.Length / 2f, Is.LessThanOrEqualTo(width / 2f), $"{style} {lamp} across");
                    Assert.That(System.Math.Abs(shape.Y) + shape.Length / 2f, Is.LessThanOrEqualTo(height / 2f), $"{style} {lamp} up");
                    AssertInItsLens(shape, TramSignals.LensOf(style, lamp), $"{style} {lamp}");
                }

                // Whatever the rules light is a lamp the head has.
                foreach (SignalPhase phase in new[] { SignalPhase.Green, SignalPhase.Amber, SignalPhase.AllRed })
                {
                    TramLamps lit = TramSignals.LampsOf(style, phase, TramDirections.Straight | TramDirections.Left | TramDirections.Right, true) & ~TramLamps.Flashing;
                    Assert.That(lit & ~all, Is.EqualTo(TramLamps.None), $"{style} {phase}");
                }

                Assert.That(TramSignals.ModelOf(style), Does.StartWith("tram-signal-"));
            }

            foreach (TramLamps bar in new[] { TramLamps.BarHorizontal, TramLamps.BarVertical, TramLamps.BarLeft, TramLamps.BarRight })
            {
                AssertInItsLens(TramSignals.ShapeOf(TramSignalStyle.Bars, bar, true), TramSignals.LensOf(TramSignalStyle.Bars, bar, true), $"points {bar}");
            }

            Assert.That(TramSignals.ModelOf(TramSignalStyle.CarHeads), Is.Null);
            Assert.That(TramSignals.ModelOf(TramSignalStyle.BarsNorthAmerica), Is.EqualTo("tram-signal-bars-north-america"));
        }

        /// <summary>A lit lamp sits centred on its lens and inside its round outline (#1259 review: not beside it).</summary>
        static void AssertInItsLens(TramLampShape shape, (float x, float y, float diameter) lens, string what)
        {
            Assert.That(lens.diameter, Is.GreaterThan(0f), what + " has a lens");
            Assert.That(shape.X, Is.EqualTo(lens.x).Within(1e-5f), what + " centred across");
            Assert.That(shape.Y, Is.EqualTo(lens.y).Within(1e-5f), what + " centred up");
            float reach = shape.Round ? shape.Length / 2f : (float)System.Math.Sqrt(shape.Length * shape.Length + shape.Width * shape.Width) / 2f;
            Assert.That(reach, Is.LessThan(lens.diameter / 2f), what + " within its lens");
        }

        // ---------------------------------------------------------------- the ruleset's choice

        [Test]
        public void WithNoRulesetTheBuiltInRegionsChoose()
        {
            TramSignalRules.Reset();
            Assert.That(TramSignalRules.StyleFor("PT"), Is.EqualTo(TramSignalStyle.Bars));
            Assert.That(TramSignalRules.StyleFor("jp"), Is.EqualTo(TramSignalStyle.Arrows));
            Assert.That(TramSignalRules.StyleFor("US"), Is.EqualTo(TramSignalStyle.BarsNorthAmerica));
            Assert.That(TramSignalRules.StyleFor("RU"), Is.EqualTo(TramSignalStyle.FourLights));
            Assert.That(TramSignalRules.StyleFor("AU"), Is.EqualTo(TramSignalStyle.TLights));
            Assert.That(TramSignalRules.StyleFor("NZ"), Is.EqualTo(TramSignalStyle.TLights));
            Assert.That(TramSignalRules.StyleFor(""), Is.EqualTo(TramSignalStyle.Bars), "a map of no known country");
        }

        [Test]
        public void TheRulesetsRegionsAndCountryChoose()
        {
            TramSignalRules.Set(TramSignalStyle.Bars, new Dictionary<string, TramSignalStyle> { ["jp"] = TramSignalStyle.Arrows }, null);
            Assert.That(TramSignalRules.StyleFor("JP"), Is.EqualTo(TramSignalStyle.Arrows));
            Assert.That(TramSignalRules.StyleFor("US"), Is.EqualTo(TramSignalStyle.Bars), "the ruleset's default, not the built-in region");

            TramSignalRules.Set(null, new Dictionary<string, TramSignalStyle> { ["JP"] = TramSignalStyle.Arrows }, "JP");
            Assert.That(TramSignalRules.StyleFor("PT"), Is.EqualTo(TramSignalStyle.Arrows), "the ruleset's country before the map's");

            TramSignalRules.Set(TramSignalStyle.CarHeads, null, null);
            Assert.That(TramSignalRules.StyleFor("JP"), Is.EqualTo(TramSignalStyle.CarHeads), "one style for every country");
        }

        [Test]
        public void StyleNamesRoundTrip()
        {
            foreach (string name in TramSignalRules.Names())
            {
                Assert.That(TramSignalRules.TryParse(name, out TramSignalStyle style), Is.True, name);
                Assert.That(TramSignalRules.NameOf(style), Is.EqualTo(name));
            }

            Assert.That(TramSignalRules.TryParse("Four lights", out TramSignalStyle four) && four == TramSignalStyle.FourLights);
            Assert.That(TramSignalRules.TryParse("semaphore", out _), Is.False);
        }

        // ---------------------------------------------------------------- the tram stage

        /// <summary>Conflict masks from pairs of movements that conflict.</summary>
        static ulong[] Conflicts(int count, params (int a, int b)[] pairs)
        {
            var masks = new ulong[count];
            foreach ((int a, int b) in pairs)
            {
                masks[a] |= 1ul << b;
                masks[b] |= 1ul << a;
            }

            return masks;
        }

        [Test]
        public void WithoutTramsTheStagesAreTheGreedyOnes()
        {
            // 0 and 1 north–south, 2 and 3 east–west; each crosses the other pair.
            ulong[] conflicts = Conflicts(4, (0, 2), (0, 3), (1, 2), (1, 3));
            List<(ulong mask, bool onCall)> stages = TramSignals.PlanStages(4, conflicts, new bool[4]);
            Assert.That(stages, Is.EqualTo(new List<(ulong, bool)> { (0b0011, false), (0b1100, false) }));
        }

        [Test]
        public void ATramGoesWithTheTrafficBesideIt()
        {
            // Movement 4 is a tram straight on north–south: it crosses only the east–west pair.
            ulong[] conflicts = Conflicts(5, (0, 2), (0, 3), (1, 2), (1, 3), (4, 2), (4, 3));
            List<(ulong mask, bool onCall)> stages = TramSignals.PlanStages(5, conflicts, new[] { false, false, false, false, true });
            Assert.That(stages.Count, Is.EqualTo(2), "no tram stage");
            Assert.That(stages[0].mask & (1ul << 4), Is.Not.EqualTo(0ul), "the tram goes with the north–south stage");
        }

        [Test]
        public void ATramThatCrossesEveryoneGetsAStageOnCall()
        {
            // Movement 4 is a tram turning across one movement of each pair (0 and 2).
            ulong[] conflicts = Conflicts(5, (0, 2), (0, 3), (1, 2), (1, 3), (4, 0), (4, 2));
            List<(ulong mask, bool onCall)> stages = TramSignals.PlanStages(5, conflicts, new[] { false, false, false, false, true });
            Assert.That(stages.Count, Is.EqualTo(3));
            Assert.That(stages[0].onCall || stages[1].onCall, Is.False, "the cars' stages run every cycle");
            Assert.That(stages[2].onCall, Is.True, "the tram's runs only when a tram calls");
            Assert.That(stages[2].mask & (1ul << 4), Is.Not.EqualTo(0ul));
            Assert.That(stages[2].mask & (1ul << 1), Is.Not.EqualTo(0ul), "and takes whatever does not cross the tram");
            Assert.That((stages[0].mask | stages[1].mask) & (1ul << 4), Is.EqualTo(0ul));
        }

        [Test]
        public void OnlyTramsMeansTheirStagesAreTheCycle()
        {
            ulong[] conflicts = Conflicts(2, (0, 1));
            List<(ulong mask, bool onCall)> stages = TramSignals.PlanStages(2, conflicts, new[] { true, true });
            Assert.That(stages.Count, Is.EqualTo(2));
            Assert.That(stages[0].onCall || stages[1].onCall, Is.False);
        }

        [Test]
        public void ATramStageLetsOnlyTramsAndPeopleGo()
        {
            bool[] tram = { false, true, false };
            bool[] crossing = { false, false, true };
            Assert.That(TramSignals.IsTramStage(0b110, 0, 3, tram, crossing), Is.True);
            Assert.That(TramSignals.IsTramStage(0b010, 0b001, 3, tram, crossing), Is.False, "a car may go too");
            Assert.That(TramSignals.IsTramStage(0b100, 0, 3, tram, crossing), Is.False, "people only");
        }

        [Test]
        public void WithoutPriorityATramCallsItsStageInItsTurn()
        {
            int lead = 8 * Second;
            Assert.That(TramSignals.ShouldCallInTurn(SignalPhase.Green, 10 * Second, 0, AllRed, lead), Is.False, "no green is cut short");
            Assert.That(TramSignals.ShouldCallInTurn(SignalPhase.Amber, Amber, 0, AllRed, lead), Is.True, "between two stages");
            Assert.That(TramSignals.ShouldCallInTurn(SignalPhase.Amber, Amber, 60 * Second, AllRed, lead), Is.False, "still far off");
            Assert.That(TramSignals.ShouldCallInTurn(SignalPhase.AllRed, AllRed, 5 * Second, AllRed, lead), Is.True);
        }

        /// <summary>Two stages for the cars and a tram stage on call.</summary>
        static SignalTiming WithTramStage(SignalMode mode)
        {
            SignalTiming t = SignalTiming.Of(mode, 3, Amber, AllRed);
            for (int i = 0; i < 3; i++)
            {
                t.Green[i] = 20 * Second;
                t.Min[i] = 7 * Second;
                t.Max[i] = 40 * Second;
                t.Lanes[i] = 1;
            }

            t.OnCall[2] = true;
            return t;
        }

        static int StageAfter(SignalControl c, SignalTiming timing, int[] demand, ulong ticks)
        {
            for (ulong t = 0; t < ticks; t++) c.Step(1, t, timing, demand);
            Assert.That(c.TryState(1, ticks - 1, out int stage, out _, out _), Is.True);
            return stage;
        }

        [Test]
        public void ActuatedSignalsRunTheTramStageOnlyWhenATramIsDetected()
        {
            SignalTiming timing = WithTramStage(SignalMode.Actuated);
            Assert.That(timing.HasOnCall && timing.IsOnCall(2) && !timing.IsOnCall(0));

            var cars = new SignalControl();
            cars.Start(1, 0, timing, 1, SignalPhase.AllRed, 1);
            Assert.That(StageAfter(cars, timing, new[] { 3, 0, 0 }, 2), Is.EqualTo(0), "after stage 1 the cars' stage 0, not the tram's");

            var tram = new SignalControl();
            tram.Start(1, 0, timing, 1, SignalPhase.AllRed, 1);
            Assert.That(StageAfter(tram, timing, new[] { 3, 0, 1 }, 2), Is.EqualTo(2), "a tram on the detectors brings its stage in");
        }

        [Test]
        public void AdaptiveSignalsSkipTheTramStageNobodyCalls()
        {
            SignalTiming timing = WithTramStage(SignalMode.Adaptive);
            var none = new SignalControl();
            none.Start(1, 0, timing, 1, SignalPhase.AllRed, 1);
            Assert.That(StageAfter(none, timing, new[] { 0, 0, 0 }, 2), Is.EqualTo(0));

            var called = new SignalControl();
            called.Start(1, 0, timing, 1, SignalPhase.AllRed, 1);
            Assert.That(StageAfter(called, timing, new[] { 0, 0, 1 }, 2), Is.EqualTo(2));

            var noDetectors = new SignalControl();
            noDetectors.Start(1, 0, timing, 1, SignalPhase.AllRed, 1);
            Assert.That(StageAfter(noDetectors, timing, null, 2), Is.EqualTo(0));
        }

        [Test]
        public void TramsAreDetectedFurtherUpTheTrack()
        {
            Assert.That(TramSignals.DetectorMetres, Is.GreaterThanOrEqualTo(100f));
            Assert.That(TramSignals.DetectorMetres, Is.LessThanOrEqualTo(200f));
        }

        // ---------------------------------------------------------------- single-track blocks

        [Test]
        public void ASingleTrackBlockLetsOneTramInAtATime()
        {
            var blocks = new SingleTrackBlocks();
            blocks.Define(7);
            Assert.That(blocks.Request(7, tram: 10, end: 0, tick: 0), Is.True);
            Assert.That(blocks.ShowsProceed(7, 0), Is.True);
            Assert.That(blocks.Request(7, tram: 11, end: 1, tick: 1), Is.False, "the other end waits");
            Assert.That(blocks.IsCalled(7, 1), Is.True);
            Assert.That(blocks.LampsAt(7, 1, TramSignalStyle.Bars), Is.EqualTo(TramLamps.BarHorizontal | TramLamps.Call));
            Assert.That(blocks.Request(7, tram: 12, end: 0, tick: 2), Is.False, "and so does a tram behind the first");

            blocks.Passed(7, 10);
            Assert.That(blocks.ShowsProceed(7, 0), Is.False, "stop again behind it");
            blocks.Leave(7, 10);
            Assert.That(blocks.Request(7, tram: 12, end: 0, tick: 3), Is.False, "first come, first served: the other end's tram waited longer");
            Assert.That(blocks.Request(7, tram: 11, end: 1, tick: 3), Is.True);
            Assert.That(blocks.Occupants(7), Is.EqualTo(1));
            Assert.That(blocks.Admitted, Is.EqualTo(2));
        }

        [Test]
        public void AConvoyFollowsUntilSomeoneWaitsTheOtherWay()
        {
            var blocks = new SingleTrackBlocks();
            blocks.Define(1, ends: 2, convoy: true);
            Assert.That(blocks.Request(1, 1, 0, 0), Is.True);
            Assert.That(blocks.Request(1, 2, 0, 1), Is.True, "the second from the same end follows");
            Assert.That(blocks.Request(1, 3, 1, 2), Is.False);
            Assert.That(blocks.Request(1, 4, 0, 3), Is.False, "someone waits the other way: the convoy stops growing");
            blocks.Leave(1, 1);
            blocks.Leave(1, 2);
            Assert.That(blocks.Request(1, 4, 0, 4), Is.False);
            Assert.That(blocks.Request(1, 3, 1, 4), Is.True);
        }

        [Test]
        public void AWaitingTramThatStopsCallingIsDropped()
        {
            var blocks = new SingleTrackBlocks();
            blocks.Define(1);
            Assert.That(blocks.Request(1, 1, 0, 0), Is.True);
            Assert.That(blocks.Request(1, 2, 1, 0), Is.False);
            blocks.Leave(1, 1);
            ulong later = (ulong)SingleTrackBlocks.StaleTicks + 5;
            Assert.That(blocks.Request(1, 3, 0, later), Is.True, "tram 2 went elsewhere");
            Assert.That(blocks.Request(5, 9, 0, 0), Is.True, "a block not defined lets every tram go");
        }

        [Test]
        public void ForgetTakesATramOutOfEveryBlock()
        {
            var blocks = new SingleTrackBlocks();
            blocks.Define(1);
            blocks.Request(1, 1, 0, 0);
            blocks.Request(1, 2, 1, 0);
            blocks.Forget(1);
            Assert.That(blocks.Occupants(1), Is.EqualTo(0));
            Assert.That(blocks.Request(1, 2, 1, 1), Is.True);
        }

        [Test]
        public void ABlockKeyedBySectionTakesTramsByTheNodeTheyEnterAt()
        {
            // A single-track section (id 42) whose ends are road nodes 7 and 19, as TramSingleTrack.Section gives them.
            var blocks = new SingleTrackBlocks();
            blocks.Define(42, new[] { 7, 19 });
            Assert.That(blocks.EndAt(42, 19), Is.EqualTo(1));
            Assert.That(blocks.EndAt(42, 3), Is.EqualTo(-1));
            Assert.That(blocks.RequestAt(42, tram: 1, node: 7, tick: 0), Is.True);
            Assert.That(blocks.RequestAt(42, tram: 2, node: 19, tick: 1), Is.False);
            Assert.That(blocks.IsCalled(42, 1), Is.True, "the signal at node 19 has its call");
            blocks.Define(42, new[] { 7, 19 });
            Assert.That(blocks.Occupants(42), Is.EqualTo(1), "defined again the same: kept");

            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) blocks.Write(w);
            stream.Position = 0;
            var loaded = new SingleTrackBlocks();
            using (var r = new BinaryReader(stream)) loaded.Read(r, SingleTrackBlocks.SaveVersion);
            Assert.That(loaded.EndAt(42, 19), Is.EqualTo(1));
        }

        [Test]
        public void SingleTrackBlocksSaveAndLoad()
        {
            var blocks = new SingleTrackBlocks();
            blocks.Define(3, 2, convoy: true);
            blocks.Define(4);
            blocks.Request(3, 1, 0, 0);
            blocks.Passed(3, 1);
            blocks.Request(4, 2, 1, 5);
            blocks.Request(4, 3, 0, 6);

            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) blocks.Write(w);
            stream.Position = 0;
            var loaded = new SingleTrackBlocks();
            using (var r = new BinaryReader(stream)) loaded.Read(r, SingleTrackBlocks.SaveVersion);

            Assert.That(loaded.Count, Is.EqualTo(2));
            Assert.That(loaded.Admitted, Is.EqualTo(blocks.Admitted));
            Assert.That(loaded.Occupants(3), Is.EqualTo(1));
            Assert.That(loaded.ShowsProceed(3, 0), Is.False, "passed");
            Assert.That(loaded.Waiting(4), Is.EqualTo(1));
            Assert.That(loaded.Request(4, 3, 0, 7), Is.False, "still behind tram 2");
        }

        // ---------------------------------------------------------------- points

        [Test]
        public void PointsMoveForATramsRouteAndLock()
        {
            var points = new TramPoints();
            Assert.That(points.Request(20, branch: 1, PointsLie.Straight, tram: 5, tick: 0), Is.True, "laid its way at the start");
            Assert.That(points.Indication(20, 0), Is.EqualTo((PointsLie.Straight, true)));
            Assert.That(points.LampsAt(20, 0), Is.EqualTo(TramLamps.BarVertical));

            Assert.That(points.Request(20, branch: 2, PointsLie.Left, tram: 6, tick: 1), Is.False, "held for tram 5");
            ulong free = 2 + (ulong)TramPoints.StaleTicks;
            Assert.That(points.Request(20, branch: 2, PointsLie.Left, tram: 6, tick: free), Is.False, "moving");
            Assert.That(points.Indication(20, free).lie, Is.EqualTo(PointsLie.Unknown));
            Assert.That(points.Request(20, branch: 2, PointsLie.Left, tram: 6, tick: free + (ulong)TramPoints.ThrowTicks), Is.True);
            Assert.That(points.LampsAt(20, free + (ulong)TramPoints.ThrowTicks), Is.EqualTo(TramLamps.BarLeft));
            Assert.That(points.Throws, Is.EqualTo(1));

            points.Release(20, 6);
            Assert.That(points.Indication(20, free + (ulong)TramPoints.ThrowTicks), Is.EqualTo((PointsLie.Left, false)));
            Assert.That(points.LampsAt(20, free + (ulong)TramPoints.ThrowTicks), Is.EqualTo(TramLamps.BarLeft | TramLamps.Flashing), "not locked");
        }

        static PointsCall To(int tram, int branch) => new PointsCall(tram, branch, branch == 1 ? PointsLie.Straight : PointsLie.Left);

        [Test]
        public void ATramWaitsForPointsUntilTheyLieItsWayAndHaveStoppedMoving()
        {
            var points = new TramPoints();
            Assert.That(points.MayPass(20, 1, 0), Is.False, "not laid yet");
            points.Serve(20, PointsCall.None, To(5, 1), 0);
            Assert.That(points.MayPass(20, 1, 0), Is.True, "laid for the first tram at once");
            Assert.That(points.MayPass(20, 2, 0), Is.False);

            points.Serve(20, PointsCall.None, To(6, 2), 1); // tram 5 went elsewhere: no wait for its lock
            Assert.That(points.MayPass(20, 2, 1), Is.False, "moving");
            Assert.That(points.MayPass(20, 1, 1), Is.False, "nor the old way");
            PointsState half = points.At(20, 1 + (ulong)TramPoints.ThrowTicks / 2);
            Assert.That(half.Moving && !half.Locked);
            Assert.That((half.FromBranch, half.Branch, half.Lie), Is.EqualTo((1, 2, PointsLie.Left)));
            Assert.That(half.Thrown, Is.EqualTo(0.5f).Within(0.05f));

            ulong there = 1 + (ulong)TramPoints.ThrowTicks;
            points.Serve(20, PointsCall.None, To(6, 2), there);
            Assert.That(points.MayPass(20, 2, there), Is.True);
            Assert.That(points.At(20, there).Locked && !points.At(20, there).Moving);
            Assert.That(points.At(99, there).Known, Is.False, "points no tram has asked");
        }

        [Test]
        public void PointsNeverMoveUnderATramAndTheNextTramGetsThemAsItsTailClears()
        {
            var points = new TramPoints();
            points.Serve(20, PointsCall.None, To(9, 1), 0);
            ulong t = 1;
            for (; t < 10UL * Second; t++)
            {
                points.Serve(20, To(9, 1), To(3, 2), t); // tram 9 over them, tram 3 (the lower number) behind it wants the other branch
                Assert.That(points.At(20, t).Branch, Is.EqualTo(1));
                Assert.That(points.MayPass(20, 2, t), Is.False);
                Assert.That(points.MayPass(20, 1, t), Is.True, "a tram to the same branch may follow");
            }

            ulong clear = t;
            while (!points.MayPass(20, 2, t) && t < clear + 60UL * Second) points.Serve(20, PointsCall.None, To(3, 2), ++t);
            Assert.That(t - clear, Is.LessThanOrEqualTo((ulong)TramPoints.ThrowTicks + 1), "only the time the points take to move");
        }

        [Test]
        public void PointsUnderATramLieItsWayWhateverWasKnown()
        {
            var points = new TramPoints();
            points.Serve(20, To(4, 2), PointsCall.None, 7); // a save from before trams were held
            Assert.That(points.MayPass(20, 2, 7), Is.True);
            points.Serve(20, PointsCall.None, PointsCall.None, 8);
            Assert.That(points.At(20, 8).Locked, Is.False, "let go, as they lie");
            Assert.That(points.At(20, 8).Branch, Is.EqualTo(2));
        }

        [Test]
        public void PointsComeThroughASaveStillMoving()
        {
            var points = new TramPoints();
            points.Serve(20, PointsCall.None, To(5, 1), 0);
            points.Serve(20, PointsCall.None, To(6, 2), 1);
            points.Serve(31, PointsCall.None, To(7, 1), 1);

            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) points.Write(w);
            stream.Position = 0;
            var loaded = new TramPoints();
            using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true)) loaded.Read(r, TramPoints.SaveVersion, (at, branch) => at != 31);

            Assert.That(stream.Position, Is.EqualTo(stream.Length));
            Assert.That(loaded.Count, Is.EqualTo(1), "points no longer there are left out");
            Assert.That(loaded.Throws, Is.EqualTo(1));
            ulong there = 1 + (ulong)TramPoints.ThrowTicks;
            for (ulong t = 2; t <= there; t++)
            {
                points.Serve(20, PointsCall.None, To(6, 2), t);
                loaded.Serve(20, PointsCall.None, To(6, 2), t);
                Assert.That(loaded.MayPass(20, 2, t), Is.EqualTo(points.MayPass(20, 2, t)), $"tick {t}");
                Assert.That(loaded.At(20, t).Thrown, Is.EqualTo(points.At(20, t).Thrown));
            }

            Assert.That(loaded.MayPass(20, 2, there), Is.True);
        }

        // ---------------------------------------------------------------- the call lamp (#1294)

        [Test]
        public void TheCallLampLightsWhileACalledTramWaitsForItsStage()
        {
            Assert.That(TramSignals.IsCalled(true, TramSignals.DetectorMetres + 1f), Is.False, "not on the detectors yet");
            Assert.That(TramSignals.IsCalled(true, 60f), Is.True);
            Assert.That(TramSignals.IsCalled(false, 10f), Is.False, "its trip ends before the junction");

            Assert.That(TramSignals.LampsOf(TramSignalStyle.Bars, SignalPhase.Green, TramDirections.None, true), Is.EqualTo(TramLamps.BarHorizontal | TramLamps.Call));
            Assert.That(TramSignals.LampsOf(TramSignalStyle.Bars, SignalPhase.Green, TramDirections.Straight, true), Is.EqualTo(TramLamps.BarVertical), "out once its stage shows");
            foreach (TramSignalStyle style in new[] { TramSignalStyle.BarsNorthAmerica, TramSignalStyle.Arrows, TramSignalStyle.FourLights, TramSignalStyle.CarHeads, TramSignalStyle.TLights })
            {
                Assert.That(TramSignals.LampsOf(style, SignalPhase.AllRed, TramDirections.None, true) & TramLamps.Call, Is.EqualTo(TramLamps.None), $"{style} has no call lamp");
            }
        }

        [Test]
        public void BranchesAreToldStraightLeftOrRight()
        {
            // Heading north (+z); +x is east, so a branch bending west goes left.
            PointsLie[] lies = TramPoints.LiesOf(0, 1, new List<(double x, double z)> { (0.05, 1), (-0.7, 0.7) });
            Assert.That(lies, Is.EqualTo(new[] { PointsLie.Straight, PointsLie.Left }));

            PointsLie[] fork = TramPoints.LiesOf(0, 1, new List<(double x, double z)> { (0.5, 0.86), (-0.5, 0.86) });
            Assert.That(fork, Is.EqualTo(new[] { PointsLie.Right, PointsLie.Left }), "a symmetric fork has no straight road");

            PointsLie[] sameSide = TramPoints.LiesOf(0, 1, new List<(double x, double z)> { (0.3, 0.95), (0.9, 0.4) });
            Assert.That(sameSide, Is.EqualTo(new[] { PointsLie.Straight, PointsLie.Right }), "both bend right: the gentler is the straight road");
        }
    }
}
