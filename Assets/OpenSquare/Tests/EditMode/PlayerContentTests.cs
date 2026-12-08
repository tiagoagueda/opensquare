using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibGit2Sharp;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The player's own package (M13 w2 B3): the lane editor saves roads into
    /// <c>player.my-content</c>, a package folder in the content folder that is
    /// a git repository, each road one commit. The git work runs on a real
    /// repository in the temporary folder through the client shipped with the
    /// game (as <see cref="GitSelfCheck"/> does); the rest also with a fake.
    /// </summary>
    public class PlayerContentTests
    {
        string m_Mods;

        [SetUp]
        public void SetUp()
        {
            m_Mods = Path.Combine(Path.GetTempPath(), "os-player-content-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Mods);
            Directory.CreateDirectory(Path.Combine(m_Mods, PlayerContent.PackageId)); // a package made before: keeps its id
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                foreach (string f in Directory.GetFiles(m_Mods, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(m_Mods, true);
            }
            catch (IOException)
            {
                // Left in the temporary folder.
            }
        }

        static RoadPresetData Road(string name, float width = 3.5f)
        {
            var road = new RoadPresetData { Id = "player." + name.ToLowerInvariant().Replace(' ', '-'), Name = name, Class = RoadClass.Local, SpeedLimit = 50f / 3.6f };
            road.Lanes.Add(new PresetLane(LaneType.Sidewalk, LaneDirection.Both, 2.5f, null));
            road.Lanes.Add(new PresetLane(LaneType.Driving, LaneDirection.Backward, width, null));
            road.Lanes.Add(new PresetLane(LaneType.Driving, LaneDirection.Forward, width, null));
            road.Lanes.Add(new PresetLane(LaneType.Sidewalk, LaneDirection.Both, 2.5f, null));
            return road;
        }

        string Folder => Path.Combine(m_Mods, PlayerContent.PackageId);

        List<RoadPresetData> SavedRoads()
        {
            var roads = new List<RoadPresetData>();
            var errors = new List<string>();
            RoadPresetFile.Parse("test", File.ReadAllText(Path.Combine(Folder, "roads", "roads.toml")), roads, new List<RailCrossSection>(), errors);
            Assert.That(errors, Is.Empty);
            return roads;
        }

        static LibGit2Runner Git()
        {
            var git = new LibGit2Runner();
            Assert.That(git.IsAvailable(out string detail), Is.True, detail);
            return git;
        }

        [Test]
        public void TheFirstSaveMakesAPackageThatIsAGitRepositoryOnMain()
        {
            var problems = new List<string>();
            SavedRoad saved = new PlayerContent(m_Mods, Git()).SaveRoad(Road("Rua Augusta"), problems);

            Assert.That(problems, Is.Empty);
            Assert.That(saved, Is.Not.Null);
            Assert.That(saved.Created, Is.True);
            Assert.That(saved.GitProblem, Is.Null);
            Assert.That(saved.Id, Is.EqualTo("player.my-content.rua-augusta"));
            Assert.That(saved.Commit, Has.Length.EqualTo(40));

            // A package the game opens, listing the roads file.
            using (ModPackage package = ModPackage.Open(Folder))
            {
                Assert.That(package.Id, Is.EqualTo(PlayerContent.PackageId));
                Assert.That(package.Manifest.Roads, Has.Member(PlayerContent.RoadsPath));
                Assert.That(package.Exists(PlayerContent.RoadsPath), Is.True);
            }

            Assert.That(File.Exists(Path.Combine(Folder, PlayerContent.ReadmePath)), Is.True);
            Assert.That(SavedRoads().Select(r => r.Id), Is.EqualTo(new[] { "player.my-content.rua-augusta" }));

            using (var repo = new Repository(Folder))
            {
                Assert.That(repo.Head.CanonicalName, Is.EqualTo("refs/heads/main"));
                Assert.That(repo.Head.Tip.Sha, Is.EqualTo(saved.Commit));
                Assert.That(repo.Commits.Count(), Is.EqualTo(1));
                Assert.That(repo.RetrieveStatus(new StatusOptions()).IsDirty, Is.False, "everything saved is committed");
                Assert.That(repo.Head.Tip.Tree[ModManifest.FileName], Is.Not.Null);
                Assert.That(repo.Head.Tip.Tree["roads/roads.toml"], Is.Not.Null);
            }
        }

        [Test]
        public void EachRoadSavedIsACommitAndANameTakenGetsANumber()
        {
            var problems = new List<string>();
            var content = new PlayerContent(m_Mods, Git());
            content.SaveRoad(Road("Avenue"), problems);
            SavedRoad second = content.SaveRoad(Road("Avenue", 3.25f), problems);

            Assert.That(problems, Is.Empty);
            Assert.That(second.Created, Is.False);
            Assert.That(second.Id, Is.EqualTo("player.my-content.avenue-2"));
            Assert.That(second.Name, Is.EqualTo("Avenue 2"));
            Assert.That(SavedRoads().Select(r => r.Id), Is.EqualTo(new[] { "player.my-content.avenue", "player.my-content.avenue-2" }));
            Assert.That(second.PresetText, Does.StartWith("[\"player.my-content.avenue-2\"]"));
            using (var repo = new Repository(Folder))
            {
                Assert.That(repo.Commits.Count(), Is.EqualTo(2));
                Assert.That(repo.Head.Tip.MessageShort, Is.EqualTo("Add road Avenue 2"));
            }
        }

        [Test]
        public void SavedIdsCarryThePackageAndOldOnesStayAsTheyWere()
        {
            Assert.That(PlayerContent.Qualified("player.avenue"), Is.EqualTo("player.my-content.avenue"));
            Assert.That(PlayerContent.Qualified("player.my-content.avenue"), Is.EqualTo("player.my-content.avenue"));

            // A file saved before this: its old id is kept, and a new road of the same name gets the qualified one.
            Directory.CreateDirectory(Path.Combine(Folder, "roads"));
            File.WriteAllText(Path.Combine(Folder, ModManifest.FileName), PlayerContent.ManifestText());
            File.WriteAllText(Path.Combine(Folder, "roads", "roads.toml"), RoadPresetFile.Write(new[] { Road("Avenue", 3f) }));
            var problems = new List<string>();
            SavedRoad saved = new PlayerContent(m_Mods, null).SaveRoad(Road("Avenue"), problems);

            Assert.That(problems, Is.Empty);
            Assert.That(saved.Id, Is.EqualTo("player.my-content.avenue-2"));
            Assert.That(SavedRoads().Select(r => r.Id), Is.EqualTo(new[] { "player.avenue", "player.my-content.avenue-2" }));
        }

        [Test]
        public void TheSameRoadAgainIsNotSavedTwice()
        {
            var problems = new List<string>();
            var content = new PlayerContent(m_Mods, Git());
            SavedRoad first = content.SaveRoad(Road("Avenue"), problems);
            SavedRoad again = content.SaveRoad(Road("Another name"), problems);

            Assert.That(problems, Is.Empty);
            Assert.That(again.AlreadySaved, Is.True);
            Assert.That(again.Id, Is.EqualTo(first.Id));
            Assert.That(SavedRoads(), Has.Count.EqualTo(1));
            using (var repo = new Repository(Folder))
            {
                Assert.That(repo.Commits.Count(), Is.EqualTo(1));
            }
        }

        [Test]
        public void WithNoGitTheRoadIsSavedAndSaysWhyItIsNotCommitted()
        {
            var problems = new List<string>();
            SavedRoad saved = new PlayerContent(m_Mods, null).SaveRoad(Road("Avenue"), problems);

            Assert.That(problems, Is.Empty);
            Assert.That(saved.GitProblem, Is.Not.Null.And.Not.Empty);
            Assert.That(saved.Commit, Is.Empty);
            Assert.That(SavedRoads(), Has.Count.EqualTo(1));
        }

        [Test]
        public void TheRepositoryIsMadeOnceAndEachSaveCommitsEverything()
        {
            var git = new FakeGit();
            var problems = new List<string>();
            var content = new PlayerContent(m_Mods, git);
            content.SaveRoad(Road("Avenue"), problems);
            content.SaveRoad(Road("Boulevard", 4f), problems);

            Assert.That(problems, Is.Empty);
            Assert.That(git.Calls, Is.EqualTo(new[] { "init", "commit Start my content: Avenue", "commit Add road Boulevard" }));
        }

        [Test]
        public void AGitFailureKeepsTheRoadAndSaysWhy()
        {
            var problems = new List<string>();
            SavedRoad saved = new PlayerContent(m_Mods, new FakeGit { Fails = "disk full" }).SaveRoad(Road("Avenue"), problems);

            Assert.That(problems, Is.Empty);
            Assert.That(saved.GitProblem, Is.EqualTo("disk full"));
            Assert.That(SavedRoads(), Has.Count.EqualTo(1));
        }

        [Test]
        public void AManifestThatNoLongerListsTheRoadsFileIsLeftAlone()
        {
            Directory.CreateDirectory(Folder);
            string manifest = "id = \"player.my-content\"\nname = \"Mine\"\nversion = \"1.0.0\"\n";
            File.WriteAllText(Path.Combine(Folder, ModManifest.FileName), manifest);
            var problems = new List<string>();

            Assert.That(new PlayerContent(m_Mods, new FakeGit()).SaveRoad(Road("Avenue"), problems), Is.Null);
            Assert.That(problems.Single(), Does.Contain("roads/roads.toml"));
            Assert.That(File.ReadAllText(Path.Combine(Folder, ModManifest.FileName)), Is.EqualTo(manifest));
        }

        [Test]
        public void ABrokenRoadsFileIsNotOverwritten()
        {
            new PlayerContent(m_Mods, null).SaveRoad(Road("Avenue"), new List<string>());
            string path = Path.Combine(Folder, "roads", "roads.toml");
            File.WriteAllText(path, "[\"player.avenue\"]\nlanes = [\"flying both 3\"]\n");
            var problems = new List<string>();

            Assert.That(new PlayerContent(m_Mods, null).SaveRoad(Road("Boulevard"), problems), Is.Null);
            Assert.That(problems, Is.Not.Empty);
            Assert.That(File.ReadAllText(path), Does.Contain("flying"));
        }

        [Test]
        public void ANewPlayerGetsAPackageNamedForThemAndKeepsIt()
        {
            string fresh = Path.Combine(m_Mods, "fresh");
            Directory.CreateDirectory(fresh);
            Assert.That(PlayerContent.IsNamed(fresh), Is.False, "a new player is asked for a name");
            Assert.That(PlayerContent.IsNamed(m_Mods), Is.True, "the old folder is named already");
            var problems = new List<string>();
            var content = new PlayerContent(fresh, null, "Tiago Águeda");
            Assert.That(content.Id, Is.EqualTo("player.tiago-agueda.my-content"));
            SavedRoad saved = content.SaveRoad(Road("Avenue"), problems);

            Assert.That(problems, Is.Empty);
            Assert.That(saved.Id, Is.EqualTo("player.tiago-agueda.my-content.avenue"));
            Assert.That(Directory.Exists(Path.Combine(fresh, "player.tiago-agueda.my-content")), Is.True);
            using (ModPackage package = ModPackage.Open(Path.Combine(fresh, "player.tiago-agueda.my-content")))
            {
                Assert.That(package.Id, Is.EqualTo("player.tiago-agueda.my-content"));
            }

            // Later, whatever the name is then, the package is the same one.
            var again = new PlayerContent(fresh, null, "Someone else");
            Assert.That(again.Id, Is.EqualTo("player.tiago-agueda.my-content"));
            Assert.That(PlayerContent.IsNamed(fresh), Is.True, "asked only once");
            Assert.That(PlayerContent.IsOwnPackage(again.Id), Is.True);
            Assert.That(PlayerContent.IsOwnPackage(PlayerContent.PackageId), Is.True);
            Assert.That(PlayerContent.IsOwnPackage("someone.trees"), Is.False);
        }

        [Test]
        public void NoNameGivesAShortRandomSuffixAndAnOldFolderKeepsItsId()
        {
            string a = PlayerContent.IdFor(null), b = PlayerContent.IdFor("  !! ");
            Assert.That(a, Does.StartWith("player.p").And.EndsWith(".my-content"));
            Assert.That(a, Is.Not.EqualTo(b));
            Assert.That(PlayerContent.IdFor("", () => "abc123"), Is.EqualTo("player.pabc123.my-content"));

            // SetUp made the old folder: its id stays, named player or not.
            Assert.That(new PlayerContent(m_Mods, null, "Tiago").Id, Is.EqualTo(PlayerContent.PackageId));
        }

        [Test]
        public void TheManifestIsOneTheGameReads()
        {
            ModManifest manifest = ModManifest.Parse(PlayerContent.ManifestText());
            Assert.That(manifest.Id, Is.EqualTo(PlayerContent.PackageId));
            Assert.That(manifest.Name, Is.EqualTo(PlayerContent.EnglishName));
            Assert.That(manifest.IsCore, Is.False);
            Assert.That(manifest.Roads, Is.EqualTo(new[] { PlayerContent.RoadsPath }));
        }

        [Test]
        public void TheLocalGitWorkIsFoundBehindTheGamesRunner()
        {
            var shipped = new LibGit2Runner();
            Assert.That(GitLocal.Of(shipped), Is.SameAs(shipped));
            Assert.That(GitLocal.Of(new DefaultGitRunner(shipped, new ProcessGitRunner())), Is.SameAs(shipped));
            Assert.That(GitLocal.Of(new DefaultGitRunner(null, new ProcessGitRunner())), Is.Null);
        }

        sealed class FakeGit : IGitLocal
        {
            public readonly List<string> Calls = new List<string>();
            public string Fails;

            public GitResult Init(string folder)
            {
                Calls.Add("init");
                Directory.CreateDirectory(Path.Combine(folder, ".git"));
                return Fails == null ? GitResult.Success() : GitResult.Failure(Fails);
            }

            public GitResult CommitAll(string folder, string message)
            {
                Calls.Add("commit " + message);
                return Fails == null ? GitResult.Success("0123456789012345678901234567890123456789") : GitResult.Failure(Fails);
            }
        }
    }
}
