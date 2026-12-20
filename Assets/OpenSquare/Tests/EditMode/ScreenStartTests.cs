using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The screen at start-up (#1220) and from the settings page (#1268): the game's window mode, resolution, refresh
    /// rate and monitor, unless the launch sets the screen.
    /// </summary>
    public class ScreenStartTests
    {
        static readonly string[] Plain = { "OpenSquare.exe" };
        static readonly string[] OneMonitor = { "Laptop" };
        static readonly string[] TwoMonitors = { "Laptop", "DELL U2720Q" };
        const ScreenPlatform Win = ScreenPlatform.Windows;

        static ScreenStart.Choice Full(int width, int height) => new ScreenStart.Choice(WindowMode.Borderless, width, height);

        static ScreenStart.Choice Window(int width = 0, int height = 0) => new ScreenStart.Choice(WindowMode.Windowed, width, height);

        static ScreenStart.Plan Start(string[] args, bool batch, ScreenStart.Choice choice) =>
            ScreenStart.AtStart(args, batch, choice, Win, OneMonitor);

        [Test]
        public void FullScreenSettingWithSavedResolutionStartsFullScreenAtThatSize()
        {
            var plan = Start(Plain, false, Full(2560, 1440));
            Assert.That(plan.Kind, Is.EqualTo(ScreenStart.Kind.FullScreenAtSize));
            Assert.That(plan.Mode, Is.EqualTo(WindowMode.Borderless));
            Assert.That(plan.Width, Is.EqualTo(2560));
            Assert.That(plan.Height, Is.EqualTo(1440));
        }

        [Test]
        public void FullScreenSettingWithNoSavedResolutionUsesTheMonitorsOwn()
        {
            Assert.That(Start(Plain, false, Full(0, 0)).Kind, Is.EqualTo(ScreenStart.Kind.FullScreenNative));
            Assert.That(Start(Plain, false, Full(1920, 0)).Kind, Is.EqualTo(ScreenStart.Kind.FullScreenNative));
        }

        [Test]
        public void WindowedSettingStartsInAWindowEvenWithASavedResolution()
        {
            var plan = Start(Plain, false, Window(2560, 1440));
            Assert.That(plan.Kind, Is.EqualTo(ScreenStart.Kind.Windowed));
            Assert.That(plan.Applies, Is.True);
        }

        [TestCase("-screen-fullscreen")]
        [TestCase("-screen-width")]
        [TestCase("-screen-height")]
        [TestCase("-popupwindow")]
        public void AScreenSwitchOnTheCommandLineWins(string flag)
        {
            Assert.That(Start(new[] { "OpenSquare.exe", flag, "0" }, false, Full(0, 0)).Applies, Is.False);
        }

        [Test]
        public void BatchModeNeverSetsTheScreen()
        {
            Assert.That(Start(Plain, true, Full(1920, 1080)).Applies, Is.False);
            Assert.That(Start(Plain, true, Window()).Applies, Is.False);
            var exclusive = new ScreenStart.Choice(WindowMode.Exclusive, 1920, 1080, 60, 1, "DELL U2720Q", 1);
            Assert.That(ScreenStart.AtStart(Plain, true, exclusive, Win, TwoMonitors).Applies, Is.False);
        }

        [Test]
        public void ScriptedAndOffscreenShotRunsNeverSetTheScreen()
        {
            Assert.That(Start(new[] { "OpenSquare.exe", "-osuishot", "menu.png" }, false, Full(0, 0)).Applies, Is.False);
            Assert.That(Start(new[] { "OpenSquare.exe", "-osnetaudit" }, false, Full(0, 0)).Applies, Is.False);
            var exclusive = new ScreenStart.Choice(WindowMode.Exclusive, 0, 0, 144, 1, "DELL U2720Q", 1);
            var plan = ScreenStart.AtStart(new[] { "OpenSquare.exe", "-osscreenshot", "a.png" }, false, exclusive, Win, TwoMonitors);
            Assert.That(plan.Applies, Is.False);
            Assert.That(plan.MonitorIndex, Is.EqualTo(-1));
        }

        [Test]
        public void UnitysOtherSwitchesDoNotStopIt()
        {
            Assert.That(Start(new[] { "OpenSquare.exe", "-logFile", "a.log" }, false, Full(0, 0)).Kind,
                Is.EqualTo(ScreenStart.Kind.FullScreenNative));
            Assert.That(Start(null, false, Window()).Kind, Is.EqualTo(ScreenStart.Kind.Windowed));
        }

        [Test]
        public void TheSettingsPageAlwaysApplies()
        {
            Assert.That(ScreenStart.FromSettings(Full(0, 0), Win, OneMonitor).Kind, Is.EqualTo(ScreenStart.Kind.FullScreenNative));
            Assert.That(ScreenStart.FromSettings(Window(800, 600), Win, OneMonitor).Kind, Is.EqualTo(ScreenStart.Kind.Windowed));
            Assert.That(ScreenStart.FromSettings(Full(0, 0), Win, null).Applies, Is.True);
        }

        // ---------- Window modes (#1268) ----------

        [Test]
        public void EachModeOnWindows()
        {
            var borderless = ScreenStart.FromSettings(Full(1920, 1080), Win, OneMonitor);
            Assert.That((borderless.Kind, borderless.Mode), Is.EqualTo((ScreenStart.Kind.FullScreenAtSize, WindowMode.Borderless)));

            var exclusive = ScreenStart.FromSettings(new ScreenStart.Choice(WindowMode.Exclusive, 1920, 1080), Win, OneMonitor);
            Assert.That((exclusive.Kind, exclusive.Mode), Is.EqualTo((ScreenStart.Kind.FullScreenAtSize, WindowMode.Exclusive)));

            var exclusiveNative = ScreenStart.FromSettings(new ScreenStart.Choice(WindowMode.Exclusive, 0, 0), Win, OneMonitor);
            Assert.That((exclusiveNative.Kind, exclusiveNative.Mode), Is.EqualTo((ScreenStart.Kind.FullScreenNative, WindowMode.Exclusive)));

            var windowed = ScreenStart.FromSettings(Window(1920, 1080), Win, OneMonitor);
            Assert.That((windowed.Kind, windowed.Mode, windowed.Width), Is.EqualTo((ScreenStart.Kind.Windowed, WindowMode.Windowed, 0)));

            var maximized = ScreenStart.FromSettings(new ScreenStart.Choice(WindowMode.Maximized, 1920, 1080), Win, OneMonitor);
            Assert.That((maximized.Kind, maximized.Mode, maximized.Width), Is.EqualTo((ScreenStart.Kind.Maximized, WindowMode.Maximized, 0)));
        }

        [Test]
        public void ModesAPlatformLacksBecomeTheNearestItHas()
        {
            Assert.That(ScreenStart.Offers(WindowMode.Exclusive, ScreenPlatform.Windows), Is.True);
            Assert.That(ScreenStart.Offers(WindowMode.Exclusive, ScreenPlatform.MacOS), Is.False);
            Assert.That(ScreenStart.Offers(WindowMode.Exclusive, ScreenPlatform.Linux), Is.False);
            Assert.That(ScreenStart.Offers(WindowMode.Maximized, ScreenPlatform.MacOS), Is.True);
            Assert.That(ScreenStart.Offers(WindowMode.Maximized, ScreenPlatform.Linux), Is.False);

            var mac = ScreenStart.FromSettings(new ScreenStart.Choice(WindowMode.Exclusive, 1920, 1080, 60, 1), ScreenPlatform.MacOS, OneMonitor);
            Assert.That((mac.Kind, mac.Mode, mac.HasRefreshRate), Is.EqualTo((ScreenStart.Kind.FullScreenAtSize, WindowMode.Borderless, false)));

            var linux = ScreenStart.FromSettings(new ScreenStart.Choice(WindowMode.Maximized, 0, 0), ScreenPlatform.Linux, OneMonitor);
            Assert.That((linux.Kind, linux.Mode), Is.EqualTo((ScreenStart.Kind.Windowed, WindowMode.Windowed)));
        }

        [Test]
        public void AnUnknownSavedModeIsTheDefault()
        {
            var plan = ScreenStart.FromSettings(new ScreenStart.Choice((WindowMode)42, 0, 0), Win, OneMonitor);
            Assert.That((plan.Kind, plan.Mode), Is.EqualTo((ScreenStart.Kind.FullScreenNative, WindowMode.Borderless)));
            Assert.That(ScreenStart.Clean((WindowMode)(-1)), Is.EqualTo(WindowMode.Borderless));
        }

        [Test]
        public void OldFilesFullScreenCheckboxBecomesTheWindowMode()
        {
            // A file from before #1268 has only "Fullscreen"; the new field, absent, reads as the default.
            Assert.That(ScreenStart.Migrate(false, WindowMode.Borderless, false), Is.EqualTo(WindowMode.Windowed));
            Assert.That(ScreenStart.Migrate(false, WindowMode.Borderless, true), Is.EqualTo(WindowMode.Borderless));
            // A file with the new field keeps it, whatever the old checkbox says.
            Assert.That(ScreenStart.Migrate(true, WindowMode.Exclusive, false), Is.EqualTo(WindowMode.Exclusive));
            Assert.That(ScreenStart.Migrate(true, WindowMode.Windowed, true), Is.EqualTo(WindowMode.Windowed));
            Assert.That(ScreenStart.Migrate(true, (WindowMode)9, true), Is.EqualTo(WindowMode.Borderless));
        }

        [Test]
        public void SettingsFilesAreToldApartByTheWindowModeKey()
        {
            Assert.That(ScreenStart.HasWindowMode("{\n    \"Fullscreen\": false,\n    \"ShowKeyHints\": false\n}"), Is.False);
            Assert.That(ScreenStart.HasWindowMode("{\n    \"Fullscreen\": true,\n    \"WindowMode\": 2\n}"), Is.True);
            Assert.That(ScreenStart.HasWindowMode(null), Is.False);
        }

        // ---------- Refresh rate (#1268) ----------

        [Test]
        public void RefreshRateOnlyInExclusiveFullScreen()
        {
            var exclusive = ScreenStart.FromSettings(new ScreenStart.Choice(WindowMode.Exclusive, 1920, 1080, 120000, 1001), Win, OneMonitor);
            Assert.That(exclusive.HasRefreshRate, Is.True);
            Assert.That((exclusive.RefreshNumerator, exclusive.RefreshDenominator), Is.EqualTo((120000, 1001)));

            var exclusiveNative = ScreenStart.FromSettings(new ScreenStart.Choice(WindowMode.Exclusive, 0, 0, 144, 1), Win, OneMonitor);
            Assert.That((exclusiveNative.Kind, exclusiveNative.RefreshNumerator), Is.EqualTo((ScreenStart.Kind.FullScreenNative, 144)));

            foreach (WindowMode other in new[] { WindowMode.Borderless, WindowMode.Windowed, WindowMode.Maximized })
            {
                var plan = ScreenStart.FromSettings(new ScreenStart.Choice(other, 1920, 1080, 144, 1), Win, OneMonitor);
                Assert.That(plan.HasRefreshRate, Is.False, other.ToString());
                Assert.That(plan.RefreshNumerator, Is.Zero, other.ToString());
            }
        }

        [Test]
        public void NoSavedRefreshRateIsTheMonitorsOwn()
        {
            Assert.That(ScreenStart.FromSettings(new ScreenStart.Choice(WindowMode.Exclusive, 1920, 1080), Win, OneMonitor).HasRefreshRate, Is.False);
            Assert.That(ScreenStart.FromSettings(new ScreenStart.Choice(WindowMode.Exclusive, 1920, 1080, 60, 0), Win, OneMonitor).HasRefreshRate, Is.False);
        }

        // ---------- Monitor (#1268) ----------

        [Test]
        public void TheSavedMonitorIsFoundByName()
        {
            Assert.That(ScreenStart.PickMonitor(TwoMonitors, "DELL U2720Q", 1), Is.EqualTo(1));
            // The monitors came back in another order: the name wins over the place.
            Assert.That(ScreenStart.PickMonitor(new[] { "DELL U2720Q", "Laptop" }, "DELL U2720Q", 1), Is.EqualTo(0));
            var plan = ScreenStart.AtStart(Plain, false, new ScreenStart.Choice(WindowMode.Borderless, 0, 0, 0, 0, "DELL U2720Q", 1), Win, TwoMonitors);
            Assert.That(plan.MonitorIndex, Is.EqualTo(1));
        }

        [Test]
        public void TwoMonitorsOfTheSameNameAreToldApartByPlace()
        {
            string[] twins = { "Laptop", "LG 27GL850", "LG 27GL850" };
            Assert.That(ScreenStart.PickMonitor(twins, "LG 27GL850", 2), Is.EqualTo(2));
            Assert.That(ScreenStart.PickMonitor(twins, "LG 27GL850", 1), Is.EqualTo(1));
            Assert.That(ScreenStart.PickMonitor(twins, "LG 27GL850", 7), Is.EqualTo(1));
        }

        [Test]
        public void WithNoNameSavedThePlaceIsUsed()
        {
            Assert.That(ScreenStart.PickMonitor(TwoMonitors, "", 1), Is.EqualTo(1));
            Assert.That(ScreenStart.PickMonitor(TwoMonitors, null, 5), Is.EqualTo(-1));
        }

        [Test]
        public void WhenTheSavedMonitorIsGoneTheWindowStaysOnTheMainOne()
        {
            Assert.That(ScreenStart.PickMonitor(new[] { "Laptop", "Samsung C49" }, "DELL U2720Q", 1), Is.EqualTo(-1));
            Assert.That(ScreenStart.PickMonitor(OneMonitor, "DELL U2720Q", 1), Is.EqualTo(-1));
            var plan = ScreenStart.AtStart(Plain, false, new ScreenStart.Choice(WindowMode.Windowed, 0, 0, 0, 0, "DELL U2720Q", 1), Win, OneMonitor);
            Assert.That((plan.Kind, plan.MonitorIndex), Is.EqualTo((ScreenStart.Kind.Windowed, -1)));
        }

        [Test]
        public void NothingSavedOrOneMonitorNeverMoves()
        {
            Assert.That(ScreenStart.PickMonitor(TwoMonitors, "", -1), Is.EqualTo(-1));
            Assert.That(ScreenStart.PickMonitor(OneMonitor, "Laptop", 0), Is.EqualTo(-1));
            Assert.That(ScreenStart.PickMonitor(null, "Laptop", 0), Is.EqualTo(-1));
            Assert.That(ScreenStart.PickMonitor(new string[0], "", 0), Is.EqualTo(-1));
        }
    }
}
