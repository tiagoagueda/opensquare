using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>What the import compares before skipping a piece as a duplicate or tying a crossing into a node (issue #1248). Free of Unity.</summary>
    public class ImportJoinRulesTests
    {
        [Test]
        public void AOneWayRoadRunsOneWayAlongItsNodes()
        {
            Assert.That(ImportJoinRules.TravelAlong(2, 0), Is.EqualTo(1));
            Assert.That(ImportJoinRules.TravelAlong(0, 3), Is.EqualTo(-1));
            Assert.That(ImportJoinRules.TravelAlong(1, 1), Is.Zero, "traffic both ways");
            Assert.That(ImportJoinRules.TravelAlong(0, 0), Is.Zero, "no traffic");
        }

        [Test]
        public void OnlyCarsAndBusesMakeARoadOneWay()
        {
            Assert.That(ImportJoinRules.CarriesTraffic(LaneType.Driving), Is.True);
            Assert.That(ImportJoinRules.CarriesTraffic(LaneType.Bus), Is.True);
            Assert.That(ImportJoinRules.CarriesTraffic(LaneType.Sidewalk), Is.False);
            Assert.That(ImportJoinRules.CarriesTraffic(LaneType.Shoulder), Is.False);
        }

        [Test]
        public void ThePairsOfCarriagewaysAreNeverDuplicates()
        {
            Assert.That(ImportJoinRules.SameDirection(1, 1), Is.True, "two one-way roads running the same way");
            Assert.That(ImportJoinRules.SameDirection(1, -1), Is.False, "the other carriageway");
            Assert.That(ImportJoinRules.SameDirection(-1, 1), Is.False);
            Assert.That(ImportJoinRules.SameDirection(1, 0), Is.False, "a one-way piece beside a two-way road is no copy of it");
            Assert.That(ImportJoinRules.SameDirection(0, 1), Is.True, "a two-way piece over a road is a copy, as before");
            Assert.That(ImportJoinRules.SameDirection(0, 0), Is.True);
        }

        [Test]
        public void ACrossingIsTiedOnlyIntoANodeAtItsLevel()
        {
            Assert.That(ImportJoinRules.SameLevel(0f, 1.4f, 1.5f), Is.True);
            Assert.That(ImportJoinRules.SameLevel(6f, 3f, 1.5f), Is.False, "a flyover over a gore");
            Assert.That(ImportJoinRules.SameLevel(-8f, 0f, 1.5f), Is.False, "a tunnel under it");
        }
    }
}
