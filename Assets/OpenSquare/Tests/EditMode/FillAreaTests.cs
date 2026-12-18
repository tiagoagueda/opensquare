using NUnit.Framework;
using OpenSquare.Core.People;

namespace OpenSquare.Tests
{
    /// <summary>The ground the fill cheat covers (issue #879): a disc round a building, or a dragged rectangle.</summary>
    public class FillAreaTests
    {
        [Test]
        public void DiscHoldsWhatIsWithinItsRadius()
        {
            FillArea disc = FillArea.Disc(100f, 200f, 50f);
            Assert.That(disc.IsRectangle, Is.False);
            Assert.That(disc.Contains(100f, 200f), Is.True);
            Assert.That(disc.Contains(150f, 200f), Is.True, "the edge counts");
            Assert.That(disc.Contains(151f, 200f), Is.False);
            Assert.That(disc.Contains(135f, 235f), Is.True);
            Assert.That(disc.Contains(140f, 240f), Is.False, "a corner of the box round the disc is not in it");
        }

        [Test]
        public void RectangleHoldsWhatIsBetweenTheCorners_WhicheverWayItIsDragged()
        {
            FillArea a = FillArea.Rectangle(0f, 0f, 100f, 40f, 0f);
            FillArea b = FillArea.Rectangle(100f, 40f, 0f, 0f, 0f);
            Assert.That(a.IsRectangle, Is.True);
            foreach (FillArea r in new[] { a, b })
            {
                Assert.That(r.Contains(50f, 20f), Is.True);
                Assert.That(r.Contains(99f, 1f), Is.True);
                Assert.That(r.Contains(101f, 20f), Is.False);
                Assert.That(r.Contains(50f, 41f), Is.False);
                Assert.That(r.Contains(-1f, 20f), Is.False);
            }
        }

        [Test]
        public void RectangleCentreAndReachAreItsMiddleAndHalfDiagonal()
        {
            FillArea r = FillArea.Rectangle(0f, 0f, 60f, 80f, 0f);
            Assert.That(r.CentreX, Is.EqualTo(30f).Within(0.01f));
            Assert.That(r.CentreZ, Is.EqualTo(40f).Within(0.01f));
            Assert.That(r.Reach, Is.EqualTo(50f).Within(0.01f));
        }

        [Test]
        public void RectangleIsNoLargerThanTheAreaToolsMaximumSide()
        {
            FillArea r = FillArea.Rectangle(0f, 0f, 5000f, 10f, 0f);
            Assert.That(r.Contains(1000f, 5f), Is.True);
            Assert.That(r.Contains(1001f, 5f), Is.False, "dragged far, it stops at the longest side");
        }

        [Test]
        public void TurnedRectangleFollowsItsTurn()
        {
            // Dragged along a diagonal and turned 45 degrees, the rectangle runs along the map's diagonal.
            FillArea r = FillArea.Rectangle(0f, 0f, 100f, 100f, 45f);
            Assert.That(r.Contains(50f, 50f), Is.True);
            Assert.That(r.Contains(100f, 0f), Is.False);
        }
    }
}
