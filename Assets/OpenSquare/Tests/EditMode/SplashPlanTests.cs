using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>The splash screen's timing (issue #830).</summary>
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
        public void TheCityStartsEmptyAndIsFinishedBeforeTheEnd()
        {
            Assert.That(SplashPlan.Road(0f), Is.EqualTo(0f));
            Assert.That(SplashPlan.Title(0f), Is.EqualTo(0f));
            Assert.That(SplashPlan.Lights(0f), Is.EqualTo(0f));
            float end = SplashPlan.Seconds - SplashPlan.FadeSeconds;
            Assert.That(SplashPlan.Road(end), Is.EqualTo(1f));
            Assert.That(SplashPlan.Title(end), Is.EqualTo(1f));
            Assert.That(SplashPlan.Lights(end), Is.EqualTo(1f));
            Assert.That(SplashPlan.CranePlot(end), Is.EqualTo(-1), "the crane has gone");
            for (int plot = 0; plot < SplashPlan.Buildings; plot++)
            {
                Assert.That(SplashPlan.Building(plot, 0f), Is.EqualTo(0f), "plot " + plot);
                Assert.That(SplashPlan.Building(plot, end), Is.EqualTo(1f), "plot " + plot);
            }
        }

        [Test]
        public void BuildingsOnlyRiseAndTheCraneGoesToOneUnderConstruction()
        {
            var before = new float[SplashPlan.Buildings];
            var craned = new HashSet<int>();
            for (float t = 0f; t <= SplashPlan.Seconds; t += 0.05f)
            {
                for (int plot = 0; plot < SplashPlan.Buildings; plot++)
                {
                    float height = SplashPlan.Building(plot, t);
                    Assert.That(height, Is.GreaterThanOrEqualTo(before[plot]));
                    before[plot] = height;
                }

                int crane = SplashPlan.CranePlot(t);
                if (crane < 0) continue;
                craned.Add(crane);
                Assert.That(SplashPlan.Building(crane, t), Is.LessThan(1f));
            }

            Assert.That(craned.Count, Is.EqualTo(SplashPlan.Buildings), "every plot gets the crane in turn");
        }

        [Test]
        public void ReducedMotionShowsTheFinishedCityForLessTime()
        {
            Assert.That(SplashPlan.Length(true), Is.LessThan(SplashPlan.Length(false)));
            float t = SplashPlan.SceneTime(0f, true);
            Assert.That(SplashPlan.Road(t), Is.EqualTo(1f));
            Assert.That(SplashPlan.Lights(t), Is.EqualTo(1f));
            Assert.That(SplashPlan.SceneTime(1.25f, false), Is.EqualTo(1.25f));
        }

        [Test]
        public void TheMenuBackgroundCarriesOnFromTheSplashsLastFrameWithoutAJump()
        {
            // Where the splash would end, and where a skip jumps to: the bus is on the road, in the picture.
            Assert.That(SplashPlan.Drive(0f), Is.EqualTo(0f));
            Assert.That(SplashPlan.FinishedDrive, Is.EqualTo(SplashPlan.Drive(SplashPlan.Seconds)));
            float step = 1f / 60f, before = SplashPlan.BusAt(0f);
            for (float drive = 0f; drive < 400f; drive += step)
            {
                float at = SplashPlan.BusAt(drive);
                Assert.That(at, Is.InRange(-0.061f, 1.061f), "drive " + drive);
                // Smooth, apart from the one step where it leaves one side and comes in at the other.
                if (at > before) Assert.That(at - before, Is.LessThan(0.01f), "drive " + drive);
                before = at;
            }

            Assert.That(SplashPlan.BusAt(0f), Is.EqualTo(0.18f).Within(1e-4f), "where the splash's bus always began");
        }

        [Test]
        public void TheFadeOnlyTakesTheOverlayAndTheSplashIsFinishedBeforeIt()
        {
            // At the start of the fade the city is already the finished one, so taking it away for the background shows no change.
            float at = SplashPlan.Length(false) - SplashPlan.FadeSeconds;
            Assert.That(SplashPlan.Road(at), Is.EqualTo(1f));
            Assert.That(SplashPlan.Lights(at), Is.EqualTo(1f));
            Assert.That(SplashPlan.CranePlot(at), Is.EqualTo(-1));
            Assert.That(SplashPlan.Drive(at), Is.EqualTo(SplashPlan.FinishedDrive).Within(SplashPlan.FadeSeconds + 1e-4f));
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
