using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Without Unity: the centre line a player chooses (#1139), the stop line before a level crossing (#1141)
    /// and the fourth rail of third-rail track (#1150).
    /// </summary>
    public class CentreLineChoiceTests
    {
        static readonly LaneFacts Fwd = new LaneFacts(LaneType.Driving, LaneDirection.Forward, Surface.Asphalt);
        static readonly LaneFacts Back = new LaneFacts(LaneType.Driving, LaneDirection.Backward, Surface.Asphalt);

        static List<MarkingStroke> Centre(CentreLineChoice choice, RoadClass roadClass = RoadClass.Local, float speed = 13.9f, params LaneFacts[] lanes)
        {
            if (lanes.Length == 0) lanes = new[] { Back, Fwd };
            var strokes = new List<MarkingStroke>();
            int k = 1;
            while (!RoadLineRules.Opposed(lanes[k - 1].Direction, lanes[k].Direction)) k++;
            RoadLineRules.Between(RoadMarkingStyles.Vienna, roadClass, speed, 7f, lanes, k, strokes, choice);
            return strokes;
        }

        [Test]
        public void AutoKeepsTheRulesLine()
        {
            var rules = new List<MarkingStroke>();
            LaneFacts[] lanes = { Back, Fwd };
            RoadLineRules.Between(RoadMarkingStyles.Vienna, RoadClass.Rural, 25f, 7f, lanes, 1, rules);
            List<MarkingStroke> auto = Centre(CentreLineChoice.Auto, RoadClass.Rural, 25f);
            Assert.That(auto.Count, Is.EqualTo(rules.Count));
            Assert.That(auto[0].Dashed, Is.EqualTo(rules[0].Dashed));
        }

        [Test]
        public void TheChosenLineReplacesTheRulesLine()
        {
            // A fast rural road's rules give a continuous line; the player may break it.
            List<MarkingStroke> dashed = Centre(CentreLineChoice.Dashed, RoadClass.Rural, 25f);
            Assert.That(dashed.Count, Is.EqualTo(1));
            Assert.That(dashed[0].Dashed, Is.True);

            List<MarkingStroke> solid = Centre(CentreLineChoice.Solid);
            Assert.That(solid.Count, Is.EqualTo(1));
            Assert.That(solid[0].Dashed, Is.False);

            List<MarkingStroke> twice = Centre(CentreLineChoice.DoubleSolid);
            Assert.That(twice.Count, Is.EqualTo(2));
            Assert.That(twice.TrueForAll(s => !s.Dashed), Is.True);

            Assert.That(Centre(CentreLineChoice.None), Is.Empty);
        }

        [Test]
        public void ANarrowStreetGetsTheLineChosenForIt()
        {
            var rules = new List<MarkingStroke>();
            RoadLineRules.Between(RoadMarkingStyles.Vienna, RoadClass.Local, 8f, 4.5f, new[] { Back, Fwd }, 1, rules);
            Assert.That(rules, Is.Empty, "the rules give a narrow street none");
            var chosen = new List<MarkingStroke>();
            RoadLineRules.Between(RoadMarkingStyles.Vienna, RoadClass.Local, 8f, 4.5f, new[] { Back, Fwd }, 1, chosen, CentreLineChoice.Solid);
            Assert.That(chosen.Count, Is.EqualTo(1));
        }

        [Test]
        public void OvertakingOneWayHasItsBrokenStrokeOnThatTrafficsSide()
        {
            // Backward lanes on the left, forward on the right (right-hand traffic, as drawn).
            List<MarkingStroke> forward = Centre(CentreLineChoice.OvertakeForward);
            Assert.That(forward.Count, Is.EqualTo(2));
            MarkingStroke broken = forward.Find(s => s.Dashed), solid = forward.Find(s => !s.Dashed);
            Assert.That(broken.Offset, Is.GreaterThan(0f), "the forward lanes are on the right: their side is broken");
            Assert.That(solid.Offset, Is.LessThan(0f));

            List<MarkingStroke> backward = Centre(CentreLineChoice.OvertakeBackward);
            Assert.That(backward.Find(s => s.Dashed).Offset, Is.LessThan(0f));

            // Left-hand traffic: the forward lanes are on the left, and the broken stroke follows them.
            List<MarkingStroke> mirrored = Centre(CentreLineChoice.OvertakeForward, RoadClass.Local, 13.9f, Fwd, Back);
            Assert.That(mirrored.Find(s => s.Dashed).Offset, Is.LessThan(0f));
        }

        [Test]
        public void TheChosenLineIsInTheRegionsCentreColour()
        {
            var strokes = new List<MarkingStroke>();
            RoadLineRules.Between(RoadMarkingStyles.UnitedStates, RoadClass.Local, 11f, 7f, new[] { Back, Fwd }, 1, strokes, CentreLineChoice.DoubleSolid);
            Assert.That(strokes.TrueForAll(s => s.Colour == MarkingColour.Yellow), Is.True);
        }

        [Test]
        public void LanesGoingTheSameWayKeepTheirDashesWhateverTheCentreLine()
        {
            var strokes = new List<MarkingStroke>();
            RoadLineRules.Between(RoadMarkingStyles.Vienna, RoadClass.Arterial, 13.9f, 14f, new[] { Back, Back, Fwd, Fwd }, 1, strokes, CentreLineChoice.None);
            Assert.That(strokes.Count, Is.EqualTo(1));
            Assert.That(strokes[0].Dashed, Is.True);
        }

        [Test]
        public void TurningTheRoadRoundSwapsTheOvertakingSide()
        {
            Assert.That(CentreLineChoices.Reversed(CentreLineChoice.OvertakeForward), Is.EqualTo(CentreLineChoice.OvertakeBackward));
            Assert.That(CentreLineChoices.Reversed(CentreLineChoice.OvertakeBackward), Is.EqualTo(CentreLineChoice.OvertakeForward));
            Assert.That(CentreLineChoices.Reversed(CentreLineChoice.DoubleSolid), Is.EqualTo(CentreLineChoice.DoubleSolid));
        }

        [Test]
        public void AnUnknownSavedChoiceFallsBackToTheRules()
        {
            Assert.That(CentreLineChoices.Known((byte)CentreLineChoice.Solid), Is.EqualTo(CentreLineChoice.Solid));
            Assert.That(CentreLineChoices.Known(200), Is.EqualTo(CentreLineChoice.Auto));
        }

        [Test]
        public void EveryChoiceHasAPictureAndAName()
        {
            var icons = new HashSet<string>();
            foreach (CentreLineChoice choice in CentreLineChoices.All)
            {
                Assert.That(CentreLineChoices.Name(choice), Is.Not.Empty);
                Assert.That(icons.Add(CentreLineChoices.Icon(choice)), Is.True, $"{choice} has a picture of its own");
            }

            Assert.That(CentreLineChoices.All.Length, Is.EqualTo(7));
        }

        // ---- #1141: the stop line before a level crossing

        [Test]
        public void ARoadStopsBehindALevelCrossingsBarrier()
        {
            Assert.That(JunctionMarkingRules.IsLevelCrossing(new[] { false, true, false, true }), Is.True);
            Assert.That(JunctionMarkingRules.IsLevelCrossing(new[] { false, false, false }), Is.False);
            Assert.That(JunctionMarkingRules.IsLevelCrossing(new[] { true, true }), Is.False, "track joining track is no crossing");

            Assert.That(JunctionMarkingRules.LevelCrossingLine(RoadMarkingStyles.Vienna, ApproachLine.GiveWay), Is.EqualTo(ApproachLine.Stop));
            Assert.That(JunctionMarkingRules.LevelCrossingLine(RoadMarkingStyles.UnitedStates, ApproachLine.GiveWay), Is.EqualTo(ApproachLine.Stop));
            var none = new RoadMarkingStyle("test") { LevelCrossingStopLine = false };
            Assert.That(JunctionMarkingRules.LevelCrossingLine(none, ApproachLine.GiveWay), Is.EqualTo(ApproachLine.GiveWay));

            // The barrier and the tram signal stand 1.5 m back: the line lies behind them.
            Assert.That(JunctionMarkingRules.LineBack(false, true), Is.GreaterThan(1.5f + 0.5f));
            Assert.That(JunctionMarkingRules.LineBack(false, false), Is.EqualTo(0.6f));
            Assert.That(JunctionMarkingRules.LineBack(true, true), Is.GreaterThanOrEqualTo(JunctionMarkingRules.LineBack(true, false)));
        }

        // ---- #1150: the fourth rail

        [Test]
        public void AFourthRailIsOffUnlessTheKindsRulesTurnItOn()
        {
            RailRules rules = RailRules.Default();
            RailCrossSection plain = RailPresets.Compose(RailKind.Metro, 2, Electrification.ThirdRail, rules);
            Assert.That(plain.HasReturnRail, Is.False);

            RailKindRules metro = rules.Kind(RailKind.Metro).Clone();
            metro.ReturnRail = true;
            rules.SetKind(RailKind.Metro, metro);
            RailCrossSection london = RailPresets.Compose(RailKind.Metro, 2, Electrification.ThirdRail, rules);
            Assert.That(london.HasReturnRail, Is.True);
            Assert.That(london.Clone().HasReturnRail, Is.True, "a copy keeps it");
            Assert.That(london.Mirrored().HasReturnRail, Is.True);

            RailCrossSection wired = RailPresets.Compose(RailKind.Metro, 2, Electrification.Overhead, rules);
            Assert.That(wired.HasReturnRail, Is.False, "only third-rail track has a fourth rail");
        }

        [Test]
        public void TheFourthRailIsGappedAsTheConductorRailIs()
        {
            List<ThirdRailPiece> conductor = ThirdRailLayout.Pieces(100f, 12f, 0f);
            List<ThirdRailPiece> fourth = ThirdRailLayout.ReturnRailPieces(100f, 12f, 0f);
            Assert.That(fourth.Count, Is.EqualTo(conductor.Count));
            Assert.That(fourth[0].From, Is.EqualTo(12f));
            Assert.That(fourth[0].RampAtFrom, Is.True);
            Assert.That(ThirdRailLayout.ReturnRailOffset, Is.EqualTo(0f), "midway between the running rails");
            Assert.That(ThirdRailLayout.ReturnRailTopAboveRunningRail, Is.LessThan(ThirdRailLayout.TopAboveRunningRail));
        }
    }
}
