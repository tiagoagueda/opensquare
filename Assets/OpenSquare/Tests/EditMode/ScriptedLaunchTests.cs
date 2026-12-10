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

        [TestCase("-osfreshsettings")]
        [TestCase("-osnewmap")]
        [TestCase("-osuiscript")]
        [TestCase("-osuishot")]
        [TestCase("-osuipage")]
        [TestCase("-osdemo")]
        [TestCase("-osgraphicsprobe")]
        public void AScriptedLaunchStartsFromDefaults(string flag)
        {
            Assert.That(ScriptedLaunch.UsesDefaultSettings(new[] { "OpenSquare.exe", "-batchmode", flag, "value" }), Is.True);
        }
    }
}
