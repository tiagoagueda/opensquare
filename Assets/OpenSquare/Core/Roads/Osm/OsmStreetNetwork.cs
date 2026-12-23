using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Xml;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>One curve of an imported street between two nodes the game will make, in map metres (X east, Z north as Y).</summary>
    public sealed class OsmStreetPiece
    {
        /// <summary>OSM way it comes from; the street between two junctions it belongs to; its place along it.</summary>
        public long WayId;
        public int Edge;
        public int Index;

        public OsmStreetProfile Profile;

        /// <summary>A cubic Bézier: A and D on the street, B and C its handles.</summary>
        public Vector2 A, B, C, D;

        /// <summary>The OSM line it follows (A first, D last): straight pieces to fall back on when the curve is refused.</summary>
        public Vector2[] Points;

        /// <summary>
        /// Height level of its ends: 0 on the ground, above 0 lifted over the
        /// streets it crosses (bridges), below 0 sunk under them (tunnels).
        /// </summary>
        public int StartLevel, EndLevel;

        /// <summary>
        /// Its street is a bridge (built as a viaduct) or a tunnel (dug): one
        /// constant slope between its ends rather than following the ground.
        /// </summary>
        public bool Bridge, Tunnel;

        /// <summary>Its street crosses streets on another level, so its points are lifted over them or sunk under them.</summary>
        public bool Lifted;

        /// <summary>
        /// A bridge is never laid on the ground when the road editor refuses it as a structure (issues #1104, #1110):
        /// on the ground it would grade away the valley under it, or run through what it spans. It is tried straight
        /// between its ends as a structure, else refused with the editor's reason. Until #1110 a bridge OSM tags no
        /// higher (no <c>layer</c>, not a viaduct) fell back to the ground.
        /// </summary>
        public bool StaysAStructure => Profile != null && Bridge;

        /// <summary>
        /// Where its street's ends are and how far along it this piece runs, so
        /// a bridge or tunnel split into pieces keeps one even grade end to end.
        /// </summary>
        public Vector2 EdgeStart, EdgeEnd;
        public int EdgeStartLevel, EdgeEndLevel;
        public float EdgeLength, StartAlong, EndAlong;

        /// <summary>How much deeper than its level a tunnel's two ends are sunk, so all of it lies in the tunnel (<see cref="ImportSinks"/>, #1205), metres.</summary>
        public float SinkStart, SinkEnd;

        public float ChordLength => Vector2.Distance(A, D);

        /// <summary>
        /// What OSM says at its start and end (issue #566): signals at that
        /// junction, a crossing over this street there. Only a street's first
        /// piece has a start control and its last an end control.
        /// </summary>
        public OsmStreetControl StartControl, EndControl;

        /// <summary>
        /// A railway's short piece at a switch (issue #1116): no longer than <see cref="ImportCurves.TurnoutLength"/>
        /// and ending at a switch (three or more tracks, or OSM's <c>railway=switch</c>), or all of a street that
        /// short between two junctions one of which is a switch. Judged by its mean radius, not by the kink its
        /// few OSM points make.
        /// </summary>
        public bool Turnout;

        /// <summary>
        /// On a piece on piers, the streets of the import built after it that pass under it (issue #1246,
        /// <c>OsmStreetNetwork.Under.cs</c>): its bridge keeps its piers off them. Null for none.
        /// </summary>
        public OsmStreetUnder[] Under;

        /// <summary>
        /// The streets of another OSM level its line crosses and OSM does not join to it (issues #1205, #1206,
        /// <c>OsmStreetNetwork.Passes.cs</c>): the road editor never joins them there, whatever their heights. Null for none.
        /// </summary>
        public OsmStreetPass[] Passes;

        /// <summary>
        /// On a piece with <see cref="Passes"/>, the roads OSM joins it to at its two ends (issue #1238,
        /// <c>OsmStreetNetwork.Passes.cs</c>): the road editor joins them there, however near a street it passes over or
        /// under they run. Null for none.
        /// </summary>
        public OsmStreetJoin[] Joins;

        /// <summary>
        /// On a motorway or trunk road, its slip roads and a road's bridges: the heights planned for it with the whole import
        /// at once (#1207, <see cref="ImportHeightPlan.PlanWhole"/>), whichever batch it comes in. A piece on the ground has one
        /// for each point of its <see cref="ImportHeightPlan.Bed"/>; one on a structure its street's start and end. Null where
        /// nothing was planned ahead: the batch plans it.
        /// </summary>
        public float[] Heights;

        /// <summary>A landmark's deck is this piece: it is not built (<see cref="OsmDeckJoins"/>).</summary>
        public bool OnDeck;

        /// <summary>The piece's start, its end, is not to be joined to a landmark's deck near it: OSM has no join there (<see cref="OsmDeckJoins"/>).</summary>
        public bool StartOffDecks, EndOffDecks;

        /// <summary>A copy that what the import does to this piece later (<see cref="OsmDeckJoins"/>) leaves as OSM has it.</summary>
        public OsmStreetPiece Copy() => (OsmStreetPiece)MemberwiseClone();

        /// <summary>
        /// On an ordinary street's piece on the ground, the line the street takes on past its start and past its end
        /// (issue #1319, <c>OsmStreetNetwork.Onward.cs</c>), from the end itself outwards; null where it runs on no further.
        /// </summary>
        public Vector2[] Before, After;
    }

    /// <summary>
    /// Streets from OpenStreetMap, ready to build: ways split where they meet
    /// (OSM's shared nodes are the junctions), clipped to the map, junctions
    /// closer than a road segment can be merged (as osm2streets collapses short
    /// roads), lines simplified and fitted with smooth curves, and bridges and
    /// tunnels that cross other streets lifted over or sunk under them. Each
    /// street keeps its lanes from <see cref="OsmStreetTags"/>. Free of Unity,
    /// so it is tested in plain .NET; <c>ImportStreetsCommand</c> builds it.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        public const string Attribution = "Streets: (c) OpenStreetMap contributors, ODbL 1.0.";

        /// <summary>The streets of a map, kept in its folder beside map.json.</summary>
        public const string FileName = "streets.osm";

        /// <summary>Same as <c>GeoElevationSource.MetresPerDegree</c>: the projection water and land use use.</summary>
        public const double MetresPerDegree = 111_320.0;

        /// <summary>Shortest piece built: a little over the game's least segment (<c>RoadSpec.MinSegmentLength</c>, 8 m).</summary>
        public const float MinPiece = 9f;

        /// <summary>How far a simplified line or a fitted curve may stray from the OSM line, metres.</summary>
        public const float Tolerance = 1f;

        /// <summary>Longest single curve, metres.</summary>
        public const float MaxPiece = 400f;

        public readonly List<OsmStreetPiece> Pieces = new List<OsmStreetPiece>();

        /// <summary>Ways read as streets, and ways left out (not streets, or outside the map).</summary>
        public int Ways;
        public int SkippedWays;

        /// <summary>OSM's railway switches (<c>railway=switch</c> nodes), read with the ways (issue #1116).</summary>
        readonly HashSet<long> m_Switches = new HashSet<long>();

        /// <summary>Junctions merged because they were closer than <see cref="MinPiece"/>.</summary>
        public int MergedJunctions;

        /// <summary>
        /// How long each step of reading took, milliseconds, in order (issue #1100): the city
        /// import's benchmark prints them, so a step that grows faster than the map shows.
        /// </summary>
        public readonly List<KeyValuePair<string, double>> Timings = new List<KeyValuePair<string, double>>();

        System.Diagnostics.Stopwatch m_Clock;

        /// <summary>Ends the step going on (named <paramref name="step"/>) in <see cref="Timings"/> and starts the next.</summary>
        void Lap(string step)
        {
            if (m_Clock == null)
            {
                m_Clock = System.Diagnostics.Stopwatch.StartNew();
                return;
            }

            Timings.Add(new KeyValuePair<string, double>(step, m_Clock.Elapsed.TotalMilliseconds));
            m_Clock.Restart();
        }

        /// <summary>
        /// How many pieces from <paramref name="start"/> to build in one go when a
        /// big import is spread over several ticks (issue #151): about
        /// <paramref name="maxPieces"/>, but never splitting a street between
        /// two junctions (its pieces share one grade from end to end), so a
        /// batch can run over for a long street. 0 when nothing is left.
        /// </summary>
        public static int NextBatch(IReadOnlyList<OsmStreetPiece> pieces, int start, int maxPieces)
        {
            if (pieces == null || start < 0 || start >= pieces.Count) return 0;
            int end = Math.Min(pieces.Count, start + Math.Max(1, maxPieces));
            while (end < pieces.Count && pieces[end].Edge == pieces[end - 1].Edge) end++;
            return end - start;
        }

        /// <summary>
        /// As <see cref="NextBatch(IReadOnlyList{OsmStreetPiece}, int, int)"/>, cut short once the batch holds
        /// <paramref name="maxBedMetres"/> of motorway and trunk road on the ground (#1238, <see cref="BedMetres"/>), whose beds it
        /// grades before it builds: their work, not the count of pieces, is what a batch's time mostly hangs on. Always at least
        /// one street between two junctions.
        /// </summary>
        public static int NextBatch(IReadOnlyList<OsmStreetPiece> pieces, int start, int maxPieces, double maxBedMetres)
        {
            int count = NextBatch(pieces, start, maxPieces);
            if (count == 0 || double.IsNaN(maxBedMetres) || double.IsInfinity(maxBedMetres)) return count;
            double metres = 0;
            int i = start;
            while (i < start + count)
            {
                // A street at a time: cut where one ends and the next begins, before the one that would run over.
                int end = i + 1;
                double street = BedMetres(pieces[i]);
                while (end < start + count && pieces[end].Edge == pieces[i].Edge) street += BedMetres(pieces[end++]);
                if (i > start && metres + street > maxBedMetres) return i - start;
                metres += street;
                i = end;
            }

            return count;
        }

        /// <summary>The metres of a piece whose bed a batch grades before it builds it (#1254): a motorway's or trunk road's on the ground; else 0.</summary>
        public static double BedMetres(OsmStreetPiece piece)
        {
            if (!ImportHeightPlan.GroundRoad(piece)) return 0;
            if (piece.Points == null || piece.Points.Length < 2) return piece.ChordLength;
            double metres = 0;
            for (int k = 1; k < piece.Points.Length; k++) metres += Vector2.Distance(piece.Points[k - 1], piece.Points[k]);
            return metres;
        }

        /// <summary>
        /// The order the import builds <paramref name="pieces"/> in (issue #1211): the order they come in, except
        /// a street on the ground that comes down from a lifted or sunk street at its far end
        /// (<see cref="BuiltFromItsEnd"/>), whose pieces are built from that end back. Each piece of such a ramp
        /// then finds its far end still free and may stand it off the ground as far as its grade needs (#1112,
        /// <c>ImportStreetsCommand.BuildSteep</c>); built from the near end, the piece beside the structure found
        /// both its ends built, one on the ground and one in the air, and was refused as too steep, leaving two
        /// dead ends where OSM joins its street. Indexes into <paramref name="pieces"/>; a street's pieces stay together.
        /// </summary>
        public static int[] BuildOrder(IReadOnlyList<OsmStreetPiece> pieces)
        {
            var order = new int[pieces?.Count ?? 0];
            int start = 0;
            while (start < order.Length)
            {
                int end = start + 1;
                while (end < order.Length && pieces[end].Edge == pieces[start].Edge) end++;
                bool back = BuiltFromItsEnd(pieces[start]);
                for (int i = start; i < end; i++) order[i] = back ? end - 1 - (i - start) : i;
                start = end;
            }

            return order;
        }

        /// <summary>
        /// Whether a piece's street is built from its end back (<see cref="BuildOrder"/>): a road on the ground
        /// (not a bridge, tunnel or lifted street, not a railway) that starts on the ground and ends at a level
        /// above or below it, where it meets a lifted or sunk street.
        /// </summary>
        public static bool BuiltFromItsEnd(OsmStreetPiece piece) =>
            piece?.Profile != null && piece.Profile.Rail == null && !piece.Bridge && !piece.Tunnel && !piece.Lifted &&
            piece.EdgeStartLevel == 0 && piece.EdgeEndLevel != 0;

        /// <summary>
        /// The Overpass query for every way this reads, inside a rectangle (west, south, east, north).
        /// Paths and cycleways are included, so one download serves every <see cref="OsmStreetOptions"/>.
        /// </summary>
        public static string OverpassQuery(double west, double south, double east, double north)
        {
            return Terrain.Import.OverpassBudget.Header(Terrain.Import.OverpassBudget.SquareSeconds, Terrain.Import.OverpassBudget.SquareBytes) +
                   "(" + StreetStatements(Box(west, south, east, north)) + ");out geom;";
        }

        /// <summary>
        /// One query for a square's streets and its railways (issue #1082):
        /// half the requests of asking for them apart. Cached as
        /// <see cref="StreetsAndRailsFileName"/>; <see cref="Merge"/> reads it
        /// as it reads the two files of older caches.
        /// </summary>
        public static string StreetsAndRailsQuery(double west, double south, double east, double north, Terrain.Import.RealMapHighways highways = null)
        {
            string box = Box(west, south, east, north);
            return Terrain.Import.OverpassBudget.Header(Terrain.Import.OverpassBudget.SquareSeconds, Terrain.Import.OverpassBudget.SquareBytes) +
                   "(" + StreetStatements(box, highways) + (highways != null && !highways.Rails ? string.Empty : RailStatements(box)) + ");out geom;";
        }

        /// <summary>Cache file of a square's streets and railways downloaded together (issue #1082), on the same grid as <see cref="TileFileName"/>.</summary>
        public static string StreetsAndRailsFileName(double west, double south) =>
            string.Format(CultureInfo.InvariantCulture, "streetsrail1_{0:0.000}_{1:0.000}_{2:0.###}.osm", west, south, TileDegrees);

        /// <summary>
        /// Cache file of a square asked for with only some road classes (<c>-osrealmaphighways</c>, issue #1239): a
        /// file of its own, so a square cached with every class is never replaced by a partial one. Without a filter, <see cref="StreetsAndRailsFileName(double, double)"/>.
        /// <c>hw2</c> since the links of the classes left out are asked for too (#1238): a square cached before has none.
        /// </summary>
        public static string StreetsAndRailsFileName(double west, double south, Terrain.Import.RealMapHighways highways) =>
            highways == null
                ? StreetsAndRailsFileName(west, south)
                : string.Format(CultureInfo.InvariantCulture, "streetsrail1_{0:0.000}_{1:0.000}_{2:0.###}_hw2-{3}.osm", west, south, TileDegrees, highways.FileKey);

        /// <summary>
        /// One query for a square's toll booths and gantries (#1369): the nodes alone, with their tags. The streets'
        /// query gives its ways' geometry but no node tags but the signals' and crossings', and squares cached before
        /// tolls were imported keep serving, so the tolls come in a small answer of their own, cached as
        /// <see cref="TollsFileName"/> and merged with the streets (<see cref="Merge"/>). Every class's: a filter of
        /// road classes keeps the ways out, and a toll on a way left out is never applied.
        /// </summary>
        public static string TollsQuery(double west, double south, double east, double north)
        {
            string box = Box(west, south, east, north);
            return Terrain.Import.OverpassBudget.Header(Terrain.Import.OverpassBudget.SquareSeconds, Terrain.Import.OverpassBudget.SquareBytes) +
                   "(node[\"barrier\"=\"toll_booth\"]" + box + ";node[\"highway\"=\"toll_gantry\"]" + box + ";);out body;";
        }

        /// <summary>Cache file of a square's toll nodes (#1369), on the same grid as <see cref="StreetsAndRailsFileName(double, double)"/>.</summary>
        public static string TollsFileName(double west, double south) =>
            string.Format(CultureInfo.InvariantCulture, "tolls1_{0:0.000}_{1:0.000}_{2:0.###}.osm", west, south, TileDegrees);

        /// <summary>An Overpass bounding box (south, west, north, east).</summary>
        static string Box(double west, double south, double east, double north) =>
            string.Format(CultureInfo.InvariantCulture, "({0:0.#####},{1:0.#####},{2:0.#####},{3:0.#####})", south, west, north, east);

        static string StreetStatements(string box, Terrain.Import.RealMapHighways highways = null) =>
            "way[\"highway\"~\"^(" + (highways != null ? highways.QueryPattern :
            "motorway|trunk|primary|secondary|tertiary|unclassified|residential|living_street|service|road|track|busway|" +
            "pedestrian|footway|path|cycleway|bridleway|motorway_link|trunk_link|primary_link|secondary_link|tertiary_link") + ")$\"]" + box + ";" +
            // With a filter, the links of the classes left out too: one that joins two kept roads is kept (#1238, RealMapHighways.Joins).
            (highways?.JoiningLinksPattern != null ? "way[\"highway\"~\"^(" + highways.JoiningLinksPattern + ")$\"]" + box + ";" : string.Empty) +
            // Signals and crossings, and tram ways the streets carry (issue #566).
            "node[\"highway\"~\"^(traffic_signals|crossing)$\"]" + box + ";" +
            (highways != null && !highways.Rails ? string.Empty : "way[\"railway\"=\"tram\"]" + box + ";"); // no railways without rail in the list (#1239)

        /// <summary>Side of the squares streets are downloaded in, degrees (about 5.5 km north to south): a city at once is too much for Overpass.</summary>
        public const double TileDegrees = 0.05;

        /// <summary>The squares (west, south, east, north), on a fixed grid so caches are shared between maps, that cover a rectangle.</summary>
        public static List<(double west, double south, double east, double north)> Tiles(double west, double south, double east, double north)
        {
            var tiles = new List<(double, double, double, double)>();
            int x0 = (int)Math.Floor(west / TileDegrees), x1 = (int)Math.Floor(east / TileDegrees);
            int y0 = (int)Math.Floor(south / TileDegrees), y1 = (int)Math.Floor(north / TileDegrees);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    tiles.Add((x * TileDegrees, y * TileDegrees, (x + 1) * TileDegrees, (y + 1) * TileDegrees));
                }
            }

            return tiles;
        }

        /// <summary>Cache file of the square whose south-west corner is given.</summary>
        public static string TileFileName(double west, double south) =>
            string.Format(CultureInfo.InvariantCulture, "streets_{0:0.000}_{1:0.000}_{2:0.###}.osm", west, south, TileDegrees);

        /// <summary>
        /// Writes the ways (and any nodes) of several OSM files into one, each
        /// once: a way that runs across squares is in each of their downloads.
        /// Returns how many ways it wrote.
        /// </summary>
        public static int Merge(IEnumerable<string> inputs, string output, Terrain.Import.RealMapHighways highways = null)
        {
            HashSet<string> joining = highways != null ? JoiningLinks(inputs, highways) : null;
            var ways = new HashSet<string>();
            var nodes = new HashSet<string>();
            string partial = output + ".part";
            using (XmlWriter writer = XmlWriter.Create(partial, new XmlWriterSettings { Indent = false }))
            {
                writer.WriteStartElement("osm");
                writer.WriteAttributeString("version", "0.6");
                writer.WriteAttributeString("generator", "OpenSquare");
                writer.WriteStartElement("note");
                writer.WriteString(Attribution);
                writer.WriteEndElement();
                foreach (string input in inputs)
                {
                    using XmlReader reader = XmlReader.Create(input, new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore });
                    reader.MoveToContent();
                    reader.Read();
                    while (!reader.EOF)
                    {
                        if (reader.NodeType == XmlNodeType.Element && (reader.Name == "way" || reader.Name == "node"))
                        {
                            string id = reader.GetAttribute("id") ?? string.Empty;
                            bool isWay = reader.Name == "way";
                            if (!(isWay ? ways : nodes).Add(id)) reader.Skip();
                            else if (isWay && highways != null)
                            {
                                // Only the classes asked for (#1239): squares cached before hold every class. A way with no highway tag (a railway, a tram way) stays only when the list names rail.
                                var doc = new XmlDocument();
                                using (XmlReader subtree = reader.ReadSubtree()) doc.Load(subtree);
                                reader.Read(); // past the way's end
                                string highway = null;
                                foreach (XmlNode child in doc.DocumentElement.ChildNodes)
                                {
                                    if (child is XmlElement tag && tag.Name == "tag" && tag.GetAttribute("k") == "highway") highway = tag.GetAttribute("v");
                                }

                                if (highway == null ? highways.Rails : highways.Keeps(highway) || joining.Contains(id)) doc.DocumentElement.WriteTo(writer);
                                else ways.Remove(id);
                            }
                            else writer.WriteNode(reader, true);
                        }
                        else if (reader.NodeType == XmlNodeType.Element)
                        {
                            reader.Skip();
                        }
                        else
                        {
                            reader.Read();
                        }
                    }
                }

                writer.WriteEndElement();
            }

            if (File.Exists(output)) File.Delete(output);
            File.Move(partial, output);
            return ways.Count;
        }

        /// <summary>
        /// The ids of the links of classes left out by <paramref name="highways"/> that join two kept roads in these files
        /// (<see cref="Terrain.Import.RealMapHighways.Joins"/>, #1238): a first reading, before <see cref="Merge"/> writes.
        /// </summary>
        static HashSet<string> JoiningLinks(IEnumerable<string> inputs, Terrain.Import.RealMapHighways highways)
        {
            var kept = new HashSet<long>();
            var links = new Dictionary<long, List<long>>();
            var places = new Dictionary<long, (double lat, double lon)>();
            foreach (string input in inputs)
            {
                using XmlReader reader = XmlReader.Create(input, new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore });
                List<long> nodes = null;
                long way = 0;
                string highway = null;
                while (reader.Read())
                {
                    if (reader.NodeType == XmlNodeType.Element)
                    {
                        switch (reader.Name)
                        {
                            case "node":
                            case "nd":
                                bool nd = reader.Name == "nd";
                                if (TryLong(reader.GetAttribute(nd ? "ref" : "id"), out long id))
                                {
                                    if (nd && nodes != null) nodes.Add(id);
                                    if (TryLonLat(reader, out double lon, out double lat)) places[id] = (lat, lon);
                                }

                                break;
                            case "way":
                                highway = null;
                                nodes = reader.IsEmptyElement ? null : new List<long>();
                                TryLong(reader.GetAttribute("id"), out way);
                                break;
                            case "tag" when nodes != null && reader.GetAttribute("k") == "highway":
                                highway = reader.GetAttribute("v");
                                break;
                        }
                    }
                    else if (reader.NodeType == XmlNodeType.EndElement && reader.Name == "way" && nodes != null)
                    {
                        if (highways.Keeps(highway)) kept.UnionWith(nodes);
                        else if (highways.MayJoin(highway) && nodes.Count >= 2) links[way] = nodes;
                        nodes = null;
                    }
                }
            }

            var joining = new HashSet<string>();
            foreach (KeyValuePair<long, List<long>> link in links)
            {
                double length = 0;
                bool known = true;
                for (int i = 1; i < link.Value.Count && known; i++)
                {
                    known = places.TryGetValue(link.Value[i - 1], out (double lat, double lon) a);
                    known &= places.TryGetValue(link.Value[i], out (double lat, double lon) b);
                    if (known) length += Vector2.Distance(Project(a.lat, a.lon, a.lon, a.lat), Project(a.lat, a.lon, b.lon, b.lat));
                }

                if (known && Terrain.Import.RealMapHighways.Joins(link.Value[0], link.Value[link.Value.Count - 1], length, kept))
                {
                    joining.Add(link.Key.ToString(CultureInfo.InvariantCulture));
                }
            }

            return joining;
        }

        /// <summary>Map coordinates of a longitude and latitude, as water and land use are projected.</summary>
        public static Vector2 Project(double centreLatitude, double centreLongitude, double longitude, double latitude)
        {
            double z = (latitude - centreLatitude) * MetresPerDegree;
            double x = (longitude - centreLongitude) * MetresPerDegree * Math.Cos(latitude * Math.PI / 180.0);
            return new Vector2((float)x, (float)z);
        }

        // ---------------------------------------------------------------- reading

        sealed class Way
        {
            public long Id;

            /// <summary>Which part of its OSM way it is, in order, when the way was cut where a carriageway beside it ends (issue #1115).</summary>
            public int Part;

            public OsmStreetProfile Profile;
            public readonly List<long> Nodes = new List<long>();
        }

        /// <summary>
        /// Reads an OSM XML file (Overpass "out geom", or a plain extract with
        /// its nodes) for a map centred on a latitude and longitude, keeping
        /// what lies inside the rectangle min..max (map metres, X and Z).
        /// </summary>
        public static OsmStreetNetwork Load(string path, double centreLatitude, double centreLongitude, Vector2 min, Vector2 max,
            bool leftHandTraffic, OsmStreetOptions options = null)
        {
            using FileStream stream = File.OpenRead(path);
            return Read(stream, centreLatitude, centreLongitude, min, max, leftHandTraffic, options);
        }

        public static OsmStreetNetwork Read(Stream stream, double centreLatitude, double centreLongitude, Vector2 min, Vector2 max,
            bool leftHandTraffic, OsmStreetOptions options = null)
        {
            var network = new OsmStreetNetwork { m_RailRules = options?.RailRules };
            network.Lap(null);
            var ways = new List<Way>();
            var positions = new Dictionary<long, Vector2>();
            using XmlReader xml = XmlReader.Create(stream, new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore });
            var tags = new Dictionary<string, string>();
            var nodeTags = new Dictionary<string, string>();
            var controls = new Dictionary<long, OsmStreetControl>();
            var trams = new List<List<long>>();
            // -osrealmaphighways without rail in the list (#1239): no railway, tram way, switch or station is read.
            Terrain.Import.RealMapHighways filter = (options ?? OsmStreetOptions.Default).Highways;
            bool railsIn = filter?.Rails ?? true;
            // Links of the classes the filter leaves out, read whole and kept where they join two kept roads (#1238).
            var joining = new HashSet<Way>();
            OsmStreetOptions everyClass = null;
            long tagged = 0; // the node whose tags are being read
            Way current = null;
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element)
                {
                    switch (xml.Name)
                    {
                        case "node":
                            if (TryLong(xml.GetAttribute("id"), out long nodeId) && TryLonLat(xml, out double lon, out double lat))
                            {
                                positions[nodeId] = Project(centreLatitude, centreLongitude, lon, lat);
                                if (!xml.IsEmptyElement)
                                {
                                    tagged = nodeId;
                                    nodeTags.Clear();
                                }
                            }

                            break;
                        case "way":
                            tags.Clear();
                            current = new Way();
                            TryLong(xml.GetAttribute("id"), out current.Id);
                            if (xml.IsEmptyElement) current = null;
                            break;
                        case "nd" when current != null:
                            if (TryLong(xml.GetAttribute("ref"), out long nd))
                            {
                                current.Nodes.Add(nd);
                                if (TryLonLat(xml, out double ndLon, out double ndLat))
                                {
                                    positions[nd] = Project(centreLatitude, centreLongitude, ndLon, ndLat);
                                }
                            }

                            break;
                        case "tag" when current != null:
                            string k = xml.GetAttribute("k");
                            if (k != null) tags[k] = xml.GetAttribute("v");
                            break;
                        case "tag" when tagged != 0:
                            string nk = xml.GetAttribute("k");
                            if (nk != null && nodeTags.Count < 64) nodeTags[nk] = xml.GetAttribute("v");
                            break;
                    }
                }
                else if (xml.NodeType == XmlNodeType.EndElement && xml.Name == "node" && tagged != 0)
                {
                    OsmStreetControl control = ControlOf(nodeTags);
                    if (control != OsmStreetControl.None) controls[tagged] = control;
                    if (railsIn) network.NoteRailNode(tagged, nodeTags);   // switches, stations (#1116, #1147; OsmStreetNetwork.Rail.cs)
                    tagged = 0;
                }
                else if (xml.NodeType == XmlNodeType.EndElement && xml.Name == "way" && current != null)
                {
                    network.TagKnownGuidedLine(current, tags, positions, centreLatitude, centreLongitude); // #1282, OsmStreetNetwork.Rail.cs
                    current.Profile = OsmStreetTags.Read(tags, leftHandTraffic, options) ?? RailProfile(tags, options ?? OsmStreetOptions.Default);
                    if (current.Profile == null && filter != null && tags.TryGetValue("highway", out string highway) && filter.MayJoin(highway))
                    {
                        everyClass ??= (options ?? OsmStreetOptions.Default).WithEveryClass();
                        current.Profile = OsmStreetTags.Read(tags, leftHandTraffic, everyClass);
                        if (current.Profile != null) joining.Add(current);
                    }

                    if (current.Profile != null && current.Profile.Rail == null) current.Profile.LaneControl = LaneControlTags.Read(tags); // issue #926
                    if (current.Profile != null && current.Nodes.Count >= 2) ways.Add(current);
                    else
                    {
                        // A tram way is no street of its own: the street it runs along carries it (issue #566).
                        if (railsIn && tags.TryGetValue("railway", out string railway) && railway == "tram" && current.Nodes.Count >= 2)
                        {
                            var line = new List<long>(current.Nodes);
                            trams.Add(line);
                            if (OpenSquare.Core.Rail.CentralRail.IsGuidedWay(tags)) network.m_GuidedTramLines.Add(line); // #1261
                        }
                        network.SkippedWays++;
                    }

                    current = null;
                }
            }

            if (joining.Count > 0)
            {
                var kept = new HashSet<long>();
                foreach (Way w in ways)
                {
                    if (!joining.Contains(w) && w.Profile.Rail == null) kept.UnionWith(w.Nodes);
                }

                network.SkippedWays += ways.RemoveAll(w => joining.Contains(w) && !Joins(w, kept, positions));
            }

            network.Lap("parse");
            network.Build(ways, positions, min, max, null, controls, trams);
            return network;
        }

        /// <summary>Whether a link of a class the filter leaves out joins two kept roads (<see cref="Terrain.Import.RealMapHighways.Joins"/>).</summary>
        static bool Joins(Way link, HashSet<long> kept, Dictionary<long, Vector2> positions)
        {
            double length = 0;
            for (int i = 1; i < link.Nodes.Count; i++)
            {
                if (!positions.TryGetValue(link.Nodes[i - 1], out Vector2 a) || !positions.TryGetValue(link.Nodes[i], out Vector2 b)) return false;
                length += Vector2.Distance(a, b);
            }

            return Terrain.Import.RealMapHighways.Joins(link.Nodes[0], link.Nodes[link.Nodes.Count - 1], length, kept);
        }

        /// <summary>
        /// The junction (a node other ways use, or the way's end) nearest the
        /// way's node <paramref name="index"/> along it, within
        /// <see cref="ControlReach"/>; 0 for none. <paramref name="side"/> is +1
        /// when the node lies after the junction in the way's order, -1 before.
        /// </summary>
        static long NearestJunction(Way way, int index, Dictionary<long, int> uses, Dictionary<long, Vector2> positions, out int side)
        {
            side = 0;
            long best = 0;
            float bestAlong = ControlReach;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                float along = 0f;
                for (int k = index + dir; k >= 0 && k < way.Nodes.Count; k += dir)
                {
                    along += Vector2.Distance(positions[way.Nodes[k - dir]], positions[way.Nodes[k]]);
                    if (along > bestAlong) break;
                    if (uses[way.Nodes[k]] >= 2)
                    {
                        // Ties go to the junction before it, so the choice does not depend on anything but the way.
                        if (along < bestAlong || best == 0)
                        {
                            bestAlong = along;
                            best = way.Nodes[k];
                            side = -dir;
                        }

                        break;
                    }
                }
            }

            return best;
        }

        static bool TryLong(string text, out long value) =>
            long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

        static bool TryLonLat(XmlReader xml, out double lon, out double lat)
        {
            lat = lon = 0;
            return double.TryParse(xml.GetAttribute("lat"), NumberStyles.Float, CultureInfo.InvariantCulture, out lat) &&
                   double.TryParse(xml.GetAttribute("lon"), NumberStyles.Float, CultureInfo.InvariantCulture, out lon);
        }

        // ---------------------------------------------------------------- the graph

        sealed class Edge
        {
            public Way Way;
            public readonly List<long> Nodes = new List<long>();
            public Vector2[] Line;
            public int Level;
            public bool Lifts;
            public OsmStreetControl StartControl, EndControl;

            /// <summary>Its own profile when not its way's (issue #1107: a stretch sunk under a street it crosses with no level tag).</summary>
            public OsmStreetProfile Profile;

            /// <summary>Whether a lifted or sunk edge's start and end stand at its level; a ramp down to an underpass has one end on the ground (issue #1107).</summary>
            public bool StartAtLevel = true, EndAtLevel = true;

            public OsmStreetProfile ProfileOrWay => Profile ?? Way.Profile;
        }

        /// <summary>For tests: builds the network from ways given in code (node ids and positions in map metres).</summary>
        public static OsmStreetNetwork FromWays(IEnumerable<(long id, OsmStreetProfile profile, long[] nodes)> ways, IReadOnlyDictionary<long, Vector2> positions,
            Vector2 min, Vector2 max, IReadOnlyDictionary<long, OsmStreetControl> controls = null, IEnumerable<long[]> trams = null)
        {
            var network = new OsmStreetNetwork();
            var list = new List<Way>();
            foreach ((long id, OsmStreetProfile profile, long[] nodes) in ways)
            {
                var way = new Way { Id = id, Profile = profile };
                way.Nodes.AddRange(nodes);
                list.Add(way);
            }

            var tramLines = new List<List<long>>();
            if (trams != null) foreach (long[] t in trams) tramLines.Add(new List<long>(t));
            network.Build(list, new Dictionary<long, Vector2>(positions.Count), min, max, positions,
                controls != null ? new Dictionary<long, OsmStreetControl>(controls) : null, tramLines);
            return network;
        }

        void Build(List<Way> ways, Dictionary<long, Vector2> positions, Vector2 min, Vector2 max, IReadOnlyDictionary<long, Vector2> given = null,
            Dictionary<long, OsmStreetControl> controls = null, List<List<long>> trams = null)
        {
            controls ??= new Dictionary<long, OsmStreetControl>();
            if (m_Clock == null) Lap(null);
            // A way with no profile (tags that are neither a street nor a railway) builds nothing.
            SkippedWays += ways.RemoveAll(w => w == null || w.Profile == null || w.Nodes == null);
            if (given != null)
            {
                foreach (KeyValuePair<long, Vector2> pair in given) positions[pair.Key] = pair.Value;
            }

            EvenSurfaces(ways, positions);   // OsmStreetNetwork.Surfaces.cs

            // OSM draws each track of a railway as its own way: lay them as one line of several tracks.
            MergeParallelTracks(ways, positions, controls);   // crossovers marked in controls (#1116)
            Lap("parallel tracks");

            Dictionary<long, Vector2> unmoved = WayNodePositions(ways, positions);   // streets follow moved junctions (#1108)

            // Dual carriageways into one divided street, and the streets trams run along (issue #566).
            MergeDualCarriageways(ways, positions);
            Lap("dual carriageways");
            MakeStubsOneWay(ways);   // a two-way motorway or trunk stub that only one way can be driven (#1238, OsmStreetNetwork.Streets.cs)
            MarkTrams(ways, trams, positions);
            Lap("trams");

            // A junction a metre off a street that passes it with no shared node is put on it (issue #1115, OsmStreetNetwork.Overlaps.cs).
            SnapNearJunctions(ways, positions);
            Lap("junctions beside streets");
            // Streets are pushed apart first, then slip roads follow every junction that moved, the pushed ones too:
            // the other way round a pushed gore left the slip road's next points where they were, a kink (#1247).
            KeepApart(ways, positions);   // streets beside each other (#1115), OsmStreetNetwork.Apart.cs
            Lap("streets side by side");
            FollowMovedJunctions(ways, positions, unmoved);   // OsmStreetNetwork.Junctions.cs
            Lap("streets follow moved junctions");
            KeepLevelsApart(ways, positions);   // slip roads side by side at different heights (#1205), OsmStreetNetwork.TwoLevels.cs
            Lap("slip roads at different heights");

            // Keep a metre inside the map: the road editor refuses anything that touches its edge.
            min += Vector2.One;
            max -= Vector2.One;

            // Junctions: ends of ways and nodes ways share (or a way passes twice).
            var uses = new Dictionary<long, int>();
            foreach (Way way in ways)
            {
                way.Nodes.RemoveAll(n => !positions.ContainsKey(n));
                for (int i = 0; i < way.Nodes.Count; i++)
                {
                    uses.TryGetValue(way.Nodes[i], out int n);
                    uses[way.Nodes[i]] = n + (i == 0 || i == way.Nodes.Count - 1 ? 2 : 1);
                }
            }

            // Tolls on motorways and trunk roads kept, the rest let go (#1369, OsmStreetNetwork.Tolls.cs).
            SortTolls(ways, positions, controls, min, max);

            // Signals and crossings (issue #566): near a junction they are the junction's; elsewhere the game puts a node there.
            // A toll is always a node of its own (#1369): a point along one road, never moved onto a junction near it.
            var junctionSignals = new HashSet<long>();
            var endCrossings = new Dictionary<(long way, long node, int side), OsmStreetControl>();
            if (controls.Count > 0)
            {
                var forced = new List<long>();
                foreach (Way way in ways)
                {
                    if (way.Profile.Rail != null) continue;
                    for (int i = 1; i < way.Nodes.Count - 1; i++)
                    {
                        if (!controls.TryGetValue(way.Nodes[i], out OsmStreetControl control) || uses[way.Nodes[i]] >= 2) continue;
                        if ((control & OsmStreetControl.Toll) != 0)
                        {
                            forced.Add(way.Nodes[i]);
                            continue;
                        }

                        long junction = NearestJunction(way, i, uses, positions, out int side);
                        if (junction == 0)
                        {
                            forced.Add(way.Nodes[i]);
                            continue;
                        }

                        if ((control & OsmStreetControl.Signals) != 0) junctionSignals.Add(junction);
                        OsmStreetControl crossing = control & ~OsmStreetControl.Signals;
                        if (crossing != OsmStreetControl.None)
                        {
                            endCrossings.TryGetValue((way.Id, junction, side), out OsmStreetControl had);
                            endCrossings[(way.Id, junction, side)] = had | crossing;
                        }
                    }
                }

                foreach (long n in forced) if (uses[n] < 2) uses[n] += 2;   // once, should two ways pass through it
            }

            Lap("junctions and controls");

            // Split ways at junctions, then clip to the map (a cut at the edge is a dead end).
            long nextSynthetic = -1;
            var edges = new List<Edge>();
            var built = new HashSet<long>();   // a way cut into parts (#1115) counts once
            var skipped = new HashSet<long>();
            foreach (Way way in ways)
            {
                if (way.Nodes.Count < 2)
                {
                    skipped.Add(way.Id);
                    continue;
                }

                int before = edges.Count;
                var run = new List<long> { way.Nodes[0] };
                for (int i = 1; i < way.Nodes.Count; i++)
                {
                    long node = way.Nodes[i];
                    if (node == run[run.Count - 1]) continue;
                    run.Add(node);
                    if (uses[node] >= 2 || i == way.Nodes.Count - 1)
                    {
                        Clip(way, run, positions, min, max, edges, ref nextSynthetic);
                        run = new List<long> { node };
                    }
                }

                if (edges.Count > before) built.Add(way.Id);
                else skipped.Add(way.Id);
            }

            Ways += built.Count;
            skipped.ExceptWith(built);
            SkippedWays += skipped.Count;

            Lap("split and clip");

            // Merge junctions closer than a segment can be, until none is left (each merge moves a junction).
            var parent = new Dictionary<long, long>();
            long Root(long n)
            {
                while (parent.TryGetValue(n, out long p) && p != n) n = p;
                return n;
            }

            // Each junction's most important way (issue #1115): a merged junction stands where its main road or railway runs.
            var nodeRanks = new Dictionary<long, int>();
            foreach (Edge edge in edges)
            {
                int rank = MergeRank(edge.Way.Profile);
                foreach (long n in new[] { edge.Nodes[0], edge.Nodes[edge.Nodes.Count - 1] })
                {
                    if (!nodeRanks.TryGetValue(n, out int had) || rank < had) nodeRanks[n] = rank;
                }
            }

            Dictionary<long, Vector2> merged = positions;
            var alive = new List<Edge>(edges);
            for (int pass = 0; pass < 8; pass++)
            {
                merged = MergedPositions(positions, parent, Root, nodeRanks);
                bool changed = false;
                var keep = new List<Edge>(alive.Count);
                foreach (Edge edge in alive)
                {
                    long a = Root(edge.Nodes[0]), b = Root(edge.Nodes[edge.Nodes.Count - 1]);
                    if (a != b && LineLength(edge, merged, Root) < MinPiece)
                    {
                        Join(a, b);
                        changed = true;
                        continue;
                    }

                    keep.Add(edge);
                }

                alive = keep;

                // Short streets side by side between the same two junctions (issue #1115): one junction, not
                // two arms leaving it together and lying over each other (a service loop beside a street, a
                // road beside a railway between two level crossings).
                if (!changed) changed = JoinShortTwins(alive, merged, Root, Join);
                if (!changed) break;
            }

            void Join(long a, long b)
            {
                // The lower id is the root, so the result does not depend on the order of ways.
                long lo = Math.Min(a, b), hi = Math.Max(a, b);
                parent[hi] = lo;
                if (!parent.ContainsKey(lo)) parent[lo] = lo;
                MergedJunctions++;
            }

            merged = MergedPositions(positions, parent, Root, nodeRanks);
            PlaceTolls(merged, Root);
            Lap("merge close junctions");

            // Signals belong to the junction they were merged into; a crossing to the street it is on, at that end.
            var signals = new HashSet<long>();
            foreach (KeyValuePair<long, OsmStreetControl> c in controls)
            {
                if ((c.Value & OsmStreetControl.Signals) != 0 && positions.ContainsKey(c.Key)) signals.Add(Root(c.Key));
            }

            foreach (long j in junctionSignals) signals.Add(Root(j));

            // A toll goes with its node into the junction it was merged into (#1369): every road there meets it, so the
            // toll is set once the node has its two roads, whichever batch builds the second.
            Dictionary<long, OsmStreetControl> tollAt = TollsByJunction(controls, positions, Root);

            var final = new List<Edge>();
            foreach (Edge edge in alive)
            {
                controls.TryGetValue(edge.Nodes[0], out OsmStreetControl startControl);
                controls.TryGetValue(edge.Nodes[edge.Nodes.Count - 1], out OsmStreetControl endControl);
                if (tollAt.TryGetValue(Root(edge.Nodes[0]), out OsmStreetControl startToll)) startControl |= startToll;
                if (tollAt.TryGetValue(Root(edge.Nodes[edge.Nodes.Count - 1]), out OsmStreetControl endToll)) endControl |= endToll;
                if (endCrossings.TryGetValue((edge.Way.Id, edge.Nodes[0], 1), out OsmStreetControl nearStart)) startControl |= nearStart;
                if (endCrossings.TryGetValue((edge.Way.Id, edge.Nodes[edge.Nodes.Count - 1], -1), out OsmStreetControl nearEnd)) endControl |= nearEnd;
                edge.StartControl = startControl & ~OsmStreetControl.Signals;
                edge.EndControl = endControl & ~OsmStreetControl.Signals;
                edge.Nodes[0] = Root(edge.Nodes[0]);
                edge.Nodes[edge.Nodes.Count - 1] = Root(edge.Nodes[edge.Nodes.Count - 1]);
                var line = new List<Vector2>();
                foreach (long n in edge.Nodes) line.Add(merged[n]);
                if (edge.Nodes[0] == edge.Nodes[edge.Nodes.Count - 1])
                {
                    // A loop (a cul-de-sac turning circle): two streets, split half way round.
                    if (edge.Nodes.Count < 3 || Length(line) < 3f * MinPiece) continue;
                    int middle = MiddleIndex(line);
                    long split = nextSynthetic--;
                    merged[split] = line[middle];
                    final.Add(SubEdge(edge, 0, middle, split, true));
                    final.Add(SubEdge(edge, middle, edge.Nodes.Count - 1, split, false));
                    continue;
                }

                final.Add(edge);
            }

            SplitWeaves(final, merged, ref nextSynthetic);   // a slip road joining where the next one leaves (#1238, OsmStreetNetwork.Weaves.cs)
            var onNodes = new List<Vector2[]>(final.Count);
            foreach (Edge edge in final)
            {
                var line = new List<Vector2>();
                foreach (long n in edge.Nodes) line.Add(merged[n]);
                onNodes.Add(Spaced(Simplify(line, Tolerance), MinPiece));
            }

            PlaceLines(final, onNodes);   // the driving lanes, or the placement, on OSM's lines (#1252, OsmStreetNetwork.Placement.cs)
            foreach (Edge edge in final)
            {
                if (signals.Contains(edge.Nodes[0])) edge.StartControl |= OsmStreetControl.Signals;
                if (signals.Contains(edge.Nodes[edge.Nodes.Count - 1])) edge.EndControl |= OsmStreetControl.Signals;
                edge.Level = edge.Way.Profile.Level;
            }

            final.RemoveAll(e => e.Line.Length < 2 || Length(e.Line) < MinPiece);
            Lap("lines");
            MergeOverlappingTwins(final);   // issue #1114, OsmStreetNetwork.Overlaps.cs
            Lap("streets over each other");
            SeparateCrossings(final, ref nextSynthetic);   // issue #1107, OsmStreetNetwork.Crossings.cs
            Lap("crossings with no level");
            Levels(final, ref nextSynthetic, out Dictionary<long, int> nodeLevels);
            Lap("levels");

            // Tracks at each junction, and OSM's switches merged in: where a short piece of track is a turnout's (#1116).
            var tracksAt = new Dictionary<long, int>();
            foreach (Edge edge in final)
            {
                if (edge.ProfileOrWay.Rail == null) continue;
                foreach (long n in new[] { edge.Nodes[0], edge.Nodes[edge.Nodes.Count - 1] })
                {
                    tracksAt.TryGetValue(n, out int count);
                    tracksAt[n] = count + 1;
                }
            }

            var switches = new HashSet<long>();
            foreach (long n in m_Switches) switches.Add(Root(n));
            for (int e = 0; e < final.Count; e++)
            {
                Fit(final[e], e, nodeLevels, tracksAt, switches);
            }

            StraightenTurnouts(final, Root);   // the straight road of a switch OSM gives a side for (#1147, OsmStreetNetwork.Turnouts.cs)
            SmoothJoins(final);   // two streets meeting end to end run on without a kink (#1208, OsmStreetNetwork.Joins.cs)

            Lap("curves");

            // Lifted and sunk streets first, so the streets crossing them pass under or over; then
            // the other bridges and tunnels, then the rest by kind, main roads first.
            Pieces.Sort((x, y) =>
            {
                int c = Rank(x).CompareTo(Rank(y));
                if (c != 0) return c;
                c = x.Edge.CompareTo(y.Edge);
                return c != 0 ? c : x.Index.CompareTo(y.Index);
            });
            Lap("order");
            MarkStreetsUnder();   // the streets still to come under each bridge, for its piers (#1246, OsmStreetNetwork.Under.cs)
            Lap("streets under bridges");
            MarkPasses(final);   // the streets each piece passes over or under, never joined to it (#1205, #1206, OsmStreetNetwork.Passes.cs)
            MarkJoins();   // and the roads OSM joins each of those pieces to at its ends, which are never taken for them (#1238)
            Lap("streets on two levels");
            MarkOnward();   // each street's line on past its pieces' ends, to tell roofs from hills (#1319, OsmStreetNetwork.Onward.cs)
            Lap("streets run on");
        }

        static int Rank(OsmStreetPiece p)
        {
            if (p.Lifted) return 0;
            if (p.Bridge || p.Tunnel) return 1;
            if (p.Profile.Rail != null) return 2;   // railways with the motorways: streets cross them, not the reverse
            return 2 + p.Profile.Class switch
            {
                RoadClass.Motorway => 0,
                RoadClass.Trunk => 1,
                RoadClass.Arterial => 2,
                RoadClass.Collector => 3,
                RoadClass.Local => 4,
                RoadClass.Rural => 5,
                _ => 6,
            };
        }

        static Edge SubEdge(Edge edge, int from, int to, long split, bool splitAtEnd)
        {
            var sub = new Edge { Way = edge.Way };
            for (int i = from; i <= to; i++) sub.Nodes.Add(edge.Nodes[i]);
            if (splitAtEnd) sub.Nodes[sub.Nodes.Count - 1] = split;
            else sub.Nodes[0] = split;
            return sub;
        }

        static int MiddleIndex(List<Vector2> line)
        {
            float half = Length(line) * 0.5f, run = 0f;
            for (int i = 1; i < line.Count - 1; i++)
            {
                run += Vector2.Distance(line[i - 1], line[i]);
                if (run >= half) return i;
            }

            return line.Count / 2;
        }

        /// <summary>
        /// Where each merged junction stands: the middle of its junctions on its most important way
        /// (issue #1115: <see cref="MergeRank"/>), so a railway or a main road through it stays
        /// straight and the lesser streets bend to meet it; the middle of them all when they rank alike.
        /// </summary>
        static Dictionary<long, Vector2> MergedPositions(Dictionary<long, Vector2> positions, Dictionary<long, long> parent, Func<long, long> root,
            Dictionary<long, int> ranks)
        {
            var result = new Dictionary<long, Vector2>(positions);
            var groups = new SortedDictionary<long, List<long>>();
            foreach (long n in parent.Keys)
            {
                long r = root(n);
                if (!groups.TryGetValue(r, out List<long> members)) groups[r] = members = new List<long>();
                members.Add(n);
            }

            foreach (KeyValuePair<long, List<long>> group in groups)
            {
                group.Value.Sort();
                int best = int.MaxValue;
                foreach (long n in group.Value) best = Math.Min(best, RankOf(ranks, n));
                Vector2 sum = Vector2.Zero;
                int count = 0;
                foreach (long n in group.Value)
                {
                    if (RankOf(ranks, n) != best) continue;
                    sum += positions[n];
                    count++;
                }

                result[group.Key] = sum / count;
            }

            return result;
        }

        static int RankOf(Dictionary<long, int> ranks, long n) => ranks != null && ranks.TryGetValue(n, out int rank) ? rank : int.MaxValue - 1;

        /// <summary>How much a way holds a merged junction in place (issue #1115), lowest first: railways and motorways, then the classes down to paths.</summary>
        static int MergeRank(OsmStreetProfile p)
        {
            if (p == null) return 9;
            if (p.Rail != null) return 0;
            return p.Class switch
            {
                RoadClass.Motorway => 0,
                RoadClass.Trunk => 1,
                RoadClass.Arterial => 2,
                RoadClass.Collector => 3,
                RoadClass.Local => 4,
                RoadClass.Rural => 5,
                _ => 6,
            };
        }

        /// <summary>
        /// Joins the two junctions of streets that run between the same two junctions when one of
        /// them is shorter than two of <see cref="MinPiece"/> (issue #1115): built apart, they would
        /// leave both junctions side by side and lie over each other. Pairs are taken in the order
        /// of their junctions' ids; true when it joined any.
        /// </summary>
        static bool JoinShortTwins(List<Edge> alive, Dictionary<long, Vector2> merged, Func<long, long> root, Action<long, long> join)
        {
            var between = new SortedDictionary<(long, long), float>();
            var count = new Dictionary<(long, long), int>();
            foreach (Edge edge in alive)
            {
                long a = root(edge.Nodes[0]), b = root(edge.Nodes[edge.Nodes.Count - 1]);
                if (a == b) continue;
                var key = (Math.Min(a, b), Math.Max(a, b));
                float length = LineLength(edge, merged, root);
                count.TryGetValue(key, out int seen);
                count[key] = seen + 1;
                between[key] = seen == 0 ? length : Math.Min(between[key], length);
            }

            bool joined = false;
            var done = new HashSet<long>();
            foreach (KeyValuePair<(long, long), float> pair in between)
            {
                (long a, long b) = pair.Key;
                if (count[pair.Key] < 2 || pair.Value >= 2f * MinPiece) continue;
                long ra = root(a), rb = root(b);
                if (ra == rb || done.Contains(ra) || done.Contains(rb)) continue;   // once per pass: positions move after it
                join(ra, rb);
                done.Add(ra);
                done.Add(rb);
                joined = true;
            }

            return joined;
        }

        static float LineLength(Edge edge, Dictionary<long, Vector2> positions, Func<long, long> root)
        {
            float length = 0f;
            for (int i = 1; i < edge.Nodes.Count; i++)
            {
                long a = i == 1 ? root(edge.Nodes[0]) : edge.Nodes[i - 1];
                long b = i == edge.Nodes.Count - 1 ? root(edge.Nodes[i]) : edge.Nodes[i];
                length += Vector2.Distance(positions[a], positions[b]);
            }

            return length;
        }

        /// <summary>Adds the parts of a run of nodes inside the rectangle as edges; a cut at the edge gets a node of its own.</summary>
        static void Clip(Way way, List<long> run, Dictionary<long, Vector2> positions, Vector2 min, Vector2 max, List<Edge> edges, ref long synthetic)
        {
            Edge edge = null;
            for (int i = 0; i < run.Count; i++)
            {
                Vector2 p = positions[run[i]];
                bool inside = Inside(p, min, max);
                if (i > 0)
                {
                    Vector2 q = positions[run[i - 1]];
                    bool wasInside = Inside(q, min, max);
                    if (wasInside != inside || (!inside && !wasInside))
                    {
                        if (ClipSegment(q, p, min, max, out float t0, out float t1))
                        {
                            if (!wasInside)
                            {
                                // Coming in: a new edge starts at the boundary.
                                long cut = synthetic--;
                                positions[cut] = Vector2.Lerp(q, p, t0);
                                edge = new Edge { Way = way };
                                edge.Nodes.Add(cut);
                            }

                            if (!inside)
                            {
                                long cut = synthetic--;
                                positions[cut] = Vector2.Lerp(q, p, t1);
                                edge.Nodes.Add(cut);
                                if (edge.Nodes.Count >= 2) edges.Add(edge);
                                edge = null;
                            }
                        }
                    }
                }

                if (inside)
                {
                    if (edge == null)
                    {
                        edge = new Edge { Way = way };
                    }

                    edge.Nodes.Add(run[i]);
                }
            }

            if (edge != null && edge.Nodes.Count >= 2) edges.Add(edge);
        }

        static bool Inside(Vector2 p, Vector2 min, Vector2 max) => p.X >= min.X && p.Y >= min.Y && p.X <= max.X && p.Y <= max.Y;

        /// <summary>Liang–Barsky: the part of q..p inside the rectangle, as fractions along it.</summary>
        static bool ClipSegment(Vector2 q, Vector2 p, Vector2 min, Vector2 max, out float t0, out float t1)
        {
            t0 = 0f;
            t1 = 1f;
            Vector2 d = p - q;
            float[] pp = { -d.X, d.X, -d.Y, d.Y };
            float[] qq = { q.X - min.X, max.X - q.X, q.Y - min.Y, max.Y - q.Y };
            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(pp[i]) < 1e-9f)
                {
                    if (qq[i] < 0f) return false;
                    continue;
                }

                float r = qq[i] / pp[i];
                if (pp[i] < 0f) t0 = Math.Max(t0, r);
                else t1 = Math.Min(t1, r);
                if (t0 > t1) return false;
            }

            return true;
        }

        // ---------------------------------------------------------------- lines

        static float Length(IReadOnlyList<Vector2> line)
        {
            float length = 0f;
            for (int i = 1; i < line.Count; i++) length += Vector2.Distance(line[i - 1], line[i]);
            return length;
        }

        /// <summary>Douglas–Peucker: drops points that stray less than the tolerance from the line.</summary>
        public static List<Vector2> Simplify(List<Vector2> line, float tolerance)
        {
            if (line.Count <= 2) return new List<Vector2>(line);
            var keep = new bool[line.Count];
            keep[0] = keep[line.Count - 1] = true;
            var stack = new Stack<(int, int)>();
            stack.Push((0, line.Count - 1));
            while (stack.Count > 0)
            {
                (int a, int b) = stack.Pop();
                float worst = 0f;
                int index = -1;
                for (int i = a + 1; i < b; i++)
                {
                    float d = DistanceToSegment(line[i], line[a], line[b]);
                    if (d > worst)
                    {
                        worst = d;
                        index = i;
                    }
                }

                if (index >= 0 && worst > tolerance)
                {
                    keep[index] = true;
                    stack.Push((a, index));
                    stack.Push((index, b));
                }
            }

            var result = new List<Vector2>();
            for (int i = 0; i < line.Count; i++)
            {
                if (keep[i]) result.Add(line[i]);
            }

            return result;
        }

        /// <summary>Drops inner points so no stretch is shorter than <paramref name="spacing"/>; the ends stay.</summary>
        public static Vector2[] Spaced(List<Vector2> line, float spacing)
        {
            var result = new List<Vector2> { line[0] };
            for (int i = 1; i < line.Count - 1; i++)
            {
                if (Vector2.Distance(result[result.Count - 1], line[i]) >= spacing) result.Add(line[i]);
            }

            Vector2 end = line[line.Count - 1];
            while (result.Count > 1 && Vector2.Distance(result[result.Count - 1], end) < spacing) result.RemoveAt(result.Count - 1);
            result.Add(end);
            return result.ToArray();
        }

        public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSq = ab.LengthSquared();
            float t = lengthSq < 1e-9f ? 0f : Math.Max(0f, Math.Min(1f, Vector2.Dot(p - a, ab) / lengthSq));
            return Vector2.Distance(p, a + ab * t);
        }

        // ---------------------------------------------------------------- levels

        /// <summary>Lifted streets that land on the ground at an end, up a ramp of their own, where the street there is too short to climb to them.</summary>
        public int Landings;

        /// <summary>
        /// A bridge that crosses a street on a lower level (without meeting it)
        /// is lifted over it, a tunnel that crosses one on a higher level sunk
        /// under it: its points take its level, and so do its end nodes, which
        /// the ramps leading to it then climb or descend to. Bridges over water
        /// alone, and tunnels through hills alone, stay at 0 and the road editor
        /// lays them as it would for the player.
        ///
        /// A lifted street rises one level above the highest it crosses, not to
        /// its OSM layer: a layer is an order, and a motorway viaduct of layer 4
        /// over streets on the ground is no 26 m climb. Where its end meets
        /// streets on the ground too short to climb to it, and it has more room
        /// before what it crosses than they have, it lands there: the stretch to
        /// its first crossing is split off as its own ramp, up from the ground.
        /// </summary>
        void Levels(List<Edge> edges, ref long synthetic, out Dictionary<long, int> nodeLevels)
        {
            const float cell = 64f;
            var grid = new Dictionary<(int, int), List<(int edge, int segment)>>();
            for (int e = 0; e < edges.Count; e++)
            {
                Vector2[] line = edges[e].Line;
                for (int s = 1; s < line.Length; s++)
                {
                    Vector2 lo = Vector2.Min(line[s - 1], line[s]), hi = Vector2.Max(line[s - 1], line[s]);
                    for (int x = (int)Math.Floor(lo.X / cell); x <= (int)Math.Floor(hi.X / cell); x++)
                    for (int z = (int)Math.Floor(lo.Y / cell); z <= (int)Math.Floor(hi.Y / cell); z++)
                    {
                        if (!grid.TryGetValue((x, z), out List<(int, int)> list)) grid[(x, z)] = list = new List<(int, int)>();
                        list.Add((e, s));
                    }
                }
            }

            // What each street off the ground crosses on another level, and how far along it.
            var crossings = new Dictionary<int, List<(float At, int Other)>>();
            var seen = new HashSet<(int, int)>();
            for (int e = 0; e < edges.Count; e++)
            {
                Edge edge = edges[e];
                if (edge.Level == 0) continue;
                Vector2[] line = edge.Line;
                float run = 0f;
                for (int s = 1; s < line.Length; s++)
                {
                    float length = Vector2.Distance(line[s - 1], line[s]);
                    Vector2 lo = Vector2.Min(line[s - 1], line[s]), hi = Vector2.Max(line[s - 1], line[s]);
                    seen.Clear();
                    for (int x = (int)Math.Floor(lo.X / cell); x <= (int)Math.Floor(hi.X / cell); x++)
                    for (int z = (int)Math.Floor(lo.Y / cell); z <= (int)Math.Floor(hi.Y / cell); z++)
                    {
                        if (!grid.TryGetValue((x, z), out List<(int edge, int segment)> list)) continue;
                        foreach ((int other, int segment) in list)
                        {
                            Edge o = edges[other];
                            if (other == e || !seen.Add((other, segment)) || SharesNode(edge, o)) continue;
                            bool differs = edge.Level > 0 ? o.Level < edge.Level : o.Level > edge.Level;
                            if (!differs || !Crosses(line[s - 1], line[s], o.Line[segment - 1], o.Line[segment])) continue;
                            if (!crossings.TryGetValue(e, out List<(float, int)> found)) crossings[e] = found = new List<(float, int)>();
                            found.Add((run + length * Fraction(line[s - 1], line[s], o.Line[segment - 1], o.Line[segment]), other));
                        }
                    }

                    run += length;
                }
            }

            // Lifted (or sunk) one level past the farthest it crosses on its side of the ground, lowest layers first.
            var lifted = new List<int>(crossings.Keys);
            lifted.Sort((a, b) => Math.Abs(edges[a].Level) != Math.Abs(edges[b].Level) ? Math.Abs(edges[a].Level).CompareTo(Math.Abs(edges[b].Level)) : a.CompareTo(b));
            foreach (int e in lifted)
            {
                Edge edge = edges[e];
                edge.Lifts = true;
                crossings[e].Sort((a, b) => a.At.CompareTo(b.At));
                int sign = Math.Sign(edge.Level), beyond = 0;
                foreach ((float _, int other) in crossings[e])
                {
                    int level = edges[other].Level;
                    if (Math.Sign(level) == sign) beyond = Math.Max(beyond, Math.Abs(level));
                }

                edge.Level = sign * Math.Min(Math.Abs(edge.Level), beyond + 1);
            }

            Land(edges, crossings, ref synthetic);

            nodeLevels = new Dictionary<long, int>();
            foreach (Edge edge in edges)
            {
                if (!edge.Lifts) continue;
                for (int end = 0; end < 2; end++)
                {
                    if (!(end == 0 ? edge.StartAtLevel : edge.EndAtLevel)) continue;   // a ramp's end on the ground (#1107)
                    long n = end == 0 ? edge.Nodes[0] : edge.Nodes[edge.Nodes.Count - 1];
                    nodeLevels.TryGetValue(n, out int old);
                    int level = edge.Level;
                    // Up wins over level ground, the highest over lower; a node both up and down stays level.
                    if (old == 0) nodeLevels[n] = level;
                    else if (Math.Sign(old) != Math.Sign(level)) nodeLevels[n] = 0;
                    else nodeLevels[n] = Math.Abs(level) > Math.Abs(old) ? level : old;
                }
            }

            KeepUp(edges, crossings, nodeLevels);
        }

        /// <summary>Streets on the ground kept up between two lifted ends (<see cref="KeepUp"/>).</summary>
        public int KeptUp;

        /// <summary>
        /// A street on the ground between two lifted ends, too short to come down to the ground and climb back
        /// (<see cref="UnderpassReach"/> a level each way), stays up at its lower end's level (#1248): a link between
        /// two flyovers. Brought down in between, its first and last pieces would be far too steep, the road editor
        /// would refuse them, and the joins at both its ends would be lost. Roads only, not OSM's bridges and tunnels,
        /// which keep their own heights, and not a street a lifted one passes over.
        /// </summary>
        void KeepUp(List<Edge> edges, Dictionary<int, List<(float At, int Other)>> crossings, Dictionary<long, int> nodeLevels)
        {
            var under = new HashSet<int>();
            foreach (KeyValuePair<int, List<(float At, int Other)>> lifted in crossings)
            {
                foreach ((float _, int other) in lifted.Value) under.Add(other);
            }

            for (int e = 0; e < edges.Count; e++)
            {
                Edge edge = edges[e];
                OsmStreetProfile profile = edge.ProfileOrWay;
                if (edge.Lifts || under.Contains(e) || profile.Rail != null || profile.Bridge || profile.Tunnel) continue;
                nodeLevels.TryGetValue(edge.Nodes[0], out int start);
                nodeLevels.TryGetValue(edge.Nodes[edge.Nodes.Count - 1], out int end);
                int level = Math.Min(start, end);
                if (level <= 0 || Length(edge.Line) >= UnderpassReach * level) continue;
                edge.Lifts = true;
                edge.Level = level;
                KeptUp++;
            }
        }

        /// <summary>
        /// Lifted streets that land where they end (ImportedMotorwayLanesTests): an end that meets no other
        /// lifted street, and a street on the ground there too short to climb its levels
        /// (<see cref="UnderpassReach"/> a level), when it has more room before its first crossing than that
        /// street has. The stretch to the crossing becomes its own ramp, its end there on the ground.
        /// </summary>
        void Land(List<Edge> edges, Dictionary<int, List<(float At, int Other)>> crossings, ref long synthetic)
        {
            var at = new Dictionary<long, List<int>>();
            for (int e = 0; e < edges.Count; e++)
            {
                foreach (long n in new[] { edges[e].Nodes[0], edges[e].Nodes[edges[e].Nodes.Count - 1] })
                {
                    if (!at.TryGetValue(n, out List<int> list)) at[n] = list = new List<int>();
                    if (!list.Contains(e)) list.Add(e);
                }
            }

            // The shortest street on the ground at the node too short to climb the levels; 0 for none, or where another lifted street goes on.
            float ShortApproach(long node, int e)
            {
                float shortest = 0f;
                foreach (int other in at[node])
                {
                    if (other == e) continue;
                    if (edges[other].Lifts) return 0f;
                    float length = Length(edges[other].Line);
                    if (length < UnderpassReach * Math.Abs(edges[e].Level) && (shortest == 0f || length < shortest)) shortest = length;
                }

                return shortest;
            }

            int count = edges.Count;
            var lines = new Vector2[count][];   // as before any landing: a street crossed may land itself, its line cut
            var crossed = new OsmStreetProfile[count];
            for (int e = 0; e < count; e++)
            {
                lines[e] = edges[e].Line;
                crossed[e] = edges[e].ProfileOrWay;
            }

            for (int e = 0; e < count; e++)
            {
                Edge edge = edges[e];
                if (!edge.Lifts || !crossings.TryGetValue(e, out List<(float At, int Other)> found) || found.Count == 0) continue;
                float length = Length(edge.Line), first = found[0].At, last = found[found.Count - 1].At;
                float startApproach = edge.StartAtLevel ? ShortApproach(edge.Nodes[0], e) : 0f;
                float endApproach = edge.EndAtLevel ? ShortApproach(edge.Nodes[edge.Nodes.Count - 1], e) : 0f;
                bool startLands = startApproach > 0f && first > startApproach && first >= MinPiece;
                bool endLands = endApproach > 0f && length - last > endApproach && length - last >= MinPiece;
                if (!startLands && !endLands) continue;

                // The ramp tops out short of the street it crosses, clear of its edge (#1211, #1215), not on its line: a cut
                // there is a node on the street below, and the road editor joined the two where an end of that street lay
                // under it (its snap is flat), a false junction of the ramp and the street it passes over.
                float startCut = startLands ? Math.Max(MinPiece, ClearOf(edge.Line, first, -1f, lines[found[0].Other], crossed[found[0].Other])) : first;
                float endCut = endLands ? Math.Min(length - MinPiece, ClearOf(edge.Line, last, 1f, lines[found[found.Count - 1].Other], crossed[found[found.Count - 1].Other])) : last;

                // No cut leaves a part shorter than a piece (#1248): the road editor refuses one that short, and the join
                // at the street's end goes with it. A crossing that near the far end is passed by the ramp itself.
                var cuts = new List<float> { 0f };
                if (startLands && length - startCut >= MinPiece) cuts.Add(startCut);
                if (endLands && endCut - cuts[cuts.Count - 1] >= MinPiece) cuts.Add(endCut);
                cuts.Add(length);

                long previous = edge.Nodes[0];
                for (int k = 1; k < cuts.Count; k++)
                {
                    bool firstPart = k == 1, lastPart = k == cuts.Count - 1;
                    long end = lastPart ? edge.Nodes[edge.Nodes.Count - 1] : synthetic--;
                    var part = new Edge
                    {
                        Way = edge.Way,
                        Line = Cut(edge.Line, cuts[k - 1], cuts[k]),
                        Level = edge.Level,
                        Lifts = true,
                        StartControl = firstPart ? edge.StartControl : OsmStreetControl.None,
                        EndControl = lastPart ? edge.EndControl : OsmStreetControl.None,
                        Profile = edge.Profile,
                        StartAtLevel = firstPart ? edge.StartAtLevel && !startLands : true,
                        EndAtLevel = lastPart ? edge.EndAtLevel && !endLands : true,
                    };
                    part.Nodes.Add(previous);
                    part.Nodes.Add(end);
                    if (firstPart) edges[e] = part;
                    else edges.Add(part);
                    previous = end;
                }

                Landings++;
            }
        }

        /// <summary>How far clear of the edge of a street it crosses a landing's ramp tops out, metres (#1211, #1215).</summary>
        public const float LandingClearance = 1f;

        /// <summary>The longest stretch a landing's ramp is shortened by to clear the street it crosses, metres: a street crossed at a glancing angle.</summary>
        const float LandingClearReach = 40f;

        /// <summary>
        /// From <paramref name="at"/> metres along <paramref name="line"/>, where it crosses <paramref name="other"/> (a street of profile <paramref name="p"/>), the
        /// nearest point back towards its start (<paramref name="towards"/> -1) or on towards its end (+1) that is clear of
        /// the crossed street: <see cref="LandingClearance"/> beyond half its width from its line. Metres along the line,
        /// at most <see cref="LandingClearReach"/> from the crossing, and never past the line's ends.
        /// </summary>
        static float ClearOf(Vector2[] line, float at, float towards, Vector2[] other, OsmStreetProfile p)
        {
            float half = p == null ? 0f : (p.Rail != null ? p.Rail.TotalWidth : p.TotalWidth) * 0.5f;
            float clear = half + LandingClearance, length = Length(line);
            for (float d = 0.5f; d <= LandingClearReach; d += 0.5f)
            {
                float along = at + towards * d;
                if (along <= 0f || along >= length) return Math.Max(0f, Math.Min(length, along));
                if (DistanceToPolyline(PointAlong(line, along), other, 0, other.Length - 1) >= clear) return along;
            }

            return at + towards * LandingClearReach;
        }

        static bool SharesNode(Edge a, Edge b)
        {
            long a0 = a.Nodes[0], a1 = a.Nodes[a.Nodes.Count - 1], b0 = b.Nodes[0], b1 = b.Nodes[b.Nodes.Count - 1];
            return a0 == b0 || a0 == b1 || a1 == b0 || a1 == b1;
        }

        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        /// <summary>Whether two segments cross away from their ends.</summary>
        public static bool Crosses(Vector2 p, Vector2 p2, Vector2 q, Vector2 q2)
        {
            Vector2 r = p2 - p, s = q2 - q;
            float denominator = Cross(r, s);
            if (Math.Abs(denominator) < 1e-9f) return false;
            float t = Cross(q - p, s) / denominator, u = Cross(q - p, r) / denominator;
            const float margin = 1e-3f;
            return t > margin && t < 1f - margin && u > margin && u < 1f - margin;
        }

        // ---------------------------------------------------------------- curves

        /// <summary>
        /// Fits the edge's line with as few cubic curves as stay within the
        /// tolerance, each with the line's direction at its ends, so the street
        /// runs on smoothly from one curve to the next.
        /// </summary>
        void Fit(Edge edge, int index, Dictionary<long, int> nodeLevels, Dictionary<long, int> tracksAt = null, HashSet<long> switches = null)
        {
            Vector2[] line = edge.Line;
            int n = line.Length;
            var tangents = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 d = i == 0 ? line[1] - line[0] : i == n - 1 ? line[n - 1] - line[n - 2] : line[i + 1] - line[i - 1];
                tangents[i] = d.LengthSquared() > 1e-9f ? Vector2.Normalize(d) : Vector2.UnitX;
            }

            var along = new float[n];
            for (int i = 1; i < n; i++) along[i] = along[i - 1] + Vector2.Distance(line[i - 1], line[i]);

            bool rail = edge.ProfileOrWay.Rail != null;
            bool switchAtStart = rail && IsSwitch(edge.Nodes[0], tracksAt, switches), switchAtEnd = rail && IsSwitch(edge.Nodes[edge.Nodes.Count - 1], tracksAt, switches);
            bool shortEdge = along[n - 1] <= ImportCurves.TurnoutLength;
            nodeLevels.TryGetValue(edge.Nodes[0], out int startLevel);
            nodeLevels.TryGetValue(edge.Nodes[edge.Nodes.Count - 1], out int endLevel);
            int inner = edge.Lifts ? edge.Level : 0;
            int start = 0, piece = 0;
            while (start < n - 1)
            {
                int end = start + 1;
                while (end + 1 < n && Fits(line, tangents, start, end + 1)) end++;
                if (!rail)
                {
                    // No piece of a road shorter than the road editor builds (#1248): it would be refused, and the join at
                    // its end lost (an OSM point a metre or two from where a ramp lands). The curve strays a little instead.
                    while (end + 1 < n && along[end] - along[start] < MinPiece) end++;
                    if (end + 1 < n && along[n - 1] - along[end] < MinPiece) end = n - 1;
                }

                Vector2 a = line[start], d = line[end];
                float third = Vector2.Distance(a, d) / 3f;
                var points = new Vector2[end - start + 1];
                Array.Copy(line, start, points, 0, points.Length);
                Pieces.Add(new OsmStreetPiece
                {
                    WayId = edge.Way.Id,
                    Edge = index,
                    Index = piece++,
                    Profile = edge.ProfileOrWay,
                    A = a,
                    B = a + tangents[start] * third,
                    C = d - tangents[end] * third,
                    D = d,
                    Points = points,
                    StartLevel = start == 0 ? startLevel : inner,
                    EndLevel = end == n - 1 ? endLevel : inner,
                    Bridge = edge.ProfileOrWay.Bridge,
                    Tunnel = edge.ProfileOrWay.Tunnel,
                    Lifted = edge.Lifts,
                    EdgeStart = line[0],
                    EdgeStartLevel = startLevel,
                    EdgeEndLevel = endLevel,
                    EdgeEnd = line[n - 1],
                    EdgeLength = along[n - 1],
                    StartAlong = along[start],
                    EndAlong = along[end],
                    StartControl = start == 0 ? edge.StartControl : OsmStreetControl.None,
                    EndControl = end == n - 1 ? edge.EndControl : OsmStreetControl.None,
                    // The whole short street at a switch, or a short piece of a longer one that ends there.
                    Turnout = (switchAtStart || switchAtEnd) && (shortEdge ||
                              (along[end] - along[start] <= ImportCurves.TurnoutLength && ((start == 0 && switchAtStart) || (end == n - 1 && switchAtEnd)))),
                });
                start = end;
            }
        }

        static bool IsSwitch(long node, Dictionary<long, int> tracksAt, HashSet<long> switches) =>
            (switches != null && switches.Contains(node)) || (tracksAt != null && tracksAt.TryGetValue(node, out int tracks) && tracks >= 3);

        static bool Fits(Vector2[] line, Vector2[] tangents, int start, int end)
        {
            Vector2 a = line[start], d = line[end];
            float chord = Vector2.Distance(a, d);
            if (chord > MaxPiece) return false;
            // At most 45 degrees of turn per curve.
            if (Vector2.Dot(tangents[start], tangents[end]) < 0.7071f) return false;
            Vector2 b = a + tangents[start] * chord / 3f, c = d - tangents[end] * chord / 3f;
            const int samples = 24;
            var curve = new Vector2[samples + 1];
            for (int i = 0; i <= samples; i++) curve[i] = Bezier(a, b, c, d, i / (float)samples);

            // Every point of the line near the curve, and the curve near the line.
            for (int i = start + 1; i < end; i++)
            {
                if (DistanceToPolyline(line[i], curve, 0, samples) > Tolerance) return false;
            }

            for (int i = 1; i < samples; i++)
            {
                if (DistanceToPolyline(curve[i], line, start, end) > Tolerance) return false;
            }

            return true;
        }

        static float DistanceToPolyline(Vector2 p, Vector2[] line, int from, int to)
        {
            float best = float.MaxValue;
            for (int i = from + 1; i <= to; i++) best = Math.Min(best, DistanceToSegment(p, line[i - 1], line[i]));
            return best;
        }

        public static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }
    }
}
