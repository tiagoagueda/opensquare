using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>A built road's lanes changed in place (issue #733): the draft, its price, and following the road. Plain .NET.</summary>
    public class LaneDraftTests
    {
        static CrossSection Street() => RoadPresets.Get(RoadPresets.LocalStreet);

        [Test]
        public void AsBuiltNothingIsChangedOrCharged()
        {
            var draft = new LaneDraft(Street(), 100);
            Assert.That(draft.Changed, Is.False);
            Assert.That(draft.PriceCents, Is.EqualTo(0));
            Assert.That(draft.Widens, Is.False);
            Assert.That(LaneDraft.Same(draft.Built, draft.Draft), Is.True);
            Assert.That(draft.Draft, Is.Not.SameAs(draft.Built), "the draft is a copy");
        }

        [Test]
        public void AChangeIsPricedAsTheRebuildIs()
        {
            CrossSection built = Street();
            var draft = new LaneDraft(built, 120);
            Assert.That(draft.Edit(s => s.InsertLane(1, LaneType.Biking)), Is.True);
            Assert.That(draft.Changed, Is.True);
            Assert.That(draft.Widens, Is.True, "a strip added makes the road wider");
            Assert.That(draft.PriceCents, Is.EqualTo(RoadCosts.Upgrade(built, draft.Draft, 120).Total));
            Assert.That(draft.PriceCents, Is.GreaterThan(0));
            Assert.That(built.Lanes.Count, Is.EqualTo(Street().Lanes.Count), "the road as built is left alone");
        }

        [Test]
        public void ARepavedStripCountsAsAChange()
        {
            var draft = new LaneDraft(Street(), 50);
            int sidewalk = draft.Draft.Lanes.FindIndex(l => l.Type == LaneType.Sidewalk);
            Assume.That(sidewalk, Is.GreaterThanOrEqualTo(0));
            Surface other = draft.Draft.Lanes[sidewalk].Surface == Surface.Concrete ? Surface.Asphalt : Surface.Concrete;
            Assert.That(draft.Edit(s => s.SetSurface(sidewalk, other)), Is.True);
            Assert.That(draft.Changed, Is.True, "the same strips, paved differently, are a change");
        }

        [Test]
        public void AChangeThatLeavesTheRoadUnusableIsRefused()
        {
            var draft = new LaneDraft(Street(), 100);
            string before = draft.Draft.ToString();
            Assert.That(draft.Edit(_ => new CrossSection()), Is.False, "no lanes at all");
            Assert.That(draft.Edit(_ => null), Is.False);
            Assert.That(draft.Draft.ToString(), Is.EqualTo(before));
            Assert.That(draft.Changed, Is.False);
        }

        [Test]
        public void ResetGoesBackToTheRoadAsBuilt()
        {
            var draft = new LaneDraft(Street(), 100);
            draft.Edit(s => s.InsertLane(0, LaneType.Parking));
            draft.Reset();
            Assert.That(draft.Changed, Is.False);
            Assert.That(draft.Draft.ToString(), Is.EqualTo(Street().ToString()));
        }

        [Test]
        public void AnUnchangedDraftFollowsTheRoadAndAChangedOneIsKept()
        {
            CrossSection rebuilt = Street().InsertLane(1, LaneType.Biking);

            var untouched = new LaneDraft(Street(), 100);
            untouched.Follow(rebuilt, 100);
            Assert.That(untouched.Changed, Is.False);
            Assert.That(untouched.Draft.ToString(), Is.EqualTo(rebuilt.ToString()));

            // Rebuilt with the draft itself: nothing left to change.
            var mine = new LaneDraft(Street(), 100);
            mine.Edit(s => s.InsertLane(1, LaneType.Biking));
            mine.Follow(mine.Draft, 100);
            Assert.That(mine.Changed, Is.False);

            var kept = new LaneDraft(Street(), 100);
            kept.Edit(s => s.InsertLane(0, LaneType.Parking));
            string draft = kept.Draft.ToString();
            kept.Follow(rebuilt, 100);
            Assert.That(kept.Draft.ToString(), Is.EqualTo(draft), "the player's changes are kept");
            Assert.That(kept.Built.ToString(), Is.EqualTo(rebuilt.ToString()));
        }
    }
}
