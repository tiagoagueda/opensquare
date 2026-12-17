using NUnit.Framework;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Roads on the ground are drawn on it (issue #1205): a junction of such roads never floats as a deck where its
    /// node's height is off the ground now, and the audit never finds them above or below it.
    /// </summary>
    public class RoadGroundContactTests
    {
        [Test]
        public void AJunctionOfRoadsOnTheGroundLiesOnIt()
        {
            // Another road's cutting has taken the ground 5 m below the node it was built at.
            Assert.That(RoadGroundContact.JunctionInTheAir(false, 15f, 10f), Is.False);
            Assert.That(RoadGroundContact.JunctionInTheAir(false, 5f, 10f), Is.False);
        }

        [Test]
        public void AJunctionOfDecksStandsInTheAir()
        {
            Assert.That(RoadGroundContact.JunctionInTheAir(true, 15f, 10f), Is.True);
            Assert.That(RoadGroundContact.JunctionInTheAir(true, 10f + RoadGroundContact.InTheAirFrom, 10f), Is.True);
            Assert.That(RoadGroundContact.JunctionInTheAir(true, 11.5f, 10f), Is.False, "a ramp's foot, just off the ground");
        }

        [Test]
        public void ARoadOnTheGroundIsNeverOffIt()
        {
            Assert.That(RoadGroundContact.DrawnOffset(false, 12.6f, 10f), Is.EqualTo(0f));
            Assert.That(RoadGroundContact.DrawnOffset(false, 7f, 10f), Is.EqualTo(0f));
            Assert.That(RoadGroundContact.DrawnOffset(true, 12.5f, 10f), Is.EqualTo(2.5f));
            Assert.That(RoadGroundContact.DrawnOffset(true, 7f, 10f), Is.EqualTo(-3f));
        }
    }
}
