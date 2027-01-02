using System;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Saving;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// A build knows which build it is (issue #1008): the stamp the player
    /// build writes, read back; the commit read from a git folder; the
    /// User-Agent and the handshake made from it; and the save header that
    /// records it.
    /// </summary>
    public class BuildInfoTests
    {
        const string Commit = "1a2b3c4d5e6f708192a3b4c5d6e7f8091a2b3c4d";

        string m_Folder;

        [SetUp]
        public void SetUp()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "opensquare-buildinfo-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
        }

        [TearDown]
        public void TearDown()
        {
            BuildInfo.UseForTests(null);
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        [Test]
        public void TheStampReadsBackWhatTheBuildWrote()
        {
            string text = BuildInfo.Format("0.1.0-alpha", Commit, new DateTime(2026, 12, 12, 10, 30, 0, DateTimeKind.Utc), true);
            File.WriteAllText(Path.Combine(m_Folder, BuildInfo.FileName), text);

            BuildInfo.Stamp s = BuildInfo.ReadFrom(m_Folder);
            Assert.That(s, Is.Not.Null);
            Assert.That(s.Version, Is.EqualTo("0.1.0-alpha"));
            Assert.That(s.Commit, Is.EqualTo(Commit));
            Assert.That(s.Date, Is.EqualTo("2026-12-12T10:30:00Z"));
            Assert.That(s.IsRelease, Is.True);
            Assert.That(s.Stamped, Is.True);
            Assert.That(BuildInfo.Describe(s), Is.EqualTo("0.1.0-alpha (1a2b3c4, release)"));
            Assert.That(BuildInfo.HandshakeOf(s), Is.EqualTo("0.1.0-alpha+1a2b3c4"));

            Assert.That(BuildInfo.ReadFrom(Path.Combine(m_Folder, "none")), Is.Null, "no file: the caller falls back");
        }

        [Test]
        public void AnEditedStampCannotPutAnythingOddInAHeader()
        {
            BuildInfo.Stamp s = BuildInfo.Parse("version=1.0\r\nX-Evil: yes\ncommit=not-hex; rm\nrelease=yes\ndate=never\n");
            Assert.That(s.Version, Is.EqualTo("1.0"));
            Assert.That(s.Commit, Is.EqualTo(BuildInfo.UnknownCommit));
            Assert.That(s.IsRelease, Is.False);
            Assert.That(s.Date, Is.Empty);

            s = BuildInfo.Parse("version=1.0 (bad)\n");
            Assert.That(s.Version, Is.EqualTo(BuildInfo.DevVersion));
            Assert.That(s.Stamped, Is.False);

            Assert.That(BuildInfo.Parse(null).Version, Is.EqualTo(BuildInfo.DevVersion));
            Assert.That(BuildInfo.UserAgentFor("1.0\r\nHost: x"), Is.EqualTo("OpenSquare/" + BuildInfo.DevVersion + " (+" + BuildInfo.ProjectUrl + ")"));
            Assert.That(BuildInfo.Format("bad version", "xyz", DateTime.UtcNow, false), Does.StartWith("version=" + BuildInfo.DevVersion + "\ncommit=unknown\n"));
        }

        [Test]
        public void TheUserAgentNamesTheVersionAndTheProjectOnly()
        {
            BuildInfo.UseForTests(BuildInfo.Parse("version=0.1.0-alpha\ncommit=" + Commit + "\nrelease=1\n"));
            Assert.That(BuildInfo.UserAgent, Is.EqualTo("OpenSquare/0.1.0-alpha (+https://source.tiagoagueda.com/tiagoagueda/opensquare)"));
            Assert.That(BuildInfo.UserAgent, Does.Not.Contain("@"), "no one's address");
            Assert.That(BuildInfo.Describe(), Is.EqualTo("0.1.0-alpha (1a2b3c4, release)"));
            Assert.That(BuildInfo.Handshake, Is.EqualTo("0.1.0-alpha+1a2b3c4"));
        }

        [Test]
        public void TheHandshakeFitsTheWire()
        {
            var s = new BuildInfo.Stamp { Version = new string('9', 64), Commit = Commit };
            Assert.That(BuildInfo.HandshakeOf(s).Length, Is.EqualTo(BuildInfo.MaxVersionLength));
            Assert.That(BuildInfo.HandshakeOf(new BuildInfo.Stamp()), Is.EqualTo(BuildInfo.DevVersion), "no commit: the version alone");
        }

        [Test]
        public void TheCommitIsReadFromTheWorkingTree()
        {
            string repo = Path.Combine(m_Folder, "repo");
            string git = Path.Combine(repo, ".git");
            Directory.CreateDirectory(Path.Combine(git, "refs", "heads"));
            File.WriteAllText(Path.Combine(git, "HEAD"), "ref: refs/heads/main\n");
            File.WriteAllText(Path.Combine(git, "refs", "heads", "main"), Commit + "\n");
            string deep = Path.Combine(repo, "Assets", "StreamingAssets");
            Directory.CreateDirectory(deep);
            Assert.That(BuildInfo.ReadGitCommit(deep), Is.EqualTo(Commit), "found from below the root");

            // Packed refs.
            const string other = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            File.WriteAllText(Path.Combine(git, "HEAD"), "ref: refs/heads/wave\n");
            File.WriteAllText(Path.Combine(git, "packed-refs"), "# pack-refs with: peeled\n" + other + " refs/heads/wave\n");
            Assert.That(BuildInfo.ReadGitCommit(repo), Is.EqualTo(other));

            // A linked worktree: .git is a file, its HEAD names a branch kept in the main repository.
            string worktreeGit = Path.Combine(git, "worktrees", "lane");
            Directory.CreateDirectory(worktreeGit);
            File.WriteAllText(Path.Combine(worktreeGit, "HEAD"), "ref: refs/heads/main\n");
            File.WriteAllText(Path.Combine(worktreeGit, "commondir"), "../..\n");
            string worktree = Path.Combine(m_Folder, "lane");
            Directory.CreateDirectory(worktree);
            File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: " + worktreeGit + "\n");
            Assert.That(BuildInfo.ReadGitCommit(worktree), Is.EqualTo(Commit));

            // Detached, and a HEAD that tries to leave the folder.
            File.WriteAllText(Path.Combine(git, "HEAD"), other + "\n");
            Assert.That(BuildInfo.ReadGitCommit(repo), Is.EqualTo(other));
            File.WriteAllText(Path.Combine(git, "HEAD"), "ref: ../../secret\n");
            Assert.That(BuildInfo.ReadGitCommit(repo), Is.Null);
        }

        [Test]
        public void ATargetTheEditorDidNotSwitchToIsNotTheAskedOne()
        {
            // The names Tools/ci/unity.ps1 and unity.sh pass, and the enum's own.
            Assert.That(BuildInfo.IsAskedTarget("Win64", "StandaloneWindows64"), Is.True);
            Assert.That(BuildInfo.IsAskedTarget("Linux64", "StandaloneLinux64"), Is.True);
            Assert.That(BuildInfo.IsAskedTarget("OSXUniversal", "StandaloneOSX"), Is.True);
            Assert.That(BuildInfo.IsAskedTarget("StandaloneLinux64", "StandaloneLinux64"), Is.True);
            Assert.That(BuildInfo.IsAskedTarget("linux64", "StandaloneLinux64"), Is.True);
            // No Linux module: the editor stays on Windows.
            Assert.That(BuildInfo.IsAskedTarget("Linux64", "StandaloneWindows64"), Is.False);
            Assert.That(BuildInfo.IsAskedTarget("Android", "StandaloneWindows64"), Is.False);
        }

        [Test]
        public void TheSaveHeaderRecordsTheBuild()
        {
            var header = new SaveHeader { GameVersion = "0.1.0", Title = "Build", Build = "0.1.0-alpha (1a2b3c4, release)" };
            var stream = new MemoryStream();
            new SaveFile { Header = header }.Write(stream);
            stream.Position = 0;
            SaveHeader read = SaveFile.Read(stream).Header;
            Assert.That(read.Build, Is.EqualTo("0.1.0-alpha (1a2b3c4, release)"));
            Assert.That(read.GameVersion, Is.EqualTo("0.1.0"), "the packages' version stays beside it");

            header.Build = new string('x', SaveHeader.MaxBuildBytes + 1);
            stream = new MemoryStream();
            new SaveFile { Header = header }.Write(stream);
            stream.Position = 0;
            Assert.That(SaveFile.Read(stream).Header.Build, Is.Empty, "too long: left out, the save still reads");
        }
    }
}
