using System;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// Which launches start from default user settings. A CI machine once
    /// remembered a seed and a map layout from an earlier run, and the in-game checks then ran on another
    /// map. A scripted launch asks for <c>-osfreshsettings</c>, or says what it means with
    /// <c>-osnewmap</c>, <c>-osuiscript</c>, <c>-osuishot</c>, <c>-osuipage</c>, <c>-osdemo</c> or
    /// <c>-osgraphicsprobe</c>: it then reads no settings file and writes none, so a player's own file is
    /// never read or changed by it. Unity-free, tested in .NET.
    /// </summary>
    public static class ScriptedLaunch
    {
        public const string FreshSettingsFlag = "-osfreshsettings";

        static readonly string[] s_Implied =
        {
            FreshSettingsFlag, "-osnewmap", "-osuiscript", "-osuishot", "-osuipage", "-osdemo", "-osgraphicsprobe",
        };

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
    }
}
