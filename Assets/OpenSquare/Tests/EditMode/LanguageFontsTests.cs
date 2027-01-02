using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Localization;
using OpenSquare.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>The fonts of the languages the interface's own font cannot write (#1997). How the text looks is only seen in a picture.</summary>
    public class LanguageFontsTests
    {
        static readonly string[] s_Languages = { "ar", "bn", "fa", "he", "hi", "ja", "ko", "th", "zh-Hans", "zh-Hant" };

        readonly List<Object> m_Made = new List<Object>();

        [TearDown]
        public void CleanUp()
        {
            foreach (Object o in m_Made) Object.DestroyImmediate(o);
            m_Made.Clear();
            LanguageFonts.Choose(null, Translations.English);
        }

        PanelSettings NewPanel()
        {
            PanelSettings panel = LanguageFonts.CreatePanel();
            m_Made.Add(panel);
            return panel;
        }

        // Letters that are not Latin, Greek, Cyrillic or general punctuation: the interface's own font has those.
        static bool IsOtherLetter(char c) => (c >= 0x0590 && c < 0x1E00) || (c >= 0x2E80 && !char.IsSurrogate(c));

        static List<char> Missing(string font, IEnumerable<char> letters)
        {
            var asset = Resources.Load<Font>(LanguageFonts.Folder + font);
            Assert.That(asset != null, Is.True, font + " is missing");
            Assert.That(FontEngine.LoadFontFace(asset), Is.EqualTo(FontEngineError.Success), font);
            return letters.Distinct().Where(c => !FontEngine.TryGetGlyphIndex(c, out uint glyph) || glyph == 0).ToList();
        }

        [TestCaseSource(nameof(s_Languages))]
        public void AFontHasTheLettersOfItsTranslation(string language)
        {
            PoFile po = PoFile.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Languages", language + ".po")));
            List<char> missing = Missing(LanguageScript.Of(language).Font, po.Entries.Values.SelectMany(t => t).Where(IsOtherLetter));
            // Road words of other countries, quoted as painted: 让 in Japanese, Korean letters in Chinese.
            Assert.That(missing.Count, Is.LessThanOrEqualTo(10), string.Join(" ", missing.Select(c => ((int)c).ToString("X4"))));
        }

        [Test]
        public void TheNamesFontHasEveryLanguagesName()
        {
            IEnumerable<char> letters = KnownLanguages.Choices(new string[0], code => code).SelectMany(c => c.Name).Where(IsOtherLetter);
            Assert.That(Missing(LanguageFonts.NamesFont, letters), Is.Empty, "run Tools/fonts/build_language_names.py");
        }

        [Test]
        public void OnlyTheChosenLanguagesFontIsGiven()
        {
            PanelSettings panel = NewPanel();
            Assert.That(LanguageFonts.Choose(panel, "en-GB"), Is.True);
            Assert.That(Names(panel), Is.Empty, "what the own font lacks comes from the computer's fonts, whole words in one");
            Assert.That(LanguageFonts.Choose(panel, "pt-PT"), Is.False, "the same font");

            Assert.That(LanguageFonts.Choose(panel, "ja"), Is.True);
            Assert.That(Names(panel), Is.EqualTo(new[] { "NotoSansJP-Regular" }));
            PanelTextSettings japanese = panel.textSettings;
            Assert.That(LanguageFonts.Choose(panel, "zh-Hans"), Is.True);
            Assert.That(Names(panel), Is.EqualTo(new[] { "NotoSansSC-Regular" }));
            LanguageFonts.Choose(panel, "ja");
            Assert.That(panel.textSettings, Is.SameAs(japanese), "loaded once");
        }

        [Test]
        public void OnlyWhatShowsLanguagesNamesHasTheirFont()
        {
            var font = Resources.Load<Font>(LanguageFonts.Folder + "NotoSansThai-Regular");
            UnityEngine.TextCore.Text.FontAsset asset = LanguageFonts.WithNames(font);
            Assert.That(asset.fallbackFontAssetTable.Select(f => f.name), Is.EqualTo(new[] { LanguageFonts.NamesFont }));
            Assert.That(asset.sourceFontFile == font, Is.True);
            Assert.That(LanguageFonts.WithNames(font) == asset, Is.True, "made once");
            Assert.That(LanguageFonts.WithNames(null) == null, Is.True);
        }

        static string[] Names(PanelSettings panel) => panel.textSettings.fallbackFontAssets.Select(f => f.name).ToArray();

        /// <summary>
        /// Without this the advanced generator stays off in a built game, and Arabic is drawn in separate letters. The editor
        /// fills in missing text data by itself: what the file says is read by LanguageScriptTests.
        /// </summary>
        [Test]
        public void TheTextDataReachesEveryPanel()
        {
            var asset = Resources.Load<PanelSettings>(LanguageFonts.PanelAsset);
            Assert.That(asset != null, Is.True);
            Assert.That(new SerializedObject(asset).FindProperty("m_ICUDataAsset").objectReferenceValue != null, Is.True, "the asset");
            Assert.That(new SerializedObject(NewPanel()).FindProperty("m_ICUDataAsset").objectReferenceValue != null, Is.True, "a copy of it");
        }

        [Test]
        public void TheWholePanelFollowsTheLanguage()
        {
            var host = new GameObject("LanguageFontsTests");
            m_Made.Add(host);
            try
            {
                VisualElement root = Ui.CreateDocument(host);
                Assert.That(root.panel, Is.Not.Null);
                VisualElement top = root.panel.visualTree;
                Translations.Use("ar", new Dictionary<string, string>());
                Assert.That(top.languageDirection, Is.EqualTo(LanguageDirection.RTL));
                Assert.That(top.style.unityTextGenerator.value, Is.EqualTo(TextGeneratorType.Advanced));
                Translations.Use("ja", new Dictionary<string, string>());
                Assert.That(top.languageDirection, Is.EqualTo(LanguageDirection.Inherit));
                Assert.That(top.style.unityTextGenerator.keyword, Is.EqualTo(StyleKeyword.Null));
                Assert.That(Names(Ui.Panel)[0], Is.EqualTo("NotoSansJP-Regular"));
            }
            finally
            {
                Translations.Use(Translations.English, null);
            }
        }
    }
}
