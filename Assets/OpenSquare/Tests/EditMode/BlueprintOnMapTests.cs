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
    /// A located blueprint on a real map (#1623, the first trial of format 3: the Vasco da Gama bridge as one
    /// blueprint; docs/design/BLUEPRINTS.md sections 3, 4.1, 4.3, 7.1 and 11): where its units stand, what it stands
    /// in for, what the map's edge does to it, and that its deck ends meet. The shipped file is checked against the
    /// eight assets it lists. Pure: runs in .NET too.
    /// </summary>
    public class BlueprintOnMapTests
    {
        const string Pack = "core.landmarks-portugal";
        const string Key = Pack + "/blueprints/ponte-vasco-da-gama";

        // A map 60 km across centred on the bridge holds all of it.
        const double Lat = 38.76, Lon = -9.05, Wide = 60_000;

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

            Assert.Fail($"{id} not found; run python Tools/assets/landmarks_portugal.py");
            return null;
        }

        /// <summary>The shipped package's assets and blueprints, as the game loads them.</summary>
        static (AssetCatalog Assets, BlueprintCatalog Blueprints) Shipped()
        {
            using ModPackage package = ModPackage.Open(PackageFolder(Pack));
            var errors = new List<string>();
            AssetCatalog assets = AssetCatalog.Build(new[] { package }, errors);
            BlueprintCatalog blueprints = BlueprintCatalog.Load(new[] { package }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return (assets, blueprints);
        }

        static Blueprint Parse(string json)
        {
            var problems = new List<string>();
            Blueprint b = Blueprint.Parse(json, problems, fromPackage: true);
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            Assert.That(b, Is.Not.Null);
            return b;
        }

        // ---------- The shipped bridge ----------

        [Test]
        public void TheBridgeShipsAsOneBlueprintOfItsEightPieces()
        {
            (AssetCatalog assets, BlueprintCatalog blueprints) = Shipped();
            BlueprintEntry entry = blueprints.Find(Key);
            Assert.That(entry, Is.Not.Null, "the package lists its blueprints folder in its manifest");
            Assert.That(entry.PackageVersion, Is.EqualTo("1.0.0"));
            Blueprint b = entry.Blueprint;
            Assert.That(b.Format, Is.EqualTo(3));
            Assert.That(b.Name, Is.EqualTo("Vasco da Gama Bridge"));
            Assert.That(b.Landmark.RealName, Is.EqualTo("Ponte Vasco da Gama"));
            Assert.That(b.Landmark.Unique, Is.True);
            Assert.That(b.StandsOnRealMaps, Is.True);
            Assert.That(b.Datum, Is.EqualTo(BlueprintDatum.Sea));
            Assert.That(b.OffMap, Is.EqualTo(BlueprintOffMap.Clip), "on a map that holds part of the bridge, that part stands, as its pieces did");
            Assert.That(b.Units.Select(u => u.Id), Is.EqualTo(new[] { "north", "expo", "main", "central-1", "central-2", "central-3", "south-1", "south-2" }));

            // Every unit is one of the package's assets, at that asset's own real place and heading, by the sea as it is.
            var pieces = assets.Located.Where(a => a.Definition.Id.StartsWith("ponte-vasco-da-gama-", StringComparison.Ordinal)).ToList();
            Assert.That(pieces.Count, Is.EqualTo(8));
            Assert.That(b.Units.Select(u => u.Asset), Is.EquivalentTo(pieces.Select(a => a.FullId)), "all eight, each once");
            foreach (Blueprint.Unit u in b.Units)
            {
                CatalogAsset asset = assets.Find(u.Asset);
                AssetLocation at = b.LocationOf(u);
                Assert.That(at.Latitude, Is.EqualTo(asset.Definition.Location.Latitude), u.Id);
                Assert.That(at.Longitude, Is.EqualTo(asset.Definition.Location.Longitude), u.Id);
                Assert.That(at.HeadingDegrees, Is.EqualTo(asset.Definition.Location.HeadingDegrees), u.Id);
                Assert.That(u.Y, Is.EqualTo(0f), u.Id);
                Assert.That(asset.Definition.Structure.SeaDatum, Is.True, u.Id);
            }

            // The landmark's own location is the main bridge's.
            AssetLocation main = assets.Find(Pack + "/ponte-vasco-da-gama-ponte-principal").Definition.Location;
            Assert.That(b.Landmark.Latitude, Is.EqualTo(main.Latitude));
            Assert.That(b.Landmark.Longitude, Is.EqualTo(main.Longitude));
            Assert.That(b.Landmark.Osm, Is.EqualTo(main.Osm));
        }

        [TestCase(38.7600, -9.0500)]
        [TestCase(38.7000, -9.1550)]
        [TestCase(38.9400, -9.0500)]
        [TestCase(38.7600, -8.8200)]
        public void EachUnitStandsExactlyWhereItsAssetStoodByItself(double latitude, double longitude)
        {
            (AssetCatalog assets, BlueprintCatalog blueprints) = Shipped();
            Blueprint b = blueprints.Find(Key).Blueprint;
            List<UnitPlace> units = b.UnitsOnMap(assets, latitude, longitude, Wide, Wide, out BlueprintRefusal refusal, out _);
            Assert.That(refusal, Is.EqualTo(BlueprintRefusal.None));
            Assert.That(units.Count, Is.EqualTo(8));
            var alone = assets.LocatedOn(latitude, longitude, Wide, Wide);
            foreach (UnitPlace u in units)
            {
                (CatalogAsset asset, double x, double z, double heading) = alone.Single(a => a.Asset.Key == u.Asset.Key);
                Assert.That(u.X, Is.EqualTo(x), u.Id);
                Assert.That(u.Z, Is.EqualTo(z), u.Id);
                Assert.That(u.Heading, Is.EqualTo(heading), u.Id);
                float yaw = PlacementSnap.Yaw((float)heading);
                Assert.That(u.Location.MapFrame(latitude, longitude, yaw), Is.EqualTo(asset.Definition.Location.MapFrame(latitude, longitude, yaw)), u.Id);
            }
        }

        [Test]
        public void TheDeckEndsOfNeighbouringUnitsMeetWithinTenCentimetres()
        {
            (AssetCatalog assets, BlueprintCatalog blueprints) = Shipped();
            Blueprint b = blueprints.Find(Key).Blueprint;
            Assert.That(b.DeckEndProblems(assets), Is.Empty);

            // A piece half a metre out of line is found, at both of its ends.
            Blueprint.Unit moved = b.Units[4];
            moved.Latitude += 0.5 / AssetLocation.MetresPerDegree;
            b.Units[4] = moved;
            List<string> problems = b.DeckEndProblems(assets);
            Assert.That(problems.Count, Is.EqualTo(2), string.Join("\n", problems));
            Assert.That(problems[0], Does.Contain("central-2"));
        }

        [Test]
        public void EveryShippedLocatedBlueprintsDecksMeet()
        {
            // The check of section 11 over whatever the package ships, so the next landmark in pieces is covered too.
            (AssetCatalog assets, BlueprintCatalog blueprints) = Shipped();
            foreach (BlueprintEntry e in blueprints.Entries.Where(e => e.Blueprint.StandsOnRealMaps))
            {
                Assert.That(e.Blueprint.DeckEndProblems(assets), Is.Empty, e.Key);
                Assert.That(e.Blueprint.UnitsOnMap(assets, e.Blueprint.Landmark.Latitude.Value, e.Blueprint.Landmark.Longitude.Value, 200_000, 200_000, out _, out string about),
                    Is.Not.Null, $"{e.Key}: {about}");
            }
        }

        [Test]
        public void OnARealMapItIsPlacedAsOneAndItsPiecesAreNotPlacedAgain()
        {
            (AssetCatalog assets, BlueprintCatalog blueprints) = Shipped();
            var stoodIn = new HashSet<uint>();
            var said = new List<string>();
            List<LocatedBlueprints.Standing> standing = LocatedBlueprints.On(blueprints, assets, Lat, Lon, Wide, Wide, stoodIn, said);
            Assert.That(said, Is.Empty);
            Assert.That(standing.Single(s => s.Entry.Key == Key).Units.Count, Is.EqualTo(8));

            // The tower beside it is no part of the bridge: it stands by its own blueprint (#1656), and nothing is left for the map to place by itself.
            var alone = assets.LocatedOn(Lat, Lon, Wide, Wide).Where(a => !stoodIn.Contains(a.Asset.Key)).Select(a => a.Asset.Definition.Id).ToList();
            Assert.That(alone, Is.Empty);
            Assert.That(standing.Select(s => s.Entry.Key), Does.Contain(Pack + "/blueprints/torre-vasco-da-gama"));
            List<uint> units = standing.SelectMany(s => s.Units).Select(u => u.Asset.Key).ToList();
            Assert.That(units, Is.Unique, "each located asset stands once");

            // What does not stand belongs to an earlier or later stage of something that does (#1682), as the bridge of 1966.
            var left = assets.LocatedOn(Lat, Lon, Wide, Wide).Where(a => !units.Contains(a.Asset.Key)).Select(a => a.Asset.FullId).ToList();
            Assert.That(left, Is.SubsetOf(standing.SelectMany(s => s.Entry.Blueprint.Landmark.StandsInFor)
                .Select(blueprints.Find).Where(e => e != null).SelectMany(e => e.Blueprint.Units).Select(u => u.Asset)));
        }

        [Test]
        public void FarFromItsPlaceNothingStandsAndNothingIsSaid()
        {
            (AssetCatalog assets, BlueprintCatalog blueprints) = Shipped();
            var said = new List<string>();
            // Porto, 270 km north.
            Assert.That(LocatedBlueprints.On(blueprints, assets, 41.15, -8.61, 20_000, 20_000, new HashSet<uint>(), said).Select(s => s.Entry.Key), Has.None.EqualTo(Key));
            Assert.That(said, Is.Empty, "a landmark that is simply elsewhere is no problem");
            Assert.That(blueprints.Find(Key).Blueprint.UnitsOnMap(assets, 41.15, -8.61, 20_000, 20_000, out BlueprintRefusal refusal, out _), Is.Null);
            Assert.That(refusal, Is.EqualTo(BlueprintRefusal.NotOnThisMap));
        }

        [Test]
        public void AtTheEdgeOfTheMapClipKeepsWhatIsOnItAndRefuseKeepsNothing()
        {
            (AssetCatalog assets, BlueprintCatalog blueprints) = Shipped();
            Blueprint b = blueprints.Find(Key).Blueprint;
            AssetLocation main = assets.Find(Pack + "/ponte-vasco-da-gama-ponte-principal").Definition.Location;

            // A map 2 km across centred on the main bridge: the main bridge and its neighbours' decks, not the south.
            List<UnitPlace> units = b.UnitsOnMap(assets, main.Latitude, main.Longitude, 2000, 2000, out BlueprintRefusal refusal, out _);
            Assert.That(refusal, Is.EqualTo(BlueprintRefusal.None));
            Assert.That(units.Select(u => u.Id), Does.Contain("main"));
            Assert.That(units.Select(u => u.Id), Has.None.EqualTo("south-2"));
            Assert.That(units.Count, Is.LessThan(8));
            // The same pieces the map placed one by one before.
            var alone = assets.LocatedOn(main.Latitude, main.Longitude, 2000, 2000).Where(a => a.Asset.Definition.Id.StartsWith("ponte-vasco-da-gama-", StringComparison.Ordinal));
            Assert.That(units.Select(u => u.Asset.FullId), Is.EquivalentTo(alone.Select(a => a.Asset.FullId)));

            // A file that asks for all or nothing stands on no map that cuts it.
            b.OffMap = BlueprintOffMap.Refuse;
            Assert.That(b.UnitsOnMap(assets, main.Latitude, main.Longitude, 2000, 2000, out refusal, out string about), Is.Null);
            Assert.That(refusal, Is.EqualTo(BlueprintRefusal.PartOffMap));
            Assert.That(about, Is.Not.Empty);
            Assert.That(b.UnitsOnMap(assets, Lat, Lon, Wide, Wide, out refusal, out _), Is.Not.Null, "whole on a map that holds it all");

            // And it still stands in for its pieces there: the map does not get a bridge with holes in its place.
            var one = new BlueprintCatalog();
            one.Put(BlueprintCatalog.Entry(Pack, "blueprints/ponte-vasco-da-gama.json", b, null));
            var stoodIn = new HashSet<uint>();
            var said = new List<string>();
            Assert.That(LocatedBlueprints.On(one, assets, main.Latitude, main.Longitude, 2000, 2000, stoodIn, said), Is.Empty);
            Assert.That(stoodIn.Count, Is.EqualTo(8));
            Assert.That(said.Count, Is.EqualTo(1), "said, since the landmark is here and was left out");
            Assert.That(said[0], Does.Contain("off the map"));
        }

        // ---------- The rules, on a small package of its own ----------

        const string Manifest = "id = \"test.spans\"\nname = \"Spans\"\nversion = \"2.1.0\"\n";

        static string Span(string id, double lat, double lon, double heading, bool unique = true, string type = "landmark") =>
            FormattableString.Invariant($@"id = ""{id}""
name = ""{id}""
type = ""{type}""
model = ""model.glb""
width_m = 20.0
depth_m = 200.0
height_m = 30.0
{(type == "landmark" ? "\n[landmark]\n" + (unique ? "unique = true\n" : string.Empty) + "real_name = \"Span\"\n" : string.Empty)}
[location]
latitude = {lat}
longitude = {lon}
heading_deg = {heading}

[deck-road]
network = ""road""
preset = ""core.motorway""
lanes = [2, 2]
line = [[0.0, 20.0, -100.0], [0.0, 20.0, 100.0]]
");

        // Two spans in line, north to south, 200 m each, meeting at latitude 40.
        static readonly double HalfSpan = 100.0 / AssetLocation.MetresPerDegree;

        static AssetCatalog Spans(out ModPackage package, bool withCar = false)
        {
            var files = new Dictionary<string, string>
            {
                ["assets/a/asset.toml"] = Span("a", 40.0 + HalfSpan, -8.0, 0),
                ["assets/b/asset.toml"] = Span("b", 40.0 - HalfSpan, -8.0, 0),
                ["assets/a/model.glb"] = "glb",
                ["assets/b/model.glb"] = "glb",
            };
            if (withCar)
            {
                files["assets/car/asset.toml"] = "id = \"car\"\ntype = \"vehicle\"\nmodel = \"model.glb\"\n[vehicle]\nmode = \"road\"\nmax_speed_kmh = 150\n";
                files["assets/car/model.glb"] = "glb";
            }

            package = ModPackage.FromMemory(Manifest, files);
            var errors = new List<string>();
            AssetCatalog c = AssetCatalog.Build(new[] { package }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return c;
        }

        static string Whole(string units, string landmark = "", string head = "") => @"{
  ""format"": 3, ""requires"": [""landmark"", ""units""], ""name"": ""Two spans"", " + head + @"
  ""landmark"": {""real_name"": ""Two Spans"", ""unique"": true, ""location"": {""latitude"": 40.0, ""longitude"": -8.0}" + landmark + @"},
  ""units"": [" + units + @"]
}";

        const string UnitA = @"{""id"": ""north"", ""asset"": ""test.spans/a"", ""x"": 0, ""z"": 100, ""yaw"": 0}";
        const string UnitB = @"{""id"": ""south"", ""asset"": ""test.spans/b"", ""x"": 0, ""z"": -100, ""yaw"": 0}";

        [Test]
        public void UnitsGivenInMetresGoThroughGeographyToTheirPlaces()
        {
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                Blueprint b = Parse(Whole(UnitA + ", " + UnitB));
                // On a map centred 3 km east and 2 km south of the landmark.
                double lat = 40.0 + 2000 / AssetLocation.MetresPerDegree, lon = -8.0 - 3000 / (AssetLocation.MetresPerDegree * Math.Cos(40.0 * Math.PI / 180.0));
                List<UnitPlace> units = b.UnitsOnMap(assets, lat, lon, 20_000, 20_000, out BlueprintRefusal refusal, out _);
                Assert.That(refusal, Is.EqualTo(BlueprintRefusal.None));
                Assert.That(units.Select(u => u.Id), Is.EqualTo(new[] { "north", "south" }));
                var alone = assets.LocatedOn(lat, lon, 20_000, 20_000);
                foreach (UnitPlace u in units)
                {
                    (CatalogAsset _, double x, double z, double heading) = alone.Single(a => a.Asset.Key == u.Asset.Key);
                    Assert.That(u.X, Is.EqualTo(x).Within(0.01), u.Id);
                    Assert.That(u.Z, Is.EqualTo(z).Within(0.01), u.Id);
                    Assert.That(u.Heading, Is.EqualTo(heading).Within(0.001), u.Id);
                }

                Assert.That(b.DeckEndProblems(assets), Is.Empty);
            }
        }

        [Test]
        public void TheWholeIsRefusedForOneUnitThatCannotStand()
        {
            AssetCatalog assets = Spans(out ModPackage package, withCar: true);
            using (package)
            {
                BlueprintRefusal refusal;
                string about;

                Blueprint missing = Parse(Whole(UnitA + @", {""id"": ""gone"", ""asset"": ""test.other/c"", ""x"": 0, ""z"": -100, ""yaw"": 0}"));
                Assert.That(missing.UnitsOnMap(assets, 40, -8, 5000, 5000, out refusal, out about), Is.Null);
                Assert.That(refusal, Is.EqualTo(BlueprintRefusal.MissingAsset));
                Assert.That(about, Is.EqualTo("test.other/c"));

                Blueprint car = Parse(Whole(UnitA + @", {""id"": ""car"", ""asset"": ""test.spans/car"", ""x"": 0, ""z"": -100, ""yaw"": 0}"));
                Assert.That(car.UnitsOnMap(assets, 40, -8, 5000, 5000, out refusal, out _), Is.Null);
                Assert.That(refusal, Is.EqualTo(BlueprintRefusal.NotPlaceable));

                Blueprint twice = Parse(Whole(UnitA + @", {""id"": ""again"", ""asset"": ""test.spans/a"", ""x"": 0, ""z"": -100, ""yaw"": 0}"));
                Assert.That(twice.UnitsOnMap(assets, 40, -8, 5000, 5000, out refusal, out _), Is.Null);
                Assert.That(refusal, Is.EqualTo(BlueprintRefusal.SameUnitTwice));

                Blueprint raised = Parse(Whole(UnitA + @", {""id"": ""south"", ""asset"": ""test.spans/b"", ""x"": 0, ""z"": -100, ""yaw"": 0, ""y"": 3}"));
                Assert.That(raised.UnitsOnMap(assets, 40, -8, 5000, 5000, out refusal, out about), Is.Null);
                Assert.That(refusal, Is.EqualTo(BlueprintRefusal.UnitHeight), "placed assets keep no height of their own yet");
                Assert.That(about, Is.EqualTo("south"));

                Blueprint fine = Parse(Whole(UnitA + ", " + UnitB));
                Assert.That(fine.UnitsOnMap(assets, double.NaN, double.NaN, 5000, 5000, out refusal, out _), Is.Null);
                Assert.That(refusal, Is.EqualTo(BlueprintRefusal.NotGeographic));
                Assert.That(fine.UnitsOnMap(assets, 40, -8, 5000, 5000, out refusal, out _).Count, Is.EqualTo(2));

                // Every refusal has words for the log.
                foreach (BlueprintRefusal r in Enum.GetValues(typeof(BlueprintRefusal)))
                {
                    if (r != BlueprintRefusal.None) Assert.That(LocatedBlueprints.Text(r, "x"), Is.Not.Empty, r.ToString());
                }
            }
        }

        [Test]
        public void DecksThatDoNotMeetAreSaid()
        {
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                // The south span 30 cm too far south: a gap at the join.
                Blueprint gap = Parse(Whole(UnitA + @", {""id"": ""south"", ""asset"": ""test.spans/b"", ""x"": 0, ""z"": -100.3, ""yaw"": 0}"));
                List<string> problems = gap.DeckEndProblems(assets);
                Assert.That(problems.Count, Is.EqualTo(1), string.Join("\n", problems));
                Assert.That(problems[0], Does.Contain("north").And.Contain("south").And.Contain("0.30"));

                // Far ends that are not meant to meet are no problem: the two outer ends are 400 m apart.
                Assert.That(Parse(Whole(UnitA + ", " + UnitB)).DeckEndProblems(assets), Is.Empty);
            }
        }

        [Test]
        public void TwoBlueprintsForOnePlaceTheFirstIsPlaced()
        {
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                var catalog = new BlueprintCatalog();
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/a-first.json", Parse(Whole(UnitA + ", " + UnitB)), null));
                Blueprint second = Parse(Whole(UnitA + ", " + UnitB));
                second.Name = "Two spans again";
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/b-second.json", second, null));

                var stoodIn = new HashSet<uint>();
                var said = new List<string>();
                List<LocatedBlueprints.Standing> standing = LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, stoodIn, said);
                Assert.That(standing.Select(s => s.Entry.Key), Is.EqualTo(new[] { "test.spans/blueprints/a-first" }));
                Assert.That(said.Count, Is.EqualTo(1));
                Assert.That(said[0], Does.StartWith("test.spans/blueprints/b-second: not placed"));
                Assert.That(stoodIn, Is.EquivalentTo(new[] { AssetCatalog.KeyOf("test.spans/a"), AssetCatalog.KeyOf("test.spans/b") }));
            }
        }

        [Test]
        public void ABlueprintStandsInForAnotherByName()
        {
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                var catalog = new BlueprintCatalog();
                // One span each, so neither takes the other's unit; the rebuild names the original.
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/original.json", Parse(Whole(UnitA)), null));
                Blueprint rebuild = Parse(Whole(UnitB, @", ""stands_in_for"": [""test.spans/blueprints/original""]"));
                rebuild.Name = "A rebuild";
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/rebuild.json", rebuild, null));

                var said = new List<string>();
                List<LocatedBlueprints.Standing> standing = LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, new HashSet<uint>(), said);
                Assert.That(standing.Select(s => s.Entry.Key), Is.EqualTo(new[] { "test.spans/blueprints/rebuild" }));
                Assert.That(said, Is.Empty);

                // The dock follows (#1665): the rebuild has the one tile, the original none, and the original's unit leads to the rebuild.
                Assert.That(LocatedBlueprints.GivingWay(catalog, assets), Is.EquivalentTo(new Dictionary<string, string> { ["test.spans/blueprints/original"] = "test.spans/blueprints/rebuild" }));
                var wholes = new LandmarkBlueprints(catalog, assets);
                Assert.That(wholes.Entries.Select(e => e.Key), Is.EqualTo(new[] { "test.spans/blueprints/rebuild" }));
                Assert.That(wholes.GivesWay("test.spans/blueprints/original", out BlueprintEntry to), Is.True);
                Assert.That(to.Key, Is.EqualTo("test.spans/blueprints/rebuild"));
                Assert.That(wholes.GivesWay("test.spans/blueprints/rebuild", out _), Is.False);
                Assert.That(wholes.Of("test.spans/a").Key, Is.EqualTo("test.spans/blueprints/rebuild"), "the original's piece is not offered by itself");
                Assert.That(wholes.Of("test.spans/b").Key, Is.EqualTo("test.spans/blueprints/rebuild"));
                Assert.That(wholes.GaveWayTo(to), Is.EqualTo(new[] { "test.spans/blueprints/original" }));
            }
        }

        [Test]
        public void ADatedStandInTakesTheOthersPlaceOnlyFromItsDate()
        {
            // #1677: a package's own bridge with a railway, dated 2030, names the shipped bridge of 1998.
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                const string Original = "test.spans/blueprints/original", Rebuild = "test.spans/blueprints/rebuild";
                var catalog = new BlueprintCatalog();
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/original.json", Parse(Whole(UnitA, @", ""since"": ""1998-03""")), null));
                Blueprint rebuild = Parse(Whole(UnitB, @", ""since"": ""2030"", ""stands_in_for"": [""test.spans/blueprints/original""]"));
                rebuild.Name = "A rebuild";
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/rebuild.json", rebuild, null));
                uint a = AssetCatalog.KeyOf("test.spans/a"), b = AssetCatalog.KeyOf("test.spans/b");

                // A new game of 2010 has the original; the rebuild's piece does not stand by itself.
                var stoodIn = new HashSet<uint>();
                var said = new List<string>();
                List<LocatedBlueprints.Standing> standing = LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, stoodIn, said, new AssetDate(2010, 6, 1));
                Assert.That(standing.Select(s => s.Entry.Key), Is.EqualTo(new[] { Original }));
                Assert.That(stoodIn, Is.EquivalentTo(new[] { a, b }));
                Assert.That(said, Is.Empty);
                Assert.That(LocatedBlueprints.GivingWay(catalog, assets, new AssetDate(2029, 12, 31)), Is.Empty);

                // A new game of 2030 has the rebuild, and none of the original's pieces.
                stoodIn.Clear();
                standing = LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, stoodIn, said, new AssetDate(2030, 1, 1));
                Assert.That(standing.Select(s => s.Entry.Key), Is.EqualTo(new[] { Rebuild }));
                Assert.That(stoodIn, Is.EquivalentTo(new[] { a, b }));
                Assert.That(said, Is.Empty);
                Assert.That(LocatedBlueprints.GivingWay(catalog, assets, new AssetDate(2030, 1, 1)), Is.EquivalentTo(new Dictionary<string, string> { [Original] = Rebuild }));

                // Before either was built nothing stands, and no piece by itself.
                stoodIn.Clear();
                Assert.That(LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, stoodIn, said, new AssetDate(1990, 1, 1)), Is.Empty);
                Assert.That(stoodIn, Is.EquivalentTo(new[] { a, b }));

                // The dock follows the day: the original has its tile until 2030, the rebuild from then on.
                var before = new LandmarkBlueprints(catalog, assets, new AssetDate(2010, 6, 1));
                Assert.That(before.Entries.Select(e => e.Key), Is.EquivalentTo(new[] { Original, Rebuild }), "the dock leaves out by date the one not built yet");
                Assert.That(before.GivesWay(Original, out _), Is.False);
                Assert.That(before.Of("test.spans/a").Key, Is.EqualTo(Original));
                Assert.That(before.GaveWayTo(catalog.Find(Rebuild)), Is.Empty);

                var after = new LandmarkBlueprints(catalog, assets, new AssetDate(2030, 1, 1));
                Assert.That(after.Entries.Select(e => e.Key), Is.EqualTo(new[] { Rebuild }));
                Assert.That(after.GivesWay(Original, out BlueprintEntry to), Is.True);
                Assert.That(to.Key, Is.EqualTo(Rebuild));
                Assert.That(after.Of("test.spans/a").Key, Is.EqualTo(Rebuild), "the original's piece leads to the rebuild");
                Assert.That(after.GaveWayTo(to), Is.EqualTo(new[] { Original }));
                Assert.That(after.Holds(catalog.Find(Original)), Is.True, "replaced, it is still no blueprint to put down by hand");
                Assert.That(after.Holds(to), Is.True);
            }
        }

        [Test]
        public void TwoThatShareAPieceTheOneThatStandsOnTheDayHasIt()
        {
            // The package's version reuses the shipped piece and adds its own; listed first, it still waits for its date.
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                var catalog = new BlueprintCatalog();
                Blueprint later = Parse(Whole(UnitA + ", " + UnitB, @", ""since"": ""2030"""));
                later.Name = "A later version"; // first in the catalogue's order, which goes by name
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/a-later.json", later, null));
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/b-first.json", Parse(Whole(UnitA, @", ""since"": ""1998""")), null));

                var day = new AssetDate(2010, 1, 1);
                Assert.That(LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, null, null, day).Select(s => s.Entry.Key), Is.EqualTo(new[] { "test.spans/blueprints/b-first" }));
                Assert.That(new LandmarkBlueprints(catalog, assets, day).Of("test.spans/a").Key, Is.EqualTo("test.spans/blueprints/b-first"));

                day = new AssetDate(2031, 1, 1);
                Assert.That(LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, null, null, day).Select(s => s.Entry.Key), Is.EqualTo(new[] { "test.spans/blueprints/a-later" }));
                var wholes = new LandmarkBlueprints(catalog, assets, day);
                Assert.That(wholes.Of("test.spans/a").Key, Is.EqualTo("test.spans/blueprints/a-later"));
                Assert.That(wholes.GaveWayTo(catalog.Find("test.spans/blueprints/a-later")), Is.EqualTo(new[] { "test.spans/blueprints/b-first" }));
            }
        }

        [Test]
        public void OneThatNamesAnotherHasItsPlaceWhateverTheOrderAndItsPieces()
        {
            // The package's version reuses both shipped pieces and names the shipped blueprint, which is listed first.
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                const string Original = "test.spans/blueprints/a-original", Railway = "test.spans/blueprints/b-railway";
                var catalog = new BlueprintCatalog();
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/a-original.json", Parse(Whole(UnitA + ", " + UnitB)), null));
                Blueprint railway = Parse(Whole(UnitA + ", " + UnitB, @", ""stands_in_for"": [""" + Original + @"""]"));
                railway.Name = "Two spans with a railway";
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/b-railway.json", railway, null));

                var said = new List<string>();
                Assert.That(LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, null, said).Select(s => s.Entry.Key), Is.EqualTo(new[] { Railway }));
                Assert.That(said, Is.Empty);
                Assert.That(LocatedBlueprints.GivingWay(catalog, assets), Is.EquivalentTo(new Dictionary<string, string> { [Original] = Railway }));

                // Two that name each other: the first gives way, the second stands.
                var each = new BlueprintCatalog();
                each.Put(BlueprintCatalog.Entry("test.spans", "blueprints/a-original.json", Parse(Whole(UnitA, @", ""stands_in_for"": [""" + Railway + @"""]")), null));
                each.Put(BlueprintCatalog.Entry("test.spans", "blueprints/b-railway.json", Parse(Whole(UnitB, @", ""stands_in_for"": [""" + Original + @"""]")), null));
                Assert.That(LocatedBlueprints.GivingWay(each, assets), Is.EquivalentTo(new Dictionary<string, string> { [Original] = Railway }));
                Assert.That(LocatedBlueprints.On(each, assets, 40, -8, 5000, 5000, null, null).Select(s => s.Entry.Key), Is.EqualTo(new[] { Railway }));
            }
        }

        [Test]
        public void ALandmarkHoldsItsUpgradePrice()
        {
            // #1677: what turning the standing landmark into this one costs, beside what building it new costs.
            Blueprint b = Parse(Whole(UnitA, @", ""since"": ""2030"", ""build_price_eur"": 2400000000, ""rebuild_price_eur"": 2400000000, ""upgrade_price_eur"": 650000000.25, ""stands_in_for"": [""test.spans/blueprints/original""]"));
            Assert.That(b.Landmark.UpgradePriceEur, Is.EqualTo(650_000_000.25d));
            Assert.That(b.LandmarkGaps(), Is.Empty);
            Blueprint again = Parse(b.ToJson());
            Assert.That(again.Landmark.UpgradePriceEur, Is.EqualTo(650_000_000.25d));
            Assert.That(again.ToJson(), Is.EqualTo(b.ToJson()));

            // It is asked of no file: without it the upgrade costs the build price.
            Assert.That(Parse(Whole(UnitA, @", ""since"": ""1998"", ""build_price_eur"": 1, ""rebuild_price_eur"": 1")).Landmark.UpgradePriceEur, Is.Null);

            var problems = new List<string>();
            Blueprint bad = Blueprint.Parse(Whole(UnitA, @", ""upgrade_price_eur"": -1"), problems, fromPackage: true);
            Assert.That(bad.Landmark.UpgradePriceEur, Is.Null);
            Assert.That(problems.Count, Is.EqualTo(1), string.Join("\n", problems));
            Assert.That(problems[0], Does.Contain("upgrade_price_eur"));

            // A landmark stands from the day it was built until the day it was destroyed.
            var towers = new LandmarkInfo { Since = new AssetDate(1973, 4), Until = new AssetDate(2001, 9) };
            Assert.That(towers.StandsOn(new AssetDate(1973, 3, 31)), Is.False);
            Assert.That(towers.StandsOn(new AssetDate(1973, 4, 1)), Is.True);
            Assert.That(towers.StandsOn(new AssetDate(2001, 8, 31)), Is.True);
            Assert.That(towers.StandsOn(new AssetDate(2001, 9, 1)), Is.False);
            Assert.That(new LandmarkInfo().StandsOn(new AssetDate(1, 1, 1)), Is.True);
        }

        [Test]
        public void AStageDestroyedBeforeTheNextWasBuiltStillGivesWayToItWhereItStands()
        {
            // #1667: a tower of 1965 destroyed in 1999, built again in 2010 (Avala). Its own ruin stands for nothing.
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                const string First = "test.spans/blueprints/tower-1965", Again = "test.spans/blueprints/tower";
                var catalog = new BlueprintCatalog();
                Blueprint first = Parse(Whole(UnitA, @", ""since"": ""1965"", ""until"": ""1999-04"""));
                first.Name = "The first tower";
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/tower-1965.json", first, null));
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/tower.json", Parse(Whole(UnitB, @", ""since"": ""2010"", ""stands_in_for"": [""" + First + @"""]")), null));

                string[] NewGame(int year) => LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, null, null, new AssetDate(year, 6, 1)).Select(s => s.Entry.Key).ToArray();
                Assert.That(NewGame(1964), Is.Empty);
                Assert.That(NewGame(1990), Is.EqualTo(new[] { First }));
                Assert.That(NewGame(2005), Is.Empty);
                Assert.That(NewGame(2020), Is.EqualTo(new[] { Again }));

                // In a city where the first was never destroyed, the second is built over it, from its own date.
                BlueprintEntry again = catalog.Find(Again);
                Assert.That(new LandmarkBlueprints(catalog, assets, new AssetDate(2005, 1, 1)).GaveWayTo(again), Is.Empty);
                Assert.That(new LandmarkBlueprints(catalog, assets, new AssetDate(2010, 1, 1)).GaveWayTo(again), Is.EqualTo(new[] { First }));
                Assert.That(new LandmarkBlueprints(catalog, assets).GaveWayTo(again), Is.EqualTo(new[] { First }), "with no date the latest stands");
            }
        }

        [Test]
        public void WhatALossLeftStandsInANewGameAndIsOfferedToNobody()
        {
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                const string Old = "test.spans/blueprints/a-old", Burnt = "test.spans/blueprints/b-burnt", Now = "test.spans/blueprints/c-now";
                var catalog = new BlueprintCatalog();
                void Add(string key, Blueprint b)
                {
                    b.Name = key;
                    catalog.Put(BlueprintCatalog.Entry("test.spans", key.Substring(key.IndexOf('/') + 1) + ".json", b, null));
                }

                Add(Old, Parse(Whole(UnitA, @", ""since"": ""1864""")));
                Blueprint burnt = Parse(Whole(UnitB, @", ""since"": ""2019-04"", ""loss"": true, ""rebuild_price_eur"": 1, ""stands_in_for"": [""" + Old + @"""]"));
                Add(Burnt, burnt);
                Add(Now, Parse(Whole(UnitA, @", ""since"": ""2024-12"", ""stands_in_for"": [""" + Old + @""", """ + Burnt + @"""]")));
                Assert.That(burnt.Landmark.Loss, Is.True);
                Assert.That(burnt.LandmarkGaps(), Is.Empty, "nobody builds it: it needs no build price");
                Assert.That(Parse(burnt.ToJson()).Landmark.Loss, Is.True);

                var day = new AssetDate(2021, 1, 1);
                Assert.That(LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, null, null, day).Select(s => s.Entry.Key), Is.EqualTo(new[] { Burnt }));
                var wholes = new LandmarkBlueprints(catalog, assets, day);
                Assert.That(wholes.Entries.Select(e => e.Key), Is.EqualTo(new[] { Now }), "the dock leaves out by date the one not built yet");
                Assert.That(wholes.GivesWay(Old, out BlueprintEntry to), Is.True);
                Assert.That(to, Is.Null);
                Assert.That(wholes.IsUnit("test.spans/b"), Is.True, "its piece is not offered by itself");
                Assert.That(wholes.Holds(catalog.Find(Burnt)), Is.True);

                wholes = new LandmarkBlueprints(catalog, assets, new AssetDate(2025, 1, 1));
                Assert.That(wholes.Entries.Select(e => e.Key), Is.EqualTo(new[] { Now }));
                Assert.That(wholes.GaveWayTo(catalog.Find(Now)), Is.EquivalentTo(new[] { Old, Burnt }));
            }
        }

        [Test]
        public void AShippedLandmarkGivesWayOnlyToALaterStageOfItsOwn()
        {
            (AssetCatalog assets, BlueprintCatalog blueprints) = Shipped();
            foreach (KeyValuePair<string, string> gone in LocatedBlueprints.GivingWay(blueprints, assets))
            {
                Assert.That(gone.Value, Is.Not.Empty, gone.Key);
                Assert.That(blueprints.Find(gone.Value).Blueprint.Landmark.StandsInFor, Has.Member(gone.Key));
            }
        }

        [Test]
        public void ACopyOrAPresetIsNothingARealMapPlaces()
        {
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                Blueprint copy = Parse(@"{""format"": 1, ""name"": ""A bench"", ""props"": [{""asset"": ""test.spans/a"", ""x"": 0, ""z"": 0, ""yaw"": 0}]}");
                Assert.That(copy.StandsOnRealMaps, Is.False);
                Assert.That(copy.UnitsOnMap(assets, 40, -8, 5000, 5000, out BlueprintRefusal refusal, out _), Is.Null);
                Assert.That(refusal, Is.EqualTo(BlueprintRefusal.NotLocated));
                Assert.That(copy.DeckEndProblems(assets), Is.Empty);

                var catalog = new BlueprintCatalog();
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/bench.json", copy, null));
                var stoodIn = new HashSet<uint>();
                Assert.That(LocatedBlueprints.On(catalog, assets, 40, -8, 5000, 5000, stoodIn, null), Is.Empty);
                Assert.That(stoodIn, Is.Empty);
            }
        }

        // ---------- Real landmarks: one entry, built in place, with their own prices and dates (#1665) ----------

        [Test]
        public void TheDockHasOneEntryForARealLandmarkAndNoneForItsUnits()
        {
            (AssetCatalog assets, BlueprintCatalog blueprints) = Shipped();
            var wholes = new LandmarkBlueprints(blueprints, assets);
            BlueprintEntry bridge = blueprints.Find(Key);
            Assert.That(wholes.Entries, Does.Contain(bridge));
            var pieces = assets.All.Where(a => a.Definition.Id.StartsWith("ponte-vasco-da-gama-", StringComparison.Ordinal)).ToList();
            Assert.That(pieces.Count, Is.EqualTo(8));
            foreach (CatalogAsset piece in pieces)
            {
                Assert.That(wholes.IsUnit(piece.FullId), Is.True, piece.FullId);
                Assert.That(wholes.Of(piece.FullId), Is.SameAs(bridge), piece.FullId);
            }

            Assert.That(LandmarkBlueprints.AssetsOf(bridge, assets).Select(a => a.FullId), Is.EquivalentTo(pieces.Select(a => a.FullId)));
            Assert.That(LandmarkBlueprints.LeadAsset(bridge, assets).Definition.Id, Is.EqualTo("ponte-vasco-da-gama-ponte-principal"), "the picture of the whole: the cable-stayed bridge");

            // Since #1656 every landmark of the package is a blueprint of its own: its assets are that blueprint's units and
            // have no tile either. What is no real landmark's unit stands by itself and stays in the dock. With no date the
            // latest stage of each stands, and the pieces of the earlier ones lead to it (#1667).
            foreach (CatalogAsset other in assets.All.Where(a => !pieces.Contains(a)))
            {
                BlueprintEntry own = blueprints.Entries.FirstOrDefault(e => e.Blueprint.StandsOnRealMaps && e.Blueprint.Units.Any(u => u.Asset == other.FullId));
                if (own != null && wholes.GivesWay(own.Key, out BlueprintEntry latest)) own = latest;
                Assert.That(wholes.Of(other.FullId), Is.SameAs(own), other.FullId);
                Assert.That(wholes.IsUnit(other.FullId), Is.EqualTo(own != null), other.FullId);
            }

            Assert.That(wholes.Entries.Count, Is.EqualTo(blueprints.Entries.Count(e => e.Blueprint.StandsOnRealMaps && !wholes.GivesWay(e.Key, out _))), "every real landmark of the package can stand");
            Assert.That(wholes.GivesWay(Pack + "/blueprints/ponte-25-de-abril-1999", out BlueprintEntry today) && today.Key == Pack + "/blueprints/ponte-25-de-abril", Is.True, "a stage gives way to the latest");

            Assert.That(wholes.IsUnit(null), Is.False);
            Assert.That(new LandmarkBlueprints(null, assets).Entries, Is.Empty);
            Assert.That(new LandmarkBlueprints(blueprints, null).Entries, Is.Empty);
        }

        [Test]
        public void OnlyARealLandmarkWhoseUnitsCanStandHidesThem()
        {
            AssetCatalog assets = Spans(out ModPackage package);
            using (package)
            {
                // Two units, both in the package: one entry, both assets left out.
                var catalog = new BlueprintCatalog();
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/two.json", Parse(Whole(UnitA + ", " + UnitB)), null));
                var wholes = new LandmarkBlueprints(catalog, assets);
                Assert.That(wholes.Entries.Count, Is.EqualTo(1));
                Assert.That(wholes.IsUnit("test.spans/a"), Is.True);
                Assert.That(wholes.IsUnit("test.spans/b"), Is.True);
                Assert.That(LandmarkBlueprints.LeadAsset(wholes.Entries[0], assets).FullId, Is.EqualTo("test.spans/a"), "equally near: the first in the file");

                // One unit is a real landmark all the same: every landmark is built only at its real place.
                catalog = new BlueprintCatalog();
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/one.json", Parse(Whole(UnitA)), null));
                wholes = new LandmarkBlueprints(catalog, assets);
                Assert.That(wholes.Entries.Count, Is.EqualTo(1));
                Assert.That(wholes.IsUnit("test.spans/a"), Is.True);
                Assert.That(wholes.IsUnit("test.spans/b"), Is.False);

                // A unit missing from the loaded packages: the whole cannot stand, so the asset that is there stays offered.
                catalog = new BlueprintCatalog();
                Blueprint broken = Parse(Whole(UnitA + @", {""id"": ""gone"", ""asset"": ""test.spans/none"", ""x"": 0, ""z"": -100, ""yaw"": 0}"));
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/broken.json", broken, null));
                wholes = new LandmarkBlueprints(catalog, assets);
                Assert.That(broken.UnitsCanStand(assets), Is.False);
                Assert.That(wholes.Entries, Is.Empty);
                Assert.That(wholes.IsUnit("test.spans/a"), Is.False);

                // A copy with props is no landmark.
                catalog = new BlueprintCatalog();
                Blueprint bench = Parse(@"{""format"": 1, ""name"": ""A bench"", ""props"": [{""asset"": ""test.spans/a"", ""x"": 0, ""z"": 0, ""yaw"": 0}, {""asset"": ""test.spans/b"", ""x"": 5, ""z"": 0, ""yaw"": 0}]}");
                catalog.Put(BlueprintCatalog.Entry("test.spans", "blueprints/bench.json", bench, null));
                Assert.That(new LandmarkBlueprints(catalog, assets).Entries, Is.Empty);
                Assert.That(bench.LeadUnit(), Is.EqualTo(-1));
            }
        }

        [Test]
        public void ALandmarkHoldsItsBuildPriceItsDatesAndItsRebuildPrice()
        {
            // Built in 1973, destroyed in September 2001, with what building and rebuilding it costs.
            Blueprint b = Parse(Whole(UnitA, @", ""since"": ""1973-04"", ""until"": ""2001-09"", ""build_price_eur"": 900000000, ""rebuild_price_eur"": 1250000000.5"));
            Assert.That(b.Landmark.BuildPriceEur, Is.EqualTo(900_000_000d));
            Assert.That(b.Landmark.RebuildPriceEur, Is.EqualTo(1_250_000_000.5d));
            Assert.That(b.Landmark.Since.ToString(), Is.EqualTo("1973-04"));
            Assert.That(b.Landmark.Until.ToString(), Is.EqualTo("2001-09"));
            Assert.That(b.LandmarkGaps(), Is.Empty);

            // Written back and read again, the same.
            Blueprint again = Parse(b.ToJson());
            Assert.That(again.Landmark.BuildPriceEur, Is.EqualTo(900_000_000d));
            Assert.That(again.Landmark.RebuildPriceEur, Is.EqualTo(1_250_000_000.5d));
            Assert.That(again.ToJson(), Is.EqualTo(b.ToJson()));

            // Without them the file says what it lacks. The date it was destroyed is only for one that no longer stands.
            Assert.That(Parse(Whole(UnitA)).LandmarkGaps(), Is.EqualTo(new[] { "build_price_eur", "since", "rebuild_price_eur" }));
            Assert.That(Parse(Whole(UnitA, @", ""since"": ""1998"", ""build_price_eur"": 0, ""rebuild_price_eur"": 0")).LandmarkGaps(), Is.Empty, "a price of nothing is a price");

            // A sum that is no sum is left out, and said.
            var problems = new List<string>();
            Blueprint bad = Blueprint.Parse(Whole(UnitA, @", ""build_price_eur"": -5, ""rebuild_price_eur"": ""a lot"""), problems, fromPackage: true);
            Assert.That(bad.Landmark.BuildPriceEur, Is.Null);
            Assert.That(bad.Landmark.RebuildPriceEur, Is.Null);
            Assert.That(problems.Count, Is.EqualTo(2), string.Join("\n", problems));
            Assert.That(problems[0], Does.Contain("build_price_eur"));
            Assert.That(problems[1], Does.Contain("rebuild_price_eur"));

            // A blueprint that is no real landmark is asked for nothing.
            Assert.That(Parse(@"{""format"": 1, ""name"": ""A bench"", ""props"": [{""asset"": ""test.spans/a"", ""x"": 0, ""z"": 0, ""yaw"": 0}]}").LandmarkGaps(), Is.Empty);
        }

        [Test]
        public void EveryShippedLandmarkBlueprintHoldsItsPricesAndItsDate()
        {
            (AssetCatalog _, BlueprintCatalog blueprints) = Shipped();
            foreach (BlueprintEntry e in blueprints.Entries)
            {
                Assert.That(e.Blueprint.LandmarkGaps(), Is.Empty, e.Key + " lacks " + string.Join(", ", e.Blueprint.LandmarkGaps()));
            }

            // The bridge opened in March 1998 ; its file prices it at 1,540 million euros of 2025 (#1669).
            LandmarkInfo bridge = blueprints.Find(Key).Blueprint.Landmark;
            Assert.That(bridge.Since.ToString(), Is.EqualTo("1998-03"));
            Assert.That(bridge.Until, Is.Null, "it stands");
            Assert.That(bridge.BuildPriceEur, Is.EqualTo(1_540_000_000d));
            Assert.That(bridge.RebuildPriceEur, Is.EqualTo(1_540_000_000d));
        }
    }
}
