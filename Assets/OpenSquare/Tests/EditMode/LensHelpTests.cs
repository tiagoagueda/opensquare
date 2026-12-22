using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>The line every legend ends with (issue #685): one each, and no legend without one. Every map mode has a legend (issue #479).</summary>
    public class LensHelpTests
    {
        /// <summary>Map modes whose legend is another lens's: the zoning map mode shows the demand legend (ZoningHud).</summary>
        static readonly Dictionary<string, string> LegendOf = new Dictionary<string, string> { ["zoning"] = "demand" };

        static string HudFolder() =>
            Path.GetFullPath(Path.Combine(BasePackDatesTests.PackagesFolder(), "..", "..", "OpenSquare", "UI", "Hud"));

        static Dictionary<string, string> HudSources()
        {
            var sources = Directory.GetFiles(HudFolder(), "*.cs").ToDictionary(Path.GetFileName, File.ReadAllText);
            Assert.That(sources.Count, Is.GreaterThan(30), "the HUD's sources");
            return sources;
        }

        /// <summary>The lens ids the HUD's legends and panels name (a MapLegend's lens, a LayerLens's id, a help line).</summary>
        static List<string> LegendIds(Dictionary<string, string> sources)
        {
            var found = new List<string>();
            foreach (KeyValuePair<string, string> source in sources)
            {
                // Doc comments quote the call; LayerLens gives its own id (checked below).
                foreach (Match call in Regex.Matches(source.Value, @"^(?!\s*///).*?new MapLegend\((?<args>.*)\);", RegexOptions.Multiline))
                {
                    if (source.Key == "LayerLens.cs") continue;
                    Match lens = Regex.Match(call.Groups["args"].Value, @"lens:\s*(?:""(?<text>[^""]+)""|(?<constant>\w+))");
                    Assert.That(lens.Success, Is.True, source.Key + ": a MapLegend with no lens: id; add its line to LensHelp");
                    string id = lens.Groups["text"].Success
                        ? lens.Groups["text"].Value
                        : Regex.Match(source.Value, @"const string " + lens.Groups["constant"].Value + @" = ""(?<id>[^""]+)""").Groups["id"].Value;
                    Assert.That(LensHelp.For(id), Is.Not.Null, source.Key + ": no line in LensHelp for \"" + id + "\"");
                    found.Add(id);
                }

                foreach (Match lens in Regex.Matches(source.Value, @"new LayerLens<\w+>\s*\{\s*(?://[^\n]*\n\s*)*Id = ""(?<id>[^""]+)"""))
                {
                    Assert.That(LensHelp.For(lens.Groups["id"].Value), Is.Not.Null, source.Key + ": " + lens.Groups["id"].Value);
                    found.Add(lens.Groups["id"].Value);
                }

                foreach (Match lens in Regex.Matches(source.Value, @"MapLegend\.HelpLine\(""(?<id>[^""]+)""\)"))
                {
                    found.Add(lens.Groups["id"].Value);
                }
            }

            return found;
        }

        [Test]
        public void EveryLineIsOneSentenceThatSaysWhatToDo()
        {
            Assert.That(LensHelp.Lenses.Count(), Is.GreaterThan(25));
            foreach (string lens in LensHelp.Lenses)
            {
                string help = LensHelp.For(lens);
                Assert.That(help, Does.StartWith("To improve: ").Or.StartWith("To use: "), lens);
                Assert.That(help, Does.EndWith("."), lens);
                Assert.That(help, Does.Not.Contain("\n"), lens);
                Assert.That(help.Length, Is.LessThanOrEqualTo(180), lens);
            }

            Assert.That(LensHelp.For("no-such-lens"), Is.Null);
            Assert.That(LensHelp.For(null), Is.Null);
        }

        [Test]
        public void EveryMapLegendNamesALensWithALine()
        {
            Dictionary<string, string> sources = HudSources();
            List<string> found = LegendIds(sources);

            // Map modes whose colours belong to each item: their line is in LensHelp.ListedInPanel; each must be a map mode.
            string all = string.Concat(sources.Values);
            foreach (string id in LensHelp.ListedInPanel)
            {
                Assert.That(LensHelp.For(id), Is.Not.Null, id);
                Assert.That(Regex.IsMatch(all, @"Id = """ + Regex.Escape(id) + @"""|\(""" + Regex.Escape(id) + @""","), Is.True, "no map mode \"" + id + "\"");
                found.Add(id);
            }

            Assert.That(found, Has.Member("noise").And.Member("parking").And.Member("rent").And.Member("districts"));
            Assert.That(LensHelp.Lenses.Except(found), Is.Empty, "lines no legend shows");
        }

        [Test]
        public void EveryMapModeHasALegend()
        {
            Dictionary<string, string> sources = HudSources();
            List<string> legends = LegendIds(sources);

            // Every map mode registered with a literal id (new HudOverlay { Id = "..." }) has a legend, or is listed in its panel.
            var modes = Regex.Matches(string.Concat(sources.Values), @"new HudOverlay\s*\{\s*(?://[^\n]*\n\s*)*Id = ""(?<id>[^""]+)""")
                .Cast<Match>().Select(m => m.Groups["id"].Value).Distinct().ToList();
            Assert.That(modes.Count, Is.GreaterThan(30), "the map modes");
            foreach (string mode in modes)
            {
                string lens = LegendOf.TryGetValue(mode, out string shared) ? shared : mode;
                Assert.That(legends.Contains(lens) || LensHelp.ListedInPanel.Contains(mode), Is.True, "map mode \"" + mode + "\" has no legend");
            }
        }
    }
}
