using System;
using System.IO;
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
            // A temporary folder of this run's own: in the computer's, other runs make and remove theirs meanwhile (#1477).
            string temp = Path.Combine(Path.GetTempPath(), "os-selfcheck-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                Assert.That(GitSelfCheck.Run(temp, out string line), Is.True, line);
                Assert.That(Directory.GetFileSystemEntries(temp), Is.Empty);

                // It works nowhere but there: with a file in the folder's place it cannot.
                string file = Path.Combine(temp, "file");
                File.WriteAllText(file, "x");
                Assert.That(GitSelfCheck.Run(file, out line), Is.False, line);
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        }
    }
}
