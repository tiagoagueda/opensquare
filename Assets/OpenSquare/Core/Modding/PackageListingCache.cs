using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// What a menu read from the installed packages (rulesets, scenarios,
    /// package lists), kept until the package folders change (issue #813):
    /// reading them means opening every package and running its Lua, while
    /// asking whether anything changed only looks at file names, sizes and
    /// times. Nothing has to remember to clear it: an install, an update, an
    /// export or an edit by hand all change the <see cref="FolderStamp"/>.
    /// Main thread only.
    /// </summary>
    public sealed class PackageListingCache
    {
        const int MaxDepth = 32;

        readonly Dictionary<string, (string Stamp, object Value)> m_Read = new Dictionary<string, (string, object)>(StringComparer.Ordinal);

        /// <summary>
        /// What was read under <paramref name="key"/> while the folders had
        /// <paramref name="stamp"/>; otherwise reads it again. A read that
        /// throws keeps nothing. Callers must not change what they get.
        /// </summary>
        public T Get<T>(string key, string stamp, Func<T> read)
        {
            if (m_Read.TryGetValue(key, out (string Stamp, object Value) had) && had.Stamp == stamp && had.Value is T kept)
            {
                return kept;
            }

            T value = read();
            m_Read[key] = (stamp, value);
            return value;
        }

        public void Clear() => m_Read.Clear();

        /// <summary>
        /// A short text that changes when any file under
        /// <paramref name="folders"/> is added, removed, renamed, resized or
        /// written. Skips <c>.git</c> folders and Unity's <c>.meta</c> files,
        /// which no package reads. A missing folder counts as empty; one that
        /// cannot be read gives a stamp never given before, so everything is
        /// read again.
        /// </summary>
        public static string FolderStamp(params string[] folders)
        {
            long files = 0;
            ulong sum = 0;
            try
            {
                foreach (string folder in folders)
                {
                    if (Directory.Exists(folder)) Add(new DirectoryInfo(folder), 0, ref files, ref sum);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return Guid.NewGuid().ToString("N");
            }

            return files + ":" + sum.ToString("x16");
        }

        static void Add(DirectoryInfo folder, int depth, ref long files, ref ulong sum)
        {
            foreach (FileSystemInfo entry in folder.EnumerateFileSystemInfos())
            {
                if (entry is DirectoryInfo sub)
                {
                    // The depth limit ends a link that leads back to its own parent.
                    if (sub.Name != ".git" && depth < MaxDepth) Add(sub, depth + 1, ref files, ref sum);
                    continue;
                }

                if (!(entry is FileInfo file) || file.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                files++;
                // FNV-1a of the file's path, size and time; summed, so the listing order does not matter.
                ulong hash = 14695981039346656037UL;
                foreach (char c in file.FullName) hash = unchecked((hash ^ c) * 1099511628211UL);
                hash = unchecked((hash ^ (ulong)file.Length) * 1099511628211UL);
                hash = unchecked((hash ^ (ulong)file.LastWriteTimeUtc.Ticks) * 1099511628211UL);
                sum = unchecked(sum + hash);
            }
        }
    }

    /// <summary>
    /// The installed packages, opened once for the process while their
    /// folders stay the same (issue #1011): every caller of
    /// <c>GameContent.FindInstalled</c> and the audio system share one set,
    /// opened again only when the <see cref="PackageListingCache.FolderStamp"/>
    /// of the folders changes. The packages are marked shared, so a caller
    /// that disposes what it got leaves them open for the others; a set the
    /// folders moved past is left to the collector, since a running game may
    /// still read from it.
    /// </summary>
    public static class InstalledPackages
    {
        static readonly object s_Gate = new object();
        static string s_Key;
        static List<ModPackage> s_Packages;
        static List<string> s_Errors;

        /// <summary>How many times a set was opened (not taken from the cache), for tests and timings.</summary>
        public static int Opened { get; private set; }

        /// <summary>Time spent opening sets, in all, in milliseconds.</summary>
        public static long OpenedMilliseconds { get; private set; }

        /// <summary>The packages in the base and user folders (<see cref="ModPaths"/>), as <see cref="ModPackage.OpenFolder"/> gives them.</summary>
        public static List<ModPackage> Open(List<string> errors) => Open(errors, ModPaths.BasePackagesFolder, ModPaths.UserModsFolder);

        /// <summary>
        /// The packages in <paramref name="folders"/>, in that order; those
        /// that could not be opened are reported in <paramref name="errors"/>,
        /// every time. The list is the caller's; the packages are shared.
        /// </summary>
        public static List<ModPackage> Open(List<string> errors, params string[] folders)
        {
            string key = string.Join("\n", folders) + "\n" + PackageListingCache.FolderStamp(folders);
            lock (s_Gate)
            {
                if (s_Packages == null || s_Key != key)
                {
                    var watch = Stopwatch.StartNew();
                    var found = new List<string>();
                    var packages = new List<ModPackage>();
                    foreach (string folder in folders)
                    {
                        packages.AddRange(ModPackage.OpenFolder(folder, found));
                    }

                    packages.ForEach(p => p.Shared = true);
                    s_Packages = packages;
                    s_Errors = found;
                    s_Key = key;
                    Opened++;
                    OpenedMilliseconds += watch.ElapsedMilliseconds;
                }

                errors?.AddRange(s_Errors);
                return new List<ModPackage>(s_Packages);
            }
        }

        /// <summary>Opens the set afresh on the next call, for tests.</summary>
        public static void Forget()
        {
            lock (s_Gate)
            {
                s_Packages = null;
                s_Key = null;
            }
        }
    }
}
