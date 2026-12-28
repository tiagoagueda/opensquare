using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Regions;

namespace OpenSquare.Tests
{
    /// <summary>The ruleset a map's country plays by (issue #1795), Unity-free.</summary>
    public class PlaceRulesetTests
    {
        static readonly (string, string)[] s_Loaded =
        {
            ("core.rules/default", ""), ("core.rules-portugal/portugal", "PT"), ("core.rules-north-america/north-america", "US"),
        };

        static RegionKitCatalog Kits()
        {
            var errors = new List<string>();
            var kits = new RegionKitCatalog();
            kits.Add(RegionKit.Parse("test: ca", "id = \"ca\"\nname = \"Canada\"\ncountries = [\"CA\"]\nruleset = \"core.rules-north-america/north-america\"\n", errors));
            kits.Add(RegionKit.Parse("test: pt", "id = \"pt\"\nname = \"Portugal\"\ncountries = [\"PT\"]\n", errors));
            Assert.That(errors, Is.Empty);
            return kits;
        }

        [Test]
        public void TheKitsRulesetComesFirstThenTheCountrysOwn()
        {
            Assert.That(PlaceRuleset.For("ca", Kits(), s_Loaded).RulesetId, Is.EqualTo("core.rules-north-america/north-america"));
            Assert.That(PlaceRuleset.For(" pt ", Kits(), s_Loaded).RulesetId, Is.EqualTo("core.rules-portugal/portugal"));
            Assert.That(PlaceRuleset.For("PT", null, s_Loaded).RulesetId, Is.EqualTo("core.rules-portugal/portugal"));
        }

        [Test]
        public void APlaceWithNoRulesAndAnInventedMapHaveNone()
        {
            Assert.That(PlaceRuleset.For("JP", Kits(), s_Loaded), Is.EqualTo(default(PlaceRuleset)));
            Assert.That(PlaceRuleset.For("", Kits(), s_Loaded), Is.EqualTo(default(PlaceRuleset)));
            Assert.That(PlaceRuleset.For(null, Kits(), s_Loaded), Is.EqualTo(default(PlaceRuleset)));
        }

        [Test]
        public void AKitsRulesetThatIsNotLoadedIsSaid()
        {
            PlaceRuleset place = PlaceRuleset.For("CA", Kits(), new[] { ("core.rules/default", "") });
            Assert.That(place.RulesetId, Is.Null);
            Assert.That(place.Missing, Is.EqualTo("core.rules-north-america/north-america"));
        }

        [Test]
        public void TwoRulesetsOfOneCountryPickTheSameInAnyOrder()
        {
            var a = new[] { ("mod.b/pt", "PT"), ("mod.a/pt", "PT") };
            var b = new[] { ("mod.a/pt", "PT"), ("mod.b/pt", "PT") };
            Assert.That(PlaceRuleset.For("PT", null, a).RulesetId, Is.EqualTo("mod.a/pt"));
            Assert.That(PlaceRuleset.For("PT", null, b).RulesetId, Is.EqualTo("mod.a/pt"));
        }
    }
}
