using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Which wagons and locomotive the game takes by itself (#1365, <see cref="FreightTrains.ComesBefore"/>): those of the map's
    /// country, then the region's own, then other packages', then the general ones; the same on every machine. Plain .NET.
    /// </summary>
    public class WagonChoiceTests
    {
        const string General = FreightTrains.GeneralPack + "/", Austria = "core.vehicles-austria/", Germany = "core.vehicles-germany/";

        static readonly YardTrack Wired = new YardTrack(RailRules.StandardGaugeMm, true, false);
        static readonly long Now = GameCalendar.ToMilliseconds(2026, 1, 1);

        readonly List<ModPackage> m_Packages = new List<ModPackage>();

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            ActiveRegions.Reset();
            foreach (string id in new[] { "core.vehicles-germany", "core.freight-parts", "core.vehicles-austria" }) m_Packages.Add(ModPackage.Open(Path.Combine(Packages, id)));
        }

        [TearDown]
        public void TearDown()
        {
            ActiveRegions.Reset();
            FreightTrains.Clear();
            foreach (ModPackage p in m_Packages) p.Dispose();
            m_Packages.Clear();
        }

        AssetCatalog Catalog()
        {
            var errors = new List<string>();
            AssetCatalog c = AssetCatalog.Build(m_Packages.ToArray(), errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return c;
        }

        /// <summary>Adds a package of livestock wagons: ids, and what each says of its place.</summary>
        void Add(string package, params (string id, string place)[] wagons)
        {
            string toml = File.ReadAllText(Path.Combine(Packages, "core.freight-parts", "assets", "parcel-wagon", "asset.toml")).Replace("cargo_kind = \"parcels\"", "cargo_kind = \"livestock\"");
            var files = new Dictionary<string, string>();
            foreach ((string id, string place) in wagons)
            {
                files[$"assets/{id}/asset.toml"] = toml.Replace("id = \"parcel-wagon\"", $"id = \"{id}\"\n{place}");
                files[$"assets/{id}/model.glb"] = "x";
            }

            m_Packages.Add(ModPackage.FromMemory($"id = \"{package}\"\nname = \"t\"\nversion = \"1.0.0\"\n", files));
        }

        static string Wagon(AssetCatalog c, StockClass stock, long? at = null) => FreightTrains.WagonFor(c, Wired, stock, at ?? Now)?.FullId;

        static void Europe(string country = "") => ActiveRegions.Set(new[] { "europe" }, false, country);

        [Test]
        public void EveryClassGoesInTheCountrysOwnWagons()
        {
            AssetCatalog c = Catalog();
            var classes = new[] { StockClass.Box, StockClass.Bulk, StockClass.General, StockClass.Oil, StockClass.Chemicals, StockClass.Vehicles, StockClass.Timber };
            foreach ((string country, string package) in new[] { ("DE", Germany), ("AT", Austria), ("PL", Austria), (string.Empty, Austria) })
            {
                Europe(country);
                foreach (StockClass s in classes) Assert.That(Wagon(c, s), Does.StartWith(package), $"{s} in '{country}'");
                Assert.That(FreightTrains.WagonFor(c, Wired, "timber", Now).FullId, Does.StartWith(package), "by cargo kind alike");
            }
        }

        [Test]
        public void WhereTheCountryHasNoneTheGeneralOnesGo()
        {
            AssetCatalog c = Catalog();
            Europe("DE");
            foreach (StockClass s in new[] { StockClass.Livestock, StockClass.Gas, StockClass.FoodLiquid, StockClass.Trailer, StockClass.Parcels }) Assert.That(Wagon(c, s), Does.StartWith(General), s.ToString());
        }

        [Test]
        public void TheRegionsOwnComeBeforeOthersAndTheGeneralOnesLast()
        {
            Add("test.a", ("anywhere", string.Empty));
            Assert.That(Wagon(Catalog(), StockClass.Livestock), Is.EqualTo("test.a/anywhere"), "made by somebody, before the general one");
            Add("test.b", ("african", "regions = [\"africa\"]"), ("european", "regions = [\"europe\"]"), ("swiss", "regions = [\"europe\"]\ncountries = [\"CH\"]"));
            AssetCatalog c = Catalog();
            Europe("DE");
            Assert.That(Wagon(c, StockClass.Livestock), Is.EqualTo("test.b/european"));
            Europe("CH");
            Assert.That(Wagon(c, StockClass.Livestock), Is.EqualTo("test.b/swiss"));
            ActiveRegions.Set(new[] { "africa" }, false, string.Empty);
            Assert.That(Wagon(c, StockClass.Livestock), Is.EqualTo("test.b/african"));
            ActiveRegions.Set(new[] { "oceania" }, false, string.Empty);
            Assert.That(Wagon(c, StockClass.Livestock), Is.EqualTo("test.a/anywhere"), "the others are not of this region");
            ActiveRegions.Reset();
            Assert.That(Wagon(c, StockClass.Livestock), Is.EqualTo("test.a/anywhere"), "with every region none comes first, but the general one still last");
        }

        [Test]
        public void AWagonNotYetOnSaleLeavesItToTheNext()
        {
            AssetCatalog c = Catalog();
            Europe("DE");
            long early = GameCalendar.ToMilliseconds(1973, 1, 1);
            Assert.That(Wagon(c, StockClass.Livestock, early), Does.StartWith(General));
            Assert.That(Wagon(c, StockClass.General, early), Is.EqualTo(Germany + "de-open-wagon"), "the covered one comes in 1980");
            Assert.That(Wagon(c, StockClass.Bulk, early), Is.Null);
        }

        [Test]
        public void TheOrderOfThePackagesDoesNotMatter()
        {
            Add("test.a", ("one", "regions = [\"europe\"]"), ("two", "regions = [\"europe\"]"));
            Europe("AT");
            string[] Chosen(AssetCatalog c) => Enumerable.Range(1, StockClasses.Count - 1).Select(s => Wagon(c, (StockClass)s)).ToArray();
            string[] first = Chosen(Catalog());
            Assert.That(first[(int)StockClass.Livestock - 1], Is.EqualTo("test.a/one"), "by full id among equals");
            m_Packages.Reverse();
            Assert.That(Chosen(Catalog()), Is.EqualTo(first));
        }

        [Test]
        public void AGeneralWagonGoesBehindTheCountrysLocomotive()
        {
            AssetCatalog c = Catalog();
            foreach ((string country, string package) in new[] { ("DE", Germany), ("AT", Austria) })
            {
                Europe(country);
                CatalogAsset animals = FreightTrains.WagonFor(c, Wired, StockClass.Livestock, Now);
                Assert.That(FreightTrains.LocomotiveFor(c, Wired, animals, null, Now).FullId, Does.StartWith(package), country);
                Assert.That(FreightTrains.LocomotiveFor(c, Wired, animals, Austria + "at-freight-electric", Now).FullId, Is.EqualTo(Austria + "at-freight-electric"), "the player's stays");
                Assert.That(FreightTrains.LocomotiveFor(c, Wired, c.Find(Germany + "de-hopper-wagon"), null, Now).FullId, Does.StartWith(Germany), "a wagon with a locomotive in its package keeps it");
            }
        }

        [Test]
        public void ASavedTrainKeepsItsWagons()
        {
            AssetCatalog c = Catalog();
            // As the game chose before: by full id alone, Austrian wagons on a German map.
            TransitVehicleType old = FreightTrains.Make(c.Find(Austria + "at-freight-electric"), c.Find(Austria + "at-hopper-wagon"), 9);
            FreightRunRecord saved = FreightRunRecord.Of(0, 0, TerminalServiceKind.Goods, old, StockClass.Bulk, 0);
            FreightTrains.Clear();
            Europe("DE");
            Assert.That(Wagon(c, StockClass.Bulk), Does.StartWith(Germany), "what new trains get");
            TransitVehicleType again = saved.OwnTrain(c);
            Assert.That((again.Id, again.AssetId, again.MiddleAssetId, again.Cars), Is.EqualTo((old.Id, old.AssetId, old.MiddleAssetId, old.Cars)));
        }

        [Test]
        public void TheCountryIsThePackagesOrTheOneAnAssetNames()
        {
            AssetDefinition german = Catalog().Find(Germany + "de-hopper-wagon").Definition;
            Assert.That(ActiveRegions.IsOfCountry(german), Is.False, "no country is known");
            Europe("DE");
            Assert.That(ActiveRegions.IsOfCountry(german), Is.True);
            Assert.That(ActiveRegions.IsOfCountry(new AssetDefinition { Countries = new[] { "AT", "DE" } }), Is.True);
            Assert.That(ActiveRegions.IsOfCountry(new AssetDefinition()), Is.False);
            Assert.That(ActiveRegions.IsOfCountry(null), Is.False);
        }
    }
}
