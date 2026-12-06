using System;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// How the interface and the map lenses are coloured, chosen in Settings,
    /// Accessibility (issue #487). A person's choice, not the city's: it is in
    /// <c>UserSettings</c>, never in a save.
    /// </summary>
    public enum ColourPalette
    {
        /// <summary>The game's own colours.</summary>
        Normal = 0,

        /// <summary>Colours that stay apart for red-green colour blindness with weak green cones.</summary>
        Deuteranopia = 1,

        /// <summary>Colours that stay apart for red-green colour blindness with weak red cones.</summary>
        Protanopia = 2,

        /// <summary>Colours that stay apart for blue-yellow colour blindness.</summary>
        Tritanopia = 3,

        /// <summary>Black ground, white text and lines, bright accents; lens ramps with the widest steps in lightness.</summary>
        HighContrast = 4,
    }

    /// <summary>How big the text is, apart from the interface size.</summary>
    public enum TextSize
    {
        Normal = 0,
        Large = 1,
        Larger = 2,
    }

    /// <summary>A colour as red, green and blue from 0 to 1, so palette logic needs no engine types.</summary>
    public readonly struct Rgb : IEquatable<Rgb>
    {
        public readonly float R;
        public readonly float G;
        public readonly float B;

        public Rgb(float r, float g, float b)
        {
            R = r;
            G = g;
            B = b;
        }

        /// <summary>From a 0xRRGGBB number.</summary>
        public static Rgb Hex(int rgb) => new Rgb(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        public static Rgb Lerp(Rgb a, Rgb b, float t)
        {
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return new Rgb(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
        }

        /// <summary>Relative luminance (WCAG): how light the colour is to the eye, 0 to 1.</summary>
        public float Luminance
        {
            get
            {
                static float Lin(float c) => c <= 0.03928f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4f);
                return 0.2126f * Lin(R) + 0.7152f * Lin(G) + 0.0722f * Lin(B);
            }
        }

        /// <summary>WCAG contrast ratio between two colours, 1 (none) to 21 (black on white).</summary>
        public static float Contrast(Rgb a, Rgb b)
        {
            float x = a.Luminance;
            float y = b.Luminance;
            return (Math.Max(x, y) + 0.05f) / (Math.Min(x, y) + 0.05f);
        }

        public bool Equals(Rgb other) => R == other.R && G == other.G && B == other.B;

        public override bool Equals(object obj) => obj is Rgb o && Equals(o);

        public override int GetHashCode() => HashCode.Combine(R, G, B);
    }

    /// <summary>
    /// The colours of the interface that mean something, for code that draws or
    /// styles by hand. Each is the same as the USS token of that name
    /// (<c>--os-good</c> is <c>--os-on</c>); a test keeps them equal.
    /// </summary>
    public enum UiTone
    {
        /// <summary>Good, on, done (<c>--os-on</c>).</summary>
        Good,
        /// <summary>Take care (<c>--os-warn</c>).</summary>
        Warn,
        /// <summary>Bad, off, stop (<c>--os-danger</c>).</summary>
        Bad,
        /// <summary>Information (<c>--os-info</c>).</summary>
        Info,
        /// <summary>What is chosen or marked (<c>--os-accent</c>).</summary>
        Accent,
        /// <summary>Text (<c>--os-text</c>).</summary>
        Text,
        /// <summary>Quieter text (<c>--os-dim</c>).</summary>
        Dim,
        /// <summary>Quietest text and zero lines (<c>--os-faint</c>).</summary>
        Faint,
        /// <summary>Lines and grids (<c>--os-line</c>).</summary>
        Line,
        /// <summary>The ground of panels (<c>--os-panel-2</c>).</summary>
        Ground,
        /// <summary>A lighter ground, for what stands on a panel (<c>--os-panel-3</c>).</summary>
        Raised,
        /// <summary>The colour of text and marks on top of a light colour: black, or the high-contrast ground.</summary>
        OnLight,
        /// <summary>The colour of text and marks on top of a dark colour: white.</summary>
        OnDark,
    }

    /// <summary>
    /// The colours that depend on the chosen <see cref="ColourPalette"/>: the ramp a
    /// lens paints from low to high, and the colours that tell chart series
    /// apart. The interface's own tokens (<c>--os-*</c>) change through style
    /// classes (<c>Ui.ApplyAppearance</c> and the <c>os-pal-*</c> rules of
    /// Common.uss); code that draws by hand, such as lenses and charts, asks
    /// here instead of holding colours of its own. The ramps and series are
    /// colour-blind safe by construction (they vary in lightness as well as
    /// hue), and a test checks that.
    /// </summary>
    public static class ColourPalettes
    {
        /// <summary>The palette in force; set by <c>UserSettings.Apply</c>. Read by lenses and charts.</summary>
        public static ColourPalette Current { get; set; } = ColourPalette.Normal;

        /// <summary>A setting read from an old or hand-edited file, brought to a palette that exists.</summary>
        public static ColourPalette Clean(ColourPalette palette) => Enum.IsDefined(typeof(ColourPalette), palette) ? palette : ColourPalette.Normal;

        /// <summary>A setting read from an old or hand-edited file, brought to a text size that exists.</summary>
        public static TextSize Clean(TextSize size) => Enum.IsDefined(typeof(TextSize), size) ? size : TextSize.Normal;

        /// <summary>How much bigger than the designed size the text is.</summary>
        public static float Factor(TextSize size) => size switch
        {
            TextSize.Large => 1.15f,
            TextSize.Larger => 1.3f,
            _ => 1f,
        };

        /// <summary>
        /// The ramp from low (0) to high (1) a lens paints a number with, in
        /// <paramref name="palette"/>. Normal runs green, yellow, red as
        /// before; the others avoid colour pairs the eye cannot tell apart and
        /// step in lightness too.
        /// </summary>
        public static Rgb Ramp(ColourPalette palette, float t)
        {
            Rgb[] stops = RampStops(palette);
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float x = t * (stops.Length - 1);
            int i = Math.Min((int)x, stops.Length - 2);
            return Rgb.Lerp(stops[i], stops[i + 1], x - i);
        }

        /// <summary><see cref="Ramp(ColourPalette, float)"/> in the palette in force.</summary>
        public static Rgb Ramp(float t) => Ramp(Current, t);

        /// <summary>The stops of a palette's ramp, low to high.</summary>
        public static Rgb[] RampStops(ColourPalette palette) => palette switch
        {
            // Dark blue, teal, orange, pale yellow: reads for deuteranopia and protanopia (no red against green).
            ColourPalette.Deuteranopia or ColourPalette.Protanopia => new[] { Rgb.Hex(0x1B3A8A), Rgb.Hex(0x3C8FB0), Rgb.Hex(0xE8892B), Rgb.Hex(0xF8F0A0) },
            // Dark purple, magenta, pale pink, yellow: no blue against green or yellow against violet.
            ColourPalette.Tritanopia => new[] { Rgb.Hex(0x3B1B5C), Rgb.Hex(0xB02A6B), Rgb.Hex(0xF2A9A0), Rgb.Hex(0xFFE9B0) },
            // Black through violet and orange to white: every step is lighter than the one before.
            ColourPalette.HighContrast => new[] { Rgb.Hex(0x000000), Rgb.Hex(0x5A1FA8), Rgb.Hex(0xFF7A00), Rgb.Hex(0xFFFFFF) },
            _ => new[] { Rgb.Hex(0x4FC3A1), Rgb.Hex(0xF2B544), Rgb.Hex(0xE5604F) },
        };

        /// <summary>The colour of a tone in <paramref name="palette"/>: the values of the <c>--os-*</c> tokens.</summary>
        public static Rgb Tone(ColourPalette palette, UiTone tone)
        {
            bool contrast = palette == ColourPalette.HighContrast;
            bool red = palette == ColourPalette.Deuteranopia || palette == ColourPalette.Protanopia;
            bool blue = palette == ColourPalette.Tritanopia;
            switch (tone)
            {
                case UiTone.Good: return Rgb.Hex(contrast ? 0x3DFF9E : red ? 0x56B4E9 : blue ? 0x3DD6C6 : 0x4FC3A1);
                case UiTone.Warn: return Rgb.Hex(contrast ? 0xFFD400 : red ? 0xF0E442 : blue ? 0xFFD166 : 0xF2B544);
                case UiTone.Bad: return Rgb.Hex(contrast ? 0xFF6B5E : red ? 0xD55E00 : blue ? 0xFF4D6D : 0xE5604F);
                case UiTone.Info: return Rgb.Hex(contrast ? 0x66CCFF : red ? 0xCC79A7 : blue ? 0x8FA8FF : 0x5AA9E6);
                case UiTone.Accent: return Rgb.Hex(contrast ? 0xFFD400 : 0xF2B544);
                case UiTone.Text: return Rgb.Hex(contrast ? 0xFFFFFF : 0xE9EFF3);
                case UiTone.Dim: return Rgb.Hex(contrast ? 0xE6E6E6 : 0x93A8B8);
                case UiTone.Faint: return Rgb.Hex(contrast ? 0xBDBDBD : 0x5F7889);
                case UiTone.Line: return Rgb.Hex(contrast ? 0xFFFFFF : 0x2F4658);
                case UiTone.Ground: return Rgb.Hex(contrast ? 0x0A0A0A : 0x1B2A37);
                case UiTone.Raised: return Rgb.Hex(contrast ? 0x1A1A1A : 0x233646);
                case UiTone.OnLight: return Rgb.Hex(contrast ? 0x000000 : 0x14191E);
                default: return Rgb.Hex(0xFFFFFF);
            }
        }

        /// <summary><see cref="Tone(ColourPalette, UiTone)"/> in the palette in force.</summary>
        public static Rgb Tone(UiTone tone) => Tone(Current, tone);

        /// <summary>
        /// The text colour that reads on <paramref name="ground"/>: <see cref="UiTone.OnLight"/> on a light one,
        /// white on a dark one (for chips that wear a line's own colour).
        /// </summary>
        public static Rgb OnGround(Rgb ground) => ground.Luminance > 0.4f ? Tone(UiTone.OnLight) : Tone(UiTone.OnDark);

        /// <summary>The number of colours <see cref="Series"/> gives apart from each other.</summary>
        public const int SeriesCount = 8;

        /// <summary>
        /// Colour <paramref name="index"/> (counted from 0, wrapping) for the
        /// lines or bars of a chart. The colour-blind palettes use the Okabe
        /// and Ito set, made to stay apart for every common kind of colour
        /// blindness; the tritanopia set swaps the blue-yellow pairs for ones
        /// that differ in lightness.
        /// </summary>
        public static Rgb Series(ColourPalette palette, int index)
        {
            int i = ((index % SeriesCount) + SeriesCount) % SeriesCount;
            return palette switch
            {
                ColourPalette.Deuteranopia or ColourPalette.Protanopia => Rgb.Hex(OkabeIto[i]),
                ColourPalette.Tritanopia => Rgb.Hex(TritanopiaSeries[i]),
                ColourPalette.HighContrast => Rgb.Hex(HighContrastSeries[i]),
                _ => Rgb.Hex(NormalSeries[i]),
            };
        }

        public static Rgb Series(int index) => Series(Current, index);

        static readonly int[] NormalSeries = { 0x5AA9E6, 0xF2B544, 0x4FC3A1, 0xE5604F, 0xB48EE0, 0xE58BB5, 0x93A8B8, 0xA4D65E };
        static readonly int[] OkabeIto = { 0x0072B2, 0xE69F00, 0x009E73, 0xD55E00, 0xCC79A7, 0x56B4E9, 0xF0E442, 0xFFFFFF };
        static readonly int[] TritanopiaSeries = { 0xE63946, 0x1B1B6B, 0xFFB3C1, 0x2A9D8F, 0x8D0F3F, 0xFFFFFF, 0x6D597A, 0xFFD6A5 };
        static readonly int[] HighContrastSeries = { 0xFFFFFF, 0xFFD400, 0x3DFF9E, 0x66CCFF, 0xFF6B5E, 0xFF8AE2, 0xC9A0FF, 0xFF9A1F };
    }
}
