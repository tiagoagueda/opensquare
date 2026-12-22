using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The conductor rail per stretch (#1177): its side and contact as the player chose them, else the kind's rules; the inner
    /// side refused where the tracks are too close; left and right swapped when a stretch is turned round; the rail changing
    /// sides along a platform and between two stretches, through a ramped gap.
    /// </summary>
    public class ThirdRailChoicesTests
    {
        static CrossSection Metro(RailRules rules, int tracks = 2)
        {
            RailCrossSection rail = RailPresets.Compose(RailKind.Metro, tracks, Electrification.ThirdRail, rules);
            return RailSections.FromRail(RailPresets.Get(rail.Id) ?? rail);
        }

        static T WithRules<T>(System.Action<RailRules> tune, System.Func<RailRules, T> run)
        {
            RailRules was = RailRules.Current;
            try
            {
                RailRules rules = RailRules.Default();
                tune?.Invoke(rules);
                RailRules.Current = rules;
                return run(rules);
            }
            finally
            {
                RailRules.Current = was;
            }
        }

        [Test]
        public void AStretchFollowsItsKindsRulesUntilThePlayerChooses()
        {
            WithRules(r =>
            {
                r.Kind(RailKind.Metro).ThirdRailContact = ThirdRailContact.Bottom;
                r.Kind(RailKind.Metro).ThirdRailSide = ThirdRailPlacement.Left;
            }, rules =>
            {
                CrossSection metro = Metro(rules);
                Assert.That(ThirdRailChoices.Offers(metro), Is.True);
                Assert.That(ThirdRailChoices.Contact(metro), Is.EqualTo(ThirdRailContact.Bottom), "the kind's contact");
                Assert.That(ThirdRailChoices.Side(metro), Is.EqualTo(ThirdRailPlacement.Left), "the kind's side");

                CrossSection chosen = metro.WithThirdRailSide(ThirdRailPlacement.AwayFromPlatform).WithThirdRailContact(ThirdRailContact.Side);
                Assert.That(ThirdRailChoices.Side(chosen), Is.EqualTo(ThirdRailPlacement.AwayFromPlatform));
                Assert.That(ThirdRailChoices.Contact(chosen), Is.EqualTo(ThirdRailContact.Side));
                Assert.That(chosen.Clone().ThirdRailSideChoice, Is.EqualTo(chosen.ThirdRailSideChoice), "a copy keeps it");
                Assert.That(ThirdRailChoices.Side(chosen.WithThirdRailSide(null)), Is.EqualTo(ThirdRailPlacement.Left), "back to the kind's");
                Assert.That(LaneDraft.Same(metro, chosen), Is.False, "a change the lane editor builds");
                return 0;
            });
        }

        [Test]
        public void OnlyThirdRailTrackHasAConductorRailToChoose()
        {
            WithRules(null, rules =>
            {
                CrossSection wired = RailSections.FromRail(RailPresets.Compose(RailKind.Commuter, 2, Electrification.Overhead, rules));
                Assert.That(ThirdRailChoices.Offers(wired), Is.False);
                Assert.That(wired.WithThirdRailSide(ThirdRailPlacement.Inner).ThirdRailSideChoice, Is.EqualTo(0));
                Assert.That(ThirdRailChoices.Offers(null), Is.False);
                return 0;
            });
        }

        [Test]
        public void TheInnerSideIsRefusedWhereTheTracksAreTooClose()
        {
            WithRules(null, rules =>
            {
                CrossSection metro = Metro(rules);
                float spacing = ThirdRailLayout.LeastSpacing(ThirdRailChoices.TrackOffsets(metro));
                string refusal = ThirdRailChoices.Refusal(metro, ThirdRailPlacement.Inner, ThirdRailContact.Top);
                Assert.That(refusal == null, Is.EqualTo(ThirdRailLayout.InnerFits(spacing, metro.TrackGaugeMm)), "as the layout says for its spacing");
                Assert.That(ThirdRailChoices.Refusal(metro, ThirdRailPlacement.Outer, ThirdRailContact.Top), Is.Null, "only the inner side can be refused");

                // Squeeze the two tracks together: the inner side no longer fits, and is not taken.
                CrossSection tight = metro.Clone();
                for (int i = 0; i < tight.Lanes.Count; i++)
                {
                    LaneSpec lane = tight.Lanes[i];
                    if (lane.Type != LaneType.Rail) lane.Width = 0.1f;
                    else lane.Width = 3.0f;
                    tight.Lanes[i] = lane;
                }

                Assert.That(ThirdRailChoices.Refusal(tight, ThirdRailPlacement.Inner, ThirdRailContact.Top), Is.Not.Null);
                Assert.That(tight.WithThirdRailSide(ThirdRailPlacement.Inner).ThirdRailSideChoice, Is.EqualTo(0), "refused, unchanged");
                tight.ThirdRailSideChoice = ThirdRailChoices.Encode(ThirdRailPlacement.Inner);
                Assert.That(ThirdRailChoices.DrawnSide(tight), Is.EqualTo(ThirdRailPlacement.Outer), "drawn outer where it cannot fit");
                return 0;
            });
        }

        [Test]
        public void TurningAStretchRoundSwapsLeftAndRight()
        {
            WithRules(null, rules =>
            {
                CrossSection left = Metro(rules).WithThirdRailSide(ThirdRailPlacement.Left);
                Assert.That(ThirdRailChoices.Side(left.Reversed()), Is.EqualTo(ThirdRailPlacement.Right));
                CrossSection inner = Metro(rules).WithThirdRailSide(ThirdRailPlacement.Outer);
                Assert.That(ThirdRailChoices.Side(inner.Reversed()), Is.EqualTo(ThirdRailPlacement.Outer));
                return 0;
            });
        }

        [Test]
        public void UnknownSavedChoicesAreTheKindsRule()
        {
            Assert.That(ThirdRailChoices.Known(200), Is.EqualTo(0));
            Assert.That(ThirdRailChoices.KnownContact(9), Is.EqualTo(0));
            Assert.That(ThirdRailChoices.Known(ThirdRailChoices.Encode(ThirdRailPlacement.AwayFromPlatform)), Is.EqualTo(ThirdRailChoices.Encode(ThirdRailPlacement.AwayFromPlatform)));
            Assert.That(ThirdRailChoices.SideOf(0), Is.EqualTo(ThirdRailPlacement.Outer));
            Assert.That(ThirdRailChoices.ContactOf(ThirdRailChoices.Encode(ThirdRailContact.Bottom)), Is.EqualTo(ThirdRailContact.Bottom));
        }

        [Test]
        public void TheRailChangesBetweenTwoStretchesOnlyWhereItMoves()
        {
            Assert.That(ThirdRailChoices.ChangesAt(ThirdRailPlacement.Outer, ThirdRailContact.Top, ThirdRailPlacement.Outer, ThirdRailContact.Top, true), Is.False);
            Assert.That(ThirdRailChoices.ChangesAt(ThirdRailPlacement.Outer, ThirdRailContact.Top, ThirdRailPlacement.Inner, ThirdRailContact.Top, true), Is.True, "outer into inner, at a switch or a plain joint");
            Assert.That(ThirdRailChoices.ChangesAt(ThirdRailPlacement.Outer, ThirdRailContact.Top, ThirdRailPlacement.Outer, ThirdRailContact.Bottom, true), Is.True, "another contact");
            Assert.That(ThirdRailChoices.ChangesAt(ThirdRailPlacement.Left, ThirdRailContact.Top, ThirdRailPlacement.Right, ThirdRailContact.Top, false), Is.False, "left one way is right the other");
            Assert.That(ThirdRailChoices.ChangesAt(ThirdRailPlacement.Left, ThirdRailContact.Top, ThirdRailPlacement.Left, ThirdRailContact.Top, false), Is.True);
        }

        [Test]
        public void AlongAPlatformTheRailMovesAwayFromItThroughARampedGap()
        {
            List<ThirdRailPiece> pieces = ThirdRailLayout.Pieces(200f, 12f, 12f);
            // A platform on the right of the track from 80 to 120 m: the rail, usually on the right too, moves left along it.
            List<ThirdRailLayout.SidedPiece> sided = ThirdRailLayout.AwayFromPlatforms(pieces, 1, new[] { (80f, 120f, 1) });
            Assert.That(sided.Count, Is.EqualTo(3));
            Assert.That(sided[0].Side, Is.EqualTo(1));
            Assert.That(sided[1].Side, Is.EqualTo(-1), "away from the platform");
            Assert.That(sided[2].Side, Is.EqualTo(1));
            Assert.That(sided[1].Piece.From, Is.LessThanOrEqualTo(80f - ThirdRailLayout.PlatformApproach + ThirdRailLayout.SideChangeHalfGap + 1e-3f), "already moved before the platform starts");
            Assert.That(sided[1].Piece.To, Is.GreaterThanOrEqualTo(120f + ThirdRailLayout.PlatformApproach - ThirdRailLayout.SideChangeHalfGap - 1e-3f));
            Assert.That(sided[0].Piece.RampAtTo && sided[1].Piece.RampAtFrom && sided[1].Piece.RampAtTo && sided[2].Piece.RampAtFrom, Is.True, "ramped at each change");
            Assert.That(sided[0].Piece.RampAtFrom, Is.True, "the junction's ramp stays");
            float gap = sided[1].Piece.From - sided[0].Piece.To;
            Assert.That(gap, Is.EqualTo(2f * ThirdRailLayout.SideChangeHalfGap).Within(1e-3f));
            Assert.That(ThirdRailLayout.GapTooLong(gap), Is.False, "a train keeps its power across it");
        }

        [Test]
        public void APlatformOnTheFarSideOrBothSidesLeavesTheRailWhereItIs()
        {
            List<ThirdRailPiece> pieces = ThirdRailLayout.Pieces(200f, 0f, 0f);
            List<ThirdRailLayout.SidedPiece> far = ThirdRailLayout.AwayFromPlatforms(pieces, 1, new[] { (80f, 120f, -1) });
            Assert.That(far.Count, Is.EqualTo(1));
            Assert.That(far[0].Side, Is.EqualTo(1));

            List<ThirdRailLayout.SidedPiece> both = ThirdRailLayout.AwayFromPlatforms(pieces, 1, new[] { (80f, 120f, -1), (80f, 120f, 1) });
            Assert.That(both.Count, Is.EqualTo(1), "an island on one side and a platform on the other: no side is away from both");
            Assert.That(both[0].Side, Is.EqualTo(1));

            List<ThirdRailLayout.SidedPiece> none = ThirdRailLayout.AwayFromPlatforms(pieces, -1, null);
            Assert.That(none.Count, Is.EqualTo(1));
            Assert.That(none[0].Side, Is.EqualTo(-1));
        }

        [Test]
        public void EachContactHasItsCoverAndHeight()
        {
            Assert.That(ThirdRailLayout.TopAbove(ThirdRailContact.Bottom), Is.GreaterThan(ThirdRailLayout.TopAbove(ThirdRailContact.Top)), "a bottom-contact rail hangs higher");
            Assert.That(ThirdRailLayout.CoverFor(ThirdRailContact.Top).Above, Is.GreaterThan(ThirdRailLayout.CoverFor(ThirdRailContact.Side).Above), "the shoe slides between the rail's top and its board");
            Assert.That(ThirdRailLayout.CoverFor(ThirdRailContact.Bottom).Skirt, Is.GreaterThan(0f), "hooded down its side");
            Assert.That(ThirdRailLayout.CoverFor(ThirdRailContact.Top).Skirt, Is.EqualTo(0f));
            foreach (ThirdRailContact c in new[] { ThirdRailContact.Top, ThirdRailContact.Side, ThirdRailContact.Bottom })
            {
                Assert.That(ThirdRailLayout.TryParseContact(ThirdRailLayout.ContactWord(c), out ThirdRailContact back), Is.True);
                Assert.That(back, Is.EqualTo(c));
            }

            foreach (ThirdRailPlacement p in (ThirdRailPlacement[])System.Enum.GetValues(typeof(ThirdRailPlacement)))
            {
                Assert.That(ThirdRailLayout.TryParseSide(ThirdRailLayout.SideWord(p), out ThirdRailPlacement back), Is.True);
                Assert.That(back, Is.EqualTo(p));
            }

            Assert.That(ThirdRailLayout.TryParseContact("under", out _), Is.False);
        }

        [Test]
        public void ACopiedPresetKeepsItsKindsSideContactAndFamily()
        {
            WithRules(r =>
            {
                r.Kind(RailKind.Metro).ThirdRailSide = ThirdRailPlacement.Inner;
                r.Kind(RailKind.Metro).ThirdRailContact = ThirdRailContact.Side;
            }, rules =>
            {
                RailCrossSection metro = RailPresets.Compose(RailKind.Metro, 2, Electrification.ThirdRail, rules).Clone();
                Assert.That(metro.ThirdRailSide, Is.EqualTo(ThirdRailPlacement.Inner));
                Assert.That(metro.ThirdRailContact, Is.EqualTo(ThirdRailContact.Side));
                return 0;
            });
        }
    }
}
