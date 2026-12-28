using System;
using System.IO;

namespace OpenSquare.Core.Saving
{
    /// <summary>
    /// <c>-ossavesfolder folder</c> (#1777): this launch keeps its saved games there instead of in the player's Saves
    /// folder: named saves, autosaves, the quicksave and earlier versions, and the load page lists them. For a scripted run
    /// that grows a town once and saves it for later runs, on a machine whose saves are somebody else's. Without a folder
    /// after it the game writes no save at all (<see cref="NoSaves"/>), never one among the player's. Unity-free.
    /// </summary>
    public static class SavesFolder
    {
        /// <summary>The launch switch.</summary>
        public const string Flag = "-ossavesfolder";

        /// <summary>The folder a launch with these arguments names, in full (a relative one from the working folder); null without the switch or without a folder after it.</summary>
        public static string Asked(string[] args)
        {
            int at = args == null ? -1 : Array.IndexOf(args, Flag);
            return at >= 0 && Named(args, at) ? Path.GetFullPath(args[at + 1]) : null;
        }

        /// <summary>Whether the switch is there with no folder after it.</summary>
        public static bool Unnamed(string[] args)
        {
            int at = args == null ? -1 : Array.IndexOf(args, Flag);
            return at >= 0 && !Named(args, at);
        }

        static bool Named(string[] args, int at) => at + 1 < args.Length && !string.IsNullOrWhiteSpace(args[at + 1]) && args[at + 1][0] != '-';

        static bool s_Read;
        static string s_Folder;

        /// <summary>The folder this launch names (read from the command line once), or null: the player's own.</summary>
        public static string Active
        {
            get
            {
                if (!s_Read) s_Folder = Asked(Environment.GetCommandLineArgs());
                s_Read = true;
                return s_Folder;
            }
        }
    }
}
