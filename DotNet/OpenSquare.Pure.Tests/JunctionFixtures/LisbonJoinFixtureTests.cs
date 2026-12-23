using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// Joins the 78 km Lisbon run lost (#1238), on clips cut where they broke. The generic checks
    /// (<see cref="JunctionFixtureTests"/>, <see cref="TwoLevelFixtureTests"/>) run on these clips too.
    /// </summary>
    [TestFixture]
    public class LisbonJoinFixtureTests
    {
        /// <summary>The way a piece leaves its start, or its end: along its curve, or straight to its other end where the curve has no handle.</summary>
        static Vector2 Leaving(OsmStreetPiece piece, bool start)
        {
            Vector2 way = start ? piece.B - piece.A : piece.C - piece.D;
            if (way.LengthSquared() < 1e-6f) way = start ? piece.D - piece.A : piece.A - piece.D;
            return Vector2.Normalize(way);
        }

        /// <summary>The pieces that end within the import's snap of a place, each with the end that does.</summary>
        static List<(OsmStreetPiece Piece, bool Start)> EndsAt(ImportedJunction j, Vector2 at)
        {
            var ends = new List<(OsmStreetPiece, bool)>();
            foreach (OsmStreetPiece piece in j.SegmentPiece)
            {
                if (Vector2.Distance(piece.A, at) <= ImportedJunction.Snap) ends.Add((piece, true));
                else if (Vector2.Distance(piece.D, at) <= ImportedJunction.Snap) ends.Add((piece, false));
            }

            return ends;
        }

        /// <summary>
        /// Avenida Infante Dom Henrique at Moscavide: a one-lane tunnel link (way 216926430, 68 m) bends 20 degrees at its
        /// middle node and is cut in two there, and a link on the ground (ways 624924167 and 743625705) crosses over it at a
        /// glancing angle. By its direction alone the piece before the bend was taken for the link over the piece after it:
        /// the two were not joined, and two nodes stood on one place (dead-end-lost-join, road-cut-in-two 0 m apart).
        /// Waits for the clip <c>tunnel-link-bend-av-infante-d-henrique</c> (its row is in Tools/osm/junction_clips.tsv).
        /// </summary>
        [Test]
        public void ATunnelLinkCutAtABendUnderALinkIsJoinedToItself()
        {
            ImportedJunction j = ImportedJunction.Of("tunnel-link-bend-av-infante-d-henrique");
            OsmStreetPiece[] tunnel = j.SegmentPiece.Where(p => p.WayId == 216926430).ToArray();
            Assert.That(tunnel.Length, Is.GreaterThanOrEqualTo(2), "cut at its bend");

            int told = 0, byDirection = 0;
            foreach (OsmStreetPiece piece in tunnel.Where(p => p.Passes != null))
            foreach (OsmStreetPiece other in tunnel)
            {
                if (ReferenceEquals(piece, other)) continue;
                foreach (bool start in new[] { true, false })
                {
                    // The node between two pieces of the link, as this one finds it when the other is built first.
                    Vector2 end = start ? piece.A : piece.D;
                    bool otherStarts = Vector2.Distance(other.A, end) <= ImportedJunction.Snap;
                    if (!otherStarts && Vector2.Distance(other.D, end) > ImportedJunction.Snap) continue;
                    Vector2 way = Leaving(other, otherStarts);
                    told++;
                    if (ImportPasses.Find(piece.Passes, end, way, out _)) byDirection++;
                    Assert.That(ImportPasses.PassedAtNode(piece.Passes, piece.Joins, end, way), Is.False,
                        $"the link's own next piece at ({end.X:0},{end.Y:0}) is not the street over it");
                }
            }

            Assert.That(told, Is.GreaterThan(0), "a piece of the link passes under the link on the ground");
            Assert.That(byDirection, Is.GreaterThan(0), "what the clip was cut for: by its direction alone a piece of the link is taken for the street over it");
        }

        /// <summary>
        /// Avenida Infante Dom Henrique, two kilometres south: a signalised square of some twenty trunk links 4 to 12 m long
        /// round a 10 m loop, over the two tubes of the avenue's tunnel. Their junctions merge into one point a few
        /// decimetres from a tube's line, and every link ending there passes over that tube. The links that run as the
        /// tunnel does were taken for it by the others: seven roads met on three nodes (crossing-no-node, junction-all-out),
        /// and the audit saw a join OSM does not have (joined-not-in-osm, way 313194487).
        /// Waits for the clip <c>square-over-tunnel-av-infante-d-henrique</c> (its row is in Tools/osm/junction_clips.tsv).
        /// </summary>
        [Test]
        public void TheLinksOfASquareOverATunnelAreJoinedToEachOther()
        {
            ImportedJunction j = ImportedJunction.Of("square-over-tunnel-av-infante-d-henrique");

            // The square's merged junction: the end of way 313194487 where the most pieces end.
            List<(OsmStreetPiece Piece, bool Start)> ends = null;
            Vector2 at = default;
            foreach (OsmStreetPiece link in j.SegmentPiece.Where(p => p.WayId == 313194487))
            foreach (Vector2 end in new[] { link.A, link.D })
            {
                List<(OsmStreetPiece Piece, bool Start)> here = EndsAt(j, end);
                if (ends != null && here.Count <= ends.Count) continue;
                ends = here;
                at = end;
            }

            Assert.That(ends, Is.Not.Null, "way 313194487 is in the clip");
            Assert.That(ends.Count, Is.GreaterThanOrEqualTo(4), "the square's links meet on one point");
            Assert.That(ends.Any(e => e.Piece.Passes != null && e.Piece.Passes.Any(c => c.Over)), Is.True, "over the tunnel");

            int byDirection = 0;
            foreach ((OsmStreetPiece piece, bool _) in ends.Where(e => e.Piece.Passes != null))
            foreach ((OsmStreetPiece other, bool otherStarts) in ends)
            {
                if (ReferenceEquals(piece, other)) continue;
                Vector2 way = Leaving(other, otherStarts);
                if (ImportPasses.Find(piece.Passes, at, way, out _)) byDirection++;
                Assert.That(ImportPasses.PassedAtNode(piece.Passes, piece.Joins, at, way), Is.False,
                    $"way {other.WayId} is joined to way {piece.WayId} there, not the tunnel under it");
            }

            Assert.That(byDirection, Is.GreaterThan(0), "what the clip was cut for: by its direction alone a link is taken for the tunnel");

            // The audit sees no join there that OSM does not have.
            var joins = new FalseJoins();
            foreach (OsmStreetPiece piece in j.SegmentPiece) joins.Add(piece);
            float[] dx = ends.Select(e => Leaving(e.Piece, e.Start).X).ToArray(), dz = ends.Select(e => Leaving(e.Piece, e.Start).Y).ToArray();
            Assert.That(joins.At(at.X, at.Y, dx, dz, out long upper), Is.False, "joined-not-in-osm with way " + upper + " on top");
        }

        /// <summary>
        /// The Vasco da Gama Bridge's north viaduct at Sacavem, which a landmark carries. Slip road way 22935178 (124 m, a
        /// bridge of OSM layer 1) leaves the viaduct's collector lane 200 m from the deck's west end and turns away north.
        /// Its first point off the deck lay 120 m from that end, inside the reach the 91 m cut off gave it: the import
        /// started it at the deck's end, 120 m on, and it doubled back from there (refused: a curve of no radius, the
        /// road cut in two). It is joined to the deck's side where it leaves the deck's line.
        /// Waits for the clip <c>landmark-deck-side-exit-pvg-sacavem</c> (its row is in Tools/osm/junction_clips.tsv).
        /// </summary>
        [Test]
        public void ASlipRoadOffALandmarksDeckFarFromItsEndsIsJoinedAtTheDecksSide()
        {
            // Not the shared import: the decks move and mark its pieces.
            ImportedJunction j = ImportedJunction.Without("landmark-deck-side-exit-pvg-sacavem", 0);

            // The deck as the tests of its end have it (TwoLevelRoomTests, clip landmark-deck-end-a1-sacavem): 480 m from its west end.
            Vector2 west = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude, -9.1060865, 38.7859564);
            Vector2 east = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude, -9.1005583, 38.7864631);
            Vector2 outward = Vector2.Normalize(west - east);
            var deck = new DeckEnds.Line { Network = DeckNetwork.Road, Reach = 21 };
            deck.Points.Add((west.X, 40, west.Y));
            deck.Points.Add((east.X, 41, east.Y));
            var decks = new[] { deck };
            var ends = new List<DeckEnd> { new DeckEnd(0, true, DeckNetwork.Road, west.X, 40, west.Y, outward.X, outward.Y, 0) };
            OsmDeckJoins.Mark(j.Streets.Pieces, decks, ends, _ => DeckNetwork.Road, (x, z) => 0);

            // The slip road's first piece: the one that starts where OSM has it leave the collector lane (node 3508431338).
            Vector2 leaves = OsmStreetNetwork.Project(j.CentreLatitude, j.CentreLongitude, -9.1037596, 38.7863336);
            OsmStreetPiece[] slip = j.Streets.Pieces.Where(p => p.WayId == 22935178 && p.Profile != null).ToArray();
            OsmStreetPiece first = slip.Single(p => Vector2.Distance(p.A, leaves) < 3f);
            Assert.That(first.OnDeck, Is.False, "the deck does not carry it");

            DeckEnds.Fit fit = OsmDeckJoins.Fit(first, DeckNetwork.Road, decks, ends, (x, z) => 0);
            Assert.That(fit.Points, Is.Not.Null);
            Assert.That(fit.Cut, Is.True, "its start is on the deck: cut off");
            Assert.That(fit.StartEnd, Is.EqualTo(-1), "not tied to the deck's end, which it never runs to");
            Assert.That(fit.StartOn.HasValue, Is.True, "joined to the deck's side");
            var on = new Vector2((float)fit.StartOn.Value.X, (float)fit.StartOn.Value.Z);
            Assert.That(Vector2.Distance(on, leaves), Is.LessThan((float)deck.Reach), "where it leaves the deck");
            Assert.That(Vector2.Distance(on, west), Is.GreaterThan(150f), "far from the deck's end");
            Assert.That(System.Math.Abs(Vector2.Dot(on - west, new Vector2(-outward.Y, outward.X))), Is.LessThan(0.01f), "on the deck's line");
            Assert.That(fit.StartOn.Value.Y, Is.InRange(40.0, 41.0), "at the deck's height there");
            Assert.That(fit.Points[0], Is.EqualTo((fit.StartOn.Value.X, fit.StartOn.Value.Z)));

            // It runs on the way OSM has it go, and never back along the deck.
            Vector2 way = Vector2.Normalize(first.D - first.A);
            for (int i = 1; i < fit.Points.Count; i++)
            {
                var step = new Vector2((float)(fit.Points[i].X - fit.Points[i - 1].X), (float)(fit.Points[i].Z - fit.Points[i - 1].Z));
                Assert.That(Vector2.Dot(Vector2.Normalize(step), way), Is.GreaterThan(0.8f), $"step {i} of the fitted line");
            }

            Assert.That(Vector2.Distance(new Vector2((float)fit.Points[fit.Points.Count - 1].X, (float)fit.Points[fit.Points.Count - 1].Z), first.D), Is.LessThan(0.01f),
                "its other end stays where it was");

            // What it was: by the reach alone its start was put 100 m and more from where it leaves the deck.
            var line = new List<(double X, double Z)>();
            foreach (Vector2 p in first.Points ?? new[] { first.A, first.D }) line.Add((p.X, p.Y));
            DeckEnds.Fit old = DeckEnds.FitApproach(line, DeckNetwork.Road, elevated: true, decks, ends, DeckEnds.ImportRadius, (x, z) => 0);
            Assert.That(old.StartOn.HasValue, Is.False);
            Assert.That(Vector2.Distance(new Vector2((float)old.Points[0].X, (float)old.Points[0].Z), on), Is.GreaterThan(50f), "what the clip was cut for");

            // The rest of the slip road is off the deck: as mapped.
            foreach (OsmStreetPiece piece in slip.Where(p => !ReferenceEquals(p, first)))
            {
                Assert.That(OsmDeckJoins.Fit(piece, DeckNetwork.Road, decks, ends, (x, z) => 0).Changed, Is.False, "a later piece of way 22935178");
            }
        }
    }
}
