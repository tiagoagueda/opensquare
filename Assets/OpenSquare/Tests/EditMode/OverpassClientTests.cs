using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// Overpass downloads that notice being limited (issue #1082): HTTP 429
    /// and 504 are "busy", waited for as Retry-After or the server's
    /// /api/status says and not counted as failures; the wait is shown and
    /// can be cancelled; when every server refuses the build stops with
    /// OverpassUnavailableException; queries ask for the time and memory
    /// they need. Against scripted servers and a fake HTTP server on this
    /// machine, never the real ones.
    /// </summary>
    public class OverpassClientTests
    {
        const string A = "https://a.overpass.test/api/interpreter";
        const string B = "https://b.overpass.test/api/interpreter";
        const string Osm = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<osm version=\"0.6\" generator=\"Overpass API\">\n<way id=\"1\"/>\n</osm>\n";
        const string Query = "[timeout:90][maxsize:268435456];(way[\"highway\"](38.7,-9.2,38.8,-9.1););out geom;";

        string m_Folder;

        [SetUp]
        public void SetUp()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "opensquare-overpass-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        // ------------------------------------------------------------ status pages and headers

        [Test]
        public void TheStatusPageSaysWhenASlotIsFree()
        {
            Assert.That(OverpassStatus.WaitFrom("Connected as: 1\nCurrent time: 2026-12-12T10:00:00Z\nRate limit: 2\n2 slots available now.\nCurrently running queries (pid, space limit, time limit, start time):\n"),
                Is.EqualTo(TimeSpan.Zero));
            Assert.That(OverpassStatus.WaitFrom("Rate limit: 2\nSlot available after: 2026-12-12T10:00:41Z, in 41 seconds.\nSlot available after: 2026-12-12T10:01:20Z, in 80 seconds.\nCurrently running queries (pid, space limit, time limit, start time):\n"),
                Is.EqualTo(TimeSpan.FromSeconds(42)), "the soonest slot, and a second to spare");
            Assert.That(OverpassStatus.WaitFrom("Rate limit: 2\n1 slots available now.\nSlot available after: 2026-12-12T10:00:41Z, in 41 seconds.\n"), Is.EqualTo(TimeSpan.Zero));
            Assert.That(OverpassStatus.WaitFrom("Rate limit: 0\n"), Is.EqualTo(TimeSpan.Zero), "no limit");
            Assert.That(OverpassStatus.WaitFrom("Rate limit: 2\n0 slots available now.\nCurrently running queries\n"), Is.Null, "every slot running, no time given");
            Assert.That(OverpassStatus.WaitFrom("<html><body>Bad gateway</body></html>"), Is.Null);
            Assert.That(OverpassStatus.WaitFrom(null), Is.Null);
        }

        [Test]
        public void RetryAfterIsSecondsOrADate()
        {
            var now = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
            Assert.That(OverpassStatus.RetryAfter("40", now), Is.EqualTo(TimeSpan.FromSeconds(40)));
            Assert.That(OverpassStatus.RetryAfter(" 7 ", now), Is.EqualTo(TimeSpan.FromSeconds(7)));
            Assert.That(OverpassStatus.RetryAfter("Sat, 12 Dec 2026 10:01:00 GMT", now), Is.EqualTo(TimeSpan.FromSeconds(60)));
            Assert.That(OverpassStatus.RetryAfter("Sat, 12 Dec 2026 09:00:00 GMT", now), Is.EqualTo(TimeSpan.Zero), "a date gone by");
            Assert.That(OverpassStatus.RetryAfter("soon", now), Is.Null);
            Assert.That(OverpassStatus.RetryAfter("-5", now), Is.Null);
            Assert.That(OverpassStatus.RetryAfter(null, now), Is.Null);
        }

        [Test]
        public void TheLastAnswersHeaderCounts()
        {
            Assert.That(OverpassStatus.HeaderValue("HTTP/1.1 301 Moved\r\nRetry-After: 5\r\n\r\nHTTP/2 429\r\nretry-after: 40\r\n\r\n", "Retry-After"), Is.EqualTo("40"));
            Assert.That(OverpassStatus.HeaderValue("HTTP/1.1 301 Moved\r\nRetry-After: 5\r\n\r\nHTTP/2 200\r\ncontent-type: text/xml\r\n\r\n", "Retry-After"), Is.Null);
            Assert.That(OverpassStatus.HeaderValue(null, "Retry-After"), Is.Null);
        }

        [Test]
        public void TheStatusPageIsBesideTheInterpreter()
        {
            Assert.That(OverpassStatus.StatusUrl("https://overpass-api.de/api/interpreter"), Is.EqualTo("https://overpass-api.de/api/status"));
            Assert.That(OverpassStatus.StatusUrl("https://example.org/overpass/api/interpreter?x=1"), Is.EqualTo("https://example.org/overpass/api/status"));
            Assert.That(OverpassStatus.StatusUrl("https://example.org/query"), Is.Null);
        }

        // ------------------------------------------------------------ budgets

        [Test]
        public void QueriesAskForWhatTheyNeed()
        {
            var queries = new[]
            {
                OsmStreetNetwork.OverpassQuery(-9.2, 38.7, -9.15, 38.75),
                OsmStreetNetwork.RailOverpassQuery(-9.2, 38.7, -9.15, 38.75),
                OsmStreetNetwork.StreetsAndRailsQuery(-9.2, 38.7, -9.15, 38.75),
                OsmBuildings.OverpassQuery(-9.2, 38.7, -9.15, 38.75),
                RealPlots.OverpassQuery(-9.2, 38.7, -9.15, 38.75),
                OpenSquare.Core.Territory.AdminBoundaries.OverpassQuery(-9.3, 38.6, -9.0, 38.8, 38.72, -9.14),
                OpenSquare.Core.Transit.OsmTransitRoutes.OverpassQuery(-9.3, 38.6, -9.0, 38.8),
            };
            foreach (string q in queries)
            {
                Assert.That(q, Does.StartWith("[timeout:"), q);
                Assert.That(q, Does.Contain("[maxsize:"), q);
                Assert.That(OverpassBudget.SecondsOf(q), Is.LessThanOrEqualTo(OverpassBudget.AreaSeconds), q);
                Assert.That(OverpassBudget.BytesOf(q), Is.InRange(1L, OverpassBudget.AreaBytes), q);
            }

            Assert.That(OverpassBudget.SecondsOf(OsmBuildings.OverpassQuery(-9.2, 38.7, -9.15, 38.75)), Is.LessThan(300));
            Assert.That(OverpassBudget.TransferSeconds(Query), Is.EqualTo(90 + OverpassBudget.TransferMarginSeconds));
            Assert.That(OverpassBudget.SecondsOf("(way;);out;"), Is.EqualTo(OverpassBudget.DefaultSeconds));
        }

        [Test]
        public void StreetsAndRailwaysComeInOneQuery()
        {
            string q = OsmStreetNetwork.StreetsAndRailsQuery(-9.2, 38.7, -9.15, 38.75);
            Assert.That(q, Does.Contain("\"highway\"~").And.Contain("traffic_signals").And.Contain("\"railway\"=\"tram\""));
            Assert.That(q, Does.Contain("\"railway\"~\"^(rail|light_rail|subway|narrow_gauge)$\""));
            Assert.That(q, Does.EndWith(");out geom;"));
            string file = OsmStreetNetwork.StreetsAndRailsFileName(-9.2, 38.7);
            Assert.That(file, Is.Not.EqualTo(OsmStreetNetwork.TileFileName(-9.2, 38.7)));
            Assert.That(file, Is.Not.EqualTo(OsmStreetNetwork.RailTileFileName(-9.2, 38.7)));
        }

        [Test]
        public void ARaisedQueryAsksForDoubleUpToTheMost()
        {
            string raised = OverpassBudget.Raise(Query);
            Assert.That(OverpassBudget.SecondsOf(raised), Is.EqualTo(180));
            Assert.That(OverpassBudget.BytesOf(raised), Is.EqualTo(512 * OverpassBudget.MiB));
            string most = OverpassBudget.Header(OverpassBudget.MostSeconds, OverpassBudget.MostBytes) + "(way;);out;";
            Assert.That(OverpassBudget.Raise(most), Is.Null);
            Assert.That(OverpassBudget.Raise("(way;);out;"), Is.Null);
            Assert.That(OverpassBudget.RanOut("runtime error: Query timed out in \"query\" at line 1 after 91 seconds."), Is.True);
            Assert.That(OverpassBudget.RanOut("runtime error: Query run out of memory using about 256 MB of RAM."), Is.True);
            Assert.That(OverpassBudget.RanOut("an answer cut short (no </osm>)"), Is.False);
        }

        // ------------------------------------------------------------ the client against scripted servers

        [Test]
        public void A429WaitsAsRetryAfterSaysAndIsNotAFailure()
        {
            var time = new FakeTime();
            var web = new ScriptedServers(time);
            // More busy answers than failures allowed (MaxFailures), then the answer.
            web.Answer(A, Reply.Busy(429, "40"), Reply.Busy(429, "40"), Reply.Busy(429, "40"), Reply.Ok(Osm));
            var waits = new List<int>();
            OverpassClient client = Client(time, web, A);
            client.Waiting += waits.Add;
            string path = Path.Combine(m_Folder, "a.osm");

            client.Fetch(Query, path, CancellationToken.None);

            Assert.That(File.ReadAllText(path), Is.EqualTo(Osm));
            Assert.That(File.Exists(path + ".part"), Is.False);
            List<DateTime> posts = web.PostTimes(A);
            Assert.That(posts.Count, Is.EqualTo(4));
            for (int i = 1; i < posts.Count; i++)
            {
                Assert.That(posts[i] - posts[i - 1], Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(40)), "not asked again before Retry-After");
            }

            Assert.That(waits[0], Is.EqualTo(40), "the countdown starts at the server's wait");
            Assert.That(waits, Has.Member(1));
            Assert.That(waits[waits.Count - 1], Is.EqualTo(0), "and says when it is over");
        }

        [Test]
        public void TheStatusPageIsReadBeforeABatch()
        {
            var time = new FakeTime();
            var web = new ScriptedServers(time);
            web.StatusPages[OverpassStatus.StatusUrl(A)] = "Rate limit: 2\nSlot available after: 2026-12-12T10:00:12Z, in 12 seconds.\n";
            web.Answer(A, Reply.Ok(Osm));
            OverpassClient client = Client(time, web, A);
            DateTime start = time.Now;

            client.Fetch(Query, Path.Combine(m_Folder, "1.osm"), CancellationToken.None);
            Assert.That(web.PostTimes(A)[0] - start, Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(13)), "waited for the slot before asking");
            Assert.That(web.StatusReads, Is.EqualTo(1));

            web.StatusPages[OverpassStatus.StatusUrl(A)] = "Rate limit: 2\n2 slots available now.\n";
            client.Fetch(Query, Path.Combine(m_Folder, "2.osm"), CancellationToken.None);
            Assert.That(web.StatusReads, Is.EqualTo(1), "once per batch");

            client.BeginBatch();
            client.Fetch(Query, Path.Combine(m_Folder, "3.osm"), CancellationToken.None);
            Assert.That(web.StatusReads, Is.EqualTo(2), "a new batch reads it again");
        }

        [Test]
        public void A504WithoutRetryAfterWaitsAsTheStatusPageSays()
        {
            var time = new FakeTime();
            var web = new ScriptedServers(time);
            web.Answer(A, Reply.Busy(504, null), Reply.Ok(Osm));
            OverpassClient client = Client(time, web, A);
            client.BeginBatch();
            // Free before the batch, busy after the 504.
            web.StatusPages[OverpassStatus.StatusUrl(A)] = "Rate limit: 2\n2 slots available now.\n";
            web.OnPost = () => web.StatusPages[OverpassStatus.StatusUrl(A)] = "Rate limit: 2\nSlot available after: 2026-12-12T10:00:20Z, in 20 seconds.\n";

            client.Fetch(Query, Path.Combine(m_Folder, "a.osm"), CancellationToken.None);

            List<DateTime> posts = web.PostTimes(A);
            Assert.That(posts.Count, Is.EqualTo(2));
            Assert.That(posts[1] - posts[0], Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(21)));
        }

        [Test]
        public void ABusyServerIsLeftAloneWhileAnotherAnswers()
        {
            var time = new FakeTime();
            var web = new ScriptedServers(time);
            web.Answer(A, Reply.Busy(429, "300"), Reply.Ok(Osm));
            web.Answer(B, Reply.Ok(Osm));
            OverpassClient client = Client(time, web, A, B);
            var waits = new List<int>();
            client.Waiting += waits.Add;

            client.Fetch(Query, Path.Combine(m_Folder, "1.osm"), CancellationToken.None);
            client.Fetch(Query, Path.Combine(m_Folder, "2.osm"), CancellationToken.None);

            Assert.That(web.PostTimes(A).Count, Is.EqualTo(1), "not asked again within its 300 s");
            Assert.That(web.PostTimes(B).Count, Is.EqualTo(2));
            Assert.That(waits, Is.Empty, "no waiting while another server answers");
        }

        [Test]
        public void WhenEveryServerRefusesTheBuildStops()
        {
            var time = new FakeTime();
            var web = new ScriptedServers(time);
            web.Answer(A, Reply.Busy(429, "3600"));
            web.Answer(B, Reply.Busy(429, null));
            OverpassClient client = Client(time, web, A, B);
            string path = Path.Combine(m_Folder, "a.osm");
            DateTime start = time.Now;

            Assert.Throws<OverpassUnavailableException>(() => client.Fetch(Query, path, CancellationToken.None));
            Assert.That(File.Exists(path), Is.False);
            Assert.That(File.Exists(path + ".part"), Is.False);
            Assert.That(web.PostTimes(A).Count, Is.EqualTo(1), "an hour is longer than the game waits");
            Assert.That(web.PostTimes(B).Count, Is.LessThanOrEqualTo(OverpassClient.MaxBusyAnswers));
            Assert.That(time.Now - start, Is.LessThanOrEqualTo(OverpassClient.MostWaitPerQuery + TimeSpan.FromMinutes(1)));

            // The next square fails at once rather than asking again: A's hour is not over.
            int before = web.Posts;
            Assert.Throws<OverpassUnavailableException>(() => client.Fetch(Query, path, CancellationToken.None));
            Assert.That(web.PostTimes(A).Count, Is.EqualTo(1));
            Assert.That(web.Posts - before, Is.LessThanOrEqualTo(OverpassClient.MaxBusyAnswers));
        }

        [Test]
        public void ServersThatCannotBeReachedStopTheBuildToo()
        {
            var time = new FakeTime();
            var web = new ScriptedServers(time);
            web.Answer(A, Reply.NoAnswer());
            web.Answer(B, Reply.Busy(500, null));
            OverpassClient client = Client(time, web, A, B);

            Assert.Throws<OverpassUnavailableException>(() => client.Fetch(Query, Path.Combine(m_Folder, "a.osm"), CancellationToken.None));
            Assert.That(web.PostTimes(A).Count, Is.EqualTo(OverpassClient.MaxFailures));
            Assert.That(web.PostTimes(B).Count, Is.EqualTo(OverpassClient.MaxFailures));
        }

        [Test]
        public void AQueryNoServerCanRunIsNotARefusal()
        {
            var time = new FakeTime();
            var web = new ScriptedServers(time);
            const string Error = "<?xml version=\"1.0\"?><osm><remark> runtime error: open64: 2 No such file or directory /osm3s_v0.7.62_osm_base Dispatcher_Client::1 </remark></osm>";
            web.Answer(A, Reply.Ok(Error));
            web.Answer(B, Reply.Ok(Error));
            OverpassClient client = Client(time, web, A, B);

            var e = Assert.Throws<IOException>(() => client.Fetch(Query, Path.Combine(m_Folder, "a.osm"), CancellationToken.None));
            Assert.That(e, Is.Not.InstanceOf<OverpassUnavailableException>(), "the square is skipped, the build goes on");
        }

        [Test]
        public void ABanAnsweredWith200IsARefusalNotAnEmptyArea()
        {
            // overpass-api.de's ban (issue #1099): HTTP 200, an error in a JSON body, no data.
            const string Ban = "{\n  \"version\": 0.6,\n  \"generator\": \"Overpass API\",\n  \"error\": \"Your queries are permanently banned from overpass-api.de. Please install your own Overpass API or use a commercial service.\"\n}\n";
            const string Broken = "<?xml version=\"1.0\"?><osm><remark> runtime error: open64: 2 No such file or directory /opt/osm/db//osm3s_osm_base Dispatcher_Client::1 </remark></osm>";
            var time = new FakeTime();
            var web = new ScriptedServers(time);
            web.Answer(A, Reply.Ok(Ban));
            web.Answer(B, Reply.Ok(Broken));
            OverpassClient client = Client(time, web, A, B);
            string path = Path.Combine(m_Folder, "a.osm");

            var e = Assert.Throws<OsmRefusedException>(() => client.Fetch(Query, path, CancellationToken.None));
            Assert.That(e, Is.InstanceOf<OverpassUnavailableException>(), "the build stops rather than skipping every square");
            Assert.That(e.Reason, Does.StartWith("Your queries are permanently banned from overpass-api.de."));
            Assert.That(e.Message, Does.StartWith("OpenStreetMap servers refuse downloads from this computer"));
            Assert.That(File.Exists(path), Is.False, "nothing cached: the square is not taken for an empty one");
            Assert.That(web.PostTimes(A).Count, Is.EqualTo(1), "a banned server is not asked again");
        }

        [Test]
        public void ARefusalIsReadFromTheAnswersFirstBytes()
        {
            Assert.That(OverpassStatus.Refusal("{\"error\": \"Your queries are permanently banned from overpass-api.de.\"}"),
                Is.EqualTo("Your queries are permanently banned from overpass-api.de."));
            Assert.That(OverpassStatus.Refusal("<html><body><p>Your queries are permanently banned from overpass-api.de. Please install your own Overpass API.</p></body></html>"),
                Does.StartWith("Your queries are permanently banned"));
            Assert.That(OverpassStatus.Refusal("{\"version\":0.6,\"error\":\"rate limited\"}"), Is.EqualTo("rate limited"));
            Assert.That(OverpassStatus.Refusal(Osm), Is.Null, "data is not a refusal");
            Assert.That(OverpassStatus.Refusal("{\"version\":0.6,\"elements\":[]}"), Is.Null, "an empty area is not a refusal");
            Assert.That(OverpassStatus.Refusal(null), Is.Null);
        }

        [Test]
        public void AQueryThatRanOutOfTimeIsAskedAgainWithMore()
        {
            var time = new FakeTime();
            var web = new ScriptedServers(time);
            web.Answer(A, Reply.Ok("<?xml version=\"1.0\"?><osm><remark> runtime error: Query timed out in \"query\" at line 1 after 91 seconds. </remark></osm>"), Reply.Ok(Osm));
            OverpassClient client = Client(time, web, A);
            string path = Path.Combine(m_Folder, "a.osm");

            client.Fetch(Query, path, CancellationToken.None);

            Assert.That(File.ReadAllText(path), Is.EqualTo(Osm));
            Assert.That(web.PostedQueries[1], Does.StartWith("[timeout:180][maxsize:536870912];"));
        }

        [Test]
        public void CancellingStopsAWaitAtOnce()
        {
            var time = new FakeTime();
            var web = new ScriptedServers(time);
            web.Answer(A, Reply.Busy(429, "120"), Reply.Ok(Osm));
            using var cancel = new CancellationTokenSource();
            OverpassClient client = Client(time, web, A);
            int seen = 0;
            client.Waiting += s =>
            {
                if (++seen == 3) cancel.Cancel(); // the player presses Cancel
            };

            Assert.That(() => client.Fetch(Query, Path.Combine(m_Folder, "a.osm"), cancel.Token), Throws.InstanceOf<OperationCanceledException>());
            Assert.That(web.PostTimes(A).Count, Is.EqualTo(1));
            Assert.That(seen, Is.EqualTo(3));
        }

        // ------------------------------------------------------------ the real transport against a fake server

        [TestCase(false)]
        [TestCase(true)]
        public void TheGameTransportReadsRetryAfterFromAFakeServer(bool tryCurl)
        {
            using var server = new TinyHttpServer((method, path, body) =>
            {
                if (method == "GET" && path == "/api/status") return (200, null, "Rate limit: 2\n2 slots available now.\n");
                if (method != "POST" || path != "/api/interpreter") return (404, null, "no");
                return (429, "1", "<html>Too Many Requests</html>");
            });
            var time = new FakeTime();
            var client = new OverpassClient(new[] { server.Url + "/api/interpreter" }, new SystemHttp(tryCurl), () => time.Now, time.Sleep, () => 0);
            var waits = new List<int>();
            client.Waiting += waits.Add;
            server.AfterBusy = 1; // answers the second query
            string path = Path.Combine(m_Folder, "a.osm");

            client.Fetch(Query, path, CancellationToken.None);

            Assert.That(File.ReadAllText(path), Is.EqualTo(TinyHttpServer.OsmBody));
            Assert.That(server.Requests, Has.Some.StartsWith("GET /api/status"));
            Assert.That(server.Posts, Is.EqualTo(2));
            Assert.That(waits, Is.Not.Empty, "the 429 was waited for");
            Assert.That(server.LastPostBody, Does.StartWith("data="));
            Assert.That(server.LastUserAgent, Does.StartWith("OpenSquare/"));
        }

        // ------------------------------------------------------------ hostile answers (issue #1073)

        [Test]
        public void ARedirectGoesOnlyToHttps()
        {
            var from = new Uri("https://overpass.test/api/interpreter");
            Assert.That(SystemHttp.RedirectAllowed(from, new Uri("https://mirror.test/api/interpreter")), Is.True);
            Assert.That(SystemHttp.RedirectAllowed(from, new Uri("http://192.168.1.1/admin")), Is.False, "cleartext, and the LAN");
            Assert.That(SystemHttp.RedirectAllowed(from, new Uri("http://127.0.0.1:8080/")), Is.False);
            Assert.That(SystemHttp.RedirectAllowed(from, new Uri("ftp://files.test/x")), Is.False);
            Assert.That(SystemHttp.RedirectAllowed(from, new Uri("file:///etc/passwd")), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ARedirectToHttpIsNotFollowed(bool tryCurl)
        {
            TinyHttpServer server = null;
            using (server = new TinyHttpServer((method, path, body) =>
                   path == "/start" ? (302, server.Url + "/hit", "moved") : (200, null, "reached")))
            {
                string path = Path.Combine(m_Folder, "r.bin");
                try
                {
                    HttpAnswer answer = new SystemHttp(tryCurl).Send(server.Url + "/start", null, path, 20, 1024 * 1024, CancellationToken.None);
                    Assert.That(answer.Transferred && answer.Status == 200, Is.False, "the redirect was refused");
                }
                catch (IOException)
                {
                    // The HttpClient way says so with an exception: also a refusal.
                }

                Assert.That(server.Requests, Has.No.Member("GET /hit"), "nothing was asked at the redirect's target");
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void AnAnswerOverTheLimitIsStoppedAndLeftNoBody(bool tryCurl, bool omitLength)
        {
            using var server = new TinyHttpServer((method, path, body) => (200, null, new string('x', 200 * 1024))) { OmitLength = omitLength };
            string path = Path.Combine(m_Folder, "big.bin");

            HttpAnswer answer = new SystemHttp(tryCurl).Send(server.Url + "/big", null, path, 20, 50 * 1024, CancellationToken.None);

            Assert.That(answer.TooLarge, Is.True);
            Assert.That(answer.Transferred, Is.False);
            Assert.That(File.Exists(path), Is.False, "the body is not kept");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AnAnswerWithinTheLimitIsKept(bool tryCurl)
        {
            using var server = new TinyHttpServer((method, path, body) => (200, null, new string('x', 10 * 1024)));
            string path = Path.Combine(m_Folder, "ok.bin");

            HttpAnswer answer = new SystemHttp(tryCurl).Send(server.Url + "/ok", null, path, 20, 50 * 1024, CancellationToken.None);

            Assert.That(answer.TooLarge, Is.False);
            Assert.That(new FileInfo(path).Length, Is.EqualTo(10 * 1024));
        }

        [Test]
        public void ACopyStopsWhereAStreamThatNeverEndsPassesTheLimit()
        {
            using var endless = new Endless();
            using var sink = new MemoryStream();

            Assert.That(SystemHttp.CopyLimited(endless, sink, 1_000_000, CancellationToken.None), Is.False);
            Assert.That(sink.Length, Is.LessThanOrEqualTo(1_000_000));
            Assert.That(SystemHttp.CopyLimited(new MemoryStream(new byte[100]), new MemoryStream(), 100, CancellationToken.None), Is.True, "exactly the limit is fine");
        }

        [Test]
        public void AQueryGetsAnAnswerLimitFromItsDeclaredMemory()
        {
            Assert.That(OverpassBudget.AnswerLimit(Query), Is.EqualTo(256 * OverpassBudget.MiB));
            Assert.That(OverpassBudget.AnswerLimit("out;"), Is.EqualTo(OverpassBudget.AreaBytes), "declares nothing");
            Assert.That(OverpassBudget.AnswerLimit("[maxsize:1000];out;"), Is.EqualTo(OverpassBudget.LeastAnswerBytes));
            Assert.That(OverpassBudget.AnswerLimit("[maxsize:99999999999];out;"), Is.EqualTo(OverpassBudget.MostBytes));
            Assert.That(OverpassBudget.AnswerLimit(OverpassBudget.Raise(Query)), Is.EqualTo(512 * OverpassBudget.MiB), "a raised query may answer more");
        }

        sealed class Endless : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => count;
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        // ------------------------------------------------------------ helpers

        static OverpassClient Client(FakeTime time, ScriptedServers web, params string[] servers) =>
            new OverpassClient(servers, web, () => time.Now, time.Sleep, () => 0.5);

        sealed class FakeTime
        {
            public DateTime Now = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

            public bool Sleep(TimeSpan span, CancellationToken cancel)
            {
                if (cancel.IsCancellationRequested) return true;
                Now += span;
                return cancel.IsCancellationRequested;
            }
        }

        struct Reply
        {
            public int Status;
            public string RetryAfter;
            public string Body;
            public bool Unreachable;

            public static Reply Ok(string body) => new Reply { Status = 200, Body = body };
            public static Reply Busy(int status, string retryAfter) => new Reply { Status = status, RetryAfter = retryAfter, Body = "<html>busy</html>" };
            public static Reply NoAnswer() => new Reply { Unreachable = true };
        }

        /// <summary>Overpass servers that answer from a script; the last reply repeats.</summary>
        sealed class ScriptedServers : IHttpTransport
        {
            readonly FakeTime m_Time;
            readonly Dictionary<string, Queue<Reply>> m_Replies = new Dictionary<string, Queue<Reply>>();
            readonly List<(string url, DateTime at)> m_Posts = new List<(string, DateTime)>();
            public readonly Dictionary<string, string> StatusPages = new Dictionary<string, string>();
            public readonly List<string> PostedQueries = new List<string>();
            public int StatusReads;
            public Action OnPost;

            public ScriptedServers(FakeTime time) => m_Time = time;

            public int Posts => m_Posts.Count;

            public void Answer(string url, params Reply[] replies) => m_Replies[url] = new Queue<Reply>(replies);

            public List<DateTime> PostTimes(string url) => m_Posts.FindAll(p => p.url == url).ConvertAll(p => p.at);

            public HttpAnswer Send(string url, string postData, string bodyPath, int timeoutSeconds, long maxBytes, CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested();
                if (postData == null)
                {
                    if (StatusPages.TryGetValue(url, out string page))
                    {
                        StatusReads++;
                        File.WriteAllText(bodyPath, page);
                        return new HttpAnswer { Status = 200, Transferred = true };
                    }

                    File.WriteAllText(bodyPath, "not here");
                    return new HttpAnswer { Status = 404, Transferred = true };
                }

                m_Posts.Add((url, m_Time.Now));
                PostedQueries.Add(postData);
                Queue<Reply> queue = m_Replies[url];
                Reply r = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                OnPost?.Invoke();
                if (r.Unreachable) throw new IOException(url + ": could not connect");
                File.WriteAllText(bodyPath, r.Body);
                return new HttpAnswer { Status = r.Status, Transferred = true, RetryAfter = r.RetryAfter };
            }
        }

        /// <summary>A small HTTP/1.1 server on this machine's loopback, one connection at a time.</summary>
        sealed class TinyHttpServer : IDisposable
        {
            public const string OsmBody = "<?xml version=\"1.0\"?>\n<osm version=\"0.6\"><way id=\"7\"/></osm>\n";

            readonly TcpListener m_Listener;
            readonly Thread m_Thread;
            readonly Func<string, string, string, (int status, string retryAfter, string body)> m_Busy;
            public readonly ConcurrentQueue<string> Requests = new ConcurrentQueue<string>();
            public volatile int Posts;
            public volatile int AfterBusy = int.MaxValue;
            public volatile string LastPostBody;
            public volatile string LastUserAgent;

            /// <summary>Answers without a Content-Length, ending the body by closing the connection.</summary>
            public volatile bool OmitLength;

            public TinyHttpServer(Func<string, string, string, (int, string, string)> busy)
            {
                m_Busy = busy;
                m_Listener = new TcpListener(IPAddress.Loopback, 0);
                m_Listener.Start();
                m_Thread = new Thread(Serve) { IsBackground = true, Name = "Fake Overpass" };
                m_Thread.Start();
            }

            public string Url => "http://127.0.0.1:" + ((IPEndPoint)m_Listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture);

            void Serve()
            {
                while (true)
                {
                    TcpClient client;
                    try
                    {
                        client = m_Listener.AcceptTcpClient();
                    }
                    catch (SocketException)
                    {
                        return;
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    catch (InvalidOperationException)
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

                string text = Encoding.ASCII.GetString(head.ToArray());
                string[] lines = text.Split(new[] { "\r\n" }, StringSplitOptions.None);
                string[] first = lines[0].Split(' ');
                string method = first[0], path = first.Length > 1 ? first[1] : "/";
                int length = 0;
                string agent = null;
                foreach (string line in lines)
                {
                    int colon = line.IndexOf(':');
                    if (colon <= 0) continue;
                    string name = line.Substring(0, colon).Trim();
                    string value = line.Substring(colon + 1).Trim();
                    if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) int.TryParse(value, out length);
                    if (name.Equals("User-Agent", StringComparison.OrdinalIgnoreCase)) agent = value;
                }

                var body = new byte[length];
                int read = 0;
                while (read < length)
                {
                    int got = stream.Read(body, read, length - read);
                    if (got <= 0) break;
                    read += got;
                }

                Requests.Enqueue(method + " " + path);
                (int status, string retryAfter, string answer) = m_Busy(method, path, Encoding.UTF8.GetString(body, 0, read));
                if (method == "POST" && path == "/api/interpreter")
                {
                    LastPostBody = Encoding.UTF8.GetString(body, 0, read);
                    LastUserAgent = agent;
                    if (Posts++ >= AfterBusy) (status, retryAfter, answer) = (200, null, OsmBody);
                }

                byte[] bytes = Encoding.UTF8.GetBytes(answer);
                var response = new StringBuilder();
                response.Append("HTTP/1.1 ").Append(status).Append(status == 200 ? " OK" : status == 429 ? " Too Many Requests" : status == 302 ? " Found" : " Not Found").Append("\r\n");
                if (status == 302) response.Append("Location: ").Append(retryAfter).Append("\r\n"); // the second value is where it points
                response.Append("Content-Type: text/plain\r\n");
                if (retryAfter != null && status != 302) response.Append("Retry-After: ").Append(retryAfter).Append("\r\n");
                if (!OmitLength) response.Append("Content-Length: ").Append(bytes.Length).Append("\r\n");
                response.Append("Connection: close\r\n\r\n");
                byte[] headBytes = Encoding.ASCII.GetBytes(response.ToString());
                stream.Write(headBytes, 0, headBytes.Length);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }

            public void Dispose()
            {
                m_Listener.Stop();
                m_Thread.Join(2000);
            }
        }
    }
}
