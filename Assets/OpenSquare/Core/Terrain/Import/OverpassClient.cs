using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// Every Overpass server refused or failed for now (issue #1082): busy
    /// (HTTP 429 or 504) for longer than the game waits, or unreachable. The
    /// map is not built; the squares already downloaded stay cached, so the
    /// next try carries on from them.
    /// </summary>
    public class OverpassUnavailableException : IOException
    {
        public OverpassUnavailableException(string detail)
            : base("The OpenStreetMap servers are busy or refusing downloads just now (" + detail + "). " +
                   "What was already downloaded is kept; try again in a few minutes to carry on from there.")
        {
        }

        /// <summary>For the kinds below, which say what happened in their own words.</summary>
        protected OverpassUnavailableException(string message, Exception inner)
            : base(message, inner)
        {
        }
    }

    /// <summary>
    /// The OpenStreetMap servers refuse this computer outright (issue #1099):
    /// a ban, which comes back as HTTP 200 with an error in the body, not as
    /// an empty area. The build stops; <see cref="Reason"/> is the server's own words.
    /// </summary>
    public sealed class OsmRefusedException : OverpassUnavailableException
    {
        public OsmRefusedException(string reason)
            : base("OpenStreetMap servers refuse downloads from this computer: " + reason, null)
        {
            Reason = reason;
        }

        public string Reason { get; }
    }

    /// <summary>
    /// Where a real map's OpenStreetMap data comes from (issue #1099):
    /// answers to the game's Overpass queries, written to a file as an
    /// Overpass server writes them. <see cref="GeofabrikSource"/> by default,
    /// <see cref="OverpassClient"/> when the settings ask for it
    /// (<see cref="MapServices.OsmSourceFor"/>).
    /// </summary>
    public interface IOsmSource
    {
        /// <summary>Progress and trouble, in English, for a log or the status line.</summary>
        event Action<string> Status;

        /// <summary>A wait for busy servers, in seconds left; 0 when it is over.</summary>
        event Action<int> Waiting;

        /// <summary>Starts a map's downloads.</summary>
        void BeginBatch();

        /// <summary>
        /// The answer to <paramref name="query"/> into <paramref name="path"/>;
        /// nothing is left there when it fails. <see cref="OverpassUnavailableException"/>
        /// (or a kind of it) stops the build; another IOException loses only this part.
        /// </summary>
        void Fetch(string query, string path, CancellationToken cancel);
    }

    /// <summary>
    /// What an Overpass server's answers say about waiting (issue #1082):
    /// its <c>/api/status</c> page, a <c>Retry-After</c> header, and the
    /// address of the status page beside an interpreter.
    /// </summary>
    public static class OverpassStatus
    {
        static readonly Regex s_FreeNow = new Regex(@"^\s*(\d+)\s+slots?\s+available\s+now", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        static readonly Regex s_After = new Regex(@"^\s*Slot available after:.*?,\s*in\s+(-?\d+)\s+seconds?", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        static readonly Regex s_Limit = new Regex(@"^\s*Rate limit:\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);

        /// <summary>
        /// How long to wait before asking, from a <c>/api/status</c> page:
        /// zero when a slot is free now ("2 slots available now.", or "Rate
        /// limit: 0", no limit); the soonest "Slot available after: …, in N
        /// seconds." plus a second when none is; null when the page says
        /// nothing usable (not a status page, or every slot taken by queries
        /// still running).
        /// </summary>
        public static TimeSpan? WaitFrom(string statusPage)
        {
            if (string.IsNullOrEmpty(statusPage)) return null;
            Match limit = s_Limit.Match(statusPage);
            if (limit.Success && limit.Groups[1].Value == "0") return TimeSpan.Zero;
            Match free = s_FreeNow.Match(statusPage);
            if (free.Success && int.TryParse(free.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int slots) && slots > 0)
            {
                return TimeSpan.Zero;
            }

            int soonest = int.MaxValue;
            foreach (Match m in s_After.Matches(statusPage))
            {
                if (int.TryParse(m.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int s)) soonest = Math.Min(soonest, Math.Max(0, s));
            }

            // No slot free and no time given (queries still running), or not a status page.
            return soonest != int.MaxValue ? TimeSpan.FromSeconds(soonest + 1) : (TimeSpan?)null;
        }

        /// <summary>
        /// A <c>Retry-After</c> value as a wait: delay seconds ("40") or an
        /// HTTP date (RFC 1123), never negative; null when it is neither.
        /// </summary>
        public static TimeSpan? RetryAfter(string value, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string v = value.Trim();
            if (long.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out long seconds))
            {
                return TimeSpan.FromSeconds(Math.Min(seconds, 7L * 24 * 3600));
            }

            if (DateTime.TryParseExact(v, "r", CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime when))
            {
                TimeSpan wait = when - nowUtc;
                return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
            }

            return null;
        }

        /// <summary>
        /// A header's value from the headers curl dumped (<c>-D</c>), from the
        /// last answer's block when redirects made several; null when absent.
        /// </summary>
        public static string HeaderValue(string headers, string name)
        {
            if (string.IsNullOrEmpty(headers)) return null;
            string found = null;
            foreach (string raw in headers.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase))
                {
                    found = null; // a new answer's block
                    continue;
                }

                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                if (string.Equals(line.Substring(0, colon).Trim(), name, StringComparison.OrdinalIgnoreCase))
                {
                    found = line.Substring(colon + 1).Trim();
                }
            }

            return found;
        }

        /// <summary>
        /// The refusal an answer's first bytes carry (issue #1099), or null:
        /// a ban ("Your queries are permanently banned from …"), which
        /// overpass-api.de sends as HTTP 200, or an Overpass JSON answer with
        /// an <c>error</c> and no data, which is no area's data either. Plain
        /// text, at most 300 characters.
        /// </summary>
        public static string Refusal(string head)
        {
            if (string.IsNullOrEmpty(head)) return null;
            string text = head.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            int banned = text.IndexOf("banned", StringComparison.OrdinalIgnoreCase);
            if (banned >= 0) return Sentence(text, banned);
            if (text.StartsWith("{", StringComparison.Ordinal))
            {
                Match error = s_JsonError.Match(text);
                if (error.Success) return Plain(Regex.Unescape(error.Groups[1].Value));
            }

            return null;
        }

        static readonly Regex s_JsonError = new Regex("\"error\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.CultureInvariant);

        /// <summary>The sentence around <paramref name="at"/>, without markup.</summary>
        static string Sentence(string text, int at)
        {
            int start = at;
            while (start > 0 && ".>\"\n{:".IndexOf(text[start - 1]) < 0) start--;
            int end = at;
            while (end < text.Length && text[end] != '<' && text[end] != '"' && text[end] != '\n') end++;
            return Plain(text.Substring(start, end - start));
        }

        static string Plain(string s)
        {
            string t = Regex.Replace(s ?? string.Empty, "<[^>]*>", " ");
            t = Regex.Replace(t, "\\s+", " ").Trim();
            return t.Length > 300 ? t.Substring(0, 300) : t;
        }

        /// <summary>The status page beside an interpreter (<c>…/api/interpreter</c> → <c>…/api/status</c>); null for another kind of address.</summary>
        public static string StatusUrl(string interpreterUrl)
        {
            if (string.IsNullOrEmpty(interpreterUrl)) return null;
            string url = interpreterUrl.Trim();
            int query = url.IndexOf('?');
            if (query >= 0) url = url.Substring(0, query);
            const string Tail = "/interpreter";
            if (!url.EndsWith(Tail, StringComparison.OrdinalIgnoreCase)) return null;
            return url.Substring(0, url.Length - Tail.Length) + "/status";
        }
    }

    /// <summary>
    /// The time and memory each Overpass query asks for (issue #1082).
    /// overpass-api.de gives each address a few slots and weighs a query by
    /// the <c>[timeout:]</c> and <c>[maxsize:]</c> it declares, so asking
    /// for what a query needs, not 300 s and 1 GiB, keeps the game inside its
    /// share. A query that still runs out is asked again once with double
    /// (<see cref="Raise"/>), up to <see cref="MostSeconds"/> and <see cref="MostBytes"/>.
    /// </summary>
    public static class OverpassBudget
    {
        public const long MiB = 1024L * 1024L;

        /// <summary>A whole map's water or land use: the largest answers (Lisbon's land use is 73 MB).</summary>
        public const int AreaSeconds = 180;
        public const long AreaBytes = 512 * MiB;

        /// <summary>A whole map's boundaries or transit routes: few, if long, relations.</summary>
        public const int RelationsSeconds = 120;
        public const long RelationsBytes = 256 * MiB;

        /// <summary>One 0.05-degree square of streets and railways, or of buildings.</summary>
        public const int SquareSeconds = 90;
        public const long SquareBytes = 256 * MiB;

        /// <summary>One square of OSM plots: rare tags, small answers.</summary>
        public const int SmallSeconds = 60;
        public const long SmallBytes = 128 * MiB;

        /// <summary>The most a raised query asks for.</summary>
        public const int MostSeconds = 600;
        public const long MostBytes = 1024 * MiB;

        /// <summary>Asked for when a query declares nothing (Overpass's own default).</summary>
        public const int DefaultSeconds = 180;

        /// <summary>How much longer than the query's own timeout the transfer may take.</summary>
        public const int TransferMarginSeconds = 60;

        static readonly Regex s_Timeout = new Regex(@"\[timeout:(\d+)\]");
        static readonly Regex s_MaxSize = new Regex(@"\[maxsize:(\d+)\]");

        /// <summary>The settings that open a query: <c>[timeout:N][maxsize:B];</c>.</summary>
        public static string Header(int seconds, long bytes) =>
            string.Format(CultureInfo.InvariantCulture, "[timeout:{0}][maxsize:{1}];", seconds, bytes);

        /// <summary>The timeout a query declares, seconds; <see cref="DefaultSeconds"/> when none.</summary>
        public static int SecondsOf(string query)
        {
            Match m = s_Timeout.Match(query ?? string.Empty);
            return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int s) ? s : DefaultSeconds;
        }

        /// <summary>The memory a query declares, bytes; 0 when none.</summary>
        public static long BytesOf(string query)
        {
            Match m = s_MaxSize.Match(query ?? string.Empty);
            return m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long b) ? b : 0;
        }

        /// <summary>The least an answer may be allowed to be, whatever the query declares.</summary>
        public const long LeastAnswerBytes = 16 * MiB;

        /// <summary>
        /// The most an answer to a query may be, bytes (issue #1073): what the
        /// query declares for its memory (the server's own text for it never
        /// outgrows that), at the least <see cref="LeastAnswerBytes"/>, and never above <see cref="MostBytes"/>.
        /// A query that declares none gets <see cref="AreaBytes"/>.
        /// </summary>
        public static long AnswerLimit(string query)
        {
            long declared = BytesOf(query);
            if (declared <= 0) declared = AreaBytes;
            return Math.Min(MostBytes, Math.Max(LeastAnswerBytes, declared));
        }

        /// <summary>How long the transfer of a query's answer may take, seconds.</summary>
        public static int TransferSeconds(string query) => SecondsOf(query) + TransferMarginSeconds;

        /// <summary>
        /// The query asking for double the time and memory, within
        /// <see cref="MostSeconds"/> and <see cref="MostBytes"/>; null when it
        /// already asks for the most, or declares neither.
        /// </summary>
        public static string Raise(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            int seconds = SecondsOf(query);
            long bytes = BytesOf(query);
            bool hasTime = s_Timeout.IsMatch(query), hasSize = s_MaxSize.IsMatch(query);
            if (!hasTime && !hasSize) return null;
            int newSeconds = (int)Math.Min(MostSeconds, seconds * 2L);
            long newBytes = Math.Min(MostBytes, Math.Max(bytes, 1) * 2L);
            if ((!hasTime || newSeconds <= seconds) && (!hasSize || newBytes <= bytes)) return null;
            string raised = query;
            if (hasTime) raised = s_Timeout.Replace(raised, "[timeout:" + newSeconds.ToString(CultureInfo.InvariantCulture) + "]", 1);
            if (hasSize) raised = s_MaxSize.Replace(raised, "[maxsize:" + newBytes.ToString(CultureInfo.InvariantCulture) + "]", 1);
            return raised;
        }

        /// <summary>Whether an Overpass runtime error says the query ran out of time or memory (so a bigger budget may do).</summary>
        public static bool RanOut(string problem) =>
            problem != null &&
            (problem.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0 ||
             problem.IndexOf("out of memory", StringComparison.OrdinalIgnoreCase) >= 0 ||
             problem.IndexOf("maxsize", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    /// <summary>
    /// Downloads Overpass answers politely (issue #1082, after #1010), and
    /// notices when it is being limited:
    /// <list type="bullet">
    /// <item>before a server's first query of a batch, its <c>/api/status</c>
    /// is read and a busy server waited for;</item>
    /// <item>HTTP 429 and 504 mean "busy": the server is not asked again
    /// before its <c>Retry-After</c>, or the wait its status page gives, or
    /// else a wait that doubles from <see cref="FirstBusyWait"/>; another
    /// server is asked meanwhile, and a busy answer is not a failed attempt;</item>
    /// <item>a wait is shown each second (<see cref="Waiting"/>) and
    /// cancelling stops it at once;</item>
    /// <item>one query at a time per server, across builders, and a few
    /// random seconds between requests (<see cref="MapServices.PauseBetweenRequests"/>);</item>
    /// <item>when every server refuses or fails, it stops with
    /// <see cref="OverpassUnavailableException"/>.</item>
    /// </list>
    /// Unity-free: the web, the clock and the sleeping are given to it, so
    /// tests run it against scripted servers in no time.
    /// </summary>
    public sealed class OverpassClient : IOsmSource
    {
        /// <summary>Busy answers a server may give one query before it counts as refusing it.</summary>
        public const int MaxBusyAnswers = 4;

        /// <summary>Failed attempts (no answer, another HTTP error, a broken answer) per server and query, as before #1082.</summary>
        public const int MaxFailures = 2;

        /// <summary>When neither <c>Retry-After</c> nor the status page says how long, the first wait; it doubles with each busy answer.</summary>
        public static readonly TimeSpan FirstBusyWait = TimeSpan.FromSeconds(15);

        /// <summary>A server that asks for a longer wait than this refuses for now.</summary>
        public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(10);

        /// <summary>The most one query waits for busy servers before the build stops.</summary>
        public static readonly TimeSpan MostWaitPerQuery = TimeSpan.FromMinutes(15);

        /// <summary>The shortest wait after a busy answer, whatever the server says.</summary>
        public static readonly TimeSpan ShortestBusyWait = TimeSpan.FromSeconds(5);

        /// <summary>How long a status page may take.</summary>
        public const int StatusTimeoutSeconds = 20;

        /// <summary>The most a status page may be, bytes: a real one is a few hundred.</summary>
        public const long StatusPageLimit = 64 * 1024;

        sealed class Server
        {
            public string Url;
            public string StatusUrl;
            public DateTime ReadyAt = DateTime.MinValue;
            public bool Checked;
        }

        static readonly Dictionary<string, SemaphoreSlim> s_Gates = new Dictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        readonly IHttpTransport m_Http;
        readonly Func<DateTime> m_Now;
        readonly Func<TimeSpan, CancellationToken, bool> m_Sleep;
        readonly Func<double> m_Random;
        readonly Server[] m_Servers;
        bool m_Asked;
        int m_Current;

        /// <summary>Progress and trouble, in English, for a log or the status line.</summary>
        public event Action<string> Status;

        /// <summary>Raised each second of a wait for a busy server with the seconds left, then with 0 when the wait is over.</summary>
        public event Action<int> Waiting;

        /// <param name="servers">Interpreter addresses, tried in this order.</param>
        /// <param name="http">The web.</param>
        /// <param name="nowUtc">The clock; the system's by default.</param>
        /// <param name="sleep">Sleeps up to the time given, returning true when cancelled; the token's wait handle by default.</param>
        /// <param name="random">Numbers from 0 to 1 for the pause between requests.</param>
        public OverpassClient(IEnumerable<string> servers, IHttpTransport http, Func<DateTime> nowUtc = null,
            Func<TimeSpan, CancellationToken, bool> sleep = null, Func<double> random = null)
        {
            var list = new List<Server>();
            foreach (string url in servers ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(url)) continue;
                list.Add(new Server { Url = url.Trim(), StatusUrl = OverpassStatus.StatusUrl(url) });
            }

            if (list.Count == 0) throw new ArgumentException("No Overpass server.", nameof(servers));
            m_Servers = list.ToArray();
            m_Http = http ?? throw new ArgumentNullException(nameof(http));
            m_Now = nowUtc ?? (() => DateTime.UtcNow);
            m_Sleep = sleep ?? ((span, token) => token.WaitHandle.WaitOne(span));
            if (random == null)
            {
                var r = new Random();
                random = () => r.NextDouble();
            }

            m_Random = random;
        }

        /// <summary>Starts a batch (a map's downloads): each server's status page is read again before its next query.</summary>
        public void BeginBatch()
        {
            foreach (Server s in m_Servers) s.Checked = false;
        }

        /// <summary>
        /// Downloads a query's answer into <paramref name="path"/>, checked by
        /// <paramref name="check"/> (by default <see cref="DownloadChecks.OverpassFileProblem"/>);
        /// nothing is left behind when it fails. Throws
        /// <see cref="OverpassUnavailableException"/> when every server
        /// refuses or fails, an IOException when they answered but could
        /// not run the query, and OperationCanceledException when cancelled.
        /// </summary>
        public void Fetch(string query, string path, CancellationToken cancel, Func<string, string> check = null)
        {
            OfflineMode.ThrowIfOffline("an Overpass answer from " + Host(m_Servers[0])); // -osoffline (#1239): not even a status page is asked for
            check ??= DownloadChecks.OverpassFileProblem;
            int n = m_Servers.Length;
            var busy = new int[n];
            var failed = new int[n];
            bool couldNotRun = false, raised = false;
            string last = "no answer", refused = null;
            TimeSpan waited = TimeSpan.Zero;
            string partial = path + ".part";
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                int i = Pick(busy, failed);
                if (i < 0)
                {
                    // A ban stops the build in its own words, whatever the other servers said (issue #1099).
                    if (refused != null) throw new OsmRefusedException(refused);
                    if (couldNotRun) throw new IOException("OpenStreetMap could not answer: " + last);
                    throw new OverpassUnavailableException(last);
                }

                Server server = m_Servers[i];
                TimeSpan until = server.ReadyAt - m_Now();
                if (until > TimeSpan.Zero)
                {
                    if (until > LongestWait)
                    {
                        // It asked for longer than the game waits: it refuses for now.
                        busy[i] = MaxBusyAnswers;
                        continue;
                    }

                    if (waited + until > MostWaitPerQuery) throw new OverpassUnavailableException(last);
                    Wait(until, cancel);
                    waited += until;
                }

                if (!server.Checked)
                {
                    // Before a batch: is a slot free for us, or when will one be?
                    server.Checked = true;
                    TimeSpan? slot = AskStatus(server, cancel);
                    if (slot.HasValue && slot.Value > TimeSpan.Zero)
                    {
                        server.ReadyAt = m_Now() + slot.Value;
                        continue;
                    }
                }

                // A few random seconds after the last request (issue #1010): neighbouring squares are not asked for in one burst.
                if (m_Asked && m_Sleep(MapServices.PauseBetweenRequests(m_Random()), cancel)) cancel.ThrowIfCancellationRequested();
                m_Asked = true;

                HttpAnswer answer;
                try
                {
                    answer = SendOne(server, query, partial, cancel);
                }
                catch (IOException e) when (!cancel.IsCancellationRequested)
                {
                    SystemHttp.DeleteQuietly(partial);
                    last = e.Message;
                    Failed(i, failed, last);
                    continue;
                }
                catch
                {
                    SystemHttp.DeleteQuietly(partial);
                    throw;
                }

                string refusal = File.Exists(partial) ? OverpassStatus.Refusal(ReadHead(partial, 4096)) : null;
                if (refusal != null && (answer.Status == 200 || refusal.IndexOf("banned", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    // A ban, or an error with no data (issue #1099): this server refuses, it is not asked again for this query,
                    // and nothing is cached, so the square is not taken for an empty one.
                    SystemHttp.DeleteQuietly(partial);
                    busy[i] = MaxBusyAnswers;
                    refused = refusal;
                    last = $"{Host(server)}: {refusal}";
                    Status?.Invoke($"OpenStreetMap server {Host(server)} refuses: {refusal}");
                    continue;
                }

                if (IsBusy(answer.Status))
                {
                    SystemHttp.DeleteQuietly(partial);
                    busy[i]++;
                    last = $"{Host(server)}: HTTP {answer.Status}";
                    TimeSpan wait = BusyWait(server, answer, busy[i], cancel);
                    server.ReadyAt = m_Now() + wait;
                    if (wait > LongestWait) busy[i] = MaxBusyAnswers;
                    Status?.Invoke($"OpenStreetMap server {Host(server)} is busy");
                    continue;
                }

                if (!answer.Transferred || answer.Status < 200 || answer.Status >= 300 || !File.Exists(partial))
                {
                    SystemHttp.DeleteQuietly(partial);
                    last = $"{Host(server)}: HTTP {answer.Status} {answer.Detail}".TrimEnd();
                    Failed(i, failed, last);
                    continue;
                }

                string problem = check(partial);
                if (problem != null)
                {
                    SystemHttp.DeleteQuietly(partial);
                    last = $"{Host(server)}: {problem}";
                    if (problem.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        // The server ran it and gave up: not a refusal.
                        couldNotRun = true;
                        if (!raised && OverpassBudget.RanOut(problem))
                        {
                            string bigger = OverpassBudget.Raise(query);
                            if (bigger != null)
                            {
                                // Once more, with double the time and memory; not a failed attempt.
                                query = bigger;
                                raised = true;
                                Status?.Invoke("Asking OpenStreetMap again with more time");
                                continue;
                            }
                        }
                    }

                    Failed(i, failed, last);
                    continue;
                }

                if (File.Exists(path)) File.Delete(path);
                File.Move(partial, path);
                m_Current = i;
                return;
            }
        }

        void IOsmSource.Fetch(string query, string path, CancellationToken cancel) => Fetch(query, path, cancel);

        /// <summary>The first few kilobytes of a file as text (a refusal is short and comes first).</summary>
        static string ReadHead(string path, int bytes)
        {
            try
            {
                using FileStream stream = File.OpenRead(path);
                var buffer = new byte[(int)Math.Min(bytes, stream.Length)];
                int read = 0;
                while (read < buffer.Length)
                {
                    int n = stream.Read(buffer, read, buffer.Length - read);
                    if (n <= 0) break;
                    read += n;
                }

                return System.Text.Encoding.UTF8.GetString(buffer, 0, read);
            }
            catch (IOException)
            {
                return null;
            }
        }

        /// <summary>Whether an HTTP status means "too busy, ask later": 429 (rate limited) or 504 (Overpass's "server too busy").</summary>
        public static bool IsBusy(int status) => status == 429 || status == 504;

        /// <summary>
        /// The server still willing to answer that is free soonest: the one
        /// that last answered first, then the others in order. -1 when none is.
        /// </summary>
        int Pick(int[] busy, int[] failed)
        {
            int best = -1;
            for (int k = 0; k < m_Servers.Length; k++)
            {
                int i = (m_Current + k) % m_Servers.Length;
                if (busy[i] >= MaxBusyAnswers || failed[i] >= MaxFailures) continue;
                if (best < 0 || m_Servers[i].ReadyAt < m_Servers[best].ReadyAt) best = i;
            }

            return best;
        }

        void Failed(int i, int[] failed, string why)
        {
            failed[i]++;
            // A failure is not a busy server: a short wait, then usually another server.
            m_Servers[i].ReadyAt = m_Now() + TimeSpan.FromSeconds(5 * failed[i]);
            Status?.Invoke($"OpenStreetMap server failed ({why}); retrying");
        }

        HttpAnswer SendOne(Server server, string query, string partial, CancellationToken cancel)
        {
            // One query at a time per server, whoever asks (issue #1082).
            SemaphoreSlim gate;
            lock (s_Gates)
            {
                if (!s_Gates.TryGetValue(server.Url, out gate))
                {
                    gate = new SemaphoreSlim(1, 1);
                    s_Gates[server.Url] = gate;
                }
            }

            gate.Wait(cancel);
            try
            {
                return m_Http.Send(server.Url, query, partial, OverpassBudget.TransferSeconds(query), OverpassBudget.AnswerLimit(query), cancel);
            }
            finally
            {
                gate.Release();
            }
        }

        /// <summary>How long a busy server is left alone: its Retry-After, else its status page, else a doubling wait.</summary>
        TimeSpan BusyWait(Server server, HttpAnswer answer, int busyAnswers, CancellationToken cancel)
        {
            TimeSpan? wait = OverpassStatus.RetryAfter(answer.RetryAfter, m_Now());
            if (!wait.HasValue) wait = AskStatus(server, cancel);
            if (!wait.HasValue)
            {
                double seconds = FirstBusyWait.TotalSeconds * Math.Pow(2, Math.Max(0, busyAnswers - 1));
                wait = TimeSpan.FromSeconds(Math.Min(seconds, LongestWait.TotalSeconds));
            }

            return wait.Value < ShortestBusyWait ? ShortestBusyWait : wait.Value;
        }

        /// <summary>The wait a server's status page gives; null when it has none or cannot be read.</summary>
        TimeSpan? AskStatus(Server server, CancellationToken cancel)
        {
            if (server.StatusUrl == null) return null;
            string temp = Path.Combine(Path.GetTempPath(), "opensquare-overpass-status-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                HttpAnswer answer = m_Http.Send(server.StatusUrl, null, temp, StatusTimeoutSeconds, StatusPageLimit, cancel);
                if (answer.Status != 200 || !File.Exists(temp)) return null;
                if (new FileInfo(temp).Length > StatusPageLimit) return null;
                return OverpassStatus.WaitFrom(File.ReadAllText(temp));
            }
            catch (IOException)
            {
                return null;
            }
            finally
            {
                SystemHttp.DeleteQuietly(temp);
            }
        }

        /// <summary>Waits, saying each second how long is left; cancelling stops it at once.</summary>
        void Wait(TimeSpan span, CancellationToken cancel)
        {
            DateTime end = m_Now() + span;
            while (true)
            {
                TimeSpan left = end - m_Now();
                if (left <= TimeSpan.Zero) break;
                Waiting?.Invoke((int)Math.Ceiling(left.TotalSeconds));
                TimeSpan step = left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1);
                if (m_Sleep(step, cancel)) cancel.ThrowIfCancellationRequested();
                cancel.ThrowIfCancellationRequested();
            }

            Waiting?.Invoke(0);
        }

        static string Host(Server server) =>
            Uri.TryCreate(server.Url, UriKind.Absolute, out Uri uri) ? uri.Host : server.Url;
    }
}
