using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.UI;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Every tab header of a manager has a stable name, <c>manager/tab</c>
    /// (issue #908), so the HUD scripts can open each tab.
    /// </summary>
    public class PanelFrameTabNamesTests
    {
        enum Area
        {
            Population,
            BeforeAfter,
        }

        [TearDown]
        public void ForgetTheSlots() => HudLayout.Book.Clear();

        [TestCase("Treasury", "treasury")]
        [TestCase("BeforeAfter", "before-after")]
        [TestCase("HTTPServer", "http-server")]
        [TestCase("goods_and trade", "goods-and-trade")]
        [TestCase("", "")]
        public void TabValuesAreWrittenInKebabCase(string value, string expected) =>
            Assert.That(PanelFrame.KebabCase(value), Is.EqualTo(expected));

        [Test]
        public void TheFramesTabHeadersAreNamedForTheManagerAndTab()
        {
            var frame = new PanelFrame("economy.test", HudSlot.Manage, IconKind.Statistics, "Statistics");
            var tabs = new List<(Area, string)> { (Area.Population, "Population"), (Area.BeforeAfter, "Before and after") };
            TabView view = frame.SetTabs(tabs, Area.Population, (_, page) =>
            {
                // A tab view inside a page keeps its own names.
                var inner = new TabView();
                var tab = new Tab("Inner");
                inner.Add(tab);
                page.Add(inner);
            });

            var names = new List<string>();
            foreach (Tab tab in view.Query<Tab>().ToList())
            {
                if (tab.GetFirstAncestorOfType<TabView>() == view) names.Add(tab.tabHeader.name);
                else Assert.That(tab.tabHeader.name, Does.Not.StartWith("economy.test/"), "a nested tab is not renamed");
            }

            Assert.That(names, Is.EqualTo(new[] { "economy.test/population", "economy.test/before-after" }));
            Assert.That(PanelFrame.TabName("statistics", Area.BeforeAfter), Is.EqualTo("statistics/before-after"));
            frame.Dispose();
        }
    }
}
