using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The designs a bridge can have (#1765): their records, which fit a span, the game's own pick, and how a chosen
    /// one fills a crossing. True scale, metres.
    /// </summary>
    public class BridgeFormTests
    {
        const float Width = 12f;

        static BridgeRules Rules => BridgeRules.Default();

        static List<BridgeStation> Profile(float length, Func<float, float> ground, Func<float, float> z = null, float deck = 40f)
        {
            var list = new List<BridgeStation>();
            int n = (int)Math.Ceiling(length / 4f);
            for (int k = 0; k <= n; k++)
            {
                float x = length * k / n;
                list.Add(new BridgeStation(x, deck, ground(x), float.NaN, x, z?.Invoke(x) ?? 0f));
            }

            return list;
        }

        /// <summary>A valley 30 m deep from 100 m to 100 m before the end.</summary>
        static Func<float, float> Valley(float length) => x => x > 100f && x < length - 100f ? 10f : 39f;

        /// <summary>The rules with one more design, a copy of a type's first one: a stand-in, not one of the game's.</summary>
        static BridgeRules With(BridgeType type, Action<BridgeFormSpec> change, out BridgeFormSpec added)
        {
            BridgeRules rules = Rules;
            BridgeFormSpec first = rules.FormOf(type);
            added = new BridgeFormSpec("test_design", type, (BridgeForm)200)
            {
                Fill = first.Fill, MaxSpan = first.MaxSpan, MainSpan = first.MainSpan, CostPerSquareMetre = first.CostPerSquareMetre,
                DepthRatio = first.DepthRatio, DepthLeast = first.DepthLeast, PierDepthRatio = first.PierDepthRatio, RiseRatio = first.RiseRatio,
                SagRatio = first.SagRatio, TowerShare = first.TowerShare, Drawn = true,
            };
            change(added);
            rules.Forms = rules.Forms.Concat(new[] { added }).ToArray();
            return rules;
        }

        [Test]
        public void EveryTypeHasItsFirstDesignAndEveryDesignItsOwnNameAndNumber()
        {
            BridgeRules rules = Rules;
            foreach (BridgeType type in (BridgeType[])Enum.GetValues(typeof(BridgeType)))
            {
                Assert.That(rules.FormOf(type).Family, Is.EqualTo(type));
                Assert.That(rules.FormOf(type).Form, Is.EqualTo(BridgeForm.Standard));
                Assert.That(type.Style().Type(), Is.EqualTo(type));
            }

            Assert.That(rules.Forms.Select(f => f.Key), Is.Unique);
            Assert.That(rules.Forms.Select(f => (f.Family, f.Form)), Is.Unique);
            foreach (BridgeFormSpec f in rules.Forms)
            {
                Assert.That(f.MainSpan, Is.LessThanOrEqualTo(f.MaxSpan), f.Key);
                Assert.That(rules.CostOf(f), Is.GreaterThan(0.0), f.Key);
                Assert.That(f.LifeYears == 0 || f.UpkeepPercent > 0.0 || f.Family.IsMovable() || f.Form == BridgeForm.Floating, Is.True, f.Key);
                Assert.That(rules.FormByKey(f.Key), Is.SameAs(f));
            }
        }

        [Test]
        public void TheFirstDesignsKeepTheDepthsRisesAndTowersTheGameHad()
        {
            BridgeRules r = Rules;
            Assert.That((r.DepthAt(BridgeType.Viaduct, 50f), r.DepthAt(BridgeType.Arch, 500f), r.DepthAt(BridgeType.CableStayed, 900f)), Is.EqualTo((1.5f, 1.5f, 2.5f)));
            Assert.That((r.DepthAt(BridgeType.Girder, 40f), r.DepthAt(BridgeType.Girder, 200f)), Is.EqualTo((1.5f, 5f)));
            Assert.That((r.DepthOverPier(BridgeType.Girder, 20f), r.DepthOverPier(BridgeType.Girder, 200f)), Is.EqualTo((1.5f, 10f)));
            Assert.That((r.DepthAt(BridgeType.Suspension, 100f), r.DepthAt(BridgeType.Suspension, 600f), r.DepthAt(BridgeType.Suspension, 2_000f)), Is.EqualTo((3f, 5f, 8f)));
            Assert.That(r.DepthAt(BridgeType.Swing, 140f), Is.EqualTo(4f));
            Assert.That(r.ArchRise(300f), Is.EqualTo(50f));
            Assert.That(r.CableSag(600f), Is.EqualTo(60f).Within(1e-3f));
            Assert.That(r.TowerHeight(BridgeType.CableStayed, 300f), Is.EqualTo(66f).Within(1e-3f));
            Assert.That(r.TowerHeight(BridgeType.Suspension, 600f), Is.EqualTo(66f).Within(1e-3f));
            Assert.That(r.TowerHeight(BridgeType.VerticalLift, 80f), Is.EqualTo(r.LiftRise + 6f));
            Assert.That(r.TowerHeight(BridgeType.Girder, 80f), Is.Zero);
        }

        [Test]
        public void ARoadFromBeforeTheDesignsGetsTheTypesItWasGivenByLength()
        {
            BridgeRules rules = Rules;
            BridgeType Pick(float span, bool archFits) => BridgeChoice.Cheapest(rules, span, Width, 20f, new BridgeWish { AsBefore = true }, true, _ => archFits).Family;
            for (float span = 5f; span <= 2_000f; span += 5f)
            {
                BridgeType expected = span <= 50f ? BridgeType.Viaduct : span <= 260f ? BridgeType.Girder : span <= 550f ? BridgeType.Arch
                    : span <= 1_100f ? BridgeType.CableStayed : BridgeType.Suspension;
                Assert.That(Pick(span, true), Is.EqualTo(expected), $"{span} m");
                if (expected == BridgeType.Arch) expected = BridgeType.CableStayed;
                Assert.That(Pick(span, false), Is.EqualTo(expected), $"{span} m, no room for an arch");
            }

            Assert.That(Pick(3_000f, true), Is.EqualTo(BridgeType.Suspension), "nothing spans it: the longest, which is refused");
        }

        [Test]
        public void ACheaperDesignIsPickedOnlyWhereItFits()
        {
            BridgeRules rules = With(BridgeType.Girder, f =>
            {
                f.Auto = true;
                f.MaxSpan = 100f;
                f.CostPerSquareMetre = 1.0;
                f.FirstYear = 1950;
                f.StraightOnly = true;
                f.Carries = BridgeLoads.Road | BridgeLoads.Foot;
            }, out BridgeFormSpec cheap);
            BridgeFormSpec Pick(float span, BridgeLoads loads, int year, bool straight, bool before = false) =>
                BridgeChoice.Cheapest(rules, span, Width, 20f, new BridgeWish(BridgeStyle.Auto, loads: loads, year: year) { AsBefore = before }, straight, _ => true);
            Assert.That(Pick(80f, BridgeLoads.Road, 1960, true), Is.SameAs(cheap));
            Assert.That(Pick(80f, BridgeLoads.None, 0, true), Is.SameAs(cheap), "nothing known against it");
            Assert.That(Pick(120f, BridgeLoads.Road, 1960, true), Is.Not.SameAs(cheap), "too long");
            Assert.That(Pick(80f, BridgeLoads.Rail, 1960, true), Is.Not.SameAs(cheap), "not for trains");
            Assert.That(Pick(80f, BridgeLoads.Road, 1949, true), Is.Not.SameAs(cheap), "not built yet");
            Assert.That(Pick(80f, BridgeLoads.Road, 1960, false), Is.Not.SameAs(cheap), "the road bends");
            Assert.That(Pick(80f, BridgeLoads.Road, 1960, true, before: true), Is.Not.SameAs(cheap), "a road from before there were designs");
        }

        [Test]
        public void AChosenDesignIsRefusedWithItsReason()
        {
            BridgeRules rules = With(BridgeType.Girder, f =>
            {
                f.FirstYear = 1950;
                f.StraightOnly = true;
                f.Carries = BridgeLoads.Road | BridgeLoads.Foot;
            }, out BridgeFormSpec form);
            List<BridgeStation> straight = Profile(600f, Valley(600f)), bent = Profile(600f, Valley(600f), x => x * x / 2_000f);
            BridgeDesign Design(List<BridgeStation> road, BridgeLoads loads, int year) =>
                BridgeDesigner.Design(road, null, Width, new BridgeWish(BridgeStyle.Girder, form.Form, loads: loads, year: year), rules);

            BridgeDesign fine = Design(straight, BridgeLoads.Road, 1960);
            Assert.That(fine.Valid, Is.True);
            Assert.That(fine.Structures[0].Spans.All(s => s.Type == BridgeType.Girder && s.Form == form.Form), Is.True);
            Assert.That(Design(straight, BridgeLoads.Rail, 1960).Issues.Select(i => i.Kind), Is.EqualTo(new[] { BridgeIssueKind.WrongLoad }));
            BridgeIssue early = Design(straight, BridgeLoads.Road, 1949).Issues.Single();
            Assert.That((early.Kind, early.Year, early.Form), Is.EqualTo((BridgeIssueKind.TooEarly, 1950, form.Form)));
            Assert.That(Design(bent, BridgeLoads.Road, 1960).Issues.Select(i => i.Kind).Distinct(), Is.EqualTo(new[] { BridgeIssueKind.NotStraight }));
        }

        [Test]
        public void AVacuumTubeOrAMaglevHasNoSpanThatOpens()
        {
            foreach (BridgeType type in new[] { BridgeType.Bascule, BridgeType.Swing, BridgeType.VerticalLift })
            {
                Assert.That(BridgeChoice.Fit(Rules.FormOf(type), 50f, BridgeLoads.Tube), Is.EqualTo(BridgeFit.WrongLoad));
                Assert.That(BridgeChoice.Fit(Rules.FormOf(type), 50f, BridgeLoads.Maglev), Is.EqualTo(BridgeFit.WrongLoad));
                Assert.That(BridgeChoice.Fit(Rules.FormOf(type), 50f, BridgeLoads.Rail), Is.EqualTo(BridgeFit.Fits));
            }
        }

        [Test]
        public void SeveralMainSpansFollowOneAnotherWithSideSpansAtTheEnds()
        {
            BridgeRules rules = With(BridgeType.CableStayed, f =>
            {
                f.Fill = BridgeFill.SeveralMains;
                f.MainSpan = 200f;
                f.MaxSpan = 400f;
                f.SideShare = 0.5f;
            }, out BridgeFormSpec form);
            BridgeDesign d = BridgeDesigner.Design(Profile(1_400f, Valley(1_400f)), null, Width, new BridgeWish(BridgeStyle.CableStayed, form.Form), rules);
            BridgeStructure s = d.Structures.Single();
            int first = s.Spans.FindIndex(x => x.Form == form.Form), last = s.Spans.FindLastIndex(x => x.Form == form.Form);
            Assert.That(last - first, Is.GreaterThanOrEqualTo(2), "several");
            for (int i = first; i <= last; i++)
            {
                Assert.That(s.Spans[i].Form, Is.EqualTo(form.Form), "one after another");
                Assert.That(s.Spans[i].Length, Is.InRange(100f, 400f));
            }

            Assert.That(first, Is.GreaterThan(0));
            Assert.That(last, Is.LessThan(s.Spans.Count - 1));
            for (int i = 1; i < s.Spans.Count; i++) Assert.That(s.Spans[i].From, Is.EqualTo(s.Spans[i - 1].To), "no gap");
        }

        [Test]
        public void SideSpansAreJoinedUpToTheirShareAndNoFurther()
        {
            var form = new BridgeFormSpec("test_design", BridgeType.CableStayed, (BridgeForm)200) { MaxSpan = 400f, MainSpan = 200f, SideShare = 0.5f };
            var spans = new List<(float from, float to)>();
            for (int i = 0; i < 4; i++) spans.Add((i * 30f, i * 30f + 30f));
            spans.Add((120f, 320f));
            for (int i = 0; i < 4; i++) spans.Add((320f + i * 30f, 350f + i * 30f));
            var mains = new List<bool>();
            BridgeChoice.LayMains(spans, 4, form, several: false, mains);
            Assert.That(spans, Is.EqualTo(new[] { (0f, 30f), (30f, 120f), (120f, 320f), (320f, 410f), (410f, 440f) }));
            Assert.That(mains, Is.EqualTo(new[] { false, false, true, false, false }));
        }

        [Test]
        public void ASectionTellsWhatItsBridgesCarry()
        {
            CrossSection Of(TrackNetwork network, params LaneType[] lanes)
            {
                var section = new CrossSection("test", "test", RoadClass.Local, 10f, lanes.Select(l => new LaneSpec(l, LaneDirection.Both, 3f, Surface.Asphalt)).ToArray());
                Assert.That(section.Network, Is.EqualTo(network));
                return section;
            }

            Assert.That(BridgeTraffic.Of(null), Is.EqualTo(BridgeLoads.None));
            Assert.That(BridgeTraffic.Of(Of(TrackNetwork.Road, LaneType.Sidewalk, LaneType.Biking)), Is.EqualTo(BridgeLoads.Foot));
            Assert.That(BridgeTraffic.Of(Of(TrackNetwork.Road, LaneType.Sidewalk, LaneType.Driving, LaneType.Bus)), Is.EqualTo(BridgeLoads.Foot | BridgeLoads.Road));
            Assert.That(BridgeTraffic.Of(Of(TrackNetwork.Road, LaneType.Driving, LaneType.LightRail)), Is.EqualTo(BridgeLoads.Road | BridgeLoads.Tram));
        }

        [Test]
        public void TheMenuGreysWhatCannotBeHadAndSaysWhy()
        {
            BridgeRules rules = BridgeRules.Default();
            BridgeFormSpec bascule = rules.FormOf(BridgeType.Bascule), arch = rules.FormOf(BridgeType.Arch);
            Assert.That(BridgeChoice.Refusal(bascule, 40f, BridgeLoads.Road, 2026, true), Is.Null);
            BridgeIssue issue = BridgeChoice.Refusal(bascule, 130f, BridgeLoads.Road, 2026, true).Value;
            Assert.That(issue.Kind, Is.EqualTo(BridgeIssueKind.StyleCannotSpan));
            Assert.That(issue.Short, Is.EqualTo(130f - bascule.MaxSpan).Within(1e-3f));
            Assert.That(BridgeChoice.Refusal(bascule, 0f, BridgeLoads.Maglev, 2026, true).Value.Kind, Is.EqualTo(BridgeIssueKind.WrongLoad));
            BridgeFormSpec early = arch.Clone();
            early.FirstYear = 1990;
            issue = BridgeChoice.Refusal(early, 0f, BridgeLoads.Road, 1950, true).Value;
            Assert.That((issue.Kind, issue.Year), Is.EqualTo((BridgeIssueKind.TooEarly, 1990)));
            Assert.That(BridgeChoice.Refusal(early, 0f, BridgeLoads.Road, 0, true), Is.Null, "the editor has no year");
        }

        [Test]
        public void ADesignWithoutADrawingIsNeverPickedByTheGame()
        {
            BridgeRules rules = With(BridgeType.Girder, f =>
            {
                f.Auto = true;
                f.CostPerSquareMetre = 1.0;
                f.Drawn = false;
            }, out BridgeFormSpec cheap);
            Assert.That(BridgeChoice.Cheapest(rules, 80f, Width, 20f, default, true, _ => true), Is.Not.SameAs(cheap));
        }

        [Test]
        public void ARatioFollowsThePriceOfTheViaductAndUpkeepFollowsThePrice()
        {
            BridgeRules rules = Rules;
            BridgeFormSpec truss = rules.FormByKey("through_truss");
            Assert.That(rules.CostOf(truss), Is.EqualTo(3_215.0));
            Assert.That(rules.UpkeepCentsOf(truss.Family, truss.Form, 7L), Is.EqualTo(3_858L), "1.2 % of it a year");
            Assert.That(rules.UpkeepCentsOf(BridgeType.Girder, BridgeForm.Standard, 7L), Is.EqualTo(7L), "the family's own");
            Assert.That((rules.LifeYearsOf(truss.Family, truss.Form, 60.0), rules.LifeYearsOf(BridgeType.Arch, BridgeForm.Standard, 60.0)), Is.EqualTo((70.0, 60.0)));
            rules.FormOf(BridgeType.Viaduct).CostPerSquareMetre = 1_000.0;
            Assert.That(rules.CostOf(truss), Is.EqualTo(1_286.0));
            truss.CostPerSquareMetre = 500.0;
            Assert.That(rules.CostOf(truss), Is.EqualTo(500.0), "a price of its own goes first");
        }

        [Test]
        public void ADeckCostsMoreForTrainsAndForPeopleOnFoot()
        {
            BridgeRules rules = Rules;
            double Cost(BridgeForm form, BridgeType type, BridgeLoads loads) => rules.SpanCost(type, 20f, 5f, 0f, form, loads);
            double road = Cost(BridgeForm.Standard, BridgeType.Viaduct, BridgeLoads.Road);
            Assert.That(road, Is.EqualTo(Cost(BridgeForm.Standard, BridgeType.Viaduct, BridgeLoads.None)));
            Assert.That(Cost(BridgeForm.Standard, BridgeType.Viaduct, BridgeLoads.Road | BridgeLoads.Foot), Is.EqualTo(road));
            Assert.That(Cost(BridgeForm.Standard, BridgeType.Viaduct, BridgeLoads.Rail), Is.EqualTo(road * rules.RailFactor).Within(1e-6));
            Assert.That(Cost(BridgeForm.Standard, BridgeType.Viaduct, BridgeLoads.Foot), Is.EqualTo(road * rules.FootFactor).Within(1e-6));
            Assert.That(Cost(BridgeForm.StressRibbon, BridgeType.Girder, BridgeLoads.Foot), Is.EqualTo(Cost(BridgeForm.StressRibbon, BridgeType.Girder, BridgeLoads.None)),
                "priced as a footbridge");
        }

        [Test]
        public void AMetreOfATallPierCostsMoreThanOneOfALowPier()
        {
            BridgeRules rules = Rules;
            Assert.That(rules.PierCost(-3f), Is.Zero);
            Assert.That(rules.PierCost(5f), Is.EqualTo(5.0 * rules.PerMetreHigh).Within(1e-6));
            Assert.That(rules.PierCost(10f), Is.EqualTo(10.0 * rules.PerMetreHigh).Within(1e-6));
            Assert.That(rules.PierCost(12.5f), Is.EqualTo(12.5 * rules.PerMetreHigh * 1.055).Within(1e-3));
            Assert.That(rules.PierCost(25f) / rules.PierCost(10f), Is.EqualTo(3.7).Within(0.05), "as the source has it");
            Assert.That(rules.PierCost(50f), Is.EqualTo(2.0 * rules.PierCost(25f)).Within(1e-3));
            Assert.That(rules.Clone().PierHeights, Is.Not.SameAs(rules.PierHeights));
        }

        [Test]
        public void ADesignMayBeTooNarrowOrTooShortForARoadOrHaveNoRoomUnderIt()
        {
            BridgeRules rules = Rules;
            BridgeIssueKind[] Kinds(BridgeForm form, BridgeType type, float length, float width, float deck = 40f) =>
                BridgeDesigner.Design(Profile(length, Valley(length), deck: deck), null, width, new BridgeWish(type.Style(), form), rules).Issues.Select(i => i.Kind).Distinct().ToArray();
            Assert.That(Kinds(BridgeForm.PonyTruss, BridgeType.Girder, 400f, 12f), Is.Empty);
            Assert.That(Kinds(BridgeForm.PonyTruss, BridgeType.Girder, 400f, 18f), Is.EqualTo(new[] { BridgeIssueKind.TooWide }));
            Assert.That(BridgeChoice.Refusal(rules.FormByKey("pony_truss"), 0f, BridgeLoads.Road, 2026, true, 18f).Value.Short, Is.EqualTo(3f).Within(1e-3f));
            Assert.That(Kinds(BridgeForm.IntegralBeam, BridgeType.Viaduct, 300f, 12f), Is.Empty);
            Assert.That(Kinds(BridgeForm.IntegralBeam, BridgeType.Viaduct, 600f, 12f), Is.EqualTo(new[] { BridgeIssueKind.TooLongInAll }));
            Assert.That(Kinds(BridgeForm.ConcreteDeckArch, BridgeType.Arch, 400f, 12f), Is.Empty);

            // A flat plain 7 m down has no room for an arch between a road that must be spanned without piers.
            var road = new BridgeObstacle(ObstacleKind.Road, 150f, 250f, 5f, noPiers: true);
            List<BridgeStation> low = Profile(400f, _ => 0f, deck: 7f);
            Assert.That(BridgeDesigner.Design(low, new[] { road }, 12f, new BridgeWish(BridgeStyle.Arch, BridgeForm.ConcreteDeckArch), rules).Issues.Select(i => i.Kind),
                Does.Contain(BridgeIssueKind.NoRoomUnder));
            BridgeDesign tied = BridgeDesigner.Design(low, new[] { road }, 12f, new BridgeWish(BridgeStyle.Arch, BridgeForm.TiedArch), rules);
            Assert.That(tied.Valid, Is.True);
            Assert.That(tied.Main.Above, Is.True);
        }

        [Test]
        public void ATrussOverTheRoadCountsForHeightLimits()
        {
            BridgeRules rules = Rules;
            var through = new BridgeSpan(0f, 100f, BridgeType.Girder, form: BridgeForm.ThroughTruss);
            Assert.That(rules.SuperstructureAt(through, 50f), Is.EqualTo(10f));
            Assert.That(rules.SuperstructureAt(new BridgeSpan(0f, 40f, BridgeType.Girder, form: BridgeForm.ThroughTruss), 20f), Is.EqualTo(7.6f), "no lower than traffic needs");
            Assert.That(rules.SuperstructureAt(new BridgeSpan(0f, 100f, BridgeType.Girder, form: BridgeForm.DeckTruss), 50f), Is.Zero);
            Assert.That(rules.DepthAt(BridgeType.Girder, 100f, BridgeForm.DeckTruss), Is.EqualTo(10f));
        }

        [Test]
        public void AVaultLeavesTheRoomUnderItsRoundLineAndNoneBesideItsPiers()
        {
            BridgeRules rules = Rules;
            const float length = 18.1f;
            float Depth(float u) => OverheadClearance.DepthUnder(BridgeType.Arch, length, u, false, rules, BridgeForm.BrickArch);
            float depth = rules.DepthAt(BridgeType.Arch, length, BridgeForm.BrickArch), rise = rules.ArchRise(length, BridgeForm.BrickArch);
            Assert.That(Depth(0.5f), Is.EqualTo(depth).Within(1e-4f));
            Assert.That(Depth(0f), Is.EqualTo(depth + rise).Within(1e-4f));
            Assert.That(Depth(0.25f), Is.LessThan(depth + rise * 0.25f), "rounder than a parabola, so more room");
            float pier = BridgeArchShape.VaultPierHalf(BridgeForm.BrickArch, length) / length;
            Assert.That(Depth(pier * 0.9f), Is.EqualTo(depth + rise).Within(1e-4f), "the pier itself");
            for (int i = 1; i <= 20; i++)
            {
                Assert.That(Depth(0.5f - i * 0.025f), Is.GreaterThanOrEqualTo(Depth(0.5f - (i - 1) * 0.025f)));
                Assert.That(Depth(0.5f - i * 0.025f), Is.EqualTo(Depth(0.5f + i * 0.025f)).Within(1e-3f));
            }

            foreach (float span in new[] { 12f, 25f, 40f })
            {
                foreach (BridgeForm form in new[] { BridgeForm.StoneArch, BridgeForm.BrickArch })
                {
                    Assert.That(BridgeArchShape.VaultPierHalf(form, span), Is.LessThan(rules.PierMargin), $"{form} {span}");
                }
            }
        }

        [Test]
        public void AnArchThroughTheDeckCountsUnderItAndOverIt()
        {
            BridgeRules rules = Rules;
            const float length = 300f;
            var span = new BridgeSpan(0f, length, BridgeType.Arch, above: true, form: BridgeForm.HalfThroughArch);
            BridgeFormSpec spec = rules.FormOf(BridgeType.Arch, BridgeForm.HalfThroughArch);
            float rise = rules.ArchRise(length, BridgeForm.HalfThroughArch);
            Assert.That(rules.SuperstructureAt(span, length * 0.5f), Is.EqualTo(rise * (1f - spec.BelowShare)).Within(1e-3f));
            Assert.That(OverheadClearance.DepthUnder(BridgeType.Arch, length, 0.5f, true, rules, BridgeForm.HalfThroughArch), Is.EqualTo(spec.DepthAt(length)).Within(1e-4f));
            Assert.That(OverheadClearance.DepthUnder(BridgeType.Arch, length, 0f, true, rules, BridgeForm.HalfThroughArch),
                Is.EqualTo(rise * spec.BelowShare + spec.RibAt(length)).Within(1e-3f));
            Assert.That(OverheadClearance.DepthUnder(BridgeType.Arch, length, 0f, true, rules, BridgeForm.TiedArch), Is.EqualTo(rules.DepthAt(BridgeType.Arch, length, BridgeForm.TiedArch)).Within(1e-4f));

            // A road beside the bank, where the arch comes down, is in its way; the same road under the middle is not.
            List<BridgeStation> low = Profile(400f, _ => 0f, deck: 9f);
            bool Fits(float from, float to) => BridgeDesigner.ArchFitsUnder(low, new[] { new BridgeObstacle(ObstacleKind.Road, from, to, 5f, noPiers: true) }, 50f, 350f, rules,
                BridgeForm.HalfThroughArch, overObstaclesOnly: true, above: true);
            Assert.That(Fits(196f, 204f), Is.True);
            Assert.That(Fits(60f, 68f), Is.False);
            IEnumerable<BridgeIssueKind> Issues(float from, float to) => BridgeDesigner.Design(low, new[] { new BridgeObstacle(ObstacleKind.Road, from, to, 5f, noPiers: true) }, 12f,
                new BridgeWish(BridgeStyle.Arch, BridgeForm.HalfThroughArch), rules).Issues.Select(i => i.Kind);
            Assert.That(Issues(196f, 204f), Has.No.Member(BridgeIssueKind.NoRoomUnder));
            Assert.That(Issues(90f, 310f), Does.Contain(BridgeIssueKind.NoRoomUnder), "a road as wide as its span");

            var footings = new List<BridgeFooting>();
            BridgeFoundations.Footings(new[] { span }, footings);
            Assert.That(footings.Select(x => x.Support), Is.All.EqualTo(BridgeSupport.Springing), "it pushes outwards");
        }

        [Test]
        public void TheRibsOfADeckArchTakeRoomUnderItsDeck()
        {
            BridgeRules rules = Rules;
            float Under(BridgeForm form, float length, float u = 0.5f) => OverheadClearance.DepthUnder(BridgeType.Arch, length, u, false, rules, form);
            Assert.That(Under(BridgeForm.ConcreteDeckArch, 144f), Is.EqualTo(1.5f + 2f).Within(1e-4f));
            Assert.That(Under(BridgeForm.SteelDeckArch, 300f), Is.EqualTo(1.5f + 5f).Within(1e-4f));
            Assert.That(Under(BridgeForm.SteelDeckArch, 480f), Is.EqualTo(1.5f + 10f).Within(1e-4f), "a truss is a quarter deeper");
            Assert.That(Under(BridgeForm.GlulamArch, 45f), Is.EqualTo(1.5f + 1f).Within(1e-4f));
            Assert.That(Under(BridgeForm.Standard, 144f), Is.EqualTo(1.5f).Within(1e-4f), "bridges from before keep their room");
        }

        [Test]
        public void TheRoadToolsDoNotOfferACanalsTrough()
        {
            foreach (BridgeFormSpec form in BridgeFormSpec.Defaults())
            {
                if (form.Carries == BridgeLoads.Canal) Assert.That(form.Offered, Is.False, form.Key);
                else Assert.That(form.Offered, Is.EqualTo(form.Drawn), form.Key);
            }
        }

        [Test]
        public void EveryFamilyOfTheMenuHasADesign()
        {
            foreach (BridgeGroup group in (BridgeGroup[])System.Enum.GetValues(typeof(BridgeGroup)))
            {
                Assert.That(System.Linq.Enumerable.Any(BridgeFormSpec.Defaults(), f => f.Group == group && f.Drawn), Is.True, group.ToString());
            }
        }

        [Test]
        public void ADesignKnowsTheLongestGapNoPierMayStandIn()
        {
            var stations = new System.Collections.Generic.List<BridgeStation>();
            for (int i = 0; i <= 40; i++) stations.Add(new BridgeStation(i * 10f, 12f, i == 0 || i == 40 ? 12f : 0f));
            var obstacles = new[] { new BridgeObstacle(ObstacleKind.Road, 100f, 120f, 5f, true), new BridgeObstacle(ObstacleKind.Rail, 200f, 260f, 6f, true) };
            foreach (BridgeStyle style in new[] { BridgeStyle.Auto, BridgeStyle.Viaduct, BridgeStyle.Suspension })
            {
                BridgeDesign design = BridgeDesigner.Design(stations, obstacles, 12f, style, BridgeRules.Default());
                Assert.That(design.LongestGap, Is.EqualTo(60f + 2f * BridgeRules.Default().PierMargin).Within(0.01f), style.ToString());
                Assert.That(design.GapStraight, Is.True);
            }
        }

        [Test]
        public void TheThinnestDeckIsNoDeeperThanAnyDesignsAtAnySpan()
        {
            var rules = new BridgeRules();
            float thinnest = rules.ThinnestDeck();
            Assert.That(thinnest, Is.InRange(0.1f, 1f));
            foreach (BridgeFormSpec form in rules.Forms)
            {
                for (float span = 5f; span <= form.MaxSpan; span += 5f) Assert.That(form.DepthAt(span), Is.GreaterThanOrEqualTo(thinnest), form.Key);
            }
        }
    }
}
