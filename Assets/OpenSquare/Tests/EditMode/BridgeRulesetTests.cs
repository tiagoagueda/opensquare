using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>The rulesets' <c>bridges</c> table with its designs (issue #1765), read the way a game reads it.</summary>
    public class BridgeRulesetTests
    {
        static SimClock Clock => SimClock.Create(42, GameCalendar.DefaultStartMs);

        static Ruleset Read(string bridges) =>
            Ruleset.FromSource("test", "return { id = 'x', bridges = { " + bridges + " } }", "x.lua", Clock);

        [Test]
        public void ADesignsFiguresAreReadAndTheOthersStay()
        {
            using Ruleset r = Read("rail_factor = 1.5, foot_factor = 2, pier_heights = { { height = 5, factor = 1 }, { height = 40, factor = 3 } }, " +
                "forms = { through_truss = { price_ratio = 1.25, height_ratio = 8, height_least = 6, most_width = 14, most_length = 400, " +
                "upkeep_percent = 1.1, life_years = 80, carries = { 'rail', 'canal' } } }");
            BridgeRules rules = r.Bridges;
            BridgeFormSpec truss = rules.FormOf(BridgeType.Girder, BridgeForm.ThroughTruss), was = BridgeRules.Default().FormOf(BridgeType.Girder, BridgeForm.ThroughTruss);
            Assert.That(truss.PriceRatio, Is.EqualTo(1.25).Within(1e-9));
            Assert.That(truss.HeightAt(80f), Is.EqualTo(10f).Within(1e-3f));
            Assert.That(truss.HeightAt(20f), Is.EqualTo(6f).Within(1e-3f));
            Assert.That(truss.MostWidth, Is.EqualTo(14f));
            Assert.That(truss.MostLength, Is.EqualTo(400f));
            Assert.That(truss.UpkeepPercent, Is.EqualTo(1.1).Within(1e-9));
            Assert.That(truss.LifeYears, Is.EqualTo(80));
            Assert.That(truss.Carries, Is.EqualTo(BridgeLoads.Rail | BridgeLoads.Canal));
            Assert.That(truss.MaxSpan, Is.EqualTo(was.MaxSpan), "what the ruleset leaves out");
            Assert.That(rules.RailFactor, Is.EqualTo(1.5).Within(1e-9));
            Assert.That(rules.FootFactor, Is.EqualTo(2.0).Within(1e-9));
            Assert.That(rules.PierHeights, Has.Length.EqualTo(2));
        }

        [Test]
        public void WhenTheGamePicksADesignIsReadToo()
        {
            using Ruleset r = Read("forms = { covered_bridge = { auto = true, pick_first = true, pick_from = 1820, pick_until = 1899, pick_least_span = 20, " +
                "pick_most_span = 40.5, pick_for = { 'foot', 'road' } }, viaduct = { auto = false } }");
            BridgeFormSpec covered = r.Bridges.FormByKey("covered_bridge");
            Assert.That(covered.Auto && covered.Pick.First, Is.True);
            Assert.That((covered.Pick.From, covered.Pick.Until, covered.Pick.LeastSpan, covered.Pick.MostSpan), Is.EqualTo((1820, 1899, 20f, 40.5f)));
            Assert.That(covered.Pick.For, Is.EqualTo(BridgeLoads.Foot | BridgeLoads.Road));
            Assert.That(r.Bridges.FormByKey("viaduct").Auto, Is.False);
            Assert.That(r.Bridges.FormByKey("concrete_slab").Pick.From, Is.EqualTo(1910), "what the ruleset leaves out");
            Assert.Throws<ScriptException>(() => Read("forms = { arch = { pick_from = 1950, pick_until = 1900 } }").Dispose());
            Assert.Throws<ScriptException>(() => Read("forms = { arch = { pick_least_span = 90, pick_most_span = 40 } }").Dispose());
            Assert.Throws<ScriptException>(() => Read("forms = { concrete_slab = { pick_least_span = 20 } }").Dispose(), "above the most the game has for it");
            Assert.DoesNotThrow(() => Read("forms = { concrete_slab = { pick_least_span = 20, pick_most_span = 0 } }").Dispose(), "0 is no limit");
        }

        [Test]
        public void TowersWidthsAndHeightsFromUnderneathAreRead()
        {
            using Ruleset r = Read("forms = { steel_trestle = { tower_span = 10 }, green_bridge = { least_width = 40 }, pony_truss = { height_ratio = 10, height_least = 0.5, height_from_under = true } }");
            BridgeFormSpec pony = r.Bridges.FormByKey("pony_truss");
            Assert.That(r.Bridges.FormByKey("steel_trestle").TowerSpan, Is.EqualTo(10f));
            Assert.That(r.Bridges.FormByKey("green_bridge").HalfOf(3f), Is.EqualTo(20f));
            Assert.That(pony.HeightAt(30f), Is.EqualTo(System.Math.Max(0.5f, 3f - pony.DepthAt(30f))).Within(1e-3f));
        }

        [Test]
        public void AnArchsRibsAndWhereItSpringsAreRead()
        {
            using Ruleset r = Read("forms = { half_through_arch = { rib_ratio = 50, below_share = 0.25 } }");
            BridgeFormSpec arch = r.Bridges.FormOf(BridgeType.Arch, BridgeForm.HalfThroughArch);
            Assert.That(arch.RibAt(200f), Is.EqualTo(4f).Within(1e-4f));
            Assert.That(BridgeArchShape.Crown(arch, 200f), Is.EqualTo(0.75f * arch.RiseAt(200f)).Within(1e-3f));
            Assert.Throws<ScriptException>(() => Read("forms = { half_through_arch = { below_share = 1.5 } }").Dispose());
        }

        [Test]
        public void WhatABridgeMayCarryIsTheRulesets()
        {
            using Ruleset r = Read("lines = { transmission_length = 250, transmission_span = 60, gas_under_closed_decks = true }, forms = { girder = { deck_space = 'open' } }");
            Assert.That(r.Bridges.TransmissionLength, Is.EqualTo(250f));
            Assert.That(r.Bridges.TransmissionSpan, Is.EqualTo(60f));
            Assert.That(r.Bridges.GasUnderClosedDecks, Is.True);
            Assert.That(r.Bridges.FormOf(BridgeType.Girder, BridgeForm.Standard).Space, Is.EqualTo(BridgeDeckSpace.Open));
            using Ruleset none = Read("rail_factor = 1.5");
            Assert.That(none.Bridges.TransmissionLength, Is.EqualTo(BridgeRules.Default().TransmissionLength), "what the ruleset leaves out");
            Assert.That(none.Bridges.FormOf(BridgeType.Girder, BridgeForm.Standard).Space, Is.EqualTo(BridgeDeckSpace.Box));
            Assert.Throws<ScriptException>(() => Read("forms = { girder = { deck_space = 'cellar' } }").Dispose());
            Assert.Throws<ScriptException>(() => Read("lines = { transmission_length = -1 }").Dispose());
        }

        [Test]
        public void HowLongASpanMovesAndWhetherItsRoadMustBowAreRead()
        {
            using Ruleset r = Read("forms = { tilt = { move_seconds = 300, bent_only = false } }");
            BridgeFormSpec tilt = r.Bridges.FormByKey("tilt");
            Assert.That(tilt.MoveSeconds, Is.EqualTo(300));
            Assert.That(tilt.BentOnly, Is.False);
            Assert.That(r.Bridges.FormByKey("folding").MoveSeconds, Is.EqualTo(BridgeRules.Default().FormByKey("folding").MoveSeconds));
        }

        [Test]
        public void AnUnknownDesignAndPierHeightsOutOfOrderAreErrors()
        {
            Assert.Throws<ScriptException>(() => Read("forms = { rope = { max_span = 20 } }").Dispose());
            Assert.Throws<ScriptException>(() => Read("pier_heights = { { height = 20, factor = 1 }, { height = 10, factor = 2 } }").Dispose());
        }
    }
}
