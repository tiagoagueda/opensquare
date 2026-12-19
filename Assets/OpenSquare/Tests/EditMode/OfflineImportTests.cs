using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The developer switches of a map import (issue #1239): <c>-osoffline</c> refuses every download
    /// path with one message naming what was wanted, <c>-osextract</c> answers every query from one
    /// file with no list of regions and no age check, and <c>-osrealmaphighways</c> keeps only some
    /// road classes, in the query and again when cached squares are read. Against scripted webs that count
    /// their calls and a small file a test helper writes: nothing is ever downloaded.
    /// </summary>
    public class OfflineImportTests
    {
        const double West = -9.16, South = 38.70, East = -9.14, North = 38.72;
        const string Base = "https://extracts.test/";
        const string PortugalPbf = Base + "europe/portugal-latest.osm.pbf";

        string m_Folder;

        [SetUp]
        public void SetUp()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "opensquare-offline-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
            MapServices.UseDefaults();
        }

        [TearDown]
        public void TearDown()
        {
            MapServices.UseDefaults();
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        /// <summary>A web that only counts: any call to it is a download, which no test here may make.</summary>
        sealed class CountingWeb : IFileDownload
        {
            public readonly List<string> Calls = new List<string>();

            public DownloadResult Fetch(string url, string path, bool resume, long maxBytes, Action<long, long> progress, CancellationToken cancel)
            {
                Calls.Add(url);
                return new DownloadResult { Status = 404 };
            }
        }

        sealed class CountingHttp : IHttpTransport
        {
            public readonly List<string> Calls = new List<string>();

            public HttpAnswer Send(string url, string postData, string bodyPath, int timeoutSeconds, long maxBytes, CancellationToken cancel)
            {
                Calls.Add(url);
                return new HttpAnswer { Status = 503 };
            }
        }

        static OsmPbfFixture Region() => new OsmPbfFixture()
            .Node(1, 38.705, -9.155, "highway=traffic_signals")
            .Node(2, 38.706, -9.152)
            .Node(3, 38.707, -9.153)
            .Node(4, 38.708, -9.150)
            .Node(5, 38.709, -9.152)
            .Node(6, 38.710, -9.151)
            .Way(10, new long[] { 1, 2, 3 }, "highway=residential", "name=Rua Augusta")
            .Way(11, new long[] { 2, 3 }, "railway=rail")
            .Way(12, new long[] { 1, 4 }, "highway=motorway", "lanes=2")
            .Way(13, new long[] { 4, 5 }, "highway=motorway_link")
            .Way(14, new long[] { 5, 6 }, "highway=trunk")
            .Way(15, new long[] { 3, 6 }, "highway=primary");

        const string Box = "(38.69,-9.17,38.73,-9.13)";

        static string Index() =>
            "{\"type\":\"FeatureCollection\",\"features\":[{\"type\":\"Feature\",\"properties\":{\"id\":\"portugal\",\"parent\":\"europe\",\"name\":\"Portugal\"," +
            "\"urls\":{\"pbf\":\"" + PortugalPbf + "\"}},\"geometry\":{\"type\":\"Polygon\",\"coordinates\":[[[-10,36.8],[-7,36.8],[-7,42.2],[-10,42.2],[-10,36.8]]]}}]}";

        static (double west, double south, double east, double north) Tile() => OsmStreetNetwork.Tiles(West, South, East, North)[0];

        static string StreetQuery(RealMapHighways highways = null)
        {
            var t = Tile();
            return OsmStreetNetwork.StreetsAndRailsQuery(t.west, t.south, t.east, t.north, highways);
        }

        static RealMapHighways Highways(string list)
        {
            Assert.That(RealMapHighways.TryParse(list, out RealMapHighways h, out string error), Is.True, error);
            return h;
        }

        static long[] WayIds(string file) =>
            XDocument.Load(file).Root.Elements("way").Select(e => long.Parse(e.Attribute("id").Value, CultureInfo.InvariantCulture)).OrderBy(i => i).ToArray();

        // ------------------------------------------------------------ the switch and each refusal path

        [Test]
        public void OnlineNothingIsRefusedAndNothingCounted()
        {
            Assert.That(OfflineMode.Enabled, Is.False);
            Assert.DoesNotThrow(() => OfflineMode.ThrowIfOffline("https://x.test/"));
            Assert.That(OfflineMode.TryRefuse("https://x.test/", out string message), Is.False);
            Assert.That(message, Is.Null);
            Assert.That(OfflineMode.Refusals, Is.Zero);
        }

        [Test]
        public void ARefusalNamesWhatWasWantedInOneLine()
        {
            OfflineMode.Use(true);
            OfflineRefusedException e = Assert.Throws<OfflineRefusedException>(() => OfflineMode.ThrowIfOffline("https://x.test/a.tif"));
            Assert.That(e.Message, Is.EqualTo("-osoffline: not downloading https://x.test/a.tif"));
            Assert.That(e.Wanted, Is.EqualTo("https://x.test/a.tif"));
            Assert.That(e, Is.InstanceOf<IOException>(), "a part of a build that cannot be had is lost like a failed download");
            Assert.That(e, Is.Not.InstanceOf<OverpassUnavailableException>(), "and does not stop the whole build");
            Assert.That(OfflineMode.TryRefuse("the tile", out string line), Is.True);
            Assert.That(line, Does.Contain("the tile"));
            Assert.That(OfflineMode.Refusals, Is.EqualTo(2));
            OfflineMode.Use(false);
            Assert.That(OfflineMode.Refusals, Is.Zero, "turning it off counts from none");
        }

        [Test]
        public void TheSystemHttpPathRefusesBeforeAnyConnection()
        {
            OfflineMode.Use(true);
            string body = Path.Combine(m_Folder, "body");
            // An address nothing listens on: were the refusal missing, the test would fail on a refused connection, not reach a server.
            OfflineRefusedException e = Assert.Throws<OfflineRefusedException>(() =>
                SystemHttp.Shared.Send("http://127.0.0.1:1/tile.tif", null, body, 5, 1024, CancellationToken.None));
            Assert.That(e.Message, Does.Contain("http://127.0.0.1:1/tile.tif"));
            Assert.Throws<OfflineRefusedException>(() => new SystemHttp(false).Send("http://127.0.0.1:1/q", "data=x", body, 5, 1024, CancellationToken.None));
            Assert.That(File.Exists(body), Is.False);
        }

        [Test]
        public void TheLargeFilePathRefusesBeforeAnyConnection()
        {
            OfflineMode.Use(true);
            string file = Path.Combine(m_Folder, "region.osm.pbf");
            Assert.Throws<OfflineRefusedException>(() =>
                ResumableDownload.Shared.Fetch("http://127.0.0.1:1/portugal.osm.pbf", file, true, 1024, null, CancellationToken.None));
            Assert.That(File.Exists(file), Is.False);
        }

        [Test]
        public void TheOverpassPathRefusesWithoutAskingEvenAStatusPage()
        {
            OfflineMode.Use(true);
            var http = new CountingHttp();
            var client = new OverpassClient(new[] { "https://overpass.test/api/interpreter" }, http);
            string path = Path.Combine(m_Folder, "answer.osm");
            OfflineRefusedException e = Assert.Throws<OfflineRefusedException>(() => client.Fetch(StreetQuery(), path, CancellationToken.None));
            Assert.That(e.Message, Does.Contain("overpass.test"));
            Assert.That(http.Calls, Is.Empty);
            Assert.That(File.Exists(path), Is.False);
        }

        [Test]
        public void ASquareMissingFromTheCacheIsARefusalNotAnExtractDownload()
        {
            // The 18 Dec 2026 test: one tile column was missing and the game began on the country's whole extract.
            OfflineMode.Use(true);
            var web = new CountingWeb();
            var source = new GeofabrikSource(m_Folder, West, South, East, North, null, web);
            string path = Path.Combine(m_Folder, "square.osm");
            OfflineRefusedException e = Assert.Throws<OfflineRefusedException>(() => source.Fetch(StreetQuery(), path, CancellationToken.None));
            Assert.That(e.Message, Does.Contain(MapServices.DefaultExtractIndex));
            Assert.That(web.Calls, Is.Empty);
            Assert.That(File.Exists(path), Is.False);
            Assert.That(OfflineMode.Refusals, Is.EqualTo(1));
        }

        [Test]
        public void AKeptExtractServesOfflineWhateverItsAgeAndAnotherIsRefusedByName()
        {
            string folder = Path.Combine(m_Folder, GeofabrikSource.FolderName);
            Directory.CreateDirectory(folder);
            string index = Path.Combine(folder, GeofabrikSource.IndexFileName);
            File.WriteAllText(index, Index());
            Region().Write(Path.Combine(folder, "portugal.osm.pbf"));
            DateTime old = DateTime.UtcNow.AddDays(-200);
            File.SetLastWriteTimeUtc(index, old);
            File.SetLastWriteTimeUtc(Path.Combine(folder, "portugal.osm.pbf"), old);
            OfflineMode.Use(true);
            var web = new CountingWeb();
            var source = new GeofabrikSource(m_Folder, West, South, East, North, null, web);
            string path = Path.Combine(m_Folder, "square.osm");
            source.Fetch(StreetQuery(), path, CancellationToken.None);
            Assert.That(WayIds(path), Does.Contain(10L));
            Assert.That(web.Calls, Is.Empty, "no list, no file, no checksum");

            // A map beyond the kept country: no region holds it, so there is nothing to download either.
            var far = new GeofabrikSource(m_Folder, 100.0, 10.0, 100.02, 10.02, null, web);
            Assert.Throws<GeofabrikUnavailableException>(() => far.Fetch(OsmStreetNetwork.StreetsAndRailsQuery(100.0, 10.0, 100.05, 10.05), Path.Combine(m_Folder, "far.osm"), CancellationToken.None));
            Assert.That(web.Calls, Is.Empty);
        }

        [Test]
        public void ARegionFileMissingOfflineIsRefusedNamingItsAddress()
        {
            string folder = Path.Combine(m_Folder, GeofabrikSource.FolderName);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, GeofabrikSource.IndexFileName), Index());
            OfflineMode.Use(true);
            var web = new CountingWeb();
            var source = new GeofabrikSource(m_Folder, West, South, East, North, null, web);
            OfflineRefusedException e = Assert.Throws<OfflineRefusedException>(() => source.Fetch(StreetQuery(), Path.Combine(m_Folder, "square.osm"), CancellationToken.None));
            Assert.That(e.Message, Does.Contain(PortugalPbf));
            Assert.That(web.Calls, Is.Empty);
        }

        // ------------------------------------------------------------ -osextract

        [Test]
        public void AGivenExtractAnswersEveryQueryWithNoListNoDownloadAndNoAgeCheck()
        {
            string pbf = Region().Write(Path.Combine(m_Folder, "given.osm.pbf"));
            File.SetLastWriteTimeUtc(pbf, DateTime.UtcNow.AddDays(-900));
            var web = new CountingWeb();
            var source = new GeofabrikSource(Path.Combine(m_Folder, "cache"), West, South, East, North, null, web, null, pbf);
            string path = Path.Combine(m_Folder, "square.osm");
            source.Fetch(StreetQuery(), path, CancellationToken.None);
            Assert.That(WayIds(path), Is.EqualTo(new long[] { 10, 11, 12, 13, 14, 15 }));
            Assert.That(web.Calls, Is.Empty);
            Assert.That(File.Exists(Path.Combine(m_Folder, "cache", GeofabrikSource.FolderName, GeofabrikSource.IndexFileName)), Is.False, "no list of regions was read or kept");
            Assert.That(Directory.GetFiles(Path.Combine(m_Folder, "cache", GeofabrikSource.FolderName, GeofabrikSource.CutsFolderName)), Has.Length.EqualTo(1), "its cut is kept as for a downloaded region");
        }

        [Test]
        public void AGivenExtractAlsoServesOffline()
        {
            string pbf = Region().Write(Path.Combine(m_Folder, "given.osm.pbf"));
            OfflineMode.Use(true);
            var source = new GeofabrikSource(Path.Combine(m_Folder, "cache"), West, South, East, North, null, new CountingWeb(), null, pbf);
            string path = Path.Combine(m_Folder, "square.osm");
            source.Fetch(StreetQuery(), path, CancellationToken.None);
            Assert.That(WayIds(path), Does.Contain(12L));
            Assert.That(OfflineMode.Refusals, Is.Zero, "reading a local file is not a download");
        }

        [Test]
        public void ABoxBeyondTheCutIsCutAgainFromTheGivenFile()
        {
            string pbf = Region().Write(Path.Combine(m_Folder, "given.osm.pbf"));
            var web = new CountingWeb();
            var source = new GeofabrikSource(Path.Combine(m_Folder, "cache"), West, South, East, North, null, web, null, pbf);
            source.Fetch(StreetQuery(), Path.Combine(m_Folder, "a.osm"), CancellationToken.None);
            source.Fetch(OsmStreetNetwork.StreetsAndRailsQuery(-9.15, 38.70, -9.10, 38.75), Path.Combine(m_Folder, "b.osm"), CancellationToken.None);
            Assert.That(web.Calls, Is.Empty);
            Assert.That(WayIds(Path.Combine(m_Folder, "b.osm")), Is.EqualTo(new long[] { 12, 13 }), "the square east of the first: only what reaches into it");
        }

        [Test]
        public void AGivenExtractThatIsNotThereStopsWithItsPath()
        {
            string gone = Path.Combine(m_Folder, "gone.osm.pbf");
            var source = new GeofabrikSource(Path.Combine(m_Folder, "cache"), West, South, East, North, null, new CountingWeb(), null, gone);
            GeofabrikUnavailableException e = Assert.Throws<GeofabrikUnavailableException>(() => source.Fetch(StreetQuery(), Path.Combine(m_Folder, "a.osm"), CancellationToken.None));
            Assert.That(e.Detail, Does.Contain("gone.osm.pbf"));
        }

        [Test]
        public void TheGivenExtractIsWhatTheGameBuildsItsSourceFrom()
        {
            string pbf = Region().Write(Path.Combine(m_Folder, "given.osm.pbf"));
            Assert.That(MapServices.UseImportSwitches(false, pbf, null, out string error), Is.True, error);
            Assert.That(MapServices.ExtractFile, Is.EqualTo(pbf));
            MapServices.UseExtracts(null, true); // even settings that ask for Overpass: the file is what answers
            IOsmSource source = MapServices.OsmSourceFor(Path.Combine(m_Folder, "cache"), West, South, East, North);
            Assert.That(source, Is.InstanceOf<GeofabrikSource>());
            string path = Path.Combine(m_Folder, "square.osm");
            source.Fetch(StreetQuery(), path, CancellationToken.None);
            Assert.That(WayIds(path), Does.Contain(10L));
        }

        // ------------------------------------------------------------ -osrealmaphighways

        [Test]
        public void ClassesAreReadAndLinksFollowTheirClass()
        {
            RealMapHighways h = Highways(" Trunk, motorway ,motorway_link");
            Assert.That(h.ToString(), Is.EqualTo("motorway,trunk"));
            Assert.That(h.FileKey, Is.EqualTo("motorway-trunk"));
            Assert.That(h.Kinds, Is.EqualTo(new[] { "motorway", "trunk" }));
            Assert.That(h.QueryPattern, Is.EqualTo("motorway|motorway_link|trunk|trunk_link"));
            Assert.That(h.Keeps("motorway"), Is.True);
            Assert.That(h.Keeps("motorway_link"), Is.True);
            Assert.That(h.Keeps("trunk_link"), Is.True);
            Assert.That(h.Keeps("primary"), Is.False);
            Assert.That(h.Keeps("primary_link"), Is.False);
            Assert.That(h.Keeps("residential"), Is.False);
            Assert.That(h.Keeps(null), Is.False);
        }

        [Test]
        public void AWrongListIsRefusedWithItsReason()
        {
            Assert.That(RealMapHighways.TryParse("motorway,autobahn", out _, out string unknown), Is.False);
            Assert.That(unknown, Does.Contain("autobahn").And.Contain("known: motorway"));
            Assert.That(RealMapHighways.TryParse(" , ", out _, out string empty), Is.False);
            Assert.That(empty, Does.Contain("no road classes"));
            Assert.That(RealMapHighways.TryParse(null, out _, out _), Is.False);
        }

        [Test]
        public void TheQueryAsksForTheClassesOnlyAndTheOtherQueryIsUnchanged()
        {
            string filtered = StreetQuery(Highways("motorway,trunk"));
            Assert.That(filtered, Does.Contain("way[\"highway\"~\"^(motorway|motorway_link|trunk|trunk_link)$\"]" + Box.Replace("38.69", "38.7").Replace("-9.17", "-9.2").Replace("38.73", "38.75").Replace("-9.13", "-9.15")));
            Assert.That(filtered, Does.Not.Contain("residential"));
            Assert.That(filtered, Does.Not.Contain("railway"), "no rail in the list: no railway, switch, station or tram way is asked for (#1239)");
            Assert.That(StreetQuery(), Does.Contain("motorway|trunk|primary|secondary|tertiary|unclassified|residential"));
            Assert.That(StreetQuery(null), Is.EqualTo(StreetQuery()));
        }

        [Test]
        public void RailInTheListAsksForRailwaysAndHasAFileOfItsOwn()
        {
            RealMapHighways h = Highways("motorway,trunk,Rail");
            Assert.That(h.Rails, Is.True);
            Assert.That(h.ToString(), Is.EqualTo("motorway,trunk,rail"));
            Assert.That(h.FileKey, Is.EqualTo("motorway-trunk-rail"));
            Assert.That(h.Kinds, Is.EqualTo(new[] { "motorway", "trunk" }), "rail is no road class");
            Assert.That(h.Keeps("rail"), Is.False);
            Assert.That(h.Describe(), Is.EqualTo("motorway,trunk,rail (rails in)"));
            Assert.That(Highways("motorway,trunk").Rails, Is.False);
            Assert.That(Highways("motorway,trunk").Describe(), Is.EqualTo("motorway,trunk (no rails)"));
            string withRail = StreetQuery(h);
            Assert.That(withRail, Does.Contain("railway").And.Contain("light_rail").And.Contain("tram"));
            Assert.That(withRail, Does.Contain("motorway|motorway_link|trunk|trunk_link)$"));
            Assert.That(withRail, Does.Not.Contain("residential"));
            string noRail = StreetQuery(Highways("motorway,trunk"));
            Assert.That(noRail, Does.Not.Contain("light_rail").And.Not.Contain("tram").And.Not.Contain("switch"));
            Assert.That(OsmStreetNetwork.StreetsAndRailsFileName(-9.2, 38.7, h), Is.Not.EqualTo(OsmStreetNetwork.StreetsAndRailsFileName(-9.2, 38.7, Highways("motorway,trunk"))));
            Assert.That(RealMapHighways.TryParse("rail", out _, out string railOnly), Is.False);
            Assert.That(railOnly, Does.Contain("no road classes"));
        }

        [Test]
        public void ASquareAskedForWithAFilterHasAFileOfItsOwn()
        {
            string whole = OsmStreetNetwork.StreetsAndRailsFileName(-9.2, 38.7);
            string partial = OsmStreetNetwork.StreetsAndRailsFileName(-9.2, 38.7, Highways("motorway,trunk"));
            Assert.That(partial, Is.Not.EqualTo(whole));
            Assert.That(partial, Does.Contain("motorway-trunk"));
            Assert.That(OsmStreetNetwork.StreetsAndRailsFileName(-9.2, 38.7, null), Is.EqualTo(whole));
            Assert.That(OsmStreetNetwork.StreetsAndRailsFileName(-9.2, 38.7, Highways("trunk")), Is.Not.EqualTo(partial));
        }

        [Test]
        public void TheExtractAnswersAFilteredQueryWithThoseClassesAndTheRailways()
        {
            string pbf = Region().Write(Path.Combine(m_Folder, "given.osm.pbf"));
            var source = new GeofabrikSource(Path.Combine(m_Folder, "cache"), West, South, East, North, null, new CountingWeb(), null, pbf);
            string path = Path.Combine(m_Folder, "square.osm");
            source.Fetch(StreetQuery(Highways("motorway,trunk")), path, CancellationToken.None);
            Assert.That(WayIds(path), Is.EqualTo(new long[] { 12, 13, 14 }), "motorway, its link and trunk; no railway, residential or primary");

            string withRail = Path.Combine(m_Folder, "square-rail.osm");
            source.Fetch(StreetQuery(Highways("motorway,trunk,rail")), withRail, CancellationToken.None);
            Assert.That(WayIds(withRail), Is.EqualTo(new long[] { 11, 12, 13, 14 }), "with rail in the list the railway comes too");
        }

        static void WriteSquare(string path, params string[] ways)
        {
            File.WriteAllText(path, "<?xml version=\"1.0\"?><osm version=\"0.6\"><node id=\"1\" lat=\"38.7\" lon=\"-9.15\"><tag k=\"highway\" v=\"traffic_signals\"/></node>" +
                string.Concat(ways) + "</osm>");
        }

        static string Way(long id, params string[] tags) =>
            $"<way id=\"{id}\"><nd ref=\"1\" lat=\"38.7\" lon=\"-9.15\"/><nd ref=\"2\" lat=\"38.71\" lon=\"-9.14\"/>" +
            string.Concat(tags.Select(t => { string[] kv = t.Split('='); return $"<tag k=\"{kv[0]}\" v=\"{kv[1]}\"/>"; })) + "</way>";

        [Test]
        public void SquaresCachedWithEveryClassAreFilteredWhenMerged()
        {
            string a = Path.Combine(m_Folder, "a.osm"), b = Path.Combine(m_Folder, "b.osm"), merged = Path.Combine(m_Folder, "merged.osm");
            WriteSquare(a, Way(1, "highway=motorway"), Way(2, "highway=residential"), Way(3, "highway=motorway_link"), Way(4, "railway=rail"), Way(5, "highway=primary"));
            WriteSquare(b, Way(3, "highway=motorway_link"), Way(6, "highway=trunk", "bridge=yes"), Way(7, "highway=footway"));

            int kept = OsmStreetNetwork.Merge(new[] { a, b }, merged, Highways("motorway,trunk"));
            Assert.That(kept, Is.EqualTo(3));
            Assert.That(WayIds(merged), Is.EqualTo(new long[] { 1, 3, 6 }), "a way in two squares once; the railway and the other classes are gone");
            Assert.That(XDocument.Load(merged).Root.Elements("node").Count(), Is.EqualTo(1), "the node is kept");
            Assert.That(XDocument.Load(merged).Root.Elements("way").Single(w => (string)w.Attribute("id") == "6").Elements("tag").Count(), Is.EqualTo(2), "a kept way is whole");

            string railMerged = Path.Combine(m_Folder, "merged-rail.osm");
            Assert.That(OsmStreetNetwork.Merge(new[] { a, b }, railMerged, Highways("motorway,trunk,rail")), Is.EqualTo(4));
            Assert.That(WayIds(railMerged), Is.EqualTo(new long[] { 1, 3, 4, 6 }), "rail in the list: the railway stays");

            int all = OsmStreetNetwork.Merge(new[] { a, b }, Path.Combine(m_Folder, "all.osm"));
            Assert.That(all, Is.EqualTo(7));
        }

        [Test]
        public void ReadingSkipsOtherClassesWhateverTheFileHolds()
        {
            string square = Path.Combine(m_Folder, "square.osm");
            File.WriteAllText(square, "<osm><node id=\"1\" lat=\"38.700\" lon=\"-9.150\"/><node id=\"2\" lat=\"38.701\" lon=\"-9.150\"/><node id=\"3\" lat=\"38.702\" lon=\"-9.150\"/>" +
                "<way id=\"1\"><nd ref=\"1\"/><nd ref=\"2\"/><tag k=\"highway\" v=\"motorway\"/></way>" +
                "<way id=\"2\"><nd ref=\"2\"/><nd ref=\"3\"/><tag k=\"highway\" v=\"residential\"/></way></osm>");
            var min = new System.Numerics.Vector2(-5000, -5000);
            var max = new System.Numerics.Vector2(5000, 5000);
            OsmStreetNetwork everything = OsmStreetNetwork.Load(square, 38.7, -9.15, min, max, false);
            OsmStreetNetwork motorways = OsmStreetNetwork.Load(square, 38.7, -9.15, min, max, false, new OsmStreetOptions { Highways = Highways("motorway,trunk") });
            Assert.That(everything.Pieces.Select(p => p.Profile.Highway).Distinct().OrderBy(h => h), Is.EqualTo(new[] { "motorway", "residential" }));
            Assert.That(motorways.Pieces.Select(p => p.Profile.Highway).Distinct(), Is.EqualTo(new[] { "motorway" }));
        }

        [Test]
        public void ReadingLeavesRailwaysOutUnlessTheListNamesRail()
        {
            string square = Path.Combine(m_Folder, "rails.osm");
            File.WriteAllText(square, "<osm><node id=\"1\" lat=\"38.700\" lon=\"-9.150\"/><node id=\"2\" lat=\"38.701\" lon=\"-9.150\"/><node id=\"3\" lat=\"38.702\" lon=\"-9.150\"/>" +
                "<way id=\"1\"><nd ref=\"1\"/><nd ref=\"2\"/><tag k=\"highway\" v=\"motorway\"/></way>" +
                "<way id=\"2\"><nd ref=\"2\"/><nd ref=\"3\"/><tag k=\"railway\" v=\"rail\"/></way></osm>");
            var min = new System.Numerics.Vector2(-5000, -5000);
            var max = new System.Numerics.Vector2(5000, 5000);
            OsmStreetNetwork all = OsmStreetNetwork.Load(square, 38.7, -9.15, min, max, false);
            OsmStreetNetwork noRail = OsmStreetNetwork.Load(square, 38.7, -9.15, min, max, false, new OsmStreetOptions { Highways = Highways("motorway,trunk") });
            OsmStreetNetwork withRail = OsmStreetNetwork.Load(square, 38.7, -9.15, min, max, false, new OsmStreetOptions { Highways = Highways("motorway,trunk,rail") });
            Assert.That(all.Pieces.Count(p => p.Profile.Rail != null), Is.GreaterThan(0), "no switch: the railway is read");
            Assert.That(noRail.Pieces.Count(p => p.Profile.Rail != null), Is.Zero);
            Assert.That(noRail.Pieces, Is.Not.Empty, "the motorway is still read");
            Assert.That(withRail.Pieces.Count(p => p.Profile.Rail != null), Is.GreaterThan(0));

            var tags = new Dictionary<string, string> { ["railway"] = "rail" };
            Assert.That(OsmStreetNetwork.RailProfile(tags, new OsmStreetOptions { Highways = Highways("motorway") }), Is.Null);
            Assert.That(OsmStreetNetwork.RailProfile(tags, new OsmStreetOptions { Highways = Highways("motorway,rail") }), Is.Not.Null);
            Assert.That(OsmStreetNetwork.RailProfile(tags, new OsmStreetOptions()), Is.Not.Null);
        }

        [Test]
        public void TheDefaultOptionsFollowTheSwitch()
        {
            Assert.That(OsmStreetOptions.Default.Highways, Is.Null);
            Assert.That(MapServices.UseImportSwitches(false, null, "motorway", out string error), Is.True, error);
            var tags = new Dictionary<string, string> { ["highway"] = "residential" };
            Assert.That(OsmStreetTags.Read(tags), Is.Null);
            tags["highway"] = "motorway_link";
            Assert.That(OsmStreetTags.Read(tags), Is.Not.Null);
            tags["highway"] = "motorway";
            Assert.That(OsmStreetTags.Read(tags, false, new OsmStreetOptions()), Is.Not.Null, "options of their own say what they say");
            MapServices.UseDefaults();
            tags["highway"] = "residential";
            Assert.That(OsmStreetTags.Read(tags), Is.Not.Null, "back to every class");
        }

        // ------------------------------------------------------------ putting the switches in force

        [Test]
        public void TheSwitchesAreChangedTogetherOrNotAtAll()
        {
            string pbf = Region().Write(Path.Combine(m_Folder, "given.osm.pbf"));
            Assert.That(MapServices.UseImportSwitches(true, pbf, "motorway,trunk", out string error), Is.True, error);
            Assert.That(OfflineMode.Enabled, Is.True);
            Assert.That(MapServices.ExtractFile, Is.EqualTo(pbf));
            Assert.That(RealMapHighways.Current.ToString(), Is.EqualTo("motorway,trunk"));

            Assert.That(MapServices.UseImportSwitches(false, Path.Combine(m_Folder, "nothing.osm.pbf"), "primary", out error), Is.False);
            Assert.That(error, Does.StartWith("-osextract").And.Contain("nothing.osm.pbf"));
            Assert.That(OfflineMode.Enabled, Is.True, "a wrong switch changes nothing");
            Assert.That(RealMapHighways.Current.ToString(), Is.EqualTo("motorway,trunk"));

            Assert.That(MapServices.UseImportSwitches(false, null, "motorway,autobahn", out error), Is.False);
            Assert.That(error, Does.StartWith("-osrealmaphighways").And.Contain("autobahn"));
            Assert.That(MapServices.ExtractFile, Is.EqualTo(pbf));

            Assert.That(MapServices.UseImportSwitches(false, null, null, out error), Is.True);
            Assert.That(OfflineMode.Enabled, Is.False);
            Assert.That(MapServices.ExtractFile, Is.Null);
            Assert.That(RealMapHighways.Current, Is.Null);
        }
    }
}
