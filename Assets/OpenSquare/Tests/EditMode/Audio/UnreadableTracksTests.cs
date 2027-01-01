using NUnit.Framework;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    public class UnreadableTracksTests
    {
        [Test]
        public void ABrokenTrackIsSkippedUntilItChanges()
        {
            var broken = new UnreadableTracks();
            Assert.That(broken.Skips("a.mod:one.ogg", "1.0.0:5"), Is.False);
            broken.Add("a.mod:one.ogg", "1.0.0:5");
            Assert.That(broken.Skips("a.mod:one.ogg", "1.0.0:5"), Is.True);
            Assert.That(broken.Skips("a.mod:two.ogg", "1.0.0:5"), Is.False);
            Assert.That(broken.Skips("a.mod:one.ogg", "1.0.1:5"), Is.False, "the package changed");
        }

        [Test]
        public void ANewLookAskedByThePlayerTriesThemAgain()
        {
            var broken = new UnreadableTracks();
            broken.Add("a.mod:one.ogg", "1.0.0:5");
            broken.Clear();
            Assert.That(broken.Skips("a.mod:one.ogg", "1.0.0:5"), Is.False);
        }

        [Test]
        public void AClipThatFailedOrHasNoLengthIsBroken()
        {
            Assert.That(UnreadableTracks.Broken(true, false, 0f), Is.True, "failed");
            Assert.That(UnreadableTracks.Broken(false, true, 0f), Is.True, "empty");
            Assert.That(UnreadableTracks.Broken(false, false, 0f), Is.False, "still loading");
            Assert.That(UnreadableTracks.Broken(false, true, 90f), Is.False);
        }
    }
}
