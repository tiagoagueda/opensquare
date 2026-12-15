using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// Writes tiny OpenStreetMap PBF files for tests (issue #1099), so the
    /// Geofabrik path is tested without downloading anything: a header, then
    /// one block of dense nodes, one of ways and one of relations, each
    /// zlib-compressed (or stored raw). Tags are written "key=value".
    /// </summary>
    internal sealed class OsmPbfFixture
    {
        readonly List<(long id, double lat, double lon, string[] tags)> m_Nodes = new List<(long, double, double, string[])>();
        readonly List<(long id, long[] refs, string[] tags)> m_Ways = new List<(long, long[], string[])>();
        readonly List<(long id, (int type, long id, string role)[] members, string[] tags)> m_Relations = new List<(long, (int, long, string)[], string[])>();

        public string[] Required = { "OsmSchema-V0.6", "DenseNodes" };
        public bool Sorted = true;
        public bool Compress = true;

        /// <summary>The most elements of one kind in a block (real extracts hold 8 000).</summary>
        public int BlockSize = int.MaxValue;

        public OsmPbfFixture Node(long id, double lat, double lon, params string[] tags)
        {
            m_Nodes.Add((id, lat, lon, tags));
            return this;
        }

        public OsmPbfFixture Way(long id, long[] refs, params string[] tags)
        {
            m_Ways.Add((id, refs, tags));
            return this;
        }

        /// <summary>Members as "n5", "w12:outer", "r7:" (type letter, id, optional role).</summary>
        public OsmPbfFixture Relation(long id, string[] members, params string[] tags)
        {
            var list = new List<(int, long, string)>();
            foreach (string m in members)
            {
                int colon = m.IndexOf(':');
                string head = colon >= 0 ? m.Substring(0, colon) : m;
                string role = colon >= 0 ? m.Substring(colon + 1) : string.Empty;
                int type = head[0] == 'n' ? 0 : head[0] == 'w' ? 1 : 2;
                list.Add((type, long.Parse(head.Substring(1), System.Globalization.CultureInfo.InvariantCulture), role));
            }

            m_Relations.Add((id, list.ToArray(), tags));
            return this;
        }

        public string Write(string path)
        {
            File.WriteAllBytes(path, Bytes());
            return path;
        }

        public byte[] Bytes()
        {
            using var file = new MemoryStream();
            var header = new Proto();
            foreach (string f in Required) header.String(4, f);
            if (Sorted) header.String(5, "Sort.Type_then_ID");
            header.String(16, "OpenSquare tests");
            WriteBlob(file, "OSMHeader", header.ToArray(), Compress);

            var nodes = new List<(long id, double lat, double lon, string[] tags)>(m_Nodes);
            var ways = new List<(long id, long[] refs, string[] tags)>(m_Ways);
            var relations = new List<(long id, (int type, long id, string role)[] members, string[] tags)>(m_Relations);
            if (Sorted)
            {
                nodes.Sort((a, b) => a.id.CompareTo(b.id));
                ways.Sort((a, b) => a.id.CompareTo(b.id));
                relations.Sort((a, b) => a.id.CompareTo(b.id));
            }

            foreach (var part in Parts(nodes)) WriteBlob(file, "OSMData", NodeBlock(part), Compress);
            foreach (var part in Parts(ways)) WriteBlob(file, "OSMData", WayBlock(part), Compress);
            foreach (var part in Parts(relations)) WriteBlob(file, "OSMData", RelationBlock(part), Compress);
            return file.ToArray();
        }

        /// <summary>
        /// A digest of everything a cut holds, in id order, so two cuts can be
        /// compared: equal digests, equal cuts. Tags whose key
        /// <paramref name="skip"/> names are left out.
        /// </summary>
        public static string Digest(OsmExtract data, Func<string, bool> skip = null)
        {
            var sb = new StringBuilder();
            void Tags(KeyValuePair<string, string>[] tags)
            {
                if (tags == null) return;
                foreach (KeyValuePair<string, string> t in tags)
                {
                    if (skip == null || !skip(t.Key)) sb.Append('|').Append(t.Key).Append('=').Append(t.Value);
                }
            }

            sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R}\n", data.West, data.South, data.East, data.North));
            for (int i = 0; i < data.NodeCount; i++)
            {
                data.NodeAt(i, out long id, out int lat, out int lon);
                sb.Append('n').Append(id).Append(' ').Append(lat).Append(' ').Append(lon);
                if (data.NodeTags.TryGetValue(id, out var tags)) Tags(tags);
                sb.Append('\n');
            }

            var tagged = new List<long>(data.NodeTags.Keys);
            tagged.Sort();
            foreach (long id in tagged) sb.Append('t').Append(id).Append('\n');
            var ways = new List<long>(data.Ways.Keys);
            ways.Sort();
            foreach (long id in ways)
            {
                OsmExtractWay w = data.Ways[id];
                sb.Append('w').Append(id).Append(':').Append(string.Join(",", w.Refs));
                sb.Append(' ').Append(w.MinLat).Append(' ').Append(w.MinLon).Append(' ').Append(w.MaxLat).Append(' ').Append(w.MaxLon);
                Tags(w.Tags);
                sb.Append('\n');
            }

            var relations = new List<long>(data.Relations.Keys);
            relations.Sort();
            foreach (long id in relations)
            {
                OsmExtractRelation r = data.Relations[id];
                sb.Append('r').Append(id).Append(':');
                foreach (OsmMember m in r.Members) sb.Append((int)m.Type).Append(m.Ref).Append('/').Append(m.Role).Append(',');
                Tags(r.Tags);
                sb.Append('\n');
            }

            sb.Append("countries ").Append(string.Join(",", data.Countries));
            using var md5 = System.Security.Cryptography.MD5.Create();
            byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
            return BitConverter.ToString(hash).Replace("-", string.Empty) + " (" + data.NodeCount + " nodes, " + data.Ways.Count + " ways, " + data.Relations.Count + " relations)";
        }

        IEnumerable<List<T>> Parts<T>(List<T> all)
        {
            int size = Math.Max(1, BlockSize);
            for (int i = 0; i < all.Count; i += size) yield return all.GetRange(i, Math.Min(size, all.Count - i));
        }

        sealed class Strings
        {
            public readonly List<string> List = new List<string> { string.Empty };
            readonly Dictionary<string, int> m_Index = new Dictionary<string, int> { { string.Empty, 0 } };

            public int Of(string s)
            {
                if (m_Index.TryGetValue(s, out int i)) return i;
                m_Index[s] = List.Count;
                List.Add(s);
                return List.Count - 1;
            }

            public byte[] Table()
            {
                var p = new Proto();
                foreach (string s in List) p.Bytes(1, Encoding.UTF8.GetBytes(s));
                return p.ToArray();
            }
        }

        static (string k, string v) Split(string tag)
        {
            int eq = tag.IndexOf('=');
            return (tag.Substring(0, eq), tag.Substring(eq + 1));
        }

        static byte[] Block(Strings strings, byte[] group)
        {
            var block = new Proto();
            block.Bytes(1, strings.Table());
            block.Bytes(2, group);
            return block.ToArray();
        }

        static byte[] NodeBlock(List<(long id, double lat, double lon, string[] tags)> nodes)
        {
            var strings = new Strings();
            var ids = new List<long>();
            var lats = new List<long>();
            var lons = new List<long>();
            var kv = new List<long>();
            foreach (var n in nodes)
            {
                ids.Add(n.id);
                // Granularity 100: one unit is 1e-7 degrees.
                lats.Add((long)Math.Round(n.lat * 1e7));
                lons.Add((long)Math.Round(n.lon * 1e7));
                foreach (string t in n.tags)
                {
                    (string k, string v) = Split(t);
                    kv.Add(strings.Of(k));
                    kv.Add(strings.Of(v));
                }

                kv.Add(0);
            }

            var dense = new Proto();
            dense.PackedSInt64Delta(1, ids);
            dense.PackedSInt64Delta(8, lats);
            dense.PackedSInt64Delta(9, lons);
            dense.PackedVarints(10, kv);
            var group = new Proto();
            group.Bytes(2, dense.ToArray());
            return Block(strings, group.ToArray());
        }

        static byte[] WayBlock(List<(long id, long[] refs, string[] tags)> ways)
        {
            var strings = new Strings();
            var group = new Proto();
            foreach (var w in ways)
            {
                var way = new Proto();
                way.Varint(1, (ulong)w.id);
                var keys = new List<long>();
                var vals = new List<long>();
                foreach (string t in w.tags)
                {
                    (string k, string v) = Split(t);
                    keys.Add(strings.Of(k));
                    vals.Add(strings.Of(v));
                }

                if (keys.Count > 0)
                {
                    way.PackedVarints(2, keys);
                    way.PackedVarints(3, vals);
                }

                way.PackedSInt64Delta(8, new List<long>(w.refs));
                group.Bytes(3, way.ToArray());
            }

            return Block(strings, group.ToArray());
        }

        static byte[] RelationBlock(List<(long id, (int type, long id, string role)[] members, string[] tags)> relations)
        {
            var strings = new Strings();
            var group = new Proto();
            foreach (var r in relations)
            {
                var rel = new Proto();
                rel.Varint(1, (ulong)r.id);
                var keys = new List<long>();
                var vals = new List<long>();
                foreach (string t in r.tags)
                {
                    (string k, string v) = Split(t);
                    keys.Add(strings.Of(k));
                    vals.Add(strings.Of(v));
                }

                if (keys.Count > 0)
                {
                    rel.PackedVarints(2, keys);
                    rel.PackedVarints(3, vals);
                }

                var roles = new List<long>();
                var ids = new List<long>();
                var types = new List<long>();
                foreach (var m in r.members)
                {
                    roles.Add(strings.Of(m.role));
                    ids.Add(m.id);
                    types.Add(m.type);
                }

                rel.PackedVarints(8, roles);
                rel.PackedSInt64Delta(9, ids);
                rel.PackedVarints(10, types);
                group.Bytes(4, rel.ToArray());
            }

            return Block(strings, group.ToArray());
        }

        /// <summary>A blob with its header, as the file holds it.</summary>
        public static void WriteBlob(Stream file, string type, byte[] data, bool compress)
        {
            var blob = new Proto();
            if (compress)
            {
                blob.Varint(2, (ulong)data.Length);
                blob.Bytes(3, Zlib(data));
            }
            else
            {
                blob.Bytes(1, data);
            }

            byte[] body = blob.ToArray();
            var header = new Proto();
            header.String(1, type);
            header.Varint(3, (ulong)body.Length);
            byte[] head = header.ToArray();
            file.WriteByte((byte)(head.Length >> 24));
            file.WriteByte((byte)(head.Length >> 16));
            file.WriteByte((byte)(head.Length >> 8));
            file.WriteByte((byte)head.Length);
            file.Write(head, 0, head.Length);
            file.Write(body, 0, body.Length);
        }

        public static byte[] Zlib(byte[] data)
        {
            using var output = new MemoryStream();
            output.WriteByte(0x78);
            output.WriteByte(0x9C);
            using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, true)) deflate.Write(data, 0, data.Length);
            uint a = 1, b = 0;
            foreach (byte x in data)
            {
                a = (a + x) % 65521;
                b = (b + a) % 65521;
            }

            uint adler = (b << 16) | a;
            output.WriteByte((byte)(adler >> 24));
            output.WriteByte((byte)(adler >> 16));
            output.WriteByte((byte)(adler >> 8));
            output.WriteByte((byte)adler);
            return output.ToArray();
        }

        /// <summary>A protobuf message being written.</summary>
        internal sealed class Proto
        {
            readonly MemoryStream m_Out = new MemoryStream();

            public byte[] ToArray() => m_Out.ToArray();

            void Raw(ulong v)
            {
                while (v >= 0x80)
                {
                    m_Out.WriteByte((byte)(v | 0x80));
                    v >>= 7;
                }

                m_Out.WriteByte((byte)v);
            }

            public void Varint(int field, ulong value)
            {
                Raw((ulong)(field << 3));
                Raw(value);
            }

            public void Bytes(int field, byte[] data)
            {
                Raw((ulong)((field << 3) | 2));
                Raw((ulong)data.Length);
                m_Out.Write(data, 0, data.Length);
            }

            public void String(int field, string s) => Bytes(field, Encoding.UTF8.GetBytes(s));

            public void PackedVarints(int field, List<long> values)
            {
                var inner = new Proto();
                foreach (long v in values) inner.Raw((ulong)v);
                Bytes(field, inner.ToArray());
            }

            public void PackedSInt64Delta(int field, List<long> values)
            {
                var inner = new Proto();
                long last = 0;
                foreach (long v in values)
                {
                    long d = v - last;
                    last = v;
                    inner.Raw((ulong)((d << 1) ^ (d >> 63)));
                }

                Bytes(field, inner.ToArray());
            }
        }
    }
}
