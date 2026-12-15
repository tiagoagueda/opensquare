using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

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
    /// between calls: copy what you keep. Tags are never null. Calls come
    /// on the thread that called <see cref="OsmPbfReader.Read"/>, in the
    /// file's order, however many threads decode the blocks.
    /// </summary>
    public interface IOsmPbfSink
    {
        void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags);
        void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags);
        void Relation(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags);
    }

    /// <summary>
    /// A sink that says which elements it wants before their tags are read
    /// (issue #1099): an element it does not want costs no strings at all.
    /// With <see cref="OsmPbfReader.Threads"/> above one these are asked on
    /// the decoding threads, at the same time, so they may only read what
    /// does not change during the pass. Members' roles are not filled in yet.
    /// </summary>
    public interface IOsmPbfFilter
    {
        bool WantsNode(long id, int lat, int lon);
        bool WantsWay(long id, List<long> refs);
        bool WantsRelation(long id, List<OsmMember> members);
    }

    /// <summary>A block of nodes in a file: where it begins and the ids it holds (lowest and highest).</summary>
    public readonly struct OsmNodeBlock
    {
        public readonly long Start, MinId, MaxId;

        public OsmNodeBlock(long start, long minId, long maxId)
        {
            Start = start;
            MinId = minId;
            MaxId = maxId;
        }
    }

    /// <summary>
    /// A small reader of OpenStreetMap's PBF format (issue #1099), for the
    /// Geofabrik extracts real maps are built from: blobs stored raw or
    /// zlib-compressed (<see cref="DeflateStream"/>, no new packages), dense
    /// and plain nodes, ways and relations. Every length is checked against
    /// the format's limits before anything is allocated, so a damaged or
    /// hostile file stops with <see cref="OsmPbfException"/>. A file sorted
    /// by type then id (as Geofabrik's are) remembers where its ways and
    /// relations begin, so later passes read only the part they need, and a
    /// pass stops at the first block past the kinds it reads.
    /// <para>
    /// Speed (#1099 follow-up): the blocks are unpacked and decoded on up to
    /// <see cref="Threads"/> threads while the file is read; the elements
    /// still reach the sink in the file's order, on the calling thread, so
    /// the result is the same however many threads there are. A block's
    /// strings are read only when an element wanted needs them
    /// (<see cref="IOsmPbfFilter"/>), and at most a few blocks per thread
    /// are held at once. Unity-free, tested in .NET.
    /// </para>
    /// </summary>
    public sealed class OsmPbfReader
    {
        /// <summary>The format's limits: a blob header of 64 KiB, a blob and its uncompressed data of 32 MiB.</summary>
        public const int MaxBlobHeaderBytes = 64 * 1024;
        public const int MaxBlobBytes = 32 * 1024 * 1024;
        public const int MaxRawBytes = 32 * 1024 * 1024;

        /// <summary>The required features this reader understands.</summary>
        public static readonly string[] SupportedFeatures = { "OsmSchema-V0.6", "DenseNodes" };

        /// <summary>The most threads a reader decodes on.</summary>
        public const int MaxThreads = 8;

        /// <summary>The threads a reader decodes on unless told otherwise: all but one of the machine's, at most <see cref="MaxThreads"/>.</summary>
        public static int DefaultThreads => Math.Max(1, Math.Min(MaxThreads, Environment.ProcessorCount - 1));

        static readonly KeyValuePair<string, string>[] s_NoTags = new KeyValuePair<string, string>[0];

        readonly Stream m_Stream;
        readonly byte[] m_Length = new byte[4];
        readonly BlockDecoder m_Decoder = new BlockDecoder();
        readonly ConcurrentBag<BlockDecoder> m_Decoders = new ConcurrentBag<BlockDecoder>();
        readonly ConcurrentBag<byte[]> m_Buffers = new ConcurrentBag<byte[]>();
        readonly ConcurrentBag<Batch> m_Batches = new ConcurrentBag<Batch>();
        readonly List<long> m_ApplyRefs = new List<long>();
        readonly List<OsmMember> m_ApplyMembers = new List<OsmMember>();
        readonly List<OsmNodeBlock> m_NodeBlocks = new List<OsmNodeBlock>();
        readonly HashSet<long> m_Indexed = new HashSet<long>();
        byte[] m_Blob = new byte[64 * 1024];
        int m_Threads = 1;

        /// <summary>The stream must be seekable (a file).</summary>
        public OsmPbfReader(Stream stream)
        {
            m_Stream = stream ?? throw new ArgumentNullException(nameof(stream));
            if (!stream.CanSeek) throw new ArgumentException("The stream must be seekable.", nameof(stream));
        }

        /// <summary>How many threads decode blocks (1: all on the calling thread).</summary>
        public int Threads
        {
            get => m_Threads;
            set => m_Threads = Math.Max(1, Math.Min(MaxThreads, value));
        }

        /// <summary>Whether the header was read (it must come before any data).</summary>
        public bool HeaderRead { get; private set; }

        /// <summary>Whether the file says it is sorted by type, then id (<c>Sort.Type_then_ID</c>).</summary>
        public bool Sorted { get; private set; }

        /// <summary>Where the first blob holding ways, and the first holding relations, begins; -1 until one is read.</summary>
        public long FirstWayBlob { get; private set; } = -1;
        public long FirstRelationBlob { get; private set; } = -1;

        /// <summary>The blocks holding nodes read so far (by a pass reading nodes), in the order read, with the ids each holds.</summary>
        public IReadOnlyList<OsmNodeBlock> NodeBlocks => m_NodeBlocks;

        public long FileLength => m_Stream.Length;

        /// <summary>
        /// Reads the blobs from <paramref name="from"/> up to <paramref name="to"/>
        /// (-1: the end), handing the elements of the kinds wanted to the sink.
        /// In a sorted file the pass stops after the first block holding a
        /// kind that comes after every kind wanted (nodes, then ways, then
        /// relations). <paramref name="progress"/> gets the position after
        /// each blob.
        /// </summary>
        public void Read(IOsmPbfSink sink, OsmKinds kinds, long from = 0, long to = -1, CancellationToken cancel = default, Action<long> progress = null)
        {
            long end = to < 0 ? m_Stream.Length : Math.Min(to, m_Stream.Length);
            Run(sink, kinds, from, end, null, cancel, progress);
        }

        /// <summary>
        /// Reads only the blobs beginning at <paramref name="starts"/> (in
        /// that order; from <see cref="NodeBlocks"/>, say), handing the
        /// elements of the kinds wanted to the sink.
        /// </summary>
        public void ReadBlocks(IOsmPbfSink sink, OsmKinds kinds, IReadOnlyList<long> starts, CancellationToken cancel = default, Action<long> progress = null)
        {
            if (starts == null) throw new ArgumentNullException(nameof(starts));
            Run(sink, kinds, 0, m_Stream.Length, starts, cancel, progress);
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
            ReadBlobHeader(header, header.Length, out _, out int size);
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

        // ---------------------------------------------------------------- the pass

        /// <summary>A blob read, waiting to be decoded or decoded.</summary>
        sealed class Job
        {
            public long Start, End;
            public byte[] Data;
            public int Size;
            public Task<Batch> Task;
            public Batch Done;
        }

        void Run(IOsmPbfSink sink, OsmKinds kinds, long from, long end, IReadOnlyList<long> starts, CancellationToken cancel, Action<long> progress)
        {
            IOsmPbfFilter filter = sink as IOsmPbfFilter;
            OsmKinds last = (kinds & OsmKinds.Relations) != 0 ? OsmKinds.Relations : (kinds & OsmKinds.Ways) != 0 ? OsmKinds.Ways : OsmKinds.Nodes;
            int threads = m_Threads;
            int depth = threads * 3;
            var pending = new Queue<Job>();
            bool stop = false;
            int next = 0;
            m_Stream.Position = from;
            try
            {
                while (!stop)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (starts != null)
                    {
                        if (next >= starts.Count) break;
                        m_Stream.Position = starts[next++];
                    }
                    else if (m_Stream.Position >= end)
                    {
                        break;
                    }

                    long start = m_Stream.Position;
                    string type = ReadBlob(out byte[] data, out int size);
                    var job = new Job { Start = start, End = m_Stream.Position, Data = data, Size = size };
                    if (type == "OSMHeader")
                    {
                        // Everything before it is handed on first, as the file has it.
                        while (pending.Count > 0 && !stop) stop = Apply(pending.Dequeue(), sink, last, progress);
                        if (stop)
                        {
                            ReturnBuffer(data);
                            break;
                        }

                        try
                        {
                            int n = m_Decoder.Unpack(data, size);
                            ReadHeaderBlock(m_Decoder.Raw, n);
                        }
                        finally
                        {
                            ReturnBuffer(data);
                        }

                        HeaderRead = true;
                        progress?.Invoke(job.End);
                        continue;
                    }

                    if (type != "OSMData")
                    {
                        // Other blob types are skipped, as the format asks.
                        ReturnBuffer(data);
                        progress?.Invoke(job.End);
                        continue;
                    }

                    if (!HeaderRead)
                    {
                        ReturnBuffer(data);
                        throw new OsmPbfException("data before the file's header");
                    }

                    if (threads <= 1)
                    {
                        job.Done = Decode(m_Decoder, job, kinds, filter);
                        stop = Apply(job, sink, last, progress);
                        continue;
                    }

                    job.Task = Task.Run(() =>
                    {
                        if (!m_Decoders.TryTake(out BlockDecoder decoder)) decoder = new BlockDecoder();
                        try
                        {
                            return Decode(decoder, job, kinds, filter);
                        }
                        finally
                        {
                            m_Decoders.Add(decoder);
                        }
                    });
                    pending.Enqueue(job);
                    while (pending.Count >= depth && !stop) stop = Apply(pending.Dequeue(), sink, last, progress);
                }

                while (pending.Count > 0 && !stop) stop = Apply(pending.Dequeue(), sink, last, progress);
            }
            finally
            {
                // Blocks still being decoded (stopped early, cancelled or failed) are waited for, and their failures dropped.
                foreach (Job job in pending)
                {
                    try
                    {
                        job.Task?.Wait();
                    }
                    catch (Exception)
                    {
                        // Only the first failure in the file's order counts: it was thrown already, or the pass ended before it.
                    }
                }
            }
        }

        Batch Decode(BlockDecoder decoder, Job job, OsmKinds kinds, IOsmPbfFilter filter)
        {
            if (!m_Batches.TryTake(out Batch batch)) batch = new Batch();
            batch.Clear();
            try
            {
                decoder.Decode(job.Data, job.Size, kinds, filter, batch);
                return batch;
            }
            catch
            {
                batch.Clear();
                m_Batches.Add(batch);
                throw;
            }
            finally
            {
                ReturnBuffer(job.Data);
                job.Data = null;
            }
        }

        /// <summary>Hands a decoded block to the sink; whether the pass is over (a sorted file past the kinds wanted).</summary>
        bool Apply(Job job, IOsmPbfSink sink, OsmKinds last, Action<long> progress)
        {
            Batch b = job.Done ?? job.Task.GetAwaiter().GetResult();
            try
            {
                if (b.HasWays && FirstWayBlob < 0) FirstWayBlob = job.Start;
                if (b.HasRelations && FirstRelationBlob < 0) FirstRelationBlob = job.Start;
                if (b.MinNode <= b.MaxNode && m_Indexed.Add(job.Start)) m_NodeBlocks.Add(new OsmNodeBlock(job.Start, b.MinNode, b.MaxNode));
                for (int i = 0; i < b.NodeIds.Count; i++) sink.Node(b.NodeIds[i], b.NodeLats[i], b.NodeLons[i], b.NodeTags[i] ?? s_NoTags);
                for (int i = 0; i < b.WayIds.Count; i++)
                {
                    m_ApplyRefs.Clear();
                    m_ApplyRefs.AddRange(b.WayRefs[i]);
                    sink.Way(b.WayIds[i], m_ApplyRefs, b.WayTags[i] ?? s_NoTags);
                }

                for (int i = 0; i < b.RelationIds.Count; i++)
                {
                    m_ApplyMembers.Clear();
                    m_ApplyMembers.AddRange(b.RelationMembers[i]);
                    sink.Relation(b.RelationIds[i], m_ApplyMembers, b.RelationTags[i] ?? s_NoTags);
                }

                progress?.Invoke(job.End);
                if (!Sorted) return false;
                return last == OsmKinds.Nodes ? b.HasWays || b.HasRelations : last == OsmKinds.Ways && b.HasRelations;
            }
            finally
            {
                b.Clear();
                m_Batches.Add(b);
            }
        }

        /// <summary>Reads one blob's header and data at the stream's position; its type.</summary>
        string ReadBlob(out byte[] data, out int dataSize)
        {
            if (ReadSome(m_Length, 4) != 4) throw new OsmPbfException("the file is cut short");
            int headerLength = (m_Length[0] << 24) | (m_Length[1] << 16) | (m_Length[2] << 8) | m_Length[3];
            if (headerLength <= 0 || headerLength > MaxBlobHeaderBytes) throw new OsmPbfException($"a block header of {headerLength} bytes");
            if (m_Blob.Length < headerLength) m_Blob = new byte[headerLength];
            if (ReadSome(m_Blob, headerLength) != headerLength) throw new OsmPbfException("the file is cut short");
            ReadBlobHeader(m_Blob, headerLength, out string type, out dataSize);
            if (dataSize < 0 || dataSize > MaxBlobBytes) throw new OsmPbfException($"a block of {dataSize} bytes");
            data = RentBuffer(dataSize);
            if (ReadSome(data, dataSize) != dataSize)
            {
                ReturnBuffer(data);
                throw new OsmPbfException("the file is cut short");
            }

            return type;
        }

        byte[] RentBuffer(int size)
        {
            if (m_Buffers.TryTake(out byte[] b) && b.Length >= size) return b;
            return new byte[Math.Max(size, 64 * 1024)];
        }

        void ReturnBuffer(byte[] b)
        {
            if (b != null) m_Buffers.Add(b);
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

        static void ReadBlobHeader(byte[] b, int end, out string type, out int dataSize)
        {
            type = null;
            dataSize = -1;
            int p = 0;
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

        // ---------------------------------------------------------------- one block

        /// <summary>The elements of one block that were wanted, waiting to be handed on in order.</summary>
        sealed class Batch
        {
            public bool HasWays, HasRelations;
            public long MinNode, MaxNode;
            public readonly List<long> NodeIds = new List<long>();
            public readonly List<int> NodeLats = new List<int>();
            public readonly List<int> NodeLons = new List<int>();
            public readonly List<KeyValuePair<string, string>[]> NodeTags = new List<KeyValuePair<string, string>[]>();
            public readonly List<long> WayIds = new List<long>();
            public readonly List<long[]> WayRefs = new List<long[]>();
            public readonly List<KeyValuePair<string, string>[]> WayTags = new List<KeyValuePair<string, string>[]>();
            public readonly List<long> RelationIds = new List<long>();
            public readonly List<OsmMember[]> RelationMembers = new List<OsmMember[]>();
            public readonly List<KeyValuePair<string, string>[]> RelationTags = new List<KeyValuePair<string, string>[]>();

            public void Clear()
            {
                HasWays = HasRelations = false;
                MinNode = long.MaxValue;
                MaxNode = long.MinValue;
                NodeIds.Clear();
                NodeLats.Clear();
                NodeLons.Clear();
                NodeTags.Clear();
                WayIds.Clear();
                WayRefs.Clear();
                WayTags.Clear();
                RelationIds.Clear();
                RelationMembers.Clear();
                RelationTags.Clear();
            }

            public void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags)
            {
                NodeIds.Add(id);
                NodeLats.Add(lat);
                NodeLons.Add(lon);
                NodeTags.Add(tags);
            }

            public void Saw(long id)
            {
                if (id < MinNode) MinNode = id;
                if (id > MaxNode) MaxNode = id;
            }
        }

        /// <summary>Unpacks and decodes blocks: one per thread, with its own buffers and string table.</summary>
        sealed class BlockDecoder
        {
            byte[] m_Raw = new byte[256 * 1024];
            readonly byte[] m_One = new byte[1];

            // The block's strings: where each is in the block, read when first needed.
            int[] m_StringAt = new int[1024];
            int[] m_StringLength = new int[1024];
            string[] m_Strings = new string[1024];
            int m_StringCount;
            byte[] m_StringBlock;

            readonly List<long> m_Refs = new List<long>();
            readonly List<OsmMember> m_Members = new List<OsmMember>();
            readonly List<ulong> m_Roles = new List<ulong>();
            readonly List<KeyValuePair<string, string>> m_Tags = new List<KeyValuePair<string, string>>();
            readonly List<(int at, int length)> m_Groups = new List<(int, int)>();

            public byte[] Raw => m_Raw;

            public void Decode(byte[] blob, int size, OsmKinds kinds, IOsmPbfFilter filter, Batch batch)
            {
                int n = Unpack(blob, size);
                try
                {
                    ReadPrimitiveBlock(m_Raw, n, kinds, filter, batch);
                }
                finally
                {
                    // The strings read belong to this block only.
                    Array.Clear(m_Strings, 0, m_StringCount);
                    m_StringCount = 0;
                    m_StringBlock = null;
                }
            }

            /// <summary>The blob's data, uncompressed, into <see cref="Raw"/>; its length.</summary>
            public int Unpack(byte[] b, int end)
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

                    if (got == rawSize && inflate.Read(m_One, 0, 1) > 0) throw new OsmPbfException("a compressed block larger than it says");
                }
                catch (OsmPbfException)
                {
                    throw;
                }
                catch (Exception e) when (e is InvalidDataException || e is IOException || e is ArgumentException)
                {
                    // .NET says InvalidDataException; Unity's Mono says IOException ("Corrupted data ReadInternal").
                    throw new OsmPbfException("a damaged compressed block", e);
                }

                if (got != rawSize) throw new OsmPbfException("a compressed block smaller than it says");
                return rawSize;
            }

            void EnsureRaw(int size)
            {
                if (m_Raw.Length < size) m_Raw = new byte[Math.Max(size, Math.Min(MaxRawBytes, m_Raw.Length * 2))];
            }

            void ReadPrimitiveBlock(byte[] b, int end, OsmKinds kinds, IOsmPbfFilter filter, Batch batch)
            {
                long granularity = 100, latOffset = 0, lonOffset = 0;
                m_StringCount = 0;
                m_StringBlock = b;
                m_Groups.Clear();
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
                        m_Groups.Add((p, len));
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
                foreach ((int at, int length) in m_Groups)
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
                        if (field == 3) batch.HasWays = true;
                        if (field == 4) batch.HasRelations = true;
                        switch (field)
                        {
                            case 1 when (kinds & OsmKinds.Nodes) != 0:
                                ReadNode(b, q, q + len, scale, filter, batch);
                                break;
                            case 2 when (kinds & OsmKinds.Nodes) != 0:
                                ReadDense(b, q, q + len, scale, filter, batch);
                                break;
                            case 3 when (kinds & OsmKinds.Ways) != 0:
                                ReadWay(b, q, q + len, filter, batch);
                                break;
                            case 4 when (kinds & OsmKinds.Relations) != 0:
                                ReadRelation(b, q, q + len, filter, batch);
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
                        if (m_StringCount == m_StringAt.Length)
                        {
                            Array.Resize(ref m_StringAt, m_StringCount * 2);
                            Array.Resize(ref m_StringLength, m_StringCount * 2);
                            Array.Resize(ref m_Strings, m_StringCount * 2);
                        }

                        m_StringAt[m_StringCount] = p;
                        m_StringLength[m_StringCount] = len;
                        m_Strings[m_StringCount] = null;
                        m_StringCount++;
                        p += len;
                    }
                    else
                    {
                        Skip(b, ref p, end, wire);
                    }
                }
            }

            /// <summary>A string of the block's table, read the first time it is needed and shared by every element using it.</summary>
            string Str(ulong index)
            {
                CheckString(index);
                int i = (int)index;
                string s = m_Strings[i];
                if (s == null)
                {
                    int len = m_StringLength[i];
                    s = len == 0 ? string.Empty : Encoding.UTF8.GetString(m_StringBlock, m_StringAt[i], len);
                    m_Strings[i] = s;
                }

                return s;
            }

            void CheckString(ulong index)
            {
                if (index >= (ulong)m_StringCount) throw new OsmPbfException("a string the block does not have");
            }

            void ReadNode(byte[] b, int p, int end, Scale scale, IOsmPbfFilter filter, Batch batch)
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

                batch.Saw(id);
                int la = scale.Lat(lat), lo = scale.Lon(lon);
                if (filter != null && !filter.WantsNode(id, la, lo)) return;
                batch.Node(id, la, lo, Tags(b, keysAt, keysEnd, valsAt, valsEnd));
            }

            void ReadDense(byte[] b, int p, int end, Scale scale, IOsmPbfFilter filter, Batch batch)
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
                    batch.Saw(id);
                    int la = scale.Lat(lat), lo = scale.Lon(lon);
                    bool wanted = filter == null || filter.WantsNode(id, la, lo);
                    KeyValuePair<string, string>[] tags = null;
                    if (pk >= 0 && pk < kvEnd)
                    {
                        if (wanted) m_Tags.Clear();
                        while (true)
                        {
                            ulong k = Varint(b, ref pk, kvEnd);
                            if (k == 0) break;
                            ulong v = Varint(b, ref pk, kvEnd);
                            if (wanted)
                            {
                                m_Tags.Add(new KeyValuePair<string, string>(Str(k), Str(v)));
                            }
                            else
                            {
                                CheckString(k);
                                CheckString(v);
                            }
                        }

                        if (wanted && m_Tags.Count > 0) tags = m_Tags.ToArray();
                    }

                    if (wanted) batch.Node(id, la, lo, tags);
                }
            }

            void ReadWay(byte[] b, int p, int end, IOsmPbfFilter filter, Batch batch)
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

                if (filter != null && !filter.WantsWay(id, m_Refs)) return;
                batch.WayIds.Add(id);
                batch.WayRefs.Add(m_Refs.ToArray());
                batch.WayTags.Add(Tags(b, keysAt, keysEnd, valsAt, valsEnd));
            }

            void ReadRelation(byte[] b, int p, int end, IOsmPbfFilter filter, Batch batch)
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

                // Members first, their roles not yet read, so a relation not wanted costs no strings.
                m_Members.Clear();
                m_Roles.Clear();
                if (idsAt >= 0)
                {
                    long r = 0;
                    int pr = rolesAt, pt = typesAt;
                    while (idsAt < idsEnd)
                    {
                        r += Zig(Varint(b, ref idsAt, idsEnd));
                        if (pr < 0 || pr >= rolesEnd || pt < 0 || pt >= typesEnd) throw new OsmPbfException("a relation's members without roles or types");
                        ulong role = Varint(b, ref pr, rolesEnd);
                        CheckString(role);
                        ulong type = Varint(b, ref pt, typesEnd);
                        if (type > 2) throw new OsmPbfException("a relation member of an unknown type");
                        m_Members.Add(new OsmMember { Type = (OsmMemberType)type, Ref = r });
                        m_Roles.Add(role);
                    }
                }

                if (filter != null && !filter.WantsRelation(id, m_Members)) return;
                var members = new OsmMember[m_Members.Count];
                for (int i = 0; i < members.Length; i++)
                {
                    OsmMember m = m_Members[i];
                    m.Role = Str(m_Roles[i]);
                    members[i] = m;
                }

                batch.RelationIds.Add(id);
                batch.RelationMembers.Add(members);
                batch.RelationTags.Add(Tags(b, keysAt, keysEnd, valsAt, valsEnd));
            }

            KeyValuePair<string, string>[] Tags(byte[] b, int keysAt, int keysEnd, int valsAt, int valsEnd)
            {
                if (keysAt < 0 || keysAt >= keysEnd) return null;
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
