using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>A street stop drawn with a click keeps its length by moving along the street (#1401, <see cref="StreetStopStretch"/>). Unity-free.</summary>
    public class StreetStopStretchTests
    {
        [Test]
        public void AStopCutAtTheStartMovesAlongTheStreet()
        {
            // A 30 m tram stop clicked 5 m from the start of its street, its ramp taking the first 3.6 m.
            Assert.That(StreetStopStretch.TryMove(-10f, 20f, 3.6f, 20f, out float from, out float to), Is.True);
            Assert.That(from, Is.EqualTo(3.6f).Within(1e-3f));
            Assert.That(to, Is.EqualTo(33.6f).Within(1e-3f));
        }

        [Test]
        public void AStopCutAtTheEndMovesBackButNeverBeforeTheStart()
        {
            Assert.That(StreetStopStretch.TryMove(90f, 120f, 90f, 100f, out float from, out float to), Is.True);
            Assert.That(from, Is.EqualTo(70f).Within(1e-3f));
            Assert.That(to, Is.EqualTo(100f).Within(1e-3f));

            Assert.That(StreetStopStretch.TryMove(5f, 35f, 5f, 25f, out from, out to), Is.True);
            Assert.That(from, Is.EqualTo(0f), "the command takes no negative start");
            Assert.That(to, Is.EqualTo(25f).Within(1e-3f));
        }

        [Test]
        public void AStopWithItsWholeLengthOrCutAtBothEndsStays()
        {
            Assert.That(StreetStopStretch.TryMove(40f, 70f, 40f, 70f, out float from, out float to), Is.False);
            Assert.That(from, Is.EqualTo(40f));
            Assert.That(to, Is.EqualTo(70f));
            Assert.That(StreetStopStretch.TryMove(-5f, 25f, 0f, 20f, out _, out _), Is.False, "the street is shorter than the stop");
        }
    }
}
