using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// Joins OSM has that the wave 1 motorway run lost (#1248), on the clips cut where they broke: the street network
    /// gives the road editor no piece it must refuse at them. The generic checks (<see cref="JunctionFixtureTests"/>)
    /// run on these clips too: every join kept, a turn in and out of every lane, every route OSM joins found.
    /// </summary>
    [TestFixture]
    public class LostJoinFixtureTests
    {
        /// <summary>
        /// The 2a Circular's tunnel at Campo Grande (way 95409013): sunk under the streets it crosses, it lands on the
        /// ground at its start, and its last crossing is a metre before it meets the next tunnel. Cut there, its last
        /// piece was 1.3 m long, the road editor refused it as too short, and the tunnels were not joined.
        /// </summary>
        [Test]
        public void ATunnelLandingLeavesNoPieceTooShortToBuild()
        {
            ImportedJunction j = ImportedJunction.Of("landing-tunnel-2circ-campo-grande");
            OsmStreetPiece[] tunnel = j.Streets.Pieces.Where(p => p.WayId == 95409013).ToArray();
            Assert.That(tunnel, Is.Not.Empty);
            Assert.That(tunnel.Min(p => p.ChordLength), Is.GreaterThanOrEqualTo(OsmStreetNetwork.MinPiece), "no piece the road editor refuses as too short");
            Assert.That(j.Streets.Landings, Is.GreaterThan(0), "it still lands");

            OsmStreetPiece next = j.Streets.Pieces.Single(p => p.WayId == 95408947 && p.Index == 0);
            Assert.That(tunnel.Any(p => System.Numerics.Vector2.Distance(p.D, next.A) < 0.01f), Is.True, "it runs on into the next tunnel");
        }

        /// <summary>
        /// The Eixo Norte-Sul at Lumiar: a two-lane trunk link (way 22278071, 52 m) from the end of a flyover to a 9 m
        /// bridge over another link. Brought down to the ground between them, its first and last pieces climbed a whole
        /// level in under 22 m (42 %), the last was refused, and 82 routes of the wave 1 run broke there. It stays up.
        /// </summary>
        [Test]
        public void ALinkBetweenTwoFlyoversStaysUp()
        {
            ImportedJunction j = ImportedJunction.Of("flyovers-link-eixo-ns-lumiar");
            OsmStreetPiece[] link = j.Streets.Pieces.Where(p => p.WayId == 22278071).ToArray();
            Assert.That(link, Is.Not.Empty);
            Assert.That(link.All(p => p.Lifted && p.StartLevel == 1 && p.EndLevel == 1), Is.True, "up at the flyovers' level end to end");
            Assert.That(j.Streets.KeptUp, Is.GreaterThan(0));
            Assert.That(j.Streets.Pieces.Where(p => p.WayId == 22278082).All(p => p.StartLevel == 0 && p.EndLevel == 0), Is.True,
                "the link the bridge passes over stays on the ground");
        }

        /// <summary>
        /// The Eixo Norte-Sul at Lumiar (#1211, #1215): a five-lane trunk link on the ground (ways 29992982 and 1033624743)
        /// passes under both carriageways of the 2a Circular, each a viaduct that lands just beyond it. Each landing was cut
        /// at its crossing with the link, on the link's line: the eastbound ramp's top lay on a point of the link, and the
        /// road editor joined them there (its snap is flat); the westbound's lay 1.2 m from the link's join of its two ways,
        /// and the audit's map of OSM's roads made one place of four arms of them. 73 routes of the wave 2 run broke there.
        /// The ramps top out clear of the link, and every route OSM joins in the clip is found.
        /// </summary>
        [Test]
        public void LandingsOverALinkMakeNoJoinWithIt()
        {
            ImportedJunction j = ImportedJunction.Of("landings-link-eixo-ns-lumiar");
            long[] link = { 29992982, 1033624743 };
            long[] circular = { 22875284, 22278073 };
            OsmStreetPiece[] linkPieces = j.Streets.Pieces.Where(p => link.Contains(p.WayId)).ToArray();
            Assert.That(linkPieces.All(p => p.StartLevel == 0 && p.EndLevel == 0), Is.True, "the link stays on the ground");
            foreach (OsmStreetPiece ramp in j.Streets.Pieces.Where(p => circular.Contains(p.WayId) && p.EdgeStartLevel != p.EdgeEndLevel))
            {
                Vector2 top = ramp.EdgeStartLevel > ramp.EdgeEndLevel ? ramp.EdgeStart : ramp.EdgeEnd;
                float off = linkPieces.SelectMany(p => p.Points.Zip(p.Points.Skip(1), (a, b) => OsmStreetNetwork.DistanceToSegment(top, a, b))).Min();
                Assert.That(off, Is.GreaterThan(1.5f), "way " + ramp.WayId + "'s ramp tops out off the link, not on it");
                foreach (OsmStreetPiece p in linkPieces)
                {
                    Assert.That(Vector2.Distance(top, p.A), Is.GreaterThan(1.5f), "no end of the link at the top of way " + ramp.WayId + "'s ramp");
                    Assert.That(Vector2.Distance(top, p.D), Is.GreaterThan(1.5f), "no end of the link at the top of way " + ramp.WayId + "'s ramp");
                }
            }

            Assert.That(j.Streets.Landings, Is.EqualTo(2), "both carriageways still land");
            Assert.That(j.MissingRoutes(out int joined), Is.Empty);
            Assert.That(joined, Is.GreaterThan(0));
        }
    }
}
