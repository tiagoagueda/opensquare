using System;
using System.Collections.Generic;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Pictures
{
    /// <summary>
    /// The names of the rendered glyphs every icon is drawn with (issue #469), Unity-free. A glyph's name is the
    /// word content and code use for the icon (<c>trees</c>, <c>train-front</c>, <c>os-bridge-arch</c>); a package
    /// ships it as <c>pictures/glyph/&lt;name&gt;.png</c> (64 pixels, drawn at 32 and up) and, for the small sizes,
    /// <c>pictures/glyph/16/&lt;name&gt;.png</c> and <c>pictures/glyph/24/&lt;name&gt;.png</c>. The game's own are in
    /// core.pictures, drawn by Tools/assets/glyph_shapes.py and rendered by Tools/assets/render_pictures.py.
    /// </summary>
    public static class GlyphNames
    {
        /// <summary>The glyph a name the packages ship no glyph of is drawn with.</summary>
        public const string Fallback = "package";

        /// <summary>The sizes a glyph is drawn at; 32 is the 64-pixel file.</summary>
        public static readonly int[] Sizes = { 16, 24, 32 };

        /// <summary>
        /// The gauges core.pictures draws a length of track for (#919, <c>os-gauge-&lt;mm&gt;</c>),
        /// its rails as far apart as the gauge: narrow to Indian broad (1600 Irish, 1668 Iberian, 1676 Indian).
        /// Those three carry their last two figures between the rails: their widths look the same (#1488).
        /// </summary>
        public static readonly int[] GaugeGlyphsMm = { 600, 762, 1000, 1067, 1435, 1520, 1600, 1668, 1676 };

        /// <summary>The glyph of track nearest a gauge (<see cref="GaugeGlyphsMm"/>); on a tie the narrower.</summary>
        public static string Gauge(int gaugeMm)
        {
            int best = GaugeGlyphsMm[0];
            foreach (int mm in GaugeGlyphsMm)
            {
                if (Math.Abs(mm - gaugeMm) < Math.Abs(best - gaugeMm)) best = mm;
            }

            return "os-gauge-" + best.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        static readonly Dictionary<string, string> s_Aliases = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["chevron-down"] = "move-down",
            ["chevron-left"] = "earlier",
            ["chevron-right"] = "later",
            ["chevron-up"] = "move-up",
            ["circle-alert"] = "notable",
            ["circle-check"] = "check-circle",
            ["copy"] = "copy-day",
            ["crosshair"] = "follow",
            ["flower"] = "flower-2",
            ["hourglass"] = "wait",
            ["merge"] = "join",
            ["octagon-alert"] = "critical",
            ["rotate-ccw"] = "reset-view",
            ["scissors"] = "split",
            ["skip-back"] = "previous",
            ["skip-forward"] = "next",
            ["trash-2"] = "remove",
            ["triangle-alert"] = "warning",
            ["undo-2"] = "restore",
            ["x"] = "close",
        };

        static readonly HashSet<string> s_Coloured = new HashSet<string>(StringComparer.Ordinal)
        {
            "ban", "check-circle", "critical", "info", "warning",
        };

        /// <summary>Other names of a glyph (<c>trash-2</c> is <c>remove</c>), as glyph_shapes.py registers them.</summary>
        public static IReadOnlyDictionary<string, string> Aliases => s_Aliases;

        /// <summary>The glyphs that carry their own colours (status), drawn untinted; the others follow the text colour.</summary>
        public static IReadOnlyCollection<string> Coloured => s_Coloured;

        /// <summary>The glyph a name is drawn with: itself, or the glyph it is another name of.</summary>
        public static string Canonical(string name) =>
            name != null && s_Aliases.TryGetValue(name, out string target) ? target : name;

        public static bool IsColoured(string name) => name != null && s_Coloured.Contains(Canonical(name));

        /// <summary>The size of glyph to draw in a square of <paramref name="pixels"/>: 16, 24, or 32 (the 64-pixel file).</summary>
        public static int SizeFor(float pixels) => pixels <= 18f ? 16 : pixels <= 27f ? 24 : 32;

        /// <summary>The picture id of a glyph's drawing at one size: <c>glyph:16/close</c>, or <c>glyph:close</c> at 32; null for no safe name.</summary>
        public static string Id(string name, int size = 32)
        {
            if (string.IsNullOrEmpty(name) || !PictureIds.IsSafeKey(name)) return null;
            return PictureIds.Glyph(size == 32 ? name : size + "/" + name);
        }

        /// <summary>Whether the packages ship the glyph of a name (or of the glyph it is another name of) at the size.</summary>
        public static bool Ships(IReadOnlyList<ModPackage> packages, string name, int size = 32)
        {
            foreach (string candidate in new[] { name, Canonical(name) })
            {
                string id = Id(candidate, size);
                if (id != null && ShippedPictures.Find(packages, PictureIds.ShippedPath(id)) != null) return true;
            }

            return false;
        }
    }
}
