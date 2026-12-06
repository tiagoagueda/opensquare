using OpenSquare.Core.Setup;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The one place UI code gets a colour that is not in a stylesheet (issue #487). A colour that means
    /// something (good, bad, a ramp, a series) comes from <see cref="ColourPalettes"/>, so the colour-blind
    /// palettes and high contrast reach it; a colour that is data (a line's own colour, a lens ramp's stop)
    /// is converted here from its number. Nothing else in <c>UI/</c> writes <c>new Color(...)</c>:
    /// <c>UiColourRulesTests</c> fails if it does.
    /// </summary>
    public static class UiColours
    {
        /// <summary>Fully transparent: a swatch with nothing in it.</summary>
        public static Color Clear => new Color(0f, 0f, 0f, 0f);

        /// <summary>White with no tint, for a picture drawn as it is.</summary>
        public static Color32 Untinted => new Color32(255, 255, 255, 255);

        /// <summary>A palette colour as a Unity colour, opaque unless <paramref name="alpha"/> says otherwise.</summary>
        public static Color Of(Rgb colour, float alpha = 1f) => new Color(colour.R, colour.G, colour.B, alpha);

        /// <summary>The colour of a tone in the palette in force.</summary>
        public static Color Tone(UiTone tone, float alpha = 1f) => Of(ColourPalettes.Tone(tone), alpha);

        /// <summary>The ramp of the palette in force, 0 low to 1 high.</summary>
        public static Color Ramp(float t) => Of(ColourPalettes.Ramp(t));

        /// <summary>Colour <paramref name="index"/> for a chart's series, in the palette in force.</summary>
        public static Color Series(int index) => Of(ColourPalettes.Series(index));

        /// <summary>A 0xRRGGBB colour that is data (a line's colour, a map ramp's stop) as an opaque Unity colour.</summary>
        public static Color FromRgb(int rgb) => new Color((rgb >> 16 & 0xFF) / 255f, (rgb >> 8 & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        /// <summary>A colour that is data, as red, green and blue from 0 to 1 (<c>LineColours.Rgb</c>).</summary>
        public static Color FromFloats(float r, float g, float b) => new Color(r, g, b, 1f);

        /// <summary>A 0xRRGGBB colour as an opaque 32-bit colour for a texture.</summary>
        public static Color32 Pixel(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        /// <summary>The colour with another opacity.</summary>
        public static Color WithAlpha(Color colour, float alpha)
        {
            colour.a = alpha;
            return colour;
        }

        /// <summary>The colour darkened by <paramref name="amount"/> (0 none, 1 black), keeping its opacity.</summary>
        public static Color Shade(Color colour, float amount) => new Color(colour.r * (1f - amount), colour.g * (1f - amount), colour.b * (1f - amount), colour.a);

        /// <summary>The colour lightened by <paramref name="amount"/> (0 none, 1 white), keeping its opacity.</summary>
        public static Color Tint(Color colour, float amount) => new Color(Mathf.Lerp(colour.r, 1f, amount), Mathf.Lerp(colour.g, 1f, amount), Mathf.Lerp(colour.b, 1f, amount), colour.a);

        /// <summary>The text colour that reads on a dark (<paramref name="dark"/>) or light ground, such as a line's own colour.</summary>
        public static Color OnGround(bool dark) => Tone(dark ? UiTone.OnDark : UiTone.OnLight);
    }
}
