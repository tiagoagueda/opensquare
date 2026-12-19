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
    
        [Test]
        public void TheLisbonCornerIsLaidAsOneCurveForTheHillTramOnly()
        {
            // #1258 on the #1257 fixture: the pieces that meet at the corner node, with the import's sections, through the
            // lane network. The 900 mm track turns there as one curve no tighter than its gauge's street curve (12 m once
            // #1260's figures are in; the real one is ~10.5 m), its arms cut back for it; the Lisbon two-axle car (10 m)
            // takes it, a tram needing 25 m does not.
            OsmStreetNetwork osm = TramCornerFixtureTests.Import();
            Vector2 node = TramCornerFixtureTests.CornerNode(osm);
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = new Unity.Mathematics.float3(node.X, 0f, node.Y) });
            ulong key = 1;
            foreach (OsmStreetPiece piece in osm.Pieces.Where(p => p.Profile != null && TramCornerFixtureTests.AtNode(p, node)))
            {
                CrossSection section = piece.Profile.Rail != null ? OsmStreetSections.MakeRail(piece.Profile.Rail, TrafficSides.Default) : OsmStreetSections.Make(piece.Profile);
                Unity.Mathematics.float3 F(Vector2 v) => new Unity.Mathematics.float3(v.X, 0f, v.Y);
                bool starts = Vector2.Distance(piece.A, node) < 0.01f;
                input.Nodes.Add(new NetworkInput.Node { Position = F(starts ? piece.D : piece.A) });
                int far = input.Nodes.Count - 1;
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = key++, Start = starts ? 0 : far, End = starts ? far : 0, Curve = new Bezier3(F(piece.A), F(piece.B), F(piece.C), F(piece.D)), Section = section,
                });
            }

            input.ShapeJunctions();
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            var corners = n.Turns.Where(t => t.Junction == 0 && n.Lanes[t.From].Type == LaneType.Rail && n.Lanes[t.To].Type == LaneType.Rail &&
                                             Unity.Mathematics.math.dot(Unity.Mathematics.math.normalizesafe(t.Curve.Direction(0f).xz),
                                                 Unity.Mathematics.math.normalizesafe(t.Curve.Direction(1f).xz)) < 0.7f).ToList();
            Assert.That(corners, Is.Not.Empty, "the turn into R. dos Duques de Bragança is joined");
            float radius = corners.Min(t => RailSections.MinRadius(t.Curve, 16));
            Assert.That(radius, Is.GreaterThanOrEqualTo(TramCurves.MinRadius(RailRules.LisbonGaugeMm) * 0.97f), "one curve, no kink");
            Assert.That(radius, Is.LessThan(16f), "a tight street corner, as Lisbon's");

            var traffic = TrafficNetworkAdapter.Build(n).Network;
            var tightFor25 = OpenSquare.Simulation.Transport.BusService.TightTurns(traffic, 25f);
            var tightFor10 = OpenSquare.Simulation.Transport.BusService.TightTurns(traffic, 10f);
            Assert.That(tightFor10 == null || !traffic.Turns.Any(t => tightFor10.Contains(t.Id) && t.TrackRadius <= radius + 0.5f), Is.True,
                "the Lisbon two-axle car takes the corner");
            Assert.That(tightFor25, Is.Not.Null.And.Not.Empty, "a tram needing 25 m is kept off it");
        }
    }
}
