using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// The parsed asset files of each package, kept on disk between launches
    /// (#1030) under the game's cache folder, as the thumbnails are. Parsing
    /// the TOML of every <c>asset.toml</c> is most of the time a catalogue
    /// takes to build; the files are still read each time, and an entry is
    /// used only while its file's text has the same SHA-256, so an edited,
    /// updated or replaced package is parsed afresh without anyone clearing
    /// anything. One file per package id, version and place. A cache file
    /// that is damaged, too big or of another format is ignored and written
    /// again. Plain C#, safe across threads; off until <see cref="Folder"/> is set.
    /// </summary>
    public static class ParsedAssetCache
    {
        const uint Magic = 0x4341534F; // "OSAC"

        /// <summary>The cache file's format; another number is read as no cache.</summary>
        public const int FormatVersion = 1;

        /// <summary>The largest cache file read (bytes): far more than every shipped asset's.</summary>
        public const long MaxFileBytes = 64L << 20;

        const int MaxEntries = 100_000;
        const int MaxCount = 1_000_000;
        const int MaxDepth = TomlLite.MaxDepth;

        static readonly object s_Gate = new object();
        static string s_Folder;

        /// <summary>Where the cache files go (the game sets it under its cache folder); null: no cache.</summary>
        public static string Folder
        {
            get { lock (s_Gate) return s_Folder; }
            set { lock (s_Gate) s_Folder = value; }
        }

        /// <summary>Asset files parsed because no entry fitted, and entries used, this session (tests and timings).</summary>
        public static long Parsed { get; private set; }

        public static long Hits { get; private set; }

        /// <summary>One package's entries while its assets are read: <see cref="Table"/> for each file, then <see cref="Save"/>.</summary>
        public sealed class Entries
        {
            readonly string m_Path;
            readonly Dictionary<string, (byte[] Hash, byte[] Table)> m_Old;
            readonly Dictionary<string, (byte[] Hash, byte[] Table)> m_Now = new Dictionary<string, (byte[], byte[])>(StringComparer.Ordinal);
            bool m_Changed;

            internal Entries(string path, Dictionary<string, (byte[], byte[])> old)
            {
                m_Path = path;
                m_Old = old;
            }

            /// <summary>
            /// The tables of the file at <paramref name="path"/> whose text is
            /// <paramref name="text"/>: from the cache when it has this very
            /// text, else parsed (and kept). Throws <see cref="ModException"/>
            /// as <see cref="AssetDefinition.ParseToml"/> does.
            /// </summary>
            public Dictionary<string, object> Table(string path, string text)
            {
                byte[] hash = Hash(text);
                if (m_Old.TryGetValue(path, out (byte[] Hash, byte[] Table) had) && Same(had.Hash, hash))
                {
                    Dictionary<string, object> table = TryRead(had.Table);
                    if (table != null)
                    {
                        m_Now[path] = had;
                        lock (s_Gate) Hits++;
                        return table; // a fresh copy each time: nobody shares what they get
                    }
                }

                Dictionary<string, object> parsed = AssetDefinition.ParseToml(text);
                lock (s_Gate) Parsed++;
                m_Now[path] = (hash, Write(parsed));
                m_Changed = true;
                return parsed;
            }

            /// <summary>Writes the package's entries back when any was added, or a file went; never throws.</summary>
            public void Save()
            {
                if (!m_Changed && m_Now.Count == m_Old.Count) return;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(m_Path));
                    string temp = m_Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    using (FileStream stream = File.Create(temp))
                    using (var w = new BinaryWriter(stream, Encoding.UTF8))
                    {
                        w.Write(Magic);
                        w.Write(FormatVersion);
                        w.Write(m_Now.Count);
                        foreach (KeyValuePair<string, (byte[] Hash, byte[] Table)> e in m_Now)
                        {
                            w.Write(e.Key);
                            w.Write(e.Value.Hash);
                            w.Write(e.Value.Table.Length);
                            w.Write(e.Value.Table);
                        }
                    }

                    if (File.Exists(m_Path)) File.Delete(m_Path);
                    File.Move(temp, m_Path);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // A cache that cannot be written only means parsing again next time.
                }
            }
        }

        /// <summary>The cache's entries for <paramref name="package"/>; null when there is no cache folder.</summary>
        public static Entries Open(ModPackage package)
        {
            string folder = Folder;
            if (string.IsNullOrEmpty(folder) || package == null) return null;
            string path = Path.Combine(folder, FileName(package));
            return new Entries(path, ReadFile(path));
        }

        /// <summary>The cache file of a package: its id, version and a short hash of where it was found.</summary>
        public static string FileName(ModPackage package)
        {
            var safe = new StringBuilder();
            foreach (char c in package.Id + "-" + package.Version)
            {
                safe.Append(char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' ? c : '_');
            }

            byte[] place = Hash(package.Location ?? string.Empty);
            return $"{safe}-{place[0]:x2}{place[1]:x2}{place[2]:x2}{place[3]:x2}.osac";
        }

        static Dictionary<string, (byte[], byte[])> ReadFile(string path)
        {
            var entries = new Dictionary<string, (byte[], byte[])>(StringComparer.Ordinal);
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length > MaxFileBytes) return entries;
                using FileStream stream = File.OpenRead(path);
                using var r = new BinaryReader(stream, Encoding.UTF8);
                if (r.ReadUInt32() != Magic || r.ReadInt32() != FormatVersion) return entries;
                int count = r.ReadInt32();
                if (count < 0 || count > MaxEntries) return entries;
                for (int i = 0; i < count; i++)
                {
                    string file = r.ReadString();
                    byte[] hash = r.ReadBytes(32);
                    int length = r.ReadInt32();
                    if (hash.Length != 32 || length < 0 || length > stream.Length - stream.Position) return new Dictionary<string, (byte[], byte[])>(StringComparer.Ordinal);
                    entries[file] = (hash, r.ReadBytes(length));
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                return new Dictionary<string, (byte[], byte[])>(StringComparer.Ordinal);
            }

            return entries;
        }

        static byte[] Hash(string text)
        {
            using SHA256 sha = SHA256.Create();
            return sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? string.Empty));
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }

            return true;
        }

        // ---------- The tables as bytes: strings, integers, floats, booleans, arrays, tables (TomlLite's kinds) ----------

        const byte KString = 1, KLong = 2, KDouble = 3, KBool = 4, KList = 5, KTable = 6;

        /// <summary>A file's tables as bytes; keys keep their order.</summary>
        public static byte[] Write(Dictionary<string, object> table)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true)) WriteValue(w, table);
            return stream.ToArray();
        }

        static void WriteValue(BinaryWriter w, object value)
        {
            switch (value)
            {
                case string s:
                    w.Write(KString);
                    w.Write(s);
                    break;
                case long l:
                    w.Write(KLong);
                    w.Write(l);
                    break;
                case double d:
                    w.Write(KDouble);
                    w.Write(d);
                    break;
                case bool b:
                    w.Write(KBool);
                    w.Write(b);
                    break;
                case List<object> list:
                    w.Write(KList);
                    w.Write(list.Count);
                    foreach (object item in list) WriteValue(w, item);
                    break;
                case Dictionary<string, object> table:
                    w.Write(KTable);
                    w.Write(table.Count);
                    foreach (KeyValuePair<string, object> e in table)
                    {
                        w.Write(e.Key);
                        WriteValue(w, e.Value);
                    }

                    break;
                default:
                    throw new ArgumentException($"no cache form for {value?.GetType().Name ?? "null"}");
            }
        }

        /// <summary>The tables <see cref="Write"/> wrote; null when the bytes are not such tables (damaged, cut short, too deep).</summary>
        public static Dictionary<string, object> TryRead(byte[] bytes)
        {
            try
            {
                using var r = new BinaryReader(new MemoryStream(bytes ?? Array.Empty<byte>()), Encoding.UTF8);
                object value = ReadValue(r, 0);
                return r.BaseStream.Position == r.BaseStream.Length ? value as Dictionary<string, object> : null;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is ArgumentException || e is FormatException)
            {
                return null;
            }
        }

        static object ReadValue(BinaryReader r, int depth)
        {
            if (depth > MaxDepth) throw new InvalidDataException("too deep");
            byte kind = r.ReadByte();
            switch (kind)
            {
                case KString: return r.ReadString();
                case KLong: return r.ReadInt64();
                case KDouble: return r.ReadDouble();
                case KBool: return r.ReadBoolean();
                case KList:
                {
                    int n = Count(r);
                    var list = new List<object>(Math.Min(n, 1024));
                    for (int i = 0; i < n; i++) list.Add(ReadValue(r, depth + 1));
                    return list;
                }

                case KTable:
                {
                    int n = Count(r);
                    var table = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (int i = 0; i < n; i++)
                    {
                        string key = r.ReadString();
                        table[key] = ReadValue(r, depth + 1);
                    }

                    return table;
                }

                default:
                    throw new InvalidDataException("unknown kind");
            }
        }

        static int Count(BinaryReader r)
        {
            int n = r.ReadInt32();
            // Each item takes a byte at least: a count past what is left is damage, not a reason to allocate.
            if (n < 0 || n > MaxCount || n > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException("bad count");
            return n;
        }
    }
}
