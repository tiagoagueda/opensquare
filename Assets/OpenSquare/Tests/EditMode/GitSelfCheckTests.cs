using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The player's git self-check (#586): it clones a local repository with the
    /// shipped client, says so in one line, and leaves nothing behind.
    /// </summary>
    public class GitSelfCheckTests
    {
        [Test]
        public void ClonesALocalRepositoryAndSaysSo()
        {
            bool ok = GitSelfCheck.Run(out string line);

            Assert.That(ok, Is.True, line);
            Assert.That(line, Does.StartWith(GitSelfCheck.LogPrefix + "ok"));
            Assert.That(line, Does.Contain("cloned a local repository"));
        }

        [Test]
        public void LeavesNoFolderInTheTemporaryFolder()
        {
            string[] before = Directory.GetDirectories(Path.GetTempPath(), "os-git-selfcheck-*");

            GitSelfCheck.Run(out string _);

            Assert.That(Directory.GetDirectories(Path.GetTempPath(), "os-git-selfcheck-*").Except(before), Is.Empty);
        }
    }
}
