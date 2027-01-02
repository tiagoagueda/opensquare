using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>The palette and text size in <see cref="UserSettings"/> and on the interface's roots (issue #487).</summary>
    public class AppearanceSettingsTests
    {
        [Test]
        public void PaletteAndTextSizeSurviveASaveAndLoad()
        {
            var settings = new UserSettings { Palette = ColourPalette.Tritanopia, TextSize = TextSize.Larger };
            var back = new UserSettings();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(settings), back);
            Assert.That(back.Palette, Is.EqualTo(ColourPalette.Tritanopia));
            Assert.That(back.TextSize, Is.EqualTo(TextSize.Larger));
        }

        [Test]
        public void AnOldSettingsFileKeepsTheDefaults()
        {
            var back = new UserSettings();
            JsonUtility.FromJsonOverwrite("{\"Language\":\"en-GB\",\"UiScale\":1.2,\"ShowKeyHints\":true}", back);
            Assert.That(back.Palette, Is.EqualTo(ColourPalette.Normal));
            Assert.That(back.TextSize, Is.EqualTo(TextSize.Normal));
            Assert.That(back.UiScale, Is.EqualTo(1.2f));
            Assert.That(back.ShowKeyHints, Is.True);
        }

        [Test]
        public void EachPaletteAndTextSizeHasItsOwnStyleClass()
        {
            Assert.That(Ui.PaletteClass(ColourPalette.Normal), Is.Null);
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (ColourPalette p in System.Enum.GetValues(typeof(ColourPalette)))
            {
                string c = Ui.PaletteClass(p);
                if (p != ColourPalette.Normal) Assert.That(seen.Add(c), Is.True, p.ToString());
            }

            Assert.That(Ui.TextSizeClass(TextSize.Normal), Is.Null);
            Assert.That(Ui.TextSizeClass(TextSize.Large), Is.Not.EqualTo(Ui.TextSizeClass(TextSize.Larger)));
        }

        [Test]
        public void EveryClassTheCodeAddsHasRulesInCommonUss()
        {
            string uss = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "OpenSquare/UI/Resources/OpenSquareUI/Common.uss"));
            foreach (ColourPalette p in System.Enum.GetValues(typeof(ColourPalette)))
            {
                string c = Ui.PaletteClass(p);
                if (c != null) Assert.That(uss, Does.Contain("." + c), c);
            }

            foreach (TextSize t in System.Enum.GetValues(typeof(TextSize)))
            {
                string c = Ui.TextSizeClass(t);
                if (c != null) Assert.That(uss, Does.Contain("." + c), c);
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheSettingsTabsEachHaveContent()
        {
            foreach (SettingsPage.Tab tab in System.Enum.GetValues(typeof(SettingsPage.Tab)))
            {
                VisualElement page = SettingsPage.Build(null, tab);
                Assert.That(page.Q<TabView>().activeTab.childCount, Is.GreaterThan(0), tab.ToString());
            }

            Assert.That(System.Enum.GetValues(typeof(SettingsPage.Tab)).Length, Is.EqualTo(8));
        }
    }
}
