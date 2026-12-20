using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The Lisbon tram corner fixture (#1257, plan #1256): R. Vítor Cordon and R. dos Duques de Bragança, where
    /// 900 mm track turns 90° in a narrow, steep street on setts. The fixture is a cut of OpenStreetMap
    /// (<c>Fixtures/lisbon-vitor-cordon.osm</c>, made by <c>Tools/fixtures/osm_corner.py</c>). These tests say what
    /// the real track does there and what the city import makes of it today, so the tram work after it (#1258 tight
    /// corners, #1260 gauges) has a fixed case to measure against. Free of Unity.
    /// </summary>
    public class TramCornerFixtureTests
    {
        /// <summary>The corner: where the tram turns from R. Vítor Cordon into R. dos Duques de Bragança.</summary>
        public const double CornerLatitude = 38.70796, CornerLongitude = -9.14205;

        public const string FixtureName = "lisbon-vitor-cordon.osm";

        const double MetresPerDegree = 111320.0;

        /// <summary>The fixture's path, found from the test's folder or the working folder upwards.</summary>
        public static string FixturePath(string name = FixtureName)
        {
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "OpenSquare", "Tests", "EditMode", "Fixtures", name);
                    if (File.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail(name + " not found");
            return null;
        }

        /// <summary>A node's place in metres from the corner, x east and y north.</summary>
        static Vector2 Metres(double lat, double lon) => new Vector2(
            (float)((lon - CornerLongitude) * MetresPerDegree * Math.Cos(CornerLatitude * Math.PI / 180.0)),
            (float)((lat - CornerLatitude) * MetresPerDegree));

        /// <summary>The fixture's working tram ways: their tags and their lines in metres from the corner.</summary>
        static List<(Dictionary<string, string> tags, List<Vector2> line)> TramWays()
        {
            XElement osm = XElement.Load(FixturePath());
            var nodes = osm.Elements("node").ToDictionary(
                n => (string)n.Attribute("id"),
                n => Metres(double.Parse((string)n.Attribute("lat"), CultureInfo.InvariantCulture), double.Parse((string)n.Attribute("lon"), CultureInfo.InvariantCulture)));
            var trams = new List<(Dictionary<string, string>, List<Vector2>)>();
            foreach (XElement way in osm.Elements("way"))
            {
                var tags = way.Elements("tag").ToDictionary(t => (string)t.Attribute("k"), t => (string)t.Attribute("v"));
                if (!tags.TryGetValue("railway", out string railway) || railway != "tram") continue;
                trams.Add((tags, way.Elements("nd").Select(nd => nodes[(string)nd.Attribute("ref")]).ToList()));
            }

            return trams;
        }

        /// <summary>The radius of the circle through three points, metres (infinity when they lie in a line).</summary>
        public static float Radius(Vector2 a, Vector2 b, Vector2 c)
        {
            float twiceArea = Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
            if (twiceArea < 1e-4f) return float.PositiveInfinity;
            return Vector2.Distance(a, b) * Vector2.Distance(b, c) * Vector2.Distance(c, a) / (2f * twiceArea);
        }

        /// <summary>
        /// The tightest curve of a line near the corner, metres: the least radius through three of its points at
        /// least <paramref name="spacing"/> metres apart, all within <paramref name="reach"/> of the corner.
        /// </summary>
        public static float LeastRadiusNearCorner(List<Vector2> line, float reach = 40f, float spacing = 3f)
        {
            float least = float.PositiveInfinity;
            for (int i = 0; i < line.Count; i++)
            {
                if (line[i].Length() > reach) continue;
                int j = i + 1;
                while (j < line.Count && Vector2.Distance(line[i], line[j]) < spacing) j++;
                int k = j + 1;
                while (k < line.Count && Vector2.Distance(line[j], line[k]) < spacing) k++;
                if (k >= line.Count || line[j].Length() > reach || line[k].Length() > reach) continue;
                least = Math.Min(least, Radius(line[i], line[j], line[k]));
            }

            return least;
        }

        /// <summary>How far a line turns between where it comes within <paramref name="reach"/> of the corner and where it leaves, degrees.</summary>
        public static float TurnNearCorner(List<Vector2> line, float reach = 40f)
        {
            int first = line.FindIndex(p => p.Length() <= reach), last = line.FindLastIndex(p => p.Length() <= reach);
            if (first < 0 || last - first < 2) return 0f;
            Vector2 a = line[Math.Min(first + 1, last)] - line[first], b = line[last] - line[Math.Max(last - 1, first)];
            double angle = Math.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b)) * 180.0 / Math.PI;
            return (float)Math.Abs(angle);
        }

        internal static OsmStreetNetwork Import() => OsmStreetNetwork.Load(FixturePath(), CornerLatitude, CornerLongitude,
            new Vector2(-150f, -150f), new Vector2(150f, 150f), false, new OsmStreetOptions { RailRules = RailRules.Default() });

        // ---------------------------------------------------------------- the real track

        [Test]
        public void TheCornersTrackIsLisbons900mmWiredTrack()
        {
            var trams = TramWays();
            Assert.That(trams, Is.Not.Empty);
            foreach ((Dictionary<string, string> tags, _) in trams)
            {
                Assert.That(tags["gauge"], Is.EqualTo("900"), "Lisbon's trams run on 900 mm track");
                Assert.That(tags["voltage"], Is.EqualTo("600"), "under 600 V DC overhead wire");
            }
        }

        [Test]
        public void TheTrackTurnsARightAngleOnACurveOfAboutTenMetres()
        {
            // The branch into R. dos Duques de Bragança, as OSM draws it: a quarter turn whose tightest stretch is
            // about 10.5 m across three of its nodes, far tighter than the 25 m (18 m in depots) of standard-gauge
            // light rail. This is the curve #1258 must be able to lay.
            var corner = TramWays().Select(t => t.line).Where(line => line.Any(p => p.Length() < 15f)).ToList();
            Assert.That(corner, Is.Not.Empty, "a tram way passes the corner");
            float least = corner.Min(line => LeastRadiusNearCorner(line));
            Assert.That(least, Is.InRange(8f, 14f), "the turning track's tightest curve, metres");
            Assert.That(corner.Max(line => TurnNearCorner(line)), Is.InRange(70f, 110f), "it turns about a right angle");
            Assert.That(RailRules.Default().ServiceMinRadius(RailKind.LightRail, 900), Is.EqualTo(least).Within(0.1f),
                "the curve the rules let 900 mm tram track take is the one measured here (#1276)");
        }

        // ---------------------------------------------------------------- what the import makes of it

        /// <summary>A Bézier piece's points, every <paramref name="steps"/>th of the way along.</summary>
        static List<Vector2> Sampled(OsmStreetPiece p, int steps = 32)
        {
            var points = new List<Vector2>(steps + 1);
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps, u = 1f - t;
                points.Add(u * u * u * p.A + 3f * u * u * t * p.B + 3f * u * t * t * p.C + t * t * t * p.D);
            }

            return points;
        }

        /// <summary>The corner node: where R. Vítor Cordon's pieces and R. dos Duques de Bragança's meet.</summary>
        internal static Vector2 CornerNode(OsmStreetNetwork n)
        {
            Vector2[] cordon = n.Pieces.Where(p => p.Profile?.Name == "Rua Vítor Cordon").SelectMany(p => new[] { p.A, p.D }).ToArray();
            Vector2[] braganca = n.Pieces.Where(p => p.Profile?.Name == "Rua dos Duques de Bragança").SelectMany(p => new[] { p.A, p.D }).ToArray();
            Vector2[] shared = cordon.Where(a => a.Length() < 30f && braganca.Any(b => Vector2.Distance(a, b) < 0.01f)).ToArray();
            Assert.That(shared, Is.Not.Empty, "the two streets meet within 30 m of the corner");
            return shared[0];
        }

        internal static bool AtNode(OsmStreetPiece p, Vector2 node) => Vector2.Distance(p.A, node) < 0.01f || Vector2.Distance(p.D, node) < 0.01f;

        [Test]
        public void TheTramWaysAreLaidAsTrackOfTheirOwnAtTheirGauge()
        {
            // The two tram ways (one a direction, oneway) do not keep within 4 m of one street for most of their
            // length, so they are not folded into the streets (#566); they are laid as light rail of their own
            // (#1120), single track, 900 mm, under 600 V wire. The streets themselves get no tram option.
            OsmStreetNetwork n = Import();
            List<OsmStreetPiece> track = n.Pieces.Where(p => p.Profile?.Highway == OsmStreetNetwork.TramHighway).ToList();
            Assert.That(track, Is.Not.Empty);
            foreach (OsmStreetPiece p in track)
            {
                Assert.That(p.Profile.Rail, Is.Not.Null);
                Assert.That(p.Profile.Rail.Kind, Is.EqualTo(RailKind.LightRail));
                Assert.That(p.Profile.Rail.Id, Does.Contain("900mm").And.Contain("600v"), "the gauge and the wire are kept");
            }

            Assert.That(n.Pieces.Where(p => p.Profile?.Name == "Rua Vítor Cordon").Any(p => p.Profile.Tram), Is.False,
                "R. Vítor Cordon gets no tram option of its own: the track lies over it");
        }

        [Test]
        public void TrackAndStreetsShareOneNodeAtTheCorner()
        {
            // Both tram ways pass through the node where the two streets meet (OSM shares it): one node joins the
            // four street arms and the track's four, as a level crossing does. #1258 decides what a tram corner
            // inside a street junction should be instead.
            OsmStreetNetwork n = Import();
            Vector2 node = CornerNode(n);
            int streetArms = n.Pieces.Count(p => p.Profile?.Rail == null && p.Profile?.Name != null && AtNode(p, node));
            int trackArms = n.Pieces.Count(p => p.Profile?.Highway == OsmStreetNetwork.TramHighway && AtNode(p, node));
            Assert.That(streetArms, Is.EqualTo(4), "a crossroads: R. Vítor Cordon both ways, R. dos Duques de Bragança both ways");
            Assert.That(trackArms, Is.EqualTo(4), "two tram ways, each in and out");
        }

        [Test]
        public void TheImportTurnsTheTrackAtTheNodeWithAKink()
        {
            // OSM draws the turn into R. dos Duques de Bragança as a ~10 m curve through the streets' node. The
            // import keeps only each piece's ends there (its OSM line simplified to two points), so the track
            // reaches the node heading one way and leaves it heading another: a kink of about 70°, the turn left
            // to the junction. The import still does (#1258 lays the curve in the junction instead, its arms cut
            // back: TramCornerSectionTests.TheLisbonCornerIsLaidAsOneCurveForTheHillTramOnly).
            OsmStreetNetwork n = Import();
            Vector2 node = CornerNode(n);
            float sharpest = 0f;
            foreach (IGrouping<long, OsmStreetPiece> way in n.Pieces.Where(p => p.Profile?.Highway == OsmStreetNetwork.TramHighway).GroupBy(p => p.WayId))
            {
                OsmStreetPiece arriving = way.FirstOrDefault(p => Vector2.Distance(p.D, node) < 0.01f);
                OsmStreetPiece leaving = way.FirstOrDefault(p => Vector2.Distance(p.A, node) < 0.01f);
                if (arriving == null || leaving == null) continue;
                Vector2 into = arriving.D - arriving.C, outOf = leaving.B - leaving.A;
                float kink = (float)Math.Abs(Math.Atan2(into.X * outOf.Y - into.Y * outOf.X, Vector2.Dot(into, outOf)) * 180.0 / Math.PI);
                sharpest = Math.Max(sharpest, kink);
                Assert.That(arriving.Points.Length, Is.EqualTo(2), "the piece into the node keeps only its ends");
            }

            Assert.That(sharpest, Is.InRange(55f, 90f), "the track turns at the node, degrees");
        }
    }
}
