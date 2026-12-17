using NUnit.Framework;
using OpenSquare.Presentation.Roads;

namespace OpenSquare.Tests
{
    /// <summary>The block pavers' and calçada's patterns (#1134): blocks and cubes with joints, a basalt wave, repeating without a seam.</summary>
    public class PavingPatternsTests
    {
        [Test]
        public void PaversHaveThinJointsAndARunningBond()
        {
            const int row = PavingPatterns.Pavers.Size / PavingPatterns.Pavers.Rows, block = PavingPatterns.Pavers.Size / PavingPatterns.Pavers.BlocksPerRow;
            byte joint = PavingPatterns.Pavers.Shade(block / 2, 0);
            Assert.That(PavingPatterns.Pavers.Shade(block / 2, row / 2), Is.GreaterThan(joint + 40), "a block is lighter than its joint");
            Assert.That(PavingPatterns.Pavers.Shade(block, row / 2), Is.EqualTo(joint), "a joint between two blocks of the first row");
            Assert.That(PavingPatterns.Pavers.Shade(block, row + row / 2), Is.GreaterThan(joint + 40), "the next row is laid half a block on");
        }

        [Test]
        public void CalcadaIsPaleCubesWithADarkWaveThroughThem()
        {
            int cells = PavingPatterns.Calcada.Size / PavingPatterns.Calcada.Cell, wave = 0;
            for (int cx = 0; cx < cells; cx++)
            {
                for (int cy = 0; cy < cells; cy++)
                {
                    if (PavingPatterns.Calcada.InWave(cx, cy)) wave++;
                }
            }

            Assert.That(wave, Is.GreaterThan(cells), "the wave runs right across the tile");
            Assert.That(wave, Is.LessThan(cells * cells / 3), "most cubes are limestone");
            int c = PavingPatterns.Calcada.Cell;
            int pale = 0;
            for (int cx = 0; cx < cells; cx++)
            {
                if (PavingPatterns.Calcada.InWave(cx, 0)) continue;
                Assert.That(PavingPatterns.Calcada.Shade(cx * c + c / 2, c / 2), Is.GreaterThan(PavingPatterns.Calcada.Joint + 40));
                Assert.That(PavingPatterns.Calcada.Shade(cx * c, 0), Is.EqualTo(PavingPatterns.Calcada.Joint), "a joint at the cell's corner");
                pale++;
            }

            Assert.That(pale, Is.GreaterThan(0));
        }

        [Test]
        public void BothTilesRepeatWithoutASeamAndKeepTheirColourFromAfar()
        {
            for (int i = -3; i < PavingPatterns.Pavers.Size + 3; i++)
            {
                Assert.That(PavingPatterns.Pavers.Shade(i, 5), Is.EqualTo(PavingPatterns.Pavers.Shade(i + PavingPatterns.Pavers.Size, 5)));
                Assert.That(PavingPatterns.Pavers.Shade(7, i), Is.EqualTo(PavingPatterns.Pavers.Shade(7, i - PavingPatterns.Pavers.Size)));
            }

            for (int i = -3; i < PavingPatterns.Calcada.Size + 3; i++)
            {
                Assert.That(PavingPatterns.Calcada.Shade(i, 5), Is.EqualTo(PavingPatterns.Calcada.Shade(i + PavingPatterns.Calcada.Size, 5)));
                Assert.That(PavingPatterns.Calcada.Shade(7, i), Is.EqualTo(PavingPatterns.Calcada.Shade(7, i - PavingPatterns.Calcada.Size)));
            }

            Assert.That(PavingPatterns.Pavers.Size % (PavingPatterns.Pavers.BlocksPerRow * 2), Is.EqualTo(0));
            Assert.That(PavingPatterns.Pavers.Rows % 2, Is.EqualTo(0));
            Assert.That(PavingPatterns.Calcada.Size % PavingPatterns.Calcada.Cell, Is.EqualTo(0));
            Assert.That(PavingPatterns.Pavers.Mean(), Is.InRange(0.5f, 0.98f));
            Assert.That(PavingPatterns.Calcada.Mean(), Is.InRange(0.4f, 0.95f));
            Assert.That(PavingPatterns.Pavers.Pixels().Length, Is.EqualTo(PavingPatterns.Pavers.Size * PavingPatterns.Pavers.Size * 4));
            Assert.That(PavingPatterns.Calcada.Pixels()[3], Is.EqualTo(255), "opaque");
        }
    }
}
