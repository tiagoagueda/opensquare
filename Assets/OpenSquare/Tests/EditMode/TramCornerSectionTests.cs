using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The cross-sections the city import builds for Lisbon's tram track (#1257; see
    /// <see cref="TramCornerFixtureTests"/>). Edit mode only: the sections are not in the Unity-free build.
    /// </summary>
    public class TramCornerSectionTests
    {
        static readonly Vector2 Min = new Vector2(-150f, -150f), Max = new Vector2(150f, 150f);

        static OsmStreetOptions Options => new OsmStreetOptions { RailRules = RailRules.Default() };

        [Test]
        public void TheCornersTrackIsBuiltAt900mm()
        {
            OsmStreetNetwork n = OsmStreetNetwork.Load(TramCornerFixtureTests.FixturePath(),
                TramCornerFixtureTests.CornerLatitude, TramCornerFixtureTests.CornerLongitude, Min, Max, false, Options);
            var track = n.Pieces.Where(p => p.Profile?.Highway == OsmStreetNetwork.TramHighway).ToList();
            Assert.That(track, Is.Not.Empty);
            foreach (OsmStreetPiece piece in track)
            {
                CrossSection section = new OsmStreetSections().For(piece.Profile);
                Assert.That(section.Network, Is.EqualTo(TrackNetwork.Tram), "tram track of its own, not a railway (#1327)");
                Assert.That(section.TrackGaugeMm, Is.EqualTo(RailRules.LisbonGaugeMm));
            }
        }

        /// <summary>A 200 m street with a 900 mm tram way on its own nodes: the tram runs in the street.</summary>
        static OsmStreetNetwork StreetWithTram()
        {
            var xml = new StringBuilder("<osm version=\"0.6\">");
            for (int i = 0; i < 5; i++)
            {
                double lon = TramCornerFixtureTests.CornerLongitude + (i - 2) * 0.0006;
                xml.AppendFormat(CultureInfo.InvariantCulture, "<node id=\"{0}\" lat=\"{1}\" lon=\"{2}\"/>", i + 1, TramCornerFixtureTests.CornerLatitude, lon);
            }

            string nds = string.Concat(Enumerable.Range(1, 5).Select(i => $"<nd ref=\"{i}\"/>"));
            xml.Append("<way id=\"10\">" + nds + "<tag k=\"highway\" v=\"tertiary\"/><tag k=\"name\" v=\"Rua Teste\"/></way>");
            xml.Append("<way id=\"11\">" + nds + "<tag k=\"railway\" v=\"tram\"/><tag k=\"gauge\" v=\"900\"/><tag k=\"electrified\" v=\"contact_line\"/><tag k=\"voltage\" v=\"600\"/></way>");
            xml.Append("</osm>");
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml.ToString()));
            return OsmStreetNetwork.Read(stream, TramCornerFixtureTests.CornerLatitude, TramCornerFixtureTests.CornerLongitude, Min, Max, false, Options);
        }

        [Test]
        public void ATramWayAlongAStreetIsFoldedIntoIt()
        {
            OsmStreetNetwork n = StreetWithTram();
            Assert.That(n.Pieces.Where(p => p.Profile?.Name == "Rua Teste").All(p => p.Profile.Tram), Is.True, "the street carries the tram");
            foreach (OsmStreetPiece piece in n.Pieces.Where(p => p.Profile?.Name == "Rua Teste"))
            {
                Assert.That(OsmStreetSections.Make(piece.Profile).Lanes.Any(l => l.Type == LaneType.LightRail), Is.True, "tram track in the street");
            }
        }

        [Test]
        public void AFoldedStreetKeepsItsTramWaysGauge()
        {
            foreach (OsmStreetPiece piece in StreetWithTram().Pieces.Where(p => p.Profile?.Name == "Rua Teste"))
            {
                Assert.That(OsmStreetSections.Make(piece.Profile).TrackGaugeMm, Is.EqualTo(RailRules.LisbonGaugeMm));
            }
        }
    
        [Test]
        public void TheLisbonCornerIsLaidAsOneCurveForTheHillTramOnly()
        {
            // #1258 on the #1257 fixture: the pieces that meet at the corner node, with the import's sections, through the
            // lane network. The 900 mm track turns there as one curve no tighter than its gauge's street curve (12 m once
            // #1260's figures are in; the real one is ~10.5 m), its arms cut back for it; the Lisbon two-axle car (10 m)
            // takes it, a tram needing 25 m does not.
            LaneNetwork n = OwnTramTrackTests.LisbonCorner(out float radius);
            Assert.That(radius, Is.GreaterThanOrEqualTo(TramCurves.MinRadius(RailRules.LisbonGaugeMm) * 0.97f), "one curve, no kink");
            Assert.That(radius, Is.LessThan(16f), "a tight street corner, as Lisbon's");

            var traffic = TrafficNetworkAdapter.Build(n).Network;
            var tightFor25 = OpenSquare.Simulation.Transport.BusService.TightTurns(traffic, 25f);
            var tightFor10 = OpenSquare.Simulation.Transport.BusService.TightTurns(traffic, 10f);
            // Not the turn from the west that shares the node, which no tram makes: see LisbonCorner.
            // Traffic takes a tram's turn to be as wide as its track is laid, never less than it is drawn (#1272).
            var corner = traffic.Turns.Where(t => t.TrackRadius >= radius && t.TrackRadius < 25f).ToList();
            Assert.That(corner.Count, Is.EqualTo(1), "the corner's curve is in the traffic");
            Assert.That(tightFor10 == null || !corner.Any(t => tightFor10.Contains(t.Id)), Is.True, "the Lisbon two-axle car takes the corner");
            Assert.That(tightFor25, Is.Not.Null.And.Member(corner[0].Id), "a tram needing 25 m is kept off it");
        }
    }
}
