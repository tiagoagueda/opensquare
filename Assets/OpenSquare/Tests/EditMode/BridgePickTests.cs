using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The design the game picks by itself for real crossings (#1765), with every design of the table taken as drawn:
    /// by span, traffic, what is under it and the year. True scale, metres; still water at 0.
    /// </summary>
    public class BridgePickTests
    {
        const BridgeLoads Street = BridgeLoads.Road | BridgeLoads.Foot;

        /// <summary>The designs the game takes only when the player asks.</summary>
        static readonly string[] OnRequest =
        {
            "timber_trestle", "steel_trestle", "brick_arch", "covered_bridge", "panel_bridge", "double_deck_truss", "half_through_arch", "green_bridge",
            "canal_bridge_concrete", "canal_bridge_steel", "stress_ribbon", "floating", "several_pylons", "self_anchored", "double_swing", "retractable", "folding", "curling",
            "tilt", "floating_draw",
        };

        static BridgeRules Rules()
        {
            BridgeRules rules = BridgeRules.Default();
            foreach (BridgeFormSpec form in rules.Forms) form.Drawn = true;
            return rules;
        }

        static List<BridgeStation> Profile(float length, float deck, Func<float, float> ground, Func<float, float> water = null, float bend = 0f)
        {
            var list = new List<BridgeStation>();
            int n = (int)Math.Ceiling(length / 4f);
            for (int k = 0; k <= n; k++)
            {
                float x = length * k / n;
                list.Add(new BridgeStation(x, deck, ground(x), water?.Invoke(x) ?? float.NaN, x, bend > 0f ? x * x / (2f * bend) : 0f));
            }

            return list;
        }

        /// <summary>The road is on a bank up to this far from what it crosses.</summary>
        const float Bank = 30f;

        /// <summary>A road over a river 6 m deep, in the middle of 300 m, between its own banks.</summary>
        static List<BridgeStation> River(float wide, float deck) =>
            Profile(300f, deck, x => Math.Abs(x - 150f) < wide * 0.5f ? -6f : Math.Abs(x - 150f) < wide * 0.5f + Bank ? 2f : deck - 1f, x => Math.Abs(x - 150f) < wide * 0.5f ? 0f : float.NaN);

        /// <summary>The design of the span over a place, by its name, and why.</summary>
        static (string, BridgeWhy) At(BridgeDesign design, float x)
        {
            Assert.That(design.Valid, Is.True, string.Join(", ", design.Issues.Select(i => $"{i.Kind} {i.Over} {i.Short}")));
            BridgeSpan span = design.Structures.SelectMany(s => s.Spans).First(s => s.From <= x && s.To >= x);
            return (Rules().FormOf(span.Type, span.Form).Key, span.Why);
        }

        /// <summary>The pick over a gap with nothing under it but what must be cleared, <paramref name="gap"/> metres between piers.</summary>
        static (string, BridgeWhy) Over(float gap, float deck, float top, BridgeLoads loads, int year, float width = 12f, float bend = 0f)
        {
            float length = gap + 400f, a = 200f + 2f, b = 200f + gap - 2f;
            var under = new BridgeObstacle(ObstacleKind.Road, a, b, top, noPiers: true);
            BridgeDesign design = BridgeDesigner.Design(Profile(length, deck, x => x > 200f - Bank && x < 200f + gap + Bank ? 0f : deck - 1f, bend: bend), new[] { under }, width,
                new BridgeWish(BridgeStyle.Auto, loads: loads, year: year), Rules());
            return At(design, 200f + gap * 0.5f);
        }

        [TestCase(1900, 7.5f, "plate_girder", BridgeWhy.Cheapest)]
        [TestCase(1900, 12f, "stone_arch", BridgeWhy.Usual)]
        [TestCase(1930, 12f, "plate_girder", BridgeWhy.Cheapest)]
        [TestCase(1960, 12f, "integral_beam", BridgeWhy.Cheapest)]
        [TestCase(2020, 7.5f, "integral_beam", BridgeWhy.Cheapest)]
        public void AStreetOverARiverFortyMetresWide(int year, float deck, string key, BridgeWhy why)
        {
            BridgeDesign design = BridgeDesigner.Design(River(40f, deck), null, 12f, new BridgeWish(BridgeStyle.Auto, loads: Street, year: year), Rules());
            Assert.That(At(design, 150f), Is.EqualTo((key, why)));
        }

        [TestCase(1890, "stone_arch", BridgeWhy.Usual)]
        [TestCase(1920, "plate_girder", BridgeWhy.Cheapest)]
        [TestCase(2020, "viaduct", BridgeWhy.Cheapest)]
        public void ARailwayOverAValleyThreeHundredMetresWide(int year, string key, BridgeWhy why)
        {
            List<BridgeStation> valley = Profile(500f, 40f, x => x > 100f && x < 400f ? 10f : 39f);
            BridgeDesign design = BridgeDesigner.Design(valley, null, 10f, new BridgeWish(BridgeStyle.Auto, loads: BridgeLoads.Rail, year: year), Rules());
            Assert.That(At(design, 250f), Is.EqualTo((key, why)));
            Assert.That(design.Structures.Single().Spans.Select(s => (s.Type, s.Form)).Distinct().Count(), Is.EqualTo(1), "one design from end to end");
        }

        [TestCase(1920, "suspension")]
        [TestCase(2020, "cable_stayed")]
        [TestCase(0, "cable_stayed")]
        public void AStraitNineHundredMetresWide(int year, string key) => Assert.That(Over(900f, 60f, 45f, Street, year).Item1, Is.EqualTo(key));

        [TestCase(20f, 2020, "timber_beam")]
        [TestCase(25f, 2020, "integral_beam")]
        [TestCase(25f, 1930, "suspension_footbridge")]
        [TestCase(60f, 2020, "glulam_truss")]
        [TestCase(90f, 2020, "suspension_footbridge")]
        public void APathOverARoad(float gap, int year, string key) => Assert.That(Over(gap, 8f, 5f, BridgeLoads.Foot, year, width: 4f).Item1, Is.EqualTo(key));

        [Test]
        public void AMotorwayOverAMotorway()
        {
            Assert.That(Over(39f, 7f, 5f, BridgeLoads.Road, 2020, width: 30f).Item1, Is.EqualTo("integral_beam"));
            Assert.That(Over(39f, 7f, 5f, BridgeLoads.Road, 1930, width: 30f).Item1, Is.EqualTo("plate_girder"));
        }

        [Test]
        public void WhereTheHeadroomIsShortAShallowerDeckIsPickedAndSaysSo()
        {
            Assert.That(Over(16f, 6f, 5f, Street, 2020), Is.EqualTo(("rigid_frame", BridgeWhy.Headroom)));
            Assert.That(Over(16f, 8f, 5f, Street, 2020), Is.EqualTo(("integral_beam", BridgeWhy.Cheapest)));
            Assert.That(Over(12f, 8f, 5f, Street, 2020), Is.EqualTo(("concrete_slab", BridgeWhy.Usual)));

            // 150 m: a truss under the road where there is room for it, else one the road runs through; in a bend, where no truss goes, cables from low pylons.
            Assert.That(Over(150f, 40f, 5f, Street, 2020).Item1, Is.EqualTo("deck_truss"));
            Assert.That(Over(150f, 15f, 5f, Street, 2020), Is.EqualTo(("through_truss", BridgeWhy.Cheapest)), "it costs the same");
            Assert.That(Over(150f, 15f, 5f, Street, 2020, bend: 1_000f), Is.EqualTo(("extradosed", BridgeWhy.Headroom)), "at this span it costs less than a girder");
        }

        [Test]
        public void ALongSpanInAGorgeIsAnArchAndOverAPlainWhatTheYearHas()
        {
            Assert.That(Over(400f, 120f, 5f, Street, 2020).Item1, Is.EqualTo("steel_deck_arch"));
            Assert.That(Over(400f, 40f, 20f, Street, 1930).Item1, Is.EqualTo("cantilever_truss"));
            Assert.That(Over(400f, 40f, 20f, Street, 2020).Item1, Is.EqualTo("cable_stayed"));
        }

        [Test]
        public void ABridgeOpensOnlyWhereShipsDoNotFitUnderIt()
        {
            BridgeDesign Barges(float deck, BridgeLoads loads, bool may, int year = 2020) =>
                BridgeDesigner.Design(River(100f, deck), null, 12f, new BridgeWish(BridgeStyle.Auto, loads: loads, year: year) { MayOpen = may }, Rules());
            BridgeDesign low = Barges(7f, Street, may: true);
            Assert.That(At(low, 150f), Is.EqualTo(("swing", BridgeWhy.Ships)));
            Assert.That(low.Structures.Single().Spans.Count(s => s.Type.IsMovable()), Is.EqualTo(1));
            Assert.That(At(Barges(13f, Street, may: true), 150f).Item1, Is.EqualTo("integral_beam").Or.EqualTo("plate_girder"), "high enough: nothing opens");

            Assert.That(Barges(7f, Street, may: false).Issues.Single().Over, Is.EqualTo(ObstacleKind.Channel), "an imported road is refused, as before");
            Assert.That(Barges(7f, BridgeLoads.HighSpeed, may: true).Valid, Is.False);
            Assert.That(Barges(3f, Street, may: true).Valid, Is.False, "too low for a span that opens too");
        }

        [Test]
        public void TheRareOnesComeOnlyWhenAskedForAndTheOldOnesOnlyInTheirYears()
        {
            BridgeRules rules = Rules();
            Assert.That(rules.Forms.Where(f => !f.Auto).Select(f => f.Key), Is.EquivalentTo(OnRequest));
            var picked = new HashSet<string>();
            BridgeLoads[] all = { BridgeLoads.None, BridgeLoads.Foot, Street, BridgeLoads.Tram, BridgeLoads.Rail, BridgeLoads.HighSpeed, BridgeLoads.Maglev, BridgeLoads.Tube };
            foreach (BridgeLoads loads in all)
            {
                foreach (int year in new[] { 0, 1850, 1900, 1930, 1960, 2020 })
                {
                    for (float span = 6f; span <= 1_995f; span += 9f)
                    {
                        BridgeFormSpec form = BridgeChoice.Best(rules, span, 12f, 20f, new BridgeWish(BridgeStyle.Auto, loads: loads, year: year), true, span,
                            _ => true, null, out BridgeWhy why);
                        string what = $"{form.Key}, {span} m, {loads}, {year}";
                        Assert.That(why, Is.Not.EqualTo(BridgeWhy.Asked).And.Not.EqualTo(BridgeWhy.Ships), what);
                        Assert.That(form.Auto && !form.Family.IsMovable(), Is.True, what);
                        Assert.That(BridgeChoice.Fit(form, span, loads, year, width: 12f), Is.EqualTo(BridgeFit.Fits), what);
                        Assert.That(year == 0 || year >= form.Pick.From && (form.Pick.Until == 0 || year <= form.Pick.Until), Is.True, what);
                        Assert.That(year != 0 || form.Pick.Until == 0, Is.True, what);
                        picked.Add(form.Key);
                    }
                }
            }

            Assert.That(picked, Is.SupersetOf(new[] { "stone_arch", "concrete_slab", "plate_girder", "deck_truss", "cable_stayed", "suspension" }));
        }

        [Test]
        public void TheRulesetsYearsAndSpansNarrowThePickAndNotThePlayer()
        {
            BridgeRules rules = Rules();
            BridgeFormSpec slab = rules.FormByKey("concrete_slab");
            BridgeFormSpec Pick(int year) => BridgeChoice.Best(rules, 12f, 12f, 5f, new BridgeWish(BridgeStyle.Auto, loads: Street, year: year), true, 12f, _ => false, null, out _);
            Assert.That(Pick(1909), Is.Not.SameAs(slab));
            Assert.That(Pick(1910), Is.SameAs(slab));
            slab.Pick.MostSpan = 10f;
            Assert.That(Pick(1910), Is.Not.SameAs(slab));
            Assert.That(BridgeChoice.Fit(slab, 12f, Street, 1909), Is.EqualTo(BridgeFit.Fits), "the player may");
        }
    }
}
