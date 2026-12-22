using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The wild plants of each kind of climate, read from <c>vegetation/*.toml</c> (issue #956), Unity-free.</summary>
    public class VegetationTests
    {
        const string Temperate = @"
id = ""temperate""
name = ""Temperate woods""
annual = [5.0, 16.0]
rain = [450, 4000]
conifers = [""core.nature/wild-pine"", ""core.nature/wild-spruce""]
broadleaves = [""core.nature/wild-oak""]
";

        const string Mediterranean = @"
id = ""mediterranean""
name = ""Mediterranean woods""
priority = 5
annual = [14.0, 19.0]
rain = [300, 1100]
shrubs = [""core.nature/wild-scrub""]
";

        const string Desert = @"
id = ""desert""
name = ""Desert""
priority = 20
annual = [-5.0, 40.0]
rain = [0, 250]
";

        static VegetationCatalog Catalog()
        {
            var errors = new List<string>();
            var catalog = new VegetationCatalog();
            catalog.Add(Biome.Parse("t", Temperate, errors));
            catalog.Add(Biome.Parse("m", Mediterranean, errors));
            catalog.Add(Biome.Parse("d", Desert, errors));
            Assert.That(errors, Is.Empty);
            return catalog;
        }

        [Test]
        public void ABiomeNamesItsModelsByRole()
        {
            Biome t = Catalog().Get("temperate");
            Assert.That(t.Name, Is.EqualTo("Temperate woods"));
            Assert.That(t.Models(WildRole.Conifer).Count, Is.EqualTo(2), "two conifers");
            Assert.That(t.Models(WildRole.Conifer), Has.Member("core.nature/wild-spruce"));
            Assert.That(t.Models(WildRole.Broadleaf), Has.Member("core.nature/wild-oak"));
            Assert.That(t.Models(WildRole.Reed), Is.Empty, "none named: none drawn");
            Assert.That(t.AnnualMin, Is.EqualTo(5f));
            Assert.That(t.RainMax, Is.EqualTo(4000f));
        }

        [Test]
        public void AClimatePicksTheBiomeItFitsOrTheNearest()
        {
            VegetationCatalog c = Catalog();
            Assert.That(c.For(15f, 1200f).Id, Is.EqualTo("temperate"), "Porto: too wet for the Mediterranean");
            Assert.That(c.For(17.5f, 750f).Id, Is.EqualTo("mediterranean"), "Lisbon");
            Assert.That(c.For(15f, 700f).Id, Is.EqualTo("mediterranean"), "both fit: the higher priority");
            Assert.That(c.For(26f, 100f).Id, Is.EqualTo("desert"), "Riyadh");
            Assert.That(c.For(2f, 500f).Id, Is.EqualTo("temperate"), "colder than any: the nearest");
            Assert.That(new VegetationCatalog().For(10f, 600f), Is.Null);
        }

        [Test]
        public void ALaterPackageReplacesABiomeOfTheSameId()
        {
            VegetationCatalog c = Catalog();
            var errors = new List<string>();
            c.Add(Biome.Parse("kit", Temperate.Replace("wild-oak", "wild-beech"), errors));
            Assert.That(c.Count, Is.EqualTo(3));
            Assert.That(c.Get("temperate").Models(WildRole.Broadleaf), Has.Member("core.nature/wild-beech"));
        }

        [Test]
        public void ABrokenFileIsReported()
        {
            var errors = new List<string>();
            Assert.That(Biome.Parse("a", "id = \"x\"\nname = \"X\"\nannual = [1, 2]\nrain = [0, 10]\ntrees = []", errors), Is.Null);
            Assert.That(Biome.Parse("b", "id = \"x\"\nname = \"X\"\nannual = [3, 2]\nrain = [0, 10]", errors), Is.Null);
            Assert.That(Biome.Parse("c", "id = \"x\"\nname = \"X\"\nannual = [1, 2]\nrain = [0, 10]\nrocks = [\"boulder\"]", errors), Is.Null);
            Assert.That(Biome.Parse("d", "id = \"X Y\"\nname = \"X\"\nannual = [1, 2]\nrain = [0, 10]", errors), Is.Null);
            Assert.That(errors, Has.Count.EqualTo(4));
            Assert.That(errors[0], Does.Contain("trees"));
            Assert.That(errors[2], Does.Contain("rocks"));
        }
    }
}
