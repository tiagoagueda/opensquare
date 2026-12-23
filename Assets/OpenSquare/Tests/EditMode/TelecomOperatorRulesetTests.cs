using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Utilities;
using OpenSquare.Scripting;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The rulesets' <c>telecom_operator</c> table (issue #1412), read the way a game reads it.</summary>
    public class TelecomOperatorRulesetTests
    {
        static SimClock Clock => SimClock.Create(42, GameCalendar.DefaultStartMs);

        static Ruleset Read(string table) => Ruleset.FromSource("test", "return { id = 'x', " + table + " }", "x.lua", Clock);

        [Test]
        public void TheGenericRulesSpellOutTheDefaults()
        {
            string file = Path.Combine(Application.streamingAssetsPath, "Packages", "core.rules", "rulesets", "default.lua");
            using Ruleset r = Ruleset.FromSource("core.rules", File.ReadAllText(file), "rulesets/default.lua", Clock);
            TelecomOperatorRules read = r.TelecomOperator, defaults = new TelecomOperatorRules();
            foreach (System.Reflection.FieldInfo f in typeof(TelecomOperatorRules).GetFields())
            {
                if (!f.IsStatic) Assert.That(f.GetValue(read), Is.EqualTo(f.GetValue(defaults)), f.Name);
            }
        }

        [Test]
        public void WhatIsLeftOutKeepsTheDefaults()
        {
            using Ruleset r = Read("telecom_operator = { fibre_price = 25.5, max_price = 2 }");
            Assert.That(r.TelecomOperator.FibrePriceCents, Is.EqualTo(2_550));
            Assert.That(r.TelecomOperator.MaxPrices.FibreCents, Is.EqualTo(5_100));
            Assert.That(r.TelecomOperator.MobilePriceCents, Is.EqualTo(1_200));
        }

        [Test]
        public void BadTablesAreRefused()
        {
            Assert.Throws<ScriptException>(() => Read("telecom_operator = { price = 30 }").Dispose());
            Assert.Throws<ScriptException>(() => Read("telecom_operator = { fibre_take_up = 1.5 }").Dispose());
            Assert.Throws<ScriptException>(() => Read("telecom_operator = { max_price = 0.5 }").Dispose());
        }
    }
}
