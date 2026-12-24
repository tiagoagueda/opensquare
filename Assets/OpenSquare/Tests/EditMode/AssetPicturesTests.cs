using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The thumbnail service's Unity-free parts (issue #466): an asset's own
    /// <c>picture</c> key (not <c>icon</c>, a Lucide name) read and written,
    /// the picture rules, the content hash that decides when a cached
    /// picture is rendered again, the cache's file names and the request
    /// queue.
    /// </summary>
    public class AssetPicturesTests
    {
        const string Manifest = "id = \"test.pictures\"\nname = \"t\"\nversion = \"1.0.0\"\n";

        static string Asset(string id, string extra = "") =>
            $"id = \"{id}\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 1.0\ndepth_m = 1.0\nheight_m = 1.0\n{extra}";

        static byte[] Png(int w, int h, int padding = 0)
        {
            var b = new List<byte> { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' };
            b.AddRange(BigEndian(w));
            b.AddRange(BigEndian(h));
            b.AddRange(new byte[5 + padding]);
            return b.ToArray();
        }

        static byte[] BigEndian(int v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };

        // --- the picture key ---

        [Test]
        public void PictureIsReadWrittenAndKeptApartFromTheIcon()
        {
            AssetDefinition a = AssetDefinition.Parse(Asset("bench", "icon = \"armchair\"\npicture = \"./pictures/bench.png\"\n"));
            Assert.AreEqual("armchair", a.Icon);
            Assert.AreEqual("pictures/bench.png", a.Picture, "the path is normalised");

            AssetDefinition again = AssetDefinition.Parse(a.ToToml());
            Assert.AreEqual(a.Picture, again.Picture);
            Assert.AreEqual(a.Icon, again.Icon);
            Assert.AreEqual("assets/bench/pictures/bench.png", AssetPictures.PathInPackage(again));
        }

        [Test]
        public void NoPictureIsWrittenWhenThereIsNone()
        {
            AssetDefinition a = AssetDefinition.Parse(Asset("bench"));
            Assert.AreEqual(string.Empty, a.Picture);
            Assert.IsNull(AssetPictures.PathInPackage(a));
            StringAssert.DoesNotContain("picture", a.ToToml());
        }

        [TestCase("picture.gif")]
        [TestCase("../other/picture.png")]
        [TestCase("/picture.png")]
        public void APictureThatIsNotAnImageInThePackageIsRefused(string path)
        {
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Asset("bench", $"picture = \"{path}\"\n")));
        }

        // --- the picture rules ---

        [Test]
        public void ASquarePictureOfAFairSizeIsFine()
        {
            Assert.IsEmpty(AssetPictures.Problems(Png(256, 256)));
            Assert.IsEmpty(AssetPictures.Problems(Png(AssetPictures.MinSize, AssetPictures.MinSize)));
            Assert.IsEmpty(AssetPictures.Problems(Png(AssetPictures.MaxSize, AssetPictures.MaxSize)));
        }

        [Test]
        public void APictureBreakingTheRulesSaysWhy()
        {
            Assert.AreEqual(1, AssetPictures.Problems(new byte[] { 1, 2, 3 }).Count, "not a picture");
            Assert.AreEqual(1, AssetPictures.Problems(Png(256, 128)).Count, "not square");
            Assert.AreEqual(1, AssetPictures.Problems(Png(1024, 1024)).Count, "too big");
            Assert.AreEqual(1, AssetPictures.Problems(Png(32, 32)).Count, "too small");
            Assert.AreEqual(1, AssetPictures.Problems(Png(256, 256, AssetPictures.MaxBytes)).Count, "too heavy");
        }

        [Test]
        public void TheShippedPictureIsReadOnlyWhenUsable()
        {
            var files = new Dictionary<string, byte[]>
            {
                ["assets/good/asset.toml"] = Encoding.UTF8.GetBytes(Asset("good", "picture = \"picture.png\"\n")),
                ["assets/good/picture.png"] = Png(128, 128),
                ["assets/wide/asset.toml"] = Encoding.UTF8.GetBytes(Asset("wide", "picture = \"picture.png\"\n")),
                ["assets/wide/picture.png"] = Png(256, 128),
                ["assets/lost/asset.toml"] = Encoding.UTF8.GetBytes(Asset("lost", "picture = \"picture.png\"\n")),
            };
            using ModPackage package = ModPackage.FromMemoryBinary(Manifest, files);
            Dictionary<string, AssetDefinition> assets = AssetDefinition.ReadAll(package).ToDictionary(a => a.Id);

            Assert.IsNotNull(AssetPictures.Read(package, assets["good"]));
            Assert.IsNull(AssetPictures.Read(package, assets["wide"]), "breaks the rules: rendered instead");
            Assert.IsNull(AssetPictures.Read(package, assets["lost"]), "missing: rendered instead");
        }

        [TestCase("core.europe-airports", 24)]
        [TestCase("core.vehicles-airport", 45)]
        [TestCase("core.europe-vehicles", 5)]
        public void ThePicturesOfTheAirportPackagesAreAllUsable(string packageId, int least)
        {
            using ModPackage package = ModPackage.Open(ShippedPackage(packageId));
            List<AssetDefinition> named = AssetDefinition.ReadAll(package).Where(a => !string.IsNullOrEmpty(a.Picture)).ToList();
            Assert.That(named.Count, Is.GreaterThanOrEqualTo(least), "render them: Tools/assets/render_pictures.py");
            Assert.That(named.Where(a => AssetPictures.Read(package, a) == null).Select(a => a.Id), Is.Empty, "no usable picture");
        }

        static string ShippedPackage(string id)
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", id);
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail($"{id} not found");
            return null;
        }

        // --- the content hash ---

        [Test]
        public void TheHashFollowsTheAssetsOwnFilesOnly()
        {
            var files = new Dictionary<string, byte[]>
            {
                ["assets/a/asset.toml"] = Encoding.UTF8.GetBytes(Asset("a")),
                ["assets/a/model.glb"] = new byte[] { 1, 2, 3 },
                ["assets/ab/asset.toml"] = Encoding.UTF8.GetBytes(Asset("ab")),
                ["assets/ab/model.glb"] = new byte[] { 4, 5, 6 },
            };
            string Hash(string id)
            {
                using ModPackage p = ModPackage.FromMemoryBinary(Manifest, files);
                return AssetPictures.ContentHash(p, id);
            }

            string a = Hash("a"), ab = Hash("ab");
            Assert.AreEqual(64, a.Length);
            Assert.AreEqual(a, Hash("a"), "the same files give the same hash");
            Assert.AreNotEqual(a, ab);

            files["assets/ab/model.glb"] = new byte[] { 7, 8, 9 };
            Assert.AreEqual(a, Hash("a"), "another asset's model, even one whose id starts the same, does not count");
            Assert.AreNotEqual(ab, Hash("ab"), "a changed model changes the hash");

            files["assets/a/texture.png"] = new byte[] { 1 };
            Assert.AreNotEqual(a, Hash("a"), "a file added to the folder changes it");
        }

        [Test]
        public void AFolderPackagesHashFollowsTheFilesOnDisk()
        {
            string folder = Path.Combine(Path.GetTempPath(), "os-pictures-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(folder, "assets", "a"));
                File.WriteAllText(Path.Combine(folder, ModManifest.FileName), Manifest);
                File.WriteAllText(Path.Combine(folder, "assets", "a", "asset.toml"), Asset("a"));
                File.WriteAllBytes(Path.Combine(folder, "assets", "a", "model.glb"), new byte[] { 1, 2, 3 });
                var cache = new ModContentHashCache();
                string Hash()
                {
                    using ModPackage p = ModPackage.Open(folder);
                    return AssetPictures.ContentHash(p, "a", cache: cache);
                }

                string before = Hash();
                Assert.AreEqual(before, Hash());
                Assert.Greater(cache.Hits, 0, "unchanged files are not read again");

                File.WriteAllBytes(Path.Combine(folder, "assets", "a", "model.glb"), new byte[] { 1, 2, 3, 4 });
                Assert.AreNotEqual(before, Hash(), "a changed model is rendered again");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // --- cache file names ---

        [Test]
        public void CacheNamesDependOnIdHashAndSize()
        {
            const string hash = "0123456789abcdef0123456789abcdef";
            string name = PictureCacheNames.FileName("core.europe-starter/tree-plane", hash, 128);
            Assert.AreEqual($"core.europe-starter+tree-plane@0123456789abcdef-128-v{PictureCacheNames.Version}.png", name);
            Assert.AreNotEqual(name, PictureCacheNames.FileName("core.europe-starter/tree-plane", "f" + hash, 128));
            Assert.AreNotEqual(name, PictureCacheNames.FileName("core.europe-starter/tree-plane", hash, 64));
            Assert.AreNotEqual(name, PictureCacheNames.FileName("core.europe-starter/tree-oak", hash, 128));
        }

        [Test]
        public void CacheNamesAreSafeAndNeverShared()
        {
            string a = PictureCacheNames.FileName("road:Avenue 4 lanes", "v1", 64);
            string b = PictureCacheNames.FileName("road:Avenue_4_lanes", "v1", 64);
            Assert.AreNotEqual(a, b, "ids made safe the same way still differ");
            foreach (char c in a + b)
            {
                Assert.IsTrue(char.IsLetterOrDigit(c) || "._-+@~".IndexOf(c) >= 0, $"'{c}' in a file name");
            }
        }

        [Test]
        public void SizesAreKeptWithinLimits()
        {
            Assert.AreEqual(PictureCacheNames.DefaultSize, PictureCacheNames.ClampSize(0));
            Assert.AreEqual(PictureCacheNames.MinSize, PictureCacheNames.ClampSize(1));
            Assert.AreEqual(PictureCacheNames.MaxSize, PictureCacheNames.ClampSize(100000));
            Assert.AreEqual(96, PictureCacheNames.ClampSize(96));
        }

        [Test]
        public void OnlyOldFilesOfThePictureAreStale()
        {
            const string id = "pack/house", now = "aaaaaaaaaaaaaaaa", before = "bbbbbbbbbbbbbbbb";
            Assert.IsTrue(PictureCacheNames.IsStale(PictureCacheNames.FileName(id, before, 128), id, now), "another hash");
            Assert.IsFalse(PictureCacheNames.IsStale(PictureCacheNames.FileName(id, now, 128), id, now));
            Assert.IsFalse(PictureCacheNames.IsStale(PictureCacheNames.FileName(id, now, 64), id, now), "another size of the same hash is kept");
            Assert.IsTrue(PictureCacheNames.IsStale(PictureCacheNames.Prefix(id) + now + "-128-v0.png", id, now), "an older look");
            Assert.IsFalse(PictureCacheNames.IsStale(PictureCacheNames.FileName("pack/house-tall", before, 128), id, now), "another asset");
            Assert.IsFalse(PictureCacheNames.IsStale(PictureCacheNames.FileName("pack/houses", before, 128), id, now), "another asset");
        }

        // --- the request queue ---

        [Test]
        public void NewestRequestGoesFirstAndRequestsAreNotRepeated()
        {
            var q = new PictureRequests();
            Assert.IsTrue(q.Request("a"));
            Assert.IsTrue(q.Request("b"));
            Assert.IsTrue(q.Request("c"));
            Assert.IsFalse(q.Request("a"), "already queued");
            Assert.AreEqual(3, q.Count);

            var order = new List<string>();
            while (q.TryNext(out string id))
            {
                order.Add(id);
                q.Done(id);
            }

            CollectionAssert.AreEqual(new[] { "a", "c", "b" }, order, "asking again moves a picture to the front");
            Assert.AreEqual(PictureState.Ready, q.StateOf("a"));
            Assert.IsFalse(q.Request("a"), "a ready picture is not made again");
        }

        [Test]
        public void APictureStillLoadingWaitsBehindTheOthersThenIsGivenUp()
        {
            var q = new PictureRequests();
            q.Request("slow");
            q.Request("quick");
            Assert.IsTrue(q.TryNext(out string first));
            Assert.AreEqual("quick", first);
            q.Request("later");
            Assert.IsTrue(q.TryNext(out string second));
            Assert.AreEqual("later", second);
            Assert.IsTrue(q.TryNext(out string third));
            Assert.AreEqual("slow", third);
            Assert.IsTrue(q.Defer("slow", 10));
            q.Request("newer");
            Assert.IsTrue(q.TryNext(out string next));
            Assert.AreEqual("newer", next, "a deferred picture goes behind the others");
            Assert.IsTrue(q.TryNext(out next));
            Assert.AreEqual("slow", next);
            Assert.IsTrue(q.Defer("slow", 10 + PictureRequests.GiveUpSeconds / 2));
            Assert.IsTrue(q.TryNext(out next));
            Assert.IsFalse(q.Defer(next, 10 + PictureRequests.GiveUpSeconds), "waited too long");
            Assert.AreEqual(PictureState.Failed, q.StateOf("slow"));
            Assert.IsFalse(q.Request("slow"), "a failed picture is not asked for again");
        }

        [Test]
        public void AForgottenPictureIsMadeAgain()
        {
            var q = new PictureRequests();
            q.Request("a");
            q.TryNext(out string id);
            q.Fail(id);
            q.Forget("a");
            Assert.AreEqual(PictureState.Unknown, q.StateOf("a"));
            Assert.IsTrue(q.Request("a"));

            q.Clear();
            Assert.AreEqual(0, q.Count);
            Assert.AreEqual(PictureState.Unknown, q.StateOf("a"));
        }
    }
}
