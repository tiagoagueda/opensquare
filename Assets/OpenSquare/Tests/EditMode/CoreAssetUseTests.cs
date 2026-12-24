using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Every model the core packages ship is used somewhere (#436), so none
    /// waits unseen unless a player happens to place it by hand. An asset counts
    /// as used when it grows in zones, is a seasonal look of another, is a
    /// vehicle (fleets choose them by their [vehicle] tables), is a landmark (the
    /// landmarks menu), is a port facility (the props menu, AssetCatalog.Props), is a utility model found by its utility's id
    /// (core.europe-utilities, <c>UtilityView.ModelOf</c>), is a catenary family's mast that the overhead
    /// wire presenter composes from the family and the part (<c>CatenaryFamilies.ModelId</c>, #967), or when the game's
    /// code (tests left out), a package's content (.toml, .lua, .json) or
    /// another asset names it by its full or short id in quotes. What is left
    /// must be on <see cref="MenuOnly"/> (props meant for the props menu);
    /// <see cref="NotPlacedYet"/>, for a known gap, is kept empty.
    /// </summary>
    public class CoreAssetUseTests
    {
        /// <summary>Street furniture, trees, signs and other props meant only for the props menu, by package.</summary>
        static readonly Dictionary<string, string[]> MenuOnly = new Dictionary<string, string[]>
        {
            ["core.europe-city"] = new[] { "statue", "tree-oak", "tree-poplar" },
            // Oceania (#974): street furniture and trees for the props menu.
            ["core.region-oceania"] = new[]
            {
                "bin-pair", "bus-shelter-oc", "hydrant-marker", "rainwater-tank", "sign-wildlife-diamond", "southern-windmill",
                "tree-jacaranda", "tree-pohutukawa", "vendor-stall",
            },
            ["core.region-south-asia"] = new[] { "in-bus-shelter", "in-chai-stall", "in-dustbin", "in-hand-pump", "in-roadside-shrine", "in-stone-bench" },
            ["core.europe-parks"] = new[]
            {
                "bandstand", "park-railing", "plaza-paving-granite", "plaza-paving-wave", "plaza-planter-bench", "plaza-steps", "pond-edge",
                "skate-park", "tree-cypress-row", "tree-date-palm", "tree-fan-palm", "tree-umbrella-pine-old",
            },
            // What the playing-style achievements unlock (#659); its landmarks are in the landmarks menu.
            ["core.style-rewards"] = new[]
            {
                "chess-tables", "compass-paving", "flower-clock", "insect-hotel", "pergola-walk", "platform-clock", "rain-garden", "tram-monument",
                "wheelset-sculpture",
            },
            ["core.region-latin-america"] = new[] { "lat-banca", "lat-basurero", "lat-glorieta", "lat-hydrant", "lat-parada", "lat-puesto" },
            ["core.europe-people"] = new[] { "seated-bench", "seated-reading", "waiting-older", "waiting-phone", "waiting-standing" },
            ["core.region-europe-extra"] = new[] { "bike-shelter", "concrete-bus-shelter", "concrete-lamp-post", "courtyard-play-frame", "glazed-wind-shelter", "wayside-cross" },
            ["core.europe-ports"] = new[] { "container-block", "container-row", "marina-pontoon", "mooring-bollard", "quay-section" },
            ["core.europe-signs"] = new[]
            {
                "ahead-only", "cycle-path", "dead-end", "end-of-priority-road", "footpath", "give-way", "keep-left", "keep-right", "no-entry",
                "no-left-turn", "no-parking", "no-right-turn", "no-stopping", "pedestrian-crossing", "priority-road", "road-closed", "roundabout-lh",
                "speed-limit-20", "speed-limit-30", "speed-limit-40", "speed-limit-50", "speed-limit-60", "speed-limit-70", "speed-limit-80",
                "speed-limit-90", "speed-limit-100", "speed-limit-120", "speed-limit-10", "speed-limit-110", "speed-limit-130",
                "speed-limit-mph-5", "speed-limit-mph-10", "speed-limit-mph-15", "speed-limit-mph-20", "speed-limit-mph-25", "speed-limit-mph-30",
                "speed-limit-mph-35", "speed-limit-mph-40", "speed-limit-mph-45", "speed-limit-mph-50", "speed-limit-mph-55", "speed-limit-mph-60",
                "speed-limit-mph-65", "speed-limit-mph-70", "speed-limit-mph-75", "speed-limit-mph-80", "zone-20", "zone-30", "zone-40", "zone-50",
                "turn-left-ahead", "turn-right-ahead", "warning-bend-right", "warning-danger",
                "warning-pedestrian-crossing", "warning-roundabout", "warning-roundabout-lh", "warning-traffic-signals",
            }
            // Rail speed boards (#1002): found by their style's prefix and the speed, as the road limit signs are.
            .Concat(Enumerable.Range(1, 20).Select(i => "rail-speed-" + i * 10))
            .Concat(Enumerable.Range(1, 25).Select(i => "rail-speed-mph-" + i * 5)).ToArray(),
            ["core.europe-starter"] = new[]
            {
                "advertising-column", "bollard", "cycle-stands", "pillar-box", "recycling-bins", "tree-cypress", "tree-spruce", "tree-stone-pine",
            },
            ["core.europe-underground"] = new[]
            {
                "cable-joint-bay", "fibre-duct", "fire-hydrant-pillar", "gas-main-dn125", "gas-valve-pit", "hydrant-underground", "power-duct-bank",
                "road-gully", "sewer-dn300", "sewer-dn600", "sewer-manhole", "storm-dn400", "storm-inspection-chamber", "telecom-chamber",
                "water-main-dn150", "water-valve-chamber", "water-valve-cover",
            },
            ["core.europe-waste"] = new[]
            {
                "clothes-bank", "communal-bin", "hooklift-container", "litter-bin-dual", "recycling-point", "underground-containers", "wheelie-bin",
            },
            ["core.region-north-america"] = new[]
            {
                "na-bus-bench", "na-bus-stop-sign", "na-crossbuck-signal", "na-fire-hydrant", "na-h-frame-pole",
                "na-hot-dog-cart", "na-mailbox", "na-mast-arm-signal", "na-newspaper-boxes", "na-transformer-pole",
                "na-trash-can",
                "na-sign-accessible-parking", "na-sign-all-way", "na-sign-bicycle-crossing", "na-sign-bike-lane",
                "na-sign-bike-route", "na-sign-crossbuck", "na-sign-crossroad", "na-sign-curve-right", "na-sign-dead-end",
                "na-sign-deer-crossing", "na-sign-divided-highway", "na-sign-do-not-enter", "na-sign-do-not-pass",
                "na-sign-hill", "na-sign-hospital", "na-sign-keep-right", "na-sign-lane-ends", "na-sign-merge",
                "na-sign-no-left-turn", "na-sign-no-parking", "na-sign-no-parking-any-time", "na-sign-no-right-turn",
                "na-sign-no-u-turn", "na-sign-one-way-left", "na-sign-one-way-right", "na-sign-pedestrian-crossing",
                "na-sign-railroad-advance", "na-sign-school-zone", "na-sign-side-road", "na-sign-signal-ahead",
                "na-sign-slippery-road", "na-sign-stop-ahead", "na-sign-street-name", "na-sign-t-junction", "na-sign-turn-right",
                "na-sign-winding-road", "na-sign-wrong-way", "na-sign-yield-ahead",
            }
            // Canada's km/h plates (#965): the Canada kit's [signs] finds them by their prefix (#962).
            .Concat(new[] { 30, 40, 50, 60, 70, 80, 90, 100, 110, 120 }.Select(v => "na-ca-speed-limit-" + v)).ToArray(),
            // The South-East Asia pack's street furniture and trees, for the props menu where the region is active (#970).
            ["core.region-south-east-asia"] = new[]
            {
                "sea-bench", "sea-bus-stop", "sea-coconut-palm", "sea-food-cart", "sea-rain-tree", "sea-shrine", "sea-waste-bin",
            },
        };

        /// <summary>
        /// Models nothing places yet, each to leave this list when code or
        /// content places it. Emptied for #436: the last ones became services,
        /// utility facilities, port facilities, a landmark, footbridges and
        /// signal boxes. Keep it empty.
        /// </summary>
        static readonly Dictionary<string, string[]> NotPlacedYet = new Dictionary<string, string[]>
        {
            // The airport parts of #1425, until the airport code that draws them names them (#1415 parts, #1416 piers and cargo,
            // #1418 navigation aids and tower tiers, #1420 fuel, #1421 cargo, #1417 stand props): take each off as it is placed
            // (PlacedAssetsLeaveTheNotPlacedList says which).
            ["core.europe-airports"] = new[]
            {
                "cargo-shed",
            },
        };

        /// <summary>Packages whose models the code finds by their utility's id rather than by naming them.</summary>
        static readonly string[] FoundById = { "core.europe-utilities" };

        /// <summary>The catenary families' masts (#967), whose ids the overhead wire presenter composes (<see cref="CatenaryFamilies.ModelId"/>).</summary>
        static readonly HashSet<string> CatenaryFamilyParts = new HashSet<string>(
            from CatenaryFamily f in Enum.GetValues(typeof(CatenaryFamily))
            from CatenaryPart p in Enum.GetValues(typeof(CatenaryPart))
            select CatenaryFamilies.ModelId(f, p));

        /// <summary>The lights strung over streets (#785), whose ids are a calendar's prefix and a span (<see cref="Core.Festivities.FestiveLighting.StringModel"/>).</summary>
        static readonly HashSet<string> FestiveStrings = new HashSet<string>(
            from prefix in Core.Festivities.FestiveLighting.Strings
            from span in Core.Festivities.FestiveLighting.Spans
            select Core.Festivities.FestiveLighting.StringModel(prefix, span));

        static string s_Root;

        static string Root()
        {
            if (s_Root != null) return s_Root;
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    if (Directory.Exists(Path.Combine(d, "Assets", "StreamingAssets", "Packages")) && Directory.Exists(Path.Combine(d, "Assets", "OpenSquare")))
                    {
                        return s_Root = d;
                    }
                }
            }

            return null;
        }

        sealed class Shipped
        {
            public string Package, Id, Type, Toml;
            public string FullId => Package + "/" + Id;
        }

        static List<Shipped> CoreAssets(string packages)
        {
            var list = new List<Shipped>();
            foreach (string package in Directory.GetDirectories(packages, "core.*").OrderBy(p => p, StringComparer.Ordinal))
            {
                string assets = Path.Combine(package, "assets");
                if (!Directory.Exists(assets)) continue;
                foreach (string dir in Directory.GetDirectories(assets).OrderBy(p => p, StringComparer.Ordinal))
                {
                    string toml = Path.Combine(dir, "asset.toml");
                    if (!File.Exists(toml)) continue;
                    string text = File.ReadAllText(toml);
                    Match type = Regex.Match(text, "^type\\s*=\\s*\"(\\w+)\"", RegexOptions.Multiline);
                    list.Add(new Shipped { Package = Path.GetFileName(package), Id = Path.GetFileName(dir), Type = type.Success ? type.Groups[1].Value : "", Toml = text });
                }
            }

            return list;
        }

        /// <summary>The game's code (tests left out) and every package's content but the asset definitions, as one text.</summary>
        static string Referencing(string root)
        {
            var text = new StringBuilder();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "Assets", "OpenSquare"), "*.cs", SearchOption.AllDirectories))
            {
                string rel = file.Substring(root.Length).Replace('\\', '/');
                if (rel.Contains("/Tests/")) continue;
                text.Append(File.ReadAllText(file)).Append('\n');
            }

            foreach (string file in Directory.GetFiles(Path.Combine(root, "Assets", "StreamingAssets", "Packages"), "*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(file);
                if ((ext == ".toml" && Path.GetFileName(file) != "asset.toml") || ext == ".lua" || ext == ".json")
                {
                    text.Append(File.ReadAllText(file)).Append('\n');
                }
            }

            return text.ToString();
        }

        static bool Grows(Shipped a)
        {
            Match zones = Regex.Match(a.Toml, "^zones\\s*=\\s*\\[(.*)\\]", RegexOptions.Multiline);
            return zones.Success && zones.Groups[1].Value.Trim().Length > 0;
        }

        static bool ChosenByData(Shipped a) =>
            Grows(a)
            || Regex.IsMatch(a.Toml, "^variant_of\\s*=", RegexOptions.Multiline)
            // A region look is drawn in place of the asset it names (#962).
            || Regex.IsMatch(a.Toml, "^look_of\\s*=", RegexOptions.Multiline)
            || Regex.IsMatch(a.Toml, "^\\[vehicle\\]", RegexOptions.Multiline)
            || a.Type == "landmark"
            // Port facilities are placed from the props menu, whatever their type (AssetCatalog.Props).
            || Regex.IsMatch(a.Toml, "^\\[port\\]", RegexOptions.Multiline)
            // So is a building that says so (#618).
            || Regex.IsMatch(a.Toml, "^props_menu\\s*=\\s*true", RegexOptions.Multiline)
            || FoundById.Contains(a.Package)
            || CatenaryFamilyParts.Contains(a.FullId)
            || FestiveStrings.Contains(a.FullId);

        static bool Named(Shipped a, string text) => text.Contains("\"" + a.FullId + "\"") || text.Contains("\"" + a.Id + "\"");

        static bool Listed(Dictionary<string, string[]> list, Shipped a) => list.TryGetValue(a.Package, out string[] ids) && ids.Contains(a.Id);

        [Test]
        [Timeout(TestTimeouts.Slow)]
        [Category(TestCategories.Slow)]
        public void EveryCoreAssetIsUsedOrListed()
        {
            string root = Root();
            Assert.IsNotNull(root, "the repository's Assets folder");
            List<Shipped> assets = CoreAssets(Path.Combine(root, "Assets", "StreamingAssets", "Packages"));
            Assert.Greater(assets.Count, 100, "the core packages' assets were found");
            string text = Referencing(root);
            var unused = new List<string>();
            foreach (Shipped a in assets)
            {
                if (ChosenByData(a) || Named(a, text) || Listed(MenuOnly, a) || Listed(NotPlacedYet, a)) continue;
                // Named by another asset (a seasonal look, a part of a set).
                if (assets.Any(o => o != a && (o.Toml.Contains("\"" + a.FullId + "\"") || o.Toml.Contains("\"" + a.Id + "\"")))) continue;
                unused.Add(a.FullId + " (" + a.Type + ")");
            }

            Assert.IsEmpty(unused, "core assets nothing uses: place them, or list a props-menu-only prop in MenuOnly:\n" + string.Join("\n", unused));
        }

        [Test]
        public void TheListsNameShippedAssets()
        {
            string root = Root();
            Assert.IsNotNull(root, "the repository's Assets folder");
            var shipped = new HashSet<string>(CoreAssets(Path.Combine(root, "Assets", "StreamingAssets", "Packages")).Select(a => a.FullId));
            var stale = new List<string>();
            foreach (var list in new[] { MenuOnly, NotPlacedYet })
            {
                foreach (var pair in list)
                {
                    foreach (string id in pair.Value)
                    {
                        if (!shipped.Contains(pair.Key + "/" + id)) stale.Add(pair.Key + "/" + id);
                    }
                }
            }

            Assert.IsEmpty(stale, "listed but not shipped:\n" + string.Join("\n", stale));
        }

        [Test]
        public void PlacedAssetsLeaveTheNotPlacedList()
        {
            string root = Root();
            Assert.IsNotNull(root, "the repository's Assets folder");
            List<Shipped> assets = CoreAssets(Path.Combine(root, "Assets", "StreamingAssets", "Packages"));
            string text = Referencing(root);
            var placed = assets.Where(a => Listed(NotPlacedYet, a) && (ChosenByData(a) || Named(a, text))).Select(a => a.FullId).ToList();
            Assert.IsEmpty(placed, "now used: take them off NotPlacedYet:\n" + string.Join("\n", placed));
        }

        [Test]
        public void PortFacilitiesArePlacedFromThePropsMenuWhateverTheirType()
        {
            string Asset(string id, string type, string port) =>
                $"id = \"{id}\"\ntype = \"{type}\"\nmodel = \"model.glb\"\nwidth_m = 10\ndepth_m = 10\nheight_m = 10\n{port}";
            var files = new Dictionary<string, string>
            {
                ["assets/crane/asset.toml"] = Asset("crane", "transport", "[port]\nkind = \"crane\"\nhandles = [\"containers\"]\n"),
                ["assets/depot/asset.toml"] = Asset("depot", "transport", ""),
                ["assets/bench/asset.toml"] = Asset("bench", "prop", ""),
            };
            foreach (string id in new[] { "crane", "depot", "bench" }) files[$"assets/{id}/model.glb"] = "x";
            using Core.Modding.ModPackage package = Core.Modding.ModPackage.FromMemory("id = \"test.port\"\nname = \"t\"\nversion = \"1.0.0\"\n", files);
            Core.Assets.AssetCatalog catalog = Core.Assets.AssetCatalog.Build(new[] { package }, new List<string>());
            var offered = catalog.Props.Select(a => a.Definition.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
            Assert.That(offered, Is.EqualTo(new List<string> { "bench", "crane" }), "a crane (a port facility) is offered, a depot is not");
        }

        [Test]
        public void ThePropsMenuOffersABuildingThatAsksForIt()
        {
            // Issue #618: the signal box and the pharmacy could only be placed from the console.
            string root = Root();
            Assert.IsNotNull(root, "the repository's Assets folder");
            foreach (string path in new[] { "core.europe-railways/assets/signal-box", "core.europe-services/assets/pharmacy" })
            {
                string toml = File.ReadAllText(Path.Combine(root, "Assets", "StreamingAssets", "Packages", path, "asset.toml"));
                Assert.IsTrue(Regex.IsMatch(toml, "^props_menu\\s*=\\s*true", RegexOptions.Multiline), path);
                Core.Assets.AssetDefinition read = Core.Assets.AssetDefinition.Parse(toml);
                Assert.IsTrue(read.PropsMenu, path + ": read");
                Assert.IsTrue(Core.Assets.AssetDefinition.Parse(read.ToToml()).PropsMenu, path + ": written back");
            }

            var files = new Dictionary<string, string>
            {
                ["assets/shop/asset.toml"] = "id = \"shop\"\ntype = \"service\"\nprops_menu = true\nmodel = \"model.glb\"\nwidth_m = 10\ndepth_m = 10\nheight_m = 5\n",
                ["assets/shop/model.glb"] = "x",
            };
            using Core.Modding.ModPackage package = Core.Modding.ModPackage.FromMemory("id = \"test.menu\"\nname = \"t\"\nversion = \"1.0.0\"\n", files);
            Core.Assets.AssetCatalog catalog = Core.Assets.AssetCatalog.Build(new[] { package }, new List<string>());
            Assert.That(catalog.Props.Select(a => a.Definition.Id).ToList(), Is.EqualTo(new List<string> { "shop" }));
        }

        [Test]
        public void NoTwoConsoleCommandsShareAName()
        {
            // Issue #618: two commands called "assets", and the later one replaced the earlier.
            string root = Root();
            Assert.IsNotNull(root, "the repository's Assets folder");
            var names = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(root, "Assets", "OpenSquare"), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Replace('\\', '/').Contains("/Tests/")) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(file), "new ConsoleCommand\\s*(?:\\(\\s*\\))?\\s*\\{\\s*Name = \"([^\"]+)\""))
                {
                    names.Add(m.Groups[1].Value);
                }
            }

            Assert.That(names.Count, Is.GreaterThan(50), "the commands were found");
            Assert.That(names.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToList(), Is.Empty);
        }

        [Test]
        public void TheStarterUtilityModelsFitTheirFacilities()
        {
            // The facilities drawn as another package's model (#436): the model is shipped and fills the site.
            string root = Root();
            Assert.IsNotNull(root, "the repository's Assets folder");
            int checkedModels = 0;
            foreach (Core.Utilities.FacilityType type in Core.Utilities.UtilityCatalog.BuiltInFacilities)
            {
                if (type.Model == null) continue;
                string[] parts = type.Model.Split('/');
                string toml = Path.Combine(root, "Assets", "StreamingAssets", "Packages", parts[0], "assets", parts[1], "asset.toml");
                Assert.IsTrue(File.Exists(toml), type.Id + ": its model " + type.Model + " is shipped");
                string text = File.ReadAllText(toml);
                double width = double.Parse(Regex.Match(text, "^width_m\\s*=\\s*([0-9.]+)", RegexOptions.Multiline).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                double depth = double.Parse(Regex.Match(text, "^depth_m\\s*=\\s*([0-9.]+)", RegexOptions.Multiline).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                Assert.That(width, Is.EqualTo(type.Size).Within(0.3), type.Id + ": as wide as its site");
                Assert.That(depth, Is.LessThanOrEqualTo(type.Size + 0.1), type.Id + ": within its site");
                checkedModels++;
            }

            Assert.That(checkedModels, Is.GreaterThanOrEqualTo(3), "the starter pack's substations and pump house");
        }

        [Test]
        public void TheModelsIssue436PlacedAreUsed()
        {
            // The railway, transit and catenary models #436 found unused, placed by the views since.
            string root = Root();
            Assert.IsNotNull(root, "the repository's Assets folder");
            string text = Referencing(root);
            foreach (string id in new[]
                     {
                         "core.europe-railways/buffer-stop", "core.europe-railways/shunting-signal", "core.europe-railways/signal-gantry",
                         "core.europe-transit/tram-stop", "core.europe-transit/taxi-rank",
                         "core.europe-catenary/rail-portal-2-track", "core.europe-catenary/rail-portal-4-track", "core.europe-catenary/rail-tension-mast",
                         "core.europe-catenary/rail-twin-cantilever-mast", "core.europe-catenary/trolleybus-bracket-pole",
                         "core.europe-railways/footbridge", "core.europe-railways/signal-box",
                         "core.europe-city/town-hall", "core.europe-city/public-library", "core.europe-services/care-home",
                         "core.europe-services/modern-church", "core.europe-services/small-chapel",
                         "core.europe-starter/substation", "core.europe-starter/compact-substation", "core.europe-starter/pumping-station",
                     })
            {
                Assert.IsTrue(text.Contains("\"" + id + "\""), id + " is named by the game's code or content");
            }
        }
    }
}
