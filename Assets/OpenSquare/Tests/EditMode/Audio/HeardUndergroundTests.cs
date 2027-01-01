using NUnit.Framework;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    public class HeardUndergroundTests
    {
        const float BelowFrom = 3f;

        static bool Heard(bool cameraInTunnel, float y, float ground, bool inBore = false, float toDaylight = 0f) =>
            HeardUnderground.Heard(cameraInTunnel, HeardUnderground.Where(y, ground, inBore, toDaylight, BelowFrom));

        [Test]
        public void ASirenInAMountainTownIsAsLoudAsAtSeaLevel()
        {
            // 100 m beside it, the camera 40 m above its ground.
            float sea = HeardUnderground.SirenDistance(100f, 0f, 40f, 0f);
            float high = HeardUnderground.SirenDistance(100f, 0f, 1540f, 1500f);

            Assert.That(high, Is.EqualTo(sea).Within(0.01f));
            Assert.That(WarningSirenRules.Volume(high, 1500f), Is.GreaterThan(0.4f));
        }

        [Test]
        public void ATrainUnderTheCameraIsNotHeard()
        {
            Assert.That(Heard(false, -20f, 0f), Is.False);
            Assert.That(Heard(false, -20f, 0f, true, 500f), Is.False);
            // A shallow tunnel, less deep than a cutting.
            Assert.That(Heard(false, -2f, 0f, true, 500f), Is.False);
        }

        [Test]
        public void ATrainInTheCamerasTunnelIsHeard()
        {
            Assert.That(Heard(true, -20f, 0f, true, 500f), Is.True);
            Assert.That(Heard(true, -20f, 0f), Is.True);
        }

        [Test]
        public void AVehicleOutsideIsNotHeardInATunnel()
        {
            Assert.That(Heard(true, 0f, 0f), Is.False);
        }

        [Test]
        public void AViaductAnOpenCuttingAndATunnelMouthAreHeard()
        {
            Assert.That(Heard(false, 12f, 0f), Is.True, "viaduct");
            // A cutting digs the ground down with it.
            Assert.That(Heard(false, -8f, -8f), Is.True, "cutting");
            Assert.That(Heard(false, -0.5f, 0f), Is.True, "a little under the ground");
            Assert.That(Heard(false, -6f, 0f, true, 5f), Is.True, "mouth from outside");
            Assert.That(Heard(true, -6f, 0f, true, 5f), Is.True, "mouth from inside");
        }
    }
}
