using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>Low ground is a beach by the sea and not kilometres from it (issue #1820), Unity-free.</summary>
    public class SeaShoreTests
    {
        static byte[] Beach(int w, int h, float cell, params int[] seaCells)
        {
            var sea = new bool[w * h];
            foreach (int k in seaCells) sea[k] = true;
            var beach = new byte[w * h];
            SeaShore.Fill(sea, w, h, cell, beach);
            return beach;
        }

        [Test]
        public void TheBeachEndsAFewHundredMetresFromTheSea()
        {
            // One sea cell in the middle of 41 by 41, 32 m each.
            const int n = 41, mid = 20 * n + 20;
            byte[] beach = Beach(n, n, 32f, mid);
            Assert.That(beach[mid], Is.EqualTo(255));
            foreach (int step in new[] { 1, -1, n, -n })
            {
                Assert.That(beach[mid + 3 * step], Is.EqualTo(255), "96 m");
                Assert.That(beach[mid + 5 * step], Is.InRange(1, 254), "160 m");
                Assert.That(beach[mid + 8 * step], Is.EqualTo(0), "256 m");
            }

            Assert.That(beach[mid + 6 * n + 6], Is.EqualTo(0), "272 m on the diagonal");
            Assert.That(beach[0], Is.EqualTo(0));
        }

        [Test]
        public void ACoarseGridKeepsTheBeachBesideTheSeaAndAMapWithoutSeaHasNone()
        {
            byte[] coarse = Beach(5, 1, 400f, 0);
            Assert.That(coarse[1], Is.EqualTo(255));
            Assert.That(coarse[2], Is.EqualTo(0));
            Assert.That(Beach(8, 8, 32f), Is.All.EqualTo(0));
        }
    }
}
