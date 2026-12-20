using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>The third rail's layout (#1150): its side, its gaps at junctions and the ramps that bound them.</summary>
    public class ThirdRailLayoutTests
    {
        [Test]
        public void ConductorRailLiesOutsideTheRunningRail()
        {
            float offset = ThirdRailLayout.RailOffset(1435);
            Assert.Greater(offset, 1.435f / 2f + 0.3f);
            Assert.Less(offset, 1.4f);
        }

        [Test]
        public void SideContactStandsFurtherOutThanTopContact()
        {
            Assert.Greater(ThirdRailLayout.RailOffset(1435, ThirdRailContact.Side), ThirdRailLayout.RailOffset(1435, ThirdRailContact.Top));
        }

        [Test]
        public void AnOuterTrackHasItsRailOnTheOutside()
        {
            Assert.AreEqual(-1, ThirdRailLayout.Side(-2.2f, 1));
            Assert.AreEqual(1, ThirdRailLayout.Side(2.2f, -1));
        }

        [Test]
        public void AMiddleTrackTakesTheLinesChosenSide()
        {
            Assert.AreEqual(1, ThirdRailLayout.Side(0f, 1));
            Assert.AreEqual(-1, ThirdRailLayout.Side(0f, -1));
        }

        [Test]
        public void ARunningOnNodeHasNoGapAndAJunctionDoes()
        {
            Assert.AreEqual(0f, ThirdRailLayout.HalfGapAt(2, runsOn: true));
            Assert.AreEqual(0f, ThirdRailLayout.HalfGapAt(1, runsOn: false));
            Assert.AreEqual(ThirdRailLayout.JunctionHalfGap, ThirdRailLayout.HalfGapAt(3, runsOn: true));

            // Sized by the switch (#1150): a 1:9 switch keeps the usual 12 m, a long one more, a stub of a tram switch the least; none known keeps the fixed gap.
            Assert.AreEqual(12.15f, ThirdRailLayout.HalfGapAt(3, true, 27f), 0.01f);
            Assert.Greater(ThirdRailLayout.HalfGapAt(3, true, 95f), 40f);
            Assert.AreEqual(ThirdRailLayout.LeastHalfGap, ThirdRailLayout.HalfGapAt(3, true, 12f), 0.01f);
            Assert.AreEqual(ThirdRailLayout.JunctionHalfGap, ThirdRailLayout.HalfGapAt(3, true, 0f));
            Assert.AreEqual(0f, ThirdRailLayout.HalfGapAt(2, true, 95f), "straight on: no gap, whatever the switch");
            Assert.AreEqual(0f, ThirdRailLayout.HalfGapAt(1, false, 95f));
            Assert.AreEqual(ThirdRailLayout.JunctionHalfGap, ThirdRailLayout.HalfGapAt(2, runsOn: false));
        }

        [Test]
        public void AGapNeverExceedsTheShortestTrainsShoeSpread()
        {
            Assert.IsFalse(ThirdRailLayout.GapTooLong(2f * ThirdRailLayout.JunctionHalfGap));
            Assert.IsTrue(ThirdRailLayout.GapTooLong(ThirdRailLayout.ShortestShoeSpread + 1f));
        }

        [Test]
        public void ARunOfSegmentsWithoutGapsIsOneUnbrokenPiece()
        {
            var pieces = ThirdRailLayout.Pieces(100f, 0f, 0f);
            Assert.AreEqual(1, pieces.Count);
            Assert.AreEqual(0f, pieces[0].From);
            Assert.AreEqual(100f, pieces[0].To);
            Assert.IsFalse(pieces[0].RampAtFrom);
            Assert.IsFalse(pieces[0].RampAtTo);
        }

        [Test]
        public void GapsLeaveTheRailShortAndRampItsEnds()
        {
            var pieces = ThirdRailLayout.Pieces(100f, 12f, 12f);
            Assert.AreEqual(1, pieces.Count);
            Assert.AreEqual(12f, pieces[0].From);
            Assert.AreEqual(88f, pieces[0].To);
            Assert.IsTrue(pieces[0].RampAtFrom);
            Assert.IsTrue(pieces[0].RampAtTo);
        }

        [Test]
        public void ASegmentShorterThanItsGapsHasNoRail()
        {
            Assert.AreEqual(0, ThirdRailLayout.Pieces(20f, 12f, 12f).Count);
            Assert.AreEqual(0, ThirdRailLayout.Pieces(0f, 0f, 0f).Count);
        }

        [Test]
        public void TheRailIsBentDownAtARampedEndAndLevelInside()
        {
            var piece = ThirdRailLayout.Pieces(100f, 12f, 0f)[0];
            Assert.AreEqual(ThirdRailLayout.RampDrop, ThirdRailLayout.Drop(piece, 12f), 1e-5f);
            Assert.AreEqual(0f, ThirdRailLayout.Drop(piece, 12f + ThirdRailLayout.RampLength), 1e-5f);
            Assert.AreEqual(0f, ThirdRailLayout.Drop(piece, 50f), 1e-5f);
            // The far end has no gap, so no ramp.
            Assert.AreEqual(0f, ThirdRailLayout.Drop(piece, 100f), 1e-5f);
        }

        [Test]
        public void InsulatorsStandWithinThePieceAndNoFurtherApartThanTheirSpacing()
        {
            var piece = ThirdRailLayout.Pieces(100f, 12f, 12f)[0];
            var at = ThirdRailLayout.Insulators(piece);
            Assert.GreaterOrEqual(at.Count, 3);
            Assert.GreaterOrEqual(at[0], piece.From);
            Assert.LessOrEqual(at[at.Count - 1], piece.To);
            for (int i = 1; i < at.Count; i++) Assert.LessOrEqual(at[i] - at[i - 1], ThirdRailLayout.InsulatorSpacing + 1e-3f);
        }
        [Test]
        public void AJumperLiesAcrossEachGapFromTheRampedEndToTheNode()
        {
            var spans = ThirdRailLayout.JumperSpans(100f, 12f, 15f);
            Assert.AreEqual(2, spans.Count);
            Assert.AreEqual((0f, 12f), spans[0]);
            Assert.AreEqual((85f, 100f), spans[1]);
            Assert.AreEqual(0, ThirdRailLayout.JumperSpans(100f, 0f, 0f).Count, "no gap, no jumper");
            Assert.AreEqual(1, ThirdRailLayout.JumperSpans(100f, 0f, 12f).Count);
            Assert.AreEqual(0, ThirdRailLayout.JumperSpans(20f, 12f, 12f).Count, "no rail left, nothing to carry across");
        }

        [Test]
        public void AFenceStopsShortOfAJunctionAndRunsToAFreeEnd()
        {
            var open = ThirdRailLayout.FenceSpan(100f, 0f, 0f);
            Assert.AreEqual((0f, 100f), open.Value);
            var junction = ThirdRailLayout.FenceSpan(100f, 12f, 0f).Value;
            Assert.AreEqual(ThirdRailLayout.FenceNodeClear, junction.from);
            Assert.AreEqual(100f, junction.to);
            Assert.IsNull(ThirdRailLayout.FenceSpan(5f, 12f, 12f));
        }

        [Test]
        public void FencePostsFillASpanNoFurtherApartThanTheirSpacing()
        {
            var posts = ThirdRailLayout.FencePosts((3f, 50f));
            Assert.AreEqual(3f, posts[0], 1e-4f);
            Assert.AreEqual(50f, posts[posts.Count - 1], 1e-4f);
            for (int i = 1; i < posts.Count; i++) Assert.LessOrEqual(posts[i] - posts[i - 1], ThirdRailLayout.FenceSpacing + 1e-3f);
        }

        [Test]
        public void TheFenceStandsInsideTheSectionsEdge()
        {
            Assert.AreEqual(4.7f, ThirdRailLayout.FenceOffset(5f), 1e-4f);
            Assert.AreEqual(0f, ThirdRailLayout.FenceOffset(0.1f));
        }

        [Test]
        public void AHighSpeedJunctionLeavesAGapTooLongForAShortTrainButAMetroOneDoesNot()
        {
            float metro = ThirdRailLayout.JunctionGap(RailKind.Metro, 80f / 3.6f);
            float fast = ThirdRailLayout.JunctionGap(RailKind.HighSpeed, 160f / 3.6f);
            Assert.IsFalse(ThirdRailLayout.GapTooLong(metro), "a metro switch's gap fits a short train");
            Assert.IsTrue(ThirdRailLayout.GapTooLong(fast), "a long high-speed switch's gap does not");
        }

        [Test]
        public void AFootCrossingGapsTheRailOnlyALittle()
        {
            // Two segments of one line and the two halves of a footpath across it (#1150).
            float foot = ThirdRailLayout.HalfGapAt(2, 2, true, true, 0f);
            Assert.AreEqual(ThirdRailLayout.FootCrossingHalfGap, foot);
            Assert.Less(foot, ThirdRailLayout.JunctionHalfGap);
            Assert.IsFalse(ThirdRailLayout.GapTooLong(2f * foot + 2.4f), "a path's gap never leaves a train without power");

            // The rail still runs up to it, ramped.
            var pieces = ThirdRailLayout.Pieces(100f, foot, 0f);
            Assert.AreEqual(1, pieces.Count);
            Assert.AreEqual(foot, pieces[0].From, 1e-4f);
            Assert.IsTrue(pieces[0].RampAtFrom);
        }

        [Test]
        public void ARoadOrABranchAtTheNodeKeepsTheJunctionGap()
        {
            Assert.AreEqual(ThirdRailLayout.JunctionHalfGap, ThirdRailLayout.HalfGapAt(2, 2, true, false, 0f), "not a footpath");
            Assert.AreEqual(ThirdRailLayout.JunctionHalfGap, ThirdRailLayout.HalfGapAt(3, 2, false, true, 0f), "a junction with a path across it");
            Assert.AreEqual(ThirdRailLayout.HalfGapAt(3, false, 95f), ThirdRailLayout.HalfGapAt(3, 0, false, true, 95f), "a switch, as before");
            Assert.AreEqual(0f, ThirdRailLayout.HalfGapAt(2, 0, true, true, 0f), "a plain joint");
            Assert.AreEqual(0f, ThirdRailLayout.HalfGapAt(1, 0, false, true, 0f), "the end of the line");
        }

        [Test]
        public void FootCrossingsOverThirdRailAreTheRegionsToAllow()
        {
            RailRules was = RailRules.Current;
            try
            {
                RailRules rules = RailRules.Default();
                RailRules.Current = rules;
                RailCrossSection commuter = RailPresets.Compose(RailKind.Commuter, 2, Electrification.ThirdRail, rules);
                RailCrossSection metro = RailPresets.Compose(RailKind.Metro, 2, Electrification.ThirdRail, rules);
                RailCrossSection wired = RailPresets.Compose(RailKind.Commuter, 2, Electrification.Overhead, rules);
                Assert.IsFalse(commuter.AllowsFootCrossings, "off by default");
                Assert.IsTrue(wired.AllowsFootCrossings, "track a road may cross, a path may too");

                rules.Kind(RailKind.Commuter).ThirdRailFootCrossings = true;
                rules.Kind(RailKind.Metro).ThirdRailFootCrossings = true;
                Assert.IsTrue(commuter.AllowsFootCrossings, "the region's rules turn it on");
                Assert.IsFalse(commuter.AllowsLevelCrossings, "roads still never cross third rail");
                Assert.IsFalse(metro.AllowsFootCrossings, "a metro has no level crossings of any kind");
            }
            finally
            {
                RailRules.Current = was;
            }
        }

        [Test]
        public void OuterIsTheDefaultSideAndFollowsTheOtherTrack()
        {
            Assert.AreEqual(-1, ThirdRailLayout.Side(-2.2f, 1, ThirdRailPlacement.Outer));
            Assert.AreEqual(1, ThirdRailLayout.Side(2.2f, -1, ThirdRailPlacement.Outer));
        }

        [Test]
        public void InnerLiesTowardsTheOtherTrack()
        {
            Assert.AreEqual(1, ThirdRailLayout.Side(-2.2f, -1, ThirdRailPlacement.Inner));
            Assert.AreEqual(-1, ThirdRailLayout.Side(2.2f, 1, ThirdRailPlacement.Inner));
            Assert.AreEqual(-1, ThirdRailLayout.Side(0f, -1, ThirdRailPlacement.Inner), "a single track takes the line's side");
        }

        [Test]
        public void LeftAndRightAreFixed()
        {
            Assert.AreEqual(-1, ThirdRailLayout.Side(2.2f, 1, ThirdRailPlacement.Left));
            Assert.AreEqual(1, ThirdRailLayout.Side(-2.2f, -1, ThirdRailPlacement.Right));
        }

        [Test]
        public void AwayFromThePlatformLiesOppositeItsSideAndIsOuterWhereNoneIsKnown()
        {
            Assert.AreEqual(1, ThirdRailLayout.Side(0f, -1, ThirdRailPlacement.AwayFromPlatform, -1));
            Assert.AreEqual(-1, ThirdRailLayout.Side(0f, 1, ThirdRailPlacement.AwayFromPlatform, 1));
            Assert.AreEqual(-1, ThirdRailLayout.Side(-2.2f, 1, ThirdRailPlacement.AwayFromPlatform, 0));
        }

        [Test]
        public void ARailMayChangeSidesAcrossAJunctionGapButItsPiecesStayOnOneSideEach()
        {
            // The rule gives a side per segment; the gap at the node leaves the rail free to be on another side on the next one.
            Assert.AreNotEqual(ThirdRailLayout.Side(-2.2f, 1, ThirdRailPlacement.Inner), ThirdRailLayout.Side(-2.2f, 1, ThirdRailPlacement.Outer));
            Assert.Greater(ThirdRailLayout.HalfGapAt(3, true), 0f);
        }

        [Test]
        public void InnerRailsNeedRoomBetweenTheTracks()
        {
            Assert.IsTrue(ThirdRailLayout.InnerFits(4.5f, 1435));
            Assert.IsFalse(ThirdRailLayout.InnerFits(3f, 1435));
            Assert.IsNull(ThirdRailLayout.InnerRefusal(4.5f, 1435));
            Assert.IsNotEmpty(ThirdRailLayout.InnerRefusal(3f, 1435));
            Assert.IsTrue(ThirdRailLayout.InnerFits(3.4f, 1435));
            Assert.IsFalse(ThirdRailLayout.InnerFits(3.4f, 1435, ThirdRailContact.Side), "a side-contact rail needs more room");
        }
    }
}
