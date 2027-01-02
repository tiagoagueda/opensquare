using System;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// Which launches start from default user settings. A CI machine once
    /// remembered a seed and a map layout from an earlier run, and the in-game checks then ran on another
    /// map. A scripted launch asks for <c>-osfreshsettings</c>, or says what it means with
    /// <c>-osnewmap</c>, <c>-osuiscript</c>, <c>-osuishot</c>, <c>-osuipage</c>, <c>-osdemo</c> or
    /// <c>-osgraphicsprobe</c>, <c>-osmods</c> or <c>-oschallenge</c>: it then reads no settings file and writes none, so a
    /// player's own file is never read or changed by it. <c>-osmods</c> also names the community packages
    /// such a launch switches on (#983). Unity-free, tested in .NET.
    /// </summary>
    public static class ScriptedLaunch
    {
        public const string FreshSettingsFlag = "-osfreshsettings";

        /// <summary>
        /// <c>-osmachinepreset</c> (#1013): a fresh-settings launch gets the graphics a real first launch on this
        /// machine would choose (the preset from its graphics memory and screen), still without reading or
        /// writing a settings file. For measuring the preset on a machine from a script.
        /// </summary>
        public const string MachinePresetFlag = "-osmachinepreset";

        /// <summary>Whether a launch with these arguments asks for <see cref="MachinePresetFlag"/>.</summary>
        public static bool AsksMachinePreset(string[] args) => args != null && Array.IndexOf(args, MachinePresetFlag) >= 0;

        /// <summary>
        /// Names the community packages a launch switches on (#983): <c>-osmods a,b,c</c>, or
        /// <c>-osmods last</c> for those the player's last setup had on. Core packages are always on.
        /// </summary>
        public const string PackagesFlag = "-osmods";

        /// <summary>
        /// <c>-osallregions</c> (#962): a new sandbox game shows every world region's buildings and
        /// vehicles, whatever its place, as the new-game page's every-region switch does. For checking
        /// every region's content on one map from a script. A scenario or a real map outside sandbox
        /// mode keeps its place's regions.
        /// </summary>
        public const string AllRegionsFlag = "-osallregions";

        /// <summary>Whether a launch with these arguments asks for <see cref="AllRegionsFlag"/>.</summary>
        public static bool AsksAllRegions(string[] args) => args != null && Array.IndexOf(args, AllRegionsFlag) >= 0;

        /// <summary>
        /// <c>-oschallenge code</c> (#658): the menu plays a challenge code at once, as pasting it on the
        /// new-game page does. The code holds every choice of the game, so it starts from default settings;
        /// <see cref="PackagesFlag"/> names the community packages it needs.
        /// </summary>
        public const string ChallengeFlag = "-oschallenge";

        /// <summary>The <see cref="PackagesFlag"/> value that takes the player's last setup's packages.</summary>
        public const string LastPackages = "last";

        static readonly string[] s_Implied =
        {
            FreshSettingsFlag, "-osnewmap", "-osuiscript", "-osuishot", "-osuipage", "-osdemo", "-osgraphicsprobe", PackagesFlag, ChallengeFlag,
        };

        /// <summary>
        /// True when the command line has any switch of the game's (<c>-os...</c>): a script started it, so nothing
        /// that waits for a person, such as the first start screen (#1997), is shown.
        /// </summary>
        public static bool HasSwitches(string[] args) =>
            args != null && Array.Exists(args, a => a != null && a.StartsWith("-os", StringComparison.Ordinal));

        /// <summary>True when a launch with these command-line arguments starts from default settings.</summary>
        public static bool UsesDefaultSettings(string[] args)
        {
            if (args == null) return false;
            foreach (string flag in s_Implied)
            {
                if (Array.IndexOf(args, flag) >= 0) return true;
            }

            return false;
        }
    
        /// <summary>
        /// True when the invented map of <c>-osnewmap</c> is made as a whole new game's, with its water, shores and road
        /// to the outside (issue #1822): for a hosted game (<c>-osserver</c>, <c>-oshost</c>), whose joining players are
        /// sent the map's description and open it with its water and shores, or when <c>-osoutsideroad</c> asks.
        /// Other scripted maps stay bare.
        /// </summary>
        public static bool MakesWholeMap(string[] args)
        {
            bool Has(string flag) => Array.IndexOf(args, flag) >= 0;
            return args != null && Has("-osnewmap") && (Has("-osserver") || Has("-oshost") || Has("-osoutsideroad"));
        }

        /// <summary>
        /// The community packages a launch with these arguments switches on, or null when it names none
        /// (no <see cref="PackagesFlag"/>: the game decides as usual). <c>-osmods a,b</c> gives those ids,
        /// trimmed and each once; <c>-osmods last</c> asks <paramref name="last"/> (the player's last
        /// setup, read without being written); <c>-osmods</c> with no value, or <c>-osmods none</c>,
        /// switches on none: the core packages only.
        /// </summary>
        public static string[] RequestedPackages(string[] args, Func<string[]> last)
        {
            if (args == null) return null;
            int at = Array.LastIndexOf(args, PackagesFlag);
            if (at < 0) return null;
            string value = at + 1 < args.Length && !args[at + 1].StartsWith("-", StringComparison.Ordinal) ? args[at + 1].Trim() : string.Empty;
            if (value == LastPackages) return Clean(last?.Invoke());
            if (value.Length == 0 || value == "none") return Array.Empty<string>();
            return Clean(value.Split(','));
        }

        static string[] Clean(string[] ids)
        {
            if (ids == null) return Array.Empty<string>();
            var seen = new System.Collections.Generic.List<string>();
            foreach (string raw in ids)
            {
                string id = raw?.Trim();
                if (!string.IsNullOrEmpty(id) && !seen.Contains(id)) seen.Add(id);
            }

            return seen.ToArray();
        }
    }
}
