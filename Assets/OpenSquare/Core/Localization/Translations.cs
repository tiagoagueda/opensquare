using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenSquare.Core.Localization
{
    /// <summary>
    /// The game's text in the player's language.
    ///
    /// The game is written in British English (en-GB), and that English text
    /// is the key (gettext style): code reads naturally, a missing translation
    /// falls back to English instead of an id, and translators see the real
    /// sentence. When the same English means two things, a context tells them
    /// apart (<see cref="TC(string, string)"/>).
    ///
    /// <code>
    /// Translations.T("New game")                                    // plain text
    /// Translations.T("Welcome to {0}", city)                        // with values
    /// Translations.TC("verb", "Load")                               // same English, other meaning
    /// Translations.N(count, "{0} household", "{0} households")      // counted text
    /// Translations.Mark("Residential zone")                         // English kept now, translated when shown
    /// </code>
    ///
    /// Translations are gettext PO files: <c>StreamingAssets/Languages/&lt;code&gt;.po</c>,
    /// a package's <c>languages/&lt;code&gt;.po</c>, then <c>&lt;persistent data&gt;/Languages</c>
    /// for community files, each later one winning. The full guide is
    /// docs/TRANSLATING.md. Main thread only.
    /// </summary>
    public static class Translations
    {
        /// <summary>The language the game is written in.</summary>
        public const string English = "en-GB";

        /// <summary>A made-up language that shows which text is translated (see <see cref="PseudoLocale"/>).</summary>
        public const string Pseudo = "qps-ploc";

        static Catalog s_Catalog = new Catalog(English, PluralRule.OneOther);
        static CultureInfo s_Culture = CultureInfo.InvariantCulture;

        /// <summary>Language code in use ("en-GB", "pt-PT"...).</summary>
        public static string Language { get; private set; } = English;

        /// <summary>Formats numbers the way the language writes them (decimal comma in pt-PT). Display only.</summary>
        public static CultureInfo Culture => s_Culture;

        /// <summary>Raised after the language changes, so open screens can re-translate.</summary>
        public static event Action Changed;

        /// <summary>Whether the made-up test language is on.</summary>
        public static bool IsPseudo => Language == Pseudo;

        // ---------- Looking up ----------

        /// <summary>The text in the current language, or <paramref name="english"/> when it has no translation.</summary>
        public static string T(string english) => Shown(s_Catalog.Get(null, english), english);

        /// <summary>Translates a format string, then fills it in (<c>{0}</c>, <c>{1:N0}</c>...).</summary>
        public static string T(string englishFormat, params object[] args) => Format(T(englishFormat), args);

        /// <summary>
        /// The text for one meaning of an English word or phrase: <c>TC("verb", "Load")</c>
        /// and <c>TC("electrical", "Load")</c> can be translated differently.
        /// </summary>
        public static string TC(string context, string english) => Shown(s_Catalog.Get(context, english), english);

        /// <summary>
        /// A package's own text (a name, a description, a tutorial step): the
        /// package's own translation first, then the shared one, then the
        /// English. Another package's files cannot change it (#821).
        /// </summary>
        public static string TP(string packageId, string english)
        {
            Catalog own = s_Catalog.Package(packageId);
            return own != null && own.TryGet(null, english, out string found) ? Shown(found, english) : T(english);
        }

        /// <summary><see cref="TP(string, string)"/> with values filled in.</summary>
        public static string TP(string packageId, string englishFormat, params object[] args) => Format(TP(packageId, englishFormat), args);

        /// <summary><see cref="TC(string, string)"/> with values filled in.</summary>
        public static string TC(string context, string englishFormat, params object[] args) => Format(TC(context, englishFormat), args);

        /// <summary>
        /// Counted text: the right plural form for <paramref name="count"/> in
        /// the current language, filled in with the count as <c>{0}</c> and
        /// <paramref name="args"/> as <c>{1}</c> onwards.
        /// <c>N(3, "{0} household", "{0} households")</c> gives "3 households".
        /// </summary>
        public static string N(long count, string englishSingular, string englishPlural, params object[] args) =>
            NC(null, count, englishSingular, englishPlural, args);

        /// <summary><see cref="N"/> with a context.</summary>
        public static string NC(string context, long count, string englishSingular, string englishPlural, params object[] args)
        {
            string form = Shown(s_Catalog.GetPlural(context, englishSingular, englishPlural, count), count == 1 ? englishSingular : englishPlural);
            var all = new object[(args?.Length ?? 0) + 1];
            all[0] = count;
            if (args != null)
            {
                Array.Copy(args, 0, all, 1, args.Length);
            }

            return Format(form, all);
        }

        /// <summary>
        /// Marks English to be translated later, when it is shown, and returns
        /// it unchanged. Use it for text kept in tables or registries
        /// (<c>Name = Translations.Mark("Traffic")</c>) so the string tools
        /// find it; members marked <see cref="LocalisedAttribute"/> do not need it.
        /// </summary>
        public static string Mark(string english) => english;

        /// <summary>Marks English with a context; show it later with <see cref="TC(string, string)"/> and the same context.</summary>
        public static string Mark(string context, string english) => english;

        /// <summary>
        /// Fills in a format string with the language's number style. A
        /// broken translation (a placeholder too many) shows the English
        /// pattern's values rather than throwing.
        /// </summary>
        public static string Format(string format, params object[] args)
        {
            if (args == null || args.Length == 0 || format == null)
            {
                return format;
            }

            try
            {
                return string.Format(s_Culture, format, args);
            }
            catch (FormatException)
            {
                var sb = new StringBuilder(format);
                foreach (object a in args)
                {
                    sb.Append(' ').Append(Convert.ToString(a, s_Culture));
                }

                return sb.ToString();
            }
        }

        static string Shown(string found, string english)
        {
            if (!IsPseudo || found == null)
            {
                return found;
            }

            return PseudoLocale.Transform(english);
        }

        // ---------- Choosing the language ----------

        /// <summary>Puts a catalog in force. <see cref="English"/> needs none.</summary>
        public static void Use(Catalog catalog)
        {
            s_Catalog = catalog ?? new Catalog(English, PluralRule.OneOther);
            Language = s_Catalog.Language.Length == 0 ? English : s_Catalog.Language;
            s_Culture = Catalog.NumberCulture(Language);
            Changed?.Invoke();
        }

        /// <summary>Uses <paramref name="table"/> (English to translation) as <paramref name="language"/>.</summary>
        public static void Use(string language, IDictionary<string, string> table)
        {
            var catalog = new Catalog(string.IsNullOrEmpty(language) ? English : language);
            if (table != null)
            {
                catalog.Merge(table);
            }

            Use(catalog);
        }

        /// <summary>
        /// Builds <paramref name="language"/> from every source that has it,
        /// in order (later sources win entry by entry). For <c>pt-BR</c>, a
        /// <c>pt.po</c> is read first and <c>pt-BR.po</c> over it, so each
        /// text falls back on its own: regional, then base language, then
        /// English. Falls back to English when no source has the language. A
        /// file that cannot be read is skipped, and a broken entry is left
        /// out (<see cref="Catalog.Merge(PoFile, List{string})"/>); both are
        /// added to <paramref name="warnings"/>.
        ///
        /// A package's files (<see cref="TranslationSource.Package"/>, #821)
        /// are untrusted and bounded (<see cref="CatalogCheck.UntrustedProblems"/>,
        /// <see cref="CatalogCheck.MaxPackageEntries"/>). They fill the
        /// package's own catalog (<see cref="Catalog.Package"/>, read by
        /// <see cref="TP(string, string)"/>), and add to the shared one only
        /// where no other source has translated the text yet; an entry flagged
        /// <c>#, override</c> replaces another's when the package is part of
        /// the game (<see cref="TranslationSource.MayOverride"/>). In English,
        /// a package's <c>en.po</c> corrects only its own text. The wording of
        /// the trust and consent prompts (<see cref="IsGuarded"/>) never comes
        /// from a package, gap or override (#1060).
        /// </summary>
        public static Catalog Build(string language, IEnumerable<TranslationSource> sources, List<string> warnings = null)
        {
            string code = LanguageCode.Normalise(language);
            var list = new List<TranslationSource>(sources ?? Array.Empty<TranslationSource>());
            if (code.Length == 0 || code == English)
            {
                var english = new Catalog(English, PluralRule.OneOther);
                var englishChain = new List<string>(LanguageCode.FallbackChain(English));
                englishChain.Reverse();
                foreach (string candidate in englishChain)
                {
                    foreach (TranslationSource source in list)
                    {
                        if (source.Package == null)
                        {
                            continue;
                        }

                        PoFile file = ReadFile(source, candidate, warnings);
                        if (file != null)
                        {
                            english.PackageOrNew(source.Package).Merge(file, warnings);
                        }
                    }
                }

                return english;
            }

            if (code == Pseudo)
            {
                return new Catalog(Pseudo, PluralRule.OneOther);
            }

            var chain = new List<string>(LanguageCode.FallbackChain(code));
            chain.Reverse(); // least specific first, so the regional file wins
            var catalog = new Catalog(code);
            bool found = false;
            var owners = new Dictionary<string, TranslationSource>(StringComparer.Ordinal);
            foreach (string candidate in chain)
            {
                foreach (TranslationSource source in list)
                {
                    PoFile file = ReadFile(source, candidate, warnings);
                    if (file == null)
                    {
                        continue;
                    }

                    found = true;
                    var broken = new List<string>();
                    List<string> set;
                    if (source.Package == null)
                    {
                        set = catalog.Merge(file, broken, null);
                    }
                    else
                    {
                        catalog.PackageOrNew(source.Package).Merge(file, null, null);
                        TranslationSource self = source;
                        set = catalog.Merge(file, broken, e =>
                            !IsGuarded(e.Id)
                            && (!catalog.Has(e.Context, e.Id)
                                || (owners.TryGetValue(e.Key, out TranslationSource owner) && owner == self)
                                || (self.MayOverride && e.Flags.Contains(OverrideFlag))),
                            useHeaders: false);
                        foreach (PoEntry e in file.Messages)
                        {
                            if (IsGuarded(e.Id)) warnings?.Add($"{source.Name}: {candidate}.po: left out for the game: \"{e.Id}\" is the game's own wording of a trust or consent prompt");
                        }
                    }

                    foreach (string key in set)
                    {
                        owners[key] = source;
                    }

                    foreach (string problem in broken)
                    {
                        warnings?.Add($"{source.Name}: {candidate}.po: left out: {problem}");
                    }
                }
            }

            return found ? catalog : new Catalog(English, PluralRule.OneOther);
        }

        /// <summary>The flag (<c>#, override</c>) with which a package's entry may replace the game's or another package's translation.</summary>
        public const string OverrideFlag = "override";

        /// <summary>
        /// Whether <paramref name="english"/> is the game's own wording of a trust or consent prompt (#1060):
        /// the C# permission card, "Trust this signer", the signature, C# and compatibility badges and
        /// their explanations. Only the shipped language files and the player's own community folder
        /// translate these; a package's file never does, not even with <c>#, override</c>, so a package
        /// cannot reword the questions that decide whether its own or another's code runs.
        /// </summary>
        public static bool IsGuarded(string english) => english != null && s_Guarded.Contains(english);

        /// <summary>The texts <see cref="IsGuarded"/> names. <c>GuardedTextsTests</c> checks that every text of the trust prompts is here.</summary>
        public static IReadOnlyCollection<string> Guarded => s_Guarded;

        static readonly HashSet<string> s_Guarded = new HashSet<string>(StringComparer.Ordinal)
        {
            // TRANSLATORS: "C# allowed": A name or label in the translations. Short text: keep the translation short too | "C# blocked": A name or label in the translations. Short text: keep the translation short too
            // The C# permission card and its badges (UI/Menu/TrustedPluginPanel.cs).
            Mark("C# allowed"), Mark("C# needs your permission"), Mark("C# blocked"), Mark("No C# code"),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("You allowed this code. It loads when a game starts."), Mark("C# code {0}: {1}"),
            Mark("This build of the game cannot load C# plugins."),
            Mark("This package runs C# code outside the sandbox. It can do anything your user account can: read and change your files, use the network and run other programs. Allow it only if you trust whoever made and signed it."),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("Signed by {0}, key {1}."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("Your permission covers exactly this code ({0}) from this signer. An update, or another signer, asks again. It takes effect when the next game starts."),
            // TRANSLATORS: A name or label in the translations. Short text: keep the translation short too
            Mark("Allow and load it"), Mark("Cancel"), Mark("Allow its C# code..."), Mark("Revoke C# permission"),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("Lua plugin {0} could not be read: {1}"),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("Lua plugin {0} has not been read yet: its permissions show when this page is opened again in a moment."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("Lua plugin {0} asks for no permissions: it can only read the city and post notifications."),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("Lua plugin {0} may ask to: {1}"),

            // TRANSLATORS: "game": A name or label in the translations. Short text: keep the translation short too | "Version {0}:": A name or label in the translations. {0} is a value | "Made for this game version ({0": A name or label in the translations. {0} is a value
            // A package's badges and their explanations (UI/Menu/PackageListItem.cs, ModCompatibility, ModVerification).
            Mark("game"), Mark("Version {0}:"), Mark("Made for this game version ({0}), with everything it needs installed."),
            // TRANSLATORS: "Checked on game version {0} on": A name or label in the translations. {0} is a value; {1} is a value | "Checked on game version {0} on": A name or label in the translations. {0} is a value; {1} is a value
            Mark("Checked on game version {0} on {1}."), Mark("Checked on game version {0} on {1}; it failed:"),
            Mark("Its manifest says it works with this game version, but it has not been checked here. \"Check\" loads its content to make sure."),
            // TRANSLATORS: "Signed: {0}": A name or label in the translations. {0} is a value | "Signed by a key you trust, and": A name or label in the translations. {0} is a value; {1} is a value
            Mark("Signed: {0}"), Mark("Signed by a key you trust, and unchanged since. Signer: {0}. Key {1}."), Mark("Signed, unknown key"),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("Unchanged since it was signed, but by a key you have not trusted. The signer calls itself {0}; anyone can use that name. Key {1}."),
            // TRANSLATORS: A name or label in the translations. Short text: keep the translation short too
            Mark("Signature broken"), Mark("Its files do not match its signature, so it may have been tampered with. It will not load."),
            // TRANSLATORS: A name or label in the translations. Short text: keep the translation short too
            Mark("Unsigned"), Mark("Nobody vouches for this package: it has no signature. Its files may have been changed by anyone who passed it on."),
            Mark("C#, not sandboxed"), Mark("C#, not sandboxed, not from a trusted signer"),
            Mark("C# code runs with full access to your computer. It is signed by a key you trust."),
            Mark("C# code runs with full access to your computer. The game runs C# only from packages signed by a key you trust."),
            // TRANSLATORS: "Compatible": A name or label in the translations. Short text: keep the translation short too | "Missing dependencies": A name or label in the translations. Short text: keep the translation short too | "Incompatible": A name or label in the translations. Short text: keep the translation short too
            Mark("Compatible"), Mark("Untested on this version"), Mark("Missing dependencies"), Mark("Incompatible"),
            // TRANSLATORS: "Verified": A name or label in the translations. Short text: keep the translation short too | "Failed check": A name or label in the translations. Short text: keep the translation short too | "Declared": A name or label in the translations. Short text: keep the translation short too
            Mark("Verified"), Mark("Failed check"), Mark("Declared"),

            // TRANSLATORS: A name or label in the translations. {0} is a value
            // Why C# code does or does not load (Core/Modding/TrustedCode.cs).
            Mark("{0} says it has C# code but lists no assemblies, so none loads."),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("{0} lists the assembly {1}, which is not in the package."),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("{0}: {1} is not a .NET assembly."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("{0}'s signature does not match its files: it may have been changed after it was signed. Its C# code will not load."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("{0} is not signed. The game runs C# code only from packages signed by a key you trust."),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("{0} is signed by a key you have not trusted ({1}). Trust its signer first, then allow its C# code."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("{0} runs C# code that is not sandboxed. It does not load until you allow it."),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value; {2} is a value
            Mark("{0} is signed by another key ({1}) than the one you allowed ({2}). Allow it again only if you trust the new signer."),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("{0}'s C# code changed since you allowed version {1}. Allow it again to load it."),

            // TRANSLATORS: A name or label in the translations. Short text: keep the translation short too
            // Trusting a signer (UI/Menu/ModsPage.cs) and what repositories say about signatures and checks (UI/Menu/RepositoryPanel.cs).
            Mark("Trust this signer"), Mark("Stop trusting"),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("Trust every package signed with key {0} ({1}). Check the key with its author first."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("Stop trusting key {0}; its packages show as signed by an unknown key."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("Signed: key {0}"),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("The repository says this package is signed with the key {0}; a download signed otherwise, or not at all, is refused."),
            Mark("The new version adds C# code, which is not sandboxed."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("Checked by {0}, whose key you have not trusted."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("Its key {0} is not one you trust, so its check does not count. Once you trust that key (\"Trust this signer\" on a package signed with it), its checks show here."),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value
            Mark("Verified by {0} on {1}"),
            // TRANSLATORS: A name or label in the translations. {0} is a value; {1} is a value; {2} is a value; {3} is a value
            Mark("{0} checked this file on game version {1} on {2} and signed the result with the key {3}."),

            // TRANSLATORS: A name or label in the translations. {0} is a value
            // Updates from git that change who signed a package or add code (Core/Modding/GitSources.cs).
            Mark("The new version adds C# code to {0}, which is not sandboxed; update it by hand with \"Update now\" if you trust it."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("The new version of {0} is not signed with the key the installed one was signed with (#361), so it may not come from the same author; it was not installed."),
            // TRANSLATORS: A name or label in the translations. {0} is a value
            Mark("The new version removes a signed package and adds {0}, which is not signed with the same key, so it may not come from the same author; it was not installed."),
        };

        // One source's file for exactly one code, parsed; a package's bounded. Null when it has none or it cannot be read.
        static PoFile ReadFile(TranslationSource source, string candidate, List<string> warnings)
        {
            string text;
            try
            {
                text = source.Read(candidate);
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                warnings?.Add($"{source.Name}: could not read {candidate}.po ({e.Message})");
                return null;
            }

            if (text == null)
            {
                return null;
            }

            PoFile file = Parsed(source, candidate, text);
            return source.Package == null ? file : Bounded(file, $"{source.Name}: {candidate}.po", warnings);
        }

        // ---------- Parsed once per session (#1030) ----------

        static readonly object s_ParsedLock = new object();
        static readonly Dictionary<string, (string Text, PoFile File)> s_Parsed = new Dictionary<string, (string, PoFile)>(StringComparer.Ordinal);
        static long s_ParsedChars;

        /// <summary>The most text kept parsed (characters, about twice that in bytes): every shipped language several times over.</summary>
        public const long MaxParsedChars = 64L << 20;

        /// <summary>How many language files were parsed this session: a file read again unchanged is not (tests and profiling).</summary>
        public static long Parses { get; private set; }

        /// <summary>
        /// A source's file for one code, parsed (#1030). The file is read each
        /// time, which is quick; parsing it is not (the game's own files are a
        /// few MB), so the parse is kept for the session and used again while
        /// the text read is the same, character for character: a language
        /// loaded again at each game start, or when a package's files come in,
        /// is parsed once. Callers only read the result. Safe across threads.
        /// </summary>
        static PoFile Parsed(TranslationSource source, string candidate, string text)
        {
            string key = source.Name + "\n" + (source.Package ?? string.Empty) + "\n" + candidate;
            lock (s_ParsedLock)
            {
                if (s_Parsed.TryGetValue(key, out (string Text, PoFile File) kept) && string.Equals(kept.Text, text, StringComparison.Ordinal))
                {
                    return kept.File;
                }
            }

            PoFile file = PoFile.Parse(TranslationSource.StripBom(text));
            lock (s_ParsedLock)
            {
                Parses++;
                if (s_Parsed.TryGetValue(key, out (string Text, PoFile File) old)) s_ParsedChars -= old.Text.Length;
                if (s_ParsedChars + text.Length > MaxParsedChars)
                {
                    s_Parsed.Clear();
                    s_ParsedChars = 0;
                }

                s_Parsed[key] = (text, file);
                s_ParsedChars += text.Length;
            }

            return file;
        }

        /// <summary>
        /// A package's file with what an untrusted file may not have left out:
        /// entries past <see cref="CatalogCheck.MaxPackageEntries"/>, and those
        /// <see cref="CatalogCheck.UntrustedProblems"/> finds wrong.
        /// </summary>
        public static PoFile Bounded(PoFile file, string where, List<string> warnings)
        {
            var kept = new PoFile();
            foreach (KeyValuePair<string, string> h in file.Headers)
            {
                kept.Headers[h.Key] = h.Value;
            }

            int count = 0;
            foreach (PoEntry e in file.Messages)
            {
                if (++count > CatalogCheck.MaxPackageEntries)
                {
                    warnings?.Add($"{where}: more than {CatalogCheck.MaxPackageEntries} entries; the rest are left out");
                    break;
                }

                List<string> problems = CatalogCheck.UntrustedProblems(e);
                if (problems.Count > 0)
                {
                    foreach (string p in problems)
                    {
                        warnings?.Add($"{where}: left out: {p}");
                    }

                    continue;
                }

                kept.Add(e);
            }

            return kept;
        }

        /// <summary>Loads and uses <paramref name="language"/> from <paramref name="sources"/>; see <see cref="Build"/>.</summary>
        public static void Load(string language, IEnumerable<TranslationSource> sources, List<string> warnings = null) =>
            Use(Build(language, sources, warnings));

        /// <summary>Loads <paramref name="language"/> from folders of PO files, later folders winning.</summary>
        public static void Load(string language, params string[] folders) => Load(language, FolderSources(folders));

        // ---------- Which languages can be chosen (#1509) ----------

        /// <summary>
        /// The share of a language's texts that must be translated before it can
        /// be chosen in the settings (#1509, Tiago, 23 December 2026). Below it the
        /// language is listed greyed, with its share on hover.
        /// </summary>
        public const double MinimumShare = 0.5;

        /// <summary>
        /// The share translated (0 to 1) of every language any source has a file
        /// for. A file's share is its translated entries (a <c>msgstr</c> in every
        /// form, not <c>#, fuzzy</c>) over the template's entries
        /// (<see cref="TranslationSource.ReadTemplate"/>, the first source that has
        /// one), or over the file's own entries when no source has a template. A
        /// language takes the best share of its files and of its base language's
        /// (a <c>pt-BR.po</c> of a few regional texts over a full <c>pt.po</c>
        /// shows Portuguese). Each file is counted once while it stays the same
        /// (<see cref="TranslationSource.Version"/>), so opening the settings
        /// reads no file that has not changed.
        /// </summary>
        public static Dictionary<string, double> Shares(IEnumerable<TranslationSource> sources)
        {
            var list = new List<TranslationSource>(sources ?? Array.Empty<TranslationSource>());
            HashSet<string> template = Template(list);
            var own = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (TranslationSource source in list)
            {
                foreach (string code in source.Languages())
                {
                    if (code.Length == 0)
                    {
                        continue;
                    }

                    FileFacts facts = Facts(source, code, template);
                    double share = facts?.Share ?? 0;
                    own[code] = own.TryGetValue(code, out double had) ? Math.Max(had, share) : share;
                }
            }

            var shares = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, double> pair in own)
            {
                double best = pair.Value;
                foreach (string parent in LanguageCode.FallbackChain(pair.Key))
                {
                    if (own.TryGetValue(parent, out double s)) best = Math.Max(best, s);
                }

                shares[pair.Key] = best;
            }

            return shares;
        }

        /// <summary>
        /// The languages that can be chosen, sorted: English, every language
        /// with at least <see cref="MinimumShare"/> translated
        /// (<see cref="Shares"/>), and <paramref name="chosen"/> when it has a
        /// file, whatever its share, so a player's language stays theirs. The
        /// made-up test language is listed only when <paramref name="includePseudo"/> is set.
        /// </summary>
        public static List<string> Available(IEnumerable<TranslationSource> sources, bool includePseudo = false, string chosen = null) =>
            AvailableFrom(Shares(sources), includePseudo, chosen);

        /// <summary><see cref="Available(IEnumerable{TranslationSource}, bool, string)"/> from shares already counted.</summary>
        public static List<string> AvailableFrom(IReadOnlyDictionary<string, double> shares, bool includePseudo = false, string chosen = null)
        {
            var codes = new SortedSet<string>(StringComparer.Ordinal) { English };
            string mine = LanguageCode.Normalise(chosen);
            foreach (KeyValuePair<string, double> pair in shares ?? new Dictionary<string, double>())
            {
                if (pair.Value >= MinimumShare || pair.Key == mine)
                {
                    codes.Add(pair.Key);
                }
            }

            if (includePseudo)
            {
                codes.Add(Pseudo);
            }

            return new List<string>(codes);
        }

        public static List<string> Available(params string[] folders) => Available(FolderSources(folders));

        /// <summary>What is kept of one source's file for one code: counted once while it stays the same.</summary>
        sealed class FileFacts
        {
            public string Version, Text;
            public HashSet<string> Template;
            public double Share;
            public string Name;
        }

        static readonly object s_FactsLock = new object();
        static readonly Dictionary<string, FileFacts> s_Facts = new Dictionary<string, FileFacts>(StringComparer.Ordinal);
        static (string Version, string Text, HashSet<string> Keys) s_Template;

        /// <summary>How many language files had their share counted this session (tests: a file unchanged is not counted again).</summary>
        public static long Counts { get; private set; }

        // One source's file for one code, counted against the template (null: against its own entries). Null when it has no file.
        static FileFacts Facts(TranslationSource source, string code, HashSet<string> template)
        {
            string key = source.Name + "\n" + (source.Package ?? string.Empty) + "\n" + code;
            string version, text;
            FileFacts kept;
            try
            {
                version = source.Version(code);
                if (version != null && version.Length == 0)
                {
                    return null;
                }

                lock (s_FactsLock)
                {
                    s_Facts.TryGetValue(key, out kept);
                }

                if (version != null && kept != null && kept.Version == version && kept.Template == template)
                {
                    return kept;
                }

                text = source.Read(code);
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                return null;
            }

            if (text == null)
            {
                return null;
            }

            if (version == null && kept != null && kept.Template == template && string.Equals(kept.Text, text, StringComparison.Ordinal))
            {
                return kept;
            }

            PoFile file = Parsed(source, code, text);
            if (source.Package != null) file = Bounded(file, source.Name, null);
            int translated, total;
            if (template != null)
            {
                translated = 0;
                foreach (string k in template)
                {
                    if (file.Entries.ContainsKey(k) || file.Plurals.ContainsKey(k)) translated++;
                }

                total = template.Count;
            }
            else
            {
                translated = file.Entries.Count + file.Plurals.Count;
                total = file.Messages.Count;
            }

            var facts = new FileFacts
            {
                Version = version,
                Text = version == null ? text : null,
                Template = template,
                Share = total == 0 ? 0 : Math.Min(1.0, translated / (double)total),
                Name = file.Headers.TryGetValue("Language-Name", out string n) && n.Length > 0 ? n : null,
            };
            lock (s_FactsLock)
            {
                Counts++;
                s_Facts[key] = facts;
            }

            return facts;
        }

        // The template's keys, from the first of the game's own sources that has one; null when none has.
        static HashSet<string> Template(List<TranslationSource> sources)
        {
            foreach (TranslationSource source in sources)
            {
                if (source.Package != null)
                {
                    continue;
                }

                string version, text;
                try
                {
                    version = source.TemplateVersion();
                    if (version != null && version.Length == 0)
                    {
                        continue;
                    }

                    lock (s_FactsLock)
                    {
                        if (version != null && s_Template.Keys != null && s_Template.Version == version)
                        {
                            return s_Template.Keys;
                        }
                    }

                    text = source.ReadTemplate();
                }
                catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
                {
                    continue;
                }

                if (text == null)
                {
                    continue;
                }

                lock (s_FactsLock)
                {
                    if (version == null && s_Template.Keys != null && string.Equals(s_Template.Text, text, StringComparison.Ordinal))
                    {
                        return s_Template.Keys;
                    }
                }

                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (PoEntry e in PoFile.Parse(TranslationSource.StripBom(text)).Messages)
                {
                    keys.Add(e.Key);
                }

                if (keys.Count == 0)
                {
                    continue;
                }

                lock (s_FactsLock)
                {
                    s_Template = (version, version == null ? text : null, keys);
                }

                return keys;
            }

            return null;
        }

        /// <summary>The language's own name, from a file's "Language-Name" header, or the code.</summary>
        public static string NativeName(string language, IEnumerable<TranslationSource> sources)
        {
            string code = LanguageCode.Normalise(language);
            if (code == English || code.Length == 0)
            {
                return "English (UK)";
            }

            if (code == Pseudo)
            {
                return "[Þšéûðö]";
            }

            string name = null;
            var list = new List<TranslationSource>(sources ?? Array.Empty<TranslationSource>());
            HashSet<string> template = Template(list);
            foreach (TranslationSource source in list)
            {
                // Counted with the share, so a name read once is not read again while its file is unchanged.
                FileFacts facts = Facts(source, code, template);
                if (facts?.Name != null)
                {
                    name = facts.Name;
                }
            }

            return name ?? code;
        }

        public static string NativeName(string language, params string[] folders) => NativeName(language, FolderSources(folders));

        static IEnumerable<TranslationSource> FolderSources(string[] folders)
        {
            foreach (string folder in folders ?? Array.Empty<string>())
            {
                yield return TranslationSource.Folder(folder);
            }
        }

#if UNITY_5_3_OR_NEWER
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
#endif
        internal static void ResetStatics()
        {
            s_Catalog = new Catalog(English, PluralRule.OneOther);
            s_Culture = CultureInfo.InvariantCulture;
            Language = English;
            Changed = null;
        }
    }
}
