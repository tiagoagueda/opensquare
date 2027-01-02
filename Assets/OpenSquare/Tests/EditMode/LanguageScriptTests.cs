using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Localization;

namespace OpenSquare.Tests
{
    /// <summary>Which languages need a font of their own, joined letters and a direction (#1997).</summary>
    public class LanguageScriptTests
    {
        [TestCase("ar", "NotoSansArabic-Regular", true, true)]
        [TestCase("fa", "NotoSansArabic-Regular", true, true)]
        [TestCase("he", "NotoSansHebrew-Regular", true, true)]
        [TestCase("hi", "NotoSansDevanagari-Regular", true, false)]
        [TestCase("bn", "NotoSansBengali-Regular", true, false)]
        [TestCase("th", "NotoSansThai-Regular", true, false)]
        [TestCase("ja", "NotoSansJP-Regular", false, false)]
        [TestCase("ko", "NotoSansKR-Regular", false, false)]
        [TestCase("zh-Hans", "NotoSansSC-Regular", false, false)]
        [TestCase("zh-Hant", "NotoSansTC-Regular", false, false)]
        public void EachLanguageHasItsFont(string code, string font, bool shaped, bool rightToLeft)
        {
            LanguageScript script = LanguageScript.Of(code);
            Assert.That(script.Font, Is.EqualTo(font));
            Assert.That(script.Shaped, Is.EqualTo(shaped));
            Assert.That(script.RightToLeft, Is.EqualTo(rightToLeft));
        }

        [TestCase("ar-EG", "NotoSansArabic-Regular")]
        [TestCase("AR_eg", "NotoSansArabic-Regular")]
        [TestCase("zh", "NotoSansSC-Regular")]
        [TestCase("zh-TW", "NotoSansTC-Regular")]
        [TestCase("zh-Hans-HK", "NotoSansSC-Regular")]
        [TestCase("zh-Hant-HK", "NotoSansTC-Regular")]
        [TestCase("hi-Latn", null)]
        [TestCase("sr-Latn-RS", null)]
        [TestCase("xx", null)]
        [TestCase("", null)]
        [TestCase(null, null)]
        public void RegionsAndScriptsCount(string code, string font) => Assert.That(LanguageScript.Of(code).Font, Is.EqualTo(font));

        /// <summary>
        /// The advanced generator is on, and the panel's file names Unity's text data, "icudt73l" in the editor's built-in
        /// files (guid f000...), by its number there. Read as text: loaded in the editor, a wrong or missing one is filled in.
        /// </summary>
        [Test]
        public void ThePanelsFileHoldsUnitysTextData()
        {
            string root = null;
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null && root == null; d = Path.GetDirectoryName(d))
                {
                    if (Directory.Exists(Path.Combine(d, "ProjectSettings")) && Directory.Exists(Path.Combine(d, "Assets", "OpenSquare"))) root = d;
                }
            }

            Assert.That(root, Is.Not.Null, "the project's folder");
            Assert.That(File.ReadAllText(Path.Combine(root, "ProjectSettings", "UIToolkitProjectSettings.asset")), Does.Contain("m_EnableAdvancedText: 1"));
            Assert.That(File.ReadAllText(Path.Combine(root, "Assets", "OpenSquare", "UI", "Resources", "OpenSquareUI", "Panel.asset")),
                Does.Contain("m_ICUDataAsset: {fileID: 20204, guid: 0000000000000000f000000000000000, type: 0}"),
                "after a new Unity version: the number of icudt*l in Editor/Data/Resources/unity_builtin_extra (binary2text lists it)");
        }

        /// <summary>Every name the list writes in letters the interface's own font lacks belongs to a language with a font, and no other does.</summary>
        [Test]
        public void TheKnownLanguagesAreAllLookedAt()
        {
            foreach (LanguageChoice c in KnownLanguages.Choices(new string[0], code => code))
            {
                bool otherLetters = false;
                foreach (char letter in c.Name) otherLetters |= letter >= 0x0590 && !(letter >= 0x1E00 && letter < 0x2000);
                Assert.That(LanguageScript.Of(c.Code).Font != null, Is.EqualTo(otherLetters), c.Code + " " + c.Name);
            }
        }
    }
}
