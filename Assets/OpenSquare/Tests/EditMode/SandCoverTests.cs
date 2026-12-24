using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Tests
{
    /// <summary>Beaches and dunes of real maps are sand, not woods (issue #1628), Unity-free.</summary>
    public class SandCoverTests
    {
        const byte Residential = 1, Natural = 6, Protected = 7, SandCell = (byte)LandCoverKind.Sand + 1;

        static Dictionary<string, string> Tags(params string[] pairs)
        {
            var tags = new Dictionary<string, string>();
            for (int i = 0; i < pairs.Length; i += 2) tags[pairs[i]] = pairs[i + 1];
            return tags;
        }

        [Test]
        public void DunesAndSandyBeachesAreSand()
        {
            var sand = new[]
            {
                Tags("natural", "sand"), Tags("natural", "dune"), Tags("natural", "beach"), Tags("natural", "beach", "surface", "sand"),
            };
            foreach (Dictionary<string, string> tags in sand)
            {
                string what = string.Join(" ", tags.Values);
                Assert.That(LandUseFeatures.ClassifyCover(tags), Is.EqualTo(LandCoverKind.Sand), what);
                Assert.That(GeologyHints.Classify(tags)?.unit, Is.EqualTo(GeologyUnit.DuneSand), what + ": the geology says the same");
                Assert.That(LandUseFeatures.IsNaturalLand(tags["natural"]), Is.True, what + " is left to nature");
            }
        }

        [Test]
        public void OtherBeachesAndRocksAreNot()
        {
            foreach (string surface in new[] { "pebbles", "pebblestone", "shingle", "gravel", "rock" })
            {
                Dictionary<string, string> beach = Tags("natural", "beach", "surface", surface);
                Assert.That(LandUseFeatures.ClassifyCover(beach), Is.Null, surface);
                Assert.That(GeologyHints.Classify(beach), Is.Null, surface);
            }

            Assert.That(LandUseFeatures.ClassifyCover(Tags("natural", "bare_rock", "surface", "sand")), Is.EqualTo(LandCoverKind.Rock));
            Assert.That(LandUseFeatures.ClassifyCover(Tags("surface", "sand")), Is.Null, "a sandy pitch or path");
            Assert.That(LandUseFeatures.ClassifyCover(Tags("natural", "dune", "landuse", "forest")), Is.EqualTo(LandCoverKind.Woods), "pines planted on a dune");
        }

        [Test]
        public void ABeachOfPebblesGivesNoGeologyHintWhateverElseIsTagged()
        {
            Assert.That(GeologyHints.Classify(Tags("natural", "beach", "surface", "pebbles", "landuse", "quarry", "resource", "granite")), Is.Null);
        }

        [Test]
        public void EveryNaturalValueKeepsItsCoverButTheSand()
        {
            // The whole table: only sand, dune and beach changed with issue #1628.
            var covers = new Dictionary<string, LandCoverKind?>
            {
                { "wood", LandCoverKind.Woods }, { "scrub", LandCoverKind.Heath }, { "heath", LandCoverKind.Heath }, { "wetland", LandCoverKind.Wetland },
                { "bare_rock", LandCoverKind.Rock }, { "scree", LandCoverKind.Rock }, { "grassland", LandCoverKind.Open },
                { "sand", LandCoverKind.Sand }, { "dune", LandCoverKind.Sand }, { "beach", LandCoverKind.Sand },
            };
            foreach (KeyValuePair<string, LandCoverKind?> c in covers)
            {
                Assert.That(LandUseFeatures.ClassifyCover(Tags("natural", c.Key)), Is.EqualTo(c.Value), c.Key);
                Assert.That(LandUseFeatures.IsNaturalLand(c.Key), Is.True, c.Key);
            }

            foreach (string other in new[] { "water", "shingle", "shoal", "reef", "mud", "cliff", "coastline", "glacier", "bay", "desert", "tree_row", null })
            {
                Assert.That(LandUseFeatures.ClassifyCover(other == null ? Tags() : Tags("natural", other)), Is.Null, other);
                Assert.That(LandUseFeatures.IsNaturalLand(other), Is.False, other);
            }
        }

        [Test]
        public void OfTwoAreasWithOneOutlineWoodsWinOverSandAndSandOverGrass()
        {
            int sand = LandUseFeatures.CoverTieRank(LandCoverKind.Sand);
            Assert.That(LandUseFeatures.CoverTieRank(LandCoverKind.Open), Is.LessThan(sand));
            foreach (LandCoverKind kind in new[] { LandCoverKind.Woods, LandCoverKind.Heath, LandCoverKind.Wetland, LandCoverKind.Rock })
                Assert.That(LandUseFeatures.CoverTieRank(kind), Is.GreaterThan(sand), kind.ToString());
        }

        [Test]
        public void SandMappedAsRelationsIsAskedFor()
        {
            string query = LandUseFeatures.OverpassQuery(-9.2, 38.6, -9.0, 38.8);
            Assert.That(query, Does.Contain("(38.6,-9.2,38.8,-9);"), "south, west, north, east");
            foreach (string element in new[] { "way", "relation" })
            {
                int at = query.IndexOf(element + "[\"natural\"~\"^(", System.StringComparison.Ordinal);
                Assert.That(at, Is.GreaterThan(0), element);
                string values = query.Substring(at, query.IndexOf(')', at) - at);
                values = values.Substring(values.IndexOf('(') + 1);
                foreach (string value in new[] { "wood", "beach", "sand", "dune" })
                    Assert.That(values.Split('|'), Has.Member(value), element);
            }
        }

        [Test]
        public void LandUseDownloadedBeforeIsNotReadAgain()
        {
            // It was "landuse_-9.2000_38.6000_-9.0000_38.8000.osm", without the relations.
            Assert.That(LandUseFeatures.CacheFileName(-9.2, 38.6, -9.0, 38.8), Is.EqualTo("landuse2_-9.2000_38.6000_-9.0000_38.8000.osm"));
        }

        [Test]
        public void TreesSeeSandAsBareGround()
        {
            Assert.That(LandCover.TreePlan(Natural, SandCell), Is.EqualTo(0));
            Assert.That(LandCover.TreePlan(Protected, SandCell), Is.EqualTo(0), "a beach in a reserve has no woods either");
            Assert.That(LandCover.TreePlan(Residential, SandCell), Is.EqualTo(Residential), "what the plan gives the land to stays");
            Assert.That(LandCover.TreePlan(Natural, 0), Is.EqualTo(Natural), "a cell the map says nothing of");
            foreach (LandCoverKind kind in new[] { LandCoverKind.Open, LandCoverKind.Woods, LandCoverKind.Heath, LandCoverKind.Wetland, LandCoverKind.Rock })
                Assert.That(LandCover.TreePlan(Natural, (byte)((byte)kind + 1)), Is.EqualTo(Natural), kind.ToString());
        }

        [Test]
        public void ABeachHasNoTimberNoCanopyAndNoClearingPermit()
        {
            // 1024 m of natural land, its west half a beach.
            byte Plan(float x, float z) => LandCover.TreePlan(Natural, x < 512f ? SandCell : (byte)0);
            var stands = new ForestStands(0f, 0f, 1024f, 1024f);
            stands.Sync(Plan, null, null);
            Assert.That(stands.Count, Is.EqualTo(8 * 16), "stands of 64 m on the east half only");
            Assert.That(stands.TryGetAt(100f, 100f, out _), Is.False);
            Assert.That(stands.TryGetAt(900f, 100f, out _), Is.True);
            Assert.That(WoodlandClearing.Find(stands, AreaSelection.Drag(0f, 0f, 500f, 500f), out int reserve), Is.Empty);
            Assert.That(reserve, Is.EqualTo(0));

            var set = new NumberLayerSet(0f, 0f, 1024f, 1024f, 8f);
            NumberLayer trees = GreenCover.TreeCover(set), green = GreenCover.GreenSpace(set);
            GreenCover.Rebuild(trees, green, Plan, null, stands.CanopyAt);
            Assert.That(trees.Sample(100f, 100f), Is.EqualTo(0f));
            Assert.That(green.Sample(100f, 100f), Is.EqualTo(0f));
            Assert.That(green.Sample(900f, 100f), Is.EqualTo(GreenCover.LandGreenSpace(Natural)).Within(1e-3f));
        }
    }
}
