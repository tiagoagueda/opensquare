using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>Fewer frames when nobody is looking (#1268): in the background, and paused and idle.</summary>
    public class FramePacingTests
    {
        /// <summary>A paused city, in front, untouched for 5 s, 60 Hz with vertical sync, both settings at their defaults.</summary>
        static FramePacing.Inputs IdleCity() => new FramePacing.Inputs
        {
            Focused = true,
            Paused = true,
            InCity = true,
            IdleSeconds = 5f,
            BackgroundRate = FramePacing.DefaultBackgroundRate,
            ReduceIdle = true,
            FrameRateCap = 0,
            VSync = true,
            RefreshRate = 60,
        };

        static FramePacing.Inputs Playing()
        {
            var i = IdleCity();
            i.Paused = false;
            i.IdleSeconds = 0f;
            return i;
        }

        [Test]
        public void PlayingInFrontKeepsThePlayersOwnPace()
        {
            var i = Playing();
            i.FrameRateCap = 120;
            i.VSync = false;
            Assert.That(FramePacing.Decide(i), Is.EqualTo(new FramePacing.Pace(FramePacing.Mode.Normal, 120, 0, 1)));

            i.FrameRateCap = 0;
            i.VSync = true;
            Assert.That(FramePacing.Decide(i), Is.EqualTo(new FramePacing.Pace(FramePacing.Mode.Normal, -1, 1, 1)));
        }

        [TestCase(5)]
        [TestCase(15)]
        [TestCase(30)]
        public void InTheBackgroundTheCapIsTheChosenRateWithoutVSync(int rate)
        {
            var i = Playing();
            i.Focused = false;
            i.BackgroundRate = rate;
            Assert.That(FramePacing.Decide(i), Is.EqualTo(new FramePacing.Pace(FramePacing.Mode.Background, rate, 0, 1)));
        }

        [Test]
        public void BackgroundOffKeepsThePlayersPace()
        {
            var i = Playing();
            i.Focused = false;
            i.BackgroundRate = 0;
            i.FrameRateCap = 60;
            i.VSync = false;
            Assert.That(FramePacing.Decide(i), Is.EqualTo(FramePacing.Normal(60, false)));
        }

        [Test]
        public void AnUnknownSavedBackgroundRateIsTheDefault()
        {
            Assert.That(FramePacing.CleanBackgroundRate(7), Is.EqualTo(FramePacing.DefaultBackgroundRate));
            Assert.That(FramePacing.CleanBackgroundRate(-1), Is.EqualTo(FramePacing.DefaultBackgroundRate));
            Assert.That(FramePacing.CleanBackgroundRate(0), Is.EqualTo(0));
            Assert.That(FramePacing.CleanBackgroundRate(30), Is.EqualTo(30));

            var i = Playing();
            i.Focused = false;
            i.BackgroundRate = 1000;
            Assert.That(FramePacing.Decide(i).TargetFrameRate, Is.EqualTo(FramePacing.DefaultBackgroundRate));
        }

        [Test]
        public void MultiplayerScriptedRunsAndTheTownBuilderAreNeverSlowed()
        {
            var multiplayer = IdleCity();
            multiplayer.Focused = false;
            multiplayer.Multiplayer = true;
            Assert.That(FramePacing.Decide(multiplayer).Mode, Is.EqualTo(FramePacing.Mode.Normal));
            multiplayer.Focused = true;
            Assert.That(FramePacing.Decide(multiplayer).Mode, Is.EqualTo(FramePacing.Mode.Normal));

            var scripted = IdleCity();
            scripted.Scripted = true;
            Assert.That(FramePacing.Decide(scripted).Mode, Is.EqualTo(FramePacing.Mode.Normal));
            scripted.Focused = false;
            Assert.That(FramePacing.Decide(scripted).Mode, Is.EqualTo(FramePacing.Mode.Normal));

            var builder = IdleCity();
            builder.Focused = false;
            builder.BuilderBusy = true;
            Assert.That(FramePacing.Decide(builder).Mode, Is.EqualTo(FramePacing.Mode.Normal));
        }

        [Test]
        public void PausedAndIdleAt60HzDrawsOneFrameInThree()
        {
            Assert.That(FramePacing.Decide(IdleCity()), Is.EqualTo(new FramePacing.Pace(FramePacing.Mode.Idle, 60, 0, 3)));
        }

        [TestCase(144.0, 3)]
        [TestCase(120.0, 3)]
        [TestCase(75.0, 3)]
        [TestCase(59.94, 3)]
        [TestCase(50.0, 3)]
        [TestCase(30.0, 2)]
        [TestCase(0.0, 3)]
        public void WithVSyncTheScreenRateSetsTheIdlePace(double refresh, int interval)
        {
            var i = IdleCity();
            i.RefreshRate = refresh;
            FramePacing.Pace pace = FramePacing.Decide(i);
            Assert.That(pace.Mode, Is.EqualTo(FramePacing.Mode.Idle));
            Assert.That(pace.RenderInterval, Is.EqualTo(interval));
            Assert.That(pace.TargetFrameRate, Is.LessThanOrEqualTo(FramePacing.IdleLoopMaxRate));
            Assert.That(pace.TargetFrameRate / pace.RenderInterval, Is.InRange(15, FramePacing.IdleRenderRate));
        }

        [TestCase(30, 30, 2)]
        [TestCase(60, 60, 3)]
        [TestCase(144, 60, 3)]
        [TestCase(0, 60, 3)]
        public void WithoutVSyncTheCapSetsTheIdlePaceAndUncappedCountsAs60(int cap, int loop, int interval)
        {
            var i = IdleCity();
            i.VSync = false;
            i.FrameRateCap = cap;
            Assert.That(FramePacing.Decide(i), Is.EqualTo(new FramePacing.Pace(FramePacing.Mode.Idle, loop, 0, interval)));
        }

        [Test]
        public void AnythingThatIsNotPausedAndIdleDrawsEveryFrame()
        {
            var running = IdleCity();
            running.Paused = false;
            Assert.That(FramePacing.Decide(running).RenderInterval, Is.EqualTo(1));

            var touched = IdleCity();
            touched.IdleSeconds = FramePacing.IdleAfterSeconds - 0.01f;
            Assert.That(FramePacing.Decide(touched).RenderInterval, Is.EqualTo(1));

            var menu = IdleCity();
            menu.InCity = false;
            Assert.That(FramePacing.Decide(menu).RenderInterval, Is.EqualTo(1));

            var animating = IdleCity();
            animating.Animating = true;
            Assert.That(FramePacing.Decide(animating).RenderInterval, Is.EqualTo(1));

            var off = IdleCity();
            off.ReduceIdle = false;
            Assert.That(FramePacing.Decide(off), Is.EqualTo(FramePacing.Normal(0, true)));
        }

        [Test]
        public void InTheBackgroundTheBackgroundCapWinsOverIdle()
        {
            var i = IdleCity();
            i.Focused = false;
            i.BackgroundRate = 5;
            Assert.That(FramePacing.Decide(i), Is.EqualTo(new FramePacing.Pace(FramePacing.Mode.Background, 5, 0, 1)));

            i.BackgroundRate = 0;
            Assert.That(FramePacing.Decide(i).Mode, Is.EqualTo(FramePacing.Mode.Idle));
        }

        [Test]
        public void ScriptedRunsAreThoseWithAnOsSwitch()
        {
            Assert.That(FramePacing.IsScriptedRun(new[] { "OpenSquare.exe" }), Is.False);
            Assert.That(FramePacing.IsScriptedRun(new[] { "OpenSquare.exe", "-screen-fullscreen", "0" }), Is.False);
            Assert.That(FramePacing.IsScriptedRun(new[] { "OpenSquare.exe", "-osscreenshot", "a.png" }), Is.True);
            Assert.That(FramePacing.IsScriptedRun(new[] { "OpenSquare.exe", "-OSUISCRIPT" }), Is.True);
            Assert.That(FramePacing.IsScriptedRun(null), Is.False);
        }
    }
}
