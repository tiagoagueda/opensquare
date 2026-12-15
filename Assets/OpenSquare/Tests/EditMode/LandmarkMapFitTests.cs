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
    /// A real structure longer than the map (issue #1110, <see cref="LandmarkMapFit"/>): it stands on every map its
    /// decks run onto, and its decks are built only as far as the map goes, an end cut at the edge joining nothing.
    /// </summary>
    public class LandmarkMapFitTests
    {
        static List<(double X, double Y, double Z)> Line(params (double X, double Y, double Z)[] points) => points.ToList();

        [Test]
        public void ADeckAcrossTheMapIsCutAtBothEdgesAndJoinsNothingThere()
        {
            bool start = true, end = true;
            List<(double X, double Y, double Z)> cut = LandmarkMapFit.ClipToMap(Line((-300, 10, 0), (-100, 10, 0), (100, 20, 0), (300, 20, 0)),
                -249, -249, 249, 249, ref start, ref end);
            Assert.That(cut.First().X, Is.EqualTo(-249).Within(1e-9));
            Assert.That(cut.First().Y, Is.EqualTo(10).Within(1e-9), "its height is taken along the line");
            Assert.That(cut.Last().X, Is.EqualTo(249).Within(1e-9));
            Assert.That(cut.Last().Y, Is.EqualTo(20).Within(1e-9));
            Assert.That(cut.Count, Is.EqualTo(4));
            Assert.That(start, Is.False);
            Assert.That(end, Is.False);
        }

        [Test]
        public void ADeckOnTheMapIsLeftAsItIs()
        {
            bool start = true, end = true;
            List<(double X, double Y, double Z)> line = Line((-100, 10, 0), (100, 20, 50));
            Assert.That(LandmarkMapFit.ClipToMap(line, -249, -249, 249, 249, ref start, ref end), Is.SameAs(line));
            Assert.That(start && end, Is.True);
        }

        [Test]
        public void ADeckLeavingTheMapKeepsTheJoinOfItsEndOnIt()
        {
            bool start = true, end = true;
            List<(double X, double Y, double Z)> cut = LandmarkMapFit.ClipToMap(Line((0, 50, 0), (0, 40, 200), (0, 30, 400)), -249, -249, 249, 249, ref start, ref end);
            Assert.That(start, Is.True, "the end on the map still joins the street that goes on from it");
            Assert.That(end, Is.False);
            Assert.That(cut.Last().Z, Is.EqualTo(249).Within(1e-9));
            Assert.That(cut.Last().Y, Is.EqualTo(37.55).Within(1e-9));
        }

        [Test]
        public void OfTwoRunsOnTheMapTheLongerIsKept()
        {
            bool start = true, end = true;
            // In for 50 m at the left, out, then in again for 300 m.
            List<(double X, double Y, double Z)> cut = LandmarkMapFit.ClipToMap(
                Line((-200, 0, 200), (-200, 0, 300), (0, 0, 300), (0, 0, 100), (0, 0, -200)), -249, -249, 249, 249, ref start, ref end);
            Assert.That(cut.First().Z, Is.EqualTo(249).Within(1e-9));
            Assert.That(cut.First().X, Is.EqualTo(0).Within(1e-9));
            Assert.That(cut.Last().Z, Is.EqualTo(-200).Within(1e-9));
            Assert.That(start, Is.False);
            Assert.That(end, Is.True);
        }

        [Test]
        public void ADeckOffTheMapLeavesNothing()
        {
            bool start = true, end = true;
            Assert.That(LandmarkMapFit.ClipToMap(Line((300, 0, 0), (400, 0, 0)), -249, -249, 249, 249, ref start, ref end), Is.Empty);
        }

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

            Assert.Fail($"{id} not found");
            return null;
        }

        // The 500 m maps of the #1098 audit around the north end of the Ponte 25 de Abril: the one centred on the viaduct
        // (#1110), the one 500 m north whose map edge the viaduct crosses (#1104), and one 2 km north it does not reach.
        [TestCase(38.70401, -9.1780, true)]
        [TestCase(38.7085, -9.1780, true)]
        [TestCase(38.7265, -9.1780, false)]
        public void TheNorthViaductStandsOnEveryMapItsDecksRunOnto(double latitude, double longitude, bool placed)
        {
            using ModPackage package = ModPackage.Open(PackageFolder("core.landmarks-portugal"));
            AssetCatalog catalog = AssetCatalog.Build(new[] { package });
            var on = catalog.LocatedOn(latitude, longitude, 500, 500);
            var viaduct = on.Where(p => p.Asset.Definition.Id == "ponte-25-de-abril-viaduto-norte").ToList();
            Assert.That(viaduct.Count, Is.EqualTo(placed ? 1 : 0));
            if (!placed) return;

            // Its decks as the game builds them: cut at the map's edges, nothing outside it.
            (CatalogAsset asset, double x, double z, double heading) = viaduct[0];
            foreach (StructureDeck deck in asset.Definition.Decks)
            {
                bool start = deck.JoinStart, end = deck.JoinEnd;
                List<(double X, double Y, double Z)> built = LandmarkMapFit.ClipToMap(deck.Place(x, z, heading, 0), -249, -249, 249, 249, ref start, ref end);
                if (built.Count == 0) continue;
                Assert.That(built.All(p => Math.Abs(p.X) <= 249 + 1e-6 && Math.Abs(p.Z) <= 249 + 1e-6), Is.True, deck.Name);
            }
        }
    }
}
