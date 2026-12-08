using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>The splash screen's timing (issues #830, #916): the logo's square growing into a grid of blocks.</summary>
    public class SplashPlanTests
    {
        [Test]
        public void ThePlayerShowsItButAutomatedRunsDoNot()
        {
            Assert.That(SplashPlan.ShouldShow(new[] { "OpenSquare.exe" }, false), Is.True);
            Assert.That(SplashPlan.ShouldShow(new[] { "OpenSquare.exe", "-screen-width", "1600", "-logFile", "a.log" }, false), Is.True,
                "Unity's own switches do not count");
            Assert.That(SplashPlan.ShouldShow(new[] { "OpenSquare.exe" }, true), Is.False, "batch mode");
            Assert.That(SplashPlan.ShouldShow(new[] { "OpenSquare.exe", "-osjoin", "127.0.0.1:47625" }, false), Is.False);
            Assert.That(SplashPlan.ShouldShow(new[] { "OpenSquare.exe", "-osuishot", "menu.png" }, false), Is.False);
            Assert.That(SplashPlan.ShouldShow(new[] { "OpenSquare.exe", SplashPlan.ShotSwitch, "splash.png" }, false), Is.True);
        }

        [Test]
        public void TheGridStartsFromTheLogosOneSquareAndIsFinishedBeforeTheEnd()
        {
            Assert.That(SplashPlan.Blocks, Is.EqualTo(SplashPlan.GridSide * SplashPlan.GridSide));
            Assert.That(SplashPlan.Square(0f), Is.EqualTo(0f));
            Assert.That(SplashPlan.Spread(0f), Is.EqualTo(0f));
            Assert.That(SplashPlan.Title(0f), Is.EqualTo(0f));
            Assert.That(SplashPlan.CarsIn(0f), Is.EqualTo(0f));
            int middle = SplashPlan.Blocks / 2;
            Assert.That(SplashPlan.Turn(middle), Is.EqualTo(0), "the logo's square, in the middle, comes first");

            // The one square is up, alone, before the ground grows.
            float alone = 0.65f;
            Assert.That(SplashPlan.Square(alone), Is.GreaterThan(0.9f));
            Assert.That(SplashPlan.Spread(alone), Is.LessThan(0.1f));
            Assert.That(SplashPlan.Land(middle, alone), Is.GreaterThan(0.9f));
            for (int block = 0; block < SplashPlan.Blocks; block++)
            {
                if (block != middle) Assert.That(SplashPlan.Land(block, alone), Is.EqualTo(0f), "block " + block);
            }

            float end = SplashPlan.Seconds - SplashPlan.FadeSeconds;
            Assert.That(SplashPlan.Square(end), Is.EqualTo(1f));
            Assert.That(SplashPlan.Spread(end), Is.EqualTo(1f));
            Assert.That(SplashPlan.Title(end), Is.EqualTo(1f));
            Assert.That(SplashPlan.CarsIn(end), Is.EqualTo(1f));
            for (int block = 0; block < SplashPlan.Blocks; block++)
            {
                Assert.That(SplashPlan.Roads(block, 0f), Is.EqualTo(0f), "block " + block);
                Assert.That(SplashPlan.Build(block, 0f), Is.EqualTo(0f), "block " + block);
                Assert.That(SplashPlan.Land(block, end), Is.EqualTo(1f), "block " + block);
                Assert.That(SplashPlan.Roads(block, end), Is.EqualTo(1f), "block " + block);
                Assert.That(SplashPlan.Build(block, end), Is.EqualTo(1f), "block " + block);
                for (int item = 0; item < 9; item++) Assert.That(SplashPlan.Item(1f, item, 9), Is.EqualTo(1f), "item " + item);
            }
        }

        [Test]
        public void EachBlockFillsInTurnLandThenRoadsThenBuildingsAndNothingGoesBack()
        {
            // One block a turn, but the park, which fills as one at the first.
            var turns = new HashSet<int>();
            for (int block = 0; block < SplashPlan.Blocks; block++)
            {
                if (SplashPlan.IsPark(block))
                {
                    Assert.That(SplashPlan.Turn(block), Is.EqualTo(0), "park block " + block);
                    continue;
                }

                Assert.That(turns.Add(SplashPlan.Turn(block)), Is.True, "one block a turn");
                Assert.That(SplashPlan.BlockAt(SplashPlan.Turn(block)), Is.EqualTo(block));
            }

            Assert.That(turns.Count + 1, Is.EqualTo(SplashPlan.Turns));
            Assert.That(SplashPlan.BlockAt(0), Is.EqualTo(SplashPlan.Middle));

            var before = new float[SplashPlan.Blocks, 3];
            float spread = 0f;
            for (float t = 0f; t <= SplashPlan.Seconds; t += 0.02f)
            {
                Assert.That(SplashPlan.Spread(t), Is.GreaterThanOrEqualTo(spread));
                spread = SplashPlan.Spread(t);
                for (int block = 0; block < SplashPlan.Blocks; block++)
                {
                    float land = SplashPlan.Land(block, t), roads = SplashPlan.Roads(block, t), build = SplashPlan.Build(block, t);
                    if (roads > 0f)
                    {
                        Assert.That(land, Is.GreaterThan(0.9f), $"block {block} at {t}: land before its streets");
                        Assert.That(spread, Is.GreaterThan(0.95f), $"block {block} at {t}: on ground that is there");
                    }

                    if (build > 0f) Assert.That(roads, Is.GreaterThan(0.8f), $"block {block} at {t}: streets before buildings");
                    if (land > 0f)
                    {
                        // Its land lies on ground that is there.
                        float i = block % SplashPlan.GridSide, j = block / SplashPlan.GridSide;
                        Assert.That(SplashPlan.GroundFrom(t), Is.LessThanOrEqualTo(Math.Min(i, j) + 1e-4f), $"block {block} at {t}: land on grown ground");
                        Assert.That(SplashPlan.GroundTo(t), Is.GreaterThanOrEqualTo(Math.Max(i, j) + 1f - 1e-4f), $"block {block} at {t}: land on grown ground");
                    }
                    float[] now = { land, roads, build };
                    for (int stage = 0; stage < 3; stage++)
                    {
                        Assert.That(now[stage], Is.GreaterThanOrEqualTo(before[block, stage]), $"block {block} stage {stage} at {t}");
                        before[block, stage] = now[stage];
                    }
                }
            }

            // Ring by ring from the middle: no block starts before one nearer the middle.
            int middleSide = SplashPlan.GridSide / 2, ring = 0;
            for (int turn = 0; turn < SplashPlan.Turns; turn++)
            {
                int block = SplashPlan.BlockAt(turn);
                int now = Math.Max(Math.Abs(block % SplashPlan.GridSide - middleSide), Math.Abs(block / SplashPlan.GridSide - middleSide));
                Assert.That(now, Is.GreaterThanOrEqualTo(ring), "turn " + turn);
                ring = now;
            }

            Assert.That(ring, Is.EqualTo(middleSide), "out to the edge");

            // In turn: each block starts after the one before it.
            for (int turn = 1; turn < SplashPlan.Turns; turn++)
            {
                int earlier = SplashPlan.BlockAt(turn - 1), later = SplashPlan.BlockAt(turn);
                for (float t = 0f; t <= SplashPlan.Seconds; t += 0.02f)
                {
                    if (SplashPlan.Build(later, t) > 0f) Assert.That(SplashPlan.Build(earlier, t), Is.GreaterThan(0f), $"turn {turn} at {t}");
                }
            }
        }

        [Test]
        public void ABiggerGridStillFillsInAboutTheSameTimeWithSeveralBlocksAtOnceLater()
        {
            Assert.That(SplashPlan.GridSide, Is.GreaterThanOrEqualTo(5));
            Assert.That(SplashPlan.Cars, Is.GreaterThanOrEqualTo(SplashPlan.GridSide), "enough cars for the streets to feel alive");

            // Near the middle one block fills at a time; at the edges several are going at once.
            int Busy(float t)
            {
                int busy = 0;
                for (int block = 0; block < SplashPlan.Blocks; block++)
                {
                    float build = SplashPlan.Build(block, t), land = SplashPlan.Land(block, t);
                    if (land > 0f && build < 1f && SplashPlan.Turn(block) > 0) busy++;
                }

                return busy;
            }

            int most = 0;
            for (float t = 0f; t <= SplashPlan.Seconds; t += 0.02f) most = Math.Max(most, Busy(t));
            Assert.That(most, Is.GreaterThan(3), "several blocks at once");
            Assert.That(Busy(1.3f), Is.LessThanOrEqualTo(2), "one or two at first");
        }

        [Test]
        public void TheLogosSquareGrowsIntoAParkInTheMiddleWithNoStreetsThroughIt()
        {
            var park = new List<int>();
            for (int block = 0; block < SplashPlan.Blocks; block++)
            {
                if (SplashPlan.IsPark(block)) park.Add(block);
            }

            int n = SplashPlan.GridSide;
            Assert.That(park, Is.EquivalentTo(new[] { SplashPlan.Middle, SplashPlan.Middle - 1, SplashPlan.Middle + 1, SplashPlan.Middle - n, SplashPlan.Middle + n }));
            Assert.That(SplashPlan.Joined(SplashPlan.Middle, SplashPlan.Middle + 1), Is.True);
            Assert.That(SplashPlan.Joined(SplashPlan.Middle - 1, SplashPlan.Middle - 2), Is.False, "a street round the park");
            Assert.That(SplashPlan.IsPark(-1), Is.False);
            Assert.That(SplashPlan.IsPark(SplashPlan.Blocks), Is.False);

            // At the start only the logo's one square is there, the middle of the park; the rest of the park grows from it.
            Assert.That(SplashPlan.Land(SplashPlan.Middle, 0.65f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(SplashPlan.Land(SplashPlan.Middle + 1, 0.65f), Is.EqualTo(0f));
            Assert.That(SplashPlan.Land(SplashPlan.Middle + 1, SplashPlan.Seconds), Is.EqualTo(1f));

            // The cars go round the park, never through it.
            for (int car = 0; car < SplashPlan.Cars; car++)
            {
                (bool down, int line, bool _) = SplashPlan.CarStreet(car);
                for (int k = 0; k < n; k++)
                {
                    int a = down ? k * n + line - 1 : (line - 1) * n + k, b = down ? k * n + line : line * n + k;
                    Assert.That(SplashPlan.Joined(a, b), Is.False, $"car {car} beside block {a}");
                }
            }
        }

        [Test]
        public void ABlocksBuildingsRiseOneAfterAnother()
        {
            const int items = 6;
            for (float build = 0f; build <= 1f; build += 0.01f)
            {
                for (int item = 1; item < items; item++)
                {
                    Assert.That(SplashPlan.Item(build, item, items), Is.LessThanOrEqualTo(SplashPlan.Item(build, item - 1, items)), $"item {item} at {build}");
                    Assert.That(SplashPlan.Item(build + 0.01f, item, items), Is.GreaterThanOrEqualTo(SplashPlan.Item(build, item, items)));
                }
            }

            Assert.That(SplashPlan.Item(0f, 0, items), Is.EqualTo(0f));
            Assert.That(SplashPlan.Item(0.3f, items - 1, items), Is.EqualTo(0f), "the last waits its turn");
            Assert.That(SplashPlan.Item(0.5f, 1, 1), Is.GreaterThan(0f));
        }

        [Test]
        public void ReducedMotionShowsTheFinishedCityForLessTime()
        {
            Assert.That(SplashPlan.Length(true), Is.LessThan(SplashPlan.Length(false)));
            float t = SplashPlan.SceneTime(0f, true);
            Assert.That(SplashPlan.Spread(t), Is.EqualTo(1f));
            Assert.That(SplashPlan.CarsIn(t), Is.EqualTo(1f));
            for (int block = 0; block < SplashPlan.Blocks; block++) Assert.That(SplashPlan.Build(block, t), Is.EqualTo(1f));
            Assert.That(SplashPlan.SceneTime(1.25f, false), Is.EqualTo(1.25f));
        }

        [Test]
        public void TheMenuBackgroundCarriesOnFromTheSplashsLastFrameWithoutAJump()
        {
            // Where the splash would end, and where a skip jumps to.
            Assert.That(SplashPlan.Drive(0f), Is.EqualTo(0f));
            Assert.That(SplashPlan.FinishedDrive, Is.EqualTo(SplashPlan.Drive(SplashPlan.Seconds)));
            Assert.That(SplashPlan.FinishedDrive, Is.GreaterThan(0f));
            float step = 1f / 60f;
            for (int car = 0; car < SplashPlan.Cars; car++)
            {
                int line = SplashPlan.CarStreet(car).line;
                Assert.That(line, Is.InRange(1, SplashPlan.GridSide - 1), "a street between blocks");
                float before = SplashPlan.CarAt(car, 0f);
                for (float drive = 0f; drive < 400f; drive += step)
                {
                    float at = SplashPlan.CarAt(car, drive);
                    Assert.That(at, Is.InRange(0f, (float)SplashPlan.GridSide), $"car {car} at {drive}");
                    // Smooth, apart from the one step where it leaves one edge and comes in at the other.
                    if (at > before) Assert.That(at - before, Is.LessThan(0.01f), $"car {car} at {drive}");
                    before = at;
                }
            }
        }

        [Test]
        public void TheFadeOnlyTakesTheOverlayAndTheSplashIsFinishedBeforeIt()
        {
            // At the start of the fade the city is already the finished one, so taking it away for the background shows no change.
            float at = SplashPlan.Length(false) - SplashPlan.FadeSeconds;
            Assert.That(SplashPlan.Spread(at), Is.EqualTo(1f));
            Assert.That(SplashPlan.CarsIn(at), Is.EqualTo(1f));
            for (int block = 0; block < SplashPlan.Blocks; block++) Assert.That(SplashPlan.Build(block, at), Is.EqualTo(1f), "block " + block);
            Assert.That(SplashPlan.Drive(at), Is.EqualTo(SplashPlan.FinishedDrive).Within(SplashPlan.FadeSeconds + 1e-4f));
        }

        [Test]
        public void TheSplashTakesTheLogosColours()
        {
            // The drawing script of the logo is the source: its colours are the splash's.
            string script = null;
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null && script == null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Tools", "icon", "draw_icon.py");
                    if (File.Exists(candidate)) script = File.ReadAllText(candidate);
                }
            }

            Assert.That(script, Is.Not.Null, "Tools/icon/draw_icon.py not found");
            // As the script's int(): cut, not rounded.
            static string Byte(float v) => ((int)Math.Floor(v * 255f + 0.001f)).ToString("X2");
            string Hex(Rgb c) => "#" + Byte(c.R) + Byte(c.G) + Byte(c.B);
            Assert.That(script, Does.Contain(
                $"BG, SL, AM, BL, TE, RD = \"{Hex(LogoPalette.Ground)}\", \"{Hex(LogoPalette.Slate)}\", \"{Hex(LogoPalette.Amber)}\", \"{Hex(LogoPalette.Blue)}\", \"{Hex(LogoPalette.Teal)}\", \"{Hex(LogoPalette.Red)}\""));
            Assert.That(script, Does.Contain($"GRASS, ROAD, MARK = \"{Hex(LogoPalette.Grass)}\", \"{Hex(LogoPalette.Road)}\", \"{Hex(LogoPalette.Marking)}\""));
            Assert.That(script, Does.Contain("STRATA = [" + string.Join(", ", Array.ConvertAll(LogoPalette.Strata, c => "\"" + Hex(c) + "\"")) + "]"));

            // The faces in light and shade, as the script's shade(): the soil's right face of #6B8F4E is #4D6638 in the icon.
            Assert.That(Hex(LogoPalette.Shade(LogoPalette.Strata[0], 0.72f)), Is.EqualTo("#4D6638"));
            Assert.That(Hex(LogoPalette.Shade(LogoPalette.Grass, 1f)), Is.EqualTo(Hex(LogoPalette.Grass)));
            Assert.That(LogoPalette.Shade(LogoPalette.Blue, 1.25f).Luminance, Is.GreaterThan(LogoPalette.Blue.Luminance));
        }

        [Test]
        public void NoStatusLineRepeatsWhileItLastsWhateverTheSeed()
        {
            foreach (int seed in new[] { 0, 7, -1, int.MinValue, int.MaxValue })
            {
                var seen = new HashSet<string>();
                int lines = (int)(SplashPlan.Seconds / SplashPlan.LineSeconds);
                Assert.That(lines, Is.LessThanOrEqualTo(SplashPlan.LineCount));
                for (int i = 0; i < lines; i++)
                {
                    Assert.That(seen.Add(SplashPlan.Line(i * SplashPlan.LineSeconds + 0.1f, seed)), Is.True, "seed " + seed);
                }
            }
        }
    }
}
