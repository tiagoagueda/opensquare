using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Regions;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The place-to-region table of core.regions (#962) and the active
    /// regions it chooses for a game (Tiago's decisions of 22 Dec 2026).
    /// Pure: runs in .NET too.
    /// </summary>
    public class RegionPlacesTests
    {
        static string Packages()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string packages = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(packages)) return packages;
                }
            }

            Assert.Inconclusive("no Assets/StreamingAssets/Packages above the test directory");
            return null;
        }

        static RegionPlaces Shipped()
        {
            var errors = new List<string>();
            var places = new RegionPlaces();
            string path = Path.Combine(Packages(), "core.regions", RegionPlaces.FilePath);
            Assert.That(places.Add("core.regions", File.ReadAllText(path), errors), Is.True, string.Join("\n", errors));
            return places;
        }

        [TearDown]
        public void EveryRegionAgain() => ActiveRegions.Reset();

        [Test]
        public void EveryCountryIsInARegionAndTurkeyAndCyprusInTwo()
        {
            RegionPlaces places = Shipped();
            Assert.That(places.RegionsOfCountry("PT"), Is.EqualTo(new[] { "europe" }));
            Assert.That(places.RegionsOfCountry("mx"), Is.EqualTo(new[] { "latin-america" }), "any case");
            Assert.That(places.RegionsOfCountry("TR"), Is.EqualTo(new[] { "europe", "middle-east" }));
            Assert.That(places.RegionsOfCountry("CY"), Is.EqualTo(new[] { "europe", "middle-east" }));
            Assert.That(places.RegionsOfCountry("ZZ"), Is.Empty);
            Assert.That(places.CountryCount, Is.GreaterThan(240));
            foreach (string region in WorldRegions.Ids) Assert.That(places.CountriesOf(region), Is.Not.Empty, region);
        }

        [TestCase(38.72, -9.14, "europe", "Lisbon")]
        [TestCase(55.75, 37.62, "europe", "Moscow")]
        [TestCase(64.15, -21.94, "europe", "Reykjavik")]
        [TestCase(64.18, -51.72, "europe", "Nuuk")]
        [TestCase(43.24, 76.89, "europe", "Almaty")]
        [TestCase(37.95, 58.38, "europe", "Ashgabat")]
        [TestCase(43.12, 131.89, "europe", "Vladivostok")]
        [TestCase(40.71, -74.01, "north-america", "New York")]
        [TestCase(25.76, -80.19, "north-america", "Miami")]
        [TestCase(29.76, -95.37, "north-america", "Houston")]
        [TestCase(61.22, -149.9, "north-america", "Anchorage")]
        [TestCase(21.31, -157.86, "north-america", "Honolulu")]
        [TestCase(19.43, -99.13, "latin-america", "Mexico City")]
        [TestCase(25.67, -100.31, "latin-america", "Monterrey, south of the border")]
        [TestCase(23.11, -82.37, "latin-america", "Havana")]
        [TestCase(-23.55, -46.63, "latin-america", "São Paulo")]
        [TestCase(-34.6, -58.38, "latin-america", "Buenos Aires")]
        [TestCase(35.68, 139.69, "east-asia", "Tokyo")]
        [TestCase(37.57, 126.98, "east-asia", "Seoul")]
        [TestCase(39.9, 116.4, "east-asia", "Beijing")]
        [TestCase(22.32, 114.17, "east-asia", "Hong Kong")]
        [TestCase(29.65, 91.1, "east-asia", "Lhasa")]
        [TestCase(47.92, 106.92, "east-asia", "Ulaanbaatar")]
        [TestCase(22.82, 108.32, "east-asia", "Nanning")]
        [TestCase(13.75, 100.5, "south-east-asia", "Bangkok")]
        [TestCase(21.03, 105.85, "south-east-asia", "Hanoi")]
        [TestCase(-6.2, 106.85, "south-east-asia", "Jakarta")]
        [TestCase(14.6, 120.98, "south-east-asia", "Manila")]
        [TestCase(16.8, 96.16, "south-east-asia", "Yangon")]
        [TestCase(19.08, 72.88, "south-asia", "Mumbai")]
        [TestCase(28.61, 77.21, "south-asia", "Delhi")]
        [TestCase(23.81, 90.41, "south-asia", "Dhaka")]
        [TestCase(27.72, 85.32, "south-asia", "Kathmandu")]
        [TestCase(34.53, 69.17, "south-asia", "Kabul")]
        [TestCase(24.86, 67.0, "south-asia", "Karachi")]
        [TestCase(6.93, 79.86, "south-asia", "Colombo")]
        [TestCase(30.04, 31.24, "middle-east", "Cairo")]
        [TestCase(33.57, -7.59, "middle-east", "Casablanca")]
        [TestCase(36.75, 3.06, "middle-east", "Algiers")]
        [TestCase(36.81, 10.18, "middle-east", "Tunis")]
        [TestCase(35.69, 51.39, "middle-east", "Tehran")]
        [TestCase(36.3, 59.6, "middle-east", "Mashhad")]
        [TestCase(24.71, 46.68, "middle-east", "Riyadh")]
        [TestCase(21.49, 39.19, "middle-east", "Jeddah")]
        [TestCase(32.08, 34.78, "middle-east", "Tel Aviv")]
        [TestCase(33.31, 44.36, "middle-east", "Baghdad")]
        [TestCase(6.52, 3.38, "africa", "Lagos")]
        [TestCase(-1.29, 36.82, "africa", "Nairobi")]
        [TestCase(-26.2, 28.05, "africa", "Johannesburg")]
        [TestCase(9.03, 38.74, "africa", "Addis Ababa")]
        [TestCase(15.32, 38.93, "africa", "Asmara")]
        [TestCase(19.62, 37.22, "africa", "Port Sudan")]
        [TestCase(14.69, -17.44, "africa", "Dakar")]
        [TestCase(-20.16, 57.5, "africa", "Port Louis")]
        [TestCase(-33.87, 151.21, "oceania", "Sydney")]
        [TestCase(-12.46, 130.84, "oceania", "Darwin")]
        [TestCase(-36.85, 174.76, "oceania", "Auckland")]
        [TestCase(-18.14, 178.44, "oceania", "Suva")]
        [TestCase(-9.44, 147.18, "oceania", "Port Moresby")]
        [TestCase(-13.83, -171.76, "oceania", "Apia, across the antimeridian")]
        public void ACitysCentreIsInItsRegion(double latitude, double longitude, string region, string city)
        {
            Assert.That(Shipped().RegionsAt(latitude, longitude), Is.EqualTo(new[] { region }), city);
        }

        [Test]
        public void IstanbulIsInBothRegionsAndTheSeaInNone()
        {
            RegionPlaces places = Shipped();
            Assert.That(places.RegionsAt(41.01, 28.98), Is.EqualTo(new[] { "europe", "middle-east" }));
            Assert.That(places.RegionsAt(-40, -120), Is.Empty, "the south Pacific");
            Assert.That(places.RegionsAt(double.NaN, 0), Is.Empty);
            Assert.That(places.RegionsOfPlace("KE", 38.7, -9.1), Is.EqualTo(new[] { "africa" }), "the territory's country first");
            Assert.That(places.RegionsOfPlace("", 38.7, -9.1), Is.EqualTo(new[] { "europe" }), "else the centre");
        }

        [TestCase("[countries]\nasia = [\"JP\"]\n", "unknown region")]
        [TestCase("[countries]\neurope = [\"pt\"]\n", "ISO 3166")]
        [TestCase("[[box]]\nregion = \"europe\"\nsouth = 50\nnorth = 40\nwest = 0\neast = 1\n", "south first")]
        [TestCase("[[box]]\nregion = \"asia\"\nsouth = 0\nnorth = 1\nwest = 0\neast = 1\n", "region")]
        [TestCase("[zones]\nx = 1\n", "unknown key")]
        public void AnUnsoundTableIsRefusedWhole(string text, string why)
        {
            var errors = new List<string>();
            var places = new RegionPlaces();
            Assert.That(places.Add("t", text, errors), Is.False);
            Assert.That(errors.Single(), Does.Contain(why));
            Assert.That(places.CountryCount + places.BoxCount, Is.Zero);
        }

        static string[] Resolve(bool geographic, string mapCountry, double lat, double lon, string[] rulesetRegions, string rulesetCountry,
            string[] extra, bool sandbox, ref bool all) =>
            ActiveRegions.Resolve(Shipped(), geographic, mapCountry, lat, lon, rulesetRegions, rulesetCountry, extra, sandbox, ref all);

        [Test]
        public void ARealMapsPlaceDecidesAndOnlySandboxAddsRegions()
        {
            bool all = false;
            Assert.That(Resolve(true, "NG", 6.5, 3.4, new[] { "europe" }, "PT", null, false, ref all), Is.EqualTo(new[] { "africa" }), "the place wins over the ruleset");
            Assert.That(Resolve(true, "", 35.7, 139.7, null, "", null, false, ref all), Is.EqualTo(new[] { "east-asia" }), "a centre with no country");
            Assert.That(Resolve(true, "BR", -22.9, -43.2, null, "", new[] { "europe" }, false, ref all), Is.EqualTo(new[] { "latin-america" }),
                "no extra regions outside sandbox mode");
            Assert.That(Resolve(true, "BR", -22.9, -43.2, null, "", new[] { "europe" }, true, ref all), Is.EqualTo(new[] { "europe", "latin-america" }),
                "in sandbox mode the player's picks join");
            all = true;
            Resolve(true, "BR", -22.9, -43.2, null, "", null, false, ref all);
            Assert.That(all, Is.False, "the every-region switch is for sandbox games only");
            all = true;
            Resolve(true, "BR", -22.9, -43.2, null, "", null, true, ref all);
            Assert.That(all, Is.True);
        }

        [Test]
        public void AnInventedMapTakesItsRulesetElseEveryRegion()
        {
            bool all = false;
            Assert.That(Resolve(false, "", double.NaN, double.NaN, new[] { "oceania" }, "PT", null, false, ref all), Is.EqualTo(new[] { "oceania" }));
            Assert.That(Resolve(false, "", double.NaN, double.NaN, null, "PT", null, false, ref all), Is.EqualTo(new[] { "europe" }), "the ruleset's country");
            Assert.That(Resolve(false, "", double.NaN, double.NaN, null, "", null, false, ref all), Is.EqualTo(WorldRegions.Ids),
                "no country in the ruleset: every region (Tiago, 22 Dec 2026)");
        }

        static AssetDefinition Asset(string[] regions, string[] countries = null) =>
            new AssetDefinition { Id = "a", Regions = regions ?? new string[0], Countries = countries ?? new string[0] };

        [Test]
        public void OnlyTheActiveRegionsAssetsShowAndCountriesNarrowThemOnARealMap()
        {
            AssetDefinition untagged = Asset(null), african = Asset(new[] { "africa" }), hanok = Asset(new[] { "east-asia" }, new[] { "KR" });
            Assert.That(ActiveRegions.Shows(african), Is.True, "outside a game everything shows");

            ActiveRegions.Set(new[] { "east-asia" }, false, "JP");
            Assert.That(ActiveRegions.Shows(untagged), Is.True);
            Assert.That(ActiveRegions.Shows(african), Is.False);
            Assert.That(ActiveRegions.Shows(hanok), Is.False, "a Korean house is not grown in Japan");
            ActiveRegions.Set(new[] { "east-asia" }, false, "KR");
            Assert.That(ActiveRegions.Shows(hanok), Is.True);
            ActiveRegions.Set(new[] { "east-asia" }, false, "");
            Assert.That(ActiveRegions.Shows(hanok), Is.True, "with no map country the region alone counts");

            int version = AssetAvailability.Version;
            ActiveRegions.Set(new[] { "east-asia" }, true, "");
            Assert.That(ActiveRegions.Shows(african), Is.True, "the every-region switch");
            Assert.That(AssetAvailability.Version, Is.Not.EqualTo(version), "cached lists refilter");
        }

        [Test]
        public void RegionFirstKeepsTheRegionsOwnWhereOneFits()
        {
            AssetDefinition untagged = Asset(null), african = Asset(new[] { "africa" }), asian = Asset(new[] { "east-asia" });
            var list = new List<AssetDefinition> { untagged, african };
            ActiveRegions.KeepOwnFirst(list, d => d);
            Assert.That(list, Has.Count.EqualTo(2), "every region active: no preference");

            ActiveRegions.Set(new[] { "africa" }, false, "NG");
            ActiveRegions.KeepOwnFirst(list, d => d);
            Assert.That(list, Is.EqualTo(new[] { african }));
            var none = new List<AssetDefinition> { untagged, asian };
            none.RemoveAll(d => !ActiveRegions.Shows(d));
            ActiveRegions.KeepOwnFirst(none, d => d);
            Assert.That(none, Is.EqualTo(new[] { untagged }), "the base where the region has nothing");

            ActiveRegions.Set(WorldRegions.Ids, false, "");
            list = new List<AssetDefinition> { untagged, african };
            ActiveRegions.KeepOwnFirst(list, d => d);
            Assert.That(list, Has.Count.EqualTo(2), "every region by name: no preference either");
        }

        [Test]
        public void NoTwoShippedKitsListTheSameCountry()
        {
            var owner = new Dictionary<string, string>();
            var clashes = new List<string>();
            foreach (string file in Directory.GetFiles(Packages(), "*.toml", SearchOption.AllDirectories)
                         .Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "regions").OrderBy(f => f, System.StringComparer.Ordinal))
            {
                var errors = new List<string>();
                RegionKit kit = RegionKit.Parse(file, File.ReadAllText(file), errors);
                Assert.That(kit, Is.Not.Null, file + ": " + string.Join("; ", errors));
                foreach (string c in kit.Countries)
                {
                    if (owner.TryGetValue(c, out string other)) clashes.Add($"{c}: {other} and {kit.Id}");
                    else owner[c] = kit.Id;
                }
            }

            Assert.That(clashes, Is.Empty, "a country picks one kit (ForCountry takes the last loaded)");
        }

        /// <summary>The places of the game's table that drive on the left (ISO 3166).</summary>
        const string DrivesLeft = "AG AI AU BB BD BM BN BS BT BW CK CY DM FJ FK GB GD GG GY HK ID IE IM IN JE JM JP KE KI KN KY LC LK LS " +
                                  "MO MS MT MU MV MW MY MZ NA NF NP NR NU NZ PG PK PN SB SC SG SH SR SZ TC TH TK TL TO TT TV TZ UG VC VG VI WS ZA ZM ZW";

        [Test]
        public void NewGamesDriveOnTheLeftWhereTheCountryDoesAndNowhereElse()
        {
            // Tokelau, Norfolk Island, Pitcairn and others were in no kit, so a new game there kept right (#1713).
            var kits = new RegionKitCatalog();
            foreach (string file in Directory.GetFiles(Packages(), "*.toml", SearchOption.AllDirectories)
                         .Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "regions").OrderBy(f => f, System.StringComparer.Ordinal))
            {
                kits.Add(RegionKit.Parse(file, File.ReadAllText(file), new List<string>()));
            }

            RegionPlaces places = Shipped();
            string[] left = DrivesLeft.Split(' ');
            string[] silent = { "GB", "GG", "IM", "JE" }; // the British kit names no side: a new game keeps the one chosen
            var wrong = new List<string>();
            foreach (string country in WorldRegions.Ids.SelectMany(places.CountriesOf).Distinct())
            {
                bool keepsLeft = kits.TrafficFor(country) == OpenSquare.Core.Setup.TrafficSide.Left;
                if (keepsLeft != left.Contains(country) && !silent.Contains(country)) wrong.Add(country + (keepsLeft ? " keeps left" : " keeps right"));
            }

            Assert.That(wrong, Is.Empty, string.Join(", ", wrong));
            foreach (string country in left) Assert.That(places.RegionsOfCountry(country), Is.Not.Empty, country);
        }

        [Test]
        public void AServiceTypeWithNoLoadedModelStaysOffered()
        {
            var type = new OpenSquare.Core.Services.ServiceType { Id = "worship.gurdwara" };
            type.AssetIds.Add("core.region-south-asia/gurdwara");
            var empty = new AssetCatalog();
            ActiveRegions.Set(new[] { "europe" }, false, "PT");
            Assert.That(ServiceRegions.Shows(type, empty), Is.True, "nothing loaded: as before #962");
            Assert.That(ServiceRegions.IsOwn(type, empty), Is.False);
            var types = new List<OpenSquare.Core.Services.ServiceType> { type };
            ServiceRegions.Filter(types, true, empty);
            Assert.That(types, Has.Count.EqualTo(1));
        }
    }
}
