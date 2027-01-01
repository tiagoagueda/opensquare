using System;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Bore sizes of monorails, funiculars, foot and cycle tunnels and canals (#1679).</summary>
    public class TunnelLineProfilesTests
    {
        [Test]
        public void AFunicularsBoreIsNearKapruns()
        {
            // 3.6 m across, narrow cars; the stairs here are kept on both sides, so a little more.
            TunnelSection s = TunnelLineProfiles.Funicular(1.6f, 2.4f, TunnelShape.Circular);
            Assert.That(s.InnerWidth, Is.InRange(3.4f, 4.3f));
        }

        [Test]
        public void ThePassingLoopIsWider()
        {
            TunnelSection one = TunnelLineProfiles.Funicular(2.6f, 3.2f, TunnelShape.Horseshoe);
            TunnelSection two = TunnelLineProfiles.Funicular(2.6f, 3.2f, TunnelShape.Horseshoe, passing: true, trackSpacing: 2f);
            Assert.That(two.InnerWidth, Is.GreaterThan(one.InnerWidth + 2.6f), "two cars side by side, whatever spacing is asked");
        }

        [Test]
        public void TheHanedaMonorailTubeIsMatched()
        {
            // 10.95 m by 7.4 m, two beams.
            TunnelSection s = TunnelLineProfiles.Monorail(false, 4.5f, TunnelShape.Box, TunnelLayout.SingleBore, DigClass.Soil);
            Assert.That(s.OuterWidth, Is.InRange(9.9f, 12f));
            Assert.That(s.OuterHeight, Is.InRange(6.7f, 8.3f));
            Assert.That(s.PerBore, Is.EqualTo(2));
        }

        [Test]
        public void ASuspendedMonorailHangsBelowItsRail()
        {
            TunnelSection s = TunnelLineProfiles.Monorail(true, 5f, TunnelShape.Circular, TunnelLayout.TwinBore, DigClass.Soil);
            Assert.That(s.CentreAbove, Is.LessThan(-1f));
            Assert.That(s.Bores, Is.EqualTo(2));
            Assert.That(s.BoreSpacing, Is.GreaterThan(s.OuterWidth));
        }

        [TestCase(2.4f, 0f, 10f, 2.4f, 2.3f)]
        [TestCase(2.4f, 0f, 40f, 2.4f, 2.6f)]
        [TestCase(0f, 3f, 10f, 4f, 2.4f)]
        [TestCase(2f, 3f, 40f, 5.5f, 2.7f)]
        public void PathsFollowTheGuide(float walk, float cycle, float length, float width, float headroom)
        {
            TunnelSection s = TunnelLineProfiles.Path(walk, cycle, TunnelShape.Box, length);
            Assert.That(s.InnerWidth, Is.EqualTo(width).Within(0.06f));
            Assert.That(s.InnerHeight - TunnelLineProfiles.PathBed, Is.GreaterThanOrEqualTo(headroom));
            Assert.That(s.OuterHeight, Is.LessThan(headroom + 1.2f), "a small box");
        }

        [Test]
        public void CanalTunnelsAreNearRealOnes()
        {
            // Blisworth: 4.6 m, two narrow boats pass. Rove: 22 m, two large barges.
            Assert.That(TunnelLineProfiles.CanalWaterWidth(TunnelLineProfiles.CanalBoats[0], true), Is.EqualTo(4.9f).Within(0.4f));
            Assert.That(TunnelLineProfiles.CanalWaterWidth(TunnelLineProfiles.CanalBoats[4], true), Is.EqualTo(22f).Within(1f));
            TunnelSection narrow = TunnelLineProfiles.Canal(TunnelLineProfiles.CanalBoats[0], false, false, TunnelShape.Horseshoe);
            TunnelSection wide = TunnelLineProfiles.Canal(TunnelLineProfiles.CanalBoats[4], true, true, TunnelShape.Horseshoe);
            Assert.That(narrow.InnerWidth, Is.LessThan(3.2f));
            Assert.That(wide.InnerWidth, Is.GreaterThanOrEqualTo(TunnelLineProfiles.CanalWaterWidth(TunnelLineProfiles.CanalBoats[4], true) + 2f * TunnelLineProfiles.TowpathWidth - 0.01f));
            Assert.That(TunnelLineProfiles.CanalBoatNames.Length, Is.EqualTo(TunnelLineProfiles.CanalBoats.Length));
        }

        [Test]
        public void EveryShapeHoldsWhatRunsInside()
        {
            foreach (TunnelShape shape in new[] { TunnelShape.Circular, TunnelShape.Box, TunnelShape.Horseshoe })
            {
                foreach (TunnelSection s in new[]
                {
                    TunnelLineProfiles.Funicular(2.6f, 3.2f, shape), TunnelLineProfiles.Monorail(false, 4.5f, shape, TunnelLayout.Auto, DigClass.Soil),
                    TunnelLineProfiles.Path(2f, 3f, shape, 100f), TunnelLineProfiles.Canal(TunnelLineProfiles.CanalBoats[1], false, true, shape),
                })
                {
                    Assert.That(s.Shape, Is.EqualTo(shape));
                    Assert.That(s.OuterWidth, Is.GreaterThan(s.InnerWidth));
                    Assert.That(s.InnerHeight, Is.GreaterThan(2f));
                    Assert.That(s.Bores, Is.EqualTo(1));
                    Assert.That(Math.Abs(s.CentreAbove), Is.LessThan(s.OuterHeight));
                }
            }
        }
    }
}
