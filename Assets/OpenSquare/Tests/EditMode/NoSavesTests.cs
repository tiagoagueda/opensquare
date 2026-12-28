using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Saving;

namespace OpenSquare.Tests
{
    /// <summary>The -osnoautosave (issue #975) and -ossavesfolder (#1777) switches.</summary>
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
        public void AnotherSavesFolderIsTheOneAfterItsSwitch()
        {
            string folder = Path.Combine(Path.GetTempPath(), "opensquare saves");
            string[] named = { "game.exe", "-ossavesfolder", folder, "-osuiscript", "town.txt" };
            Assert.AreEqual(Path.GetFullPath(folder), SavesFolder.Asked(named));
            Assert.IsFalse(NoSaves.Asked(named), "it saves, there");
            Assert.AreEqual(Path.GetFullPath("saves"), SavesFolder.Asked(new[] { "game.exe", "-ossavesfolder", "saves" }), "from the working folder");
            Assert.IsNull(SavesFolder.Asked(new[] { "game.exe", "-osuiscript", "town.txt" }));
            Assert.IsNull(SavesFolder.Asked(null));
        }

        [Test]
        public void ASwitchWithNoFolderAfterItSavesNowhere()
        {
            // Never among the player's own saves instead.
            foreach (string[] args in new[]
            {
                new[] { "game.exe", "-ossavesfolder" }, new[] { "game.exe", "-ossavesfolder", " " }, new[] { "game.exe", "-ossavesfolder", "-osuiscript", "town.txt" },
            })
            {
                Assert.IsNull(SavesFolder.Asked(args));
                Assert.IsTrue(NoSaves.Asked(args));
            }
        }

        [Test]
        public void AnOrdinaryLaunchKeepsSaving()
        {
            // The test runner is not started with the switch.
            Assert.IsFalse(NoSaves.Active);
            Assert.IsNull(SavesFolder.Active);
        }
    }
}
