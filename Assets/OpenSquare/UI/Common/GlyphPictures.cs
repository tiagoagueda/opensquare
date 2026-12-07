using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Pictures;
using OpenSquare.Presentation.Thumbnails;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The rendered glyphs every icon is drawn with (issue #469). A glyph has a name, the word content and code
    /// use for the icon (<c>trees</c>, <c>train-front</c>, <c>os-bridge-arch</c>), and a package ships it as
    /// <c>pictures/glyph/&lt;name&gt;.png</c> (64 pixels, drawn at 32 and up) with, for the small sizes,
    /// <c>pictures/glyph/16/&lt;name&gt;.png</c> and <c>pictures/glyph/24/&lt;name&gt;.png</c> (the 16- and 24-pixel
    /// drawings blown up to 64 and 72 with no smoothing, so they are drawn pixel for pixel). The game's own are in
    /// core.pictures, rendered by Tools/assets/render_pictures.py.
    /// <para>
    /// An <see cref="IconKind"/> looks first for a glyph of its own key (<c>glyph:thumbs-up</c>), so a package may
    /// restyle one kind, then for its name in <see cref="Icon.Glyphs"/>. A few names are other names of one glyph
    /// (<see cref="Aliases"/>: <c>trash-2</c> is <c>remove</c>), and a kind's word used as a name (<c>transport</c>)
    /// is that kind's glyph. A name no package ships draws <see cref="Fallback"/>.
    /// Glyphs are white shapes with a dark rim, tinted by the element's text colour so they follow its state;
    /// the few whose meaning is their colour (<see cref="Coloured"/>) are drawn as they are.
    /// </para>
    /// </summary>
    public static class GlyphPictures
    {
        /// <summary>The glyph a name the game ships no glyph of is drawn with.</summary>
        public const string Fallback = GlyphNames.Fallback;

        /// <summary>Other names of a glyph (<see cref="GlyphNames.Aliases"/>).</summary>
        public static IReadOnlyDictionary<string, string> Aliases => GlyphNames.Aliases;

        /// <summary>The glyphs that carry their own colours (status), drawn untinted.</summary>
        public static IReadOnlyCollection<string> Coloured => GlyphNames.Coloured;

        static readonly Dictionary<IconKind, string> s_Kinds = new Dictionary<IconKind, string>();
        static Dictionary<string, IconKind> s_ByKey;

        /// <summary>The kind whose key is <paramref name="key"/> (<c>thumbs-up</c>), so content may name a kind by its word.</summary>
        public static bool TryKindOf(string key, out IconKind kind)
        {
            if (s_ByKey == null)
            {
                var byKey = new Dictionary<string, IconKind>(StringComparer.Ordinal);
                foreach (IconKind k in Enum.GetValues(typeof(IconKind)))
                {
                    if (k != IconKind.None) byKey[KeyOf(k)] = k;
                }

                s_ByKey = byKey;
            }

            kind = IconKind.None;
            return key != null && s_ByKey.TryGetValue(key, out kind);
        }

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

        /// <summary>The picture id of a kind's own glyph; null for <see cref="IconKind.None"/>.</summary>
        public static string IdOf(IconKind kind)
        {
            if (kind == IconKind.None) return null;
            if (!s_Kinds.TryGetValue(kind, out string id)) s_Kinds[kind] = id = PictureIds.Glyph(KeyOf(kind));
            return id;
        }

        /// <summary>The picture id of the glyph of a name; null when the name is no safe key.</summary>
        public static string IdOf(string iconName) =>
            !string.IsNullOrEmpty(iconName) && PictureIds.IsSafeKey(iconName) ? PictureIds.Glyph(iconName) : null;

        /// <summary>The glyph name a kind is drawn with when there is no glyph of its own key.</summary>
        public static string NameOf(IconKind kind) =>
            kind == IconKind.None ? null : Icon.Glyphs.TryGetValue(kind, out string name) ? name : KeyOf(kind);

        /// <summary>The name of the glyph a name is drawn with: itself, or the glyph it is another name of.</summary>
        public static string Canonical(string name) => GlyphNames.Canonical(name);

        public static bool IsColoured(string name) => GlyphNames.IsColoured(name);

        /// <summary>The size of glyph to draw in a square of <paramref name="pixels"/>: 16, 24, or 32 (the 64-pixel file).</summary>
        public static int SizeFor(float pixels) => GlyphNames.SizeFor(pixels);

        /// <summary>The id of a glyph's drawing at one size: <c>glyph:16/close</c>, or the plain id at 32.</summary>
        public static string SizedId(string name, int size) => GlyphNames.Id(name, size);

        /// <summary>The glyph names to look for, in order, for a kind (name null) or a name.</summary>
        public static IEnumerable<string> Candidates(IconKind kind, string name)
        {
            if (name == null && kind != IconKind.None)
            {
                yield return KeyOf(kind);
                name = NameOf(kind);
            }

            if (name == null) yield break;
            yield return name;
            string canonical = Canonical(name);
            if (canonical != name) yield return canonical;
            // A kind's word used as a name ("transport", "electric"): the kind's glyph.
            if (kind == IconKind.None && TryKindOf(name, out IconKind named))
            {
                string kindName = NameOf(named);
                if (kindName != null && kindName != name)
                {
                    yield return kindName;
                    string kindCanonical = Canonical(kindName);
                    if (kindCanonical != kindName) yield return kindCanonical;
                }
            }
        }

        /// <summary>
        /// The name of the first glyph the packages ship for a kind (name null) or a name, or null: then
        /// <see cref="Icon"/> draws <see cref="Fallback"/> for a name and nothing for a kind.
        /// </summary>
        public static string Shipped(IconKind kind, string name)
        {
            foreach (string candidate in Candidates(kind, name))
            {
                string id = IdOf(candidate);
                if (id != null && ShippedPictures.Has(id)) return candidate;
            }

            return null;
        }

        /// <summary>Whether a package ships a glyph for the name (or for the glyph it is another name of).</summary>
        public static bool Has(string name) => Shipped(IconKind.None, name) != null;

        /// <summary>
        /// A shipped glyph's picture at the size (16, 24 or 32), else its 64-pixel drawing: null while it is
        /// being made (<paramref name="ready"/> comes when it is) or when it cannot be.
        /// </summary>
        public static Texture2D Get(string name, int size, Action<Texture2D> ready)
        {
            string id = SizedId(name, size);
            if (id == null || !ShippedPictures.Has(id)) id = IdOf(name);
            return Get(id, ready);
        }

        /// <summary>The shipped picture of a glyph id, or null when nothing is shipped or it is not ready yet.</summary>
        public static Texture2D Get(string id, Action<Texture2D> ready)
        {
            if (id == null || !ShippedPictures.Has(id)) return null;
            return PictureSources.Ask(id, ready, out Texture2D picture) == PictureAnswer.Ready ? picture : null;
        }
    }
}
