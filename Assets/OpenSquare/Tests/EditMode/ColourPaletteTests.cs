using System;
using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>Palettes for the interface and the lenses, and the text size (issue #487). Unity-free.</summary>
    public class ColourPaletteTests
    {
        static readonly ColourPalette[] All = (ColourPalette[])Enum.GetValues(typeof(ColourPalette));

        [Test]
        public void EveryPaletteHasARampThatRunsFromLowToHigh()
        {
            foreach (ColourPalette palette in All)
            {
                Rgb[] stops = ColourPalettes.RampStops(palette);
                Assert.That(stops.Length, Is.GreaterThanOrEqualTo(3), palette.ToString());
                Assert.That(ColourPalettes.Ramp(palette, 0f), Is.EqualTo(stops[0]), palette + " starts at the first stop");
                Assert.That(ColourPalettes.Ramp(palette, 1f), Is.EqualTo(stops[stops.Length - 1]), palette + " ends at the last");
                Assert.That(ColourPalettes.Ramp(palette, -3f), Is.EqualTo(stops[0]), "below 0 holds the first");
                Assert.That(ColourPalettes.Ramp(palette, 9f), Is.EqualTo(stops[stops.Length - 1]), "above 1 holds the last");
            }
        }

        [Test]
        public void TheColourBlindRampsGetLighterStepByStep()
        {
            // Hue alone is what colour blindness takes away, so the safe ramps must also climb in lightness.
            foreach (ColourPalette palette in new[] { ColourPalette.Deuteranopia, ColourPalette.Protanopia, ColourPalette.Tritanopia, ColourPalette.HighContrast })
            {
                float before = -1f;
                for (int i = 0; i <= 20; i++)
                {
                    float light = ColourPalettes.Ramp(palette, i / 20f).Luminance;
                    Assert.That(light, Is.GreaterThanOrEqualTo(before - 0.0001f), palette + " at " + i);
                    before = light;
                }

                Assert.That(Rgb.Contrast(ColourPalettes.Ramp(palette, 0f), ColourPalettes.Ramp(palette, 1f)), Is.GreaterThan(4.5f), palette + " ends are far apart");
            }
        }

        [Test]
        public void TheNormalRampKeepsItsGreenYellowRed()
        {
            Assert.That(ColourPalettes.Ramp(ColourPalette.Normal, 0f), Is.EqualTo(Rgb.Hex(0x4FC3A1)));
            Assert.That(ColourPalettes.Ramp(ColourPalette.Normal, 0.5f), Is.EqualTo(Rgb.Hex(0xF2B544)));
            Assert.That(ColourPalettes.Ramp(ColourPalette.Normal, 1f), Is.EqualTo(Rgb.Hex(0xE5604F)));
        }

        [Test]
        public void SeriesColoursAreDistinctAndWrap()
        {
            foreach (ColourPalette palette in All)
            {
                for (int i = 0; i < ColourPalettes.SeriesCount; i++)
                {
                    for (int j = i + 1; j < ColourPalettes.SeriesCount; j++)
                    {
                        Assert.That(ColourPalettes.Series(palette, i), Is.Not.EqualTo(ColourPalettes.Series(palette, j)), $"{palette} {i} and {j}");
                    }
                }

                Assert.That(ColourPalettes.Series(palette, ColourPalettes.SeriesCount + 2), Is.EqualTo(ColourPalettes.Series(palette, 2)));
                Assert.That(ColourPalettes.Series(palette, -1), Is.EqualTo(ColourPalettes.Series(palette, ColourPalettes.SeriesCount - 1)));
            }
        }

        [Test]
        public void ThePaletteInForceIsWhatTheShortcutsRead()
        {
            ColourPalette before = ColourPalettes.Current;
            try
            {
                ColourPalettes.Current = ColourPalette.HighContrast;
                Assert.That(ColourPalettes.Ramp(1f), Is.EqualTo(ColourPalettes.Ramp(ColourPalette.HighContrast, 1f)));
                Assert.That(ColourPalettes.Series(0), Is.EqualTo(ColourPalettes.Series(ColourPalette.HighContrast, 0)));
            }
            finally
            {
                ColourPalettes.Current = before;
            }
        }

        [Test]
        public void ChoicesOutOfRangeFallBackToNormal()
        {
            Assert.That(ColourPalettes.Clean((ColourPalette)99), Is.EqualTo(ColourPalette.Normal));
            Assert.That(ColourPalettes.Clean(ColourPalette.Tritanopia), Is.EqualTo(ColourPalette.Tritanopia));
            Assert.That(ColourPalettes.Clean((TextSize)(-4)), Is.EqualTo(TextSize.Normal));
            Assert.That(ColourPalettes.Clean(TextSize.Larger), Is.EqualTo(TextSize.Larger));
        }

        [Test]
        public void TextGrowsWithTheSize()
        {
            Assert.That(ColourPalettes.Factor(TextSize.Normal), Is.EqualTo(1f));
            Assert.That(ColourPalettes.Factor(TextSize.Large), Is.GreaterThan(1f));
            Assert.That(ColourPalettes.Factor(TextSize.Larger), Is.GreaterThan(ColourPalettes.Factor(TextSize.Large)));
        }

        [Test]
        public void ContrastIsTheWcagRatio()
        {
            Assert.That(Rgb.Contrast(Rgb.Hex(0x000000), Rgb.Hex(0xFFFFFF)), Is.EqualTo(21f).Within(0.01f));
            Assert.That(Rgb.Contrast(Rgb.Hex(0x777777), Rgb.Hex(0x777777)), Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void HighContrastTextReadsOnItsGround()
        {
            // The tokens of .os-pal-contrast in Common.uss: white text and the dimmest text on the panel's black.
            Assert.That(Rgb.Contrast(Rgb.Hex(0xFFFFFF), Rgb.Hex(0x000000)), Is.GreaterThanOrEqualTo(7f));
            Assert.That(Rgb.Contrast(Rgb.Hex(0xBDBDBD), Rgb.Hex(0x1A1A1A)), Is.GreaterThanOrEqualTo(7f));
        }
    }
}
