using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Pictures;
using OpenSquare.Presentation.Thumbnails;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The rendered glyphs of verbs and status (issue #469). Every <see cref="IconKind"/> has a glyph id,
    /// <c>glyph:</c> and its name in lower case with dashes (<c>glyph:close</c>, <c>glyph:thumbs-up</c>); an icon
    /// drawn by name has <c>glyph:&lt;name&gt;</c>. A package that ships
    /// <c>pictures/glyph/&lt;id&gt;.png</c> (square, 64 to 512 pixels; see <see cref="ShippedPictures"/>) replaces the
    /// vector icon wherever the game draws that kind, with no change to any caller: <see cref="Icon"/> asks here
    /// and draws the Lucide icon when nothing is shipped. Shipped glyphs are drawn as they are, not tinted.
    /// </summary>
    public static class GlyphPictures
    {
        static readonly Dictionary<IconKind, string> s_Kinds = new Dictionary<IconKind, string>();

        /// <summary>The key of a kind's glyph: <c>ThumbsUp</c> is <c>thumbs-up</c>.</summary>
        public static string KeyOf(IconKind kind)
        {
            var key = new StringBuilder();
            foreach (char c in kind.ToString())
            {
                if (char.IsUpper(c) && key.Length > 0) key.Append('-');
                key.Append(char.ToLowerInvariant(c));
            }

            return key.ToString();
        }

        /// <summary>The picture id of a kind's glyph; null for <see cref="IconKind.None"/>.</summary>
        public static string IdOf(IconKind kind)
        {
            if (kind == IconKind.None) return null;
            if (!s_Kinds.TryGetValue(kind, out string id)) s_Kinds[kind] = id = PictureIds.Glyph(KeyOf(kind));
            return id;
        }

        /// <summary>The picture id of the glyph of an icon drawn by name (a Lucide or game icon); null when the name is no safe key.</summary>
        public static string IdOf(string iconName) =>
            !string.IsNullOrEmpty(iconName) && PictureIds.IsSafeKey(iconName) ? PictureIds.Glyph(iconName) : null;

        /// <summary>
        /// The shipped glyph, or null to draw the vector icon: nothing is shipped for the id, or it is still being
        /// made (<paramref name="ready"/> comes when it is), or cannot be.
        /// </summary>
        public static Texture2D Get(string id, Action<Texture2D> ready)
        {
            if (id == null || !ShippedPictures.Has(id)) return null;
            return PictureSources.Ask(id, ready, out Texture2D picture) == PictureAnswer.Ready ? picture : null;
        }
    }
}
