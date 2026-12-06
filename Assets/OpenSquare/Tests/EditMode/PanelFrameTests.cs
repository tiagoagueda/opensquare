using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Panels moved into their slot and the shared frame (issue #456): the
    /// slot places them, not their own style rules, and the frame takes the
    /// slot when open and gives it back when closed.
    /// </summary>
    public class PanelFrameTests
    {
        [TearDown]
        public void ForgetTheSlots() => HudLayout.Book.Clear();

        /// <summary>The panels lane A moved: each rule of their own sets a width at most, never a place.</summary>
        static readonly string[] Moved =
        {
            "os-people", "os-scenario-editor", "os-plugin-panel", "os-follow", "os-photo", "os-city-options", "os-disasters",
        };

        [Test]
        public void PanelsInASlotDoNotPlaceThemselves()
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
                        if (System.Array.IndexOf(Moved, name.TrimStart('.')) < 0 || !name.StartsWith(".")) continue;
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
        public void ThePeoplePanelIsAFrameInTheManageSlot()
        {
            var people = new PeoplePanel();
            Assert.That(people.Root.ClassListContains("os-frame"), Is.True);
            Assert.That(people.Root.ClassListContains(HudLayout.ClassOf(HudSlot.Manage)), Is.True);
            Assert.That(people.IsOpen, Is.False);

            people.SetOpen(true);
            Assert.That(people.IsOpen, Is.True);
            Assert.That(HudLayout.Occupant(HudSlot.Manage), Is.EqualTo(PeoplePanel.PanelId));

            // Esc closes the newest frame: the panel knows it is closed.
            Assert.That(HudLayout.CloseNewest(), Is.True);
            Assert.That(people.IsOpen, Is.False);
            Assert.That(people.Root.ClassListContains("os-hidden"), Is.True);
            Assert.That(HudLayout.Occupant(HudSlot.Manage), Is.Null);
        }

        [Test]
        public void AnotherManagerTakingTheSlotClosesThePeoplePanel()
        {
            var people = new PeoplePanel();
            people.SetOpen(true);
            var other = new PanelFrame("other", HudSlot.Manage, IconKind.Statistics, "Statistics");
            other.Open();
            Assert.That(people.IsOpen, Is.False);
            Assert.That(HudLayout.Occupant(HudSlot.Manage), Is.EqualTo("other"));
            other.Dispose();
        }

        [Test]
        public void AFrameDrawsAContentIconByNameUntilATitleSetsAKind()
        {
            var frame = new PanelFrame("plugin-panel.test", HudSlot.Manage, IconKind.Package);
            Icon icon = frame.Root.Q<Icon>(className: "os-frame-icon");
            frame.SetIcon("shapes");
            Assert.That(icon.LucideName, Is.EqualTo("shapes"));
            frame.SetTitle("A plugin's title");
            Assert.That(icon.LucideName, Is.EqualTo("shapes"), "the title alone keeps the picture");
            Assert.That(frame.Root.Q<Label>(className: "os-frame-title").text, Is.EqualTo("A plugin's title"));
            frame.SetTitle(IconKind.Statistics, "Statistics");
            Assert.That(icon.LucideName, Is.Null);
            Assert.That(icon.Kind, Is.EqualTo(IconKind.Statistics));
            frame.SetIcon(null);
            Assert.That(icon.LucideName, Is.Null);
            frame.Dispose();
        }
    }
}
