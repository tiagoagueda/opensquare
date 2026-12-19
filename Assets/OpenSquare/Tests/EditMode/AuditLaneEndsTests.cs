using NUnit.Framework;
using OpenSquare.Core.Roads.Audit;

namespace OpenSquare.Tests
{
    /// <summary>How the audit tells a lane cut by the map's edge, or by a one-way clash, from a lane the builder left without a turn (issue #1214). Free of Unity.</summary>
    public class AuditLaneEndsTests
    {
        [Test]
        public void ALaneAtTheMapEdgeIsCutByIt()
        {
            Assert.That(AuditLaneEnds.Classify(true, 0), Is.EqualTo(LaneEndKind.MapEdge));
            Assert.That(AuditLaneEnds.Classify(true, 5), Is.EqualTo(LaneEndKind.MapEdge), "the edge wins: the road goes on beyond the map");
        }

        [Test]
        public void ALaneWithNoOtherLaneToTurnToIsAOneWayClash()
        {
            Assert.That(AuditLaneEnds.Classify(false, 0), Is.EqualTo(LaneEndKind.OneWayClash));
        }

        [Test]
        public void ALaneWithLanesToTurnToButNoTurnIsAFault()
        {
            Assert.That(AuditLaneEnds.Classify(false, 1), Is.EqualTo(LaneEndKind.Fault));
            Assert.That(AuditLaneEnds.Classify(false, 8), Is.EqualTo(LaneEndKind.Fault));
        }

        [Test]
        public void TheEdgeIsFiftyMetresInEveryDirection()
        {
            // A 3 km map: the wave 2 box almada-ponte-south had its node at z 1498.7 of 1500.
            Assert.That(AuditLaneEnds.AtMapEdge(-828.6f, 1498.7f, -1500f, -1500f, 1500f, 1500f, 50f), Is.True);
            Assert.That(AuditLaneEnds.AtMapEdge(-614.2f, 1452.6f, -1500f, -1500f, 1500f, 1500f, 50f), Is.True);
            Assert.That(AuditLaneEnds.AtMapEdge(-1480f, 0f, -1500f, -1500f, 1500f, 1500f, 50f), Is.True);
            Assert.That(AuditLaneEnds.AtMapEdge(1490f, 0f, -1500f, -1500f, 1500f, 1500f, 50f), Is.True);
            Assert.That(AuditLaneEnds.AtMapEdge(0f, -1460f, -1500f, -1500f, 1500f, 1500f, 50f), Is.True);
            Assert.That(AuditLaneEnds.AtMapEdge(-615.8f, 1404.1f, -1500f, -1500f, 1500f, 1500f, 50f), Is.False);
            Assert.That(AuditLaneEnds.AtMapEdge(0f, 0f, -1500f, -1500f, 1500f, 1500f, 50f), Is.False);
        }
    }
}
