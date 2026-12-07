using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Pictures;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Colour in the interface follows the palette (issue #487), and glyphs are ids (issue #469). Unity-free:
    /// the first tests read the sources under <c>UI/</c> and fail when a literal colour appears outside the
    /// allow list below.
    /// </summary>
    public class UiColourRulesTests
    {
        // Colours that are art, not meaning, and so are written as literals. A new file or a bigger count fails the test:
        // route the colour through UiColours / ColourPalettes or a token, or add it here with its reason.
        static readonly Dictionary<string, (int count, string why)> AllowedCs = new Dictionary<string, (int, string)>
        {
            ["Common/UiColours.cs"] = (9, "the one place that builds a Unity colour from data, a tone or a number"),
            ["Menu/Backdrop.cs"] = (9, "the start menu's scenery: sky, hills and sun, drawn as art"),
            ["Menu/SplashScreen.cs"] = (34, "the splash screen's town, crane and road, drawn as art"),
            ["Menu/MapCreation.cs"] = (8, "the new-map preview's relief colours (water, lowland, upland, snow), a picture of ground"),
            ["Menu/CreditsPage.cs"] = (2, "the QR code's two pixel values: white on transparent"),
        };

        static readonly Regex CsColour = new Regex(@"new\s+Color(32)?\s*\(|\bColor\.(white|black|red|green|blue|yellow|grey|gray|cyan|magenta)\b", RegexOptions.Compiled);
        static readonly Regex UssColour = new Regex(@"#[0-9a-fA-F]{8}\b|#[0-9a-fA-F]{6}\b|#[0-9a-fA-F]{3}\b|rgba?\([^)]*\)", RegexOptions.Compiled);

        static string Folder(string below)
        {
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "OpenSquare", below);
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail(below + " not found");
            return null;
        }

        static string WithoutComments(string text) => Regex.Replace(Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline), @"//[^\n]*", string.Empty);

        [Test]
        public void NoLiteralColourInUiCodeOutsideTheAllowList()
        {
            string ui = Folder("UI");
            var found = new Dictionary<string, int>();
            foreach (string file in Directory.GetFiles(ui, "*.cs", SearchOption.AllDirectories))
            {
                // Strings are kept on purpose: a colour in a string is no colour, but none appear in these patterns.
                int n = CsColour.Matches(WithoutComments(File.ReadAllText(file))).Count;
                if (n > 0) found[Path.GetRelativePath(ui, file).Replace('\\', '/')] = n;
            }

            var problems = new List<string>();
            foreach (KeyValuePair<string, int> f in found)
            {
                if (!AllowedCs.TryGetValue(f.Key, out var allowed)) problems.Add($"{f.Key}: {f.Value} literal colour(s); use UiColours, ColourPalettes or a token");
                else if (f.Value > allowed.count) problems.Add($"{f.Key}: {f.Value} literal colours, {allowed.count} allowed ({allowed.why})");
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void NoLiteralColourInStylesheetsOutsideTheTokens()
        {
            string ui = Folder("UI");
            string editor = Folder("AssetEditor");
            var problems = new List<string>();
            foreach (string file in Directory.GetFiles(ui, "*.uss", SearchOption.AllDirectories).Concat(Directory.GetFiles(editor, "*.uss", SearchOption.AllDirectories)))
            {
                string text = Regex.Replace(File.ReadAllText(file), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
                bool isTokenSheet = Path.GetFileName(file) == "Common.uss";
                int line = 0;
                foreach (string l in text.Split('\n'))
                {
                    line++;
                    // Only the token sheet may define a colour; a token is a line "--os-name: value;".
                    if (isTokenSheet && Regex.IsMatch(l, @"^\s*--os-[a-z0-9-]+:")) continue;
                    foreach (Match m in UssColour.Matches(l))
                    {
                        // Fully transparent is no colour.
                        if (Regex.Replace(m.Value, @"\s", string.Empty) == "rgba(0,0,0,0)") continue;
                        problems.Add($"{Path.GetFileName(file)}: {m.Value} outside a token (a stylesheet line near {line}); use var(--os-...)");
                    }
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        static readonly (ColourPalette palette, string selector)[] Palettes =
        {
            (ColourPalette.Normal, ":root"),
            (ColourPalette.Deuteranopia, ".os-root.os-pal-deuteranopia"),
            (ColourPalette.Protanopia, ".os-root.os-pal-protanopia"),
            (ColourPalette.Tritanopia, ".os-root.os-pal-tritanopia"),
            (ColourPalette.HighContrast, ".os-root.os-pal-contrast"),
        };

        static Dictionary<string, string> TokensOf(string sheet, ColourPalette palette)
        {
            var tokens = new Dictionary<string, string>();
            foreach (var (p, selector) in Palettes)
            {
                if (p != ColourPalette.Normal && p != palette) continue;
                foreach (Match block in Regex.Matches(sheet, @"([^{}]+)\{([^{}]*)\}"))
                {
                    if (!block.Groups[1].Value.Split(',').Select(s => s.Trim()).Contains(selector)) continue;
                    foreach (Match t in Regex.Matches(block.Groups[2].Value, @"(--os-[a-z0-9-]+)\s*:\s*(#[0-9a-fA-F]{6})\s*;")) tokens[t.Groups[1].Value] = t.Groups[2].Value.ToUpperInvariant();
                }
            }

            return tokens;
        }

        static string HexOf(Rgb c) => "#" + ((int)Math.Round(c.R * 255f) << 16 | (int)Math.Round(c.G * 255f) << 8 | (int)Math.Round(c.B * 255f)).ToString("X6");

        [Test]
        public void TheTokensAndColourPalettesSayTheSame()
        {
            string sheet = Regex.Replace(File.ReadAllText(Path.Combine(Folder("UI"), "Resources", "OpenSquareUI", "Common.uss")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
            var tones = new Dictionary<UiTone, string>
            {
                [UiTone.Good] = "--os-on", [UiTone.Warn] = "--os-warn", [UiTone.Bad] = "--os-danger", [UiTone.Info] = "--os-info",
                [UiTone.Accent] = "--os-accent", [UiTone.Text] = "--os-text", [UiTone.Dim] = "--os-dim", [UiTone.Faint] = "--os-faint",
                [UiTone.Line] = "--os-line", [UiTone.Ground] = "--os-panel-2", [UiTone.Raised] = "--os-panel-3",
            };
            foreach (ColourPalette palette in Enum.GetValues(typeof(ColourPalette)))
            {
                Dictionary<string, string> tokens = TokensOf(sheet, palette);
                foreach (KeyValuePair<UiTone, string> t in tones) Assert.That(HexOf(ColourPalettes.Tone(palette, t.Key)), Is.EqualTo(tokens[t.Value]), palette + " " + t.Key);
                for (int i = 0; i < ColourPalettes.SeriesCount; i++) Assert.That(HexOf(ColourPalettes.Series(palette, i)), Is.EqualTo(tokens["--os-chart-" + (i + 1)]), palette + " series " + i);
            }
        }

        [Test]
        public void TextOnAColourReadsOnBothEnds()
        {
            foreach (ColourPalette palette in Enum.GetValues(typeof(ColourPalette)))
            {
                Assert.That(Rgb.Contrast(ColourPalettes.Tone(palette, UiTone.OnDark), Rgb.Hex(0x1B3A8A)), Is.GreaterThan(4.5f), palette + " white on dark blue");
                Assert.That(Rgb.Contrast(ColourPalettes.Tone(palette, UiTone.OnLight), Rgb.Hex(0xF2F0A0)), Is.GreaterThan(4.5f), palette + " dark on pale yellow");
            }
        }

        [Test]
        public void ARampThatMeansGoodAndBadFollowsThePalette()
        {
            ColourPalette before = ColourPalettes.Current;
            try
            {
                NumberRamp bad = NumberRamp.Intensity(100f, 0f);
                NumberRamp good = NumberRamp.Goodness(100f, 0f);
                NumberRamp plain = NumberRamp.Of(0f, (0f, 0x112233), (10f, 0x445566));
                int own = bad.Rgb(100f);
                ColourPalettes.Current = ColourPalette.Normal;
                Assert.That(bad.Rgb(100f), Is.EqualTo(own), "the game's own palette keeps the ramp's colours");

                ColourPalettes.Current = ColourPalette.Deuteranopia;
                Assert.That(HexOf(ToRgb(bad.Rgb(100f))), Is.EqualTo(HexOf(ColourPalettes.Ramp(1f))), "the worst end of a bad-in-quantity ramp");
                Assert.That(HexOf(ToRgb(bad.Rgb(0f))), Is.EqualTo(HexOf(ColourPalettes.Ramp(0f))));
                Assert.That(HexOf(ToRgb(good.Rgb(100f))), Is.EqualTo(HexOf(ColourPalettes.Ramp(0f))), "the best end of a good-in-quantity ramp");
                Assert.That(HexOf(ToRgb(good.Rgb(0f))), Is.EqualTo(HexOf(ColourPalettes.Ramp(1f))));
                Assert.That(plain.Rgb(10f), Is.EqualTo(0x445566), "a ramp that only tells values apart keeps its colours");
            }
            finally
            {
                ColourPalettes.Current = before;
            }
        }

        static Rgb ToRgb(int rgb) => Rgb.Hex(rgb);

        [Test]
        public void ALensSwatchThatMeansGoodAndBadFollowsThePalette()
        {
            ColourPalette before = ColourPalettes.Current;
            try
            {
                ColourPalettes.Current = ColourPalette.Normal;
                uint[] own = LensTaxonomy.SwatchOf("traffic");
                ColourPalettes.Current = ColourPalette.Tritanopia;
                uint[] moved = LensTaxonomy.SwatchOf("traffic");
                Assert.That(moved, Is.Not.EqualTo(own));
                Assert.That(moved.Length, Is.EqualTo(3));
                Assert.That(LensTaxonomy.SwatchOf("geology"), Is.EqualTo(new uint[] { 0xC9A66B, 0x8C6B4A, 0x6E7C88 }), "ground keeps its colours");
                Assert.That(LensTaxonomy.FollowsPalette("traffic"), Is.True);
                Assert.That(LensTaxonomy.FollowsPalette("geology"), Is.False);
            }
            finally
            {
                ColourPalettes.Current = before;
            }
        }

        [Test]
        public void AGlyphIsAPictureIdOfItsOwnKind()
        {
            Assert.That(PictureIds.Glyph("close"), Is.EqualTo("glyph:close"));
            Assert.That(PictureIds.TryParse("glyph:thumbs-up", out string kind, out string key), Is.True);
            Assert.That((kind, key), Is.EqualTo((PictureIds.GlyphKind, "thumbs-up")));
            Assert.That(PictureIds.ShippedPath("glyph:close"), Is.EqualTo("pictures/glyph/close"));
            Assert.That(PictureIds.ShippedPath("glyph:os-bridge-arch"), Is.EqualTo("pictures/glyph/os-bridge-arch"));
            Assert.That(ShippedPictures.Has("glyph:no-such-glyph"), Is.False, "nothing ships this one, so the package glyph is drawn");
        }
    }
}
