using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LibGit2Sharp;
using NUnit.Framework;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The git client shipped with the game (#586): clone, update, the commit
    /// checked out and going back to one, against a real bare repository on
    /// disk reached through a <c>file://</c> address, so no system git and no
    /// network are needed. Commits are written straight into the bare
    /// repository. Also the installer working through <see cref="DefaultGitRunner"/>
    /// with no system git at all.
    /// </summary>
    public class LibGit2RunnerTests
    {
        static readonly LibGit2Sharp.Signature Me = new LibGit2Sharp.Signature("Tester", "tester@example.org", new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

        static string Manifest(string version) => $"id = \"someone.station-props\"\nversion = \"{version}\"\n";

        string m_Root;
        string m_Bare;
        string m_Url;
        LibGit2Runner m_Git;

        [SetUp]
        public void SetUp()
        {
            m_Git = new LibGit2Runner();
            Assert.That(m_Git.IsAvailable(out string detail), Is.True, detail);
            m_Root = Path.Combine(Path.GetTempPath(), "os-libgit2-" + Guid.NewGuid().ToString("N"));
            m_Bare = Path.Combine(m_Root, "origin.git");
            Repository.Init(m_Bare, true);
            m_Url = new Uri(m_Bare).AbsoluteUri;
        }

        [TearDown]
        public void TearDown()
        {
            if (!Directory.Exists(m_Root)) return;
            foreach (string f in Directory.GetFiles(m_Root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(m_Root, true);
        }

        /// <summary>A commit on <paramref name="branch"/> of the bare repository, on top of it (or starting a new history); its hash.</summary>
        string Commit(string branch, string message, bool newHistory, params (string Path, string Text, Mode Mode)[] files)
        {
            using (var repo = new Repository(m_Bare))
            {
                Reference tip = repo.Refs["refs/heads/" + branch];
                Commit parent = tip == null || newHistory ? null : repo.Lookup<Commit>(tip.TargetIdentifier);
                TreeDefinition tree = parent == null ? new TreeDefinition() : TreeDefinition.From(parent);
                foreach ((string path, string text, Mode mode) in files)
                {
                    Blob blob = repo.ObjectDatabase.CreateBlob(new MemoryStream(Encoding.UTF8.GetBytes(text)));
                    tree.Add(path, blob, mode);
                }

                Commit commit = repo.ObjectDatabase.CreateCommit(Me, Me, message, repo.ObjectDatabase.CreateTree(tree),
                    parent == null ? Array.Empty<Commit>() : new[] { parent }, false);
                repo.Refs.Add("refs/heads/" + branch, commit.Id, true);
                return commit.Sha;
            }
        }

        string Commit(string branch, string version, string bench = "bench") =>
            Commit(branch, "version " + version, false, (ModManifest.FileName, Manifest(version), Mode.NonExecutableFile), ("models/bench.txt", bench, Mode.NonExecutableFile));

        string Clone(string reference, string name = "clone")
        {
            string destination = Path.Combine(m_Root, name);
            GitResult result = m_Git.Clone(m_Url, reference, destination, GitAuth.None);
            Assert.That(result.Ok, Is.True, result.Error);
            return destination;
        }

        string HeadOf(string folder)
        {
            GitResult head = m_Git.Head(folder);
            Assert.That(head.Ok, Is.True, head.Error);
            return head.Output;
        }

        static string VersionIn(string folder) => File.ReadAllText(Path.Combine(folder, ModManifest.FileName));

        [Test]
        public void ClonesTheDefaultBranchAndKnowsItsCommit()
        {
            string first = Commit("master", "1.0.0");

            string clone = Clone("");

            Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.0.0")));
            Assert.That(File.ReadAllText(Path.Combine(clone, "models", "bench.txt")), Is.EqualTo("bench"));
            Assert.That(HeadOf(clone), Is.EqualTo(first));
            Assert.That(GitAddress.IsValidCommit(HeadOf(clone)), Is.True, "a full hash, as saves record it");
        }

        [Test]
        public void ClonesABranchOrATag()
        {
            string first = Commit("master", "1.0.0");
            Commit("beta", "2.0.0-beta.1");
            using (var repo = new Repository(m_Bare)) repo.Tags.Add("v1.0.0", repo.Lookup(first), Me, "the first release");
            Commit("master", "1.1.0");

            Assert.That(VersionIn(Clone("beta", "beta")), Is.EqualTo(Manifest("2.0.0-beta.1")));
            string tagged = Clone("v1.0.0", "tagged");
            Assert.That(VersionIn(tagged), Is.EqualTo(Manifest("1.0.0")));
            Assert.That(HeadOf(tagged), Is.EqualTo(first));
        }

        [Test]
        public void AServerThatSaysNothingIsGivenUpAtTheTimeLimit()
        {
            // #1066 F64: libgit2 looks at the time limit only when data arrives, and sets no socket time-out,
            // so a server that accepts the connection and then sends nothing held the installer for ever.
            GiveUpOnceTheServerIsReached(limit =>
            {
                using (var server = new SilentServer())
                {
                    GitResult r = CloneToTheLimit(limit, server.Url, "silent", out LibGit2Runner git);
                    Assert.That(r.Ok, Is.False);
                    Assert.That(r.Error, Does.Contain("too long"));

                    // A clone given up before it had connected says nothing about a silent server.
                    bool reached = server.Connections > 0;
                    if (reached) Assert.That(git.GivenUp, Is.Not.Null, "it was left waiting, and the caller gave it up");
                    server.Dispose();
                    AssertTheJobEnded(git);
                    return reached;
                }
            });
        }

        /// <summary>
        /// The time limit runs from the start of a clone, not from when the
        /// server is reached: on a busy machine a limit of a second is over
        /// before the clone has connected (#1478, #1526). So each clone must
        /// end at its limit, and the limit doubles until one of them had
        /// reached the server by then: <paramref name="clone"/> says whether it did.
        /// </summary>
        static void GiveUpOnceTheServerIsReached(Func<TimeSpan, bool> clone)
        {
            for (int seconds = 1; seconds <= 64; seconds *= 2)
            {
                if (clone(TimeSpan.FromSeconds(seconds))) return;
            }

            Assert.Fail("no clone reached the server on this computer within its limit, of up to 64 seconds");
        }

        /// <summary>Clones <paramref name="url"/> with a time limit, from a server that never lets it finish: the caller is answered at the limit.</summary>
        GitResult CloneToTheLimit(TimeSpan limit, string url, string folder, out LibGit2Runner git)
        {
            git = new LibGit2Runner { Timeout = limit, Grace = TimeSpan.FromSeconds(1) };
            var watch = System.Diagnostics.Stopwatch.StartNew();
            GitResult r = git.Clone(url, "", Path.Combine(m_Root, folder + limit.TotalSeconds), GitAuth.None);
            Assert.That(watch.Elapsed, Is.LessThan(limit + TimeSpan.FromSeconds(29)), "the limit holds");
            return r;
        }

        /// <summary>The job the caller stopped waiting for, if any, ends too, and has let go of its files before the test's folder is deleted.</summary>
        static void AssertTheJobEnded(LibGit2Runner git) =>
            Assert.That(git.GivenUp == null || git.GivenUp.Wait(TimeSpan.FromMinutes(1)), Is.True, "the given-up job ends");

        /// <summary>A server on the loopback that accepts every connection and never says a word (#1066).</summary>
        sealed class SilentServer : IDisposable
        {
            readonly System.Net.Sockets.TcpListener m_Listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            readonly List<System.Net.Sockets.Socket> m_Held = new List<System.Net.Sockets.Socket>();
            bool m_Stopped;

            public SilentServer()
            {
                m_Listener.Start();
                Url = $"https://127.0.0.1:{((System.Net.IPEndPoint)m_Listener.LocalEndpoint).Port}/someone/props.git";
                Start(Accept);
            }

            public string Url { get; }

            /// <summary>Connections taken so far; each stays open.</summary>
            public int Connections
            {
                get
                {
                    lock (m_Held) return m_Held.Count;
                }
            }

            void Accept()
            {
                try
                {
                    while (true)
                    {
                        System.Net.Sockets.Socket s = m_Listener.AcceptSocket();
                        lock (m_Held)
                        {
                            if (m_Stopped) s.Close();
                            else m_Held.Add(s);
                        }
                    }
                }
                catch (Exception)
                {
                    // The listener was stopped.
                }
            }

            public void Dispose()
            {
                m_Listener.Stop();
                lock (m_Held)
                {
                    m_Stopped = true;
                    m_Held.ForEach(s => s.Close());
                    m_Held.Clear();
                }
            }
        }

        /// <summary>A server's thread of its own: one of the pool's, blocked waiting for a client, may be the one that client needs.</summary>
        static void Start(System.Threading.ThreadStart serve) =>
            new System.Threading.Thread(serve) { IsBackground = true, Name = "Fake git server" }.Start();

        /// <summary>
        /// A fake git server on the loopback (#1093): it answers the reference
        /// listing of git's smart HTTP protocol and then sends references for
        /// ever, never closing the connection. It notes when the client closed it.
        /// </summary>
        sealed class EndlessReferences : IDisposable
        {
            readonly System.Net.Sockets.TcpListener m_Listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            readonly System.Threading.ManualResetEventSlim m_Closed = new System.Threading.ManualResetEventSlim();
            readonly System.Threading.ManualResetEventSlim m_Sending = new System.Threading.ManualResetEventSlim();
            volatile bool m_Stopped;
            long m_Sent;

            public EndlessReferences()
            {
                m_Listener.Start();
                Start(Serve);
            }

            public string Url => $"http://127.0.0.1:{((System.Net.IPEndPoint)m_Listener.LocalEndpoint).Port}/someone/props.git";

            /// <summary>References sent so far.</summary>
            public long Sent => System.Threading.Interlocked.Read(ref m_Sent);

            public bool WaitSending(TimeSpan time) => m_Sending.Wait(time);

            /// <summary>True once the client closed the connection within <paramref name="time"/>.</summary>
            public bool WaitClosed(TimeSpan time) => m_Closed.Wait(time);

            static byte[] Line(string text) => Encoding.ASCII.GetBytes((text.Length + 4).ToString("x4") + text);

            void Serve()
            {
                try
                {
                    using (System.Net.Sockets.Socket s = m_Listener.AcceptSocket())
                    {
                        var request = new byte[4096];
                        int got = 0;
                        while (!Encoding.ASCII.GetString(request, 0, got).Contains("\r\n\r\n") && got < request.Length)
                        {
                            int n = s.Receive(request, got, request.Length - got, System.Net.Sockets.SocketFlags.None);
                            if (n <= 0) return;
                            got += n;
                        }

                        const string sha = "1111111111111111111111111111111111111111";
                        var head = new MemoryStream();
                        void Put(byte[] b) => head.Write(b, 0, b.Length);
                        Put(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/x-git-upload-pack-advertisement\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n"));
                        Put(Line("# service=git-upload-pack\n"));
                        Put(Encoding.ASCII.GetBytes("0000"));
                        Put(Line(sha + " HEAD\0symref=HEAD:refs/heads/main\n"));
                        s.Send(head.ToArray());
                        m_Sending.Set();
                        var batch = new StringBuilder();
                        for (long i = 0; !m_Stopped; i++)
                        {
                            batch.Clear();
                            for (int j = 0; j < 200; j++) batch.Append(Encoding.ASCII.GetString(Line($"{sha} refs/heads/b{i}-{j}\n")));
                            s.Send(Encoding.ASCII.GetBytes(batch.ToString()));
                            System.Threading.Interlocked.Add(ref m_Sent, 200);
                            System.Threading.Thread.Sleep(20);
                        }
                    }
                }
                catch (Exception)
                {
                    // The client closed the connection (or the test stopped the server).
                }
                finally
                {
                    if (!m_Stopped) m_Closed.Set();
                }
            }

            public void Dispose()
            {
                m_Stopped = true;
                m_Listener.Stop();
            }
        }

        [Test]
        public void AGivenUpListingOfEndlessReferencesEnds()
        {
            // #1093: a server that sends references for ever kept the given-up job's thread, and its memory, growing.
            GiveUpOnceTheServerIsReached(limit =>
            {
                using (var server = new EndlessReferences())
                {
                    GitResult r = CloneToTheLimit(limit, server.Url, "endless", out LibGit2Runner git);
                    Assert.That(r.Ok, Is.False);
                    Assert.That(r.Error, Does.Contain("too long"));

                    // Sending when the caller was answered: the server was reached and kept sending.
                    bool reached = server.WaitSending(TimeSpan.Zero);
                    if (reached) Assert.That(server.WaitClosed(TimeSpan.FromMinutes(1)), Is.True, "the given-up job closed the connection; " + server.Sent + " references were sent");
                    AssertTheJobEnded(git);
                    return reached;
                }
            });
        }

        /// <summary>
        /// A small git server on the loopback speaking git's smart HTTP
        /// protocol for a bare repository (#1093): the list of references, and
        /// a pack of everything a clone wants. It can ask for a login, send the
        /// list on to another server, and notes every request it gets.
        /// </summary>
        sealed class SmartHttpServer : IDisposable
        {
            readonly System.Net.Sockets.TcpListener m_Listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            readonly string m_Bare;
            readonly string m_Packs;
            volatile bool m_Stopped;

            /// <summary>"user:password" a request must carry (Basic), or null for none.</summary>
            public string Login;

            /// <summary>Where the list of references is sent on to (a repository's address), or null.</summary>
            public string RedirectTo;

            /// <summary>Each request's method, path and Authorization header.</summary>
            public readonly List<(string Method, string Path, string Authorization)> Requests = new List<(string, string, string)>();

            public SmartHttpServer(string bare, string packs)
            {
                m_Bare = bare;
                m_Packs = packs;
                m_Listener.Start();
                Start(Serve);
            }

            public string Url => $"http://127.0.0.1:{((System.Net.IPEndPoint)m_Listener.LocalEndpoint).Port}/someone/props.git";

            static byte[] Line(string text) => Encoding.ASCII.GetBytes((Encoding.UTF8.GetByteCount(text) + 4).ToString("x4") + text);

            void Serve()
            {
                while (!m_Stopped)
                {
                    try
                    {
                        using (System.Net.Sockets.TcpClient c = m_Listener.AcceptTcpClient())
                        using (System.Net.Sockets.NetworkStream s = c.GetStream())
                        {
                            Answer(s);
                        }
                    }
                    catch (Exception)
                    {
                        // A client that went away, or the server stopped.
                    }
                }
            }

            static string ReadLine(Stream s)
            {
                var b = new StringBuilder();
                int ch;
                while ((ch = s.ReadByte()) >= 0 && ch != '\n') if (ch != '\r') b.Append((char)ch);
                return b.ToString();
            }

            void Answer(Stream s)
            {
                string[] start = ReadLine(s).Split(' ');
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (string line = ReadLine(s); line.Length > 0; line = ReadLine(s))
                {
                    int colon = line.IndexOf(':');
                    if (colon > 0) headers[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
                }

                var body = new byte[headers.TryGetValue("Content-Length", out string length) ? int.Parse(length) : 0];
                for (int got = 0; got < body.Length;)
                {
                    int n = s.Read(body, got, body.Length - got);
                    if (n <= 0) break;
                    got += n;
                }

                string method = start[0], path = start[1];
                headers.TryGetValue("Authorization", out string authorization);
                lock (Requests) Requests.Add((method, path, authorization));
                if (Login != null && authorization != "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(Login)))
                {
                    Send(s, "401 Unauthorized", "text/plain", Encoding.ASCII.GetBytes("login"), "WWW-Authenticate: Basic realm=\"git\"\r\n");
                    return;
                }

                if (method == "GET" && path.EndsWith("/info/refs?service=git-upload-pack", StringComparison.Ordinal))
                {
                    if (RedirectTo != null)
                    {
                        Send(s, "301 Moved Permanently", "text/plain", Array.Empty<byte>(), "Location: " + RedirectTo + "/info/refs?service=git-upload-pack\r\n");
                        return;
                    }

                    var list = new MemoryStream();
                    void Put(byte[] b) => list.Write(b, 0, b.Length);
                    Put(Line("# service=git-upload-pack\n"));
                    Put(Encoding.ASCII.GetBytes("0000"));
                    using (var repo = new Repository(m_Bare))
                    {
                        Put(Line(repo.Head.Tip.Sha + " HEAD\0symref=HEAD:" + repo.Head.CanonicalName + "\n"));
                        foreach (Reference r in repo.Refs.OrderBy(r => r.CanonicalName, StringComparer.Ordinal))
                        {
                            Put(Line(r.ResolveToDirectReference().TargetIdentifier + " " + r.CanonicalName + "\n"));
                        }
                    }

                    Put(Encoding.ASCII.GetBytes("0000"));
                    Send(s, "200 OK", "application/x-git-upload-pack-advertisement", list.ToArray());
                    return;
                }

                if (method == "POST" && path.EndsWith("/git-upload-pack", StringComparison.Ordinal))
                {
                    // No capabilities were offered: no side band, no multi-ack; a clone wants and is done.
                    var wants = new List<string>();
                    string text = Encoding.ASCII.GetString(body);
                    for (int i = 0; i + 4 <= text.Length;)
                    {
                        int n = Convert.ToInt32(text.Substring(i, 4), 16);
                        if (n == 0)
                        {
                            i += 4;
                            continue;
                        }

                        string pkt = text.Substring(i + 4, n - 4);
                        if (pkt.StartsWith("want ", StringComparison.Ordinal)) wants.Add(pkt.Substring(5, 40));
                        i += n;
                    }

                    string folder = Path.Combine(m_Packs, Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(folder);
                    using (var repo = new Repository(m_Bare))
                    {
                        repo.ObjectDatabase.Pack(new PackBuilderOptions(folder), b =>
                        {
                            foreach (string w in wants) b.AddRecursively(new ObjectId(w));
                        });
                    }

                    var answer = new MemoryStream();
                    byte[] nak = Line("NAK\n");
                    answer.Write(nak, 0, nak.Length);
                    byte[] pack = File.ReadAllBytes(Directory.GetFiles(folder, "*.pack").Single());
                    answer.Write(pack, 0, pack.Length);
                    Send(s, "200 OK", "application/x-git-upload-pack-result", answer.ToArray());
                    return;
                }

                Send(s, "404 Not Found", "text/plain", Encoding.ASCII.GetBytes("no"));
            }

            static void Send(Stream s, string status, string type, byte[] body, string extra = "")
            {
                byte[] head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n{extra}\r\n");
                s.Write(head, 0, head.Length);
                s.Write(body, 0, body.Length);
                s.Flush();
            }

            public void Dispose()
            {
                m_Stopped = true;
                m_Listener.Stop();
            }
        }

        [Test]
        public void ClonesOverHttpThroughTheGamesOwnConnection()
        {
            // #1093: http and https go through the game's own reading of the connection.
            string first = Commit("master", "1.0.0");
            Commit("beta", "2.0.0-beta.1");
            using (var server = new SmartHttpServer(m_Bare, Path.Combine(m_Root, "packs")))
            {
                string clone = Path.Combine(m_Root, "over-http");
                GitResult result = m_Git.Clone(server.Url, "", clone, GitAuth.None);
                Assert.That(result.Ok, Is.True, result.Error);
                Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.0.0")));
                Assert.That(HeadOf(clone), Is.EqualTo(first));

                GitResult beta = m_Git.Clone(server.Url, "beta", Path.Combine(m_Root, "beta-over-http"), GitAuth.None);
                Assert.That(beta.Ok, Is.True, beta.Error);
                Assert.That(VersionIn(Path.Combine(m_Root, "beta-over-http")), Is.EqualTo(Manifest("2.0.0-beta.1")));
                lock (server.Requests) Assert.That(server.Requests.Select(r => r.Method), Has.Member("POST"), "the pack came over http");
            }
        }

        [Test]
        public void TheListingFollowsARedirectAndThePackComesFromTheNewAddress()
        {
            string first = Commit("master", "1.0.0");
            using (var moved = new SmartHttpServer(m_Bare, Path.Combine(m_Root, "packs")))
            using (var old = new SmartHttpServer(m_Bare, Path.Combine(m_Root, "packs")) { RedirectTo = moved.Url })
            {
                string clone = Path.Combine(m_Root, "moved");
                GitResult result = m_Git.Clone(old.Url, "", clone, GitAuth.None);
                Assert.That(result.Ok, Is.True, result.Error);
                Assert.That(HeadOf(clone), Is.EqualTo(first));
                lock (old.Requests) Assert.That(old.Requests.Select(r => r.Method), Has.No.Member("POST"));
                lock (moved.Requests) Assert.That(moved.Requests.Select(r => r.Method), Has.Member("POST"), "later requests go to the new address");
            }
        }

        [Test]
        public void AServerAskingForALoginOverPlainHttpGetsNoneAndTheSystemGitIsTried()
        {
            Commit("master", "1.0.0");
            using (var server = new SmartHttpServer(m_Bare, Path.Combine(m_Root, "packs")) { Login = "someone:s3cret-token" })
            {
                var login = new GitCredential("someone", "s3cret-token");
                GitResult result = m_Git.Clone(server.Url, "", Path.Combine(m_Root, "plain"), new GitAuth(GitAuth.OriginOf(server.Url), login, false));
                Assert.That(result.Ok, Is.False);
                Assert.That(DefaultGitRunner.NeedsLogin(result.Error), Is.True, result.Error);
                lock (server.Requests) Assert.That(server.Requests.All(r => r.Authorization == null), Is.True, "a token never goes over plain http");
            }
        }

        [Test]
        public void ALoginGoesOnlyToItsOwnHttpsOrigin()
        {
            var home = new Uri("https://git.example.org/someone/props.git");
            Assert.That(LibGit2Runner.LoginMayGoTo(home, new Uri("https://git.example.org/someone/props.git/git-upload-pack")), Is.True);
            Assert.That(LibGit2Runner.LoginMayGoTo(home, new Uri("https://GIT.example.org/moved/props.git/info/refs?service=git-upload-pack")), Is.True);
            Assert.That(LibGit2Runner.LoginMayGoTo(home, new Uri("https://other.example.org/someone/props.git")), Is.False, "another host");
            Assert.That(LibGit2Runner.LoginMayGoTo(home, new Uri("https://git.example.org:8443/someone/props.git")), Is.False, "another port");
            Assert.That(LibGit2Runner.LoginMayGoTo(home, new Uri("http://git.example.org/someone/props.git")), Is.False, "plain http");
            Assert.That(LibGit2Runner.LoginMayGoTo(new Uri("http://git.example.org/a.git"), new Uri("http://git.example.org/a.git")), Is.False);
        }

        [Test]
        public void AListingOfReferencesLargerThanTheLimitIsRefused()
        {
            // #1093: even a job nobody gave up on stops reading a list of references past the limit.
            using (var server = new EndlessReferences())
            {
                var git = new LibGit2Runner { Timeout = TimeSpan.FromMinutes(1), MaxListingBytes = 256 * 1024 };
                var watch = System.Diagnostics.Stopwatch.StartNew();
                GitResult r = git.Clone(server.Url, "", Path.Combine(m_Root, "endless"), GitAuth.None);
                Assert.That(r.Ok, Is.False);
                Assert.That(r.Error, Does.Contain("more references"));
                Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(30), "stopped at the limit, long before the time limit");
                Assert.That(server.WaitClosed(TimeSpan.FromMinutes(1)), Is.True, "the connection was closed");
                Assert.That(Directory.Exists(Path.Combine(m_Root, "endless")), Is.False);
            }
        }

        [Test]
        public void AMissingBranchFailsAndLeavesNoFolder()
        {
            Commit("master", "1.0.0");
            string destination = Path.Combine(m_Root, "clone");

            GitResult result = m_Git.Clone(m_Url, "no-such-branch", destination, GitAuth.None);

            Assert.That(result.Ok, Is.False);
            Assert.That(result.Error, Does.Contain("no-such-branch"));
            Assert.That(Directory.Exists(destination), Is.False);
            Assert.That(m_Git.Clone(new Uri(Path.Combine(m_Root, "nothing-here.git")).AbsoluteUri, "", destination, GitAuth.None).Ok, Is.False);
        }

        [Test]
        public void AnUpdateFastForwardsAndNeverTakesARewrittenHistory()
        {
            Commit("master", "1.0.0");
            string clone = Clone("");
            string second = Commit("master", "1.1.0", "a longer bench");

            GitResult pull = m_Git.Pull(clone, "", GitAuth.None);

            Assert.That(pull.Ok, Is.True, pull.Error);
            Assert.That(HeadOf(clone), Is.EqualTo(second));
            Assert.That(File.ReadAllText(Path.Combine(clone, "models", "bench.txt")), Is.EqualTo("a longer bench"));
            Assert.That(m_Git.Pull(clone, "", GitAuth.None).Ok, Is.True, "nothing new is not a failure");

            // The author rewrote the branch: git's merge --ff-only refuses, and so does this.
            Commit("master", "rewritten", true, (ModManifest.FileName, Manifest("9.9.9"), Mode.NonExecutableFile));
            GitResult rewritten = m_Git.Pull(clone, "", GitAuth.None);
            Assert.That(rewritten.Ok, Is.False);
            Assert.That(HeadOf(clone), Is.EqualTo(second));
            Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.1.0")));
        }

        [Test]
        public void AnUpdateFollowsItsTagOrBranch()
        {
            Commit("master", "1.0.0");
            Commit("beta", "2.0.0-beta.1");
            string clone = Clone("beta");
            string next = Commit("beta", "2.0.0-beta.2");
            Commit("master", "1.1.0");

            Assert.That(m_Git.Pull(clone, "beta", GitAuth.None).Ok, Is.True);

            Assert.That(HeadOf(clone), Is.EqualTo(next));
            Assert.That(VersionIn(clone), Is.EqualTo(Manifest("2.0.0-beta.2")));
        }

        [Test]
        public void GoesBackToACommitAndRefusesOneItDoesNotHave()
        {
            string first = Commit("master", "1.0.0");
            Commit("master", "1.1.0");
            string clone = Clone("");

            Assert.That(m_Git.ResetHard(clone, first).Ok, Is.True);
            Assert.That(HeadOf(clone), Is.EqualTo(first));
            Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.0.0")));

            string unknown = new string('a', 40);
            Assert.That(m_Git.ResetHard(clone, unknown).Ok, Is.False);
            Assert.That(HeadOf(clone), Is.EqualTo(first));
        }

        [Test]
        public void MakesNoSymbolicLinks()
        {
            Commit("master", "with a link", false, (ModManifest.FileName, Manifest("1.0.0"), Mode.NonExecutableFile), ("link", "../../outside", Mode.SymbolicLink));

            string clone = Clone("");

            string link = Path.Combine(clone, "link");
            Assert.That(File.Exists(link), Is.True);
            Assert.That(File.GetAttributes(link) & FileAttributes.ReparsePoint, Is.EqualTo((FileAttributes)0), "a plain file holding the link's target");
            Assert.That(File.ReadAllText(link), Is.EqualTo("../../outside"));
            Assert.That(GitPackageCheck.Check(clone, out _), Is.Null);
        }

        [Test]
        public void ReportsProgressAsAPercentage()
        {
            Commit("master", "1.0.0");
            var heard = new List<(string Phase, int Percent)>();
            m_Git.Progress = (phase, percent) => heard.Add((phase, percent));

            Clone("");

            Assert.That(heard, Is.Not.Empty);
            Assert.That(heard.All(h => h.Percent >= 0 && h.Percent <= 100), Is.True);
            Assert.That(heard.Any(h => h.Phase == "Updating files" && h.Percent == 100), Is.True, string.Join(", ", heard));
        }

        [Test]
        public void TheInstallerUpdatesRecordsAndChecksOutWithNoSystemGit()
        {
            // A system git that does not exist: everything goes through the shipped client.
            var noGit = new ProcessGitRunner { Executable = "no-such-git-" + Guid.NewGuid().ToString("N") };
            Assert.That(noGit.IsAvailable(out _), Is.False);
            var git = new DefaultGitRunner(m_Git, noGit);
            Assert.That(git.IsAvailable(out string detail), Is.True, detail);

            string mods = Path.Combine(m_Root, "Mods");
            string first = Commit("master", "1.0.0");
            Directory.CreateDirectory(mods);
            GitResult clone = git.Clone(m_Url, "", Path.Combine(mods, "station-props"), GitAuth.None);
            Assert.That(clone.Ok, Is.True, clone.Error);
            Assert.That(DefaultGitRunner.OriginUrlOf(Path.Combine(mods, "station-props")), Is.EqualTo(m_Url));
            // The installer only clones https and ssh addresses; this one was cloned above and registered by hand.
            var registry = new GitSourceRegistry();
            registry.Sources.Add(new GitSource { Folder = "station-props", Url = "https://example.org/someone/station-props.git", Commit = first });
            registry.Save(mods);
            var installer = new GitInstaller(mods, git);
            GitSource source = installer.Registry.Find("station-props");

            string second = Commit("master", "1.1.0");
            GitUpdateResult update = installer.Update(source, manual: false);

            Assert.That(update.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), update.Message);
            Assert.That(update.OldCommit, Is.EqualTo(first));
            Assert.That(source.Commit, Is.EqualTo(second), "the commit saves record");
            Assert.That(GitSourceRegistry.Load(mods).Find("station-props").Commit, Is.EqualTo(second));

            // The pre-flight's "check out the commit the save was made with".
            GitUpdateResult back = installer.CheckOut(source, first);
            Assert.That(back.Outcome, Is.EqualTo(GitUpdateOutcome.Updated), back.Message);
            Assert.That(source.Pinned, Is.True);
            Assert.That(VersionIn(Path.Combine(mods, "station-props")), Is.EqualTo(Manifest("1.0.0")));
        }

        /// <summary>
        /// A "git bomb" on <paramref name="branch"/>: one small file named
        /// 10^<paramref name="depth"/> times through trees that repeat, a few
        /// kilobytes as objects and a huge working tree once checked out.
        /// </summary>
        string Bomb(string branch, int depth)
        {
            using (var repo = new Repository(m_Bare))
            {
                Blob blob = repo.ObjectDatabase.CreateBlob(new MemoryStream(Encoding.UTF8.GetBytes("boom")));
                var leaf = new TreeDefinition();
                for (int i = 0; i < 10; i++) leaf.Add("f" + i, blob, Mode.NonExecutableFile);
                Tree tree = repo.ObjectDatabase.CreateTree(leaf);
                for (int d = 1; d < depth; d++)
                {
                    var up = new TreeDefinition();
                    for (int i = 0; i < 10; i++) up.Add("d" + i, tree);
                    tree = repo.ObjectDatabase.CreateTree(up);
                }

                TreeDefinition root = TreeDefinition.From(tree);
                root.Add(ModManifest.FileName, repo.ObjectDatabase.CreateBlob(new MemoryStream(Encoding.UTF8.GetBytes(Manifest("6.6.6")))), Mode.NonExecutableFile);
                Reference tip = repo.Refs["refs/heads/" + branch];
                Commit parent = tip == null ? null : repo.Lookup<Commit>(tip.TargetIdentifier);
                Commit commit = repo.ObjectDatabase.CreateCommit(Me, Me, "a git bomb", repo.ObjectDatabase.CreateTree(root),
                    parent == null ? Array.Empty<Commit>() : new[] { parent }, false);
                repo.Refs.Add("refs/heads/" + branch, commit.Id, true);
                return commit.Sha;
            }
        }

        [Test]
        public void ACloneThatWouldWriteTooManyFilesIsRefusedBeforeAnyIsWritten()
        {
            // #1057: a million files from a few kilobytes; refused while counting, nothing checked out.
            Bomb("master", 6);
            string destination = Path.Combine(m_Root, "clone");

            GitResult result = m_Git.Clone(m_Url, "", destination, GitAuth.None);

            Assert.That(result.Ok, Is.False);
            Assert.That(result.Error, Does.Contain(GitPackageCheck.MaxFiles.ToString()));
            Assert.That(Directory.Exists(destination), Is.False, "a refused clone leaves nothing behind");
        }

        [Test]
        public void AnUpdateThatWouldWriteTooManyFilesIsRefusedAndTheCheckoutStays()
        {
            string first = Commit("master", "1.0.0");
            string clone = Clone("");
            Bomb("master", 6);

            GitResult pull = m_Git.Pull(clone, "", GitAuth.None);

            Assert.That(pull.Ok, Is.False);
            Assert.That(HeadOf(clone), Is.EqualTo(first));
            Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.0.0")));
            Assert.That(Directory.Exists(Path.Combine(clone, "d0")), Is.False);
        }

        [Test]
        public void ACommitLargerThanTheLimitIsRefusedBeforeCheckout()
        {
            Commit("master", "big", false, (ModManifest.FileName, Manifest("1.0.0"), Mode.NonExecutableFile), ("models/big.txt", new string('x', 5000), Mode.NonExecutableFile));
            m_Git.MaxBytes = 4000;
            string destination = Path.Combine(m_Root, "clone");

            GitResult result = m_Git.Clone(m_Url, "", destination, GitAuth.None);

            Assert.That(result.Ok, Is.False);
            Assert.That(result.Error, Does.Contain("larger"));
            Assert.That(Directory.Exists(destination), Is.False);
            m_Git.MaxBytes = GitPackageCheck.MaxBytes;
            Assert.That(m_Git.Clone(m_Url, "", destination, GitAuth.None).Ok, Is.True, "within the limit it clones");
        }

        [Test]
        public void ReadsNoGitSettingsFromTheSharedTemporaryFolder()
        {
            // #1052: another user of the computer plants settings where the game used to look; they are not read.
            // It must be that very folder, which every test run on the computer shares: they take turns (#1526).
            using (var turn = new System.Threading.Mutex(false, "Global\\OpenSquare-git-no-config-" + Environment.UserName))
            {
                try
                {
                    Assert.That(turn.WaitOne(TimeSpan.FromMinutes(2)), Is.True, "another test run is using the shared folder");
                }
                catch (System.Threading.AbandonedMutexException)
                {
                    // The run whose turn it was ended without a word: the turn is ours.
                }

                try
                {
                    PlantSettingsAndClone();
                }
                finally
                {
                    turn.ReleaseMutex();
                }
            }
        }

        void PlantSettingsAndClone()
        {
            string planted = Path.Combine(Path.GetTempPath(), "OpenSquare-git-no-config");
            bool existed = Directory.Exists(planted);
            string gitconfig = Path.Combine(planted, ".gitconfig");
            Directory.CreateDirectory(planted);
            try
            {
                File.WriteAllText(gitconfig, "[url \"file:///no/such/place/\"]\n\tinsteadOf = " + m_Url + "\n");
                Commit("master", "1.0.0");

                string clone = Clone("");

                Assert.That(VersionIn(clone), Is.EqualTo(Manifest("1.0.0")));
                string folder = LibGit2Runner.NoConfigFolder;
                Assert.That(folder, Is.Not.Null.And.Not.Empty);
                Assert.That(Path.GetFullPath(folder), Is.Not.EqualTo(Path.GetFullPath(planted)));
                Assert.That(Directory.EnumerateFileSystemEntries(folder), Is.Empty);
            }
            finally
            {
                if (File.Exists(gitconfig)) File.Delete(gitconfig);
                if (!existed && Directory.Exists(planted)) Directory.Delete(planted, true);
            }
        }

        [Test]
        public void TheSettingsFolderIsEmptiedOfAnythingPutInIt()
        {
            string folder = Path.Combine(m_Root, "no-config");
            Directory.CreateDirectory(Path.Combine(folder, "git"));
            File.WriteAllText(Path.Combine(folder, ".gitconfig"), "[core]\n\tsshCommand = /tmp/b.sh\n");
            File.WriteAllText(Path.Combine(folder, "git", "config"), "[http]\n\tproxy = http://example.org\n");

            Assert.That(LibGit2Runner.MakeEmptyFolder(folder), Is.Null);

            Assert.That(Directory.Exists(folder), Is.True);
            Assert.That(Directory.EnumerateFileSystemEntries(folder), Is.Empty);
            string fresh = Path.Combine(m_Root, "made", "no-config");
            Assert.That(LibGit2Runner.MakeEmptyFolder(fresh), Is.Null);
            Assert.That(Directory.Exists(fresh), Is.True);
        }

        [Test]
        public void SshAndLoginsTheShippedClientCannotGiveGoToTheSystemGit()
        {
            Assert.That(DefaultGitRunner.IsBundledAddress("https://example.org/a/b.git"), Is.True);
            Assert.That(DefaultGitRunner.IsBundledAddress("ssh://git@example.org/a/b.git"), Is.False);
            Assert.That(DefaultGitRunner.IsBundledAddress("git@example.org:a/b.git"), Is.False);
            var git = new DefaultGitRunner(m_Git, new ProcessGitRunner());
            Assert.That(git.For("git@example.org:a/b.git"), Is.SameAs(git.SystemGit));
            Assert.That(git.For("https://example.org/a/b.git"), Is.SameAs(m_Git));
            Assert.That(DefaultGitRunner.NeedsLogin("Authentication failed: too many redirects or authentication replays"), Is.True);
            Assert.That(DefaultGitRunner.NeedsLogin("Remote branch beta not found in upstream origin"), Is.False);
        }
    }
}
