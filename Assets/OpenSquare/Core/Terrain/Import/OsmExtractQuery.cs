using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// Answers the game's Overpass queries from an <see cref="OsmExtract"/>
    /// (issue #1099), writing the same XML an Overpass server would, so the
    /// cache files and every reader stay as they are. It understands the part
    /// of Overpass QL the game sends, and refuses anything else
    /// (<see cref="FormatException"/>):
    /// <list type="bullet">
    /// <item>settings (<c>[timeout:N][maxsize:B];</c>), read and ignored;</item>
    /// <item><c>node</c>, <c>way</c>, <c>rel</c>/<c>relation</c> and <c>nwr</c>
    /// with tag filters (<c>["k"]</c>, <c>[!"k"]</c>, <c>["k"="v"]</c>,
    /// <c>["k"!="v"]</c>, <c>["k"~"re"]</c>, <c>["k"!~"re"]</c>, <c>,i</c>),
    /// a bounding box <c>(s,w,n,e)</c>, and <c>(r.set)</c>, <c>(r.set:"role")</c>, <c>(br.set)</c>, <c>(pivot.set)</c>;</item>
    /// <item>unions <c>( … );</c>, named sets <c>-&gt;.name</c>, <c>is_in(lat,lon)</c>
    /// (countries only);</item>
    /// <item><c>out</c> with <c>geom</c>, <c>body</c>, <c>tags</c>, <c>skel</c> or <c>ids</c>.</item>
    /// </list>
    /// A way is in a box when one of its segments crosses it, a relation when
    /// one of its member nodes or ways is, as on Overpass. Output is sorted
    /// by id, nodes first, then ways, then relations. Unity-free.
    /// </summary>
    public static class OsmExtractQuery
    {
        public const string Note = "The data included in this document is from www.openstreetmap.org. The data is made available under ODbL.";

        /// <summary>A parsed query.</summary>
        public sealed class Parsed
        {
            internal readonly List<Statement> Statements = new List<Statement>();

            /// <summary>The boxes and points it asks about, degrees (west, south, east, north); none when it names no place.</summary>
            public readonly List<(double west, double south, double east, double north)> Boxes = new List<(double, double, double, double)>();

            /// <summary>The box round every place it asks about; false when it names none.</summary>
            public bool TryBounds(out double west, out double south, out double east, out double north)
            {
                west = south = double.MaxValue;
                east = north = double.MinValue;
                foreach (var b in Boxes)
                {
                    west = Math.Min(west, b.west);
                    south = Math.Min(south, b.south);
                    east = Math.Max(east, b.east);
                    north = Math.Max(north, b.north);
                }

                return Boxes.Count > 0;
            }
        }

        internal abstract class Statement
        {
            public string Into = "_";
        }

        sealed class Union : Statement
        {
            public readonly List<Statement> Parts = new List<Statement>();
        }

        sealed class Out : Statement
        {
            public string From = "_";
            public string Mode = "body";
        }

        sealed class IsIn : Statement
        {
            public double Lat, Lon;
        }

        sealed class Select : Statement
        {
            public bool Nodes, Ways, Relations;
            public readonly List<TagFilter> Tags = new List<TagFilter>();
            public bool HasBox;
            public int South, West, North, East;
            public string Recurse; // "r", "br" or "pivot"
            public string RecurseSet;
            public string Role; // (r.set:"role") only, null for every member
        }

        sealed class TagFilter
        {
            public string Key;
            public string Value;
            public Regex Pattern;
            public bool Negate;
            public bool KeyOnly;

            public bool Matches(KeyValuePair<string, string>[] tags)
            {
                string v = OsmExtract.Tag(tags, Key);
                bool hit;
                if (KeyOnly) hit = v != null;
                else if (v == null) hit = false;
                else if (Pattern != null) hit = Pattern.IsMatch(v);
                else hit = v == Value;
                if (Negate)
                {
                    // ["k"!="v"] holds for elements without k too, as on Overpass; [!"k"] means "no k".
                    return !hit;
                }

                return hit;
            }
        }

        sealed class Set
        {
            public readonly HashSet<long> Nodes = new HashSet<long>();
            public readonly HashSet<long> Ways = new HashSet<long>();
            public readonly HashSet<long> Relations = new HashSet<long>();
            public readonly HashSet<long> Areas = new HashSet<long>();

            public void Add(Set other)
            {
                Nodes.UnionWith(other.Nodes);
                Ways.UnionWith(other.Ways);
                Relations.UnionWith(other.Relations);
                Areas.UnionWith(other.Areas);
            }
        }

        // ---------------------------------------------------------------- parsing

        /// <summary>Reads a query; <see cref="FormatException"/> for anything outside the part of Overpass QL understood.</summary>
        public static Parsed Parse(string query)
        {
            var parsed = new Parsed();
            var p = new Scanner(query ?? string.Empty, parsed);
            p.Space();
            if (p.Peek == '[')
            {
                while (p.Peek == '[')
                {
                    p.Until(']');
                    p.Space();
                }

                p.Expect(';');
            }

            while (true)
            {
                p.Space();
                if (p.AtEnd) break;
                parsed.Statements.Add(p.Statement());
            }

            return parsed;
        }

        sealed class Scanner
        {
            readonly string m_Text;
            readonly Parsed m_Parsed;
            int m_Pos;

            public Scanner(string text, Parsed parsed)
            {
                m_Text = text;
                m_Parsed = parsed;
            }

            public bool AtEnd => m_Pos >= m_Text.Length;
            public char Peek => m_Pos < m_Text.Length ? m_Text[m_Pos] : '\0';

            FormatException Error(string what) => new FormatException($"Overpass query at {m_Pos}: {what}");

            public void Space()
            {
                while (m_Pos < m_Text.Length && char.IsWhiteSpace(m_Text[m_Pos])) m_Pos++;
            }

            public void Expect(char c)
            {
                Space();
                if (Peek != c) throw Error($"'{c}' expected");
                m_Pos++;
            }

            bool Accept(char c)
            {
                Space();
                if (Peek != c) return false;
                m_Pos++;
                return true;
            }

            bool AcceptText(string s)
            {
                Space();
                if (string.CompareOrdinal(m_Text, m_Pos, s, 0, s.Length) != 0) return false;
                m_Pos += s.Length;
                return true;
            }

            public void Until(char c)
            {
                int end = m_Text.IndexOf(c, m_Pos);
                if (end < 0) throw Error($"'{c}' expected");
                m_Pos = end + 1;
            }

            string Word()
            {
                Space();
                int start = m_Pos;
                while (m_Pos < m_Text.Length && (char.IsLetterOrDigit(m_Text[m_Pos]) || m_Text[m_Pos] == '_')) m_Pos++;
                if (m_Pos == start) throw Error("a word expected");
                return m_Text.Substring(start, m_Pos - start);
            }

            string Quoted()
            {
                Space();
                if (Peek != '"') throw Error("'\"' expected");
                m_Pos++;
                var sb = new StringBuilder();
                while (true)
                {
                    if (AtEnd) throw Error("a text not closed");
                    char c = m_Text[m_Pos++];
                    if (c == '"') break;
                    if (c == '\\' && !AtEnd)
                    {
                        char e = m_Text[m_Pos++];
                        // \" and \\ are the text's own; a regex's escapes (\. \d) are kept for the regex.
                        if (e != '"' && e != '\\') sb.Append('\\');
                        sb.Append(e);
                        continue;
                    }

                    sb.Append(c);
                }

                return sb.ToString();
            }

            double Number()
            {
                Space();
                int start = m_Pos;
                while (m_Pos < m_Text.Length && ("+-.eE".IndexOf(m_Text[m_Pos]) >= 0 || char.IsDigit(m_Text[m_Pos]))) m_Pos++;
                if (!double.TryParse(m_Text.Substring(start, m_Pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ||
                    double.IsNaN(v) || double.IsInfinity(v))
                {
                    throw Error("a number expected");
                }

                return v;
            }

            void Target(Statement s)
            {
                if (!AcceptText("->")) return;
                Expect('.');
                s.Into = Word();
            }

            public Statement Statement()
            {
                Space();
                if (Accept('('))
                {
                    var union = new Union();
                    while (!Accept(')'))
                    {
                        if (AtEnd) throw Error("')' expected");
                        union.Parts.Add(Statement());
                    }

                    Target(union);
                    Expect(';');
                    return union;
                }

                if (Accept('.'))
                {
                    string from = Word();
                    string word = Word();
                    if (word != "out") throw Error("only 'out' may follow a set");
                    Out o = OutRest();
                    o.From = from;
                    return o;
                }

                string kind = Word();
                switch (kind)
                {
                    case "out":
                        return OutRest();
                    case "is_in":
                    {
                        Expect('(');
                        var isIn = new IsIn { Lat = Number() };
                        Expect(',');
                        isIn.Lon = Number();
                        Expect(')');
                        Target(isIn);
                        Expect(';');
                        m_Parsed.Boxes.Add((isIn.Lon, isIn.Lat, isIn.Lon, isIn.Lat));
                        return isIn;
                    }
                    case "node":
                        return SelectRest(new Select { Nodes = true });
                    case "way":
                        return SelectRest(new Select { Ways = true });
                    case "rel":
                    case "relation":
                        return SelectRest(new Select { Relations = true });
                    case "nwr":
                        return SelectRest(new Select { Nodes = true, Ways = true, Relations = true });
                    default:
                        throw Error($"'{kind}' is not understood");
                }
            }

            Out OutRest()
            {
                var o = new Out();
                while (!Accept(';'))
                {
                    if (AtEnd) throw Error("';' expected");
                    string mode = Word();
                    switch (mode)
                    {
                        case "geom":
                        case "body":
                        case "tags":
                        case "skel":
                        case "ids":
                            o.Mode = mode;
                            break;
                        case "meta":
                            o.Mode = "body";
                            break;
                        case "qt":
                        case "asc":
                            break;
                        default:
                            throw Error($"'out {mode}' is not understood");
                    }
                }

                return o;
            }

            Select SelectRest(Select s)
            {
                while (true)
                {
                    Space();
                    if (Peek == '[')
                    {
                        m_Pos++;
                        s.Tags.Add(Filter());
                        Expect(']');
                    }
                    else if (Peek == '(')
                    {
                        m_Pos++;
                        Space();
                        if (char.IsLetter(Peek))
                        {
                            string how = Word();
                            if (how != "r" && how != "br" && how != "pivot") throw Error($"'({how}.' is not understood");
                            Expect('.');
                            s.Recurse = how;
                            s.RecurseSet = Word();
                            if (how == "r" && Accept(':')) s.Role = Quoted();
                        }
                        else
                        {
                            double south = Number();
                            Expect(',');
                            double west = Number();
                            Expect(',');
                            double north = Number();
                            Expect(',');
                            double east = Number();
                            s.HasBox = true;
                            s.South = OsmExtract.E7(south, true);
                            s.West = OsmExtract.E7(west, true);
                            s.North = OsmExtract.E7(north, false);
                            s.East = OsmExtract.E7(east, false);
                            m_Parsed.Boxes.Add((west, south, east, north));
                        }

                        Expect(')');
                    }
                    else
                    {
                        break;
                    }
                }

                Target(s);
                Expect(';');
                return s;
            }

            TagFilter Filter()
            {
                var f = new TagFilter();
                if (Accept('!'))
                {
                    f.Negate = true;
                    f.KeyOnly = true;
                    f.Key = Quoted();
                    return f;
                }

                f.Key = Quoted();
                Space();
                if (Peek == ']')
                {
                    f.KeyOnly = true;
                    return f;
                }

                if (AcceptText("!=")) f.Negate = true;
                else if (AcceptText("!~"))
                {
                    f.Negate = true;
                    f.Pattern = PatternOf(Quoted());
                    return f;
                }
                else if (Accept('~'))
                {
                    f.Pattern = PatternOf(Quoted());
                    return f;
                }
                else Expect('=');

                f.Value = Quoted();
                return f;
            }

            Regex PatternOf(string pattern)
            {
                bool ignoreCase = false;
                Space();
                if (Peek == ',')
                {
                    m_Pos++;
                    if (Word() != "i") throw Error("only ',i' may follow a pattern");
                    ignoreCase = true;
                }

                try
                {
                    return new Regex(pattern, RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None), TimeSpan.FromSeconds(1));
                }
                catch (ArgumentException e)
                {
                    throw Error("a pattern that is not understood: " + e.Message);
                }
            }
        }

        // ---------------------------------------------------------------- running

        /// <summary>Answers a query from the extract into a file, as an Overpass server would.</summary>
        public static void Run(string query, OsmExtract data, string path) => Run(Parse(query), data, path);

        public static void Run(Parsed query, OsmExtract data, string path)
        {
            using FileStream file = File.Create(path);
            Run(query, data, file);
        }

        public static void Run(Parsed query, OsmExtract data, Stream output)
        {
            var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false, NewLineHandling = NewLineHandling.Replace };
            using XmlWriter xml = XmlWriter.Create(output, settings);
            xml.WriteStartDocument();
            xml.WriteWhitespace("\n");
            xml.WriteStartElement("osm");
            xml.WriteAttributeString("version", "0.6");
            xml.WriteAttributeString("generator", "OpenSquare (OpenStreetMap extract)");
            xml.WriteWhitespace("\n");
            xml.WriteElementString("note", Note);
            xml.WriteWhitespace("\n");
            var sets = new Dictionary<string, Set>();
            foreach (Statement s in query.Statements) Execute(s, data, sets, xml);
            xml.WriteEndElement();
            xml.WriteWhitespace("\n");
            xml.WriteEndDocument();
        }

        static Set Get(Dictionary<string, Set> sets, string name) => sets.TryGetValue(name, out Set s) ? s : new Set();

        static Set Execute(Statement s, OsmExtract data, Dictionary<string, Set> sets, XmlWriter xml)
        {
            Set result;
            switch (s)
            {
                case Union u:
                    result = new Set();
                    foreach (Statement part in u.Parts)
                    {
                        Set got = Execute(part, data, sets, xml);
                        if (got != null) result.Add(got);
                    }

                    break;
                case Out o:
                    Write(Get(sets, o.From), o.Mode, data, xml);
                    return null;
                case IsIn i:
                    result = new Set();
                    foreach (long id in data.Countries)
                    {
                        if (data.Relations.TryGetValue(id, out OsmExtractRelation rel) && Closed(rel, data) && Inside(rel, data, i.Lat, i.Lon)) result.Areas.Add(id);
                    }

                    break;
                case Select q:
                    result = Evaluate(q, data, sets);
                    break;
                default:
                    throw new FormatException("an Overpass statement not understood");
            }

            sets[s.Into] = result;
            return result;
        }

        static Set Evaluate(Select q, OsmExtract data, Dictionary<string, Set> sets)
        {
            var result = new Set();
            Set input = q.Recurse != null ? Get(sets, q.RecurseSet) : null;
            if (q.Nodes)
            {
                IEnumerable<long> candidates;
                if (q.Recurse == "r") candidates = Members(input, data, OsmMemberType.Node, q.Role);
                else if (q.Recurse != null) candidates = Array.Empty<long>();
                else if (q.Tags.Count > 0) candidates = data.NodeTags.Keys;
                else candidates = AllNodes(data);
                foreach (long id in candidates)
                {
                    data.NodeTags.TryGetValue(id, out var tags);
                    if (!TagsMatch(q, tags)) continue;
                    if (q.HasBox && !(data.TryNode(id, out int lat, out int lon) && lat >= q.South && lat <= q.North && lon >= q.West && lon <= q.East)) continue;
                    result.Nodes.Add(id);
                }
            }

            if (q.Ways)
            {
                IEnumerable<long> candidates;
                if (q.Recurse == "r") candidates = Members(input, data, OsmMemberType.Way, q.Role);
                else if (q.Recurse != null) candidates = Array.Empty<long>();
                else candidates = data.Ways.Keys;
                foreach (long id in candidates)
                {
                    if (!data.Ways.TryGetValue(id, out OsmExtractWay way)) continue;
                    if (q.HasBox && !WayCrosses(way, data, q)) continue;
                    if (!TagsMatch(q, way.Tags)) continue;
                    result.Ways.Add(id);
                }
            }

            if (q.Relations)
            {
                IEnumerable<long> candidates;
                if (q.Recurse == "r") candidates = Members(input, data, OsmMemberType.Relation, q.Role);
                else if (q.Recurse == "pivot") candidates = input.Areas;
                else if (q.Recurse == "br") candidates = Parents(input, data);
                else candidates = data.Relations.Keys;
                foreach (long id in candidates)
                {
                    if (!data.Relations.TryGetValue(id, out OsmExtractRelation rel)) continue;
                    if (!TagsMatch(q, rel.Tags)) continue;
                    if (q.HasBox && !RelationCrosses(rel, data, q)) continue;
                    result.Relations.Add(id);
                }
            }

            return result;
        }

        static bool TagsMatch(Select q, KeyValuePair<string, string>[] tags)
        {
            foreach (TagFilter f in q.Tags)
            {
                if (!f.Matches(tags)) return false;
            }

            return true;
        }

        static IEnumerable<long> AllNodes(OsmExtract data)
        {
            int n = data.NodeCount;
            for (int i = 0; i < n; i++)
            {
                data.NodeAt(i, out long id, out _, out _);
                yield return id;
            }
        }

        static IEnumerable<long> Members(Set input, OsmExtract data, OsmMemberType type, string role)
        {
            var seen = new HashSet<long>();
            foreach (long rid in input.Relations)
            {
                if (!data.Relations.TryGetValue(rid, out OsmExtractRelation rel)) continue;
                foreach (OsmMember m in rel.Members)
                {
                    if (m.Type == type && (role == null || m.Role == role) && seen.Add(m.Ref)) yield return m.Ref;
                }
            }
        }

        static IEnumerable<long> Parents(Set input, OsmExtract data)
        {
            foreach (OsmExtractRelation rel in data.Relations.Values)
            {
                foreach (OsmMember m in rel.Members)
                {
                    if (m.Type == OsmMemberType.Relation && input.Relations.Contains(m.Ref))
                    {
                        yield return rel.Id;
                        break;
                    }
                }
            }
        }

        // ---------------------------------------------------------------- geometry

        static bool WayCrosses(OsmExtractWay way, OsmExtract data, Select q)
        {
            if (!way.HasBounds || way.MaxLat < q.South || way.MinLat > q.North || way.MaxLon < q.West || way.MinLon > q.East) return false;
            bool havePrevious = false;
            int lat0 = 0, lon0 = 0;
            foreach (long r in way.Refs)
            {
                if (!data.TryNode(r, out int lat, out int lon))
                {
                    havePrevious = false;
                    continue;
                }

                if (lat >= q.South && lat <= q.North && lon >= q.West && lon <= q.East) return true;
                if (havePrevious && SegmentCrosses(lon0, lat0, lon, lat, q)) return true;
                lat0 = lat;
                lon0 = lon;
                havePrevious = true;
            }

            return false;
        }

        /// <summary>Whether a segment whose ends are both outside the box crosses it (Liang–Barsky).</summary>
        static bool SegmentCrosses(double x0, double y0, double x1, double y1, Select q)
        {
            double t0 = 0, t1 = 1, dx = x1 - x0, dy = y1 - y0;
            return Clip(-dx, x0 - q.West, ref t0, ref t1) && Clip(dx, q.East - x0, ref t0, ref t1) &&
                   Clip(-dy, y0 - q.South, ref t0, ref t1) && Clip(dy, q.North - y0, ref t0, ref t1);
        }

        static bool Clip(double p, double r, ref double t0, ref double t1)
        {
            if (p == 0) return r >= 0;
            double t = r / p;
            if (p < 0)
            {
                if (t > t1) return false;
                if (t > t0) t0 = t;
            }
            else
            {
                if (t < t0) return false;
                if (t < t1) t1 = t;
            }

            return true;
        }

        static bool RelationCrosses(OsmExtractRelation rel, OsmExtract data, Select q)
        {
            foreach (OsmMember m in rel.Members)
            {
                if (m.Type == OsmMemberType.Node)
                {
                    if (data.TryNode(m.Ref, out int lat, out int lon) && lat >= q.South && lat <= q.North && lon >= q.West && lon <= q.East) return true;
                }
                else if (m.Type == OsmMemberType.Way && data.Ways.TryGetValue(m.Ref, out OsmExtractWay way) && WayCrosses(way, data, q))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether a relation's outline is whole in the extract: every member
        /// way there with every node known, and its ways' ends meeting in
        /// pairs, so its rings close. A neighbouring country that a region's
        /// extract holds only in part (Spain in Portugal's) is not.
        /// </summary>
        static bool Closed(OsmExtractRelation rel, OsmExtract data)
        {
            var ends = new Dictionary<long, int>();
            bool any = false;
            foreach (OsmMember m in rel.Members)
            {
                if (m.Type != OsmMemberType.Way) continue;
                if (!data.Ways.TryGetValue(m.Ref, out OsmExtractWay way) || way.Refs.Length < 2) return false;
                foreach (long r in way.Refs)
                {
                    if (!data.HasNode(r)) return false;
                }

                any = true;
                long first = way.Refs[0], last = way.Refs[way.Refs.Length - 1];
                if (first == last) continue;
                ends.TryGetValue(first, out int a);
                ends[first] = a + 1;
                ends.TryGetValue(last, out int b);
                ends[last] = b + 1;
            }

            if (!any) return false;
            foreach (int count in ends.Values)
            {
                if (count % 2 != 0) return false;
            }

            return true;
        }

        /// <summary>Whether a point lies inside a relation's rings: crossings of a ray over every member way's segments, in any order.</summary>
        static bool Inside(OsmExtractRelation rel, OsmExtract data, double latitude, double longitude)
        {
            double y = latitude * 1e7, x = longitude * 1e7;
            bool inside = false;
            foreach (OsmMember m in rel.Members)
            {
                if (m.Type != OsmMemberType.Way || !data.Ways.TryGetValue(m.Ref, out OsmExtractWay way)) continue;
                bool havePrevious = false;
                double x0 = 0, y0 = 0;
                foreach (long r in way.Refs)
                {
                    if (!data.TryNode(r, out int lat, out int lon))
                    {
                        havePrevious = false;
                        continue;
                    }

                    double x1 = lon, y1 = lat;
                    if (havePrevious && (y0 > y) != (y1 > y) && x < x0 + (x1 - x0) * (y - y0) / (y1 - y0)) inside = !inside;
                    x0 = x1;
                    y0 = y1;
                    havePrevious = true;
                }
            }

            return inside;
        }

        // ---------------------------------------------------------------- writing

        static void Write(Set set, string mode, OsmExtract data, XmlWriter xml)
        {
            bool geom = mode == "geom", tagsOnly = mode == "tags", ids = mode == "ids", skel = mode == "skel";
            var nodes = new List<long>(set.Nodes);
            nodes.Sort();
            foreach (long id in nodes)
            {
                xml.WriteStartElement("node");
                xml.WriteAttributeString("id", id.ToString(CultureInfo.InvariantCulture));
                if (!tagsOnly && !ids && data.TryNode(id, out int lat, out int lon))
                {
                    xml.WriteAttributeString("lat", Degrees(lat));
                    xml.WriteAttributeString("lon", Degrees(lon));
                }

                if (!skel && !ids && data.NodeTags.TryGetValue(id, out var tags)) WriteTags(tags, xml);
                xml.WriteEndElement();
                xml.WriteWhitespace("\n");
            }

            var ways = new List<long>(set.Ways);
            ways.Sort();
            foreach (long id in ways)
            {
                OsmExtractWay way = data.Ways[id];
                xml.WriteStartElement("way");
                xml.WriteAttributeString("id", id.ToString(CultureInfo.InvariantCulture));
                if (!tagsOnly && !ids)
                {
                    foreach (long r in way.Refs) WriteNd(r, geom, data, xml);
                }

                if (!skel && !ids) WriteTags(way.Tags, xml);
                xml.WriteEndElement();
                xml.WriteWhitespace("\n");
            }

            var relations = new List<long>(set.Relations);
            relations.Sort();
            foreach (long id in relations)
            {
                OsmExtractRelation rel = data.Relations[id];
                xml.WriteStartElement("relation");
                xml.WriteAttributeString("id", id.ToString(CultureInfo.InvariantCulture));
                if (!tagsOnly && !ids)
                {
                    foreach (OsmMember m in rel.Members)
                    {
                        xml.WriteStartElement("member");
                        xml.WriteAttributeString("type", m.Type == OsmMemberType.Node ? "node" : m.Type == OsmMemberType.Way ? "way" : "relation");
                        xml.WriteAttributeString("ref", m.Ref.ToString(CultureInfo.InvariantCulture));
                        xml.WriteAttributeString("role", Clean(m.Role ?? string.Empty));
                        if (geom && m.Type == OsmMemberType.Node && data.TryNode(m.Ref, out int lat, out int lon))
                        {
                            xml.WriteAttributeString("lat", Degrees(lat));
                            xml.WriteAttributeString("lon", Degrees(lon));
                        }
                        else if (geom && m.Type == OsmMemberType.Way && data.Ways.TryGetValue(m.Ref, out OsmExtractWay way))
                        {
                            foreach (long r in way.Refs)
                            {
                                if (!data.TryNode(r, out int nlat, out int nlon)) continue;
                                xml.WriteStartElement("nd");
                                xml.WriteAttributeString("lat", Degrees(nlat));
                                xml.WriteAttributeString("lon", Degrees(nlon));
                                xml.WriteEndElement();
                            }
                        }

                        xml.WriteEndElement();
                    }
                }

                if (!skel && !ids) WriteTags(rel.Tags, xml);
                xml.WriteEndElement();
                xml.WriteWhitespace("\n");
            }
        }

        static void WriteNd(long r, bool geom, OsmExtract data, XmlWriter xml)
        {
            xml.WriteStartElement("nd");
            xml.WriteAttributeString("ref", r.ToString(CultureInfo.InvariantCulture));
            if (geom && data.TryNode(r, out int lat, out int lon))
            {
                xml.WriteAttributeString("lat", Degrees(lat));
                xml.WriteAttributeString("lon", Degrees(lon));
            }

            xml.WriteEndElement();
        }

        static void WriteTags(KeyValuePair<string, string>[] tags, XmlWriter xml)
        {
            if (tags == null) return;
            foreach (KeyValuePair<string, string> t in tags)
            {
                xml.WriteStartElement("tag");
                xml.WriteAttributeString("k", Clean(t.Key));
                xml.WriteAttributeString("v", Clean(t.Value));
                xml.WriteEndElement();
            }
        }

        /// <summary>1e-7 degrees as Overpass writes them: seven decimals, invariant.</summary>
        public static string Degrees(int e7)
        {
            long v = e7;
            var sb = new StringBuilder(12);
            if (v < 0)
            {
                sb.Append('-');
                v = -v;
            }

            sb.Append((v / 10_000_000).ToString(CultureInfo.InvariantCulture)).Append('.');
            sb.Append((v % 10_000_000).ToString("D7", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>Text without the characters XML 1.0 cannot hold (a tag in OSM may have them).</summary>
        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? string.Empty;
            StringBuilder sb = null;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = c == '\t' || c == '\n' || c == '\r' || (c >= 0x20 && c <= 0xD7FF) || (c >= 0xE000 && c <= 0xFFFD);
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    sb?.Append(c).Append(s[i + 1]);
                    i++;
                    continue;
                }

                if (ok)
                {
                    sb?.Append(c);
                    continue;
                }

                if (sb == null) sb = new StringBuilder(s, 0, i, s.Length);
            }

            return sb?.ToString() ?? s;
        }
    }
}
