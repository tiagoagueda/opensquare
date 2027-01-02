using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>Scripted and CI launches start from default settings.</summary>
    public class ScriptedLaunchTests
    {
        [Test]
        public void APlayersLaunchKeepsItsSettings()
        {
            Assert.That(ScriptedLaunch.UsesDefaultSettings(new[] { "OpenSquare.exe" }), Is.False);
            Assert.That(ScriptedLaunch.UsesDefaultSettings(new[] { "OpenSquare.exe", "-screen-width", "1600", "-logFile", "x.log" }), Is.False);
            Assert.That(ScriptedLaunch.UsesDefaultSettings(null), Is.False);
        }

        [Test]
        public void ASwitchOfTheGamesMarksAScriptedStart()
        {
            Assert.That(ScriptedLaunch.HasSwitches(new[] { "OpenSquare.exe", "-screen-width", "1600" }), Is.False);
            Assert.That(ScriptedLaunch.HasSwitches(new[] { "OpenSquare.exe", "-osload", "town" }), Is.True);
            Assert.That(ScriptedLaunch.HasSwitches(null), Is.False);
        }

        [TestCase("-osfreshsettings")]
        [TestCase("-osnewmap")]
        [TestCase("-osuiscript")]
        [TestCase("-osuishot")]
        [TestCase("-osuipage")]
        [TestCase("-osdemo")]
        [TestCase("-osgraphicsprobe")]
        [TestCase("-osmods")]
        [TestCase("-oschallenge")]
        public void AScriptedLaunchStartsFromDefaults(string flag)
        {
            Assert.That(ScriptedLaunch.UsesDefaultSettings(new[] { "OpenSquare.exe", "-batchmode", flag, "value" }), Is.True);
        }
    
        static string[] Asked(params string[] args) =>
            ScriptedLaunch.RequestedPackages(args, () => new[] { "a.last", "b.last", "a.last" });

        [Test]
        public void WithoutTheSwitchTheGameDecides()
        {
            Assert.That(Asked("OpenSquare.exe", "-osmap", "D:/maps/tejo"), Is.Null);
            Assert.That(ScriptedLaunch.RequestedPackages(null, null), Is.Null);
        }

        [Test]
        public void TheSwitchNamesThePackages()
        {
            Assert.That(Asked("OpenSquare.exe", "-osmap", "x", "-osmods", " p.one , p.two,,p.one "), Is.EqualTo(new[] { "p.one", "p.two" }));
        }

        [Test]
        public void LastTakesThePlayersLastSetup()
        {
            Assert.That(Asked("OpenSquare.exe", "-osmods", "last", "-osmap", "x"), Is.EqualTo(new[] { "a.last", "b.last" }));
            Assert.That(ScriptedLaunch.RequestedPackages(new[] { "-osmods", "last" }, () => null), Is.Empty);
        }

        [Test]
        public void NoneOrNoValueMeansTheCorePackagesOnly()
        {
            Assert.That(Asked("OpenSquare.exe", "-osmods", "none"), Is.Empty);
            Assert.That(Asked("OpenSquare.exe", "-osmods"), Is.Empty);
            Assert.That(Asked("OpenSquare.exe", "-osmods", "-osmap", "x"), Is.Empty);
        }

        [Test]
        public void TheMachinesPresetIsAskedByName()
        {
            Assert.That(ScriptedLaunch.AsksMachinePreset(new[] { "OpenSquare.exe", "-osfreshsettings", "-osmachinepreset" }), Is.True);
            Assert.That(ScriptedLaunch.AsksMachinePreset(new[] { "OpenSquare.exe", "-osfreshsettings" }), Is.False);
            Assert.That(ScriptedLaunch.AsksMachinePreset(null), Is.False);
        }

        [Test]
        public void AHostedInventedMapIsMadeWhole()
        {
            // Issue #1822: a joining player opens the map's description with its water and shores, so the host's needs them.
            foreach (string flag in new[] { "-osserver", "-oshost", "-osoutsideroad" })
            {
                Assert.That(ScriptedLaunch.MakesWholeMap(new[] { "OpenSquare.exe", flag, "-osnewmap", "4000,4000" }), Is.True, flag);
                Assert.That(ScriptedLaunch.MakesWholeMap(new[] { "OpenSquare.exe", flag }), Is.False, flag + " without a new map");
            }

            Assert.That(ScriptedLaunch.MakesWholeMap(new[] { "OpenSquare.exe", "-osnewmap", "4000,4000" }), Is.False, "a scripted map stays bare");
            Assert.That(ScriptedLaunch.MakesWholeMap(null), Is.False);
        }
    }
}
