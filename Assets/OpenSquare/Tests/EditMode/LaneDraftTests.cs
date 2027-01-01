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

        /// <summary>Whether a point across the road lies under one of its sidewalks.</summary>
        static bool UnderSidewalk(CrossSection section, float offset)
        {
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                float middle = section.LaneOffset(i), half = section.Lanes[i].Width * 0.5f;
                if (offset >= middle - half - 1e-3f && offset <= middle + half + 1e-3f) return section.Lanes[i].Type == LaneType.Sidewalk;
            }

            return false;
        }

        [Test]
        public void ALineUnderASidewalkFollowsTheRoadWhenStripsAreTakenAway()
        {
            // A gas main under a street's sidewalk, as a tunnel's card lays it (#1745) or the utility tool does.
            CrossSection built = Street().WithModule(OpenSquare.Core.Networks.UtilityKind.Gas, true);
            float Gas(CrossSection s) => s.Modules.Find(m => m.Kind == OpenSquare.Core.Networks.UtilityKind.Gas).Offset;
            Assert.That(built.Validate(), Is.Empty);
            Assert.That(UnderSidewalk(built, Gas(built)), Is.True);
            Assert.That(System.Math.Abs(Gas(built)), Is.GreaterThan(built.HalfWidth - 1f), "near the edge");

            // A traffic lane taken away: the road is narrower than where the main lay. The editor is not stopped; the main is under the sidewalk still.
            var draft = new LaneDraft(built, 100);
            Assert.That(draft.Edit(s => s.RemoveLane(s.Lanes.FindIndex(l => l.Type == LaneType.Driving))), Is.True);
            Assert.That(draft.Draft.HalfWidth, Is.LessThan(System.Math.Abs(Gas(built))), "its old place is outside the road now");
            Assert.That(draft.Draft.Validate(), Is.Empty);
            Assert.That(UnderSidewalk(draft.Draft, Gas(draft.Draft)), Is.True);

            // Narrower lanes: the same.
            draft.Reset();
            Assert.That(draft.Edit(s => s.SetWidth(s.Lanes.FindIndex(l => l.Type == LaneType.Driving), 2.75f)), Is.True);
            Assert.That(draft.Draft.Validate(), Is.Empty);
            Assert.That(UnderSidewalk(draft.Draft, Gas(draft.Draft)), Is.True);

            // The sidewalks themselves taken away: it lies inside the edge of what is left, and the road is one that can be built.
            draft.Reset();
            while (draft.Draft.Has(LaneType.Sidewalk))
            {
                Assert.That(draft.Edit(s => s.RemoveLane(s.Lanes.FindIndex(l => l.Type == LaneType.Sidewalk))), Is.True);
                Assert.That(draft.Draft.Validate(), Is.Empty);
            }

            Assert.That(System.Math.Abs(Gas(draft.Draft)), Is.LessThanOrEqualTo(draft.Draft.HalfWidth - 0.2f + 1e-3f));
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
