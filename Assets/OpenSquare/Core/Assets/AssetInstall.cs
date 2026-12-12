using System;
using System.IO;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// Puts a packed asset package into the game's content folder (#1080). The game keeps an
    /// installed .osmod open while it runs, shared for reading and deletion, so copying over it
    /// in place fails on Windows. The new file is written beside it under a name the game
    /// ignores, then the old one is deleted (the game's open handle lets that happen) and the
    /// new one moved in, as the installer does.
    /// </summary>
    public static class AssetInstall
    {
        /// <summary>Copies <paramref name="packed"/> into <paramref name="folder"/>, replacing a package of the same name; returns the new path.</summary>
        public static string Copy(string packed, string folder)
        {
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, Path.GetFileName(packed));
            string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(packed, temp, overwrite: false);
                if (File.Exists(target))
                {
                    File.Delete(target);
                }

                File.Move(temp, target);
            }
            finally
            {
                try
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // A leftover .tmp is harmless; the game only reads .osmod files.
                }
            }

            return target;
        }
    }
}
