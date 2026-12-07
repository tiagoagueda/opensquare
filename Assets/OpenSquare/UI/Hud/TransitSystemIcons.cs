using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.UI
{
    /// <summary>
    /// A transit system's pictogram (issue #434): its <see cref="TransitSystem.Icon"/>
    /// names an <see cref="IconKind"/> in lower case with '-' ("train",
    /// "tram", "coach", "electric"), the HUD's glyph of that name. A word no
    /// icon has draws the transport one.
    /// </summary>
    public static class TransitSystemIcons
    {
        static Dictionary<string, IconKind> s_ByWord;

        /// <summary>The pictogram of the system of this number.</summary>
        public static IconKind Of(TransitMode mode) => Parse(TransitSystems.Of(mode).Icon);

        /// <summary>The icon a word names, or <see cref="IconKind.Transport"/>.</summary>
        public static IconKind Parse(string word)
        {
            if (s_ByWord == null)
            {
                var byWord = new Dictionary<string, IconKind>(StringComparer.Ordinal);
                foreach (IconKind k in (IconKind[])Enum.GetValues(typeof(IconKind)))
                {
                    byWord[TransportContent.KebabCase(k.ToString())] = k;
                }

                s_ByWord = byWord;
            }

            return word != null && s_ByWord.TryGetValue(word, out IconKind kind) && kind != IconKind.None ? kind : IconKind.Transport;
        }
    }
}
