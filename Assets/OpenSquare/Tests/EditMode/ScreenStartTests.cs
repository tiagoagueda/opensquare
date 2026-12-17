using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>The screen mode at start-up (#1220): the game's full-screen setting, unless the launch sets the screen.</summary>
    public class ScreenStartTests
    {
        static readonly string[] Plain = { "OpenSquare.exe" };

        [Test]
        public void FullScreenSettingWithSavedResolutionStartsFullScreenAtThatSize()
        {
            var plan = ScreenStart.AtStart(Plain, false, true, 2560, 1440);
            Assert.That(plan.Kind, Is.EqualTo(ScreenStart.Kind.FullScreenAtSize));
            Assert.That(plan.Width, Is.EqualTo(2560));
            Assert.That(plan.Height, Is.EqualTo(1440));
        }

        [Test]
        public void FullScreenSettingWithNoSavedResolutionUsesTheMonitorsOwn()
        {
            Assert.That(ScreenStart.AtStart(Plain, false, true, 0, 0).Kind, Is.EqualTo(ScreenStart.Kind.FullScreenNative));
            Assert.That(ScreenStart.AtStart(Plain, false, true, 1920, 0).Kind, Is.EqualTo(ScreenStart.Kind.FullScreenNative));
        }

        [Test]
        public void WindowedSettingStartsInAWindowEvenWithASavedResolution()
        {
            var plan = ScreenStart.AtStart(Plain, false, false, 2560, 1440);
            Assert.That(plan.Kind, Is.EqualTo(ScreenStart.Kind.Windowed));
            Assert.That(plan.Applies, Is.True);
        }

        [TestCase("-screen-fullscreen")]
        [TestCase("-screen-width")]
        [TestCase("-screen-height")]
        [TestCase("-popupwindow")]
        public void AScreenSwitchOnTheCommandLineWins(string flag)
        {
            Assert.That(ScreenStart.AtStart(new[] { "OpenSquare.exe", flag, "0" }, false, true, 0, 0).Applies, Is.False);
        }

        [Test]
        public void BatchModeNeverSetsTheScreen()
        {
            Assert.That(ScreenStart.AtStart(Plain, true, true, 1920, 1080).Applies, Is.False);
            Assert.That(ScreenStart.AtStart(Plain, true, false, 0, 0).Applies, Is.False);
        }

        [Test]
        public void ScriptedAndOffscreenShotRunsNeverSetTheScreen()
        {
            Assert.That(ScreenStart.AtStart(new[] { "OpenSquare.exe", "-osuishot", "menu.png" }, false, true, 0, 0).Applies, Is.False);
            Assert.That(ScreenStart.AtStart(new[] { "OpenSquare.exe", "-osnetaudit" }, false, true, 0, 0).Applies, Is.False);
        }

        [Test]
        public void UnitysOtherSwitchesDoNotStopIt()
        {
            Assert.That(ScreenStart.AtStart(new[] { "OpenSquare.exe", "-logFile", "a.log" }, false, true, 0, 0).Kind,
                Is.EqualTo(ScreenStart.Kind.FullScreenNative));
            Assert.That(ScreenStart.AtStart(null, false, false, 0, 0).Kind, Is.EqualTo(ScreenStart.Kind.Windowed));
        }

        [Test]
        public void TheSettingsPageCheckboxAlwaysApplies()
        {
            Assert.That(ScreenStart.FromSettings(true, 0, 0).Kind, Is.EqualTo(ScreenStart.Kind.FullScreenNative));
            Assert.That(ScreenStart.FromSettings(false, 800, 600).Kind, Is.EqualTo(ScreenStart.Kind.Windowed));
        }
    }
}
