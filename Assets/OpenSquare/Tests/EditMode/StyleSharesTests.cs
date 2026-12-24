using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Goals;

namespace OpenSquare.Tests
{
    /// <summary>The shares that measure playing styles (issue #659, docs/design/GOALS.md "Playing styles"). Unity-free.</summary>
    public class StyleSharesTests
    {
        [Test]
        public void TheMeanIsOverResidentsNotHomes()
        {
            var homes = new[] { (0f, 0f, 3), (100f, 0f, 1) };
            Assert.That(StyleShares.MeanBp(homes, (x, z) => x > 50f ? 0f : 1f), Is.EqualTo(7_500));
            Assert.That(StyleShares.MeanBp(homes.Reverse(), (x, z) => x > 50f ? 0f : 1f), Is.EqualTo(7_500), "in any order");
        }

        [Test]
        public void AnEmptyTownHasNone()
        {
            Assert.That(StyleShares.MeanBp(new (float, float, int)[0], (x, z) => 1f), Is.EqualTo(0));
            Assert.That(StyleShares.MeanBp(new[] { (0f, 0f, 0) }, (x, z) => 1f), Is.EqualTo(0));
            Assert.That(StyleShares.MeanBp(null, (x, z) => 1f), Is.EqualTo(0));
            Assert.That(StyleShares.ShareBp(5, 0), Is.EqualTo(0));
        }

        [Test]
        public void EachPlaceIsReadOnceAndOddValuesAreBroughtIn()
        {
            int reads = 0;
            var tower = Enumerable.Repeat((8f, 8f, 2), 50).ToArray();
            Assert.That(StyleShares.MeanBp(tower, (x, z) => { reads++; return 0.4f; }), Is.EqualTo(4_000));
            Assert.That(reads, Is.EqualTo(1));
            var one = new[] { (0f, 0f, 1) };
            Assert.That(StyleShares.MeanBp(one, (x, z) => float.NaN), Is.EqualTo(0));
            Assert.That(StyleShares.MeanBp(one, (x, z) => 7f), Is.EqualTo(10_000));
            Assert.That(StyleShares.MeanBp(one, (x, z) => -7f), Is.EqualTo(0));
        }

        [Test]
        public void AShareIsFromNoneToAll()
        {
            Assert.That(StyleShares.ShareBp(1, 3), Is.EqualTo(3_333));
            Assert.That(StyleShares.ShareBp(9, 3), Is.EqualTo(10_000));
            Assert.That(StyleShares.ShareBp(-1, 3), Is.EqualTo(0));
        }
    }
}
