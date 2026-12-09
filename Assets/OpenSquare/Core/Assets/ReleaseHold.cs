using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// Assets held out of release builds (#917). An asset whose design may still
    /// be protected says so in its asset.toml:
    /// <code>
    /// [landmark]
    /// hold_from_release = "Calatrava, 1998: rights not yet checked"
    /// </code>
    /// The value is the reason. The asset stays in the repository, in the editor
    /// and in every CI and local build; a release build (the tag build of
    /// .forgejo/workflows/release.yml) leaves it out of the player. The build
    /// step is <c>PackBasePackages</c>, which calls <see cref="RemoveHeld"/> on the
    /// built player's copy of each package, never on the sources.
    /// </summary>
    public static class ReleaseHold
    {
        /// <summary>The key in <c>[landmark]</c>.</summary>
        public const string Key = "hold_from_release";

        /// <summary>The environment variable the release workflow sets to 1.</summary>
        public const string EnvironmentVariable = "OPENSQUARE_RELEASE";

        /// <summary>Unity's command-line switch that makes one build a release build.</summary>
        public const string CommandLineSwitch = "-releaseBuild";

        /// <summary>True when the environment variable is "1" or a command-line switch is present.</summary>
        public static bool IsRelease(string environmentValue, IEnumerable<string> commandLine)
        {
            if (environmentValue != null && environmentValue.Trim() == "1")
            {
                return true;
            }

            if (commandLine != null)
            {
                foreach (string arg in commandLine)
                {
                    if (arg == CommandLineSwitch)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>This process: the environment and Unity's command line.</summary>
        public static bool IsRelease() =>
            IsRelease(Environment.GetEnvironmentVariable(EnvironmentVariable), Environment.GetCommandLineArgs());

        /// <summary>The reason an asset.toml holds its asset out of release builds, or null when it does not.</summary>
        public static string ReasonIn(string assetToml)
        {
            Dictionary<string, object> t = TomlLite.Parse(assetToml);
            if (t.TryGetValue("landmark", out object l) && l is Dictionary<string, object> landmark &&
                landmark.TryGetValue(Key, out object reason))
            {
                if (!(reason is string s) || s.Trim().Length == 0)
                {
                    throw new ModException($"[landmark] {Key} must be a non-empty string (the reason)");
                }

                return s;
            }

            return null;
        }

        /// <summary>
        /// Deletes every held asset folder under <paramref name="packageFolder"/>/assets.
        /// Returns the ids removed (their folder names), in order.
        /// </summary>
        public static List<string> RemoveHeld(string packageFolder)
        {
            var removed = new List<string>();
            string assets = Path.Combine(packageFolder, "assets");
            if (!Directory.Exists(assets))
            {
                return removed;
            }

            string[] folders = Directory.GetDirectories(assets);
            Array.Sort(folders, StringComparer.Ordinal);
            foreach (string folder in folders)
            {
                string toml = Path.Combine(folder, "asset.toml");
                if (File.Exists(toml) && ReasonIn(File.ReadAllText(toml)) != null)
                {
                    Directory.Delete(folder, true);
                    removed.Add(Path.GetFileName(folder));
                }
            }

            return removed;
        }
    }
}
