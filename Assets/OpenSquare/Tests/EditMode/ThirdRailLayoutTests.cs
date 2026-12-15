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
    }
}
