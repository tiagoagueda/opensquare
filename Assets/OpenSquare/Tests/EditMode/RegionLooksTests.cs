using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Regions;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Asset aliases and region looks (#962): old ids load the asset that took
    /// their place, and an asset is drawn in its home region's look while its
    /// own key stays. Pure: runs in .NET too.
    /// </summary>
    public class RegionLooksTests
    {
        AssetCatalog m_Before;

        [SetUp]
        public void Remember()
        {
            m_Before = AssetCatalog.Current;
            RegionLooks.Reset();
        }

        [TearDown]
        public void PutBack()
        {
            RegionLooks.Reset();
            if (!ReferenceEquals(AssetCatalog.Current, m_Before)) AssetCatalog.Use(m_Before);
        }

        static string Asset(string id, string extra = "", string type = "prop") =>
            $"id = \"{id}\"\ntype = \"{type}\"\nmodel = \"model.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 1\n{extra}";

        static ModPackage Package(string id, string manifest, params (string id, string extra)[] assets)
        {
            var files = new Dictionary<string, string>();
            foreach ((string a, string extra) in assets)
            {
                files[$"assets/{a}/asset.toml"] = Asset(a, extra);
                files[$"assets/{a}/model.glb"] = "x";
            }

            return ModPackage.FromMemory($"id = \"{id}\"\nname = \"t\"\nversion = \"1.0.0\"\n{manifest}", files);
        }

        static uint Key(string id) => AssetCatalog.KeyOf(id);

        static AssetCatalog Build(List<string> errors, params ModPackage[] packages) => AssetCatalog.Build(packages, errors);

        // ------------------------------------------------------------ aliases

        [Test]
        public void AnAliasLoadsTheAssetThatTookItsPlace()
        {
            var errors = new List<string>();
            using ModPackage p = Package("test.new", "", ("bench", "aliases = [\"test.old/seat\", \"old-bench\"]\n"));
            AssetCatalog c = Build(errors, p);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(c.Find("test.old/seat").FullId, Is.EqualTo("test.new/bench"));
            Assert.That(c.Find("test.new/old-bench").FullId, Is.EqualTo("test.new/bench"), "an id alone is of its own package");
            Assert.That(c.Canonical(Key("test.old/seat")), Is.EqualTo(Key("test.new/bench")), "the key a save holds");
            Assert.That(c.All, Has.Count.EqualTo(1));
        }

        [Test]
        public void AnAliasComesBeforeAPackagesReplaces()
        {
            // The pack replaces the old one asset for asset, but its old bench is now called seat.
            var errors = new List<string>();
            using ModPackage p = Package("test.new", "replaces = [\"test.old\"]\n", ("bench", ""), ("seat", "aliases = [\"test.old/bench\"]\n"));
            AssetCatalog c = Build(errors, p);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(c.Find("test.old/bench").FullId, Is.EqualTo("test.new/seat"));
            Assert.That(c.Find("test.old/seat").FullId, Is.EqualTo("test.new/seat"));
        }

        [Test]
        public void AnAliasOfALiveIdIsRefused()
        {
            var errors = new List<string>();
            using ModPackage old = Package("test.old", "", ("bench", ""));
            using ModPackage p = Package("test.new", "",
                ("a", "aliases = [\"test.old/bench\"]\n"), ("b", "aliases = [\"b\"]\n"),
                ("c", "aliases = [\"test.gone/x\"]\n"), ("d", "aliases = [\"test.gone/x\"]\n"));
            AssetCatalog c = Build(errors, old, p);
            Assert.That(c.Find("test.old/bench").FullId, Is.EqualTo("test.old/bench"));
            Assert.That(c.Find("test.gone/x").FullId, Is.EqualTo("test.new/c"), "the first in load order keeps it");
            Assert.That(errors, Has.Count.EqualTo(3), string.Join("\n", errors));
            Assert.That(errors[0], Does.Contain("test.new/a").And.Contain("test.old/bench"));
            Assert.That(errors[1], Does.Contain("its own id"));
            Assert.That(errors[2], Does.Contain("test.new/d").And.Contain("test.new/c"));
        }

        // ------------------------------------------------------------ the keys

        [Test]
        public void TheKeysReadAndWrite()
        {
            AssetDefinition a = AssetDefinition.Parse(Asset("lamp-jp", "look_of = \"core.x/lamp\"\nregion = \"east-asia\"\naliases = [\"core.y/lamp\"]\n"));
            foreach (AssetDefinition d in new[] { a, AssetDefinition.Parse(a.ToToml()) })
            {
                Assert.That(d.LookOf, Is.EqualTo("core.x/lamp"));
                Assert.That(d.Regions, Is.EqualTo(new[] { "east-asia" }));
                Assert.That(d.Aliases, Is.EqualTo(new[] { "core.y/lamp" }));
            }

            string plain = AssetDefinition.Parse(Asset("lamp")).ToToml();
            Assert.That(plain, Does.Not.Contain("look_of"));
            Assert.That(plain, Does.Not.Contain("aliases"));
        }

        [TestCase("region = \"europe\"\n", "look_of")]
        [TestCase("look_of = \"lamp\"\n", "region")]
        [TestCase("look_of = \"lamp\"\nregion = \"asia\"\n", "unknown region")]
        [TestCase("look_of = \"lamp\"\nregion = \"europe\"\nregions = [\"africa\"]\n", "not both")]
        [TestCase("look_of = \"a/b/c\"\nregion = \"europe\"\n", "look_of")]
        [TestCase("aliases = [\"No Such\"]\n", "alias")]
        public void AnUnsoundKeyIsRefused(string extra, string why)
        {
            var e = Assert.Throws<ModException>(() => AssetDefinition.Parse(Asset("x", extra)));
            Assert.That(e.Message, Does.Contain(why));
        }

        [Test]
        public void TheChecksPointOutALookOfItself()
        {
            AssetDefinition a = AssetDefinition.Parse(Asset("lamp", "look_of = \"lamp\"\nregion = \"europe\"\n"));
            Assert.That(AssetChecks.Run(a, null).Any(r => r.Code == "look" && r.Severity == CheckSeverity.Error), Is.True);
        }

        // ------------------------------------------------------------ looks

        static AssetCatalog Lamps(List<string> errors)
        {
            ModPackage b = Package("test.base", "", ("lamp", ""), ("bench", ""));
            ModPackage r = Package("test.regions", "",
                ("lamp-kr", "look_of = \"test.base/lamp\"\nregion = \"east-asia\"\ncountries = [\"KR\"]\n"),
                ("lamp-asia", "look_of = \"test.base/lamp\"\nregion = \"east-asia\"\n"),
                ("lamp-asia-2", "look_of = \"test.base/lamp\"\nregion = \"east-asia\"\n"),
                ("lamp-europe", "look_of = \"test.base/lamp\"\nregion = \"europe\"\n"),
                ("lamp-gulf", "look_of = \"test.base/lamp\"\nregions = [\"middle-east\", \"africa\"]\n"));
            return Build(errors, b, r);
        }

        [Test]
        public void AnAssetIsDrawnInItsHomeRegionsLook()
        {
            var errors = new List<string>();
            AssetCatalog.Use(Lamps(errors));
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            uint lamp = Key("test.base/lamp");
            Assert.That(RegionLooks.Of(lamp), Is.EqualTo(lamp), "outside a game the asset is drawn as it is");

            int version = RegionLooks.Version;
            RegionLooks.Set(new[] { "east-asia" }, "", "JP");
            Assert.That(RegionLooks.Version, Is.Not.EqualTo(version), "views draw again");
            Assert.That(RegionLooks.Of(lamp), Is.EqualTo(Key("test.regions/lamp-asia")), "the first in load order for Japan");
            Assert.That(RegionLooks.Of("test.base/lamp"), Is.EqualTo("test.regions/lamp-asia"), "its picture too");
            Assert.That(RegionLooks.Of(Key("test.base/bench")), Is.EqualTo(Key("test.base/bench")), "no look: its own model");
            Assert.That(RegionLooks.Of(Key("test.regions/lamp-asia")), Is.EqualTo(Key("test.regions/lamp-asia")));
            RegionLooks.Set(new[] { "east-asia" }, "", "KR");
            Assert.That(RegionLooks.Of(lamp), Is.EqualTo(Key("test.regions/lamp-kr")));
            RegionLooks.Set(new[] { "east-asia" }, "", "");
            Assert.That(RegionLooks.Of(lamp), Is.EqualTo(Key("test.regions/lamp-asia")), "no country known: the region's, not Korea's");
            RegionLooks.Set(new[] { "africa" }, "", "");
            Assert.That(RegionLooks.Of(lamp), Is.EqualTo(Key("test.regions/lamp-gulf")), "a look for two regions");
            RegionLooks.Set(new[] { "oceania" }, "", "AU");
            Assert.That(RegionLooks.Of(lamp), Is.EqualTo(lamp), "no look for the region: the base");

            version = RegionLooks.Version;
            RegionLooks.Set(new[] { "oceania" }, "", "au");
            Assert.That(RegionLooks.Version, Is.EqualTo(version), "nothing changed");
            Assert.That(AssetCatalog.Current.Canonical(lamp), Is.EqualTo(lamp), "saves keep the base asset");
        }

        [Test]
        public void WithTwoHomeRegionsTheKitsGoesFirstAndWithAllNineNoneShows()
        {
            AssetCatalog.Use(Lamps(new List<string>()));
            uint lamp = Key("test.base/lamp");
            RegionLooks.Set(new[] { "europe", "middle-east" }, "", "TR");
            Assert.That(RegionLooks.Of(lamp), Is.EqualTo(Key("test.regions/lamp-europe")));
            RegionLooks.Set(new[] { "europe", "middle-east" }, "middle-east", "TR");
            Assert.That(RegionLooks.Of(lamp), Is.EqualTo(Key("test.regions/lamp-gulf")));
            RegionLooks.Set(WorldRegions.Ids, "", "");
            Assert.That(RegionLooks.Of(lamp), Is.EqualTo(lamp));
        }

        [Test]
        public void ALookIsNeverOfferedByItself()
        {
            AssetCatalog c = Lamps(new List<string>());
            Assert.That(c.Props.Select(a => a.FullId), Is.EquivalentTo(new[] { "test.base/lamp", "test.base/bench" }));
            Assert.That(c.Find("test.regions/lamp-asia"), Is.Not.Null, "still in the catalogue, to be drawn");
            Assert.That(c.Looks.Count, Is.EqualTo(1));
        }

        [Test]
        public void ALookOfALookOfNothingOrOfAnotherTypeIsNeverDrawn()
        {
            var errors = new List<string>();
            using ModPackage p = Package("test.p", "",
                ("lamp", ""), ("look", "look_of = \"lamp\"\nregion = \"europe\"\n"),
                ("chain", "look_of = \"look\"\nregion = \"europe\"\n"), ("lost", "look_of = \"test.gone/x\"\nregion = \"europe\"\n"));
            using ModPackage shop = ModPackage.FromMemory("id = \"test.q\"\nname = \"t\"\nversion = \"1.0.0\"\n", new Dictionary<string, string>
            {
                ["assets/hall/asset.toml"] = Asset("hall", "look_of = \"test.p/lamp\"\nregion = \"africa\"\n", "landmark"),
                ["assets/hall/model.glb"] = "x",
            });
            AssetCatalog c = Build(errors, p, shop);
            Assert.That(errors, Has.Count.EqualTo(3), string.Join("\n", errors));
            Assert.That(c.Looks.Choose(new[] { "europe" }, "").Single().Value.FullId, Is.EqualTo("test.p/look"));
            Assert.That(c.Looks.Choose(new[] { "africa" }, ""), Is.Empty);
            Assert.That(c.Props.Single().FullId, Is.EqualTo("test.p/lamp"));
            Assert.That(c.Landmarks, Is.Empty);
        }
    }
}
