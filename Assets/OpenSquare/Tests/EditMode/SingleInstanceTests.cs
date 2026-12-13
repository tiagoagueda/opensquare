using System;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>One copy of the game per profile for a plain launch (#1026).</summary>
    public class SingleInstanceTests
    {
        string m_Folder;

        [SetUp]
        public void MakeFolder()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "os-single-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void RemoveFolder()
        {
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        [Test]
        public void APlainLaunchIsHeldToOneCopy()
        {
            Assert.That(SingleInstance.Applies(new[] { "OpenSquare.exe" }, false), Is.True);
            Assert.That(SingleInstance.Applies(new[] { "OpenSquare.exe", "-screen-width", "1600", "-logFile", "x.log" }, false), Is.True);
            Assert.That(SingleInstance.Applies(null, false), Is.True);
        }

        [TestCase("-osuiscript")]
        [TestCase("-osfreshsettings")]
        [TestCase("-oshost")]
        [TestCase("-osjoin")]
        [TestCase("-osserver")]
        [TestCase("-OSLOAD")]
        public void ALaunchWithTheGamesOwnOptionsIsLeftAlone(string flag)
        {
            Assert.That(SingleInstance.Applies(new[] { "OpenSquare.exe", flag, "x" }, false), Is.False);
        }

        [Test]
        public void BatchModeIsLeftAlone()
        {
            Assert.That(SingleInstance.Applies(new[] { "OpenSquare.exe" }, true), Is.False);
        }

        [Test]
        public void ASecondClaimIsRefusedAndNamesTheFirstUntilItEnds()
        {
            using (SingleInstance first = SingleInstance.TryClaim(m_Folder, 4242, out int none))
            {
                Assert.That(first, Is.Not.Null);
                Assert.That(first.Holds, Is.True);
                Assert.That(none, Is.EqualTo(0));

                SingleInstance second = SingleInstance.TryClaim(m_Folder, 5151, out int holder);
                Assert.That(second, Is.Null);
                Assert.That(holder, Is.EqualTo(4242));
            }

            using SingleInstance third = SingleInstance.TryClaim(m_Folder, 6161, out int afterwards);
            Assert.That(third, Is.Not.Null, "the lock goes with the copy that held it");
            Assert.That(afterwards, Is.EqualTo(0));
        }

        [Test]
        public void ADamagedHolderFileNamesNoOne()
        {
            using SingleInstance first = SingleInstance.TryClaim(m_Folder, 4242, out _);
            File.WriteAllText(Path.Combine(m_Folder, SingleInstance.HolderFileName), "not a number");
            Assert.That(SingleInstance.TryClaim(m_Folder, 5151, out int holder), Is.Null);
            Assert.That(holder, Is.EqualTo(0));
        }
    }
}
