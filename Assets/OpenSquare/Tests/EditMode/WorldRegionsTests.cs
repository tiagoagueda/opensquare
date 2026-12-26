using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The world regions (#962): the nine ids, an asset's <c>regions</c> and
    /// <c>countries</c>, the region kit keys of wave 15 and the building
    /// traditions of the new regions. Pure: runs in .NET too.
    /// </summary>
    public class WorldRegionsTests
    {
        const string Head = "id = \"x\"\ntype = \"residential\"\nzones = [\"residential\"]\nmodel = \"model.glb\"\nwidth_m = 10\ndepth_m = 10\nheight_m = 6\n";

        [Test]
        public void TheNineRegionsAreTheContractsIds()
        {
            Assert.That(WorldRegions.Ids, Is.EqualTo(new[]
            {
                "europe", "north-america", "latin-america", "east-asia", "south-east-asia", "south-asia", "middle-east", "africa", "oceania",
            }));
            Assert.That(WorldRegions.IsId("east-asia"), Is.True);
            Assert.That(WorldRegions.IsId("East-Asia"), Is.False, "exact and lower case");
            Assert.That(WorldRegions.IsId("asia"), Is.False);
            foreach (string id in WorldRegions.Ids) Assert.That(WorldRegions.NameOf(id), Is.Not.EqualTo(id), id);
        }

        [Test]
        public void AnAssetNamesItsRegionsAndCountries()
        {
            AssetDefinition a = AssetDefinition.Parse(Head + "regions = [\"east-asia\"]\ncountries = [\"KR\"]\n");
            Assert.That(a.Regions, Is.EqualTo(new[] { "east-asia" }));
            Assert.That(a.Countries, Is.EqualTo(new[] { "KR" }));

            AssetDefinition plain = AssetDefinition.Parse(Head);
            Assert.That(plain.Regions, Is.Empty, "no key: every region");
            Assert.That(plain.Countries, Is.Empty);

            AssetDefinition back = AssetDefinition.Parse(a.ToToml());
            Assert.That(back.Regions, Is.EqualTo(a.Regions), "the asset editor writes them back");
            Assert.That(back.Countries, Is.EqualTo(a.Countries));
            Assert.That(plain.ToToml(), Does.Not.Contain("regions"));
        }

        [TestCase("regions = [\"asia\"]", "unknown region")]
        [TestCase("regions = [\"Europe\"]", "unknown region")]
        [TestCase("regions = [\"europe\", \"europe\"]", "twice")]
        [TestCase("regions = []", "empty")]
        [TestCase("countries = [\"kr\"]", "ISO 3166")]
        [TestCase("countries = [\"KOR\"]", "ISO 3166")]
        [TestCase("countries = []", "empty")]
        public void AnUnsoundRegionOrCountryIsRefused(string line, string why)
        {
            var e = Assert.Throws<ModException>(() => AssetDefinition.Parse(Head + line + "\n"));
            Assert.That(e.Message, Does.Contain(why));
        }

        [Test]
        public void EveryBuildingTraditionBelongsToARegion()
        {
            Assert.That((int)BuildingRegion.LatinAmerica, Is.EqualTo(8));
            Assert.That((int)BuildingRegion.Oceania, Is.EqualTo(14));
            Assert.That(WorldRegions.RegionOf(BuildingRegion.Generic), Is.Null);
            Assert.That(WorldRegions.RegionOf(BuildingRegion.Iberian), Is.EqualTo("europe"));
            Assert.That(WorldRegions.RegionOf(BuildingRegion.NorthAmerica), Is.EqualTo("north-america"));
            foreach (string id in WorldRegions.Ids.Skip(2))
            {
                BuildingRegion style = WorldRegions.StyleOf(id);
                Assert.That(style, Is.Not.EqualTo(BuildingRegion.Generic), id);
                Assert.That(WorldRegions.RegionOf(style), Is.EqualTo(id));
                Assert.That(BuildingStyles.For(style).Region, Is.EqualTo(style), id + " has a style of its own");
                Assert.That(BuildingStyles.ById(id), Is.SameAs(BuildingStyles.For(style)), "a style's id is its region's");
            }
        }

        static RegionKit Kit(string text)
        {
            var errors = new List<string>();
            RegionKit kit = RegionKit.Parse("test.toml", "id = \"k\"\nname = \"K\"\n" + text, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return kit;
        }

        [Test]
        public void AKitNamesItsRegionPictureTrafficAndModels()
        {
            RegionKit kit = Kit("region = \"east-asia\"\npicture = \"core.region-east-asia/machiya\"\ntraffic = \"left\"\nbuildings = \"EastAsia\"\n" +
                                "[models]\nlamp = \"core.region-east-asia/lamp\"\nstop = \"core.region-east-asia/stop\"\n");
            Assert.That(kit.Region, Is.EqualTo("east-asia"));
            Assert.That(kit.Picture, Is.EqualTo("core.region-east-asia/machiya"));
            Assert.That(kit.Traffic, Is.EqualTo(TrafficSide.Left));
            Assert.That(kit.Buildings, Is.EqualTo(BuildingRegion.EastAsia));
            Assert.That(kit.Models["lamp"], Is.EqualTo("core.region-east-asia/lamp"));
            Assert.That(kit.Models.ContainsKey("give_way"), Is.False);
            Assert.That(Kit("").Traffic, Is.Null, "says nothing");
        }

        [Test]
        public void AKitsCountriesMayDriveOnTheOtherSide()
        {
            // The Pacific islands share a kit that keeps left, but a few of them keep right (#1503).
            RegionKit kit = Kit("countries = [\"FJ\", \"VU\"]\ntraffic = \"left\"\ntraffic_exceptions = [\"vu\"]\n");
            var catalog = new RegionKitCatalog();
            catalog.Add(kit);
            Assert.That(kit.Traffic, Is.EqualTo(TrafficSide.Left));
            Assert.That(kit.TrafficExceptions, Is.EqualTo(new[] { "VU" }));
            Assert.That(catalog.TrafficFor("FJ"), Is.EqualTo(TrafficSide.Left));
            Assert.That(catalog.TrafficFor("VU"), Is.EqualTo(TrafficSide.Right));
            Assert.That(catalog.TrafficFor("vu"), Is.EqualTo(TrafficSide.Right), "whatever the case of the code");
            Assert.That(catalog.TrafficFor("AU"), Is.Null, "no kit");
        }

        [TestCase("countries = [\"VU\"]\ntraffic_exceptions = [\"VU\"]")]
        [TestCase("countries = [\"FJ\"]\ntraffic = \"left\"\ntraffic_exceptions = [\"VU\"]")]
        [TestCase("countries = [\"FJ\"]\ntraffic = \"left\"\ntraffic_exceptions = \"FJ\"")]
        [TestCase("region = \"asia\"")]
        [TestCase("traffic = \"middle\"")]
        [TestCase("picture = \"machiya\"")]
        [TestCase("[models]\nstreet_lamp = \"a/b\"")]
        [TestCase("[models]\nlamp = \"no-slash\"")]
        public void AnUnsoundKitKeyIsRefused(string text)
        {
            var errors = new List<string>();
            Assert.That(RegionKit.Parse("test.toml", "id = \"k\"\nname = \"K\"\n" + text, errors), Is.Null);
            Assert.That(errors, Has.Count.EqualTo(1));
        }

        [Test]
        public void AKitInForcePlacesItsModelsWhereTheyAreLoaded()
        {
            RegionKitCatalog before = RegionKitCatalog.Current;
            try
            {
                var catalog = new RegionKitCatalog();
                catalog.Add(Kit("region = \"east-asia\"\n[models]\nlamp = \"core.x/lamp\"\nstop = \"core.x/missing\"\n"));
                var jp = RegionKit.Parse("jp.toml", "id = \"jp\"\nname = \"Japan\"\ncountries = [\"JP\"]\nregion = \"east-asia\"\ntraffic = \"left\"\n", null);
                catalog.Add(jp);
                Assert.That(catalog.ForPlace("JP", new[] { "east-asia" }), Is.SameAs(jp), "the country's own kit first");
                Assert.That(catalog.ForPlace("KR", new[] { "east-asia" }).Id, Is.EqualTo("k"), "else the region's");
                Assert.That(catalog.ForPlace("KR", new[] { "africa" }), Is.Null);
                Assert.That(catalog.TrafficFor("jp"), Is.EqualTo(TrafficSide.Left));
                Assert.That(catalog.ForRegion("east-asia").Id, Is.EqualTo("k"), "a kit of the region with no countries of its own");

                RegionKitCatalog.Use(catalog);
                RegionKitCatalog.Choose("KR", new[] { "east-asia" });
                var assets = new AssetCatalog();
                Assert.That(RegionKitCatalog.Model("lamp", "core.europe-starter/street-lamp-column", assets), Is.EqualTo("core.europe-starter/street-lamp-column"),
                    "a model that is not loaded keeps the game's own");
                Assert.That(RegionKitCatalog.Model("give_way", "core.europe-signs/give-way", assets), Is.EqualTo("core.europe-signs/give-way"));
            }
            finally
            {
                RegionKitCatalog.ChooseNone();
                RegionKitCatalog.Use(before);
            }
        }
    }
}
