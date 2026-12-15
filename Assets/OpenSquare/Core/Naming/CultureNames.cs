using System;
using System.Collections.Generic;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Naming
{
    /// <summary>
    /// The parts one culture's names are built from (issue #774): data from a
    /// package's <c>names/*.toml</c> (docs/MODDING.md "Names per culture"). A culture
    /// names people, firms and districts; each kind has its own patterns over shared
    /// parts, as a street name style has (<see cref="StreetNameStyle"/>), so a culture
    /// can put the family name first, keep a masculine and a feminine list apart, or
    /// build a firm from a surname and a trade. A kind the file leaves out falls back
    /// on the neutral culture's.
    /// </summary>
    public sealed class CultureNameStyle
    {
        /// <summary>The culture's id, lower case ("pt", "ja", "us"); empty for the neutral one every other culture falls back on.</summary>
        public string Culture { get; private set; } = string.Empty;

        readonly Dictionary<string, CityNameStyle> m_Kinds = new Dictionary<string, CityNameStyle>(StringComparer.Ordinal);

        /// <summary>The kinds the file names patterns for.</summary>
        public IEnumerable<string> Kinds => m_Kinds.Keys;

        /// <summary>The patterns of a kind; null when the file has none.</summary>
        public CityNameStyle For(string kind) => m_Kinds.TryGetValue(kind ?? string.Empty, out CityNameStyle style) ? style : null;

        /// <summary>Reads one file's text; null, with the reason in <paramref name="errors"/>, when it is not sound.</summary>
        public static CultureNameStyle Parse(string where, string text, List<string> errors)
        {
            CultureNameStyle Fail(string why)
            {
                errors?.Add($"{where}: {why}");
                return null;
            }

            Dictionary<string, object> root;
            try
            {
                root = TomlLite.Parse(text);
            }
            catch (TomlLite.ParseException e)
            {
                return Fail(e.Message);
            }

            var style = new CultureNameStyle();
            if (root.TryGetValue("culture", out object culture))
            {
                if (!(culture is string id) || id.Length > 40) return Fail("'culture' must be a text such as \"pt\" or \"ja\"");
                style.Culture = id.Trim().ToLowerInvariant();
            }

            Dictionary<string, string[]> parts = CityNameStyle.Parts(root, out string bad);
            if (bad != null) return Fail(bad);
            string[] taken = Array.Empty<string>();
            if (root.TryGetValue("taken", out object t))
            {
                if (!(CityNameStyle.Strings(t) is string[] list)) return Fail("'taken' must be a list of names");
                taken = list;
            }

            if (!(root.TryGetValue("patterns", out object p) && p is Dictionary<string, object> kinds))
            {
                return Fail("[patterns] must be a table of lists by kind of name: person, firm or district");
            }

            foreach (KeyValuePair<string, object> kind in kinds)
            {
                if (Array.IndexOf(CultureNameCatalog.Kinds, kind.Key) < 0)
                {
                    return Fail($"[patterns] has the kind '{kind.Key}'; the kinds are {string.Join(", ", CultureNameCatalog.Kinds)}");
                }

                if (!(CityNameStyle.Strings(kind.Value) is string[] patterns) || patterns.Length == 0)
                {
                    return Fail($"patterns of '{kind.Key}' must be a list of texts");
                }

                CityNameStyle built = CityNameStyle.Build(where, string.Empty, patterns, parts, taken, realPlaces: false, errors);
                if (built == null) return null;
                style.m_Kinds[kind.Key] = built;
            }

            if (style.m_Kinds.Count == 0) return Fail("[patterns] must have at least one kind");
            return style;
        }
    }

    /// <summary>
    /// Names of people, firms and districts (issue #774): the loaded packages'
    /// cultures and the generator. A name follows from the world seed and a key (a
    /// household's, a firm's, a district's id), so every machine gives the same one;
    /// it is built in the style of the region's culture, else the neutral one. A seed
    /// and a key give the same name on every machine. Display only: the simulation never
    /// reads a name.
    /// </summary>
    public sealed class CultureNameCatalog
    {
        public const string Folder = "names/";

        /// <summary>The kinds of name a culture may give patterns for.</summary>
        public const string Person = "person", Firm = "firm", District = "district";

        public static readonly string[] Kinds = { Person, Firm, District };

        readonly Dictionary<string, CultureNameStyle> m_ByCulture = new Dictionary<string, CultureNameStyle>(StringComparer.Ordinal);

        /// <summary>The running game's cultures; empty until its packages are loaded.</summary>
        public static CultureNameCatalog Current { get; set; } = new CultureNameCatalog();

        public int Count => m_ByCulture.Count;

        /// <summary>The ids of the cultures there are (the neutral one as "").</summary>
        public IEnumerable<string> Cultures => m_ByCulture.Keys;

        /// <summary>Adds a culture, replacing the one with its id.</summary>
        public void Add(CultureNameStyle style)
        {
            if (style != null) m_ByCulture[style.Culture] = style;
        }

        /// <summary>Every <c>names/*.toml</c> of the packages in load order: a later package's file for a culture replaces that culture's.</summary>
        public static CultureNameCatalog Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            var catalog = new CultureNameCatalog();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in package.ListFiles())
                {
                    if (!path.StartsWith(Folder, StringComparison.Ordinal) || !path.EndsWith(".toml", StringComparison.Ordinal)) continue;
                    catalog.Add(CultureNameStyle.Parse($"{package.Id}: {path}", package.ReadText(path), errors));
                }
            }

            return catalog;
        }

        /// <summary>
        /// A culture's style: the culture itself, else the language before a '-' ("pt" for
        /// "pt-br"), else the neutral one; null when none is loaded.
        /// </summary>
        public CultureNameStyle StyleFor(string culture)
        {
            culture = (culture ?? string.Empty).Trim().ToLowerInvariant();
            if (m_ByCulture.TryGetValue(culture, out CultureNameStyle style)) return style;
            int dash = culture.IndexOf('-');
            if (dash > 0 && m_ByCulture.TryGetValue(culture.Substring(0, dash), out style)) return style;
            return m_ByCulture.TryGetValue(string.Empty, out style) ? style : null;
        }

        /// <summary>
        /// The patterns for a kind in a culture: its own, else the neutral culture's.
        /// Null when neither has the kind.
        /// </summary>
        CityNameStyle PatternsFor(string culture, string kind)
        {
            CityNameStyle own = StyleFor(culture)?.For(kind);
            if (own != null) return own;
            return m_ByCulture.TryGetValue(string.Empty, out CultureNameStyle neutral) ? neutral.For(kind) : null;
        }

        /// <summary>
        /// The name a key gets: from the world seed and the key (a household's, a firm's
        /// or a district's id), in a culture's style for a kind, never one of
        /// <paramref name="inUse"/> while the culture has others. Empty when no
        /// patterns are loaded for the kind.
        /// </summary>
        public string Generate(string culture, string kind, uint seed, ulong key, ICollection<string> inUse = null)
        {
            CityNameStyle style = PatternsFor(culture, kind);
            if (style == null) return string.Empty;
            // Each kind walks its own order, so a firm and a district of the same id are not built alike.
            uint kindSeed = seed ^ StableHash(kind ?? Person);
            return CityNameCatalog.Pick(style, kindSeed, key, inUse);
        }

        /// <summary>FNV-1a of a text, the same on every machine (string.GetHashCode is not).</summary>
        static uint StableHash(string text)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char c in text) h = (h ^ c) * 16777619;
                return h;
            }
        }
    }
}
