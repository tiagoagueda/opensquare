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
    }
}
