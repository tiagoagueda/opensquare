using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Networks.Parallel
{
    /// <summary>
    /// The parallel templates the loaded packages ship (issue #708): those each package
    /// lists under <c>parallel_templates</c> in its manifest, a file
    /// (<c>parallel/boulevard.json</c>) or a folder whose <c>.json</c> files are all
    /// templates. A template's id is <c>&lt;package id&gt;/&lt;file name&gt;</c> whatever the
    /// file says, so packages can neither shadow the game's or the player's templates nor
    /// each other's. A broken file is left out and reported, never the package.
    /// Unity-free, tested in .NET (<c>ParallelTemplateCatalogTests</c>).
    /// </summary>
    public static class ParallelTemplateCatalog
    {
        /// <summary>The most templates one package may hold.</summary>
        public const int MaxPerPackage = 200;

        /// <summary>The largest template file.</summary>
        public const int MaxBytes = 64 * 1024;

        public const string Extension = ".json";

        /// <summary>Reads every package's templates, in load order; problems go to <paramref name="errors"/>.</summary>
        public static List<ParallelTemplate> Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            var all = new List<ParallelTemplate>();
            if (loadOrder == null) return all;
            foreach (ModPackage package in loadOrder)
            {
                if (package.Manifest.ParallelTemplatePaths.Count == 0) continue;
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (string path in Files(package, errors))
                {
                    if (ids.Count >= MaxPerPackage)
                    {
                        errors?.Add($"{package.Id}: more than {MaxPerPackage} parallel templates; the rest are left out");
                        break;
                    }

                    ParallelTemplate t = Read(package, path, errors);
                    if (t == null) continue;
                    if (!ids.Add(t.Id))
                    {
                        errors?.Add($"{package.Id}: {path}: another template file has the same name, so this one is left out");
                        continue;
                    }

                    all.Add(t);
                }
            }

            return all;
        }

        /// <summary>The id of a package's template file: the package's id, a slash and the file's name without the extension.</summary>
        public static string IdOf(string packageId, string path)
        {
            string name = path ?? string.Empty;
            name = name.Substring(name.LastIndexOf('/') + 1);
            if (name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - Extension.Length);
            return packageId + "/" + name;
        }

        /// <summary>The template files a package lists: each file named, and each <c>.json</c> file in a folder named, sorted, once each.</summary>
        static List<string> Files(ModPackage package, List<string> errors)
        {
            var files = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            IReadOnlyList<string> all = null;
            foreach (string listed in package.Manifest.ParallelTemplatePaths)
            {
                if (listed.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
                {
                    if (!package.Exists(listed)) errors?.Add($"{package.Id}: {listed} is listed under parallel_templates but is not in the package");
                    else if (seen.Add(listed)) files.Add(listed);
                    continue;
                }

                all ??= package.ListFiles();
                string prefix = listed.TrimEnd('/') + "/";
                foreach (string file in all)
                {
                    if (!file.StartsWith(prefix, StringComparison.Ordinal) || !file.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) continue;
                    if (file.IndexOf('/', prefix.Length) >= 0) continue; // the folder's own files, not its sub-folders'
                    if (seen.Add(file)) files.Add(file);
                }
            }

            return files;
        }

        static ParallelTemplate Read(ModPackage package, string path, List<string> errors)
        {
            string where = $"{package.Id}: {path}";
            try
            {
                if (package.ReadBytes(path).Length > MaxBytes)
                {
                    errors?.Add($"{where}: the file is too large");
                    return null;
                }

                ParallelTemplate t = ParallelTemplate.FromJson(package.ReadText(path));
                t.Id = IdOf(package.Id, path);
                if (t.Strands.Count == 0 || t.Strands.Count > ParallelLayout.MaxStrands)
                {
                    errors?.Add($"{where}: a template has 1 to {ParallelLayout.MaxStrands} strands");
                    return null;
                }

                return t;
            }
            catch (Exception e) when (e is ModException || e is FormatException || e is IOException || e is UnauthorizedAccessException)
            {
                errors?.Add($"{where}: {e.Message}");
                return null;
            }
        }
    }
}
