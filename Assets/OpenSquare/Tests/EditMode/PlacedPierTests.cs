using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Viaducts along streets (#1765): where the legs of a pier find room across a street, how the piers of a long
    /// stretch over one are spread, the piers at the ends of a piece, and a bridge looked at again when it is widened.
    /// </summary>
    public class PlacedPierTests
    {
        static readonly BridgeRules Rules = BridgeRules.Default();

        sealed class Sites : IPierSites
        {
            readonly Func<float, bool> m_At;

            /// <summary>How deep the deck may be over each portal; 0: not known.</summary>
            public float DeckRoom;

            public Sites(Func<float, bool> at) => m_At = at;

            public bool At(float along, out PlacedPier pier)
            {
                pier = new PlacedPier(along, PierForm.Portal, -8f, 8f) { DeckRoom = DeckRoom };
                return m_At(along);
            }
        }

        static List<BridgeStation> Level(float length, float height)
        {
            var list = new List<BridgeStation>();
            for (float x = 0f; x <= length; x += 4f) list.Add(new BridgeStation(x, height, 0f, float.NaN));
            return list;
        }

        static bool Find(CrossSection street, float offset, float deckHalf, bool portal, out PierForm form, out float left, out float right)
        {
            var own = new List<PierRoom.Strip>();
            PierRoom.Strips(street, Rules.PierMargin, own);
            return PierRoom.Find(own.Select(s => new PierRoom.Strip(s.From + offset, s.To + offset)).ToList(), deckHalf, Rules, portal ? (a, b) => 100f : (Func<float, float, float>)null, x => true, out form, out left, out right);
        }

        [Test]
        public void AColumnStandsInAMedianWideEnoughForIt()
        {
            Assert.That(Find(RoadPresets.Get(RoadPresets.Avenue), 0f, 6f, true, out PierForm form, out float left, out float right), Is.True);
            Assert.That(form, Is.EqualTo(PierForm.Column));
            Assert.That(left, Is.EqualTo(0f).Within(0.26f), "a 2.5 m column in a 3 m median");
            Assert.That(right, Is.EqualTo(left));
        }

        [Test]
        public void AStreetWithNoMedianIsBridgedByAPortalOrPassedByAColumnBesideIt()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            Assert.That(Find(street, 0f, 6f, true, out PierForm form, out float left, out float right), Is.True);
            Assert.That(form, Is.EqualTo(PierForm.Portal));
            var strips = new List<PierRoom.Strip>();
            PierRoom.Strips(street, Rules.PierMargin, strips);
            Assert.That(left, Is.EqualTo(strips[0].From).Within(1e-3f));
            Assert.That(right, Is.EqualTo(strips[strips.Count - 1].To).Within(1e-3f));
            Assert.That(right - left - 2f * PlacedPier.HalfAcross, Is.LessThanOrEqualTo(Rules.PortalClear));

            // The street to one side: a column beside its kerb, still under the deck.
            Assert.That(Find(street, strips[0].From - 1f, 6f, true, out form, out left, out _), Is.True);
            Assert.That(form, Is.EqualTo(PierForm.Column));
            Assert.That(Math.Abs(left), Is.LessThanOrEqualTo(6f * PierRoom.ColumnOffset));

            Assert.That(Find(street, 0f, 6f, false, out _, out _, out _), Is.False, "too low for a portal's beam");

            // Its head hangs over the lanes beside it: no column where that leaves them too little.
            var beside = strips.Select(s => new PierRoom.Strip(s.From + strips[0].From - 1f, s.To + strips[0].From - 1f)).ToList();
            float head = PierRoom.Beam(PierForm.Column, 0f, 0f, Rules);
            Assert.That(PierRoom.Find(beside, 6f, Rules, null, x => true, out _, out _, out _, (a, b) => head), Is.True);
            Assert.That(PierRoom.Find(beside, 6f, Rules, null, x => true, out _, out _, out _, (a, b) => head - 0.1f), Is.False);
        }

        [Test]
        public void ALongPortalHasADeeperBeamAndNeedsTheRoomForIt()
        {
            Assert.That(Rules.PortalBeamDepth(10f), Is.EqualTo(PierRoom.BeamDepth), "a short one as it is drawn");
            Assert.That(Rules.PortalBeamDepth(28.3f), Is.EqualTo(2.74f).Within(0.02f), "the North Split's straddle bent");

            var strips = new List<PierRoom.Strip> { new PierRoom.Strip(-14f, 14f) };
            Assert.That(PierRoom.Find(strips, 6f, Rules, (a, b) => 3f, x => true, out PierForm form, out _, out _), Is.True);
            Assert.That(form, Is.EqualTo(PierForm.Portal));
            Assert.That(PierRoom.Find(strips, 6f, Rules, (a, b) => 2f, x => true, out _, out _, out _), Is.False, "28 m between its legs is 2.7 m deep");
        }

        [Test]
        public void AStreetTooWideForAPortalHasNoRoom()
        {
            var wide = new CrossSection("t.wide", "Wide", RoadClass.Arterial, 14f, Enumerable.Repeat(new LaneSpec { Type = LaneType.Driving, Width = 3.5f }, 9).ToArray());
            Assert.That(Find(wide, 0f, 8f, true, out _, out _, out _), Is.False);
        }

        [Test]
        public void PiersAreSpreadOverALongStretchAndSkipWhereThereIsNoRoom()
        {
            var piers = new List<PlacedPier>();
            PierGaps.Fill(0f, 200f, 40f, 50f, 12f, new Sites(x => true), piers);
            Assert.That(piers.Select(p => p.Along), Is.EqualTo(new[] { 40f, 80f, 120f, 160f }));

            piers.Clear();
            PierGaps.Fill(0f, 200f, 40f, 50f, 12f, new Sites(x => x < 60f || x > 130f), piers);
            float at = 0f;
            foreach (PlacedPier p in piers)
            {
                Assert.That(p.Along < 60f || p.Along > 130f, Is.True, "never where there is no room");
                Assert.That(p.Along - at, Is.GreaterThanOrEqualTo(12f));
                at = p.Along;
            }

            Assert.That(200f - at, Is.LessThanOrEqualTo(50f));
        }

        [Test]
        public void AViaductAlongAStreetStandsOnPlacedPiers()
        {
            var street = new[] { new BridgeObstacle(ObstacleKind.Road, 40f, 360f, 5.5f, noPiers: true) };
            BridgeDesign none = BridgeDesigner.Design(Level(400f, 12f), street, 12f, BridgeStyle.Viaduct, Rules, new Sites(x => false), BridgeEnds.BothStanding);
            Assert.That(none.Issues.Any(i => i.Kind == BridgeIssueKind.NoRoomForPiers), Is.True);

            BridgeDesign placed = BridgeDesigner.Design(Level(400f, 12f), street, 12f, BridgeStyle.Viaduct, Rules, new Sites(x => true), BridgeEnds.BothStanding);
            Assert.That(placed.Valid, Is.True);
            BridgeStructure s = placed.Structures[0];
            Assert.That(s.Placed.Count, Is.GreaterThan(4));
            Assert.That(s.Spans.All(x => x.Length <= Rules.MaxSpanOf(BridgeType.Viaduct) + 1e-3f), Is.True);
            Assert.That(s.Piers.Where(p => p > 45f && p < 355f).All(p => s.Placed.Exists(x => Math.Abs(x.Along - p) < 1e-3f)), Is.True, "every pier over the street");
        }

        [Test]
        public void ADeckTooDeepForAPortalsBeamIsTooLow()
        {
            var street = new[] { new BridgeObstacle(ObstacleKind.Road, 40f, 360f, 5.5f, noPiers: true) };
            float deck = BridgeDesigner.DeckOverPier(new BridgeWish(BridgeStyle.Viaduct), Rules);
            BridgeDesign With(float room) =>
                BridgeDesigner.Design(Level(400f, 12f), street, 12f, BridgeStyle.Viaduct, Rules, new Sites(x => true) { DeckRoom = room }, BridgeEnds.BothStanding);
            Assert.That(With(deck).Valid, Is.True, "no span is deeper than was reckoned with");
            BridgeDesign low = With(0.1f);
            Assert.That(low.Issues.Any(i => i.Kind == BridgeIssueKind.LowClearance && i.Over == ObstacleKind.Road && i.Short > 0f), Is.True);
        }

        [Test]
        public void ATallSteelTowerStandsFurtherFromTheTrackThanAWall()
        {
            const float height = 60f;
            var track = new[] { new BridgeObstacle(ObstacleKind.Rail, 150f, 160f, 7f, noPiers: true) };
            float Nearest(BridgePierForm form)
            {
                BridgeDesign d = BridgeDesigner.Design(Level(400f, height), track, 12f, new BridgeWish(BridgeStyle.Viaduct, pier: form), Rules);
                Assert.That(d.Valid, Is.True, form.ToString());
                return d.Structures[0].Piers.Min(p => p < 155f ? 150f - p : p - 160f);
            }

            var feet = new List<PierFoot>();
            BridgePiers.Feet(BridgePierForm.SteelTower, new PierBrief(6f, height, Rules.PierMargin * 0.4f), feet);
            float reach = feet.Max(f => Math.Abs(f.Along) + f.HalfAlong);
            Assert.That(reach, Is.GreaterThan(Rules.PierMargin), "its legs lean out");
            Assert.That(Nearest(BridgePierForm.SteelTower), Is.GreaterThanOrEqualTo(reach + Rules.PierMargin * 0.6f - 0.01f));
            Assert.That(Nearest(BridgePierForm.Wall), Is.GreaterThanOrEqualTo(Rules.PierMargin - 0.01f));
        }

        [TestCase(BridgeStyle.Arch, 300f)]
        [TestCase(BridgeStyle.Bascule, 70f)]
        public void AThickPierIsMovedOutOfWhatNoneMayStandOn(BridgeStyle style, float wide)
        {
            const float height = 100f;
            var channel = new[] { new BridgeObstacle(ObstacleKind.Channel, 500f - wide * 0.5f, 500f + wide * 0.5f, 10f, noPiers: true) };
            BridgeDesign d = BridgeDesigner.Design(Level(1_000f, height), channel, 12f, style, Rules);
            BridgeStructure bridge = d.Structures.Single();
            foreach (float pier in bridge.Piers)
            {
                Assert.That(BridgePiers.SpansAt(bridge.Spans, pier, out BridgeSpan span, out BridgeSpan other), Is.True);
                BridgePiers.Between(span, other, 6f, height, Rules, out PierBrief brief);
                float half = brief.HalfAlong;
                if (BridgePiers.ArchBlock(span, other, 6f, Rules, out PierFoot block, out _, height)) half = Math.Max(half, block.HalfAlong);
                Assert.That(pier + half <= channel[0].From || pier - half >= channel[0].To, Is.True, $"the pier at {pier} m reaches {half} m");
            }
        }

        [Test]
        public void ThePierAtTheEndOfAPieceIsCheckedAndPricedOnce()
        {
            var building = new[] { new BridgeObstacle(ObstacleKind.Building, 380f, 400f, 8f, noPiers: true) };
            BridgeDesign over = BridgeDesigner.Design(Level(400f, 12f), building, 12f, BridgeStyle.Auto, Rules, null, new BridgeEnds(BridgeEnd.New, BridgeEnd.New));
            Assert.That(over.Issues.Single().Kind, Is.EqualTo(BridgeIssueKind.EndOnObstacle));
            Assert.That(over.Issues.Single().Over, Is.EqualTo(ObstacleKind.Building));
            Assert.That(BridgeDesigner.Design(Level(400f, 12f), building, 12f, BridgeStyle.Auto, Rules, null, new BridgeEnds(BridgeEnd.New, BridgeEnd.Standing)).Valid, Is.True);

            double Metres(BridgeEnd start, BridgeEnd end) =>
                BridgeDesigner.Design(Level(400f, 12f), new BridgeObstacle[0], 12f, BridgeStyle.Auto, Rules, null, new BridgeEnds(start, end)).Structures[0].PierMetres;
            double standing = Metres(BridgeEnd.Standing, BridgeEnd.Standing);
            Assert.That(Metres(BridgeEnd.New, BridgeEnd.New), Is.EqualTo(standing + 24f).Within(0.01));
            Assert.That(Metres(BridgeEnd.Shared, BridgeEnd.New), Is.EqualTo(standing + 12f).Within(0.01));
        }

        [Test]
        public void ABridgeIsLookedAtAgainWhenWhatItMeetsChanges()
        {
            List<BridgeStation> stations = Level(400f, 12f);
            BridgeDesign built = BridgeDesigner.Design(stations, new BridgeObstacle[0], 12f, BridgeStyle.Auto, Rules);
            Assert.That(BridgeDesigner.Recheck(stations, new BridgeObstacle[0], built, Rules), Is.Empty);
            float pier = built.Structures[0].Piers.First();
            List<BridgeIssue> issues = BridgeDesigner.Recheck(stations, new[] { new BridgeObstacle(ObstacleKind.Road, pier - 1f, pier + 9f, 11.5f, noPiers: true) }, built, Rules);
            Assert.That(issues.Any(i => i.Kind == BridgeIssueKind.EndOnObstacle), Is.True);
            Assert.That(issues.Any(i => i.Kind == BridgeIssueKind.LowClearance), Is.True);
        }
    }
}
