using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using OpenSquare.Core.Modding;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>Whose sounds are to be heard.</summary>
    public enum SoundSet
    {
        /// <summary>The game's own packages and those switched on.</summary>
        Menu,

        /// <summary>The city's packages as it loaded them.</summary>
        City,

        /// <summary>The city's packages as they are on disk now.</summary>
        CityFromDisk,
    }

    /// <summary>
    /// Which packages are heard, and whether their sounds changed since they
    /// were last read (#1935): only the game's own and those switched on, never
    /// one with a broken signature, and no reload for a set that is the same.
    /// </summary>
    public static class SoundPackages
    {
        sealed class Seen
        {
            public string Stamp;
        }

        static readonly ConditionalWeakTable<ModPackage, Seen> s_Seen = new ConditionalWeakTable<ModPackage, Seen>();
        static int s_InMemory;

        /// <summary>The menu's set in the menu and until a city has loaded, else the city's.</summary>
        public static SoundSet SetFor(bool inMenu, bool cityLoaded, bool fromDisk) =>
            inMenu || !cityLoaded ? SoundSet.Menu : fromDisk ? SoundSet.CityFromDisk : SoundSet.City;

        /// <summary>
        /// The game's own packages and those in <paramref name="enabled"/>, in
        /// load order; only the game's own when the set cannot be loaded. What
        /// is left out is said in <paramref name="errors"/>.
        /// </summary>
        public static IReadOnlyList<ModPackage> SwitchedOn(List<ModPackage> installed, IEnumerable<string> enabled, IReadOnlyList<string> loadLast, List<string> errors)
        {
            List<ModPackage> valid = ModSigning.DropInvalid(installed, ModTrust.Current, errors);
            ModResolution resolution = ModResolver.Resolve(valid, ModRequest.WithLoadLast(ModRequest.Enabled(valid, enabled), loadLast));
            if (!resolution.Success)
            {
                errors.AddRange(resolution.Errors);
                resolution = ModResolver.Resolve(valid, ModRequest.Enabled(valid, null));
            }

            return resolution.LoadOrder;
        }

        /// <summary>
        /// A running game's packages as they are on disk now: a package that was
        /// packed again in the same place under the same version is taken from
        /// <paramref name="installed"/>, one that is no longer there stays as it was loaded.
        /// Its files may be gone with it: <c>AudioCatalog.Build</c> then leaves it out.
        /// </summary>
        public static List<ModPackage> Renewed(IEnumerable<ModPackage> loaded, IReadOnlyCollection<ModPackage> installed) =>
            loaded.Select(p => installed.FirstOrDefault(i => i.Id == p.Id && i.Version.Equals(p.Version) && i.Location == p.Location) ?? p).ToList();

        /// <summary>A text that changes when any of these files, or the order they are read in, does.</summary>
        public static string Fingerprint(IEnumerable<(ModPackage Package, string Path)> files)
        {
            var text = new StringBuilder();
            foreach ((ModPackage package, string path) in files)
            {
                text.Append(package.Id).Append(' ').Append(Stamp(package, path)).Append(' ').Append(path).Append('\n');
            }

            return text.ToString();
        }

        /// <summary>
        /// Changes when the content of a package's file may have: its version and
        /// the file's size and time, or those of the whole package when it was
        /// packed or read into memory, as they were when it was first seen here.
        /// </summary>
        public static string Stamp(ModPackage package, string path)
        {
            string file = package.FileOnDisk(path);
            return package.Version + ":" + (file != null ? FileStamp(file) : s_Seen.GetValue(package, See).Stamp);
        }

        static Seen See(ModPackage package)
        {
            string stamp = Directory.Exists(package.Location) ? PackageListingCache.FolderStamp(package.Location) : FileStamp(package.Location);
            return new Seen { Stamp = stamp.Length > 0 ? stamp : "#" + Interlocked.Increment(ref s_InMemory) };
        }

        /// <summary>A file's size and time; empty when there is no such file.</summary>
        public static string FileStamp(string path)
        {
            try
            {
                var file = new FileInfo(path);
                return file.Exists ? $"{file.Length}:{file.LastWriteTimeUtc.Ticks}" : string.Empty;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                return string.Empty;
            }
        }
    }
}
