using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Several packages in one git repository (#921): the <c>packages.toml</c>
    /// layout and its refusals, install and update with several packages,
    /// adding and removing one, the C# and signing-key refusals, finding a
    /// package's repository, and <c>replaces</c>: the manifest key, the
    /// catalog's old keys and the save pre-flight. Git is faked.
    /// </summary>
    public class GitMultiPackageTests
    {
        const string Url = "https://example.org/someone/someone-mods.git";
        const string OneDir = "packages/someone.bridges";
        const string TwoDir = "packages/someone.stations";

        string m_Root;
        string m_Mods;
        TreeGit m_Git;
        GitInstaller m_Installer;

        [SetUp]
        public void SetUp()
        {
            m_Root = Path.Combine(Path.GetTempPath(), "os-multipkg-" + Guid.NewGuid().ToString("N"));
            m_Mods = Path.Combine(m_Root, "Mods");
            Directory.CreateDirectory(m_Mods);
            m_Git = new TreeGit();
            m_Installer = new GitInstaller(m_Mods, m_Git);
        }

        [TearDown]
        public void TearDown()
        {
            if (!Directory.Exists(m_Root)) return;
            foreach (string f in Directory.GetFiles(m_Root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(m_Root, true);
        }

        static string Manifest(string id, string version, string extra = "") => $"id = \"{id}\"\nversion = \"{version}\"\n{extra}\n";

        static string List(params string[] folders) => "packages = [" + string.Join(", ", folders.Select(f => "\"" + f + "\"")) + "]\n";

        /// <summary>A repository with two packages, and folders that are not packages (tools, CI), one with a manifest of its own.</summary>
        static Dictionary<string, string> TwoPackages(string version = "1.0.0", string twoExtra = "") => new Dictionary<string, string>
        {
            [GitPackageLayout.FileName] = List(OneDir, TwoDir),
            [OneDir + "/" + ModManifest.FileName] = Manifest("someone.bridges", version),
            [OneDir + "/assets/readme.txt"] = "bridges",
            [TwoDir + "/" + ModManifest.FileName] = Manifest("someone.stations", version, twoExtra),
            ["tools/generate.py"] = "print('hello')",
            ["tools/" + ModManifest.FileName] = Manifest("someone.tools", "1.0.0"),
            [".forgejo/workflows/check.yml"] = "name: Check",
        };

        List<ModPackage> Installed() => ModPackage.OpenFolder(m_Mods);

        string[] InstalledIds()
        {
            List<ModPackage> found = Installed();
            try
            {
                return found.Select(p => p.Id + " " + p.Version).OrderBy(s => s, StringComparer.Ordinal).ToArray();
            }
            finally
            {
                found.ForEach(p => p.Dispose());
            }
        }

        // ---------- packages.toml ----------

        [Test]
        public void ReadsTheListOfPackageFolders()
        {
            Assert.That(GitPackageLayout.Parse(List(OneDir, TwoDir)), Is.EqualTo(new[] { OneDir, TwoDir }));
            Assert.That(GitPackageLayout.Parse("# comment\npackages = [\"./a.b/\", \"c_d/e-f\"]\n"), Is.EqualTo(new[] { "a.b", "c_d/e-f" }));
        }

        [TestCase("packages = []", "no packages")]
        [TestCase("other = 1", "needs a list")]
        [TestCase("packages = \"a\"", "must be a list")]
        [TestCase("packages = [1]", "must be a list")]
        [TestCase("packages = [\"../outside\"]", "..")]
        [TestCase("packages = [\"a/../../b\"]", "..")]
        [TestCase("packages = [\"/etc\"]", "absolute")]
        [TestCase("packages = [\"C:/Windows\"]", "absolute")]
        [TestCase("packages = [\"a\\\\b\"]", "forward slashes")]
        [TestCase("packages = [\".git\"]", "plain folder")]
        [TestCase("packages = [\"a/.hidden\"]", "plain folder")]
        [TestCase("packages = [\"a b\"]", "plain folder")]
        [TestCase("packages = [\"\"]", "empty")]
        [TestCase("packages = [\".\"]", "plain folder")]
        [TestCase("packages = [\"a\", \"A\"]", "twice")]
        [TestCase("packages = [\"a\", \"a/b\"]", "inside")]
        [TestCase("packages = [\"a/b\", \"a\"]", "inside")]
        [TestCase("packages = [\"a/b/c/d/e/f/g/h/i\"]", "deep")]
        [TestCase("packages = [", "packages.toml")]
        public void RefusesABadList(string toml, string reason)
        {
            ModException e = Assert.Throws<ModException>(() => GitPackageLayout.Parse(toml));
            Assert.That(e.Message, Does.Contain(reason));
        }

        [Test]
        public void ARepositoryHoldsOnePackageOrAListNeverBothOrNeither()
        {
            string repo = Path.Combine(m_Root, "repo");
            Directory.CreateDirectory(repo);
            Assert.That(GitPackageLayout.Read(repo, out _), Does.Contain("not a package"), "neither");

            File.WriteAllText(Path.Combine(repo, ModManifest.FileName), Manifest("a.b", "1.0.0"));
            Assert.That(GitPackageLayout.Read(repo, out List<string> folders), Is.Null);
            Assert.That(folders, Is.EqualTo(new[] { string.Empty }), "the repository is the package, as before");

            File.WriteAllText(Path.Combine(repo, GitPackageLayout.FileName), List("one"));
            Assert.That(GitPackageLayout.Read(repo, out _), Does.Contain("both"));
            File.Delete(Path.Combine(repo, ModManifest.FileName));
            Assert.That(GitPackageLayout.Read(repo, out _), Does.Contain("not a folder"));
            Directory.CreateDirectory(Path.Combine(repo, "one"));
            Assert.That(GitPackageLayout.Read(repo, out _), Does.Contain("has no " + ModManifest.FileName));
            File.WriteAllText(Path.Combine(repo, "one", ModManifest.FileName), Manifest("a.one", "1.0.0"));
            Assert.That(GitPackageLayout.Read(repo, out folders), Is.Null);
            Assert.That(folders, Is.EqualTo(new[] { "one" }));
            Assert.That(GitPackageLayout.PackageFolders(repo), Is.EqualTo(new[] { Path.Combine(repo, "one") }));
        }

        // ---------- Install ----------

        [Test]
        public void InstallsEveryListedPackageAndNothingElse()
        {
            m_Git.Push(TwoPackages());
            GitInstallResult result = m_Installer.Install(Url, "");
            Assert.That(result.Success, Is.True, result.Error);
            Assert.That(result.Manifests.Select(m => m.Id), Is.EqualTo(new[] { "someone.bridges", "someone.stations" }));
            Assert.That(result.Manifest.Id, Is.EqualTo("someone.bridges"));
            Assert.That(m_Installer.Registry.Sources.Single().Folder, Is.EqualTo("someone-mods"), "one repository, one clone, one entry");

            List<ModPackage> found = Installed();
            try
            {
                Assert.That(found.Select(p => p.Id), Is.EquivalentTo(new[] { "someone.bridges", "someone.stations" }), "tools/ and .forgejo/ never load");
                foreach (ModPackage p in found)
                {
                    Assert.That(m_Installer.SourceOf(p.Location), Is.SameAs(result.Source), "found by walking up from " + p.Location);
                }

                Assert.That(found.Single(p => p.Id == "someone.bridges").ListFiles(), Is.EqualTo(new[] { "assets/readme.txt", ModManifest.FileName }));

                // #586's save pin: each package records the repository's address and commit.
                ModGitRecord record = ModGitRecord.From(found, GitSourceRegistry.Load(m_Mods), m_Mods);
                Assert.That(record.Entries.OrderBy(e => e.Id, StringComparer.Ordinal), Is.EqualTo(new[]
                {
                    ("someone.bridges", Url, m_Git.Latest),
                    ("someone.stations", Url, m_Git.Latest),
                }));
            }
            finally
            {
                found.ForEach(p => p.Dispose());
            }
        }

        [Test]
        public void RefusesARepositoryWithBothOrNeitherOrABadPackage()
        {
            Dictionary<string, string> both = TwoPackages();
            both[ModManifest.FileName] = Manifest("someone.root", "1.0.0");
            m_Git.Push(both);
            Assert.That(m_Installer.Install(Url, "").Error, Does.Contain("both"));

            m_Git.Push(new Dictionary<string, string> { ["readme.md"] = "hello" });
            Assert.That(m_Installer.Install(Url, "").Error, Does.Contain(GitPackageLayout.FileName));

            Dictionary<string, string> broken = TwoPackages();
            broken[TwoDir + "/" + ModManifest.FileName] = "id = \"Not An Id\"\nversion = \"1\"\n";
            m_Git.Push(broken);
            Assert.That(m_Installer.Install(Url, "").Error, Does.Contain(TwoDir));

            Dictionary<string, string> twins = TwoPackages();
            twins[TwoDir + "/" + ModManifest.FileName] = Manifest("someone.bridges", "1.0.0");
            m_Git.Push(twins);
            Assert.That(m_Installer.Install(Url, "").Error, Does.Contain("someone.bridges"));

            Dictionary<string, string> outside = TwoPackages();
            outside[GitPackageLayout.FileName] = List(OneDir, "../escape");
            m_Git.Push(outside);
            Assert.That(m_Installer.Install(Url, "").Error, Does.Contain(".."));

            Dictionary<string, string> lfs = TwoPackages();
            lfs["tools/big.bin"] = "version https://git-lfs.github.com/spec/v1\noid sha256:abc\nsize 9\n";
            m_Git.Push(lfs);
            Assert.That(m_Installer.Install(Url, "").Error, Does.Contain("LFS"), "the whole tree is checked, not only the packages");

            Assert.That(m_Installer.Registry.Sources, Is.Empty);
            Assert.That(Directory.GetDirectories(m_Mods), Is.Empty);
        }

        // ---------- Updates ----------

        [Test]
        public void AnUpdateAddsAndRemovesPackages()
        {
            m_Git.Push(TwoPackages());
            GitSource source = m_Installer.Install(Url, "").Source;

            const string ThreeDir = "packages/someone.trams";
            Dictionary<string, string> next = TwoPackages("1.1.0");
            next[GitPackageLayout.FileName] = List(OneDir, ThreeDir);
            next.Remove(TwoDir + "/" + ModManifest.FileName);
            next[ThreeDir + "/" + ModManifest.FileName] = Manifest("someone.trams", "0.1.0");
            m_Git.Push(next);

            GitUpdateResult r = m_Installer.Update(source, manual: false);
            Assert.That(r.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), r.Message);
            Assert.That(r.Message, Does.Contain("someone.trams 0.1.0"));
            Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.bridges 1.1.0", "someone.trams 0.1.0" }), "stations is gone, trams is new");
            Assert.That(m_Installer.Registry.Sources.Single().Commit, Is.EqualTo(m_Git.Latest));
        }

        [Test]
        public void ARepositoryThatWasOnePackageCanBecomeSeveral()
        {
            m_Git.Push(new Dictionary<string, string> { [ModManifest.FileName] = Manifest("someone.private", "0.3.0") });
            GitSource source = m_Installer.Install(Url, "").Source;
            Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.private 0.3.0" }));

            m_Git.Push(TwoPackages());
            Assert.That(m_Installer.Update(source, manual: false).Outcome, Is.EqualTo(GitUpdateOutcome.Updated));
            Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.bridges 1.0.0", "someone.stations 1.0.0" }));
        }

        [Test]
        public void AutomaticUpdatesNeverAddCodeToAnyPackage()
        {
            m_Git.Push(TwoPackages());
            GitSource source = m_Installer.Install(Url, "").Source;
            string good = m_Git.Latest;

            m_Git.Push(TwoPackages("1.1.0", "kind = [\"assets\", \"csharp\"]\napi = \"1\""));
            GitUpdateResult r = m_Installer.Update(source, manual: false);
            Assert.That(r.Outcome, Is.EqualTo(GitUpdateOutcome.Refused));
            Assert.That(r.Message, Does.Contain("someone.stations"));
            Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.bridges 1.0.0", "someone.stations 1.0.0" }), "the whole update is undone, the other package too");
            Assert.That(m_Installer.Registry.Sources.Single().Commit, Is.EqualTo(good));

            GitUpdateResult byHand = m_Installer.Update(source, manual: true);
            Assert.That(byHand.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), byHand.Message);
            Assert.That(InstalledIds(), Has.Member("someone.stations 1.1.0"));
        }

        [Test]
        public void ANewPackageMayBringCodeInAnAutomaticUpdate()
        {
            m_Git.Push(TwoPackages());
            GitSource source = m_Installer.Install(Url, "").Source;

            // It arrives switched off, as every new package does, and its C# still needs the player's trust to run.
            Dictionary<string, string> added = TwoPackages("1.1.0");
            added[GitPackageLayout.FileName] = List(OneDir, TwoDir, "plugins/someone.heavy");
            added["plugins/someone.heavy/" + ModManifest.FileName] = Manifest("someone.heavy", "1.0.0", "kind = [\"csharp\"]\napi = \"1\"");
            m_Git.Push(added);
            GitUpdateResult r = m_Installer.Update(source, manual: false);
            Assert.That(r.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), r.Message);
            Assert.That(InstalledIds(), Has.Member("someone.heavy 1.0.0"));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ARenameMayNotChangeTheKey()
        {
            ModSigningKey author = ModSigningKey.Generate("Author", 2048);
            ModSigningKey stranger = ModSigningKey.Generate("Stranger", 2048);
            m_Git.Push(Signed(TwoPackages(), TwoDir, author));
            GitSource source = m_Installer.Install(Url, "").Source;

            // stations becomes stations2: removed, and a new package added.
            const string RenamedDir = "packages/someone.stations2";
            Dictionary<string, string> Renamed(string version)
            {
                Dictionary<string, string> files = TwoPackages(version);
                files.Remove(TwoDir + "/" + ModManifest.FileName);
                files[GitPackageLayout.FileName] = List(OneDir, RenamedDir);
                files[RenamedDir + "/" + ModManifest.FileName] = Manifest("someone.stations2", version);
                return files;
            }

            m_Git.Push(Signed(Renamed("1.1.0"), RenamedDir, stranger));
            GitUpdateResult r = m_Installer.Update(source, manual: true);
            Assert.That(r.Outcome, Is.EqualTo(GitUpdateOutcome.Refused), "even by hand");
            Assert.That(r.Message, Does.Contain("someone.stations2"));
            Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.bridges 1.0.0", "someone.stations 1.0.0" }));

            m_Git.Push(Renamed("1.2.0"));
            Assert.That(m_Installer.Update(source, manual: true).Outcome, Is.EqualTo(GitUpdateOutcome.Refused), "nor an unsigned one");

            m_Git.Push(Signed(Renamed("1.3.0"), RenamedDir, author));
            GitUpdateResult same = m_Installer.Update(source, manual: false);
            Assert.That(same.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), same.Message);
            Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.bridges 1.3.0", "someone.stations2 1.3.0" }));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void AnUpdateMayNotChangeTheKeyOfAnyPackage()
        {
            ModSigningKey author = ModSigningKey.Generate("Author", 2048);
            ModSigningKey stranger = ModSigningKey.Generate("Stranger", 2048);
            m_Git.Push(Signed(TwoPackages(), TwoDir, author));
            GitSource source = m_Installer.Install(Url, "").Source;

            m_Git.Push(Signed(TwoPackages("1.1.0"), TwoDir, author));
            Assert.That(m_Installer.Update(source, manual: false).Outcome, Is.EqualTo(GitUpdateOutcome.Updated), "the same key: fine");

            m_Git.Push(Signed(TwoPackages("1.2.0"), TwoDir, stranger));
            GitUpdateResult r = m_Installer.Update(source, manual: true);
            Assert.That(r.Outcome, Is.EqualTo(GitUpdateOutcome.Refused), "even by hand");
            Assert.That(r.Message, Does.Contain("someone.stations"));
            Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.bridges 1.1.0", "someone.stations 1.1.0" }));

            m_Git.Push(TwoPackages("1.3.0"));
            Assert.That(m_Installer.Update(source, manual: true).Outcome, Is.EqualTo(GitUpdateOutcome.Refused), "nor one that drops the signature");
        }

        /// <summary>The repository at <paramref name="version"/> without the stations package.</summary>
        static Dictionary<string, string> WithoutStations(string version)
        {
            Dictionary<string, string> files = TwoPackages(version);
            files.Remove(TwoDir + "/" + ModManifest.FileName);
            files[GitPackageLayout.FileName] = List(OneDir);
            return files;
        }

        [Test]
        public void APackageDroppedInOneUpdateCannotComeBackUnsignedInALaterOne()
        {
            // #1066 F65: only the commit before was compared with the commit after, so a signed package
            // could be removed in one update and come back unsigned, under the same id, in the next.
            ModSigningKey author = ModSigningKey.Generate("Author", 2048);
            m_Git.Push(Signed(TwoPackages(), TwoDir, author));
            GitSource source = m_Installer.Install(Url, "").Source;
            Assert.That(source.SignedBy.Keys, Has.Member("someone.stations"));

            m_Git.Push(WithoutStations("1.1.0"));
            GitUpdateResult dropped = m_Installer.Update(source, manual: false);
            Assert.That(dropped.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), "a package may go");

            // A later game start: the key is read back from git-sources.toml.
            var later = new GitInstaller(m_Mods, m_Git);
            GitSource again = later.Registry.Sources.Single();
            Assert.That(again.SignedBy.Keys, Has.Member("someone.stations"), "kept after the package went");
            m_Git.Push(TwoPackages("1.2.0"));
            GitUpdateResult back = later.Update(again, manual: true);
            Assert.That(back.Outcome, Is.EqualTo(GitUpdateOutcome.Refused), "even by hand");
            Assert.That(back.Message, Does.Contain("someone.stations"));
            Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.bridges 1.1.0" }));

            ModSigningKey stranger = ModSigningKey.Generate("Stranger", 2048);
            m_Git.Push(Signed(TwoPackages("1.3.0"), TwoDir, stranger));
            Assert.That(later.Update(again, manual: true).Outcome, Is.EqualTo(GitUpdateOutcome.Refused), "nor with another key");

            m_Git.Push(Signed(TwoPackages("1.4.0"), TwoDir, author));
            GitUpdateResult welcome = later.Update(again, manual: false);
            Assert.That(welcome.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), welcome.Message);
            Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.bridges 1.4.0", "someone.stations 1.4.0" }));
        }

        [Test]
        public void AnInstallFromBeforeStartsItsKeyRecordAtTheNextUpdate()
        {
            ModSigningKey author = ModSigningKey.Generate("Author", 2048);
            m_Git.Push(Signed(TwoPackages(), TwoDir, author));
            GitSource source = m_Installer.Install(Url, "").Source;

            // git-sources.toml as an older game wrote it: no signed_by.
            source.SignedBy.Clear();
            m_Installer.SetPinned(source, false);
            Assert.That(File.ReadAllText(Path.Combine(m_Mods, GitSourceRegistry.FileName)), Does.Not.Contain("signed_by"));

            var later = new GitInstaller(m_Mods, m_Git);
            m_Git.Push(WithoutStations("1.1.0"));
            Assert.That(later.Update(later.Registry.Sources.Single(), manual: false).Outcome, Is.EqualTo(GitUpdateOutcome.Updated));
            Assert.That(GitSourceRegistry.Load(m_Mods).Sources.Single().SignedBy.Keys, Has.Member("someone.stations"), "recorded from what was installed");
        }

        [Test]
        public void TheRegistryKeepsEachPackagesKey()
        {
            string fp = new string('a', 64);
            var registry = new GitSourceRegistry();
            var source = new GitSource { Folder = "mods", Url = Url };
            source.SignedBy["someone.stations"] = fp;
            registry.Sources.Add(source);
            GitSourceRegistry back = GitSourceRegistry.Parse(registry.ToToml());
            Assert.That(back.Sources.Single().SignedBy["someone.stations"], Is.EqualTo(fp));

            string edited = "[mods]\nurl = \"" + Url + "\"\nsigned_by = [\"someone.a " + fp + "\", \"someone.b not-a-key\", \"Not An Id " + fp + "\", \"someone.c\", 7]\n";
            Assert.That(GitSourceRegistry.Parse(edited).Sources.Single().SignedBy.Keys, Is.EqualTo(new[] { "someone.a" }), "only well-formed entries are read");
        }

        [Test]
        public void CheckingOutASavesCommitKeepsTheSigningKey()
        {
            // #1066 F96: the pre-flight's "Check out" skipped the key check updates make, even by hand.
            ModSigningKey author = ModSigningKey.Generate("Author", 2048);
            ModSigningKey stranger = ModSigningKey.Generate("Stranger", 2048);
            m_Git.Push(Signed(TwoPackages(), TwoDir, author));
            GitSource source = m_Installer.Install(Url, "").Source;
            string good = m_Git.Latest;
            m_Git.Push(Signed(TwoPackages("1.1.0"), TwoDir, stranger));
            string foreign = m_Git.Latest;
            m_Git.Push(TwoPackages("1.2.0"));
            string unsigned = m_Git.Latest;
            m_Git.Push(Signed(TwoPackages("1.3.0"), TwoDir, author));
            string same = m_Git.Latest;

            foreach (string commit in new[] { foreign, unsigned })
            {
                GitUpdateResult r = m_Installer.CheckOut(source, commit);
                Assert.That(r.Outcome, Is.EqualTo(GitUpdateOutcome.Refused), r.Message);
                Assert.That(r.Message, Does.Contain("someone.stations"));
                Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.bridges 1.0.0", "someone.stations 1.0.0" }));
                Assert.That(source.Commit, Is.EqualTo(good));
                Assert.That(source.Pinned, Is.False);
            }

            GitUpdateResult ok = m_Installer.CheckOut(source, same);
            Assert.That(ok.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), ok.Message);
            Assert.That(source.Pinned, Is.True);
            Assert.That(InstalledIds(), Is.EqualTo(new[] { "someone.bridges 1.3.0", "someone.stations 1.3.0" }));
        }

        /// <summary>The repository's files with the package in <paramref name="folder"/> signed by <paramref name="key"/>.</summary>
        Dictionary<string, string> Signed(Dictionary<string, string> files, string folder, ModSigningKey key)
        {
            string temp = Path.Combine(m_Root, "sign-" + Guid.NewGuid().ToString("N"));
            string prefix = folder + "/";
            foreach (KeyValuePair<string, string> f in files.Where(f => f.Key.StartsWith(prefix, StringComparison.Ordinal)))
            {
                string path = Path.Combine(temp, f.Key.Substring(prefix.Length).Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, f.Value);
            }

            ModSigning.SignFolder(temp, key);
            var result = new Dictionary<string, string>(files);
            result[prefix + ModSigning.FileName] = File.ReadAllText(Path.Combine(temp, ModSigning.FileName));
            return result;
        }

        // ---------- Finding a package's repository ----------

        [Test]
        public void WalksUpFromAPackageToItsRepository()
        {
            string Folder(params string[] parts) => Path.Combine(new[] { m_Mods }.Concat(parts).ToArray());
            Assert.That(GitInstaller.SourceFolderOf(m_Mods, Folder("repo")), Is.EqualTo("repo"));
            Assert.That(GitInstaller.SourceFolderOf(m_Mods, Folder("repo", "packages", "a.b")), Is.EqualTo("repo"));
            Assert.That(GitInstaller.SourceFolderOf(m_Mods, Folder("repo", "packages", "a.b") + Path.DirectorySeparatorChar), Is.EqualTo("repo"));
            Assert.That(GitInstaller.SourceFolderOf(m_Mods, m_Mods), Is.Null, "the content folder itself");
            Assert.That(GitInstaller.SourceFolderOf(m_Mods, Path.Combine(m_Root, "elsewhere", "repo")), Is.Null);
            Assert.That(GitInstaller.SourceFolderOf(m_Mods, m_Mods + "-other" + Path.DirectorySeparatorChar + "repo"), Is.Null, "a folder whose name starts the same");
            Assert.That(GitInstaller.SourceFolderOf(m_Mods, "memory:a.b"), Is.Null);
            Assert.That(m_Installer.SourceOf(Folder("not-from-git", "x")), Is.Null);
        }

        // ---------- replaces ----------

        [Test]
        public void AManifestNamesThePackagesItReplaces()
        {
            ModManifest m = ModManifest.Parse(Manifest("someone.bridges", "1.0.0", "replaces = [\"someone.private\", \"someone.old\", \"someone.private\"]"));
            Assert.That(m.Replaces, Is.EqualTo(new[] { "someone.private", "someone.old" }));
            Assert.That(ModManifest.Parse(Manifest("someone.bridges", "1.0.0")).Replaces, Is.Empty);
            Assert.That(ModManifest.Parse(Manifest("core.city", "1.0.0", "replaces = [\"core.europe-starter\"]")).Replaces, Is.EqualTo(new[] { "core.europe-starter" }));

            Assert.That(Assert.Throws<ModException>(() => ModManifest.Parse(Manifest("someone.bridges", "1.0.0", "replaces = [\"someone.bridges\"]"))).Message, Does.Contain("itself"));
            Assert.That(Assert.Throws<ModException>(() => ModManifest.Parse(Manifest("someone.bridges", "1.0.0", "replaces = [\"core.city\"]"))).Message, Does.Contain("core.city"));
            Assert.That(Assert.Throws<ModException>(() => ModManifest.Parse(Manifest("someone.bridges", "1.0.0", "replaces = [\"Not An Id\"]"))).Message, Does.Contain("not a valid package id"));
            Assert.Throws<ModException>(() => ModManifest.Parse(Manifest("someone.bridges", "1.0.0", "replaces = [1]")));
        }

        static ModPackage WithAssets(string id, string manifestExtra, params string[] assets)
        {
            var files = new Dictionary<string, string>();
            foreach (string a in assets)
            {
                files[$"assets/{a}/asset.toml"] = $"id = \"{a}\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 1\n";
                files[$"assets/{a}/model.glb"] = "x";
            }

            return ModPackage.FromMemory(Manifest(id, "1.0.0", manifestExtra), files);
        }

        [Test]
        public void ASavesOldAssetKeysFindTheReplacingPackagesAssets()
        {
            using ModPackage bridges = WithAssets("someone.bridges", "replaces = [\"someone.private\"]", "tejo", "arouca");
            using ModPackage stations = WithAssets("someone.stations", "replaces = [\"someone.private\"]", "tejo", "oriente");
            var errors = new List<string>();
            AssetCatalog c = AssetCatalog.Build(new[] { bridges, stations }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));

            uint oldTejo = AssetCatalog.KeyOf("someone.private/tejo");
            CatalogAsset tejo = c.Find("someone.bridges/tejo");
            Assert.That(c.Find(oldTejo), Is.SameAs(tejo), "the first package in load order takes an asset id both have");
            Assert.That(c.Canonical(oldTejo), Is.EqualTo(tejo.Key), "a save's key becomes the new one as it loads");
            Assert.That(c.Find("someone.private/tejo"), Is.SameAs(tejo));
            Assert.That(c.Find(AssetCatalog.KeyOf("someone.private/oriente")), Is.SameAs(c.Find("someone.stations/oriente")));
            Assert.That(c.Find(AssetCatalog.KeyOf("someone.private/gone")), Is.Null, "no asset of that id: still missing");
            Assert.That(c.Canonical(AssetCatalog.KeyOf("someone.private/gone")), Is.EqualTo(AssetCatalog.KeyOf("someone.private/gone")));
            Assert.That(c.Canonical(tejo.Key), Is.EqualTo(tejo.Key));
            Assert.That(c.Canonical(0), Is.EqualTo(0u));
            Assert.That(c.Aliases.Keys, Is.EqualTo(new[] { "someone.private/arouca", "someone.private/oriente", "someone.private/tejo" }));
            Assert.That(c.All.Count, Is.EqualTo(4), "aliases are not assets of their own");

            // Built again, in the same order: the same mapping (every machine in a multiplayer game agrees).
            AssetCatalog again = AssetCatalog.Build(new[] { bridges, stations });
            Assert.That(again.Aliases.Select(kv => kv.Key + "=" + kv.Value.FullId), Is.EqualTo(c.Aliases.Select(kv => kv.Key + "=" + kv.Value.FullId)));
        }

        [Test]
        public void TheOldPackageWinsWhileItIsLoaded()
        {
            using ModPackage old = WithAssets("someone.private", "", "tejo");
            using ModPackage bridges = WithAssets("someone.bridges", "replaces = [\"someone.private\"]", "tejo");
            AssetCatalog c = AssetCatalog.Build(new[] { bridges, old });
            uint oldTejo = AssetCatalog.KeyOf("someone.private/tejo");
            Assert.That(c.Find(oldTejo), Is.SameAs(c.Find("someone.private/tejo")));
            Assert.That(c.Find(oldTejo).Package, Is.SameAs(old));
            Assert.That(c.Canonical(oldTejo), Is.EqualTo(oldTejo));
            Assert.That(c.Aliases, Is.Empty);
        }

        [Test]
        public void ASaveOfTheOldPackageLoadsTheReplacingOnes()
        {
            var game = new SemVersion(0, 1, 0);
            string[] apis = { "1" };
            var record = new ModSetRecord(new[] { ("core.base", new SemVersion(1, 0, 0)), ("someone.private", new SemVersion(0, 3, 0)) });
            var installed = new List<ModPackage>
            {
                ModPackage.FromMemory(Manifest("core.base", "1.0.0")),
                WithAssets("someone.stations", "replaces = [\"someone.private\"]", "oriente"),
                WithAssets("someone.bridges", "replaces = [\"someone.private\"]", "tejo", "arouca"),
                ModPackage.FromMemory(Manifest("someone.unrelated", "1.0.0")),
            };
            try
            {
                // The city placed someone.private/tejo (and an asset no package has): only bridges, which holds tejo, loads.
                uint[] placed = { AssetCatalog.KeyOf("someone.private/tejo"), AssetCatalog.KeyOf("someone.private/gone") };
                ModPreflightResult r = ModPreflight.ForSave(record, installed, null, game, apis, assetKeys: placed);
                Assert.That(r.RecommendedRequests.Select(q => q.Id), Is.EqualTo(new[] { "core.base", "someone.bridges" }));
                ModSaveChange change = r.SaveChanges.Single();
                Assert.That(change.Id, Is.EqualTo("someone.private"));
                Assert.That(change.ReplacedBy, Is.EqualTo(new[] { "someone.bridges" }));
                Assert.That(change.Meaning, Does.Contain("someone.bridges"));

                ModPreflightResult none = ModPreflight.ForSave(record, installed, null, game, apis, assetKeys: new uint[0]);
                Assert.That(none.RecommendedRequests.Select(q => q.Id), Is.EqualTo(new[] { "core.base" }), "the city used nothing of it");
                Assert.That(none.SaveChanges.Single().ReplacedBy, Is.Null);

                ModPreflightResult unknown = ModPreflight.ForSave(record, installed, null, game, apis);
                Assert.That(unknown.RecommendedRequests.Select(q => q.Id), Is.EqualTo(new[] { "core.base", "someone.bridges", "someone.stations" }),
                    "a save that does not say which assets it uses: every replacing package");
            }
            finally
            {
                installed.ForEach(p => p.Dispose());
            }
        }

        [Test]
        public void ASaveKeepsTheAssetKeysItUses()
        {
            var usage = new ModContentUsage();
            usage.AddBuilding("a.homes");
            usage.AddAsset(7);
            usage.AddAsset(3);
            usage.AddAsset(7);
            usage.AddAsset(0);
            var stream = new MemoryStream();
            usage.Write(new BinaryWriter(stream));
            var file = new Core.Saving.SaveFile();
            file.Chunks.Add(new Core.Saving.SaveChunk(ModContentUsage.ChunkId, ModContentUsage.Version, stream.ToArray()));
            ModContentUsage back = ModContentUsage.FromSave(file);
            Assert.That(back.HasAssetKeys, Is.True);
            Assert.That(back.AssetKeys, Is.EqualTo(new uint[] { 3, 7 }));
            Assert.That(back.Of("a.homes"), Is.EqualTo((1, 0)));
            Assert.That(ModContentUsage.AssetKeysOf(file), Is.EqualTo(new uint[] { 3, 7 }));

            // Version 1 had counts only: the keys come from the placed assets' own section.
            var old = new MemoryStream();
            var w = new BinaryWriter(old);
            w.Write(1);
            w.Write("a.homes");
            w.Write(1);
            w.Write(0);
            var placed = new MemoryStream();
            var p = new BinaryWriter(placed);
            p.Write(3); // next id
            p.Write(2);
            foreach ((uint key, string id) in new[] { (11u, "someone.private/tejo"), (5u, "someone.private/arouca") })
            {
                p.Write(42UL);
                p.Write(1);
                p.Write(key);
                p.Write(id);
                p.Write(1f);
                p.Write(2f);
                p.Write(90f);
            }

            var older = new Core.Saving.SaveFile();
            older.Chunks.Add(new Core.Saving.SaveChunk(ModContentUsage.ChunkId, 1, old.ToArray()));
            older.Chunks.Add(new Core.Saving.SaveChunk(ModContentUsage.PlacedChunkId, 1, placed.ToArray()));
            Assert.That(ModContentUsage.FromSave(older).HasAssetKeys, Is.False);
            Assert.That(ModContentUsage.AssetKeysOf(older), Is.EqualTo(new uint[] { 5, 11 }));

            var broken = new Core.Saving.SaveFile();
            broken.Chunks.Add(new Core.Saving.SaveChunk(ModContentUsage.PlacedChunkId, 1, BitConverter.GetBytes(0L)));
            Assert.That(ModContentUsage.AssetKeysOf(broken), Is.Empty);
            var hostile = new Core.Saving.SaveFile();
            hostile.Chunks.Add(new Core.Saving.SaveChunk(ModContentUsage.PlacedChunkId, 1, new byte[] { 0, 0, 0, 0, 255, 255, 255, 127 }));
            Assert.That(ModContentUsage.AssetKeysOf(hostile), Is.Null);
            Assert.That(ModContentUsage.AssetKeysOf(new Core.Saving.SaveFile()), Is.Null);
        }

        /// <summary>One branch of commits with nested folders; clone and pull take the latest, reset any known commit.</summary>
        sealed class TreeGit : IGitRunner
        {
            readonly List<string> m_Commits = new List<string>();
            readonly List<Dictionary<string, string>> m_Files = new List<Dictionary<string, string>>();

            public string Latest => m_Commits.Last();

            public void Push(Dictionary<string, string> files)
            {
                m_Commits.Add((m_Commits.Count + 1).ToString("x").PadLeft(40, '0'));
                m_Files.Add(new Dictionary<string, string>(files));
            }

            public bool IsAvailable(out string detail)
            {
                detail = "fake";
                return true;
            }

            void Checkout(string folder, int index)
            {
                foreach (string f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                    .Where(f => !f.Substring(folder.Length).TrimStart('/', '\\').StartsWith(".git" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                        && f.Substring(folder.Length).TrimStart('/', '\\') != ".git"))
                {
                    File.SetAttributes(f, FileAttributes.Normal);
                    File.Delete(f);
                }

                // Like git, folders left empty go too.
                foreach (string d in Directory.GetDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
                {
                    if (Path.GetFileName(d) != ".git" && !d.Contains(Path.DirectorySeparatorChar + ".git" + Path.DirectorySeparatorChar)
                        && Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any())
                    {
                        Directory.Delete(d);
                    }
                }

                foreach (KeyValuePair<string, string> file in m_Files[index])
                {
                    string path = Path.Combine(folder, file.Key.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, file.Value);
                }

                File.WriteAllText(Path.Combine(folder, ".git", "HEAD"), m_Commits[index]);
            }

            public GitResult Clone(string url, string reference, string destination, GitAuth auth)
            {
                Directory.CreateDirectory(Path.Combine(destination, ".git"));
                Checkout(destination, m_Commits.Count - 1);
                return GitResult.Success();
            }

            public GitResult Pull(string folder, string reference, GitAuth auth)
            {
                Checkout(folder, m_Commits.Count - 1);
                return GitResult.Success();
            }

            public GitResult Head(string folder) => GitResult.Success(File.ReadAllText(Path.Combine(folder, ".git", "HEAD")));

            public GitResult ResetHard(string folder, string commit)
            {
                int i = m_Commits.IndexOf(commit);
                if (i < 0) return GitResult.Failure("unknown commit");
                Checkout(folder, i);
                return GitResult.Success();
            }
        }
    }
}
