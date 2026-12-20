using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Reads OpenStreetMap public transport route relations (issue #186) into
    /// real lines: each <c>type=route</c> relation of a mode the game knows
    /// (<see cref="RealLines.ModeOfOsm"/>) with its stops in order, the
    /// members with a stop role (<c>stop</c>, <c>stop_entry_only</c>...), else
    /// its platforms (points, or the middle of those drawn as lines and areas, #1320), else (old-style routes) the member nodes tagged as stops;
    /// its number (<c>ref</c>), name, colour and <c>interval</c>, taken from
    /// its <c>route_master</c> when it has none of its own; a loop when it is
    /// a <c>roundtrip</c> or ends where it began. OSM draws a relation per
    /// direction: <see cref="RealLines.Plan"/> keeps one of each line, the one
    /// with the most stops, as they are read in that order. Reads Overpass
    /// "out body" (member nodes and platform ways listed after) and "out geom" (positions on the
    /// members). Free of Unity.
    /// </summary>
    public static class OsmTransitRoutes
    {
        public const string Attribution = "Lines and stops: (c) OpenStreetMap contributors, ODbL 1.0.";

        /// <summary>The routes of a map, kept in its folder beside map.json.</summary>
        public const string FileName = "transit.osm";

        /// <summary>
        /// The Overpass query for the route relations that run through a
        /// rectangle (west, south, east, north), their route masters and their
        /// member nodes (stops and platforms, with their tags).
        /// </summary>
        public static string OverpassQuery(double west, double south, double east, double north)
        {
            string box = string.Format(CultureInfo.InvariantCulture, "({0:0.#####},{1:0.#####},{2:0.#####},{3:0.#####})", south, west, north, east);
            return Terrain.Import.OverpassBudget.Header(Terrain.Import.OverpassBudget.RelationsSeconds, Terrain.Import.OverpassBudget.RelationsBytes) +
                   "relation[\"type\"=\"route\"][\"route\"~\"^(bus|trolleybus|coach|tram|light_rail|subway|train|ferry)$\"]" + box + "->.r;" +
                   ".r out body;rel(br.r)[\"type\"=\"route_master\"];out body;" +
                   // Platforms drawn as lines and areas, with their shape (#1320); the streets and tracks a route runs on are not asked for.
                   "(" + PlatformStatements("way") + PlatformStatements("rel") + ");out geom;node(r.r);out;";
        }

        static string PlatformStatements(string type) =>
            type + "(r.r:\"platform\");" + type + "(r.r:\"platform_entry_only\");" + type + "(r.r:\"platform_exit_only\");";

        /// <summary>Cache file name of the routes of a rectangle: 2 since they come with platforms drawn as lines and areas (#1320).</summary>
        public static string CacheFileName(double west, double south, double east, double north) =>
            string.Format(CultureInfo.InvariantCulture, "transit2_{0:0.0000}_{1:0.0000}_{2:0.0000}_{3:0.0000}.osm", west, south, east, north);

        /// <summary>The name that cache had before #1320, its platforms points only: used when the routes cannot be downloaded again.</summary>
        public static string OldCacheFileName(double west, double south, double east, double north) =>
            string.Format(CultureInfo.InvariantCulture, "transit_{0:0.0000}_{1:0.0000}_{2:0.0000}_{3:0.0000}.osm", west, south, east, north);

        public static List<RealLine> Load(string path)
        {
            using FileStream stream = File.OpenRead(path);
            return Read(stream);
        }

        sealed class Member
        {
            public string Type, Role;
            public long Ref;
            public double Lat = double.NaN, Lon = double.NaN;

            /// <summary>A way member's own line, when the route was read with geometry.</summary>
            public List<(double lat, double lon)> Line;
        }

        /// <summary>A platform drawn as a line or an area (#1320): a way, or a relation of ways.</summary>
        sealed class Shape
        {
            public readonly List<List<(double lat, double lon)>> Lines = new List<List<(double lat, double lon)>>();

            /// <summary>The points of a way given by its nodes' ids only, looked up once the file is read.</summary>
            public List<long> Refs;

            /// <summary>Its middle, when that is all the file gives (Overpass <c>out center</c>).</summary>
            public (double lat, double lon)? Centre;
        }

        sealed class Relation
        {
            public long Id;
            public readonly Dictionary<string, string> Tags = new Dictionary<string, string>(StringComparer.Ordinal);
            public readonly List<Member> Members = new List<Member>();
            public (double lat, double lon)? Centre;
        }

        sealed class Node
        {
            public double Lat, Lon;
            public Dictionary<string, string> Tags;
        }

        public static List<RealLine> Read(Stream stream)
        {
            var relations = new List<Relation>();
            var nodes = new Dictionary<long, Node>();
            var ways = new Dictionary<long, Shape>();
            using (XmlReader xml = XmlReader.Create(stream, new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore }))
            {
                Relation relation = null;
                Node node = null;
                Shape way = null;
                Member open = null; // the member whose points follow
                while (xml.Read())
                {
                    if (xml.NodeType == XmlNodeType.Element)
                    {
                        switch (xml.Name)
                        {
                            case "node":
                                node = null;
                                if (TryLong(xml.GetAttribute("id"), out long nodeId) && TryLonLat(xml, out double lon, out double lat))
                                {
                                    nodes[nodeId] = node = new Node { Lat = lat, Lon = lon };
                                    if (xml.IsEmptyElement) node = null;
                                }

                                break;
                            case "way":
                                way = new Shape();
                                if (TryLong(xml.GetAttribute("id"), out long wayId)) ways[wayId] = way;
                                if (xml.IsEmptyElement) way = null;
                                break;
                            case "nd" when way != null || open != null:
                                if (TryLonLat(xml, out double pLon, out double pLat))
                                {
                                    if (way == null) (open.Line ??= new List<(double lat, double lon)>()).Add((pLat, pLon));
                                    else
                                    {
                                        if (way.Lines.Count == 0) way.Lines.Add(new List<(double lat, double lon)>());
                                        way.Lines[0].Add((pLat, pLon));
                                    }
                                }
                                else if (way != null && TryLong(xml.GetAttribute("ref"), out long pointId))
                                {
                                    (way.Refs ??= new List<long>()).Add(pointId);
                                }

                                break;
                            case "center" when way != null || relation != null:
                                if (!TryLonLat(xml, out double cLon, out double cLat)) break;
                                if (way != null) way.Centre = (cLat, cLon);
                                else relation.Centre = (cLat, cLon);
                                break;
                            case "relation":
                                relation = new Relation();
                                TryLong(xml.GetAttribute("id"), out relation.Id);
                                relations.Add(relation);
                                if (xml.IsEmptyElement) relation = null;
                                break;
                            case "member" when relation != null:
                                var member = new Member { Type = xml.GetAttribute("type"), Role = xml.GetAttribute("role") ?? string.Empty };
                                TryLong(xml.GetAttribute("ref"), out member.Ref);
                                if (TryLonLat(xml, out double mLon, out double mLat))
                                {
                                    member.Lat = mLat;
                                    member.Lon = mLon;
                                }

                                relation.Members.Add(member);
                                open = xml.IsEmptyElement ? null : member;
                                break;
                            case "tag":
                                string k = xml.GetAttribute("k");
                                if (k == null) break;
                                if (relation != null) relation.Tags[k] = xml.GetAttribute("v") ?? string.Empty;
                                else if (node != null) (node.Tags ??= new Dictionary<string, string>(StringComparer.Ordinal))[k] = xml.GetAttribute("v") ?? string.Empty;
                                break;
                        }
                    }
                    else if (xml.NodeType == XmlNodeType.EndElement)
                    {
                        if (xml.Name == "relation") relation = null;
                        else if (xml.Name == "member") open = null;
                        else if (xml.Name == "way") way = null;
                        else if (xml.Name == "node") node = null;
                    }
                }
            }

            // Ways whose points are nodes of the file.
            foreach (Shape way in ways.Values)
            {
                if (way.Refs == null || way.Lines.Count > 0) continue;
                var line = new List<(double lat, double lon)>();
                foreach (long id in way.Refs)
                {
                    if (nodes.TryGetValue(id, out Node n)) line.Add((n.Lat, n.Lon));
                }

                if (line.Count > 0) way.Lines.Add(line);
            }

            var areas = new Dictionary<long, Relation>();
            foreach (Relation r in relations) areas[r.Id] = r;

            // Route masters: what their routes leave out.
            var masters = new Dictionary<long, Relation>();
            foreach (Relation r in relations)
            {
                if (Tag(r.Tags, "type") != "route_master") continue;
                foreach (Member m in r.Members)
                {
                    if (m.Type == "relation" && !masters.ContainsKey(m.Ref)) masters[m.Ref] = r;
                }
            }

            var lines = new List<(RealLine line, long id)>();
            var seen = new HashSet<long>();
            foreach (Relation r in relations)
            {
                if (Tag(r.Tags, "type") != "route" || !seen.Add(r.Id)) continue;
                masters.TryGetValue(r.Id, out Relation master);
                string Get(string key) => Tag(r.Tags, key) ?? (master != null ? Tag(master.Tags, key) : null);
                TransitMode? mode = RealLines.ModeOfOsm(Tag(r.Tags, "route"), Get);
                if (mode == null) continue;
                var line = new RealLine
                {
                    Source = "osm",
                    Id = r.Id.ToString(CultureInfo.InvariantCulture),
                    Label = Get("ref") ?? Get("name"),
                    Name = Get("name"),
                    Mode = mode.Value,
                    Colour = RealLines.ParseColour(Get("colour")),
                };
                int interval = RealLines.ParseInterval(Get("interval"));
                line.PeakMinutes = line.OffPeakMinutes = interval;
                AddStops(line, r, nodes, ways, areas);
                AddPlatforms(line, r, nodes, ways, areas);
                if (line.Stops.Count > 2 && line.Stops[0].Id == line.Stops[line.Stops.Count - 1].Id)
                {
                    line.Stops.RemoveAt(line.Stops.Count - 1);
                    line.Shape = LineShape.Loop;
                }
                else if (Get("roundtrip") == "yes")
                {
                    line.Shape = LineShape.Loop;
                }

                if (line.Stops.Count >= 2) lines.Add((line, r.Id));
            }

            // Each line's direction with the most stops first, so it is the one kept.
            lines.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.line.Label ?? string.Empty, b.line.Label ?? string.Empty);
                if (c == 0) c = a.line.Mode.CompareTo(b.line.Mode);
                if (c == 0) c = b.line.Stops.Count.CompareTo(a.line.Stops.Count);
                return c != 0 ? c : a.id.CompareTo(b.id);
            });
            var result = new List<RealLine>(lines.Count);
            foreach (var (line, _) in lines) result.Add(line);
            return result;
        }

        /// <summary>The shape of a platform drawn as a way or a relation of ways (#1320): the file's, else the member's own line; null when it has neither.</summary>
        static Shape ShapeOf(Member m, Dictionary<long, Shape> ways, Dictionary<long, Relation> areas)
        {
            if (m.Type == "way" && ways.TryGetValue(m.Ref, out Shape way) && (way.Lines.Count > 0 || way.Centre != null)) return way;
            var shape = new Shape();
            if (m.Line != null) shape.Lines.Add(m.Line);
            if (m.Type == "relation" && areas.TryGetValue(m.Ref, out Relation area))
            {
                shape.Centre = area.Centre;
                foreach (Member part in area.Members)
                {
                    if (part.Type != "way") continue;
                    if (part.Line != null) shape.Lines.Add(part.Line);
                    else if (ways.TryGetValue(part.Ref, out Shape outline)) shape.Lines.AddRange(outline.Lines);
                }
            }

            return shape.Lines.Count > 0 || shape.Centre != null ? shape : null;
        }

        /// <summary>The middle of a platform's shape: of the box round it, as Overpass gives a centre.</summary>
        static (double lat, double lon) Middle(Shape shape)
        {
            if (shape.Lines.Count == 0) return shape.Centre.Value;
            double south = double.MaxValue, north = double.MinValue, west = double.MaxValue, east = double.MinValue;
            foreach (List<(double lat, double lon)> line in shape.Lines)
            {
                foreach (var (lat, lon) in line)
                {
                    south = Math.Min(south, lat);
                    north = Math.Max(north, lat);
                    west = Math.Min(west, lon);
                    east = Math.Max(east, lon);
                }
            }

            return ((south + north) * 0.5, (west + east) * 0.5);
        }

        /// <summary>The point of a platform's shape nearest a stop, and how far it is, metres: where the stop's passengers get on.</summary>
        static (double lat, double lon) NearestOn(Shape shape, RealStop stop, out double metres)
        {
            System.Numerics.Vector2 At((double lat, double lon) p) => Roads.Osm.OsmStreetNetwork.Project(stop.Latitude, stop.Longitude, p.lon, p.lat);
            (double lat, double lon) best = shape.Centre ?? default;
            metres = shape.Centre != null && shape.Lines.Count == 0 ? At(best).Length() : double.MaxValue;
            foreach (List<(double lat, double lon)> line in shape.Lines)
            {
                for (int i = 0; i < line.Count; i++)
                {
                    (double lat, double lon) a = line[Math.Max(0, i - 1)], b = line[i];
                    System.Numerics.Vector2 from = At(a), run = At(b) - from;
                    float length = run.LengthSquared();
                    float t = length < 1e-9f ? 0f : Math.Max(0f, Math.Min(1f, -System.Numerics.Vector2.Dot(from, run) / length));
                    double d = (from + run * t).Length();
                    if (d >= metres) continue;
                    metres = d;
                    best = (a.lat + (b.lat - a.lat) * t, a.lon + (b.lon - a.lon) * t);
                }
            }

            return best;
        }

        /// <summary>A platform's id among a line's stops: a node's plain, a way's and a relation's told apart from it.</summary>
        static string IdOf(Member m) => (m.Type == "way" ? "w" : m.Type == "relation" ? "r" : string.Empty) + m.Ref.ToString(CultureInfo.InvariantCulture);

        static void AddStops(RealLine line, Relation r, Dictionary<long, Node> nodes, Dictionary<long, Shape> ways, Dictionary<long, Relation> areas)
        {
            // Stop positions first, else platforms, else (old-style routes) member nodes tagged as stops.
            for (int pass = 0; pass < 3 && line.Stops.Count == 0; pass++)
            {
                foreach (Member m in r.Members)
                {
                    if (m.Type != "node")
                    {
                        // A platform drawn as a line or an area (#1320): its middle.
                        if (pass != 1 || !IsPlatformRole(m.Role) || !(ShapeOf(m, ways, areas) is Shape shape)) continue;
                        string shapeId = IdOf(m);
                        if (line.Stops.Count > 0 && line.Stops[line.Stops.Count - 1].Id == shapeId) continue;
                        var (middleLat, middleLon) = Middle(shape);
                        line.Stops.Add(new RealStop { Id = shapeId, Latitude = middleLat, Longitude = middleLon });
                        continue;
                    }

                    nodes.TryGetValue(m.Ref, out Node node);
                    bool take = pass switch
                    {
                        0 => IsStopRole(m.Role),
                        1 => IsPlatformRole(m.Role),
                        _ => node?.Tags != null && IsStopNode(node.Tags),
                    };
                    if (!take) continue;
                    double lat = node?.Lat ?? m.Lat, lon = node?.Lon ?? m.Lon;
                    if (double.IsNaN(lat) || double.IsNaN(lon)) continue;
                    string id = m.Ref.ToString(CultureInfo.InvariantCulture);
                    if (line.Stops.Count > 0 && line.Stops[line.Stops.Count - 1].Id == id) continue;
                    line.Stops.Add(new RealStop { Id = id, Name = node?.Tags != null ? Tag(node.Tags, "name") : null, Latitude = lat, Longitude = lon });
                }
            }
        }

        /// <summary>
        /// Gives each stop read from a stop position the platform passengers wait on (#1288): the relation's nearest
        /// platform member within <see cref="RealStopSides.PlatformReach"/>. A relation is one direction of the line,
        /// so its platforms are that direction's. One drawn as a line or an area (#1320) counts where it is nearest the stop.
        /// </summary>
        static void AddPlatforms(RealLine line, Relation r, Dictionary<long, Node> nodes, Dictionary<long, Shape> ways, Dictionary<long, Relation> areas)
        {
            var platforms = new List<(double lat, double lon)>();
            var shapes = new List<Shape>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (Member m in r.Members)
            {
                if (!IsPlatformRole(m.Role)) continue;
                ids.Add(IdOf(m));
                if (m.Type != "node")
                {
                    if (ShapeOf(m, ways, areas) is Shape shape) shapes.Add(shape);
                    continue;
                }

                nodes.TryGetValue(m.Ref, out Node node);
                double lat = node?.Lat ?? m.Lat, lon = node?.Lon ?? m.Lon;
                if (!double.IsNaN(lat) && !double.IsNaN(lon)) platforms.Add((lat, lon));
            }

            foreach (RealStop stop in line.Stops)
            {
                if (ids.Contains(stop.Id)) continue; // the platform itself
                double best = RealStopSides.PlatformReach;
                foreach (Shape shape in shapes)
                {
                    var (lat, lon) = NearestOn(shape, stop, out double metres);
                    if (metres > best) continue;
                    best = metres;
                    stop.HasPlatform = true;
                    stop.PlatformLatitude = lat;
                    stop.PlatformLongitude = lon;
                }

                foreach (var (lat, lon) in platforms)
                {
                    System.Numerics.Vector2 off = Roads.Osm.OsmStreetNetwork.Project(stop.Latitude, stop.Longitude, lon, lat);
                    double metres = off.Length();
                    if (metres > best) continue;
                    best = metres;
                    stop.HasPlatform = true;
                    stop.PlatformLatitude = lat;
                    stop.PlatformLongitude = lon;
                }
            }
        }

        static bool IsPlatformRole(string role) => role.StartsWith("platform", StringComparison.Ordinal);

        static bool IsStopRole(string role) =>
            role.StartsWith("stop", StringComparison.Ordinal) || role.EndsWith("_stop", StringComparison.Ordinal);

        static bool IsStopNode(Dictionary<string, string> tags) =>
            Tag(tags, "public_transport") is "stop_position" or "platform" ||
            Tag(tags, "highway") == "bus_stop" ||
            Tag(tags, "railway") is "station" or "halt" or "tram_stop" or "stop";

        static string Tag(Dictionary<string, string> tags, string key) =>
            tags.TryGetValue(key, out string v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

        static bool TryLong(string text, out long value) =>
            long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

        static bool TryLonLat(XmlReader xml, out double lon, out double lat)
        {
            lat = lon = 0;
            return double.TryParse(xml.GetAttribute("lat"), NumberStyles.Float, CultureInfo.InvariantCulture, out lat) &&
                   double.TryParse(xml.GetAttribute("lon"), NumberStyles.Float, CultureInfo.InvariantCulture, out lon);
        }
    }
}
