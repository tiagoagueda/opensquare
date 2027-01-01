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
    /// The base game's airport infrastructure (core.europe-airports, generated
    /// by Tools/assets/europe_airports.py): every model reads and passes the
    /// asset checks with no errors or warnings, terminals, the hangar and the
    /// ground pieces are sized for the aircraft of core.europe-vehicles, the
    /// moving parts are there, and the package packs into an .osmod that reads back.
    /// </summary>
    public class EuropeAirportsPackTests
    {
        const string Airports = "core.europe-airports";

        internal static string PackageFolder(string id = Airports)
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", id);
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            Assert.Fail($"{id} not found; run python3 Tools/assets/europe_airports.py");
            return null;
        }

        static List<AssetDefinition> ReadAssets(ModPackage package)
        {
            var errors = new List<string>();
            List<AssetDefinition> assets = AssetDefinition.ReadAll(package, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return assets;
        }

        static Dictionary<string, AssetDefinition> Assets()
        {
            using ModPackage package = ModPackage.Open(PackageFolder());
            return ReadAssets(package).ToDictionary(a => a.Id);
        }

        static IReadOnlyList<string> Nodes(string id) =>
            GltfInfo.ReadFile(Path.Combine(PackageFolder(), "assets", id, "model.glb")).NodeNames;

        [Test]
        public void EveryModelPassesTheChecksWithoutWarnings()
        {
            var problems = new List<string>();
            using (ModPackage package = ModPackage.Open(PackageFolder()))
            {
                Assert.That(package.Id, Is.EqualTo(Airports));
                Assert.That(package.Manifest.Kind & ModKind.Assets, Is.EqualTo(ModKind.Assets));
                foreach (AssetDefinition asset in ReadAssets(package))
                {
                    string path = $"{AssetDefinition.Folder}/{asset.Id}/{asset.Model}";
                    Assert.That(package.Exists(path), Is.True, $"{asset.Id}: {path} is missing");
                    GltfInfo model = GltfInfo.Read(package.ReadBytes(path));
                    problems.AddRange(AssetChecks.Run(asset, model).Where(c => c.Severity != CheckSeverity.Info).Select(c => $"{asset.Id}: {c}"));
                    Assert.That(asset.Name, Is.Not.EqualTo(asset.Id), $"{asset.Id} needs an en-GB name");
                    Assert.That(asset.Description, Is.Not.Empty, $"{asset.Id} needs a description");
                    Assert.That(CorePicturesTests.HasGlyph(asset.Icon), Is.True, $"{asset.Id}: the game has no pictogram '{asset.Icon}'");
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void TerminalsHangarAndPavementsFitTheAircraft()
        {
            Dictionary<string, AssetDefinition> a = Assets();
            foreach (string id in new[] { "terminal-small", "terminal-large", "hangar", "control-tower", "airport-fire-station", "jet-bridge", "windsock", "balloon-crew-hut", "airship-mast", "airship-hangar", "aircraft-stand", "taxiway-section", "runway-section", "runway-threshold" })
            {
                Assert.That(a.ContainsKey(id), Is.True, id);
            }

            Assert.That(a["terminal-large"].WidthMetres, Is.GreaterThanOrEqualTo(6 * 40.0), "six code C gates 40 m apart");
            Assert.That(a["aircraft-stand"].WidthMetres, Is.GreaterThan(35.8 + 7.0), "a narrow-body's 35.8 m span and its wingtip clearance");
            Assert.That(a["aircraft-stand"].DepthMetres, Is.GreaterThan(38.6 + 7.0), "and its 38.6 m length");
            Assert.That(a["hangar"].HeightMetres, Is.GreaterThan(11.8 + 4.0), "a narrow-body's tail clears the door with room to spare");
            Assert.That(a["runway-section"].DepthMetres, Is.GreaterThanOrEqualTo(45.0), "a 45 m runway");
            Assert.That(a["taxiway-section"].DepthMetres, Is.GreaterThanOrEqualTo(23.0), "a 23 m taxiway");
            Assert.That(a["control-tower"].HeightMetres, Is.InRange(30, 60));
            Assert.That(a["terminal-large"].Jobs, Is.GreaterThan(a["terminal-small"].Jobs));

            // The tourist airship (core.europe-vehicles/airship: 76.7 m long, 21.8 m wide, 17.5 m tall) fits its hangar,
            // and the mast's head is where AirTourView moors its nose (12 m up).
            Assert.That(a["airship-hangar"].DepthMetres, Is.InRange(80, 100));
            Assert.That(a["airship-hangar"].WidthMetres, Is.GreaterThan(21.8 + 4.0));
            Assert.That(a["airship-hangar"].HeightMetres, Is.InRange(17.5 + 3.0, 30));
            Assert.That(a["airship-mast"].HeightMetres, Is.InRange(12, 15));
            Assert.That(a["airship-mast"].Type, Is.EqualTo(BuildingType.Prop));

            // The balloon field's crew hut (#890): AirTourView lays an 8 x 5 m hut out.
            Assert.That(a["balloon-crew-hut"].WidthMetres, Is.InRange(7, 10));
            Assert.That(a["balloon-crew-hut"].DepthMetres, Is.InRange(5, 8));
            Assert.That(a["balloon-crew-hut"].HeightMetres, Is.InRange(3, 5));
            Assert.That(a["heliport"].WidthMetres, Is.EqualTo(40.0).Within(0.1), "the helicopter pad's 40 x 50 m site");
            Assert.That(a["heliport"].DepthMetres, Is.EqualTo(50.0).Within(0.1));
        }

        [Test]
        public void NavigationAidsTowerTiersFuelCargoAndPiersAreThere()
        {
            Dictionary<string, AssetDefinition> a = Assets();
            foreach (string id in new[]
            {
                "ils-localiser", "ils-glide-path", "papi", "approach-lights", "vor-beacon", "surveillance-radar", "ground-radar",
                "met-station", "rvr-sensor", "adsb-mlat-mast", "windsock-mast", "afis-hut", "control-tower-small", "remote-tower-mast",
                "airport-fire-station-small", "fuel-tank", "fuel-farm", "hydrant-pit", "bowser-bay", "cargo-shed", "cargo-shed-manual", "cargo-shed-automated", "terminal-pier",
                "terminal-pier-wide", "gse-chocks-cones", "gse-tail-stand",
            })
            {
                Assert.That(a.ContainsKey(id), Is.True, id);
            }

            // The tower tiers climb: a hut with a lookout, a regional tower, the large tower.
            Assert.That(a["afis-hut"].HeightMetres, Is.LessThan(a["control-tower-small"].HeightMetres));
            Assert.That(a["control-tower-small"].HeightMetres, Is.LessThan(a["control-tower"].HeightMetres));
            Assert.That(a["remote-tower-mast"].HeightMetres, Is.InRange(15, 30));

            // Piers: gates 40 m apart for code C (two on each side), 80 m for code E, which takes a 65 m span.
            Assert.That(a["terminal-pier"].WidthMetres, Is.GreaterThanOrEqualTo(2 * 40.0));
            Assert.That(a["terminal-pier-wide"].WidthMetres, Is.GreaterThanOrEqualTo(2 * 80.0));
            Assert.That(a["terminal-pier-wide"].WidthMetres, Is.GreaterThan(a["terminal-pier"].WidthMetres));

            // Fuel: a fuel farm is bigger than one bunded tank; a hydrant pit is flush with the apron.
            Assert.That(a["fuel-farm"].WidthMetres, Is.GreaterThan(a["fuel-tank"].WidthMetres));
            Assert.That(a["hydrant-pit"].HeightMetres, Is.LessThan(1.5));
            Assert.That(a["cargo-shed"].WidthMetres, Is.GreaterThanOrEqualTo(80));

            // The aids beside a runway are low (frangible) except the masts and radars that stand clear of it.
            Assert.That(a["ils-localiser"].HeightMetres, Is.LessThan(3.0));
            Assert.That(a["papi"].HeightMetres, Is.LessThan(3.0));
            Assert.That(a["approach-lights"].HeightMetres, Is.LessThan(3.0));
            Assert.That(a["approach-lights"].WidthMetres, Is.EqualTo(60.0).Within(0.1), "joins end to end like the runway pieces");
            Assert.That(a["gse-tail-stand"].HeightMetres, Is.EqualTo(3.0).Within(0.1));
        }

        [Test]
        public void TheHeliportPartsAreTheSizesTheGameScales()
        {
            Dictionary<string, AssetDefinition> a = Assets();
            foreach (string id in new[] { Core.Air.HeliportPieces.Pad, Core.Air.HeliportPieces.Vertipad, Core.Air.HeliportPieces.Stand, Core.Air.HeliportPieces.Charger,
                Core.Air.HeliportPieces.FireStation, Core.Air.HeliportPieces.FirePost, Core.Air.HeliportPieces.Deck, Core.Air.HeliportPieces.Column, Core.Air.HeliportPieces.Core })
            {
                Assert.That(a.ContainsKey(id.Substring(Airports.Length + 1)), Is.True, id);
            }

            foreach (string id in new[] { "heli-pad", "vertipad" })
            {
                Assert.That(a[id].WidthMetres, Is.EqualTo(Core.Air.HeliportDesign.Size(13.0).Site).Within(0.01), id);
                Assert.That(a[id].DepthMetres, Is.EqualTo(a[id].WidthMetres).Within(0.01), id);
                Assert.That(a[id].HeightMetres, Is.LessThan(0.25), "nothing on a pad stands above 25 cm (Annex 14)");
            }

            Assert.That(a["heli-stand"].WidthMetres, Is.EqualTo(13.0 * 1.2).Within(0.1));
            Assert.That(a["heli-charger"].WidthMetres, Is.EqualTo(2.0).Within(0.05));
            Assert.That(a["heli-fire-station"].WidthMetres, Is.EqualTo(14.0).Within(0.05));
            Assert.That(a["heli-fire-station"].DepthMetres, Is.EqualTo(10.0).Within(0.05));
            Assert.That(a["heli-deck"].HeightMetres, Is.EqualTo(Core.Air.HeliportPieces.DeckM).Within(0.01));
            Assert.That(a["heli-column"].HeightMetres, Is.EqualTo(Core.Air.HeliportPieces.ColumnM).Within(0.01));
            Assert.That(a["heli-core"].HeightMetres, Is.EqualTo(Core.Air.HeliportPieces.CoreM).Within(0.01));

            var gbas = new Core.Air.AirportPart { Kind = Core.Air.AirportPartKind.Gbas };
            Assert.That(Core.Air.AtcParts.DefaultAsset(gbas), Is.EqualTo(Airports + "/gbas-station"));
            Assert.That(a["gbas-station"].WidthMetres, Is.EqualTo(Core.Air.AtcParts.Size(gbas).x).Within(0.2));
            Assert.That(a["gbas-station"].HeightMetres, Is.LessThanOrEqualTo(Core.Air.AtcParts.HeightOf(gbas)));
        }

        [Test]
        public void RadarsAndTheWindsockMastMove()
        {
            Assert.That(Nodes("surveillance-radar"), Does.Contain("antenna"));
            Assert.That(Nodes("ground-radar"), Does.Contain("antenna"));
            Assert.That(Nodes("windsock-mast"), Does.Contain("vane"));
        }

        [Test]
        public void TheHangarJetBridgeAndWindsockMove()
        {
            Assert.That(Nodes("hangar").Count(n => n == "door-x"), Is.EqualTo(2), "two leaves slide left");
            Assert.That(Nodes("hangar").Count(n => n == "door+x"), Is.EqualTo(2), "and two right");
            Assert.That(Nodes("jet-bridge"), Does.Contain("slew"));
            Assert.That(Nodes("windsock"), Does.Contain("vane"));
        }

        [Test]
        public void ThePackageGoesIntoAnOsmodThatReadsBack()
        {
            string temp = Path.Combine(Path.GetTempPath(), "osmod-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                string output = Path.Combine(temp, $"{Airports}-1.0.0.osmod");
                ModPackage.Pack(PackageFolder(), output);
                using ModPackage packed = ModPackage.Open(output);
                Assert.That(packed.Id, Is.EqualTo(Airports));
                Assert.That(ReadAssets(packed).Count, Is.EqualTo(51), "the heliport and vertiport parts and the GBAS station of #1443, the passenger heliport (#425), the balloon crew hut (#890) and the navigation aids, tower tiers, fuel parts, cargo shed and piers of #1425, and the two other sheds of #1421 among them");
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        }
    }
}
