using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>Which level a new road's end takes where roads lie over each other (#1765).</summary>
    public class RoadLevelTests
    {
        const float Reach = 6f;

        static RoadLevel Road(float height, bool ends = false) => new RoadLevel { Height = height, Joins = true, RoadEnds = ends };
        static RoadLevel Free(float height) => new RoadLevel { Height = height };

        [Test]
        public void AStreetUnderAViaductJoinsTheStreetThere()
        {
            var levels = new List<RoadLevel> { Road(50f), Road(62f) };
            Assert.That(RoadLevels.Default(levels, 50f, Reach), Is.EqualTo(0));
            Assert.That(RoadLevels.Default(levels, 61f, Reach), Is.EqualTo(1), "drawn at the viaduct's height");
        }

        [Test]
        public void AViaductStartsOverAStreetWithoutJoiningIt()
        {
            var levels = new List<RoadLevel> { Road(50f), Free(65f) };
            Assert.That(RoadLevels.Default(levels, 65f, Reach), Is.EqualTo(1));
        }

        [Test]
        public void ARoadThatEndsInTheAirIsCarriedOnFromTheGround()
        {
            Assert.That(RoadLevels.Default(new List<RoadLevel> { Free(50f), Road(62f, ends: true) }, 50f, Reach), Is.EqualTo(1));
            Assert.That(RoadLevels.Default(new List<RoadLevel> { Free(50f), Road(62f) }, 50f, Reach), Is.EqualTo(0), "a deck that goes on is not");
        }

        [Test]
        public void AStreetOnABankOrInACuttingIsJoined()
        {
            Assert.That(RoadLevels.Default(new List<RoadLevel> { Free(50f), Road(54f) }, 50f, Reach), Is.EqualTo(1));
            Assert.That(RoadLevels.Default(new List<RoadLevel> { Road(46f), Free(50f) }, 50f, Reach), Is.EqualTo(0));
        }

        [Test]
        public void ALevelIsFoundAgainByItsHeight()
        {
            var levels = new List<RoadLevel> { Road(50f), Road(62f), Road(75f) };
            Assert.That(RoadLevels.At(levels, 62.5f), Is.EqualTo(1));
            Assert.That(RoadLevels.At(levels, 68f), Is.EqualTo(-1));
        }
    }
}
