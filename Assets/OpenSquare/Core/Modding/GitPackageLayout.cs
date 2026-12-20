using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// Several packages in one git repository (#921). A <c>packages.toml</c>
    /// at the repository's root lists the folders that are packages, each
    /// with its own <c>manifest.toml</c>:
    /// <code>
    /// packages = ["packages/someone.bridges", "packages/someone.stations"]
    /// </code>
    /// Only listed folders are packages: <c>tools/</c>, <c>.forgejo/</c> and
    /// the rest of the repository never load. A repository with a
    /// <c>manifest.toml</c> at its root is one package, as before; one with
    /// both files, or neither, holds no package. Paths are plain relative
    /// folders: forward slashes, no <c>..</c>, no absolute paths, no hidden
    /// folders, no duplicates and no folder inside another listed one.
    /// See "Installing from git" in docs/MODDING.md.
    /// </summary>
    public static class GitPackageLayout
    {
        public const string FileName = "packages.toml";

        /// <summary>Most packages one repository may list.</summary>
        public const int MaxPackages = 64;

        /// <summary>Most folders deep a listed package may lie.</summary>
        public const int MaxDepth = 8;

        static readonly Regex s_Segment = new Regex(@"^[A-Za-z0-9_][A-Za-z0-9._-]{0,127}$", RegexOptions.CultureInvariant);

        /// <summary>Whether a folder lists its packages in a <c>packages.toml</c>.</summary>
        public static bool HasList(string folder) => File.Exists(Path.Combine(folder, FileName));

        /// <summary>
        /// The folders a <c>packages.toml</c> lists, in its order, with
        /// forward slashes and no trailing slash. Throws <see cref="ModException"/>
        /// saying what is wrong.
        /// </summary>
        public static List<string> Parse(string toml)
        {
            Dictionary<string, object> root;
            try
            {
                root = TomlLite.Parse(toml ?? string.Empty);
            }
            catch (TomlLite.ParseException e)
            {
                throw new ModException($"{FileName}: {e.Message}");
            }

            if (!root.TryGetValue("packages", out object value))
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name
                throw new ModException(Translations.T("{0} needs a list of package folders: packages = [\"packages/someone.bridges\"]", FileName));
            }

            if (!(value is List<object> list) || list.Any(item => !(item is string)))
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name
                throw new ModException(Translations.T("{0}: \"packages\" must be a list of folder names.", FileName));
            }

            if (list.Count == 0)
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name
                throw new ModException(Translations.T("{0} lists no packages.", FileName));
            }

            if (list.Count > MaxPackages)
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the count; {2} is the max packages
                throw new ModException(Translations.T("{0} lists {1} packages; at most {2} are allowed.", FileName, list.Count, MaxPackages));
            }

            var folders = new List<string>();
            foreach (string raw in list.Cast<string>())
            {
                string folder = Normalise(raw);
                string same = folders.FirstOrDefault(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase));
                if (same != null)
                {
                    // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the folder
                    throw new ModException(Translations.T("{0} lists {1} twice.", FileName, folder));
                }

                string nested = folders.FirstOrDefault(f => folder.StartsWith(f + "/", StringComparison.OrdinalIgnoreCase) || f.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));
                if (nested != null)
                {
                    // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the nested; {2} is the folder
                    throw new ModException(Translations.T("{0}: {1} and {2} are one inside the other; a package cannot hold another.", FileName, nested, folder));
                }

                folders.Add(folder);
            }

            return folders;
        }

        /// <summary>One listed folder, checked: a plain relative path inside the repository.</summary>
        static string Normalise(string raw)
        {
            string p = raw.Trim();
            while (p.StartsWith("./", StringComparison.Ordinal)) p = p.Substring(2);
            p = p.TrimEnd('/');
            if (p.Length == 0)
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name
                throw new ModException(Translations.T("{0}: a listed folder is empty; list the package folders, not the repository's root.", FileName));
            }

            if (p.IndexOf('\\') >= 0)
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the raw
                throw new ModException(Translations.T("{0}: '{1}' must use forward slashes.", FileName, raw));
            }

            if (p.StartsWith("/", StringComparison.Ordinal) || p.IndexOf(':') >= 0)
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the raw
                throw new ModException(Translations.T("{0}: '{1}' must be a folder inside the repository, not an absolute path.", FileName, raw));
            }

            string[] segments = p.Split('/');
            if (segments.Any(s => s == ".."))
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the raw
                throw new ModException(Translations.T("{0}: '{1}' leaves the repository (..).", FileName, raw));
            }

            if (segments.Length > MaxDepth || segments.Any(s => !s_Segment.IsMatch(s)))
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the raw; {2} is the max depth
                throw new ModException(Translations.T("{0}: '{1}' is not a plain folder path (letters, digits, '.', '_' and '-', not hidden, at most {2} folders deep).", FileName, raw, MaxDepth));
            }

            return p;
        }

        /// <summary>
        /// Where the packages of a repository folder are: <paramref name="folders"/>
        /// gets the listed folders relative to it, or one empty string when the
        /// repository is itself a package (<c>manifest.toml</c> at its root).
        /// Null when the layout is sound; else why not, for the player.
        /// </summary>
        public static string Read(string repository, out List<string> folders)
        {
            folders = new List<string>();
            bool list = HasList(repository);
            bool manifest = File.Exists(Path.Combine(repository, ModManifest.FileName));
            if (list && manifest)
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the file name
                return Translations.T("The repository has both a {0} and a {1} at its root; keep one: {0} when it is one package, {1} to list several.", ModManifest.FileName, FileName);
            }

            if (!list && !manifest)
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the file name
                return Translations.T("The repository has no {0} or {1} at its root, so it is not a package.", ModManifest.FileName, FileName);
            }

            if (manifest)
            {
                folders.Add(string.Empty);
                return null;
            }

            List<string> listed;
            try
            {
                listed = Parse(File.ReadAllText(Path.Combine(repository, FileName)));
            }
            catch (ModException e)
            {
                return e.Message;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the message
                return Translations.T("{0} could not be read: {1}", FileName, e.Message);
            }

            foreach (string folder in listed)
            {
                string full = FullPath(repository, folder);
                if (!Directory.Exists(full))
                {
                    // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the folder
                    return Translations.T("{0} lists {1}, which is not a folder in the repository.", FileName, folder);
                }

                if (!File.Exists(Path.Combine(full, ModManifest.FileName)))
                {
                    // TRANSLATORS: A text in the git package layout. {0} is the file name; {1} is the folder; {2} is the file name
                    return Translations.T("{0} lists {1}, which has no {2}.", FileName, folder, ModManifest.FileName);
                }
            }

            folders = listed;
            return null;
        }

        /// <summary>The full path of a folder <see cref="Read"/> gave (empty: the repository itself).</summary>
        public static string FullPath(string repository, string folder) =>
            string.IsNullOrEmpty(folder) ? repository : Path.Combine(repository, folder.Replace('/', Path.DirectorySeparatorChar));

        /// <summary>
        /// Full paths of the packages in a folder: those its <c>packages.toml</c>
        /// lists, or the folder itself when it has a <c>manifest.toml</c>.
        /// Empty, with the reason in <paramref name="errors"/>, when the layout
        /// is not sound; empty and silent when the folder has neither file.
        /// </summary>
        public static List<string> PackageFolders(string repository, List<string> errors = null)
        {
            bool list = HasList(repository);
            if (!list && !File.Exists(Path.Combine(repository, ModManifest.FileName))) return new List<string>();
            string problem = Read(repository, out List<string> folders);
            if (problem != null)
            {
                errors?.Add($"{Path.GetFileName(repository.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))}: {problem}");
                return new List<string>();
            }

            return folders.Select(f => FullPath(repository, f)).ToList();
        }
    }
}
