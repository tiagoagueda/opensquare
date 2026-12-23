using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Sign conventions as data (#962): the shipped ones, what a file may say,
    /// and that a place shows its own kit's signs and no other's. Pure: runs in .NET too.
    /// </summary>
    public class SignConventionsTests
    {
        static string Packages()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string packages = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(packages)) return packages;
                }
            }

            Assert.Fail("the repository's packages were not found");
            return null;
        }

        /// <summary>The conventions the game ships.</summary>
        internal static SignConventions Shipped()
        {
            var errors = new List<string>();
            var result = new SignConventions();
            foreach (string file in Directory.GetFiles(Path.Combine(Packages(), "core.europe-signs", "signs"), "*.toml").OrderBy(f => f, System.StringComparer.Ordinal))
            {
                result.Add(SignConvention.Parse(file, File.ReadAllText(file), errors));
            }

            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return result;
        }

        static RegionKit Kit(string text)
        {
            var errors = new List<string>();
            RegionKit kit = RegionKit.Parse("test.toml", "id = \"k\"\nname = \"K\"\n" + text, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return kit;
        }

        [Test]
        public void TheShippedViennaConventionIsTheOneShownWithoutPackages()
        {
            SpeedSignStyle data = Shipped().Get("vienna").Metric, own = SpeedSignStyles.Vienna;
            Assert.That(data.Id, Is.EqualTo(own.Id));
            Assert.That(data.ModelPrefix, Is.EqualTo(own.ModelPrefix));
            Assert.That(data.Limits, Is.EquivalentTo(own.Limits));
            Assert.That(data.ZonePrefix, Is.EqualTo(own.ZonePrefix));
            Assert.That(data.ZoneLimits, Is.EquivalentTo(own.ZoneLimits));
            Assert.That(data.LaneSigns, Is.EqualTo(own.LaneSigns));
            Assert.That(new SignConventions().Default(UnitSystem.Imperial), Is.SameAs(own), "nothing loaded");
        }

        [Test]
        public void EverySignAShippedConventionOrKitNamesExists()
        {
            var styles = new List<SpeedSignStyle>();
            foreach (SignConvention c in Shipped().All) styles.AddRange(new[] { c.Metric, c.Imperial });
            foreach (string file in Directory.GetFiles(Packages(), "*.toml", SearchOption.AllDirectories).Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "regions"))
            {
                RegionKit kit = RegionKit.Parse(file, File.ReadAllText(file), null);
                styles.Add(kit.Signs);
                if (kit.Convention.Length > 0) Assert.That(Shipped().Get(kit.Convention), Is.Not.Null, file);
            }

            foreach (SpeedSignStyle s in styles.Where(s => s != null))
            {
                foreach (string model in s.Limits.Select(l => s.ModelPrefix + l).Concat(s.ZoneLimits.Select(l => s.ZonePrefix + l)))
                {
                    string[] id = model.Split('/');
                    Assert.That(Directory.Exists(Path.Combine(Packages(), id[0], "assets", id[1])), Is.True, model);
                }
            }
        }

        [Test]
        public void WithoutAKitTheUnitsChooseBetweenTheConventions()
        {
            SignConventions c = Shipped();
            Assert.That(SpeedSignStyles.For(null, UnitSystem.Metric, c), Is.SameAs(c.Get("vienna").Metric));
            Assert.That(SpeedSignStyles.For(null, UnitSystem.Imperial, c), Is.SameAs(c.Get("us").Imperial));
        }

        [Test]
        public void AKitsConventionIsShownWhateverTheUnits()
        {
            SignConventions c = Shipped();
            RegionKit us = Kit("units = \"imperial\"\nsigns = \"us\"\n");
            Assert.That(us.Signs, Is.Null);
            Assert.That(us.Convention, Is.EqualTo("us"));
            Assert.That(SpeedSignStyles.For(us, UnitSystem.Imperial, c), Is.SameAs(c.Get("us").Imperial));
            Assert.That(SpeedSignStyles.For(us, UnitSystem.Metric, c), Is.SameAs(c.Get("us").Imperial), "American signs are in mph for every player");

            c.Add(SignConvention.Parse("both", "id = \"both\"\nname = \"Both\"\n[metric]\nmodel_prefix = \"a/k-\"\nlimits = [30]\n[imperial]\nmodel_prefix = \"a/m-\"\nlimits = [20]\n", null));
            RegionKit both = Kit("signs = \"both\"\n");
            Assert.That(SpeedSignStyles.For(both, UnitSystem.Metric, c).ModelPrefix, Is.EqualTo("a/k-"));
            Assert.That(SpeedSignStyles.For(both, UnitSystem.Imperial, c).ModelPrefix, Is.EqualTo("a/m-"), "the units break the tie");

            RegionKit own = Kit("[signs]\nmodel_prefix = \"a/own-\"\nlimits = [30]\n");
            Assert.That(SpeedSignStyles.For(own, UnitSystem.Imperial, c), Is.SameAs(own.Signs));
            Assert.That(SpeedSignStyles.For(Kit(""), UnitSystem.Imperial, c), Is.SameAs(c.Get("vienna").Metric), "a metric place with no signs of its own");
            Assert.That(SpeedSignStyles.For(Kit("signs = \"nowhere\"\n"), UnitSystem.Metric, c), Is.SameAs(c.Get("vienna").Metric), "a convention that is not loaded");
        }

        [Test]
        public void AKitsSignsAndBoardsStayInItsOwnCountry()
        {
            RegionKitCatalog before = RegionKitCatalog.Current;
            SignConventions conventions = SignConventions.Current;
            try
            {
                SignConventions.Current = Shipped();
                var catalog = new RegionKitCatalog();
                catalog.Add(Kit("countries = [\"JP\"]\n[signs]\nmodel_prefix = \"a/jp-\"\nlimits = [40]\n[rail_boards]\nmodel_prefix = \"a/rail-\"\nlimits = [40]\n"));
                RegionKitCatalog.Use(catalog);
                RegionKitCatalog.Choose("PT", new[] { "europe" });
                Assert.That(SpeedSignStyles.InForce(UnitSystem.Metric).Id, Is.EqualTo("vienna"), "Japan's signs are not Portugal's");
                Assert.That(RailBoardStyles.InForce(UnitSystem.Metric), Is.SameAs(RailBoardStyles.Metric));
                RegionKitCatalog.Choose("JP", new[] { "east-asia" });
                Assert.That(SpeedSignStyles.InForce(UnitSystem.Metric).ModelPrefix, Is.EqualTo("a/jp-"));
                Assert.That(RailBoardStyles.InForce(UnitSystem.Imperial).ModelPrefix, Is.EqualTo("a/rail-"), "whatever the player's units");
            }
            finally
            {
                RegionKitCatalog.ChooseNone();
                RegionKitCatalog.Use(before);
                SignConventions.Current = conventions;
            }
        }

        [Test]
        public void ARealPlaceWithoutAKitIsSignedInItsOwnUnitsNotThePlayers()
        {
            RegionKitCatalog before = RegionKitCatalog.Current;
            SignConventions conventions = SignConventions.Current;
            try
            {
                SignConventions.Current = Shipped();
                RegionKitCatalog.Use(new RegionKitCatalog());
                RegionKitCatalog.Choose("PT", new[] { "europe" }, realPlace: true);
                Assert.That(SpeedSignStyles.InForce(UnitSystem.Imperial).Id, Is.EqualTo("vienna"), "no American plates in Lisbon");
                Assert.That(SpeedSignStyles.InForce(UnitSystem.Imperial).Units, Is.EqualTo(UnitSystem.Metric));
                Assert.That(RailBoardStyles.InForce(UnitSystem.Imperial), Is.SameAs(RailBoardStyles.Metric));

                RegionKitCatalog.Choose("PT", new[] { "europe" });
                Assert.That(SpeedSignStyles.InForce(UnitSystem.Imperial).Id, Is.EqualTo("us"), "an invented map: the player's units choose");
                Assert.That(RailBoardStyles.InForce(UnitSystem.Imperial), Is.SameAs(RailBoardStyles.Imperial));

                RegionKitCatalog.Choose("PT", new[] { "europe" }, realPlace: true);
                RegionKitCatalog.ChooseNone();
                Assert.That(RegionKitCatalog.RealPlace, Is.False, "a game's end forgets it");
            }
            finally
            {
                RegionKitCatalog.ChooseNone();
                RegionKitCatalog.Use(before);
                SignConventions.Current = conventions;
            }
        }

        [Test]
        public void TheBritishKitNamesItsConventionAndSignsInMilesWithRings()
        {
            var errors = new List<string>();
            RegionKit gb = RegionKit.Parse("gb.toml", File.ReadAllText(Path.Combine(Packages(), "core.europe-signs", "regions", "gb.toml")), errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(gb.Convention, Is.EqualTo("uk"));
            foreach (UnitSystem units in new[] { UnitSystem.Metric, UnitSystem.Imperial })
            {
                SpeedSignStyle signs = SpeedSignStyles.For(gb, units, Shipped());
                Assert.That(signs.ModelFor(RoadSpeedSteps.FromDisplay(30, UnitSystem.Imperial)), Is.EqualTo("core.europe-signs/speed-limit-30"), "30 mph in " + units);
            }

            SignConventions c = Shipped();
            Assert.That(c.Default(UnitSystem.Imperial), Is.SameAs(c.Get("us").Imperial), "and an invented map read in miles keeps the American plates");
        }

        [TestCase("name = \"X\"\n[metric]\nmodel_prefix = \"p\"\nlimits = [30]\n", "'id'")]
        [TestCase("id = \"x\"\n[metric]\nmodel_prefix = \"p\"\nlimits = [30]\n", "'name'")]
        [TestCase("id = \"x\"\nname = \"X\"\n", "[metric]")]
        [TestCase("id = \"x\"\nname = \"X\"\n[furlongs]\nlimits = [30]\n", "furlongs")]
        [TestCase("id = \"x\"\nname = \"X\"\n[metric]\nlimits = [30]\n", "[metric] 'model_prefix'")]
        [TestCase("id = \"x\"\nname = \"X\"\n[imperial]\nmodel_prefix = \"p\"\n", "[imperial] 'limits'")]
        [TestCase("id = \"x\"\nname = \"X\"\n[metric]\nid = \"y\"\nmodel_prefix = \"p\"\nlimits = [30]\n", "'id'")]
        public void AnUnsoundConventionIsRefused(string text, string why)
        {
            var errors = new List<string>();
            Assert.That(SignConvention.Parse("t", text, errors), Is.Null);
            Assert.That(errors.Single(), Does.Contain(why));
        }

        [Test]
        public void PackagesAddConventionsAndALaterOneOfTheSameIdWins()
        {
            string Toml(string id, string prefix) => $"id = \"{id}\"\nname = \"{id}\"\n[metric]\nmodel_prefix = \"{prefix}\"\nlimits = [30]\n";
            ModPackage Package(string id, params (string path, string text)[] files) =>
                ModPackage.FromMemory($"id = \"{id}\"\nname = \"t\"\nversion = \"1.0.0\"\n", files.ToDictionary(f => f.path, f => f.text));
            using ModPackage first = Package("test.first", ("signs/vienna.toml", Toml("vienna", "a/")), ("signs/other.toml", Toml("other", "b/")));
            using ModPackage second = Package("test.second", ("signs/vienna.toml", Toml("vienna", "c/")), ("signs/broken.toml", "id = 3\n"), ("signs/readme.md", "not a convention"));
            var errors = new List<string>();
            SignConventions loaded = SignConventions.Load(new[] { first, second }, errors);
            Assert.That(loaded.All.Select(c => c.Id), Is.EqualTo(new[] { "vienna", "other" }).Or.EqualTo(new[] { "other", "vienna" }));
            Assert.That(loaded.Get("vienna").Metric.ModelPrefix, Is.EqualTo("c/"));
            Assert.That(errors.Single(), Does.Contain("broken"));

            RegionKitCatalog kits = RegionKitCatalog.Load(new[] { Package("test.kits", ("regions/k.toml", "id = \"k\"\nname = \"K\"\nsigns = \"nowhere\"\n")) }, errors, loaded);
            Assert.That(kits.Get("k"), Is.Not.Null, "the kit is kept");
            Assert.That(errors.Last(), Does.Contain("nowhere"));
        }

        [Test]
        public void AKitsSignsMustBeAnIdOrATable()
        {
            var errors = new List<string>();
            Assert.That(RegionKit.Parse("t", "id = \"x\"\nname = \"X\"\nsigns = \"Not An Id\"\n", errors), Is.Null);
            Assert.That(RegionKit.Parse("t", "id = \"x\"\nname = \"X\"\nsigns = 3\n", errors), Is.Null);
            Assert.That(errors, Has.Count.EqualTo(2));
        }
    }
}
