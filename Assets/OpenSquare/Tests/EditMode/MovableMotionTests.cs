using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The cable, hanging, floating and opening designs that are not their family's first (#1765): how the pieces of a span that opens move, where
    /// towers stand, what floats and what a hanging deck leaves free under it. Metres.
    /// </summary>
    public class MovableMotionTests
    {
        static BridgeRules Rules => BridgeRules.Default();

        static MovableFrame Frame(BridgeForm form, float length, float half = 5f, float bow = 0f)
        {
            BridgeFormSpec spec = Rules.Forms.First(f => f.Form == form);
            return new MovableFrame(form, length, half, spec.DepthAt(length), bow);
        }

        static List<(float From, float To)> Pieces(in MovableFrame f)
        {
            var list = new List<(float From, float To)>();
            MovableMotion.Pieces(f, list);
            return list;
        }

        static IEnumerable<BridgeFormSpec> Designs => Rules.Forms.Where(f => MovableMotion.Has(f.Form));

        [Test]
        public void EveryDesignThatOpensInItsOwnWayHasPiecesThatLieShutWhereTheyAre()
        {
            Assert.That(Designs.Count(), Is.EqualTo(8));
            foreach (BridgeFormSpec spec in Rules.Forms) Assert.That(MovableMotion.Has(spec.Form), Is.EqualTo(spec.Family.IsMovable() && spec.Form != BridgeForm.Standard), spec.Key);
            foreach (BridgeFormSpec spec in Designs)
            {
                MovableFrame f = Frame(spec.Form, spec.MainSpan, bow: 20f);
                List<(float From, float To)> pieces = Pieces(f);
                Assert.That(pieces[0].From, Is.Zero, spec.Key);
                Assert.That(pieces[pieces.Count - 1].To, Is.EqualTo(spec.MainSpan).Within(1e-3f), spec.Key);
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (i > 0) Assert.That(pieces[i].From, Is.EqualTo(pieces[i - 1].To), spec.Key);
                    var p = new Vector3(3f, 1f, pieces[i].To);
                    Assert.That((MovableMotion.Pose(f, i, 0f).At(p) - p).Length(), Is.LessThan(1e-3f), spec.Key);
                }
            }
        }

        /// <summary>The deck over the middle of the span, right across the road, open: gone from over the water, or high over it.</summary>
        [Test]
        public void OpenTheyLeaveTheMiddleOfTheWaterFree()
        {
            foreach (BridgeFormSpec spec in Designs)
            {
                float length = spec.MainSpan, bow = spec.Form == BridgeForm.Tilt ? 25f : 0f;
                MovableFrame f = Frame(spec.Form, length, 4f, bow);
                List<(float From, float To)> pieces = Pieces(f);
                for (int i = 0; i < pieces.Count; i++)
                {
                    MovablePose pose = MovableMotion.Pose(f, i, 1f);
                    for (int k = 0; k <= 10; k++)
                    {
                        float z = pieces[i].From + (pieces[i].To - pieces[i].From) * k / 10f, u = z / length;
                        foreach (float x in new[] { -4f, 4f })
                        {
                            Vector3 p = pose.At(new Vector3(x + bow * 4f * u * (1f - u), 0f, z));
                            if (Math.Abs(p.Z - length * 0.5f) > length * 0.18f) continue;
                            if (spec.Form == BridgeForm.Tilt) Assert.That(p.Y, Is.GreaterThanOrEqualTo(MovableMotion.Gain(f)), $"{z} m along");
                            else if (spec.Form == BridgeForm.SingleBascule || spec.Form == BridgeForm.RollingBascule) Assert.That(p.Y, Is.GreaterThan(10f), spec.Key);
                            else Assert.Fail($"{spec.Key}: {z} m along lies at {p}");
                        }
                    }
                }
            }
        }

        [Test]
        public void NothingOfAnOpeningBridgeComesDownOnWhatWaitsBehindIt()
        {
            foreach (float length in new[] { 15f, 30f, 61f })
            {
                MovableFrame f = Frame(BridgeForm.RollingBascule, length);
                (float y, float z, float high, float half) = MovableMotion.Counterweight(f);
                for (int k = 0; k <= 20; k++)
                {
                    MovablePose pose = MovableMotion.Pose(f, 0, k / 20f);
                    foreach (float a in new[] { -high, high })
                    {
                        foreach (float b in new[] { -half, half }) Assert.That(pose.At(new Vector3(0f, y + a, z + b)).Y, Is.GreaterThan(5.7f), $"{length} m, {k}/20 open");
                    }
                }
            }
        }

        [Test]
        public void ASlidingDeckClearsTheEndsItGoesUnderAndAFloatingOneTheEndsOverIt()
        {
            foreach (BridgeForm form in new[] { BridgeForm.Retractable, BridgeForm.FloatingDraw })
            {
                MovableFrame f = Frame(form, 48f);
                for (int k = 0; k <= 100; k++)
                {
                    MovablePose end = MovableMotion.Pose(f, 0, k / 100f), slides = MovableMotion.Pose(f, 1, k / 100f);
                    float into = 12f - slides.At(new Vector3(0f, 0f, 12f)).Z;
                    if (into < 0.05f) continue;
                    // Its railing is under the deck over it.
                    Assert.That(end.At(Vector3.Zero).Y - f.Depth - slides.At(Vector3.Zero).Y, Is.GreaterThan(1.1f), $"{form}, {k} per cent open");
                }

                Assert.That(MovableMotion.Pose(f, 1, 1f).At(new Vector3(0f, 0f, 12f)).Z, Is.GreaterThan(1.6f), "clear of the pier");
            }
        }

        [Test]
        public void ACurlingBridgeClosesToARingAndAFoldingOneHoldsTogether()
        {
            MovableFrame curl = Frame(BridgeForm.Curling, 12f, 1.5f);
            (float y, float z) = MovableMotion.Joint(curl, MovableMotion.CurlPanels, 1f);
            Assert.That(Math.Abs(y) + Math.Abs(z), Is.LessThan(1e-3f), "its last end comes back to its first");
            foreach (MovableFrame f in new[] { curl, Frame(BridgeForm.Folding, 26f, 2.5f) })
            {
                List<(float From, float To)> pieces = Pieces(f);
                foreach (float open in new[] { 0.3f, 0.7f, 1f })
                {
                    for (int i = 1; i < pieces.Count; i++)
                    {
                        var joint = new Vector3(0f, 0f, pieces[i].From);
                        Assert.That((MovableMotion.Pose(f, i - 1, open).At(joint) - MovableMotion.Pose(f, i, open).At(joint)).Length(), Is.LessThan(1e-3f), $"{f.Form}, joint {i}, {open}");
                    }
                }
            }
        }

        [Test]
        public void HeightLimitsCountADeckThatStandsUp()
        {
            foreach (BridgeFormSpec spec in Designs)
            {
                float length = spec.MainSpan;
                var span = new BridgeSpan(0f, length, spec.Family, form: spec.Form);
                float over = Rules.SuperstructureAt(span, length * 0.5f), high = 0f;
                MovableFrame f = Frame(spec.Form, length, bow: 20f);
                List<(float From, float To)> pieces = Pieces(f);
                for (int i = 0; i < pieces.Count; i++)
                {
                    for (int k = 0; k <= 10; k++)
                    {
                        foreach (float z in new[] { pieces[i].From, pieces[i].To }) high = Math.Max(high, MovableMotion.Pose(f, i, k / 10f).At(new Vector3(0f, 0f, z)).Y);
                    }
                }

                Assert.That(over, Is.GreaterThanOrEqualTo(high - 0.01f), spec.Key);
            }
        }

        // ------------------------------------------------------------------ in a crossing

        /// <summary>A road 20 m over the ground, or over water from 100 m to 100 m before its end; it bows out by <paramref name="bow"/>.</summary>
        static List<BridgeStation> Crossing(float length, float deck, float bed, bool water, float bow = 0f, float fall = 0f)
        {
            var list = new List<BridgeStation>();
            int n = (int)(length / 5f);
            for (int k = 0; k <= n; k++)
            {
                float x = length * k / n, u = x / length;
                bool wet = water && x > 100f && x < length - 100f;
                list.Add(new BridgeStation(x, deck, k == 0 || k == n ? deck : wet ? bed : 0f, wet ? 0f : float.NaN, x, 4f * bow * u * (1f - u), fall));
            }

            return list;
        }

        static BridgeDesign Design(BridgeForm form, List<BridgeStation> stations, float width = 10f, BridgeRules rules = null)
        {
            BridgeFormSpec spec = Rules.Forms.First(f => f.Form == form);
            return BridgeDesigner.Design(stations, null, width, new BridgeWish(spec.Family.Style()) { Form = form }, rules ?? Rules);
        }

        [Test]
        public void OnePylonStandsWhereTheRestOfTheBridgeHoldsItBack()
        {
            BridgeStructure bridge = Design(BridgeForm.OnePylon, Crossing(600f, 20f, 0f, false)).Structures[0];
            int main = bridge.Spans.FindIndex(s => s.Form == BridgeForm.OnePylon);
            BridgeSpan span = bridge.Spans[main];
            Assert.That(span.Above, Is.EqualTo(bridge.To - span.To > span.From - bridge.From));
            Assert.That(new[] { false, true }.Count(end => BridgeTowers.Stands(span, end)), Is.EqualTo(1));
            float far = span.Above ? 20f : span.Length - 20f, near = span.Length - far;
            Assert.That(BridgeTowers.SuperstructureAt(Rules, bridge.Spans, main, near), Is.GreaterThan(3f * BridgeTowers.SuperstructureAt(Rules, bridge.Spans, main, far)));

            var footings = new List<BridgeFooting>();
            BridgeFoundations.Footings(bridge.Spans, footings);
            Assert.That(footings.Count(f => f.Support == BridgeSupport.Tower), Is.EqualTo(1));
        }

        [Test]
        public void ARowOfPylonsHasSideSpansThatHangFromItsOuterOnes()
        {
            BridgeRules rules = Rules;
            rules.FormByKey("several_pylons").MainSpan = 200f;
            BridgeStructure bridge = Design(BridgeForm.SeveralPylons, Crossing(700f, 40f, 0f, false), rules: rules).Structures[0];
            int[] sides = Enumerable.Range(0, bridge.Spans.Count).Where(i => BridgeTowers.IsSide(bridge.Spans[i])).ToArray();
            Assert.That(sides, Has.Length.EqualTo(2), string.Join(", ", bridge.Spans.Select(s => $"{s.Form} {s.Length:0} m")));
            foreach (int i in sides)
            {
                Assert.That(new[] { false, true }.Count(end => BridgeTowers.HeldFrom(bridge.Spans, i, end)), Is.EqualTo(1), "from the pylon it shares");
                Assert.That(BridgeTowers.HeightAt(rules, bridge.Spans[i], true) + BridgeTowers.HeightAt(rules, bridge.Spans[i], false), Is.Zero, "none of its own");
            }

            int mains = bridge.Spans.Count(s => s.Form == BridgeForm.SeveralPylons && !s.Above);
            var footings = new List<BridgeFooting>();
            BridgeFoundations.Footings(bridge.Spans, footings);
            Assert.That(footings.Count(f => f.Support == BridgeSupport.Tower), Is.EqualTo(mains + 1));
        }

        [Test]
        public void ASelfAnchoredBridgeNeedsNoAnchorages()
        {
            foreach (BridgeForm form in new[] { BridgeForm.SelfAnchored, BridgeForm.SuspensionFootbridge })
            {
                var footings = new List<BridgeFooting>();
                BridgeFoundations.Footings(new[] { new BridgeSpan(0f, 30f, BridgeType.Viaduct), new BridgeSpan(30f, 130f, BridgeType.Suspension, form: form), new BridgeSpan(130f, 160f, BridgeType.Viaduct) }, footings);
                Assert.That(footings.Select(f => f.Support), Is.EqualTo(new[] { BridgeSupport.Abutment, BridgeSupport.Tower, BridgeSupport.Tower, BridgeSupport.Abutment }), form.ToString());
            }
        }

        [Test]
        public void ADoubleSwingBridgeTurnsOnTwoPiers()
        {
            var footings = new List<BridgeFooting>();
            BridgeFoundations.Footings(new[] { new BridgeSpan(0f, 200f, BridgeType.Swing, form: BridgeForm.DoubleSwing) }, footings, 10f);
            Assert.That(footings.Where(f => f.Support == BridgeSupport.Pivot).Select(f => f.Along), Is.EqualTo(new[] { 24f, 176f }).Within(1e-3f));
        }

        [Test]
        public void AFloatingRoadHasNoFoundationsInDeepWaterAndPiersInShallow()
        {
            // The navigation classes ask for a height over the channel; here only the pontoons count.
            BridgeStructure deep = Design(BridgeForm.Floating, Crossing(800f, 60f, -25f, true)).Structures[0], shallow = Design(BridgeForm.Floating, Crossing(800f, 60f, -2f, true)).Structures[0];
            Assert.That(shallow.Spans.Count, Is.EqualTo(deep.Spans.Count));
            Assert.That(deep.PiersInWater, Is.Zero);
            Assert.That(shallow.PiersInWater, Is.GreaterThan(2));
            Assert.That(shallow.Cost - deep.Cost, Is.GreaterThan(0.0), "no foundations, and priced by its height over the water, not over the bed");
            float wet = deep.Spans.First(s => s.From > 100f && s.From < 700f).From;
            Assert.That(BridgePontoon.Floats(deep.Spans, wet, 10f, 25f), Is.True);
            Assert.That(BridgePontoon.Floats(deep.Spans, wet, 10f, 2f), Is.False);
            Assert.That(BridgePontoon.Floats(new[] { new BridgeSpan(0f, 30f, BridgeType.Viaduct) }, 0f, 10f, 25f), Is.False);
        }

        [Test]
        public void APontoonNeedsItsDepthAtTheLowestTideAndNeverTouchesTheDeckAtTheHighest()
        {
            // 6 m deep at the highest tide; the tide takes 3 m of it.
            Assert.That(Design(BridgeForm.Floating, Crossing(800f, 60f, -6f, true)).Structures[0].PiersInWater, Is.Zero);
            Assert.That(Design(BridgeForm.Floating, Crossing(800f, 60f, -6f, true, fall: 3f)).Structures[0].PiersInWater, Is.GreaterThan(2));
            Assert.That(new BridgeStation(0f, 10f, -6f, 0f, fall: 3f).LowWaterDepth, Is.EqualTo(3f));
            Assert.That(new BridgeStation(0f, 10f, -6f, 0f, fall: 8f).LowWaterDepth, Is.Zero, "it falls dry");
            Assert.That(new BridgeStation(0f, 10f, 2f).LowWaterDepth, Is.Zero);

            var size = new BridgePontoon(10f, 100f);
            Assert.That(size.TopAt(4f, 40f, 3f), Is.EqualTo(4f + size.Freeboard).Within(1e-4f), "with room, as it lies");
            Assert.That(size.TopAt(4f, 8f, 3f) + 3f, Is.LessThan(8f));
        }

        [Test]
        public void AStressRibbonHangsAndLeavesLessRoomUnderItsMiddle()
        {
            BridgeRules rules = Rules;
            float thin = rules.DepthAt(BridgeType.Girder, 85f, BridgeForm.StressRibbon);
            Assert.That(OverheadClearance.DepthUnder(BridgeType.Girder, 85f, 0.5f, false, rules, BridgeForm.StressRibbon), Is.EqualTo(thin + 1.7f).Within(1e-3f), "a fiftieth of its span");
            Assert.That(OverheadClearance.DepthUnder(BridgeType.Girder, 85f, 0f, false, rules, BridgeForm.StressRibbon), Is.EqualTo(thin).Within(1e-3f));
            var stations = new[] { new BridgeStation(0f, 20f, 0f), new BridgeStation(85f, 20f, 0f) };
            Assert.That(BridgeDesigner.Underside(stations, new BridgeSpan(0f, 85f, BridgeType.Girder, form: BridgeForm.StressRibbon), 42.5f, rules), Is.EqualTo(20f - thin - 1.7f).Within(1e-3f));
        }

        [Test]
        public void ATiltingBridgeNeedsABowAndLiftsItsDeckByIt()
        {
            BridgeRules rules = Rules;
            Assert.That(BridgeChoice.Fit(rules.FormByKey("tilt"), 80f, BridgeLoads.Foot, 2010, straight: true), Is.EqualTo(BridgeFit.NotBent));
            Assert.That(BridgeChoice.Fit(rules.FormByKey("tilt"), 80f, BridgeLoads.Foot, 2010, straight: false), Is.EqualTo(BridgeFit.Fits));
            Assert.That(Design(BridgeForm.Tilt, Crossing(300f, 8f, -4f, true), 4f).Issues.Select(i => i.Kind), Does.Contain(BridgeIssueKind.NotBent));
            var span = new BridgeSpan(0f, 100f, BridgeType.Bascule, form: BridgeForm.Tilt);
            float low = rules.OpenClearance(span, 5f, 4f, 10f), high = rules.OpenClearance(span, 5f, 4f, -30f);
            Assert.That(low, Is.EqualTo(5f + 5.5f * (float)Math.Sin(40.0 * Math.PI / 180.0)).Within(1e-3f));
            Assert.That(high, Is.GreaterThan(low));
            Assert.That(float.IsPositiveInfinity(rules.OpenClearance(new BridgeSpan(0f, 26f, BridgeType.Bascule, form: BridgeForm.Folding), 5f, 4f, 0f)), Is.True);
        }

        [Test]
        public void EachOpensInItsOwnTime()
        {
            // The part drawn back in a floating bridge takes its type's time: no source gives its own.
            foreach (BridgeFormSpec spec in Rules.Forms) Assert.That(spec.MoveSeconds > 0, Is.EqualTo(MovableMotion.Has(spec.Form) && spec.Form != BridgeForm.FloatingDraw), spec.Key);
        }
    }
}
