using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// A cut kept on disk (#1099 follow-up), so a second build of the same
    /// place reads it in seconds instead of cutting the region's file
    /// again. The file says what it was cut from (<c>key</c>: the box and the
    /// extracts' names, sizes and dates); one cut from anything else, of an
    /// older layout, or damaged (an MD5 of the rest ends the file), is not
    /// used. Deflated, with every id and position as a difference from the
    /// one before and each string once. Unity-free.
    /// </summary>
    public sealed partial class OsmExtract
    {
        /// <summary>The layout of a cut on disk; a cut of another layout is cut again. Bump it when <see cref="Unused"/> or what a cut keeps changes.</summary>
        public const int StoreVersion = 1;

        const string StoreMagic = "OpenSquare OSM cut";
        const string StoreEnd = "end";

        // Bounds on what a cut on disk may say it holds, checked before anything is made: no real cut comes near.
        const int MaxStoredItems = 1 << 28;
        const int MaxStoredList = 1 << 24;

        /// <summary>Writes the cut to <paramref name="path"/> (through a part file, so a cut half written is never read).</summary>
        public void Save(string path, string key)
        {
            EnsureSorted();
            string partial = path + ".part";
            try
            {
                using (FileStream file = File.Create(partial))
                using (var deflate = new DeflateStream(file, CompressionLevel.Fastest, true))
                using (var w = new BinaryWriter(new BufferedStream(deflate, 1 << 16), Encoding.UTF8))
                {
                    var strings = new Dictionary<string, int>(StringComparer.Ordinal);
                    w.Write(StoreMagic);
                    w.Write(StoreVersion);
                    w.Write(key ?? string.Empty);
                    w.Write(West);
                    w.Write(South);
                    w.Write(East);
                    w.Write(North);

                    Varint(w, (ulong)m_Count);
                    long last = 0;
                    int lastLat = 0, lastLon = 0;
                    for (int i = 0; i < m_Count; i++)
                    {
                        Varint(w, (ulong)(m_Ids[i] - last));
                        Signed(w, (long)m_Lats[i] - lastLat);
                        Signed(w, (long)m_Lons[i] - lastLon);
                        last = m_Ids[i];
                        lastLat = m_Lats[i];
                        lastLon = m_Lons[i];
                    }

                    var ids = new List<long>(NodeTags.Keys);
                    ids.Sort();
                    Varint(w, (ulong)ids.Count);
                    last = 0;
                    foreach (long id in ids)
                    {
                        Signed(w, id - last);
                        last = id;
                        WriteTags(w, NodeTags[id], strings);
                    }

                    ids = new List<long>(Ways.Keys);
                    ids.Sort();
                    Varint(w, (ulong)ids.Count);
                    last = 0;
                    foreach (long id in ids)
                    {
                        OsmExtractWay way = Ways[id];
                        Signed(w, id - last);
                        last = id;
                        Varint(w, (ulong)way.Refs.Length);
                        long r = 0;
                        foreach (long n in way.Refs)
                        {
                            Signed(w, n - r);
                            r = n;
                        }

                        WriteTags(w, way.Tags, strings);
                    }

                    ids = new List<long>(Relations.Keys);
                    ids.Sort();
                    Varint(w, (ulong)ids.Count);
                    last = 0;
                    foreach (long id in ids)
                    {
                        OsmExtractRelation rel = Relations[id];
                        Signed(w, id - last);
                        last = id;
                        Varint(w, (ulong)rel.Members.Length);
                        long r = 0;
                        foreach (OsmMember m in rel.Members)
                        {
                            w.Write((byte)m.Type);
                            Signed(w, m.Ref - r);
                            r = m.Ref;
                            WriteString(w, m.Role, strings);
                        }

                        WriteTags(w, rel.Tags, strings);
                    }

                    var countries = new List<long>(Countries);
                    countries.Sort();
                    Varint(w, (ulong)countries.Count);
                    foreach (long id in countries) Signed(w, id);
                    w.Write(StoreEnd);
                }

                AppendChecksum(partial);
                if (File.Exists(path)) File.Delete(path);
                File.Move(partial, path);
            }
            catch
            {
                try
                {
                    if (File.Exists(partial)) File.Delete(partial);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }

                throw;
            }
        }

        /// <summary>The cut at <paramref name="path"/> when it was made from <paramref name="key"/> and reads whole; otherwise null.</summary>
        public static OsmExtract Load(string path, string key)
        {
            if (!File.Exists(path)) return null;
            try
            {
                using FileStream file = File.OpenRead(path);
                long body = file.Length - ChecksumBytes;
                if (body <= 0 || !ChecksumHolds(file, body)) return null;
                file.Position = 0;
                using var inflate = new DeflateStream(new Window(file, body), CompressionMode.Decompress);
                using var r = new BinaryReader(new BufferedStream(inflate, 1 << 16), Encoding.UTF8);
                if (r.ReadString() != StoreMagic || r.ReadInt32() != StoreVersion || r.ReadString() != (key ?? string.Empty)) return null;
                var data = new OsmExtract { West = r.ReadDouble(), South = r.ReadDouble(), East = r.ReadDouble(), North = r.ReadDouble() };
                var strings = new List<string>();

                int count = Count(r, MaxStoredItems);
                data.m_Ids = new long[Math.Max(1024, count)];
                data.m_Lats = new int[data.m_Ids.Length];
                data.m_Lons = new int[data.m_Ids.Length];
                long last = 0;
                long lat = 0, lon = 0;
                for (int i = 0; i < count; i++)
                {
                    last += (long)ReadVarint(r);
                    lat += ReadSigned(r);
                    lon += ReadSigned(r);
                    if (i > 0 && last <= data.m_Ids[i - 1]) throw new InvalidDataException("nodes out of order");
                    data.m_Ids[i] = last;
                    data.m_Lats[i] = checked((int)lat);
                    data.m_Lons[i] = checked((int)lon);
                }

                data.m_Count = data.m_SortedCount = count;

                count = Count(r, MaxStoredItems);
                last = 0;
                for (int i = 0; i < count; i++)
                {
                    last += ReadSigned(r);
                    data.NodeTags[last] = ReadTags(r, strings);
                }

                count = Count(r, MaxStoredItems);
                last = 0;
                for (int i = 0; i < count; i++)
                {
                    last += ReadSigned(r);
                    var refs = new long[Count(r, MaxStoredList)];
                    long n = 0;
                    for (int j = 0; j < refs.Length; j++) refs[j] = n += ReadSigned(r);
                    data.Ways[last] = new OsmExtractWay { Id = last, Refs = refs, Tags = ReadTags(r, strings) };
                }

                count = Count(r, MaxStoredItems);
                last = 0;
                for (int i = 0; i < count; i++)
                {
                    last += ReadSigned(r);
                    var members = new OsmMember[Count(r, MaxStoredList)];
                    long m = 0;
                    for (int j = 0; j < members.Length; j++)
                    {
                        byte type = r.ReadByte();
                        if (type > 2) throw new InvalidDataException("a member of an unknown type");
                        members[j] = new OsmMember { Type = (OsmMemberType)type, Ref = m += ReadSigned(r), Role = ReadString(r, strings) };
                    }

                    data.Relations[last] = new OsmExtractRelation { Id = last, Members = members, Tags = ReadTags(r, strings) };
                }

                count = Count(r, MaxStoredList);
                for (int i = 0; i < count; i++) data.Countries.Add(ReadSigned(r));
                if (r.ReadString() != StoreEnd) return null;
                data.Finish();
                return data;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is FormatException || e is OverflowException ||
                                      e is ArgumentException || e is OutOfMemoryException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        const int ChecksumBytes = 16;

        static void AppendChecksum(string path)
        {
            byte[] hash;
            using (MD5 md5 = MD5.Create())
            using (FileStream read = File.OpenRead(path))
            {
                hash = md5.ComputeHash(read);
            }

            using FileStream append = new FileStream(path, FileMode.Append, FileAccess.Write);
            append.Write(hash, 0, hash.Length);
        }

        static bool ChecksumHolds(FileStream file, long body)
        {
            var stored = new byte[ChecksumBytes];
            file.Position = body;
            int got = 0;
            while (got < ChecksumBytes)
            {
                int n = file.Read(stored, got, ChecksumBytes - got);
                if (n <= 0) return false;
                got += n;
            }

            file.Position = 0;
            using MD5 md5 = MD5.Create();
            byte[] hash = md5.ComputeHash(new Window(file, body));
            for (int i = 0; i < ChecksumBytes; i++)
            {
                if (hash[i] != stored[i]) return false;
            }

            return true;
        }

        /// <summary>The first <c>length</c> bytes of a stream, read from where it stands.</summary>
        sealed class Window : Stream
        {
            readonly Stream m_Inner;
            long m_Left;

            public Window(Stream inner, long length)
            {
                m_Inner = inner;
                m_Left = length;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (m_Left <= 0) return 0;
                int n = m_Inner.Read(buffer, offset, (int)Math.Min(count, m_Left));
                m_Left -= n;
                return n;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            // The file is the caller's to close.
            protected override void Dispose(bool disposing)
            {
            }
        }

        static void WriteTags(BinaryWriter w, KeyValuePair<string, string>[] tags, Dictionary<string, int> strings)
        {
            int n = tags?.Length ?? 0;
            Varint(w, (ulong)n);
            for (int i = 0; i < n; i++)
            {
                WriteString(w, tags[i].Key, strings);
                WriteString(w, tags[i].Value, strings);
            }
        }

        static KeyValuePair<string, string>[] ReadTags(BinaryReader r, List<string> strings)
        {
            var tags = new KeyValuePair<string, string>[Count(r, MaxStoredList)];
            for (int i = 0; i < tags.Length; i++) tags[i] = new KeyValuePair<string, string>(ReadString(r, strings), ReadString(r, strings));
            return tags;
        }

        /// <summary>A string seen before as its number in the table plus one; a new one as 0, then the string.</summary>
        static void WriteString(BinaryWriter w, string s, Dictionary<string, int> strings)
        {
            s ??= string.Empty;
            if (strings.TryGetValue(s, out int i))
            {
                Varint(w, (ulong)i + 1);
                return;
            }

            Varint(w, 0);
            w.Write(s);
            strings[s] = strings.Count;
        }

        static string ReadString(BinaryReader r, List<string> strings)
        {
            ulong code = ReadVarint(r);
            if (code == 0)
            {
                string s = r.ReadString();
                strings.Add(s);
                return s;
            }

            if (code > (ulong)strings.Count) throw new InvalidDataException("a string the cut does not have");
            return strings[(int)code - 1];
        }

        static int Count(BinaryReader r, int max)
        {
            ulong n = ReadVarint(r);
            if (n > (ulong)max) throw new InvalidDataException("a cut saying it holds too much");
            return (int)n;
        }

        static void Varint(BinaryWriter w, ulong v)
        {
            while (v >= 0x80)
            {
                w.Write((byte)(v | 0x80));
                v >>= 7;
            }

            w.Write((byte)v);
        }

        static void Signed(BinaryWriter w, long v) => Varint(w, (ulong)((v << 1) ^ (v >> 63)));

        static ulong ReadVarint(BinaryReader r)
        {
            ulong result = 0;
            for (int shift = 0; shift < 64; shift += 7)
            {
                byte b = r.ReadByte();
                result |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) return result;
            }

            throw new InvalidDataException("a number too long");
        }

        static long ReadSigned(BinaryReader r)
        {
            ulong v = ReadVarint(r);
            return (long)(v >> 1) ^ -(long)(v & 1);
        }
    }
}
