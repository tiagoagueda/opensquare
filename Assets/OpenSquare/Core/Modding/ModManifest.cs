using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace OpenSquare.Core.Modding
{
    /// <summary>What a package contains. Decides how the mod manager labels it.</summary>
    [Flags]
    public enum ModKind
    {
        None = 0,
        /// <summary>Data and art only: buildings, road types, props.</summary>
        Assets = 1,
        /// <summary>Sandboxed Lua scripts (rulesets, scenario goals, plugins).</summary>
        Lua = 2,
        /// <summary>Unsandboxed C# assemblies. Trusted plugins only.</summary>
        CSharp = 4,
    }

    /// <summary>
    /// The <c>manifest.toml</c> at the root of every package. Example:
    /// <code>
    /// id = "tiago.lisbon-metro-stations"
    /// name = "Lisbon metro stations"
    /// version = "1.2.0"
    /// game = "&gt;=0.4, &lt;0.6"
    /// api = "1"
    /// kind = ["assets", "lua"]
    /// category = "transport"
    /// thumbnail = "thumbnail.png"
    /// rulesets = ["rulesets/portugal.lua"]
    /// scenarios = ["scenarios/river-town.lua"]
    /// governance = ["governance/portugal.lua"]
    /// policies = ["policies/transport.lua"]
    /// plugins = ["plugins/hello.lua"]
    /// roads = ["roads/presets.toml"]
    /// blueprints = ["blueprints"]       # issue #688: blueprint files, or folders of them
    /// parallel_templates = ["parallel"]  # issue #708: parallel-network templates, files or folders of them
    /// assemblies = ["bin/Heavy.dll"]   # trusted C# plugin code (#368); implies kind csharp
    ///
    /// [dependencies]
    /// "core.rail" = "&gt;=1.0"
    ///
    /// [conflicts]
    /// "other.metro-overhaul" = "*"
    /// </code>
    /// A package that takes over the assets of an older one says so with
    /// <c>replaces = ["tiago.old-stations"]</c> (#921): a save that placed
    /// <c>tiago.old-stations/x</c> finds <c>x</c> in this package when the old
    /// one is not loaded (<see cref="Assets.AssetCatalog"/>).
    /// There is no achievements flag: each achievement declares which kinds
    /// of packages it allows (see <see cref="ModResolution.ModdedKinds"/>).
    /// A package defines achievements in TOML files listed under
    /// <c>achievements = ["achievements/city.toml"]</c> (docs/ACHIEVEMENTS.md),
    /// and tutorials, one per file, under <c>tutorials = ["tutorials/first-town.toml"]</c>
    /// (docs/TUTORIALS.md), and game guide pages, one per file, under <c>guide = ["guide/budget.toml"]</c>
    /// (docs/GUIDE.md).
    /// </summary>
    public sealed class ModManifest
    {
        public const string FileName = "manifest.toml";

        /// <summary>Ids of the game's own packages start with this.</summary>
        public const string CorePrefix = "core.";

        /// <summary>
        /// Ends with <c>\z</c>, not <c>$</c>: <c>$</c> also matches before a final line break, and an id
        /// ends up on one line of a save's package list (#1068).
        /// </summary>
        static readonly Regex s_IdPattern = new Regex("^[a-z0-9][a-z0-9_-]*(\\.[a-z0-9][a-z0-9_-]*)+\\z", RegexOptions.CultureInvariant);

        /// <summary>Most characters of a manifest.toml; a real one is a few kilobytes (#1068).</summary>
        public const int MaxTextLength = 128 * 1024;

        /// <summary>Most entries in any one list of the manifest (assemblies, rulesets, plugins...) (#1068).</summary>
        public const int MaxListEntries = 4096;

        public string Id { get; private set; }
        public string Name { get; private set; }
        public SemVersion Version { get; private set; }
        /// <summary>Game versions this package works with.</summary>
        public VersionRange Game { get; private set; } = VersionRange.Any;
        /// <summary>Plugin API version its scripts target; empty for asset-only packages.</summary>
        public string Api { get; private set; } = string.Empty;
        public ModKind Kind { get; private set; } = ModKind.Assets;
        public IReadOnlyDictionary<string, VersionRange> Dependencies => m_Dependencies;
        public IReadOnlyDictionary<string, VersionRange> Conflicts => m_Conflicts;
        /// <summary>
        /// Packages whose assets this one takes over (<c>replaces</c>, #921), in
        /// the manifest's order: a save's <c>old/asset</c> finds this package's
        /// <c>asset</c> when <c>old</c> is not loaded. See <see cref="Assets.AssetCatalog"/>.
        /// </summary>
        public IReadOnlyList<string> Replaces => m_Replaces;
        /// <summary>Lua ruleset files inside the package (paths relative to its root).</summary>
        public IReadOnlyList<string> Rulesets => m_Rulesets;
        /// <summary>Lua scenario files inside the package (paths relative to its root).</summary>
        public IReadOnlyList<string> Scenarios => m_Scenarios;
        /// <summary>Lua government hierarchy files inside the package (paths relative to its root). See docs/GOVERNANCE.md.</summary>
        public IReadOnlyList<string> Governance => m_Governance;
        /// <summary>Lua policy definition files inside the package (paths relative to its root). See docs/POLITICS.md ("Policies").</summary>
        public IReadOnlyList<string> Policies => m_Policies;
        /// <summary>TOML achievement files inside the package (paths relative to its root). See docs/ACHIEVEMENTS.md.</summary>
        public IReadOnlyList<string> Achievements => m_Achievements;
        /// <summary>TOML tutorial files inside the package (paths relative to its root), one tutorial each. See docs/TUTORIALS.md.</summary>
        public IReadOnlyList<string> Tutorials => m_Tutorials;
        /// <summary>TOML career files inside the package (paths relative to its root): the steps of a career game. See docs/RULESETS.md ("Features").</summary>
        public IReadOnlyList<string> Career => m_Career;
        /// <summary>TOML game guide page files inside the package (paths relative to its root), one page each. See docs/GUIDE.md.</summary>
        public IReadOnlyList<string> Guide => m_Guide;
        /// <summary>General Lua plugin files inside the package (paths relative to its root), run in load order. See docs/MODDING.md ("Plugins").</summary>
        public IReadOnlyList<string> Plugins => m_Plugins;
        /// <summary>TOML road and railway preset files inside the package (paths relative to its root). See docs/MODDING.md ("Road and rail presets").</summary>
        public IReadOnlyList<string> Roads => m_Roads;

        /// <summary>
        /// Blueprint files (issue #688, docs/MODDING.md "Blueprint files"): each a <c>.json</c>
        /// file, or a folder whose <c>.json</c> files are all blueprints.
        /// </summary>
        public IReadOnlyList<string> Blueprints => m_Blueprints;

        /// <summary>
        /// Parallel-network templates (issue #708, docs/MODDING.md "Parallel template files"): each a
        /// <c>.json</c> file, or a folder whose <c>.json</c> files are all templates.
        /// </summary>
        public IReadOnlyList<string> ParallelTemplatePaths => m_ParallelTemplates;
        /// <summary>C# assemblies of a trusted plugin (<c>assemblies</c>, paths relative to its root), loaded in this order once the player allows them. See <see cref="TrustedCode"/> and docs/MODDING.md ("Trusted C# plugins").</summary>
        public IReadOnlyList<string> Assemblies => m_Assemblies;
        public string Description { get; private set; } = string.Empty;
        public string Author { get; private set; } = string.Empty;
        /// <summary>The listing picture (<c>thumbnail</c>), a path inside the package; empty when it has none. See <see cref="ModThumbnail"/>.</summary>
        public string Thumbnail { get; private set; } = string.Empty;
        /// <summary>
        /// The country or region the package's assets are made for (<c>country</c>, #919): an ISO 3166
        /// code such as "US", or a region of the rail rules such as "north_america"; empty when it does not say.
        /// The asset checks hold its vehicles to that place's limits (see RailRules.MaxAxleTonnes).
        /// </summary>
        public string Country { get; private set; } = string.Empty;
        /// <summary>Declared categories (<c>category</c>), the main one first; empty when the package does not say. Use <see cref="ModCategories.Of"/> to fall back on inference.</summary>
        public IReadOnlyList<ModCategory> Categories { get; private set; } = Array.Empty<ModCategory>();

        /// <summary>Every key of the manifest, including ones this version of the game does not know.</summary>
        public IReadOnlyDictionary<string, object> Raw { get; private set; }

        public bool IsCore => Id.StartsWith(CorePrefix, StringComparison.Ordinal);

        /// <summary>Most packages one <c>[dependencies]</c> or <c>[conflicts]</c> table may name (#516).</summary>
        public const int MaxRelations = 256;

        readonly Dictionary<string, VersionRange> m_Dependencies = new Dictionary<string, VersionRange>(StringComparer.Ordinal);
        readonly Dictionary<string, VersionRange> m_Conflicts = new Dictionary<string, VersionRange>(StringComparer.Ordinal);
        readonly List<string> m_Rulesets = new List<string>();
        readonly List<string> m_Scenarios = new List<string>();
        readonly List<string> m_Governance = new List<string>();
        readonly List<string> m_Policies = new List<string>();
        readonly List<string> m_Achievements = new List<string>();
        readonly List<string> m_Tutorials = new List<string>();
        readonly List<string> m_Career = new List<string>();
        readonly List<string> m_Guide = new List<string>();
        readonly List<string> m_Plugins = new List<string>();
        readonly List<string> m_Roads = new List<string>();
        readonly List<string> m_Blueprints = new List<string>();
        readonly List<string> m_ParallelTemplates = new List<string>();
        readonly List<string> m_Assemblies = new List<string>();
        readonly List<string> m_Replaces = new List<string>();

        /// <summary>The manifest key of <see cref="Replaces"/>.</summary>
        public const string ReplacesKey = "replaces";

        ModManifest()
        {
        }

        public static bool IsValidId(string id) => id != null && id.Length <= 128 && s_IdPattern.IsMatch(id);

        public override string ToString() => $"{Id} {Version}";

        public static ModManifest Parse(string tomlText)
        {
            if (tomlText != null && tomlText.Length > MaxTextLength)
            {
                throw new ModException($"{FileName} is larger than {MaxTextLength / 1024} KB");
            }

            Dictionary<string, object> toml;
            try
            {
                toml = TomlLite.Parse(tomlText);
            }
            catch (TomlLite.ParseException e)
            {
                throw new ModException($"{FileName}: {e.Message}");
            }

            var m = new ModManifest { Raw = toml };

            m.Id = RequireString(toml, "id");
            if (!IsValidId(m.Id))
            {
                throw new ModException($"'{m.Id}' is not a valid package id: use lower-case reverse-name style, such as \"yourname.my-buildings\"");
            }

            m.Name = OptionalString(toml, "name") ?? m.Id;
            m.Description = OptionalString(toml, "description") ?? string.Empty;
            m.Author = OptionalString(toml, "author") ?? string.Empty;
            m.Country = (OptionalString(toml, "country") ?? string.Empty).Trim();
            string thumbnail = OptionalString(toml, ModThumbnail.ManifestKey);
            if (!string.IsNullOrWhiteSpace(thumbnail))
            {
                m.Thumbnail = ModPaths.Normalise(thumbnail);
                if (!ModThumbnail.IsImagePath(m.Thumbnail))
                {
                    throw new ModException($"{m.Id}: thumbnail '{thumbnail}' must be a .png or .jpg picture");
                }
            }

            if (toml.TryGetValue(ModCategories.ManifestKey, out object category))
            {
                var categories = new List<ModCategory>();
                foreach (string c in StringList(m.Id, ModCategories.ManifestKey, category))
                {
                    ModCategory parsed = ModCategories.Parse(m.Id, c);
                    if (!categories.Contains(parsed)) categories.Add(parsed);
                }

                m.Categories = categories;
            }

            string version = RequireString(toml, "version");
            if (!SemVersion.TryParse(version, out SemVersion v))
            {
                throw new ModException($"{m.Id}: version '{version}' is not a semantic version such as \"1.2.0\"");
            }

            m.Version = v;
            m.Game = ParseRange(m.Id, "game", OptionalString(toml, "game") ?? "*");
            m.Api = OptionalString(toml, "api") ?? string.Empty;

            if (toml.TryGetValue("kind", out object kindValue))
            {
                m.Kind = ModKind.None;
                foreach (string k in StringList(m.Id, "kind", kindValue))
                {
                    switch (k)
                    {
                        case "assets": m.Kind |= ModKind.Assets; break;
                        case "lua": m.Kind |= ModKind.Lua; break;
                        case "csharp": m.Kind |= ModKind.CSharp; break;
                        default: throw new ModException($"{m.Id}: unknown kind '{k}' (expected assets, lua or csharp)");
                    }
                }
            }

            // C# assemblies of a trusted plugin (#368, TrustedCode). Listing any makes the package a C# one,
            // whatever "kind" says, so the mod manager always marks it and asks before loading it.
            if (toml.TryGetValue(TrustedCode.ManifestKey, out object assemblies))
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string path in StringList(m.Id, TrustedCode.ManifestKey, assemblies))
                {
                    string p = ModPaths.Normalise(path);
                    if (!p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new ModException($"{m.Id}: assembly '{path}' must be a .dll file");
                    }

                    if (seen.Add(p)) m.m_Assemblies.Add(p);
                }

                if (m.m_Assemblies.Count > 0) m.Kind |= ModKind.CSharp;
            }

            if (toml.TryGetValue("rulesets", out object rulesets))
            {
                foreach (string path in StringList(m.Id, "rulesets", rulesets))
                {
                    m.m_Rulesets.Add(ModPaths.Normalise(path));
                }
            }

            if (toml.TryGetValue("scenarios", out object scenarios))
            {
                foreach (string path in StringList(m.Id, "scenarios", scenarios))
                {
                    m.m_Scenarios.Add(ModPaths.Normalise(path));
                }
            }

            if (toml.TryGetValue("governance", out object governance))
            {
                foreach (string path in StringList(m.Id, "governance", governance))
                {
                    m.m_Governance.Add(ModPaths.Normalise(path));
                }
            }

            if (toml.TryGetValue("policies", out object policies))
            {
                foreach (string path in StringList(m.Id, "policies", policies))
                {
                    m.m_Policies.Add(ModPaths.Normalise(path));
                }
            }

            if (toml.TryGetValue("achievements", out object achievements))
            {
                foreach (string path in StringList(m.Id, "achievements", achievements))
                {
                    m.m_Achievements.Add(ModPaths.Normalise(path));
                }
            }

            if (toml.TryGetValue("tutorials", out object tutorials))
            {
                foreach (string path in StringList(m.Id, "tutorials", tutorials))
                {
                    m.m_Tutorials.Add(ModPaths.Normalise(path));
                }
            }

            if (toml.TryGetValue("career", out object career))
            {
                foreach (string path in StringList(m.Id, "career", career))
                {
                    m.m_Career.Add(ModPaths.Normalise(path));
                }
            }

            if (toml.TryGetValue("guide", out object guide))
            {
                foreach (string path in StringList(m.Id, "guide", guide))
                {
                    m.m_Guide.Add(ModPaths.Normalise(path));
                }
            }

            if (toml.TryGetValue("plugins", out object plugins))
            {
                foreach (string path in StringList(m.Id, "plugins", plugins))
                {
                    m.m_Plugins.Add(ModPaths.Normalise(path));
                }
            }

            if (toml.TryGetValue("roads", out object roads))
            {
                foreach (string path in StringList(m.Id, "roads", roads))
                {
                    m.m_Roads.Add(ModPaths.Normalise(path));
                }
            }

            // Blueprints (issue #688): files or folders of them.
            if (toml.TryGetValue("blueprints", out object blueprints))
            {
                foreach (string path in StringList(m.Id, "blueprints", blueprints))
                {
                    m.m_Blueprints.Add(ModPaths.Normalise(path.TrimEnd('/')));
                }
            }

            // Parallel-network templates (issue #708): files or folders of them.
            if (toml.TryGetValue("parallel_templates", out object templates))
            {
                foreach (string path in StringList(m.Id, "parallel_templates", templates))
                {
                    m.m_ParallelTemplates.Add(ModPaths.Normalise(path.TrimEnd('/')));
                }
            }

            ReadRanges(m, toml, "dependencies", m.m_Dependencies);
            ReadRanges(m, toml, "conflicts", m.m_Conflicts);
            if (m.m_Dependencies.ContainsKey(m.Id))
            {
                throw new ModException($"{m.Id} depends on itself");
            }

            ReadReplaces(m, toml);

            return m;
        }

        /// <summary>
        /// <c>replaces</c>: valid package ids, never the package itself, and a
        /// <c>core.*</c> id only when the package is itself one of the game's own.
        /// </summary>
        static void ReadReplaces(ModManifest m, Dictionary<string, object> toml)
        {
            if (!toml.TryGetValue(ReplacesKey, out object value))
            {
                return;
            }

            foreach (string old in StringList(m.Id, ReplacesKey, value))
            {
                if (!IsValidId(old))
                {
                    throw new ModException($"{m.Id}: '{old}' in {ReplacesKey} is not a valid package id");
                }

                if (old == m.Id)
                {
                    throw new ModException($"{m.Id} replaces itself");
                }

                if (old.StartsWith(CorePrefix, StringComparison.Ordinal) && !m.IsCore)
                {
                    throw new ModException($"{m.Id}: only the game's own packages may replace {old}");
                }

                if (!m.m_Replaces.Contains(old)) m.m_Replaces.Add(old);
                if (m.m_Replaces.Count > MaxRelations)
                {
                    throw new ModException($"{m.Id}: {ReplacesKey} lists more than {MaxRelations} packages");
                }
            }
        }

        static void ReadRanges(ModManifest m, Dictionary<string, object> toml, string table, Dictionary<string, VersionRange> into)
        {
            if (!toml.TryGetValue(table, out object value))
            {
                return;
            }

            if (!(value is Dictionary<string, object> entries))
            {
                throw new ModException($"{m.Id}: [{table}] must be a table");
            }

            if (entries.Count > MaxRelations)
            {
                throw new ModException($"{m.Id}: [{table}] lists {entries.Count} packages; at most {MaxRelations} are allowed");
            }

            foreach (KeyValuePair<string, object> e in entries)
            {
                if (!IsValidId(e.Key))
                {
                    throw new ModException($"{m.Id}: '{e.Key}' in [{table}] is not a valid package id");
                }

                if (!(e.Value is string range))
                {
                    throw new ModException($"{m.Id}: [{table}] \"{e.Key}\" must be a version range string such as \">=1.0\"");
                }

                into[e.Key] = ParseRange(m.Id, $"{table}.{e.Key}", range);
            }
        }

        static VersionRange ParseRange(string id, string field, string text)
        {
            if (!VersionRange.TryParse(text, out VersionRange range, out string error))
            {
                throw new ModException($"{id}: {field}: {error}");
            }

            return range;
        }

        static string RequireString(Dictionary<string, object> toml, string key) =>
            OptionalString(toml, key) ?? throw new ModException($"{FileName} needs a \"{key}\"");

        static string OptionalString(Dictionary<string, object> toml, string key)
        {
            if (!toml.TryGetValue(key, out object value))
            {
                return null;
            }

            return value as string ?? throw new ModException($"{FileName}: \"{key}\" must be a string");
        }

        static IEnumerable<string> StringList(string id, string key, object value)
        {
            if (value is string single)
            {
                yield return single;
                yield break;
            }

            if (!(value is List<object> list))
            {
                throw new ModException($"{id}: \"{key}\" must be a list of strings");
            }

            if (list.Count > MaxListEntries)
            {
                throw new ModException($"{id}: \"{key}\" lists {list.Count} entries; at most {MaxListEntries} are allowed");
            }

            foreach (object item in list)
            {
                yield return item as string ?? throw new ModException($"{id}: \"{key}\" must be a list of strings");
            }
        }
    }

    /// <summary>A package that cannot be read or a set of packages that cannot be loaded together.</summary>
    public sealed class ModException : Exception
    {
        public ModException(string message) : base(message)
        {
        }

        public ModException(string message, Exception inner) : base(message, inner)
        {
        }
    }
}
