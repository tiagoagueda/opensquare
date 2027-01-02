using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>Verified compatibility (#409): checking a package against this build, keeping the result, and the badge's evidence.</summary>
    public class ModVerificationTests
    {
        static readonly SemVersion Game = new SemVersion(0, 2, 3);
        static readonly string[] Apis = { "1" };
        static readonly DateTime When = new DateTime(2026, 11, 28, 10, 30, 0, DateTimeKind.Utc);

        static ModPackage Package(string id, string version, string extra = "", Dictionary<string, string> files = null) =>
            ModPackage.FromMemory($"id = \"{id}\"\nversion = \"{version}\"\n{extra}\n", files);

        static ModVerificationResult Verify(ModPackage p, params ModPackage[] installed) =>
            ModVerification.Verify(p, installed.Length == 0 ? null : installed.ToList(), Game, Apis, When);

        [Test]
        public void ASoundPackagePasses()
        {
            ModPackage p = Package("a.props", "1.0.0", "plugins = [\"plugins/hello.lua\"]", new Dictionary<string, string>
            {
                ["plugins/hello.lua"] = "return { on = { day = function() game.log(\"day \" .. game.tick()) end } }",
                ["assets/bench/asset.toml"] = "id = \"bench\"\nname = \"Bench\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 2\ndepth_m = 1\nheight_m = 1\n",
                ["assets/bench/model.glb"] = "glb",
            });
            ModVerificationResult r = Verify(p, p);
            Assert.That(r.Failures, Is.Empty);
            Assert.That(r.Passed, Is.True);
            Assert.That(r.ContentHash.Length, Is.EqualTo(64));
            Assert.That(r.Evidence, Is.EqualTo(ModCompatibilityEvidence.Verified));
        }

        [Test]
        public void ManifestThatDeclaresTheRightVersionStillFailsWhenItsContentIsBroken()
        {
            // The manifest is fine for this game; what it holds is not.
            ModPackage p = Package("a.broken", "1.0.0", "game = \">=0.2\"\nplugins = [\"plugins/x.lua\", \"plugins/gone.lua\"]", new Dictionary<string, string>
            {
                ["plugins/x.lua"] = "-- game.secret() in a comment does not count\nlocal s = \"game.nothing()\"\ngame.teleport_city()\n",
                ["assets/bench/asset.toml"] = "name = \"no id\"\n",
                ["assets/lamp/asset.toml"] = "id = \"lamp\"\nname = \"Lamp\"\ntype = \"prop\"\nmodel = \"lamp.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 4\n",
            });
            Assert.That(ModCompatibility.Check(p, new[] { p }, Game, Apis).State, Is.EqualTo(ModCompatibilityState.Compatible), "declared compatible");
            ModVerificationResult r = Verify(p, p);
            Assert.That(r.Passed, Is.False);
            Assert.That(r.Failures.Any(f => f.Contains("game.teleport_city")), Is.True, string.Join("\n", r.Failures));
            Assert.That(r.Failures.Any(f => f.Contains("game.secret") || f.Contains("game.nothing")), Is.False, "comments and strings do not count");
            Assert.That(r.Failures.Any(f => f.Contains("plugins/gone.lua")), Is.True, "a listed file that is missing");
            Assert.That(r.Failures.Any(f => f.Contains("assets/bench/asset.toml")), Is.True, "an asset that does not parse");
            Assert.That(r.Failures.Any(f => f.Contains("lamp.glb")), Is.True, "an asset without its model");
            Assert.That(r.Evidence, Is.EqualTo(ModCompatibilityEvidence.FailedCheck));
        }

        // ---------- Road presets and the decks that name them (issue #1681) ----------

        const string Lanes = "\nclass = \"rural\"\nspeed = 50\nlanes = [\"shoulder both 0.5\", \"driving backward 3\", \"driving forward 3\", \"shoulder both 0.5\"]\n";

        static string Bridge(string deck) =>
            "id = \"bridge\"\nname = \"Bridge\"\ntype = \"landmark\"\nmodel = \"bridge.glb\"\nwidth_m = 20\ndepth_m = 200\nheight_m = 40\n" +
            "[deck-main]\n" + deck + "\nline = [[0.0, 10.0, -100.0], [0.0, 10.0, 100.0]]\n";

        static ModPackage WithDeck(string deck, string manifest = "") => Package("a.bridge", "1.0.0", "roads = [\"roads.toml\"]\n" + manifest,
            new Dictionary<string, string> { ["roads.toml"] = "[\"a.deck\"]" + Lanes, ["assets/bridge/asset.toml"] = Bridge(deck), ["assets/bridge/bridge.glb"] = "glb" });

        [Test]
        public void APresetTheGameWouldRefuseFailsThePackageInTheLoadersWords()
        {
            var texts = new Dictionary<string, string>
            {
                ["roads.toml"] = "[\"a.good\"]" + Lanes + "[\"a.narrow\"]" + Lanes.Replace("0.5", "0.3") + "[\"a.word\"]" + Lanes + "supplements = [\"moat\"]\n",
            };
            System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("pt-PT"); // it wrote "0,3 m"
                ModVerificationResult r = Verify(Package("a.roads", "1.0.0", "roads = [\"roads.toml\"]", texts));
                Assert.That(r.Passed, Is.False);
                Assert.That(r.Failures, Is.EqualTo(new[]
                {
                    "a.roads: roads.toml: a.narrow: lane 0 (Shoulder) is 0.3 m wide, under the 0.5 m minimum; lane 3 (Shoulder) is 0.3 m wide, under the 0.5 m minimum",
                    "a.roads: roads.toml: a.word: supplement 'moat' is unknown",
                }));
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = before;
            }
        }

        [Test]
        public void ABrokenPresetFileIsReportedOnce()
        {
            ModVerificationResult r = Verify(Package("a.roads", "1.0.0", "roads = [\"roads.toml\"]", new Dictionary<string, string> { ["roads.toml"] = "= broken" }));
            Assert.That(r.Failures.Count, Is.EqualTo(1), string.Join("\n", r.Failures));
            Assert.That(r.Failures[0], Does.StartWith("a.roads: roads.toml: "));
        }

        [TestCase("network = \"road\"\npreset = \"a.deck\"", TestName = "TheDecksPresetIsThePackagesOwn")]
        [TestCase("network = \"road\"\npreset = \"core.motorway\"", TestName = "TheDecksPresetIsTheGames")]
        [TestCase("network = \"rail\"\nrail = \"heavy\"\ntracks = 2", TestName = "TheDecksRailwayIsComposed")]
        public void ADeckTheGameCanBuildIsNotReported(string deck)
        {
            ModVerificationResult r = Verify(WithDeck(deck));
            Assert.That(r.Failures, Is.Empty);
            Assert.That(r.Log.Where(l => l.Contains("deck")), Is.Empty);
        }

        [Test]
        public void ADeckWhosePresetNobodyHasIsAWarning()
        {
            ModVerificationResult r = Verify(WithDeck("network = \"road\"\npreset = \"a.dekc\""));
            Assert.That(r.Passed, Is.True, string.Join("\n", r.Failures));
            string warning = r.Log.Single(l => l.StartsWith("warning: "));
            Assert.That(warning, Does.Contain("assets/bridge/asset.toml").And.Contain("\"main\"").And.Contain("\"a.dekc\""));
        }

        [Test]
        public void ADecksPresetMayComeFromADependency()
        {
            const string deck = "network = \"road\"\npreset = \"b.deck\"";
            const string needs = "[dependencies]\n\"c.middle\" = \"*\"";
            ModPackage bridge = WithDeck(deck, needs);
            ModPackage middle = Package("c.middle", "1.0.0", "[dependencies]\n\"b.roads\" = \"*\"");
            ModPackage roads = Package("b.roads", "1.0.0", "roads = [\"r.toml\"]", new Dictionary<string, string> { ["r.toml"] = "[\"b.deck\"]" + Lanes });
            Assert.That(Verify(bridge, bridge, middle, roads).Log.Where(l => l.Contains("b.deck")), Is.Empty, "through another package");

            ModPackage alone = WithDeck(deck);
            Assert.That(Verify(alone, alone, roads).Log.Count(l => l.StartsWith("warning: ")), Is.EqualTo(1), "installed, but nothing says it is needed");

            // ossign checks one package on its own: it cannot tell.
            List<string> log = Verify(bridge).Log;
            Assert.That(log.Where(l => l.StartsWith("warning: ")), Is.Empty);
            Assert.That(log.Count(l => l.StartsWith("not checked: ") && l.Contains("b.deck")), Is.EqualTo(1));
        }

        // ---------- Road presets named in blueprints (issue #1711) ----------

        /// <summary>A package with a blueprint of two roads, each with these keys (written with ' for ").</summary>
        static ModPackage WithBlueprint(string road, string manifest = "", string packages = "")
        {
            string text = ("{'format': 1, 'name': 'My corner', 'packages': {" + packages + "}, 'roads': [" +
                           "{'points': [0,0,0, 10,0,0, 20,0,0, 30,0,0], " + road + "}, " +
                           "{'points': [0,0,9, 10,0,9, 20,0,9, 30,0,9], " + road + "}]}").Replace('\'', '"');
            return Package("a.corner", "1.0.0", "roads = [\"roads.toml\"]\nblueprints = [\"blueprints\"]\n" + manifest,
                new Dictionary<string, string> { ["roads.toml"] = "[\"a.lane\"]" + Lanes, ["blueprints/corner.json"] = text });
        }

        static string OwnSection => "'section': '" + ("[\"blueprint.section\"]" + Lanes).Replace("\"", "\\\"").Replace("\n", "\\n") + "'";

        [Test]
        public void ABlueprintTheGameCanBuildIsNotReported()
        {
            foreach (string road in new[]
                     {
                         "'preset': 'a.lane'", // the package's own
                         "'preset': 'core.motorway'", // the game's
                         "'preset': 'core.rail.any'", // the game's railways follow the ruleset
                         "'preset': 'player.gone', " + OwnSection, // built from the cross-section it brings
                     })
            {
                ModVerificationResult r = Verify(WithBlueprint(road));
                Assert.That(r.Failures, Is.Empty, road);
                Assert.That(r.Log.Where(l => l.Contains("blueprint")), Is.Empty, road);
            }
        }

        [TestCase("{", TestName = "ABlueprintOfBrokenJsonFailsTheCheck")]
        [TestCase("{\"name\": \"No format\"}", TestName = "ABlueprintWithNoFormatFailsTheCheck")]
        public void ABlueprintThatCannotBeReadFailsTheCheck(string text)
        {
            ModPackage p = Package("a.corner", "1.0.0", "blueprints = [\"blueprints\"]", new Dictionary<string, string> { ["blueprints/corner.json"] = text });
            ModVerificationResult r = Verify(p);
            Assert.That(r.Passed, Is.False);
            Assert.That(r.Failures.Single(), Does.StartWith("a.corner: blueprints/corner.json: "));
        }

        [TestCase("'preset': 'a.lnae'", TestName = "ABlueprintsPresetNobodyHasIsAWarning")]
        [TestCase("'preset': 'a.lnae', 'section': '= broken'", TestName = "ABrokenCrossSectionLeavesOnlyThePreset")]
        public void ABlueprintWhosePresetNobodyHasIsAWarning(string road)
        {
            ModVerificationResult r = Verify(WithBlueprint(road));
            Assert.That(r.Passed, Is.True, string.Join("\n", r.Failures));
            string warning = r.Log.Single(l => l.StartsWith("warning: ")); // once, though two roads name it
            Assert.That(warning, Does.Contain("blueprints/corner.json").And.Contain("\"My corner\"").And.Contain("\"a.lnae\""));
        }

        [Test]
        public void ABlueprintsPresetMayComeFromAnotherPackage()
        {
            const string road = "'preset': 'b.lane'";
            ModPackage roads = Package("b.roads", "1.0.0", "roads = [\"r.toml\"]", new Dictionary<string, string> { ["r.toml"] = "[\"b.lane\"]" + Lanes });
            foreach (ModPackage p in new[]
                     {
                         WithBlueprint(road, "[dependencies]\n\"b.roads\" = \"*\""), // the manifest says so
                         WithBlueprint(road, "", "'b.roads': '1.0.0'"), // the blueprint says so, as one the player saved does
                     })
            {
                Assert.That(Verify(p, p, roads).Log.Where(l => l.Contains("b.lane")), Is.Empty);

                // ossign checks one package on its own: it cannot tell.
                List<string> log = Verify(p).Log;
                Assert.That(log.Where(l => l.StartsWith("warning: ")), Is.Empty);
                Assert.That(log.Count(l => l.StartsWith("not checked: ") && l.Contains("b.lane")), Is.EqualTo(1));
            }

            ModPackage alone = WithBlueprint(road);
            Assert.That(Verify(alone, alone, roads).Log.Count(l => l.StartsWith("warning: ")), Is.EqualTo(1), "installed, but nothing says it is needed");
        }

        [Test]
        public void WithoutInstalledPackagesOnlyTheManifestIsChecked()
        {
            ModPackage p = Package("a.metro", "1.0.0", "[dependencies]\n\"b.rail\" = \">=2.0\"");
            Assert.That(Verify(p).Passed, Is.True, "a CI run on one package does not need its dependencies");
            Assert.That(Verify(p, p).Passed, Is.False, "the player's game does");
            Assert.That(Verify(Package("a.old", "1.0.0", "game = \"^0.1\"")).Passed, Is.False);
        }

        [Test]
        public void TheStoreKeepsResultsForTheSameFilesAndGameOnly()
        {
            ModPackage p = Package("a.props", "1.0.0");
            ModVerificationResult r = Verify(p, p);
            var store = new ModVerificationStore();
            store.Record(r);
            ModVerificationStore read = ModVerificationStore.Parse(store.ToToml());
            ModVerificationResult found = read.Find(p, null, Game);
            Assert.That(found, Is.Not.Null);
            Assert.That(found.Passed, Is.True);
            Assert.That(found.CheckedUtc, Is.EqualTo(When));
            Assert.That(found.Log, Is.EqualTo(r.Log));

            Assert.That(read.Find(p, null, new SemVersion(0, 3, 0)), Is.Null, "another game version: check again");
            ModPackage changed = Package("a.props", "1.0.0", "description = \"changed\"");
            Assert.That(read.Find(changed, null, Game), Is.Null, "other files: check again");
        }

        [Test]
        public void TheBadgeSaysWhereItsClaimComesFrom()
        {
            ModPackage p = Package("a.props", "1.0.0");
            ModCompatibilityReport report = ModCompatibility.Check(p, new[] { p }, Game, Apis);
            Assert.That(ModVerification.EvidenceFor(report, null, Game), Is.EqualTo(ModCompatibilityEvidence.Declared));
            ModVerificationResult r = Verify(p, p);
            Assert.That(ModVerification.EvidenceFor(report, r, Game), Is.EqualTo(ModCompatibilityEvidence.Verified));
            r.Passed = false;
            Assert.That(ModVerification.EvidenceFor(report, r, Game), Is.EqualTo(ModCompatibilityEvidence.FailedCheck));
            Assert.That(ModVerification.EvidenceFor(report, r, new SemVersion(9, 0, 0)), Is.EqualTo(ModCompatibilityEvidence.Declared));
        }

        /// <summary>This test assembly: it uses the game's types (ModPackage.FromMemory among them), so it stands for a C# plugin.</summary>
        static byte[] ThisAssembly() => System.IO.File.ReadAllBytes(typeof(ModVerificationTests).Assembly.Location);

        static string GameAssemblyOf<T>() => typeof(T).Assembly.GetName().Name;

        [Test]
        public void ReadsWhatAnAssemblyUsesFromItsMetadata()
        {
            List<AssemblyTypeReference> refs = AssemblyReferences.Read(ThisAssembly());
            AssemblyTypeReference package = refs.Single(t => t.FullName == typeof(ModPackage).FullName);
            Assert.That(package.Assembly, Is.EqualTo(GameAssemblyOf<ModPackage>()));
            Assert.That(package.Members, Has.Member("FromMemory"));
            Assert.That(refs.Any(t => t.FullName == "NUnit.Framework.Assert"), Is.True);
        }

        [Test]
        public void ReadsMembersUsedOnGenericInstantiations()
        {
            // new List<ModPackage>().Add(...) reaches List`1 through a TypeSpec (GENERICINST): its members count too.
            var list = new List<ModPackage>();
            list.Add(Package("a.x", "1.0.0"));
            List<string> members = AssemblyReferences.Read(ThisAssembly()).Where(t => t.FullName == "System.Collections.Generic.List`1").SelectMany(t => t.Members).ToList();
            Assert.That(members, Has.Member("Add"));
            Assert.That(members, Has.Member(".ctor"));
        }

        [Test]
        public void AnAssemblyUsingOnlyWhatTheGameHasPasses()
        {
            Assert.That(AssemblyReferences.Missing(ThisAssembly(), new AssemblyReferences.ReflectionGameTypes()), Is.Empty);
        }

        /// <summary>A game that lacks one member: what an assembly built against another version would meet.</summary>
        sealed class GameWithout : AssemblyReferences.IGameTypes
        {
            readonly string m_Type, m_Member;
            readonly AssemblyReferences.ReflectionGameTypes m_Real = new AssemblyReferences.ReflectionGameTypes();

            public GameWithout(string type, string member)
            {
                m_Type = type;
                m_Member = member;
            }

            public bool? HasType(string assembly, string fullName) => m_Member == null && fullName == m_Type ? false : m_Real.HasType(assembly, fullName);

            public bool? HasMember(string assembly, string fullName, string member) =>
                fullName == m_Type && member == m_Member ? false : m_Real.HasMember(assembly, fullName, member);
        }

        [Test]
        [Timeout(TestTimeouts.Slow)]
        [Category(TestCategories.Slow)]
        public void AnAssemblyUsingWhatTheGameLacksFails()
        {
            List<string> missing = AssemblyReferences.Missing(ThisAssembly(), new GameWithout(typeof(ModPackage).FullName, "FromMemory"));
            Assert.That(missing.Single(), Does.Contain("ModPackage.FromMemory"));
            List<string> noType = AssemblyReferences.Missing(ThisAssembly(), new GameWithout(typeof(ModVerificationStore).FullName, null));
            Assert.That(noType.Any(l => l.Contains("ModVerificationStore")), Is.True);

            ModVerification.GameTypes = new GameWithout(typeof(ModPackage).FullName, "FromMemory");
            try
            {
                ModPackage plugin = ModPackage.FromMemoryBinary("id = \"a.code\"\nversion = \"1.0.0\"\nassemblies = [\"code/plugin.dll\"]\n",
                    new Dictionary<string, byte[]> { ["code/plugin.dll"] = ThisAssembly() });
                ModVerificationResult r = Verify(plugin, plugin);
                Assert.That(r.Passed, Is.False);
                Assert.That(r.Failures.Any(f => f.Contains("FromMemory")), Is.True, string.Join("\n", r.Failures));
            }
            finally
            {
                ModVerification.GameTypes = new AssemblyReferences.ReflectionGameTypes();
            }
        }

        [Test]
        public void ABrokenOrHostileAssemblyIsRefusedNotTrusted()
        {
            byte[] real = ThisAssembly();
            var random = new Random(7);
            for (int i = 0; i < 60; i++)
            {
                byte[] bad = (byte[])real.Clone();
                // Damage the headers and tables, where the reader looks.
                for (int k = 0; k < 20; k++) bad[random.Next(0, Math.Min(bad.Length, 4096))] = (byte)random.Next(256);
                try
                {
                    AssemblyReferences.Read(bad);
                }
                catch (BadImageFormatException)
                {
                    // refused: fine
                }
            }

            Assert.Throws<BadImageFormatException>(() => AssemblyReferences.Read(new byte[10]));
            Assert.Throws<BadImageFormatException>(() => AssemblyReferences.Read(real.Take(600).ToArray()));
            Assert.Throws<BadImageFormatException>(() => AssemblyReferences.Read(Enumerable.Repeat((byte)0xff, 4096).ToArray()));

            ModPackage plugin = ModPackage.FromMemoryBinary("id = \"a.code\"\nversion = \"1.0.0\"\nassemblies = [\"code/plugin.dll\"]\n",
                new Dictionary<string, byte[]> { ["code/plugin.dll"] = System.Text.Encoding.UTF8.GetBytes("not a dll") });
            Assert.That(Verify(plugin, plugin).Failures.Any(f => f.Contains("not a .NET assembly")), Is.True);
        }

        [Test]
        public void AHandEditedStoreIsReadSafely()
        {
            var errors = new List<string>();
            ModVerificationStore s = ModVerificationStore.Parse("[\"../evil 1.0.0\"]\nhash = \"x\"\ngame = \"0.2.3\"\npassed = true\n[\"a.ok 1.0.0\"]\npassed = \"yes\"\n", errors);
            Assert.That(s.Count, Is.EqualTo(0));
            Assert.That(errors.Count, Is.EqualTo(2));
            Assert.That(ModVerificationStore.Parse("not toml [[[").Count, Is.EqualTo(0));
        }

        [Test]
        public void TheCheckOfNewPackagesReadsTheirFilesOffTheCallersThread()
        {
            // #1092: the Content page no longer stops while new packages are read.
            ModPackage old = Package("a.props", "1.0.0");
            ModPackage newer = Package("a.props", "1.1.0", "plugins = [\"plugins/x.lua\"]", new Dictionary<string, string> { ["plugins/x.lua"] = "game.teleport_city()" });
            ModPackage other = Package("b.rail", "2.0.0");
            var installed = new List<ModPackage> { old, newer, other };
            int caller = System.Threading.Thread.CurrentThread.ManagedThreadId;
            int reader = caller;
            var release = new System.Threading.ManualResetEventSlim();
            ModVerificationJob job = ModVerificationJob.Start(new[] { "a.props", "a.props", "nobody.here" }, installed, p =>
            {
                reader = System.Threading.Thread.CurrentThread.ManagedThreadId;
                release.Wait(TimeSpan.FromSeconds(10));
                return ModVerification.VerifyFiles(p, installed, Game, Apis, When);
            });

            Assert.That(job, Is.Not.Null);
            Assert.That(job.Names, Is.EqualTo(new[] { "a.props 1.1.0" }), "the newest version, once; a key nothing matches is left out");
            Assert.That(job.IsDone, Is.False, "the caller goes on while the files are read");
            release.Set();
            Assert.That(SpinWaitDone(job), Is.True);
            Assert.That(reader, Is.Not.EqualTo(caller));

            List<ModVerificationResult> results = job.Finish();
            Assert.That(results.Count, Is.EqualTo(1));
            Assert.That(results[0].Passed, Is.False);
            Assert.That(results[0].Failures.Any(f => f.Contains("game.teleport_city")), Is.True);
            Assert.That(ModVerificationJob.Start(new[] { "nobody.here" }, installed), Is.Null, "nothing to check");
        }

        [Test]
        public void TheCheckInTwoHalvesGivesWhatTheWholeCheckGives()
        {
            ModPackage p = Package("a.broken", "1.0.0", "plugins = [\"plugins/x.lua\", \"plugins/gone.lua\"]", new Dictionary<string, string>
            {
                ["plugins/x.lua"] = "game.teleport_city()\n",
            });
            ModVerificationResult whole = Verify(p, p);
            ModVerificationResult halves = ModVerification.VerifyFiles(p, new[] { p }, Game, Apis, When);
            ModVerification.AddExtraChecks(halves, p, new[] { p });
            Assert.That(halves.Failures, Is.EqualTo(whole.Failures));
            Assert.That(halves.Log, Is.EqualTo(whole.Log));
            Assert.That(halves.Passed, Is.EqualTo(whole.Passed));
            Assert.That(halves.ContentHash, Is.EqualTo(whole.ContentHash));
        }

        [Test]
        public void ACheckThatBreaksOnTheWorkerFailsItsPackage()
        {
            ModPackage p = Package("a.props", "1.0.0");
            ModVerificationJob job = ModVerificationJob.Start(new[] { "a.props" }, new[] { p }, _ => throw new InvalidOperationException("broken"));
            Assert.That(SpinWaitDone(job), Is.True);
            List<ModVerificationResult> results = job.Finish();
            Assert.That(results.Single().Passed, Is.False);
            Assert.That(results.Single().Failures.Single(), Does.Contain("broken"));
        }

        static bool SpinWaitDone(ModVerificationJob job)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!job.IsDone && watch.Elapsed < TimeSpan.FromSeconds(10)) System.Threading.Thread.Sleep(10);
            return job.IsDone;
        }
    }
}
