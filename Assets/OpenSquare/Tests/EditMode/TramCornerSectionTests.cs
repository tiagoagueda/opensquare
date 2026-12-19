using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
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
                RailCrossSection rail = RailSections.RailOf(OsmStreetSections.MakeRail(piece.Profile.Rail, TrafficSides.Default));
                Assert.That(rail.Strips.Where(s => s.IsTrack).Select(s => s.GaugeMm), Is.All.EqualTo(RailRules.LisbonGaugeMm));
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

        [Test, Ignore("#1260: a 900 mm tram way folded into its street is built as standard-gauge track; the gauge is lost")]
        public void AFoldedStreetKeepsItsTramWaysGauge()
        {
            foreach (OsmStreetPiece piece in StreetWithTram().Pieces.Where(p => p.Profile?.Name == "Rua Teste"))
            {
                Assert.That(OsmStreetSections.Make(piece.Profile).TrackGaugeMm, Is.EqualTo(RailRules.LisbonGaugeMm));
            }
        }
    }
}
