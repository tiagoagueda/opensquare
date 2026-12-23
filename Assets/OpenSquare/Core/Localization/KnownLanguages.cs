using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Localization
{
    /// <summary>One language of the settings' dropdown.</summary>
    public readonly struct LanguageChoice
    {
        public readonly string Code, Name;

        /// <summary>The game has enough of a translation for it (<see cref="Translations.MinimumShare"/>), or it is the one in use, so it can be chosen.</summary>
        public readonly bool Available;

        /// <summary>The share of its texts translated (0 to 1, <see cref="Translations.Shares"/>), or -1 when it has no file or is English.</summary>
        public readonly double Share;

        public LanguageChoice(string code, string name, bool available, double share = -1)
        {
            Code = code;
            Name = name;
            Available = available;
            Share = share;
        }
    }

    /// <summary>
    /// The widely spoken languages the settings list even with no translation
    /// installed, greyed (issue #832), so a player sees what could be
    /// translated. Each is named in its own language where it is written in the
    /// Latin, Greek or Cyrillic alphabet, and in English otherwise: the
    /// interface's font may not draw the other scripts (#775).
    /// </summary>
    public static class KnownLanguages
    {
        static readonly (string Code, string Name)[] s_All =
        {
            ("ar", "Arabic"), ("bn", "Bengali"), ("ca", "Català"), ("cs", "Čeština"), ("da", "Dansk"), ("de", "Deutsch"),
            ("el", "Ελληνικά"), ("es", "Español"), ("fa", "Persian"), ("fi", "Suomi"), ("fr", "Français"), ("he", "Hebrew"),
            ("hi", "Hindi"), ("hu", "Magyar"), ("id", "Bahasa Indonesia"), ("it", "Italiano"), ("ja", "Japanese"),
            ("ko", "Korean"), ("nb", "Norsk bokmål"), ("nl", "Nederlands"), ("pl", "Polski"), ("pt-BR", "Português (Brasil)"),
            ("pt-PT", "Português (Portugal)"), ("ro", "Română"), ("ru", "Русский"), ("sv", "Svenska"), ("th", "Thai"),
            ("tr", "Türkçe"), ("uk", "Українська"), ("vi", "Tiếng Việt"), ("zh-Hans", "Chinese (simplified)"),
            ("zh-Hant", "Chinese (traditional)"),
        };

        /// <summary>
        /// The dropdown's list: first the languages that can be chosen
        /// (<paramref name="available"/>, in its order, named by
        /// <paramref name="nameOf"/>), then, greyed and sorted by name, those
        /// with a file too little translated (in <paramref name="shares"/> but
        /// not available, #1509) and the other known ones. A translation for a
        /// bare language (<c>pt</c>) serves all its regions, so those are not
        /// listed as missing. A language with a file carries its share.
        /// </summary>
        public static List<LanguageChoice> Choices(IReadOnlyList<string> available, Func<string, string> nameOf,
            IReadOnlyDictionary<string, double> shares = null)
        {
            var list = new List<LanguageChoice>();
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            double ShareOf(string code) => shares != null && shares.TryGetValue(code, out double s) ? s : -1;
            string NameOf(string code)
            {
                // A file without a Language-Name header is named by its code; a known language has a better name.
                string name = nameOf(code);
                return name == code ? KnownName(code) ?? name : name;
            }

            foreach (string code in available ?? Array.Empty<string>())
            {
                if (have.Add(code)) list.Add(new LanguageChoice(code, NameOf(code), true, ShareOf(code)));
            }

            var greyed = new List<LanguageChoice>();
            if (shares != null)
            {
                var codes = new List<string>(shares.Keys);
                codes.Sort(StringComparer.Ordinal);
                foreach (string code in codes)
                {
                    if (have.Add(code)) greyed.Add(new LanguageChoice(code, NameOf(code), false, shares[code]));
                }
            }

            var missing = new List<LanguageChoice>();
            foreach ((string code, string name) in s_All)
            {
                int dash = code.IndexOf('-');
                if (!have.Contains(code) && !(dash > 0 && have.Contains(code.Substring(0, dash))))
                {
                    missing.Add(new LanguageChoice(code, name, false));
                }
            }

            missing.AddRange(greyed);
            missing.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.InvariantCulture));
            list.AddRange(missing);
            return list;
        }

        static string KnownName(string code)
        {
            foreach ((string c, string name) in s_All)
            {
                if (c == code) return name;
            }

            return null;
        }
    }
}
