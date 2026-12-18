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
    /// A located asset that stands in for shipped located ones on real maps (issue #977,
    /// <c>[location] stands_in_for</c>): a what-if rebuild of the Ponte Vasco da Gama in nine pieces at the shipped
    /// pieces' places. While its package is on, a real map places it and not them; with it off, the shipped ones.
    /// </summary>
    public class LocatedStandInTests
    {
        const string Portugal = "core.landmarks-portugal";
        const string Vasco = Portugal + "/ponte-vasco-da-gama-";

        static readonly string[] ShippedPieces =
        {
            "viaduto-norte", "viaduto-expo", "ponte-principal", "viaduto-central-1", "viaduto-central-2", "viaduto-central-3", "viaduto-sul-1", "viaduto-sul-2",
        };

        static string PackageFolder(string id)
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

        static string Located(string id, double latitude, double longitude, double heading, params string[] standsInFor)
        {
            string names = string.Join(", ", standsInFor.Select(s => "\"" + s + "\""));
            string at = FormattableString.Invariant($"latitude = {latitude}\nlongitude = {longitude}\nheading_deg = {heading}\n");
            return $"id = \"{id}\"\nname = \"{id}\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 30\ndepth_m = 400\nheight_m = 20\n\n" +
                   "[landmark]\nunique = true\n\n[location]\n" + at +
                   (standsInFor.Length > 0 ? $"stands_in_for = [{names}]\n" : string.Empty);
        }

        /// <summary>
        /// A what-if package: nine pieces, the first eight at the shipped pieces' places, each standing in for the
        /// shipped piece there, the ninth beside the last one, new.
        /// </summary>
        static ModPackage WhatIf(string packageId, CatalogAsset[] shipped)
        {
            var files = new Dictionary<string, string>();
            for (int i = 0; i < 9; i++)
            {
                AssetLocation at = shipped[Math.Min(i, shipped.Length - 1)].Definition.Location;
                string[] named = i < 8 ? new[] { shipped[i].FullId } : Array.Empty<string>();
                string id = "vasco-what-if-" + (i + 1);
                files[$"assets/{id}/asset.toml"] = Located(id, at.Latitude + (i == 8 ? 0.001 : 0), at.Longitude, at.Heading, named);
                files[$"assets/{id}/model.glb"] = "x";
            }

            return ModPackage.FromMemory($"id = \"{packageId}\"\nname = \"What if\"\nversion = \"1.0.0\"\n", files);
        }

        static CatalogAsset[] Shipped(AssetCatalog catalog) => ShippedPieces.Select(p => catalog.Find(Vasco + p)).ToArray();

        static List<string> PlacedOnLisbon(AssetCatalog catalog) =>
            catalog.LocatedOn(38.7110, -9.1370, 40_000, 30_000).Select(p => p.Asset.FullId).ToList();

        [Test]
        public void ALisbonMapWithTheWhatIfOnPlacesItsPiecesAndNoneOfTheShippedOnes()
        {
            using ModPackage portugal = ModPackage.Open(PackageFolder(Portugal));
            AssetCatalog alone = AssetCatalog.Build(new[] { portugal });
            CatalogAsset[] shipped = Shipped(alone);
            Assert.That(shipped, Has.None.Null);
            List<string> without = PlacedOnLisbon(alone);
            Assert.That(without, Is.SupersetOf(shipped.Select(s => s.FullId)), "with the what-if off, the shipped pieces");

            using ModPackage whatIf = WhatIf("test.what-if", shipped);
            var errors = new List<string>();
            AssetCatalog both = AssetCatalog.Build(new[] { portugal, whatIf }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            List<string> with = PlacedOnLisbon(both);
            for (int i = 1; i <= 9; i++) Assert.That(with, Has.Member($"test.what-if/vasco-what-if-{i}"));
            foreach (CatalogAsset s in shipped)
            {
                Assert.That(with, Has.No.Member(s.FullId));
                Assert.That(both.StoodIn(both.Find(s.FullId)), Is.True, s.FullId);
            }

            // Every other landmark of Portugal stays: the what-if takes only what it names.
            Assert.That(with.Count, Is.EqualTo(without.Count - shipped.Length + 9));
            Assert.That(with, Has.Member(Portugal + "/torre-vasco-da-gama"));
        }

        [Test]
        public void TwoPackagesNamingTheSameAssetPlaceOnlyTheFirstInLoadOrder()
        {
            var files = new Dictionary<string, string>
            {
                ["assets/real/asset.toml"] = Located("real", 38.70, -9.14, 0),
                ["assets/real/model.glb"] = "x",
            };
            using ModPackage core = ModPackage.FromMemory("id = \"core.test\"\nname = \"c\"\nversion = \"1.0.0\"\n", files);
            ModPackage Redraw(string id) => ModPackage.FromMemory($"id = \"{id}\"\nname = \"r\"\nversion = \"1.0.0\"\n", new Dictionary<string, string>
            {
                ["assets/redraw/asset.toml"] = Located("redraw", 38.70, -9.14, 0, "core.test/real"),
                ["assets/redraw/model.glb"] = "x",
            });
            using ModPackage a = Redraw("test.a"), b = Redraw("test.b");

            foreach ((ModPackage first, ModPackage second) in new[] { (a, b), (b, a) })
            {
                var errors = new List<string>();
                AssetCatalog c = AssetCatalog.Build(new[] { core, first, second }, errors);
                List<string> placed = c.LocatedOn(38.70, -9.14, 4_000, 4_000).Select(p => p.Asset.FullId).ToList();
                Assert.That(placed, Is.EqualTo(new[] { first.Id + "/redraw" }), "the same set on every machine: the first in load order");
                Assert.That(errors.Any(e => e.StartsWith(second.Id + "/redraw", StringComparison.Ordinal)), Is.True, "the one left out is reported: " + string.Join("\n", errors));
            }
        }

        [Test]
        public void TheStandInKeyIsReadAndWrittenAndChecked()
        {
            AssetDefinition a = AssetDefinition.Parse(Located("x", 38.7, -9.1, 0, "core.landmarks-portugal/y", "not-a-full-id"));
            Assert.That(a.Location.StandsInFor, Is.EqualTo(new[] { "core.landmarks-portugal/y", "not-a-full-id" }));
            Assert.That(AssetDefinition.Parse(a.ToToml()).Location.StandsInFor, Is.EqualTo(a.Location.StandsInFor));
            List<CheckResult> checks = AssetChecks.Run(a, null);
            Assert.That(checks.Where(r => r.Code == "stands-in").Select(r => r.Severity), Is.EqualTo(new[] { CheckSeverity.Error }), "an id without its package");
            Assert.That(AssetChecks.IsFullId("pack/asset"), Is.True);
            Assert.That(AssetChecks.IsFullId("/asset"), Is.False);
            Assert.That(AssetChecks.IsFullId("a/b/c"), Is.False);
            Assert.That(AssetDefinition.Parse(Located("plain", 38.7, -9.1, 0)).Location.StandsInFor, Is.Empty);

            string tooMany = string.Join(", ", Enumerable.Range(0, AssetLocation.MaxStandsInFor + 1).Select(i => $"\"p/a{i}\""));
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Located("x", 38.7, -9.1, 0) + $"stands_in_for = [{tooMany}]\n"));
        }

        [Test]
        public void TheNamedAssetsMustBeLocatedAndNearby()
        {
            AssetDefinition standIn = AssetDefinition.Parse(Located("x", 38.7000, -9.1000, 0, "p/near", "p/far", "p/unlocated", "p/missing", "me/x"));
            var others = new Dictionary<string, AssetDefinition>
            {
                ["p/near"] = AssetDefinition.Parse(Located("near", 38.7030, -9.1000, 0)),
                ["p/far"] = AssetDefinition.Parse(Located("far", 38.7200, -9.1000, 0)),
                ["p/unlocated"] = AssetDefinition.Parse("id = \"unlocated\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 1\n"),
            };
            List<CheckResult> r = AssetChecks.StandIns(standIn, "me/x", id => others.TryGetValue(id, out AssetDefinition d) ? d : null);
            Assert.That(r.Count(c => c.Severity == CheckSeverity.Warning), Is.EqualTo(1), "2.2 km from p/far: " + string.Join("; ", r));
            Assert.That(r.Count(c => c.Severity == CheckSeverity.Error), Is.EqualTo(2), "p/unlocated is not located, and it names itself: " + string.Join("; ", r));
            Assert.That(r.Any(c => c.Message.Contains("p/near")), Is.False, "330 m apart is fine");
            Assert.That(r.Any(c => c.Message.Contains("p/missing")), Is.False, "a package that is not on has nothing to stand in for");
        }

        [Test]
        public void AStandInForAnUnlocatedAssetLeavesItAndIsReported()
        {
            var files = new Dictionary<string, string>
            {
                ["assets/plain/asset.toml"] = "id = \"plain\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 1\ndepth_m = 1\nheight_m = 1\n",
                ["assets/plain/model.glb"] = "x",
                ["assets/redraw/asset.toml"] = Located("redraw", 38.70, -9.14, 0, "core.test/plain", "core.test/redraw"),
                ["assets/redraw/model.glb"] = "x",
            };
            using ModPackage p = ModPackage.FromMemory("id = \"core.test\"\nname = \"c\"\nversion = \"1.0.0\"\n", files);
            var errors = new List<string>();
            AssetCatalog c = AssetCatalog.Build(new[] { p }, errors);
            Assert.That(c.LocatedOn(38.70, -9.14, 4_000, 4_000).Select(q => q.Asset.FullId), Is.EqualTo(new[] { "core.test/redraw" }), "it does not stand in for itself");
            Assert.That(errors.Count, Is.EqualTo(2), string.Join("\n", errors));
        }
    }
}
