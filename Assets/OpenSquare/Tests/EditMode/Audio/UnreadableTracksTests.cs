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
    }
}
