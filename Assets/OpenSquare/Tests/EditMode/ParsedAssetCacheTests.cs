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
    /// The parsed asset files kept on disk between launches (#1030): used
    /// while a file's text is the same, parsed again when it changed, and a
    /// damaged or hostile cache file ignored. Plain C#.
    /// </summary>
    public class ParsedAssetCacheTests
    {
        string m_Folder;

        [SetUp]
        public void UseATemporaryCache()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "os-assetcache-" + Guid.NewGuid().ToString("N"));
            ParsedAssetCache.Folder = m_Folder;
        }

        [TearDown]
        public void NoCache()
        {
            ParsedAssetCache.Folder = null;
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        const string Bench = "id = \"bench\"\nname = \"Bench\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 2\ndepth_m = 1\nheight_m = 1.5\ntags = [\"street\", \"wood\"]\n";
        const string Lamp = "id = \"lamp\"\nname = \"Lamp\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 4\n";

        static ModPackage Package(string bench = Bench) => ModPackage.FromMemory("id = \"a.furniture\"\nname = \"Street furniture\"\nversion = \"1.0.0\"\n", new Dictionary<string, string>
        {
            ["assets/bench/asset.toml"] = bench,
            ["assets/bench/model.glb"] = "glb",
            ["assets/lamp/asset.toml"] = Lamp,
            ["assets/lamp/model.glb"] = "glb",
        });

        [Test]
        public void TablesComeBackAsTheyWentInKeysInOrder()
        {
            Dictionary<string, object> table = TomlLite.Parse("b = 1\na = \"x\"\nc = [1, 2.5, true, [\"y\"]]\n[sub]\nz = false\n");
            Dictionary<string, object> back = ParsedAssetCache.TryRead(ParsedAssetCache.Write(table));
            Assert.That(back.Keys, Is.EqualTo(table.Keys), "the same keys in the same order");
            Assert.That(back["b"], Is.EqualTo(1L));
            Assert.That(back["a"], Is.EqualTo("x"));
            var list = (List<object>)back["c"];
            Assert.That(list[0], Is.EqualTo(1L));
            Assert.That(list[1], Is.EqualTo(2.5));
            Assert.That(list[2], Is.EqualTo(true));
            Assert.That(((List<object>)list[3])[0], Is.EqualTo("y"));
            Assert.That(((Dictionary<string, object>)back["sub"])["z"], Is.EqualTo(false));
        }

        [Test]
        public void AssetsReadAgainComeFromTheCacheTheSame()
        {
            List<AssetDefinition> first = AssetDefinition.ReadAll(Package());
            Assert.That(Directory.GetFiles(m_Folder, "*.osac"), Has.Length.EqualTo(1), "one file for the package");
            long parsed = ParsedAssetCache.Parsed, hits = ParsedAssetCache.Hits;
            List<AssetDefinition> again = AssetDefinition.ReadAll(Package());
            Assert.That(ParsedAssetCache.Parsed, Is.EqualTo(parsed), "nothing parsed again");
            Assert.That(ParsedAssetCache.Hits, Is.EqualTo(hits + 2));
            Assert.That(again.Select(a => (a.Id, a.Name, a.Type, a.HeightMetres)), Is.EqualTo(first.Select(a => (a.Id, a.Name, a.Type, a.HeightMetres))));
        }

        [Test]
        public void AChangedFileIsParsedAgain()
        {
            AssetDefinition.ReadAll(Package());
            long parsed = ParsedAssetCache.Parsed;
            List<AssetDefinition> changed = AssetDefinition.ReadAll(Package(Bench.Replace("name = \"Bench\"", "name = \"Park bench\"")));
            Assert.That(ParsedAssetCache.Parsed, Is.EqualTo(parsed + 1), "only the changed file");
            Assert.That(changed.Single(a => a.Id == "bench").Name, Is.EqualTo("Park bench"));
        }

        /// <summary>Hostile or damaged cache files: garbage, a count claiming billions, a cut-off file. Each is ignored, the assets read as without a cache, and the file written again.</summary>
        [Test]
        public void ADamagedCacheIsIgnoredAndWrittenAgain()
        {
            List<AssetDefinition> plain = AssetDefinition.ReadAll(Package());
            string file = Directory.GetFiles(m_Folder, "*.osac").Single();
            byte[] good = File.ReadAllBytes(file);

            var hostile = new List<byte[]>
            {
                new byte[] { 1, 2, 3 },
                good.Take(good.Length / 2).ToArray(),
                good.Take(8).Concat(BitConverter.GetBytes(int.MaxValue)).ToArray(),
            };
            foreach (byte[] bytes in hostile)
            {
                File.WriteAllBytes(file, bytes);
                long parsed = ParsedAssetCache.Parsed;
                List<AssetDefinition> read = AssetDefinition.ReadAll(Package());
                Assert.That(read.Select(a => a.Id), Is.EqualTo(plain.Select(a => a.Id)));
                Assert.That(ParsedAssetCache.Parsed, Is.EqualTo(parsed + 2), "parsed as without a cache");
                Assert.That(File.ReadAllBytes(file), Is.EqualTo(good), "and the cache written again");
            }

            Assert.That(ParsedAssetCache.TryRead(new byte[] { 5, 0xFF, 0xFF, 0xFF, 0x7F }), Is.Null, "a list of two billion items is refused");
            Assert.That(ParsedAssetCache.TryRead(new byte[] { 9 }), Is.Null, "an unknown kind is refused");
            byte[] deep = Enumerable.Repeat(new byte[] { 5, 1, 0, 0, 0 }, 200).SelectMany(b => b).ToArray();
            Assert.That(ParsedAssetCache.TryRead(deep), Is.Null, "nesting past the limit is refused");
        }

        /// <summary>A city started with the very packages the last game loaded keeps its catalogue and its errors; other packages build their own.</summary>
        [Test]
        public void TheSamePackagesKeepTheirCatalogue()
        {
            AssetCatalog.ForgetBuilt();
            ModPackage broken = ModPackage.FromMemory("id = \"b.broken\"\nname = \"Broken\"\nversion = \"1.0.0\"\n", new Dictionary<string, string>
            {
                ["assets/odd/asset.toml"] = "id = \"odd\"\nmodel = \"model.glb\"\n", // its model is missing
            });
            var order = new List<ModPackage> { Package(), broken };
            var errors = new List<string>();
            AssetCatalog first = AssetCatalog.BuildOrReuse(order, errors);
            Assert.That(errors, Has.Count.EqualTo(1));
            int reused = AssetCatalog.Reused;

            var again = new List<string>();
            Assert.That(AssetCatalog.BuildOrReuse(new List<ModPackage>(order), again), Is.SameAs(first), "the same package objects: kept");
            Assert.That(again, Is.EqualTo(errors), "with the errors found when it was built");
            Assert.That(AssetCatalog.Reused, Is.EqualTo(reused + 1));

            Assert.That(AssetCatalog.BuildOrReuse(new List<ModPackage> { broken, order[0] }), Is.Not.SameAs(first), "another order: built again");
            Assert.That(AssetCatalog.BuildOrReuse(new List<ModPackage> { Package(), broken }), Is.Not.SameAs(first), "a package opened again (its files changed): built again");
            AssetCatalog.ForgetBuilt();
        }

        [Test]
        public void WithoutAFolderNothingIsKept()
        {
            ParsedAssetCache.Folder = null;
            AssetDefinition.ReadAll(Package());
            Assert.That(Directory.Exists(m_Folder), Is.False);
        }
    }
}
