using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.UI;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>#1221: the strip that holds the tab headers wraps to as many rows as it needs, so no tab is clipped.</summary>
    public class TabStripWrapTests
    {
        [Test]
        public void EveryHeaderStripWrapsAndShowsItsOverflow()
        {
            var tabs = new List<(int, string)>();
            for (int i = 0; i < 8; i++) tabs.Add((i, "Tab " + i));
            TabView view = Ui.TabView(tabs, 0, (_, body) => { });

            foreach (Tab tab in view.Query<Tab>().ToList())
            {
                Assert.That(tab.tabHeader.parent, Is.Not.Null);
                for (VisualElement strip = tab.tabHeader.parent; strip != null && strip != view; strip = strip.parent)
                {
                    Assert.That(strip.style.flexWrap.value, Is.EqualTo(Wrap.Wrap));
                    Assert.That(strip.style.overflow.value, Is.EqualTo(Overflow.Visible));
                }
            }
        }
    }
}
