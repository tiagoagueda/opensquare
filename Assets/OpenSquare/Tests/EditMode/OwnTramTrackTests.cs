using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>OpenStreetMap's tram ways off the street, laid as tram track of their own rather than as a railway (#1327).</summary>
    public class OwnTramTrackTests
    {
        [SetUp]
        public void SetUp()
        {
            RailRules.Current = RailRules.Default();
            RailPresets.ResetToBuiltIn();
        }

        [TearDown]
        public void TearDown()
        {
            RailRules.Current = null;
            RailPresets.ResetToBuiltIn();
        }

        static OsmStreetProfile Way(params string[] tags)
        {
            var map = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) map[tags[i]] = tags[i + 1];
            return OsmStreetNetwork.RailProfile(map, new OsmStreetOptions { RailRules = RailRules.Default() });
        }

        static CrossSection Laid(OsmStreetProfile profile, TrafficSides? sides = null) =>
            new OsmStreetSections { RailSides = sides ?? TrafficSides.Default }.For(profile);

        static LaneDirection[] Tracks(CrossSection section) => section.Lanes.Where(l => l.Type == LaneType.LightRail).Select(l => l.Direction).ToArray();

        [Test]
        public void OnlyTheTrackTheImportLaidCountsAsImported()
        {
            // #1319: the exemption from the tram grade limit stays on the imported track, and only there.
            CrossSection plain = RoadPresets.Get(RoadPresets.TramStreet), imported = plain.WithMappedTracks(true);
            int Mapped(CrossSection s) => s.Lanes.Count(l => l.Mapped);
            Assert.That((Mapped(plain), Mapped(imported)), Is.EqualTo((0, 2)));
            Assert.That(Mapped(imported.Mirrored()), Is.EqualTo(2));
            Assert.That(Mapped(Laid(Way("railway", "tram"))), Is.EqualTo(1));

            // The player rebuilds an imported street: its track stays imported, in another surface too;
            // track laid in one that had none, pasted there, or taken out and laid again does not.
            Assert.That(Mapped(imported.WithMappedTracksOf(imported)), Is.EqualTo(2));
            Assert.That(Mapped(imported.WithTramTracks(true, Surface.Grass).WithMappedTracksOf(imported)), Is.EqualTo(2));
            Assert.That(Mapped(imported.WithMappedTracksOf(plain)), Is.Zero);
            Assert.That(Mapped(imported.WithTramTracks(false).WithTramTracks(true).WithMappedTracksOf(imported)), Is.Zero);

            // It changes nothing in what the road is or costs.
            Assert.That(imported.Lanes, Is.EqualTo(plain.Lanes));
        }

        [Test]
        public void ATramWayIsTramTrackAndLightRailARailway()
        {
            CrossSection tram = Laid(Way("railway", "tram"));
            Assert.That(tram.Network, Is.EqualTo(TrackNetwork.Tram));
            Assert.That(tram.Validate(), Is.Empty);
            Assert.That(tram.TrackGaugeMm, Is.EqualTo(RailRules.StandardGaugeMm));
            Assert.That((tram.Overhead & OverheadWires.TramCatenary) != 0, Is.True);
            Assert.That(Laid(Way("railway", "light_rail")).Network, Is.EqualTo(TrackNetwork.Rail), "stations, signals and level crossings: trams run on onto it");
        }

        [Test]
        public void OneTrackRunsAsItIsMapped()
        {
            Assert.That(Tracks(Laid(Way("railway", "tram"))), Is.EqualTo(new[] { LaneDirection.Both }));
            Assert.That(Tracks(Laid(Way("railway", "tram", "oneway", "yes"))), Is.EqualTo(new[] { LaneDirection.Forward }));
            Assert.That(Tracks(Laid(Way("railway", "tram", "oneway", "-1"))), Is.EqualTo(new[] { LaneDirection.Backward }));
            Assert.That(Tracks(Laid(Way("railway", "tram", "railway:preferred_direction", "forward"))), Is.EqualTo(new[] { LaneDirection.Forward }));
            Assert.That(Tracks(Laid(Way("railway", "tram", "oneway", "no", "railway:preferred_direction", "forward"))), Is.EqualTo(new[] { LaneDirection.Both }));
        }

        [Test]
        public void AOneWayTrackKeepsItsWayWhereTramsRunOnTheOtherSideOfTheRoads()
        {
            TrafficSides sides = TrafficSides.Default;
            sides.Tram = TrafficSide.Left;
            var input = new NetworkInput { Side = sides.Road, TramSide = sides.Tram };
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(0f, 0f, 0f) });
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(200f, 0f, 0f) });
            input.Segments.Add(new NetworkInput.Segment
            {
                Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(new float3(0f, 0f, 0f), new float3(200f, 0f, 0f)),
                Section = Laid(Way("railway", "tram", "oneway", "yes"), sides),
            });
            input.ShapeJunctions();
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            NetLane lane = n.Lanes.Single(l => l.Type == LaneType.LightRail);
            Assert.That(lane.Curve.D.x, Is.GreaterThan(lane.Curve.A.x), "eastwards, as OpenStreetMap has it");
        }

        [TestCase("grass", Surface.Grass)]
        [TestCase("gravel", Surface.Ballast)]
        [TestCase("concrete:lanes", Surface.Concrete)]
        [TestCase("asphalt", Surface.Asphalt)]
        public void TheTrackLiesInTheWaysSurface(string tag, Surface surface)
        {
            CrossSection section = Laid(Way("railway", "tram", "surface", tag));
            Assert.That(section.Lanes.Where(l => l.Type == LaneType.LightRail).Select(l => l.Surface), Is.All.EqualTo(surface));
            Assert.That(section.Validate(), Is.Empty);
        }

        [Test]
        public void AGuidedTrackHasItsRailAndWidth()
        {
            CrossSection section = Laid(Way("railway", "tram", "guide_rail", "centre"));
            Assert.That(CentralRail.Is(section.TrackGaugeMm), Is.True);
            Assert.That(section.Lanes.Single(l => l.Type == LaneType.LightRail).Width, Is.EqualTo(CentralRail.LaneMetres));
            Assert.That(section.Validate(), Is.Empty);
        }

        /// <summary>The lanes of the #1257 fixture's corner with the import's sections, and the curve of the line's turn there, metres.</summary>
        internal static LaneNetwork LisbonCorner(out float radius)
        {
            OsmStreetNetwork osm = TramCornerFixtureTests.Import();
            Vector2 node = TramCornerFixtureTests.CornerNode(osm);
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(node.X, 0f, node.Y) });
            ulong key = 1;
            foreach (OsmStreetPiece piece in osm.Pieces.Where(p => p.Profile != null && TramCornerFixtureTests.AtNode(p, node)))
            {
                CrossSection section = new OsmStreetSections().For(piece.Profile);
                float3 F(Vector2 v) => new float3(v.X, 0f, v.Y);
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
            var corners = n.Turns.Where(t => t.Junction == 0 && n.Lanes[t.From].Type == LaneType.LightRail && n.Lanes[t.To].Type == LaneType.LightRail &&
                                             math.dot(math.normalizesafe(t.Curve.Direction(0f).xz),
                                                 math.normalizesafe(t.Curve.Direction(1f).xz)) < 0.7f).ToList();
            Assert.That(corners, Is.Not.Empty, "the turn into R. dos Duques de Bragança is joined");
            // OpenStreetMap's two one-way ways share the node, so the track from the west may turn there too, which no tram does: its arm
            // is 11 m, too short for the curve, and the vehicles' curve limit keeps them off it. The curve judged is the real one's.
            radius = corners.Max(t => RailSections.MinRadius(t.Curve, 16));
            return n;
        }

        [Test]
        public void OwnTrackTurnsTheLisbonCornerOnOneCurve()
        {
            // Two tram tracks of their own meet the corner's streets: the real line's turn is one curve of about its 10.5 m.
            LisbonCorner(out float radius);
            Assert.That(radius, Is.GreaterThanOrEqualTo(TramCurves.MinRadius(RailRules.LisbonGaugeMm) * 0.97f), "one curve, no kink");
            Assert.That(radius, Is.LessThan(16f), "a tight street corner, as Lisbon's");
        }

        [Test]
        public void TwoOneWayTracksAreOneDoubleLineKeepingItsSide()
        {
            const string osm = @"<osm version=""0.6"">
  <node id=""1"" lat=""0"" lon=""-0.002""/><node id=""2"" lat=""0"" lon=""0.002""/>
  <node id=""3"" lat=""0.000027"" lon=""-0.002""/><node id=""4"" lat=""0.000027"" lon=""0.002""/>
  <way id=""1""><nd ref=""1""/><nd ref=""2""/><tag k=""railway"" v=""tram""/><tag k=""oneway"" v=""yes""/></way>
  <way id=""2""><nd ref=""4""/><nd ref=""3""/><tag k=""railway"" v=""tram""/><tag k=""oneway"" v=""yes""/></way>
</osm>";
            OsmStreetNetwork n = OsmStreetNetwork.Read(new MemoryStream(Encoding.UTF8.GetBytes(osm)), 0, 0, new Vector2(-1000, -1000), new Vector2(1000, 1000), false,
                new OsmStreetOptions { RailRules = RailRules.Default() });
            CrossSection section = Laid(n.Pieces.Single().Profile);
            Assert.That(Tracks(section), Is.EqualTo(new[] { LaneDirection.Backward, LaneDirection.Forward }));
            Assert.That(section.Id, Is.EqualTo(RoadPresets.TramTrackBallast), "faster than a track on grass, and no surface tag");
            TrafficSides left = TrafficSides.Default;
            left.Road = left.Tram = TrafficSide.Left;
            Assert.That(Tracks(Laid(n.Pieces.Single().Profile, left)), Is.EqualTo(new[] { LaneDirection.Forward, LaneDirection.Backward }));
        }
    }
}
