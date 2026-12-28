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
        public void AnArchsRibsAndWhereItSpringsAreRead()
        {
            using Ruleset r = Read("forms = { half_through_arch = { rib_ratio = 50, below_share = 0.25 } }");
            BridgeFormSpec arch = r.Bridges.FormOf(BridgeType.Arch, BridgeForm.HalfThroughArch);
            Assert.That(arch.RibAt(200f), Is.EqualTo(4f).Within(1e-4f));
            Assert.That(BridgeArchShape.Crown(arch, 200f), Is.EqualTo(0.75f * arch.RiseAt(200f)).Within(1e-3f));
            Assert.Throws<ScriptException>(() => Read("forms = { half_through_arch = { below_share = 1.5 } }").Dispose());
        }

        [Test]
        public void AnUnknownDesignAndPierHeightsOutOfOrderAreErrors()
        {
            Assert.Throws<ScriptException>(() => Read("forms = { rope = { max_span = 20 } }").Dispose());
            Assert.Throws<ScriptException>(() => Read("pier_heights = { { height = 20, factor = 1 }, { height = 10, factor = 2 } }").Dispose());
        }
    }
}
