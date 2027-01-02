using System;

namespace OpenSquare.Core.Saving
{
    /// <summary>
    /// <c>-osnoautosave</c> (issue #975): a scripted run on a machine whose profile belongs to someone
    /// else must not leave a save in its Saves folder, or the "Continue" button would open the run's city.
    /// With the switch the game writes no save of its own: no autosave, no quicksave, no save a script or the
    /// console asks for. The settings, achievements and tutorials files are not saves and are covered by
    /// <c>-osfreshsettings</c>. Unity-free.
    /// </summary>
    public static class NoSaves
    {
        /// <summary>The launch switch.</summary>
        public const string Flag = "-osnoautosave";

        /// <summary>Whether a launch with these arguments writes no saves; also where <see cref="SavesFolder"/>'s switch names no folder.</summary>
        public static bool Asked(string[] args) => (args != null && Array.IndexOf(args, Flag) >= 0) || SavesFolder.Unnamed(args);

        static bool? s_Cached;

        /// <summary>Whether this launch writes no saves (read from the command line once).</summary>
        public static bool Active => s_Cached ?? (s_Cached = Asked(Environment.GetCommandLineArgs())).Value;
    }
}
