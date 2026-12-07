using NUnit.Framework;
using OpenSquare.UI;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The HUD laid over the city in an offscreen picture (issue #908).</summary>
    public class OffscreenPictureTests
    {
        static Color32 Px(byte r, byte g, byte b, byte a = 255) => new Color32(r, g, b, a);

        [Test]
        public void WhereTheHudDrewNothingTheCityShows()
        {
            Color32[] picture = OffscreenPicture.Over(new[] { Px(0, 0, 0, 0) }, new[] { Px(10, 120, 250) }, true);
            Assert.That(picture[0], Is.EqualTo(Px(10, 120, 250)));
            picture = OffscreenPicture.Over(new[] { Px(0, 0, 0, 0) }, new[] { Px(10, 120, 250) }, false);
            Assert.That(picture[0], Is.EqualTo(Px(10, 120, 250)));
        }

        [Test]
        public void AnOpaqueHudHidesTheCity()
        {
            Color32[] picture = OffscreenPicture.Over(new[] { Px(200, 30, 40) }, new[] { Px(10, 120, 250) }, true);
            Assert.That(picture[0], Is.EqualTo(Px(200, 30, 40)));
        }

        [Test]
        public void HalfCoverMixesInLinearLight()
        {
            // Half-covering black over white: half the light, which sRGB stores near 188, not 128.
            Color32[] picture = OffscreenPicture.Over(new[] { Px(0, 0, 0, 128) }, new[] { Px(255, 255, 255) }, true);
            Assert.That(picture[0].r, Is.InRange(186, 189));
            picture = OffscreenPicture.Over(new[] { Px(0, 0, 0, 128) }, new[] { Px(255, 255, 255) }, false);
            Assert.That(picture[0].r, Is.InRange(126, 128));
            Assert.That(picture[0].a, Is.EqualTo(255));
        }

        [Test]
        public void CoverCountsTheHudsPixels()
        {
            Assert.That(OffscreenPicture.Cover(new[] { Px(0, 0, 0, 0), Px(0, 0, 0, 0) }), Is.EqualTo(0f));
            Assert.That(OffscreenPicture.Cover(new[] { Px(0, 0, 0, 0), Px(9, 9, 9, 1) }), Is.EqualTo(0.5f));
        }

        [Test]
        public void TheSrgbCurveGoesBothWays()
        {
            foreach (float v in new[] { 0f, 0.002f, 0.2f, 0.5f, 1f })
            {
                Assert.That(OffscreenPicture.ToSrgb(OffscreenPicture.ToLinear(v)), Is.EqualTo(v).Within(1e-4f));
            }
        }
    }
}
