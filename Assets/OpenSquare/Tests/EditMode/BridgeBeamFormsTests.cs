using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the beam, truss and trestle designs ask of the rules (#1765): heights beside the deck, a cantilever bridge's
    /// arms, a trestle's towers, the road inside a double-deck truss, and where wires hang inside trusses. Metres.
    /// </summary>
    public class BridgeBeamFormsTests
    {
        static BridgeRules Rules => BridgeRules.Default();

        static List<BridgeStation> Flat(float length, float deck)
        {
            var list = new List<BridgeStation>();
            for (int k = 0; k <= (int)(length / 4f); k++) list.Add(new BridgeStation(k * 4f, deck, 0f, float.NaN, k * 4f, 0f));
            return list;
        }

        static BridgeSpan Girder(float from, float to, BridgeForm form) => new BridgeSpan(from, to, BridgeType.Girder, form: form);

        [Test]
        public void GirdersPanelsAndRoofsStandAsHighAsTheirSpanAsks()
        {
            BridgeFormSpec girder = Rules.FormByKey("half_through_girder"), panels = Rules.FormByKey("panel_bridge"), covered = Rules.FormByKey("covered_bridge");
            Assert.That(girder.HeightAt(48f), Is.EqualTo(48f / 12f - 1.3f).Within(1e-3f), "counted from the floor's underside");
            Assert.That(girder.HeightAt(12f), Is.EqualTo(0.3f).Within(1e-3f), "still a kerb for the train");
            Assert.That(panels.HeightAt(20f), Is.EqualTo(1.5f - BridgePanels.Foot).Within(1e-3f));
            Assert.That(panels.HeightAt(40f), Is.EqualTo(3f - BridgePanels.Foot).Within(1e-3f));
            Assert.That(panels.HeightAt(60f), Is.EqualTo(4.5f - BridgePanels.Foot).Within(1e-3f));
            Assert.That(covered.HeightAt(43f), Is.EqualTo(43f / 5.5f - 1.5f + BridgeFormSpec.RoofRise).Within(1e-3f));
        }

        [Test]
        public void AGreenBridgeIsPricedAndLeftRoomAsWideAsItsPlantedDeck()
        {
            BridgeRules rules = Rules;
            Assert.That(rules.FormByKey("green_bridge").Offered, Is.True);
            var wish = new BridgeWish(BridgeStyle.Viaduct, BridgeForm.GreenBridge, loads: BridgeLoads.Foot);
            Assert.That(wish.DeckHalf(2f, rules), Is.EqualTo(10f));
            Assert.That(wish.DeckHalf(12f, rules), Is.EqualTo(12f), "a wider way");
            Assert.That(new BridgeWish(BridgeStyle.Viaduct).DeckHalf(2f, rules), Is.EqualTo(2f));
            BridgeDesign path = BridgeDesigner.Design(Flat(100f, 8f), null, 4f, wish, rules), wide = BridgeDesigner.Design(Flat(100f, 8f), null, 20f, wish, rules);
            Assert.That(path.Valid, Is.True);
            Assert.That(path.Quantities.DeckArea, Is.EqualTo(path.Length * 20.0).Within(1.0));
            Assert.That(path.Cost, Is.EqualTo(wide.Cost).Within(1e-3));
        }

        [Test]
        public void LongerSpansTakeMorePanels()
        {
            int before = 0;
            for (float span = 6f; span <= 61f; span += 1f)
            {
                (int walls, int storeys) = BridgePanels.Of(span);
                Assert.That(walls, Is.InRange(1, 3));
                Assert.That(storeys, Is.InRange(1, 3));
                Assert.That(walls * storeys, Is.GreaterThanOrEqualTo(before), $"{span} m");
                before = walls * storeys;
            }
        }

        [Test]
        public void ACantileverTrussIsTallestOverItsPiersAndComesDownAtItsEnds()
        {
            BridgeRules rules = Rules;
            var spans = new[] { Girder(0f, 160f, BridgeForm.CantileverTruss), Girder(160f, 600f, BridgeForm.CantileverTruss), Girder(600f, 760f, BridgeForm.CantileverTruss) };
            float tower = 440f / 5.1f;
            Assert.That(rules.TrussTop(spans, 0, 160f), Is.EqualTo(tower).Within(0.01f));
            Assert.That(rules.TrussTop(spans, 1, 0f), Is.EqualTo(tower).Within(0.01f));
            Assert.That(rules.TrussTop(spans, 2, 0f), Is.EqualTo(tower).Within(0.01f));
            Assert.That(rules.TrussTop(spans, 0, 0f), Is.EqualTo(7.6f).Within(0.01f));
            Assert.That(rules.TrussTop(spans, 2, 160f), Is.EqualTo(7.6f).Within(0.01f));
            Assert.That(rules.TrussTop(spans, 1, 220f), Is.EqualTo(440f * 0.355f / 10f).Within(0.01f), "the hung part is an ordinary truss");
            for (float x = 5f; x <= 220f; x += 5f) Assert.That(rules.TrussTop(spans, 1, x), Is.LessThanOrEqualTo(rules.TrussTop(spans, 1, x - 5f) + 1e-3f));
            Assert.That(rules.SuperstructureAt(spans, 1, 30f), Is.EqualTo(rules.TrussTop(spans, 1, 30f)));
            Assert.That(rules.TrussTop(new[] { Girder(0f, 120f, BridgeForm.CantileverTruss) }, 0, 60f), Is.EqualTo(12f).Within(0.01f), "without arms it is an ordinary truss");
        }

        [Test]
        public void ACantileverTrussIsBuiltWithTheArmsThatHoldIt()
        {
            BridgeDesign design = BridgeDesigner.Design(Flat(1000f, 60f), null, 12f, new BridgeWish(BridgeStyle.Girder, BridgeForm.CantileverTruss), Rules);
            List<BridgeSpan> spans = design.Structures.Single().Spans;
            int main = spans.FindIndex(s => s.Length > 300f);
            Assert.That(main, Is.GreaterThan(0));
            Assert.That(spans[main - 1].Form, Is.EqualTo(BridgeForm.CantileverTruss));
            Assert.That(spans[main + 1].Form, Is.EqualTo(BridgeForm.CantileverTruss));
            Assert.That(spans.Count(s => s.Form == BridgeForm.CantileverTruss), Is.EqualTo(3));
        }

        [TestCase(61f)]
        [TestCase(200f)]
        [TestCase(1000f)]
        public void ATrestleHasShortSpansOnItsTowersBetweenLongOnes(float length)
        {
            BridgeRules rules = Rules;
            BridgeDesign design = BridgeDesigner.Design(Flat(length, 30f), null, 6f, new BridgeWish(BridgeStyle.Girder, BridgeForm.SteelTrestle), rules);
            Assert.That(design.Valid, Is.True);
            List<BridgeSpan> spans = design.Structures.Single().Spans;
            Assert.That(spans.Count % 2, Is.EqualTo(1));
            for (int i = 0; i < spans.Count; i++)
            {
                Assert.That(BridgeRules.IsTowerSpan(spans, i), Is.EqualTo(i % 2 == 1), $"span {i} of {spans.Count}");
                Assert.That(spans[i].Length, Is.LessThanOrEqualTo(30.12f + 1e-3f));
                if (i > 0) Assert.That(spans[i].From, Is.EqualTo(spans[i - 1].To));
            }

            Assert.That(spans[1].Length / spans[0].Length, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(spans[spans.Count - 1].To, Is.EqualTo(design.Structures[0].To));
        }

        [Test]
        public void ALowerRoadRunsOnTheLowerChordsWhereThereIsRoom()
        {
            BridgeRules rules = Rules;
            const float deck = 1.5f;
            var row = new[] { Girder(0f, 137f, BridgeForm.DoubleDeckTruss), Girder(137f, 270f, BridgeForm.DoubleDeckTruss) };
            Assert.That(SharedStructures.LowerRoad(row, rules, 5.5f, deck), Is.EqualTo(133f / 11f - deck).Within(1e-3f), "on the shallower of the two");
            Assert.That(SharedStructures.LowerRoad(new[] { Girder(0f, 60f, BridgeForm.DoubleDeckTruss) }, rules, 5.5f, deck), Is.Zero, "too shallow");
            Assert.That(SharedStructures.LowerRoad(new[] { row[0], new BridgeSpan(137f, 167f, BridgeType.Viaduct) }, rules, 5.5f, deck), Is.Zero);
        }

        [Test]
        public void WiresInsideATrussHangAtItsJointsAndNoMastStandsThere()
        {
            var truss = new BridgeWires.Truss(100f, 180f, 10);
            var masts = new List<float> { 0f, 30f, 60f, 90f, 120f, 150f, 180f, 210f, 240f };
            List<float> stations = BridgeWires.Stations(masts, new[] { truss }, 30f, 240f, false);
            Assert.That(stations, Is.EqualTo(new[] { 0f, 30f, 60f, 90f, 108f, 124f, 140f, 156f, 172f, 210f, 240f }.ToList()).Within(1e-3f));
            foreach (float s in stations.Where(s => s > 100f && s < 180f))
            {
                Assert.That(BridgeWires.TrussAt(new[] { truss }, s), Is.Zero);
                Assert.That(truss.Along(truss.JointAt(s)), Is.EqualTo(s).Within(1e-3f));
            }

            Assert.That(BridgeWires.TrussAt(new[] { truss }, 90f), Is.EqualTo(-1));

            // A line that ends where a truss starts has no mast in its end post; elsewhere it keeps the one at its end.
            Assert.That(BridgeWires.AtEndPost(new[] { truss }, 100f), Is.True);
            Assert.That(BridgeWires.AtEndPost(new[] { truss }, 0f), Is.False);
        }

        [Test]
        public void NoMastStandsAnywhereUnderAnotherDeck()
        {
            var deck = new[] { new BridgeWires.Truss(100f, 130f, 2, ceiling: true), new BridgeWires.Truss(130f, 160f, 2, ceiling: true) };
            List<float> stations = BridgeWires.Stations(new List<float> { 0f, 30f, 60f, 90f, 120f, 150f, 180f }, deck, 30f, 180f, false);
            Assert.That(stations, Is.EqualTo(new[] { 0f, 30f, 60f, 90f, 115f, 145f, 180f }.ToList()).Within(1e-3f));
            for (float s = 100f; s <= 160f; s += 5f) Assert.That(BridgeWires.TrussAt(deck, s), Is.GreaterThanOrEqualTo(0), "wherever a bend adds one: " + s);
            Assert.That(BridgeWires.AtEndPost(deck, 100f), Is.False, "under a deck the wires hang at its end too");
        }

        [Test]
        public void AFramesLegIsAsWideAsItsDeckAndHalfATowerHasTwoFeet()
        {
            var feet = new List<PierFoot>();
            BridgePiers.Feet(BridgePierForm.Wall, new PierBrief(6f, 8f, 0.5f, whole: true), feet);
            Assert.That(feet.Count, Is.EqualTo(1));
            Assert.That(feet[0].HalfAcross, Is.EqualTo(6f));
            BridgePiers.Feet(BridgePierForm.SteelTower, new PierBrief(4f, 32f, 0.8f, bent: true), feet);
            Assert.That(feet.Count, Is.EqualTo(2));
            Assert.That(feet.All(f => f.Along == 0f), Is.True);
            Assert.That(Math.Abs(feet[0].Across), Is.EqualTo(0.6f * 4f + (32f - 0.8f) / 8f).Within(1e-3f), "legs lean 1 in 8");
        }

        [Test]
        public void ABoxStandsOnANarrowerPierAndASideTrussOnAWiderOne()
        {
            BridgeRules rules = Rules;
            Assert.That(BridgePiers.Seat(rules.FormByKey("box_girder"), 6f), Is.LessThan(6f));
            Assert.That(BridgePiers.HeadShare * BridgePiers.Seat(rules.FormByKey("pony_truss"), 6f), Is.EqualTo(7f).Within(1e-3f));
            Assert.That(BridgePiers.Seat(rules.FormByKey("viaduct"), 6f), Is.EqualTo(6f));
            Assert.That(BridgePiers.Boxes(8f), Is.EqualTo(1));
            Assert.That(BridgePiers.Boxes(12f), Is.EqualTo(2));
        }
    }
}
