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
    /// Up to three passes over each file: everything, then (sorted files:
    /// only the ways' part) the member ways the first pass could not know it
    /// needed, then (only the nodes' part) the nodes outside the box those
    /// ways use. Unity-free.
    /// </summary>
    public sealed class OsmExtract
    {
        /// <summary>The box kept, degrees.</summary>
        public double West, South, East, North;

        long[] m_Ids = new long[1024];
        int[] m_Lats = new int[1024];
        int[] m_Lons = new int[1024];
        int m_Count;
        bool m_Sorted = true;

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
                Array.Resize(ref m_Ids, m_Count * 2);
                Array.Resize(ref m_Lats, m_Count * 2);
                Array.Resize(ref m_Lons, m_Count * 2);
            }

            if (m_Count > 0 && id <= m_Ids[m_Count - 1]) m_Sorted = false;
            m_Ids[m_Count] = id;
            m_Lats[m_Count] = lat;
            m_Lons[m_Count] = lon;
            m_Count++;
        }

        void EnsureSorted()
        {
            if (m_Sorted) return;
            var order = new int[m_Count];
            for (int i = 0; i < m_Count; i++) order[i] = i;
            var keys = new long[m_Count];
            Array.Copy(m_Ids, keys, m_Count);
            Array.Sort(keys, order);
            var lats = new int[Math.Max(1024, m_Count)];
            var lons = new int[lats.Length];
            var ids = new long[lats.Length];
            int n = 0;
            for (int i = 0; i < m_Count; i++)
            {
                if (n > 0 && ids[n - 1] == keys[i]) continue; // the same node from two extracts
                ids[n] = keys[i];
                lats[n] = m_Lats[order[i]];
                lons[n] = m_Lons[order[i]];
                n++;
            }

            m_Ids = ids;
            m_Lats = lats;
            m_Lons = lons;
            m_Count = n;
            m_Sorted = true;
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
            Action<float> progress = null, CancellationToken cancel = default)
        {
            var data = new OsmExtract { West = west, South = south, East = east, North = north };
            var box = new Box(E7(south, true), E7(west, true), E7(north, false), E7(east, false));
            var readers = new List<(string path, FileStream stream, OsmPbfReader reader)>();
            try
            {
                foreach (string path in files)
                {
                    FileStream stream = File.OpenRead(path);
                    readers.Add((path, stream, new OsmPbfReader(stream)));
                }

                long total = 0;
                foreach (var r in readers) total += r.reader.FileLength;
                total = Math.Max(1, total * 3);
                long done = 0;

                // 1. Everything: nodes in the box, ways using them, relations using those.
                var first = new FirstPass(data, box);
                foreach (var r in readers)
                {
                    long before = done;
                    Pass(r.path, () => r.reader.Read(first, OsmKinds.All, 0, -1, cancel, at => progress?.Invoke((float)((before + at) / (double)total))));
                    done += r.reader.FileLength;
                }

                first.ResolveMasters();

                // 2. Member ways the relations need whole, which the first pass did not keep.
                var wantedWays = new HashSet<long>();
                foreach (OsmExtractRelation rel in data.Relations.Values)
                {
                    if (!WantsWholeWays(rel.Tags)) continue;
                    foreach (OsmMember m in rel.Members)
                    {
                        if (m.Type == OsmMemberType.Way && !data.Ways.ContainsKey(m.Ref)) wantedWays.Add(m.Ref);
                    }
                }

                foreach (var r in readers)
                {
                    long before = done;
                    if (wantedWays.Count > 0)
                    {
                        bool part = r.reader.Sorted && r.reader.FirstWayBlob >= 0;
                        long from = part ? r.reader.FirstWayBlob : 0, to = part ? r.reader.FirstRelationBlob : -1;
                        var sink = new WaysPass(data, wantedWays);
                        Pass(r.path, () => r.reader.Read(sink, OsmKinds.Ways, from, to, cancel, at => progress?.Invoke((float)((before + at) / (double)total))));
                    }

                    done += r.reader.FileLength;
                }

                // 3. The nodes outside the box those ways, and the relations' member nodes, use.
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

                foreach (var r in readers)
                {
                    long before = done;
                    if (wantedNodes.Count > 0)
                    {
                        long to = r.reader.Sorted && r.reader.FirstWayBlob >= 0 ? r.reader.FirstWayBlob : -1;
                        var sink = new NodesPass(data, wantedNodes);
                        Pass(r.path, () => r.reader.Read(sink, OsmKinds.Nodes, 0, to, cancel, at => progress?.Invoke((float)((before + at) / (double)total))));
                    }

                    done += r.reader.FileLength;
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

        static OsmExtractRelation Copy(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags) =>
            new OsmExtractRelation { Id = id, Members = members.ToArray(), Tags = tags };

        sealed class FirstPass : IOsmPbfSink
        {
            readonly OsmExtract m_Data;
            readonly Box m_Box;
            readonly List<OsmExtractRelation> m_Masters = new List<OsmExtractRelation>();

            public FirstPass(OsmExtract data, Box box)
            {
                m_Data = data;
                m_Box = box;
            }

            public void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags)
            {
                if (!m_Box.Holds(lat, lon)) return;
                m_Data.AddNode(id, lat, lon);
                if (tags.Length > 0) m_Data.NodeTags[id] = tags;
            }

            public void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags)
            {
                if (m_Data.Ways.ContainsKey(id)) return; // from another extract
                foreach (long r in refs)
                {
                    if (!m_Data.HasNode(r)) continue;
                    m_Data.Ways[id] = new OsmExtractWay { Id = id, Refs = refs.ToArray(), Tags = tags };
                    return;
                }
            }

            public void Relation(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags)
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

        sealed class WaysPass : IOsmPbfSink
        {
            readonly OsmExtract m_Data;
            readonly HashSet<long> m_Wanted;

            public WaysPass(OsmExtract data, HashSet<long> wanted)
            {
                m_Data = data;
                m_Wanted = wanted;
            }

            public void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags)
            {
            }

            public void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags)
            {
                if (m_Wanted.Contains(id) && !m_Data.Ways.ContainsKey(id)) m_Data.Ways[id] = new OsmExtractWay { Id = id, Refs = refs.ToArray(), Tags = tags };
            }

            public void Relation(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags)
            {
            }
        }

        sealed class NodesPass : IOsmPbfSink
        {
            readonly OsmExtract m_Data;
            readonly HashSet<long> m_Wanted;

            public NodesPass(OsmExtract data, HashSet<long> wanted)
            {
                m_Data = data;
                m_Wanted = wanted;
            }

            public void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags)
            {
                if (!m_Wanted.Remove(id)) return;
                m_Data.AddNode(id, lat, lon);
                if (tags.Length > 0) m_Data.NodeTags[id] = tags;
            }

            public void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags)
            {
            }

            public void Relation(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags)
            {
            }
        }
    }
}
