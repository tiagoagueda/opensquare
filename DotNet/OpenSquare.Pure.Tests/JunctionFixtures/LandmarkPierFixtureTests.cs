using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// The Eixo Norte-Sul under the Águas Livres Aqueduct at Campo Grande (#1212, #1246; clip
    /// pier-bridge-2circ-campo-grande). The wave 2 run refused the southbound trunk (way 26557300) for a pier and its
    /// northbound slip road (way 236957784, layer 1) for its bridge: the aqueduct's modelled piers 18 and 19, spaced by
    /// estimate, stood on them (0.8 m and 6.7 m from their centre lines), where the real road passes between the real
    /// piers. 279 routes broke there. The road editor now builds a city import's piece through a landmark's pier as
    /// mapped (RoadNetworkEditor.ImportLandmarks.cs, tested in OsmImportLandmarkPierTests). Without the road editor,
    /// this checks what that leaves to the street network: both ways are pieces, joined where OSM joins them, and every
    /// lane in reaches every place OSM's roads reach (the generic checks of <see cref="JunctionFixtureTests"/> run on
    /// the clip too).
    /// </summary>
    [TestFixture]
    public class LandmarkPierFixtureTests
    {
        const string Clip = "pier-bridge-2circ-campo-grande";
        const long Southbound = 26557300, SlipRoad = 236957784, Northbound = 10073097, NorthboundOn = 236957861, SouthboundOn = 22278086;

        /// <summary>OSM's nodes: where the slip road meets the northbound trunk, and where the southbound trunk goes on.</summary>
        const long SlipRoadEnd = 82779675, SouthboundEnd = 82779413;

        [Test]
        public void TheRoadsUnderTheAqueductArePiecesJoinedAsOsmJoinsThem()
        {
            ImportedJunction j = ImportedJunction.Of(Clip);
            OsmStreetPiece[] south = j.Streets.Pieces.Where(p => p.WayId == Southbound).ToArray();
            OsmStreetPiece[] slip = j.Streets.Pieces.Where(p => p.WayId == SlipRoad).ToArray();
            Assert.That(south, Is.Not.Empty, "the southbound trunk");
            Assert.That(slip, Is.Not.Empty, "the slip road");
            Assert.That(slip.All(p => !p.Tunnel), Is.True, "the slip road is not sunk");

            // The slip road ends where the northbound trunk goes on (OSM's node shared by 10073097, 236957784 and 236957861).
            var arms = j.ArmsAt(SlipRoadEnd).Select(a => a.WayId).ToList();
            Assert.That(arms, Has.Member(SlipRoad));
            Assert.That(arms, Has.Member(Northbound));
            Assert.That(arms, Has.Member(NorthboundOn));

            // The southbound trunk runs on into the Eixo Norte-Sul's next piece.
            Assert.That(j.ArmsAt(SouthboundEnd).Select(a => a.WayId), Has.Member(SouthboundOn));
            Assert.That(j.LostJoins(), Is.Empty);
        }

        [Test]
        public void EveryLaneInReachesWhatOsmJoins()
        {
            ImportedJunction j = ImportedJunction.Of(Clip);
            Assert.That(j.MissingRoutes(out int joined), Is.Empty);
            Assert.That(joined, Is.GreaterThan(0));
            Assert.That(j.LanesWithoutRoutes(out int tried), Is.Empty);
            Assert.That(tried, Is.GreaterThan(0));
        }
    }
}
