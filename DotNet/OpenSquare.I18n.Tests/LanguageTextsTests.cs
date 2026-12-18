using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using NUnit.Framework;

namespace OpenSquare.I18n.Tests
{
    /// <summary>
    /// A language change writes the texts a screen set straight from Translations again, in place, so the
    /// screen need not be built again (#817).
    /// </summary>
    public class LanguageTextsTests
    {
        [TearDown]
        public void English() => Translations.Use(Translations.English, null);

        [Test]
        public void AKeptTextIsWrittenNowAndAgainInTheNewLanguage()
        {
            Translations.Use(Translations.English, null);
            var texts = new LanguageTexts();
            string tooltip = null;
            texts.Keep(() => tooltip = Translations.T("Pause (Space)"));
            Assert.That(tooltip, Is.EqualTo("Pause (Space)"), "written when kept");

            Translations.Use("pt-PT", new Dictionary<string, string> { ["Pause (Space)"] = "Pausa (Espaço)" });
            Assert.That(tooltip, Is.EqualTo("Pause (Space)"), "nothing changes by itself");
            Assert.That(texts.RedoAll(), Is.EqualTo(1));
            Assert.That(tooltip, Is.EqualTo("Pausa (Espaço)"));
        }

        [Test]
        public void TextsFollowTheLanguageChangeEventInTheOrderKept()
        {
            var texts = new LanguageTexts();
            var order = new List<string>();
            texts.Keep(() => order.Add("first"));
            texts.Keep(() => order.Add("second"));
            order.Clear();

            Action redo = () => texts.RedoAll();
            Translations.Changed += redo;
            try
            {
                Translations.Use("pt-PT", new Dictionary<string, string>());
            }
            finally
            {
                Translations.Changed -= redo;
            }

            Assert.That(order, Is.EqualTo(new[] { "first", "second" }));
        }

        [Test]
        public void ATextWhoseElementIsGoneIsDroppedAndTheRestStillRun()
        {
            var texts = new LanguageTexts();
            bool gone = false;
            int written = 0;
            texts.Keep(() =>
            {
                if (gone) throw new InvalidOperationException("the element is gone");
            });
            texts.Keep(() => written++);
            gone = true;

            Assert.That(texts.RedoAll(), Is.EqualTo(1));
            Assert.That(written, Is.EqualTo(2));
            Assert.That(texts.Count, Is.EqualTo(1));
            Assert.That(texts.RedoAll(), Is.EqualTo(1));
        }

        [Test]
        public void ClearForgetsAndNullIsIgnored()
        {
            var texts = new LanguageTexts();
            int written = 0;
            texts.Keep(null);
            texts.Keep(() => written++);
            texts.Clear();
            Assert.That(texts.Count, Is.EqualTo(0));
            Assert.That(texts.RedoAll(), Is.EqualTo(0));
            Assert.That(written, Is.EqualTo(1));
        }
    }
}
