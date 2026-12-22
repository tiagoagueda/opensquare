using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// The list of the game's own packages a build ships (<c>shipped.txt</c>,
    /// beside them, one "id version" line each, written when the player is
    /// built). At start the game compares it with the packages it could open,
    /// so a copy with a cut-short download or a file an antivirus removed says
    /// so, instead of playing with content missing (#1025).
    /// </summary>
    public static class ShippedPackages
    {
        public const string ListFile = "shipped.txt";

        /// <summary>Largest list read; a real one is a few kilobytes.</summary>
        const int MaxBytes = 64 * 1024;

        /// <summary>Writes the list into the folder of the shipped packages, in a fixed order.</summary>
        public static void Write(string packagesFolder, IEnumerable<(string Id, SemVersion Version)> shipped)
        {
            var sb = new StringBuilder();
            foreach ((string id, SemVersion version) in shipped.OrderBy(e => e.Id, StringComparer.Ordinal))
            {
                sb.Append(id).Append(' ').Append(version).Append('\n');
            }

            File.WriteAllText(Path.Combine(packagesFolder, ListFile), sb.ToString());
        }

        /// <summary>The shipped packages the build recorded; empty when there is no list (a build run from the editor) or it cannot be read.</summary>
        public static List<(string Id, SemVersion Version)> Read(string packagesFolder)
        {
            var list = new List<(string, SemVersion)>();
            try
            {
                string path = Path.Combine(packagesFolder ?? string.Empty, ListFile);
                if (!File.Exists(path) || new FileInfo(path).Length > MaxBytes) return list;
                foreach (string raw in File.ReadAllText(path).Split('\n'))
                {
                    string[] parts = raw.Trim().Split(' ');
                    if (parts.Length == 2 && ModManifest.IsValidId(parts[0]) && SemVersion.TryParse(parts[1], out SemVersion v)) list.Add((parts[0], v));
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // No list, no check.
            }

            return list;
        }

        /// <summary>The shipped packages (id and version) none of <paramref name="opened"/> is: missing or unreadable.</summary>
        public static List<string> Missing(string packagesFolder, IEnumerable<ModPackage> opened)
        {
            var have = new HashSet<(string, SemVersion)>(opened.Select(p => (p.Id, p.Version)));
            return Read(packagesFolder).Where(e => !have.Contains(e)).Select(e => $"{e.Id} {e.Version}").ToList();
        }
    }
}
