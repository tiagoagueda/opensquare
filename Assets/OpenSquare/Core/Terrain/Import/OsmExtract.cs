using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>A way of an extract: its nodes, tags and the box around its known nodes (1e-7 degrees).</summary>
    public sealed class OsmExtractWay
    {
        public long Id;
        public long[] Refs;
        public KeyValuePair<string, string>[] Tags;
        public int MinLat = int.MaxValue, MinLon = int.MaxValue, MaxLat = int.MinValue, MaxLon = int.MinValue;

        public bool HasBounds => MinLat <= MaxLat;
    }

    /// <summary>A relation of an extract.</summary>
    public sealed class OsmExtractRelation
    {
        public long Id;
        public OsmMember[] Members;
        public KeyValuePair<string, string>[] Tags;
    }

    /// <summary>
    /// The OpenStreetMap data around a map, cut from one or more Geofabrik
    /// extracts (issue #1099), for <see cref="OsmExtractQuery"/> to answer the
    /// game's Overpass queries from. What is kept:
    /// <list type="bullet">
    /// <item>every node inside the box, with its tags;</item>
    /// <item>every way with a node inside the box, with all its nodes, even
    /// those outside (as Overpass's <c>out geom</c> gives them);</item>
    /// <item>every relation with a member kept, its member ways whole (so a
    /// river or a municipality comes complete) except for routes, whose
    /// stops are kept wherever they are; route masters of kept routes;</item>
    /// <item>every country (<c>boundary=administrative</c>,
    /// <c>admin_level=2</c>), whole, for <c>is_in</c>.</item>
    /// </list>
    /// Tags no part of the game reads (<see cref="Unused"/>: notes, sources,
    /// names in other languages) are left out, and the strings kept are
    /// shared, to hold less.
    /// <para>
    /// The passes over each file (#1099 follow-up): the nodes in the box;
    /// the ways using them; the relations; the member ways the relations
    /// need whole; then only the blocks holding the nodes outside the box
    /// those ways use. In a sorted file (Geofabrik's are) each pass reads
    /// only its part of the file, the blocks are decoded on several threads
    /// (<see cref="OsmPbfReader.Threads"/>), and an element outside what is
    /// wanted costs no strings. Unity-free.
    /// </para>
    /// </summary>
    public sealed partial class OsmExtract
    {
        /// <summary>The box kept, degrees.</summary>
        public double West, South, East, North;

        long[] m_Ids = new long[1024];
        int[] m_Lats = new int[1024];
        int[] m_Lons = new int[1024];
        int m_Count;
        int m_SortedCount;

        public readonly Dictionary<long, KeyValuePair<string, string>[]> NodeTags = new Dictionary<long, KeyValuePair<string, string>[]>();
        public readonly Dictionary<long, OsmExtractWay> Ways = new Dictionary<long, OsmExtractWay>();
        public readonly Dictionary<long, OsmExtractRelation> Relations = new Dictionary<long, OsmExtractRelation>();

        /// <summary>The countries kept, by id, for <c>is_in</c>.</summary>
        public readonly List<long> Countries = new List<long>();

        /// <summary>How many node positions are known.</summary>
        public int NodeCount
        {
            get
            {
                EnsureSorted();
                return m_Count;
            }
        }

        /// <summary>The <paramref name="i"/>th known node, in id order.</summary>
        public void NodeAt(int i, out long id, out int lat, out int lon)
        {
            EnsureSorted();
            id = m_Ids[i];
            lat = m_Lats[i];
            lon = m_Lons[i];
        }

        /// <summary>Whether the box kept holds the box given (degrees).</summary>
        public bool Covers(double west, double south, double east, double north) =>
            west >= West && south >= South && east <= East && north <= North;

        public bool TryNode(long id, out int lat, out int lon)
        {
            EnsureSorted();
            int i = Array.BinarySearch(m_Ids, 0, m_Count, id);
            if (i < 0)
            {
                lat = lon = 0;
                return false;
            }

            lat = m_Lats[i];
            lon = m_Lons[i];
            return true;
        }

        /// <summary>Whether a node's position is known. Safe on several threads at once once the nodes are sorted (no node added since the last call).</summary>
        public bool HasNode(long id)
        {
            EnsureSorted();
            return Array.BinarySearch(m_Ids, 0, m_Count, id) >= 0;
        }

        /// <summary>Adds a node's position (tests and the clip).</summary>
        public void AddNode(long id, int lat, int lon)
        {
            if (m_Count == m_Ids.Length)
            {
                int size = m_Count * 2;
                Array.Resize(ref m_Ids, size);
                Array.Resize(ref m_Lats, size);
                Array.Resize(ref m_Lons, size);
            }

            bool inOrder = m_SortedCount == m_Count && (m_Count == 0 || id > m_Ids[m_Count - 1]);
            m_Ids[m_Count] = id;
            m_Lats[m_Count] = lat;
            m_Lons[m_Count] = lon;
            m_Count++;
            if (inOrder) m_SortedCount = m_Count;
        }

        /// <summary>
        /// Puts the nodes added out of order among the others: only they are
        /// sorted (beside them), then merged from the end, so no second copy
        /// of every node is made. A node from two extracts is kept once.
        /// </summary>
        void EnsureSorted()
        {
            if (m_SortedCount == m_Count) return;
            int tail = m_Count - m_SortedCount;
            var ids = new long[tail];
            var pos = new long[tail];
            for (int i = 0; i < tail; i++)
            {
                int j = m_SortedCount + i;
                ids[i] = m_Ids[j];
                pos[i] = ((long)m_Lats[j] << 32) | (uint)m_Lons[j];
            }

            Array.Sort(ids, pos);

            // Merge from the end: the write index never passes an unread one.
            int a = m_SortedCount - 1, b = tail - 1, w = m_Count - 1;
            while (b >= 0)
            {
                if (a >= 0 && m_Ids[a] > ids[b])
                {
                    m_Ids[w] = m_Ids[a];
                    m_Lats[w] = m_Lats[a];
                    m_Lons[w] = m_Lons[a];
                    a--;
                }
                else
                {
                    m_Ids[w] = ids[b];
                    m_Lats[w] = (int)(pos[b] >> 32);
                    m_Lons[w] = (int)pos[b];
                    b--;
                }

                w--;
            }

            // The same node from two extracts, or twice from one.
            int n = 0;
            for (int i = 0; i < m_Count; i++)
            {
                if (n > 0 && m_Ids[n - 1] == m_Ids[i]) continue;
                m_Ids[n] = m_Ids[i];
                m_Lats[n] = m_Lats[i];
                m_Lons[n] = m_Lons[i];
                n++;
            }

            m_Count = n;
            m_SortedCount = n;
        }

        /// <summary>Works out each way's box from the nodes known; call once the nodes are in.</summary>
        public void Finish()
        {
            EnsureSorted();
            foreach (OsmExtractWay way in Ways.Values)
            {
                way.MinLat = way.MinLon = int.MaxValue;
                way.MaxLat = way.MaxLon = int.MinValue;
                foreach (long r in way.Refs)
                {
                    if (!TryNode(r, out int lat, out int lon)) continue;
                    if (lat < way.MinLat) way.MinLat = lat;
                    if (lat > way.MaxLat) way.MaxLat = lat;
                    if (lon < way.MinLon) way.MinLon = lon;
                    if (lon > way.MaxLon) way.MaxLon = lon;
                }
            }

            Countries.Sort();
        }

        /// <summary>A degree value in 1e-7 degrees, rounded outwards from the box when <paramref name="down"/> says which way.</summary>
        public static int E7(double degrees, bool down)
        {
            double v = degrees * 1e7;
            v = down ? Math.Floor(v) : Math.Ceiling(v);
            return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, v));
        }

        // ---------------------------------------------------------------- tags

        /// <summary>
        /// Whether a tag is one no part of the game reads, and no query asks
        /// for, so the cut leaves it out: notes and fix-me's, sources (but
        /// <c>source:maxspeed</c>, which speed limits read), survey dates,
        /// and names in other languages (<c>name:xx</c> and the like), of
        /// which a country or a city carries hundreds.
        /// </summary>
        public static bool Unused(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            switch (key)
            {
                case "note":
                case "fixme":
                case "FIXME":
                case "created_by":
                case "source":
                case "check_date":
                case "survey:date":
                case "source_ref":
                    return true;
                case "source:maxspeed":
                    return false;
            }

            return key.StartsWith("note:", StringComparison.Ordinal) || key.StartsWith("fixme:", StringComparison.Ordinal) ||
                   key.StartsWith("source:", StringComparison.Ordinal) || key.StartsWith("check_date:", StringComparison.Ordinal) ||
                   key.StartsWith("name:", StringComparison.Ordinal) || key.StartsWith("alt_name:", StringComparison.Ordinal) ||
                   key.StartsWith("old_name:", StringComparison.Ordinal) || key.StartsWith("official_name:", StringComparison.Ordinal) ||
                   key.StartsWith("short_name:", StringComparison.Ordinal);
        }

        /// <summary>Shares the strings the cut keeps, so a value used a million times is held once.</summary>
        sealed class Strings
        {
            readonly Dictionary<string, string> m_Pool = new Dictionary<string, string>(StringComparer.Ordinal);

            public string Share(string s)
            {
                if (s == null) return null;
                if (m_Pool.TryGetValue(s, out string held)) return held;
                m_Pool[s] = s;
                return s;
            }

            /// <summary>The tags kept: without the unused ones, their strings shared. The array given is reused when nothing is left out.</summary>
            public KeyValuePair<string, string>[] Tags(KeyValuePair<string, string>[] tags)
            {
                if (tags == null || tags.Length == 0) return tags;
                int kept = 0;
                foreach (KeyValuePair<string, string> t in tags)
                {
                    if (!Unused(t.Key)) kept++;
                }

                KeyValuePair<string, string>[] result = kept == tags.Length ? tags : new KeyValuePair<string, string>[kept];
                int n = 0;
                foreach (KeyValuePair<string, string> t in tags)
                {
                    if (Unused(t.Key)) continue;
                    result[n++] = new KeyValuePair<string, string>(Share(t.Key), Share(t.Value));
                }

                return result;
            }

            public OsmMember[] Members(List<OsmMember> members)
            {
                var result = members.ToArray();
                for (int i = 0; i < result.Length; i++) result[i].Role = Share(result[i].Role);
                return result;
            }
        }

        // ---------------------------------------------------------------- clipping

        /// <summary>Whether a relation's member ways are wanted whole (not for routes, whose ways may cross a country).</summary>
        public static bool WantsWholeWays(KeyValuePair<string, string>[] tags)
        {
            string type = Tag(tags, "type");
            return type != "route" && type != "route_master" && type != "superroute" && type != "network";
        }

        public static string Tag(KeyValuePair<string, string>[] tags, string key)
        {
            if (tags == null) return null;
            foreach (KeyValuePair<string, string> t in tags)
            {
                if (t.Key == key) return t.Value;
            }

            return null;
        }

        static bool IsCountry(KeyValuePair<string, string>[] tags) =>
            Tag(tags, "boundary") == "administrative" && Tag(tags, "admin_level") == "2";

        /// <summary>
        /// Cuts the box (degrees) out of the files. <paramref name="progress"/>
        /// gets 0 to 1. A file that cannot be read throws
        /// <see cref="OsmPbfException"/> with its <see cref="OsmPbfException.FilePath"/>.
        /// </summary>
        public static OsmExtract Clip(IReadOnlyList<string> files, double west, double south, double east, double north,
            Action<float> progress = null, CancellationToken cancel = default) =>
            Clip(files, west, south, east, north, OsmPbfReader.DefaultThreads, progress, cancel);

        /// <summary>As the other, on <paramref name="threads"/> threads; the result is the same for any number.</summary>
        public static OsmExtract Clip(IReadOnlyList<string> files, double west, double south, double east, double north,
            int threads, Action<float> progress = null, CancellationToken cancel = default)
        {
            var data = new OsmExtract { West = west, South = south, East = east, North = north };
            var box = new Box(E7(south, true), E7(west, true), E7(north, false), E7(east, false));
            var strings = new Strings();
            var readers = new List<(string path, FileStream stream, OsmPbfReader reader)>();
            try
            {
                foreach (string path in files)
                {
                    FileStream stream = File.OpenRead(path);
                    readers.Add((path, stream, new OsmPbfReader(stream) { Threads = threads }));
                }

                long total = 0;
                foreach (var r in readers) total += r.reader.FileLength;
                total = Math.Max(1, total);

                // Each pass's share of the progress bar, by what it reads of a sorted file.
                const float nodesShare = 0.55f, waysShare = 0.2f, relationsShare = 0.05f, memberWaysShare = 0.05f;
                float done = 0f;
                void Step(float share, string path, OsmPbfReader reader, Action<Action<long>> read)
                {
                    float before = done;
                    float part = share * reader.FileLength / total;
                    Pass(path, () => read(at => progress?.Invoke(Math.Min(1f, before + part * at / Math.Max(1, reader.FileLength)))));
                    done = before + part;
                }

                // 1. The nodes in the box.
                var nodes = new NodesInBox(data, box, strings);
                foreach (var r in readers) Step(nodesShare, r.path, r.reader, p => r.reader.Read(nodes, OsmKinds.Nodes, 0, -1, cancel, p));
                data.EnsureSorted();

                // 2. The ways using them: the nodes do not change now, so every thread may look them up.
                var ways = new WaysUsingNodes(data, strings);
                foreach (var r in readers)
                {
                    long from = Begin(r.reader, OsmKinds.Ways);
                    if (from >= 0) Step(waysShare, r.path, r.reader, p => r.reader.Read(ways, OsmKinds.Ways, from, -1, cancel, p));
                }

                // 3. The relations using what is kept, the countries, and route masters.
                var relations = new RelationsKept(data, strings);
                foreach (var r in readers)
                {
                    long from = Begin(r.reader, OsmKinds.Relations);
                    if (from >= 0) Step(relationsShare, r.path, r.reader, p => r.reader.Read(relations, OsmKinds.Relations, from, -1, cancel, p));
                }

                relations.ResolveMasters();

                // 4. Member ways the relations need whole, which pass 2 did not keep.
                var wantedWays = new HashSet<long>();
                foreach (OsmExtractRelation rel in data.Relations.Values)
                {
                    if (!WantsWholeWays(rel.Tags)) continue;
                    foreach (OsmMember m in rel.Members)
                    {
                        if (m.Type == OsmMemberType.Way && !data.Ways.ContainsKey(m.Ref)) wantedWays.Add(m.Ref);
                    }
                }

                if (wantedWays.Count > 0)
                {
                    var sink = new WaysWanted(data, wantedWays, strings);
                    foreach (var r in readers)
                    {
                        long from = Begin(r.reader, OsmKinds.Ways);
                        if (from >= 0) Step(memberWaysShare, r.path, r.reader, p => r.reader.Read(sink, OsmKinds.Ways, from, -1, cancel, p));
                    }
                }

                // 5. The nodes outside the box those ways, and the relations' member nodes, use: only the blocks holding their ids.
                var wantedNodes = new HashSet<long>();
                foreach (OsmExtractWay way in data.Ways.Values)
                {
                    foreach (long id in way.Refs)
                    {
                        if (!data.HasNode(id)) wantedNodes.Add(id);
                    }
                }

                foreach (OsmExtractRelation rel in data.Relations.Values)
                {
                    foreach (OsmMember m in rel.Members)
                    {
                        if (m.Type == OsmMemberType.Node && !data.HasNode(m.Ref)) wantedNodes.Add(m.Ref);
                    }
                }

                float rest = 1f - done;
                if (wantedNodes.Count > 0)
                {
                    var sorted = new long[wantedNodes.Count];
                    wantedNodes.CopyTo(sorted);
                    Array.Sort(sorted);
                    var sink = new NodesWanted(data, wantedNodes, strings);
                    foreach (var r in readers)
                    {
                        List<long> blocks = BlocksHolding(r.reader.NodeBlocks, sorted);
                        Step(rest * r.reader.FileLength / total, r.path, r.reader, p => r.reader.ReadBlocks(sink, OsmKinds.Nodes, blocks, cancel, p));
                    }
                }

                data.Finish();
                progress?.Invoke(1f);
                return data;
            }
            finally
            {
                foreach (var r in readers) r.stream.Dispose();
            }
        }

        /// <summary>Where a pass over <paramref name="kind"/> begins: the part of a sorted file holding it (-1: none), or the whole file.</summary>
        static long Begin(OsmPbfReader reader, OsmKinds kind)
        {
            if (!reader.Sorted) return 0;
            // The nodes' pass read up to the first block of ways (or of relations, when there are no ways), or to the end when there is neither.
            return kind == OsmKinds.Ways ? reader.FirstWayBlob : reader.FirstRelationBlob;
        }

        /// <summary>The node blocks whose ids reach over one of <paramref name="sorted"/>, in the file's order.</summary>
        static List<long> BlocksHolding(IReadOnlyList<OsmNodeBlock> blocks, long[] sorted)
        {
            var result = new List<long>();
            foreach (OsmNodeBlock block in blocks)
            {
                int i = Array.BinarySearch(sorted, block.MinId);
                if (i < 0) i = ~i;
                if (i < sorted.Length && sorted[i] <= block.MaxId) result.Add(block.Start);
            }

            return result;
        }

        static void Pass(string path, Action read)
        {
            try
            {
                read();
            }
            catch (OsmPbfException e)
            {
                e.FilePath ??= path;
                throw;
            }
        }

        readonly struct Box
        {
            public readonly int South, West, North, East;

            public Box(int south, int west, int north, int east)
            {
                South = south;
                West = west;
                North = north;
                East = east;
            }

            public bool Holds(int lat, int lon) => lat >= South && lat <= North && lon >= West && lon <= East;
        }

        /// <summary>A pass that wants only some elements; the filters run on the decoding threads, the rest in order on the caller's.</summary>
        abstract class Filtered : IOsmPbfSink, IOsmPbfFilter
        {
            public virtual bool WantsNode(long id, int lat, int lon) => false;

            public virtual bool WantsWay(long id, List<long> refs) => false;

            public virtual bool WantsRelation(long id, List<OsmMember> members) => false;

            public virtual void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags)
            {
            }

            public virtual void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags)
            {
            }

            public virtual void Relation(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags)
            {
            }
        }

        sealed class NodesInBox : Filtered
        {
            readonly OsmExtract m_Data;
            readonly Box m_Box;
            readonly Strings m_Strings;

            public NodesInBox(OsmExtract data, Box box, Strings strings)
            {
                m_Data = data;
                m_Box = box;
                m_Strings = strings;
            }

            public override bool WantsNode(long id, int lat, int lon) => m_Box.Holds(lat, lon);

            public override void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags)
            {
                m_Data.AddNode(id, lat, lon);
                tags = m_Strings.Tags(tags);
                if (tags.Length > 0) m_Data.NodeTags[id] = tags;
            }
        }

        sealed class WaysUsingNodes : Filtered
        {
            readonly OsmExtract m_Data;
            readonly Strings m_Strings;

            public WaysUsingNodes(OsmExtract data, Strings strings)
            {
                m_Data = data;
                m_Strings = strings;
            }

            public override bool WantsWay(long id, List<long> refs)
            {
                foreach (long r in refs)
                {
                    if (m_Data.HasNode(r)) return true;
                }

                return false;
            }

            public override void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags)
            {
                if (m_Data.Ways.ContainsKey(id)) return; // from another extract
                m_Data.Ways[id] = new OsmExtractWay { Id = id, Refs = refs.ToArray(), Tags = m_Strings.Tags(tags) };
            }
        }

        sealed class RelationsKept : Filtered
        {
            readonly OsmExtract m_Data;
            readonly Strings m_Strings;
            readonly List<OsmExtractRelation> m_Masters = new List<OsmExtractRelation>();

            public RelationsKept(OsmExtract data, Strings strings)
            {
                m_Data = data;
                m_Strings = strings;
            }

            // Whether one is kept may hang on a relation earlier in the file: decided in order, below.
            public override bool WantsRelation(long id, List<OsmMember> members) => true;

            public override void Relation(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags)
            {
                if (m_Data.Relations.ContainsKey(id)) return;
                bool country = IsCountry(tags);
                bool keep = country;
                foreach (OsmMember m in members)
                {
                    if (keep) break;
                    keep = m.Type == OsmMemberType.Node ? m_Data.HasNode(m.Ref)
                        : m.Type == OsmMemberType.Way ? m_Data.Ways.ContainsKey(m.Ref)
                        : m_Data.Relations.ContainsKey(m.Ref);
                }

                if (keep)
                {
                    m_Data.Relations[id] = Copy(id, members, tags);
                    if (country) m_Data.Countries.Add(id);
                }
                else if (Tag(tags, "type") == "route_master")
                {
                    // Its routes may come later in the file.
                    m_Masters.Add(Copy(id, members, tags));
                }
            }

            OsmExtractRelation Copy(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags) =>
                new OsmExtractRelation { Id = id, Members = m_Strings.Members(members), Tags = m_Strings.Tags(tags) };

            /// <summary>Keeps the route masters of the routes kept.</summary>
            public void ResolveMasters()
            {
                foreach (OsmExtractRelation master in m_Masters)
                {
                    if (m_Data.Relations.ContainsKey(master.Id)) continue;
                    foreach (OsmMember m in master.Members)
                    {
                        if (m.Type != OsmMemberType.Relation || !m_Data.Relations.ContainsKey(m.Ref)) continue;
                        m_Data.Relations[master.Id] = master;
                        break;
                    }
                }
            }
        }

        sealed class WaysWanted : Filtered
        {
            readonly OsmExtract m_Data;
            readonly HashSet<long> m_Wanted;
            readonly Strings m_Strings;

            public WaysWanted(OsmExtract data, HashSet<long> wanted, Strings strings)
            {
                m_Data = data;
                m_Wanted = wanted;
                m_Strings = strings;
            }

            public override bool WantsWay(long id, List<long> refs) => m_Wanted.Contains(id);

            public override void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags)
            {
                if (!m_Data.Ways.ContainsKey(id)) m_Data.Ways[id] = new OsmExtractWay { Id = id, Refs = refs.ToArray(), Tags = m_Strings.Tags(tags) };
            }
        }

        sealed class NodesWanted : Filtered
        {
            readonly OsmExtract m_Data;
            readonly HashSet<long> m_Wanted;
            readonly HashSet<long> m_Got = new HashSet<long>();
            readonly Strings m_Strings;

            public NodesWanted(OsmExtract data, HashSet<long> wanted, Strings strings)
            {
                m_Data = data;
                m_Wanted = wanted;
                m_Strings = strings;
            }

            // Read on the decoding threads: the set does not change during the pass.
            public override bool WantsNode(long id, int lat, int lon) => m_Wanted.Contains(id);

            public override void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags)
            {
                if (!m_Got.Add(id)) return; // from another extract
                m_Data.AddNode(id, lat, lon);
                tags = m_Strings.Tags(tags);
                if (tags.Length > 0) m_Data.NodeTags[id] = tags;
            }
        }
    }
}
