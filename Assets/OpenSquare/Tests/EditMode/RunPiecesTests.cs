using NUnit.Framework;
using OpenSquare.Core.Assets;

namespace OpenSquare.Tests
{
    /// <summary>Fences, walls and hedges laid along a line (issue #703). Pure: runs in .NET too.</summary>
    public class RunPiecesTests
    {
        [Test]
        public void LongNarrowPropsAreRunPieces()
        {
            Assert.That(RunPieces.IsRunPiece(4.0, 0.8), Is.True, "a hedge");
            Assert.That(RunPieces.IsRunPiece(2.5, 0.1), Is.True, "a railing");
            Assert.That(RunPieces.IsRunPiece(6.0, 6.0), Is.False, "a tree");
            Assert.That(RunPieces.IsRunPiece(0.6, 0.2), Is.False, "a bollard");
            Assert.That(RunPieces.IsRunPiece(4.0, 0.0), Is.False);
        }

        [Test]
        public void PiecesCoverTheLineEndToEndWithoutAGap()
        {
            var pieces = RunPieces.Lay(0f, 0f, 0f, 10f, 4f, 0f, 2000);
            Assert.That(pieces.Count, Is.EqualTo(3));
            Assert.That(pieces[0].z, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(pieces[2].z, Is.EqualTo(8f).Within(1e-4f));
            for (int i = 1; i < pieces.Count; i++)
            {
                Assert.That(pieces[i].z - pieces[i - 1].z, Is.LessThanOrEqualTo(4f + 1e-4f), "no gap between pieces");
            }

            // Whole pieces: they butt end to end.
            var exact = RunPieces.Lay(0f, 0f, 8f, 0f, 4f, 0f, 2000);
            Assert.That(exact.Count, Is.EqualTo(2));
            Assert.That(exact[0].x, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(exact[1].x, Is.EqualTo(6f).Within(1e-4f));

            // A little longer takes one more piece, not a gap.
            Assert.That(RunPieces.Lay(0f, 0f, 8.1f, 0f, 4f, 0f, 2000).Count, Is.EqualTo(3));
        }

        [Test]
        public void EachPieceIsTurnedAlongTheLine()
        {
            // A line going north: the piece's width (model X) runs north, so it is turned -90 (270).
            Assert.That(RunPieces.Lay(0f, 0f, 0f, 10f, 4f, 0f, 2000)[0].yaw, Is.EqualTo(270f).Within(1e-3f));
            // Going east: not turned.
            Assert.That(RunPieces.Lay(0f, 0f, 10f, 0f, 4f, 0f, 2000)[0].yaw, Is.EqualTo(0f).Within(1e-3f));
            // Half a turn faces it the other way.
            Assert.That(RunPieces.Lay(0f, 0f, 10f, 0f, 4f, 180f, 2000)[0].yaw, Is.EqualTo(180f).Within(1e-3f));
        }

        [Test]
        public void AShortLineTakesOnePieceInItsMiddleAndTheCapHolds()
        {
            var one = RunPieces.Lay(0f, 0f, 2f, 0f, 4f, 0f, 2000);
            Assert.That(one.Count, Is.EqualTo(1));
            Assert.That(one[0].x, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(RunPieces.Lay(0f, 0f, 10000f, 0f, 1f, 0f, 50).Count, Is.EqualTo(50));
            Assert.That(RunPieces.Lay(0f, 0f, 10f, 0f, 0f, 0f, 50), Is.Empty);
        }
    }
}
