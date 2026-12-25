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

        /// <summary>The landmark a blueprint is a stage of: today's, which names the earlier ones (#1667), or itself.</summary>
        static string LatestStage(string key) =>
            OfLandmarks().Where(e => e.Blueprint.Landmark.StandsInFor.Contains(key)).OrderBy(e => e.Blueprint.Landmark.StandsInFor.Count).LastOrDefault()?.Key ?? key;

        [Test]
        public void ThePiecesOpenToVisitorsSpeakForTheWhole()
        {
            // #1682: the bridge is the bigger draw by its size, but the viewpoint in its pier is what is visited.
            static AssetDefinition Piece(string id, float height, string attraction)
            {
                string toml = "id = \"" + id + "\"\nname = \"" + id + "\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 40\ndepth_m = 400\nheight_m = " +
                    height.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" + attraction;
                return AssetDefinition.Parse(toml);
            }

            AssetDefinition bridge = Piece("bridge", 190f, "");
            AssetDefinition viewpoint = Piece("viewpoint", 70f, "[attraction]\nkind = \"landmark\"\npoints = 60\ncapacity = 400\nopen = 10\nclose = 18\nticket = 6\nstay = 60\n");
            AssetDefinition hall = Piece("hall", 10f, "[attraction]\nkind = \"museum\"\npoints = 20\ncapacity = 1200\nopen = 9\nclose = 17\nstay = 60\n");
            AssetDefinition wall = Piece("wall", 30f, "[attraction]\nnone = true\n");

            Core.Services.AttractionSpec one = AssetAttraction.OfWhole(new[] { bridge, viewpoint }, out int lead);
            Assert.That(lead, Is.EqualTo(1));
            Assert.That(one.CapacityPerDay, Is.EqualTo(400));
            Assert.That(one.TicketCents, Is.EqualTo(600));

            // Together they hold what each holds; the ticket is the average by places, the rest the lead's.
            Core.Services.AttractionSpec both = AssetAttraction.OfWhole(new[] { wall, hall, bridge, viewpoint }, out lead);
            Assert.That(lead, Is.EqualTo(3));
            Assert.That(both.Points, Is.EqualTo(60));
            Assert.That(both.CapacityPerDay, Is.EqualTo(1600));
            Assert.That(both.TicketCents, Is.EqualTo(150));
            Assert.That(AssetAttraction.Of(viewpoint).CapacityPerDay, Is.EqualTo(400), "the piece's own terms stay");

            // Nobody says anything: by size. All shut: nobody comes.
            Assert.That(AssetAttraction.OfWhole(new[] { wall, bridge }, out lead).Points, Is.EqualTo(AssetAttraction.Of(bridge).Points));
            Assert.That(lead, Is.EqualTo(1));
            Assert.That(AssetAttraction.OfWhole(new[] { wall }, out lead), Is.Null);
            Assert.That(lead, Is.EqualTo(-1));
        }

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
            Assert.That(holds.Where(h => h.Value.Select(LatestStage).Distinct().Count() > 1).Select(h => $"{h.Key}: {string.Join(", ", h.Value)}"), Is.Empty, "landmarks in two blueprints");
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
                // A new game starts on 1 January 2026 and has every landmark, in the stage of that day: the Sagrada Familia
                // with the tower of February 2026 is offered a month later (#1667).
                Assert.That(e.Blueprint.Landmark.Since.Value.Year, Is.LessThan(e.Blueprint.Landmark.StandsInFor.Count == 0 ? 2026 : 2027), $"{e.Key}: a new game of today has it");
                string file = File.ReadAllText(Path.Combine(PackagesFolder(), e.Key.Substring(0, e.Key.IndexOf('/')), e.Key.Substring(e.Key.IndexOf('/') + 1) + ".json"));
                Assert.That(e.Blueprint.LandmarkGaps(), Is.Empty, e.Key);
                foreach (string price in e.Blueprint.Landmark.Loss ? new[] { "rebuild_price_eur" } : new[] { "build_price_eur", "rebuild_price_eur" })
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
                if (b.Units.Count > 1) continue; // a work in pieces or a site: below
                bool spans = a.Structure != null || a.Decks.Count > 0 || NoPad.Contains(a.Id);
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
            Assert.That(works.Count, Is.GreaterThanOrEqualTo(11), string.Join(", ", works.Select(e => e.Key)));
            var problems = works.SelectMany(e => e.Blueprint.DeckEndProblems(s_Shipped.Value.Assets).Select(p => $"{e.Key}: {p}")).ToList();
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void AWorkInPiecesStandsOnGroundItsPiecesFit()
        {
            foreach (BlueprintEntry e in OfLandmarks().Where(e => e.Blueprint.Units.Count > 1))
            {
                Blueprint b = e.Blueprint;
                Assert.That(b.GroundProblems(s_Shipped.Value.Assets), Is.Empty, e.Key);
                Assert.That(b.Units.Select(u => u.Id).Distinct().Count(), Is.EqualTo(b.Units.Count), $"{e.Key}: two units of one name");
                foreach (GroundPatch g in b.Ground.Where(g => g.Mode != GroundMode.Level))
                {
                    Assert.That(g.Mode == GroundMode.Shape && g.Datum == BlueprintDatum.Sea && g.Absolute && g.Flat > 0, Is.True, $"{e.Key}: a hill at a height of its own");
                }
            }
        }

        [Test]
        public void TheStagesOfALandmarkFollowOneAnother()
        {
            // #1667: each stage is dated and names every one before it; no two stand on one day, and today has the latest.
            var byKey = OfLandmarks().ToDictionary(e => e.Key);
            foreach (BlueprintEntry last in byKey.Values.Where(e => e.Blueprint.Landmark.StandsInFor.Count > 0 && LatestStage(e.Key) == e.Key))
            {
                var stages = last.Blueprint.Landmark.StandsInFor.Select(k => byKey[k]).Append(last).ToList();
                for (int i = 0; i < stages.Count; i++)
                {
                    LandmarkInfo l = stages[i].Blueprint.Landmark;
                    Assert.That(l.StandsInFor, Is.EqualTo(stages.Take(i).Select(s => s.Key)), $"{stages[i].Key} names every stage before it, in order");
                    Assert.That(stages.Take(i).Any(s => s.Blueprint.Name == stages[i].Blueprint.Name), Is.False, $"{stages[i].Key}: a name of its own");
                    Assert.That(l.UpgradePriceEur != null, Is.EqualTo(i > 0 && !l.Loss), $"{stages[i].Key}: what it costs over the one before");
                    Assert.That(l.UpgradePriceEur ?? 0, Is.LessThanOrEqualTo(l.BuildPriceEur ?? 0), $"{stages[i].Key}: an upgrade costs no more than building it new");
                    if (i == 0) continue;
                    AssetDate since = l.Since.Value, before = stages[i - 1].Blueprint.Landmark.Since.Value;
                    Assert.That(AssetDate.CompareShared(before, since), Is.LessThan(0), $"{stages[i].Key} comes after {stages[i - 1].Key}");
                    if (stages[i - 1].Blueprint.Landmark.Until is AssetDate until) Assert.That(AssetDate.CompareShared(until, since), Is.LessThanOrEqualTo(0), stages[i - 1].Key);
                }

                Assert.That(last.Blueprint.Landmark.Until, Is.Null, last.Key);
                Assert.That(last.Blueprint.Landmark.Loss, Is.False, last.Key);
                foreach (int year in new[] { 1900, 1920, 1940, 1960, 1980, 2000, 2015, 2027 })
                {
                    var day = new AssetDate(year, 1, 1);
                    BlueprintEntry due = stages.LastOrDefault(s => AssetDate.CompareShared(day, s.Blueprint.Landmark.Since.Value) >= 0);
                    if (due != null && !due.Blueprint.Landmark.StandsOn(day)) due = null; // destroyed, and the next not built yet
                    var standing = LocatedBlueprints.On(s_Shipped.Value.Blueprints, s_Shipped.Value.Assets, last.Blueprint.Landmark.Latitude.Value,
                        last.Blueprint.Landmark.Longitude.Value, 30_000, 30_000, null, null, day).Select(s => s.Entry.Key).Intersect(stages.Select(s => s.Key));
                    Assert.That(standing, Is.EqualTo(due == null ? new string[0] : new[] { due.Key }), $"{last.Key} in {year}");
                }
            }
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
                if (LatestStage(e.Key) != e.Key) continue; // with no date the latest stands
                Assert.That(standing.Any(s => s.Entry.Key == e.Key && s.Units.Count == e.Blueprint.Units.Count), Is.True, e.Key);
            }

            Assert.That(said, Is.Empty, string.Join("\n", said.Distinct().Take(20)));
        }
    }
}
