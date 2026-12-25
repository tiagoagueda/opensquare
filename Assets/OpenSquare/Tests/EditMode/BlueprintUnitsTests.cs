using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A landmark's units in a blueprint file (#1590, #1587; docs/design/BLUEPRINTS.md sections 3, 4.3 and 7.1): the
    /// section itself, the datum of its heights, what a real map's edge does to it, and where a unit stands in the
    /// world. Pure: runs in .NET too.
    /// </summary>
    public class BlueprintUnitsTests
    {
        const string Bridge = @"{
  ""format"": 3,
  ""requires"": [""landmark"", ""units""],
  ""name"": ""Vasco da Gama Bridge"",
  ""datum"": ""sea"",
  ""real_map"": {""off_map"": ""clip""},
  ""landmark"": {""real_name"": ""Ponte Vasco da Gama"", ""unique"": true,
                 ""location"": {""latitude"": 38.7858457, ""longitude"": -9.0880926, ""elevation_m"": 0}},
  ""units"": [
    {""id"": ""main-span"", ""asset"": ""core.landmarks-portugal/ponte-vasco-da-gama-ponte-principal"", ""x"": 0, ""z"": 0, ""yaw"": 98.33},
    {""id"": ""central-1"", ""asset"": ""core.landmarks-portugal/ponte-vasco-da-gama-viaduto-central-1"",
     ""at"": {""latitude"": 38.7816475, ""longitude"": -9.0721634, ""heading_deg"": 118.33}, ""y"": 1.5, ""own_base"": true}
  ]
}";

        static Blueprint Read(string text, bool fromPackage = true)
        {
            var problems = new List<string>();
            Blueprint b = Blueprint.Parse(text, problems, fromPackage);
            Assert.That(problems, Is.Empty);
            Assert.That(b, Is.Not.Null);
            return b;
        }

        [Test]
        public void UnitsComeBackFromTheirFileByMetresAndByLatitudeAndLongitude()
        {
            Blueprint b = Read(Bridge);
            Assert.That(b.Datum, Is.EqualTo(BlueprintDatum.Sea));
            Assert.That(b.OffMap, Is.EqualTo(BlueprintOffMap.Clip));
            Assert.That(b.Units, Has.Count.EqualTo(2));

            Blueprint.Unit span = b.Units[0], viaduct = b.Units[1];
            Assert.That(span.Id, Is.EqualTo("main-span"));
            Assert.That(span.Asset, Is.EqualTo("core.landmarks-portugal/ponte-vasco-da-gama-ponte-principal"));
            Assert.That(span.Geographic, Is.False);
            Assert.That(span.Yaw, Is.EqualTo(98.33f).Within(1e-4f));
            Assert.That(viaduct.Geographic, Is.True);
            Assert.That(viaduct.Latitude, Is.EqualTo(38.7816475).Within(1e-9));
            Assert.That(viaduct.Longitude, Is.EqualTo(-9.0721634).Within(1e-9));
            Assert.That(viaduct.HeadingDeg, Is.EqualTo(118.33).Within(1e-9));
            Assert.That(viaduct.Y, Is.EqualTo(1.5f));
            Assert.That(viaduct.OwnBase, Is.True);

            // Written again it is format 3, requires both features, and reads back the same.
            string json = b.ToJson();
            Assert.That(b.Format, Is.EqualTo(3));
            StringAssert.Contains("\"requires\": [\"landmark\", \"units\"]", json);
            StringAssert.Contains("\"datum\": \"sea\"", json);
            StringAssert.Contains("\"off_map\": \"clip\"", json);
            Blueprint again = Read(json);
            Assert.That(again.Units, Has.Count.EqualTo(2));
            Assert.That(again.Units[1].Latitude, Is.EqualTo(viaduct.Latitude).Within(1e-7));
            Assert.That(again.Units[1].HeadingDeg, Is.EqualTo(viaduct.HeadingDeg).Within(1e-4));
            Assert.That(again.Units[1].OwnBase, Is.True);
            Assert.That(again.Units[0].Id, Is.EqualTo("main-span"));
            Assert.That(again.ToJson(), Is.EqualTo(json), "a second round trip changes nothing");
            Assert.That(b.PackagesUsed(), Has.Member("core.landmarks-portugal"));
        }

        [Test]
        public void PastedTextHoldsNoUnits()
        {
            var problems = new List<string>();
            Blueprint b = Blueprint.Parse(Bridge, problems); // pasted text: not from a package
            Assert.That(b, Is.Null, "units were all it held");
            Assert.That(string.Join("; ", problems), Does.Contain("only in a package's blueprint"));
        }

        [Test]
        public void AFileThatRequiresWhatThisGameLacksIsRefusedByName()
        {
            var problems = new List<string>();
            Blueprint b = Blueprint.Parse(Bridge.Replace("[\"landmark\", \"units\"]", "[\"landmark\", \"units\", \"include\", \"script\"]"), problems, fromPackage: true);
            Assert.That(b, Is.Null);
            string said = string.Join("; ", problems);
            Assert.That(said, Does.Contain("include").And.Contain("script"));
            Assert.That(said, Does.Not.Contain("units,"), "units are known now");
        }

        [Test]
        public void AUnitByLatitudeAndLongitudeNeedsTheLandmarksLocation()
        {
            const string text = @"{""format"": 3, ""name"": ""x"",
  ""units"": [
    {""asset"": ""a.b/one"", ""at"": {""latitude"": 38.78, ""longitude"": -9.07}},
    {""asset"": ""a.b/two"", ""x"": 10, ""z"": 20}
  ]}";
            var problems = new List<string>();
            Blueprint b = Blueprint.Parse(text, problems, fromPackage: true);
            Assert.That(b, Is.Not.Null);
            Assert.That(b.Units, Has.Count.EqualTo(1));
            Assert.That(b.Units[0].Asset, Is.EqualTo("a.b/two"));
            Assert.That(string.Join("; ", problems), Does.Contain("units 1 is left out").And.Contain("no location"));
            Assert.That(b.LocationOf(b.Units[0]), Is.Null, "no location, so no place in the world");
        }

        [Test]
        public void UnitsOutOfReachAndBadUnitsAreLeftOutAndSaid()
        {
            const string text = @"{""format"": 3, ""name"": ""x"", ""datum"": ""sea"",
  ""units"": [
    {""asset"": ""a.b/far"", ""x"": 60000, ""z"": 0},
    {""asset"": ""a.b/high"", ""x"": 0, ""z"": 0, ""y"": 2430},
    {""asset"": ""a.b/too-high"", ""x"": 0, ""z"": 0, ""y"": 7000},
    {""asset"": ""no-package"", ""x"": 0, ""z"": 0},
    {""x"": 0, ""z"": 0},
    {""asset"": ""a.b/nowhere""},
    {""id"": ""same"", ""asset"": ""a.b/first"", ""x"": 1, ""z"": 1},
    {""id"": ""same"", ""asset"": ""a.b/second"", ""x"": 2, ""z"": 2},
    {""id"": ""not an id"", ""asset"": ""a.b/third"", ""x"": 3, ""z"": 3}
  ]}";
            var problems = new List<string>();
            Blueprint b = Blueprint.Parse(text, problems, fromPackage: true);
            Assert.That(b, Is.Not.Null);
            var kept = new List<string>();
            foreach (Blueprint.Unit u in b.Units) kept.Add(u.Asset);
            Assert.That(kept, Is.EqualTo(new[] { "a.b/high", "a.b/first", "a.b/second", "a.b/third" }));
            Assert.That(b.Units[0].Y, Is.EqualTo(2430f), "Machu Picchu's height is within the sea datum's range");
            Assert.That(b.Units[1].Id, Is.EqualTo("same"));
            Assert.That(b.Units[2].Id, Is.Empty, "a second piece with the id keeps none");
            Assert.That(b.Units[3].Id, Is.Empty, "an id with a space is dropped, the unit stays");
            Assert.That(problems, Has.Count.EqualTo(7), string.Join("; ", problems));

            // By the ground datum the same height is out of reach.
            problems.Clear();
            Blueprint ground = Blueprint.Parse(@"{""format"": 3, ""name"": ""x"", ""units"": [{""asset"": ""a.b/high"", ""x"": 0, ""z"": 0, ""y"": 2430}, {""asset"": ""a.b/low"", ""x"": 0, ""z"": 0}]}", problems, fromPackage: true);
            Assert.That(ground.Units, Has.Count.EqualTo(1));
            Assert.That(ground.Units[0].Asset, Is.EqualTo("a.b/low"));
        }

        [Test]
        public void AUnitsPlaceInTheWorldFollowsTheStandardsFormula()
        {
            Blueprint b = Read(Bridge);
            const double lat0 = 38.7858457, lon0 = -9.0880926;

            // A unit given in metres: latitude = lat0 + z / 111,320; longitude = lon0 + x / (111,320 × cos(lat0)).
            var east = new Blueprint.Unit { Asset = "a.b/c", X = 1000f, Z = -500f, Yaw = 45f };
            AssetLocation at = b.LocationOf(east);
            Assert.That(at.Latitude, Is.EqualTo(lat0 - 500.0 / 111_320.0).Within(1e-12));
            Assert.That(at.Longitude, Is.EqualTo(lon0 + 1000.0 / (111_320.0 * Math.Cos(lat0 * Math.PI / 180.0))).Within(1e-12));
            Assert.That(at.HeadingDegrees, Is.EqualTo(45.0));

            // And back: a unit given in degrees lands on the same metres.
            var geo = new Blueprint.Unit { Asset = "a.b/c", Geographic = true, Latitude = at.Latitude, Longitude = at.Longitude, HeadingDeg = 45.0 };
            Assert.That(b.LocalOf(geo, out double x, out double z, out double yaw), Is.True);
            Assert.That(x, Is.EqualTo(1000.0).Within(1e-6));
            Assert.That(z, Is.EqualTo(-500.0).Within(1e-6));
            Assert.That(yaw, Is.EqualTo(45.0));

            // The file's own geographic unit keeps its degrees untouched.
            AssetLocation viaduct = b.LocationOf(b.Units[1]);
            Assert.That(viaduct.Latitude, Is.EqualTo(38.7816475));
            Assert.That(viaduct.Longitude, Is.EqualTo(-9.0721634));
            Assert.That(viaduct.HeadingDegrees, Is.EqualTo(118.33));
        }

        [Test]
        public void ACopyStaysFormatOneAndAnOldFileStillReads()
        {
            // No units, no datum: nothing of format 3, so a copy is written as format 1.
            Blueprint plain = Read(@"{""format"": 1, ""name"": ""x"", ""props"": [{""asset"": ""a.b/bench"", ""x"": 1, ""z"": 2, ""yaw"": 0}]}", fromPackage: false);
            Assert.That(plain.Format, Is.EqualTo(1));
            Assert.That(plain.Requires(), Is.Empty);
            StringAssert.DoesNotContain("units", plain.ToJson());
            StringAssert.DoesNotContain("datum", plain.ToJson());
        }
    }
}
