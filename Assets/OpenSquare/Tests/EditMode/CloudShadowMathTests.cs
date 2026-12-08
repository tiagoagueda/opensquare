using System;
using NUnit.Framework;
using OpenSquare.Core.Sky;

namespace OpenSquare.Tests
{
    /// <summary>The cloud shadows' drift and projection (issue #891).</summary>
    public class CloudShadowMathTests
    {
        static (double X, double Y, double Z) Beam(double azimuthDegrees, double elevationDegrees)
        {
            double az = azimuthDegrees * Math.PI / 180.0, el = elevationDegrees * Math.PI / 180.0;
            // The beam points away from the sun: down and opposite its azimuth.
            return (-Math.Cos(el) * Math.Sin(az), -Math.Sin(el), -Math.Cos(el) * Math.Cos(az));
        }

        [Test]
        public void StepMovesDownwind()
        {
            (double x, double z) = CloudShadowMath.Step(270f, 10f, 10.0, 10.0);
            Assert.That(x, Is.GreaterThan(0), "a west wind carries the clouds east");
            Assert.That(z, Is.EqualTo(0).Within(1e-6));
            (double nx, double nz) = CloudShadowMath.Step(0f, 5f, 1.0, 1.0);
            Assert.That(nz, Is.LessThan(0), "a north wind carries them south");
            Assert.That(nx, Is.EqualTo(0).Within(1e-6));
        }

        [Test]
        public void DriftScalesWithGameTimeUpToTheCap()
        {
            Assert.That(CloudShadowMath.DriftSeconds(0.016, 0.016), Is.EqualTo(0.016).Within(1e-9), "1x follows game time");
            Assert.That(CloudShadowMath.DriftSeconds(0.064, 0.016), Is.EqualTo(0.064).Within(1e-9), "4x follows it too");
            Assert.That(CloudShadowMath.DriftSeconds(0.128, 0.016), Is.EqualTo(0.128).Within(1e-9), "8x is the cap");
            Assert.That(CloudShadowMath.DriftSeconds(3600.0, 0.016), Is.EqualTo(0.016 * CloudShadowMath.MaxGameSecondsPerSecond).Within(1e-9), "beyond it, held");
            Assert.That(CloudShadowMath.DriftSeconds(-5.0, 0.016), Is.EqualTo(0.0), "time going back moves nothing");
            Assert.That(CloudShadowMath.DriftSeconds(0.0, 0.016), Is.EqualTo(0.0), "a paused game holds the clouds");
        }

        [TestCase(0.0)]
        [TestCase(75.0)]
        [TestCase(160.0)]
        [TestCase(250.0)]
        public void FrameAxesAreAPerpendicularPairAcrossTheBeam(double azimuth)
        {
            (double fx, double fy, double fz) = Beam(azimuth, 40.0);
            CookieFrame f = CloudShadowMath.Frame(fx, fy, fz, 6000.0);
            Assert.That(f.Rx * fx + f.Ry * fy + f.Rz * fz, Is.EqualTo(0).Within(1e-9));
            Assert.That(f.Ux * fx + f.Uy * fy + f.Uz * fz, Is.EqualTo(0).Within(1e-9));
            Assert.That(f.Rx * f.Ux + f.Ry * f.Uy + f.Rz * f.Uz, Is.EqualTo(0).Within(1e-9));
            Assert.That(f.Rx, Is.GreaterThan(0), "right keeps pointing east");
            Assert.That(f.Rz, Is.EqualTo(0));
        }

        [Test]
        public void AGroundPointKeepsItsCookieSpotAsTheSunTurns()
        {
            // On the line x = 0 the cookie's two coordinates depend on the point alone, not on the azimuth.
            (double u0, double v0) = (0, 0);
            bool first = true;
            for (double azimuth = 0.0; azimuth < 360.0; azimuth += 30.0)
            {
                (double fx, double fy, double fz) = Beam(azimuth, 50.0);
                CookieFrame f = CloudShadowMath.Frame(fx, fy, fz, 6000.0);
                (double u, double v) = CloudShadowMath.CookieCoordinates(f, 0.0, 1234.0, 0.0, -80.0);
                if (first)
                {
                    (u0, v0) = (u, v);
                    first = false;
                }

                Assert.That(u, Is.EqualTo(u0).Within(1e-9), $"u at {azimuth} degrees");
                Assert.That(v, Is.EqualTo(v0).Within(1e-9), $"v at {azimuth} degrees");
            }
        }

        [Test]
        public void ADriftingPatternMovesTheSameGroundDistanceWhateverTheSun()
        {
            // A point d metres downwind of a start, after the drift d, shows what the start showed before it.
            for (double azimuth = 0.0; azimuth < 360.0; azimuth += 45.0)
            {
                (double fx, double fy, double fz) = Beam(azimuth, 35.0);
                CookieFrame f = CloudShadowMath.Frame(fx, fy, fz, 6000.0);
                (double u0, double v0) = CloudShadowMath.CookieCoordinates(f, 100.0, 200.0, 0.0, 0.0);
                (double u1, double v1) = CloudShadowMath.CookieCoordinates(f, 100.0 + 500.0, 200.0 - 300.0, 500.0, -300.0);
                Assert.That(u1, Is.EqualTo(u0).Within(1e-9));
                Assert.That(v1, Is.EqualTo(v0).Within(1e-9));
            }
        }

        [Test]
        public void ALowSunDoesNotStretchTheShadowsAlongTheBeam()
        {
            // North-south beam at 20 degrees: the tile along up shrinks by sin(elevation), as before.
            (double fx, double fy, double fz) = Beam(0.0, 20.0);
            CookieFrame f = CloudShadowMath.Frame(fx, fy, fz, 6000.0);
            Assert.That(f.TileX, Is.EqualTo(6000.0).Within(1e-6));
            Assert.That(f.TileY, Is.EqualTo(6000.0 * Math.Sin(20.0 * Math.PI / 180.0)).Within(1e-6));
        }
    }
}
