using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Modding
{
    /// <summary>The badge a package listing shows against the running game. Declared best first.</summary>
    public enum ModCompatibilityState
    {
        /// <summary>Made for this game version, and everything it needs is installed.</summary>
        Compatible,
        /// <summary>
        /// Its game range ends before this version, but no breaking release
        /// lies between them (<see cref="VersionRange.IsOutgrownBy"/>). Not
        /// known broken; the game still keeps to the declared range and does
        /// not load it until its author confirms the new version.
        /// </summary>
        Untested,
        /// <summary>A package it depends on is not installed, or not at a version it accepts or that can load.</summary>
        MissingDependencies,
        /// <summary>Its game range excludes this version across a breaking release, or it needs a plugin API this game lacks.</summary>
        Incompatible,
    }

    /// <summary>One package version checked against the running game and the installed packages.</summary>
    public sealed class ModCompatibilityReport
    {
        public ModPackage Package { get; }
        public ModCompatibilityState State { get; internal set; } = ModCompatibilityState.Compatible;

        /// <summary>Why, in words for the player: one line per problem; empty when compatible.</summary>
        public List<string> Reasons { get; } = new List<string>();

        /// <summary>Dependencies that are not installed at all (ids), for actions such as "install" (#405, #406).</summary>
        public List<string> MissingIds { get; } = new List<string>();

        /// <summary>
        /// The last check of this package version on this game version with
        /// the same files (<see cref="ModVerificationStore.Find"/>), or null
        /// when it was never checked: then the badge only repeats what the
        /// manifest declares (#409).
        /// </summary>
        public ModVerificationResult Verification { get; set; }

        /// <summary>Where the badge's claim comes from: verified, failed check, or only declared.</summary>
        public ModCompatibilityEvidence Evidence => ModVerification.EvidenceFor(this, Verification);

        public ModCompatibilityReport(ModPackage package)
        {
            Package = package;
        }

        internal void Worsen(ModCompatibilityState state, string reason)
        {
            if (state > State) State = state;
            if (!Reasons.Contains(reason)) Reasons.Add(reason);
        }
    }

    /// <summary>
    /// Works out the compatibility badge of a package for the Content
    /// listing (#404): its <c>game</c> range and plugin <c>api</c> against
    /// this build, and whether its dependencies can be met from what is
    /// installed. Uses the same rules as <see cref="ModResolver"/>, but looks
    /// at one package at a time, so every package gets a badge even when the
    /// enabled set as a whole cannot load.
    /// </summary>
    public static class ModCompatibility
    {
        /// <summary>Checks one package version.</summary>
        /// <param name="installed">Every installed package (all versions), to look dependencies up in.</param>
        public static ModCompatibilityReport Check(ModPackage package, IReadOnlyCollection<ModPackage> installed, SemVersion? gameVersion = null, IReadOnlyList<string> supportedApis = null) =>
            CheckGrouped(package, installed, null, gameVersion, supportedApis);

        /// <summary>The packages by id, for <see cref="CheckGrouped"/>: made once for a list of checks instead of once per check (#1067).</summary>
        public static Dictionary<string, List<ModPackage>> GroupById(IEnumerable<ModPackage> installed) =>
            installed.GroupBy(p => p.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        /// <summary>
        /// <see cref="Check"/> with the lookup of <paramref name="installed"/> by id
        /// already made (<see cref="GroupById"/>; null: made here), so a listing
        /// of many packages groups a large catalogue once.
        /// </summary>
        public static ModCompatibilityReport CheckGrouped(ModPackage package, IReadOnlyCollection<ModPackage> installed, Dictionary<string, List<ModPackage>> byId, SemVersion? gameVersion, IReadOnlyList<string> supportedApis)
        {
            SemVersion game = gameVersion ?? GameVersion.Current;
            IReadOnlyList<string> apis = supportedApis ?? GameVersion.SupportedApis;
            var report = new ModCompatibilityReport(package);
            ModManifest m = package.Manifest;

            if (!m.Game.Matches(game))
            {
                if (m.Game.IsOutgrownBy(game))
                {
                    // TRANSLATORS: A text in the mod compatibility. {0} is the text; {1} is the game
                    report.Worsen(ModCompatibilityState.Untested, Translations.T("Made for game versions {0}; this is {1}. Not known to break, but the game will not load it until its author marks it for this version.", m.Game.Text, game));
                }
                else
                {
                    // TRANSLATORS: A text in the mod compatibility. {0} is the text; {1} is the game
                    report.Worsen(ModCompatibilityState.Incompatible, Translations.T("Works with game versions {0}, not {1}.", m.Game.Text, game));
                }
            }

            if (m.Api.Length > 0 && !apis.Contains(m.Api))
            {
                // TRANSLATORS: A text in the mod compatibility. {0} is the api; {1} is a list of names, joined with commas
                report.Worsen(ModCompatibilityState.Incompatible, Translations.T("Needs plugin API {0}; this game has {1}.", m.Api, string.Join(", ", apis)));
            }

            if (m.Dependencies.Count == 0)
            {
                return report;
            }

            // Each dependency on its own: installed at all, and at a version in range.
            byId ??= GroupById(installed);
            bool directProblem = false;
            foreach (KeyValuePair<string, VersionRange> dep in m.Dependencies.OrderBy(d => d.Key, StringComparer.Ordinal))
            {
                if (!byId.TryGetValue(dep.Key, out List<ModPackage> versions))
                {
                    directProblem = true;
                    report.MissingIds.Add(dep.Key);
                    report.Worsen(ModCompatibilityState.MissingDependencies, dep.Value == VersionRange.Any
                        // TRANSLATORS: A text in the mod compatibility. {0} is the key
                        ? Translations.T("Needs {0}, which is not installed.", dep.Key)
                        // TRANSLATORS: A text in the mod compatibility. {0} is the key; {1} is the text
                        : Translations.T("Needs {0} {1}, which is not installed.", dep.Key, dep.Value.Text));
                }
                else if (!versions.Any(v => dep.Value.Matches(v.Version)))
                {
                    directProblem = true;
                    // TRANSLATORS: A text in the mod compatibility. {0} is the key; {1} is the text; {2} is a list of names, joined with commas
                    report.Worsen(ModCompatibilityState.MissingDependencies, Translations.T("Needs {0} {1}; installed: {2}.",
                        dep.Key, dep.Value.Text, string.Join(", ", versions.OrderBy(v => v.Version).Select(v => v.Version.ToString()))));
                }
            }

            // Then the whole tree below it, with the resolver: dependencies of dependencies, their game ranges, conflicts among them.
            if (!directProblem)
            {
                ModResolution resolution = ModResolver.Resolve(installed, m.Dependencies.Select(d => new ModRequest(d.Key, d.Value)), game);
                if (!resolution.Success)
                {
                    foreach (string error in resolution.Errors)
                    {
                        // TRANSLATORS: A text in the mod compatibility. {0} is the error
                        report.Worsen(ModCompatibilityState.MissingDependencies, Translations.T("A package it needs cannot load: {0}", error));
                    }
                }
            }

            return report;
        }

        /// <summary>
        /// The badge for a package installed at several versions: the best
        /// version's report (the newest among equally good ones), since that
        /// is the one the game would pick.
        /// </summary>
        public static ModCompatibilityReport Best(IEnumerable<ModPackage> versions, IReadOnlyCollection<ModPackage> installed, SemVersion? gameVersion = null, IReadOnlyList<string> supportedApis = null) =>
            versions
                .Select(v => Check(v, installed, gameVersion, supportedApis))
                .OrderBy(r => r.State)
                .ThenByDescending(r => r.Package.Version)
                .FirstOrDefault();

        /// <summary>Its English name, for <see cref="Translations.T(string)"/>.</summary>
        public static string EnglishName(ModCompatibilityState state)
        {
            switch (state)
            {
                // TRANSLATORS: A name or label in the mod compatibility. Short text: keep the translation short too
                case ModCompatibilityState.Compatible: return Translations.Mark("Compatible");
                case ModCompatibilityState.Untested: return Translations.Mark("Untested on this version");
                // TRANSLATORS: A name or label in the mod compatibility. Short text: keep the translation short too
                case ModCompatibilityState.MissingDependencies: return Translations.Mark("Missing dependencies");
                // TRANSLATORS: A name or label in the mod compatibility. Short text: keep the translation short too
                default: return Translations.Mark("Incompatible");
            }
        }
    }
}
