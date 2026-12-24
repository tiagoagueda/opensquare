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
    /// Landmarks with protected designs are held out of release builds (#917):
    /// the flag in asset.toml, what a release build removes, and the six
    /// landmarks of docs/LANDMARKS.md that carry it.
    /// </summary>
    public class ReleaseHoldTests
    {
        /// <summary>The six held assets and the id each had before it became a generic building (#917).</summary>
        static readonly (string Now, string Was)[] Generic =
        {
            ("core.landmarks-france/hollow-cube-arch", "core.landmarks-france/grande-arche"),
            ("core.landmarks-uk/glass-spire-tower", "core.landmarks-uk/the-shard"),
            ("core.landmarks-germany/wave-roof-concert-hall", "core.landmarks-germany/elbphilharmonie"),
            ("core.landmarks-north-europe/nine-sphere-pavilion", "core.landmarks-north-europe/atomium"),
            ("core.landmarks-north-europe/twisting-tower", "core.landmarks-north-europe/turning-torso"),
            ("core.landmarks-portugal/canopied-station", "core.landmarks-portugal/gare-do-oriente"),
        };

        static string[] Held => Generic.Select(g => g.Now).ToArray();

        const string Plain = "id = \"x\"\ntype = \"landmark\"\n\n[landmark]\nunique = true\nreal_name = \"X\"\n";

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            Assert.Fail("Assets/StreamingAssets/Packages not found");
            return null;
        }

        static string NewFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "os-hold-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        [Test]
        public void ReasonIsReadFromTheLandmarkTable()
        {
            Assert.That(ReleaseHold.ReasonIn(Plain + "hold_from_release = \"rights not checked\"\n"), Is.EqualTo("rights not checked"));
        }

        [Test]
        public void NoFlagMeansNoHold()
        {
            Assert.That(ReleaseHold.ReasonIn(Plain), Is.Null);
            Assert.That(ReleaseHold.ReasonIn("id = \"x\"\ntype = \"prop\"\n"), Is.Null);
        }

        [Test]
        public void AnEmptyOrNonStringReasonIsAnError()
        {
            Assert.Throws<ModException>(() => ReleaseHold.ReasonIn(Plain + "hold_from_release = \"\"\n"));
            Assert.Throws<ModException>(() => ReleaseHold.ReasonIn(Plain + "hold_from_release = true\n"));
        }

        [Test]
        public void TheFlagSurvivesReadingAndWritingAnAsset()
        {
            string toml = "id = \"x\"\nname = \"X\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 1\n\n" +
                          "[landmark]\nunique = true\nreal_name = \"X\"\nhold_from_release = \"why\"\n";
            AssetDefinition a = AssetDefinition.Parse(toml);
            Assert.That(a.HeldFromRelease, Is.EqualTo("why"));
            Assert.That(AssetDefinition.Parse(a.ToToml()).HeldFromRelease, Is.EqualTo("why"));
        }

        [Test]
        public void OnlyReleaseBuildsAreRelease()
        {
            Assert.That(ReleaseHold.IsRelease(null, new[] { "Unity.exe", "-batchmode" }), Is.False);
            Assert.That(ReleaseHold.IsRelease("", null), Is.False);
            Assert.That(ReleaseHold.IsRelease("0", new string[0]), Is.False);
            Assert.That(ReleaseHold.IsRelease("1", null), Is.True);
            Assert.That(ReleaseHold.IsRelease(null, new[] { "Unity.exe", "-releaseBuild" }), Is.True);
        }

        [Test]
        public void RemoveHeldDeletesOnlyTheHeldAssetFolders()
        {
            string pack = NewFolder();
            try
            {
                string assets = Path.Combine(pack, "assets");
                foreach (string id in new[] { "kept", "held-a", "held-b" })
                {
                    Directory.CreateDirectory(Path.Combine(assets, id));
                    File.WriteAllText(Path.Combine(assets, id, "model.glb"), "x");
                    string flag = id.StartsWith("held") ? "hold_from_release = \"r\"\n" : "";
                    File.WriteAllText(Path.Combine(assets, id, "asset.toml"), Plain + flag);
                }

                string blueprints = Path.Combine(pack, "blueprints");
                Directory.CreateDirectory(blueprints);
                foreach (string id in new[] { "kept", "held-a" })
                {
                    File.WriteAllText(Path.Combine(blueprints, id + ".json"), "{\"format\": 3, \"name\": \"X\", \"units\": [{\"id\": \"whole\", \"asset\": \"core.x/" + id + "\", \"x\": 0, \"z\": 0}]}");
                }

                List<string> removed = ReleaseHold.RemoveHeld(pack);

                Assert.That(removed, Is.EqualTo(new[] { "held-a", "held-b" }));
                Assert.That(File.Exists(Path.Combine(blueprints, "kept.json")), Is.True);
                Assert.That(File.Exists(Path.Combine(blueprints, "held-a.json")), Is.False, "a blueprint of a held asset goes with it");
                Assert.That(Directory.Exists(Path.Combine(assets, "kept")), Is.True);
                Assert.That(Directory.Exists(Path.Combine(assets, "held-a")), Is.False);
                Assert.That(Directory.Exists(Path.Combine(assets, "held-b")), Is.False);
            }
            finally
            {
                Directory.Delete(pack, true);
            }
        }

        [Test]
        public void APackageWithoutAssetsIsLeftAlone()
        {
            string pack = NewFolder();
            try
            {
                Assert.That(ReleaseHold.RemoveHeld(pack), Is.Empty);
            }
            finally
            {
                Directory.Delete(pack, true);
            }
        }

        [Test]
        public void AnAssetKeepsItsFormerIdThroughReadingAndWriting()
        {
            string toml = "id = \"x\"\nname = \"X\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 1\n\n" +
                          "[landmark]\nunique = true\nformer_id = \"core.old/y\"\n";
            AssetDefinition a = AssetDefinition.Parse(toml);
            Assert.That(a.FormerId, Is.EqualTo("core.old/y"));
            Assert.That(AssetDefinition.Parse(a.ToToml()).FormerId, Is.EqualTo("core.old/y"));
        }

        [Test]
        public void TheFormerIdNamesTheAssetInTheCatalogue()
        {
            var files = new Dictionary<string, string>
            {
                ["assets/new/asset.toml"] = "id = \"new\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 1\n\n[landmark]\nformer_id = \"test.pack/old\"\n",
                ["assets/new/model.glb"] = "x",
            };
            using ModPackage p = ModPackage.FromMemory("id = \"test.pack\"\nname = \"t\"\nversion = \"1.0.0\"\n", files);
            AssetCatalog c = AssetCatalog.Build(new[] { p }, new List<string>());
            CatalogAsset now = c.Find("test.pack/new");
            Assert.That(now, Is.Not.Null);
            Assert.That(c.Find("test.pack/old"), Is.SameAs(now));
            uint oldKey = AssetCatalog.KeyOf("test.pack/old");
            Assert.That(c.Canonical(oldKey), Is.EqualTo(now.Key), "a saved game's old key loads the new asset");
        }

        [Test]
        public void TheShippedGenericBuildingsStandForNoRealPlaceAndTakeOverTheOldIds()
        {
            string packages = PackagesFolder();
            var catalogue = AssetCatalog.Build(
                Generic.Select(g => g.Now.Split('/')[0]).Distinct().Select(pack => ModPackage.Open(Path.Combine(packages, pack))).ToList(), new List<string>());
            foreach ((string now, string was) in Generic)
            {
                CatalogAsset asset = catalogue.Find(now);
                Assert.That(asset, Is.Not.Null, now);
                Assert.That(asset.Definition.Location, Is.Null, now + " is placed by hand, not at a real place");
                Assert.That(asset.Definition.RealName, Is.Empty, now);
                Assert.That(asset.Definition.Unique, Is.False, now + " may be placed several times");
                Assert.That(asset.Definition.HeldFromRelease, Is.Not.Empty, now);
                Assert.That(catalogue.Find(was), Is.SameAs(asset), was + " is the old id of " + now);
            }
        }

        [Test]
        public void TheSixLandmarksAreHeldAndNoOtherAssetIs()
        {
            string packages = PackagesFolder();
            var held = new List<string>();
            foreach (string tomlPath in Directory.GetFiles(packages, "asset.toml", SearchOption.AllDirectories))
            {
                if (ReleaseHold.ReasonIn(File.ReadAllText(tomlPath)) != null)
                {
                    string asset = Path.GetDirectoryName(tomlPath);
                    string pack = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(asset)));
                    held.Add(pack + "/" + Path.GetFileName(asset));
                }
            }

            Assert.That(held.OrderBy(h => h, StringComparer.Ordinal), Is.EqualTo(Held.OrderBy(h => h, StringComparer.Ordinal)),
                "The held assets are listed in Tools/assets/release_hold.py and docs/LANDMARKS.md; keep the three in step.");
        }
    }
}
