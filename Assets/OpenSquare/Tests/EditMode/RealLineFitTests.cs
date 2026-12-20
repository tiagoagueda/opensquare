using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>The part of a real line that runs where its track or streets are cut, and the depots it is tried from (#1272).</summary>
    public class RealLineFitTests
    {
        /// <summary>A line whose way on from some stops (from 1 along the whole line) is cut, and the parts it was tried in.</summary>
        static bool Open(int stops, HashSet<int> cutAfter, out int first, out int count, List<(int, int)> tried = null) =>
            RealLineFit.Open(stops, (at, n) =>
            {
                tried?.Add((at, n));
                for (int i = 1; i < n; i++)
                {
                    if (cutAfter.Contains(at + i)) return new LineCut(i, i + 1);
                }

                return LineCut.Whole;
            }, out first, out count);

        [Test]
        public void AWholeLineOpensAtOnce()
        {
            var tried = new List<(int, int)>();
            Assert.That(Open(8, new HashSet<int>(), out int first, out int count, tried), Is.True);
            Assert.That((first, count), Is.EqualTo((0, 8)));
            Assert.That(tried, Has.Count.EqualTo(1));
        }

        [Test]
        public void ALineCutRunsOnItsLongestPart()
        {
            Assert.That(Open(10, new HashSet<int> { 3 }, out int first, out int count), Is.True);
            Assert.That((first, count), Is.EqualTo((3, 7)), "stops 4 to 10");
            Assert.That(Open(10, new HashSet<int> { 8 }, out first, out count), Is.True);
            Assert.That((first, count), Is.EqualTo((0, 8)));
            Assert.That(Open(10, new HashSet<int> { 2, 5 }, out first, out count), Is.True);
            Assert.That((first, count), Is.EqualTo((5, 5)), "cut twice");
            Assert.That(Open(3, new HashSet<int> { 1, 2 }, out _, out _), Is.False, "no two stops joined");
        }

        [Test]
        public void AStopNoDepotReachesIsLeftOut()
        {
            // Nothing gets to the first stop, nor back from the last.
            Assert.That(RealLineFit.Open(6, (at, n) => at == 0 ? new LineCut(0, 1) : at + n == 6 ? new LineCut(n, 0) : LineCut.Whole, out int first, out int count), Is.True);
            Assert.That((first, count), Is.EqualTo((1, 4)));
        }

        [Test]
        public void AWayBackThatIsCutLosesAnEnd()
        {
            // A one-way stub past stop 5: no way back round from it.
            Assert.That(RealLineFit.Open(5, (at, n) => at + n == 5 ? new LineCut(n, 1) : LineCut.Whole, out int first, out int count), Is.True);
            Assert.That((first, count), Is.EqualTo((0, 4)));
        }

        [Test]
        public void ALineRefusedForSomethingElseIsNotTriedInParts()
        {
            int tries = 0;
            Assert.That(RealLineFit.Open(9, (_, _) => { tries++; return LineCut.NotItsWay; }, out _, out _), Is.False);
            Assert.That(tries, Is.EqualTo(1));
            tries = 0;
            Assert.That(RealLineFit.Open(200, (_, _) => { tries++; return new LineCut(0, 1); }, out _, out _), Is.False);
            Assert.That(tries, Is.EqualTo(RealLineFit.MostParts), "and it gives up in the end");
        }

        [Test]
        public void DepotsWithRoomForAllComeFirstThenTheNearest()
        {
            var depots = new List<(float, int)> { (50f, 2), (900f, 12), (300f, 12), (10f, 0), (20f, 1) };
            Assert.That(RealLineFit.DepotOrder(depots, 5), Is.EqualTo(new[] { 2, 1, 4, 0 }), "a full depot never; one with a few bays when no other does");
            var many = new List<(float, int)>();
            for (int i = 0; i < 30; i++) many.Add((i, 5));
            Assert.That(RealLineFit.DepotOrder(many, 5), Has.Count.EqualTo(RealLineFit.MostDepots));
        }
    }
}
