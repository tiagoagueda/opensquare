using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Region kits (issue #771, docs/MODDING.md "Region kits"): the shipped United States
    /// kit, what a kit may and may not say, and the catalog that registers its styles.
    /// Pure: runs in .NET too.
    /// </summary>
    public class RegionKitTests
    {
        const string UsKit = "core.kit-us/regions/us.toml";
        const string CanadaKit = "core.region-north-america/regions/ca.toml";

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

        static RegionKit Us()
        {
            var errors = new List<string>();
            RegionKit kit = RegionKit.Parse(UsKit, File.ReadAllText(Path.Combine(Packages(), UsKit)), errors);
            Assert.That(errors, Is.Empty);
            Assert.That(kit, Is.Not.Null);
            return kit;
        }

        static RegionKit Parse(string text, out List<string> errors)
        {
            errors = new List<string>();
            return RegionKit.Parse("test.toml", text, errors);
        }

        [Test]
        public void TheShippedKitBundlesUnitsSignsMarkingsCurrencyBuildingsAndNames()
        {
            RegionKit kit = Us();
            Assert.That(kit.Id, Is.EqualTo("us"));
            Assert.That(kit.Countries, Is.EqualTo(new[] { "US" }));
            Assert.That(kit.Units, Is.EqualTo(UnitSystem.Imperial));
            Assert.That(kit.Buildings, Is.EqualTo(BuildingRegion.NorthAmerica));
            Assert.That(kit.Culture, Is.EqualTo("us"));
            Assert.That(kit.Markings.CentreColour, Is.EqualTo(MarkingColour.Yellow));
            Assert.That(kit.Markings.GiveWayTeeth, Is.True);
            Assert.That(kit.Markings.Id, Is.EqualTo(kit.Signs.Id), "markings share the signs' id");
            Assert.That(kit.Currency.Code, Is.EqualTo("USD"));
            Assert.That(kit.Currency.Wrap("12", false), Is.EqualTo("$12"));
            Assert.That(kit.Signs.ModelFor(11.176f), Is.EqualTo("core.europe-signs/speed-limit-mph-25"), "25 mph");
            Assert.That(kit.Signs.ModelFor(11.0f), Is.Null, "not a whole limit");
        }

        [Test]
        public void TheKitsMarkingsMatchTheGamesOwnForTheSameRegion()
        {
            // The kit says in data what the built-in style says in code, so loading it changes nothing.
            RoadMarkingStyle kit = Us().Markings, own = RoadMarkingStyles.UnitedStates;
            Assert.That(kit.CentreColour, Is.EqualTo(own.CentreColour));
            Assert.That(kit.DashLength, Is.EqualTo(own.DashLength));
            Assert.That(kit.DashGap, Is.EqualTo(own.DashGap));
            Assert.That(kit.FastFrom, Is.EqualTo(own.FastFrom));
            Assert.That(kit.ParkingEdge, Is.EqualTo(own.ParkingEdge));
            Assert.That(kit.BufferEdge, Is.EqualTo(own.BufferEdge));
            Assert.That(kit.MouthEdge, Is.EqualTo(own.MouthEdge));
            Assert.That(kit.GiveWayTeeth, Is.EqualTo(own.GiveWayTeeth));
            Assert.That(kit.LaneArrows, Is.EqualTo(own.LaneArrows));
            SpeedSignStyle ownSigns = SignConventionsTests.Shipped().Get("us").Imperial, signs = Us().Signs;
            Assert.That(signs.Limits, Is.EquivalentTo(ownSigns.Limits));
            Assert.That(signs.ModelPrefix, Is.EqualTo(ownSigns.ModelPrefix));
            Assert.That(signs.LaneSigns, Is.EqualTo(ownSigns.LaneSigns));
        }

        [Test]
        public void EveryModelAndPackageTheShippedKitNamesExists()
        {
            RegionKit kit = Us();
            string packages = Packages();
            foreach (int limit in kit.Signs.Limits)
            {
                string model = kit.Signs.ModelPrefix + limit;
                string package = model.Substring(0, model.IndexOf('/'));
                string asset = model.Substring(model.IndexOf('/') + 1);
                Assert.That(Directory.Exists(Path.Combine(packages, package, "assets", asset)), Is.True, model);
            }

            foreach (string package in kit.Packages) Assert.That(Directory.Exists(Path.Combine(packages, package)), Is.True, package);
            var present = new HashSet<string>(Directory.GetDirectories(packages).Select(Path.GetFileName));
            Assert.That(kit.Problems(present), Is.Empty);
        }

        [Test]
        public void TheCanadianKitReadsKilometresDollarsAndTheNorthAmericanRules()
        {
            // Issues #779 and #965: Canada shares the United States' rules and buildings but
            // reads km/h, pays in Canadian dollars and names its people in English and French.
            var errors = new List<string>();
            RegionKit kit = RegionKit.Parse(CanadaKit, File.ReadAllText(Path.Combine(Packages(), CanadaKit)), errors);
            Assert.That(errors, Is.Empty);
            Assert.That(kit, Is.Not.Null);
            Assert.That(kit.Id, Is.EqualTo("ca"));
            Assert.That(kit.Countries, Is.EqualTo(new[] { "CA" }));
            Assert.That(kit.Units, Is.EqualTo(UnitSystem.Metric));
            Assert.That(kit.Buildings, Is.EqualTo(BuildingRegion.NorthAmerica));
            Assert.That(kit.Culture, Is.EqualTo("canada"));
            Assert.That(kit.Signs.ModelFor(50f / 3.6f), Is.EqualTo("core.region-north-america/na-ca-speed-limit-50"), "its own km/h plates (#962)");
            Assert.That(kit.Ruleset, Is.EqualTo("core.rules-north-america/north-america"));
            Assert.That(kit.Ruleset, Is.EqualTo(Us().Ruleset), "both countries play by the same rules");
            Assert.That(kit.Currency.Code, Is.EqualTo("CAD"));
            Assert.That(kit.Markings.CentreColour, Is.EqualTo(MarkingColour.Yellow));
            Assert.That(kit.Packages, Has.Member("core.region-north-america"));
            Assert.That(Us().Packages, Has.Member("core.region-north-america"));

            string packages = Packages();
            foreach (string package in kit.Packages) Assert.That(Directory.Exists(Path.Combine(packages, package)), Is.True, package);
        }

        [Test]
        public void AKitAsksForPackagesThatAreNotLoaded()
        {
            RegionKit kit = Parse("id = \"x\"\nname = \"X\"\npackages = [\"a.b\"]\nruleset = \"c.d/e\"\n", out _);
            List<string> problems = kit.Problems(new HashSet<string>());
            Assert.That(problems, Has.Count.EqualTo(2));
            Assert.That(problems[0], Does.Contain("a.b"));
            Assert.That(problems[1], Does.Contain("c.d"));
            Assert.That(Parse("id = \"x\"\nname = \"X\"\nruleset = \"nope\"\n", out _).Problems(new HashSet<string>()), Has.Count.EqualTo(1));
        }

        [Test]
        public void ACountryNeedsNothingInCodeToHaveAKit()
        {
            // A kit for any place at all, built from data alone: Japan, metric, family-first culture.
            RegionKit kit = Parse(@"
id = ""japan""
name = ""Japan""
countries = [""jp""]
culture = ""JA""
units = ""metric""
buildings = ""generic""
[signs]
model_prefix = ""x.signs/limit-""
limits = [20, 30, 40, 50, 60]
zone_prefix = ""x.signs/zone-""
zone_limits = [30]
[markings]
centre_colour = ""white""
bike_edge = ""dashed""
[currency]
code = ""JPY""
symbol = ""¥""
price_scale = 160
", out List<string> errors);
            Assert.That(errors, Is.Empty);
            Assert.That(kit.Countries, Is.EqualTo(new[] { "JP" }));
            Assert.That(kit.Culture, Is.EqualTo("ja"));
            Assert.That(kit.Signs.Id, Is.EqualTo("japan"), "the signs take the kit's id");
            Assert.That(kit.Signs.ZoneModelFor(8.33f, new[] { 13.9f }), Is.EqualTo("x.signs/zone-30"));
            Assert.That(kit.Markings.BikeEdge, Is.EqualTo(EdgeLineKind.Dashed));
            Assert.That(kit.Currency.PriceScale, Is.EqualTo(160));
        }

        [TestCase("name = \"X\"\n", "'id'")]
        [TestCase("id = \"X\"\nname = \"X\"\n", "'id'")]
        [TestCase("id = \"-x\"\nname = \"X\"\n", "'id'")]
        [TestCase("id = \"x\"\n", "'name'")]
        [TestCase("id = \"x\"\nname = \"X\"\nfrobnicate = 1\n", "frobnicate")]
        [TestCase("id = \"x\"\nname = \"X\"\ncountries = [\"USA\"]\n", "USA")]
        [TestCase("id = \"x\"\nname = \"X\"\ncountries = [1]\n", "countries")]
        [TestCase("id = \"x\"\nname = \"X\"\nunits = \"furlongs\"\n", "units")]
        [TestCase("id = \"x\"\nname = \"X\"\nbuildings = \"7\"\n", "buildings")]
        [TestCase("id = \"x\"\nname = \"X\"\nbuildings = \"Atlantis\"\n", "buildings")]
        [TestCase("id = \"x\"\nname = \"X\"\n[signs]\nlimits = [30]\n", "model_prefix")]
        [TestCase("id = \"x\"\nname = \"X\"\n[signs]\nmodel_prefix = \"p\"\nlimits = []\n", "limits")]
        [TestCase("id = \"x\"\nname = \"X\"\n[signs]\nmodel_prefix = \"p\"\nlimits = [30]\nzone_prefix = \"z\"\n", "zone_limits")]
        [TestCase("id = \"x\"\nname = \"X\"\n[signs]\nmodel_prefix = \"p\"\nlimits = [30]\ncolour = \"red\"\n", "colour")]
        [TestCase("id = \"x\"\nname = \"X\"\n[markings]\ncentre_colour = \"blue\"\n", "centre_colour")]
        [TestCase("id = \"x\"\nname = \"X\"\n[markings]\ndash_length = 0\n", "dash_length")]
        [TestCase("id = \"x\"\nname = \"X\"\n[markings]\ndash_length = 1000\n", "dash_length")]
        [TestCase("id = \"x\"\nname = \"X\"\n[markings]\nparking_edge = \"wavy\"\n", "parking_edge")]
        [TestCase("id = \"x\"\nname = \"X\"\n[markings]\nlane_arrows = 3\n", "lane_arrows")]
        [TestCase("id = \"x\"\nname = \"X\"\n[markings]\nsparkles = true\n", "sparkles")]
        [TestCase("id = \"x\"\nname = \"X\"\n[currency]\ncode = \"US\"\n", "symbol")]
        [TestCase("id = \"x\"\nname = \"X\"\n[currency]\nsymbol = \"$\"\nprice_scale = 0\n", "price_scale")]
        [TestCase("id = \"x\"\nname = \"X\"\n[currency]\nsymbol = \"$\"\nformat = \"no slot\"\n", "format")]
        [TestCase("id = \"x\"\nname = \"X\"\n[currency]\nsymbol = \"$\"\nrate = 1\n", "rate")]
        [TestCase("this is not toml", "")]
        public void AKitThatIsNotSoundIsRefusedWithItsReason(string text, string reason)
        {
            RegionKit kit = Parse(text, out List<string> errors);
            Assert.That(kit, Is.Null);
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(errors[0], Does.StartWith("test.toml: "));
            Assert.That(errors[0], Does.Contain(reason));
        }

        [Test]
        public void AHostileKitCannotMakeHugeListsOrControlCharacters()
        {
            string many = string.Join(", ", Enumerable.Range(1, RegionKit.MaxList + 1).Select(i => i.ToString()));
            Assert.That(Parse($"id = \"x\"\nname = \"X\"\n[signs]\nmodel_prefix = \"p\"\nlimits = [{many}]\n", out _), Is.Null);
            string packages = string.Join(", ", Enumerable.Range(1, RegionKit.MaxList + 1).Select(i => "\"p" + i + "\""));
            Assert.That(Parse($"id = \"x\"\nname = \"X\"\npackages = [{packages}]\n", out _), Is.Null);
            Assert.That(Parse("id = \"x\"\nname = \"Bad\\u0007Name\"\n", out List<string> errors), Is.Null);
            Assert.That(errors[0], Does.Contain("control"));
            Assert.That(Parse($"id = \"x\"\nname = \"{new string('n', 61)}\"\n", out _), Is.Null);
            Assert.That(Parse("id = \"x\"\nname = \"X\"\n[signs]\nmodel_prefix = \"p\"\nlimits = [99999]\n", out _), Is.Null);
        }

        [Test]
        public void AKitNamesItsCalendar()
        {
            Assert.That(Us().Calendar, Is.EqualTo("core.festive/north-america"));
            Assert.That(Parse("id = \"x\"\nname = \"X\"\n", out _).Calendar, Is.Empty);
            Assert.That(Parse("id = \"x\"\nname = \"X\"\ncalendar = \"china\"\n", out List<string> errors), Is.Null);
            Assert.That(errors.Single(), Does.Contain("calendar"));
        }

        [Test]
        public void TheCatalogFindsKitsByIdAndCountryAndALaterOneReplaces()
        {
            var catalog = new RegionKitCatalog();
            catalog.Add(Parse("id = \"a\"\nname = \"A\"\ncountries = [\"AA\", \"BB\"]\n", out _));
            catalog.Add(Parse("id = \"b\"\nname = \"B\"\ncountries = [\"BB\"]\n", out _));
            Assert.That(catalog.ForCountry("aa").Id, Is.EqualTo("a"));
            Assert.That(catalog.ForCountry("BB").Id, Is.EqualTo("b"), "the last loaded wins");
            Assert.That(catalog.ForCountry("ZZ"), Is.Null);
            Assert.That(catalog.ForCountry(null), Is.Null);
            catalog.Add(Parse("id = \"a\"\nname = \"A again\"\n", out _));
            Assert.That(catalog.Count, Is.EqualTo(2));
            Assert.That(catalog.Get("a").Name, Is.EqualTo("A again"));
            Assert.That(catalog.Get("nope"), Is.Null);
        }

        [Test]
        public void ACountryNamesInItsKitsCultureElseItsOwn()
        {
            var catalog = new RegionKitCatalog();
            catalog.Add(Us());
            Assert.That(catalog.CultureFor("us"), Is.EqualTo("us"));
            Assert.That(catalog.CultureFor("PT"), Is.EqualTo("pt"), "no kit: the country's own code");
            Assert.That(catalog.CultureFor(null), Is.EqualTo(string.Empty));
        }

        [Test]
        public void TheRegionPicksTheMarkingsNotThePlayersUnits()
        {
            RegionKitCatalog before = RegionKitCatalog.Current;
            RegionKit inForce = RegionKitCatalog.InForce;
            UnitSystem units = DisplayUnits.System;
            try
            {
                var catalog = new RegionKitCatalog();
                catalog.Add(Us());
                RegionKitCatalog.Use(catalog);
                RegionKitCatalog.ChooseNone();
                DisplayUnits.System = UnitSystem.Imperial;
                Assert.That(RoadMarkingStyles.Active, Is.SameAs(RoadMarkingStyles.Vienna), "miles do not repaint a city without a kit (#1406)");
                RegionKitCatalog.Choose("US", null);
                DisplayUnits.System = UnitSystem.Metric;
                Assert.That(RoadMarkingStyles.Active, Is.SameAs(catalog.Get("us").Markings));
            }
            finally
            {
                DisplayUnits.System = units;
                RegionKitCatalog.Use(before);
                if (inForce != null && inForce.Countries.Count > 0) RegionKitCatalog.Choose(inForce.Countries[0], null);
                else RegionKitCatalog.ChooseNone();
            }
        }

        [Test]
        public void AKitThatNamesASignConventionGetsTheMarkingsThatGoWithIt()
        {
            RegionKitCatalog before = RegionKitCatalog.Current;
            RegionKit inForce = RegionKitCatalog.InForce;
            SignConventions conventions = SignConventions.Current;
            try
            {
                var errors = new List<string>();
                RegionKit kit = RegionKit.Parse("test.toml", "id = \"named\"\nname = \"Named\"\ncountries = [\"US\"]\nunits = \"imperial\"\nsigns = \"us\"\n", errors);
                Assert.That(errors, Is.Empty, string.Join("\n", errors));
                Assert.That(kit.Signs, Is.Null);
                Assert.That(kit.Markings, Is.Null);
                SignConventions.Current = SignConventionsTests.Shipped();
                var catalog = new RegionKitCatalog();
                catalog.Add(kit);
                RegionKitCatalog.Use(catalog);
                RegionKitCatalog.Choose("US", null);
                Assert.That(RoadMarkingStyles.Active, Is.SameAs(RoadMarkingStyles.UnitedStates));
            }
            finally
            {
                SignConventions.Current = conventions;
                RegionKitCatalog.Use(before);
                if (inForce != null && inForce.Countries.Count > 0) RegionKitCatalog.Choose(inForce.Countries[0], null);
                else RegionKitCatalog.ChooseNone();
            }
        }

        [Test]
        public void UsingACatalogRegistersItsStylesAndTheNextCatalogTakesThemAway()
        {
            RegionKitCatalog before = RegionKitCatalog.Current;
            RegionKitCatalog.Use(null); // the running game's kits (core.kit-us in Unity) are not this test's
            int markings = RoadMarkingStyles.All.Count;
            try
            {
                var first = new RegionKitCatalog();
                first.Add(Us());
                RegionKitCatalog.Use(first);
                Assert.That(RoadMarkingStyles.All.Count, Is.EqualTo(markings + 1));
                Assert.That(RoadMarkingStyles.For("us"), Is.SameAs(first.Get("us").Markings));

                // A reload gives a new catalog: styles never stack.
                var second = new RegionKitCatalog();
                second.Add(Us());
                RegionKitCatalog.Use(second);
                Assert.That(RoadMarkingStyles.All.Count, Is.EqualTo(markings + 1));
                Assert.That(RoadMarkingStyles.All, Has.No.Member(first.Get("us").Markings));
                RegionKitCatalog.Use(null);
                Assert.That(RoadMarkingStyles.All.Count, Is.EqualTo(markings));
            }
            finally
            {
                RegionKitCatalog.Use(before);
            }
        }

        [Test]
        public void TheShippedKitHasRailSpeedBoardsInMilesAnHourThatExist()
        {
            // #1002: the United States signs its railways in mph, on the game's plain board.
            RegionKit kit = Us();
            Assert.That(kit.RailBoards, Is.Not.Null);
            Assert.That(kit.RailBoards.Units, Is.EqualTo(UnitSystem.Imperial));
            Assert.That(kit.RailBoards.ModelFor(79f * 1.609344f), Is.EqualTo("core.europe-signs/rail-speed-mph-75"), "79 mph shows the board below");
            Assert.That(kit.RailBoards.ModelFor(50f * 1.609344f), Is.EqualTo("core.europe-signs/rail-speed-mph-50"));
            string packages = Packages();
            foreach (int limit in kit.RailBoards.Limits)
            {
                string model = kit.RailBoards.ModelPrefix + limit;
                string asset = model.Substring(model.IndexOf('/') + 1);
                Assert.That(Directory.Exists(Path.Combine(packages, model.Substring(0, model.IndexOf('/')), "assets", asset)), Is.True, model);
            }
        }

        [TestCase("[rail_boards]\nmodel_prefix = \"a/b-\"\n", "'limits'")]
        [TestCase("[rail_boards]\nlimits = [10]\n", "model_prefix")]
        [TestCase("[rail_boards]\nmodel_prefix = \"a/b-\"\nlimits = [0, 10]\n", "'limits'")]
        [TestCase("[rail_boards]\nmodel_prefix = \"a/b-\"\nlimits = [10]\nsize = 2\n", "unknown key 'size'")]
        public void AKitsRailBoardsThatAreNotSoundAreRefused(string boards, string reason)
        {
            RegionKit kit = Parse("id = \"xx\"\nname = \"X\"\n" + boards, out List<string> errors);
            Assert.That(kit, Is.Null);
            Assert.That(string.Join("\n", errors), Does.Contain(reason));
        }

        [Test]
        public void AKitsRailBoardsShowOnlyWhileItIsInForce()
        {
            RegionKitCatalog before = RegionKitCatalog.Current;
            RegionKitCatalog.Use(null);
            try
            {
                var catalog = new RegionKitCatalog();
                catalog.Add(Us());
                RegionKitCatalog.Use(catalog);
                RegionKitCatalog.Choose("US", null);
                Assert.That(Core.Rail.RailBoardStyles.InForce(UnitSystem.Imperial), Is.SameAs(catalog.Get("us").RailBoards));
                RegionKitCatalog.ChooseNone();
                Assert.That(Core.Rail.RailBoardStyles.InForce(UnitSystem.Imperial), Is.SameAs(Core.Rail.RailBoardStyles.Imperial));
                Assert.That(Core.Rail.RailBoardStyles.InForce(UnitSystem.Metric), Is.SameAs(Core.Rail.RailBoardStyles.Metric));
            }
            finally
            {
                RegionKitCatalog.ChooseNone();
                RegionKitCatalog.Use(before);
            }
        }
    }
}
