using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>An <c>.osm.pbf</c> file the game cannot read: damaged, cut short, hostile, or using a feature it does not know (issue #1099).</summary>
    public sealed class OsmPbfException : IOException
    {
        public OsmPbfException(string message) : base(message)
        {
        }

        public OsmPbfException(string message, Exception inner) : base(message, inner)
        {
        }

        /// <summary>The file it happened in, when known.</summary>
        public string FilePath { get; set; }
    }

    /// <summary>What a relation member is.</summary>
    public enum OsmMemberType : byte
    {
        Node = 0,
        Way = 1,
        Relation = 2,
    }

    /// <summary>One member of a relation.</summary>
    public struct OsmMember
    {
        public OsmMemberType Type;
        public long Ref;
        public string Role;
    }

    /// <summary>Which kinds of element a pass over a file reads.</summary>
    [Flags]
    public enum OsmKinds
    {
        None = 0,
        Nodes = 1,
        Ways = 2,
        Relations = 4,
        All = Nodes | Ways | Relations,
    }

    /// <summary>
    /// What <see cref="OsmPbfReader"/> hands each element to. Positions are
    /// in 1e-7 degrees, as OpenStreetMap keeps them. The lists are reused
    /// between calls: copy what you keep. Tags are never null.
    /// </summary>
    public interface IOsmPbfSink
    {
        void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags);
        void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags);
        void Relation(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags);
    }

    /// <summary>
    /// A small reader of OpenStreetMap's PBF format (issue #1099), for the
    /// Geofabrik extracts real maps are built from: blobs stored raw or
    /// zlib-compressed (<see cref="DeflateStream"/>, no new packages), dense
    /// and plain nodes, ways and relations. Every length is checked against
    /// the format's limits before anything is allocated, so a damaged or
    /// hostile file stops with <see cref="OsmPbfException"/>. A file sorted
    /// by type then id (as Geofabrik's are) remembers where its ways and
    /// relations begin, so later passes read only the part they need.
    /// Unity-free, tested in .NET.
    /// </summary>
    public sealed class OsmPbfReader
    {
        /// <summary>The format's limits: a blob header of 64 KiB, a blob and its uncompressed data of 32 MiB.</summary>
        public const int MaxBlobHeaderBytes = 64 * 1024;
        public const int MaxBlobBytes = 32 * 1024 * 1024;
        public const int MaxRawBytes = 32 * 1024 * 1024;

        /// <summary>The required features this reader understands.</summary>
        public static readonly string[] SupportedFeatures = { "OsmSchema-V0.6", "DenseNodes" };

        static readonly KeyValuePair<string, string>[] s_NoTags = new KeyValuePair<string, string>[0];

        readonly Stream m_Stream;
        readonly byte[] m_Length = new byte[4];
        byte[] m_Blob = new byte[64 * 1024];
        byte[] m_Raw = new byte[256 * 1024];
        readonly List<string> m_Strings = new List<string>();
        readonly List<long> m_Refs = new List<long>();
        readonly List<OsmMember> m_Members = new List<OsmMember>();
        readonly List<KeyValuePair<string, string>> m_Tags = new List<KeyValuePair<string, string>>();

        /// <summary>The stream must be seekable (a file).</summary>
        public OsmPbfReader(Stream stream)
        {
            m_Stream = stream ?? throw new ArgumentNullException(nameof(stream));
            if (!stream.CanSeek) throw new ArgumentException("The stream must be seekable.", nameof(stream));
        }

        /// <summary>Whether the header was read (it must come before any data).</summary>
        public bool HeaderRead { get; private set; }

        /// <summary>Whether the file says it is sorted by type, then id (<c>Sort.Type_then_ID</c>).</summary>
        public bool Sorted { get; private set; }

        /// <summary>Where the first blob holding ways, and the first holding relations, begins; -1 until one is read.</summary>
        public long FirstWayBlob { get; private set; } = -1;
        public long FirstRelationBlob { get; private set; } = -1;

        public long FileLength => m_Stream.Length;

        /// <summary>
        /// Reads the blobs from <paramref name="from"/> up to <paramref name="to"/>
        /// (-1: the end), handing the elements of the kinds wanted to the sink.
        /// <paramref name="progress"/> gets the position after each blob.
        /// </summary>
        public void Read(IOsmPbfSink sink, OsmKinds kinds, long from = 0, long to = -1, CancellationToken cancel = default, Action<long> progress = null)
        {
            long end = to < 0 ? m_Stream.Length : Math.Min(to, m_Stream.Length);
            m_Stream.Position = from;
            while (m_Stream.Position < end)
            {
                cancel.ThrowIfCancellationRequested();
                long start = m_Stream.Position;
                if (ReadSome(m_Length, 4) != 4) throw new OsmPbfException("the file is cut short");
                int headerLength = (m_Length[0] << 24) | (m_Length[1] << 16) | (m_Length[2] << 8) | m_Length[3];
                if (headerLength <= 0 || headerLength > MaxBlobHeaderBytes) throw new OsmPbfException($"a block header of {headerLength} bytes");
                var header = new byte[headerLength];
                if (ReadSome(header, headerLength) != headerLength) throw new OsmPbfException("the file is cut short");
                ReadBlobHeader(header, out string type, out int dataSize);
                if (dataSize < 0 || dataSize > MaxBlobBytes) throw new OsmPbfException($"a block of {dataSize} bytes");
                if (m_Blob.Length < dataSize) m_Blob = new byte[Math.Max(dataSize, m_Blob.Length * 2)];
                if (ReadSome(m_Blob, dataSize) != dataSize) throw new OsmPbfException("the file is cut short");
                if (type == "OSMHeader")
                {
                    int n = Unpack(m_Blob, dataSize);
                    ReadHeaderBlock(m_Raw, n);
                    HeaderRead = true;
                }
                else if (type == "OSMData")
                {
                    if (!HeaderRead) throw new OsmPbfException("data before the file's header");
                    int n = Unpack(m_Blob, dataSize);
                    ReadPrimitiveBlock(m_Raw, n, start, sink, kinds);
                }

                // Other blob types are skipped, as the format asks.
                progress?.Invoke(m_Stream.Position);
            }
        }

        /// <summary>Reads only the file's header, throwing <see cref="OsmPbfException"/> when it is not a PBF file the game can read.</summary>
        public static void CheckHeader(string path)
        {
            using FileStream stream = File.OpenRead(path);
            var reader = new OsmPbfReader(stream);
            if (stream.Length < 4) throw new OsmPbfException("not an OpenStreetMap PBF file");
            reader.Read(new NoSink(), OsmKinds.None, 0, FirstBlobEnd(stream));
            if (!reader.HeaderRead) throw new OsmPbfException("not an OpenStreetMap PBF file (no header)");
        }

        static long FirstBlobEnd(FileStream stream)
        {
            var four = new byte[4];
            stream.Position = 0;
            if (stream.Read(four, 0, 4) != 4) throw new OsmPbfException("not an OpenStreetMap PBF file");
            int headerLength = (four[0] << 24) | (four[1] << 16) | (four[2] << 8) | four[3];
            if (headerLength <= 0 || headerLength > MaxBlobHeaderBytes) throw new OsmPbfException("not an OpenStreetMap PBF file");
            var header = new byte[headerLength];
            if (stream.Read(header, 0, headerLength) != headerLength) throw new OsmPbfException("not an OpenStreetMap PBF file");
            ReadBlobHeader(header, out _, out int size);
            return 4L + headerLength + size;
        }

        sealed class NoSink : IOsmPbfSink
        {
            public void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags)
            {
            }

            public void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags)
            {
            }

            public void Relation(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags)
            {
            }
        }

        int ReadSome(byte[] buffer, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = m_Stream.Read(buffer, read, count - read);
                if (n <= 0) break;
                read += n;
            }

            return read;
        }

        // ---------------------------------------------------------------- blobs

        static void ReadBlobHeader(byte[] b, out string type, out int dataSize)
        {
            type = null;
            dataSize = -1;
            int p = 0, end = b.Length;
            while (p < end)
            {
                ulong key = Varint(b, ref p, end);
                int field = (int)(key >> 3), wire = (int)(key & 7);
                if (field == 1 && wire == 2)
                {
                    int len = Length(b, ref p, end);
                    type = Encoding.UTF8.GetString(b, p, len);
                    p += len;
                }
                else if (field == 3 && wire == 0)
                {
                    ulong v = Varint(b, ref p, end);
                    dataSize = v > int.MaxValue ? int.MaxValue : (int)v;
                }
                else
                {
                    Skip(b, ref p, end, wire);
                }
            }

            if (type == null || dataSize < 0) throw new OsmPbfException("a block header without its type or size");
        }

        /// <summary>The blob's data, uncompressed, into <see cref="m_Raw"/>; its length.</summary>
        int Unpack(byte[] b, int end)
        {
            int p = 0;
            int rawSize = -1, rawAt = -1, rawLength = 0, zlibAt = -1, zlibLength = 0;
            string other = null;
            while (p < end)
            {
                ulong key = Varint(b, ref p, end);
                int field = (int)(key >> 3), wire = (int)(key & 7);
                switch (field)
                {
                    case 1 when wire == 2:
                        rawLength = Length(b, ref p, end);
                        rawAt = p;
                        p += rawLength;
                        break;
                    case 2 when wire == 0:
                        ulong v = Varint(b, ref p, end);
                        rawSize = v > int.MaxValue ? int.MaxValue : (int)v;
                        break;
                    case 3 when wire == 2:
                        zlibLength = Length(b, ref p, end);
                        zlibAt = p;
                        p += zlibLength;
                        break;
                    case 4:
                        other = "LZMA";
                        Skip(b, ref p, end, wire);
                        break;
                    case 5:
                        other = "bzip2";
                        Skip(b, ref p, end, wire);
                        break;
                    case 6:
                        other = "LZ4";
                        Skip(b, ref p, end, wire);
                        break;
                    case 7:
                        other = "Zstandard";
                        Skip(b, ref p, end, wire);
                        break;
                    default:
                        Skip(b, ref p, end, wire);
                        break;
                }
            }

            if (rawAt >= 0)
            {
                if (rawLength > MaxRawBytes) throw new OsmPbfException($"a block of {rawLength} bytes");
                EnsureRaw(rawLength);
                Buffer.BlockCopy(b, rawAt, m_Raw, 0, rawLength);
                return rawLength;
            }

            if (zlibAt < 0) throw new OsmPbfException(other != null ? $"a block compressed with {other}, which the game cannot read" : "an empty block");
            if (rawSize < 0 || rawSize > MaxRawBytes) throw new OsmPbfException($"a block that unpacks to {rawSize} bytes");
            if (zlibLength < 2) throw new OsmPbfException("a damaged compressed block");
            int cmf = b[zlibAt], flg = b[zlibAt + 1];
            if ((cmf & 0x0F) != 8 || ((cmf << 8) | flg) % 31 != 0 || (flg & 0x20) != 0) throw new OsmPbfException("a damaged compressed block (not zlib)");
            EnsureRaw(rawSize);
            int got = 0;
            try
            {
                using var source = new MemoryStream(b, zlibAt + 2, zlibLength - 2, false);
                using var inflate = new DeflateStream(source, CompressionMode.Decompress);
                while (got < rawSize)
                {
                    int n = inflate.Read(m_Raw, got, rawSize - got);
                    if (n <= 0) break;
                    got += n;
                }

                if (got == rawSize && inflate.Read(new byte[1], 0, 1) > 0) throw new OsmPbfException("a compressed block larger than it says");
            }
            catch (InvalidDataException e)
            {
                throw new OsmPbfException("a damaged compressed block", e);
            }

            if (got != rawSize) throw new OsmPbfException("a compressed block smaller than it says");
            return rawSize;
        }

        void EnsureRaw(int size)
        {
            if (m_Raw.Length < size) m_Raw = new byte[Math.Max(size, Math.Min(MaxRawBytes, m_Raw.Length * 2))];
        }

        void ReadHeaderBlock(byte[] b, int end)
        {
            int p = 0;
            while (p < end)
            {
                ulong key = Varint(b, ref p, end);
                int field = (int)(key >> 3), wire = (int)(key & 7);
                if ((field == 4 || field == 5) && wire == 2)
                {
                    int len = Length(b, ref p, end);
                    string feature = Encoding.UTF8.GetString(b, p, len);
                    p += len;
                    if (field == 4 && Array.IndexOf(SupportedFeatures, feature) < 0)
                    {
                        throw new OsmPbfException($"the file needs \"{feature}\", which the game cannot read");
                    }

                    if (field == 5 && feature == "Sort.Type_then_ID") Sorted = true;
                }
                else
                {
                    Skip(b, ref p, end, wire);
                }
            }
        }

        // ---------------------------------------------------------------- data

        void ReadPrimitiveBlock(byte[] b, int end, long blobStart, IOsmPbfSink sink, OsmKinds kinds)
        {
            long granularity = 100, latOffset = 0, lonOffset = 0;
            m_Strings.Clear();
            var groups = new List<(int at, int length)>();
            int p = 0;
            while (p < end)
            {
                ulong key = Varint(b, ref p, end);
                int field = (int)(key >> 3), wire = (int)(key & 7);
                if (field == 1 && wire == 2)
                {
                    int len = Length(b, ref p, end);
                    ReadStringTable(b, p, p + len);
                    p += len;
                }
                else if (field == 2 && wire == 2)
                {
                    int len = Length(b, ref p, end);
                    groups.Add((p, len));
                    p += len;
                }
                else if (field == 17 && wire == 0)
                {
                    granularity = (long)Varint(b, ref p, end);
                }
                else if (field == 19 && wire == 0)
                {
                    latOffset = (long)Varint(b, ref p, end);
                }
                else if (field == 20 && wire == 0)
                {
                    lonOffset = (long)Varint(b, ref p, end);
                }
                else
                {
                    Skip(b, ref p, end, wire);
                }
            }

            if (granularity <= 0 || granularity > 1_000_000_000) throw new OsmPbfException($"a granularity of {granularity}");
            var scale = new Scale { Granularity = granularity, LatOffset = latOffset, LonOffset = lonOffset };
            foreach ((int at, int length) in groups)
            {
                int q = at, groupEnd = at + length;
                while (q < groupEnd)
                {
                    ulong key = Varint(b, ref q, groupEnd);
                    int field = (int)(key >> 3), wire = (int)(key & 7);
                    if (wire != 2 || field < 1 || field > 4)
                    {
                        Skip(b, ref q, groupEnd, wire);
                        continue;
                    }

                    int len = Length(b, ref q, groupEnd);
                    if (field == 3 && FirstWayBlob < 0) FirstWayBlob = blobStart;
                    if (field == 4 && FirstRelationBlob < 0) FirstRelationBlob = blobStart;
                    switch (field)
                    {
                        case 1 when (kinds & OsmKinds.Nodes) != 0:
                            ReadNode(b, q, q + len, scale, sink);
                            break;
                        case 2 when (kinds & OsmKinds.Nodes) != 0:
                            ReadDense(b, q, q + len, scale, sink);
                            break;
                        case 3 when (kinds & OsmKinds.Ways) != 0:
                            ReadWay(b, q, q + len, sink);
                            break;
                        case 4 when (kinds & OsmKinds.Relations) != 0:
                            ReadRelation(b, q, q + len, sink);
                            break;
                    }

                    q += len;
                }
            }
        }

        struct Scale
        {
            public long Granularity, LatOffset, LonOffset;

            /// <summary>A position in 1e-7 degrees, refused when it is off the globe.</summary>
            public int Lat(long raw) => ToE7(LatOffset + Granularity * raw, 900_000_000L);

            public int Lon(long raw) => ToE7(LonOffset + Granularity * raw, 1_800_000_000L);

            static int ToE7(long nano, long limit)
            {
                long e7 = nano >= 0 ? (nano + 50) / 100 : -((-nano + 50) / 100);
                if (e7 > limit || e7 < -limit) throw new OsmPbfException("a position off the globe");
                return (int)e7;
            }
        }

        void ReadStringTable(byte[] b, int p, int end)
        {
            while (p < end)
            {
                ulong key = Varint(b, ref p, end);
                int field = (int)(key >> 3), wire = (int)(key & 7);
                if (field == 1 && wire == 2)
                {
                    int len = Length(b, ref p, end);
                    m_Strings.Add(len == 0 ? string.Empty : Encoding.UTF8.GetString(b, p, len));
                    p += len;
                }
                else
                {
                    Skip(b, ref p, end, wire);
                }
            }
        }

        string Str(ulong index)
        {
            if (index >= (ulong)m_Strings.Count) throw new OsmPbfException("a string the block does not have");
            return m_Strings[(int)index];
        }

        void ReadNode(byte[] b, int p, int end, Scale scale, IOsmPbfSink sink)
        {
            long id = 0, lat = 0, lon = 0;
            int keysAt = -1, keysEnd = -1, valsAt = -1, valsEnd = -1;
            while (p < end)
            {
                ulong key = Varint(b, ref p, end);
                int field = (int)(key >> 3), wire = (int)(key & 7);
                if (field == 1 && wire == 0) id = Zig(Varint(b, ref p, end));
                else if (field == 8 && wire == 0) lat = Zig(Varint(b, ref p, end));
                else if (field == 9 && wire == 0) lon = Zig(Varint(b, ref p, end));
                else if (field == 2 && wire == 2) Packed(b, ref p, end, out keysAt, out keysEnd);
                else if (field == 3 && wire == 2) Packed(b, ref p, end, out valsAt, out valsEnd);
                else Skip(b, ref p, end, wire);
            }

            sink.Node(id, scale.Lat(lat), scale.Lon(lon), Tags(b, keysAt, keysEnd, valsAt, valsEnd));
        }

        void ReadDense(byte[] b, int p, int end, Scale scale, IOsmPbfSink sink)
        {
            int idAt = -1, idEnd = -1, latAt = -1, latEnd = -1, lonAt = -1, lonEnd = -1, kvAt = -1, kvEnd = -1;
            while (p < end)
            {
                ulong key = Varint(b, ref p, end);
                int field = (int)(key >> 3), wire = (int)(key & 7);
                if (wire != 2)
                {
                    Skip(b, ref p, end, wire);
                    continue;
                }

                switch (field)
                {
                    case 1:
                        Packed(b, ref p, end, out idAt, out idEnd);
                        break;
                    case 8:
                        Packed(b, ref p, end, out latAt, out latEnd);
                        break;
                    case 9:
                        Packed(b, ref p, end, out lonAt, out lonEnd);
                        break;
                    case 10:
                        Packed(b, ref p, end, out kvAt, out kvEnd);
                        break;
                    default:
                        Skip(b, ref p, end, wire);
                        break;
                }
            }

            if (idAt < 0) return;
            if (latAt < 0 || lonAt < 0) throw new OsmPbfException("dense nodes without positions");
            long id = 0, lat = 0, lon = 0;
            int pi = idAt, pa = latAt, po = lonAt, pk = kvAt;
            while (pi < idEnd)
            {
                id += Zig(Varint(b, ref pi, idEnd));
                if (pa >= latEnd || po >= lonEnd) throw new OsmPbfException("dense nodes with fewer positions than ids");
                lat += Zig(Varint(b, ref pa, latEnd));
                lon += Zig(Varint(b, ref po, lonEnd));
                KeyValuePair<string, string>[] tags = s_NoTags;
                if (pk >= 0 && pk < kvEnd)
                {
                    m_Tags.Clear();
                    while (true)
                    {
                        ulong k = Varint(b, ref pk, kvEnd);
                        if (k == 0) break;
                        ulong v = Varint(b, ref pk, kvEnd);
                        m_Tags.Add(new KeyValuePair<string, string>(Str(k), Str(v)));
                    }

                    if (m_Tags.Count > 0) tags = m_Tags.ToArray();
                }

                sink.Node(id, scale.Lat(lat), scale.Lon(lon), tags);
            }
        }

        void ReadWay(byte[] b, int p, int end, IOsmPbfSink sink)
        {
            long id = 0;
            int keysAt = -1, keysEnd = -1, valsAt = -1, valsEnd = -1;
            m_Refs.Clear();
            while (p < end)
            {
                ulong key = Varint(b, ref p, end);
                int field = (int)(key >> 3), wire = (int)(key & 7);
                if (field == 1 && wire == 0) id = (long)Varint(b, ref p, end);
                else if (field == 2 && wire == 2) Packed(b, ref p, end, out keysAt, out keysEnd);
                else if (field == 3 && wire == 2) Packed(b, ref p, end, out valsAt, out valsEnd);
                else if (field == 8 && wire == 2)
                {
                    Packed(b, ref p, end, out int at, out int refsEnd);
                    long r = 0;
                    while (at < refsEnd)
                    {
                        r += Zig(Varint(b, ref at, refsEnd));
                        m_Refs.Add(r);
                    }
                }
                else Skip(b, ref p, end, wire);
            }

            sink.Way(id, m_Refs, Tags(b, keysAt, keysEnd, valsAt, valsEnd));
        }

        void ReadRelation(byte[] b, int p, int end, IOsmPbfSink sink)
        {
            long id = 0;
            int keysAt = -1, keysEnd = -1, valsAt = -1, valsEnd = -1;
            int rolesAt = -1, rolesEnd = -1, idsAt = -1, idsEnd = -1, typesAt = -1, typesEnd = -1;
            while (p < end)
            {
                ulong key = Varint(b, ref p, end);
                int field = (int)(key >> 3), wire = (int)(key & 7);
                if (field == 1 && wire == 0) id = (long)Varint(b, ref p, end);
                else if (field == 2 && wire == 2) Packed(b, ref p, end, out keysAt, out keysEnd);
                else if (field == 3 && wire == 2) Packed(b, ref p, end, out valsAt, out valsEnd);
                else if (field == 8 && wire == 2) Packed(b, ref p, end, out rolesAt, out rolesEnd);
                else if (field == 9 && wire == 2) Packed(b, ref p, end, out idsAt, out idsEnd);
                else if (field == 10 && wire == 2) Packed(b, ref p, end, out typesAt, out typesEnd);
                else Skip(b, ref p, end, wire);
            }

            m_Members.Clear();
            if (idsAt >= 0)
            {
                long r = 0;
                int pr = rolesAt, pt = typesAt;
                while (idsAt < idsEnd)
                {
                    r += Zig(Varint(b, ref idsAt, idsEnd));
                    if (pr < 0 || pr >= rolesEnd || pt < 0 || pt >= typesEnd) throw new OsmPbfException("a relation's members without roles or types");
                    string role = Str(Varint(b, ref pr, rolesEnd));
                    ulong type = Varint(b, ref pt, typesEnd);
                    if (type > 2) throw new OsmPbfException("a relation member of an unknown type");
                    m_Members.Add(new OsmMember { Type = (OsmMemberType)type, Ref = r, Role = role });
                }
            }

            sink.Relation(id, m_Members, Tags(b, keysAt, keysEnd, valsAt, valsEnd));
        }

        KeyValuePair<string, string>[] Tags(byte[] b, int keysAt, int keysEnd, int valsAt, int valsEnd)
        {
            if (keysAt < 0 || keysAt >= keysEnd) return s_NoTags;
            if (valsAt < 0) throw new OsmPbfException("tags without values");
            m_Tags.Clear();
            while (keysAt < keysEnd)
            {
                ulong k = Varint(b, ref keysAt, keysEnd);
                if (valsAt >= valsEnd) throw new OsmPbfException("tags without values");
                ulong v = Varint(b, ref valsAt, valsEnd);
                m_Tags.Add(new KeyValuePair<string, string>(Str(k), Str(v)));
            }

            return m_Tags.ToArray();
        }

        // ---------------------------------------------------------------- protobuf

        static ulong Varint(byte[] b, ref int p, int end)
        {
            ulong result = 0;
            for (int shift = 0; shift < 64; shift += 7)
            {
                if (p >= end) throw new OsmPbfException("a number runs past its block");
                byte x = b[p++];
                result |= (ulong)(x & 0x7F) << shift;
                if ((x & 0x80) == 0) return result;
            }

            throw new OsmPbfException("a number too long");
        }

        static long Zig(ulong v) => (long)(v >> 1) ^ -(long)(v & 1);

        static int Length(byte[] b, ref int p, int end)
        {
            ulong length = Varint(b, ref p, end);
            if (length > (ulong)(end - p)) throw new OsmPbfException("a field runs past its block");
            return (int)length;
        }

        static void Packed(byte[] b, ref int p, int end, out int at, out int packedEnd)
        {
            int len = Length(b, ref p, end);
            at = p;
            packedEnd = p + len;
            p += len;
        }

        static void Skip(byte[] b, ref int p, int end, int wire)
        {
            switch (wire)
            {
                case 0:
                    Varint(b, ref p, end);
                    return;
                case 1:
                    p += 8;
                    break;
                case 2:
                    int length = Length(b, ref p, end); // not "p += Length(…)": that adds to p as it was before the call
                    p += length;
                    return;
                case 5:
                    p += 4;
                    break;
                default:
                    throw new OsmPbfException($"a field of unknown kind {wire}");
            }

            if (p > end) throw new OsmPbfException("a field runs past its block");
        }
    }
}
