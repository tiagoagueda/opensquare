using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// Real maps from Geofabrik's extracts, not Overpass (issue #1099): the
    /// regions covering a map chosen from Geofabrik's list, the region's file
    /// downloaded once, carried on after an interruption and checked, the
    /// map's surroundings cut out of it, and the game's own Overpass queries
    /// answered from that as an Overpass server would. Against a small
    /// file a test helper writes, a scripted web and a fake server on this
    /// machine: nothing is ever downloaded.
    /// </summary>
    public class GeofabrikSourceTests
    {
        // The map: a corner of Lisbon.
        const double West = -9.16, South = 38.70, East = -9.14, North = 38.72;

        string m_Folder;

        [SetUp]
        public void SetUp()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "opensquare-geofabrik-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        /// <summary>A small region with streets, railways, a river, transit routes and boundaries in and around the map.</summary>
        static OsmPbfFixture Lisbon() => new OsmPbfFixture()
            // Streets and railways.
            .Node(1, 38.705, -9.155, "highway=traffic_signals")
            .Node(2, 38.706, -9.152)
            .Node(3, 38.707, -9.145)
            .Node(4, 39.500, -9.150) // far north, outside what is cut out
            .Node(5, 38.710, -9.170)
            .Node(6, 38.711, -9.168)
            .Node(7, 39.500, -8.000)
            .Node(8, 39.600, -8.000)
            .Way(10, new long[] { 1, 2, 3, 4 }, "highway=residential", "name=Rua & \"Augusta\"")
            .Way(11, new long[] { 5, 6 }, "railway=tram", "service=yard")
            .Way(12, new long[] { 2, 3 }, "railway=rail")
            .Way(13, new long[] { 5, 6, 2, 5 }, "building=yes")
            .Way(14, new long[] { 1, 5 }, "railway=tram")
            .Way(15, new long[] { 5, 6, 1, 5 }, "hazard=coastal_flood")
            .Way(30, new long[] { 7, 8 }, "highway=primary")
            // A river: one outline way inside, one entirely outside what is cut out.
            .Node(20, 38.700, -9.300)
            .Node(21, 38.700, -9.100)
            .Node(22, 38.730, -9.100)
            .Node(23, 38.730, -9.300)
            .Node(25, 38.750, -9.350)
            .Way(40, new long[] { 20, 21, 22 })
            .Way(42, new long[] { 22, 23, 25, 20 })
            .Relation(100, new[] { "w40:outer", "w42:outer" }, "type=multipolygon", "natural=water")
            // Transit: a bus route with a stop far away, its route master (a lower id), and a route elsewhere.
            .Node(50, 38.712, -9.150, "public_transport=platform", "name=Stop A")
            .Node(51, 39.400, -9.150, "public_transport=platform", "name=Stop B")
            .Relation(200, new[] { "n50:platform", "w10:", "w13:platform", "n51:platform" }, "type=route", "route=bus", "ref=728")
            .Relation(150, new[] { "r200:" }, "type=route_master", "route_master=bus", "ref=728")
            .Relation(201, new[] { "n7:platform" }, "type=route", "route=bus", "ref=1")
            // The country, all of whose outline lies outside what is cut out, and a municipality.
            .Node(70, 37.0, -10.0)
            .Node(71, 37.0, -8.0)
            .Node(72, 40.0, -8.0)
            .Node(73, 40.0, -10.0)
            .Way(60, new long[] { 70, 71, 72, 73, 70 })
            .Relation(300, new[] { "w60:outer" }, "type=boundary", "boundary=administrative", "admin_level=2", "ISO3166-1=PT", "name=Portugal")
            .Node(80, 38.710, -9.150)
            .Node(81, 38.500, -9.500)
            .Node(82, 38.900, -9.500)
            .Way(61, new long[] { 80, 81, 82, 80 })
            .Relation(310, new[] { "w61:outer" }, "type=boundary", "boundary=administrative", "admin_level=8", "name=Lisboa")
            // A neighbour the region's file holds only in part: its outline does not close round the map, so is_in must not find it.
            .Node(90, 37.0, -10.5)
            .Node(91, 40.0, -10.5)
            .Way(62, new long[] { 90, 91 })
            .Way(63, new long[] { 91, 73 })
            .Relation(320, new[] { "w62:outer", "w63:outer", "w64:outer" }, "type=boundary", "boundary=administrative", "admin_level=2", "ISO3166-1=ES", "name=España");

        OsmExtract Cut()
        {
            string pbf = Lisbon().Write(Path.Combine(m_Folder, "lisbon.osm.pbf"));
            return OsmExtract.Clip(new[] { pbf }, West - GeofabrikSource.MarginDegrees, South - GeofabrikSource.MarginDegrees,
                East + GeofabrikSource.MarginDegrees, North + GeofabrikSource.MarginDegrees);
        }

        XDocument Answer(OsmExtract data, string query)
        {
            string path = Path.Combine(m_Folder, Guid.NewGuid().ToString("N") + ".osm");
            OsmExtractQuery.Run(query, data, path);
            Assert.That(DownloadChecks.OverpassFileProblem(path), Is.Null, "a whole answer, as the cache checks it");
            return XDocument.Load(path);
        }

        static long[] Ids(XDocument doc, string kind) =>
            doc.Root.Elements(kind).Select(e => long.Parse(e.Attribute("id").Value, CultureInfo.InvariantCulture)).ToArray();

        static string Tag(XElement e, string key) => e.Elements("tag").FirstOrDefault(t => t.Attribute("k").Value == key)?.Attribute("v").Value;

        // The queries the game sends, as written by the code that is not Unity-free.
        const string Box = "(38.69,-9.17,38.73,-9.13)";

        static readonly string WaterQuery =
            "[timeout:180][maxsize:536870912];(" +
            $"way[\"natural\"=\"water\"]{Box};relation[\"natural\"=\"water\"]{Box};" +
            $"way[\"waterway\"~\"^(river|riverbank|canal|stream|ditch|drain)$\"]{Box};relation[\"waterway\"=\"riverbank\"]{Box};" +
            $"way[\"landuse\"~\"^(reservoir|basin)$\"]{Box};way[\"natural\"=\"coastline\"]{Box};" +
            $"way[\"waterway\"~\"^(dam|weir)$\"]{Box};way[\"man_made\"=\"dyke\"]{Box};" +
            $"nwr[\"power\"=\"plant\"][\"plant:source\"=\"hydro\"]{Box};node[\"power\"=\"generator\"][\"generator:source\"=\"hydro\"]{Box};" +
            ");out geom;";

        static readonly string LandUseQuery = LandUseFeatures.OverpassQuery(-9.17, 38.69, -9.13, 38.73);

        static readonly string BoundariesQuery =
            "[timeout:120][maxsize:268435456];is_in(38.71,-9.15)->.here;" +
            "rel(pivot.here)[\"boundary\"=\"administrative\"][\"admin_level\"=\"2\"];out tags;" +
            $"rel[\"boundary\"=\"administrative\"][\"admin_level\"~\"^(7|8)$\"]{Box};out geom;";

        static readonly string TransitQuery =
            "[timeout:120][maxsize:268435456];" +
            $"relation[\"type\"=\"route\"][\"route\"~\"^(bus|trolleybus|coach|tram|light_rail|subway|train|ferry)$\"]{Box}->.r;" +
            ".r out body;rel(br.r)[\"type\"=\"route_master\"];out body;" +
            "(way(r.r:\"platform\");way(r.r:\"platform_entry_only\");way(r.r:\"platform_exit_only\");" +
            "rel(r.r:\"platform\");rel(r.r:\"platform_entry_only\");rel(r.r:\"platform_exit_only\"););out geom;node(r.r);out;";

        // ------------------------------------------------------------ answers from the extract

        [Test]
        public void AStreetSquareIsWrittenAsOverpassWouldWriteIt()
        {
            OsmExtract data = Cut();
            var tile = OsmStreetNetwork.Tiles(West, South, East, North).First(t => t.west <= -9.155 && t.east > -9.155);
            XDocument doc = Answer(data, OsmStreetNetwork.StreetsAndRailsQuery(tile.west, tile.south, tile.east, tile.north));

            Assert.That(Ids(doc, "way"), Is.EqualTo(new long[] { 10, 11, 12, 14 }), "streets, the yard tram, the railway and the street tram; not the building nor the far road");
            Assert.That(Ids(doc, "node"), Is.EqualTo(new long[] { 1 }), "the signals");
            Assert.That(doc.Root.Elements().Skip(1).First().Name.LocalName, Is.EqualTo("node"), "nodes first, after the note");
            XElement street = doc.Root.Elements("way").First();
            Assert.That(Tag(street, "name"), Is.EqualTo("Rua & \"Augusta\""));
            var nds = street.Elements("nd").ToArray();
            Assert.That(nds.Length, Is.EqualTo(4));
            Assert.That(nds[3].Attribute("lat").Value, Is.EqualTo("39.5000000"), "the whole way, even past what was cut out");
            Assert.That(nds[0].Attribute("lon").Value, Is.EqualTo("-9.1550000"));
            Assert.That(Tag(doc.Root.Elements("way").Single(w => w.Attribute("id").Value == "11"), "service"), Is.EqualTo("yard"));

            // The street reader takes it as it takes Overpass's.
            string file = Path.Combine(m_Folder, "tile.osm");
            File.WriteAllText(file, doc.ToString());
            Assert.That(OsmStreetNetwork.Merge(new[] { file }, Path.Combine(m_Folder, OsmStreetNetwork.FileName)), Is.EqualTo(4));
        }

        [Test]
        public void ARiverComesWholeEvenWhereItLeavesTheMap()
        {
            XDocument doc = Answer(Cut(), WaterQuery);

            Assert.That(Ids(doc, "relation"), Is.EqualTo(new long[] { 100 }));
            XElement river = doc.Root.Element("relation");
            var members = river.Elements("member").ToArray();
            Assert.That(members.Select(m => m.Attribute("ref").Value), Is.EqualTo(new[] { "40", "42" }));
            Assert.That(members[1].Elements("nd").Count(), Is.EqualTo(4), "the outline way outside what was cut out, with its geometry");
            Assert.That(members[1].Attribute("role").Value, Is.EqualTo("outer"));
            Assert.That(Ids(doc, "way"), Is.Empty);
        }

        [Test]
        public void AFilterWithoutAnchorsMatchesPartOfAValue()
        {
            XDocument doc = Answer(Cut(), LandUseQuery);
            Assert.That(Ids(doc, "way"), Is.EqualTo(new long[] { 15 }), "hazard=coastal_flood matches \"flood\"");
        }

        [Test]
        public void DunesMappedAsRelationsComeWithTheirHoles()
        {
            // Issue #1628: a dune field whose outline is two ways, with a hole.
            string pbf = new OsmPbfFixture()
                .Node(1, 38.700, -9.160).Node(2, 38.700, -9.140).Node(3, 38.720, -9.140).Node(4, 38.720, -9.160)
                .Node(5, 38.708, -9.152).Node(6, 38.708, -9.148).Node(7, 38.712, -9.148)
                .Way(20, new long[] { 1, 2, 3 })
                .Way(21, new long[] { 3, 4, 1 })
                .Way(22, new long[] { 5, 6, 7, 5 })
                .Relation(100, new[] { "w20:outer", "w21:outer", "w22:inner" }, "type=multipolygon", "natural=dune")
                .Write(Path.Combine(m_Folder, "dunes.osm.pbf"));
            XDocument doc = Answer(OsmExtract.Clip(new[] { pbf }, West - 0.1, South - 0.1, East + 0.1, North + 0.1), LandUseQuery);
            Assert.That(Ids(doc, "relation"), Is.EqualTo(new long[] { 100 }));
            Assert.That(doc.Root.Element("relation").Elements("member").Select(m => m.Elements("nd").Count()), Is.EqualTo(new[] { 3, 3, 4 }), "every ring with its shape");
        }

        [Test]
        public void TransitRoutesComeWithTheirMastersAndEveryStop()
        {
            XDocument doc = Answer(Cut(), TransitQuery);

            Assert.That(Ids(doc, "relation"), Is.EqualTo(new long[] { 200, 150 }), "the route, then its master (two outs); not the route elsewhere");
            XElement route = doc.Root.Elements("relation").First();
            Assert.That(route.Elements("member").Count(), Is.EqualTo(4));
            Assert.That(route.Elements("member").First().Attribute("lat"), Is.Null, "out body: no geometry");
            Assert.That(Ids(doc, "node"), Is.EqualTo(new long[] { 50, 51 }), "both stops, the far one too");
            Assert.That(Ids(doc, "way"), Is.EqualTo(new long[] { 13 }), "the platform drawn as an area (#1320), not the street the route runs on");
            Assert.That(doc.Root.Elements("way").Single().Elements("nd").First().Attribute("lat"), Is.Not.Null, "with its shape");
            Assert.That(TransitQuery, Does.EndWith(Core.Transit.OsmTransitRoutes.OverpassQuery(-9.2, 38.7, -9.15, 38.75).Split("->.r;")[1]), "the query the game sends");
            Assert.That(Tag(doc.Root.Elements("node").Last(), "name"), Is.EqualTo("Stop B"));
        }

        [Test]
        public void TheCountryAndTheMunicipalitiesAreFound()
        {
            XDocument doc = Answer(Cut(), BoundariesQuery);
            XElement[] relations = doc.Root.Elements("relation").ToArray();

            Assert.That(relations.Select(r => r.Attribute("id").Value), Is.EqualTo(new[] { "300", "310" }));
            Assert.That(Tag(relations[0], "ISO3166-1"), Is.EqualTo("PT"), "is_in finds the country round the centre, not a neighbour held in part");
            Assert.That(relations[0].Elements("member"), Is.Empty, "out tags");
            Assert.That(relations[1].Element("member").Elements("nd").Count(), Is.EqualTo(4), "the municipality whole");
        }

        [Test]
        public void TheGamesOwnQueriesAreUnderstood()
        {
            var queries = new[]
            {
                OsmStreetNetwork.StreetsAndRailsQuery(-9.2, 38.7, -9.15, 38.75),
                OsmStreetNetwork.OverpassQuery(-9.2, 38.7, -9.15, 38.75),
                OsmStreetNetwork.RailOverpassQuery(-9.2, 38.7, -9.15, 38.75),
                OsmBuildings.OverpassQuery(-9.2, 38.7, -9.15, 38.75),
                RealPlots.OverpassQuery(-9.2, 38.7, -9.15, 38.75),
                WaterQuery, LandUseQuery, BoundariesQuery, TransitQuery,
            };
            foreach (string q in queries)
            {
                OsmExtractQuery.Parsed parsed = OsmExtractQuery.Parse(q);
                Assert.That(parsed.TryBounds(out double w, out double s, out double e, out double n), Is.True, q);
                Assert.That(w, Is.LessThan(e), q);
                Assert.That(s, Is.LessThan(n), q);
            }
        }

        [TestCase("way(around:100,38.7,-9.1);out;")]
        [TestCase("area[\"name\"=\"Lisboa\"]->.a;out;")]
        [TestCase("way[\"highway\"](38.7,-9.2,38.8);out geom;")]
        [TestCase("way[\"highway\"](38.7,-9.2,38.8,-9.1);out center;")]
        [TestCase("way[\"highway\"~\"(\"](38.7,-9.2,38.8,-9.1);out;")]
        public void AQueryOutsideWhatIsUnderstoodIsRefused(string query)
        {
            Assert.Throws<FormatException>(() => OsmExtractQuery.Parse(query));
        }

        [Test]
        public void PositionsAreWrittenWithSevenDecimals()
        {
            Assert.That(OsmExtractQuery.Degrees(387071234), Is.EqualTo("38.7071234"));
            Assert.That(OsmExtractQuery.Degrees(-91365432), Is.EqualTo("-9.1365432"));
            Assert.That(OsmExtractQuery.Degrees(-5), Is.EqualTo("-0.0000005"));
            Assert.That(OsmExtractQuery.Degrees(0), Is.EqualTo("0.0000000"));
        }

        // ------------------------------------------------------------ the list of regions

        static string Feature(string id, string parent, string name, string pbf, double w, double s, double e, double n, bool multi = false)
        {
            string ring = string.Format(CultureInfo.InvariantCulture, "[[{0},{1}],[{2},{1}],[{2},{3}],[{0},{3}],[{0},{1}]]", w, s, e, n);
            string geometry = multi
                ? "{\"type\":\"MultiPolygon\",\"coordinates\":[[" + ring + "]]}"
                : "{\"type\":\"Polygon\",\"coordinates\":[" + ring + "]}";
            string parentJson = parent == null ? "" : ",\"parent\":\"" + parent + "\"";
            return "{\"type\":\"Feature\",\"properties\":{\"id\":\"" + id + "\"" + parentJson + ",\"name\":\"" + name +
                   "\",\"urls\":{\"pbf\":\"" + pbf + "\",\"history\":\"https://osm-internal.example/x\"}},\"geometry\":" + geometry + "}";
        }

        const string Base = "https://extracts.test/";

        static string Index() =>
            "{\"type\":\"FeatureCollection\",\"features\":[" + string.Join(",",
                Feature("europe", null, "Europe", Base + "europe-latest.osm.pbf", -30, 30, 50, 75, true),
                Feature("portugal", "europe", "Portugal", Base + "europe/portugal-latest.osm.pbf", -10, 36.8, -7.0, 42.2),
                Feature("spain", "europe", "Spain", Base + "europe/spain-latest.osm.pbf", -9.5, 35.9, 4.5, 43.9),
                Feature("nowhere", "europe", "No file", "ftp://extracts.test/x.pbf", -9.5, 38.0, -8.5, 39.0)) + "]}";

        [Test]
        public void TheSmallestRegionHoldingTheMapIsChosen()
        {
            List<GeofabrikRegion> regions = GeofabrikIndex.Parse(Index());
            Assert.That(regions.Select(r => r.Id), Is.EqualTo(new[] { "europe", "portugal", "spain" }), "a region whose file is not on the web is left out");
            Assert.That(regions[1].Parent, Is.EqualTo("europe"));

            Assert.That(GeofabrikIndex.Choose(regions, West, South, East, North).Select(r => r.Id), Is.EqualTo(new[] { "portugal" }));
            Assert.That(GeofabrikIndex.Choose(regions, -7.3, 38.8, -6.7, 38.9).Select(r => r.Id), Is.EqualTo(new[] { "portugal", "spain" }),
                "a map across a border takes both countries, not the continent");
            Assert.That(GeofabrikIndex.Choose(regions, -20.1, 38.0, -20.0, 38.1).Select(r => r.Id), Is.EqualTo(new[] { "europe" }));
            Assert.That(GeofabrikIndex.Choose(regions, -150, 0, -149.9, 0.1), Is.Empty);
        }

        [Test]
        public void AListThatIsNotOneIsRefused()
        {
            Assert.Throws<FormatException>(() => GeofabrikIndex.Parse("<html>Service unavailable</html>"));
            Assert.Throws<FormatException>(() => GeofabrikIndex.Parse("{\"error\":\"no\"}"));
        }

        [Test]
        public void AFileNameIsMadeOnlyOfSafeCharacters()
        {
            Assert.That(GeofabrikIndex.FileName("portugal"), Is.EqualTo("portugal.osm.pbf"));
            Assert.That(GeofabrikIndex.FileName("../../evil"), Is.EqualTo("______evil.osm.pbf"));
            Assert.That(GeofabrikIndex.FileName("C:\\x"), Is.EqualTo("c__x.osm.pbf"));
            Assert.That(GeofabrikIndex.FileName(""), Is.EqualTo("region.osm.pbf"));
        }

        [Test]
        public void TheChecksumFileIsRead()
        {
            Assert.That(GeofabrikIndex.Md5Of("0123456789abcdef0123456789ABCDEF  portugal-latest.osm.pbf\n"), Is.EqualTo("0123456789abcdef0123456789abcdef"));
            Assert.That(GeofabrikIndex.Md5Of("<html>"), Is.Null);
            Assert.That(GeofabrikIndex.Md5Of("0123456789abcdef0123456789abcdefXX"), Is.Null);
        }

        // ------------------------------------------------------------ the source, against a scripted web

        const string PortugalPbf = Base + "europe/portugal-latest.osm.pbf";

        /// <summary>A web that serves files from memory and follows <see cref="IFileDownload"/>'s rules for carrying on.</summary>
        sealed class ScriptedWeb : IFileDownload
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public readonly Dictionary<string, int> Statuses = new Dictionary<string, int>();
            public readonly List<(string url, long from)> Calls = new List<(string, long)>();

            /// <summary>When set, the next download of this address stops after this many bytes.</summary>
            public string CutUrl;
            public long CutAfter;

            public string Validator = "\"v1\"";

            public DownloadResult Fetch(string url, string path, bool resume, long maxBytes, Action<long, long> progress, CancellationToken cancel)
            {
                string validatorPath = path + ".validator";
                long from = resume && File.Exists(path) && File.Exists(validatorPath) && File.ReadAllText(validatorPath) == Validator ? new FileInfo(path).Length : 0;
                Calls.Add((url, from));
                if (Statuses.TryGetValue(url, out int status)) return new DownloadResult { Status = status };
                if (!Files.TryGetValue(url, out byte[] body)) return new DownloadResult { Status = 404 };
                if (body.Length > maxBytes) return new DownloadResult { Status = 200, TooLarge = true };
                if (resume) File.WriteAllText(validatorPath, Validator);
                using (var file = new FileStream(path, from > 0 ? FileMode.Append : FileMode.Create))
                {
                    long end = body.Length;
                    if (CutUrl == url)
                    {
                        end = Math.Min(end, from + CutAfter);
                        CutUrl = null;
                        file.Write(body, (int)from, (int)(end - from));
                        throw new IOException(url + ": the connection was reset");
                    }

                    for (long at = from; at < end; at += 64)
                    {
                        int n = (int)Math.Min(64, end - at);
                        file.Write(body, (int)at, n);
                        progress?.Invoke(at + n, body.Length);
                    }
                }

                return new DownloadResult { Status = from > 0 ? 206 : 200, Length = body.Length };
            }
        }

        static string Md5Hex(byte[] bytes)
        {
            using MD5 md5 = MD5.Create();
            return string.Concat(md5.ComputeHash(bytes).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
        }

        ScriptedWeb Web(out byte[] pbf)
        {
            pbf = Lisbon().Bytes();
            var web = new ScriptedWeb();
            web.Files[MapServices.DefaultExtractIndex] = Encoding.UTF8.GetBytes(Index());
            web.Files[PortugalPbf] = pbf;
            web.Files[PortugalPbf + ".md5"] = Encoding.ASCII.GetBytes(Md5Hex(pbf) + "  portugal-latest.osm.pbf\n");
            return web;
        }

        GeofabrikSource Source(ScriptedWeb web, DateTime? now = null) =>
            new GeofabrikSource(m_Folder, West, South, East, North, null, web, now.HasValue ? () => now.Value : (Func<DateTime>)null);

        string StreetQuery()
        {
            var tile = OsmStreetNetwork.Tiles(West, South, East, North)[0];
            return OsmStreetNetwork.StreetsAndRailsQuery(tile.west, tile.south, tile.east, tile.north);
        }

        string ExtractPath => Path.Combine(m_Folder, GeofabrikSource.FolderName, "portugal.osm.pbf");

        [Test]
        public void AMapIsBuiltFromTheRegionsFileDownloadedOnce()
        {
            ScriptedWeb web = Web(out byte[] pbf);
            GeofabrikSource source = Source(web);
            var said = new List<string>();
            source.Status += said.Add;
            string first = Path.Combine(m_Folder, "streets.osm");

            source.Fetch(StreetQuery(), first, CancellationToken.None);
            source.Fetch(WaterQuery, Path.Combine(m_Folder, "water.osm"), CancellationToken.None);

            Assert.That(DownloadChecks.OverpassFileProblem(first), Is.Null);
            Assert.That(File.Exists(first + ".part"), Is.False);
            Assert.That(web.Calls.Select(c => c.url), Is.EqualTo(new[] { MapServices.DefaultExtractIndex, PortugalPbf, PortugalPbf + ".md5" }),
                "the list, the region's file and its checksum, once; never an Overpass query");
            Assert.That(File.ReadAllBytes(ExtractPath), Is.EqualTo(pbf));
            Assert.That(said, Has.Some.StartsWith("Downloading OpenStreetMap data for Portugal ("), "download progress");
            Assert.That(said, Has.Some.StartsWith("Reading OpenStreetMap data"));

            // Another map of the area: nothing is downloaded.
            web.Calls.Clear();
            Source(web).Fetch(StreetQuery(), Path.Combine(m_Folder, "again.osm"), CancellationToken.None);
            Assert.That(web.Calls, Is.Empty);
        }

        string CutsFolder => Path.Combine(m_Folder, GeofabrikSource.FolderName, GeofabrikSource.CutsFolderName);

        [Test]
        public void ASecondBuildOfThePlaceReadsTheCutKept()
        {
            ScriptedWeb web = Web(out _);
            string first = Path.Combine(m_Folder, "first.osm");
            Source(web).Fetch(StreetQuery(), first, CancellationToken.None);
            Assert.That(Directory.GetFiles(CutsFolder, "cut-*.bin"), Has.Length.EqualTo(1), "the place's cut is kept");

            GeofabrikSource again = Source(web);
            var said = new List<string>();
            again.Status += said.Add;
            string second = Path.Combine(m_Folder, "second.osm");
            again.Fetch(StreetQuery(), second, CancellationToken.None);
            Assert.That(said, Has.Member("Reading the OpenStreetMap data kept for this place"));
            Assert.That(said, Has.No.Member("Reading OpenStreetMap data"), "the region's file is not cut again");
            Assert.That(File.ReadAllText(second), Is.EqualTo(File.ReadAllText(first)));
        }

        [Test]
        public void ARegionsFileDownloadedAgainIsCutAgain()
        {
            ScriptedWeb web = Web(out _);
            Source(web).Fetch(StreetQuery(), Path.Combine(m_Folder, "a.osm"), CancellationToken.None);
            File.SetLastWriteTimeUtc(ExtractPath, File.GetLastWriteTimeUtc(ExtractPath).AddMinutes(-5));

            GeofabrikSource again = Source(web);
            var said = new List<string>();
            again.Status += said.Add;
            again.Fetch(StreetQuery(), Path.Combine(m_Folder, "b.osm"), CancellationToken.None);
            Assert.That(said, Has.Member("Reading OpenStreetMap data"));
            Assert.That(Directory.GetFiles(CutsFolder, "cut-*.bin"), Has.Length.EqualTo(1), "one cut per place, replaced");
        }

        [Test]
        public void ADamagedCutIsCutAgain()
        {
            ScriptedWeb web = Web(out _);
            string first = Path.Combine(m_Folder, "a.osm");
            Source(web).Fetch(StreetQuery(), first, CancellationToken.None);
            string cut = Directory.GetFiles(CutsFolder, "cut-*.bin").Single();
            byte[] bytes = File.ReadAllBytes(cut);
            bytes[bytes.Length / 2] ^= 0x55;
            File.WriteAllBytes(cut, bytes);

            string second = Path.Combine(m_Folder, "b.osm");
            Source(web).Fetch(StreetQuery(), second, CancellationToken.None);
            Assert.That(File.ReadAllText(second), Is.EqualTo(File.ReadAllText(first)));
        }

        [Test]
        public void ACutNotUsedForAMonthIsDropped()
        {
            ScriptedWeb web = Web(out _);
            var now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
            Directory.CreateDirectory(CutsFolder);
            string old = Path.Combine(CutsFolder, "cut-0123456789abcdef.bin");
            File.WriteAllText(old, "an old place");
            File.SetLastWriteTimeUtc(old, now.AddDays(-40));
            Source(web, now).Fetch(StreetQuery(), Path.Combine(m_Folder, "a.osm"), CancellationToken.None);
            Assert.That(File.Exists(old), Is.False);
            Assert.That(Directory.GetFiles(CutsFolder, "cut-*.bin"), Has.Length.EqualTo(1));
        }

        [Test]
        public void ADownloadCutShortCarriesOnWhereItStopped()
        {
            ScriptedWeb web = Web(out byte[] pbf);
            web.CutUrl = PortugalPbf;
            web.CutAfter = pbf.Length / 2;

            var e = Assert.Throws<GeofabrikUnavailableException>(() => Source(web).Fetch(StreetQuery(), Path.Combine(m_Folder, "a.osm"), CancellationToken.None));
            Assert.That(e, Is.InstanceOf<OverpassUnavailableException>(), "the build stops, as when every server refuses");
            Assert.That(File.Exists(ExtractPath), Is.False);
            Assert.That(new FileInfo(ExtractPath + ".part").Length, Is.EqualTo(pbf.Length / 2), "what arrived is kept");

            web.Calls.Clear();
            Source(web).Fetch(StreetQuery(), Path.Combine(m_Folder, "a.osm"), CancellationToken.None);
            Assert.That(web.Calls.First(c => c.url == PortugalPbf).from, Is.EqualTo(pbf.Length / 2), "asked only for the rest");
            Assert.That(File.ReadAllBytes(ExtractPath), Is.EqualTo(pbf));
            Assert.That(File.Exists(ExtractPath + ".part"), Is.False);
        }

        [Test]
        public void ADownloadWhoseChecksumDiffersIsNotKept()
        {
            ScriptedWeb web = Web(out _);
            web.Files[PortugalPbf + ".md5"] = Encoding.ASCII.GetBytes(new string('0', 32) + "  portugal-latest.osm.pbf\n");

            Assert.Throws<GeofabrikUnavailableException>(() => Source(web).Fetch(StreetQuery(), Path.Combine(m_Folder, "a.osm"), CancellationToken.None));
            Assert.That(File.Exists(ExtractPath), Is.False);
            Assert.That(File.Exists(ExtractPath + ".part"), Is.False, "not carried on from next time either");
        }

        [Test]
        public void WhenNothingCanBeDownloadedThePlayerIsToldPlainly()
        {
            ScriptedWeb web = Web(out _);
            web.Statuses[MapServices.DefaultExtractIndex] = 503;
            string path = Path.Combine(m_Folder, "a.osm");

            var e = Assert.Throws<GeofabrikUnavailableException>(() => Source(web).Fetch(StreetQuery(), path, CancellationToken.None));
            Assert.That(e.Message, Does.StartWith("The OpenStreetMap data for this place could not be downloaded"));
            Assert.That(e.Message, Does.Contain("Check the internet connection"));
            Assert.That(e.Detail, Does.Contain("503"));
            Assert.That(File.Exists(path), Is.False);

            web.Statuses.Clear();
            web.Statuses[PortugalPbf] = 404;
            e = Assert.Throws<GeofabrikUnavailableException>(() => Source(web).Fetch(StreetQuery(), path, CancellationToken.None));
            Assert.That(e.Detail, Does.Contain("Portugal").And.Contain("404"));
        }

        [Test]
        public void AnOldFileServesWhenANewOneCannotBeHad()
        {
            ScriptedWeb web = Web(out _);
            var now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
            Source(web, now).Fetch(StreetQuery(), Path.Combine(m_Folder, "a.osm"), CancellationToken.None);

            // Two months on, Geofabrik cannot be reached.
            DateTime later = now.AddDays(60);
            File.SetLastWriteTimeUtc(ExtractPath, now);
            File.SetLastWriteTimeUtc(Path.Combine(m_Folder, GeofabrikSource.FolderName, GeofabrikSource.IndexFileName), now);
            web.Statuses[MapServices.DefaultExtractIndex] = 503;
            web.Statuses[PortugalPbf] = 503;
            GeofabrikSource source = Source(web, later);
            var said = new List<string>();
            source.Status += said.Add;

            source.Fetch(StreetQuery(), Path.Combine(m_Folder, "b.osm"), CancellationToken.None);
            Assert.That(File.Exists(Path.Combine(m_Folder, "b.osm")), Is.True);
            Assert.That(said, Has.Member("Using the OpenStreetMap data of Portugal downloaded before"));
        }

        [Test]
        public void ADamagedFileIsDeletedToBeDownloadedAgain()
        {
            ScriptedWeb web = Web(out _);
            Source(web).Fetch(StreetQuery(), Path.Combine(m_Folder, "a.osm"), CancellationToken.None);
            byte[] damaged = File.ReadAllBytes(ExtractPath);
            Array.Resize(ref damaged, damaged.Length - 9);
            File.WriteAllBytes(ExtractPath, damaged);

            Assert.Throws<GeofabrikUnavailableException>(() => Source(web).Fetch(StreetQuery(), Path.Combine(m_Folder, "b.osm"), CancellationToken.None));
            Assert.That(File.Exists(ExtractPath), Is.False);
        }

        [Test]
        public void ARegionTooLargeIsNotDownloaded()
        {
            ScriptedWeb web = Web(out _);
            var source = new GeofabrikSource(m_Folder, West, South, East, North, null, new Capped(web), null);
            var e = Assert.Throws<GeofabrikUnavailableException>(() => source.Fetch(StreetQuery(), Path.Combine(m_Folder, "a.osm"), CancellationToken.None));
            Assert.That(e.Detail, Does.Contain("larger than"));
        }

        /// <summary>Answers a region's file as larger than allowed.</summary>
        sealed class Capped : IFileDownload
        {
            readonly ScriptedWeb m_Web;

            public Capped(ScriptedWeb web) => m_Web = web;

            public DownloadResult Fetch(string url, string path, bool resume, long maxBytes, Action<long, long> progress, CancellationToken cancel) =>
                url == PortugalPbf ? new DownloadResult { Status = 200, TooLarge = true } : m_Web.Fetch(url, path, resume, maxBytes, progress, cancel);
        }

        // ------------------------------------------------------------ the game's download against a fake server

        [Test]
        public void TheGamesDownloadSendsItsUserAgentAndCarriesOn()
        {
            byte[] body = new byte[300_000];
            new Random(5).NextBytes(body);
            using var server = new RangeServer(body, "\"abc\"");
            string path = Path.Combine(m_Folder, "x.pbf");
            var progress = new List<long>();

            DownloadResult whole = ResumableDownload.Shared.Fetch(server.Url + "/x.pbf", path, true, 10_000_000, (done, total) => progress.Add(total), CancellationToken.None);
            Assert.That(whole.Status, Is.EqualTo(200));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(body));
            Assert.That(server.Agents, Has.All.StartsWith("OpenSquare/"));
            Assert.That(File.ReadAllText(path + ".validator"), Is.EqualTo("\"abc\""));
            Assert.That(progress, Has.All.EqualTo(body.Length));

            // Interrupted half-way: only the rest is asked for, while the file has not changed.
            byte[] half = body.Take(body.Length / 2).ToArray();
            File.WriteAllBytes(path, half);
            DownloadResult rest = ResumableDownload.Shared.Fetch(server.Url + "/x.pbf", path, true, 10_000_000, null, CancellationToken.None);
            Assert.That(rest.Status, Is.EqualTo(206));
            Assert.That(server.Ranges.Last(), Is.EqualTo("bytes=" + half.Length + "-"));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(body));

            // The file changed on the server meanwhile: it starts again, not a patchwork of two files.
            File.WriteAllBytes(path, half);
            server.ETag = "\"def\"";
            DownloadResult again = ResumableDownload.Shared.Fetch(server.Url + "/x.pbf", path, true, 10_000_000, null, CancellationToken.None);
            Assert.That(again.Status, Is.EqualTo(200));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(body));

            // Too large for the limit: refused, nothing written.
            string other = Path.Combine(m_Folder, "y.pbf");
            DownloadResult big = ResumableDownload.Shared.Fetch(server.Url + "/x.pbf", other, false, 1000, null, CancellationToken.None);
            Assert.That(big.TooLarge, Is.True);
            Assert.That(File.Exists(other), Is.False);
        }

        /// <summary>A small HTTP/1.1 server on this machine's loopback that answers Range and If-Range, one connection at a time.</summary>
        sealed class RangeServer : IDisposable
        {
            readonly TcpListener m_Listener;
            readonly byte[] m_Body;
            public volatile string ETag;
            public readonly ConcurrentQueue<string> Agents = new ConcurrentQueue<string>();
            public readonly ConcurrentQueue<string> Ranges = new ConcurrentQueue<string>();

            public RangeServer(byte[] body, string etag)
            {
                m_Body = body;
                ETag = etag;
                m_Listener = new TcpListener(IPAddress.Loopback, 0);
                m_Listener.Start();
                new Thread(Serve) { IsBackground = true, Name = "Fake Geofabrik" }.Start();
            }

            public string Url => "http://127.0.0.1:" + ((IPEndPoint)m_Listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);

            public void Dispose() => m_Listener.Stop();

            void Serve()
            {
                while (true)
                {
                    TcpClient client;
                    try
                    {
                        client = m_Listener.AcceptTcpClient();
                    }
                    catch (Exception)
                    {
                        return;
                    }

                    using (client)
                    {
                        try
                        {
                            Handle(client.GetStream());
                        }
                        catch (IOException)
                        {
                        }
                    }
                }
            }

            void Handle(NetworkStream stream)
            {
                var head = new List<byte>();
                while (true)
                {
                    int b = stream.ReadByte();
                    if (b < 0) return;
                    head.Add((byte)b);
                    int n = head.Count;
                    if (n >= 4 && head[n - 4] == '\r' && head[n - 3] == '\n' && head[n - 2] == '\r' && head[n - 1] == '\n') break;
                }

                string range = null, ifRange = null;
                foreach (string line in Encoding.ASCII.GetString(head.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None))
                {
                    int colon = line.IndexOf(':');
                    if (colon <= 0) continue;
                    string name = line.Substring(0, colon).Trim(), value = line.Substring(colon + 1).Trim();
                    if (name.Equals("User-Agent", StringComparison.OrdinalIgnoreCase)) Agents.Enqueue(value);
                    if (name.Equals("Range", StringComparison.OrdinalIgnoreCase)) range = value;
                    if (name.Equals("If-Range", StringComparison.OrdinalIgnoreCase)) ifRange = value;
                }

                long from = 0;
                if (range != null)
                {
                    Ranges.Enqueue(range);
                    if (ifRange == ETag) from = long.Parse(range.Substring(6).TrimEnd('-'), CultureInfo.InvariantCulture);
                }

                var response = new StringBuilder();
                if (from > 0)
                {
                    response.Append("HTTP/1.1 206 Partial Content\r\n");
                    response.Append("Content-Range: bytes ").Append(from).Append('-').Append(m_Body.Length - 1).Append('/').Append(m_Body.Length).Append("\r\n");
                }
                else
                {
                    response.Append("HTTP/1.1 200 OK\r\n");
                }

                response.Append("ETag: ").Append(ETag).Append("\r\n");
                response.Append("Content-Type: application/octet-stream\r\n");
                response.Append("Content-Length: ").Append(m_Body.Length - from).Append("\r\n");
                response.Append("Connection: close\r\n\r\n");
                byte[] h = Encoding.ASCII.GetBytes(response.ToString());
                stream.Write(h, 0, h.Length);
                stream.Write(m_Body, (int)from, (int)(m_Body.Length - from));
                stream.Flush();
            }
        }
    }
}
