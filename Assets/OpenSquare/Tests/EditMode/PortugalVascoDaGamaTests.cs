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
    /// The Ponte Vasco da Gama in eight pieces (core.landmarks-portugal, Tools/assets/landmarks_pt_vasco_da_gama.py,
    /// #897): each piece short enough for a flat model to keep to the sea (a 2.2 km chord drops 0.1 m), each at its
    /// own real place and heading with the sea as its datum, their motorway decks joining end to end.
    /// </summary>
    public class PortugalVascoDaGamaTests
    {
        const string Pack = "core.landmarks-portugal";
        const string Prefix = "ponte-vasco-da-gama-";

        // Piece, width x depth x height (m), latitude, longitude, heading: the middle of the piece on the middle line of
        // the bridge's OSM outline (way 917157032), the heading of its chord.
        static readonly (string Id, double W, double D, double H, double Lat, double Lon, double Heading)[] Pieces =
        {
            ("viaduto-norte", 33.82, 494.76, 43.81, 38.7862279, -9.1032992, 83.34),
            ("viaduto-expo", 61.62, 676.99, 51.58, 38.7865661, -9.096651, 90.77),
            ("ponte-principal", 81.02, 836.01, 147.45, 38.7858457, -9.0880926, 98.33),
            ("viaduto-central-1", 236.04, 2117.00, 51.58, 38.7816475, -9.0721634, 118.33),
            ("viaduto-central-2", 30.84, 2237.93, 15.00, 38.7694412, -9.0527763, 133.65),
            ("viaduto-central-3", 30.94, 2157.33, 31.00, 38.7558615, -9.0345273, 133.68),
            ("viaduto-sul-1", 30.25, 1892.67, 15.00, 38.7433326, -9.0177017, 133.65),
            ("viaduto-sul-2", 98.21, 1935.11, 13.64, 38.7324439, -9.0007739, 123.44),
        };

        static string PackageFolder(string id)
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

            Assert.Fail($"{id} not found; run python Tools/assets/landmarks_portugal.py");
            return null;
        }

        static Dictionary<string, AssetDefinition> Assets()
        {
            using ModPackage package = ModPackage.Open(PackageFolder(Pack));
            var errors = new List<string>();
            Dictionary<string, AssetDefinition> assets = AssetDefinition.ReadAll(package, errors).ToDictionary(a => a.Id);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return assets;
        }

        [Test]
        public void TheBridgeIsEightPiecesEachAtItsOwnPlaceAndHeadingOnTheSeaDatum()
        {
            Dictionary<string, AssetDefinition> a = Assets();
            Assert.That(a.Keys.Count(k => k.StartsWith(Prefix, StringComparison.Ordinal)), Is.EqualTo(8));
            foreach (var p in Pieces)
            {
                AssetDefinition d = a[Prefix + p.Id];
                Assert.That(d.Type, Is.EqualTo(BuildingType.Landmark), p.Id);
                Assert.That(d.Unique, Is.True, p.Id);
                Assert.That(d.RealName, Does.StartWith("Ponte Vasco da Gama"), p.Id);
                Assert.That(d.WidthMetres, Is.EqualTo(p.W).Within(0.05), p.Id);
                Assert.That(d.DepthMetres, Is.EqualTo(p.D).Within(0.05), p.Id);
                Assert.That(d.HeightMetres, Is.EqualTo(p.H).Within(0.05), p.Id);
                Assert.That(d.Location.Latitude, Is.EqualTo(p.Lat).Within(1e-6), p.Id);
                Assert.That(d.Location.Longitude, Is.EqualTo(p.Lon).Within(1e-6), p.Id);
                Assert.That(d.Location.Heading, Is.EqualTo(p.Heading).Within(0.005), p.Id);
                Assert.That(d.Location.Osm, Does.StartWith("way/"), p.Id);
                // Heights are above sea level, so every piece's deck keeps its real level and they meet.
                Assert.That(d.Structure.SeaDatum, Is.True, p.Id);
                Assert.That(StructureSpec.BaseHeight(d, ground: 5f, seaLevel: 0f), Is.EqualTo(0f), p.Id);
                // The reason for the split: a piece stays within what a flat model can follow of the Earth
                // (L^2 / 8R: 0.1 m for 2.25 km).
                Assert.That(d.DepthMetres, Is.LessThan(2_250), p.Id);
                // The A12: three lanes each way, 120 km/h, and 90 on the North viaduct where the slip roads join (OSM).
                Assert.That(d.Decks.Select(k => k.Name), Is.EqualTo(new[] { "motorway" }), p.Id);
                StructureDeck road = d.Decks[0];
                Assert.That(road.Network, Is.EqualTo(DeckNetwork.Road), p.Id);
                Assert.That((road.LanesForward, road.LanesBackward), Is.EqualTo((3, 3)), p.Id);
                Assert.That(StructureSpec.SpeedOf(d.Structure, road), Is.EqualTo(p.Id == "viaduto-norte" ? 90 : 120), p.Id);
                Assert.That(d.Clearance, Is.Not.Null, p.Id);
                Assert.That(d.Clearance.HasDeck, Is.True, p.Id);
            }
        }

        // Maps the decks must join on: centred on the bridge, the Tejo map (#942) and one centred on Lisbon, 9 km west.
        // What is left is the projection's (longitudes scaled by each point's own latitude): a rigid piece cannot
        // follow it, so the joins open along the deck by up to 0.4 m near the bridge and 1.5 m from Lisbon. The models
        // hide that: each piece reaches 1.5 m back under the one before it (landmarks_pt_vasco_da_gama.py, SLEEVE).
        [TestCase(38.7600, -9.0500, 0.45)]
        [TestCase(38.7580, -9.0475, 0.45)]
        [TestCase(38.7000, -9.1550, 1.5)]
        public void TheDecksJoinEndToEndAlongTheRealAlignment(double latitude, double longitude, double within)
        {
            using ModPackage package = ModPackage.Open(PackageFolder(Pack));
            AssetCatalog catalog = AssetCatalog.Build(new[] { package });
            // Placed as the game places them (issue #945): the heading turned to the map's axes at each piece, since
            // the importer's projection scales each point's longitude by its own latitude, then kept to a hundredth
            // of a degree. With true-north headings kept to a tenth, the joins opened by up to 1.5 m.
            var placed = catalog.LocatedOn(latitude, longitude, 60_000, 60_000);
            var ends = new List<(List<(double X, double Y, double Z)> Line, string Id)>();
            foreach (var p in Pieces)
            {
                (CatalogAsset asset, double x, double z, double heading) = placed.Single(q => q.Asset.Definition.Id == Prefix + p.Id);
                ends.Add((asset.Definition.Decks[0].Place(Math.Round(x, 2), Math.Round(z, 2), PlacementSnap.Yaw((float)heading), 0), p.Id));
            }

            double length = 0;
            for (int i = 0; i < ends.Count; i++)
            {
                List<(double X, double Y, double Z)> line = ends[i].Line;
                for (int k = 1; k < line.Count; k++)
                {
                    length += Math.Sqrt(Math.Pow(line[k].X - line[k - 1].X, 2) + Math.Pow(line[k].Z - line[k - 1].Z, 2));
                }

                if (i == 0)
                {
                    continue;
                }

                (double X, double Y, double Z) a = ends[i - 1].Line[ends[i - 1].Line.Count - 1], b = line[0];
                double apart = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
                Assert.That(apart, Is.LessThan(within), $"{ends[i - 1].Id} to {ends[i].Id}");
                Assert.That(a.Y, Is.EqualTo(b.Y).Within(0.05), $"{ends[i - 1].Id} to {ends[i].Id}");
            }

            // 488 + 672 + 826 + 6 531 + 3 825 = 12 342 m of structure.
            Assert.That(length, Is.EqualTo(12_342).Within(5));
        }

        // Placed through the projection at each piece's place (issue #951, PlacementFrame), as a real map places them,
        // the joins meet within a few centimetres on maps centred anywhere around the bridge: on it, the Tejo map, Lisbon,
        // and 20 km north, south, east and west of it. Most meet within 2 cm; what is left (5 cm where the main bridge
        // meets the first central viaduct) is the files' own rounding, headings to a hundredth of a degree on pieces
        // over 2 km long, the same on every map. Rigid pieces opened by 0.4 to 1.5 m.
        [TestCase(38.7600, -9.0500)]
        [TestCase(38.7580, -9.0475)]
        [TestCase(38.7000, -9.1550)]
        [TestCase(38.9400, -9.0500)]
        [TestCase(38.5800, -9.0500)]
        [TestCase(38.7600, -8.8200)]
        [TestCase(38.7600, -9.2800)]
        public void ThroughTheMapsProjectionTheDecksMeetWithinCentimetres(double latitude, double longitude)
        {
            using ModPackage package = ModPackage.Open(PackageFolder(Pack));
            AssetCatalog catalog = AssetCatalog.Build(new[] { package });
            var placed = catalog.LocatedOn(latitude, longitude, 60_000, 60_000);
            var ends = new List<(List<(double X, double Y, double Z)> Line, string Id)>();
            foreach (var p in Pieces)
            {
                (CatalogAsset asset, double x, double z, double heading) = placed.Single(q => q.Asset.Definition.Id == Prefix + p.Id);
                // As PlaceAssetsCommand.EnqueueRealWorld and PlacedAssets keep them: the centimetre, the hundredth, floats.
                float yaw = PlacementSnap.Yaw((float)heading);
                PlacementFrame frame = asset.Definition.Location.MapFrame(latitude, longitude, yaw);
                Assert.That(frame.IsPlausible, Is.True, p.Id);
                ends.Add((asset.Definition.Decks[0].Place((float)Math.Round(x, 2), (float)Math.Round(z, 2), yaw, 0, frame), p.Id));
            }

            for (int i = 1; i < ends.Count; i++)
            {
                (double X, double Y, double Z) a = ends[i - 1].Line[ends[i - 1].Line.Count - 1], b = ends[i].Line[0];
                double apart = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
                Assert.That(apart, Is.LessThan(0.08), $"{ends[i - 1].Id} to {ends[i].Id}");
            }
        }

        [Test]
        public void ALocatedHeadingFollowsTheMapsNorth()
        {
            // On the centre's meridian the map's north is true north; 9 km east of it, at 38.76 N, true north leans
            // by 0.07 degree in the map (a heading of 135 turns by 0.033), and a piece 2 km long placed with its true heading misses its far end by
            // over a metre (issue #945).
            var here = new AssetLocation { Latitude = 38.76, Longitude = -9.05, HeadingDegrees = 135.0 };
            Assert.That(here.MapHeading(38.76, -9.05), Is.EqualTo(135.0).Within(1e-9));
            const double centreLatitude = 38.70, centreLongitude = -9.155, along = 1000.0;
            double h = here.Heading * Math.PI / 180;
            var end = new AssetLocation
            {
                Latitude = here.Latitude + along * Math.Cos(h) / AssetLocation.MetresPerDegree,
                Longitude = here.Longitude + along * Math.Sin(h) / (AssetLocation.MetresPerDegree * Math.Cos(here.Latitude * Math.PI / 180)),
            };
            (double x0, double z0) = here.ToMap(centreLatitude, centreLongitude);
            (double x1, double z1) = end.ToMap(centreLatitude, centreLongitude);
            double Miss(double heading)
            {
                double r = heading * Math.PI / 180;
                return Math.Sqrt(Math.Pow(x0 + along * Math.Sin(r) - x1, 2) + Math.Pow(z0 + along * Math.Cos(r) - z1, 2));
            }

            double mapped = here.MapHeading(centreLatitude, centreLongitude);
            Assert.That(mapped - here.Heading, Is.EqualTo(-0.033).Within(0.005), "turned towards the map's north");
            // The real line's direction in the map is the mapped heading; what is left of the miss is the projection
            // stretching the line (1 000.6 m on the map), which no heading can take away.
            double direction = Math.Atan2(x1 - x0, z1 - z0) * 180 / Math.PI;
            Assert.That(mapped, Is.EqualTo(direction).Within(0.005));
            Assert.That(Miss(here.Heading), Is.GreaterThan(0.85));
            Assert.That(Miss(mapped), Is.LessThan(0.65));
        }

        [Test]
        public void PlacingKeepsEveryPiecesHeadingToTheHundredth()
        {
            // The generator gives headings to a hundredth, which is what placing keeps (PlacementSnap, issue #945).
            foreach (var p in Pieces)
            {
                Assert.That(PlacementSnap.Yaw((float)p.Heading), Is.EqualTo((float)p.Heading).Within(1e-4f), p.Id);
            }

            Assert.That(PlacementSnap.Yaw(90.004f), Is.EqualTo(90f).Within(1e-4f));
            Assert.That(PlacementSnap.Yaw(-0.02f), Is.EqualTo(359.98f).Within(1e-3f));
        }

        [Test]
        public void TheDeckRisesToTheMainBridgeAndOverTheTwoChannels()
        {
            Dictionary<string, AssetDefinition> a = Assets();
            double Peak(string id) => a[Prefix + id].Decks[0].Line.Max(p => p.Y);
            double Foot(string id) => a[Prefix + id].Decks[0].Line.Min(p => p.Y);
            // The builders' levels (#1705): 52.16 m at the pylons, 50.57 m at the main bridge's end, the crest between.
            Assert.That(Peak("ponte-principal"), Is.EqualTo(52.7).Within(0.1));
            Assert.That(Foot("ponte-principal"), Is.EqualTo(50.57).Within(0.05));
            Assert.That(RoadAt(a[Prefix + "ponte-principal"].Decks[0], 210), Is.EqualTo(52.16).Within(0.05));
            Assert.That(RoadAt(a[Prefix + "ponte-principal"].Decks[0], 210 + 72), Is.EqualTo(51.72).Within(0.05));
            Assert.That(RoadAt(a[Prefix + "ponte-principal"].Decks[0], 210 + 142.6), Is.EqualTo(51.16).Within(0.05));
            // The north abutment stands on the Sacavem hill, 40 m up where the Tejo map's ground is (#991), not buried
            // in it; from there the viaducts rise gently to the main span, about 28 m over Linha do Norte (t 462 to 478 m).
            StructureDeck north = a[Prefix + "viaduto-norte"].Decks[0];
            StructureDeck expo = a[Prefix + "viaduto-expo"].Decks[0];
            Assert.That(north.Line[0].Y, Is.EqualTo(40).Within(0.1));
            Assert.That(north.Line[north.Line.Count - 1].Y, Is.GreaterThan(north.Line[0].Y + 1));
            Assert.That(expo.Line[0].Y, Is.EqualTo(north.Line[north.Line.Count - 1].Y).Within(0.1), "they meet");
            Assert.That(expo.Line[expo.Line.Count - 1].Y, Is.GreaterThan(expo.Line[0].Y + 3));
            Assert.That(north.Line.Min(p => p.Y), Is.GreaterThan(14.8 + 25), "over Linha do Norte");
            // From the main bridge down over the Barcas channel, 494 m on, to the 14 m the Central viaduct keeps for most of
            // its length; up to 30 m over the Samora channel.
            StructureDeck central = a[Prefix + "viaduto-central-1"].Decks[0];
            Assert.That(central.Line[0].Y, Is.EqualTo(50.57).Within(0.05), "it comes down from the main bridge");
            Assert.That(central.Line.Zip(central.Line.Skip(1), (p, q) => q.Y - p.Y).All(rise => rise < 0.01), Is.True, "all the way");
            double barcas = RoadAt(central, central.Line[0].Z + 485);
            Assert.That(barcas, Is.EqualTo(42.4).Within(1), "over the Barcas channel");
            Assert.That(central.Line[central.Line.Count - 1].Y, Is.EqualTo(14).Within(0.01));
            Assert.That(Peak("viaduto-central-2"), Is.EqualTo(14).Within(0.1));
            Assert.That(Foot("viaduto-central-2"), Is.EqualTo(14).Within(0.1));
            Assert.That(Peak("viaduto-central-3"), Is.EqualTo(30).Within(0.1), "Samora");
            Assert.That(a[Prefix + "viaduto-central-3"].Decks[0].Line[a[Prefix + "viaduto-central-3"].Decks[0].Line.Count - 1].Y, Is.EqualTo(14).Within(0.1));
            Assert.That(Foot("viaduto-sul-2"), Is.EqualTo(9).Within(0.1));
        }

        /// <summary>The road's level at z along a piece's deck.</summary>
        static double RoadAt(StructureDeck deck, double z)
        {
            for (int i = 1; i < deck.Line.Count; i++)
            {
                (double X, double Y, double Z) p = deck.Line[i - 1], q = deck.Line[i];
                if (z <= q.Z)
                {
                    return p.Y + (q.Y - p.Y) * (z - p.Z) / (q.Z - p.Z);
                }
            }

            return deck.Line[deck.Line.Count - 1].Y;
        }

        [Test]
        public void TheRoadIsLevelAndInLineOverEveryJoinAndNowhereTooSteep()
        {
            // One profile for the whole bridge (#1705): at a join the two pieces share the level and, their first and last
            // stretches being chords of one curve, the grade within what that curve turns in 50 m.
            Dictionary<string, AssetDefinition> a = Assets();
            double Grade((double X, double Y, double Z) p, (double X, double Y, double Z) q)
                => (q.Y - p.Y) / Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Z - p.Z) * (q.Z - p.Z));
            List<(double X, double Y, double Z)> before = null;
            foreach (var p in Pieces)
            {
                List<(double X, double Y, double Z)> line = a[Prefix + p.Id].Decks[0].Line;
                for (int i = 1; i < line.Count; i++)
                {
                    Assert.That(Math.Abs(Grade(line[i - 1], line[i])), Is.LessThan(0.035), $"{p.Id} at {line[i].Z}");
                }

                if (before != null)
                {
                    int n = before.Count;
                    Assert.That(line[0].Y, Is.EqualTo(before[n - 1].Y).Within(0.01), p.Id);
                    Assert.That(Grade(line[0], line[1]), Is.EqualTo(Grade(before[n - 2], before[n - 1])).Within(0.002), p.Id);
                }

                before = line;
            }
        }

        [Test]
        public void ACurvedPieceIsMirroredForTheGamesX()
        {
            // The line bends to the right (clockwise) going south-east over Central 1: in the real world's axes the
            // ends lie to the right of the chord's middle, so in glTF's (the game negates X) they lie to the left, at negative x.
            // The origin is the middle of the footprint's box (the game's placement check), so the ends are about 100 m to the
            // left of it and the middle of the line about 100 m to the right.
            AssetDefinition c1 = Assets()[Prefix + "viaduto-central-1"];
            List<(double X, double Y, double Z)> line = c1.Decks[0].Line;
            Assert.That(line[0].X, Is.LessThan(-80));
            Assert.That(line[line.Count - 1].X, Is.LessThan(-80));
            Assert.That(line.OrderBy(p => Math.Abs(p.Z)).First().X, Is.EqualTo(103).Within(8));
            Assert.That(c1.Clearance.Deck.Count, Is.EqualTo(c1.Clearance.DeckXs.Count));
            Assert.That(c1.Clearance.DeckXs[0], Is.LessThan(-80));
            // The same piece's piers stand on the same side as its deck.
            Assert.That(c1.Clearance.Solids.Count(s => s.X < -30), Is.GreaterThan(5));

            // Central 3 is straight (133.7 degrees for 6 km): its deck stays on the axis.
            AssetDefinition c3 = Assets()[Prefix + "viaduto-central-3"];
            Assert.That(c3.Decks[0].Line.All(p => Math.Abs(p.X) < 2), Is.True);
        }

        [Test]
        public void TheMainBridgeKeepsClearOfItsPylonsAndUnderItsDeck()
        {
            ClearanceSpec c = Assets()[Prefix + "ponte-principal"].Clearance;
            // Two H-shaped pylons of two legs each, 147.45 m high and 420 m apart (the main span), the legs splayed out to
            // feet 30 m from the axis on a wall 79 m long (#1705), clear of the 30 m wide deck.
            var legs = c.Solids.Where(s => s.Top > 140).ToList();
            Assert.That(legs.Count, Is.EqualTo(4));
            Assert.That(legs.All(s => Math.Abs(s.Top - 147.45) < 0.01), Is.True);
            Assert.That(legs.All(s => Math.Abs(s.X) - s.HalfX > 15 && Math.Abs(Math.Abs(s.X) + s.HalfX - 30) < 1), Is.True);
            Assert.That(c.Solids.Count(s => Math.Abs(s.Top - 8.5) < 0.01 && Math.Abs(s.HalfX - 39.5) < 0.5), Is.EqualTo(2), "their walls");
            double north = legs.Where(s => s.Z < 0).Average(s => s.Z), south = legs.Where(s => s.Z > 0).Average(s => s.Z);
            Assert.That(south - north, Is.EqualTo(420).Within(1));
            // Over the channel the underside, 2.6 m under the road, leaves 47 m at high water (3.3 m).
            Assert.That(c.Deck.Max(p => p.Underside) - 3.3, Is.EqualTo(47).Within(0.3));
        }

        [Test]
        public void EachSideSpanStandsOnThreePierLines()
        {
            // 72 and 70.6 m out from each pylon and then the end (#1705): two shafts in each line, on one low pile cap.
            ClearanceSpec c = Assets()[Prefix + "ponte-principal"].Clearance;
            var shafts = c.Solids.Where(s => s.Top > 30 && s.Top < 140).ToList();
            Assert.That(shafts.Count, Is.EqualTo(12));
            Assert.That(shafts.All(s => s.HalfX < 2.6 && s.HalfZ < 2.6), Is.True, "a shaft's box, not the whole line's");
            double[] lines = shafts.Select(s => Math.Abs(s.Z) - 210).OrderBy(z => z).ToArray();
            double[] real = { 72, 142.6, 203 };
            for (int i = 0; i < lines.Length; i++)
            {
                Assert.That(lines[i], Is.EqualTo(real[i / 4]).Within(0.1));
            }

            Assert.That(c.Solids.Count(s => s.Top < 3.5 && s.HalfZ < 6), Is.EqualTo(6), "their pile caps");
        }

        [Test]
        public void TheSouthViaductStandsOnRowsOfFourRoundColumns()
        {
            // Four columns in every line, 2.0 m across in the river's fifteen lines and 1.8 m beyond (#1705), each box its own.
            Dictionary<string, AssetDefinition> a = Assets();
            var first = a[Prefix + "viaduto-sul-1"].Clearance.Solids;
            var second = a[Prefix + "viaduto-sul-2"].Clearance.Solids;
            Assert.That(first.Count, Is.EqualTo(43 * 4));
            Assert.That(second.Count, Is.EqualTo(44 * 4));
            Assert.That(first.Count(s => Math.Abs(s.HalfX - 1.0) < 0.001 && Math.Abs(s.HalfZ - 1.0) < 0.001), Is.EqualTo(60));
            Assert.That(first.Skip(60).Concat(second).All(s => Math.Abs(s.HalfX - 0.9) < 0.001 && Math.Abs(s.HalfZ - 0.9) < 0.001), Is.True);
        }
    }
}
