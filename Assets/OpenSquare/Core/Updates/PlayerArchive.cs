using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace OpenSquare.Core.Updates
{
    /// <summary>Why a self-upgrade stopped (issue #869): the message says what was refused, for the log and the notice's tooltip.</summary>
    public sealed class UpgradeRefused : Exception
    {
        public UpgradeRefused(string message) : base(message)
        {
        }

        public UpgradeRefused(string message, Exception inner) : base(message, inner)
        {
        }
    }

    /// <summary>
    /// Unpacks a downloaded player (issue #869): the Windows zip or the
    /// Linux tar.gz, into a new folder. Every byte is treated as hostile,
    /// even after its SHA-256 has been checked: a name that leaves the folder
    /// (<c>..</c>, a rooted path, a drive, a stream after a colon), a name
    /// Windows would read as another (a trailing dot or space, a device such
    /// as <c>NUL</c>), the same name twice (also differing only in case), a
    /// link, a device or any other special entry, an entry that inflates past
    /// its stated size, more than <see cref="MaxEntries"/> entries or more than
    /// <see cref="MaxTotalBytes"/> in all, and an archive that ends early are
    /// each refused, and the folder is then deleted. Nothing in the archive
    /// is run or opened as anything but bytes. Unity-free.
    /// </summary>
    public static class PlayerArchive
    {
        public const int MaxEntries = 50000;

        public const long MaxTotalBytes = 24L * 1024 * 1024 * 1024;

        public const int MaxNameLength = 400;

        /// <summary>The folder the upgrade works in, inside the game's folder; no archive may bring one of that name.</summary>
        public const string StageFolderName = "OpenSquare-upgrade";

        static readonly HashSet<string> s_Devices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        /// <summary>
        /// Unpacks <paramref name="archive"/> into <paramref name="destination"/>,
        /// which must not exist yet. <paramref name="markExecutable"/> is called
        /// with each file the tar marks executable (the Linux player sets the
        /// mode; null to ignore). Throws <see cref="UpgradeRefused"/>, leaving
        /// no folder, when anything is wrong.
        /// </summary>
        public static void Extract(string archive, PlayerPlatform platform, string version, string destination,
            CancellationToken cancel, Action<string> markExecutable = null)
        {
            if (Directory.Exists(destination) || File.Exists(destination)) throw new UpgradeRefused("the folder to unpack into already exists");
            Directory.CreateDirectory(destination);
            try
            {
                var state = new State(Path.GetFullPath(destination), ReleaseFiles.ArchiveFolder(version, platform), cancel);
                if (platform == PlayerPlatform.WindowsX64) ExtractZip(archive, state);
                else if (platform == PlayerPlatform.LinuxX64) ExtractTarGz(archive, state, markExecutable);
                else throw new UpgradeRefused("no player is built for this system");

                string exe = ReleaseFiles.ExecutableName(platform);
                if (!File.Exists(Path.Combine(destination, exe)) || !Directory.Exists(Path.Combine(destination, "OpenSquare_Data")))
                {
                    throw new UpgradeRefused("the archive holds no " + exe + " and OpenSquare_Data");
                }
            }
            catch (Exception e)
            {
                DeleteFolder(destination);
                if (e is UpgradeRefused || e is OperationCanceledException) throw;
                if (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
                {
                    throw new UpgradeRefused("the archive could not be unpacked: " + e.Message, e);
                }

                throw;
            }
        }

        sealed class State
        {
            public readonly string Root;
            public readonly string Strip;
            public readonly CancellationToken Cancel;
            // Case-insensitive: Windows would write two names that differ only in case to one file.
            public readonly HashSet<string> Files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> Folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public int Entries;
            public long Total;

            public State(string root, string strip, CancellationToken cancel)
            {
                Root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                Strip = strip;
                Cancel = cancel;
            }

            public void Count()
            {
                Cancel.ThrowIfCancellationRequested();
                if (++Entries > MaxEntries) throw new UpgradeRefused("the archive has more than " + MaxEntries + " entries");
            }
        }

        /// <summary>
        /// The relative path an archive's entry name stands for, with
        /// <c>/</c> between parts, or null for the archive's own top folder.
        /// Throws <see cref="UpgradeRefused"/> for any name that is not a
        /// plain path inside the folder. Public for the tests.
        /// </summary>
        public static string SafeRelative(string name, string strip)
        {
            if (string.IsNullOrEmpty(name)) throw new UpgradeRefused("an entry has no name");
            if (name.Length > MaxNameLength) throw new UpgradeRefused("an entry's name is too long");
            string n = name.Replace('\\', '/');
            if (n.StartsWith("./", StringComparison.Ordinal)) n = n.Substring(2);
            n = n.TrimEnd('/'); // a folder entry
            if (n.Length == 0) return null;
            if (n[0] == '/') throw new UpgradeRefused("the entry " + Shown(name) + " is a rooted path");
            string[] parts = n.Split('/');
            foreach (string part in parts)
            {
                if (part.Length == 0 || part == "." || part == "..") throw new UpgradeRefused("the entry " + Shown(name) + " leaves its folder");
                if (part.Length > 255) throw new UpgradeRefused("the entry " + Shown(name) + " has a part too long");
                foreach (char ch in part)
                {
                    // '~' too: Windows' short names ("OPENSQ~1") could stand for another file or folder.
                    if (ch < 0x20 || ch == 0x7f || ch == ':' || ch == '*' || ch == '?' || ch == '"' || ch == '<' || ch == '>' || ch == '|' || ch == '~')
                    {
                        throw new UpgradeRefused("the entry " + Shown(name) + " has a character no file name may have");
                    }
                }

                if (part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal) || part.StartsWith(" ", StringComparison.Ordinal))
                {
                    throw new UpgradeRefused("the entry " + Shown(name) + " ends in a dot or a space");
                }

                int dot = part.IndexOf('.');
                if (s_Devices.Contains(dot < 0 ? part : part.Substring(0, dot))) throw new UpgradeRefused("the entry " + Shown(name) + " is a device name");
            }

            int start = 0;
            if (strip != null)
            {
                if (parts[0] != strip) throw new UpgradeRefused("the entry " + Shown(name) + " is not in the folder " + strip);
                if (parts.Length == 1) return null;
                start = 1;
            }

            if (string.Equals(parts[start], StageFolderName, StringComparison.OrdinalIgnoreCase))
            {
                throw new UpgradeRefused("the archive brings a folder named " + StageFolderName);
            }

            return string.Join("/", parts, start, parts.Length - start);
        }

        static string Shown(string name) => "'" + ReleaseInfo.Plain(name, 80, singleLine: true) + "'";

        /// <summary>
        /// The full path for a checked relative path, refused if the archive
        /// gave the name before (a folder given twice is skipped: null) or if
        /// it would land outside the root all the same.
        /// </summary>
        static string Target(State state, string relative, bool folder)
        {
            if (state.Files.Contains(relative)) throw new UpgradeRefused("the archive has '" + relative + "' twice");
            if (folder)
            {
                if (!state.Folders.Add(relative)) return null;
            }
            else
            {
                if (state.Folders.Contains(relative)) throw new UpgradeRefused("the archive has '" + relative + "' twice");
                state.Files.Add(relative);
            }

            string full = Path.GetFullPath(Path.Combine(state.Root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(state.Root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new UpgradeRefused("the entry '" + relative + "' leaves its folder");
            }

            return full;
        }

        static void ExtractZip(string archive, State state)
        {
            using (FileStream file = File.OpenRead(archive))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
            {
                if (zip.Entries.Count > MaxEntries) throw new UpgradeRefused("the archive has more than " + MaxEntries + " entries");
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    state.Count();
                    bool folder = entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal);
                    string relative = SafeRelative(entry.FullName, state.Strip);
                    if (relative == null) continue;
                    string full = Target(state, relative, folder);
                    if (full == null) continue;
                    if (folder)
                    {
                        if (entry.Length != 0) throw new UpgradeRefused("the folder entry '" + relative + "' has content");
                        Directory.CreateDirectory(full);
                        continue;
                    }

                    if (entry.Length < 0 || entry.Length > MaxTotalBytes - state.Total) throw new UpgradeRefused("the archive unpacks to too much");
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    using (Stream from = entry.Open())
                    using (var to = new FileStream(full, FileMode.CreateNew, FileAccess.Write))
                    {
                        // At most the stated size: an entry that inflates past it is refused.
                        long copied = Copy(from, to, entry.Length, state.Cancel, allowShort: false);
                        if (from.ReadByte() >= 0) throw new UpgradeRefused("the entry '" + relative + "' is larger than it says");
                        state.Total += copied;
                    }
                }
            }
        }

        /// <summary>Copies exactly <paramref name="length"/> bytes; an early end is refused (the archive is cut short).</summary>
        static long Copy(Stream from, Stream to, long length, CancellationToken cancel, bool allowShort)
        {
            var buffer = new byte[81920];
            long left = length;
            while (left > 0)
            {
                cancel.ThrowIfCancellationRequested();
                int n = from.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                if (n <= 0)
                {
                    if (allowShort) break;
                    throw new UpgradeRefused("the archive ends early");
                }

                to.Write(buffer, 0, n);
                left -= n;
            }

            return length - left;
        }

        // ---------- tar ----------

        static void ExtractTarGz(string archive, State state, Action<string> markExecutable)
        {
            using (FileStream file = File.OpenRead(archive))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            {
                ExtractTar(gzip, state, markExecutable);
            }
        }

        /// <summary>Reads a tar stream (ustar, GNU long names, pax headers); the tests reach it through <see cref="ExtractTarStream"/>.</summary>
        static void ExtractTar(Stream tar, State state, Action<string> markExecutable)
        {
            var header = new byte[512];
            string longName = null;
            string paxPath = null;
            long? paxSize = null;
            while (true)
            {
                state.Cancel.ThrowIfCancellationRequested();
                if (!ReadBlock(tar, header)) throw new UpgradeRefused("the archive ends early");
                if (IsZero(header))
                {
                    // The end: two zero blocks (the second is not required by every tar, so one is taken).
                    return;
                }

                if (!ChecksumMatches(header)) throw new UpgradeRefused("an entry's header is damaged");
                state.Count();
                char type = (char)header[156];
                long headerSize = Octal(header, 124, 12);
                if (headerSize < 0) throw new UpgradeRefused("an entry's header is damaged");
                switch (type)
                {
                    case 'L':
                        // GNU: the next entry's name is this entry's data.
                        if (headerSize > MaxNameLength + 1) throw new UpgradeRefused("an entry's name is too long");
                        longName = NulEnded(ReadData(tar, headerSize));
                        continue;
                    case 'x':
                        if (headerSize > 64 * 1024) throw new UpgradeRefused("a pax header is too large");
                        ReadPax(ReadData(tar, headerSize), out paxPath, out paxSize);
                        continue;
                    case 'g':
                        Skip(tar, headerSize, state.Cancel); // global pax settings: none is used
                        continue;
                }

                long size = paxSize ?? headerSize;
                if (size > MaxTotalBytes - state.Total) throw new UpgradeRefused("the archive unpacks to too much");
                string name = paxPath ?? longName ?? HeaderName(header);

                longName = null;
                paxPath = null;
                paxSize = null;
                if (type == '5')
                {
                    string relativeFolder = SafeRelative(name, state.Strip);
                    if (relativeFolder != null)
                    {
                        string folder = Target(state, relativeFolder, true);
                        if (folder != null) Directory.CreateDirectory(folder);
                    }

                    Skip(tar, size, state.Cancel);
                    continue;
                }

                if (type != '0' && type != '\0')
                {
                    throw new UpgradeRefused("the entry " + Shown(name) + " is a link or a special file");
                }

                string relative = SafeRelative(name, state.Strip);
                if (relative == null) throw new UpgradeRefused("a file stands for the archive's folder");
                string full = Target(state, relative, false);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                using (var to = new FileStream(full, FileMode.CreateNew, FileAccess.Write))
                {
                    Copy(tar, to, size, state.Cancel, allowShort: false);
                }

                state.Total += size;
                SkipPadding(tar, size);
                long mode = Octal(header, 100, 8);
                if (mode > 0 && (mode & 0x49) != 0) markExecutable?.Invoke(full); // any x bit (0111)
            }
        }

        /// <summary>For the tests: unpacks a plain (not gzipped) tar stream, as <see cref="Extract"/> does.</summary>
        public static void ExtractTarStream(Stream tar, string destination, string strip, CancellationToken cancel, Action<string> markExecutable = null)
        {
            if (Directory.Exists(destination)) throw new UpgradeRefused("the folder to unpack into already exists");
            Directory.CreateDirectory(destination);
            try
            {
                ExtractTar(tar, new State(Path.GetFullPath(destination), strip, cancel), markExecutable);
            }
            catch
            {
                DeleteFolder(destination);
                throw;
            }
        }

        static bool ReadBlock(Stream s, byte[] block)
        {
            int read = 0;
            while (read < block.Length)
            {
                int n = s.Read(block, read, block.Length - read);
                if (n <= 0) return false;
                read += n;
            }

            return true;
        }

        static bool IsZero(byte[] block)
        {
            foreach (byte b in block)
            {
                if (b != 0) return false;
            }

            return true;
        }

        static bool ChecksumMatches(byte[] h)
        {
            long stored = Octal(h, 148, 8);
            long sum = 0;
            for (int i = 0; i < 512; i++) sum += i >= 148 && i < 156 ? 32 : h[i];
            return stored == sum;
        }

        /// <summary>An octal field, or a GNU base-256 one (high bit set); -1 when it is neither.</summary>
        static long Octal(byte[] h, int offset, int length)
        {
            if ((h[offset] & 0x80) != 0)
            {
                // Base-256: the rest of the field, big-endian. Negative sizes are refused by the callers.
                long v = h[offset] & 0x7f;
                for (int i = 1; i < length; i++)
                {
                    if (v > (long.MaxValue >> 8)) return -1;
                    v = (v << 8) | h[offset + i];
                }

                return v;
            }

            long value = 0;
            bool any = false;
            for (int i = offset; i < offset + length; i++)
            {
                byte b = h[i];
                if (b == 0 || b == (byte)' ')
                {
                    if (any) break;
                    continue;
                }

                if (b < '0' || b > '7') return -1;
                if (value > (long.MaxValue >> 3)) return -1;
                value = value * 8 + (b - '0');
                any = true;
            }

            return any ? value : 0;
        }

        static string HeaderName(byte[] h)
        {
            string name = Field(h, 0, 100);
            // ustar ("ustar\0"), not GNU ("ustar  "), may put the start of the path in "prefix".
            if (h[257] == 'u' && h[258] == 's' && h[259] == 't' && h[260] == 'a' && h[261] == 'r' && h[262] == 0)
            {
                string prefix = Field(h, 345, 155);
                if (prefix.Length > 0) name = prefix + "/" + name;
            }

            return name;
        }

        static string Field(byte[] h, int offset, int length)
        {
            int end = offset;
            while (end < offset + length && h[end] != 0) end++;
            return Encoding.UTF8.GetString(h, offset, end - offset);
        }

        static byte[] ReadData(Stream tar, long size)
        {
            var data = new byte[size];
            if (!ReadBlockOf(tar, data)) throw new UpgradeRefused("the archive ends early");
            SkipPadding(tar, size);
            return data;
        }

        static string NulEnded(byte[] data)
        {
            int end = Array.IndexOf(data, (byte)0);
            return Encoding.UTF8.GetString(data, 0, end < 0 ? data.Length : end);
        }

        static bool ReadBlockOf(Stream s, byte[] data)
        {
            int read = 0;
            while (read < data.Length)
            {
                int n = s.Read(data, read, data.Length - read);
                if (n <= 0) return false;
                read += n;
            }

            return true;
        }

        /// <summary>The <c>path</c> and <c>size</c> of a pax header ("&lt;length&gt; &lt;key&gt;=&lt;value&gt;\n" records, lengths in bytes).</summary>
        static void ReadPax(byte[] data, out string path, out long? size)
        {
            path = null;
            size = null;
            int at = 0;
            while (at < data.Length)
            {
                int space = Array.IndexOf(data, (byte)' ', at);
                if (space < 0) throw new UpgradeRefused("a pax header is damaged");
                string count = Encoding.ASCII.GetString(data, at, space - at);
                if (!int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out int length)
                    || length <= space - at + 1 || length > data.Length - at || data[at + length - 1] != (byte)'\n')
                {
                    throw new UpgradeRefused("a pax header is damaged");
                }

                string record = Encoding.UTF8.GetString(data, space + 1, at + length - space - 2);
                int eq = record.IndexOf('=');
                if (eq > 0)
                {
                    string key = record.Substring(0, eq);
                    string value = record.Substring(eq + 1);
                    if (key == "path")
                    {
                        path = value;
                    }
                    else if (key == "size")
                    {
                        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long s)) throw new UpgradeRefused("a pax header is damaged");
                        size = s;
                    }
                    else if (key == "linkpath")
                    {
                        throw new UpgradeRefused("the archive has a link");
                    }
                }

                at += length;
            }
        }

        static void Skip(Stream tar, long size, CancellationToken cancel)
        {
            Copy(tar, Stream.Null, size, cancel, allowShort: false);
            SkipPadding(tar, size);
        }

        static void SkipPadding(Stream tar, long size)
        {
            int pad = (int)((512 - size % 512) % 512);
            if (pad == 0) return;
            var buffer = new byte[pad];
            if (!ReadBlockOf(tar, buffer)) throw new UpgradeRefused("the archive ends early");
        }

        /// <summary>Deletes a folder and everything in it, quietly when it cannot.</summary>
        public static void DeleteFolder(string folder)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
