using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    public class WaterCulvertTests
    {
        static readonly float[][] Road = { new[] { -50f, 0f, 50f, 0f } };

        [Test]
        public void AStreamCrossingARoadGoesUnderIt()
        {
            Assert.That(WaterCulverts.Crosses(0f, -6f, 0f, 6f, Road, 1f), Is.True);
        }

        [Test]
        public void AStreamPieceBesideTheRoadIsDrawn()
        {
            Assert.That(WaterCulverts.Crosses(0f, 10f, 0f, 22f, Road, WaterCulverts.DefaultRoadHalfWidth), Is.False);
        }

        [Test]
        public void AStreamPieceEndingNearTheRoadWithinItsHalfWidthIsCut()
        {
            Assert.That(WaterCulverts.Crosses(0f, 3f, 0f, 15f, Road, WaterCulverts.DefaultRoadHalfWidth), Is.True);
        }

        [Test]
        public void NoRoadsMeansNothingIsCut()
        {
            Assert.That(WaterCulverts.Crosses(0f, -6f, 0f, 6f, null, 5f), Is.False);
            Assert.That(WaterCulverts.Crosses(0f, -6f, 0f, 6f, new float[0][], 5f), Is.False);
        }

        [Test]
        public void ARoadBeyondTheEndOfTheLineDoesNotCutIt()
        {
            Assert.That(WaterCulverts.Crosses(100f, -6f, 100f, 6f, Road, 5f), Is.False);
        }
    }
}
