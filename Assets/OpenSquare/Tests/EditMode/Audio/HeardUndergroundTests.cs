using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    public class HeardUndergroundTests
    {
        const float BelowFrom = 3f;

        static bool Heard(bool cameraInTunnel, float y, float ground, bool inBore = false, float toDaylight = 0f, bool sameTunnel = false) =>
            HeardUnderground.Heard(cameraInTunnel, HeardUnderground.Where(y, ground, inBore, toDaylight, BelowFrom), sameTunnel);

        sealed class Bores : ITunnelBores
        {
            public TunnelBore[] List;
            public uint BoresVersion => 1;
            public void AddBores(List<TunnelBore> into) => into.AddRange(List);
        }

        /// <summary>A bore along z, 20 m under the ground, open at the ends named.</summary>
        static TunnelBore Bore(float x, float from, float to, bool start = true, bool end = true) => new TunnelBore
        {
            Path = new[] { new Vector3(x, -20f, from), new Vector3(x, -20f, to) },
            Outline = BoreOutline.Round(5f, 2f),
            Start = start ? TunnelMouth.Opens(TunnelPortalKind.Headwall) : default,
            End = end ? TunnelMouth.Opens(TunnelPortalKind.Headwall) : default,
        };

        static bool HeardIn(TunnelBore camera, float x, float z) => HeardUnderground.HeardAt(new Vector3(x, -20f, z), 0f, BelowFrom, camera);

        [TearDown]
        public void ForgetTheBores() => TunnelBoreRegistry.Clear();

        [Test]
        public void OnlyTheCamerasOwnTunnelIsHeard()
        {
            // One tunnel of two pieces joined under the ground, and another beside it.
            TunnelBore first = Bore(0f, 0f, 300f, end: false), second = Bore(0f, 300f, 600f, start: false), other = Bore(100f, 0f, 600f);
            TunnelBoreRegistry.Clear();
            TunnelBoreRegistry.Register(new Bores { List = new[] { first, second, other } });
            TunnelBoreRegistry.Refresh();

            Assert.That(HeardIn(first, 0f, 150f), Is.True, "the same bore");
            Assert.That(HeardIn(first, 0f, 450f), Is.True, "joined to it");
            Assert.That(HeardIn(second, 0f, 150f), Is.True, "joined, the other way round");
            Assert.That(HeardIn(first, 100f, 300f), Is.False, "another tunnel");
            Assert.That(HeardIn(first, 100f, 5f), Is.False, "another tunnel's mouth");
            Assert.That(HeardIn(other, 100f, 300f), Is.True);
            Assert.That(HeardIn(null, 0f, 150f), Is.False, "from outside");
            Assert.That(HeardIn(null, 100f, 5f), Is.True, "a mouth from outside");
        }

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
            Assert.That(Heard(true, -20f, 0f, true, 500f, sameTunnel: true), Is.True);
        }

        [Test]
        public void ATrainInAnotherTunnelIsNotHeard()
        {
            Assert.That(Heard(true, -20f, 0f, true, 500f), Is.False);
            // Under the ground in no bore: not the camera's tunnel either.
            Assert.That(Heard(true, -20f, 0f), Is.False);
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
            Assert.That(Heard(true, -6f, 0f, true, 5f, sameTunnel: true), Is.True, "mouth from inside");
        }
    }
}
