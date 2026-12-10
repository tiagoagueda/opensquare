using NUnit.Framework;
using OpenSquare.Core.People;

namespace OpenSquare.Tests
{
    /// <summary>The rule for a disaster's notices (#829, from #615): within 50 m of their warning, or no Evacuate button.</summary>
    public class NoticePlacementTests
    {
        [Test]
        public void NearWithTheButtonIsRight()
        {
            Assert.That(NoticePlacement.Judge(0f, true), Is.EqualTo(NoticePlacementVerdict.NearWithButton));
            Assert.That(NoticePlacement.Judge(EvacuationNotices.SamePlaceM, true), Is.EqualTo(NoticePlacementVerdict.NearWithButton));
        }

        [Test]
        public void FarWithNoButtonIsAllowed()
        {
            NoticePlacementVerdict v = NoticePlacement.Judge(1187f, false);
            Assert.That(v, Is.EqualTo(NoticePlacementVerdict.FarWithoutButton));
            Assert.That(NoticePlacement.Allowed(v), Is.True);
        }

        [Test]
        public void NearWithNoButtonAndFarWithOneAreFaults()
        {
            Assert.That(NoticePlacement.Allowed(NoticePlacement.Judge(20f, false)), Is.False);
            Assert.That(NoticePlacement.Allowed(NoticePlacement.Judge(51f, true)), Is.False);
        }

        [Test]
        public void ANoticeWithNoPlaceIsFarFromEverything()
        {
            Assert.That(NoticePlacement.Judge(float.NaN, false), Is.EqualTo(NoticePlacementVerdict.FarWithoutButton));
        }

        [Test]
        public void TheLimitIsTheOneTheButtonUses()
        {
            // The button shows for a notice within SamePlaceM of the warning (EvacuationNotices.WarningAt), so the check and the button agree.
            Assert.That(NoticePlacement.Judge(EvacuationNotices.SamePlaceM + 0.1f, false), Is.EqualTo(NoticePlacementVerdict.FarWithoutButton));
        }

        [Test]
        public void TheCheckStopsAtTheStrikeNoticeNotAtTheEndOfTheWarning()
        {
            // #829: waiting out the aftermath ran the volcano step past its player's 15 minutes on a slow runner.
            Assert.That(NoticePlacement.Complete(true, 1), Is.True);
            Assert.That(NoticePlacement.Complete(false, 3), Is.False);
            Assert.That(NoticePlacement.Complete(true, 0), Is.False);
        }
    }
}
