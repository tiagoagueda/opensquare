using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The text sizes (issue #1997): every sheet takes them from the <c>--os-size-*</c> tokens, and Large and Larger
    /// redefine all of them. Unity-free.
    /// </summary>
    public class UiTextSizeTests
    {
        static string Root()
        {
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "OpenSquare");
                    if (Directory.Exists(Path.Combine(candidate, "UI", "Resources", "OpenSquareUI"))) return candidate;
                }
            }

            Assert.Fail("style sheets not found");
            return null;
        }

        static string Sheet(string path) => Regex.Replace(File.ReadAllText(path), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        static string Common() => Sheet(Path.Combine(Root(), "UI", "Resources", "OpenSquareUI", "Common.uss"));

        /// <summary>The size tokens set by the block of <paramref name="selector"/> that holds them.</summary>
        static Dictionary<string, int> Sizes(string css, string selector)
        {
            var sizes = new Dictionary<string, int>();
            foreach (Match block in Regex.Matches(css, @"(?:^|\})\s*" + Regex.Escape(selector) + @"\s*\{([^{}]*)\}"))
            {
                foreach (Match m in Regex.Matches(block.Groups[1].Value, @"--os-size-([\w-]+)\s*:\s*(\d+)px"))
                {
                    sizes[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
                }
            }

            return sizes;
        }

        [Test]
        public void NoSheetWritesAPlainFontSize()
        {
            var problems = new List<string>();
            int sizes = 0;
            foreach (string file in Directory.GetFiles(Root(), "*.uss", SearchOption.AllDirectories))
            {
                foreach (Match m in Regex.Matches(Sheet(file), @"(?<![\w-])font-size\s*:\s*([^;}]+)"))
                {
                    sizes++;
                    if (!Regex.IsMatch(m.Groups[1].Value.Trim(), @"^var\(--os-size-[\w-]+\)$")) problems.Add(Path.GetFileName(file) + ": " + m.Value);
                }
            }

            Assert.That(sizes, Is.GreaterThan(100), "the sheets were read");
            Assert.That(problems, Is.Empty, "use a --os-size-* token: " + string.Join(", ", problems));
        }

        [Test]
        public void LargeAndLargerChangeEveryToken()
        {
            string css = Common();
            Dictionary<string, int> designed = Sizes(css, ":root");
            Assert.That(designed.Count, Is.EqualTo(8));
            foreach ((string selector, TextSize size) in new[] { (".os-root.os-text-large", TextSize.Large), (".os-root.os-text-larger", TextSize.Larger) })
            {
                Dictionary<string, int> scaled = Sizes(css, selector);
                Assert.That(scaled.Count, Is.EqualTo(designed.Count), selector);
                foreach (KeyValuePair<string, int> token in designed)
                {
                    int expected = (int)Math.Floor(token.Value * (double)(decimal)ColourPalettes.Factor(size) + 0.5);
                    Assert.That(scaled[token.Key], Is.EqualTo(expected), selector + " " + token.Key);
                }

            }
        }
    }
}
