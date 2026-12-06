using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.UI;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The junction, lane connector and lane editor panels became pages of the
    /// network pieces' cards and a frame in the Selected slot (issue #483): the
    /// card and the slot place them, never their own style rules.
    /// </summary>
    public class EditPagesTests
    {
        static readonly string[] Pages = { "os-junction", "os-lane-connector", "os-lane-editor", "os-lane-frame" };

        [Test]
        public void TheEditPagesDoNotPlaceThemselves()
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
                        // The element itself, alone or with more of its own classes: not a child of it.
                        string[] parts = selector.Trim().Split(' ', '>');
                        string last = parts[parts.Length - 1];
                        foreach (string page in Pages)
                        {
                            if (!Regex.IsMatch(last, @"\." + Regex.Escape(page) + @"(\.|$|:)")) continue;
                            foreach (Match property in Regex.Matches(rule.Groups[2].Value, @"(^|;|\s)(position|left|right|top|bottom)\s*:"))
                            {
                                failures.Add(sheet + ".uss " + selector.Trim() + ": " + property.Groups[2].Value);
                            }
                        }
                    }
                }
            }

            Assert.That(failures, Is.Empty, "the card or the Selected slot places them");
        }
    }
}
