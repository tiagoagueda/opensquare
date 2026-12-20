using NUnit.Framework;
using OpenSquare.Core.Roads.Audit;

namespace OpenSquare.Tests
{
    /// <summary>How the audit finds a road cut in two (#1238). Free of Unity.</summary>
    public class FacingEndsTests
    {
        static FacingEnds.End End(int id, float x, float z, float onX, float onZ, bool arrives)
        {
            float l = (float)System.Math.Sqrt(onX * onX + onZ * onZ);
            return new FacingEnds.End { Id = id, X = x, Z = z, OnX = onX / l, OnZ = onZ / l, Arrives = arrives, Leaves = !arrives };
        }

        static FacingEnds Of(params FacingEnds.End[] ends)
        {
            var all = new FacingEnds();
            foreach (FacingEnds.End end in ends) all.Add(end);
            return all;
        }

        [Test]
        public void TheSlipRoadsCutAtSacavemsLeftOutRoundaboutAreTwoPairs()
        {
            // As imported: ways 84695560 and 84695563 one way, 84695564 and 1370377845 the other.
            var pairs = Of(End(1, 1075.6f, -1283.8f, -8.6f, 8.9f, true), End(2, 1053.1f, -1266f, 12.8f, -7.2f, false),
                End(3, 1035.7f, -1288.1f, 4.4f, -4.7f, true), End(4, 1057.8f, -1305.7f, -12.3f, 7.2f, false)).Pairs();
            Assert.That(pairs.Count, Is.EqualTo(2));
            Assert.That((pairs[0].A.Id, pairs[0].B.Id), Is.EqualTo((3, 4)), "the closest first");
            Assert.That((pairs[1].A.Id, pairs[1].B.Id), Is.EqualTo((1, 2)));
            Assert.That(pairs[1].Gap, Is.EqualTo(28.7f).Within(0.1f));
        }

        [Test]
        public void EndsThatDoNotLeadIntoEachOtherAreNone()
        {
            Assert.That(Of(End(1, 0, 0, 1, 0, true), End(2, 60, 0, -1, 0, false)).Pairs(), Is.Empty, "too far apart");
            Assert.That(Of(End(1, 0, 0, 1, 0, true), End(2, 20, 0, -1, 0, true)).Pairs(), Is.Empty, "traffic arrives at both");
            Assert.That(Of(End(1, 0, 0, 1, 0, true), End(2, 20, 0, 1, 0, false)).Pairs(), Is.Empty, "one behind the other");
            Assert.That(Of(End(1, 0, 0, 1, 0, true), End(2, 0, 20, -1, 0, false)).Pairs(), Is.Empty, "side by side");
            Assert.That(Of(End(1, 0, 0, -1, 0, true), End(2, 20, 0, 1, 0, false)).Pairs(), Is.Empty, "back to back");
        }

        [Test]
        public void AnEndIsInOnePairWithTheNearest()
        {
            var pairs = Of(End(1, 0, 0, 1, 0, true), End(2, 25, 0, -1, 0, false), End(3, 12, 1, -1, 0, false)).Pairs();
            Assert.That(pairs.Count, Is.EqualTo(1));
            Assert.That((pairs[0].A.Id, pairs[0].B.Id), Is.EqualTo((1, 3)));
        }
    }
}
