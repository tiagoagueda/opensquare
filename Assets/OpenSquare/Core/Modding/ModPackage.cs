using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// The game's own version, checked against each package's <c>game</c>
    /// range: for package compatibility only. Which build this is (version,
    /// commit, release or not) is <see cref="BuildInfo"/> (issue #1008).
    /// </summary>
    public static class GameVersion
    {
        public static readonly SemVersion Current = new SemVersion(0, 1, 0);

        /// <summary>Plugin API versions this build can run.</summary>
        public static readonly string[] SupportedApis = { "1" };
    }

    /// <summary>Paths inside packages, and where packages live on disk.</summary>
    public static class ModPaths
    {
        /// <summary>File extension of a packed package.</summary>
        public const string Extension = ".osmod";

        /// <summary>
        /// Folder of the game's own packages, shipped with the build
        /// (StreamingAssets/Packages). Folders in the editor; packed into
        /// .osmod files by the player build.
        /// </summary>
        public static string BasePackagesFolder => Path.Combine(UnityEngine.Application.streamingAssetsPath, "Packages");

        /// <summary>Folder where players drop community packages.</summary>
        public static string UserModsFolder => Path.Combine(UnityEngine.Application.persistentDataPath, "Mods");

        /// <summary>
        /// Turns a path inside a package into its canonical form (forward
        /// slashes, no leading slash) and rejects anything that could reach
        /// outside the package or that a file system could read as something
        /// else (#1063): every segment must be a plain name, not <c>.</c> or
        /// <c>..</c>, with no whitespace at either end, no dot at the end, no
        /// control character or character Windows forbids, and not a Windows
        /// device name (<c>CON</c>, <c>NUL</c>, <c>COM1</c>...).
        /// </summary>
        public static string Normalise(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ModException("empty path inside a package");
            }

            string p = path.Replace('\\', '/').Trim();
            while (p.StartsWith("./", StringComparison.Ordinal))
            {
                p = p.Substring(2);
            }

            if (p.StartsWith("/", StringComparison.Ordinal) || p.Contains(":") || !p.Split('/').All(IsPlainSegment))
            {
                throw new ModException($"'{path}' is not a valid path inside a package");
            }

            return p;
        }

        /// <summary>Characters Windows does not allow in a file name (besides '/', '\\' and ':', handled above).</summary>
        const string ForbiddenCharacters = "<>\"|?*";

        static readonly HashSet<string> s_DeviceNames = new HashSet<string>(
            new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$" }
                .Concat(Enumerable.Range(0, 10).SelectMany(i => new[] { "COM" + i, "LPT" + i }))
                .Concat(new[] { "\u00B9", "\u00B2", "\u00B3" }.SelectMany(d => new[] { "COM" + d, "LPT" + d })),
            StringComparer.OrdinalIgnoreCase);

        static bool IsPlainSegment(string segment)
        {
            if (segment.Length == 0 || segment == "." || segment == "..") return false;
            if (char.IsWhiteSpace(segment[0]) || char.IsWhiteSpace(segment[segment.Length - 1]) || segment[segment.Length - 1] == '.') return false;
            foreach (char c in segment)
            {
                if (char.IsControl(c) || ForbiddenCharacters.IndexOf(c) >= 0) return false;
            }

            // Windows reads "nul", "nul.txt" and "nul .txt" alike as the device, in any folder.
            int dot = segment.IndexOf('.');
            string stem = (dot < 0 ? segment : segment.Substring(0, dot)).TrimEnd();
            return !s_DeviceNames.Contains(stem);
        }

        /// <summary>
        /// <paramref name="relative"/> (a path inside a package, checked by
        /// <see cref="Normalise"/>) as a full path under the folder
        /// <paramref name="root"/>; refuses, with a <see cref="ModException"/>,
        /// any path that would resolve outside it (#1063). For writing a
        /// package's files to disk.
        /// </summary>
        public static string Under(string root, string relative)
        {
            string folder = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(folder, Normalise(relative).Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(folder, StringComparison.Ordinal) || full.Length == folder.Length)
            {
                throw new ModException($"'{relative}' would be written outside {root}");
            }

            return full;
        }
    }

    /// <summary>
    /// One package: its manifest and read-only access to its files. Opened from
    /// a packed <c>.osmod</c> zip or, for development and the base game in the
    /// editor, from a folder with a <c>manifest.toml</c> at its root.
    /// </summary>
    public sealed class ModPackage : IDisposable
    {
        public ModManifest Manifest { get; }
        /// <summary>Where it was opened from, for messages.</summary>
        public string Location { get; }

        public string Id => Manifest.Id;
        public SemVersion Version => Manifest.Version;

        /// <summary>
        /// Most bytes a package may hold once unpacked (like <see cref="GitPackageCheck.MaxBytes"/>),
        /// and most files: a small archive cannot inflate into gigabytes (#508).
        /// </summary>
        public const long MaxUnpackedBytes = 1L << 30;
        public const int MaxFiles = 65_536;

        /// <summary>A folder, until a signature check reads it into memory (<see cref="LoadIntoMemory"/>).</summary>
        IFileSource m_Files;
        readonly object m_Gate = new object();

        ModPackage(ModManifest manifest, string location, IFileSource files)
        {
            Manifest = manifest;
            Location = location;
            m_Files = files;
        }

        public override string ToString() => $"{Id} {Version}";

        /// <summary>Opens a .osmod file or a package folder.</summary>
        public static ModPackage Open(string path) => Open(path, MaxUnpackedBytes, MaxFiles);

        /// <summary><see cref="Open(string)"/> with other limits, for tests.</summary>
        internal static ModPackage Open(string path, long maxBytes, int maxFiles)
        {
            // Anything the file system throws (a locked or unreadable file, a
            // broken archive) is this package's problem only (#508).
            try
            {
                return OpenUnchecked(path, maxBytes, maxFiles);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is ArgumentException)
            {
                throw new ModException($"{Path.GetFileName(path)} could not be read: {e.Message}", e);
            }
        }

        static ModPackage OpenUnchecked(string path, long maxBytes, int maxFiles)
        {
            IFileSource files;
            if (Directory.Exists(path))
            {
                files = new FolderSource(path);
            }
            else if (File.Exists(path))
            {
                try
                {
                    files = new ZipSource(path, maxBytes, maxFiles);
                }
                catch (InvalidDataException e)
                {
                    throw new ModException($"{Path.GetFileName(path)} is not a valid package archive", e);
                }
            }
            else
            {
                throw new ModException($"no package at {path}");
            }

            try
            {
                if (!files.Exists(ModManifest.FileName))
                {
                    throw new ModException($"{Path.GetFileName(path)} has no {ModManifest.FileName} at its root");
                }

                // Checked before it is inflated and decoded (#1068).
                if (files.Size(ModManifest.FileName) > ModManifest.MaxTextLength)
                {
                    throw new ModException($"{Path.GetFileName(path)}: {ModManifest.FileName} is larger than {ModManifest.MaxTextLength / 1024} KB");
                }

                ModManifest manifest;
                try
                {
                    manifest = ModManifest.Parse(Encoding.UTF8.GetString(StripBom(files.ReadBytes(ModManifest.FileName))));
                }
                catch (ModException e)
                {
                    throw new ModException($"{Path.GetFileName(path)}: {e.Message}", e);
                }

                return new ModPackage(manifest, path, files);
            }
            catch
            {
                files.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Reads a folder package's files into memory, once, so what a
        /// signature check hashes is exactly what the game then reads, even
        /// if the folder changes afterwards (a git update, #517). Packed
        /// packages already read only what they opened (their archive stays
        /// open, shared for reading only, and is checked when opened again),
        /// and in-memory ones are in memory; for them it does nothing. The
        /// folder is then no longer on disk for <see cref="FolderOnDisk"/>.
        /// </summary>
        internal void LoadIntoMemory()
        {
            lock (m_Gate)
            {
                if (!(m_Files is FolderSource folder)) return;
                var memory = new MemorySource();
                long total = 0;
                try
                {
                    foreach (string p in folder.List())
                    {
                        if (memory.Files.Count >= MaxFiles) throw new ModException($"{Id} has more than {MaxFiles} files");
                        total += folder.Length(p);
                        if (total > MaxUnpackedBytes) throw new ModException($"{Id} is larger than {MaxUnpackedBytes / (1024 * 1024)} MB");
                        memory.Files[p] = folder.ReadBytes(p);
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    throw new ModException($"{Id} could not be read: {e.Message}", e);
                }

                m_Files = memory;
            }
        }

        /// <summary>Builds a package from a manifest and in-memory files, for tests and generated content.</summary>
        public static ModPackage FromMemory(string manifestToml, IDictionary<string, string> files = null)
        {
            var source = new MemorySource();
            source.Files[ModManifest.FileName] = Encoding.UTF8.GetBytes(manifestToml);
            if (files != null)
            {
                foreach (KeyValuePair<string, string> f in files)
                {
                    source.Files[ModPaths.Normalise(f.Key)] = Encoding.UTF8.GetBytes(f.Value);
                }
            }

            ModManifest manifest = ModManifest.Parse(manifestToml);
            return new ModPackage(manifest, $"memory:{manifest.Id}", source);
        }

        /// <summary>Like <see cref="FromMemory(string, IDictionary{string, string})"/>, with binary files (pictures).</summary>
        public static ModPackage FromMemoryBinary(string manifestToml, IDictionary<string, byte[]> files)
        {
            var source = new MemorySource();
            source.Files[ModManifest.FileName] = Encoding.UTF8.GetBytes(manifestToml);
            foreach (KeyValuePair<string, byte[]> f in files ?? new Dictionary<string, byte[]>())
            {
                source.Files[ModPaths.Normalise(f.Key)] = f.Value;
            }

            ModManifest manifest = ModManifest.Parse(manifestToml);
            return new ModPackage(manifest, $"memory:{manifest.Id}", source);
        }

        /// <summary>
        /// Opens every package in a folder: *.osmod files, sub-folders with a
        /// manifest, and the folders a sub-folder's <c>packages.toml</c> lists
        /// (a git repository holding several packages, #921; nothing else in
        /// it is a package). Unreadable packages are skipped and reported in
        /// <paramref name="errors"/>.
        /// </summary>
        public static List<ModPackage> OpenFolder(string folder, List<string> errors = null)
        {
            var packages = new List<ModPackage>();
            if (!Directory.Exists(folder))
            {
                return packages;
            }

            List<string> candidates;
            try
            {
                candidates = Directory.GetFiles(folder, "*" + ModPaths.Extension)
                    .Concat(Directory.GetDirectories(folder).SelectMany(d => GitPackageLayout.PackageFolders(d, errors)))
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .ToList();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                errors?.Add($"{folder} could not be read: {e.Message}");
                return packages;
            }

            foreach (string path in candidates)
            {
                try
                {
                    packages.Add(Open(path));
                }
                catch (ModException e)
                {
                    errors?.Add(e.Message);
                }
                catch (OutOfMemoryException)
                {
                    // One package that cannot be held is that package's failure, not the whole list's (#1068).
                    errors?.Add($"{Path.GetFileName(path)} is too large to open");
                }
            }

            return packages;
        }

        /// <summary>Whether the package has the file; never for a name no package may have (<see cref="ModPaths.Normalise"/>).</summary>
        public bool Exists(string path)
        {
            string p;
            try
            {
                p = ModPaths.Normalise(path);
            }
            catch (ModException)
            {
                return false;
            }

            return m_Files.Exists(p);
        }

        /// <summary>A file's size in bytes, without reading it; the file must exist.</summary>
        public long FileSize(string path) => m_Files.Size(ModPaths.Normalise(path));

        public byte[] ReadBytes(string path)
        {
            string p = ModPaths.Normalise(path);
            if (!m_Files.Exists(p))
            {
                throw new ModException($"{Id} has no file '{p}'");
            }

            return m_Files.ReadBytes(p);
        }

        public string ReadText(string path) => Encoding.UTF8.GetString(StripBom(ReadBytes(path)));

        /// <summary>Every file in the package, sorted, with canonical paths.</summary>
        public IReadOnlyList<string> ListFiles() => m_Files.List().OrderBy(p => p, StringComparer.Ordinal).ToList();

        /// <summary>
        /// The folder on disk that holds the files under <paramref name="path"/>
        /// when the package is a plain folder; null for packed packages (use
        /// <see cref="ExtractFolder"/>) or when there is no such folder.
        /// </summary>
        public string FolderOnDisk(string path)
        {
            // Checked first, packed or not: callers build cache paths from the same path (#1063).
            string relative = ModPaths.Normalise(path.TrimEnd('/'));
            if (!(m_Files is FolderSource folder))
            {
                return null;
            }

            string full = Path.Combine(folder.Root, relative.Replace('/', Path.DirectorySeparatorChar));
            return Directory.Exists(full) ? full : null;
        }

        /// <summary>
        /// The path on disk of one file of a plain folder package, whether or not it is there;
        /// null for a package that is packed or was read into memory (<see cref="LoadIntoMemory"/>).
        /// </summary>
        public string FileOnDisk(string path)
        {
            string relative = ModPaths.Normalise(path);
            return m_Files is FolderSource folder ? Path.Combine(folder.Root, relative.Replace('/', Path.DirectorySeparatorChar)) : null;
        }

        /// <summary>
        /// Writes every file under <paramref name="path"/> (a folder inside the
        /// package) to <paramref name="destination"/>, keeping the layout below
        /// it. Returns how many files were written.
        /// </summary>
        public int ExtractFolder(string path, string destination)
        {
            string prefix = ModPaths.Normalise(path.TrimEnd('/')) + "/";
            int count = 0;
            foreach (string file in ListFiles().Where(f => f.StartsWith(prefix, StringComparison.Ordinal)))
            {
                // Checked again here, whatever the source checked when it opened: nothing is written outside the destination (#1063).
                string target = ModPaths.Under(destination, file.Substring(prefix.Length));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllBytes(target, ReadBytes(file));
                count++;
            }

            return count;
        }

        /// <summary>
        /// One of the process's shared set (<see cref="InstalledPackages"/>):
        /// many callers hold it, so <see cref="Dispose"/> leaves it open.
        /// </summary>
        internal bool Shared { get; set; }

        /// <summary>
        /// Lets go of the package's file (a packed package keeps its archive
        /// open). A read afterwards opens it again. Does nothing for a package
        /// of the shared set.
        /// </summary>
        public void Dispose()
        {
            if (!Shared) m_Files.Dispose();
        }

        static byte[] StripBom(byte[] bytes) =>
            bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? bytes.Skip(3).ToArray() : bytes;

        /// <summary>
        /// Packs a package folder into a .osmod file. Entries are written in
        /// sorted order with a fixed timestamp, so the same folder always gives
        /// the same bytes. Like opening the folder, it leaves out <c>.meta</c>
        /// files and a <c>.git/</c> folder, so the packed package has exactly
        /// the files the folder package has (and the same signature and content hash).
        /// </summary>
        public static void Pack(string folder, string outputFile)
        {
            if (!File.Exists(Path.Combine(folder, ModManifest.FileName)))
            {
                throw new ModException($"{folder} has no {ModManifest.FileName}");
            }

            // Validates the manifest before writing anything.
            ModManifest.Parse(File.ReadAllText(Path.Combine(folder, ModManifest.FileName)));

            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var entries = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                .Select(f => (full: f, name: Path.GetFullPath(f).Substring(root.Length).Replace('\\', '/')))
                .Where(e => !e.name.StartsWith(".git/", StringComparison.Ordinal)) // like the folder listing: a git clone's own history is not content
                .OrderBy(e => e.name, StringComparer.Ordinal)
                .ToList();

            string dir = Path.GetDirectoryName(Path.GetFullPath(outputFile));
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using FileStream stream = File.Create(outputFile);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
            var timestamp = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
            foreach ((string full, string name) in entries)
            {
                ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = timestamp;
                using Stream output = entry.Open();
                byte[] bytes = File.ReadAllBytes(full);
                output.Write(bytes, 0, bytes.Length);
            }
        }

        interface IFileSource : IDisposable
        {
            bool Exists(string path);
            byte[] ReadBytes(string path);
            /// <summary>Bytes of the file once read, known without reading it.</summary>
            long Size(string path);
            IEnumerable<string> List();
        }

        sealed class FolderSource : IFileSource
        {
            readonly string m_Root;

            /// <summary>The paths <see cref="List"/> gave last; read again when a path is not in it.</summary>
            HashSet<string> m_Listed;

            public FolderSource(string root)
            {
                m_Root = Path.GetFullPath(root);
            }

            public string Root => m_Root;

            string Full(string path) => Path.Combine(m_Root, path.Replace('/', Path.DirectorySeparatorChar));

            /// <summary>
            /// Only files the listing has, the ones a signature covers: never a
            /// <c>.meta</c> file or anything under <c>.git/</c>, whatever the
            /// spelling (case, a Windows short name such as <c>PLUGIN~1.MET</c>,
            /// trailing dots), #517.
            /// </summary>
            bool IsListed(string path)
            {
                HashSet<string> listed = m_Listed;
                if (listed != null && listed.Contains(path)) return true;
                // Windows and macOS usually ignore case: a differently cased name of a listed file is the same file.
                StringComparer comparer = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                    ? StringComparer.OrdinalIgnoreCase
                    : StringComparer.Ordinal;
                listed = new HashSet<string>(List(), comparer);
                m_Listed = listed;
                return listed.Contains(path);
            }

            public bool Exists(string path) => IsListed(path) && File.Exists(Full(path));

            public byte[] ReadBytes(string path)
            {
                if (!IsListed(path)) throw new ModException($"'{path}' is not one of the package's files");
                return File.ReadAllBytes(Full(path));
            }

            public long Length(string path) => new FileInfo(Full(path)).Length;

            public long Size(string path) => Length(path);

            public IEnumerable<string> List()
            {
                string root = m_Root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                return Directory.GetFiles(m_Root, "*", SearchOption.AllDirectories)
                    .Where(f => !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    .Select(f => Path.GetFullPath(f).Substring(root.Length).Replace('\\', '/'))
                    .Where(p => !p.StartsWith(".git/", StringComparison.Ordinal)); // a package installed from git (#405)
            }

            public void Dispose()
            {
            }
        }

        /// <summary>
        /// A packed package, read when its files are read (#1011): opening it
        /// reads only the archive's directory, and an entry is inflated each
        /// time it is read, so a set of packages costs no more memory than the
        /// files the game holds on to. The file stays open, shared for reading
        /// and deletion only, so what is read is what was opened even if the
        /// file is replaced or removed meanwhile (an update, #517); once
        /// disposed, a read opens it again, and refuses if it changed.
        ///
        /// The limits of #508 hold: at most <paramref name="maxFiles"/>
        /// entries, the sizes the entries declare add up to at most
        /// <paramref name="maxBytes"/>, and an entry that inflates past what
        /// it declares is refused while it is read, so the bytes actually
        /// inflated are bounded as well.
        /// </summary>
        sealed class ZipSource : IFileSource
        {
            readonly string m_File;
            readonly string m_Shown;
            readonly long m_MaxBytes;
            readonly int m_MaxFiles;
            readonly object m_Gate = new object();
            readonly long m_Length;
            readonly DateTime m_Written;

            /// <summary>Canonical path to its entry in <see cref="m_Zip"/>; kept when the archive is let go, for listing.</summary>
            Dictionary<string, ZipArchiveEntry> m_Entries;
            ZipArchive m_Zip;

            public ZipSource(string file, long maxBytes, int maxFiles)
            {
                m_File = Path.GetFullPath(file);
                m_Shown = Path.GetFileName(file);
                m_MaxBytes = maxBytes;
                m_MaxFiles = maxFiles;
                var info = new FileInfo(m_File);
                m_Length = info.Length;
                m_Written = info.LastWriteTimeUtc;
                OpenArchive();
            }

            /// <summary>Opens the archive and reads its directory, checking every name and the limits. Under the gate, or from the constructor.</summary>
            void OpenArchive()
            {
                var stream = new FileStream(m_File, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                ZipArchive zip = null;
                try
                {
                    if (m_Entries != null && (stream.Length != m_Length || File.GetLastWriteTimeUtc(m_File) != m_Written))
                    {
                        throw new ModException($"{m_Shown} changed on disk after it was opened; open the packages again");
                    }

                    zip = new ZipArchive(stream, ZipArchiveMode.Read);
                    if (zip.Entries.Count > m_MaxFiles)
                    {
                        throw new ModException($"{m_Shown} has {zip.Entries.Count} entries; at most {m_MaxFiles} are allowed");
                    }

                    var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
                    long declared = 0;
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
                        {
                            continue; // folder entry
                        }

                        string name;
                        try
                        {
                            name = ModPaths.Normalise(entry.FullName);
                        }
                        catch (ModException)
                        {
                            throw new ModException($"{m_Shown} contains an unsafe path '{entry.FullName}'");
                        }

                        if (entry.Length < 0 || entry.Length > m_MaxBytes - declared)
                        {
                            throw new ModException($"{m_Shown} unpacks to more than {m_MaxBytes / (1024 * 1024)} MB");
                        }

                        declared += entry.Length;
                        entries[name] = entry; // the last of two entries with one name wins, as it always did
                    }

                    m_Entries = entries;
                    m_Zip = zip;
                }
                catch
                {
                    if (zip != null) zip.Dispose();
                    else stream.Dispose();
                    throw;
                }
            }

            public bool Exists(string path) => m_Entries.ContainsKey(path);

            public long Size(string path) => m_Entries[path].Length;

            public IEnumerable<string> List() => m_Entries.Keys;

            public byte[] ReadBytes(string path)
            {
                lock (m_Gate)
                {
                    try
                    {
                        if (m_Zip == null) OpenArchive();
                        ZipArchiveEntry entry = m_Entries[path];
                        long declared = entry.Length;
                        using Stream s = entry.Open();
                        // The declared size only sizes the first buffer (never more than 16 MB of it), and the entry
                        // may not inflate past it: the sizes were checked against the limit when the archive opened.
                        using var memory = new MemoryStream((int)Math.Min(declared, 16L << 20));
                        byte[] buffer = new byte[(int)Math.Min(Math.Max(declared, 1), 81920)];
                        long total = 0;
                        int read;
                        while ((read = s.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            total += read;
                            if (total > declared)
                            {
                                throw new ModException($"{m_Shown}: '{path}' unpacks to more than the {declared} bytes it declares");
                            }

                            memory.Write(buffer, 0, read);
                        }

                        return memory.ToArray();
                    }
                    catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)
                    {
                        throw new ModException($"{m_Shown}: '{path}' could not be read: {e.Message}", e);
                    }
                }
            }

            public void Dispose()
            {
                lock (m_Gate)
                {
                    m_Zip?.Dispose();
                    m_Zip = null;
                }
            }
        }

        sealed class MemorySource : IFileSource
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public bool Exists(string path) => Files.ContainsKey(path);
            public byte[] ReadBytes(string path) => Files[path];
            public long Size(string path) => Files[path].Length;
            public IEnumerable<string> List() => Files.Keys;

            public void Dispose()
            {
            }
        }
    }
}
