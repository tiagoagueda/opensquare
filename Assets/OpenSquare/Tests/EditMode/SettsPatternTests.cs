using NUnit.Framework;
using OpenSquare.Presentation.Roads;

namespace OpenSquare.Tests
{
    /// <summary>The setts' cobble pattern (#592): stones with darker joints, repeating without a seam.</summary>
    public class SettsPatternTests
    {
        const int Row = SettsPattern.Size / SettsPattern.Rows, Stone = SettsPattern.Size / SettsPattern.StonesPerRow;

        [Test]
        public void JointsAreDarkerThanTheStones()
        {
            // The middle of the first stone of the first row, and the joint along that row's start.
            Assert.That(SettsPattern.Shade(Stone / 2, Row / 2), Is.GreaterThan(SettsPattern.Joint + 60));
            Assert.That(SettsPattern.Shade(Stone / 2, 0), Is.EqualTo(SettsPattern.Joint));
            Assert.That(SettsPattern.Shade(0, Row / 2), Is.EqualTo(SettsPattern.Joint));
        }

        [Test]
        public void EachRowIsLaidHalfAStoneOnFromTheLast()
        {
            // Where the first row has a joint between two stones, the second row has the middle of a stone.
            Assert.That(SettsPattern.Shade(Stone, Row / 2), Is.EqualTo(SettsPattern.Joint));
            Assert.That(SettsPattern.Shade(Stone, Row + Row / 2), Is.GreaterThan(SettsPattern.Joint + 60));
        }

        [Test]
        public void TheTileRepeatsWithoutASeam()
        {
            for (int i = -3; i < SettsPattern.Size + 3; i++)
            {
                Assert.That(SettsPattern.Shade(i, 5), Is.EqualTo(SettsPattern.Shade(i + SettsPattern.Size, 5)));
                Assert.That(SettsPattern.Shade(7, i), Is.EqualTo(SettsPattern.Shade(7, i - SettsPattern.Size)));
            }

            // The rows alternate right round the tile: the last row is shifted, the first is not.
            Assert.That(SettsPattern.Rows % 2, Is.EqualTo(0));
            Assert.That(SettsPattern.Size % SettsPattern.Rows, Is.EqualTo(0));
            Assert.That(SettsPattern.Size % (SettsPattern.StonesPerRow * 2), Is.EqualTo(0));
        }

        [Test]
        public void StonesDifferInToneAndTheTileKeepsTheRoadsColourFromAfar()
        {
            var tones = new System.Collections.Generic.HashSet<byte>();
            for (int s = 0; s < SettsPattern.StonesPerRow; s++) tones.Add(SettsPattern.Shade(s * Stone + Stone / 2, Row / 2));
            Assert.That(tones.Count, Is.GreaterThan(2));
            Assert.That(SettsPattern.Mean(), Is.InRange(0.6f, 0.95f));
            byte[] pixels = SettsPattern.Pixels();
            Assert.That(pixels.Length, Is.EqualTo(SettsPattern.Size * SettsPattern.Size * 4));
            Assert.That(pixels[3], Is.EqualTo(255));
        }
    }
}
