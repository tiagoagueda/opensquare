using NUnit.Framework;
using OpenSquare.Core.Saving;

namespace OpenSquare.Tests
{
    /// <summary>The -osnoautosave switch (issue #975).</summary>
    public class NoSavesTests
    {
        [Test]
        public void TheSwitchIsAskedByName()
        {
            Assert.IsTrue(NoSaves.Asked(new[] { "game.exe", "-osfreshsettings", "-osnoautosave" }));
            Assert.IsFalse(NoSaves.Asked(new[] { "game.exe", "-osfreshsettings" }));
            Assert.IsFalse(NoSaves.Asked(null));
        }

        [Test]
        public void AnOrdinaryLaunchKeepsSaving()
        {
            // The test runner is not started with the switch.
            Assert.IsFalse(NoSaves.Active);
        }
    }
}
