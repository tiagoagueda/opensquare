namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// The colours of the game's logo (<c>Branding/Icon/icon.svg</c>, drawn by <c>Tools/icon/draw_icon.py</c>), for
    /// the splash screen's city and the start menu's background, which echo it (issue #916). A test keeps them equal
    /// to the drawing script's. They are art, not meaning, so they do not change with the chosen colour palette.
    /// </summary>
    public static class LogoPalette
    {
        /// <summary>The logo's dark ground (<c>BG</c>).</summary>
        public static readonly Rgb Ground = Rgb.Hex(0x0E171F);

        /// <summary>Slate (<c>SL</c>).</summary>
        public static readonly Rgb Slate = Rgb.Hex(0x46637A);

        /// <summary>Amber (<c>AM</c>), also the "Square" of the name.</summary>
        public static readonly Rgb Amber = Rgb.Hex(0xF2B544);

        /// <summary>Blue (<c>BL</c>).</summary>
        public static readonly Rgb Blue = Rgb.Hex(0x5AA9E6);

        /// <summary>Teal (<c>TE</c>).</summary>
        public static readonly Rgb Teal = Rgb.Hex(0x4FC3A1);

        /// <summary>Red (<c>RD</c>).</summary>
        public static readonly Rgb Red = Rgb.Hex(0xE5604F);

        /// <summary>The grass on top of the square (<c>GRASS</c>).</summary>
        public static readonly Rgb Grass = Rgb.Hex(0x7FB069);

        /// <summary>The roads (<c>ROAD</c>).</summary>
        public static readonly Rgb Road = Rgb.Hex(0x33424E);

        /// <summary>The roads' centre lines (<c>MARK</c>).</summary>
        public static readonly Rgb Marking = Rgb.Hex(0xE8EEF2);

        /// <summary>The soil layers in section, from the top down (<c>STRATA</c>).</summary>
        public static readonly Rgb[] Strata = { Rgb.Hex(0x6B8F4E), Rgb.Hex(0x9C7A55), Rgb.Hex(0x7E6248), Rgb.Hex(0x5E4B3D) };

        /// <summary>The logo's building colours, in the order its blocks use them.</summary>
        public static readonly Rgb[] Buildings = { Blue, Teal, Amber, Red, Slate };

        /// <summary>
        /// A face of a box in light or shade, as the logo draws it: below 1 darker (the right-hand face is 0.7, the
        /// soil's 0.72), above 1 lighter towards white (the top is 1.25).
        /// </summary>
        public static Rgb Shade(Rgb colour, float factor)
        {
            if (factor >= 1f)
            {
                float towards = factor - 1f;
                return new Rgb(colour.R + (1f - colour.R) * towards, colour.G + (1f - colour.G) * towards, colour.B + (1f - colour.B) * towards);
            }

            return new Rgb(colour.R * factor, colour.G * factor, colour.B * factor);
        }
    }
}
