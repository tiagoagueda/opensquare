using System.Linq;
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
    }
}
