using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LibGit2Sharp;
using NUnit.Framework;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The git client shipped with the game (#586): clone, update, the commit
    /// checked out and going back to one, against a real bare repository on
    /// disk reached through a <c>file://</c> address, so no system git and no
    /// network are needed. Commits are written straight into the bare
    /// repository. Also the installer working through <see cref="DefaultGitRunner"/>
    /// with no system git at all.
    /// </summary>
    public class LibGit2RunnerTests
    {
        static readonly LibGit2Sharp.Signature Me = new LibGit2Sharp.Signature("Tester", "tester@example.org", new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

        static string Manifest(string version) => $"id = \"someone.station-props\"\nversion = \"{version}\"\n";

        string m_Root;
        string m_Bare;
        string m_Url;
        LibGit2Runner m_Git;

        [SetUp]
        public void SetUp()
        {
            m_Git = new LibGit2Runner();
            Assert.That(m_Git.IsAvailable(out string detail), Is.True, detail);
            m_Root = Path.Combine(Path.GetTempPath(), "os-libgit2-" + Guid.NewGuid().ToString("N"));
            m_Bare = Path.Combine(m_Root, "origin.git");
            Repository.Init(m_Bare, true);
            m_Url = new Uri(m_Bare).AbsoluteUri;
        }

        [TearDown]
        public void TearDown()
        {
            if (!Directory.Exists(m_Root)) return;
            foreach (string f in Directory.GetFiles(m_Root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(m_Root, true);
        }

        /// <summary>A commit on <paramref name="branch"/> of the bare repository, on top of it (or starting a new history); its hash.</summary>
        string Commit(string branch, string message, bool newHistory, params (string Path, string Text, Mode Mode)[] files)
        {
            using (var repo = new Repository(m_Bare))
            {
                Reference tip = repo.Refs["refs/heads/" + branch];
                Commit parent = tip == null || newHistory ? null : repo.Lookup<Commit>(tip.TargetIdentifier);
                TreeDefinition tree = parent == null ? new TreeDefinition() : TreeDefinition.From(parent);
                foreach ((string path, string text, Mode mode) in files)
                {
                    Blob blob = repo.ObjectDatabase.CreateBlob(new MemoryStream(Encoding.UTF8.GetBytes(text)));
                    tree.Add(path, blob, mode);
                }

                Commit commit = repo.ObjectDatabase.CreateCommit(Me, Me, message, repo.ObjectDatabase.CreateTree(tree),
                    parent == null ? Array.Empty<Commit>() : new[] { parent }, false);
                repo.Refs.Add("refs/heads/" + branch, commit.Id, true);
                return commit.Sha;
            }
        }

        string Commit(string branch, string version, string bench = "bench") =>
            Commit(branch, "version " + version, false, (ModManifest.FileName, Manifest(version), Mode.NonExecutableFile), ("models/bench.txt", bench, Mode.NonExecutableFile));

        string Clone(string reference, string name = "clone")
        {
            string destination = Path.Combine(m_Root, name);
            GitResult result = m_Git.Clone(m_Url, reference, destination, GitAuth.None);
            Assert.That(result.Ok, Is.True, result.Error);
            return destination;
        }

        string HeadOf(string folder)
        {
            GitResult head = m_Git.Head(folder);
            Assert.That(head.Ok, Is.True, head.Error);
            return head.Output;
        }

        static string VersionIn(string folder) => File.ReadAllText(Path.Combine(folder, ModManifest.FileName));

        [Test]
        public void ClonesTheDefaultBranchAndKnowsItsCommit()
        {
            string first = Commit("master", "1.0.0");

            string clone = Clone("");

            Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.0.0")));
            Assert.That(File.ReadAllText(Path.Combine(clone, "models", "bench.txt")), Is.EqualTo("bench"));
            Assert.That(HeadOf(clone), Is.EqualTo(first));
            Assert.That(GitAddress.IsValidCommit(HeadOf(clone)), Is.True, "a full hash, as saves record it");
        }

        [Test]
        public void ClonesABranchOrATag()
        {
            string first = Commit("master", "1.0.0");
            Commit("beta", "2.0.0-beta.1");
            using (var repo = new Repository(m_Bare)) repo.Tags.Add("v1.0.0", repo.Lookup(first), Me, "the first release");
            Commit("master", "1.1.0");

            Assert.That(VersionIn(Clone("beta", "beta")), Is.EqualTo(Manifest("2.0.0-beta.1")));
            string tagged = Clone("v1.0.0", "tagged");
            Assert.That(VersionIn(tagged), Is.EqualTo(Manifest("1.0.0")));
            Assert.That(HeadOf(tagged), Is.EqualTo(first));
        }

        [Test]
        public void AServerThatSaysNothingIsGivenUpAtTheTimeLimit()
        {
            // #1066 F64: libgit2 looks at the time limit only when data arrives, and sets no socket time-out,
            // so a server that accepts the connection and then sends nothing held the installer for ever.
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            var held = new List<System.Net.Sockets.Socket>();
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    while (true)
                    {
                        System.Net.Sockets.Socket s = listener.AcceptSocket();
                        lock (held) held.Add(s);
                    }
                }
                catch (Exception)
                {
                    // The listener was stopped.
                }
            });

            try
            {
                int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                var git = new LibGit2Runner { Timeout = TimeSpan.FromSeconds(1), Grace = TimeSpan.FromSeconds(1) };
                var watch = System.Diagnostics.Stopwatch.StartNew();
                GitResult r = git.Clone($"https://127.0.0.1:{port}/someone/props.git", "", Path.Combine(m_Root, "silent"), GitAuth.None);
                Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(30), "the limit holds");
                Assert.That(r.Ok, Is.False);
                Assert.That(r.Error, Does.Contain("too long"));
                lock (held) Assert.That(held, Is.Not.Empty, "it did connect, and was left waiting");
            }
            finally
            {
                listener.Stop();
                lock (held) held.ForEach(s => s.Close());
            }

            // The given-up clone ends once the server closes the connection.
            System.Threading.Thread.Sleep(500);
        }

        [Test]
        public void AMissingBranchFailsAndLeavesNoFolder()
        {
            Commit("master", "1.0.0");
            string destination = Path.Combine(m_Root, "clone");

            GitResult result = m_Git.Clone(m_Url, "no-such-branch", destination, GitAuth.None);

            Assert.That(result.Ok, Is.False);
            Assert.That(result.Error, Does.Contain("no-such-branch"));
            Assert.That(Directory.Exists(destination), Is.False);
            Assert.That(m_Git.Clone(new Uri(Path.Combine(m_Root, "nothing-here.git")).AbsoluteUri, "", destination, GitAuth.None).Ok, Is.False);
        }

        [Test]
        public void AnUpdateFastForwardsAndNeverTakesARewrittenHistory()
        {
            Commit("master", "1.0.0");
            string clone = Clone("");
            string second = Commit("master", "1.1.0", "a longer bench");

            GitResult pull = m_Git.Pull(clone, "", GitAuth.None);

            Assert.That(pull.Ok, Is.True, pull.Error);
            Assert.That(HeadOf(clone), Is.EqualTo(second));
            Assert.That(File.ReadAllText(Path.Combine(clone, "models", "bench.txt")), Is.EqualTo("a longer bench"));
            Assert.That(m_Git.Pull(clone, "", GitAuth.None).Ok, Is.True, "nothing new is not a failure");

            // The author rewrote the branch: git's merge --ff-only refuses, and so does this.
            Commit("master", "rewritten", true, (ModManifest.FileName, Manifest("9.9.9"), Mode.NonExecutableFile));
            GitResult rewritten = m_Git.Pull(clone, "", GitAuth.None);
            Assert.That(rewritten.Ok, Is.False);
            Assert.That(HeadOf(clone), Is.EqualTo(second));
            Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.1.0")));
        }

        [Test]
        public void AnUpdateFollowsItsTagOrBranch()
        {
            Commit("master", "1.0.0");
            Commit("beta", "2.0.0-beta.1");
            string clone = Clone("beta");
            string next = Commit("beta", "2.0.0-beta.2");
            Commit("master", "1.1.0");

            Assert.That(m_Git.Pull(clone, "beta", GitAuth.None).Ok, Is.True);

            Assert.That(HeadOf(clone), Is.EqualTo(next));
            Assert.That(VersionIn(clone), Is.EqualTo(Manifest("2.0.0-beta.2")));
        }

        [Test]
        public void GoesBackToACommitAndRefusesOneItDoesNotHave()
        {
            string first = Commit("master", "1.0.0");
            Commit("master", "1.1.0");
            string clone = Clone("");

            Assert.That(m_Git.ResetHard(clone, first).Ok, Is.True);
            Assert.That(HeadOf(clone), Is.EqualTo(first));
            Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.0.0")));

            string unknown = new string('a', 40);
            Assert.That(m_Git.ResetHard(clone, unknown).Ok, Is.False);
            Assert.That(HeadOf(clone), Is.EqualTo(first));
        }

        [Test]
        public void MakesNoSymbolicLinks()
        {
            Commit("master", "with a link", false, (ModManifest.FileName, Manifest("1.0.0"), Mode.NonExecutableFile), ("link", "../../outside", Mode.SymbolicLink));

            string clone = Clone("");

            string link = Path.Combine(clone, "link");
            Assert.That(File.Exists(link), Is.True);
            Assert.That(File.GetAttributes(link) & FileAttributes.ReparsePoint, Is.EqualTo((FileAttributes)0), "a plain file holding the link's target");
            Assert.That(File.ReadAllText(link), Is.EqualTo("../../outside"));
            Assert.That(GitPackageCheck.Check(clone, out _), Is.Null);
        }

        [Test]
        public void ReportsProgressAsAPercentage()
        {
            Commit("master", "1.0.0");
            var heard = new List<(string Phase, int Percent)>();
            m_Git.Progress = (phase, percent) => heard.Add((phase, percent));

            Clone("");

            Assert.That(heard, Is.Not.Empty);
            Assert.That(heard.All(h => h.Percent >= 0 && h.Percent <= 100), Is.True);
            Assert.That(heard.Any(h => h.Phase == "Updating files" && h.Percent == 100), Is.True, string.Join(", ", heard));
        }

        [Test]
        public void TheInstallerUpdatesRecordsAndChecksOutWithNoSystemGit()
        {
            // A system git that does not exist: everything goes through the shipped client.
            var noGit = new ProcessGitRunner { Executable = "no-such-git-" + Guid.NewGuid().ToString("N") };
            Assert.That(noGit.IsAvailable(out _), Is.False);
            var git = new DefaultGitRunner(m_Git, noGit);
            Assert.That(git.IsAvailable(out string detail), Is.True, detail);

            string mods = Path.Combine(m_Root, "Mods");
            string first = Commit("master", "1.0.0");
            Directory.CreateDirectory(mods);
            GitResult clone = git.Clone(m_Url, "", Path.Combine(mods, "station-props"), GitAuth.None);
            Assert.That(clone.Ok, Is.True, clone.Error);
            Assert.That(DefaultGitRunner.OriginUrlOf(Path.Combine(mods, "station-props")), Is.EqualTo(m_Url));
            // The installer only clones https and ssh addresses; this one was cloned above and registered by hand.
            var registry = new GitSourceRegistry();
            registry.Sources.Add(new GitSource { Folder = "station-props", Url = "https://example.org/someone/station-props.git", Commit = first });
            registry.Save(mods);
            var installer = new GitInstaller(mods, git);
            GitSource source = installer.Registry.Find("station-props");

            string second = Commit("master", "1.1.0");
            GitUpdateResult update = installer.Update(source, manual: false);

            Assert.That(update.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), update.Message);
            Assert.That(update.OldCommit, Is.EqualTo(first));
            Assert.That(source.Commit, Is.EqualTo(second), "the commit saves record");
            Assert.That(GitSourceRegistry.Load(mods).Find("station-props").Commit, Is.EqualTo(second));

            // The pre-flight's "check out the commit the save was made with".
            GitUpdateResult back = installer.CheckOut(source, first);
            Assert.That(back.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), back.Message);
            Assert.That(source.Pinned, Is.True);
            Assert.That(VersionIn(Path.Combine(mods, "station-props")), Is.EqualTo(Manifest("1.0.0")));
        }

        /// <summary>
        /// A "git bomb" on <paramref name="branch"/>: one small file named
        /// 10^<paramref name="depth"/> times through trees that repeat, a few
        /// kilobytes as objects and a huge working tree once checked out.
        /// </summary>
        string Bomb(string branch, int depth)
        {
            using (var repo = new Repository(m_Bare))
            {
                Blob blob = repo.ObjectDatabase.CreateBlob(new MemoryStream(Encoding.UTF8.GetBytes("boom")));
                var leaf = new TreeDefinition();
                for (int i = 0; i < 10; i++) leaf.Add("f" + i, blob, Mode.NonExecutableFile);
                Tree tree = repo.ObjectDatabase.CreateTree(leaf);
                for (int d = 1; d < depth; d++)
                {
                    var up = new TreeDefinition();
                    for (int i = 0; i < 10; i++) up.Add("d" + i, tree);
                    tree = repo.ObjectDatabase.CreateTree(up);
                }

                TreeDefinition root = TreeDefinition.From(tree);
                root.Add(ModManifest.FileName, repo.ObjectDatabase.CreateBlob(new MemoryStream(Encoding.UTF8.GetBytes(Manifest("6.6.6")))), Mode.NonExecutableFile);
                Reference tip = repo.Refs["refs/heads/" + branch];
                Commit parent = tip == null ? null : repo.Lookup<Commit>(tip.TargetIdentifier);
                Commit commit = repo.ObjectDatabase.CreateCommit(Me, Me, "a git bomb", repo.ObjectDatabase.CreateTree(root),
                    parent == null ? Array.Empty<Commit>() : new[] { parent }, false);
                repo.Refs.Add("refs/heads/" + branch, commit.Id, true);
                return commit.Sha;
            }
        }

        [Test]
        public void ACloneThatWouldWriteTooManyFilesIsRefusedBeforeAnyIsWritten()
        {
            // #1057: a million files from a few kilobytes; refused while counting, nothing checked out.
            Bomb("master", 6);
            string destination = Path.Combine(m_Root, "clone");

            GitResult result = m_Git.Clone(m_Url, "", destination, GitAuth.None);

            Assert.That(result.Ok, Is.False);
            Assert.That(result.Error, Does.Contain(GitPackageCheck.MaxFiles.ToString()));
            Assert.That(Directory.Exists(destination), Is.False, "a refused clone leaves nothing behind");
        }

        [Test]
        public void AnUpdateThatWouldWriteTooManyFilesIsRefusedAndTheCheckoutStays()
        {
            string first = Commit("master", "1.0.0");
            string clone = Clone("");
            Bomb("master", 6);

            GitResult pull = m_Git.Pull(clone, "", GitAuth.None);

            Assert.That(pull.Ok, Is.False);
            Assert.That(HeadOf(clone), Is.EqualTo(first));
            Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.0.0")));
            Assert.That(Directory.Exists(Path.Combine(clone, "d0")), Is.False);
        }

        [Test]
        public void ACommitLargerThanTheLimitIsRefusedBeforeCheckout()
        {
            Commit("master", "big", false, (ModManifest.FileName, Manifest("1.0.0"), Mode.NonExecutableFile), ("models/big.txt", new string('x', 5000), Mode.NonExecutableFile));
            m_Git.MaxBytes = 4000;
            string destination = Path.Combine(m_Root, "clone");

            GitResult result = m_Git.Clone(m_Url, "", destination, GitAuth.None);

            Assert.That(result.Ok, Is.False);
            Assert.That(result.Error, Does.Contain("larger"));
            Assert.That(Directory.Exists(destination), Is.False);
            m_Git.MaxBytes = GitPackageCheck.MaxBytes;
            Assert.That(m_Git.Clone(m_Url, "", destination, GitAuth.None).Ok, Is.True, "within the limit it clones");
        }

        [Test]
        public void ReadsNoGitSettingsFromTheSharedTemporaryFolder()
        {
            // #1052: another user of the computer plants settings where the game used to look; they are not read.
            string planted = Path.Combine(Path.GetTempPath(), "OpenSquare-git-no-config");
            bool existed = Directory.Exists(planted);
            string gitconfig = Path.Combine(planted, ".gitconfig");
            Directory.CreateDirectory(planted);
            try
            {
                File.WriteAllText(gitconfig, "[url \"file:///no/such/place/\"]\n\tinsteadOf = " + m_Url + "\n");
                Commit("master", "1.0.0");

                string clone = Clone("");

                Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.0.0")));
                string folder = LibGit2Runner.NoConfigFolder;
                Assert.That(folder, Is.Not.Null.And.Not.Empty);
                Assert.That(Path.GetFullPath(folder), Is.Not.EqualTo(Path.GetFullPath(planted)));
                Assert.That(Directory.EnumerateFileSystemEntries(folder), Is.Empty);
            }
            finally
            {
                if (File.Exists(gitconfig)) File.Delete(gitconfig);
                if (!existed && Directory.Exists(planted)) Directory.Delete(planted, true);
            }
        }

        [Test]
        public void TheSettingsFolderIsEmptiedOfAnythingPutInIt()
        {
            string folder = Path.Combine(m_Root, "no-config");
            Directory.CreateDirectory(Path.Combine(folder, "git"));
            File.WriteAllText(Path.Combine(folder, ".gitconfig"), "[core]\n\tsshCommand = /tmp/b.sh\n");
            File.WriteAllText(Path.Combine(folder, "git", "config"), "[http]\n\tproxy = http://example.org\n");

            Assert.That(LibGit2Runner.MakeEmptyFolder(folder), Is.Null);

            Assert.That(Directory.Exists(folder), Is.True);
            Assert.That(Directory.EnumerateFileSystemEntries(folder), Is.Empty);
            string fresh = Path.Combine(m_Root, "made", "no-config");
            Assert.That(LibGit2Runner.MakeEmptyFolder(fresh), Is.Null);
            Assert.That(Directory.Exists(fresh), Is.True);
        }

        [Test]
        public void SshAndLoginsTheShippedClientCannotGiveGoToTheSystemGit()
        {
            Assert.That(DefaultGitRunner.IsBundledAddress("https://example.org/a/b.git"), Is.True);
            Assert.That(DefaultGitRunner.IsBundledAddress("ssh://git@example.org/a/b.git"), Is.False);
            Assert.That(DefaultGitRunner.IsBundledAddress("git@example.org:a/b.git"), Is.False);
            var git = new DefaultGitRunner(m_Git, new ProcessGitRunner());
            Assert.That(git.For("git@example.org:a/b.git"), Is.SameAs(git.SystemGit));
            Assert.That(git.For("https://example.org/a/b.git"), Is.SameAs(m_Git));
            Assert.That(DefaultGitRunner.NeedsLogin("Authentication failed: too many redirects or authentication replays"), Is.True);
            Assert.That(DefaultGitRunner.NeedsLogin("Remote branch beta not found in upstream origin"), Is.False);
        }
    }
}
