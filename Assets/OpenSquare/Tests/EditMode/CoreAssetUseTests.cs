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
    /// must say <c>props_menu = true</c> (props meant for the props menu) or be in <see cref="FoundByPrefix"/>;
    /// <see cref="NotPlacedYet"/>, for a known gap, is kept empty.
    /// </summary>
    public class CoreAssetUseTests
    {
        /// <summary>
        /// Models the code finds by a prefix and a number instead of naming them, by package. A model meant only for the
        /// props menu says <c>props_menu = true</c> in its own asset.toml (#1476), so a new pack needs no line here.
        /// </summary>
        static readonly Dictionary<string, string[]> FoundByPrefix = new Dictionary<string, string[]>
        {
            // Rail speed boards (#1002): found by their style's prefix and the speed, as the road limit signs are.
            ["core.europe-signs"] = Enumerable.Range(1, 20).Select(i => "rail-speed-" + i * 10)
                .Concat(Enumerable.Range(1, 25).Select(i => "rail-speed-mph-" + i * 5)).ToArray(),
            ["core.region-north-america"] = new string[]
            {
            }
            // Canada's km/h plates (#965): the Canada kit's [signs] finds them by their prefix (#962).
            .Concat(new[] { 30, 40, 50, 60, 70, 80, 90, 100, 110, 120 }.Select(v => "na-ca-speed-limit-" + v)).ToArray(),
        };

        /// <summary>
        /// Models nothing places yet, each to leave this list when code or
        /// content places it. Emptied for #436: the last ones became services,
        /// utility facilities, port facilities, a landmark, footbridges and
        /// signal boxes. Keep it empty.
        /// </summary>
        static readonly Dictionary<string, string[]> NotPlacedYet = new Dictionary<string, string[]>
        {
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

        /// <summary>
        /// Everything between one quote mark of <paramref name="text"/> and the next. An id holds no quote mark, so it is
        /// here exactly when the text holds it in quotes; looked up once per asset instead of searching all the code (#2117).
        /// </summary>
        static HashSet<string> Quoted(string text)
        {
            string[] parts = text.Split('"');
            var quoted = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 1; i < parts.Length - 1; i++) quoted.Add(parts[i]);
            return quoted;
        }

        static bool Named(Shipped a, HashSet<string> quoted) => quoted.Contains(a.FullId) || quoted.Contains(a.Id);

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
            HashSet<string> quoted = Quoted(Referencing(root));
            var byAssets = assets.Select(o => (Asset: o, Quoted: Quoted(o.Toml))).ToList();
            var unused = new List<string>();
            foreach (Shipped a in assets)
            {
                if (ChosenByData(a) || Named(a, quoted) || Listed(FoundByPrefix, a) || Listed(NotPlacedYet, a)) continue;
                // Named by another asset (a seasonal look, a part of a set).
                if (byAssets.Any(o => o.Asset != a && Named(a, o.Quoted))) continue;
                unused.Add(a.FullId + " (" + a.Type + ")");
            }

            Assert.IsEmpty(unused, "core assets nothing uses: place them, or give a props-menu-only prop props_menu = true in its generator:\n" + string.Join("\n", unused));
        }

        [Test]
        public void TheListsNameShippedAssets()
        {
            string root = Root();
            Assert.IsNotNull(root, "the repository's Assets folder");
            var shipped = new HashSet<string>(CoreAssets(Path.Combine(root, "Assets", "StreamingAssets", "Packages")).Select(a => a.FullId));
            var stale = new List<string>();
            foreach (var list in new[] { FoundByPrefix, NotPlacedYet })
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
            HashSet<string> quoted = Quoted(Referencing(root));
            var placed = assets.Where(a => Listed(NotPlacedYet, a) && (ChosenByData(a) || Named(a, quoted))).Select(a => a.FullId).ToList();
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
            HashSet<string> quoted = Quoted(Referencing(root));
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
                Assert.IsTrue(quoted.Contains(id), id + " is named by the game's code or content");
            }
        }
    }
}
