using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>Money as the game's currency shows it (issue #772, docs/RULESETS.md "Currency"). Pure: runs in .NET too.</summary>
    public class CurrencyTests
    {
        Currency m_Before, m_OfRuleset;

        [SetUp]
        public void SetUp()
        {
            m_Before = Currency.Current;
            m_OfRuleset = Currency.OfRuleset;
        }

        [TearDown]
        public void TearDown()
        {
            Currency.Current = m_Before;
            Currency.OfRuleset = m_OfRuleset;
            Translations.Use(Translations.English, null);
        }

        // The number as the language in use writes it, so the test does not depend on it.
        static string N(double value, string format = "#,0") => value.ToString(format, Translations.Culture);

        static string Minus => Translations.Culture.NumberFormat.NegativeSign;

        [Test]
        public void WithoutACurrencyTheNumberIsBare()
        {
            Currency.Current = Currency.None;
            Assert.That(DisplayUnits.Money(1_234_567), Is.EqualTo(N(1_234_567)));
            Assert.That(DisplayUnits.Money(-25), Is.EqualTo(Minus + N(25)));
            Assert.That(DisplayUnits.Money(-0.2), Is.EqualTo(N(0)), "nothing has no sign");
        }

        [Test]
        public void TheSymbolGoesWhereTheFormatSaysAndTheSignBeforeBoth()
        {
            Currency.Current = Currency.Create("EUR", "€", "{amount} {symbol}");
            Assert.That(DisplayUnits.Money(1500), Is.EqualTo(N(1500) + " €"), "the space does not break");
            Assert.That(DisplayUnits.Money(1.5, "#,0.00"), Is.EqualTo(N(1.5, "#,0.00") + " €"));
            Currency.Current = Currency.Create("USD", "$", "{symbol}{amount}");
            Assert.That(DisplayUnits.Money(-1500), Is.EqualTo(Minus + "$" + N(1500)));
            Assert.That(Currency.Create("", "kr").Format, Is.EqualTo("{symbol}{amount}"), "left out, the symbol goes first");
        }

        [Test]
        public void AnAmountOfAGoodIsNoMoney()
        {
            // Issue #1788: 1500 milli-units are 1.5 tonnes, whatever the currency and its scale.
            Currency.Current = Currency.Create("JPY", "¥", "{symbol}{amount}", 160);
            Assert.That(DisplayUnits.GoodsAmount(1_500), Is.EqualTo(N(1.5, "#,0.#")));
            Assert.That(DisplayUnits.GoodsAmount(12_345_000), Is.EqualTo(N(12_345)));
        }

        [Test]
        public void ThePriceScaleChangesOnlyWhatIsShown()
        {
            Currency.Current = Currency.Create("JPY", "¥", "{symbol}{amount}", 160);
            Assert.That(DisplayUnits.Money(10), Is.EqualTo("¥" + N(1600)));
            Assert.That(DisplayUnits.ShortMoney(-10_000, v => N(v / 1000) + "k"), Is.EqualTo(Minus + "¥" + N(1600) + "k"));
        }

        // ---------- Short figures (issue #1697) ----------

        [TestCase(0, "0")]
        [TestCase(840, "840")]
        [TestCase(999.4, "999")]
        [TestCase(999.6, "1k")]
        [TestCase(840_000, "840k")]
        [TestCase(999_400, "999k")]
        [TestCase(999_950, "1.0M")]
        [TestCase(1_200_000, "1.2M")]
        [TestCase(999_940_000, "999.9M")]
        [TestCase(999_960_000, "1.0bn")]
        [TestCase(180_000_000_000, "180.0bn")]
        [TestCase(999_960_000_000, "1.0tn")]
        [TestCase(1_234_500_000_000_000, "1,234.5tn")]
        public void ShortNumbersClimbToMillionsOfMillions(double value, string written)
        {
            Translations.Use(Translations.English, null);
            Assert.That(DisplayUnits.ShortNumber(value), Is.EqualTo(written));
        }

        [TestCase(9_500, "9,500")]
        [TestCase(9_999.999, "10 k")]
        [TestCase(12_000, "12 k")]
        [TestCase(-999_960, "-1 M")]
        [TestCase(-3_500_000, "-3.5 M")]
        [TestCase(1_200_000_000, "1.2 bn")]
        [TestCase(999_990_000_000, "1 tn")]
        [TestCase(2_500_000_000_000, "2.5 tn")]
        public void AnAxisClimbsTheSameSteps(double value, string written)
        {
            Translations.Use(Translations.English, null);
            Assert.That(DisplayUnits.AxisNumber(value), Is.EqualTo(written));
        }

        [Test]
        public void ALargePriceScaleStaysShort()
        {
            // The game's prices in Indonesian rupiah, and in the largest scale a region kit uses.
            Translations.Use(Translations.English, null);
            Currency.Current = Currency.Create("IDR", "Rp", "{symbol}{amount}", 18_000);
            Assert.That(DisplayUnits.ShortMoney(10_000_000), Is.EqualTo("Rp180.0bn"));
            Assert.That(DisplayUnits.ShortMoney(-10_000_000), Is.EqualTo(Minus + "Rp180.0bn"));
            Currency.Current = Currency.Create("", "L", "{symbol}{amount}", 45_000);
            Assert.That(DisplayUnits.ShortMoney(100_000_000), Is.EqualTo("L4.5tn"));
        }

        [TestCase("ja")]
        [TestCase("ko")]
        [TestCase("zh-Hans")]
        [TestCase("zh-Hant")]
        public void SomeLanguagesCountInTenThousands(string language)
        {
            Translations.Use(language, new Dictionary<string, string>
            {
                ["{0} ten thousand"] = "{0}W", ["{0} hundred million"] = "{0}Y", ["{0}tn"] = "{0}Z", ["{0} tn"] = "{0} Z",
            });
            Assert.That(DisplayUnits.ShortNumber(8_400), Is.EqualTo("8400"));
            Assert.That(DisplayUnits.ShortNumber(9_999.6), Is.EqualTo("1W"));
            Assert.That(DisplayUnits.ShortNumber(125_000), Is.EqualTo(N(12.5, "0.0") + "W"));
            Assert.That(DisplayUnits.ShortNumber(99_999_900), Is.EqualTo("1Y"), "never 10000 ten thousands");
            Assert.That(DisplayUnits.ShortNumber(180_000_000_000), Is.EqualTo("1800Y"));
            Assert.That(DisplayUnits.ShortNumber(1_200_000_000_000), Is.EqualTo(N(1.2, "0.0") + "Z"));
            Assert.That(DisplayUnits.AxisNumber(20_000), Is.EqualTo("2W"));
            Assert.That(DisplayUnits.AxisNumber(2_000_000_000_000), Is.EqualTo("2 Z"));
        }

        [TestCase("hi")]
        [TestCase("bn")]
        [TestCase("ne-NP")]
        public void SomeLanguagesCountInLakhsAndCrores(string language)
        {
            Translations.Use(language, new Dictionary<string, string>
            {
                ["{0}k"] = "{0}H", ["{0} k"] = "{0} H", ["{0} lakh"] = "{0}L", ["{0} crore"] = "{0}C", ["{0} lakh crore"] = "{0}LC",
            });
            Assert.That(DisplayUnits.ShortNumber(840), Is.EqualTo("840"));
            Assert.That(DisplayUnits.ShortNumber(84_000), Is.EqualTo("84H"), "thousands stay");
            Assert.That(DisplayUnits.ShortNumber(99_600), Is.EqualTo("1L"), "never 100 thousands");
            Assert.That(DisplayUnits.ShortNumber(840_000), Is.EqualTo(N(8.4, "0.0") + "L"));
            Assert.That(DisplayUnits.ShortNumber(9_996_000), Is.EqualTo("1C"), "never 100 lakhs");
            Assert.That(DisplayUnits.ShortNumber(12_000_000), Is.EqualTo(N(1.2, "0.0") + "C"));
            Assert.That(DisplayUnits.ShortNumber(180_000_000_000), Is.EqualTo("18,000C"));
            Assert.That(DisplayUnits.ShortNumber(1_200_000_000_000), Is.EqualTo(N(1.2, "0.0") + "LC"));
            Assert.That(DisplayUnits.AxisNumber(20_000), Is.EqualTo("20 H"));
            Assert.That(DisplayUnits.AxisNumber(2_000_000), Is.EqualTo("20L"));
        }

        [TestCase("hi")]
        [TestCase("bn")]
        public void LakhsAndCroresAreGroupedByTwoDigits(string language)
        {
            Translations.Use(language, new Dictionary<string, string>());
            Assert.That(DisplayUnits.Number(123_456_789), Is.EqualTo("12,34,56,789"));
        }

        [Test]
        public void ABalanceTooLongForTheStatusBarIsShort()
        {
            Translations.Use(Translations.English, null);
            Currency.Current = Currency.Create("EUR", "€");
            Assert.That(DisplayUnits.MoneyToFit(12_345_678), Is.EqualTo("€12,345,678"));
            Assert.That(DisplayUnits.MoneyToFit(-999_999_999), Is.EqualTo(Minus + "€999,999,999"), "the longest that stays whole");
            Assert.That(DisplayUnits.MoneyToFit(1_234_567_890), Is.EqualTo("€1.2bn"));
            Currency.Current = Currency.Create("IDR", "Rp", "{symbol}{amount}", 18_000);
            Assert.That(DisplayUnits.MoneyToFit(50_000_000), Is.EqualTo("Rp900.0bn"));
            Assert.That(DisplayUnits.MoneyToFit(-50_000_000), Is.EqualTo(Minus + "Rp900.0bn"));
            Assert.That(DisplayUnits.MoneyToFit(100), Is.EqualTo("Rp1,800,000"), "a small one stays whole");
        }

        [TestCase("hi", "{0} lakh", "{0} crore", TestName = "UntilAllThreeTextsAreTranslatedMillionsStay")]
        [TestCase("fa", "{0} lakh", "{0} crore", "{0} lakh crore", TestName = "OtherLanguagesNeverCountInLakhs")]
        [TestCase("ja", "{0} ten thousand", TestName = "UntilBothTextsAreTranslatedThousandsStay")]
        [TestCase("de", "{0} ten thousand", "{0} hundred million", TestName = "OtherLanguagesNeverCountInTenThousands")]
        public void ThousandsStay(string language, params string[] translated)
        {
            var texts = new Dictionary<string, string>();
            foreach (string text in translated) texts[text] = "{0}X";
            Translations.Use(language, texts);
            Assert.That(DisplayUnits.ShortNumber(840_000), Is.EqualTo("840k"));
        }

        [Test]
        public void TheRulesetsCurrencyWinsOverTheKits()
        {
            Currency euro = Currency.Create("EUR", "€"), yen = Currency.Create("JPY", "¥", null, 160);
            Currency.OfRuleset = euro;
            Currency.Choose(yen);
            Assert.That(Currency.Current, Is.SameAs(euro));
            Currency.OfRuleset = Currency.None;
            Currency.Choose(yen);
            Assert.That(Currency.Current, Is.SameAs(yen), "the kit's counts when the ruleset names none (#1629)");
            Currency.Choose(null);
            Assert.That(Currency.Current, Is.SameAs(Currency.None), "neither names one");
        }

        [Test]
        public void LeavingTheGameShowsNone()
        {
            Currency.OfRuleset = Currency.Create("EUR", "€");
            Currency.Choose(null);
            Currency.ChooseNone();
            Assert.That(Currency.Current, Is.SameAs(Currency.None));
        }

        [TestCase("EUR", "", "{amount}", 1)]
        [TestCase("EUR", "much too long", "{amount}", 1)]
        [TestCase("EURO", "€", "{amount}", 1)]
        [TestCase("EUR", "€", "{symbol}", 1)]
        [TestCase("EUR", "€", "{amount}{amount}", 1)]
        [TestCase("EUR", "€", "{amount}", 0)]
        [TestCase("EUR", "€", "{amount}", double.NaN)]
        public void AnUnsoundCurrencyIsRefused(string code, string symbol, string format, double scale) =>
            Assert.Throws<ArgumentException>(() => Currency.Create(code, symbol, format, scale));

        [TestCase("core.rules-portugal/rulesets/portugal.lua")]
        [TestCase("core.rules-france/rulesets/france.lua")]
        public void TheEuroCountriesRulesetsDeclareIt(string file)
        {
            for (string d = Path.GetFullPath(TestContext.CurrentContext.TestDirectory); d != null; d = Path.GetDirectoryName(d))
            {
                string path = Path.Combine(d, "Assets", "StreamingAssets", "Packages", file);
                if (!File.Exists(path)) continue;
                Assert.That(File.ReadAllText(path), Does.Contain("currency = { code = \"EUR\", symbol = \"€\""));
                return;
            }

            // Unity runs tests from the project folder.
            Assert.That(File.ReadAllText(Path.Combine("Assets", "StreamingAssets", "Packages", file)), Does.Contain("currency = { code = \"EUR\""));
        }
    }
}
