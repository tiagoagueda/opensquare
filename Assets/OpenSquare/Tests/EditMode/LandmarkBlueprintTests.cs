using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Every landmark the game ships is one blueprint with its ground, and every work of several pieces is one (issue
    /// #1656; Tools/assets/landmark_blueprints.py writes them).
    /// </summary>
    public class LandmarkBlueprintTests
    {
        /// <summary>They span a gorge or a valley without a structure's datum or decks: a pad would fill it.</summary>
        static readonly string[] NoPad = { "aqueduct-of-segovia", "pont-du-gard", "santuario-de-las-lajas" };

        static readonly Lazy<(AssetCatalog Assets, BlueprintCatalog Blueprints)> s_Shipped = new Lazy<(AssetCatalog, BlueprintCatalog)>(Load);

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail("Assets/StreamingAssets/Packages not found");
            return null;
        }

        static (AssetCatalog, BlueprintCatalog) Load()
        {
            // The packages that ship a landmark, whether or not they ship its blueprint.
            var packages = Directory.GetDirectories(PackagesFolder()).OrderBy(f => f, StringComparer.Ordinal)
                .Where(f => Directory.Exists(Path.Combine(f, "assets")) && Directory.GetFiles(Path.Combine(f, "assets"), "asset.toml", SearchOption.AllDirectories)
                    .Any(t => File.ReadAllText(t).Contains("type = \"landmark\""))).Select(ModPackage.Open).ToList();
            try
            {
                var errors = new List<string>();
                AssetCatalog assets = AssetCatalog.Build(packages, errors);
                BlueprintCatalog blueprints = BlueprintCatalog.Load(packages, errors);
                Assert.That(errors, Is.Empty, string.Join("\n", errors.Take(20)));
                return (assets, blueprints);
            }
            finally
            {
                foreach (ModPackage p in packages) p.Dispose();
            }
        }

        static List<BlueprintEntry> OfLandmarks() => s_Shipped.Value.Blueprints.Entries.Where(e => e.Blueprint.Landmark != null).ToList();

        [Test]
        public void EveryLandmarkIsAUnitOfOneBlueprint()
        {
            var holds = new Dictionary<string, List<string>>();
            foreach (BlueprintEntry e in OfLandmarks())
            {
                foreach (Blueprint.Unit u in e.Blueprint.Units)
                {
                    if (!holds.TryGetValue(u.Asset, out List<string> by)) holds[u.Asset] = by = new List<string>();
                    by.Add(e.Key);
                }
            }

            var landmarks = s_Shipped.Value.Assets.All.Where(a => a.Definition.Type == BuildingType.Landmark).Select(a => a.FullId).ToList();
            Assert.That(landmarks.Count, Is.GreaterThanOrEqualTo(309));
            Assert.That(landmarks.Where(id => !holds.ContainsKey(id)), Is.Empty, "landmarks without a blueprint");
            Assert.That(holds.Where(h => h.Value.Count > 1).Select(h => $"{h.Key}: {string.Join(", ", h.Value)}"), Is.Empty, "landmarks in two blueprints");
            Assert.That(holds.Keys.Except(landmarks), Is.Empty, "units that are no landmark");
        }

        [Test]
        public void AUnitStandsAtItsAssetsOwnPlace()
        {
            foreach (BlueprintEntry e in OfLandmarks())
            {
                Assert.That(e.Blueprint.Offered, Is.False, $"{e.Key}: the asset's tile is how it is put down");
                foreach (Blueprint.Unit u in e.Blueprint.Units)
                {
                    AssetDefinition a = s_Shipped.Value.Assets.Find(u.Asset).Definition;
                    AssetLocation at = e.Blueprint.LocationOf(u);
                    Assert.That(at != null, Is.EqualTo(a.Location != null), e.Key);
                    if (at == null) continue;
                    Assert.That(at.Latitude, Is.EqualTo(a.Location.Latitude), e.Key);
                    Assert.That(at.Longitude, Is.EqualTo(a.Location.Longitude), e.Key);
                    Assert.That(at.HeadingDegrees, Is.EqualTo(a.Location.Heading).Within(1e-9), e.Key);
                    Assert.That(e.Blueprint.Datum == BlueprintDatum.Sea, Is.EqualTo(a.Structure != null && a.Structure.SeaDatum), $"{e.Key}: its datum is its assets'");
                }
            }
        }

        [Test]
        public void ALandmarkAtARealPlaceSaysWhenItWasBuiltAndWhatItCosts()
        {
            // The dates and prices of Tools/assets/landmark_figures.py (#1669); the prices are read from the files, as what uses them comes with #1665.
            var located = OfLandmarks().Where(e => e.Blueprint.Landmark.Latitude != null).ToList();
            Assert.That(located.Count, Is.GreaterThanOrEqualTo(238));
            foreach (BlueprintEntry e in located)
            {
                Assert.That(e.Blueprint.Landmark.Since, Is.Not.Null, $"{e.Key}: when it was built");
                Assert.That(e.Blueprint.Landmark.Since.Value.Year, Is.LessThan(2026), $"{e.Key}: a new game of today has it");
                string file = File.ReadAllText(Path.Combine(PackagesFolder(), e.Key.Substring(0, e.Key.IndexOf('/')), e.Key.Substring(e.Key.IndexOf('/') + 1) + ".json"));
                foreach (string price in new[] { "build_price_eur", "rebuild_price_eur" })
                {
                    System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(file, "\"" + price + "\": ([0-9]+)[,}]");
                    Assert.That(m.Success && long.Parse(m.Groups[1].Value) >= 100_000 && long.Parse(m.Groups[1].Value) <= 10_000_000_000, Is.True, $"{e.Key}: {price}");
                }
            }
        }

        [Test]
        public void ALandmarkInOnePieceBringsAPadUnlessItSpansSomething()
        {
            foreach (BlueprintEntry e in OfLandmarks())
            {
                Blueprint b = e.Blueprint;
                AssetDefinition a = s_Shipped.Value.Assets.Find(b.Units[0].Asset).Definition;
                bool spans = b.Units.Count > 1 || a.Structure != null || a.Decks.Count > 0 || NoPad.Contains(a.Id);
                Assert.That(b.Ground.Count, Is.EqualTo(spans ? 0 : 1), e.Key);
                Assert.That(b.GroundProblems(s_Shipped.Value.Assets), Is.Empty, e.Key);
                if (spans) continue;
                GroundPatch g = b.Ground[0];
                if (g.Mode == GroundMode.Level) continue;
                Assert.That(g.Mode, Is.EqualTo(GroundMode.Shape), e.Key);
                Assert.That(g.Datum == BlueprintDatum.Sea && g.Absolute && g.Flat > 0, Is.True, $"{e.Key}: a hill at a height of its own");
                Assert.That(b.TiedToItsPlace, Is.True, e.Key);
            }
        }

        [Test]
        public void TheDecksOfWorksInPiecesMeet()
        {
            var works = OfLandmarks().Where(e => e.Blueprint.Units.Count > 1).ToList();
            Assert.That(works.Count, Is.EqualTo(11), string.Join(", ", works.Select(e => e.Key)));
            var problems = works.SelectMany(e => e.Blueprint.DeckEndProblems(s_Shipped.Value.Assets).Select(p => $"{e.Key}: {p}")).ToList();
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void EveryLocatedLandmarkStandsOnAMapOfItsPlace()
        {
            var said = new List<string>();
            foreach (BlueprintEntry e in OfLandmarks().Where(e => e.Blueprint.StandsOnRealMaps))
            {
                var stoodIn = new HashSet<uint>();
                List<LocatedBlueprints.Standing> standing = LocatedBlueprints.On(s_Shipped.Value.Blueprints, s_Shipped.Value.Assets,
                    e.Blueprint.Landmark.Latitude.Value, e.Blueprint.Landmark.Longitude.Value, 30_000, 30_000, stoodIn, said);
                Assert.That(standing.Any(s => s.Entry.Key == e.Key && s.Units.Count == e.Blueprint.Units.Count), Is.True, e.Key);
            }

            Assert.That(said, Is.Empty, string.Join("\n", said.Distinct().Take(20)));
        }
    }
}
