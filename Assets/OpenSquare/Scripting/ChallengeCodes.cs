using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Makes the challenge code of a game that starts (issue #658,
    /// <see cref="ChallengeCode"/>, docs/design/GOALS.md) and compares a
    /// pasted one with this machine's game and packages. Main thread.
    /// </summary>
    public static class ChallengeCodes
    {
        /// <summary>
        /// The code that starts the same city, or empty when a text cannot
        /// carry it: a real place, a drawn or saved map, or a name too long.
        /// Call once the game's packages are loaded and before the modifiers
        /// change the setup.
        /// </summary>
        /// <param name="mapFolder">Where the map was read from, or null for one just generated.</param>
        /// <param name="scenarioOwnMap">The scenario brought its map, so its id is enough.</param>
        public static string Of(GameSetup setup, TerrainMap map, string mapFolder, bool scenarioOwnMap)
        {
            var code = new ChallengeCode
            {
                GameVersion = GameVersion.Current.ToString(),
                Packages = Fingerprint(GameContent.Loaded?.LoadOrder),
                Years = setup.ChallengeYears > 0 ? Math.Min(ChallengeCode.MaxYears, setup.ChallengeYears) : ChallengeCode.DefaultYears,
                Setup = setup.Clone(),
            };
            if (!scenarioOwnMap)
            {
                if (mapFolder != null || !(map?.Source is ProceduralHeightSource source)) return string.Empty;
                // The code has one seed: the game's, which every map made on the new-game page has too.
                if (source.Settings.Seed != setup.Seed) return string.Empty;
                code.HasMap = true;
                code.Width = map.Definition.Width;
                code.Length = map.Definition.Length;
                code.CellSize = map.Definition.CellSize;
                code.Ground = source.Settings;
                code.Climate = map.ClimateName ?? string.Empty;
                code.Hazards = map.HazardsId ?? string.Empty;
            }

            try
            {
                string text = code.ToString();
                return text.Length <= ChallengeCode.MaxLength && ChallengeCode.Read(text, out _) != null ? text : string.Empty;
            }
            catch (ArgumentException)
            {
                return string.Empty; // a name longer than a code carries
            }
        }

        /// <summary>The same challenge with its score taken after another number of years; the text itself when it is no code.</summary>
        public static string WithYears(string text, int years)
        {
            ChallengeCode code = ChallengeCode.Read(text, out _);
            if (code == null) return text;
            code.Years = Math.Max(0, Math.Min(ChallengeCode.MaxYears, years));
            return code.ToString();
        }

        static uint Fingerprint(IEnumerable<ModPackage> packages) =>
            ChallengeCode.Fingerprint((packages ?? Array.Empty<ModPackage>()).Select(p => p.Id + " " + p.Version));

        /// <summary>
        /// What of a pasted code this machine cannot play as it was shared,
        /// translated, a line each: another game version, other packages, a
        /// modifier no installed plugin offers. Empty when nothing differs.
        /// </summary>
        /// <param name="enabledMods">The community packages a new game would load.</param>
        public static List<string> Differences(ChallengeCode code, string[] enabledMods)
        {
            var lines = new List<string>();
            if (code.GameVersion != GameVersion.Current.ToString())
            {
                // TRANSLATORS: A warning under a pasted challenge code. {0} is the game version it was made with; {1} is this game's version
                lines.Add(Translations.T("Made with version {0} of the game; this is {1}. The city may differ.", code.GameVersion, GameVersion.Current));
            }

            List<ModPackage> installed = GameContent.FindInstalled(new List<string>());
            try
            {
                ModResolution resolution = ModResolver.Resolve(installed, ModRequest.Enabled(installed, enabledMods ?? Array.Empty<string>()));
                if (!resolution.Success || Fingerprint(resolution.LoadOrder) != code.Packages)
                {
                    lines.Add(Translations.T("Made with other packages, or other versions of them. The city may differ."));
                }
            }
            finally
            {
                installed.ForEach(p => p.Dispose());
            }

            var missing = new List<string>();
            GoalModifiers.Of(code.Setup.Modifiers, PluginGoals.Offered(enabledMods), missing);
            foreach (string id in missing)
            {
                // TRANSLATORS: A warning under a pasted challenge code. {0} is the identifier of a rule that a plugin adds
                lines.Add(Translations.T("Its rule \"{0}\" comes from a plugin that is not switched on.", id));
            }

            return lines;
        }
    }
}
