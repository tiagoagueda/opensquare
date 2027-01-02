using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Which colour a text gets from the style sheets, and whether it can be read (issue #1984). Unity-free: a small
    /// reading of the USS cascade over every sheet of the game and the asset editor (the selectors the game writes: types, classes, ids,
    /// descendant and child). The default theme's rules always lose to these sheets, whatever their specificity.
    /// </summary>
    public class UiTextColourTests
    {
        sealed class Element
        {
            public readonly string Type;
            public readonly string[] Classes;

            public Element(string type, params string[] classes)
            {
                Type = type;
                Classes = classes;
            }
        }

        sealed class Rule
        {
            public (bool child, string type, string[] classes, bool never)[] Parts;
            public int Specificity;
            public int Order;
            public Dictionary<string, string> Properties;
        }

        // In the order they are added (Ui.StyleSheetNames), then the asset editor's own.
        static readonly string[] Sheets = { "Common", "Hud", "Panels", "Menu", "FirstStart", "Tutorials", "../../../AssetEditor/Resources/OpenSquareAssetEditor/AssetEditor" };
        static readonly string[] PaletteClasses = { null, "os-pal-deuteranopia", "os-pal-protanopia", "os-pal-tritanopia", "os-pal-contrast" };

        static string SheetFolder()
        {
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "OpenSquare", "UI", "Resources", "OpenSquareUI");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail("style sheets not found");
            return null;
        }

        static List<Rule> Parse(params string[] texts)
        {
            var rules = new List<Rule>();
            foreach (string text in texts)
            {
                string css = Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
                css = Regex.Replace(css, @"@import[^;]*;", string.Empty);
                foreach (Match block in Regex.Matches(css, @"([^{}]+)\{([^{}]*)\}"))
                {
                    var properties = new Dictionary<string, string>();
                    foreach (string declaration in block.Groups[2].Value.Split(';'))
                    {
                        int colon = declaration.IndexOf(':');
                        if (colon > 0) properties[declaration.Substring(0, colon).Trim()] = declaration.Substring(colon + 1).Trim();
                    }

                    foreach (string selector in block.Groups[1].Value.Split(','))
                    {
                        var parts = new List<(bool, string, string[], bool)>();
                        bool child = false;
                        int specificity = 0;
                        foreach (string word in selector.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                        {
                            if (word == ">")
                            {
                                child = true;
                                continue;
                            }

                            string type = Regex.Match(word, @"^[A-Za-z][\w-]*").Value;
                            string[] classes = Regex.Matches(word, @"\.([\w-]+)").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
                            int ids = Regex.Matches(word, "#").Count;
                            int pseudo = Regex.Matches(word, ":").Count;
                            specificity += ids * 10000 + (classes.Length + pseudo) * 100 + (type.Length > 0 ? 1 : 0);
                            // A state (:hover, :focus, :root) is not the resting look asked about here.
                            parts.Add((child, type, classes, ids > 0 || pseudo > 0));
                            child = false;
                        }

                        rules.Add(new Rule { Parts = parts.ToArray(), Specificity = specificity, Order = rules.Count, Properties = properties });
                    }
                }
            }

            return rules;
        }

        static List<Rule> Game(string extra = "") =>
            Parse(Sheets.Select(s => File.ReadAllText(Path.Combine(SheetFolder(), s + ".uss"))).Append(extra).ToArray());

        static bool Fits(Element e, (bool child, string type, string[] classes, bool never) part) =>
            !part.never && (part.type.Length == 0 || part.type == e.Type) && part.classes.All(e.Classes.Contains);

        static bool Matches(Rule rule, IReadOnlyList<Element> path, int element, int part)
        {
            if (!Fits(path[element], rule.Parts[part])) return false;
            if (part == 0) return true;
            for (int above = element - 1; above >= 0; above--)
            {
                if (Matches(rule, path, above, part - 1)) return true;
                if (rule.Parts[part].child) break;
            }

            return false;
        }

        /// <summary>The value of a property set by a rule on the element itself, or null.</summary>
        static string Own(List<Rule> rules, IReadOnlyList<Element> path, int element, string property) => rules
            .Where(r => r.Properties.ContainsKey(property) && r.Parts.Length > 0 && Matches(r, path, element, r.Parts.Length - 1))
            .OrderBy(r => r.Specificity).ThenBy(r => r.Order)
            .Select(r => r.Properties[property]).LastOrDefault();

        /// <summary>The text colour of the last element: its own, or the nearest one above it.</summary>
        static string Colour(List<Rule> rules, IReadOnlyList<Element> path)
        {
            for (int i = path.Count - 1; i >= 0; i--)
            {
                string value = Own(rules, path, i, "color");
                if (value != null) return value;
            }

            return null;
        }

        static Element Root(string palette) => palette == null ? new Element("VisualElement", "os-root") : new Element("VisualElement", "os-root", palette);

        static Element Label(params string[] classes) => new Element("Label", classes.Concat(new[] { "unity-text-element", "unity-label" }).ToArray());

        static Element Button(params string[] classes) => new Element("Button", classes.Concat(new[] { "unity-text-element", "unity-button" }).ToArray());

        static Element Box(params string[] classes) => new Element("VisualElement", classes);

        static string Token(string name) => "var(--os-" + name + ")";

        static IEnumerable<(string token, Element[] below)> Named()
        {
            yield return ("dim", new[] { Label("os-dim") });
            yield return ("faint", new[] { Label("os-faint") });
            yield return ("dim", new[] { Label("os-note") });
            yield return ("dim", new[] { Label("os-h3") });
            yield return ("danger-text", new[] { Label("os-error") });
            yield return ("faint", new[] { Label("os-version") });
            yield return ("warn", new[] { Label("os-keys-clash") });
            yield return ("danger-text", new[] { Label("ae-error") });
            yield return ("dim", new[] { Button("os-tool"), Label("os-dock-key") });
            yield return ("dim", new[] { Button("os-tool"), Label("os-variant-price") });
            yield return ("dim", new[] { Button("os-lens-favourite"), Label("os-lens-favourite-key") });
            yield return ("danger-text", new[] { Box("os-row"), Label("os-econ-cell", "os-econ-bad") });
            yield return ("on", new[] { Box("os-row"), Label("os-econ-cell", "os-econ-good") });
            // The balance and the approval in the status bar.
            yield return ("danger-text", new[] { Button("os-stat", "os-stat-button"), Label("os-stat-value", "os-econ-bad") });
            yield return ("on", new[] { Button("os-stat", "os-stat-button"), Label("os-stat-value", "os-econ-good") });
        }

        [Test]
        public void NamedColoursWinInEveryPalette()
        {
            List<Rule> rules = Game();
            foreach (string palette in PaletteClasses)
            {
                foreach ((string token, Element[] below) in Named())
                {
                    string what = (palette ?? "normal") + " " + string.Join(" ", below.Last().Classes);
                    Assert.That(Colour(rules, new[] { Root(palette) }.Concat(below).ToArray()), Is.EqualTo(Token(token)), what);
                }
            }
        }

        [Test]
        public void AGeneralRuleWouldBeCaughtBeatingThem()
        {
            List<Rule> rules = Game(".os-root .unity-text-element { color: var(--os-text); }");
            foreach ((string token, Element[] below) in Named())
            {
                Assert.That(Colour(rules, new[] { Root(null) }.Concat(below).ToArray()), Is.EqualTo(Token("text")), token);
            }
        }

        [Test]
        public void EveryOneClassColourWinsOnItsOwnElement()
        {
            List<Rule> rules = Game();
            var problems = new List<string>();
            var named = rules.Where(r => r.Parts.Length == 1 && r.Parts[0].classes.Length == 1 && r.Parts[0].type.Length == 0
                && !r.Parts[0].never && r.Properties.ContainsKey("color")).ToList();
            foreach (Rule rule in named)
            {
                string name = rule.Parts[0].classes[0];
                string expected = named.Where(r => r.Parts[0].classes[0] == name).Last().Properties["color"];
                string got = Colour(rules, new[] { Root(null), Label(name) });
                if (got != expected) problems.Add($".{name}: {expected} beaten by {got}");
            }

            Assert.That(named.Count, Is.GreaterThan(20), "the sheets were read");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        // The parts the default theme colours itself (read from the 6000.3 theme): each needs a rule of ours on
        // the element, for the theme's dark text would beat what is merely inherited.
        static IEnumerable<(string token, Element[] below)> ThemeColoured()
        {
            yield return ("text", new[] { Button() });
            yield return ("text", new[] { Box("unity-base-field"), Box("unity-base-text-field__input") });
            yield return ("text", new[] { Box("unity-base-popup-field__input"), Label("unity-base-popup-field__text") });
            yield return ("text", new[] { Box("unity-enum-field__input"), Label("unity-enum-field__text") });
            yield return ("text", new[] { Box("unity-progress-bar__background"), Label("unity-progress-bar__title") });
            yield return ("dim", new[] { Box("unity-base-field"), Label("unity-base-field__label") });
            yield return ("text", new[] { Box("os-tab-view"), Box("unity-tab__header"), Label("unity-tab__header-label") });
        }

        [Test]
        public void WhatTheDefaultThemeColoursHasARuleOfOurs()
        {
            List<Rule> rules = Game();
            foreach ((string token, Element[] below) in ThemeColoured())
            {
                Element[] path = new[] { Root(null) }.Concat(below).ToArray();
                Assert.That(Own(rules, path, path.Length - 1, "color"), Is.EqualTo(Token(token)), string.Join(" ", below.Last().Classes));
            }
        }

        [Test]
        public void PlainTextAndTextInAPrimaryButtonTakeTheColourAroundThem()
        {
            List<Rule> rules = Game();
            Assert.That(Colour(rules, new[] { Root(null), Box("unity-toggle"), Box("unity-toggle__input"), Label("unity-toggle__text") }), Is.EqualTo(Token("text")));
            Assert.That(Colour(rules, new[] { Root(null), Button("os-primary"), Label() }), Is.EqualTo(Token("on-accent")), "dark on amber");
        }

        // ---------- Contrast, from the palettes' own numbers ----------

        static Dictionary<string, string> Tokens(List<Rule> rules, string palette)
        {
            var tokens = new Dictionary<string, string>();
            foreach (Rule rule in rules.Where(r => r.Parts.Length == 1).OrderBy(r => r.Specificity).ThenBy(r => r.Order))
            {
                (bool _, string type, string[] classes, bool never) = rule.Parts[0];
                bool root = never && classes.Length == 0 && type.Length == 0; // ":root"
                bool inPalette = !never && palette != null && classes.Contains(palette);
                if (!root && !inPalette) continue;
                foreach (KeyValuePair<string, string> p in rule.Properties)
                {
                    if (p.Key.StartsWith("--os-", StringComparison.Ordinal)) tokens[p.Key.Substring(5)] = p.Value;
                }
            }

            return tokens;
        }

        /// <summary>A token's colour laid over <paramref name="under"/>: "#RRGGBB" or "rgba(r, g, b, a)".</summary>
        static Rgb Value(string text, Rgb under)
        {
            if (text.StartsWith("#", StringComparison.Ordinal)) return Rgb.Hex(Convert.ToInt32(text.Substring(1), 16));
            float[] n = Regex.Matches(text, @"[\d.]+").Cast<Match>().Select(m => float.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var top = new Rgb(n[0] / 255f, n[1] / 255f, n[2] / 255f);
            return n.Length > 3 ? Rgb.Lerp(under, top, n[3]) : top;
        }

        [Test]
        public void TextOnThePanelsReadsInEveryPalette()
        {
            List<Rule> rules = Game();
            var problems = new List<string>();
            foreach (string palette in PaletteClasses)
            {
                Dictionary<string, string> tokens = Tokens(rules, palette);
                Rgb city = Rgb.Hex(0x000000);
                foreach (string ground in new[] { "panel", "panel-2" })
                {
                    Rgb under = Value(tokens[ground], city);
                    // Words at 4.5 to 1; the signal colours, mostly bold figures and marks, at 3 to 1.
                    foreach ((string name, float least) in new[] { ("text", 4.5f), ("dim", 4.5f), ("faint", 4.5f), ("danger-text", 4.5f), ("warn", 3f), ("danger", 3f), ("on", 3f), ("info", 3f), ("accent", 3f) })
                    {
                        float ratio = Rgb.Contrast(Value(tokens[name], under), under);
                        if (ratio < least) problems.Add($"{palette ?? "normal"}: {name} on {ground} {ratio:0.00}, under {least}");
                    }
                }

                float Light(string name) => Value(tokens[name], city).Luminance;
                if (!(Light("faint") < Light("dim") && Light("dim") < Light("text"))) problems.Add($"{palette ?? "normal"}: faint, dim and text are not in that order");
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void KeysAndPricesOnButtonsRead()
        {
            List<Rule> rules = Game();
            var problems = new List<string>();
            foreach (string palette in PaletteClasses)
            {
                Dictionary<string, string> tokens = Tokens(rules, palette);
                Rgb panel = Value(tokens["panel"], Rgb.Hex(0x000000));
                // Dim at rest, on a button and a selected one; text under the pointer.
                foreach ((string name, string ground) in new[] { ("dim", "panel-3"), ("dim", "on-dark"), ("text", "hover") })
                {
                    Rgb under = Value(tokens[ground], panel);
                    float ratio = Rgb.Contrast(Value(tokens[name], under), under);
                    if (ratio < 4.5f) problems.Add($"{palette ?? "normal"}: {name} on {ground} {ratio:0.00}");
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            string hud = File.ReadAllText(Path.Combine(SheetFolder(), "Hud.uss"));
            foreach (string small in new[] { "os-dock-key", "os-variant-price", "os-lens-favourite-key" })
            {
                Assert.That(hud, Does.Contain(".os-root .unity-button:hover ." + small), "plain under the pointer");
            }
        }

        // Rules that keep the plain danger colour: they colour marks, never words.
        static readonly string[] MarkRules = { "os-icon", "os-trend-down", "os-importance-critical" };

        [Test]
        public void RedWordsUseTheTextShade()
        {
            List<string> plain = Game()
                .Where(r => r.Properties.TryGetValue("color", out string c) && c == Token("danger") && r.Parts.Length > 0)
                .Select(r => r.Parts.Last().classes)
                .Where(classes => !classes.Any(MarkRules.Contains))
                .Select(classes => "." + string.Join(".", classes)).ToList();
            Assert.That(plain, Is.Empty, "text takes --os-danger-text: " + string.Join(" ", plain));
        }

        [Test]
        public void TheRedOfWordsIsToldApartFromGoodAndWarning()
        {
            List<Rule> rules = Game();
            foreach (string palette in PaletteClasses)
            {
                Dictionary<string, string> tokens = Tokens(rules, palette);
                // As seen by the eyes the palette is for (Machado and others, 2009, full strength).
                double[] eyes = palette == "os-pal-deuteranopia" ? new[] { 0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881 }
                    : palette == "os-pal-protanopia" ? new[] { 0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998 }
                    : palette == "os-pal-tritanopia" ? new[] { 1.255528, -0.076749, -0.178779, -0.078411, 0.930809, 0.147602, 0.004733, 0.691367, 0.303900 }
                    : new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
                double[] red = Lab(Value(tokens["danger-text"], Rgb.Hex(0)), eyes);
                foreach (string other in new[] { "on", "warn" })
                {
                    double[] o = Lab(Value(tokens[other], Rgb.Hex(0)), eyes);
                    double apart = Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (red[i] - o[i]) * (red[i] - o[i])));
                    Assert.That(apart, Is.GreaterThan(20.0), $"{palette ?? "normal"}: danger-text against {other}");
                }
            }
        }

        /// <summary>CIELAB of a colour seen through a 3x3 matrix over linear red, green and blue.</summary>
        static double[] Lab(Rgb colour, double[] m)
        {
            static double Linear(float c) => c <= 0.03928f ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            static double F(double t) => t > 0.008856 ? Math.Pow(t, 1.0 / 3.0) : 7.787 * t + 16.0 / 116.0;
            double[] seen = { Linear(colour.R), Linear(colour.G), Linear(colour.B) };
            double[] c = Enumerable.Range(0, 3).Select(i => Math.Min(1.0, Math.Max(0.0, m[3 * i] * seen[0] + m[3 * i + 1] * seen[1] + m[3 * i + 2] * seen[2]))).ToArray();
            double x = (0.4124 * c[0] + 0.3576 * c[1] + 0.1805 * c[2]) / 0.95047;
            double y = 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
            double z = (0.0193 * c[0] + 0.1192 * c[1] + 0.9505 * c[2]) / 1.08883;
            return new[] { 116 * F(y) - 16, 500 * (F(x) - F(y)), 200 * (F(y) - F(z)) };
        }

        [Test]
        public void ARuleWithItsOwnGroundAndTextReads()
        {
            List<Rule> rules = Game();
            var token = new Regex(@"^var\(--os-([\w-]+)\)$");
            var problems = new List<string>();
            int pairs = 0;
            foreach (string palette in PaletteClasses)
            {
                Dictionary<string, string> tokens = Tokens(rules, palette);
                Rgb panel = Value(tokens["panel"], Rgb.Hex(0x000000));
                foreach (Rule rule in rules)
                {
                    if (!rule.Properties.TryGetValue("color", out string text) || !rule.Properties.TryGetValue("background-color", out string ground)) continue;
                    Match t = token.Match(text);
                    Match g = token.Match(ground);
                    if (!t.Success || !g.Success) continue;
                    pairs++;
                    Rgb under = Value(tokens[g.Groups[1].Value], panel);
                    float ratio = Rgb.Contrast(Value(tokens[t.Groups[1].Value], under), under);
                    if (ratio < 3f) problems.Add($"{palette ?? "normal"}: {string.Join(".", rule.Parts.Last().classes)} {t.Groups[1].Value} on {g.Groups[1].Value} {ratio:0.00}");
                }
            }

            Assert.That(pairs, Is.GreaterThan(20), "the sheets were read");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }
    }
}
