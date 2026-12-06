using System.Linq;
using NUnit.Framework;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>The Manage rail's managers and when it folds (issue #457).</summary>
    public class ManagerRailTests
    {
        [Test]
        public void EveryManagerHasAnUniqueId()
        {
            Assert.That(ManagerRail.All.Select(m => m.Id).Distinct().Count(), Is.EqualTo(ManagerRail.All.Count));
            Assert.That(ManagerRail.All.All(m => !string.IsNullOrEmpty(m.Name)), Is.True);
        }

        [Test]
        public void ThePictureIsTheManagersOwn()
        {
            Assert.That(ManagerRail.Find(ManagerRail.Finances).PictureId, Is.EqualTo("manager:economy.budget"));
            Assert.That(ManagerRail.Find("nothing"), Is.Null);
        }

        [Test]
        public void TheRailFoldsWhileAToolIsInHand()
        {
            Assert.That(ManagerRail.Folded(true), Is.True);
            Assert.That(ManagerRail.Folded(false), Is.False);
        }

        [Test]
        public void ATakenUpToolClosesAnUnpinnedManagerOnly()
        {
            Assert.That(ManagerRail.ClosesWhenToolTaken(ManagerRail.Politics, false), Is.True);
            Assert.That(ManagerRail.ClosesWhenToolTaken(ManagerRail.Politics, true), Is.False);
            Assert.That(ManagerRail.ClosesWhenToolTaken("people", false), Is.False);
            Assert.That(ManagerRail.ClosesWhenToolTaken(null, false), Is.False);
        }
    }
}
