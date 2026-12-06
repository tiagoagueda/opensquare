using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.UI;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The managers moved into the Manage slot and the shared frame (issues #456, #457, #476).</summary>
    public class ManagerFramesTests
    {
        [TearDown]
        public void ForgetTheSlots() => HudLayout.Book.Clear();

        /// <summary>The managers' own rules set a width at most, never a place: the slot's class places them.</summary>
        static readonly string[] Moved =
        {
            "os-timeline", "os-politics", "os-team", "os-econ-panel", "os-stats-panel", "os-lines", "os-districts",
        };

        [Test]
        public void ManagersInTheManageSlotDoNotPlaceThemselves()
        {
            var failures = new List<string>();
            foreach (string sheet in Ui.StyleSheetNames)
            {
                string text = File.ReadAllText(Path.Combine(Application.dataPath, "OpenSquare/UI/Resources/OpenSquareUI", sheet + ".uss"));
                text = Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
                foreach (Match rule in Regex.Matches(text, @"([^{}]+)\{([^}]*)\}"))
                {
                    foreach (string selector in rule.Groups[1].Value.Split(','))
                    {
                        string name = selector.Trim();
                        if (!name.StartsWith(".") || System.Array.IndexOf(Moved, name.TrimStart('.')) < 0) continue;
                        foreach (Match property in Regex.Matches(rule.Groups[2].Value, @"(^|;|\s)(position|left|right|top|bottom)\s*:"))
                        {
                            failures.Add(sheet + ".uss " + name + ": " + property.Groups[2].Value);
                        }
                    }
                }
            }

            Assert.That(failures, Is.Empty, "the slot's class places the panel (.os-slot-* in Panels.uss)");
        }

        [Test]
        public void TheNewsManagerIsAFrameInTheManageSlotAndTheNextManagerClosesIt()
        {
            var news = new Timeline();
            Assert.That(news.Root.ClassListContains("os-frame"), Is.True);
            Assert.That(news.Root.ClassListContains(HudLayout.ClassOf(HudSlot.Manage)), Is.True);

            news.SetOpen(true);
            Assert.That(news.IsOpen, Is.True);
            Assert.That(HudLayout.Occupant(HudSlot.Manage), Is.EqualTo(ManagerRail.News));

            var other = new PanelFrame(ManagerRail.Statistics, HudSlot.Manage, IconKind.Statistics, "Statistics");
            other.Open();
            Assert.That(news.IsOpen, Is.False);
            other.Dispose();
        }

        [Test]
        public void ThePanelIdsOfTheTilesAreTheTimelinesOwn()
        {
            Assert.That(Timeline.PanelId, Is.EqualTo(ManagerRail.News));
        }
    }
}
